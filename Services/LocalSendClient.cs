using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.Extensions.Logging;

namespace iSyncDrop.Services;

public sealed record Peer(string Alias, string Ip, int Port, string Fingerprint, string Protocol = "https", DateTimeOffset? Seen = null);
public sealed record SendFileItem(string Path, string Name, long Bytes);
public sealed class LocalSendClient : IDisposable
{
    const string Api = "/api/localsend/v2/";
    internal const int DefaultPort = 53317;
    readonly X509Certificate2 identity;
    volatile LocalSendServer? server;
    public string Fingerprint => identity.GetCertHashString(HashAlgorithmName.SHA256).ToLowerInvariant();
    internal X509Certificate2 Identity => identity;
    internal void AttachServer(LocalSendServer s) => server = s;
    internal void DetachServer(LocalSendServer s) => Interlocked.CompareExchange(ref server, null, s);

    public LocalSendClient(string root)
    {
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "localsend.pfx");
        if (!File.Exists(path))
        {
            using var key = RSA.Create(2048);
            var req = new CertificateRequest("CN=iSyncDrop HYDB", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
            File.WriteAllBytes(path + ".tmp", cert.Export(X509ContentType.Pfx));
            File.Move(path + ".tmp", path);
        }
        identity = new X509Certificate2(path);
    }
    internal object Info(bool announce = false, string protocol = "https", int port = DefaultPort) => new
    {
        alias = "iSyncDrop HYDB",
        version = "2.0",
        deviceModel = "Windows",
        deviceType = "desktop",
        fingerprint = Fingerprint,
        port,
        protocol,
        download = false,
        announce
    };
    HttpClient Open(string ip, int port, string? pinned, Action<string>? observed = null, string protocol = "https")
    {
        var handler = new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false, UseCookies = false };
        handler.ClientCertificates.Add(identity);
        handler.ServerCertificateCustomValidationCallback = (_, cert, _, _) =>
        {
            if (cert == null) return false;
            string fp = cert.GetCertHashString(HashAlgorithmName.SHA256).ToLowerInvariant();
            if (pinned != null && !fp.Equals(pinned, StringComparison.OrdinalIgnoreCase)) return false;
            observed?.Invoke(fp);
            return true;
        };
        return new HttpClient(handler)
        {
            BaseAddress = new Uri($"{protocol}://{IPAddress.Parse(ip)}:{port}{Api}"),
            Timeout = Timeout.InfiniteTimeSpan,
            MaxResponseContentBufferSize = 256 * 1024
        };
    }
    internal async Task<Peer> Register(string ip, int port, CancellationToken ct, string? scheme = null)
    {
        if (scheme == null)
        {
            try { return await Register(ip, port, ct, "https"); }
            catch (HttpRequestException ex) when (ex.HttpRequestError == HttpRequestError.SecureConnectionError)
            { return await Register(ip, port, ct, "http"); }
        }
        string? fp = null;
        using var client = Open(ip, port, null, x => fp = x, scheme);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        using var response = await client.PostAsJsonAsync("register", Info(false, "https", server?.Port ?? DefaultPort), timeout.Token);
        response.EnsureSuccessStatusCode();
        var data = await response.Content.ReadFromJsonAsync<JsonElement>(timeout.Token);
        string? alias = data.GetProperty("alias").GetString();
        if (scheme == "http") fp = data.GetProperty("fingerprint").GetString()?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(alias) || alias.Length > 100 || string.IsNullOrEmpty(fp) || fp.Length > 256 || fp.Equals(Fingerprint, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(Loc.T("be.invalidPeerInfo"));
        return new Peer(alias, ip, port, fp, scheme);
    }
    public async Task<Peer> Verify(Peer peer, CancellationToken ct)
    {
        if (!IPAddress.TryParse(peer.Ip, out var ip)) throw new IOException(Loc.T("be.invalidDeviceAddress"));
        if (!IPAddress.IsLoopback(ip))
        {
            var lan = TailscaleHelper.CurrentLan();
            if (lan == null || !lan.Allows(lan.Ip, ip) || ip.Equals(lan.Ip))
                throw new IOException(Loc.T("be.deviceDifferentNetwork"));
        }
        Peer current;
        try
        {
            current = await Register(peer.Ip, peer.Port, ct, peer.Protocol);
        }
        catch (HttpRequestException) when (peer.Protocol.Equals("http", StringComparison.OrdinalIgnoreCase))
        {
            // Safely upgrade HTTP -> HTTPS if the same device turned encryption back on (never downgrade HTTPS -> HTTP).
            current = await Register(peer.Ip, peer.Port, ct, "https");
        }
        if (!current.Fingerprint.Equals(peer.Fingerprint, StringComparison.OrdinalIgnoreCase))
            throw new IOException(Loc.T("be.deviceChanged"));
        return current;
    }

    public async Task<Peer[]> Discover(string? manual, Peer? remembered, CancellationToken ct)
    {
        var lan = TailscaleHelper.CurrentLan() ?? throw new IOException(Loc.T("be.noLan"));
        bool Valid(IPAddress ip) => lan.Allows(lan.Ip, ip) && !ip.Equals(lan.Ip);
        if (!string.IsNullOrWhiteSpace(manual))
        {
            if (!IPEndPoint.TryParse(manual.Trim(), out var end) || !Valid(end.Address))
                throw new ArgumentException(Loc.T("be.manualIpHint"));
            return [await Register(end.Address.ToString(), end.Port == 0 ? DefaultPort : end.Port, ct)];
        }
        var candidates = new ConcurrentDictionary<IPEndPoint, string>();
        if (remembered != null && IPAddress.TryParse(remembered.Ip, out var old) && Valid(old))
            candidates.TryAdd(new(old, remembered.Port), remembered.Protocol);
        void Record(IPAddress? remote, JsonElement info)
        {
            if (remote == null || !Valid(remote) || candidates.Count >= 32 || info.ValueKind != JsonValueKind.Object) return;
            if (info.TryGetProperty("protocol", out var scheme) && scheme.ToString() is not ("https" or "http")) return;
            int port = DefaultPort;
            if (info.TryGetProperty("port", out var n) && (!n.TryGetInt32(out port) || port is < 1 or > 65535)) return;
            candidates[new(remote, port)] = scheme.ToString() == "http" ? "http" : "https";
        }
        var activeServer = server;
        if (activeServer is { Running: true })
        {
            foreach (var kv in activeServer.RecentPeers())
                if (Valid(kv.Key.Address) && candidates.Count < 32)
                    candidates.TryAdd(kv.Key, kv.Value);
            Action<IPAddress, JsonElement> onPeer = (ip, info) => Record(ip, info);
            activeServer.PeerSeen += onPeer;
            try
            {
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    await activeServer.AnnounceAsync(ct);
                    await Task.Delay(2100, ct);
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
            finally { activeServer.PeerSeen -= onPeer; }
        }
        else
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(k =>
            {
                k.Limits.MaxRequestBodySize = 8192;
                k.Listen(lan.Ip, DefaultPort, o => o.UseHttps(https =>
                {
                    https.ServerCertificate = identity;
                    https.ClientCertificateMode = ClientCertificateMode.AllowCertificate;
                    https.AllowAnyClientCertificate();
                }));
            });
            await using var listener = builder.Build();
            listener.MapPost(Api + "register", (HttpContext ctx, JsonElement info) =>
            {
                Record(ctx.Connection.RemoteIpAddress, info);
                return Results.Json(Info());
            });
            try { await listener.StartAsync(ct); } catch (IOException) { /* UDP replies are still usable. */ }
            using var udp = new UdpClient(AddressFamily.InterNetwork);
            try
            {
                udp.Client.ExclusiveAddressUse = false;
                udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                udp.Client.Bind(new IPEndPoint(IPAddress.Any, DefaultPort));
                var group = IPAddress.Parse("224.0.0.167");
                udp.JoinMulticastGroup(group, lan.Ip);
                udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, lan.Ip.GetAddressBytes());
                var packet = JsonSerializer.SerializeToUtf8Bytes(Info(true));
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    await udp.SendAsync(packet, new IPEndPoint(group, DefaultPort), ct);
                    using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    wait.CancelAfter(2100);
                    try
                    {
                        while (true)
                        {
                            var reply = await udp.ReceiveAsync(wait.Token);
                            if (reply.Buffer.Length > 8192) continue;
                            try { using var doc = JsonDocument.Parse(reply.Buffer); Record(reply.RemoteEndPoint.Address, doc.RootElement); }
                            catch (Exception e) when (e is JsonException or InvalidOperationException) { }
                        }
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
                }
            }
            catch (SocketException) when (candidates.Count > 0) { }
            finally { await listener.StopAsync(CancellationToken.None); }
        }
        var result = new ConcurrentBag<Peer>();
        await Parallel.ForEachAsync(candidates.Keys, new ParallelOptions { MaxDegreeOfParallelism = 6, CancellationToken = ct }, async (end, token) =>
        {
            try { result.Add(await Register(end.Address.ToString(), end.Port, token, candidates[end])); }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidDataException or KeyNotFoundException or InvalidOperationException) { }
        });
        return result.DistinctBy(p => p.Fingerprint).OrderBy(p => p.Alias).ToArray();
    }

    sealed class VideoContent(Stream stream, Action<long> progress, CancellationToken ct) : HttpContent
    {
        protected override bool TryComputeLength(out long length) { length = stream.Length; return true; }
        protected override async Task SerializeToStreamAsync(Stream dest, TransportContext? context)
        {
            byte[] buffer = new byte[128 * 1024];
            int read;
            while ((read = await stream.ReadAsync(buffer, ct)) > 0)
            {
                await dest.WriteAsync(buffer.AsMemory(0, read), ct);
                progress(stream.Position);
            }
        }
    }
    static void Check(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;
        throw new IOException((int)response.StatusCode switch
        {
            401 => Loc.T("be.pinRequired"),
            403 => Loc.T("be.refused"),
            409 => Loc.T("be.busy"),
            429 => Loc.T("be.tooMany"),
            _ => Loc.T("be.httpError", (int)response.StatusCode)
        });
    }
    public async Task<Peer> Upload(Peer device, string name, Stream stream, string pin, Action<long> progress, CancellationToken ct)
    {
        var verified = await Verify(device, ct);
        using var client = Open(verified.Ip, verified.Port, verified.Fingerprint, null, verified.Protocol);
        string id = Guid.NewGuid().ToString("N");
        var files = new Dictionary<string, object> { [id] = new { id, fileName = name, size = stream.Length, fileType = "video/mp4" } };
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        wait.CancelAfter(TimeSpan.FromMinutes(2));
        var prepare = "prepare-upload" + (pin.Length > 0 ? "?pin=" + Uri.EscapeDataString(pin) : "");
        using var response = await client.PostAsJsonAsync(prepare, new { info = Info(false, "https", server?.Port ?? DefaultPort), files }, wait.Token);
        Check(response);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(wait.Token);
        if (!body.TryGetProperty("sessionId", out var sid) || string.IsNullOrEmpty(sid.GetString()) ||
            !body.GetProperty("files").TryGetProperty(id, out var token) || string.IsNullOrEmpty(token.GetString()))
            throw new IOException(Loc.T("be.notAccepted"));
        string session = Uri.EscapeDataString(sid.GetString()!);
        try
        {
            using var upload = CancellationTokenSource.CreateLinkedTokenSource(ct);
            upload.CancelAfter(TimeSpan.FromMinutes(60));
            using var content = new VideoContent(stream, progress, upload.Token);
            content.Headers.ContentType = new("application/octet-stream");
            progress(0);
            using var sent = await client.PostAsync($"upload?sessionId={session}&fileId={id}&token={Uri.EscapeDataString(token.GetString()!)}", content, upload.Token);
            Check(sent);
            if (stream.Position != stream.Length) throw new IOException(Loc.T("be.shortTransfer"));
            return verified;
        }
        catch
        {
            try
            {
                using var stop = new CancellationTokenSource(1800);
                using var cancel = await client.PostAsync("cancel?sessionId=" + session, null, stop.Token);
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { }
            throw;
        }
    }
    static string MimeType(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".mp4" or ".m4v" => "video/mp4",
        ".mov" => "video/quicktime",
        ".mkv" => "video/x-matroska",
        ".webm" => "video/webm",
        ".avi" => "video/x-msvideo",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".heic" => "image/heic",
        ".heif" => "image/heif",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        ".pdf" => "application/pdf",
        ".txt" or ".md" or ".csv" or ".json" => "text/plain",
        ".mp3" => "audio/mpeg",
        ".m4a" => "audio/mp4",
        ".wav" => "audio/wav",
        ".zip" => "application/zip",
        _ => "application/octet-stream"
    };

    public async Task<Peer> UploadBatch(
        Peer device,
        IReadOnlyList<SendFileItem> items,
        string pin,
        Action<int, int, string, int, double>? progress,
        CancellationToken ct)
    {
        if (items.Count == 0) throw new ArgumentException("No files to send.");
        var verified = await Verify(device, ct);
        using var client = Open(verified.Ip, verified.Port, verified.Fingerprint, null, verified.Protocol);
        var temps = new List<string>();
        var entries = new List<(string Id, SendFileItem Item)>(items.Count);
        var files = new Dictionary<string, object>(items.Count);
        try
        {
            foreach (var raw in items)
            {
                var item = raw;
                var fixedPath = ImageCompat.NormalizeForIosIfNeeded(raw.Path);
                if (fixedPath != null)
                {
                    temps.Add(fixedPath);
                    item = raw with { Path = fixedPath, Bytes = new FileInfo(fixedPath).Length };
                }
                string id = Guid.NewGuid().ToString("N");
                entries.Add((id, item));
                files[id] = new { id, fileName = item.Name, size = item.Bytes, fileType = MimeType(item.Name) };
            }
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
            wait.CancelAfter(TimeSpan.FromMinutes(2));
            var prepare = "prepare-upload" + (pin.Length > 0 ? "?pin=" + Uri.EscapeDataString(pin) : "");
            using var response = await client.PostAsJsonAsync(prepare, new { info = Info(false, "https", server?.Port ?? DefaultPort), files }, wait.Token);
            if (response.StatusCode == HttpStatusCode.NoContent) return verified;
            Check(response);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(wait.Token);
            if (!body.TryGetProperty("sessionId", out var sid) || string.IsNullOrEmpty(sid.GetString()) ||
                !body.TryGetProperty("files", out var acceptedFiles) || acceptedFiles.ValueKind != JsonValueKind.Object)
                throw new IOException(Loc.T("be.notAccepted"));

            var accepted = new List<(string Id, string Token, SendFileItem Item)>();
            foreach (var (id, item) in entries)
            {
                if (acceptedFiles.TryGetProperty(id, out var tokEl) && tokEl.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrEmpty(tokEl.GetString()))
                    accepted.Add((id, tokEl.GetString()!, item));
            }
            if (accepted.Count == 0) throw new IOException(Loc.T("be.notAccepted"));

            string session = Uri.EscapeDataString(sid.GetString()!);
            long totalBytes = accepted.Sum(x => x.Item.Bytes);
            long sentBefore = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            long lastReport = -250;
            try
            {
                using var upload = CancellationTokenSource.CreateLinkedTokenSource(ct);
                upload.CancelAfter(TimeSpan.FromMinutes(60));
                for (int i = 0; i < accepted.Count; i++)
                {
                    var (id, token, item) = accepted[i];
                    int index = i + 1;
                    await using var stream = new FileStream(item.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, true);
                    using var content = new VideoContent(stream, pos =>
                    {
                        long done = sentBefore + pos;
                        if (done < totalBytes && clock.ElapsedMilliseconds - lastReport < 200) return;
                        lastReport = clock.ElapsedMilliseconds;
                        double speed = done / Math.Max(0.01, clock.Elapsed.TotalSeconds);
                        int percent = totalBytes > 0 ? (int)Math.Clamp(100d * done / totalBytes, 0, 100) : 100;
                        progress?.Invoke(index, accepted.Count, item.Name, percent, Math.Round(speed / 1048576, 1));
                    }, upload.Token);
                    content.Headers.ContentType = new("application/octet-stream");
                    progress?.Invoke(index, accepted.Count, item.Name, totalBytes > 0 ? (int)Math.Clamp(100d * sentBefore / totalBytes, 0, 99) : 0, 0);
                    using var sent = await client.PostAsync($"upload?sessionId={session}&fileId={Uri.EscapeDataString(id)}&token={Uri.EscapeDataString(token)}", content, upload.Token);
                    Check(sent);
                    if (stream.Position != stream.Length) throw new IOException(Loc.T("be.shortTransfer"));
                    sentBefore += stream.Length;
                }
                return verified;
            }
            catch
            {
                try
                {
                    using var stop = new CancellationTokenSource(1800);
                    using var cancel = await client.PostAsync("cancel?sessionId=" + session, null, stop.Token);
                }
                catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { }
                throw;
            }
        }
        finally
        {
            foreach (var tmp in temps)
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (IOException) { }
        }
    }

    public void Dispose() => identity.Dispose();
}

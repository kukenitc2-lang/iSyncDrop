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
public sealed class LocalSendClient : IDisposable
{
    const string Api = "/api/localsend/v2/";
    const int DefaultPort = 53317;
    readonly X509Certificate2 identity;
    public string Fingerprint => identity.GetCertHashString(HashAlgorithmName.SHA256).ToLowerInvariant();
    internal X509Certificate2 Identity => identity;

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
    object Info(bool announce = false, string protocol = "https") => new
    {
        alias = "iSyncDrop HYDB",
        version = "2.0",
        deviceModel = "Windows",
        deviceType = "desktop",
        fingerprint = Fingerprint,
        port = DefaultPort,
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
        using var response = await client.PostAsJsonAsync("register", Info(false, scheme), timeout.Token);
        response.EnsureSuccessStatusCode();
        var data = await response.Content.ReadFromJsonAsync<JsonElement>(timeout.Token);
        string? alias = data.GetProperty("alias").GetString();
        if (scheme == "http") fp = data.GetProperty("fingerprint").GetString();
        if (string.IsNullOrWhiteSpace(alias) || alias.Length > 100 || string.IsNullOrEmpty(fp) || fp.Length > 256 || fp == Fingerprint)
            throw new InvalidDataException("Thông tin LocalSend không hợp lệ.");
        return new Peer(alias, ip, port, fp, scheme);
    }
    public async Task<Peer> Verify(Peer peer, CancellationToken ct)
    {
        if (!IPAddress.TryParse(peer.Ip, out var ip)) throw new IOException("Địa chỉ thiết bị không hợp lệ.");
        if (!IPAddress.IsLoopback(ip))
        {
            var lan = TailscaleHelper.CurrentLan();
            if (lan == null || !lan.Allows(lan.Ip, ip) || ip.Equals(lan.Ip))
                throw new IOException("Thiết bị không còn cùng mạng. Hãy tìm lại iPhone.");
        }
        var current = await Register(peer.Ip, peer.Port, ct, peer.Protocol);
        if (current.Fingerprint != peer.Fingerprint) throw new IOException("Thiết bị đã thay đổi. Hãy chọn lại iPhone.");
        return current;
    }

    public async Task<Peer[]> Discover(string? manual, Peer? remembered, CancellationToken ct)
    {
        var lan = TailscaleHelper.CurrentLan() ?? throw new IOException("Chưa có mạng LAN.");
        bool Valid(IPAddress ip) => lan.Allows(lan.Ip, ip) && !ip.Equals(lan.Ip);
        if (!string.IsNullOrWhiteSpace(manual))
        {
            if (!IPEndPoint.TryParse(manual.Trim(), out var end) || !Valid(end.Address))
                throw new ArgumentException("Nhập IPv4 cùng mạng với PC, ví dụ 192.168.1.10:53317.");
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
            401 => "LocalSend yêu cầu mã PIN hoặc PIN chưa đúng.",
            403 => "Thiết bị từ chối nhận video.",
            409 => "Thiết bị đang bận. Thử gửi lại sau.",
            429 => "Quá nhiều yêu cầu. Chờ trước khi thử lại.",
            _ => $"LocalSend trả về HTTP {(int)response.StatusCode}."
        });
    }
    public async Task Upload(Peer device, string name, Stream stream, string pin, Action<long> progress, CancellationToken ct)
    {
        await Verify(device, ct);
        using var client = Open(device.Ip, device.Port, device.Fingerprint, null, device.Protocol);
        string id = Guid.NewGuid().ToString("N");
        var files = new Dictionary<string, object> { [id] = new { id, fileName = name, size = stream.Length, fileType = "video/mp4" } };
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        wait.CancelAfter(TimeSpan.FromMinutes(2));
        var prepare = "prepare-upload" + (pin.Length > 0 ? "?pin=" + Uri.EscapeDataString(pin) : "");
        using var response = await client.PostAsJsonAsync(prepare, new { info = Info(false,device.Protocol), files }, wait.Token);
        Check(response);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(wait.Token);
        if (!body.TryGetProperty("sessionId", out var sid) || string.IsNullOrEmpty(sid.GetString()) ||
            !body.GetProperty("files").TryGetProperty(id, out var token) || string.IsNullOrEmpty(token.GetString()))
            throw new IOException("Thiết bị không nhận video này.");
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
            if (stream.Position != stream.Length) throw new IOException("Truyền chưa đủ dữ liệu.");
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
    public void Dispose() => identity.Dispose();
}

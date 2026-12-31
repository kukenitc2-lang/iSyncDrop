using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using iSyncDrop.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.Extensions.Logging;

namespace iSyncDrop.Services;

public enum IncomingDecision { Reject, AcceptOnce, AcceptAndTrust }
public sealed record TrustedPeer(string Alias, string Ip, int Port, string Fingerprint, string Protocol, DateTimeOffset TrustedAt);
public sealed record IncomingFileSummary(string Name, long Size);
public sealed record IncomingRequest(string Id, string SenderAlias, string RemoteIp, int SenderPort, string SenderProtocol, string? Fingerprint, int FileCount, long TotalBytes, IncomingFileSummary[] Files);

public sealed class LocalSendServer(
    LocalSendClient client,
    Func<AppConfig> getConfig,
    Func<TrustedPeer[]> getTrusted,
    Action<string, string> received,
    Func<IncomingRequest, CancellationToken, Task<IncomingDecision>>? confirmIncoming = null,
    Action<TrustedPeer>? onTrustPeer = null,
    Action<string>? warn = null)
{
    const string Api = "/api/localsend/v2/";
    const long MaxFileSize = 8L * 1024 * 1024 * 1024;
    const int MaxFilesPerSession = 200;
    const int MaxPinFailures = 5;
    static readonly TimeSpan PinLockWindow = TimeSpan.FromMinutes(5);
    static readonly TimeSpan ConfirmTimeout = TimeSpan.FromSeconds(60);
    static readonly TimeSpan SessionTtl = TimeSpan.FromHours(2);
    static readonly IPAddress MulticastGroup = IPAddress.Parse("224.0.0.167");

    sealed class IncomingFile(string fileName, long expectedSize, byte[] token)
    {
        public string FileName { get; } = fileName;
        public long ExpectedSize { get; } = expectedSize;
        public byte[] Token { get; } = token;
        public int State; // 0 = pending, 1 = uploading, 2 = done
    }

    sealed class ReceiveSession(IPAddress remoteIp, string senderAlias, Dictionary<string, IncomingFile> files)
    {
        public IPAddress RemoteIp { get; } = remoteIp;
        public string SenderAlias { get; } = senderAlias;
        public Dictionary<string, IncomingFile> Files { get; } = files;
        public DateTimeOffset Created { get; } = DateTimeOffset.UtcNow;
        public CancellationTokenSource Cancel { get; } = new();
    }

    readonly ConcurrentDictionary<string, ReceiveSession> sessions = new(StringComparer.Ordinal);
    readonly ConcurrentDictionary<IPEndPoint, (string Protocol, DateTimeOffset Seen)> recentPeers = new();
    readonly ConcurrentDictionary<string, (int Count, DateTimeOffset WindowStart)> pinFailures = new(StringComparer.Ordinal);
    readonly SemaphoreSlim confirmGate = new(1, 1);
    readonly object moveLock = new();
    readonly object multicastLock = new();
    WebApplication? app;
    CancellationTokenSource? multicastCts;
    Task? multicastTask;
    bool loopback;

    public bool Running => app != null;
    public int Port { get; private set; } = LocalSendClient.DefaultPort;
    public event Action<IPAddress, JsonElement>? PeerSeen;
    public event Action<object>? ReceiveProgress;

    public IReadOnlyDictionary<IPEndPoint, string> RecentPeers()
    {
        var cutoff = DateTimeOffset.UtcNow.AddMinutes(-5);
        var map = new Dictionary<IPEndPoint, string>();
        foreach (var kv in recentPeers)
        {
            if (kv.Value.Seen < cutoff) recentPeers.TryRemove(kv.Key, out _);
            else map[kv.Key] = kv.Value.Protocol;
        }
        return map;
    }

    static IPAddress? NormalizeIp(IPAddress? ip) => ip is { IsIPv4MappedToIPv6: true } ? ip.MapToIPv4() : ip;

    static bool AllowedRemote(IPAddress? ip)
    {
        var remote = NormalizeIp(ip);
        if (remote == null) return false;
        if (IPAddress.IsLoopback(remote)) return true;
        if (remote.AddressFamily != AddressFamily.InterNetwork) return false;
        if (Lan.Private(remote)) return true;
        return remote.GetAddressBytes() is [100, >= 64 and <= 127, _, _];
    }

    internal static string? SanitizeFileName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var normalized = raw.Replace('\\', '/');
        var segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || segments.Any(s => s is "." or "..")) return null;
        var leaf = segments[^1].Trim();
        if (string.IsNullOrEmpty(leaf) || leaf is "." or "..") return null;
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(leaf.Length);
        foreach (var ch in leaf) sb.Append(Array.IndexOf(invalid, ch) >= 0 ? '_' : ch);
        var clean = sb.ToString().Trim();
        if (string.IsNullOrEmpty(clean) || clean is "." or "..") return null;
        if (clean.Length > 200)
        {
            var ext = Path.GetExtension(clean);
            if (ext.Length > 20) ext = ext[..20];
            clean = clean[..(200 - ext.Length)] + ext;
        }
        return clean;
    }

    void RememberPeer(IPAddress? remote, JsonElement info)
    {
        var ip = NormalizeIp(remote);
        if (ip == null || info.ValueKind != JsonValueKind.Object) return;
        if (info.TryGetProperty("fingerprint", out var fp) && fp.ValueKind == JsonValueKind.String &&
            string.Equals(fp.GetString(), client.Fingerprint, StringComparison.OrdinalIgnoreCase))
            return;
        string proto = info.TryGetProperty("protocol", out var p) && p.ValueKind == JsonValueKind.String && p.GetString() == "http" ? "http" : "https";
        int peerPort = LocalSendClient.DefaultPort;
        if (info.TryGetProperty("port", out var portEl) && portEl.TryGetInt32(out var parsed) && parsed is >= 1 and <= 65535)
            peerPort = parsed;
        if (!IPAddress.IsLoopback(ip))
            recentPeers[new(ip, peerPort)] = (proto, DateTimeOffset.UtcNow);
        PeerSeen?.Invoke(ip, info);
    }

    void PruneSessions()
    {
        var cutoff = DateTimeOffset.UtcNow - SessionTtl;
        foreach (var kv in sessions)
        {
            if (kv.Value.Created < cutoff && sessions.TryRemove(kv.Key, out var expired))
            {
                try { expired.Cancel.Cancel(); } catch (ObjectDisposedException) { }
                expired.Cancel.Dispose();
            }
        }
    }

    int CheckPin(IPAddress remoteIp, string requiredPin, string providedPin)
    {
        if (string.IsNullOrEmpty(requiredPin)) return StatusCodes.Status200OK;
        var key = remoteIp.ToString();
        var now = DateTimeOffset.UtcNow;
        if (pinFailures.TryGetValue(key, out var rec))
        {
            if (now - rec.WindowStart > PinLockWindow) pinFailures.TryRemove(key, out _);
            else if (rec.Count >= MaxPinFailures) return StatusCodes.Status429TooManyRequests;
        }
        var expected = Encoding.UTF8.GetBytes(requiredPin);
        var actual = Encoding.UTF8.GetBytes(providedPin ?? "");
        if (actual.Length == expected.Length && CryptographicOperations.FixedTimeEquals(actual, expected))
        {
            pinFailures.TryRemove(key, out _);
            return StatusCodes.Status200OK;
        }
        pinFailures.AddOrUpdate(key, _ => (1, now), (_, prev) =>
            now - prev.WindowStart > PinLockWindow ? (1, now) : (prev.Count + 1, prev.WindowStart));
        return StatusCodes.Status401Unauthorized;
    }

    async Task<TrustedPeer?> VerifyTrustedSenderAsync(IPAddress remoteIp, JsonElement infoEl, CancellationToken ct)
    {
        if (infoEl.ValueKind != JsonValueKind.Object ||
            !infoEl.TryGetProperty("fingerprint", out var fpEl) || fpEl.ValueKind != JsonValueKind.String)
            return null;
        var fp = fpEl.GetString();
        if (string.IsNullOrWhiteSpace(fp)) return null;
        var trusted = getTrusted().FirstOrDefault(p => p.Fingerprint.Equals(fp, StringComparison.OrdinalIgnoreCase));
        if (trusted == null) return null;

        int peerPort = trusted.Port;
        if (infoEl.TryGetProperty("port", out var portEl) && portEl.TryGetInt32(out var parsed) && parsed is >= 1 and <= 65535)
            peerPort = parsed;
        string peerProto = infoEl.TryGetProperty("protocol", out var protoEl) && protoEl.ValueKind == JsonValueKind.String && protoEl.GetString() == "http"
            ? "http" : trusted.Protocol;

        // Verify cryptographically by calling back the sender's TLS certificate fingerprint on its LocalSend port.
        try
        {
            var verified = await client.Register(remoteIp.ToString(), peerPort, ct, peerProto);
            if (!verified.Fingerprint.Equals(trusted.Fingerprint, StringComparison.OrdinalIgnoreCase))
                return null;
            return trusted with { Alias = verified.Alias, Ip = remoteIp.ToString(), Port = peerPort, Protocol = verified.Protocol };
        }
        catch (Exception)
        {
            return null;
        }
    }

    async Task<TrustedPeer?> ResolvePeerForTrustAsync(IPAddress remoteIp, IncomingRequest req, CancellationToken ct)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            var verified = await client.Register(remoteIp.ToString(), req.SenderPort, timeout.Token, req.SenderProtocol);
            return new TrustedPeer(verified.Alias, remoteIp.ToString(), req.SenderPort, verified.Fingerprint, verified.Protocol, DateTimeOffset.UtcNow);
        }
        catch (Exception)
        {
            if (string.IsNullOrWhiteSpace(req.Fingerprint)) return null;
            return new TrustedPeer(req.SenderAlias, remoteIp.ToString(), req.SenderPort, req.Fingerprint, req.SenderProtocol, DateTimeOffset.UtcNow);
        }
    }

    public async Task<bool> StartAsync(int port = LocalSendClient.DefaultPort, bool loopbackOnly = false)
    {
        if (Running) return true;
        loopback = loopbackOnly;
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.Limits.MaxRequestBodySize = MaxFileSize;
            k.Limits.MinRequestBodyDataRate = null;
            k.Listen(loopbackOnly ? IPAddress.Loopback : IPAddress.Any, port, o => o.UseHttps(https =>
            {
                https.ServerCertificate = client.Identity;
                https.ClientCertificateMode = ClientCertificateMode.NoCertificate;
            }));
        });
        var web = builder.Build();
        web.Use(async (ctx, next) =>
        {
            if (!AllowedRemote(ctx.Connection.RemoteIpAddress))
            {
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            await next(ctx);
        });

        web.MapGet(Api + "info", () => Results.Json(client.Info(false, "https", Port)));

        web.MapPost(Api + "register", (HttpContext ctx, JsonElement info) =>
        {
            RememberPeer(ctx.Connection.RemoteIpAddress, info);
            return Results.Json(client.Info(false, "https", Port));
        });

        web.MapPost(Api + "prepare-upload", async (HttpContext ctx, JsonElement body) =>
        {
            PruneSessions();
            var cfg = getConfig();
            if (cfg.ReceiveMode == "off")
                return Results.StatusCode(StatusCodes.Status403Forbidden);

            var remoteIp = NormalizeIp(ctx.Connection.RemoteIpAddress);
            if (remoteIp == null || body.ValueKind != JsonValueKind.Object)
                return Results.BadRequest();

            int pinStatus = CheckPin(remoteIp, cfg.ReceivePin, ctx.Request.Query["pin"].ToString());
            if (pinStatus != StatusCodes.Status200OK)
                return Results.StatusCode(pinStatus);

            string senderAlias = "LocalSend";
            int senderPort = LocalSendClient.DefaultPort;
            string senderProto = "https";
            string? senderFp = null;
            JsonElement infoEl = default;
            if (body.TryGetProperty("info", out infoEl) && infoEl.ValueKind == JsonValueKind.Object)
            {
                if (infoEl.TryGetProperty("alias", out var aliasEl) && aliasEl.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(aliasEl.GetString()))
                    senderAlias = aliasEl.GetString()!.Trim();
                if (infoEl.TryGetProperty("port", out var portEl) && portEl.TryGetInt32(out var parsedPort) && parsedPort is >= 1 and <= 65535)
                    senderPort = parsedPort;
                if (infoEl.TryGetProperty("protocol", out var protoEl) && protoEl.ValueKind == JsonValueKind.String && protoEl.GetString() == "http")
                    senderProto = "http";
                if (infoEl.TryGetProperty("fingerprint", out var fpEl) && fpEl.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(fpEl.GetString()))
                    senderFp = fpEl.GetString()!.Trim();
                RememberPeer(remoteIp, infoEl);
            }
            if (!body.TryGetProperty("files", out var filesEl) || filesEl.ValueKind != JsonValueKind.Object)
                return Results.BadRequest();

            var incoming = new Dictionary<string, IncomingFile>(StringComparer.Ordinal);
            var tokens = new Dictionary<string, string>(StringComparer.Ordinal);
            var summaries = new List<IncomingFileSummary>();
            long totalBytes = 0;
            foreach (var prop in filesEl.EnumerateObject())
            {
                if (incoming.Count >= MaxFilesPerSession) return Results.BadRequest();
                if (prop.Value.ValueKind != JsonValueKind.Object) return Results.BadRequest();
                string? rawName = prop.Value.TryGetProperty("fileName", out var nameEl) && nameEl.ValueKind == JsonValueKind.String
                    ? nameEl.GetString() : null;
                var safeName = SanitizeFileName(rawName);
                if (safeName == null) return Results.BadRequest();
                long size = 0;
                if (prop.Value.TryGetProperty("size", out var sizeEl) && sizeEl.ValueKind == JsonValueKind.Number)
                {
                    if (!sizeEl.TryGetInt64(out size) || size < 0 || size > MaxFileSize)
                        return Results.BadRequest();
                }
                var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
                incoming[prop.Name] = new IncomingFile(safeName, size, Encoding.UTF8.GetBytes(token));
                tokens[prop.Name] = token;
                summaries.Add(new IncomingFileSummary(safeName, size));
                totalBytes += size;
            }

            if (incoming.Count == 0) return Results.StatusCode(StatusCodes.Status204NoContent);

            if (cfg.ReceiveMode is "ask" or "trusted")
            {
                var verifiedTrusted = await VerifyTrustedSenderAsync(remoteIp, infoEl, ctx.RequestAborted);
                if (verifiedTrusted != null)
                {
                    // Refresh trusted peer's latest IP/alias and auto-accept without prompting again.
                    onTrustPeer?.Invoke(verifiedTrusted with { TrustedAt = DateTimeOffset.UtcNow });
                }
                else if (cfg.ReceiveMode == "trusted")
                {
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                }
                else if (confirmIncoming != null)
                {
                    if (!confirmGate.Wait(0))
                        return Results.StatusCode(StatusCodes.Status409Conflict);
                    try
                    {
                        using var wait = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
                        wait.CancelAfter(ConfirmTimeout);
                        var req = new IncomingRequest(Guid.NewGuid().ToString("N"), senderAlias, remoteIp.ToString(),
                            senderPort, senderProto, senderFp, summaries.Count, totalBytes, summaries.Take(10).ToArray());
                        var decision = await confirmIncoming(req, wait.Token);
                        if (decision == IncomingDecision.Reject)
                            return Results.StatusCode(StatusCodes.Status403Forbidden);
                        if (decision == IncomingDecision.AcceptAndTrust)
                        {
                            var trustedPeer = await ResolvePeerForTrustAsync(remoteIp, req, ctx.RequestAborted);
                            if (trustedPeer != null) onTrustPeer?.Invoke(trustedPeer);
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        return Results.StatusCode(StatusCodes.Status403Forbidden);
                    }
                    finally { confirmGate.Release(); }
                }
            }

            string sessionId = Guid.NewGuid().ToString("N");
            sessions[sessionId] = new ReceiveSession(remoteIp, senderAlias, incoming);
            return Results.Json(new { sessionId, files = tokens });
        });

        web.MapPost(Api + "upload", async (HttpContext ctx) =>
        {
            var remoteIp = NormalizeIp(ctx.Connection.RemoteIpAddress);
            var sessionId = ctx.Request.Query["sessionId"].ToString();
            var fileId = ctx.Request.Query["fileId"].ToString();
            var token = ctx.Request.Query["token"].ToString();
            if (remoteIp == null || string.IsNullOrEmpty(sessionId) || string.IsNullOrEmpty(fileId) || string.IsNullOrEmpty(token))
                return Results.BadRequest();
            if (!sessions.TryGetValue(sessionId, out var session) || !session.RemoteIp.Equals(remoteIp))
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (!session.Files.TryGetValue(fileId, out var entry))
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            var tokenBytes = Encoding.UTF8.GetBytes(token);
            if (tokenBytes.Length != entry.Token.Length || !CryptographicOperations.FixedTimeEquals(tokenBytes, entry.Token))
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (Interlocked.CompareExchange(ref entry.State, 1, 0) != 0)
                return Results.StatusCode(StatusCodes.Status409Conflict);

            var inbox = getConfig().Inbox;
            Directory.CreateDirectory(inbox);
            string temp = Path.Combine(inbox, Guid.NewGuid().ToString("N") + ".part");
            string transferId = sessionId + ":" + fileId;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            long lastReport = 0;
            void ReportProgress(long bytes, bool done)
            {
                double speed = bytes / Math.Max(0.01, clock.Elapsed.TotalSeconds);
                int percent = done ? 100 : entry.ExpectedSize > 0 ? (int)Math.Clamp(100d * bytes / entry.ExpectedSize, 0, 99) : 0;
                ReceiveProgress?.Invoke(new
                {
                    type = "receive_progress",
                    id = transferId,
                    name = entry.FileName,
                    sender = session.SenderAlias,
                    bytes,
                    total = entry.ExpectedSize,
                    percent,
                    mbps = Math.Round(speed / 1048576, 1),
                    done
                });
            }
            try
            {
                ReportProgress(0, false);
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted, session.Cancel.Token);
                long written = 0;
                await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, true))
                {
                    byte[] buffer = new byte[128 * 1024];
                    int read;
                    while ((read = await ctx.Request.Body.ReadAsync(buffer, linked.Token)) > 0)
                    {
                        written += read;
                        if (written > MaxFileSize)
                            return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                        await output.WriteAsync(buffer.AsMemory(0, read), linked.Token);
                        if (clock.ElapsedMilliseconds - lastReport >= 250)
                        {
                            lastReport = clock.ElapsedMilliseconds;
                            ReportProgress(written, false);
                        }
                    }
                }
                if (entry.ExpectedSize > 0 && written == 0)
                    return Results.BadRequest();

                string dest;
                lock (moveLock)
                {
                    dest = Path.Combine(inbox, entry.FileName);
                    if (File.Exists(dest))
                        dest = Path.Combine(inbox, $"{Guid.NewGuid():N}_{entry.FileName}");
                    File.Move(temp, dest);
                }

                Volatile.Write(ref entry.State, 2);
                if (session.Files.Values.All(f => Volatile.Read(ref f.State) == 2) && sessions.TryRemove(sessionId, out var done))
                    done.Cancel.Dispose();

                ReportProgress(written, true);
                received(Path.GetFileName(dest), session.SenderAlias);
                return Results.Ok();
            }
            catch (OperationCanceledException)
            {
                ReportProgress(0, true);
                Interlocked.CompareExchange(ref entry.State, 0, 1);
                return Results.StatusCode(499);
            }
            catch
            {
                ReportProgress(0, true);
                Interlocked.CompareExchange(ref entry.State, 0, 1);
                throw;
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { }
            }
        });

        web.MapPost(Api + "cancel", (HttpContext ctx) =>
        {
            var remoteIp = NormalizeIp(ctx.Connection.RemoteIpAddress);
            var sessionId = ctx.Request.Query["sessionId"].ToString();
            if (remoteIp != null && !string.IsNullOrEmpty(sessionId) &&
                sessions.TryGetValue(sessionId, out var session) && session.RemoteIp.Equals(remoteIp) &&
                sessions.TryRemove(sessionId, out var removed))
            {
                try { removed.Cancel.Cancel(); } catch (ObjectDisposedException) { }
                removed.Cancel.Dispose();
            }
            return Results.Ok();
        });

        try
        {
            await web.StartAsync();
            Port = new Uri(web.Urls.First()).Port;
            app = web;
            client.AttachServer(this);
            if (!loopbackOnly) StartMulticast();
            return true;
        }
        catch (Exception ex) when (ex is IOException or SocketException)
        {
            await web.DisposeAsync();
            warn?.Invoke(ex.Message);
            return false;
        }
        catch
        {
            await web.DisposeAsync();
            throw;
        }
    }

    public void RefreshNetwork()
    {
        if (!Running || loopback) return;
        StartMulticast();
    }

    public async Task AnnounceAsync(CancellationToken ct = default)
    {
        if (!Running || loopback) return;
        var lan = TailscaleHelper.CurrentLan();
        if (lan == null) return;
        try
        {
            using var sender = new UdpClient(AddressFamily.InterNetwork);
            sender.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, lan.Ip.GetAddressBytes());
            var packet = JsonSerializer.SerializeToUtf8Bytes(client.Info(true, "https", Port));
            await sender.SendAsync(packet, new IPEndPoint(MulticastGroup, LocalSendClient.DefaultPort), ct);
        }
        catch (SocketException) { }
    }

    void StartMulticast()
    {
        CancellationTokenSource next;
        lock (multicastLock)
        {
            var prev = multicastCts;
            next = new CancellationTokenSource();
            multicastCts = next;
            if (prev != null)
            {
                try { prev.Cancel(); } catch (ObjectDisposedException) { }
                prev.Dispose();
            }
            multicastTask = Task.Run(() => MulticastLoopAsync(next.Token));
        }
    }

    async Task MulticastLoopAsync(CancellationToken ct)
    {
        Lan? lan = null;
        for (int wait = 0; wait < 10 && !ct.IsCancellationRequested; wait++)
        {
            lan = TailscaleHelper.CurrentLan();
            if (lan != null) break;
            try { await Task.Delay(3000, ct); } catch (OperationCanceledException) { return; }
        }
        if (lan == null) return;
        using var udp = new UdpClient(AddressFamily.InterNetwork);
        try
        {
            udp.Client.ExclusiveAddressUse = false;
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, LocalSendClient.DefaultPort));
            udp.JoinMulticastGroup(MulticastGroup, lan.Ip);
            udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, lan.Ip.GetAddressBytes());

            // Announce presence so already-open LocalSend apps on iPhone see iSyncDrop immediately.
            var announcePacket = JsonSerializer.SerializeToUtf8Bytes(client.Info(true, "https", Port));
            await udp.SendAsync(announcePacket, new IPEndPoint(MulticastGroup, LocalSendClient.DefaultPort), ct);

            while (!ct.IsCancellationRequested)
            {
                var packet = await udp.ReceiveAsync(ct);
                if (packet.Buffer.Length > 8192) continue;
                var remoteIp = NormalizeIp(packet.RemoteEndPoint.Address);
                if (remoteIp == null || remoteIp.Equals(lan.Ip) || !lan.Allows(lan.Ip, remoteIp)) continue;
                try
                {
                    using var doc = JsonDocument.Parse(packet.Buffer);
                    var root = doc.RootElement;
                    if (root.ValueKind != JsonValueKind.Object) continue;
                    if (root.TryGetProperty("fingerprint", out var fp) && fp.ValueKind == JsonValueKind.String &&
                        string.Equals(fp.GetString(), client.Fingerprint, StringComparison.OrdinalIgnoreCase))
                        continue;

                    RememberPeer(remoteIp, root);

                    bool isAnnounce = root.TryGetProperty("announce", out var ann) && ann.ValueKind == JsonValueKind.True ||
                                      root.TryGetProperty("announcement", out var annOld) && annOld.ValueKind == JsonValueKind.True;
                    if (!isAnnounce) continue;

                    string peerProto = root.TryGetProperty("protocol", out var p) && p.ValueKind == JsonValueKind.String && p.GetString() == "http"
                        ? "http" : "https";
                    int peerPort = LocalSendClient.DefaultPort;
                    if (root.TryGetProperty("port", out var portEl) && portEl.TryGetInt32(out var parsed) && parsed is >= 1 and <= 65535)
                        peerPort = parsed;

                    _ = RespondToAnnounceAsync(remoteIp, peerPort, peerProto, lan.Ip, ct);
                }
                catch (Exception e) when (e is JsonException or InvalidOperationException) { }
            }
        }
        catch (OperationCanceledException) { }
        catch (SocketException) { }
    }

    async Task RespondToAnnounceAsync(IPAddress remoteIp, int peerPort, string peerProto, IPAddress lanIp, CancellationToken ct)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            await client.Register(remoteIp.ToString(), peerPort, timeout.Token, peerProto);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            try
            {
                using var replyUdp = new UdpClient(AddressFamily.InterNetwork);
                replyUdp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, lanIp.GetAddressBytes());
                var reply = JsonSerializer.SerializeToUtf8Bytes(client.Info(false, "https", Port));
                await replyUdp.SendAsync(reply, new IPEndPoint(MulticastGroup, LocalSendClient.DefaultPort), ct);
            }
            catch (Exception) { }
        }
    }

    public async Task StopAsync()
    {
        client.DetachServer(this);
        Task? pendingMulticast = null;
        lock (multicastLock)
        {
            if (multicastCts != null)
            {
                try { multicastCts.Cancel(); } catch (ObjectDisposedException) { }
                multicastCts.Dispose();
                multicastCts = null;
            }
            pendingMulticast = multicastTask;
            multicastTask = null;
        }
        foreach (var kv in sessions)
        {
            if (sessions.TryRemove(kv.Key, out var session))
            {
                try { session.Cancel.Cancel(); } catch (ObjectDisposedException) { }
                session.Cancel.Dispose();
            }
        }
        if (pendingMulticast != null)
        {
            try { await pendingMulticast.WaitAsync(TimeSpan.FromSeconds(2)); } catch (Exception) { }
        }
        var current = app;
        app = null;
        if (current != null)
        {
            await current.StopAsync();
            await current.DisposeAsync();
        }
    }
}

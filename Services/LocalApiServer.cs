using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using iSyncDrop.Models;
using System.Security.Cryptography;
using System.Text;

namespace iSyncDrop.Services;

public sealed class LocalApiServer(Action<string> consumed, Action<string> uploaded, Action<string> warn)
{
    WebApplication? app;
    public bool Running => app != null;
    public event Action<string,string>? Archived;
    volatile Lan? quick;
    public Lan? Quick => quick;
    public void DisableQuick() => quick = null;
    public void EnableQuick(Lan lan)
    {
        if (!Running || lan != TailscaleHelper.CurrentLan())
            throw new InvalidOperationException("Mạng đã thay đổi. Kiểm tra lại địa chỉ LAN.");
        quick = lan;
    }

    internal static bool QuickRequest(HttpContext ctx, Lan? lan)
    {
        if (lan == null || !lan.Allows(ctx.Connection.LocalIpAddress, ctx.Connection.RemoteIpAddress)) return false;
        var req = ctx.Request;
        var host = req.Host.Host;
        if (host != lan.Ip.ToString() && !host.Equals(Environment.MachineName + ".local", StringComparison.OrdinalIgnoreCase)) return false;
        if (req.Headers.TryGetValue("Origin", out var origin) && origin.ToString() != "http://" + req.Host.Value) return false;
        return !req.Headers.TryGetValue("Sec-Fetch-Site", out var site) || site.ToString() is "none" or "same-origin";
    }
    const long Limit = 8L * 1024 * 1024 * 1024;

    public async Task StartAsync(AppConfig config, bool loopbackOnly = false)
    {
        if (Running) return;
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(o =>
        {
            o.Limits.MaxRequestBodySize = Limit;
            o.Listen(loopbackOnly ? System.Net.IPAddress.Loopback : System.Net.IPAddress.Any, config.Port);
        });
        builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = Limit);
        var web = builder.Build();
        var key = Encoding.UTF8.GetBytes(config.SecretKey);
        web.Use(async (ctx, next) =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            ctx.Response.Headers["X-Frame-Options"] = "DENY";
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            if (ctx.Request.Path != "/api/ping" && !CryptographicOperations.FixedTimeEquals(key,
                Encoding.UTF8.GetBytes(ctx.Request.Headers["X-Secret-Key"].ToString())))
            {
                if (!QuickRequest(ctx, quick)) { ctx.Response.StatusCode = 401; return; }
                ctx.Items["quick"] = true;
            }
            await next(ctx);
        });
        web.MapGet("/", () => Results.File(WebAssets.PhonePage, "text/html; charset=utf-8"));
        FileInfo[] Files() => new DirectoryInfo(config.Outbox).EnumerateFiles("*.mp4")
            .Where(f => !f.Attributes.HasFlag(FileAttributes.ReparsePoint))
            .OrderByDescending(f => f.LastWriteTimeUtc).ToArray();
        web.MapGet("/api/ping", () => new { status = "OK", app = "iSyncDrop", pendingFiles = Files().Length });
        static string Version(FileInfo f) => $"{f.LastWriteTimeUtc.Ticks:x}-{f.Length:x}";
        string DoneUrl(FileInfo f) => "/api/saved/" + Uri.EscapeDataString(f.Name) + "?version=" + Version(f);
        web.MapGet("/api/list", () => Files().Select(f => new
        {
            fileName = f.Name,
            sizeMB = Math.Round(f.Length / 1048576d, 2),
            createdAt = f.CreationTimeUtc,
            downloadUrl = "/api/file/" + Uri.EscapeDataString(f.Name),
            savedUrl = DoneUrl(f),
            bytes = f.Length
        }));
        object archiveLock = new();
        void Archive(FileInfo file)
        {
            lock (archiveLock)
            {
                string dest = Path.Combine(config.Done, file.Name);
                if (File.Exists(dest)) dest = Path.Combine(config.Done, $"{Guid.NewGuid():N}_{file.Name}");
                File.Move(file.FullName, dest);
                consumed(file.FullName);
                Archived?.Invoke(file.FullName,dest);
            }
        }
        IResult Saved(string fileName, string version)
        {
            if (!ValidName(fileName)) return Results.BadRequest();
            lock (archiveLock)
            {
                var file = Files().FirstOrDefault(f => f.Name == fileName);
                if (file == null) return Results.NotFound();
                if (version != Version(file)) return Results.Conflict();
                Archive(file);
                return Results.Ok(new { saved = true });
            }
        }
        web.MapPost("/api/saved/{fileName}", Saved);
        IResult Download(HttpContext ctx, FileInfo? file, bool? consume)
        {
            if (file == null) return Results.NotFound();
            var aborted = ctx.RequestAborted;
            long length = file.Length;
            if (consume == true)
                ctx.Response.OnCompleted(() =>
                {
                    var response = ctx.Response;
                    if (!aborted.IsCancellationRequested && response.StatusCode is 200 or 206 && response.ContentLength == length)
                    {
                        try
                        {
                            Archive(file);
                        }
                        catch (Exception ex) { warn(ex.Message); }
                    }
                    return Task.CompletedTask;
                });
            return Results.File(file.FullName, "video/mp4", file.Name, enableRangeProcessing: true);
        }
        web.MapGet("/api/latest", (HttpContext ctx, bool? consume) => Download(ctx, Files().FirstOrDefault(), consume));
        web.MapGet("/api/file/{fileName}", (HttpContext ctx, string fileName, bool? consume) =>
            !ValidName(fileName) ? Results.BadRequest() : Download(ctx, Files().FirstOrDefault(f => f.Name.Equals(fileName, StringComparison.OrdinalIgnoreCase)), consume));
        web.MapPost("/api/upload", (HttpRequest req, CancellationToken ct) => UploadAsync(req, config.Inbox, ct));
        try { await web.StartAsync(); app = web; }
        catch { await web.DisposeAsync(); throw; }
    }
    static bool ValidName(string name) => !string.IsNullOrWhiteSpace(name) && name == Path.GetFileName(name)
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name is not "." and not "..";
    async Task<IResult> UploadAsync(HttpRequest req, string inbox, CancellationToken ct)
    {
        IFormFile? file = null;
        if (req.HasFormContentType)
        {
            var form = await req.ReadFormAsync(ct);
            if (form.Files.Count != 1) return Results.BadRequest("Gửi từng tệp.");
            file = form.Files[0];
        }
        string name = file?.FileName ?? Uri.UnescapeDataString(req.Headers["X-File-Name"].ToString());
        if (!ValidName(name) || name.Length > 200) return Results.BadRequest("Tên tệp không hợp lệ.");
        if (req.HttpContext.Items.ContainsKey("quick") && !JobQueueManager.Supported(name) &&
            Path.GetExtension(name).ToLowerInvariant() is not (".jpg" or ".jpeg" or ".png" or ".heic" or ".webp" or ".gif" or ".m4v"))
            return Results.BadRequest("Kết nối nhanh chỉ nhận ảnh và video.");
        string temp = Path.Combine(inbox, Guid.NewGuid() + ".part");
        try
        {
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            {
                if (file != null) await file.CopyToAsync(output, ct);
                else await req.Body.CopyToAsync(output, ct);
                if (output.Length == 0) return Results.BadRequest();
            }
            string dest = Path.Combine(inbox, name);
            if (File.Exists(dest)) dest = Path.Combine(inbox, $"{Guid.NewGuid():N}_{name}");
            File.Move(temp, dest);
            uploaded(Path.GetFileName(dest));
            return Results.Ok(new { fileName = Path.GetFileName(dest) });
        }
        finally { File.Delete(temp); }
    }
    public async Task StopAsync()
    {
        DisableQuick();
        if (app == null) return;
        var current = app;
        app = null;
        await current.StopAsync();
        await current.DisposeAsync();
    }
}

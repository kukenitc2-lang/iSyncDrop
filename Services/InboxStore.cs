using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace iSyncDrop.Services;

public sealed record InboxMeta(string? Sender, string? Via, DateTimeOffset ReceivedAt);

public sealed record InboxItem(
    string Id,
    string Name,
    string Path,
    long Bytes,
    DateTime Modified,
    string Kind,
    string? Sender,
    string? Via,
    bool PreviewImage,
    bool Thumb,
    bool CanConvert);

public sealed class InboxStore : IAsyncDisposable
{
    static readonly HashSet<string> BrowserImageExts = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp" };
    static readonly HashSet<string> AllImageExts = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp", ".heic", ".heif", ".avif", ".tif", ".tiff" };
    static readonly HashSet<string> TextExts = new(StringComparer.OrdinalIgnoreCase)
        { ".txt", ".md", ".json", ".csv", ".log", ".xml", ".html" };

    readonly object gate = new();
    readonly string metaPath;
    readonly string trustedPath;
    readonly string thumbsDir;
    readonly Dictionary<string, InboxMeta> metadata = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, TrustedPeer> trusted = new(StringComparer.OrdinalIgnoreCase);
    readonly Channel<(string Id, string FullPath)> thumbQueue = Channel.CreateUnbounded<(string, string)>();
    readonly CancellationTokenSource stop = new();
    readonly Task thumbWorker;

    public event Action? Changed;

    public InboxStore(string libraryRoot, string thumbsDir)
    {
        Directory.CreateDirectory(libraryRoot);
        Directory.CreateDirectory(thumbsDir);
        this.thumbsDir = thumbsDir;
        metaPath = Path.Combine(libraryRoot, "inbox.json");
        trustedPath = Path.Combine(libraryRoot, "trusted.json");
        LoadMeta();
        LoadTrusted();
        thumbWorker = Task.Run(GenerateThumbsAsync);
    }

    static string FileId(string name, long bytes, DateTime modifiedUtc)
    {
        var raw = $"{name.ToLowerInvariant()}|{bytes}|{modifiedUtc.Ticks}";
        return "inbox_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)))[..16].ToLowerInvariant();
    }

    string ThumbPath(string id) => Path.Combine(thumbsDir, id + ".jpg");

    void LoadMeta()
    {
        if (!File.Exists(metaPath)) return;
        try
        {
            var loaded = JsonSerializer.Deserialize<Dictionary<string, InboxMeta>>(File.ReadAllText(metaPath));
            if (loaded == null) return;
            foreach (var kv in loaded) metadata[kv.Key] = kv.Value;
        }
        catch (Exception ex) when (ex is IOException or JsonException) { }
    }

    void SaveMeta()
    {
        try
        {
            var tmp = metaPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(metadata));
            File.Move(tmp, metaPath, true);
        }
        catch (IOException) { }
    }

    void LoadTrusted()
    {
        if (!File.Exists(trustedPath)) return;
        try
        {
            var loaded = JsonSerializer.Deserialize<TrustedPeer[]>(File.ReadAllText(trustedPath));
            if (loaded == null) return;
            foreach (var p in loaded)
                if (!string.IsNullOrWhiteSpace(p.Fingerprint)) trusted[p.Fingerprint] = p;
        }
        catch (Exception ex) when (ex is IOException or JsonException) { }
    }

    void SaveTrusted()
    {
        try
        {
            var tmp = trustedPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(trusted.Values.OrderByDescending(p => p.TrustedAt).ToArray()));
            File.Move(tmp, trustedPath, true);
        }
        catch (IOException) { }
    }

    public TrustedPeer[] Trusted
    {
        get { lock (gate) return trusted.Values.OrderByDescending(p => p.TrustedAt).ToArray(); }
    }

    public void Trust(TrustedPeer peer)
    {
        if (string.IsNullOrWhiteSpace(peer.Fingerprint)) return;
        lock (gate)
        {
            trusted[peer.Fingerprint] = peer;
            SaveTrusted();
        }
    }

    public bool Untrust(string fingerprint)
    {
        if (string.IsNullOrWhiteSpace(fingerprint)) return false;
        lock (gate)
        {
            if (!trusted.Remove(fingerprint)) return false;
            SaveTrusted();
            return true;
        }
    }

    public void Record(string fileName, string? sender, string via)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return;
        lock (gate)
        {
            metadata[fileName] = new InboxMeta(string.IsNullOrWhiteSpace(sender) ? null : sender.Trim(), via, DateTimeOffset.UtcNow);
            SaveMeta();
        }
    }

    public InboxItem[] Scan(string inboxDir)
    {
        if (!Directory.Exists(inboxDir)) return [];
        var result = new List<InboxItem>();
        var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool metaPruned = false;

        foreach (var file in new DirectoryInfo(inboxDir).EnumerateFiles())
        {
            try
            {
                if (!file.Exists || file.Attributes.HasFlag(FileAttributes.ReparsePoint) || file.Attributes.HasFlag(FileAttributes.Hidden))
                    continue;
                if (file.Extension.Equals(".part", StringComparison.OrdinalIgnoreCase))
                    continue;

                present.Add(file.Name);
                string ext = file.Extension;
                bool isVideo = JobQueueManager.Supported(file.Name);
                bool isBrowserImage = BrowserImageExts.Contains(ext);
                string kind = isVideo ? "video"
                    : AllImageExts.Contains(ext) ? "image"
                    : TextExts.Contains(ext) ? "text"
                    : "file";

                InboxMeta? meta;
                lock (gate) metadata.TryGetValue(file.Name, out meta);

                var id = FileId(file.Name, file.Length, file.LastWriteTimeUtc);
                bool hasThumb = isVideo && File.Exists(ThumbPath(id));
                if (isVideo && !hasThumb && file.Length > 0 && FfmpegService.ToolsAvailable)
                    thumbQueue.Writer.TryWrite((id, file.FullName));

                result.Add(new InboxItem(
                    id,
                    file.Name,
                    file.FullName,
                    file.Length,
                    file.LastWriteTimeUtc,
                    kind,
                    meta?.Sender,
                    meta?.Via,
                    isBrowserImage,
                    hasThumb,
                    isVideo));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        lock (gate)
        {
            foreach (var key in metadata.Keys.Where(k => !present.Contains(k)).ToArray())
            {
                metadata.Remove(key);
                metaPruned = true;
            }
            if (metaPruned) SaveMeta();
        }

        return result.OrderByDescending(x => x.Modified).ToArray();
    }

    public static string? Resolve(string inboxDir, string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || fileName != Path.GetFileName(fileName) ||
            fileName is "." or ".." || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return null;
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(inboxDir)) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(inboxDir, fileName));
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full : null;
    }

    public bool Delete(string inboxDir, string fileName)
    {
        var full = Resolve(inboxDir, fileName);
        if (full == null || !File.Exists(full)) return false;
        var info = new FileInfo(full);
        var id = FileId(info.Name, info.Length, info.LastWriteTimeUtc);
        File.Delete(full);
        try { var thumb = ThumbPath(id); if (File.Exists(thumb)) File.Delete(thumb); } catch (IOException) { }
        lock (gate)
        {
            if (metadata.Remove(fileName)) SaveMeta();
        }
        return true;
    }

    async Task GenerateThumbsAsync()
    {
        var attempted = new HashSet<string>(StringComparer.Ordinal);
        await foreach (var (id, fullPath) in thumbQueue.Reader.ReadAllAsync())
        {
            if (stop.IsCancellationRequested) return;
            if (!attempted.Add(id) || File.Exists(ThumbPath(id)) || !File.Exists(fullPath)) continue;
            var tmp = ThumbPath(id) + ".tmp.jpg";
            try
            {
                await FfmpegService.Run("ffmpeg", [
                    "-nostdin", "-v", "error", "-y", "-ss", "0.5",
                    "-i", fullPath, "-frames:v", "1",
                    "-vf", "scale=480:360:force_original_aspect_ratio=decrease",
                    "-q:v", "4", tmp
                ], stop.Token);
                if (File.Exists(tmp) && new FileInfo(tmp).Length > 0)
                {
                    File.Move(tmp, ThumbPath(id), true);
                    Changed?.Invoke();
                }
            }
            catch (OperationCanceledException) { return; }
            catch (Exception) { }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch (IOException) { } }
        }
    }

    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        thumbQueue.Writer.TryComplete();
        await thumbWorker;
        stop.Dispose();
    }
}

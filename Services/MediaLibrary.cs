using Microsoft.Data.Sqlite;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using iSyncDrop.Models;

namespace iSyncDrop.Services;

public record Receipt(string Device, string Fingerprint, DateTimeOffset Time);
public record Media(string Id, string Path, string Name, long Bytes, DateTime Modified, bool Archived,
    string State, string? Message, Receipt[] History, double Duration = 0, string? Resolution = null, bool Thumb = false)
{
    public bool Missing
    {
        get
        {
            try
            {
                var current = new FileInfo(Path);
                return !current.Exists || current.Length != Bytes || current.LastWriteTimeUtc != Modified;
            }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return true; }
        }
    }
    public static Media From(FileInfo file, bool archived) => new(Guid.NewGuid().ToString("N"), file.FullName,
        Regex.Replace(file.Name, @"_[a-f0-9]{32}\.mp4$", ".mp4", RegexOptions.IgnoreCase), file.Length, file.LastWriteTimeUtc, archived,
        archived ? "archived" : "ready", null, []);
}

public sealed class MediaLibrary : IAsyncDisposable
{
    readonly object gate = new();
    readonly SqliteConnection db;
    readonly Dictionary<string, Media> items = new();
    readonly Dictionary<string, Peer> known = new(StringComparer.OrdinalIgnoreCase);
    readonly Channel<string> previews = Channel.CreateUnbounded<string>();
    readonly Channel<(string Id, Peer Peer, string Pin, CancellationTokenSource Cancel)> transfers = Channel.CreateUnbounded<(string, Peer, string, CancellationTokenSource)>();
    readonly Dictionary<string, CancellationTokenSource> active = new();
    readonly CancellationTokenSource stop = new();
    readonly Task generator, sender;
    readonly LocalSendClient client;
    AppConfig config;
    public string Thumbs { get; }
    public Peer? Selected { get; private set; }
    public bool Auto { get; private set; }
    public event Action<Media>? Changed;
    public event Action<string, string>? Delivered;
    public event Action<object>? Progress;
    public event Action<string>? Warning;
    public Media[] All { get { lock (gate) return items.Values.OrderByDescending(x => x.History.LastOrDefault()?.Time.UtcDateTime ?? x.Modified).ToArray(); } }
    public Media Get(string id) { lock (gate) return items[id]; }
    public Peer[] Known { get { lock (gate) return known.Values.OrderByDescending(x => x.Seen ?? DateTimeOffset.MinValue).ToArray(); } }
    public Peer? SelectedPeer { get { lock (gate) return Selected; } }

    public MediaLibrary(string root, AppConfig initial, LocalSendClient network)
    {
        config = initial; client = network;
        Thumbs = Directory.CreateDirectory(Path.Combine(root, "Previews")).FullName;
        db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(root, "library.db"), Pooling = false }.ToString());
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "CREATE TABLE IF NOT EXISTS library(id TEXT PRIMARY KEY, data TEXT NOT NULL)";
        cmd.ExecuteNonQuery();
        cmd.CommandText = "SELECT id,data FROM library";
        using (var rows = cmd.ExecuteReader())
            while (rows.Read())
            {
                if (rows.GetString(0) == "peer") { Selected = JsonSerializer.Deserialize<Peer>(rows.GetString(1)); continue; }
                if (rows.GetString(0) == "peers")
                {
                    foreach (var peer in JsonSerializer.Deserialize<Peer[]>(rows.GetString(1)) ?? [])
                        if (!string.IsNullOrWhiteSpace(peer.Fingerprint)) known[peer.Fingerprint] = peer;
                    continue;
                }
                var entry = JsonSerializer.Deserialize<Media>(rows.GetString(1))!;
                if (entry.State is "sending" or "queued" or "waiting")
                    entry = entry with { State = "interrupted", Message = Loc.T("be.sessionInterrupted") };
                items[entry.Id] = entry;
            }
        // Libraries from older versions stored only the selected peer; keep it in the remembered list too.
        if (Selected is { } selected && !known.ContainsKey(selected.Fingerprint))
        {
            known[selected.Fingerprint] = selected;
            Write("peers", known.Values.ToArray());
        }
        generator = Task.Run(Generate);
        sender = Task.Run(Process);
    }
    void Write(string id, object? data)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "INSERT OR REPLACE INTO library(id,data) VALUES($id,$data)";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$data", JsonSerializer.Serialize(data));
        cmd.ExecuteNonQuery();
    }
    void Save(Media entry)
    {
        Write(entry.Id, entry);
        items[entry.Id] = entry;
        Changed?.Invoke(entry);
    }
    void SaveKnown()
    {
        var keep = known.Values.OrderByDescending(x => x.Seen ?? DateTimeOffset.MinValue).Take(20).ToArray();
        known.Clear();
        foreach (var peer in keep) known[peer.Fingerprint] = peer;
        Write("peers", keep);
    }
    public void Remember(IEnumerable<Peer> peers)
    {
        lock (gate)
        {
            bool changed = false;
            foreach (var peer in peers)
            {
                if (string.IsNullOrWhiteSpace(peer.Fingerprint) || string.IsNullOrWhiteSpace(peer.Alias) || string.IsNullOrWhiteSpace(peer.Ip)) continue;
                known[peer.Fingerprint] = peer with { Seen = DateTimeOffset.UtcNow };
                changed = true;
            }
            if (changed) SaveKnown();
        }
    }
    public void Forget(string fingerprint)
    {
        lock (gate)
        {
            if (Selected?.Fingerprint.Equals(fingerprint, StringComparison.OrdinalIgnoreCase) == true)
            {
                if (active.Count != 0) throw new InvalidOperationException(Loc.T("be.waitActive"));
                Write("peer", null); Selected = null; Auto = false;
            }
            if (known.Remove(fingerprint)) SaveKnown();
        }
    }
    // The remembered device may return with a new DHCP address; match it by fingerprint + protocol only.
    public Peer? Reconnect(IEnumerable<Peer> found)
    {
        lock (gate)
        {
            if (Selected is not { } selected) return null;
            var match = found.FirstOrDefault(p => p.Fingerprint.Equals(selected.Fingerprint, StringComparison.OrdinalIgnoreCase)
                && p.Protocol.Equals(selected.Protocol, StringComparison.OrdinalIgnoreCase));
            if (match == null) return null;
            Write("peer", match); Selected = match;
            known[match.Fingerprint] = match with { Seen = DateTimeOffset.UtcNow };
            SaveKnown();
            return match;
        }
    }
    public void Choose(Peer? peer, bool auto)
    {
        lock (gate)
        {
            if (Selected?.Fingerprint != peer?.Fingerprint && active.Count != 0) throw new InvalidOperationException(Loc.T("be.waitActive"));
            if (peer != null)
            {
                known[peer.Fingerprint] = peer with { Seen = DateTimeOffset.UtcNow };
                SaveKnown();
            }
            Write("peer", peer); Selected = peer; Auto = auto && peer != null;
        }
    }
    public void Scan(AppConfig next)
    {
        lock (gate)
        {
            config = next;
            var known = items.Values.ToLookup(x => Path.GetFullPath(x.Path), StringComparer.OrdinalIgnoreCase);
            foreach (var dir in new[] { next.Outbox, next.Done })
                foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*.mp4"))
                {
                    try
                    {
                        if (!f.Exists || f.Length == 0 || f.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                        var item = known[f.FullName].FirstOrDefault(x => x.Modified == f.LastWriteTimeUtc && x.Bytes == f.Length);
                        if (item == null)
                        {
                            item = Media.From(f, dir == next.Done);
                            Save(item);
                        }
                        if (!item.Thumb || !File.Exists(Preview(item.Id))) previews.Writer.TryWrite(item.Id);
                    }
                    catch (IOException) { }
                }
        }
    }
    public void Ready(VideoJob job)
    {
        lock (gate)
        {
            var file = new FileInfo(job.Output);
            if (!file.Exists) return;
            var item = items.Values.FirstOrDefault(x => x.Path == file.FullName && x.Modified == file.LastWriteTimeUtc);
            if (item == null) { item = Media.From(file, false); Save(item); previews.Writer.TryWrite(item.Id); }
            if (Auto && Selected != null && item.History.Length == 0 && !active.ContainsKey(item.Id))
                Enqueue(item.Id, "", false);
        }
    }
    public void Downloaded(string path, string destination)
    {
        lock (gate)
        {
            var item = items.Values.FirstOrDefault(i => i.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
            if (item == null) item = Media.From(new FileInfo(destination), true);
            Save(item with
            {
                Path = destination,
                State = "downloaded",
                Archived = true,
                Message = null,
                History = [.. item.History, new Receipt("API iPhone", "", DateTimeOffset.UtcNow)]
            });
            if (!item.Thumb) previews.Writer.TryWrite(item.Id);
        }
    }
    /// Ghi lịch sử cho các lượt gửi đi tắt ngoài hàng đợi thư viện (kéo-thả gửi nhanh,
    /// SendTo, mở file từ Explorer): UploadBatch ở MainForm gửi thẳng qua LocalSendClient
    /// nên nếu không gọi hàm này, file đã nằm trong thư viện sẽ không có Receipt và
    /// không chuyển sang Done dù lượt gửi thành công. File không thuộc thư viện
    /// (kéo từ nơi khác ngoài Outbox/Done) được bỏ qua — lịch sử chỉ gắn với media đã quản lý.
    public bool RecordDelivered(string path, Peer peer)
    {
        lock (gate)
        {
            var item = items.Values.FirstOrDefault(i => i.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
            if (item == null) return false;
            var sent = item with
            {
                State = "sent",
                Message = null,
                History = [.. item.History, new Receipt(peer.Alias, peer.Fingerprint, DateTimeOffset.UtcNow)]
            };
            Save(sent);
            if (!sent.Archived)
            {
                try
                {
                    var target = Path.Combine(config.Done, item.Name);
                    if (File.Exists(target)) target = Path.Combine(config.Done, item.Id + "_" + item.Name);
                    File.Move(item.Path, target);
                    Save(sent with { Path = target, Archived = true });
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return true;
        }
    }
    string Preview(string id) => Path.Combine(Thumbs, id + ".jpg");
    async Task Generate()
    {
        await foreach (var id in previews.Reader.ReadAllAsync())
        {
            if (stop.IsCancellationRequested) return;
            var item = Get(id);
            if (item.Missing || (item.Thumb && File.Exists(Preview(id)))) continue;
            try
            {
                var report = await FfmpegService.Run("ffprobe", ["-v", "error", "-select_streams", "V:0", "-show_entries", "format=duration:stream=width,height", "-of", "json", item.Path], stop.Token);
                using var json = JsonDocument.Parse(report);
                var video = json.RootElement.GetProperty("streams")[0];
                var format = json.RootElement.GetProperty("format");
                double seconds = format.TryGetProperty("duration", out var value) && double.TryParse(value.ToString(), CultureInfo.InvariantCulture, out var duration) ? duration : 0;
                string resolution = $"{video.GetProperty("width")}×{video.GetProperty("height")}";
                string tmp = Preview(id) + ".tmp.jpg";
                await FfmpegService.Run("ffmpeg", ["-nostdin","-v","error","-y","-ss",Math.Min(seconds/4,2).ToString(CultureInfo.InvariantCulture),
                    "-i",item.Path,"-frames:v","1","-vf","scale=480:360:force_original_aspect_ratio=decrease","-q:v","4",tmp], stop.Token);
                File.Move(tmp, Preview(id), true);
                lock (gate) Save(items[id] with { Thumb = true, Duration = seconds, Resolution = resolution });
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
        }
    }
    public void Enqueue(string id, string pin, bool repeat)
    {
        lock (gate)
        {
            var device = Selected ?? throw new InvalidOperationException(Loc.T("be.chooseDeviceFirst"));
            var item = items[id];
            if (active.ContainsKey(id)) return;
            if (!repeat && item.History.Any(r => r.Fingerprint.Equals(device.Fingerprint, StringComparison.OrdinalIgnoreCase))) throw new InvalidOperationException(Loc.T("be.alreadySent"));
            if (item.Missing) throw new IOException(Loc.T("be.missingOnPc"));
            var cancel = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            Save(item with { State = "queued", Message = device.Alias });
            active[id] = cancel;
            transfers.Writer.TryWrite((id, device, pin, cancel));
        }
    }
    public void Cancel(string id)
    {
        lock (gate) if (active.TryGetValue(id, out var source)) source.Cancel();
    }
    async Task Process()
    {
        await foreach (var (id, peer, pin, cancel) in transfers.Reader.ReadAllAsync())
        {
            bool accepted = false, started = false;
            var item = Get(id);
            try
            {
                cancel.Token.ThrowIfCancellationRequested();
                var info = new FileInfo(item.Path);
                if (!info.Exists || info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.Length != item.Bytes || info.LastWriteTimeUtc != item.Modified)
                    throw new IOException(Loc.T("be.fileChanged"));
                lock (gate) Save(items[id] with { State = "waiting", Message = peer.Alias });
                var clock = new System.Diagnostics.Stopwatch();
                long last = 0;
                Peer activePeer = peer;
                for (int attempt = 0; ; attempt++)
                {
                    try
                    {
                        using var stream = new FileStream(info.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, 131072, true);
                        activePeer = await client.Upload(activePeer, item.Name, stream, pin, bytes =>
                        {
                            if (!started)
                            {
                                started = true; clock.Start();
                                lock (gate) Save(items[id] with { State = "sending", Message = activePeer.Alias });
                            }
                            if (bytes < item.Bytes && clock.ElapsedMilliseconds - last < 250) return;
                            last = clock.ElapsedMilliseconds;
                            double speed = bytes / Math.Max(0.01, clock.Elapsed.TotalSeconds);
                            Progress?.Invoke(new { type = "transfer", id, percent = (int)(100d * bytes / item.Bytes), mbps = Math.Round(speed / 1048576, 1), eta = (int)((item.Bytes - bytes) / Math.Max(speed, 1)) });
                        }, cancel.Token);
                        accepted = true;
                        break;
                    }
                    catch (IOException ex) when (!started && attempt < 2 && ex.Message == Loc.T("be.busy"))
                    {
                        await Task.Delay(1500, cancel.Token);
                    }
                }
                lock (gate)
                {
                    if (Selected != null && Selected.Fingerprint.Equals(activePeer.Fingerprint, StringComparison.OrdinalIgnoreCase) && Selected != activePeer)
                    {
                        Selected = activePeer;
                        Write("peer", activePeer);
                        known[activePeer.Fingerprint] = activePeer with { Seen = DateTimeOffset.UtcNow };
                        SaveKnown();
                    }
                    var current = items[id];
                    var sent = current with { State = "sent", Message = null, History = [.. current.History, new Receipt(activePeer.Alias, activePeer.Fingerprint, DateTimeOffset.UtcNow)] };
                    Save(sent);
                    if (!sent.Archived)
                    {
                        var target = Path.Combine(config.Done, info.Name);
                        if (File.Exists(target)) target = Path.Combine(config.Done, id + "_" + info.Name);
                        File.Move(item.Path, target);
                        Save(sent with { Path = target, Archived = true });
                    }
                }
                Delivered?.Invoke(item.Path, activePeer.Alias);
            }
            catch (Exception ex)
            {
                string message = accepted ? Loc.T("be.sentNotArchived", ex.Message) :
                    cancel.IsCancellationRequested ? Loc.T("be.cancelledTransfer") :
                    ex is HttpRequestException or OperationCanceledException ? Loc.T("be.connectFailed") : ex.Message;
                if (started && !accepted) message += Loc.T("be.checkIphoneBeforeRetry");
                lock (gate) Save(items[id] with { State = accepted ? "sent" : cancel.IsCancellationRequested ? "cancelled" : started ? "interrupted" : "error", Message = message });
                Warning?.Invoke(message);
            }
            finally
            {
                lock (gate) active.Remove(id);
                cancel.Dispose();
            }
        }
    }
    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        transfers.Writer.TryComplete(); previews.Writer.TryComplete();
        await Task.WhenAll(generator, sender);
        db.Dispose(); stop.Dispose();
    }
}

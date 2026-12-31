namespace iSyncDrop.Services;

// Polling also picks up files renamed into the watched directory.
public sealed class FolderWatcherService : IDisposable
{
    readonly CancellationTokenSource stop = new();
    public FolderWatcherService(string path, Action<string> enqueue, Action<string> warn)
    {
        var token = stop.Token;
        var seen = Scan(path);
        var pending = new Dictionary<string, (long, DateTime)>(StringComparer.OrdinalIgnoreCase);
        string? lastError = null;
        _ = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
            while (await timer.WaitForNextTickAsync(token))
            {
                try
                {
                    var now = Scan(path);
                    lastError = null;
                    seen.IntersectWith(now);
                    foreach (var file in now.Except(seen, StringComparer.OrdinalIgnoreCase).ToList())
                    {
                        var f = new FileInfo(file);
                        var stamp = (f.Length, f.LastWriteTimeUtc);
                        if (!pending.TryGetValue(file, out var last) || stamp != last || f.Length == 0)
                        { pending[file] = stamp; continue; }
                        try { using var check = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None); }
                        catch (IOException) { continue; }
                        if (token.IsCancellationRequested) return;
                        enqueue(file);
                        pending.Remove(file);
                        seen.Add(file);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    if (ex.Message != lastError) { lastError = ex.Message; warn(ex.Message); }
                }
            }
        }, token);
    }
    static HashSet<string> Scan(string path) => Directory.EnumerateFiles(path).Where(JobQueueManager.Supported).ToHashSet(StringComparer.OrdinalIgnoreCase);
    public void Dispose() { stop.Cancel(); stop.Dispose(); }
}

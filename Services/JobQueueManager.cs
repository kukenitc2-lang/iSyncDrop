using System.Collections.Concurrent;
using System.Threading.Channels;
using iSyncDrop.Models;
namespace iSyncDrop.Services;

public sealed class JobQueueManager
{
    readonly Channel<VideoJob> channel = Channel.CreateUnbounded<VideoJob>(new() { SingleReader = true });
    readonly ConcurrentDictionary<Guid, VideoJob> jobs = new();
    readonly Task worker;
    public event Action<VideoJob>? Updated;
    public IEnumerable<VideoJob> All => jobs.Values;
    public JobQueueManager() => worker = Task.Run(ProcessAsync);
    public static bool Supported(string path) => Path.GetExtension(path).ToLowerInvariant() is ".mp4" or ".mov" or ".mkv" or ".webm" or ".avi";
    public void Add(string path, VideoPreset preset, string outbox)
    {
        if (!Supported(path) || !File.Exists(path)) throw new IOException(Loc.T("be.invalidVideo", Path.GetFileName(path)));
        var job = new VideoJob(path, preset, outbox);
        jobs[job.Id] = job;
        Updated?.Invoke(job);
        channel.Writer.TryWrite(job);
    }
    public void Cancel(Guid id)
    {
        if (!jobs.TryGetValue(id, out var job)) return;
        job.Stop.Cancel();
        if (job.Status == "waiting")
        {
            job.Status = "cancelled";
            Updated?.Invoke(job);
        }
    }
    public void Retry(Guid id, string outbox) { if (jobs.TryGetValue(id, out var job)) Add(job.Source, job.Preset, outbox); }
    public void Consumed(string path) => Delivered(path, "downloaded");
    public void Delivered(string path, string status)
    {
        foreach (var job in All.Where(j => string.Equals(j.Output, path, StringComparison.OrdinalIgnoreCase)))
        {
            job.Status = status;
            Updated?.Invoke(job);
        }
    }
    async Task ProcessAsync()
    {
        await foreach (var j in channel.Reader.ReadAllAsync())
        {
            try
            {
                j.Stop.Token.ThrowIfCancellationRequested();
                j.Status = "running";
                Updated?.Invoke(j);
                await FfmpegService.ConvertAsync(j, () => Updated?.Invoke(j));
            }
            catch (OperationCanceledException) { j.Status = "cancelled"; }
            catch (Exception ex) { j.Status = "error"; j.Error = ex.Message; }
            Updated?.Invoke(j);
        }
    }
    public async Task ShutdownAsync()
    {
        channel.Writer.TryComplete();
        foreach (var j in All) j.Stop.Cancel();
        await worker;
        foreach (var j in All) j.Stop.Dispose();
    }
}

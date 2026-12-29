using System.Text.Json.Serialization;
namespace iSyncDrop.Models;

public sealed class VideoJob(string source, VideoPreset preset, string outbox)
{
    public Guid Id { get; } = Guid.NewGuid();
    public string Source { get; } = source;
    public string Name => Path.GetFileName(Source);
    public VideoPreset Preset { get; } = preset;
    public string Output { get; } = Path.Combine(outbox, $"{Path.GetFileNameWithoutExtension(source)}_{Guid.NewGuid():N}.mp4");
    public string Info { get; set; } = "";
    public long Bytes { get; set; } = new FileInfo(source).Length;
    public string Status { get; set; } = "waiting";
    public string? Error { get; set; }
    public int Progress { get; set; }
    [JsonIgnore] public CancellationTokenSource Stop { get; } = new();
}

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using iSyncDrop.Models;
namespace iSyncDrop.Services;

public static class FfmpegService
{
    static string? Find(string tool)
    {
        var beside = Path.Combine(AppContext.BaseDirectory, tool + ".exe");
        if (File.Exists(beside)) return beside;
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim().Trim('"'), tool + ".exe");
                if (File.Exists(candidate)) return candidate;
            }
            catch (ArgumentException) { }
        }
        return null;
    }
    public static bool ToolsAvailable => Find("ffmpeg") != null && Find("ffprobe") != null;
    internal static async Task<string> Run(string tool, IEnumerable<string> args, CancellationToken token, Action<string>? report = null)
    {
        token.ThrowIfCancellationRequested();
        var exe = Find(tool) ?? throw new FileNotFoundException($"Thiếu {tool}.exe. Đặt ffmpeg.exe và ffprobe.exe cạnh ứng dụng hoặc trong PATH để chuyển đổi video.");
        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var p = Process.Start(start)!;
        using var cancel = token.Register(() => { try { p.Kill(true); } catch (InvalidOperationException) { } });
        var output = p.StandardOutput.ReadToEndAsync();
        var errors = new Queue<string>();
        while (await p.StandardError.ReadLineAsync() is string line)
        {
            if (line.StartsWith("out_time_us=")) report?.Invoke(line[12..]);
            else if (!line.Contains('=')) { errors.Enqueue(line); if (errors.Count > 5) errors.Dequeue(); }
        }
        await p.WaitForExitAsync();
        token.ThrowIfCancellationRequested();
        if (p.ExitCode != 0) throw new InvalidOperationException($"{tool} ({p.ExitCode}) " + string.Join(" ", errors));
        return await output;
    }

    static string Filter(VideoPreset preset, int w, int h)
    {
        string fill = $"scale={w}:{h}:force_original_aspect_ratio=increase:force_divisible_by=2,crop={w}:{h},setsar=1";
        string fit = $"scale={w}:{h}:force_original_aspect_ratio=decrease:force_divisible_by=2,setsar=1";
        return preset.Fit switch
        {
            "blur" => $"[0:V:0]split=2[bg][main];[bg]{fill},boxblur=20:5[base];[main]{fit}[fg];[base][fg]overlay=(W-w)/2:(H-h)/2,setsar=1[v]",
            "crop" => $"[0:V:0]{fill}[v]",
            "pad" => $"[0:V:0]{fit},pad={w}:{h}:(ow-iw)/2:(oh-ih)/2:black[v]",
            _ => throw new ArgumentException("Kiểu nền không hợp lệ")
        };
    }
    static string Field(JsonElement obj, string key) => obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out var x) ? x.ToString() : "";
    static double Number(string value) => double.TryParse(value, CultureInfo.InvariantCulture, out var n) ? n : 0;
    public static async Task ConvertAsync(VideoJob job, Action changed)
    {
        var token = job.Stop.Token;
        var json = await Run("ffprobe", ["-v", "error", "-show_streams", "-show_format", "-of", "json", job.Source], token);
        using var doc = JsonDocument.Parse(json);
        var streams = doc.RootElement.GetProperty("streams").EnumerateArray().ToArray();
        var v = streams.FirstOrDefault(x => Field(x, "codec_type") == "video" && Field(x.GetProperty("disposition"), "attached_pic") != "1");
        if (v.ValueKind == JsonValueKind.Undefined) throw new InvalidDataException("Không tìm thấy video.");
        var a = streams.FirstOrDefault(x => Field(x, "codec_type") == "audio");
        double duration = Number(Field(doc.RootElement.GetProperty("format"), "duration"));
        int w = v.GetProperty("width").GetInt32(), h = v.GetProperty("height").GetInt32();
        var rate = Field(v, "avg_frame_rate").Split('/');
        double fps = rate.Length == 2 ? Number(rate[0]) / Number(rate[1]) : 0;
        var preset = job.Preset;
        bool copy = preset.Size == null && !preset.Light && Field(v, "codec_name") == "h264" &&
            Field(v, "pix_fmt") == "yuv420p" && Number(Field(v, "level")) <= 41 &&
            (a.ValueKind == JsonValueKind.Undefined || Field(a, "codec_name") == "aac");
        job.Info = $"{w}×{h} • {Field(v, "codec_name").ToUpperInvariant()} • " + (copy ? "Remux" : preset.Gpu ? "NVENC" : "x264");
        changed();
        string temp = job.Output + ".part";
        var args = new List<string> { "-nostdin", "-v", "error", "-progress", "pipe:2", "-i", job.Source };
        if (copy) args.AddRange(["-map", "0:V:0", "-map", "0:a:0?", "-c", "copy"]);
        else
        {
            if (preset.Size is { } size)
                args.AddRange(["-filter_complex", Filter(preset, size.W, size.H), "-map", "[v]"]);
            else
            {
                int maxW = w >= h ? 1920 : 1080, maxH = w >= h ? 1080 : 1920;
                args.AddRange(["-map", "0:V:0", "-vf", $"scale='min({maxW},iw)':'min({maxH},ih)':force_original_aspect_ratio=decrease:force_divisible_by=2"]);
            }
            if (fps > 30 || !(fps > 0)) args.AddRange(["-r", "30"]);
            args.AddRange(["-map","0:a:0?","-c:v",preset.Gpu?"h264_nvenc":"libx264","-profile:v","high","-level:v","4.1",
                "-pix_fmt","yuv420p",preset.Gpu?"-cq":"-crf",preset.Light?"23":"18","-maxrate","40M","-bufsize","50M",
                "-c:a","aac","-b:a","192k","-ar","48000","-ac","2"]);
        }
        args.AddRange(["-movflags", "+faststart", "-f", "mp4", temp]);
        try
        {
            await Run("ffmpeg", args, token, value =>
            {
                if (duration <= 0) return;
                int percent = (int)Math.Clamp(Number(value) / 10000 / duration, 0, 99);
                if (job.Progress != percent) { job.Progress = percent; changed(); }
            });
            token.ThrowIfCancellationRequested();
            job.Bytes = new FileInfo(temp).Length;
            job.Progress = 100;
            job.Status = "ready";
            File.Move(temp, job.Output);
        }
        finally { File.Delete(temp); }
    }
}

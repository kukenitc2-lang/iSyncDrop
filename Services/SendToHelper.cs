using System.IO.Pipes;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace iSyncDrop.Services;

public static class SendToHelper
{
    public const string PipeName = "iSyncDrop_SendTo_IPC";
    public static string ShortcutPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "iSyncDrop.lnk");

    public static bool IsEnabled() => File.Exists(ShortcutPath);

    public static void SetEnabled(bool enable, string? exePath = null)
    {
        var link = ShortcutPath;
        if (!enable)
        {
            if (File.Exists(link)) File.Delete(link);
            return;
        }
        var target = exePath ?? Environment.ProcessPath ?? Application.ExecutablePath;
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("WScript.Shell unavailable.");
        var shell = Activator.CreateInstance(shellType)!;
        try
        {
            var shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, [link])!;
            var scType = shortcut.GetType();
            scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, [target]);
            scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, [Path.GetDirectoryName(target) ?? ""]);
            scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, [target + ",0"]);
            scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, ["Send files via iSyncDrop"]);
            scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
        }
        finally
        {
            if (System.Runtime.InteropServices.Marshal.IsComObject(shell))
                System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
        }
    }

    public static bool TryForwardToRunningInstance(string[] paths, string pipeName = PipeName)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.Out);
            pipe.Connect(1500);
            var payload = JsonSerializer.SerializeToUtf8Bytes(paths);
            pipe.Write(payload, 0, payload.Length);
            pipe.Flush();
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static Task ListenAsync(Action<string[]> onFiles, CancellationToken ct, string pipeName = PipeName) =>
        Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(pipeName, PipeDirection.In, 4, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync(ct);
                    using var ms = new MemoryStream();
                    await server.CopyToAsync(ms, ct);
                    var paths = JsonSerializer.Deserialize<string[]>(ms.ToArray()) ?? [];
                    onFiles(paths);
                }
                catch (OperationCanceledException) { return; }
                catch (Exception) { await Task.Delay(150, ct); }
            }
        }, ct);
}

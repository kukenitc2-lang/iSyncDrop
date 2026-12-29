using System.Diagnostics;
using System.Text;
namespace iSyncDrop.Services;

public static class FirewallHelper
{
    static readonly string Netsh = Path.Combine(Environment.SystemDirectory, "netsh.exe");
    static readonly SemaphoreSlim Gate = new(1);
    static string Rule(int port) => port is >= 1 and <= 65535 ? $"iSyncDrop_TCP_{port}" : throw new ArgumentOutOfRangeException(nameof(port));
    static string Add(int port) => $"advfirewall firewall add rule name=\"{Rule(port)}\" dir=in action=allow protocol=TCP localport={port}";

    public static bool IsPortRuleExists(int port)
    {
        using var p = Process.Start(new ProcessStartInfo(Netsh, $"advfirewall firewall show rule name=\"{Rule(port)}\"")
        { UseShellExecute = false, CreateNoWindow = true })!;
        if (!p.WaitForExit(8000)) { p.Kill(); throw new TimeoutException("Không thể kiểm tra Firewall."); }
        return p.ExitCode == 0;
    }

    public static Task EnsureFirewallRuleAsync(int port) => ChangeAsync(null, port);
    public static Task ChangeAsync(int? previous, int port) => ApplyAsync(previous, port, IsPortRuleExists, ElevateAsync);

    static async Task<int> ElevateAsync(ProcessStartInfo start)
    {
        using var proc = Process.Start(start)!;
        await proc.WaitForExitAsync();
        return proc.ExitCode;
    }

    internal static async Task ApplyAsync(int? previous, int port, Func<int, bool> exists, Func<ProcessStartInfo, Task<int>> run)
    {
        await Gate.WaitAsync();
        try
        {
            bool add = !await Task.Run(() => exists(port));
            bool remove = previous is int old && old != port && await Task.Run(() => exists(old));
            if (!add && !remove) return;
            var start = new ProcessStartInfo(Netsh, Add(port))
            {
                UseShellExecute = true,
                Verb = "runas",
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            if (remove)
            {
                // One UAC prompt for both operations. Only validated integers enter the script.
                string script = add ? $"& '{Netsh}' {Add(port)}; if ($LASTEXITCODE -ne 0) {{exit 1}}; " : "";
                script += $"& '{Netsh}' advfirewall firewall delete rule name={Rule(previous!.Value)} dir=in protocol=TCP localport={previous}; exit $LASTEXITCODE";
                start.FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
                start.Arguments = "-NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            }
            if (await run(start) != 0 || !await Task.Run(() => exists(port)) ||
                (remove && await Task.Run(() => exists(previous!.Value))))
                throw new InvalidOperationException("Không cập nhật được Firewall. Kiểm tra rule trong Windows.");
        }
        finally { Gate.Release(); }
    }
}

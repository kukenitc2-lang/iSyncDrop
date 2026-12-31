using iSyncDrop.Models;
using iSyncDrop.Services;
namespace iSyncDrop;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        try
        {
            var config = AppConfig.Load();
            Loc.SetLanguage(config.Language);
            var incoming = args.Where(a => !string.IsNullOrWhiteSpace(a) && (File.Exists(a) || Directory.Exists(a))).ToArray();
            using var single = new Mutex(true, @"Local\iSyncDrop", out bool first);
            if (!first)
            {
                if (SendToHelper.TryForwardToRunningInstance(incoming)) return;
                MessageBox.Show(Loc.T("be.alreadyRunning"), "iSyncDrop");
                return;
            }
            config.Validate();
            config.Save();
            Application.Run(new MainForm(config, initialFiles: incoming));
        }
        catch (Exception e) { MessageBox.Show(e.Message, "iSyncDrop", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
}

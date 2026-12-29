using iSyncDrop.Models;
using iSyncDrop.Services;
namespace iSyncDrop;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        try
        {
            var config = AppConfig.Load();
            Loc.SetLanguage(config.Language);
            using var single = new Mutex(true, @"Local\iSyncDrop", out bool first);
            if (!first) { MessageBox.Show(Loc.T("be.alreadyRunning"), "iSyncDrop"); return; }
            config.Validate();
            config.Save();
            Application.Run(new MainForm(config));
        }
        catch (Exception e) { MessageBox.Show(e.Message, "iSyncDrop", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
}

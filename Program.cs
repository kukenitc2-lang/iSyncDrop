using iSyncDrop.Models;
namespace iSyncDrop;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        using var single = new Mutex(true, @"Local\iSyncDrop", out bool first);
        if (!first) { MessageBox.Show("iSyncDrop đang chạy trong khay hệ thống."); return; }
        try
        {
            var config = AppConfig.Load();
            config.Validate();
            config.Save();
            Application.Run(new MainForm(config));
        }
        catch (Exception e) { MessageBox.Show(e.Message, "iSyncDrop", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
}

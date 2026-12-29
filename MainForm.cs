using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;
using iSyncDrop.Models;
using iSyncDrop.Services;
namespace iSyncDrop;

public sealed class MainForm : Form
{
    static readonly string Home = "https://app.local/index.html?v=" + WebAssets.Version;
    static WebView2 CreateView() => new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(11, 15, 25) };
    WebView2 view = CreateView();
    readonly NotifyIcon tray = new() { Text = "iSyncDrop • by HYDB", Icon = SystemIcons.Application };
    readonly JobQueueManager queue = new();
    readonly LocalSendClient localSend;
    readonly MediaLibrary library;
    readonly CancellationTokenSource lifetime = new();
    readonly SemaphoreSlim scanGate = new(1, 1);
    Peer[] peers = [];
    int scanningCount;
    readonly LocalApiServer server;
    readonly SemaphoreSlim changes = new(1);
    FolderWatcherService? watcher;
    AppConfig config;
    VideoPreset preset = new();
    bool exiting, closed;
    readonly ContextMenuStrip trayMenu = new();
    readonly ToolStripMenuItem trayOpen = new(), trayOutbox = new(), trayExit = new();
    void ApplyLanguage()
    {
        trayOpen.Text = Loc.T("be.trayOpen");
        trayOutbox.Text = Loc.T("be.trayOutbox");
        trayExit.Text = Loc.T("be.trayExit");
    }
    public MainForm(AppConfig initial, string? libraryRoot = null)
    {
        config = initial;
        Loc.SetLanguage(config.Language);
        try
        {
            var icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (icon != null) { Icon = icon; tray.Icon = icon; }
        }
        catch (Exception) { /* Keep the default icon if the EXE has none. */ }
        libraryRoot ??= Path.Combine(DataRoot, "Library");
        localSend = new LocalSendClient(libraryRoot);
        library = new MediaLibrary(libraryRoot, config, localSend);
        library.Changed += item => Ui(() => Send(new { type = "media", item }));
        library.Progress += data => Ui(() => Send(data));
        library.Warning += Toast;
        library.Delivered += (path, alias) => { queue.Delivered(path, "sent"); Toast(Loc.T("be.delivered", alias)); };
        Text = "iSyncDrop • by HYDB";
        BackColor = view.DefaultBackgroundColor;
        ClientSize = new Size(1150, 780);
        MinimumSize = new Size(885, 610);
        StartPosition = FormStartPosition.CenterScreen;
        Controls.Add(view);
        server = new(queue.Consumed, name => Ui(() =>
        {
            tray.ShowBalloonTip(4000, Loc.T("be.receivedTitle"), name, ToolTipIcon.Info);
            Toast(Loc.T("be.received", name));
        }), Toast);
        server.Archived += library.Downloaded;
        queue.Updated += j =>
        {
            if (j.Status == "ready")
                try { library.Ready(j); } catch (Exception ex) { Toast(ex.Message); }
            Ui(() => Send(new { type = "job_updated", job = j }));
        };
        trayOpen.Click += (_, _) => Restore();
        trayOutbox.Click += (_, _) => Open(config.Outbox);
        trayExit.Click += (_, _) => { exiting = true; Close(); };
        trayMenu.Items.AddRange([trayOpen, trayOutbox, trayExit]);
        ApplyLanguage();
        tray.ContextMenuStrip = trayMenu;
        tray.DoubleClick += (_, _) => Restore();
        tray.Visible = true;
        Shown += Initialize;
        NetworkChange.NetworkAddressChanged += AddressChanged;
    }
    void Restore() { Show(); WindowState = FormWindowState.Normal; Activate(); }
    static string DataRoot => AppConfig.DataRoot;
    internal static string ProfilePath(string installation)
    {
        var path = Path.GetFullPath(installation).TrimEnd(Path.DirectorySeparatorChar).ToUpperInvariant();
        var id = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(path)));
        return Path.Combine(DataRoot, "WebView2Profiles", id[..16]);
    }
    static void LogStartup(Exception error)
    {
        try
        {
            Directory.CreateDirectory(DataRoot);
            File.AppendAllText(Path.Combine(DataRoot, "startup.log"), $"{DateTimeOffset.Now:O} {Application.ExecutablePath} {error}\n");
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
    async Task StartBrowser(string folder)
    {
        var env = await CoreWebView2Environment.CreateAsync(null, folder);
        if (!exiting) await view.EnsureCoreWebView2Async(env);
    }
    async void Initialize(object? sender, EventArgs e)
    {
        try
        {
            var profile = ProfilePath(AppContext.BaseDirectory);
            try { await StartBrowser(profile); }
            catch (Exception ex) when (!exiting && ex.GetBaseException().HResult == unchecked((int)0x8007139F))
            {
                LogStartup(ex);
                Controls.Remove(view);
                view.Dispose();
                view = CreateView();
                Controls.Add(view);
                await StartBrowser(profile + "-recovery");
            }
            if (exiting) return;
            var core = view.CoreWebView2;
            core.SetVirtualHostNameToFolderMapping("app.local", WebAssets.Root, CoreWebView2HostResourceAccessKind.Allow);
            core.SetVirtualHostNameToFolderMapping("previews.local", library.Thumbs, CoreWebView2HostResourceAccessKind.DenyCors);
            core.NavigationStarting += (_, args) => args.Cancel = args.Uri != Home;
            core.NewWindowRequested += (_, args) => args.Handled = true;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.WebMessageReceived += MessageReceived;
            Watch();
            core.Navigate(Home);
        }
        catch (Exception ex)
        {
            if (exiting) return;
            LogStartup(ex);
            if (IsWebViewMissing(ex))
            {
                var answer = MessageBox.Show(this, Loc.T("be.webviewMissing"), "iSyncDrop", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (answer == DialogResult.Yes)
                    try { Process.Start(new ProcessStartInfo("https://go.microsoft.com/fwlink/p/?LinkId=2124703") { UseShellExecute = true }); }
                    catch (Exception) { }
            }
            else MessageBox.Show(this, Loc.T("be.startupError", ex.Message, Path.Combine(DataRoot, "startup.log")), "iSyncDrop");
            exiting = true;
            Close();
        }
    }
    static bool IsWebViewMissing(Exception error) =>
        error is WebView2RuntimeNotFoundException || error.GetBaseException() is WebView2RuntimeNotFoundException;
    void Watch()
    {
        watcher?.Dispose();
        watcher = config.Watch ? new FolderWatcherService(config.HotFolder, path => Ui(() => Enqueue([path], preset)), Toast) : null;
    }
    void Ui(Action action)
    {
        if (!exiting && IsHandleCreated) BeginInvoke((Action)(() => { if (!exiting) action(); }));
    }
    void Send(object data)
    {
        if (!exiting && view.CoreWebView2?.Source == Home)
            view.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(data, AppConfig.Json));
    }
    void Toast(string text) => Ui(() => Send(new { type = "toast", text }));
    void AddressChanged(object? sender, EventArgs e)
    {
        bool active = server.Quick != null;
        server.DisableQuick();
        Ui(() =>
        {
            RefreshAddress();
            if (active) Toast(Loc.T("be.addressChanged"));
            _ = Reconnect();
        });
    }
    void RefreshAddress() => Send(new { type = "network", network = TailscaleHelper.Address(config.Port, server.Quick) });
    void Devices() => Send(new { type = "devices", peers, selected = library.Selected, auto = library.Auto, known = library.Known, scanning = Volatile.Read(ref scanningCount) > 0 });
    void LibraryState()
    {
        library.Scan(config);
        Send(new { type = "library", items = library.All });
        Devices();
    }
    void RememberPeer(Peer peer)
    {
        library.Remember([peer]);
        peers = peers.Any(p => p.Fingerprint.Equals(peer.Fingerprint, StringComparison.OrdinalIgnoreCase))
            ? peers.Select(p => p.Fingerprint.Equals(peer.Fingerprint, StringComparison.OrdinalIgnoreCase) ? peer : p).ToArray()
            : [.. peers, peer];
    }
    // Scans the LAN for LocalSend devices; refreshes the remembered device when its fingerprint is seen again.
    async Task<Peer[]> ScanAsync(string? address)
    {
        Interlocked.Increment(ref scanningCount);
        Devices();
        try
        {
            await scanGate.WaitAsync(lifetime.Token);
            try
            {
                var found = await localSend.Discover(address, library.Selected, lifetime.Token);
                if (!exiting)
                {
                    var before = library.Selected;
                    peers = found;
                    library.Remember(found);
                    var back = library.Reconnect(found);
                    if (back != null && before != null && (before.Ip != back.Ip || before.Port != back.Port || before.Alias != back.Alias))
                        Toast(Loc.T("be.reconnected", back.Alias, back.Ip));
                }
                return found;
            }
            finally { scanGate.Release(); }
        }
        finally
        {
            Interlocked.Decrement(ref scanningCount);
            if (!exiting) { Devices(); Send(new { type = "discovery_done" }); }
        }
    }
    async Task FindDevices(string address)
    {
        try { await ScanAsync(address); }
        catch (Exception ex) when (!exiting)
        {
            peers = [];
            Toast(ex.Message == Loc.T("be.noLan") ? Loc.T("be.noLanHint") : Loc.T("be.discoverFailed"));
            Devices();
        }
    }
    async Task SelectPeer(string fingerprint)
    {
        if (fingerprint == "") { library.Choose(null, false); Devices(); return; }
        var chosen = peers.Concat(library.Known).FirstOrDefault(p => p.Fingerprint.Equals(fingerprint, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException(Loc.T("be.deviceNotFound"));
        library.Choose(chosen, false);
        Devices();
        try
        {
            // Selecting a remembered device also refreshes its address if the device is online.
            var connected = await localSend.Verify(chosen, lifetime.Token);
            if (exiting || !string.Equals(library.Selected?.Fingerprint, chosen.Fingerprint, StringComparison.OrdinalIgnoreCase)) return;
            library.Choose(connected, library.Auto);
            RememberPeer(connected);
            Devices();
        }
        catch (Exception) { /* The remembered device may be offline; keep it selected. */ }
    }
    void ForgetPeer(string fingerprint)
    {
        library.Forget(fingerprint);
        peers = peers.Where(p => !p.Fingerprint.Equals(fingerprint, StringComparison.OrdinalIgnoreCase)).ToArray();
        Devices();
    }
    // At launch (or after a network change) reconnect to the remembered LocalSend device.
    async Task Reconnect()
    {
        if (library.Selected is not { } previous)
        {
            try { await ScanAsync(null); } catch (Exception) { /* No LAN yet; the user can scan later. */ }
            return;
        }
        try
        {
            var connected = await localSend.Verify(previous, lifetime.Token);
            if (exiting || lifetime.IsCancellationRequested || library.Selected != previous) return;
            library.Choose(connected, library.Auto);
            RememberPeer(connected);
            Devices();
        }
        catch (Exception)
        {
            if (exiting || lifetime.IsCancellationRequested) return;
            // The remembered IP may have changed (DHCP): scan and match by fingerprint.
            try { await ScanAsync(null); } catch (Exception) { /* Keep the remembered device for a manual scan. */ }
        }
    }
    void State() => Send(new { type = "init_state", config, network = TailscaleHelper.Address(config.Port, server.Quick), running = server.Running, jobs = queue.All, preset, ffmpeg = FfmpegService.ToolsAvailable });
    async Task FirewallStatus()
    {
        var port = config.Port;
        bool? open = null;
        try { open = await Task.Run(() => FirewallHelper.IsPortRuleExists(port)); }
        catch (Exception ex) { Toast(ex.Message); }
        if (port == config.Port) Send(new { type = "firewall", open, port });
    }
    void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(Directory.CreateDirectory(path).FullName) { UseShellExecute = true }); }
        catch (Exception ex) { Toast(ex.Message); }
    }
    void Enqueue(IEnumerable<string> paths, VideoPreset target)
    {
        foreach (var path in paths)
            try { queue.Add(path, target, config.Outbox); }
            catch (Exception ex) { Toast(ex.Message); }
    }
    static void Startup(bool enable)
    {
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (enable) key.SetValue("iSyncDrop", $"\"{Application.ExecutablePath}\"");
        else key.DeleteValue("iSyncDrop", false);
    }
    async Task SaveAsync(AppConfig next)
    {
        next.Validate();
        var old = config;
        Loc.SetLanguage(next.Language);
        ApplyLanguage();
        bool restart = server.Running;
        if (restart) await server.StopAsync();
        try
        {
            if (restart) await server.StartAsync(next);
            if (old.Startup != next.Startup) Startup(next.Startup);
            if (old.Port != next.Port) await FirewallHelper.ChangeAsync(old.Port, next.Port);
            next.Save();
            config = next;
            Watch();
        }
        catch
        {
            config = old;
            if (restart) await server.StopAsync();
            if (old.Startup != next.Startup) Startup(old.Startup);
            if (restart) await server.StartAsync(old);
            throw;
        }
        Send(new { type = "saved" });
        LibraryState();
        Toast(Loc.T("be.saved"));
    }
    async void MessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (e.Source != Home || exiting) return;
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var m = doc.RootElement;
            string Str(string key) => m.GetProperty(key).GetString()!;
            VideoPreset Target() => m.GetProperty("preset").Deserialize<VideoPreset>(AppConfig.Json)!;
            switch (Str("type"))
            {
                case "ready": State(); LibraryState(); _ = Reconnect(); await FirewallStatus(); break;
                case "library_refresh": LibraryState(); break;
                case "discover": await FindDevices(Str("address")); break;
                case "select_peer": await SelectPeer(Str("fingerprint")); break;
                case "forget_peer": ForgetPeer(Str("fingerprint")); break;
                case "auto_send":
                    library.Choose(library.Selected, m.GetProperty("enabled").GetBoolean());
                    Devices(); break;
                case "transfer_files":
                    if (library.Selected == null || library.Selected.Fingerprint != Str("fingerprint")) throw new InvalidOperationException(Loc.T("be.checkTarget"));
                    foreach (var value in m.GetProperty("ids").EnumerateArray())
                        library.Enqueue(value.GetString()!, Str("pin"), m.GetProperty("repeat").GetBoolean());
                    break;
                case "cancel_transfer": library.Cancel(Str("id")); break;
                case "media_folder":
                    var entry = library.Get(Str("id"));
                    if (entry.Missing) throw new IOException(Loc.T("be.videoNotFound"));
                    Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"/select,\"{entry.Path}\"") { UseShellExecute = true });
                    break;
                case "refresh": RefreshAddress(); await FirewallStatus(); break;
                case "preset": preset = Target(); break;
                case "drop_files": Enqueue(e.AdditionalObjects.OfType<CoreWebView2File>().Select(f => f.Path), Target()); break;
                case "pick_files":
                    using (var picker = new OpenFileDialog { Multiselect = true, Filter = "Video|*.mp4;*.mov;*.mkv;*.webm;*.avi" })
                        if (picker.ShowDialog(this) == DialogResult.OK) Enqueue(picker.FileNames, Target());
                    break;
                case "pick_folder":
                    string field = Str("field");
                    using (var picker = new FolderBrowserDialog { InitialDirectory = Str("path") })
                        if (picker.ShowDialog(this) == DialogResult.OK) Send(new { type = "folder", field, path = picker.SelectedPath });
                    break;
                case "copy_text": Clipboard.SetText(Str("text")); Toast(Loc.T("be.copied")); break;
                case "cancel_job": queue.Cancel(Guid.Parse(Str("id"))); break;
                case "retry_job": queue.Retry(Guid.Parse(Str("id")), config.Outbox); break;
                case "open_folder":
                    var job = m.TryGetProperty("id", out var id) ? queue.All.First(j => j.Id == id.GetGuid()) : null;
                    Open(job == null ? config.Outbox : job.Status is "downloaded" or "sent" ? config.Done : Path.GetDirectoryName(job.Output)!);
                    break;
                case "toggle_server":
                case "quick_connect":
                case "save_config":
                case "open_firewall":
                    if (!changes.Wait(0)) return;
                    try
                    {
                        Send(new { type = "busy", value = true });
                        switch (Str("type"))
                        {
                            case "quick_connect":
                                if (!m.GetProperty("enable").GetBoolean()) server.DisableQuick();
                                else
                                {
                                    var lan = TailscaleHelper.CurrentLan();
                                    if (lan == null || Str("url") != $"http://{lan.Ip}:{config.Port}")
                                        throw new InvalidOperationException(Loc.T("be.checkNetwork"));
                                    if (!server.Running) await server.StartAsync(config);
                                    server.EnableQuick(lan);
                                }
                                break;
                            case "toggle_server":
                                if (server.Running) await server.StopAsync(); else await server.StartAsync(config);
                                break;
                            case "save_config": await SaveAsync(m.GetProperty("config").Deserialize<AppConfig>(AppConfig.Json)!); break;
                            default: await FirewallHelper.EnsureFirewallRuleAsync(config.Port); break;
                        }
                    }
                    finally
                    {
                        changes.Release();
                        Send(new { type = "busy", value = false });
                        State();
                        await FirewallStatus();
                    }
                    break;
            }
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { Toast(Loc.T("be.uacCancelled")); }
        catch (Exception ex) { Toast(ex.Message); }
    }
    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        if (closed) { base.OnFormClosing(e); return; }
        e.Cancel = true;
        if (!exiting && e.CloseReason == CloseReason.UserClosing) { Hide(); return; }
        if (!tray.Visible) return;
        exiting = true;
        lifetime.Cancel();
        NetworkChange.NetworkAddressChanged -= AddressChanged;
        tray.Visible = false;
        watcher?.Dispose();
        await Task.Yield();
        await changes.WaitAsync();
        await Task.WhenAll(queue.ShutdownAsync(), server.StopAsync());
        if (await scanGate.WaitAsync(TimeSpan.FromSeconds(5))) scanGate.Release();
        await library.DisposeAsync();
        lifetime.Dispose();
        scanGate.Dispose();
        localSend.Dispose();
        tray.Dispose();
        closed = true;
        Close();
    }
}

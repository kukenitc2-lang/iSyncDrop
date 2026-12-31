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
    readonly LocalSendServer localSendServer;
    readonly MediaLibrary library;
    readonly InboxStore inbox;
    readonly CancellationTokenSource lifetime = new();
    readonly SemaphoreSlim scanGate = new(1, 1);
    Peer[] peers = [];
    int scanningCount;
    readonly LocalApiServer server;
    readonly SemaphoreSlim changes = new(1);
    readonly object incomingLock = new();
    (string Id, TaskCompletionSource<IncomingDecision> Tcs)? pendingIncoming;
    (string Id, SendFileItem[] Items, string Pin, Peer[] Candidates)? pendingQuickSend;
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, CancellationTokenSource> quickSends = new(StringComparer.Ordinal);
    string[]? startupFiles;
    readonly bool listenPipe;
    FolderWatcherService? watcher;
    AppConfig config;
    VideoPreset preset = new();
    bool exiting, closed;
    readonly ContextMenuStrip trayMenu = new();
    readonly ToolStripMenuItem trayOpen = new(), trayOutbox = new(), trayInbox = new(), trayExit = new();
    void ApplyLanguage()
    {
        trayOpen.Text = Loc.T("be.trayOpen");
        trayOutbox.Text = Loc.T("be.trayOutbox");
        trayInbox.Text = Loc.T("be.trayInbox");
        trayExit.Text = Loc.T("be.trayExit");
    }
    public MainForm(AppConfig initial, string? libraryRoot = null, string[]? initialFiles = null)
    {
        config = initial;
        startupFiles = initialFiles is { Length: > 0 } ? initialFiles : null;
        listenPipe = initialFiles != null;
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
        inbox = new InboxStore(libraryRoot, library.Thumbs);
        inbox.Changed += () => Ui(InboxState);
        localSendServer = new LocalSendServer(localSend, () => config, () => inbox.Trusted, (name, sender) =>
        {
            inbox.Record(name, sender, "LocalSend");
            Ui(() =>
            {
                tray.ShowBalloonTip(4000, Loc.T("be.receivedTitle"), name, ToolTipIcon.Info);
                Toast(Loc.T("be.received", name));
                InboxState();
            });
        }, ConfirmIncomingAsync, peer =>
        {
            inbox.Trust(peer);
            Ui(InboxState);
        });
        localSendServer.ReceiveProgress += data => Ui(() => Send(data));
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
        server = new(queue.Consumed, name =>
        {
            inbox.Record(name, null, "API");
            Ui(() =>
            {
                tray.ShowBalloonTip(4000, Loc.T("be.receivedTitle"), name, ToolTipIcon.Info);
                Toast(Loc.T("be.received", name));
                InboxState();
            });
        }, Toast);
        server.Archived += library.Downloaded;
        queue.Updated += j =>
        {
            if (j.Status == "ready")
                try { library.Ready(j); } catch (Exception ex) { Toast(ex.Message); }
            Ui(() => Send(new { type = "job_updated", job = j }));
        };
        trayOpen.Click += (_, _) => Restore();
        trayOutbox.Click += (_, _) => Open(config.Outbox);
        trayInbox.Click += (_, _) => Open(config.Inbox);
        trayExit.Click += (_, _) => { exiting = true; Close(); };
        trayMenu.Items.AddRange([trayOpen, trayOutbox, trayInbox, trayExit]);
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
            MapInboxHost();
            core.NavigationStarting += (_, args) => args.Cancel = args.Uri != Home;
            core.NewWindowRequested += (_, args) => args.Handled = true;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.WebMessageReceived += MessageReceived;
            Watch();
            if (config.ReceiveMode != "off") await localSendServer.StartAsync();
            if (listenPipe) _ = SendToHelper.ListenAsync(HandleExternalFiles, lifetime.Token);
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
        localSendServer.RefreshNetwork();
        Ui(() =>
        {
            RefreshAddress();
            if (active) Toast(Loc.T("be.addressChanged"));
            _ = Reconnect();
        });
    }
    void MapInboxHost()
    {
        if (view.CoreWebView2 == null) return;
        Directory.CreateDirectory(config.Inbox);
        view.CoreWebView2.SetVirtualHostNameToFolderMapping("inbox.local", config.Inbox, CoreWebView2HostResourceAccessKind.DenyCors);
    }
    Task<IncomingDecision> ConfirmIncomingAsync(IncomingRequest req, CancellationToken ct)
    {
        if (exiting) return Task.FromResult(IncomingDecision.Reject);
        var tcs = new TaskCompletionSource<IncomingDecision>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (incomingLock) pendingIncoming = (req.Id, tcs);
        var reg = ct.Register(() =>
        {
            bool cleared = false;
            lock (incomingLock)
            {
                if (pendingIncoming?.Id == req.Id) { pendingIncoming = null; cleared = true; }
            }
            if (cleared)
            {
                tcs.TrySetResult(IncomingDecision.Reject);
                Ui(() => Send(new { type = "incoming_closed", id = req.Id }));
            }
        });
        Ui(() =>
        {
            if (!Visible || WindowState == FormWindowState.Minimized) Restore();
            else Activate();
            tray.ShowBalloonTip(4000, Loc.T("be.receivedTitle"), Loc.T("be.incomingPrompt", req.SenderAlias, req.FileCount), ToolTipIcon.Info);
            Send(new { type = "incoming_request", request = req });
        });
        tcs.Task.ContinueWith(_ => reg.Dispose(), TaskScheduler.Default);
        return tcs.Task;
    }
    void ResolveIncoming(string id, IncomingDecision decision)
    {
        TaskCompletionSource<IncomingDecision>? target = null;
        lock (incomingLock)
        {
            if (pendingIncoming?.Id == id)
            {
                target = pendingIncoming.Value.Tcs;
                pendingIncoming = null;
            }
        }
        target?.TrySetResult(decision);
    }
    async Task SyncLocalSendReceiverAsync()
    {
        if (config.ReceiveMode == "off") await localSendServer.StopAsync();
        else if (!localSendServer.Running) await localSendServer.StartAsync();
    }
    object ReceiverInfo() => new
    {
        running = localSendServer.Running,
        port = localSendServer.Port,
        alias = "iSyncDrop HYDB",
        ip = TailscaleHelper.CurrentLan()?.Ip.ToString(),
        mode = config.ReceiveMode,
        pinSet = !string.IsNullOrEmpty(config.ReceivePin)
    };
    void InboxState() => Send(new { type = "inbox", items = inbox.Scan(config.Inbox), trusted = inbox.Trusted, receiver = ReceiverInfo() });
    void RefreshAddress() => Send(new { type = "network", network = TailscaleHelper.Address(config.Port, server.Quick), receiver = ReceiverInfo() });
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
        if (inbox.Untrust(fingerprint)) InboxState();
        Devices();
    }
    static SendFileItem[] CollectQuickFiles(IEnumerable<string> paths)
    {
        const int MaxFiles = 200;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<SendFileItem>();
        void AddFile(string path)
        {
            if (list.Count >= MaxFiles) return;
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists || info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.Attributes.HasFlag(FileAttributes.Hidden)) return;
                if (seen.Add(info.FullName))
                    list.Add(new SendFileItem(info.FullName, info.Name, info.Length));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        foreach (var raw in paths)
        {
            if (list.Count >= MaxFiles) break;
            if (File.Exists(raw)) AddFile(raw);
            else if (Directory.Exists(raw))
            {
                try
                {
                    foreach (var f in Directory.EnumerateFiles(raw, "*", SearchOption.AllDirectories))
                    {
                        if (list.Count >= MaxFiles) break;
                        AddFile(f);
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        return list.ToArray();
    }
    async Task StartQuickDropAsync(string[] paths, string pin)
    {
        var items = CollectQuickFiles(paths);
        if (items.Length == 0) { Toast(Loc.T("be.noFilesToSend")); return; }
        var online = peers;
        if (online.Length == 0)
        {
            try { online = await ScanAsync(null); }
            catch (Exception) { online = []; }
        }
        if (exiting) return;
        if (online.Length >= 2)
        {
            var ordered = online.OrderByDescending(p => library.Selected != null && p.Fingerprint.Equals(library.Selected.Fingerprint, StringComparison.OrdinalIgnoreCase))
                .ThenBy(p => p.Alias).ToArray();
            var batchId = Guid.NewGuid().ToString("N");
            pendingQuickSend = (batchId, items, pin, ordered);
            Send(new
            {
                type = "pick_send_target",
                batchId,
                count = items.Length,
                totalBytes = items.Sum(x => x.Bytes),
                names = items.Take(8).Select(x => x.Name).ToArray(),
                peers = ordered
            });
            return;
        }
        var target = online.Length == 1 ? online[0] : library.Selected;
        if (target == null)
        {
            Toast(Loc.T("be.chooseDeviceFirst"));
            Send(new { type = "open_devices" });
            return;
        }
        if (library.Selected == null)
        {
            library.Choose(target, false);
            Devices();
        }
        _ = RunQuickSendAsync(target, items, pin);
    }
    async Task RunQuickSendAsync(Peer target, SendFileItem[] items, string pin)
    {
        string id = Guid.NewGuid().ToString("N");
        var cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        quickSends[id] = cts;
        Ui(() => Send(new
        {
            type = "quick_send_progress",
            id,
            alias = target.Alias,
            count = items.Length,
            index = 1,
            name = items[0].Name,
            percent = 0,
            mbps = 0d,
            status = "waiting",
            done = false
        }));
        try
        {
            var verified = await localSend.UploadBatch(target, items, pin, (index, total, name, percent, mbps) =>
                Ui(() => Send(new
                {
                    type = "quick_send_progress",
                    id,
                    alias = target.Alias,
                    count = total,
                    index,
                    name,
                    percent,
                    mbps,
                    status = "sending",
                    done = false
                })), cts.Token);
            if (!exiting)
            {
                RememberPeer(verified);
                if (library.Selected != null && library.Selected.Fingerprint.Equals(verified.Fingerprint, StringComparison.OrdinalIgnoreCase) && library.Selected != verified)
                    library.Choose(verified, library.Auto);
                foreach (var sendItem in items) library.RecordDelivered(sendItem.Path, verified);
                Ui(() => { Devices(); Toast(Loc.T("be.quickSent", items.Length, verified.Alias)); });
            }
        }
        catch (Exception ex) when (!exiting)
        {
            string msg = cts.IsCancellationRequested ? Loc.T("be.cancelledTransfer")
                : ex is HttpRequestException or OperationCanceledException ? Loc.T("be.connectFailed")
                : ex.Message;
            Toast(msg);
        }
        finally
        {
            quickSends.TryRemove(id, out _);
            cts.Dispose();
            Ui(() => Send(new { type = "quick_send_progress", id, done = true }));
        }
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
    void HandleExternalFiles(string[] paths)
    {
        Ui(() =>
        {
            Restore();
            if (paths.Length > 0) _ = StartQuickDropAsync(paths, "");
        });
    }
    void State() => Send(new { type = "init_state", config = config with { SendTo = SendToHelper.IsEnabled() }, network = TailscaleHelper.Address(config.Port, server.Quick), receiver = ReceiverInfo(), running = server.Running, jobs = queue.All, preset, ffmpeg = FfmpegService.ToolsAvailable });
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
            if (SendToHelper.IsEnabled() != next.SendTo) SendToHelper.SetEnabled(next.SendTo);
            if (old.Port != next.Port) await FirewallHelper.ChangeAsync(old.Port, next.Port);
            next.Save();
            config = next;
            MapInboxHost();
            Watch();
        }
        catch
        {
            config = old;
            MapInboxHost();
            if (restart) await server.StopAsync();
            if (old.Startup != next.Startup) Startup(old.Startup);
            if (restart) await server.StartAsync(old);
            throw;
        }
        Send(new { type = "saved" });
        LibraryState();
        InboxState();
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
                case "ready":
                    State(); LibraryState(); InboxState(); _ = Reconnect(); await FirewallStatus();
                    if (startupFiles is { Length: > 0 } launchFiles)
                    {
                        startupFiles = null;
                        _ = StartQuickDropAsync(launchFiles, "");
                    }
                    break;
                case "library_refresh": LibraryState(); break;
                case "inbox_refresh": InboxState(); break;
                case "open_inbox": Open(config.Inbox); break;
                case "inbox_open":
                {
                    var full = InboxStore.Resolve(config.Inbox, Str("name"));
                    if (full == null || !File.Exists(full)) throw new IOException(Loc.T("be.inboxNotFound"));
                    Process.Start(new ProcessStartInfo(full) { UseShellExecute = true });
                    break;
                }
                case "inbox_reveal":
                {
                    var full = InboxStore.Resolve(config.Inbox, Str("name"));
                    if (full == null || !File.Exists(full)) throw new IOException(Loc.T("be.inboxNotFound"));
                    Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"/select,\"{full}\"") { UseShellExecute = true });
                    break;
                }
                case "inbox_delete":
                {
                    var name = Str("name");
                    if (!inbox.Delete(config.Inbox, name)) throw new IOException(Loc.T("be.inboxNotFound"));
                    InboxState();
                    Toast(Loc.T("be.inboxDeleted", name));
                    break;
                }
                case "inbox_convert":
                {
                    var name = Str("name");
                    var full = InboxStore.Resolve(config.Inbox, name);
                    if (full == null || !File.Exists(full)) throw new IOException(Loc.T("be.inboxNotFound"));
                    Enqueue([full], preset);
                    Toast(Loc.T("be.inboxQueued", name));
                    break;
                }
                case "incoming_decision":
                {
                    var decision = Str("decision") switch
                    {
                        "trust" => IncomingDecision.AcceptAndTrust,
                        "once" => IncomingDecision.AcceptOnce,
                        _ => IncomingDecision.Reject
                    };
                    ResolveIncoming(Str("id"), decision);
                    break;
                }
                case "trust_peer":
                {
                    var fp = Str("fingerprint");
                    var chosen = peers.Concat(library.Known).FirstOrDefault(p => p.Fingerprint.Equals(fp, StringComparison.OrdinalIgnoreCase))
                        ?? throw new InvalidOperationException(Loc.T("be.deviceNotFound"));
                    inbox.Trust(new TrustedPeer(chosen.Alias, chosen.Ip, chosen.Port, chosen.Fingerprint, chosen.Protocol, DateTimeOffset.UtcNow));
                    InboxState();
                    Toast(Loc.T("be.peerTrusted", chosen.Alias));
                    break;
                }
                case "untrust_peer":
                    if (inbox.Untrust(Str("fingerprint")))
                    {
                        InboxState();
                        Toast(Loc.T("be.peerUntrusted"));
                    }
                    break;
                case "save_receive_security":
                {
                    var next = config with
                    {
                        ReceiveMode = Str("receiveMode"),
                        ReceivePin = m.TryGetProperty("receivePin", out var pinEl) ? (pinEl.GetString() ?? "").Trim() : config.ReceivePin
                    };
                    next.Validate();
                    next.Save();
                    config = next;
                    await SyncLocalSendReceiverAsync();
                    State();
                    InboxState();
                    Toast(Loc.T("be.saved"));
                    break;
                }
                case "discover": await FindDevices(Str("address")); break;
                case "select_peer": await SelectPeer(Str("fingerprint")); break;
                case "forget_peer": ForgetPeer(Str("fingerprint")); break;
                case "auto_send":
                    library.Choose(library.Selected, m.GetProperty("enabled").GetBoolean());
                    Devices(); break;
                case "transfer_files":
                    if (library.Selected == null || !library.Selected.Fingerprint.Equals(Str("fingerprint"), StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException(Loc.T("be.checkTarget"));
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
                case "quick_drop_files":
                    await StartQuickDropAsync(e.AdditionalObjects.OfType<CoreWebView2File>().Select(f => f.Path).ToArray(),
                        m.TryGetProperty("pin", out var qPin) ? (qPin.GetString() ?? "").Trim() : "");
                    break;
                case "quick_pick_files":
                    using (var picker = new OpenFileDialog { Multiselect = true, Filter = "All files|*.*" })
                        if (picker.ShowDialog(this) == DialogResult.OK)
                            await StartQuickDropAsync(picker.FileNames, m.TryGetProperty("pin", out var pPin) ? (pPin.GetString() ?? "").Trim() : "");
                    break;
                case "quick_send_confirm_target":
                {
                    if (pendingQuickSend is { } batch && batch.Id == Str("batchId"))
                    {
                        var fp = Str("fingerprint");
                        var chosen = batch.Candidates.FirstOrDefault(p => p.Fingerprint.Equals(fp, StringComparison.OrdinalIgnoreCase));
                        pendingQuickSend = null;
                        if (chosen != null)
                        {
                            library.Choose(chosen, false);
                            Devices();
                            _ = RunQuickSendAsync(chosen, batch.Items, batch.Pin);
                        }
                    }
                    break;
                }
                case "quick_send_cancel_target":
                    if (pendingQuickSend?.Id == Str("batchId")) pendingQuickSend = null;
                    break;
                case "quick_send_cancel":
                    if (quickSends.TryGetValue(Str("id"), out var qCts)) qCts.Cancel();
                    break;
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
        lock (incomingLock) { pendingIncoming?.Tcs.TrySetResult(IncomingDecision.Reject); pendingIncoming = null; }
        foreach (var kv in quickSends) { try { kv.Value.Cancel(); } catch (ObjectDisposedException) { } }
        lifetime.Cancel();
        NetworkChange.NetworkAddressChanged -= AddressChanged;
        tray.Visible = false;
        watcher?.Dispose();
        await Task.Yield();
        await changes.WaitAsync();
        await Task.WhenAll(queue.ShutdownAsync(), server.StopAsync(), localSendServer.StopAsync());
        if (await scanGate.WaitAsync(TimeSpan.FromSeconds(5))) scanGate.Release();
        await library.DisposeAsync();
        await inbox.DisposeAsync();
        lifetime.Dispose();
        scanGate.Dispose();
        localSend.Dispose();
        tray.Dispose();
        closed = true;
        Close();
    }
}

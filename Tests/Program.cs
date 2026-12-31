using iSyncDrop;
using iSyncDrop.Models;
using iSyncDrop.Services;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;

static class Smoke
{
    static void Check(bool ok, string what)
    {
        if (!ok) throw new Exception(what);
        Console.WriteLine("OK " + what);
    }
    static string Tool(string name, string args)
    {
        using var p = Process.Start(new ProcessStartInfo(name, args) { RedirectStandardOutput = true, UseShellExecute = false })!;
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0) throw new Exception(name);
        return output;
    }
    [STAThread]
    static void Main(string[] args)
    {
        var dir = Directory.CreateTempSubdirectory("iSyncDrop-");
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        var c = new AppConfig { Port = port, Inbox = dir.FullName + "/in", Outbox = dir.FullName + "/out", Done = dir.FullName + "/done", HotFolder = dir.FullName + "/watch" };
        c.Validate();
        try
        {
            if (args.Contains("--discover"))
            {
                var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"iSyncDrop","Library");
                using var client = new LocalSendClient(root);
                var peers=client.Discover(args.Skip(1).FirstOrDefault(),null,CancellationToken.None).GetAwaiter().GetResult();
                Console.WriteLine($"LocalSend devices: {peers.Length}");
                foreach(var p in peers)Console.WriteLine($"{p.Alias} {p.Ip}:{p.Port} {p.Fingerprint[..8]}");
                if(args.Length==3 && peers.Length==1 && peers[0].Fingerprint==args[2])
                {
                    var library=new MediaLibrary(root,c,client);
                    library.Choose(peers[0],false);
                    library.DisposeAsync().AsTask().GetAwaiter().GetResult();
                    Console.WriteLine("Remembered LocalSend peer");
                }
            }
            else if (args.Contains("--ui")) Ui(c);
            else Test(c).GetAwaiter().GetResult();
        }
        finally { dir.Delete(true); }
    }
    static void Ui(AppConfig c)
    {
        Tool("ffmpeg",$"-v error -f lavfi -i testsrc2=size=480x270:rate=15 -t 1 -c:v libx264 -pix_fmt yuv420p \"{Path.Combine(c.Outbox,"Mẫu thử.mp4")}\"");
        Check(MainForm.ProfilePath(AppContext.BaseDirectory) != MainForm.ProfilePath(Path.Combine(AppContext.BaseDirectory, "other")), "separate WebView2 profiles");
        var libraryRoot = Path.Combine(c.Inbox, "TestLibrary");
        File.WriteAllText(Path.Combine(c.Inbox, "GhiChu.txt"), "hello from iPhone");
        var saved = new Peer("Demo Phone", "127.0.0.1", 53317, "demo-fingerprint", "https");
        using (var seedSend = new LocalSendClient(libraryRoot))
        {
            var seed = new MediaLibrary(libraryRoot, c, seedSend);
            seed.Remember([saved]);
            seed.Choose(saved, false);
            seed.DisposeAsync().AsTask().GetAwaiter().GetResult();
            var seedInbox = new InboxStore(libraryRoot, Path.Combine(libraryRoot, "Previews"));
            seedInbox.Record("GhiChu.txt", "Pretty Lemon", "LocalSend");
            seedInbox.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
        Application.EnableVisualStyles();
        using var form = new MainForm(c,libraryRoot);
        form.Shown += async (_, _) =>
        {
            try
            {
                dynamic browser = form.Controls[0];
                for (int i = 0; i < 100; i++)
                {
                    await Task.Delay(120);
                    if (browser.CoreWebView2 != null && await browser.ExecuteScriptAsync("!!window.document.querySelector('#url span')?.textContent.startsWith('http')") == "true") break;
                }
                Check(await browser.ExecuteScriptAsync("document.querySelectorAll('#ratios button').length===5 && !!config && !!document.querySelector('#quickDrop') && !!document.querySelector('#pickTargetDialog')") == "true", "WebView2 init");
                for(int i=0;i<50;i++){
                    if(await browser.ExecuteScriptAsync("!!document.querySelector('#gallery img')?.naturalWidth")=="true")break;
                    await Task.Delay(120);
                }
                Check(await browser.ExecuteScriptAsync("!!document.querySelector('#gallery img')?.naturalWidth")=="true","Library thumbnail");
                await browser.ExecuteScriptAsync("document.querySelector('#settings').click()");
                await Task.Delay(700);
                Check(await browser.ExecuteScriptAsync("document.querySelector('#drawer').open && document.querySelector('#fire').textContent.includes('Firewall')") == "true", "Firewall status");
                await using var stream = File.Create(Path.Combine(AppContext.BaseDirectory, "settings.png"));
                dynamic core = browser.CoreWebView2;
                var format = core.GetType().Assembly.GetType("Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat");
                await core.CapturePreviewAsync(Enum.Parse(format, "Png"), stream);
                await browser.ExecuteScriptAsync("document.querySelector('#drawer').close()");
                await Task.Delay(250);
                await using var main = File.Create(Path.Combine(AppContext.BaseDirectory, "main.png"));
                await core.CapturePreviewAsync(Enum.Parse(format, "Png"), main);
                await browser.ExecuteScriptAsync("document.querySelector('.mediaName').click()");
                await Task.Delay(250);
                Check(await browser.ExecuteScriptAsync("document.querySelector('#mediaDialog').open")=="true","library detail");
                await browser.ExecuteScriptAsync("document.querySelector('#mediaDialog').close()");
                await browser.ExecuteScriptAsync("document.querySelector('#quick').click()");
                await Task.Delay(450);
                Check(await browser.ExecuteScriptAsync("document.querySelector('#connect').open && !current.quick && document.querySelector('#qr').hidden") == "true", "Quick Connect off by default");
                await browser.ExecuteScriptAsync("document.querySelector('#connect').close()");
                Check(await browser.ExecuteScriptAsync("document.querySelectorAll('header svg.lucide').length>0 && !document.querySelector('script[src*=\"://\"]') && !document.querySelector('link[href*=\"://\"]')") == "true", "offline UI assets");
                Check(await browser.ExecuteScriptAsync("typeof setLanguage==='function' && I18N_LANGUAGES.length===10 && document.querySelector('#language').options.length===10 && Array.from(document.querySelectorAll('[data-i18n]')).every(e=>I18N.vi[e.dataset.i18n]!==undefined) && Array.from(document.querySelectorAll('[data-i18n-title]')).every(e=>I18N.vi[e.dataset.i18nTitle]!==undefined) && Array.from(document.querySelectorAll('[data-i18n-placeholder]')).every(e=>I18N.vi[e.dataset.i18nPlaceholder]!==undefined)") == "true", "language selector and i18n keys");
                Check(await browser.ExecuteScriptAsync("(()=>{const v={};for(const [c,d] of Object.entries(I18N)){v[c]=Object.keys(d).length}return Object.values(v).every(n=>n===Object.keys(I18N.vi).length)&&Object.keys(I18N.vi).every(k=>Object.values(I18N).every(d=>typeof d[k]==='string'&&d[k].length>0))})()") == "true", "all languages complete");
                await browser.ExecuteScriptAsync("setLanguage('en')");
                Check(await browser.ExecuteScriptAsync("document.documentElement.lang==='en' && document.querySelector('#settings span').textContent==='Settings' && document.querySelector('#filters [data-filter=all]').textContent==='All' && document.querySelector('#addVideo span').textContent==='Add video' && document.querySelector('#showInbox span').textContent==='Received' && document.querySelector('#devices span').textContent==='Device' && document.querySelector('#deviceMeta').textContent.includes('Remembered')") == "true", "English UI");
                await browser.ExecuteScriptAsync("setLanguage('vi');config.language='vi'");
                Check(await browser.ExecuteScriptAsync("document.querySelector('#settings span').textContent==='Cài đặt' && document.querySelector('#filters [data-filter=all]').textContent==='Tất cả' && document.querySelector('#showInbox span').textContent==='Đã nhận'") == "true", "Vietnamese UI restored");
                await browser.ExecuteScriptAsync("document.querySelector('#showInbox').click()");
                await Task.Delay(250);
                Check(await browser.ExecuteScriptAsync("!document.querySelector('#inboxPane').hidden && document.querySelector('#inboxTotal').textContent==='1' && document.querySelector('#inboxGallery .mediaName')?.textContent==='GhiChu.txt' && document.querySelector('#inboxGallery .note')?.textContent.includes('Pretty Lemon') && document.querySelector('#receiveMode').value==='ask' && !!document.querySelector('#receivePin') && !document.querySelector('#trustCurrentPeer').hidden && document.querySelector('#trustCurrentPeer').textContent.includes('Demo Phone')") == "true", "Inbox received tab");
                await browser.ExecuteScriptAsync("document.querySelector('#showLibrary').click()");
                await Task.Delay(150);
                await browser.ExecuteScriptAsync("document.querySelector('#devices').click()");
                await Task.Delay(300);
                Check(await browser.ExecuteScriptAsync("document.querySelector('#deviceDialog').open && !!document.querySelector('#remembered')") == "true", "device dialog");
                for(int i=0;i<60;i++){
                    if(await browser.ExecuteScriptAsync("document.querySelector('#scanNote').textContent.includes('Đang tìm')===false")=="true")break;
                    await Task.Delay(150);
                }
                Check(await browser.ExecuteScriptAsync("document.querySelector('#remembered .peer strong')?.textContent==='Demo Phone' && document.querySelector('#paired strong')?.textContent==='Demo Phone' && !!document.querySelector('#paired .forgetBtn') && !document.querySelector('#forgetCurrent').hidden && document.querySelector('#deviceMeta').textContent.includes('Đã ghi nhớ')") == "true", "remembered device listed");
                await using (var shot = File.Create(Path.Combine(AppContext.BaseDirectory, "devices.png")))
                    await core.CapturePreviewAsync(Enum.Parse(format, "Png"), shot);
                await browser.ExecuteScriptAsync("document.querySelector('#deviceDialog').close()");
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode = 1; }
            finally { Application.Exit(); }
        };
        Application.Run(form);
    }
    static async Task Test(AppConfig c)
    {
        var web = WebAssets.Root;
        var index = File.ReadAllText(Path.Combine(web, "index.html"));
        Check(index.Contains("iSyncDrop") && !index.Contains("cdn.tailwindcss.com") && !index.Contains("unpkg.com")
            && File.Exists(Path.Combine(web, "vendor", "lucide.min.js")) && File.Exists(Path.Combine(web, "i18n.js")) && File.Exists(WebAssets.PhonePage), "embedded offline web assets");
        Check(Loc.Languages.Length == 10 && Loc.Languages.Any(l => l.Code == "en" && l.Name == "English") && Loc.Languages.Any(l => l.Code == "ja"), "language list");
        Loc.SetLanguage("en");
        Check(Loc.T("be.saved") == "Settings saved" && Loc.T("be.missingFfmpeg", "ffmpeg").Contains("ffmpeg.exe") && Loc.T("be.reconnected", "Phone", "1.2.3.4") == "Reconnected to Phone · 1.2.3.4", "English backend strings");
        Loc.SetLanguage("zh");
        Check(Loc.T("be.saved") == "设置已保存", "Chinese backend strings");
        Loc.SetLanguage("xx");
        Check(Loc.Current == "vi" && Loc.T("be.saved") == "Đã lưu cài đặt", "unsupported language falls back to Vietnamese");
        bool badLanguage = false;
        try { (c with { Language = "xx" }).Validate(); } catch (ArgumentException) { badLanguage = true; }
        Check(badLanguage, "config rejects unknown language");
        var japanese = c with { Language = "ja" };
        Check(JsonSerializer.Deserialize<AppConfig>(JsonSerializer.Serialize(japanese, AppConfig.Json), AppConfig.Json)!.Language == "ja", "language persisted in config");
        Loc.SetLanguage("vi");
        var lan = new Lan(IPAddress.Parse("192.168.1.147"), 25, "test");
        var ctx = new DefaultHttpContext();
        ctx.Request.Host = new HostString("192.168.1.147", c.Port);
        ctx.Connection.LocalIpAddress = lan.Ip;
        ctx.Connection.RemoteIpAddress = IPAddress.Parse("192.168.1.200");
        Check(!LocalApiServer.QuickRequest(ctx,null), "key required by default");
        Check(LocalApiServer.QuickRequest(ctx,lan), "same LAN");
        ctx.Request.Headers.Origin = "https://example.org";
        Check(!LocalApiServer.QuickRequest(ctx,lan), "cross-origin blocked");
        ctx.Request.Headers.Clear();
        ctx.Request.Host = new HostString("example.org");
        Check(!LocalApiServer.QuickRequest(ctx,lan), "foreign host blocked");
        ctx.Request.Host = new HostString(Environment.MachineName+".local",c.Port);
        Check(LocalApiServer.QuickRequest(ctx,lan), "local hostname");
        foreach (var ip in new[]{"192.168.1.40","192.168.2.200","100.65.1.1","8.8.8.8","::1"})
            Check(!lan.Allows(lan.Ip,IPAddress.Parse(ip)), "reject "+ip);
        Check(!lan.Allows(IPAddress.Loopback,lan.Ip), "different adapter");
        var address = JsonSerializer.SerializeToElement(TailscaleHelper.Address(c.Port,lan));
        Check(address.GetProperty("qr").GetString()!.StartsWith("data:image/png;base64,iVBOR") &&
            address.GetProperty("url").GetString()==$"http://{lan.Ip}:{c.Port}", "local QR");
        var rules = new HashSet<int>();
        int calls = 0;
        Task<int> Run(ProcessStartInfo start)
        {
            calls++;
            Check(start.Verb == "runas" && start.UseShellExecute && start.CreateNoWindow, "UAC flags");
            if (start.FileName.EndsWith("netsh.exe"))
            {
                Check(start.Arguments.Contains("localport=5050"), "add rule"); rules.Add(5050);
            }
            else
            {
                string script = Encoding.Unicode.GetString(Convert.FromBase64String(start.Arguments.Split(' ').Last()));
                Check(script.Contains("localport=5051") && script.Contains("delete rule name=iSyncDrop_TCP_5050"), "migration");
                rules.Remove(5050); rules.Add(5051);
            }
            return Task.FromResult(0);
        }
        await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => FirewallHelper.ApplyAsync(null, 5050, rules.Contains, Run)));
        Check(calls == 1, "no duplicate prompts");
        await FirewallHelper.ApplyAsync(5050, 5051, rules.Contains, Run);
        Check(calls == 2 && rules.SetEquals([5051]), "one migration prompt");
        var input = Path.Combine(c.HotFolder, "Thử 1.mp4");
        Tool("ffmpeg", $"-v error -f lavfi -i testsrc2=size=320x240:rate=24 -f lavfi -i sine=frequency=500 -t 0.5 -c:v libx264 -pix_fmt yuv420p -c:a aac \"{input}\"");
        foreach (var preset in new VideoPreset[] { new(), new("9:16"), new("16:9", "crop"), new("4:5", "pad"), new("1:1"), new(Light: true) })
        {
            var job = new VideoJob(input, preset, c.Outbox);
            await FfmpegService.ConvertAsync(job, () => { });
            string info = Tool("ffprobe", $"-v error -show_streams -of json \"{job.Output}\"");
            var streams = JsonDocument.Parse(info).RootElement.GetProperty("streams");
            var video = streams[0];
            var dim = preset.Size ?? (320, 240);
            Check(video.GetProperty("width").GetInt32() == dim.Item1 && video.GetProperty("height").GetInt32() == dim.Item2 &&
                video.GetProperty("pix_fmt").GetString() == "yuv420p" && video.GetProperty("codec_name").GetString() == "h264" &&
                streams[1].GetProperty("codec_name").GetString() == "aac" && (preset.Size != null || job.Info.Contains("Remux") != preset.Light), job.Info + " " + preset.Ratio);
        }
        var queue = new JobQueueManager();
        var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        queue.Updated += j => { if (j.Status == "ready") ready.TrySetResult(true); };
        using (var watcher = new FolderWatcherService(c.HotFolder, path => queue.Add(path, new(), c.Done), Console.WriteLine))
        {
            File.Copy(input, Path.Combine(c.HotFolder, "new.mp4"));
            Check(await ready.Task.WaitAsync(TimeSpan.FromSeconds(12)) && queue.All.Count() == 1, "Hot Folder to queue");
        }
        queue.Add(input, new("9:16"), c.Done);
        var last = queue.All.Single(j => j.Source == input);
        queue.Cancel(last.Id);
        await queue.ShutdownAsync();
        Check(last.Status == "cancelled" && !File.Exists(last.Output + ".part"), "cancel and clean");
        var consumed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var s = new LocalApiServer(path => consumed.TrySetResult(path), Console.WriteLine, Console.WriteLine);
        await s.StartAsync(c, true);
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{c.Port}/api/") };
            Check((await http.GetFromJsonAsync<JsonElement>("ping")).GetProperty("pendingFiles").GetInt32() == 6, "ping");
            Check((await http.GetAsync("list")).StatusCode == HttpStatusCode.Unauthorized, "secret");
            Check((await http.GetAsync("/")).StatusCode == HttpStatusCode.Unauthorized, "phone page locked");
            http.DefaultRequestHeaders.Add("X-Secret-Key", c.SecretKey);
            Check((await http.GetStringAsync("/")).Contains("Gửi ảnh và video"), "phone page");
            var list = await http.GetFromJsonAsync<JsonElement>("list");
            string pending = list[1].GetProperty("downloadUrl").GetString()!;
            string ack = list[1].GetProperty("savedUrl").GetString()!;
            Check((await http.GetByteArrayAsync(pending)).LongLength == list[1].GetProperty("bytes").GetInt64()
                && !consumed.Task.IsCompleted, "download waits for Photos");
            Check((await http.PostAsync(ack+"bad",null)).StatusCode == HttpStatusCode.Conflict,"stale confirmation rejected");
            Check((await http.PostAsync(ack,null)).IsSuccessStatusCode && consumed.Task.IsCompleted,"Photos save archived");
            Check((await http.PostAsync(ack,null)).StatusCode==HttpStatusCode.NotFound,"duplicate confirmation ignored");
            consumed=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            string url = list[0].GetProperty("downloadUrl").GetString() + "?consume=true";
            http.DefaultRequestHeaders.Range = new(0, 9);
            Check((await http.GetByteArrayAsync("latest?consume=true")).Length == 10 && !consumed.Task.IsCompleted, "partial range");
            http.DefaultRequestHeaders.Range = null;
            await http.GetByteArrayAsync(url);
            var moved = await consumed.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Check(!File.Exists(moved) && File.Exists(Path.Combine(c.Done, Path.GetFileName(moved))), "consume");
            using var body = new ByteArrayContent([1, 2]);
            body.Headers.Add("X-File-Name", "raw.mov");
            (await http.PostAsync("upload", body)).EnsureSuccessStatusCode();
            using var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent([3]), "file", "photo.jpg");
            (await http.PostAsync("upload", form)).EnsureSuccessStatusCode();
            Check(Directory.GetFiles(c.Inbox).Length == 2, "both upload types");
            using var bad = new ByteArrayContent([3]);
            bad.Headers.Add("X-File-Name", "..%5Cbad.txt");
            Check((await http.PostAsync("upload", bad)).StatusCode == HttpStatusCode.BadRequest, "reject traversal");
        }
        finally { await s.StopAsync(); }
        await TransferTest(c,input);
        await ReceiveLocalSendTest(c, input);
    }

    static async Task ReceiveLocalSendTest(AppConfig c, string input)
    {
        var root = Directory.CreateDirectory(Path.Combine(c.Inbox, "ls-recv")).FullName;
        var recvInbox = Directory.CreateDirectory(Path.Combine(root, "inbox")).FullName;
        var lsCfg = c with { Inbox = recvInbox, ReceiveMode = "ask", ReceivePin = "" };
        var nextDecision = IncomingDecision.Reject;
        int confirmCalls = 0;
        var trustedList = new List<TrustedPeer>();
        using var receiverIdentity = new LocalSendClient(Path.Combine(root, "server"));
        using var senderClient = new LocalSendClient(Path.Combine(root, "sender"));
        var receivedFiles = new List<(string Name, string Alias)>();
        var lsServer = new LocalSendServer(receiverIdentity, () => lsCfg, () => trustedList.ToArray(),
            (name, alias) => receivedFiles.Add((name, alias)),
            (_, _) => { confirmCalls++; return Task.FromResult(nextDecision); },
            tp => { trustedList.RemoveAll(x => x.Fingerprint.Equals(tp.Fingerprint, StringComparison.OrdinalIgnoreCase)); trustedList.Add(tp); });
        Check(await lsServer.StartAsync(0, loopbackOnly: true) && lsServer.Running && lsServer.Port > 0, "LocalSendServer started");
        try
        {
            using var handler = new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true };
            using var http = new HttpClient(handler) { BaseAddress = new Uri($"https://127.0.0.1:{lsServer.Port}/api/localsend/v2/") };

            var info = await http.GetFromJsonAsync<JsonElement>("info");
            Check(info.GetProperty("alias").GetString() == "iSyncDrop HYDB"
                && info.GetProperty("fingerprint").GetString() == receiverIdentity.Fingerprint
                && info.GetProperty("port").GetInt32() == lsServer.Port, "LocalSendServer info");

            var peer = await senderClient.Register("127.0.0.1", lsServer.Port, default, "https");
            Check(peer.Alias == "iSyncDrop HYDB" && peer.Fingerprint == receiverIdentity.Fingerprint, "LocalSendServer register");

            // Safe HTTP -> HTTPS upgrade with case-insensitive fingerprint match in Verify().
            var staleHttp = peer with { Protocol = "http", Fingerprint = peer.Fingerprint.ToUpperInvariant() };
            var upgraded = await senderClient.Verify(staleHttp, default);
            Check(upgraded.Protocol == "https" && upgraded.Fingerprint == peer.Fingerprint, "Verify upgrades HTTP to HTTPS on matching fingerprint");

            // Ask mode: declined request is rejected with 403 and no file saved.
            bool declined = false;
            try
            {
                await using var fs = File.OpenRead(input);
                await senderClient.Upload(peer, "IMG_0001.MOV", fs, "", _ => { }, default);
            }
            catch (IOException) { declined = true; }
            Check(declined && receivedFiles.Count == 0 && confirmCalls == 1, "LocalSendServer ask mode decline rejected");

            // Ask mode: AcceptOnce allows this send without adding to trusted list.
            nextDecision = IncomingDecision.AcceptOnce;
            var expectedBytes = File.ReadAllBytes(input);
            await using (var fs = File.OpenRead(input))
                await senderClient.Upload(peer, "IMG_0001.MOV", fs, "", _ => { }, default);
            Check(receivedFiles.Count == 1 && receivedFiles[0].Name == "IMG_0001.MOV" && trustedList.Count == 0
                && File.ReadAllBytes(Path.Combine(recvInbox, "IMG_0001.MOV")).SequenceEqual(expectedBytes), "LocalSendServer receive file");

            // Duplicate file name should not overwrite existing file.
            await using (var fs = File.OpenRead(input))
                await senderClient.Upload(peer, "IMG_0001.MOV", fs, "", _ => { }, default);
            Check(receivedFiles.Count == 2 && Directory.GetFiles(recvInbox).Length == 2, "LocalSendServer duplicate file preserved");

            // PIN protection: missing/wrong PIN returns 401, correct PIN passes, 5 failures trigger 429 lockout.
            lsCfg = lsCfg with { ReceiveMode = "auto", ReceivePin = "2468" };
            var pinBody = new { info = new { alias = "Pretty Lemon" }, files = new { f1 = new { id = "f1", fileName = "pin.txt", size = 3, fileType = "text/plain" } } };
            Check((await http.PostAsJsonAsync("prepare-upload", pinBody)).StatusCode == HttpStatusCode.Unauthorized, "LocalSendServer missing PIN 401");
            Check((await http.PostAsJsonAsync("prepare-upload?pin=2468", pinBody)).IsSuccessStatusCode, "LocalSendServer valid PIN 200");
            for (int i = 0; i < 5; i++)
                Check((await http.PostAsJsonAsync("prepare-upload?pin=0000", pinBody)).StatusCode == HttpStatusCode.Unauthorized, "LocalSendServer wrong PIN 401");
            Check((await http.PostAsJsonAsync("prepare-upload?pin=2468", pinBody)).StatusCode == HttpStatusCode.TooManyRequests, "LocalSendServer PIN rate limit 429");

            // First-time AcceptAndTrust -> future sends auto-accept without prompting in ask mode AND allowed in trusted-only mode.
            lsCfg = lsCfg with { ReceiveMode = "ask", ReceivePin = "" };
            var senderSrv = new LocalSendServer(senderClient, () => lsCfg with { ReceiveMode = "auto" }, () => [], (_, _) => { });
            Check(await senderSrv.StartAsync(0, loopbackOnly: true), "LocalSendServer mock sender started");
            try
            {
                var senderBody = new
                {
                    info = new { alias = "Pretty Lemon", fingerprint = senderClient.Fingerprint, port = senderSrv.Port, protocol = "https" },
                    files = new { f1 = new { id = "f1", fileName = "trusted.txt", size = 3, fileType = "text/plain" } }
                };
                int beforeTrust = confirmCalls;
                nextDecision = IncomingDecision.AcceptAndTrust;
                Check((await http.PostAsJsonAsync("prepare-upload", senderBody)).IsSuccessStatusCode, "LocalSendServer accept and trust first time");
                Check(confirmCalls == beforeTrust + 1 && trustedList.Any(t => t.Fingerprint == senderClient.Fingerprint), "LocalSendServer sender saved as trusted");

                // Second send from the same trusted device auto-accepts with ZERO prompts!
                nextDecision = IncomingDecision.Reject;
                Check((await http.PostAsJsonAsync("prepare-upload", senderBody)).IsSuccessStatusCode, "LocalSendServer trusted auto-accepts next send");
                Check(confirmCalls == beforeTrust + 1, "LocalSendServer no prompt for trusted device");

                // Trusted-only mode: trusted device passes, unknown device rejected with 403.
                lsCfg = lsCfg with { ReceiveMode = "trusted", ReceivePin = "" };
                Check((await http.PostAsJsonAsync("prepare-upload", senderBody)).IsSuccessStatusCode, "LocalSendServer trusted-only allows trusted");
                Check((await http.PostAsJsonAsync("prepare-upload", pinBody)).StatusCode == HttpStatusCode.Forbidden, "LocalSendServer trusted-only rejects unknown");
            }
            finally { await senderSrv.StopAsync(); }

            // Off mode rejects incoming transfers.
            lsCfg = lsCfg with { ReceiveMode = "off", ReceivePin = "" };
            Check((await http.PostAsJsonAsync("prepare-upload", pinBody)).StatusCode == HttpStatusCode.Forbidden, "LocalSendServer off mode 403");
            lsCfg = lsCfg with { ReceiveMode = "auto", ReceivePin = "" };

            // Config validation rejects invalid ReceiveMode and ReceivePin.
            bool badMode = false, badPin = false;
            try { (c with { ReceiveMode = "nope" }).Validate(); } catch (ArgumentException) { badMode = true; }
            try { (c with { ReceivePin = "12 34" }).Validate(); } catch (ArgumentException) { badPin = true; }
            Check(badMode && badPin, "config validates receive mode and PIN");

            // Multi-file batch upload (3 files of different types in one LocalSend v2 session).
            lsCfg = lsCfg with { ReceiveMode = "auto", ReceivePin = "" };
            var batchDir = Directory.CreateDirectory(Path.Combine(root, "batch")).FullName;
            var fA = Path.Combine(batchDir, "photo.jpg"); File.WriteAllBytes(fA, [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3]);
            var fB = Path.Combine(batchDir, "doc.txt"); File.WriteAllText(fB, "hello batch");
            var fC = Path.Combine(batchDir, "clip.mp4"); File.Copy(input, fC);
            var batchItems = new[] { fA, fB, fC }.Select(p => new SendFileItem(p, Path.GetFileName(p), new FileInfo(p).Length)).ToArray();
            int beforeBatch = receivedFiles.Count;
            int maxIndexSeen = 0;
            await senderClient.UploadBatch(peer, batchItems, "", (idx, total, _, _, _) => { if (total == 3 && idx > maxIndexSeen) maxIndexSeen = idx; }, default);
            Check(receivedFiles.Count == beforeBatch + 3 && maxIndexSeen == 3
                && File.ReadAllText(Path.Combine(recvInbox, "doc.txt")) == "hello batch"
                && File.ReadAllBytes(Path.Combine(recvInbox, "photo.jpg")).SequenceEqual(File.ReadAllBytes(fA)), "LocalSendClient multi-file batch upload");

            // Empty prepare-upload returns 204.
            var emptyPrep = await http.PostAsJsonAsync("prepare-upload", new { info = new { alias = "Pretty Lemon" }, files = new { } });
            Check(emptyPrep.StatusCode == HttpStatusCode.NoContent, "LocalSendServer empty prepare-upload 204");

            // Path traversal rejected.
            var badPrep = await http.PostAsJsonAsync("prepare-upload", new
            {
                info = new { alias = "Pretty Lemon" },
                files = new { f1 = new { id = "f1", fileName = "../evil.txt", size = 3, fileType = "text/plain" } }
            });
            Check(badPrep.StatusCode == HttpStatusCode.BadRequest, "LocalSendServer reject path traversal");

            // Prepare + bad token rejected + cancel invalidates session.
            var prepRes = await http.PostAsJsonAsync("prepare-upload", new
            {
                info = new { alias = "Pretty Lemon" },
                files = new { f1 = new { id = "f1", fileName = "note.txt", size = 5, fileType = "text/plain" } }
            });
            prepRes.EnsureSuccessStatusCode();
            var prepJson = await prepRes.Content.ReadFromJsonAsync<JsonElement>();
            string sid = prepJson.GetProperty("sessionId").GetString()!;
            string tok = prepJson.GetProperty("files").GetProperty("f1").GetString()!;
            var badTok = await http.PostAsync($"upload?sessionId={sid}&fileId=f1&token=WRONG", new ByteArrayContent([1, 2, 3, 4, 5]));
            Check(badTok.StatusCode == HttpStatusCode.Forbidden, "LocalSendServer reject bad token");
            (await http.PostAsync($"cancel?sessionId={sid}", null)).EnsureSuccessStatusCode();
            var afterCancel = await http.PostAsync($"upload?sessionId={sid}&fileId=f1&token={tok}", new ByteArrayContent([1, 2, 3, 4, 5]));
            Check(afterCancel.StatusCode == HttpStatusCode.Forbidden, "LocalSendServer cancel invalidates session");
        }
        finally { await lsServer.StopAsync(); }
        Check(!lsServer.Running, "LocalSendServer stopped cleanly");

        // InboxStore metadata, filtering, traversal protection, and deletion.
        var metaRoot = Path.Combine(root, "meta");
        var thumbs = Path.Combine(metaRoot, "Previews");
        File.WriteAllBytes(Path.Combine(recvInbox, "partial.part"), [1, 2, 3]);
        await using (var store = new InboxStore(metaRoot, thumbs))
        {
            store.Record("IMG_0001.MOV", "Pretty Lemon", "LocalSend");
            store.Trust(new TrustedPeer("Pretty Lemon", "192.168.1.25", 53317, "fp-abc", "https", DateTimeOffset.UtcNow));
            var items = store.Scan(recvInbox);
            Check(items.Length == 5 && items.All(x => !x.Name.EndsWith(".part")), "InboxStore ignores .part");
            var first = items.Single(x => x.Name == "IMG_0001.MOV");
            Check(first.Sender == "Pretty Lemon" && first.Via == "LocalSend" && first.Kind == "video" && first.CanConvert, "InboxStore metadata and video kind");
            Check(InboxStore.Resolve(recvInbox, "../outside.txt") == null && InboxStore.Resolve(recvInbox, "IMG_0001.MOV") != null, "InboxStore path safety");
        }
        await using (var store2 = new InboxStore(metaRoot, thumbs))
        {
            var items = store2.Scan(recvInbox);
            Check(items.Single(x => x.Name == "IMG_0001.MOV").Sender == "Pretty Lemon", "InboxStore metadata persisted");
            Check(store2.Trusted.Single().Fingerprint == "fp-abc", "InboxStore trusted peer persisted");
            Check(store2.Untrust("fp-abc") && store2.Trusted.Length == 0, "InboxStore untrust peer");
            Check(store2.Delete(recvInbox, "IMG_0001.MOV") && !File.Exists(Path.Combine(recvInbox, "IMG_0001.MOV")), "InboxStore delete file");
            Check(store2.Scan(recvInbox).Length == 4, "InboxStore scan after delete");
        }

        // SendTo named pipe forwarding test.
        string testPipe = "iSyncDrop_TestPipe_" + Guid.NewGuid().ToString("N");
        var forwarded = new TaskCompletionSource<string[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var pipeCts = new CancellationTokenSource();
        var pipeTask = SendToHelper.ListenAsync(files => forwarded.TrySetResult(files), pipeCts.Token, testPipe);
        await Task.Delay(80);
        Check(SendToHelper.TryForwardToRunningInstance(["C:\\a.mp4", "C:\\b.jpg"], testPipe), "SendToHelper forwards files over pipe");
        var gotFiles = await forwarded.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Check(gotFiles.SequenceEqual(["C:\\a.mp4", "C:\\b.jpg"]), "SendToHelper received exact file list");
        pipeCts.Cancel();
        try { await pipeTask; } catch (OperationCanceledException) { }

        // ImageCompat: FFmpeg non-standard 1x2/1x2/1x2 JPEG normalized to standard 4:2:0; standard JPEG untouched.
        var badJpg = Path.Combine(root, "lavc_bad.jpg");
        Tool("ffmpeg", $"-v error -y -f lavfi -i testsrc2=size=64x64:rate=1 -frames:v 1 -pix_fmt yuvj444p -q:v 2 \"{badJpg}\"");
        var fixedJpg = ImageCompat.NormalizeForIosIfNeeded(badJpg);
        if (ImageCompat.NeedsIosJpegFix(badJpg))
        {
            Check(fixedJpg != null && File.Exists(fixedJpg) && !ImageCompat.NeedsIosJpegFix(fixedJpg), "ImageCompat normalizes non-standard FFmpeg JPEG");
            Check(ImageCompat.NormalizeForIosIfNeeded(fixedJpg!) == null, "ImageCompat leaves standard JPEG untouched");
            File.Delete(fixedJpg!);
        }
        else
        {
            Check(fixedJpg == null, "ImageCompat leaves standard JPEG untouched");
        }
    }

    static async Task TransferTest(AppConfig c,string input)
    {
        var root=Directory.CreateDirectory(Path.Combine(c.Inbox,"history")).FullName;
        c=c with{Outbox=Path.Combine(root,"out"),Done=Path.Combine(root,"done")};
        c.Validate();
        var source=Path.Combine(c.Outbox,"Demo thử.mp4");
        File.Copy(input,source);
        using var sender=new LocalSendClient(root);
        using var receiver=new LocalSendClient(Path.Combine(root,"peer"));
        var builder=WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k=>{k.Listen(IPAddress.Loopback,0);k.Listen(IPAddress.Loopback,0,o=>o.UseHttps(receiver.Identity));});
        await using var app=builder.Build();
        const string prefix="/api/localsend/v2/";
        int sent=0;
        string id="";
        bool refuse=true;
        app.MapPost(prefix+"register",()=>new {alias="Mock Phone",fingerprint="phone-id",version="2.2"});
        app.MapPost(prefix+"prepare-upload",(JsonElement body)=>{
            if(refuse)return Results.StatusCode(403);
            var file=body.GetProperty("files").EnumerateObject().Single();
            id=file.Name;
            if(file.Value.GetProperty("size").GetInt64()!=new FileInfo(input).Length)return Results.BadRequest();
            return Results.Ok(new {sessionId="a+b",files=new Dictionary<string,string>{{id,"A/B+"}}});
        });
        app.MapPost(prefix+"upload",async (HttpRequest req,string sessionId,string fileId,string token)=>{
            using var bytes=new MemoryStream();
            await req.Body.CopyToAsync(bytes);
            if(sessionId!="a+b" || fileId!=id || token!="A/B+" || !bytes.ToArray().SequenceEqual(File.ReadAllBytes(input)))return Results.BadRequest();
            sent++;return Results.Ok();
        });
        await app.StartAsync();
        try
        {
            int Port(string scheme)=>new Uri(app.Urls.Single(x=>x.StartsWith(scheme+":"))).Port;
            var phone=await sender.Register("127.0.0.1",Port("http"),default);
            var secure=await sender.Register("127.0.0.1",Port("https"),default);
            Check(phone.Protocol=="http" && secure.Fingerprint==receiver.Fingerprint,"HTTP and HTTPS LocalSend v2");
            async Task Until(Func<bool> test)
            {
                for(int i=0;i<150&&!test();i++)await Task.Delay(80);
                if(!test())throw new Exception("Transfer timeout");
            }
            string key;
            await using(var store=new MediaLibrary(root,c,sender))
            {
                store.Scan(c);key=store.All.Single().Id;
                await Until(()=>store.Get(key).Thumb);
                store.Choose(phone,false);store.Enqueue(key,"",false);
                await Until(()=>store.Get(key).State=="error");
                Check(File.Exists(source)&&sent==0,"refusal keeps Outbox");
                refuse=false;store.Enqueue(key,"",false);
                await Until(()=>store.Get(key).Archived);
                Check(!File.Exists(source)&&File.Exists(store.Get(key).Path)&&sent==1,"verified upload and Done");
            }
            await using(var store=new MediaLibrary(root,c,sender))
            {
                store.Scan(c);
                Check(store.All.Single().History.Single().Device==phone.Alias && store.Selected==phone,"persistent history and device");
                bool duplicate=false;
                try{store.Enqueue(key,"",false);}catch(InvalidOperationException){duplicate=true;}
                Check(duplicate,"duplicate blocked");
                store.Choose(secure,false);store.Enqueue(key,"",true);
                await Until(()=>store.Get(key).History.Length==2);
                Check(sent==2,"HTTPS resend from Done");
                await Until(()=>store.Get(key).State=="sent");
                await Task.Delay(80);
                store.Choose(phone with { Fingerprint="wrong-device" },false);
                store.Enqueue(key,"",true);
                await Until(()=>store.Get(key).State=="error");
                Check(sent==2 && store.Get(key).History.Length==2,"wrong peer refused, history intact");
                await Task.Delay(80);
                store.Choose(phone,true);
                var next=new VideoJob(input,new(),c.Outbox);
                File.Copy(input,next.Output);
                store.Ready(next);
                await Until(()=>store.All.Any(i=>i.Id!=key && i.Archived));
                Check(sent==3,"automatic delivery of new conversion");
                Check(store.Known.Any(p=>p.Fingerprint==phone.Fingerprint) && store.Known.Any(p=>p.Fingerprint==secure.Fingerprint),"chosen devices remembered");
                var moved=phone with { Ip="10.9.8.7" };
                Check(store.Reconnect([phone with { Fingerprint="other" }])==null,"reconnect requires same fingerprint");
                Check(store.Reconnect([phone with { Protocol="https" }])==null,"reconnect requires same protocol");
                var back=store.Reconnect([moved]);
                Check(back==moved && store.Selected==moved && store.Known.Any(k=>k.Fingerprint==moved.Fingerprint && k.Ip=="10.9.8.7"),"reconnect remembered device by fingerprint");
                var quickId=store.All.First(i=>i.Id!=key).Id;
                var quickBefore=store.Get(quickId).History.Length;
                Check(store.RecordDelivered(store.Get(quickId).Path,phone) && store.Get(quickId).History.Length==quickBefore+1 && store.Get(quickId).State=="sent","quick send records history");
                Check(!store.RecordDelivered(Path.Combine(root,"outside-library.mp4"),phone),"unknown quick file ignored");
            }
            using (var db = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = Path.Combine(root, "library.db"), Pooling = false }.ToString()))
            {
                db.Open();
                using var cmd = db.CreateCommand();
                cmd.CommandText = "DELETE FROM library WHERE id='peers'";
                cmd.ExecuteNonQuery();
            }
            await using(var store=new MediaLibrary(root,c,sender))
            {
                Check(store.Selected?.Ip=="10.9.8.7" && store.Known.Any(k=>k.Fingerprint==phone.Fingerprint && k.Ip=="10.9.8.7"),"remembered device persisted across restart");
                store.Forget(phone.Fingerprint);
                Check(store.Selected==null && store.Known.All(k=>k.Fingerprint!=phone.Fingerprint),"forget remembered device");
            }
        }
        finally {await app.StopAsync();}
    }
}


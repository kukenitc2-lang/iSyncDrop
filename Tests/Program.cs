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
        var saved = new Peer("Demo Phone", "127.0.0.1", 53317, "demo-fingerprint", "https");
        using (var seedSend = new LocalSendClient(libraryRoot))
        {
            var seed = new MediaLibrary(libraryRoot, c, seedSend);
            seed.Remember([saved]);
            seed.Choose(saved, false);
            seed.DisposeAsync().AsTask().GetAwaiter().GetResult();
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
                Check(await browser.ExecuteScriptAsync("document.querySelectorAll('#ratios button').length===5 && !!config") == "true", "WebView2 init");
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
                Check(await browser.ExecuteScriptAsync("document.documentElement.lang==='en' && document.querySelector('#settings span').textContent==='Settings' && document.querySelector('#filters [data-filter=all]').textContent==='All' && document.querySelector('#addVideo span').textContent==='Add video' && document.querySelector('#devices span').textContent==='Device' && document.querySelector('#deviceMeta').textContent.includes('Remembered')") == "true", "English UI");
                await browser.ExecuteScriptAsync("setLanguage('vi');config.language='vi'");
                Check(await browser.ExecuteScriptAsync("document.querySelector('#settings span').textContent==='Cài đặt' && document.querySelector('#filters [data-filter=all]').textContent==='Tất cả'") == "true", "Vietnamese UI restored");
                await browser.ExecuteScriptAsync("document.querySelector('#devices').click()");
                await Task.Delay(300);
                Check(await browser.ExecuteScriptAsync("document.querySelector('#deviceDialog').open && !!document.querySelector('#remembered')") == "true", "device dialog");
                for(int i=0;i<60;i++){
                    if(await browser.ExecuteScriptAsync("document.querySelector('#scanNote').textContent.includes('Đang tìm')===false")=="true")break;
                    await Task.Delay(150);
                }
                Check(await browser.ExecuteScriptAsync("document.querySelector('#remembered .peer strong')?.textContent==='Demo Phone' && document.querySelector('#paired strong')?.textContent==='Demo Phone' && document.querySelector('#deviceMeta').textContent.includes('Đã ghi nhớ')") == "true", "remembered device listed");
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


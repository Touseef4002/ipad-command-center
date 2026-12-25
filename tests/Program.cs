using CommandCenter;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using NAudio.CoreAudioApi;
using Windows.Media.Control;
using Windows.UI.Notifications.Management;

static void Check(bool value, string label)
{
    if (!value) throw new Exception(label);
    Console.WriteLine("PASS " + label);
}
if (args.Contains("--browser"))
{
    var settings = new Settings { Presets = [
        new(Guid.NewGuid(),"Disconnected fixture","offline","Offline output",50,false,[])
    ] };
    string? challenge = null;
    var fixture = new Server(settings, () => {}, () => true, (key, code) => {
        challenge = key;
        Console.WriteLine(code);
    });
    fixture.ViewerChanged += () => settings.FollowApps["C:/Fixture.exe"] = settings.Profiles[0].Id;
    await using var web = fixture.Build(0);
    await web.StartAsync();
    settings.Origin = web.Urls.Single();
    Console.WriteLine(settings.Origin);
    var answer = await Console.In.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30));
    if (challenge == null || answer != "approve") throw new InvalidOperationException();
    fixture.Decide(challenge,true);
    await Console.In.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(120));
    fixture.Revoke();
    await web.StopAsync();
    return;
}
if (args.Contains("--desktop")) await DesktopChecks.Run();
if (args.Contains("--activity")) await ActivityChecks.Run(Check);
var measure = args.Contains("--measure");
var publicAccess = new GitHubAccess(["Touseef4002/ipad-command-center"],null);
if (args.Contains("--github") && !measure)
{
    var feed = new GitHubFeed(publicAccess,GitHubFeed.Client);
    var publicRepo = (await feed.Poll(DateTimeOffset.UtcNow.ToUnixTimeSeconds(),default)).Single();
    Check(publicRepo.Build.Error==null && publicRepo.Build.Status!=null,"live public Actions status");
}
var now = DateTimeOffset.UtcNow;
var config = new Settings();
var pair = new Pairing(config, () => {}, () => now);
var (secret, _) = pair.Begin()!.Value;
Check(pair.Claim(secret) == "" && pair.Begin() == null, "approval required and one pending request");
pair.Decide(secret, true);
now = now.AddSeconds(91);
Check(pair.Claim(secret) == null,"expired approval fails");
Check(!Server.ValidOrigin("http://pc.test") && !Server.ValidOrigin("https://pc.test/abc")
    && Server.ValidOrigin("https://pc.test"), "private HTTPS origin shape");
Check(config.Valid(config.Profiles) && !config.Valid([]),"at least one profile required");
var cycle = new FocusTimer(1000+FocusTimer.CycleSeconds,true);
Check(cycle.At(1000)==new Phase("Focus 1/4",2500) && cycle.At(2500)==new Phase("Break",2800)
    && cycle.At(2800)==new Phase("Focus 2/4",4300) && cycle.At(7899)==new Phase("Focus 4/4",7900)
    && cycle.At(7900)==null,"Pomodoro wake, break and final boundaries");
var restored = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(new Settings { Focus=new(1100,false) }));
Check(restored?.Focus?.At(1099)==new Phase("Countdown",1100) && restored.Focus.At(1100)==null,"countdown survives reload and expires");
var sleep = new SleepTimer(1,5000);
Check(sleep.Safe(5050,4000,true) && !sleep.Safe(4999,4000,true) && !sleep.Safe(6501,5000,true) &&
    !sleep.Safe(5000,1000,true) && !sleep.Safe(5000,4000,false),"sleep timer rejects early, late, stale and changed sessions");
Check(GpuMonitor.Busiest([0,100,200],[700000,500100,100],1000000)==70 &&
    GpuMonitor.Busiest([0],[950000],500000)==100 && GpuMonitor.Busiest([10],[10],1000)==0,
    "busiest GPU engine, elapsed time, saturation and idle");
Check(GpuMonitor.Busiest([5,-1],[0,100],1000)==null && GpuMonitor.Busiest([1],[5],0)==null &&
    GpuMonitor.Busiest([],[],1000)==null,"unreadable or reset GPU clocks are unavailable");
Check(config.Valid([new("Graphics","blue",[new("Activity","gpu"),new("CPU","cpu",Alternate:"gpu")])]) &&
    !config.Valid([new("Test","blue",[new("Bad","macro",[new("gpu")])])]),"GPU is a read-only widget");
var primary = config.Profiles[0];
Check(config.Valid([new("Stats","mint",[new("CPU","cpu",Size:"wide",Alternate:"ram")])])
    && !config.Valid([new("Bad","mint",[new("CPU","cpu",Size:"unknown")])])
    && !config.Valid([new("Bad","mint",[new("CPU","cpu",Alternate:"calculator")])])
    && !config.Valid([new("Bad","mint",[new("Run","calculator",Alternate:"ram")])])
    && !config.Valid([primary,primary with { Name="Copy" }]),"widget spans, safe stack actions and unique profile IDs");
Check(!config.Valid([new("Test","mint",[new("Bad","arbitrary-path")])]),"unapproved actions rejected");
Check(!config.Valid([new("Test","mint",[new("Bad","macro",[new("wait",25),new("wait",10)])])]),"wait budget");
Check(!config.Valid([new("Test","mint",[new("Bad","macro",Enumerable.Repeat(new Step("wait",1),9).ToArray())])]),"eight step limit");
Check(!Actions.Valid(new("Link","Link","file:///C:/","")),"link scheme");
var groups = Mixer.Group(new() {{"missing","Offline"}}, [("a","A",21,false),("a","A",55,true),("b","B",37,true)]);
Check(groups[1].Muted==null && groups[2].Muted==true,"mixed and uniform app mute states");
Check(groups.Length==3 && groups[0].Value==null && groups[1].Value==55 && groups[1].Count==2 && groups[2].Value==37,"per-app grouping and offline pins");
static void Reject(Action attempt,string label)
{
    try { attempt(); }
    catch (ActionFailure) { Check(true,label); return; }
    throw new Exception(label);
}
var speakers = new Playback("test render endpoint","Desk");
var switcher = new OutputSwitcher(Path.Combine(Path.GetTempPath(),"SoundVolumeView.exe"),"fixture",[speakers.Id]);
var start = switcher.Command(speakers);
Check(!start.UseShellExecute && start.ArgumentList.SequenceEqual(["/SetDefault",speakers.Endpoint,"1"]),
    "only fixed multimedia switch arguments");
Reject(()=>switcher.Command(new Playback("other","Desk")),"same display name cannot bypass approval");
Reject(()=>(switcher with {Path="SoundVolumeView.exe"}).Command(speakers),"no utility lookup on PATH");
var fixtureMix = new AudioPreset(Guid.NewGuid(),"Desk",speakers.Id,speakers.Name,45,true,
    [new(Pairing.Digest("A"),33,true),new(Pairing.Digest("B"),99,false),new(Pairing.Digest("C"),60,null)]);
var saved = new Settings { Presets=[fixtureMix] };
Check(saved.PresetName("  Headphones ")=="Headphones","trim preset name");
Reject(()=>saved.PresetName("desk"),"duplicate preset refused");
Reject(()=>saved.PresetName("  "),"blank preset refused");
Reject(()=>(fixtureMix with {Level=101}).Validate(),"unsafe saved volume refused");
try { saved.StorePresets([],()=>throw new IOException()); } catch (IOException) { }
var loaded = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(saved))!.Presets.Single();
Check(loaded.Muted && loaded.Apps.SequenceEqual(fixtureMix.Apps),"preset rollback and mute persistence");
Check(loaded.ApplyApps(a=>a.Muted).Contains("Apps set 1 · 1 inactive · 1 unconfirmed") &&
    loaded.ApplyApps(_=>true)=="Preset applied","inactive and failed restores counted separately");
Reject(()=>GitHubAccess.Create(["a/.."],"",null),"reject unsafe repository path");
Check(config.Valid([new("Dev","blue",[new("Checks","github",Alternate:"codex")])]) &&
    !config.Valid([new("Dev","blue",[new("Run","macro",[new("github")])])]),"activity widgets are read-only");
var replaced = new Settings { Activity=new(new(["example/demo"],null),true), Switcher=switcher, AllowWallpaper=true,
    KeyboardApp="fixture",Preview=true,Sources=["sample"] };
replaced.FollowApps["C:/Fixture.exe"] = primary.Id;
var swap = new Pairing(replaced,()=>{},()=>now);
var offer = swap.Begin()!.Value;
swap.Decide(offer.key,true);
Check(!string.IsNullOrEmpty(swap.Claim(offer.key)) && !replaced.AllowWallpaper && replaced.KeyboardApp==null &&
    replaced.Sources.Length==0 && !replaced.Preview && replaced.Switcher==null && replaced.FollowApps.Count==0 &&
    replaced.Activity==new ActivitySettings(),"new pairing clears desktop and activity grants");
var codeKey = "";
var server = new Server(config, () => {}, () => true, (key,_) => codeKey = key);
await using var app = server.Build(0);
await app.StartAsync();
var url = app.Urls.Single();
config.Origin = url;
var jar = new CookieContainer();
using var client = new HttpClient(new HttpClientHandler { CookieContainer = jar }) { BaseAddress = new(url) };
Task<HttpResponseMessage> Post(string path) => client.PostAsync(path, null);
Check((await Post("/pair")).StatusCode == HttpStatusCode.Forbidden, "missing origin denied");
Check((await client.GetStringAsync("/")).Contains("Command Center") &&
    (await client.GetAsync("/app.js")).IsSuccessStatusCode,"browser assets served");
client.DefaultRequestHeaders.Add("Origin",url);
Check((await Post("/status")).StatusCode == HttpStatusCode.Unauthorized, "unknown browser denied");
var request = JsonDocument.Parse(await (await Post("/pair")).Content.ReadAsStringAsync());
var key = request.RootElement.GetProperty("key").GetString();
client.DefaultRequestHeaders.Add("X-Challenge",key);
Check((await Post("/claim")).StatusCode == HttpStatusCode.Accepted,"waiting for PC");
server.Decide(codeKey,true);
var claim = await Post("/claim");
Check(claim.IsSuccessStatusCode && (await Post("/claim")).StatusCode == HttpStatusCode.Gone,"single use credential");
using var ws = new ClientWebSocket();
ws.Options.SetRequestHeader("Cookie",claim.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
ws.Options.SetRequestHeader("Origin",url);
using var timeout = new CancellationTokenSource(measure ? 90000 : 15000);
await ws.ConnectAsync(new Uri(url.Replace("http:", "ws:") + "/live"),timeout.Token);
var buf = new byte[65536];
async Task<string> Read() => Encoding.UTF8.GetString(buf,0,(await ws.ReceiveAsync(buf,timeout.Token)).Count);
Check((await Read()).Contains("hello"),"snapshot over authenticated WebSocket");
var received = "";
while (!received.Contains("synced")) received += await Read();
Check(received.Contains("sample") && received.Contains("audio") && received.Contains("inbox"),"sync includes metrics, audio and opt-in inbox");
Check(received.Contains("Choose apps"),"inbox disabled by default");
Check(!received.Contains("\"gpu\""),"GPU inactive on connection");
lock (server.Gate) config.FollowApps["C:/Fixture.exe"] = primary.Id;
Check(config.Match("D:/Fixture.exe")==null && !JsonSerializer.Serialize(config.Layout()).Contains("Fixture"),"exact private focus mappings");
server.ForegroundChanged("C:/fixture.EXE");
string suggestion;
do { suggestion = await Read(); } while (!suggestion.Contains("\"match\""));
Check(suggestion=="{\"match\":\""+primary.Id+"\"}","focus sends only the profile ID");
for (var i=0; i<2; i++)
{
    await ws.SendAsync("""{"id":1,"action":"unknown"}"""u8.ToArray(),WebSocketMessageType.Text,true,timeout.Token);
    string reply;
    do {reply = await Read();} while(!reply.Contains("reply"));
    Check(reply.Contains(i==0 ? "unavailable" : "Duplicate"),i==0 ? "unknown action refused" : "duplicate refused");
}
async Task RunCommand(string payload,string expected)
{
    await ws.SendAsync(Encoding.UTF8.GetBytes(payload),WebSocketMessageType.Text,true,timeout.Token);
    string packet;
    do { packet = await Read(); } while (!packet.Contains(expected));
    Check(true,expected);
}
await RunCommand("""{"id":2,"action":"save","revision":1,"profiles":[{"name":"Test","accent":"blue","tiles":[{"label":"Rest","action":"macro","steps":[{"action":"wait","value":5}]}]}]}""","Layout saved");
Check(config.FollowApps.Count==0,"deleted profile clears its mapping");
await RunCommand("""{"id":3,"action":"run","revision":1}""","Layout changed");
await RunCommand("""{"id":4,"action":"run","revision":2}""","progress");
await RunCommand("""{"id":5,"action":"run","revision":2}""","already running");
await RunCommand("""{"id":6,"action":"cancel"}""","Stopped or timed out");
await RunCommand("""{"id":7,"action":"mix","value":1}""","groups");
Check(server.History.Count > 0 && server.History.Count <= 100,"bounded diagnostic history");
if (measure)
{
    await RunCommand("""{"id":8,"action":"mix","value":0}""","\"reply\":8");
    if (args.Contains("--gpu")) await RunCommand("""{"id":9,"action":"gpu","value":1}""","\"reply\":9");
    else if (args.Contains("--github"))
    {
        lock (server.Gate)
        {
            config.Activity = new(publicAccess,true);
            server.ConfigureActivity();
        }
        await RunCommand("""{"id":9,"action":"activity","value":3}""","\"github\":[{\"name\":");
    }
    var traceGpu = args.Contains("--trace-gpu");
    using var process = System.Diagnostics.Process.GetCurrentProcess();
    var cpu = process.TotalProcessorTime;
    var clock = System.Diagnostics.Stopwatch.StartNew();
    long bytes = 0, peak = 0;
    var latencies = new List<double>();
    while (clock.Elapsed.TotalSeconds < 30)
    {
        await ws.SendAsync("""{"action":"ping"}"""u8.ToArray(),WebSocketMessageType.Text,true,timeout.Token);
        var packet = await Read();
        bytes += Encoding.UTF8.GetByteCount(packet);
        if (traceGpu && packet.Contains("\"gpu\""))
        {
            using var frame = JsonDocument.Parse(packet);
            Console.WriteLine($"{DateTime.Now:HH:mm:ss.f} {frame.RootElement.GetProperty("gpu")}");
        }
        process.Refresh();
        peak = Math.Max(peak,process.WorkingSet64);
    }
    var time = clock.Elapsed.TotalSeconds;
    Console.WriteLine($"Connected test process {time:F1}s: CPU {(process.TotalProcessorTime-cpu).TotalSeconds/time/Environment.ProcessorCount*100:F3}%, peak RS {peak/1048576d:F1} MiB, incoming {bytes/time:F0} B/s");
    for (int id=10;id<=109;id++)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(new { id, action="inbox", value=0 });
        var tick = clock.Elapsed.TotalMilliseconds;
        await ws.SendAsync(payload,WebSocketMessageType.Text,true,timeout.Token);
        while (!(await Read()).Contains("\"reply\":"+id+",")) {}
        latencies.Add(clock.Elapsed.TotalMilliseconds - tick);
    }
    Console.WriteLine($"Loopback close-inbox commands p95 {latencies.Order().ElementAt(94):F2} ms");
    Check(server.History.Count<=100,"history capacity");
}
await RunCommand("""{"id":110,"action":"countdown","value":181}""","Choose 1 to 180 minutes");
await RunCommand("""{"id":111,"action":"sleepTimer","generation":-1,"value":2}""","Choose a playing session");
await RunCommand("""{"id":112,"action":"countdown","value":10}""","Countdown");
await RunCommand("""{"id":113,"action":"pomodoro"}""","Stop the current timer first");
await RunCommand("""{"id":114,"action":"stopTimer"}""","\"timer\":null");
Check(config.Focus==null,"stopped timer cleared");
await RunCommand("""{"id":115,"action":"gpu","value":2}""","unavailable");
await RunCommand("""{"id":116,"action":"gpu","value":1}""","\"view\":116");
await RunCommand("""{"id":117,"action":"gpu","value":0}""","\"reply\":117");
string hidden;
do { hidden = await Read(); } while(!hidden.Contains("\"sample\""));
Check(!hidden.Contains("\"gpu\""),"GPU samples stop after hiding");
await RunCommand("""{"id":118,"action":"mix","value":0}""","\"reply\":118");
await RunCommand("""{"id":119,"action":"mixOptions"}""","Open Mixer first");
await RunCommand("""{"id":120,"action":"mix","value":1}""","\"reply\":120");
await RunCommand("""{"id":121,"action":"saveMix","name":"Stale","generation":-1}""","Output changed");
await RunCommand(JsonSerializer.Serialize(new {id=122,action="appMute",app=speakers.Id,value=2}),"unavailable");
if (measure && args.Contains("--github")) server.ConfigureActivity(stop:true);
await RunCommand("""{"id":123,"action":"activity","value":1}""","\"github\":[]");
await RunCommand("""{"id":124,"action":"activity","value":2}""","\"codex\":{\"enabled\":false");
await RunCommand("""{"id":125,"action":"activity","value":4}""","unavailable");
await RunCommand("""{"id":126,"action":"activity","value":0}""","\"reply\":126");
server.Revoke();
try { while (ws.State == WebSocketState.Open) await Read(); }
catch(WebSocketException) {}
Check(ws.State != WebSocketState.Open && config.Device == null,"revoked browser dropped");
await app.StopAsync();

if (args.Contains("--tray"))
{
    var thread = new Thread(() => {
        using var tray = new Tray(new Settings { Device = Pairing.Digest(Guid.NewGuid().ToString()) });
        using var timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += async (_,_) => {
            timer.Stop();
            using var viewer = new HttpClient();
            Check((await viewer.GetStringAsync(Server.Local)).Contains("Command Center"),"WinForms tray startup");
            using var quit = EventWaitHandle.OpenExisting($@"Local\iPadCommandCenter.Exit.{Environment.ProcessId}");
            Check(quit.Set(),"local launcher exit signal");
        };
        timer.Start();
        System.Windows.Forms.Application.Run(tray);
    });
    thread.SetApartmentState(ApartmentState.STA);
    thread.IsBackground = true;
    thread.Start();
    Check(thread.Join(12000),"clean tray shutdown");
}
if (args.Contains("--probe"))
{
    Console.WriteLine("Input desktop accessible: " + CommandCenter.Program.Unlocked());
    try {
        using var dev = new MMDeviceEnumerator();
        using var output = dev.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        Console.WriteLine("Active playback outputs: " + Playback.Active(dev).Count);
        Console.WriteLine("Volume readable: " + (output.AudioEndpointVolume.MasterVolumeLevelScalar >= 0));
    } catch(Exception e) { Console.WriteLine("Audio unavailable: " + e.GetType().Name); }
    try {
        var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        Console.WriteLine("Media sessions available: " + (manager != null));
    } catch(Exception e) { Console.WriteLine("Media unavailable: " + e.GetType().Name); }
    try { Console.WriteLine("Notification permission: " + UserNotificationListener.Current.GetAccessStatus()); }
    catch(Exception e) { Console.WriteLine("Notification access needs package check: " + e.GetType().Name); }
}

if (args.Contains("--audio"))
{
    var path = Environment.ProcessPath!;
    Check(Path.GetFileName(path).Equals("Checks.exe",StringComparison.OrdinalIgnoreCase),"test app owns the audio session");
    using var devices = new MMDeviceEnumerator();
    using var output = devices.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
    using var sound = new NAudio.Wave.WasapiOut(output,AudioClientShareMode.Shared,true,100);
    sound.Init(new NAudio.Wave.SilenceProvider(output.AudioClient.MixFormat));
    sound.Play();
    await Task.Delay(500);
    var ownId = Pairing.Digest(path.ToUpperInvariant());
    int? level = null;
    int generation = 0;
    using var mixer = new Mixer(packet => {
        var root = JsonSerializer.SerializeToElement(packet,JsonSerializerOptions.Web);
        if (!root.TryGetProperty("groups",out var groups)) return;
        generation = root.GetProperty("generation").GetInt32();
        foreach (var group in groups.EnumerateArray())
            if (group.GetProperty("id").GetString() == ownId)
                level = group.GetProperty("value").GetInt32();
    }) { Visible = true };
    mixer.Start();
    mixer.Refresh();
    var options = new Settings();
    mixer.AppLevels(options);
    Check(level != null,"isolated silent session found");
    var initial = mixer.Capture(options,"Local check");
    var own = initial.Apps.Single(a=>a.Id==ownId);
    Check(own.Level==level && own.Muted.HasValue && initial.Output==Playback.Key(output.ID) &&
        initial.Muted==output.AudioEndpointVolume.Mute,"capture active output and app mute");
    Reject(()=>mixer.Restore(options,initial with {Output="wrong"}),"wrong device refused before writes");
    try
    {
        mixer.AppLevels(options,generation,ownId,35);
        Check(level == 35,"only test session set and read back at 35%");
        var muted = mixer.AppLevels(options,generation,ownId,mute:!own.Muted!.Value);
        Check(muted.Single(g=>g.Id==ownId).Muted!=own.Muted,"mute toggle read back on test session");
        mixer.AppLevels(options,generation,ownId,null,()=>{});
        Check(options.Pins.ContainsKey(ownId),"pin active session");
    }
    finally
    {
        Check(mixer.RestoreApp(own)==true && mixer.AppLevels(options).Single(g=>g.Id==ownId).Muted==own.Muted &&
            level==own.Level,"test session level and mute restored");
        sound.Stop();
    }
}

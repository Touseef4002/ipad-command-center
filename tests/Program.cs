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
Check(!config.Valid([new("Test","mint",[new("Bad","arbitrary-path")])]),"unapproved actions rejected");
Check(!config.Valid([new("Test","mint",[new("Bad","macro",[new("wait",25),new("wait",10)])])]),"wait budget");
Check(!config.Valid([new("Test","mint",[new("Bad","macro",Enumerable.Repeat(new Step("wait",1),9).ToArray())])]),"eight step limit");
Check(!Actions.Valid(new("Link","Link","file:///C:/","")),"link scheme");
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
using var timeout = new CancellationTokenSource(8000);
await ws.ConnectAsync(new Uri(url.Replace("http:", "ws:") + "/live"),timeout.Token);
var buf = new byte[65536];
async Task<string> Read() => Encoding.UTF8.GetString(buf,0,(await ws.ReceiveAsync(buf,timeout.Token)).Count);
Check((await Read()).Contains("hello"),"snapshot over authenticated WebSocket");
var received = "";
while (!received.Contains("synced")) received += await Read();
Check(received.Contains("sample") && received.Contains("audio") && received.Contains("inbox"),"sync includes metrics, audio and opt-in inbox");
Check(received.Contains("Choose apps"),"inbox disabled by default");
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
await RunCommand("""{"id":3,"action":"run","revision":1}""","Layout changed");
await RunCommand("""{"id":4,"action":"run","revision":2}""","progress");
await RunCommand("""{"id":5,"action":"run","revision":2}""","already running");
await RunCommand("""{"id":6,"action":"cancel"}""","Stopped or timed out");
server.Revoke();
try { while (ws.State == WebSocketState.Open) await Read(); }
catch(WebSocketException) {}
Check(ws.State != WebSocketState.Open && config.Device == null,"revoked browser dropped");
await app.StopAsync();

if (args.Contains("--probe"))
{
    Console.WriteLine("Input desktop accessible: " + CommandCenter.Program.Unlocked());
    try {
        using var dev = new MMDeviceEnumerator();
        using var output = dev.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        Console.WriteLine("Volume readable: " + (output.AudioEndpointVolume.MasterVolumeLevelScalar >= 0));
    } catch(Exception e) { Console.WriteLine("Audio unavailable: " + e.GetType().Name); }
    try {
        var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        Console.WriteLine("Media sessions available: " + (manager != null));
    } catch(Exception e) { Console.WriteLine("Media unavailable: " + e.GetType().Name); }
    try { Console.WriteLine("Notification permission: " + UserNotificationListener.Current.GetAccessStatus()); }
    catch(Exception e) { Console.WriteLine("Notification access needs package check: " + e.GetType().Name); }
}

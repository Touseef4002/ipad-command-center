using System.Net;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;

namespace CommandCenter;

sealed partial class Server(Settings settings, Action save, Func<bool> unlocked, Action<string,string> prompt)
{
    public const string Local = "http://127.0.0.1:48731";
    internal Settings Config => settings;
    public readonly object Gate = new();
    readonly Pairing pairing = new(settings, save, () => DateTimeOffset.UtcNow);
    bool paused;
    Session? current;
    public bool Ready => !paused && unlocked();
    public bool Paused { get { lock (Gate) return paused; } }

    public void Decide(string key, bool allow)
    {
        lock (Gate) pairing.Decide(key, allow && Ready);
    }

    public void Pause(bool value)
    {
        lock (Gate)
        {
            paused = value;
            pairing.Cancel();
            current?.Stop();
        }
    }

    public void Revoke(string? origin = null)
    {
        lock (Gate)
        {
            Pause(paused);
            settings.Device = null;
            settings.Activity = new();
            ConfigureActivity(stop:true);
            if (origin != null) settings.Origin = origin;
            save();
        }
    }

    public static bool ValidOrigin(string value) => value == Local ||
        (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == "https"
         && uri.GetLeftPart(UriPartial.Authority) == value && uri.UserInfo == "" && uri.Host.Length > 0);

    public WebApplication Build(int port = 48731)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions {
            ContentRootPath = AppContext.BaseDirectory, WebRootPath = "wwwroot"
        });
        builder.Configuration.Sources.Clear();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => {
            k.AddServerHeader = false;
            k.Limits.MaxRequestBodySize = 1024;
            k.Listen(IPAddress.Loopback, port);
        });
        var app = builder.Build();
        app.Use(async (ctx, next) => {
            var req = ctx.Request;
            string origin;
            lock (Gate) origin = settings.Origin;
            var headers = ctx.Response.Headers;
            headers.CacheControl = "no-store";
            headers.ContentSecurityPolicy = "default-src 'self'; connect-src 'self' " +
                "ws" + origin[4..] +
                "; base-uri 'none'; frame-ancestors 'none'; object-src 'none'; form-action 'none'";
            headers.XContentTypeOptions = "nosniff";
            if (req.Host.Value != new Uri(origin).Authority ||
                ((req.Method != "GET" || req.Path.StartsWithSegments("/live")) &&
                    req.Headers.Origin.ToString() != origin))
            {
                ctx.Response.StatusCode = 403;
                return;
            }
            await next();
        });
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.UseWebSockets();
        app.MapPost("/pair", () => {
            lock (Gate)
            {
                if (!Ready) return Results.StatusCode(423);
                var offer = pairing.Begin();
                if (offer is not { } o) return Results.StatusCode(429);
                prompt(o.key, o.code);
                return Results.Json(new { o.code, o.key });
            }
        });
        app.MapPost("/claim", (HttpContext ctx) => {
            lock (Gate)
            {
                if (!Ready) return Results.StatusCode(423);
                var token = pairing.Claim(ctx.Request.Headers["X-Challenge"].ToString());
                if (token == null) return Results.StatusCode(410);
                if (token.Length == 0) return Results.StatusCode(202);
                current?.Stop();
                ConfigureActivity(stop:true);
                ctx.Response.Cookies.Append("controller", token, new CookieOptions {
                    HttpOnly = true, Secure = settings.Origin != Local, SameSite = SameSiteMode.Strict,
                    MaxAge = TimeSpan.FromDays(180), Path = "/"
                });
                return Results.Ok();
            }
        });
        app.MapPost("/status", (HttpContext ctx) => {
            lock (Gate) return Results.StatusCode(!Authorized(ctx) ? 401 : !Ready ? 423 : 200);
        });
        app.MapGet("/live", Live);
        return app;
    }

    bool Authorized(HttpContext ctx) => ctx.Request.Cookies["controller"] is { Length: 64 } key
        && settings.Device == Pairing.Digest(key);

    async Task Live(HttpContext ctx)
    {
        lock (Gate)
        {
            if (!ctx.WebSockets.IsWebSocketRequest || !Authorized(ctx) || !Ready)
            {
                ctx.Response.StatusCode = 403;
                return;
            }
        }
        using var socket = await ctx.WebSockets.AcceptWebSocketAsync();
        using var session = new Session(this, socket, ctx.RequestAborted);
        lock (Gate)
        {
            if (!Authorized(ctx) || !Ready) return;
            current?.Stop();
            current = session;
            ViewerChanged?.Invoke();
        }
        try { await session.Run(); }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or JsonException or IOException) { }
        finally
        {
            lock (Gate) if (current == session)
            {
                current = null;
                ViewerChanged?.Invoke();
            }
        }
    }

    internal sealed partial class Session(Server host, WebSocket socket, CancellationToken aborted) : IDisposable
    {
        readonly CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(aborted);
        readonly Channel<object> queue = Channel.CreateBounded<object>(32);
        static readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web);
        CancellationToken Token => stop.Token;
        public void Stop() => stop.Cancel();
        public void Dispose()
        {
            polling?.Dispose();
            mixer?.Dispose();
            inbox?.Dispose();
            music?.Dispose();
            stop.Dispose();
        }
        bool Enabled => !Token.IsCancellationRequested && host.Ready && host.current == this;
        long last;
        long heartbeat = Environment.TickCount64;

        void Send(object message)
        {
            if (!queue.Writer.TryWrite(message)) Stop();
        }

        async Task Output()
        {
            await foreach (var msg in queue.Reader.ReadAllAsync(Token))
            {
                lock (host.Gate) if (!Enabled) return;
                await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(msg, json),
                    WebSocketMessageType.Text, true, Token);
            }
        }

        async Task Input()
        {
            var buffer = new byte[16384];
            while (true)
            {
                int count = 0;
                ValueWebSocketReceiveResult frame;
                do
                {
                    if (count == buffer.Length) return;
                    frame = await socket.ReceiveAsync(buffer.AsMemory(count), Token);
                    if (frame.MessageType != WebSocketMessageType.Text) return;
                    count += frame.Count;
                } while (!frame.EndOfMessage);
                var cmd = JsonSerializer.Deserialize<Command>(buffer.AsSpan(0,count), json);
                if (cmd == null) return;
                lock (host.Gate)
                {
                    if (!Enabled) return;
                    heartbeat = Environment.TickCount64;
                    if (cmd.Action == "ping") continue;
                    if (cmd.Id <= last) { Send(new { reply = cmd.Id, error = "Duplicate request" }); continue; }
                    last = cmd.Id;
                }
                long start = Environment.TickCount64;
                try
                {
                    await Dispatch(cmd);
                    if (cmd.Action is "mute" or "volume" or "level" or "appMute" or "pin" or "next" or "previous"
                        or "saveMix" or "deleteMix" or "applyMix" or "output" or "soundSettings"
                        or "play" or "pause" or "seek" or "save" or "cancel")
                        host.Record(cmd.Action,start,"Dispatched");
                }
                catch (Exception e)
                {
                    host.Record("request",start,"Rejected");
                    Send(new { reply = cmd.Id, error = e is ActionFailure ? e.Message : "Action unavailable" });
                }
            }
        }

        readonly Telemetry telemetry = new();
        Music music = null!;
        Inbox inbox = null!;
        Mixer? mixer;
        long gpuView;
        async Task Watch()
        {
            var round = 0;
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
            using var graphics = new GpuMonitor();
            do
            {
                long view;
                lock (host.Gate)
                {
                    if (!Enabled || Environment.TickCount64 - heartbeat > 6000) return;
                    view = gpuView;
                }
                var gpu = graphics.Tick(view);
                lock (host.Gate)
                {
                    if (!Enabled) return;
                    UpdateCodex();
                    mixer?.Refresh();
                    if (mixer?.Visible == true)
                    {
                        try { mixer.AppLevels(host.Config); }
                        catch { Send(new { groups = Array.Empty<object>(), unavailable = true }); }
                    }
                    var sample = telemetry.Sample();
                    Send(gpu == null || view != gpuView ? new { sample } : new { sample, gpu });
                }
                if (round == 0)
                {
                    try { await music.Start(); } catch { }
                }
                try
                {
                    Task refresh;
                    lock (host.Gate) refresh = music.Refresh();
                    await refresh;
                }
                catch { Send(new { music = new { players = Array.Empty<string>() } }); }
                await CheckTimer();
                await inbox.Refresh(round % 5 == 0);
                if (round++ == 0) Send(new { synced = true });
            } while (await timer.WaitForNextTickAsync(Token));
        }

        public async Task Run()
        {
            lock (host.Gate) Send(new { hello = Environment.MachineName, layout = host.Config.Layout() });
            music = new(Send);
            inbox = new(host.Config,Send);
            try { mixer = new(Send); mixer.Start(); }
            catch { Send(new { audio = new { available = false } }); }
            var tasks = new[] { Output(), Input(), Watch() };
            await Task.WhenAny(tasks);
            Stop();
            try { await Task.WhenAll(tasks); }
            finally { if (running != null) await running; }
        }

        record Command(long Id, string Action, int Value, int Generation, int Revision,
            int Profile, int Index, Profile[]? Profiles, string? App, SceneOptions? Scene,
            string? Name, Guid Preset, string? Output);
        async Task Dispatch(Command cmd)
        {
            if (cmd.Action is "mixOptions" or "saveMix" or "deleteMix" or "applyMix" or "output" or "soundSettings")
            {
                await AudioOptions(cmd);
                return;
            }
            if (cmd.Action is "wallState" or "wallPreview" or "wallKeep" or "wallRevert" or "keyboardState" or "keyboardSet")
            {
                await Desktop(cmd);
                return;
            }
            Task? media = null;
            string result = "";
            lock (host.Gate)
            {
                if (!Enabled) return;
                switch (cmd.Action)
                {
                    case "countdown" or "pomodoro" or "sleepTimer" or "stopTimer":
                        SetTimer(cmd);
                        return;
                    case "save" or "run":
                        Deck(cmd);
                        return;
                    case "cancel":
                        Deck(cmd);
                        break;
                    case "volume" or "mute" when mixer != null:
                        mixer.Set(cmd.Generation,cmd.Value,cmd.Action == "mute");
                        break;
                    case "activity" when cmd.Value is >=0 and <=3:
                        Activity(cmd);
                        break;
                    case "gpu" when cmd.Value is 0 or 1:
                        gpuView = cmd.Value == 1 ? cmd.Id : 0;
                        break;
                    case "mix" when mixer != null:
                        mixer.Visible = cmd.Value == 1;
                        mixer.ReleaseChannels();
                        break;
                    case "appMute" when mixer?.Visible == true && cmd.App is { Length: 64 } && cmd.Value is 0 or 1:
                        mixer.AppLevels(host.Config,cmd.Generation,cmd.App,mute:cmd.Value == 1);
                        break;
                    case "level" or "pin" when mixer?.Visible == true && cmd.App is { Length: 64 }:
                        mixer.AppLevels(host.Config, cmd.Generation, cmd.App,
                            cmd.Action == "pin" ? null : cmd.Value, host.SaveSettings);
                        break;
                    case "inbox":
                        inbox.Open = cmd.Value == 1;
                        if (inbox.Open) inbox.Resync();
                        break;
                    case "previous" or "play" or "pause" or "next" or "seek" or "shuffle" or "repeat" or "player":
                        media = music.Execute(cmd.Action,cmd.Generation,cmd.Value);
                        break;
                    default: throw new InvalidOperationException();
                }
            }
            if (media != null) await media.WaitAsync(TimeSpan.FromSeconds(3),Token);
            Send(new { reply = cmd.Id, result });
        }
    }
}

using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CommandCenter;

sealed record SceneOptions(int Scene, int Rain, int Minutes, bool Clock);

sealed class Aftertone(string pipeName)
{
    // Scene IDs and indices are Aftertone 1.1's persisted catalog keys.
    static readonly (string Id, string Name)[] Scenes = [
        ("monsoon","Monsoon Window"),("aurora","Aurora"),("vinyl","Vinyl Orbit"),("nova","Pulse Nova"),
        ("gt3rs","911 GT3 RS"),("f40","F40"),("revuelto","Revuelto"),("apex","Apex Shift"),
        ("phantom","Phantom"),("bentley","Continental GT"),("summit","Frostbound"),("ronin","Crimson Wind"),
        ("citadel","Ashen Crown"),("overgrown","After Eden"),("whiteout","Night Rescue"),("prism","Hyperdrive")
    ];

    public static string LocalPipe
    {
        get
        {
            using var user = WindowsIdentity.GetCurrent();
            using var process = Process.GetCurrentProcess();
            return $"Aftertone.v1.{user.User!.Value}.{process.SessionId}";
        }
    }

    string? ticket;
    long expires;
    SceneOptions? pending;

    async Task<JsonObject> Call(object command, CancellationToken ct)
    {
        using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, TokenImpersonationLevel.Identification);
        await pipe.ConnectAsync(600,ct);
        await pipe.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(command),ct);
        await pipe.WriteAsync("\n"u8.ToArray(),ct);
        var bytes = new byte[4096];
        int size = 0;
        while (true)
        {
            int count = await pipe.ReadAsync(bytes.AsMemory(size),ct);
            if (count == 0) throw new EndOfStreamException();
            int end = Array.IndexOf(bytes,(byte)'\n',size,count);
            if (end >= 0)
            {
                var reply = JsonNode.Parse(bytes.AsSpan(0,end))!.AsObject();
                if (reply["Ok"]?.GetValue<bool>() != true)
                    throw new ActionFailure("Aftertone refused the change. Check its desktop status.");
                return reply;
            }
            size += count;
            if (size == bytes.Length)
            {
                if (size >= 262144) throw new InvalidDataException();
                Array.Resize(ref bytes,bytes.Length*2);
            }
        }
    }

    static SceneOptions Options(JsonObject p) => new(
        p["Scene"]!.GetValue<int>(), (int)Math.Round(p["A"]!.GetValue<double>()*100),
        (int)Math.Round(p["Hour"]!.GetValue<double>()*60),p["Clock"]!.GetValue<bool>());

    internal static JsonObject Preset(JsonObject active, SceneOptions requested)
    {
        if (requested.Scene < 0 || requested.Scene >= Scenes.Length ||
            requested.Rain is < 0 or > 100 || requested.Minutes is < 0 or > 1440)
            throw new ActionFailure("Invalid wallpaper settings");
        var copy = active.DeepClone().AsObject();
        if (copy["Scene"]!.GetValue<int>() != requested.Scene)
        {
            var scene = Scenes[requested.Scene];
            copy["Id"] = scene.Id;
            copy["Name"] = scene.Name;
            copy["Scene"] = requested.Scene;
        }
        if (requested.Scene == 0) copy["A"] = requested.Rain / 100d;
        copy["Clock"] = requested.Clock;
        copy["Hour"] = requested.Minutes / 60d;
        return copy;
    }

    public async Task<object> Execute(string action, SceneOptions? options, CancellationToken session)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(session);
        limit.CancelAfter(2200);
        var ct = limit.Token;
        try
        {
            if (action is "wallKeep" or "wallRevert")
            {
                if (ticket == null || expires <= Environment.TickCount64)
                    throw new ActionFailure("Preview expired. Refresh the wallpaper panel.");
                var proof = ticket;
                ticket = null;
                await Call(new { Op = action == "wallKeep" ? "confirm" : "cancel", Token = proof },ct);
            }
            var state = await Call(new { Op = "state" },ct);
            var library = state["Library"]!.AsObject();
            var active = library["Active"]!.AsObject();
            var selected = Options(active);
            bool enabled = library["Enabled"]!.GetValue<bool>();
            bool trial = state["Status"]?.GetValue<string>() == "Awaiting confirmation";
            if (action == "wallPreview")
            {
                if (trial) throw new ActionFailure("Finish the existing Aftertone preview first.");
                if (options == null) throw new ActionFailure("Choose a scene first");
                var reply = await Call(new { Op = "try", Preset = Preset(active,options) },ct);
                var key = reply["Token"]?.GetValue<string>();
                if (!Guid.TryParseExact(key,"N",out _)) throw new InvalidDataException();
                ticket = key;
                pending = options;
                expires = Environment.TickCount64 + 45000;
                trial = true;
            }
            if (action == "wallKeep" && (pending == null || !enabled || selected.Scene != pending.Scene ||
                selected.Minutes != pending.Minutes || selected.Clock != pending.Clock ||
                (selected.Scene == 0 && selected.Rain != pending.Rain)))
                throw new ActionFailure("Wallpaper result unconfirmed. Check Aftertone.");
            var seconds = trial && ticket != null ? Math.Max(0,(expires-Environment.TickCount64)/1000) : 0;
            return new { scenes = Scenes.Select(s=>s.Name), selected = seconds>0 ? pending : selected,
                enabled, seconds, busy = trial && seconds == 0, kept = action == "wallKeep" };
        }
        catch (TimeoutException) { throw new ActionFailure("Open Aftertone on this PC and refresh."); }
        catch (Exception e) when (e is not ActionFailure)
        {
            throw new ActionFailure("Aftertone unavailable. Check the PC before trying again.");
        }
    }
}

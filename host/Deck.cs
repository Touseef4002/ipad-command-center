using System.Diagnostics;

namespace CommandCenter;

sealed record Step(string Action, int Value = 0);
sealed record Tile(string Label, string Action, Step[]? Steps = null, string? Size = null, string? Alternate = null);
sealed record Profile(string Name, string Accent, Tile[] Tiles)
{
    public Guid Id { get; init; } = Guid.NewGuid();
}
sealed record Binding(string Name, string Kind, string Target, string Argument);

sealed partial class Settings
{
    public Dictionary<string, Binding> Catalog { get; set; } = [];
    public int Revision { get; set; } = 1;
    public Profile[] Profiles { get; set; } = [new("Everyday","mint",[
        new("Calculator","calculator"), new("Downloads","downloads"), new("Browser","browser"),new("Notifications","bell"),
        new("Music","music"), new("Open mixer","mixer"), new("CPU","cpu"),new("Memory","ram")
    ])];

    public bool Valid(Profile[]? profiles)
    {
        if (profiles is not { Length: >= 1 and <= 12 }) return false;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids = new HashSet<Guid>();
        static bool Widget(string action) => action is "cpu" or "ram" or "gpu" or "music" or "bell" or "mixer" or "github" or "codex";
        bool Approved(string? action) => action is "calculator" or "browser" or "downloads" ||
            (action != null && Catalog.ContainsKey(action));

        foreach (var p in profiles)
        {
            if (p?.Name is not { Length: >= 1 and <= 32 } || !names.Add(p.Name.Trim()) || p.Name.Trim() == "" ||
                p.Accent is not ("mint" or "blue" or "orange" or "pink") || p.Tiles is not { Length: >= 1 and <= 16 }) return false;
            if (p.Id == Guid.Empty || !ids.Add(p.Id)) return false;
            foreach (var tile in p.Tiles)
            {
                if (tile?.Label is not { Length: >= 1 and <= 36 } || tile.Label.Trim() == "") return false;
                if (tile.Size is not (null or "wide" or "tall" or "large")) return false;
                if (tile.Alternate is { } other && (!Widget(tile.Action) || !Widget(other) || tile.Action==other)) return false;
                if (tile.Action == "macro")
                {
                    if (tile.Steps is not { Length: >= 1 and <= 8 }) return false;
                    var wait = 0;
                    foreach (var step in tile.Steps)
                    {
                        if (step == null) return false;
                        if (step.Action == "wait" && step.Value is >= 1 and <= 30) wait += step.Value;
                        else if (step.Action == "volume" && step.Value is >= 0 and <= 100) continue;
                        else if (!Approved(step.Action)) return false;
                    }
                    if (wait > 30) return false;
                }
                else if (tile.Steps != null || (!Approved(tile.Action) &&
                    !Widget(tile.Action) && tile.Action is not ("switch" or "setup" or "wallpaper" or "timer"))) return false;
            }
        }
        return true;
    }

    public void RemoveBinding(string id)
    {
        Catalog.Remove(id);
        foreach (var p in Profiles)
            for (int i = 0; i < p.Tiles.Length; i++)
                if (p.Tiles[i].Action == id || p.Tiles[i].Steps?.Any(s => s.Action == id) == true)
                    p.Tiles[i] = new(p.Tiles[i].Label,"setup");
        Revision++;
    }

    public object Layout() => new { revision = Revision, profiles = Profiles, automatic = FollowApps.Count>0,
        catalog = Catalog.ToDictionary(k => k.Key,k => k.Value.Name) };
}

sealed partial class Server
{
    void SaveProfiles(Profile[]? profiles)
    {
        if (!settings.Valid(profiles)) throw new InvalidDataException();
        var old = settings.Profiles;
        var rules = settings.FollowApps;
        settings.Profiles = profiles!;
        settings.FollowApps = rules.Where(r=>settings.Profiles.Any(p=>p.Id==r.Value)).ToDictionary();
        settings.Revision++;
        try { save(); }
        catch
        {
            settings.Profiles = old;
            settings.FollowApps = rules;
            settings.Revision--;
            throw;
        }
        if (rules.Count!=0) ViewerChanged?.Invoke();
    }

    internal sealed partial class Session
    {
        CancellationTokenSource? routine;
        Task? running;

        void Deck(Command cmd)
        {
            if (cmd.Action == "cancel") { routine?.Cancel(); return; }
            var state = host.Config;
            if (cmd.Revision != state.Revision || routine != null)
            {
                Send(new { reply = cmd.Id, error = routine == null ? "Layout changed. Reload and try again." : "Routine already running" });
                return;
            }
            if (cmd.Action == "save")
            {
                host.SaveProfiles(cmd.Profiles);
                Send(new { reply = cmd.Id, layout = state.Layout(), result = "Layout saved" });
                return;
            }
            var tile = state.Profiles[cmd.Profile].Tiles[cmd.Index];
            routine = CancellationTokenSource.CreateLinkedTokenSource(Token);
            routine.CancelAfter(TimeSpan.FromSeconds(30));
            running = ExecuteSteps(cmd, tile, routine);
        }

        async Task ExecuteSteps(Command cmd, Tile tile, CancellationTokenSource active)
        {
            var started = Environment.TickCount64;
            var steps = tile.Steps ?? [new Step(tile.Action)];
            int index = 0;
            var ct = active.Token;
            var outcome = "Completed";
            string? failure = null;
            try
            {
                for (;index<steps.Length;index++)
                {
                    var step = steps[index];
                    Task<string> task;
                    lock (host.Gate)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (!Enabled || host.Config.Revision != cmd.Revision) throw new OperationCanceledException();
                        if (tile.Steps != null)
                            Send(new { progress = $"{index+1} of {steps.Length} · {host.Config.Catalog.GetValueOrDefault(step.Action)?.Name ?? step.Action}" });
                        task = Perform(step,ct);
                    }
                    var result = await task.WaitAsync(ct);
                    if (steps.Length == 1) outcome = result;
                    else Send(new { completed = $"{index+1} · {result}" });
                }
            }
            catch (OperationCanceledException) { failure = "Stopped or timed out"; }
            catch (Exception e) { failure = e is ActionFailure ? e.Message : "Action unavailable. Check PC settings."; }
            finally
            {
                lock (host.Gate)
                {
                    host.Record(tile.Action, started, failure == null ? outcome : "Stopped");
                    routine = null;
                    active.Dispose();
                    Send(new { reply = cmd.Id, finished = true, result = outcome,
                        error = failure == null ? null : $"Step {index+1} · {failure}" });
                }
            }
        }

        async Task<string> Perform(Step step, CancellationToken ct)
        {
            switch (step.Action)
            {
                case "wait":
                    await Task.Delay(TimeSpan.FromSeconds(step.Value), ct);
                    return "Wait completed";
                case "volume":
                    if (mixer == null || !mixer.SetAndVerify(step.Value)) throw new ActionFailure("Volume unconfirmed");
                    return "Volume confirmed";
                case "calculator":
                    Process.Start(Path.Combine(Environment.SystemDirectory,"calc.exe"))?.Dispose();
                    return "Calculator dispatched";
                case "downloads":
                    return await Actions.Open(new("Downloads","Folder",Actions.Downloads(),""),ct);
                case "browser":
                    Process.Start(new ProcessStartInfo("https://www.bing.com/") { UseShellExecute = true })?.Dispose();
                    return "Opened browser";
                default:
                    return await Actions.Open(host.Config.Catalog[step.Action],ct);
            }
        }
    }
}

sealed class ActionFailure(string message) : Exception(message);

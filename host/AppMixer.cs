using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using System.Diagnostics;

namespace CommandCenter;

sealed partial class Settings
{
    public Dictionary<string,string> Pins { get; set; } = [];
}

sealed partial class Mixer
{
    readonly List<(string Id,string Name,AudioSessionControl Control)> channels = [];
    Level[]? lastGroups;
    public bool Visible { get; set; }

    internal sealed record Level(string Id,string Name,int? Value,int Count,bool Pinned,bool? Muted);

    internal static Level[] Group(Dictionary<string,string> pins, List<(string Id,string Name,int Value,bool Muted)> levels)
    {
        var result = pins.ToDictionary(k=>k.Key,k=>new Level(k.Key,k.Value,null,0,true,null));
        foreach (var (id,name,value,muted) in levels)
        {
            var prior = result.GetValueOrDefault(id);
            result[id] = new(id,name,Math.Max(value,prior?.Value ?? 0),(prior?.Count ?? 0)+1,pins.ContainsKey(id),
                prior?.Value == null || prior.Muted == muted ? muted : null);
        }
        return result.Values.OrderByDescending(v=>v.Pinned).ThenBy(v=>v.Name).Take(48).ToArray();
    }

    public Level[] AppLevels(Settings state, int version = -1, string? target = null, int? value = null,
        Action? save = null, bool? mute = null)
    {
        if (!Visible) throw new InvalidOperationException();
        if (target != null && (changed || version != generation || value is < 0 or > 100))
            throw new InvalidOperationException();
        if (target == null && output != null && !changed)
        {
            ReleaseChannels(false);
            var manager = output.AudioSessionManager;
            manager.RefreshSessions();
            var list = manager.Sessions;
            for (int i=0; i<list.Count; i++)
            {
                try
                {
                    var session = list[i];
                    try
                    {
                        if (session.IsSystemSoundsSession || session.State != AudioSessionState.AudioSessionStateActive) continue;
                        using var process = Process.GetProcessById((int)session.GetProcessID);
                        var path = process.MainModule?.FileName;
                        if (path == null || session.SimpleAudioVolume == null) continue;
                        var id = Pairing.Digest(path.ToUpperInvariant());
                        channels.Add((id,process.ProcessName,session));
                        session = null;
                    }
                    finally { session?.Dispose(); }
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException
                    or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException) { }
            }
        }
        List<(string Id,string Name,int Value,bool Muted)> levels = [];
        foreach (var (id,name,session) in channels)
        {
            if (changed) throw new ActionFailure("Output changed. Refresh the mixer.");
            if (target != null && session.State != AudioSessionState.AudioSessionStateActive) continue;
            var level = session.SimpleAudioVolume;
            if (target == id)
            {
                if (value.HasValue) level.Volume = value.Value / 100f;
                if (mute.HasValue) level.Mute = mute.Value;
            }
            levels.Add((id,name,(int)Math.Round(level.Volume * 100),level.Mute));
        }
        if (target != null)
        {
            if (value == null && mute == null)
            {
                var old = state.Pins;
                var pins = new Dictionary<string,string>(old);
                if (!pins.Remove(target))
                {
                    if (pins.Count >= 6) throw new ActionFailure("Unpin an app first");
                    pins.Add(target,levels.First(l=>l.Id==target).Name);
                }
                state.Pins = pins;
                try { save!(); } catch { state.Pins = old; throw; }
            }
            else if (!levels.Any(l=>l.Id==target) || levels.Any(l=>l.Id==target &&
                ((value.HasValue && Math.Abs(l.Value-value.Value)>1) || (mute.HasValue && l.Muted!=mute))))
                throw new ActionFailure("App audio change unconfirmed");
        }
        var groups = Group(state.Pins, levels);
        if (lastGroups == null || !groups.SequenceEqual(lastGroups) || target != null)
        {
            send(new { groups, generation });
            lastGroups = groups;
        }
        return groups;
    }

    public void ReleaseChannels(bool reset = true)
    {
        foreach (var channel in channels) channel.Control.Dispose();
        channels.Clear();
        if (reset) lastGroups = null;
    }
}

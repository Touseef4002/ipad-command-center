using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using System.Runtime.InteropServices;

namespace CommandCenter;

sealed record AppMix(string Id, int Level, bool? Muted);
sealed record AudioPreset(Guid Id, string Name, string Output, string Device, int Level, bool Muted, AppMix[] Apps)
{
    public void Validate()
    {
        if (Level is < 0 or > 100 || Apps is not { Length: <= 48 } ||
            Apps.Any(a => a?.Id is not { Length: 64 } || a.Level is < 0 or > 100))
            throw new ActionFailure("Invalid preset. Save the mix again.");
    }

    public string ApplyApps(Func<AppMix,bool?> restore)
    {
        int skipped = 0, failed = 0;
        foreach (var app in Apps)
        {
            var result = restore(app);
            if (result == null) skipped++;
            else if (!result.Value) failed++;
        }
        if (skipped + failed == 0) return "Preset applied";
        return $"Master applied · Apps set {Apps.Length-skipped-failed} · {skipped} inactive · {failed} unconfirmed";
    }
}

sealed partial class Settings
{
    public AudioPreset[] Presets { get; set; } = [];

    public string PresetName(string? input)
    {
        var name = input?.Trim();
        if (name is not { Length: >= 1 and <= 32 } || name.Any(char.IsControl))
            throw new ActionFailure("Use 1 to 32 characters for the preset name.");
        if (Presets.Any(p => p.Name.Equals(name,StringComparison.OrdinalIgnoreCase)))
            throw new ActionFailure("That preset name is already in use.");
        if (Presets.Length >= 12) throw new ActionFailure("Remove a preset first. You can keep up to 12.");
        return name;
    }

    public void StorePresets(AudioPreset[] next, Action persist)
    {
        var previous = Presets;
        Presets = next;
        try { persist(); }
        catch { Presets = previous; throw; }
    }
}

sealed partial class Mixer
{
    public int Generation => generation;
    public string? CurrentOutput => output == null ? null : Playback.Key(output.ID);

    // Read the Windows default too. A device-change callback can arrive after a request.
    public bool IsDefault(string key)
    {
        if (changed || output == null || CurrentOutput != key || output.State != DeviceState.Active) return false;
        using var current = devices.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
        return !changed && current.ID == output.ID;
    }

    public object Options(Settings settings)
    {
        var outputs = Playback.Active(devices);
        return new {
            generation, current = CurrentOutput,
            outputs = outputs.Select(d => new { d.Id, d.Name, approved = settings.Switcher?.Allows(d.Id) == true }).ToArray(),
            presets = settings.Presets.Select(p => new { p.Id,p.Name,p.Output,p.Device,p.Level,p.Muted,apps=p.Apps.Length }).ToArray()
        };
    }

    public AudioPreset Capture(Settings settings,string? input)
    {
        var name = settings.PresetName(input);
        var key = CurrentOutput;
        if (key == null || !IsDefault(key)) throw new ActionFailure("Select an active output first.");
        var apps = AppLevels(settings).Where(g => g.Value.HasValue)
            .Select(g => new AppMix(g.Id,g.Value!.Value,g.Muted)).ToArray();
        var endpoint = output!.AudioEndpointVolume;
        var preset = new AudioPreset(Guid.NewGuid(),name,key,output.FriendlyName,
            (int)Math.Round(endpoint.MasterVolumeLevelScalar*100),endpoint.Mute,apps);
        if (!IsDefault(key)) throw new ActionFailure("Output changed. Mix not saved.");
        return preset;
    }

    internal bool? RestoreApp(AppMix app)
    {
        bool? verified = null;
        foreach (var (id,_,session) in channels)
        {
            if (id != app.Id) continue;
            if (changed) throw new ActionFailure("Output changed. Mix may be incomplete.");
            try
            {
                if (session.State != AudioSessionState.AudioSessionStateActive) continue;
                var level = session.SimpleAudioVolume;
                if (app.Muted == true) level.Mute = true;
                level.Volume = app.Level / 100f;
                if (app.Muted == false) level.Mute = false;
                verified = verified != false && Math.Abs(level.Volume*100-app.Level) <= 1.001 &&
                    (!app.Muted.HasValue || level.Mute == app.Muted);
            }
            catch (Exception e) when (e is COMException or InvalidOperationException) { verified = false; }
        }
        return verified;
    }

    public string Restore(Settings settings,AudioPreset preset)
    {
        preset.Validate();
        if (!IsDefault(preset.Output)) throw new ActionFailure("Select the saved output first. No levels changed.");
        AppLevels(settings);
        if (!IsDefault(preset.Output)) throw new ActionFailure("Output changed. No levels changed.");
        var endpoint = output!.AudioEndpointVolume;
        try
        {
            if (preset.Muted) endpoint.Mute = true;
            // Lower the master before raising apps. Raise it only after lowering apps.
            float target = preset.Level / 100f, before = endpoint.MasterVolumeLevelScalar;
            if (target < before) endpoint.MasterVolumeLevelScalar = target;
            var result = preset.ApplyApps(RestoreApp);
            if (!IsDefault(preset.Output)) throw new ActionFailure("Output changed. Mix may be incomplete.");
            if (target > before) endpoint.MasterVolumeLevelScalar = target;
            if (!preset.Muted) endpoint.Mute = false;
            if (endpoint.Mute != preset.Muted || Math.Abs(endpoint.MasterVolumeLevelScalar*100-preset.Level)>1.001)
                throw new ActionFailure("Master volume unconfirmed. Check the mixer.");
            Publish();
            lastGroups = null;
            return result;
        }
        catch (COMException) { throw new ActionFailure("Audio changed during restore. Check levels before retrying."); }
    }
}

using System.Diagnostics;

namespace CommandCenter;

sealed partial class Mixer
{
    public Process BeginSwitch(OutputSwitcher? switcher,string destination)
    {
        var device = Playback.Active(devices).FirstOrDefault(d => d.Id==destination)
            ?? throw new ActionFailure("Output disconnected. No levels changed.");
        if (switcher?.Allows(destination) != true)
            throw new ActionFailure("Choose this output in Windows Sound settings first.");
        return switcher.Start(device);
    }

    public void ConfirmSwitch(string destination)
    {
        changed = true;
        Refresh();
        if (!IsDefault(destination)) throw new ActionFailure("Output change unconfirmed. No levels changed.");
    }
}

sealed partial class Server
{
    internal sealed partial class Session
    {
        async Task AudioOptions(Command cmd)
        {
            var state = host.Config;
            AudioPreset? preset = null;
            Process? switching = null;
            string? target = null;
            string message = "";
            lock (host.Gate)
            {
                if (!Enabled || mixer?.Visible != true) throw new ActionFailure("Open Mixer first.");
                mixer.Refresh();
                if (cmd.Action is not ("mixOptions" or "soundSettings") && cmd.Generation != mixer.Generation)
                    throw new ActionFailure("Output changed. Refresh the mixer.");
                if (cmd.Action is "applyMix" or "deleteMix")
                    preset = state.Presets.FirstOrDefault(p=>p.Id==cmd.Preset)
                        ?? throw new ActionFailure("Preset no longer exists.");

                switch (cmd.Action)
                {
                    case "saveMix":
                        var captured = mixer.Capture(state,cmd.Name);
                        state.StorePresets([..state.Presets,captured],host.SaveSettings);
                        message = "Preset saved";
                        break;
                    case "deleteMix":
                        state.StorePresets(state.Presets.Where(p=>p.Id!=cmd.Preset).ToArray(),host.SaveSettings);
                        message = "Preset removed";
                        break;
                    case "soundSettings":
                        Process.Start(new ProcessStartInfo("ms-settings:sound") { UseShellExecute=true })?.Dispose();
                        message = "Select an output on the PC, then refresh.";
                        break;
                    case "output" or "applyMix":
                        if (routine != null) throw new ActionFailure("Wait for the routine to finish.");
                        preset?.Validate();
                        target = preset?.Output ?? cmd.Output;
                        if (target is not { Length: 64 }) throw new ActionFailure("Choose a playback device.");
                        if (target == mixer.CurrentOutput)
                            message = preset == null ? "Already selected" : mixer.Restore(state,preset);
                        else switching = mixer.BeginSwitch(state.Switcher,target);
                        break;
                }
                if (switching == null)
                {
                    Send(new { reply=cmd.Id, mixOptions=mixer.Options(state), result=message });
                    return;
                }
            }
            using (switching)
            {
                try { await switching.WaitForExitAsync(Token).WaitAsync(TimeSpan.FromSeconds(3),Token); }
                catch (TimeoutException) { throw new ActionFailure("Output change timed out. Check Windows. No levels changed."); }
                if (switching.ExitCode != 0) throw new ActionFailure("Output change unconfirmed. No levels changed.");
            }
            lock (host.Gate)
            {
                if (!Enabled) return;
                mixer.ConfirmSwitch(target!);
                message = preset == null ? "Output changed" : mixer.Restore(state,preset);
                Send(new { reply=cmd.Id, mixOptions=mixer.Options(state), result=message });
            }
        }
    }
}

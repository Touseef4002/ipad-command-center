using NAudio.CoreAudioApi;
using System.Diagnostics;
using System.Security.Cryptography;

namespace CommandCenter;

sealed record Playback(string Endpoint, string Name)
{
    public string Id { get; } = Key(Endpoint);
    public static string Key(string endpoint) => Pairing.Digest(endpoint.ToUpperInvariant());

    public static List<Playback> Active(MMDeviceEnumerator devices)
    {
        var result = new List<Playback>();
        foreach (var device in devices.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))
        {
            using (device) result.Add(new(device.ID,device.FriendlyName));
        }
        return result;
    }
}

sealed record OutputSwitcher(string Path, string Hash, string[] Outputs)
{
    public bool Allows(string id) => Outputs.Contains(id) && File.Exists(Path);

    public static string Fingerprint(FileStream file) => Convert.ToHexString(SHA256.HashData(file));

    public ProcessStartInfo Command(Playback device)
    {
        if (!Outputs.Contains(device.Id) || !System.IO.Path.IsPathFullyQualified(Path) ||
            !System.IO.Path.GetFileName(Path).Equals("SoundVolumeView.exe",StringComparison.OrdinalIgnoreCase))
            throw new ActionFailure("Approve this output in Audio outputs on the PC.");
        return new ProcessStartInfo(Path) {
            UseShellExecute=false, CreateNoWindow=true, WindowStyle=ProcessWindowStyle.Hidden,
            ArgumentList = { "/SetDefault", device.Endpoint, "1" }
        };
    }

    public Process Start(Playback device)
    {
        var command = Command(device);
        using var file = File.OpenRead(Path);
        if (Fingerprint(file) != Hash) throw new ActionFailure("SoundVolumeView changed. Select it again on the PC.");
        return Process.Start(command) ?? throw new ActionFailure("Could not start SoundVolumeView.");
    }
}

sealed partial class Settings
{
    public OutputSwitcher? Switcher { get; set; }
}

sealed partial class Tray
{
    void AudioOutputs()
    {
        using var f = Window("Audio outputs",446);
        List<Playback> outputs;
        try
        {
            using var devices = new MMDeviceEnumerator();
            outputs = Playback.Active(devices);
        }
        catch (Exception) { MessageBox.Show("Could not read Windows playback devices."); return; }
        var owner = settings.Device;
        var grant = settings.Switcher;
        var path = new TextBox {Left=20,Top=90,Width=420,ReadOnly=true,Text=grant?.Path,PlaceholderText="Switching disabled"};
        var choices = new CheckedListBox { Left=20,Top=226,Width=420,Height=145,CheckOnClick=true,HorizontalScrollbar=true };
        foreach (var device in outputs) choices.Items.Add(device.Name,grant?.Outputs.Contains(device.Id)==true);
        f.Controls.AddRange([
            Caption("Optional switching uses your copy of SoundVolumeView. Allow only the playback devices you want to select from the iPad. Presets work without it.",10,75),
            path, Button("Choose utility",20,130,() => {
                using var picker = new OpenFileDialog { Filter="SoundVolumeView|SoundVolumeView.exe", CheckFileExists=true };
                if (picker.ShowDialog()!=DialogResult.OK) return;
                if (!Path.GetFileName(picker.FileName).Equals("SoundVolumeView.exe",StringComparison.OrdinalIgnoreCase))
                { MessageBox.Show("Select SoundVolumeView.exe."); return; }
                try
                {
                    using var file = File.OpenRead(picker.FileName);
                    grant = new(picker.FileName, OutputSwitcher.Fingerprint(file), []);
                    path.Text = grant.Path;
                }
                catch (Exception) { MessageBox.Show("Could not verify that file."); }
            }),
            Button("Disable switching",240,130,() => { grant=null; path.Clear(); choices.ClearSelected();
                for (int i=0; i<choices.Items.Count;i++) choices.SetItemChecked(i,false); }),
            Caption("Approved multimedia outputs",176,42),choices,
            Button("Cancel",20,388,f.Close),Button("Save",240,388,() => {
                var ids = choices.CheckedIndices.Cast<int>().Select(i => outputs[i].Id).ToArray();
                if (grant != null && ids.Length == 0) { MessageBox.Show("Choose an output or disable switching."); return; }
                lock (server.Gate)
                {
                    if (settings.Device != owner)
                    {
                        MessageBox.Show("Pairing changed. Reopen Audio outputs.");
                        return;
                    }
                    var old = settings.Switcher;
                    settings.Switcher = grant == null ? null : grant with { Outputs=ids };
                    try { settings.Save(); }
                    catch (Exception)
                    {
                        settings.Switcher = old;
                        MessageBox.Show("Could not save audio permissions.");
                        return;
                    }
                    server.Pause(server.Paused);
                }
                f.Close();
            })
        ]);
        f.ShowDialog();
    }
}

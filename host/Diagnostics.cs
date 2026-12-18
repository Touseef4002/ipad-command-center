using Microsoft.Win32;
using Windows.ApplicationModel;

namespace CommandCenter;

sealed record Outcome(DateTimeOffset At, string Action, long Milliseconds, string Result);

sealed partial class Server
{
    public readonly Queue<Outcome> History = new();

    void Record(string action,long start,string result)
    {
        lock (Gate)
        {
            if (History.Count == 100) History.Dequeue();
            History.Enqueue(new(DateTimeOffset.Now,action,Environment.TickCount64 - start,result));
        }
    }

    void SaveSettings() => save();
}

sealed partial class Tray
{
    void Diagnostics()
    {
        using var f = Window("Recent actions · this session",440);
        var log = new ListBox { Left=12,Top=12,Width=436,Height=350,HorizontalScrollbar=true };
        lock (server.Gate)
            foreach (var e in server.History.Reverse())
                log.Items.Add($"{e.At:HH:mm:ss}  {e.Action}  {e.Milliseconds} ms  {e.Result}");
        f.Controls.AddRange([log,Button("Clear history",20,380,() => {
            lock (server.Gate) server.History.Clear();
            log.Items.Clear();
        }),Button("Done",240,380,f.Close)]);
        f.ShowDialog();
    }

    static async void Startup(ToolStripMenuItem item,bool toggle)
    {
        try
        {
            bool packaged;
            try { packaged = Package.Current != null; }
            catch (InvalidOperationException) { packaged = false; }
            if (packaged)
            {
                var entry = await StartupTask.GetAsync("CommandCenterStartup");
                if (toggle)
                {
                    if (entry.State == StartupTaskState.Enabled) entry.Disable();
                    else if (await entry.RequestEnableAsync() != StartupTaskState.Enabled)
                        MessageBox.Show("Enable Command Center under Windows Startup Apps.");
                }
                item.Checked = entry.State == StartupTaskState.Enabled;
            }
            else
            {
                const string path = @"Software\Microsoft\Windows\CurrentVersion\Run";
                const string key = "iPadCommandCenter";
                using var reg = Registry.CurrentUser.OpenSubKey(path,toggle);
                if (reg == null) throw new InvalidOperationException();
                var command = $"\"{Environment.ProcessPath}\"";
                if (toggle)
                {
                    if (reg.GetValue(key) != null) reg.DeleteValue(key);
                    else reg.SetValue(key,command);
                }
                item.Checked = reg.GetValue(key) != null;
            }
        }
        catch
        {
            item.Enabled = false;
            if (toggle) MessageBox.Show("Startup registration unavailable.");
        }
    }
}

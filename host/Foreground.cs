using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CommandCenter;

sealed partial class Settings
{
    public Dictionary<string, Guid> FollowApps { get; set; } = [];
    public Guid? Match(string? path)
    {
        if (path == null) return null;
        foreach (var (file, id) in FollowApps)
            if (file.Equals(path,StringComparison.OrdinalIgnoreCase) && Profiles.Any(p=>p.Id==id)) return id;
        return null;
    }
}

sealed partial class Server
{
    public event Action? ViewerChanged;
    public bool Following
    {
        get { lock (Gate) return current!=null && Ready && settings.FollowApps.Count!=0; }
    }

    public void ForegroundChanged(string? file)
    {
        lock (Gate)
            if (Following) current!.Suggest(settings.Match(file));
    }

    internal sealed partial class Session
    {
        Guid? suggested;
        public void Suggest(Guid? profile)
        {
            if (!Enabled || suggested==profile) return;
            suggested = profile;
            Send(new { match = profile });
        }
    }
}

sealed partial class Tray
{
    delegate void FocusEvent(IntPtr hook,uint type,IntPtr hwnd,int obj,int child,uint thread,uint time);
    [DllImport("user32")] static extern IntPtr SetWinEventHook(uint from,uint to,IntPtr module,FocusEvent fn,uint process,uint thread,uint flags);
    [DllImport("user32")] static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr window,out int pid);

    readonly System.Windows.Forms.Timer settle = new() { Interval = 750 };
    IntPtr hook, focused;
    FocusEvent? handler;

    void WatchForeground()
    {
        if (ui.IsDisposed) return;
        ui.BeginInvoke(() => {
            if (!server.Following) { Unwatch(); return; }
            handler ??= (_,_,window,_,_,_,_) => Changed(window);
            if (hook==0) hook = SetWinEventHook(3,3,IntPtr.Zero,handler,0,0,0);
            if (hook!=0) Changed(GetForegroundWindow());
            else icon.ShowBalloonTip(3000,"Automatic profiles","Windows focus tracking is unavailable.",ToolTipIcon.Warning);
        });
    }

    void Changed(IntPtr window)
    {
        settle.Stop();
        focused = window;
        settle.Start();
    }

    void FocusSettled(object? sender,EventArgs e)
    {
        settle.Stop();
        if (hook==0 || !server.Following || focused!=GetForegroundWindow()) return;
        string? path = null;
        try
        {
            GetWindowThreadProcessId(focused,out var pid);
            using var process = Process.GetProcessById(pid);
            path = process.MainModule?.FileName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) {}
        if (focused==GetForegroundWindow()) server.ForegroundChanged(path);
    }

    void Unwatch()
    {
        settle.Stop();
        if (hook!=0) UnhookWinEvent(hook);
        hook = IntPtr.Zero;
    }

    void AutomaticProfiles()
    {
        using var f = Window("Automatic profiles",412);
        Profile[] profiles;
        int revision;
        Dictionary<string,Guid> rules;
        lock (server.Gate)
        {
            profiles = settings.Profiles;
            revision = settings.Revision;
            rules = new(settings.FollowApps,StringComparer.OrdinalIgnoreCase);
        }
        var select = new ComboBox { Top=93,Left=20,Width=200,DropDownStyle=ComboBoxStyle.DropDownList };
        select.Items.AddRange(profiles.Select(p=>p.Name).ToArray());
        select.SelectedIndex=0;
        var list = new ListBox {Top=150,Left=20,Width=420,Height=140,HorizontalScrollbar=true,
            DisplayMember="Value",ValueMember="Key"};
        void Refresh() => list.DataSource = rules.Select(r=>new KeyValuePair<string,string>(r.Key,
            $"{profiles.FirstOrDefault(p=>p.Id==r.Value)?.Name}   ·   {r.Key}")).ToList();
        Refresh();
        f.Controls.AddRange([
            Caption("Choose a profile and an app. After 750 ms of steady focus, the iPad switches layouts. No buttons run automatically.",12,66),
            select, list, Button("Choose application",240,87,() => {
                using var file = new OpenFileDialog {Filter="Windows application|*.exe",CheckFileExists=true};
                if (file.ShowDialog()!=DialogResult.OK || !file.FileName.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)) return;
                rules[file.FileName]=profiles[select.SelectedIndex].Id;
                Refresh();
            }),
            Button("Remove selected",20,294,() => {
                if (list.SelectedValue is string file) { rules.Remove(file); Refresh(); }
            }),
            Button("Cancel",20,354,f.Close),
            Button("Save mappings",240,354,() => {
                string? error = null;
                lock (server.Gate)
                {
                    if (settings.Revision!=revision) error = "Profiles changed on the iPad. Reopen this window.";
                    else
                    {
                        var before = settings.FollowApps;
                        settings.FollowApps=rules;
                        try { settings.Save(); server.Pause(server.Paused); }
                        catch(Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            settings.FollowApps=before;
                            error = "Could not save automatic profiles.";
                        }
                    }
                }
                if (error!=null) MessageBox.Show(error);
                else f.Close();
            })
        ]);
        f.ShowDialog();
    }
}

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace CommandCenter;

sealed partial class Settings
{
    public bool AllowWallpaper { get; set; }
    public string? KeyboardApp { get; set; }
}

sealed partial class Tray
{
    void DesktopControls()
    {
        using var f = Window("Wallpaper and keyboard",384);
        var allow = new CheckBox { Text="Allow Aftertone previews and confirmation", Left=20,Top=12,Width=420,Height=40,
            Checked=settings.AllowWallpaper };
        var keyboard = settings.KeyboardApp;
        var path = new TextBox { Left=20,Top=246,Width=420,ReadOnly=true,Text=keyboard,PlaceholderText="Keyboard matching off" };
        f.Controls.AddRange([allow,
            Caption("Open Aftertone on this PC to use the wallpaper panel. Changes revert unless kept within 45 seconds.",50,62),
            Caption("Optional keyboard matching lets the paired iPad start or stop TUF Ambient. It samples your primary screen locally and can keep running after disconnect.",110,88),
            Button("Select TUF Ambient",20,200,() => {
                using var picker = new OpenFileDialog { Filter="TUF Ambient|TufAmbient.exe",CheckFileExists=true };
                if (picker.ShowDialog() == DialogResult.OK &&
                    Path.GetFileName(picker.FileName).Equals("TufAmbient.exe",StringComparison.OrdinalIgnoreCase))
                    path.Text = keyboard = picker.FileName;
            }),
            Button("Remove permission",240,200,() => { keyboard = null; path.Clear(); }),
            path,Button("Cancel",20,310,f.Close),Button("Save",240,310,() => {
                lock (server.Gate)
                {
                    var old = (settings.AllowWallpaper,settings.KeyboardApp);
                    server.Pause(server.Paused);
                    (settings.AllowWallpaper,settings.KeyboardApp) = (allow.Checked,keyboard);
                    try { settings.Save(); }
                    catch (IOException)
                    {
                        (settings.AllowWallpaper,settings.KeyboardApp) = old;
                        MessageBox.Show("Could not save desktop permissions.");
                        return;
                    }
                }
                f.Close();
            })]);
        f.ShowDialog();
    }
}

sealed partial class Server
{
    internal sealed partial class Session
    {
        Aftertone? wallpaper;
        async Task Desktop(Command command)
        {
            string? keyboard;
            bool allow;
            lock (host.Gate)
            {
                if (!Enabled) return;
                keyboard = host.Config.KeyboardApp;
                allow = host.Config.AllowWallpaper;
            }
            if (command.Action is "keyboardState" or "keyboardSet")
            {
                if (keyboard == null) throw new ActionFailure("Choose TUF Ambient in the PC tray settings.");
                if (command.Action == "keyboardSet" && command.Value is not (0 or 1))
                    throw new ActionFailure("Invalid keyboard selection");
                var on = TufControls.Sync(keyboard,command.Action=="keyboardSet" ? command.Value==1 : null,Token);
                Send(new { reply = command.Id, keyboard = on });
            }
            else
            {
                if (!allow) throw new ActionFailure("Enable Aftertone in the PC tray settings.");
                wallpaper ??= new(Aftertone.LocalPipe);
                var result = await wallpaper.Execute(command.Action,command.Scene,Token);
                Send(new { reply = command.Id, wallpaper = result });
            }
        }
    }
}

static class TufControls
{
    delegate bool WindowCallback(IntPtr window,IntPtr data);
    [DllImport("user32")] static extern bool EnumChildWindows(IntPtr parent,WindowCallback callback,IntPtr data);
    [DllImport("user32")] static extern bool IsWindowEnabled(IntPtr window);
    [DllImport("oleacc.dll")]
    static extern int AccessibleObjectFromWindow(IntPtr window,uint id,ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out Accessibility.IAccessible accessible);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr window,out int pid);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window,StringBuilder name,int length);
    [DllImport("user32",CharSet=CharSet.Unicode)]
    static extern IntPtr SendMessageTimeout(IntPtr window,uint msg,int length,StringBuilder? text,
        uint flags,uint ms,out IntPtr result);

    public static bool Sync(string exe,bool? desired,CancellationToken ct)
    {
        var processes = Process.GetProcessesByName("TufAmbient");
        try
        {
            var matching = processes.Where(p=>p.MainWindowTitle == "TUF Ambient" &&
                string.Equals(p.MainModule?.FileName,exe,StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matching.Length != 1) throw new ActionFailure("Open one copy of the approved TUF Ambient app.");
            return Buttons(matching[0].MainWindowHandle,matching[0].Id,desired,ct);
        }
        finally { foreach (var p in processes) p.Dispose(); }
    }

    // TUF Ambient has no control API. Address only its two named WinForms buttons.
    internal static bool Buttons(IntPtr form,int pid,bool? desired,CancellationToken ct)
    {
        IntPtr start = 0, stop = 0;
        var label = new StringBuilder(128);
        EnumChildWindows(form,(window,_) => {
            GetWindowThreadProcessId(window,out int owner);
            if (owner != pid || GetClassName(window,label,label.Capacity)==0 ||
                !label.ToString().StartsWith("WindowsForms10.BUTTON.",StringComparison.OrdinalIgnoreCase)) return true;
            if (SendMessageTimeout(window,0x000D,label.Capacity,label,2,180,out var result)==0) return false;
            if (label.ToString()=="Start sync") start=window;
            if (label.ToString()=="Stop") stop=window;
            return start==0 || stop==0;
        },0);
        if (start==0 || stop==0 || IsWindowEnabled(start)==IsWindowEnabled(stop))
            throw new ActionFailure("TUF Ambient controls unavailable");
        if (desired.HasValue && desired.Value!=IsWindowEnabled(stop))
        {
            var button = desired.Value ? start : stop;
            GetWindowThreadProcessId(button,out var owner);
            ct.ThrowIfCancellationRequested();
            var iid = typeof(Accessibility.IAccessible).GUID;
            if (owner!=pid || AccessibleObjectFromWindow(button,0xfffffffc,ref iid,out var control)!=0 ||
                !Program.Unlocked()) throw new ActionFailure("Cannot reach TUF Ambient.");
            ct.ThrowIfCancellationRequested();
            control.accDoDefaultAction(0);
            if (IsWindowEnabled(stop)!=desired.Value || IsWindowEnabled(start)==desired.Value)
                throw new ActionFailure("Sync unconfirmed. Check TUF Ambient on the PC.");
        }
        return IsWindowEnabled(stop);
    }
}

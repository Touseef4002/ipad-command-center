using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace CommandCenter;

static class Actions
{
    [DllImport("shell32")] static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
    [DllImport("user32")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr window,out int pid);
    [DllImport("user32")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("advapi32")] static extern bool OpenProcessToken(IntPtr process,uint access,out IntPtr token);
    [DllImport("advapi32")] static extern bool GetTokenInformation(IntPtr token,int query,out int value,int size,out int needed);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr token);

    [StructLayout(LayoutKind.Explicit,Size=40)]
    struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Key;
        [FieldOffset(12)] public uint Flags;
    }

    public static string Downloads()
    {
        var id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
        Marshal.ThrowExceptionForHR(SHGetKnownFolderPath(ref id,0,IntPtr.Zero,out var ptr));
        try { return Marshal.PtrToStringUni(ptr)!; }
        finally { Marshal.FreeCoTaskMem(ptr); }
    }

    static bool Local(string path) => Path.IsPathFullyQualified(path) && !path.StartsWith('\\');
    public static bool Valid(Binding b)
    {
        if (b.Name.Length is < 1 or > 36) return false;
        if (b.Kind == "Link") return Uri.TryCreate(b.Target,UriKind.Absolute,out var u) &&
            u.Scheme == "https" && u.UserInfo == "";
        if (!Local(b.Target)) return false;
        if (b.Kind == "Folder") return Directory.Exists(b.Target);
        if (!b.Target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) || !File.Exists(b.Target)) return false;
        if (b.Kind == "Shortcut")
            return Regex.IsMatch(b.Argument,@"^(Ctrl\+)?(Alt\+)?(Shift\+)?([A-Z0-9]|F[1-9]|F1[0-2])$") && b.Argument.Contains('+');
        return b.Kind == "Application" && (b.Argument == "" || (Local(b.Argument) && Directory.Exists(b.Argument)));
    }

    static string Shortcut(Binding binding)
    {
        var window = GetForegroundWindow();
        GetWindowThreadProcessId(window,out var pid);
        using var target = Process.GetProcessById(pid);
        if (!string.Equals(target.MainModule?.FileName,binding.Target,StringComparison.OrdinalIgnoreCase))
            throw new ActionFailure("Focus " + Path.GetFileNameWithoutExtension(binding.Target) + " first");
        if (!OpenProcessToken(target.Handle,8,out var token)) throw new ActionFailure("Target unavailable");
        try
        {
            if (!GetTokenInformation(token,20,out var elevated,4,out _) || elevated != 0)
                throw new ActionFailure("Elevated targets are blocked");
        }
        finally { CloseHandle(token); }
        if (new[] {16,17,18,91,92}.Any(k => GetAsyncKeyState(k)<0)) throw new ActionFailure("Release modifier keys first");
        var keys = binding.Argument.Split('+').Select(k => (ushort)(k switch {
            "Ctrl"=>17, "Alt"=>18, "Shift"=>16, _ when k.Length==1 => (int)k[0],
            _ => (int)Enum.Parse<Keys>(k)
        })).ToArray();
        var inputs = keys.Select(k=>new Input {Type=1, Key=k})
            .Concat(keys.Reverse().Select(k=>new Input {Type=1, Key=k, Flags=2})).ToArray();
        if (!Environment.Is64BitProcess || !Program.Unlocked() || GetForegroundWindow()!=window ||
            SendInput((uint)inputs.Length,inputs,40)!=inputs.Length) throw new ActionFailure("Shortcut unconfirmed");
        return "Shortcut dispatched";
    }

    public static async Task<string> Open(Binding b, CancellationToken ct)
    {
        if (!Valid(b)) throw new ActionFailure("App unavailable. Check PC settings.");
        ct.ThrowIfCancellationRequested();
        if (b.Kind=="Shortcut") return Shortcut(b);
        if (b.Kind!="Application")
        {
            Process.Start(new ProcessStartInfo(b.Target) { UseShellExecute=true })?.Dispose();
            return b.Kind == "Link" ? "Opened link" : "Opened folder";
        }
        var info = new ProcessStartInfo(b.Target) { UseShellExecute=false };
        if (b.Argument.Length>0) info.ArgumentList.Add(b.Argument);
        using var process = Process.Start(info) ?? throw new ActionFailure("App unavailable");
        for (int i=0;i<40;i++)
        {
            await Task.Delay(200,ct);
            process.Refresh();
            if (!process.HasExited && process.MainWindowHandle != IntPtr.Zero) return "Window confirmed";
            if (process.HasExited && process.ExitCode != 0) break;
            if (process.HasExited)
            {
                GetWindowThreadProcessId(GetForegroundWindow(),out var pid);
                if (pid == 0) continue;
                using var focused = Process.GetProcessById(pid);
                if (string.Equals(focused.MainModule?.FileName,b.Target,StringComparison.OrdinalIgnoreCase))
                    return "Window confirmed";
            }
        }
        throw new ActionFailure("Window not confirmed in 8 seconds");
    }
}

sealed partial class Tray
{
    void Catalog()
    {
        using var f = Window("Approved actions",490);
        var list = new ListBox { Top=12,Left=20,Width=420,Height=120,DisplayMember="Value",ValueMember="Key" };
        var name = new TextBox { Top=145,Left=20,Width=240,PlaceholderText="Action name",MaxLength=36 };
        var kind = new ComboBox { Top=145,Left=270,Width=170,DropDownStyle=ComboBoxStyle.DropDownList };
        kind.Items.AddRange(["Application","Folder","Link","Shortcut"]);
        kind.SelectedIndex=0;
        var target = new TextBox { Top=195,Left=20,Width=420,PlaceholderText="Full .exe path, folder or HTTPS link" };
        var extra = new TextBox { Top=240,Left=20,Width=420,PlaceholderText="Optional project folder or shortcut like Ctrl+Shift+P" };
        void Refresh() => list.DataSource=settings.Catalog.Select(k=>new KeyValuePair<string,string>(k.Key,k.Value.Name)).ToList();
        Refresh();
        f.Controls.AddRange([list,name,kind,target,extra,
            Caption("Shortcuts require the exact foreground .exe path. Use Ctrl, Alt, Shift in that order plus a letter, digit or F1-F12.",276,62),
            Button("Browse target",20,340,() => {
                if (kind.Text == "Folder")
                {
                    using var chooser = new FolderBrowserDialog();
                    if (chooser.ShowDialog()==DialogResult.OK) target.Text=chooser.SelectedPath;
                }
                else if (kind.Text != "Link")
                {
                    using var chooser = new OpenFileDialog { Filter="Application|*.exe" };
                    if (chooser.ShowDialog()==DialogResult.OK) target.Text=chooser.FileName;
                }
            }),
            Button("Add action",240,340,() => {
                var b = new Binding(name.Text.Trim(),kind.Text,target.Text.Trim(),extra.Text.Trim());
                if (!Actions.Valid(b)) { MessageBox.Show("Check the name, local target and shortcut or folder."); return; }
                lock (server.Gate)
                {
                    server.Pause(server.Paused);
                    settings.Catalog.Add(Guid.NewGuid().ToString("N"),b);
                    settings.Revision++;
                    settings.Save();
                }
                name.Clear(); target.Clear(); extra.Clear(); Refresh();
            }),
            Button("Remove selected",20,410,() => {
                if (list.SelectedValue is not string id || MessageBox.Show(
                    "Affected tiles and routines will need setup again. Continue?","Remove action",MessageBoxButtons.YesNo)!=DialogResult.Yes) return;
                lock (server.Gate)
                {
                    server.Pause(server.Paused);
                    settings.RemoveBinding(id);
                    settings.Save();
                }
                Refresh();
            }),Button("Done",240,410,f.Close)]);
        f.ShowDialog();
    }
}

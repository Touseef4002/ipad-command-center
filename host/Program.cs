using Microsoft.Win32;
using QRCoder;
using System.Runtime.InteropServices;
using System.Diagnostics;

namespace CommandCenter;

static class Program
{
    [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr handle);

    internal static bool Unlocked()
    {
        var handle = OpenInputDesktop(0, false, 0x100);
        return handle != IntPtr.Zero && CloseDesktop(handle);
    }

    [STAThread]
    static void Main(string[] args)
    {
        if (args is ["--codex-event"])
        {
            CodexFeed.Forward(CodexFeed.PipeName,Console.OpenStandardInput());
            Console.Write("{}");
            return;
        }
        using var mutex = new Mutex(true, @"Local\iPadCommandCenter", out var first);
        if (!first) return;
        ApplicationConfiguration.Initialize();
        try
        {
            using var tray = new Tray(Settings.Load());
            Application.Run(tray);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Could not start. Check your settings and local port 48731.\n" + ex.GetType().Name,
                "iPad Command Center");
        }
    }
}

sealed partial class Tray : ApplicationContext
{
    readonly Control ui = new();
    readonly NotifyIcon icon;
    readonly Settings settings;
    readonly Server server;
    readonly WebApplication app;
    volatile bool locked;
    readonly EventWaitHandle quit = new(false, EventResetMode.AutoReset,
        $@"Local\iPadCommandCenter.Exit.{Environment.ProcessId}", new NamedWaitHandleOptions { CurrentUserOnly = true });
    readonly RegisteredWaitHandle quitRegistration;

    public Tray(Settings config)
    {
        settings = config;
        _ = ui.Handle;
        server = new(settings, settings.Save, () => !locked && Program.Unlocked(),
            (key, code) => ui.BeginInvoke(() => Confirm(key, code)));
        settle.Tick += FocusSettled;
        server.ViewerChanged += WatchForeground;
        server.ConfigureActivity();
        app = server.Build();
        app.StartAsync().GetAwaiter().GetResult();
        var menu = new ContextMenuStrip();
        menu.Items.Add("Connect iPad", null, (_,_) => Connect());
        menu.Items.Add("Connection settings", null, (_,_) => Configure());
        menu.Items.Add("Approved actions", null, (_,_) => Catalog());
        menu.Items.Add("Automatic profiles", null, (_,_) => AutomaticProfiles());
        menu.Items.Add("Audio outputs", null, (_,_) => AudioOutputs());
        menu.Items.Add("Coding activity", null, (_,_) => ActivitySettingsDialog());
        menu.Items.Add("Notifications", null, (_,_) => Notifications());
        menu.Items.Add("Wallpaper and keyboard", null, (_,_) => DesktopControls());
        var pause = new ToolStripMenuItem("Pause controls");
        pause.Click += (_,_) => {
            server.Pause(!server.Paused);
            pause.Text = server.Paused ? "Resume controls" : "Pause controls";
        };
        menu.Items.Add(pause);
        menu.Items.Add("Paired device", null, (_,_) => {
            if (settings.Device == null) MessageBox.Show("No paired iPad.");
            else if (MessageBox.Show("Disconnect the paired browser and forget its key?", "Revoke access",
                MessageBoxButtons.YesNo) == DialogResult.Yes) server.Revoke();
        });
        menu.Items.Add("Recent actions", null, (_,_) => Diagnostics());
        var startup = new ToolStripMenuItem("Start at sign-in");
        startup.Click += (_,_) => Startup(startup,true);
        menu.Items.Add(startup);
        Startup(startup,false);
        menu.Items.Add("Exit", null, (_,_) => ExitThread());
        icon = new NotifyIcon { Text = "iPad Command Center", Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? SystemIcons.Application,
            ContextMenuStrip = menu, Visible = true };
        icon.DoubleClick += (_,_) => Connect();
        SystemEvents.SessionSwitch += SessionChanged;
        quitRegistration = ThreadPool.RegisterWaitForSingleObject(quit, (_,_) => {
            try { ui.BeginInvoke(ExitThread); }
            catch (InvalidOperationException) when (ui.IsDisposed) { }
        }, null, Timeout.Infinite, true);
        if (settings.Device == null) ui.BeginInvoke(Connect);
    }

    void SessionChanged(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect
            or SessionSwitchReason.RemoteConnect) locked = false;
        if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.RemoteDisconnect
            or SessionSwitchReason.ConsoleDisconnect)
        {
            locked = true;
            server.Pause(server.Paused);
        }
    }

    static Form Window(string title, int height) => new() {
        Text = title, ClientSize = new Size(460,height), StartPosition = FormStartPosition.CenterScreen,
        FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
        Font = new Font("Segoe UI", 10f), AutoScaleMode = AutoScaleMode.Dpi
    };
    static Label Caption(string label,int y,int height) => new() {
        Text = label, Left = 20, Width = 420, Height = height, Top = y,
        TextAlign = ContentAlignment.MiddleCenter
    };
    static Button Button(string text, int x, int y, Action onClick)
    {
        var b = new Button { Text = text, Left = x, Top = y, Width = 200, Height = 40 };
        b.Click += (_,_) => onClick();
        return b;
    }

    void Confirm(string key, string code)
    {
        using var f = Window("Pair this iPad?", 210);
        f.TopMost = true;
        var number = Caption(code, 50, 70);
        number.Font = new Font("Segoe UI", 26f, FontStyle.Bold);
        var approve = Button("Codes match", 240, 145, () => f.DialogResult = DialogResult.Yes);
        f.Controls.AddRange([Caption("Only approve a matching code on your iPad.", 10, 38), number,
            Button("Decline",20,145,f.Close),approve]);
        if (settings.Device != null) f.Controls.Add(Caption("This will replace the paired browser.",110,28));
        using var timer = new System.Windows.Forms.Timer { Interval = 90000 };
        timer.Tick += (_,_) => f.Close();
        timer.Start();
        server.Decide(key, f.ShowDialog() == DialogResult.Yes);
    }

    void Connect()
    {
        using var f = Window("Connect iPad  ·  " + Environment.MachineName, 455);
        var url = settings.Origin;
        using var qr = QRCodeGenerator.GenerateQrCode(url, QRCodeGenerator.ECCLevel.M);
        using var graphic = new QRCode(qr);
        using var bitmap = graphic.GetGraphic(6);
        f.Controls.AddRange([Caption(url, 6, 55),
            new PictureBox { Image = bitmap, Top = 66, Left = 119, Width = 222, Height = 222,
                SizeMode = PictureBoxSizeMode.Zoom },
            Caption(url == Server.Local
                ? "Local preview only. Configure a private HTTPS address before scanning with your iPad."
                : "Open in Safari on your private network. Add to Home Screen before pairing if desired.",300,70),
            Button("Connection settings",20,390, () => { f.Close(); Configure(); }),
            Button(url == Server.Local ? "Preview on PC" : "Copy address",240,390, () => {
                if (url == Server.Local) Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                else Clipboard.SetText(url);
            })]);
        f.ShowDialog();
    }

    void Configure()
    {
        using var f = Window("Connection settings", 230);
        var box = new TextBox { Text = settings.Origin, Top = 102, Left = 20, Width = 420 };
        f.Controls.AddRange([Caption("Proxy private HTTPS to " + Server.Local +
            "\nEnter its exact origin without a trailing slash.\nChanging the address revokes the paired browser.", 8, 88),
            box, Button("Use local preview", 20,160,() => box.Text = Server.Local),
            Button("Save address",240,160,() => {
                var url = box.Text.Trim();
                if (!Server.ValidOrigin(url)) { MessageBox.Show("Use a valid private HTTPS origin."); return; }
                if (url != settings.Origin) server.Revoke(url);
                f.Close();
            })]);
        if (f.ShowDialog() != DialogResult.None) Connect();
    }

    protected override void ExitThreadCore()
    {
        quitRegistration.Unregister(null);
        quit.Dispose();
        SystemEvents.SessionSwitch -= SessionChanged;
        server.ViewerChanged -= WatchForeground;
        Unwatch();
        settle.Dispose();
        server.Pause(true);
        server.ConfigureActivity(stop:true);
        icon.Visible = false;
        icon.Dispose();
        app.DisposeAsync().AsTask().GetAwaiter().GetResult();
        ui.Dispose();
        base.ExitThreadCore();
    }
}

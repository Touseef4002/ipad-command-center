using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace CommandCenter;

sealed partial class Settings
{
    public string[] Sources { get; set; } = [];
    public bool Preview { get; set; }
}

sealed class Inbox(Settings config, Action<object> send) : IDisposable
{
    UserNotificationListener? listener;
    volatile bool dirty = true;
    bool polling;
    public volatile bool Open;
    public void Resync() => dirty = true;
    void Changed(UserNotificationListener _, UserNotificationChangedEventArgs args) => dirty = true;
    static string Trim(string s) => s.Length <= 180 ? s : s[..180] + "…";

    public async Task Refresh(bool check)
    {
        if (!dirty && !check) return;
        var update = dirty;
        dirty = false;
        if (config.Sources.Length == 0)
        {
            if (update) send(new { inbox = new { status = "Choose apps in Windows tray settings" } });
            return;
        }
        try
        {
            var api = UserNotificationListener.Current;
            if (api.GetAccessStatus() != UserNotificationListenerAccessStatus.Allowed)
            {
                send(new { inbox = new { status = "Allow notification access on Windows" } });
                Dispose();
                return;
            }
            if (listener == null)
            {
                listener = api;
                try { api.NotificationChanged += Changed; }
                catch { polling = true; }
                update = true;
            }
            if (!update && !Open) return;
            var all = await api.GetNotificationsAsync(NotificationKinds.Toast);
            var items = new List<object>();
            foreach (var n in all.OrderByDescending(n => n.CreationTime))
            {
                try
                {
                    if (!config.Sources.Contains(n.AppInfo.AppUserModelId)) continue;
                    var text = config.Preview ? n.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric)?
                        .GetTextElements().Take(2).Select(t => Trim(t.Text)).ToArray() : null;
                    items.Add(new { app = n.AppInfo.DisplayInfo.DisplayName,
                        at = n.CreationTime.ToUnixTimeMilliseconds(), text });
                    if (items.Count == 50) break;
                }
                catch { /* An app can disappear while Windows enumerates its notifications. */ }
            }
            if (api.GetAccessStatus() != UserNotificationListenerAccessStatus.Allowed) throw new UnauthorizedAccessException();
            send(new { inbox = new { items, polling } });
        }
        catch { send(new { inbox = new { status = "Notifications unavailable on this PC" } }); }
    }
    public void Dispose()
    {
        if (listener != null && !polling) listener.NotificationChanged -= Changed;
        listener = null;
    }
}

sealed partial class Tray
{
    sealed record Source(string Id,string Name)
    {
        public override string ToString() => Name;
    }

    void Notifications()
    {
        using var f = Window("Notification settings",440);
        var apps = new CheckedListBox { Top=100, Left=20, Width=420, Height=210, CheckOnClick=true };
        var previews = new CheckBox { Top=316, Left=20, Width=420, Height=40,
            Text="Include title and body previews for these apps", Checked=settings.Preview };
        foreach (var id in settings.Sources) apps.Items.Add(new Source(id,id),true);
        f.Controls.AddRange([Caption("Share only selected apps with the paired iPad.\nLoad apps to request access and list current senders.",5,72),
            apps,previews,Button("Save choices",240,375,() => {
                lock (server.Gate)
                {
                    server.Pause(server.Paused);
                    settings.Sources = apps.CheckedItems.Cast<Source>().Select(a => a.Id).ToArray();
                    settings.Preview = previews.Checked;
                    settings.Save();
                }
                f.Close();
            })]);
        var load = new Button { Text="Load apps", Left=20, Top=375, Width=200, Height=40 };
        f.Controls.Add(load);
        load.Click += async (_,_) => {
            try
            {
                var api = UserNotificationListener.Current;
                if (await api.RequestAccessAsync() != UserNotificationListenerAccessStatus.Allowed)
                {
                    MessageBox.Show("Enable notification listener access in Windows privacy settings.");
                    return;
                }
                var all = await api.GetNotificationsAsync(NotificationKinds.Toast);
                if (f.IsDisposed) return;
                var chosen = apps.CheckedItems.Cast<Source>().Select(a => a.Id).ToHashSet();
                var known = apps.Items.Cast<Source>().ToDictionary(a => a.Id);
                foreach (var item in all)
                {
                    var app = item.AppInfo;
                    known[app.AppUserModelId] = new(app.AppUserModelId,app.DisplayInfo.DisplayName);
                }
                apps.Items.Clear();
                foreach (var a in known.Values.OrderBy(a => a.Name)) apps.Items.Add(a,chosen.Contains(a.Id));
                if (known.Count == 0) MessageBox.Show("No current Windows notifications. Try again after an alert arrives.");
            }
            catch { MessageBox.Show("Listener unavailable. Check package installation and Windows notification permissions."); }
        };
        f.ShowDialog();
    }
}

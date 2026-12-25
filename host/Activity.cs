namespace CommandCenter;

sealed record ActivitySettings(GitHubAccess? GitHub=null,bool Codex=false);

sealed partial class Settings
{
    public ActivitySettings Activity { get; set; } = new();
}

sealed partial class Server
{
    GitHubFeed? github;
    CodexFeed? codex;
    CancellationTokenSource? listener;

    public void ConfigureActivity(bool stop=false)
    {
        lock (Gate)
        {
            bool enabled = !stop && settings.Device!=null;
            github = enabled && settings.Activity.GitHub is { } git ? new(git,GitHubFeed.Client) : null;
            if (enabled && settings.Activity.Codex)
            {
                if (codex!=null) return;
                listener = new();
                codex = new();
                _ = codex.Listen(CodexFeed.PipeName,listener.Token);
            }
            else
            {
                listener?.Cancel();
                listener?.Dispose();
                listener = null;
                codex = null;
            }
        }
    }

    internal sealed partial class Session
    {
        long activityView;
        int activityMask;
        CancellationTokenSource? polling;
        GitHubFeed.Repository[]? previousRows;
        CodexFeed.Entry[]? previous;
        bool unavailable;

        void Activity(Command cmd)
        {
            if ((cmd.Value & 1)==0)
            {
                polling?.Cancel();
                polling?.Dispose();
                polling = null;
                previousRows = null;
            }
            activityMask = cmd.Value;
            activityView = cmd.Id;
            previous = null;
            if ((activityMask & 1)!=0)
            {
                if (host.github is { } feed)
                {
                    if (polling==null)
                    {
                        polling = CancellationTokenSource.CreateLinkedTokenSource(Token);
                        var ct = polling.Token;
                        _ = Task.Run(()=>PollGitHub(feed,ct),ct);
                    }
                    else if (previousRows!=null) Send(new {view=cmd.Id,github=previousRows});
                }
                else Send(new {view=cmd.Id,github=Array.Empty<object>()});
            }
            UpdateCodex();
        }

        async Task PollGitHub(GitHubFeed feed,CancellationToken ct)
        {
            try
            {
                while (true)
                {
                    var rows = await feed.Poll(DateTimeOffset.UtcNow.ToUnixTimeSeconds(),ct);
                    lock (host.Gate)
                    {
                        if (ct.IsCancellationRequested || !Enabled) return;
                        if (rows!=previousRows) Send(new {view=activityView,github=rows});
                        previousRows=rows;
                    }
                    await Task.Delay(TimeSpan.FromSeconds(60),ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception)
            {
                lock (host.Gate)
                    if (!ct.IsCancellationRequested && Enabled)
                        Send(new {view=activityView,githubError=true});
            }
        }

        void UpdateCodex()
        {
            if ((activityMask & 2)==0) return;
            var sessions = host.codex?.Snapshot(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) ?? [];
            bool error = host.codex?.Unavailable==true;
            if (previous!=null && error==unavailable && previous.SequenceEqual(sessions)) return;
            previous = sessions;
            unavailable = error;
            Send(new {view=activityView,codex=new {enabled=host.codex!=null,unavailable,sessions}});
        }
    }
}

sealed partial class Tray
{
    void ActivitySettingsDialog()
    {
        var owner = settings.Device;
        if (owner==null) { MessageBox.Show("Pair your browser first."); return; }
        using var f = Window("Coding activity",540);
        var old = settings.Activity;
        var repos = new TextBox { Left=20,Top=68,Width=420,Height=100,Multiline=true,
            Lines=old.GitHub?.Repositories ?? [], PlaceholderText="owner/repository" };
        var token = new TextBox { Left=20,Top=228,Width=420,UseSystemPasswordChar=true,MaxLength=512,
            PlaceholderText=old.GitHub?.Secret==null ? "Optional fine-grained token" : "Saved token • leave blank to keep" };
        var forget = new CheckBox { Left=20,Top=264,Width=420,Text="Remove saved token" };
        var hooks = new CheckBox { Left=20,Top=310,Width=420,Checked=old.Codex,Text="Share local Codex session status" };
        var remove = new CheckBox { Left=20,Top=426,Width=420,Visible=!old.Codex,
            Text="Remove leftover Command Center hooks on save" };
        remove.CheckedChanged += (_,_)=>{ if (remove.Checked) hooks.Checked=false; };
        hooks.CheckedChanged += (_,_)=>{ if (hooks.Checked) remove.Checked=false; };
        f.Controls.AddRange([
            Caption("GitHub Actions • one owner/repository per line\nUp to four repositories. Clear the list to turn off.",8,56),repos,
            Caption("For reviews or private repos, grant read-only Actions and Pull requests access to selected repositories.",173,50),token,forget,
            hooks,Caption("Enabling adds commands to hooks.json. Review them in Codex Settings → Hooks. Disable to remove them. Only a session alias, status and time reach the iPad.",338,80),
            remove,
            Button("Cancel",20,486,f.Close), Button("Save",240,486,()=>{
                try
                {
                    var git = GitHubAccess.Create(repos.Lines,forget.Checked ? "" : token.Text.Trim(),forget.Checked ? null : old.GitHub?.Secret);
                    var next = new ActivitySettings(git.Repositories.Length>0 ? git : null,hooks.Checked);
                    lock (server.Gate)
                    {
                        if (settings.Device!=owner) throw new ActionFailure("Pairing changed. Reopen Coding activity.");
                        settings.Activity = next;
                        try
                        {
                            if (next.Codex!=old.Codex || remove.Checked)
                                CodexFeed.Configure(CodexFeed.HookPath,next.Codex,settings.Save);
                            else settings.Save();
                        }
                        catch { settings.Activity=old; throw; }
                        server.Pause(server.Paused);
                        server.ConfigureActivity();
                    }
                    f.Close();
                }
                catch (ActionFailure e) { MessageBox.Show(e.Message); }
                catch { MessageBox.Show("Could not save. Check local settings and Codex hooks.json."); }
            })
        ]);
        f.ShowDialog();
    }
}

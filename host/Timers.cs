namespace CommandCenter;

sealed record Phase(string Label, long End);
sealed record FocusTimer(long End, bool Pomodoro)
{
    // Four 25-minute blocks with a five-minute break between blocks.
    public const int CycleSeconds = (4*25 + 3*5)*60;

    public Phase? At(long now)
    {
        if (now >= End) return null;
        if (!Pomodoro) return new("Countdown",End);
        var start = End - CycleSeconds;
        int block = (int)Math.Clamp((now-start)/1800,0,3);
        long nextBreak = start + block*1800 + 1500;
        return now < nextBreak ? new($"Focus {block+1}/4",nextBreak) : new("Break",nextBreak+300);
    }
}

sealed record SleepTimer(int Generation, long Deadline)
{
    public bool Safe(long ticks, long lastHeartbeat, bool samePlayer) =>
        samePlayer && ticks-lastHeartbeat <= 3000 && ticks-Deadline is >= 0 and <= 1500;
}

sealed partial class Settings
{
    public FocusTimer? Focus { get; set; }
}

sealed partial class Server
{
    internal sealed partial class Session
    {
        Phase? phase;
        SleepTimer? sleep;

        void SaveFocus(FocusTimer? focus)
        {
            var old = host.Config.Focus;
            host.Config.Focus = focus;
            try { host.SaveSettings(); }
            catch { host.Config.Focus = old; throw; }
        }

        void SetTimer(Command cmd)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (cmd.Action == "stopTimer")
            {
                if (sleep == null && host.Config.Focus != null) SaveFocus(null);
                sleep = null;
                phase = null;
            }
            else
            {
                if (sleep != null || host.Config.Focus?.At(now) != null)
                    throw new ActionFailure("Stop the current timer first");
                if (cmd.Action != "pomodoro" && cmd.Value is < 1 or > 180)
                    throw new ActionFailure("Choose 1 to 180 minutes");
                if (cmd.Action == "sleepTimer")
                {
                    if (!music.CanPause(cmd.Generation)) throw new ActionFailure("Choose a playing session that supports pause");
                    sleep = new(cmd.Generation,Environment.TickCount64 + cmd.Value*60000);
                    phase = new("Music sleep",now + cmd.Value*60);
                }
                else
                {
                    bool pomodoro = cmd.Action == "pomodoro";
                    var focus = new FocusTimer(now + (pomodoro ? FocusTimer.CycleSeconds : cmd.Value*60),pomodoro);
                    SaveFocus(focus);
                    phase = focus.At(now);
                }
            }
            Send(new { reply=cmd.Id, timer=phase, now });
        }

        async Task CheckTimer()
        {
            Task pause;
            try
            {
                lock (host.Gate)
                {
                    if ((sleep == null && host.Config.Focus == null) || !Enabled) return;
                    if (sleep == null)
                    {
                        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                        var next = host.Config.Focus!.At(now);
                        if (next != phase)
                        {
                            string? timerMessage = phase == null ? null : next?.Label ?? "Timer finished";
                            phase = next;
                            Send(new { timer=phase, now, timerMessage });
                        }
                        if (next == null) host.Config.Focus = null;
                        return;
                    }
                    var pending = sleep;
                    long ticks = Environment.TickCount64;
                    var same = music.IsCurrent(pending.Generation);
                    if (same && ticks < pending.Deadline) return;
                    sleep = null;
                    phase = null;
                    Send(new { timer=(Phase?)null });
                    if (!pending.Safe(ticks,heartbeat,same) || !music.CanPause(pending.Generation))
                    {
                        Send(new { timerMessage="Sleep timer canceled. Playback unchanged." });
                        return;
                    }
                    pause = music.Execute("pause",pending.Generation,0);
                }
                await pause.WaitAsync(TimeSpan.FromSeconds(3),Token);
                Send(new { timerMessage="Sleep timer sent pause" });
            }
            catch (Exception) { Send(new { timerMessage="Music pause unconfirmed" }); }
        }
    }
}

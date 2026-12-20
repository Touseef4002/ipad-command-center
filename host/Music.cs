using Windows.Media.Control;
using Player = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace CommandCenter;

sealed class Music(Action<object> send) : IDisposable
{
    GlobalSystemMediaTransportControlsSessionManager? manager;
    Player? player;
    List<Player> players = [];
    int selected = -1;
    int generation;
    volatile bool listDirty = true, dirty = true;

    public async Task Start()
    {
        manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        manager.CurrentSessionChanged += Current;
        manager.SessionsChanged += Sessions;
    }

    void Current(GlobalSystemMediaTransportControlsSessionManager _, CurrentSessionChangedEventArgs args)
    {
        if (selected == -1) listDirty = true;
    }
    void Sessions(GlobalSystemMediaTransportControlsSessionManager _, SessionsChangedEventArgs args) => listDirty = true;
    void Track(Player _,MediaPropertiesChangedEventArgs args) => dirty = true;
    void Playback(Player _,PlaybackInfoChangedEventArgs args) => dirty = true;
    void Detach()
    {
        if (player == null) return;
        player.MediaPropertiesChanged -= Track;
        player.PlaybackInfoChanged -= Playback;
        player = null;
    }

    public async Task Refresh()
    {
        if (!dirty && !listDirty) return;
        if (listDirty)
        {
            listDirty = false;
            generation++;
            var previous = player;
            Detach();
            players = manager?.GetSessions().ToList() ?? [];
            if (selected >= 0) selected = previous != null && players.Contains(previous) ? players.IndexOf(previous) : -2;
            player = selected == -1 ? manager?.GetCurrentSession() : selected < 0 ? null : players[selected];
            if (player != null)
            {
                player.MediaPropertiesChanged += Track;
                player.PlaybackInfoChanged += Playback;
            }
        }
        dirty = false;
        var active = player;
        var info = active?.GetPlaybackInfo();
        var caps = info?.Controls;
        var properties = active == null ? null : await active.TryGetMediaPropertiesAsync();
        if (active != player || listDirty) return;
        send(new { music = new {
            generation, selected, players = players.Select(p => p.SourceAppUserModelId.Split('!')[0]).ToArray(),
            title = properties?.Title, artist = properties?.Artist, source = active?.SourceAppUserModelId,
            playing = info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
            play = caps?.IsPlayEnabled, pause = caps?.IsPauseEnabled,
            previous = caps?.IsPreviousEnabled, next = caps?.IsNextEnabled,
            seek = caps?.IsPlaybackPositionEnabled, duration = active?.GetTimelineProperties().EndTime.TotalSeconds,
            position = active?.GetTimelineProperties().Position.TotalSeconds,
            shuffle = caps?.IsShuffleEnabled, repeat = caps?.IsRepeatEnabled,
            shuffled = info?.IsShuffleActive, repeatMode = info?.AutoRepeatMode?.ToString()
        }});
    }

    public bool IsCurrent(int version) => !listDirty && version == generation && player != null;

    public bool CanPause(int version)
    {
        if (!IsCurrent(version)) return false;
        var info = player!.GetPlaybackInfo();
        return info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing &&
            info.Controls.IsPauseEnabled && IsCurrent(version);
    }

    public async Task Execute(string action,int version,int value)
    {
        if (version != generation || listDirty) throw new InvalidOperationException();
        if (action == "player" && value >= -1 && value < players.Count)
        {
            selected = value;
            Detach();
            player = value == -1 ? null : players[value];
            listDirty = true;
            return;
        }
        var p = player ?? throw new InvalidOperationException();
        var info = p.GetPlaybackInfo();
        var caps = info.Controls;
        var ok = action switch {
            "play" when caps.IsPlayEnabled => await p.TryPlayAsync(),
            "pause" when caps.IsPauseEnabled => await p.TryPauseAsync(),
            "next" when caps.IsNextEnabled => await p.TrySkipNextAsync(),
            "previous" when caps.IsPreviousEnabled => await p.TrySkipPreviousAsync(),
            "seek" when caps.IsPlaybackPositionEnabled && value >= 0 && value <= p.GetTimelineProperties().EndTime.TotalSeconds
                => await p.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(value).Ticks),
            "shuffle" when caps.IsShuffleEnabled => await p.TryChangeShuffleActiveAsync(info.IsShuffleActive != true),
            "repeat" when caps.IsRepeatEnabled => await p.TryChangeAutoRepeatModeAsync(
                info.AutoRepeatMode == Windows.Media.MediaPlaybackAutoRepeatMode.None
                ? Windows.Media.MediaPlaybackAutoRepeatMode.List : Windows.Media.MediaPlaybackAutoRepeatMode.None),
            _ => false
        };
        dirty = true;
        if (!ok) throw new InvalidOperationException();
    }

    public void Dispose()
    {
        Detach();
        if (manager == null) return;
        manager.CurrentSessionChanged -= Current;
        manager.SessionsChanged -= Sessions;
    }
}

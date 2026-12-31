namespace Lilt;

// A command can be visible before Spotify confirms it. Ignore older replies in that interval.
internal sealed record PlaybackGoal(bool Playing,string? SongId,long Started,string? DeviceId=null)
{
    public bool Matches(PlaybackState? value) => value!=null && value.Playing==Playing &&
        value.Song!=null && (SongId==null || value.Song.Id==SongId);
    public bool Waiting(PlaybackState? value,long now) => now-Started<3200 && !Matches(value) &&
        (DeviceId==null || value==null || value.Device.Id==DeviceId);
}

// Owned by one player on its dispatcher. Network calls and rendering stay outside this class.
internal sealed class PlaybackSession
{
    public PlaybackState? Current { get; private set; }
    public PlaybackState? Confirmed { get; private set; }
    public PlaybackGoal? Pending { get; private set; }
    public long Revision { get; private set; }
    public bool Acting => commands>0;
    int commands;
    bool syncing, queued;

    public void Apply(PlaybackState? value,bool preview=false)
    {
        Current=value;
        if (!preview) Confirmed=value;
    }

    public void SetVolume(int level)
    {
        if (Current!=null) Current=Current with { Device=Current.Device with { Volume=level } };
    }

    public void CancelGoal() => Pending=null;

    public void Invalidate()
    {
        CancelGoal();
        Revision++;
    }

    public long BeginCommand(bool transfer,bool? playing,string? songId)
    {
        commands++;
        if (transfer) CancelGoal();
        Expect(playing,songId);
        return ++Revision;
    }

    public void EndCommand() => commands--;

    public void Expect(bool? playing,string? songId)
    {
        if (playing is bool expected)
            Pending=new(expected,songId,Environment.TickCount64,Current?.Device.Id);
    }

    public bool TryBeginSync(bool requested)
    {
        if (Acting) return false;
        if (syncing) { queued|=requested; return false; }
        syncing=true;
        return true;
    }

    public bool EndSync()
    {
        syncing=false;
        bool repeat=queued;
        queued=false;
        return repeat;
    }

    public static bool PreferLocal(PlaybackState? fresh,Soloist.Snapshot live,long age) =>
        live.Login==Soloist.LoginState.Active && (fresh?.Song==null ||
        (age<2400 && (fresh.Song.Id!=live.TrackId || fresh.Playing!=(live.Status=="playing"))));

    // A null delay means the preview can be replaced by the latest observed state.
    public TimeSpan? Resolve(PlaybackGoal goal,PlaybackState? fresh,long now,out bool unconfirmed)
    {
        unconfirmed=false;
        if (goal.Waiting(fresh,now))
            return TimeSpan.FromMilliseconds(now-goal.Started<900 ? 300 : 750);
        CancelGoal();
        unconfirmed=!goal.Matches(fresh) && fresh?.Playing!=true && goal.Playing &&
            (goal.DeviceId==null || fresh?.Device.Id==goal.DeviceId);
        return null;
    }
}

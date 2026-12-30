using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Lilt;

public partial class MainWindow
{
    PlaybackState? state,confirmedState;
    internal sealed record PlaybackGoal(bool Playing,string? SongId,long Started,string? DeviceId=null)
    {
        public bool Matches(PlaybackState? value) => value!=null && value.Playing==Playing &&
            value.Song!=null && (SongId==null || value.Song.Id==SongId);
        public bool Waiting(PlaybackState? value,long now) => now-Started<3200 && !Matches(value) &&
            (DeviceId==null || value==null || value.Device.Id==DeviceId);
    }
    PlaybackGoal? pendingPlayback;
    bool syncQueued;
    readonly Stopwatch position = new();
    bool syncing, updating;
    readonly SemaphoreSlim commands=new(1,1);
    int pendingCommands;
    bool acting => pendingCommands>0;
    long revision;
    string? artUrl;
    CancellationTokenSource? pendingArt;
    readonly Queue<(string Url,BitmapImage Image)> recentArt=new();
    int? pendingLocalVolume;
    bool LocalVolume => state==null || state.Device.MatchesLocal(settings.Device);

    Song? LocalTrack(Soloist.Snapshot snapshot) => snapshot.TrackId is not { } id ? null :
        state?.Song?.Id==id ? state.Song : originalSongs.FirstOrDefault(s=>s.Id==id) ?? snapshot.Track;

    void LocalChanged(Soloist.Snapshot snapshot)
    {
        if (api==null || !LocalVolume || !ControlPane.IsEnabled || snapshot.Status is not ("playing" or "paused")) return;
        var local=api.ReconcileLocal(null,state,snapshot,LocalTrack(snapshot));
        if (local==null || pendingPlayback?.Waiting(local,Environment.TickCount64)==true) return;
        Apply(local);
    }

    async Task Sync(bool requested=false)
    {
        var current=api;
        if (!soloist.Running || current==null || acting || current.RetryDelay>TimeSpan.Zero) return;
        if (syncing) { syncQueued|=requested; return; }
        syncing=true;
        var version=revision;
        try
        {
            var fresh=await current.State(includeIdle:true);
            if (api!=current || revision!=version || !soloist.Running) return;
            if (fresh?.Device.MatchesLocal(settings.Device)==true && message==PairHint) message="";
            syncError="";
            if (LocalVolume && soloist.Latest is {Login:Soloist.LoginState.Active} live &&
                (fresh?.Song==null || (Environment.TickCount64-soloist.LastUpdate<2400 &&
                (fresh.Song.Id!=live.TrackId || fresh.Playing!=(live.Status=="playing")))))
            {
                var offset=live.Status=="playing" ? Math.Max(0,Environment.TickCount64-soloist.LastUpdate) : 0;
                fresh=current.ReconcileLocal(fresh,state,live with {PositionMs=live.PositionMs+(int)offset},LocalTrack(live));
            }
            if (pendingPlayback is { } goal)
            {
                if (!goal.Matches(fresh) && (fresh==null || fresh.Device.MatchesLocal(settings.Device)))
                {
                    var snapshot=await soloist.InspectPlayback(settings.Device,session.Token);
                    if (api!=current || revision!=version || !soloist.Running) return;
                    fresh=current.ReconcileLocal(fresh,state,snapshot,LocalTrack(snapshot));
                }
                if (goal.Waiting(fresh,Environment.TickCount64))
                {
                    poll.Interval=TimeSpan.FromMilliseconds(Environment.TickCount64-goal.Started<900 ? 300 : 750);
                    return;
                }
                pendingPlayback=null;
                if (!goal.Matches(fresh) && fresh?.Playing!=true && goal.Playing &&
                    (goal.DeviceId==null || fresh?.Device.Id==goal.DeviceId))
                    message="Spotify 尚未確認播放，請再試一次。";
            }
            Apply(fresh);
            if (pendingLocalVolume!=null && LocalVolume && !Pending(Volume))
                await SendLocalVolume(current);
            poll.Interval=TimeSpan.FromSeconds(WindowState==WindowState.Minimized ? 13 : fresh?.Playing==true ? 5 : 8);
        }
        catch (Exception ex)
        {
            if (current!=api || revision!=version) return;
            syncError=Explain(ex);
            poll.Interval=TimeSpan.FromSeconds(15);
            Status();
        }
        finally
        {
            syncing=false;
            if (syncQueued) { syncQueued=false; _=Sync(); }
        }
    }

    internal void Apply(PlaybackState? value,bool preview=false)
    {
        if (!preview) confirmedState=value;
        if (state?.Device.Id!=value?.Device.Id)
        {
            wheelRemainder=0;
            CancelEdit(Seek);
            if (!LocalVolume || (value!=null && !value.Device.MatchesLocal(settings.Device))) CancelEdit(Volume);
        }
        else if (state?.Song?.Id!=value?.Song?.Id) CancelEdit(Seek);
        state=value;
        updating=true;
        var track=state?.Song;
        Songs.Tag=state?.Playing==true ? track?.Id : null;
        var d=state?.Device;
        ShowDevice(d);
        bool active=d is { Restricted:false };
        var blocked=state?.Disallows ?? default;
        position.Restart();
        TrackName.Text=track==null ? "尚未播放" : (track.Explicit ? "🅴  " : "") + track.Name;
        Singer.Text=track?.Artist ?? "選擇歌單開始聆聽";
        Now.ToolTip=track==null ? null : $"{track.Name}  ·  {track.Artist}";
        SpotifyLink.Tag=track?.Link is { Length:>0 } link ? link : "https://open.spotify.com/";
        SpotifyLink.ToolTip=track==null ? "開啟 Spotify" : "在 Spotify 開啟目前曲目";
        if (artUrl!=track?.Image) _=LoadArt(track?.Image);
        Duration.Text=Song.Clock(track?.Duration ?? 0);
        PlayGlyph.Data=(Geometry)FindResource(state?.Playing==true ? "PauseSymbol" : "PlaySymbol");
        System.Windows.Automation.AutomationProperties.SetName(Play,state?.Playing==true ? "暫停" : "播放");
        Play.IsEnabled=d==null || (active && (track==null && LocalVolume && state?.Playing!=true
            ? !blocked.Yes("interrupting_playback") : !blocked.Yes(state?.Playing==true ? "pausing" : "resuming")));
        Next.IsEnabled=active && !blocked.Yes("skipping_next");
        Previous.IsEnabled=active && !blocked.Yes("skipping_prev");
        ShowMode();
        Seek.Maximum=Math.Max(1,track?.Duration ?? 0);
        Seek.IsEnabled=active && track?.Duration>0 && !blocked.Yes("seeking");
        Mute.IsEnabled=Volume.IsEnabled=d==null || (active && (LocalVolume || d!.SupportsVolume));
        Volume.ToolTip=LocalVolume ? "Lilt 音量" : Volume.IsEnabled ? "裝置音量" : "請使用裝置的音量鍵";
        ToolTipService.SetShowOnDisabled(Volume,true);
        if (!Volume.IsEnabled) CancelEdit(Volume);
        updating=false;
        if (!Pending(Volume)) RefreshVolume();
        Advance();
        Status();
    }

    void ShowMode()
    {
        var mode=state?.Mode ?? PlayMode.Ordered;
        bool one=mode==PlayMode.Loop && state?.Repeat=="track";
        ModeButton.IsEnabled=state?.NextMode()!=null;
        OrderedGlyph.Visibility=mode==PlayMode.Ordered ? Visibility.Visible : Visibility.Collapsed;
        ShuffleGlyph.Visibility=mode==PlayMode.Random ? Visibility.Visible : Visibility.Collapsed;
        LoopGlyph.Visibility=mode==PlayMode.Loop ? Visibility.Visible : Visibility.Collapsed;
        RepeatOne.Visibility=one ? Visibility.Visible : Visibility.Collapsed;
        ModeButton.Background=mode==PlayMode.Ordered ? Brushes.Transparent : (Brush)FindResource("Mint");
        string label=mode switch {PlayMode.Random=>"隨機播放",PlayMode.Loop=>one ? "單曲循環" : "歌單循環",_=>"順序播放"};
        ModeButton.ToolTip=label;
        System.Windows.Automation.AutomationProperties.SetName(ModeButton,label);
    }

    void RefreshVolume()
    {
        var device=state?.Device;
        updating=true;
        Volume.Value=LocalVolume ? pendingLocalVolume ?? (device?.SupportsVolume==true ? device.Volume : settings.Volume) : device!.Volume;
        updating=false;
        if (Volume.IsEnabled && device!=null)
        {
            if (device.MatchesLocal(settings.Device)) settings.Volume=(int)Volume.Value;
            if (Volume.Value>0) RememberVolume(device,(int)Volume.Value);
        }
        ShowVolume();
    }

    void ShowVolume()
    {
        bool muted=Volume.IsEnabled && Volume.Value==0;
        Mute.Content=muted ? "\uE74F" : "\uE767";
        string action=muted ? "取消靜音" : "靜音";
        Mute.ToolTip=action;
        System.Windows.Automation.AutomationProperties.SetName(Mute,action);
        Loudness.Text=Volume.IsEnabled ? $"{Volume.Value:0}%" : "—";
    }

    void RememberVolume(Device device,int level)
    {
        if (device.MatchesLocal(settings.Device)) settings.LastAudibleVolume=level;
        else remoteVolume[device.Id]=level;
    }

    int wheelRemainder;
    void LeaveVolume(object sender,MouseEventArgs e) => wheelRemainder=0;
    void AdjustVolume(object sender,MouseWheelEventArgs e)
    {
        if (!Volume.IsEnabled || Volume.IsMouseCaptureWithin) return;
        e.Handled=true;
        // Accumulate partial notches from precision wheels without changing the system mixer.
        const int notch=120;
        wheelRemainder+=e.Delta;
        int steps=wheelRemainder/notch;
        wheelRemainder%=notch;
        if (steps!=0) Volume.Value=Math.Clamp(Volume.Value+steps*5,Volume.Minimum,Volume.Maximum);
    }

    void ToggleMute(object sender,RoutedEventArgs e)
    {
        if (!Volume.IsEnabled) return;
        // Changing the slider uses the same local target, debounce and error handling as a drag.
        if (Volume.Value>0)
        {
            if (LocalVolume) settings.LastAudibleVolume=(int)Volume.Value;
            else RememberVolume(state!.Device,(int)Volume.Value);
            Volume.Value=0;
        }
        else
        {
            int level=LocalVolume ? settings.LastAudibleVolume
                : remoteVolume.GetValueOrDefault(state!.Device.Id,20);
            Volume.Value=level is >=1 and <=100 ? level : 40;
        }
    }

    async Task LoadArt(string? url)
    {
        pendingArt?.Cancel();
        artUrl=url;
        Art.Source=null;
        if (!Uri.TryCreate(url,UriKind.Absolute,out var uri) || uri.Scheme!="https" ||
            !(uri.Host.EndsWith(".scdn.co",StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith(".spotifycdn.com",StringComparison.OrdinalIgnoreCase))) return;
        foreach (var cached in recentArt)
            if (cached.Url==url) { Art.Source=cached.Image; return; }
        using var request=CancellationTokenSource.CreateLinkedTokenSource(session.Token);
        pendingArt=request;
        try
        {
            using var response=await http.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,request.Token);
            response.EnsureSuccessStatusCode();
            await response.Content.LoadIntoBufferAsync(5_000_000,request.Token);
            using var stream=await response.Content.ReadAsStreamAsync(request.Token);
            if (request.IsCancellationRequested || pendingArt!=request) return;
            var bitmap=new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption=BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth=180;
            bitmap.StreamSource=stream;
            bitmap.EndInit();
            bitmap.Freeze();
            if (recentArt.Count==4) recentArt.Dequeue();
            recentArt.Enqueue((url,bitmap));
            Art.Source=bitmap;
        }
        catch (Exception) { if (pendingArt==request && artUrl==url) artUrl=null; }
        finally { if (pendingArt==request) pendingArt=null; }
    }

    void Advance()
    {
        if (Pending(Seek)) return;
        updating=true;
        Seek.Value=(state?.Progress ?? 0)+(state?.Playing==true ? position.ElapsedMilliseconds : 0);
        Elapsed.Text=Song.Clock((int)Seek.Value);
        updating=false;
    }

    async Task Act(Func<SpotifyApi,Task> action,bool transfer=false,bool? expectPlaying=null,string? songId=null)
    {
        var current=api;
        if (current==null || !soloist.Running) return;
        var ct=session.Token;
        var version=++revision;
        if (transfer) pendingPlayback=null;
        if (expectPlaying is bool intent)
            pendingPlayback=new(intent,songId,Environment.TickCount64,state?.Device.Id);
        pendingCommands++;
        message="";
        bool entered=false,failed=false;
        try
        {
            await commands.WaitAsync(ct);
            entered=true;
            if (api!=current || !soloist.Running) return;
            await action(current);
        }
        catch (Exception ex)
        {
            failed=true;
            if (current==api) message=Explain(ex);
        }
        finally
        {
            if (entered) commands.Release();
            pendingCommands--;
        }
        if (current!=api || version!=revision) return;
        if (failed)
        {
            pendingPlayback=null;
            if (state!=confirmedState || songId!=null) Apply(confirmedState);
        }
        else if (expectPlaying is bool expected)
            pendingPlayback=new(expected,songId,Environment.TickCount64,state?.Device.Id);
        Status();
        if (transfer && !failed) return;
        // Accept the next click immediately. Only the final action in a burst needs a state read.
        if (!failed) await Task.Delay(expectPlaying!=null ? 80 : 180);
        if (current==api && version==revision) await Sync(requested:true);
    }

    string PairHint => $"Soloist 尚未配對。請在電腦版 Spotify 的裝置清單選一次「{settings.Device}」。";

    async Task<string> Destination(SpotifyApi current)
    {
        if (state?.Device is { } d)
        {
            if (d.Restricted) throw new UserError("目前的裝置無法控制，請先選擇播放裝置。");
            return d.Id;
        }
        return await current.LocalForSong(()=>ActivateLocal(current));
    }

    async Task<string> ActivateLocal(SpotifyApi current)
    {
        var ct=session.Token;
        var login=await soloist.Activate(settings.Device,ct);
        if (login is Soloist.LoginState.NeedsPairing or Soloist.LoginState.Unknown)
        {
            // Restoring a saved session can lag behind the first local connection.
            await Task.Delay(350,ct);
            login=await soloist.Activate(settings.Device,ct);
            if (login==Soloist.LoginState.NeedsPairing) throw new UserError(PairHint);
        }
        for(int i=0;i<5;i++)
        {
            if (i>0) await Task.Delay(i*220,ct);
            if (await current.ResolveLocal() is { } id) return id;
        }
        throw new UserError(login==Soloist.LoginState.Unknown
            ? "無法確認本機 Soloist 狀態。請到「帳號與播放設定」儲存並重啟播放器。"
            : "Soloist 已登入，但 Spotify 找不到本機播放器。請確認使用同一帳號後再試。");
    }

    void ChooseSong(object sender,MouseButtonEventArgs e)
    {
        if (mini) return; // The compact list plays on the first click.
        if (e.OriginalSource is DependencyObject origin && ItemsControl.ContainerFromElement(Songs,origin) is ListBoxItem row
            && row.DataContext is Song s && e.ChangedButton==MouseButton.Left) StartSong(s);
    }
    void SongKey(object sender,KeyEventArgs e)
    {
        if (e.Key==Key.Enter && ((ListBox)sender).SelectedItem is Song song) { e.Handled=true; StartSong(song); }
    }
    void PlayList(object sender,RoutedEventArgs e)
    {
        if (Songs.Items.OfType<Song>().FirstOrDefault(s=>s.Playable) is Song first) StartSong(first);
    }
    internal void PreviewSong(Song song,Device? device)
    {
        if (device!=null)
        {
            Apply(new(device,song,true,0,state?.Shuffle??false,state?.Repeat??"off",
                state?.Playing==true ? state.Disallows : default),preview:true);
            return;
        }
        // The very first device lookup can be slower than fetching the album art.
        TrackName.Text=(song.Explicit ? "🅴  " : "")+song.Name;
        Singer.Text=song.Artist;
        if (artUrl!=song.Image) _=LoadArt(song.Image);
    }
    async void StartSong(Song song)
    {
        if (!ControlPane.IsEnabled || Library.SelectedItem is not Playlist p) return;
        if (!song.Playable) { message="此項目是本機檔案、非歌曲或暫時無法播放。"; Status(); return; }
        if (Songs.ItemsSource is not IEnumerable<Song> items) return;
        if (tiny) CloseMiniPanel();
        PreviewSong(song,state?.Device);
        await Act(async a=>{
            if (pendingPlayback?.SongId!=song.Id) return;
            var id=await Destination(a);
            if (a!=api || pendingPlayback?.SongId!=song.Id) return;
            if (state==null && a.PreviewDevice(id) is { } d) PreviewSong(song,d);
            await a.Play(id,p,song.Index,items);
        },expectPlaying:true,songId:song.Id);
    }
    bool startingPlayback;
    async Task StartOrResume(SpotifyApi current)
    {
        var ct=session.Token;
        var request=revision;
        var selected=Library.SelectedItem as Playlist;
        message="正在確認播放狀態…";
        Status();
        try
        {
            await current.Resume(()=>ActivateLocal(current),()=>soloist.InspectPlayback(settings.Device,ct),async ()=>{
                await initialLists.WaitAsync(TimeSpan.FromSeconds(10),ct);
                await songLoad.WaitAsync(TimeSpan.FromSeconds(10),ct);
                if (api!=current || request!=revision || Library.SelectedItem is not Playlist list ||
                    (selected!=null && selected.Id!=list.Id) || Songs.ItemsSource is not List<Song> rows)
                    throw new UserError("請先選擇已載入的歌單。");
                return new(list,rows);
            },()=>LocalToggle(true,ct));
        }
        catch (TimeoutException) { throw new UserError("歌單仍在載入，請稍後再試。"); }
        finally { if (api==current && message=="正在確認播放狀態…") message=""; }
    }
    async Task<bool> LocalToggle(bool play,CancellationToken ct) =>
        await soloist.TryTransport(play ? "play" : "pause",ct) || await soloist.TogglePlayback(settings.Device,play,ct);

    async void Command(object sender,RoutedEventArgs e)
    {
        if (api==null || !soloist.Running || !ControlPane.IsEnabled) return;
        var current=state;
        if (sender==Play && current?.Song==null && current?.Playing!=true)
        {
            if (startingPlayback) return;
            startingPlayback=true;
            try { await Act(StartOrResume,expectPlaying:true); }
            finally { startingPlayback=false; }
            return;
        }
        if (current==null) return;
        string id=current.Device.Id;
        int at=(int)Math.Min(current.Song?.Duration ?? int.MaxValue,current.Progress+(current.Playing ? position.ElapsedMilliseconds : 0));
        if (sender==Play)
        {
            Apply(current with { Playing=!current.Playing,Progress=at,Disallows=default },preview:true);
            await Act(async a=>{
                if (current.Device.MatchesLocal(settings.Device) &&
                    await LocalToggle(!current.Playing,session.Token)) return;
                if (current.Playing) await a.Control(id,"pause"); else await a.Play(id);
            },expectPlaying:!current.Playing,songId:current.Song?.Id);
        }
        else if (sender==ModeButton && current.NextMode() is { } next)
        {
            Apply(next with {Progress=at},preview:true);
            await Act(a=>a.SetMode(current,next));
        }
        else if (sender==Next || sender==Previous)
        {
            pendingPlayback=null;
            await Act(async a=>{
                if (current.Device.MatchesLocal(settings.Device) &&
                    await soloist.TryTransport(sender==Next ? "skip_next" : "skip_prev",session.Token)) return;
                await a.Control(id,sender==Next ? "next" : "previous");
            });
        }
    }
    // Debounce track clicks and keyboard input, defer a thumb drag until the mouse is released.
    readonly Dictionary<Slider,DispatcherTimer> edits=[];
    bool Pending(Slider slider) => edits.ContainsKey(slider) || slider.IsMouseCaptureWithin;
    void CancelEdit(Slider slider)
    {
        if (edits.Remove(slider,out var timer)) timer.Stop();
    }
    void StopSliders()
    {
        foreach(var timer in edits.Values) timer.Stop();
        edits.Clear();
    }
    async Task SendLocalVolume(SpotifyApi current)
    {
        if (pendingLocalVolume is not int level || !LocalVolume || !soloist.Running) return;
        var applied=await soloist.SetVolume(settings.Device,level,session.Token);
        if (current!=api || pendingLocalVolume!=level || !LocalVolume) return;
        if (!applied && state?.Device is {Restricted:false,SupportsVolume:true} d)
        {
            await current.SetVolume(d.Id,level);
            applied=true;
        }
        if (applied && current==api && pendingLocalVolume==level && LocalVolume)
        {
            pendingLocalVolume=null;
            if (state!=null) state=state with {Device=state.Device with {Volume=level}};
        }
    }

    void SliderChange(object sender,RoutedPropertyChangedEventArgs<double> e)
    {
        if (updating || sender is not Slider slider || !slider.IsEnabled) return;
        bool local=slider==Volume && LocalVolume;
        if (local)
        {
            settings.Volume=(int)Math.Round(e.NewValue);
            if (settings.Volume>0) settings.LastAudibleVolume=settings.Volume;
            if (api!=null) pendingLocalVolume=settings.Volume;
        }
        if (slider==Seek) Elapsed.Text=Song.Clock((int)e.NewValue);
        else ShowVolume();
        if (api==null) return;
        CancelEdit(slider);
        var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(90) };
        var id=state?.Device.Id;
        edits[slider]=timer;
        timer.Tick+=async (_,_)=>{
            if (slider.IsMouseCaptureWithin || acting) return;
            timer.Stop();
            int number=(int)Math.Round(e.NewValue);
            if (local && LocalVolume && api is { } current)
            {
                try { await SendLocalVolume(current); }
                catch (Exception ex) { if (current==api) { message=Explain(ex); Status(); } }
            }
            else if (!local && id!=null && state?.Device.Id==id)
            {
                if (slider==Seek) await Act(a=>a.Control(id,"seek","position_ms="+Math.Min(number,(int)Seek.Maximum-1)));
                else await Act(a=>a.SetVolume(id,number));
            }
            if (edits.GetValueOrDefault(slider)==timer) edits.Remove(slider);
            if (state!=null) { Advance(); if (slider==Volume && !Pending(Volume)) RefreshVolume(); }
        };
        timer.Start();
    }
}

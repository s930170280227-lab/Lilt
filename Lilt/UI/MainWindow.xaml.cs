using Microsoft.Win32;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Lilt;

public partial class MainWindow : Window
{
    readonly LocalStore store;
    readonly Settings settings;
    readonly Soloist soloist;
    readonly HttpClient http;
    readonly DispatcherTimer poll = new() { Interval=TimeSpan.FromSeconds(5) };
    readonly DispatcherTimer clock = new() { Interval=TimeSpan.FromMilliseconds(500) };
    CancellationTokenSource session = new(), selection = new();
    SpotifyApi? api;
    bool busy, closed, loading, cancelRequested;
    string engineError = "", syncError = "", message = "";

    internal MainWindow(LocalStore local,HttpMessageHandler? handler=null)
    {
        http=new(handler ?? new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false }) { Timeout=TimeSpan.FromSeconds(18) };
        store = local;
        settings = store.Load();
        soloist = new(store);
        installer = new(store);
        InitializeComponent();
        InitializeMini();
        Automatic.IsChecked=settings.AutoUpdate;
        InitializeAppearance();
        UpdateSortLabels();
        Turntable.Content = Application.LoadComponent(new Uri("/Lilt;component/UI/Deck.xaml",UriKind.Relative));
        Width = Math.Clamp(settings.Width,MinWidth,Math.Max(MinWidth,SystemParameters.WorkArea.Width));
        Height = Math.Clamp(settings.Height,MinHeight,Math.Max(MinHeight,SystemParameters.WorkArea.Height));
        if (settings.Maximized) WindowState=WindowState.Maximized;
        soloist.Stopped += error => { engineError = error; poll.Stop(); Apply(null); SetupStatus.Text=error; };
        soloist.Changed+=LocalChanged;
        poll.Tick += async (_,_) => await Sync();
        clock.Tick += (_,_) => Advance();
        StartList.IsEnabled=PlaylistLink.IsEnabled=false;
        PrepareSetup();
        Loaded+=PrepareResume;
        ContentRendered+=FirstLaunch;
        maintenance.Tick+=async (_,_)=>{
            if (settings.AutoUpdate && !busy && soloist.Running && soloist.Expires<=DateTime.Now.AddDays(14))
                await CheckBuild();
        };
    }
    bool HasGrant => !string.IsNullOrWhiteSpace(settings.ClientId) && store.Read(settings.ClientId)!=null;

    void WindowChanged(object? sender,EventArgs e)
    {
        CloseSideSettings();
        CloseMiniPanel();
        bool full = WindowState == WindowState.Maximized;
        CanvasRoot.Margin = new Thickness(full ? 7 : 0);
        TitleTint.Margin=full ? default : new Thickness(8,6,8,0);
        TitleContents.Margin=new Thickness(23,full ? 0 : 6,12,0);
        Player.Margin=full ? new Thickness(0,10,0,0) : new Thickness(8,10,8,8);
        TitleTint.CornerRadius=full ? default : new CornerRadius(8);
        LibraryTint.CornerRadius=full ? new CornerRadius(0,8,8,0) : new CornerRadius(8);
        SongPane.CornerRadius=full ? new CornerRadius(8,0,0,8) : new CornerRadius(8);
        ControlPane.CornerRadius=full ? new CornerRadius(8,8,0,0) : new CornerRadius(8);
        UpdateSilhouette();
        MaxIcon.Data=Geometry.Parse(full ? "M1,4 H9 V12 H1 Z M4,3 V1 H12 V9 H10" : "M1,1 H12 V12 H1 Z");
        if (WindowState==WindowState.Minimized) clock.Stop();
        else if (api!=null) clock.Start();
    }
    void Minimize(object sender,RoutedEventArgs e) => WindowState=WindowState.Minimized;
    void Maximize(object sender,RoutedEventArgs e) => WindowState=WindowState==WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void Exit(object sender,RoutedEventArgs e) => Close();
    void ClosingWindow(object? sender,CancelEventArgs e)
    {
        closed=true;
        FinishColorEdit();
        SideSettings.IsOpen=false;
        CloseMiniPanel();
        maintenance.Stop();
        download?.Cancel();
        EndSession();
        http.Dispose();
        var bounds=mini ? normalBounds : RestoreBounds;
        if (bounds.Width > 0 && bounds.Height > 0)
        {
            settings.Width=bounds.Width;
            settings.Height=bounds.Height;
            settings.Maximized=mini ? normalMaximized : WindowState==WindowState.Maximized;
        }
        try { store.Save(settings); }
        catch (Exception) { MessageBox.Show("無法儲存視窗設定。","Lilt"); }
    }
    void EndSession()
    {
        pendingPlayback=null;
        recentArt.Clear();
        session.Cancel();
        selection.Cancel();
        clock.Stop();
        poll.Stop();
        StopSliders();
        pendingLocalVolume=null;
        revision++;
        if (Devices.ContextMenu is { } menu) menu.IsOpen=false;
        if (MiniDevices.ContextMenu is { } miniMenu) miniMenu.IsOpen=false;
        remoteVolume.Clear();
        soloist.Dispose();
        api=null;
        Library.ItemsSource=null;
        originalLists=[];
        originalSongs=[];
        Songs.ItemsSource=null;
        Account.Text=ListName.Text=Count.Text="";
        PlaylistLink.Tag=null;
        Apply(null);
        engineError=syncError=message="";
    }

    static string Explain(Exception error) => error switch
    {
        UserError => error.Message,
        OperationCanceledException => "連線或授權逾時，請重試。",
        HttpRequestException => "無法連線至 Spotify，請確認網路。",
        UnauthorizedAccessException => "無法存取檔案，請確認資料夾權限。",
        IOException => "無法讀寫檔案，請檢查路徑及檔案權限。",
        Win32Exception => "無法開啟程式，請確認瀏覽器或 Soloist 的安裝。",
        _ => "暫時無法完成操作，請重試或重新授權。"
    };
    internal void PrepareSetup()
    {
        Connecting.Visibility=Visibility.Collapsed;
        if (mini) SetMini(false);
        MiniSwitch.Visibility=Visibility.Collapsed;
        bool grant = HasGrant, saved = Directory.Exists(store.EngineData);
        Setup.Visibility=Visibility.Visible;
        Player.Visibility=AccountBar.Visibility=Visibility.Collapsed;
        Client.Text=settings.ClientId;
        ShowBuild();
        KeyInput.Clear();
        PairName.Text=settings.Device;
        KeyLabel.Text="Soloist API Key" + (saved ? "（留空沿用）" : "");
        Back.Visibility=api!=null || openedFromPlayer ? Visibility.Visible : Visibility.Collapsed;
        Logout.Visibility=grant || saved ? Visibility.Visible : Visibility.Collapsed;
        Reauth.Visibility=grant ? Visibility.Visible : Visibility.Collapsed;
        SetupTitle.Text=grant ? "連線設定" : "連結 Spotify";
        Connect.Content=grant ? "儲存並重啟播放器" : "登入 Spotify";
        SetupStatus.Text=engineError;
        Fade(Setup);
    }
    internal void ShowPlayer()
    {
        Connecting.Visibility=Visibility.Collapsed;
        Player.Visibility=AccountBar.Visibility=MiniSwitch.Visibility=Visibility.Visible;
        Setup.Visibility=Visibility.Collapsed;
        RestoreView();
        openedFromPlayer=false;
        KeyInput.Clear();
        Fade(Player);
    }
    static void Fade(UIElement element)
    {
        if (SystemParameters.ClientAreaAnimation)
            element.BeginAnimation(OpacityProperty,new DoubleAnimation(.65,1,TimeSpan.FromMilliseconds(150)));
    }
    bool openedFromPlayer;
    void ShowSettings(object sender,RoutedEventArgs e)
    {
        HideAppearance();
        openedFromPlayer=true;
        PrepareSetup();
        Back.Focus();
    }
    void GoBack(object sender,RoutedEventArgs e)
    {
        Client.Text=settings.ClientId;
        KeyInput.Clear();
        ShowPlayer();
    }
    void CopyRedirect(object sender,RoutedEventArgs e)
    {
        try { Clipboard.SetText(OAuth.Redirect); SetupStatus.Text="已複製 Redirect URI"; }
        catch (COMException) { SetupStatus.Text="剪貼簿忙碌，請稍後再試。"; }
    }
    void Browse(object sender,RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title="選取官方 Spotify Soloist", Filter="Spotify Soloist|soloist.exe", CheckFileExists=true };
        if (dialog.ShowDialog(this)==true)
        {
            settings.EnginePath=dialog.FileName;
            settings.LastCheck=default;
            available=null;
            updateNote="";
            Retry.Visibility=Visibility.Collapsed;
            ShowBuild();
        }
    }
    void OpenLink(object sender,RoutedEventArgs e)
    {
        if (sender is not Button { Tag:string target } || !Uri.TryCreate(target,UriKind.Absolute,out var u) ||
            u.Scheme!="https" || u.Host is not ("developer.spotify.com" or "open.spotify.com")) return;
        try { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute=true }); }
        catch (Win32Exception) { MessageBox.Show(this,"無法開啟瀏覽器。","Lilt"); }
    }
    void Privacy(object sender,RoutedEventArgs e) => MessageBox.Show(this,
        "Lilt 僅供個人非商業使用，並非 Spotify 官方產品。\n\nLilt 向 Spotify 取得帳號、歌單、已按讚歌曲、播放狀態及可用裝置，透過 Spotify Connect 切換和控制播放。自動更新直接連至 Spotify 官方下載站，不傳送金鑰或帳號憑證。沒有第三方分析或遙測。\n\n更新憑證由 Windows DPAPI 加密。Soloist 自行保存金鑰與配對資料。中斷連結會刪除本機授權、配對及快取。亦可至 spotify.com/account/apps 撤銷授權。","隱私與授權");

    async void SignIn(object sender,RoutedEventArgs e)
    {
        if (busy) { cancelRequested=true; session.Cancel(); return; }
        await Start(sender==Reauth,false);
    }
    async Task Start(bool force,bool automatic)
    {
        if (busy) return;
        busy=true;
        cancelRequested=false;
        Setup.IsEnabled=false;
        try
        {
            string id=Client.Text.Trim(), key=KeyInput.Password.Trim();
            if (id.Length==0 || id.Any(char.IsWhiteSpace)) throw new UserError("請貼上開發者後台的 Client ID，請勿使用 Client Secret。");
            if (!Directory.Exists(store.EngineData) && key=="") throw new UserError("請貼上個人 Soloist API Key。");
            if (Client.Text.Trim()!=settings.ClientId && HasGrant) throw new UserError("更換 Client ID 前請先中斷連結。");
            KeyInput.Clear();
            openedFromPlayer=false;
            EndSession();
            Back.Visibility=Visibility.Collapsed;
            session=new();
            var ct=session.Token;
            settings.ClientId=id;
            SetupStatus.Text="正在驗證及啟動 Soloist…";
            await soloist.Start(settings,key,ct);
            installer.RetireOld(settings.EnginePath);
            if (available?.Version==soloist.Version) updateNote="";
            key="";
            store.Save(settings);
            var auth=new OAuth(http,store,id);
            if (!HasGrant || force)
            {
                if (Connecting.IsVisible) PrepareSetup();
                SetupStatus.Text="請在瀏覽器完成 Spotify 授權，並回到這個視窗。";
                Connect.Content="取消授權";
                Client.IsEnabled=Automatic.IsEnabled=Retry.IsEnabled=KeyInput.IsEnabled=BrowseFile.IsEnabled=Logout.IsEnabled=Reauth.IsEnabled=false;
                Setup.IsEnabled=true;
                try { await auth.Login(ct); }
                finally
                {
                    Setup.IsEnabled=false;
                    Client.IsEnabled=Automatic.IsEnabled=Retry.IsEnabled=KeyInput.IsEnabled=BrowseFile.IsEnabled=Logout.IsEnabled=Reauth.IsEnabled=true;
                    Connect.Content="登入 Spotify";
                }
            }
            SetupStatus.Text="正在讀取帳號…";
            var next=new SpotifyApi(http,auth,ct,settings.Device);
            var profile=await next.Profile();
            ct.ThrowIfCancellationRequested();
            api=next;
            owner=profile.Id;
            Account.Text=profile.Name;
            ShowPlayer();
            Apply(null);
            _=next.WarmDevices();
            _=soloist.Listen(settings.Device,ct);
            clock.Start();
            poll.Start();
            initialLists=LoadLists();
            await Task.WhenAll(initialLists, Sync());
        }
        catch (Exception ex) when (!closed)
        {
            soloist.Dispose();
            PrepareSetup();
            SetupStatus.Text=cancelRequested ? "已取消授權。" : Explain(ex);
            if (automatic && ex is UserError) Reauth.Visibility=Visibility.Visible;
        }
        catch (Exception) when (closed) { }
        finally { Setup.IsEnabled=true; busy=false; }
    }
    void Disconnect(object sender,RoutedEventArgs e)
    {
        if (MessageBox.Show(this,"要刪除此播放器的本機授權、Soloist 金鑰、配對及快取嗎？","中斷連結",MessageBoxButton.OKCancel)!=MessageBoxResult.OK) return;
        try
        {
            openedFromPlayer=false;
            EndSession();
            store.Disconnect();
            settings.ClientId="";
            settings.Volume=settings.LastAudibleVolume=40;
            store.Save(settings);
            PrepareSetup();
            SetupStatus.Text="已中斷連結。可在 Spotify 帳號的應用程式管理頁面撤銷授權。";
        }
        catch (Exception ex) { SetupStatus.Text=Explain(ex); }
    }

    string owner="";
    async void Refresh(object sender,RoutedEventArgs e) => await LoadLists();
    async Task LoadLists(string? preferred=null)
    {
        if (api==null || loading) return;
        var current=api;
        loading=true;
        message="";
        var id=preferred ?? (Library.SelectedItem as Playlist)?.Id;
        try
        {
            var list=await current.Playlists(owner);
            if (current!=api) return;
            originalLists=list;
            ShowLibrary(id);
            Status();
        }
        catch (Exception ex)
        {
            if (api==current)
            {
                message=Explain(ex)+"　按左側重新整理。";
                Status();
                Empty.Text="";
            }
        }
        finally { loading=false; }
    }
    Task initialLists=Task.CompletedTask,songLoad=Task.CompletedTask;
    void SelectList(object sender,SelectionChangedEventArgs e)
    {
        if (sortingLibrary) return;
        songLoad=ReadSelection();
    }
    async Task ReadSelection()
    {
        selection.Cancel();
        originalSongs=[];
        GrantLibrary.Visibility=Visibility.Collapsed;
        StartList.IsEnabled=PlaylistLink.IsEnabled=false;
        Songs.ItemsSource=null;
        Empty.Visibility=Visibility.Visible;
        Count.Text="";
        if (Library.SelectedItem is not Playlist p || api==null) return;
        ListName.Text=p.Name;
        PlaylistLink.Tag=p.Link;
        PlaylistLink.IsEnabled=true;
        Empty.Text="正在讀取歌曲…";
        selection=new();
        var ct=selection.Token;
        try
        {
            var songs=await api.Songs(p,ct);
            if (!ct.IsCancellationRequested) Display(songs);
        }
        catch (LibraryAccessRequired)
        {
            if (ct.IsCancellationRequested) return;
            Empty.Text="讀取已按讚的歌曲需要音樂庫權限。";
            GrantLibrary.Visibility=Visibility.Visible;
        }
        catch (Exception ex) { if (!ct.IsCancellationRequested) Empty.Text=Explain(ex); }
    }
    async void GrantLikedAccess(object sender,RoutedEventArgs e)
    {
        if (busy) return;
        var current=api;
        if (current==null) return;
        GrantLibrary.IsEnabled=false;
        var ct=session.Token;
        try
        {
            Empty.Text="請在瀏覽器完成 Spotify 授權。";
            var auth=new OAuth(http,store,settings.ClientId);
            await auth.Login(ct);
            var next=new SpotifyApi(http,auth,ct,settings.Device);
            var profile=await next.Profile();
            if (current!=api || ct.IsCancellationRequested) return;
            if (profile.Id!=owner)
            {
                EndSession();
                PrepareSetup();
                SetupStatus.Text="登入帳號已變更。請確認 Soloist 與 Spotify 使用同一帳號後再連線。";
                return;
            }
            api=next;
            await LoadLists(Playlist.Liked().Id);
        }
        catch (Exception) when (ct.IsCancellationRequested) { }
        catch (Exception ex) { if (GrantLibrary.Visibility==Visibility.Visible) Empty.Text=Explain(ex); }
        finally { GrantLibrary.IsEnabled=true; }
    }
    internal void Display(List<Song> songs)
    {
        originalSongs=songs;
        ShowSortedSongs();
        Count.Text=$"{songs.Count:N0} 首　·　{songs.Sum(x=>(long)x.Duration)/60000:N0} 分鐘";
        Empty.Text=songs.Count==0 ? (Library.SelectedItem is Playlist {IsLiked:true} ? "還沒有已按讚的歌曲。" : "這個歌單還沒有歌曲。") : "";
        Empty.Visibility=songs.Count==0 ? Visibility.Visible : Visibility.Collapsed;
        StartList.IsEnabled=songs.Any(s=>s.Playable);
        Fade(Songs);
    }
    void Status()
    {
        string update=updateNote!="" ? updateNote : soloist.Expires<DateTime.Now.AddDays(10) ?
            (settings.AutoUpdate ? "Soloist 即將到期，等待官方新版。" : "Soloist 即將到期，請至設定更新。") : "";
        Notice.Text=new[]{engineError,message,syncError,update}.FirstOrDefault(x=>x.Length>0) ?? "";
        UpdateNotice();
    }
}

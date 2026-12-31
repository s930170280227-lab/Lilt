using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Lilt;

public partial class MainWindow
{
    bool mini, tiny, normalMaximized;
    Rect normalBounds;
    DataTemplate normalSong = null!;

    void InitializeMini()
    {
        normalSong=Songs.ItemTemplate;
        LocationChanged+=(_,_)=>CloseFloatingPanels();
        SizeChanged+=(_,_)=>CloseFloatingPanels();
        CanvasRoot.PreviewMouseDown+=(_,e)=>{
            if (TinyPopup.IsOpen && e.OriginalSource is Visual target && CanvasRoot.IsAncestorOf(target) &&
                !MiniLibrary.IsMouseOver && !MiniVolume.IsMouseOver)
                CloseMiniPanel();
        };
        Deactivated+=(_,_)=>{
            if (!choosingColor) CloseSideSettings();
            CloseMiniPanel();
        };
        ControlPane.PreviewMouseDown+=(_,e)=>{
            if (MiniOverlay.IsVisible && !MiniLibrary.IsMouseOver && !MiniVolume.IsMouseOver) CloseMiniPanel();
        };
    }

    void CloseFloatingPanels()
    {
        CloseSideSettings();
        if (TinyPopup.IsOpen) CloseMiniPanel();
    }

    void ToggleMini(object sender,RoutedEventArgs e) =>
        SelectView(tiny ? PlayerView.Full : mini ? PlayerView.Tiny : PlayerView.Mini);

    // Only a user choice changes the preference. Setup temporarily needs the full layout.
    void SelectView(PlayerView view)
    {
        settings.LastView=view;
        RestoreView();
        try { store.Save(settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // ClosingWindow will retry the normal settings save.
            message="無法儲存視窗模式，關閉時會再試一次。";
            Status();
        }
    }

    void RestoreView() => SetMini(settings.LastView!=PlayerView.Full,settings.LastView==PlayerView.Tiny);

    void ChooseView(object sender,MouseButtonEventArgs e)
    {
        e.Handled=true;
        ShowViews();
    }

    void ViewShortcut(object sender,KeyEventArgs e)
    {
        if (e.Key!=Key.Apps && !(e.Key==Key.F10 && Keyboard.Modifiers==ModifierKeys.Shift)) return;
        e.Handled=true;
        ShowViews();
    }

    void ShowViews()
    {
        CloseMiniPanel();
        if (AppearanceOpen) HideAppearance();
        var menu=CreateMenu(MiniSwitch,158,System.Windows.Controls.Primitives.PlacementMode.Bottom);
        void Add(string title,PlayerView view)
        {
            var item=new MenuItem { Header=title,Style=(Style)FindResource("SortOption"),
                IsChecked=settings.LastView==view };
            item.Click+=(_,_)=>SelectView(view);
            menu.Items.Add(item);
        }
        Add("一般模式",PlayerView.Full);
        Add("迷你模式",PlayerView.Mini);
        Add("超迷你模式",PlayerView.Tiny);
        menu.IsOpen=true;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PixelRect { public int Left,Top,Right,Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    struct MonitorInfo { public int Size; public PixelRect Bounds,Work; public uint Flags; }

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr hwnd,out PixelRect rect);
    [DllImport("user32.dll")]
    static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint flags);
    [DllImport("user32.dll")]
    static extern bool GetMonitorInfoW(IntPtr monitor,ref MonitorInfo info);
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);

    // Measure both frames in screen pixels so fractional DPI cannot drift across toggles.
    static void AnchorBottomRight(IntPtr hwnd,PixelRect before,IntPtr monitor)
    {
        if (!GetWindowRect(hwnd,out var after)) return;
        int width=after.Right-after.Left, height=after.Bottom-after.Top;
        int x=before.Right-width, y=before.Bottom-height;
        var info=new MonitorInfo { Size=Marshal.SizeOf<MonitorInfo>() };
        if (GetMonitorInfoW(monitor,ref info))
        {
            var work=info.Work;
            x=Math.Clamp(x,work.Left,Math.Max(work.Left,work.Right-width));
            y=Math.Clamp(y,work.Top,Math.Max(work.Top,work.Bottom-height));
        }
        const uint noSize=1, noZOrder=4, noActivate=16;
        SetWindowPos(hwnd,IntPtr.Zero,x,y,0,0,noSize|noZOrder|noActivate);
    }

    void SetMini(bool enabled,bool strip=false)
    {
        if (mini==enabled && tiny==strip) return;
        if (AppearanceOpen) HideAppearance();
        CloseMiniPanel();
        if (Devices.ContextMenu!=null) Devices.ContextMenu.IsOpen=false;
        if (MiniDevices.ContextMenu!=null) MiniDevices.ContextMenu.IsOpen=false;
        var hwnd=new WindowInteropHelper(this).Handle;
        bool anchor=GetWindowRect(hwnd,out var before);
        const uint nearestMonitor=2;
        var monitor=MonitorFromWindow(hwnd,nearestMonitor);
        if (enabled && !mini)
        {
            normalMaximized=WindowState==WindowState.Maximized;
            normalBounds=RestoreBounds;
            if (normalBounds.IsEmpty) normalBounds=new Rect(Left,Top,Width,Height);
        }
        WindowState=WindowState.Normal;
        if (mini!=enabled)
        {
            if (enabled)
            {
                AudioPanel.Children.Remove(VolumeRow);
                VolumeFlyout.Child=VolumeRow;
            }
            else
            {
                VolumeFlyout.Child=null;
                AudioPanel.Children.Add(VolumeRow);
            }
        }
        mini=enabled;
        tiny=strip;
        MinWidth=tiny ? 488 : mini ? 430 : 910;
        MinHeight=tiny ? 138 : mini ? 367 : 620;
        Width=mini ? MinWidth : normalBounds.Width;
        Height=mini ? MinHeight : normalBounds.Height;
        if (!mini && normalMaximized)
        {
            Left=normalBounds.Left;
            Top=normalBounds.Top;
            WindowState=WindowState.Maximized;
        }
        else if (anchor) AnchorBottomRight(hwnd,before,monitor);

        var compact=mini ? Visibility.Visible : Visibility.Collapsed;
        var full=mini ? Visibility.Collapsed : Visibility.Visible;
        Account.MaxWidth=mini ? 45 : 180;
        var next=tiny ? "返回一般模式" : mini ? "切換到超迷你模式" : "切換到迷你模式";
        MiniSwitch.ToolTip=next+" · 右鍵選擇模式";
        AutomationProperties.SetName(MiniSwitch,next);
        ModeIndicator.Width=tiny ? 12 : 8.5;
        ModeIndicator.Height=tiny ? 3 : 6;
        if (mini) MiniSwitch.SetResourceReference(BackgroundProperty,"Mint");
        else MiniSwitch.ClearValue(BackgroundProperty);
        ConfigureStrip();

        LibraryWidth.Width=new GridLength(mini ? 0 : 236);
        LibraryGap.Width=new GridLength(mini ? 0 : 10);
        LibraryPanel.Visibility=LibraryTint.Visibility=SongHeader.Visibility=ColumnHeader.Visibility=full;
        SongPane.Padding=mini ? new Thickness(9,7,5,7) : new Thickness(16,6,14,6);
        Songs.ItemTemplate=mini ? (DataTemplate)FindResource("MiniSong") : normalSong;
        Songs.ItemContainerStyle=mini ? (Style)FindResource("MiniSongItem") : null;
        AutomationProperties.SetName(Songs,mini ? "歌曲，按一下或按 Enter 播放" : "歌曲，按兩下或按 Enter 播放");

        Now.Visibility=SeekRow.Visibility=AudioPanel.Visibility=full;
        MiniBrowse.Visibility=MiniAudio.Visibility=compact;
        TransportHeight.Height=new GridLength(mini ? 54 : 49);
        NowWidth.Width=tiny ? new GridLength(154) : new GridLength(1,GridUnitType.Star);
        TransportWidth.Width=mini ? new GridLength(tiny ? 178 : 174) : new GridLength(1.5,GridUnitType.Star);
        foreach (var b in new[]{ModeButton,Previous,Next}) b.Tag=mini ? "Mini" : null;
        Previous.Margin=mini ? new Thickness(0,0,7,0) : new Thickness(9,0,9,0);
        Next.Margin=new Thickness(mini ? 7 : 9,0,0,0);
        // Keep Play centered. Each 22 DIP secondary key retains a 36 DIP click target.
        TransportBar.RenderTransform=mini && !tiny ? new TranslateTransform(-18,0) : Transform.Identity;
        if (!tiny && Songs.ItemsSource is List<Song> songs && state?.Song is { } current &&
            songs.Find(s=>s.Id==current.Id) is { } playing) Songs.ScrollIntoView(playing);
    }

    // A popup lets the strip stay anchored while WPF flips the sheet above it near a screen edge.
    void ConfigureStrip()
    {
        TinyNow.Visibility=TinyBrowser.Visibility=tiny ? Visibility.Visible : Visibility.Collapsed;
        MiniSortTracks.Visibility=SongPane.Visibility=tiny ? Visibility.Collapsed : Visibility.Visible;
        ControlPane.Margin=new Thickness(0,tiny ? 0 : 10,0,0);
        MiniLists.Tag=tiny ? "Strip" : null;
        ListFlyout.Width=tiny ? 472 : 228;
        ListFlyout.Height=tiny ? 250 : 225;
        ListFlyout.Margin=VolumeFlyout.Margin=tiny ? default : new Thickness(6,0,6,0);
        MiniOverlay.Margin=tiny ? default : new Thickness(0,-6,0,-6);
        if (tiny)
        {
            Player.Children.Remove(MiniOverlay);
            TinyHost.Child=MiniOverlay;
        }
        else if (TinyHost.Child!=null)
        {
            TinyHost.Child=null;
            Player.Children.Add(MiniOverlay);
        }
        UpdateNotice();
    }

    internal void UpdateNotice()
    {
        bool show=Notice.Text.Length!=0;
        // Status changes must never resize the strip or move its transport controls.
        Notice.Visibility=show && !tiny ? Visibility.Visible : Visibility.Collapsed;
        TinyNotice.Visibility=show && tiny ? Visibility.Visible : Visibility.Collapsed;
    }

    void MiniSongClick(object sender,MouseButtonEventArgs e)
    {
        if (!mini || e.ChangedButton!=MouseButton.Left || e.ClickCount!=1 || e.OriginalSource is not DependencyObject target) return;
        if (ItemsControl.ContainerFromElement((ListBox)sender,target) is ListBoxItem { DataContext:Song song })
        {
            if (sender==TinySongs) e.Handled=true;
            StartSong(song);
        }
    }

    void ToggleMiniPanel(object sender,RoutedEventArgs e)
    {
        bool library=sender==MiniLibrary;
        bool closing=MiniOverlay.IsVisible && (library ? ListFlyout : VolumeFlyout).IsVisible;
        CloseMiniPanel();
        if (closing) return;
        MiniOverlay.Visibility=Visibility.Visible;
        ListFlyout.Visibility=library ? Visibility.Visible : Visibility.Collapsed;
        VolumeFlyout.Visibility=library ? Visibility.Collapsed : Visibility.Visible;
        if (tiny)
        {
            TinyPopup.HorizontalOffset=library ? 0 : Math.Max(0,CanvasRoot.ActualWidth-250);
            TinyPopup.IsOpen=true;
        }
        ((Button)sender).SetResourceReference(BackgroundProperty,"Mint");
        if (library)
        {
            MiniLists.SelectedItem=Library.SelectedItem;
            if (MiniLists.SelectedItem!=null) MiniLists.ScrollIntoView(MiniLists.SelectedItem);
            MiniLists.Focus();
        }
        else Volume.Focus();
    }

    void MiniListClick(object sender,MouseButtonEventArgs e)
    {
        if (e.ChangedButton==MouseButton.Left && e.OriginalSource is DependencyObject target &&
            ItemsControl.ContainerFromElement(MiniLists,target) is ListBoxItem { DataContext:Playlist list })
        {
            e.Handled=true;
            PickMiniList(list);
        }
    }

    void MiniListKey(object sender,KeyEventArgs e)
    {
        if (e.Key==Key.Enter && MiniLists.SelectedItem is Playlist list)
        {
            e.Handled=true;
            PickMiniList(list);
        }
    }

    void PickMiniList(Playlist list)
    {
        if (tiny) MiniLists.SelectedItem=list;
        else CloseMiniPanel();
        Library.SelectedItem=list;
    }

    void DismissMiniPanel(object sender,MouseButtonEventArgs e)
    {
        if (e.OriginalSource!=MiniOverlay) return;
        e.Handled=true;
        CloseMiniPanel();
    }

    void CloseMiniPanel()
    {
        if (MiniOverlay.Visibility!=Visibility.Visible) return;
        var button=ListFlyout.Visibility==Visibility.Visible ? MiniLibrary : MiniVolume;
        TinyPopup.IsOpen=false;
        MiniOverlay.Visibility=Visibility.Collapsed;
        button.ClearValue(BackgroundProperty);
        if (!closed && IsActive) button.Focus();
    }
}

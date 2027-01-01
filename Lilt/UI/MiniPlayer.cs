using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace Lilt;

public partial class MainWindow
{
    readonly PlayerViews views;
    bool mini => views.Compact;
    bool tiny => views.Tiny;
    bool micro => views.Current==PlayerView.Micro;
    bool normalMaximized;
    Rect normalBounds;
    Point? microGrab;
    bool movingMicro;
    DataTemplate normalSong = null!;

    void InitializeMini()
    {
        normalSong=Songs.ItemTemplate;
        LocationChanged+=(_,_)=>CloseFloatingPanels();
        SizeChanged+=(_,_)=>CloseFloatingPanels();
        CanvasRoot.PreviewMouseLeftButtonDown+=BeginMicroDrag;
        CanvasRoot.PreviewMouseMove+=MoveMicro;
        CanvasRoot.PreviewMouseLeftButtonUp+=(_,_)=>EndMicroDrag();
        CanvasRoot.LostMouseCapture+=(_,_)=>{
            if (!CanvasRoot.IsMouseCaptured) EndMicroDrag();
        };
        CanvasRoot.PreviewMouseDown+=(_,e)=>{
            if (TinyPopup.IsOpen && e.OriginalSource is Visual target && CanvasRoot.IsAncestorOf(target) &&
                !MiniLibrary.IsMouseOver && !MiniVolume.IsMouseOver)
                CloseMiniPanel();
        };
        Deactivated+=(_,_)=>{
            EndMicroDrag();
            // A menu or popup can temporarily take focus from its owner.
            if (!choosingColor && SideSettings.IsOpen)
                Dispatcher.InvokeAsync(()=>{
                    if (!IsActive && !choosingColor) CloseSideSettings();
                },System.Windows.Threading.DispatcherPriority.Input);
            CloseMiniPanel();
        };
        ControlPane.PreviewMouseDown+=(_,e)=>{
            if (MiniOverlay.IsVisible && !MiniLibrary.IsMouseOver && !MiniVolume.IsMouseOver) CloseMiniPanel();
        };
    }

    void BeginMicroDrag(object sender,MouseButtonEventArgs e)
    {
        if (!micro || e.Handled || !MicroBar.IsVisible) return;
        microGrab=e.GetPosition(this);
        // Buttons retain their normal click until the pointer crosses the drag threshold.
        if (!(MicroSwitch.IsMouseOver || Previous.IsMouseOver || Play.IsMouseOver || Next.IsMouseOver))
            CanvasRoot.CaptureMouse();
    }

    void MoveMicro(object sender,MouseEventArgs e)
    {
        if (microGrab is not Point grab) return;
        if (!micro || e.LeftButton!=MouseButtonState.Pressed) { EndMicroDrag(); return; }
        var point=e.GetPosition(this);
        if (!movingMicro)
        {
            if (Math.Abs(point.X-grab.X)<SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(point.Y-grab.Y)<SystemParameters.MinimumVerticalDragDistance) return;
            if (!CanvasRoot.IsMouseCaptured && !CanvasRoot.CaptureMouse()) { EndMicroDrag(); return; }
            movingMicro=true;
        }
        var screen=PointToScreen(point);
        var dpi=VisualTreeHelper.GetDpi(this);
        const uint noSize=1,noZOrder=4,noActivate=16;
        SetWindowPos(new WindowInteropHelper(this).Handle,IntPtr.Zero,
            (int)Math.Round(screen.X-grab.X*dpi.DpiScaleX),(int)Math.Round(screen.Y-grab.Y*dpi.DpiScaleY),
            0,0,noSize|noZOrder|noActivate);
        e.Handled=true;
    }

    void EndMicroDrag()
    {
        if (microGrab==null) return;
        microGrab=null;
        movingMicro=false;
        if (CanvasRoot.IsMouseCaptured) CanvasRoot.ReleaseMouseCapture();
    }

    void CloseFloatingPanels()
    {
        CloseSideSettings();
        if (TinyPopup.IsOpen) CloseMiniPanel();
    }

    void ToggleMini(object sender,RoutedEventArgs e) =>
        SelectView(views.Next);

    // Only a user choice changes the preference. Setup temporarily needs the full layout.
    void SelectView(PlayerView view)
    {
        views.Choose(view);
        DisplayView(view);
        RememberPosition();
        try { store.Save(settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // ClosingWindow will retry the normal settings save.
            notices.Message="無法儲存視窗設定，關閉時會再試一次。";
            Status();
        }
    }

    void RestoreView() => DisplayView(views.Preferred,settings.CompactPosition);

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
        var menu=CreateMenu(micro ? MicroSwitch : MiniSwitch,158,System.Windows.Controls.Primitives.PlacementMode.Bottom);
        if (micro) menu.HorizontalOffset=-12;
        void Add(string title,PlayerView view)
        {
            var item=new MenuItem { Header=title,Style=(Style)FindResource("SortOption"),
                IsChecked=views.Preferred==view };
            item.Click+=(_,_)=>SelectView(view);
            menu.Items.Add(item);
        }
        Add("完整視窗",PlayerView.Full);
        Add("迷你清單",PlayerView.Mini);
        Add("精簡面板",PlayerView.Tiny);
        Add("單行播放列",PlayerView.Micro);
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
    static extern IntPtr MonitorFromPoint(System.Drawing.Point point,uint flags);
    [DllImport("user32.dll")]
    static extern bool GetMonitorInfoW(IntPtr monitor,ref MonitorInfo info);
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);

    // Keep desktop pixel coordinates, including negative origins on secondary displays.
    void RememberPosition()
    {
        WindowPosition position;
        if (WindowState==WindowState.Normal && GetWindowRect(new WindowInteropHelper(this).Handle,out var rect))
            position=new(rect.Left,rect.Top);
        else
        {
            // Minimized windows report a sentinel coordinate outside the desktop.
            var bounds=RestoreBounds;
            if (bounds.IsEmpty) return;
            var dpi=VisualTreeHelper.GetDpi(this);
            position=new((int)Math.Round(bounds.Left*dpi.DpiScaleX),(int)Math.Round(bounds.Top*dpi.DpiScaleY));
        }
        if (mini) settings.CompactPosition=position;
        else settings.FullPosition=position;
    }

    void RestoreFullPosition()
    {
        var hwnd=new WindowInteropHelper(this).Handle;
        if (settings.FullPosition is not { } position || !GetWindowRect(hwnd,out var rect)) return;
        PlaceWindow(hwnd,position.X,position.Y,rect.Right-rect.Left,rect.Bottom-rect.Top);
    }

    static bool PlaceWindow(IntPtr hwnd,int x,int y,int width,int height,IntPtr monitor=default)
    {
        if (monitor==IntPtr.Zero) monitor=MonitorFromPoint(new(x,y),2); // nearest remaining screen
        var info=new MonitorInfo { Size=Marshal.SizeOf<MonitorInfo>() };
        if (GetMonitorInfoW(monitor,ref info))
        {
            var work=info.Work;
            x=Math.Clamp(x,work.Left,Math.Max(work.Left,work.Right-width));
            y=Math.Clamp(y,work.Top,Math.Max(work.Top,work.Bottom-height));
        }
        const uint noZOrder=4, noActivate=16;
        return SetWindowPos(hwnd,IntPtr.Zero,x,y,width,height,noZOrder|noActivate);
    }

    void DisplayView(PlayerView view,WindowPosition? saved=null)
    {
        if (views.Current==view) return;
        bool enabled=view!=PlayerView.Full;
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
            RememberPosition();
            normalMaximized=WindowState==WindowState.Maximized;
            normalBounds=RestoreBounds;
            if (normalBounds.IsEmpty) normalBounds=new Rect(Left,Top,Width,Height);
        }
        if (mini && !enabled && views.Preferred!=PlayerView.Full) RememberPosition();
        WindowState=WindowState.Normal;
        if (mini!=enabled)
        {
            SetAppearanceHost(enabled);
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
        bool wasMicro=micro;
        views.Display(view);
        if (wasMicro!=micro)
        {
            EndMicroDrag();
            WindowChrome.SetIsHitTestVisibleInChrome(CanvasRoot,micro);
            ResizeMode=micro ? ResizeMode.CanMinimize : ResizeMode.CanResize;
            LayoutFrame();
            // Keep the same playback commands, glyphs and device permissions in every view.
            (micro ? TransportDock : MicroTransport).Children.Remove(TransportBar);
            (micro ? MicroTransport : TransportDock).Children.Add(TransportBar);
            MicroBar.Visibility=micro ? Visibility.Visible : Visibility.Collapsed;
            ControlPane.Visibility=ModeButton.Visibility=micro ? Visibility.Collapsed : Visibility.Visible;
            Play.Padding=micro ? new Thickness(3) : default;
        }
        var compact=mini ? Visibility.Visible : Visibility.Collapsed;
        var full=mini ? Visibility.Collapsed : Visibility.Visible;
        Account.MaxWidth=mini ? 45 : 180;
        var next=tiny ? "切換到單行播放列" : mini ? "切換到精簡面板" : "切換到迷你清單";
        MiniSwitch.ToolTip=next+" · 右鍵選擇視窗";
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
        foreach (var b in new[]{ModeButton,Previous,Next}) b.Tag=micro ? "Micro" : mini ? "Mini" : null;
        int gap=micro ? 2 : mini ? 7 : 9;
        Previous.Margin=new Thickness(mini ? 0 : 9,0,gap,0);
        Next.Margin=new Thickness(gap,0,0,0);
        // Keep Play centered. Each 22 DIP secondary key retains a 36 DIP click target.
        TransportBar.RenderTransform=view==PlayerView.Mini ? new TranslateTransform(-18,0) : Transform.Identity;

        // Relax constraints before shrinking, tighten them only after growing.
        double minWidth=micro ? 280 : tiny ? 488 : mini ? 430 : 910;
        double minHeight=micro ? 56 : tiny ? 138 : mini ? 367 : 620;
        double width=mini ? minWidth : normalBounds.Width;
        double height=mini ? minHeight : normalBounds.Height;
        MinWidth=Math.Min(MinWidth,minWidth);
        MinHeight=Math.Min(MinHeight,minHeight);
        bool maximize=!mini && normalMaximized;
        // A restart uses the compact window's own top-left position. User mode
        // switches still keep the bottom-right corner fixed in one native resize.
        var dpi=VisualTreeHelper.GetDpi(this);
        int pixelsWide=(int)Math.Round(width*dpi.DpiScaleX,MidpointRounding.AwayFromZero);
        int pixelsHigh=(int)Math.Round(height*dpi.DpiScaleY,MidpointRounding.AwayFromZero);
        if (!mini) saved=null;
        if (!anchor || maximize || !PlaceWindow(hwnd,saved?.X ?? before.Right-pixelsWide,
            saved?.Y ?? before.Bottom-pixelsHigh,pixelsWide,pixelsHigh,saved==null ? monitor : default))
        {
            Width=width;
            Height=height;
        }
        MinWidth=minWidth;
        MinHeight=minHeight;
        if (maximize)
        {
            Left=normalBounds.Left;
            Top=normalBounds.Top;
            WindowState=WindowState.Maximized;
        }
        if (!tiny && !micro && Songs.ItemsSource is List<Song> songs && state?.Song is { } current &&
            songs.Find(s=>s.Id==current.Id) is { } playing) Songs.ScrollIntoView(playing);
    }

    // A popup lets the strip stay anchored while WPF flips the sheet above it near a screen edge.
    void ConfigureStrip()
    {
        TinyNow.Visibility=TinyBrowser.Visibility=tiny ? Visibility.Visible : Visibility.Collapsed;
        MiniSortTracks.Visibility=SongPane.Visibility=tiny || micro ? Visibility.Collapsed : Visibility.Visible;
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
        Notice.Visibility=show && !tiny && !micro ? Visibility.Visible : Visibility.Collapsed;
        TinyNotice.Visibility=show && tiny ? Visibility.Visible : Visibility.Collapsed;
        MicroNotice.Visibility=show && micro ? Visibility.Visible : Visibility.Collapsed;
        MicroWave.Visibility=show && micro ? Visibility.Collapsed : Visibility.Visible;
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

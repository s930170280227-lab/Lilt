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
    bool mini, returnToMini, normalMaximized;
    Rect normalBounds;
    DataTemplate normalSong = null!;

    void InitializeMini()
    {
        normalSong=Songs.ItemTemplate;
        LocationChanged+=(_,_)=>CloseSideSettings();
        SizeChanged+=(_,_)=>CloseSideSettings();
        Deactivated+=(_,_)=>{
            if (!choosingColor) CloseSideSettings();
            CloseMiniPanel();
        };
        ControlPane.PreviewMouseDown+=(_,e)=>{
            if (MiniOverlay.IsVisible && !MiniLibrary.IsMouseOver && !MiniVolume.IsMouseOver) CloseMiniPanel();
        };
    }

    void ToggleMini(object sender,RoutedEventArgs e) => SetMini(!mini);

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

    void SetMini(bool enabled)
    {
        if (mini==enabled) return;
        if (AppearanceOpen) HideAppearance();
        CloseMiniPanel();
        if (Devices.ContextMenu!=null) Devices.ContextMenu.IsOpen=false;
        if (MiniDevices.ContextMenu!=null) MiniDevices.ContextMenu.IsOpen=false;
        var hwnd=new WindowInteropHelper(this).Handle;
        bool anchor=GetWindowRect(hwnd,out var before);
        const uint nearestMonitor=2;
        var monitor=MonitorFromWindow(hwnd,nearestMonitor);
        if (enabled)
        {
            normalMaximized=WindowState==WindowState.Maximized;
            normalBounds=RestoreBounds;
            if (normalBounds.IsEmpty) normalBounds=new Rect(Left,Top,Width,Height);
        }
        WindowState=WindowState.Normal;
        mini=enabled;
        MinWidth=mini ? 430 : 910;
        MinHeight=mini ? 367 : 620;
        Width=mini ? 430 : normalBounds.Width;
        Height=mini ? 367 : normalBounds.Height;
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
        MiniSwitch.ToolTip=mini ? "返回一般模式" : "切換到迷你模式";
        AutomationProperties.SetName(MiniSwitch,(string)MiniSwitch.ToolTip);
        if (mini) MiniSwitch.SetResourceReference(BackgroundProperty,"Mint");
        else MiniSwitch.ClearValue(BackgroundProperty);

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
        TransportWidth.Width=mini ? new GridLength(174) : new GridLength(1.5,GridUnitType.Star);
        foreach (var b in new[]{ModeButton,Previous,Next}) b.Tag=mini ? "Mini" : null;
        Previous.Margin=mini ? new Thickness(0,0,7,0) : new Thickness(9,0,9,0);
        Next.Margin=new Thickness(mini ? 7 : 9,0,0,0);
        // Keep Play centered. Each 22 DIP secondary key retains a 36 DIP click target.
        TransportBar.RenderTransform=mini ? new TranslateTransform(-18,0) : Transform.Identity;
        if (mini)
        {
            AudioPanel.Children.Remove(VolumeRow);
            VolumeFlyout.Child=VolumeRow;
        }
        else
        {
            VolumeFlyout.Child=null;
            AudioPanel.Children.Add(VolumeRow);
        }
        if (Songs.ItemsSource is List<Song> songs && state?.Song is { } current &&
            songs.Find(s=>s.Id==current.Id) is { } playing) Songs.ScrollIntoView(playing);
    }

    void MiniSongClick(object sender,MouseButtonEventArgs e)
    {
        if (!mini || e.ChangedButton!=MouseButton.Left || e.ClickCount!=1 || e.OriginalSource is not DependencyObject target) return;
        if (ItemsControl.ContainerFromElement(Songs,target) is ListBoxItem { DataContext:Song song })
            StartSong(song);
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
        CloseMiniPanel();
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
        MiniOverlay.Visibility=Visibility.Collapsed;
        button.ClearValue(BackgroundProperty);
        if (IsActive) button.Focus();
    }
}

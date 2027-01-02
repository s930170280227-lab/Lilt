using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Lilt;

static partial class Program
{
    [DllImport("user32.dll")]
    static extern IntPtr WindowFromPoint(System.Drawing.Point pt);
    [DllImport("user32.dll")]
    static extern IntPtr SendMessageW(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    static void ViewRestartTests(LocalStore store)
    {
        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        MainWindow Open(bool player=true)
        {
            var w=new MainWindow(new LocalStore(store.Root)) { ShowInTaskbar=false };
            w.ShowActivated=w.WindowState==WindowState.Maximized;
            w.Show();
            Pump(180);
            if (player) { w.ShowPlayer(); Pump(220); }
            return w;
        }
        static void Click(Button button)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump(190);
        }
        static bool SizeIs(MainWindow w,double width,double height)
        {
            var dpi=VisualTreeHelper.GetDpi(w);
            return Math.Abs(w.ActualWidth-width)*dpi.DpiScaleX<=0.501 &&
                   Math.Abs(w.ActualHeight-height)*dpi.DpiScaleY<=0.501;
        }
        static void CheckViewButton(Button button,string view)
        {
            Check(button.IsVisible && button.Background is SolidColorBrush { Color.A:0 } &&
                button.Template.FindName("Shade",button) is Border,
                view+" switch has a transparent base and the shared hover layer");
        }
        static Point MoveWindow(MainWindow w,int left,int top)
        {
            w.Left=SystemParameters.WorkArea.Left+left;
            w.Top=SystemParameters.WorkArea.Top+top;
            Pump(100);
            return w.PointToScreen(default);
        }
        try
        {
            File.WriteAllText(System.IO.Path.Combine(store.Root,"settings.json"),
                """{"AutoUpdate":false,"Width":940,"Height":640,"DarkMode":true,"Volume":33}""");
            var w=Open();
            Check(w.Seek.IsVisible && SizeIs(w,940,640),"Older preferences start in Full");
            CheckViewButton(w.MiniSwitch,"Full");
            Click(w.MiniSwitch);
            CheckViewButton(w.MiniSwitch,"Mini");
            Check(w.Songs.IsVisible && w.MiniLibrary.IsVisible && SizeIs(w,430,367),"Choose Mini before closing");
            Check(store.Load().LastView==PlayerView.Mini,"Save the mode immediately on selection");
            var miniOrigin=MoveWindow(w,61,47);
            w.Close();
            w=Open();
            Check(w.Songs.IsVisible && w.MiniLibrary.IsVisible && SizeIs(w,430,367),"Mini survives restart");
            Check(w.PointToScreen(default)==miniOrigin,"Mini reopens at its exact desktop position");
            SaveControl(w.CanvasRoot,"ReopenedMini",Brushes.LightGray);
            Click(w.MiniSwitch);
            var tinyOrigin=MoveWindow(w,119,58);
            w.Close();
            w=Open();
            Check(w.TinyNow.IsVisible && !w.Songs.IsVisible && SizeIs(w,488,138),"Compact bar survives restart");
            CheckViewButton(w.MiniSwitch,"Compact panel");
            Check(w.PointToScreen(default)==tinyOrigin,"Tiny reopens at its exact desktop position");
            SaveControl(w.CanvasRoot,"ReopenedTiny",Brushes.LightGray);
            Click(w.Gear);
            Click(w.AccountBar);
            Check(w.Setup.IsVisible && SizeIs(w,940,640),"Account settings use the original Full size");
            w.Close();
            w=Open(false);
            Check(w.Setup.IsVisible && !w.Player.IsVisible,"Manual sign-in stays accessible");
            w.Close();
            w=Open();
            Check(w.TinyNow.IsVisible && SizeIs(w,488,138),"Closing setup preserves the last player view");
            Check(w.PointToScreen(default)==tinyOrigin,"Setup never overwrites the compact position");
            Click(w.MiniSwitch);
            Check(w.MicroSwitch.IsVisible && SizeIs(w,280,56) && !w.TitleContents.IsVisible &&
                !w.ModeButton.IsVisible && !w.MiniLibrary.IsVisible,"Strip cycles to the single line");
            var microOrigin=MoveWindow(w,17,23);
            w.Close();
            w=Open();
            Check(w.MicroBar.IsVisible && SizeIs(w,280,56),"Micro survives restart");
            CheckViewButton(w.MicroSwitch,"Single row");
            Check(w.PointToScreen(default)==microOrigin,"Micro restores a position too close to the edge for Full");
            w.WindowState=WindowState.Minimized;
            Pump(180);
            w.Close();
            w=Open();
            Check(w.PointToScreen(default)==microOrigin,"Closing minimized retains the last usable position");
            var track=new Song(0,"sample","藍色公路","季晴","",221000,"",true,false,"track");
            var state=new PlaybackState(new Device("test","Lilt",true,false,33,true),track,true,0,false,"off",default);
            w.Apply(state);
            Pump(150);
            int Hit(FrameworkElement element)
            {
                var p=element.PointToScreen(new Point(element.ActualWidth/2,element.ActualHeight/2));
                return (int)SendMessageW(new WindowInteropHelper(w).Handle,0x84,0,
                    (IntPtr)(((int)p.X & 0xffff) | ((int)p.Y << 16)));
            }
            Check(new[]{w.MicroSwitch,w.Previous,w.Play,w.Next}.All(b=>b.IsVisible && b.IsEnabled && Hit(b)==1),
                "Micro exit and playback buttons receive native client input");
            Check(w.MicroTitle.Text==track.Name && Hit(w.MicroTitle)==1 && Hit(w.MicroWave)==1,
                "Micro title and wave receive pointer input for dragging");
            SaveControl(w.CanvasRoot,"MicroDark",Brushes.LightGray);
            var playPoint=w.Play.PointToScreen(default);
            w.Apply(state with {Playing=false,Song=track with {Name=new string('長',80)}});
            w.Notice.Text="正在確認播放狀態…";
            w.UpdateNotice();
            Pump(120);
            Check(w.MicroNotice.IsVisible && w.Play.PointToScreen(default)==playPoint &&
                w.PlayGlyph.Data==w.FindResource("PlaySymbol"),"Micro truncates long titles and keeps controls fixed on status changes");
            w.MicroSwitch.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Right) {
                RoutedEvent=UIElement.MouseRightButtonUpEvent });
            Pump(150);
            var choices=w.MicroSwitch.ContextMenu!;
            Check(choices.IsVisible && choices.PlacementTarget==w.MicroSwitch && choices.Items.Count==4 &&
                choices.Items[3] is MenuItem {IsChecked:true},"Micro has a visible four-view picker");
            ((MenuItem)choices.Items[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            choices.IsOpen=false;
            Pump(160);
            Check(w.Songs.IsVisible && w.ModeButton.IsVisible && SizeIs(w,430,367),"Micro can jump straight to Mini");
            for (int pass=1;pass<=3;pass++)
            {
                Click(w.Gear);
                Check(w.SideSettings.IsOpen && w.AppearanceCard.IsVisible &&
                    w.SideHost.Child==w.AppearanceCard && w.SideHost.ActualWidth>=326,
                    $"Mini settings reopen with the full card on pass {pass}");
                Click(w.Gear);
                Check(!w.SideSettings.IsOpen,"Gear closes the compact popup");
            }
            Click(w.MiniSwitch);
            Click(w.MiniSwitch);
            Click(w.MicroSwitch);
            Check(w.Seek.IsVisible && w.Play.IsVisible && SizeIs(w,940,640),"Visible expand button restores Full");
            var corner=w.PointToScreen(new Point(w.ActualWidth,w.ActualHeight));
            w.MiniSwitch.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Right) {
                RoutedEvent=UIElement.MouseRightButtonUpEvent });
            Pump(150);
            choices=w.MiniSwitch.ContextMenu!;
            ((MenuItem)choices.Items[3]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            choices.IsOpen=false;
            w.Night.IsChecked=false;
            w.Night.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            w.Apply(state);
            Pump(200);
            Check(w.MicroSwitch.IsVisible && SizeIs(w,280,56) &&
                w.PointToScreen(new Point(w.ActualWidth,w.ActualHeight))==corner,"Direct Full to Micro preserves the lower right corner");
            SaveControl(w.CanvasRoot,"MicroLight",Brushes.LightGray);
            w.Night.IsChecked=true;
            w.Night.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Click(w.MicroSwitch);
            var fullOrigin=MoveWindow(w,23,12);
            w.Close();
            w=Open();
            Check(w.Seek.IsVisible && SizeIs(w,940,640),"Full survives restart with its own size");
            Check(w.PointToScreen(default)==fullOrigin,"Full reopens at its exact desktop position");
            Check(store.Load() is {DarkMode:true,Volume:33,AutoUpdate:false},"Unrelated settings stay intact");
            Click(w.MaxButton);
            w.MiniSwitch.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Right) {
                RoutedEvent=UIElement.MouseRightButtonUpEvent });
            Pump(180);
            var menu=w.MiniSwitch.ContextMenu!;
            ((MenuItem)menu.Items[2]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.IsOpen=false;
            Pump(200);
            w.Close();
            w=Open();
            Check(w.TinyNow.IsVisible && SizeIs(w,488,138),"Right-click selection survives restart from maximized Full");
            Click(w.MiniSwitch);
            Click(w.MicroSwitch);
            Check(w.WindowState==WindowState.Maximized,"Full still restores maximized");
            w.Close();
            var displaced=store.Load();
            displaced.Maximized=false;
            displaced.FullPosition=new(-100000,-100000);
            store.Save(displaced);
            w=Open();
            Check(w.Left>=SystemParameters.VirtualScreenLeft && w.Top>=SystemParameters.VirtualScreenTop,
                "An unavailable display cannot strand the window off-screen");
            w.Close();
            // Simulate an eligible automatic start with an invalid engine path. No network or account needed.
            var prefs=store.Load();
            prefs.ClientId="view-test";
            prefs.EnginePath=Path.Combine(store.Root,"invalid-engine.txt");
            File.WriteAllText(prefs.EnginePath,"test");
            store.Protect(prefs.ClientId,"test-only");
            Directory.CreateDirectory(store.EngineData);
            foreach (var view in new[]{PlayerView.Mini,PlayerView.Tiny,PlayerView.Micro})
            {
                prefs.LastView=view;
                prefs.CompactPosition=new((int)microOrigin.X,(int)microOrigin.Y);
                store.Save(prefs);
                w=new MainWindow(store) { ShowInTaskbar=false };
                bool compactLaunch=false;
                w.Loaded+=(_,_)=>{
                    var dpi=VisualTreeHelper.GetDpi(w);
                    Console.WriteLine($"Loading {view} {w.Width} x {w.Height} @ {dpi.DpiScaleX} connecting={w.Connecting.IsVisible} setup={w.Setup.IsVisible}");
                    compactLaunch=w.Connecting.IsVisible && !w.Setup.IsVisible && w.PointToScreen(default)==microOrigin &&
                        Math.Abs(w.Width-(view==PlayerView.Mini ? 430 : view==PlayerView.Tiny ? 488 : 280))*dpi.DpiScaleX<=0.501 &&
                        Math.Abs(w.Height-(view==PlayerView.Mini ? 367 : view==PlayerView.Tiny ? 138 : 56))*dpi.DpiScaleY<=0.501;
                };
                w.Show();
                Pump(400);
                Check(compactLaunch,$"{view} uses saved layout while connecting");
                Check(w.Setup.IsVisible && !w.Connecting.IsVisible && w.SetupStatus.Text.Length>0,
                    $"{view} returns to setup on startup failure");
                w.Close();
                Check(store.Load().LastView==view,$"Failed auto sign-in preserves {view}");
            }
            prefs.LastView=(PlayerView)99;
            store.Save(prefs);
            Check(store.Load() is { LastView:PlayerView.Full,Volume:33 },"Unknown view falls back to Full without losing other preferences");
        }
        finally { app.Shutdown(); }
    }

    static void WindowTests(LocalStore store)
    {
        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        Check(new Settings() is {SongOrder:"Added",SongDescending:true},"New installations start newest first");
        store.Save(new Settings { AutoUpdate=false, Width=910, Height=620, Device="Lilt · Test",
            SongOrder="Original",SongDescending=false });
        var back=new Window { Title="Lilt test surface",Width=910,Height=620,WindowStyle=WindowStyle.None,
            WindowStartupLocation=WindowStartupLocation.CenterScreen, Background=Brushes.DarkSlateBlue,
            ShowActivated=false,ShowInTaskbar=false,Topmost=true };
        var front=new MainWindow(store) { ShowActivated=false,ShowInTaskbar=false,Topmost=true };
        void Flush()
        {
            front.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
            Thread.Sleep(130);
            front.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);
        }
        static System.Drawing.Point Screen(Visual v,double x,double y)
        {
            Point p=v.PointToScreen(new Point(x,y));
            return new((int)Math.Round(p.X),(int)Math.Round(p.Y));
        }
        try
        {
            back.Show();
            Flush();
            var lower=new WindowInteropHelper(back).Handle;
            var probe=Screen(back,28,97);
            Check(WindowFromPoint(probe)==lower,"Reference point belongs to lower test window");
            front.Show();
            Flush();
            var hwnd=new WindowInteropHelper(front).Handle;
            Check(front.Glass.Value==0 && front.GlassLabel.Text=="0%","Default is opaque on real window startup");
            front.Glass.Value=front.Glass.Maximum;
            Flush();
            Check(front.Glass.Value==100 && front.GlassLabel.Text=="100%","Test maximum at 100%");
            Check(WindowFromPoint(probe)==hwnd,"Same point now belongs to Lilt at maximum transparency");
            void CheckSurface(string name)
            {
                int count=0;
                for (double y=10;y<front.ActualHeight-9;y+=26)
                    for (double x=10;x<front.ActualWidth-9;x+=26)
                    {
                        if (WindowFromPoint(Screen(front,x,y))!=hwnd)
                            throw new Exception($"Mouse would miss Lilt at {x},{y} in {name}");
                        count++;
                    }
                Check(count>0,$"{name}: all {count} native hit tests stay in Lilt");
            }
            void VerifyButton(Button b)
            {
                // A transient desktop overlay can cover a button during the native check.
                var pt=Screen(b,b.ActualWidth/2,b.ActualHeight/2);
                for (int attempt=0;attempt<12 && WindowFromPoint(pt)!=hwnd;attempt++)
                {
                    Pump(250);
                    pt=Screen(b,b.ActualWidth/2,b.ActualHeight/2);
                }
                var pointParam=(IntPtr)((pt.X & 0xffff) | (pt.Y << 16));
                var hit=SendMessageW(hwnd,0x0084,IntPtr.Zero,pointParam); // WM_NCHITTEST
                if (WindowFromPoint(pt)!=hwnd || hit!=(IntPtr)1)
                    Console.WriteLine($"hit={hit} target={hwnd} actual={WindowFromPoint(pt)} at {pt} rect={Screen(front,0,0)}..{Screen(front,front.ActualWidth,front.ActualHeight)} state={front.WindowState}");
                Check(b.IsVisible && b.IsEnabled && WindowFromPoint(pt)==hwnd && hit==(IntPtr)1,
                    b.Name+" receives client input instead of title drag or pass-through");
            }
            void Press(Button b)
            {
                VerifyButton(b);
                var peer=new ButtonAutomationPeer(b);
                ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)!).Invoke();
                Flush();
            }
            CheckSurface("Setup");
            Check(front.CanvasRoot.Clip is RectangleGeometry { RadiusX:12,RadiusY:12 } && front.FindName("Rim")==null,
                "12 DIP input clip without a painted rim");
            Check(WindowFromPoint(Screen(front,0,0))==lower,"Clear corner outside rounded outline");
            int Zone(double x,double y)
            {
                var p=Screen(front,x,y);
                return (int)SendMessageW(hwnd,0x84,0,(IntPtr)((p.X & 0xffff)|(p.Y<<16)));
            }
            var width=front.ActualWidth;
            var height=front.ActualHeight;
            Check(Zone(width/2,25)==2,"Caption drag and double-click zone");
            Check(Zone(2,90)==10 && Zone(width-3,90)==11 && Zone(70,2)==12 && Zone(70,height-3)==15,
                "Four resize edges");
            Check(Zone(5,5)==13 && Zone(width-5,5)==14 && Zone(5,height-5)==16 && Zone(width-5,height-5)==17,
                "Four rounded resize corners");
            Press(front.Gear);
            Check(front.Appearance.IsVisible,"Settings open");
            Check(front.ColorPresets.IsVisible && !front.AdvancedColors.IsVisible,"Presets come first");
            Press(front.ColorMode);
            Check(front.ColorPreview.IsVisible && !front.Hex.IsVisible,"Background color code is hidden by default");
            Press(front.ColorPreview);
            Check(front.Hex.IsVisible && !front.ColorPreview.IsVisible,"Edit code on demand");
            front.Hex.Text="a1b2c3";
            Check(((SolidColorBrush)front.ColorSample.Background).Color.ToString()=="#FFA1B2C3",
                "Custom RGB edit updates preview");
            Press(front.Gear);
            Press(front.Gear);
            Check(front.ColorPresets.IsVisible && front.ColorHeading.Text.Contains("自訂"),"Reopen on custom colors");
            Press(front.ColorMode);
            Check(!front.Hex.IsVisible && front.Hex.Text=="#A1B2C3" && front.ColorPreview.IsVisible,
                "Reopening hides the editor and keeps the custom color");
            Press(front.ResetLook);
            front.Glass.Value=100;
            MeasureTheme(front);
            void Toggle()
            {
                front.Night.IsChecked=!front.Night.IsChecked;
                front.Night.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            Check(front.Orbit.Phase==0,"Light theme switch returned to sun");
            Toggle();
            Pump(145);
            double partial=front.Orbit.Phase;
            Console.WriteLine($"Mid-animation phase {partial:F3}, system motion {SystemParameters.ClientAreaAnimation}");
            if (SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast)
                Check(partial>0 && partial<1,"Sun to moon animation advances");
            Toggle();
            Check(Math.Abs(front.Orbit.Phase-partial)<.05,"Reverse from current position");
            Pump(510);
            Check(front.Orbit.Phase==0 && front.Hex.Text=="#EFFAF9","Latest theme wins after reversal");
            Toggle();
            Toggle();
            Toggle();
            Pump(520);
            Check(front.Orbit.Phase==1 && front.Hex.Text==Settings.Charcoal,"Rapid toggles reach moon");
            Toggle();
            Pump(510);
            Press(front.Gear);
            Check(!front.Appearance.IsVisible,"Settings close");
            front.ShowPlayer();
            front.Night.IsChecked=true;
            front.Night.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Flush();
            CheckSurface("Dark player");
            Check(front.TitleTint.CornerRadius==new CornerRadius(8) && front.TitleTint.BorderThickness==default &&
                  front.Player.Margin.Top==10 && WindowFromPoint(Screen(front,450,55))==hwnd,
                  "Rounded title, borderless six-DIP gap keeps input");
            VerifyButton(front.Play);
            front.Apply(new(new Device("d","Lilt · Test",true,false,37,true),null,false,0,false,"off",default));
            Press(front.Mute);
            Check(front.Loudness.Text=="0%","Speaker button mutes");
            Press(front.Mute);
            Check(front.Loudness.Text=="37%","Speaker button restores previous level");
            CheckTransport(front);
            Press(front.Gear);
            Check(front.FindName("ReleasePlayer")==null && front.AccountBar.IsVisible,"Only account settings remain in player settings");
            Press(front.Gear);
            VerifyButton(front.Devices);
            var phone=new Device("p","我的手機",true,false,0,false,"Smartphone");
            var local=new Device("d","Lilt · Test",false,false,37,true,"Speaker");
            front.Apply(new(phone,null,false,0,false,"off",default));
            Flush();
            VerifyButton(front.ReturnLocal);
            var picker=front.DeviceMenu();
            front.PopulateDevices(picker,[local,phone,new("x","客廳喇叭",false,true,0,false,"Speaker")]);
            picker.IsOpen=true;
            Pump(300);
            Check(picker.Items is [MenuItem {IsEnabled:true, IsChecked:false},Separator,MenuItem {IsChecked:true},MenuItem {IsEnabled:false}],
                "Local shortcut, active phone and disabled restricted speaker");
            SaveControl(picker,"Devices",(Brush)front.FindResource("PopupSurface"),1);
            picker.IsOpen=false;
            Flush();
            front.Apply(new(local with {Active=true},null,false,0,false,"off",default));
            Press(front.SortTracks);
            var trackMenu=front.SortTracks.ContextMenu!;
            Check(trackMenu.IsOpen && trackMenu.Items.Count==5 && trackMenu.Items.OfType<MenuItem>().Select(item=>item.Header)
                .SequenceEqual(new[]{"標題","藝人","專輯","新增日期 ↓","時長"}),"Desktop has five options and migrates legacy order to newest first");
            ((MenuItem)trackMenu.Items[3]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            trackMenu.IsOpen=false;
            Check(front.SortLabel.Text=="新增日期 ↑","Date order switches to oldest first");
            Flush();
            Press(front.SortTracks);
            trackMenu=front.SortTracks.ContextMenu!;
            CheckSortMenu(trackMenu,"SortDark");
            trackMenu.IsOpen=false;
            Flush();
            Toggle();
            Pump(500);
            Press(front.SortLibrary);
            var listMenu=front.SortLibrary.ContextMenu!;
            Check(listMenu.IsOpen && listMenu.Items.Count==6,"Playlist sort menu");
            CheckSortMenu(listMenu,"SortLight");
            ((MenuItem)listMenu.Items[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            listMenu.IsOpen=false;
            Toggle();
            Flush();
            Check(WindowFromPoint(Screen(front.Seek,front.Seek.ActualWidth/2,10))==hwnd &&
                WindowFromPoint(Screen(front.Volume,front.Volume.ActualWidth/2,10))==hwnd,"Seek and volume keep native input");
            front.Width=945;
            front.Height=650;
            Flush();
            front.Account.Text="Lin";
            front.Library.ItemsSource=new[]{Playlist.Liked(),new Playlist("a","午後的唱片行",8),
                new Playlist("b","城市散步",20),new Playlist("c","專注時刻",12),new Playlist("d","日落之前",9)};
            front.Library.SelectedIndex=1;
            var tracks=new[]{"微光之間","藍色公路","Summer Letters","春日的咖啡館","到海邊去","夜色裡的風","北方車站","測試較長的歌曲名稱是否會擠壓到其他欄位"}
                .Select((s,i)=>new Song(i,"id"+i,s,new[]{"林沐","季晴","Dayline","葉星宇"}[i%4],"",221000-i*1000,"",true,false,"track")
                    {AddedAt=DateTimeOffset.UnixEpoch.AddDays(i)}).ToList();
            front.Display(tracks);
            var current=new PlaybackState(local with {Active=true,Volume=58},tracks[1],true,65000,false,"off",default);
            front.Apply(current);
            front.Glass.Value=0;
            Pump(450);
            System.Drawing.Point Corner()=>Screen(front,front.ActualWidth,front.ActualHeight);
            var fullCorner=Corner();
            Press(front.MiniSwitch);
            Check(Corner()==fullCorner,$"Shrink keeps bottom right {fullCorner}, actual {Corner()}");
            // WPF rounds a window to whole device pixels at fractional display scales.
            bool MatchesSize(double width,double height)
            {
                var dpi=VisualTreeHelper.GetDpi(front);
                return Math.Abs(front.ActualWidth-width)*dpi.DpiScaleX<=0.501 &&
                    Math.Abs(front.ActualHeight-height)*dpi.DpiScaleY<=0.501;
            }
            Check(MatchesSize(430,367) && front.Songs.Items.Count==8 && !front.Seek.IsVisible &&
                !front.Art.IsVisible && front.MiniLibrary.IsVisible && !front.Library.IsVisible,
                $"Mini layout keeps playable list ({front.ActualWidth} x {front.ActualHeight} at {VisualTreeHelper.GetDpi(front).DpiScaleX})");
            void CaptureMini(string name)
            {
                Pump(200);
                SaveControl(front.CanvasRoot,name,Brushes.LightGray);
            }
            CaptureMini("MiniDark");
            Press(front.MiniSortTracks);
            var miniOrder=front.MiniSortTracks.ContextMenu!;
            Check(miniOrder.Items.Count==5 && miniOrder.PlacementTarget==front.MiniSortTracks &&
                miniOrder.Items.OfType<MenuItem>().Select(item=>item.Header).SequenceEqual(new[]{"標題","藝人","專輯","新增日期 ↑","時長"}),
                "Mini has the same five options and retains direction");
            CheckSortMenu(miniOrder,"MiniTrackOrder");
            void SelectOrder(ContextMenu menu,int index)
            {
                ((MenuItem)menu.Items[index]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                menu.IsOpen=false;
                Flush();
            }
            SelectOrder(miniOrder,4);
            Check(front.Songs.Items[0] is Song {Index:7} && front.SortLabel.Text=="時長 ↑" &&
                (string)front.MiniSortTracks.ToolTip=="歌曲排序 · 時長 ↑" && front.Songs.Tag as string=="id1",
                "Mini duration sort changes list and regular label without changing playback");
            Press(front.MiniSwitch);
            Check(MatchesSize(488,138) && front.TinyNow.IsVisible && !front.Songs.IsVisible &&
                Corner()==fullCorner,"Mini to strip keeps the corner and shows the current track");
            CaptureMini("TinyDark");
            var playPoint=Screen(front.Play,0,0);
            var panePoint=Screen(front.ControlPane,0,0);
            void SetNotice(string text)
            {
                front.Notice.Text=text;
                front.UpdateNotice();
                Flush();
            }
            void CheckStripNotice(string text)
            {
                SetNotice(text);
                Check(MatchesSize(488,138) && front.MinHeight==138 && Corner()==fullCorner &&
                    Screen(front.ControlPane,0,0)==panePoint && Screen(front.Play,0,0)==playPoint &&
                    !front.Notice.IsVisible && front.TinyNotice.IsVisible==(text.Length>0) &&
                    (string)front.TinyNotice.Tag==text,
                    $"Strip stays fixed with {text.Length} status characters");
            }
            CheckStripNotice("正在確認播放狀態…");
            CaptureMini("TinyNotice");
            const string warning="Spotify 尚未確認播放，請再試一次。\n請確認播放裝置。";
            CheckStripNotice(warning);
            var hint=(ToolTip)front.TinyNotice.ToolTip;
            hint.PlacementTarget=front.TinyNotice;
            hint.IsOpen=true;
            Flush();
            Check(hint.IsVisible && ((TextBlock)hint.Content).Text==warning,"The full multiline status is readable in the strip tooltip");
            hint.IsOpen=false;
            CheckStripNotice("");
            CheckStripNotice(warning);
            Press(front.MiniSwitch);
            Check(MatchesSize(280,56) && front.MicroNotice.IsVisible && Corner()==fullCorner,"Single line keeps the corner and warning");
            Press(front.MicroSwitch);
            Check(front.Notice.IsVisible && !front.TinyNotice.IsVisible && front.Notice.Text==warning,
                "Leaving strip restores the inline warning");
            SetNotice("");
            Check(Corner()==fullCorner && front.SortTracks.IsVisible && !front.MiniSortTracks.IsVisible &&
                front.Songs.Items[0] is Song {Index:7},"Expand keeps bottom right and mini sort");
            Press(front.SortTracks);
            SelectOrder(front.SortTracks.ContextMenu!,4);
            Press(front.MiniSwitch);
            Check(Corner()==fullCorner && front.Songs.Items[0] is Song {Index:0} &&
                (string)front.MiniSortTracks.ToolTip=="歌曲排序 · 時長 ↓","Full sort direction is shared with mini");
            Press(front.MiniSortTracks);
            miniOrder=front.MiniSortTracks.ContextMenu!;
            Check(miniOrder.Items[4] is MenuItem { IsChecked:true,Header:"時長 ↓" },
                "Shared sort field and direction are checked");
            SelectOrder(miniOrder,3);
            Check(front.SortLabel.Text=="新增日期 ↓" && front.Songs.Items[0] is Song {Index:7},"Selecting date starts newest first");
            Press(front.MiniSortTracks);
            SelectOrder(front.MiniSortTracks.ContextMenu!,3);
            Check(front.SortLabel.Text=="新增日期 ↑" && front.Songs.Items.Cast<Song>().SequenceEqual(tracks),
                "Selecting date again sorts oldest first");
            front.Left-=12;
            front.Top-=12;
            Flush();
            var movedCorner=Corner();
            Press(front.MiniSwitch);
            Press(front.MiniSwitch);
            Press(front.MicroSwitch);
            Check(movedCorner!=fullCorner && Corner()==movedCorner,$"Expand after moving mini keeps new corner {movedCorner}, actual {Corner()}");
            Press(front.MiniSwitch);
            Check(Corner()==movedCorner,"Repeated toggle does not drift");
            var fifth=(ListBoxItem)front.Songs.ItemContainerGenerator.ContainerFromIndex(4);
            Check(fifth.TranslatePoint(new Point(0,fifth.ActualHeight),front.Songs).Y<=front.Songs.ActualHeight+1 &&
                front.Songs.ActualHeight<6*(fifth.ActualHeight+2),"Mini viewport fits five tracks");
            Check(((Grid)front.Next.Template.FindName("KeyFaceArea",front.Next)).ActualWidth==22 &&
                front.Play.ActualWidth==44 && front.Next.ActualWidth==36,"Half-size key faces with full hit area");
            static void ClickRow(ListBox list,int index)
            {
                var item=(ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(index);
                item.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Left) {
                    RoutedEvent=Mouse.PreviewMouseDownEvent });
            }
            void Escape()=>front.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(front)!,0,Key.Escape)
                {RoutedEvent=Keyboard.PreviewKeyDownEvent});
            ClickRow(front.Songs,2);
            Check(front.Songs.Tag as string=="id2","One click on mini track invokes playback preview");
            front.Apply(current);
            Press(front.MiniLibrary);
            Check(front.MiniLists.Items.Count==5 && front.MiniLists.SelectedIndex==1,"Hamburger menu follows current playlist");
            CaptureMini("MiniLibrary");
            ClickRow(front.MiniLists,2);
            Check(!front.MiniOverlay.IsVisible && front.Library.SelectedIndex==2,"Mini playlist selection updates full library and dismisses panel");
            front.Library.SelectedIndex=1;
            front.Display(tracks);
            Press(front.MiniLibrary);
            Press(front.MiniVolume);
            Check(front.Volume.IsVisible && !front.MiniLists.IsVisible,"Switch to volume panel");
            CaptureMini("MiniVolume");
            Press(front.Mute);
            Check(front.Volume.Value==0,"Mini mute uses same slider");
            Press(front.Mute);
            Press(front.MiniVolume);
            var miniMenu=front.DeviceMenu();
            front.PopulateDevices(miniMenu,[current.Device,phone with {Active=false}]);
            miniMenu.IsOpen=true;
            Pump(200);
            Check(miniMenu.IsVisible && miniMenu.PlacementTarget==front.MiniDevices,"Mini Connect picker uses visible anchor");
            SaveControl(miniMenu,"MiniDevices",(Brush)front.FindResource("PopupSurface"),1);
            miniMenu.IsOpen=false;
            Flush();
            Press(front.Gear);
            Check(front.SideSettings.IsOpen && front.AppearanceCard.IsVisible,"Mini settings open in a separate popup");
            Check(front.SideHost.ActualWidth>=326 && front.AppearanceCard.TranslatePoint(default,front.SideHost).X>=11,
                "Side settings have room for the full color panel and shadow");
            Pump(200);
            SaveControl(front.SideHost,"DarkColors",Brushes.Transparent);
            var peach=(RadioButton)front.ColorPresets.Children[1];
            var popup=(HwndSource)PresentationSource.FromVisual(front.SideHost);
            Check(peach.IsVisible && peach.IsEnabled &&
                WindowFromPoint(Screen(peach,peach.ActualWidth/2,peach.ActualHeight/2))==popup.Handle,
                "Color pair receives input in the separate settings popup");
            var blue=(RadioButton)front.ColorPresets.Children[2];
            Color CurrentColor(Brush brush)=>((SolidColorBrush)brush).Color;
            var startTint=CurrentColor(front.CanvasRoot.Background);
            var startAccent=CurrentColor(front.Play.Background);
            blue.RaiseEvent(new RoutedEventArgs(RadioButton.ClickEvent));
            Check(blue.IsChecked==true && front.Hex.Text=="#101923" && front.AccentHex.Text=="#86DFFF",
                "Click updates selection and both codes immediately");
            Pump(85);
            var midTint=CurrentColor(front.CanvasRoot.Background);
            var midAccent=CurrentColor(front.Play.Background);
            bool motion=SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
            Check(!motion || (midTint!=startTint && midTint!=CurrentColor(blue.Background) &&
                midAccent!=startAccent && midAccent!=CurrentColor(blue.BorderBrush) &&
                CurrentColor(front.TitleWave.Stroke)==midAccent),
                "Background, wave and play pass through intermediate colors together");
            peach.RaiseEvent(new RoutedEventArgs(RadioButton.ClickEvent));
            Check(!motion || (CurrentColor(front.CanvasRoot.Background)==midTint &&
                CurrentColor(front.Play.Background)==midAccent),"Rapid switch starts at the displayed colors");
            Pump(85);
            CaptureMini("MiniPeach");
            Console.WriteLine($"Pair result open={front.SideSettings.IsOpen} tint={CurrentColor(front.CanvasRoot.Background)} start={startTint} accent={CurrentColor(front.Play.Background)} wave={CurrentColor(front.TitleWave.Stroke)}");
            Check(front.SideSettings.IsOpen && front.Hex.Text=="#1D1917" && CurrentColor(front.CanvasRoot.Background)==CurrentColor(peach.Background) &&
                ((SolidColorBrush)front.Play.Background).Color.ToString()=="#FFFFBC91" &&
                ((SolidColorBrush)front.TitleWave.Stroke).Color==((SolidColorBrush)front.Play.Background).Color,
                "Mini updates play, wave and backdrop to the last preset");

            var presetHeight=front.SideHost.ActualHeight;
            front.ColorMode.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump(150);
            Check(front.AdvancedColors.IsVisible && !front.ColorPresets.IsVisible &&
                Math.Abs(front.SideHost.ActualHeight-presetHeight)<2 && front.AccentPreview.IsVisible,
                "Advanced mode fits the same popup and shows the selected accent");
            SaveControl(front.SideHost,"AdvancedColors",Brushes.Transparent);
            front.ColorMode.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump(120);
            Check(front.ColorPresets.IsVisible && peach.IsChecked==true,"Return to presets keeps the selection");
            CapturePresets(front,"DarkPresets");
            Toggle();
            Pump(500);
            SaveControl(front.SideHost,"LightColors",Brushes.Transparent);
            CapturePresets(front,"LightPresets");
            front.ResetLook.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            front.Apply(current with {Shuffle=true});
            CaptureMini("MiniLight");
            Press(front.Gear);
            Press(front.MiniSwitch);
            Check(MatchesSize(488,138) && !front.MiniSortTracks.IsVisible && front.MiniVolume.IsVisible,
                "Compact controls fit the strip");
            CaptureMini("TinyLight");
            Press(front.MiniLibrary);
            Check(front.TinyPopup.IsOpen && front.MiniLists.Items.Count==5 && front.TinySongs.Items.Count==8 &&
                front.TinySongs.Tag as string=="id1" && front.MiniLists.SelectedIndex==1,"Two-column popup follows shared playback and library");
            SaveControl(front.TinyHost,"TinyLibrary",Brushes.LightGray);
            SetNotice("正在確認播放狀態…");
            Check(front.TinyPopup.IsOpen && front.TinyNotice.IsVisible && MatchesSize(488,138),
                "A status update keeps the playlist popup open");
            SetNotice("");
            front.TinySortTracks.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Flush();
            var stripSort=front.TinySortTracks.ContextMenu!;
            Check(stripSort.IsVisible && stripSort.Items.Count==5,"Strip sort menu is reachable in popup");
            SelectOrder(stripSort,4);
            Check(front.TinyPopup.IsOpen && front.TinySongs.Items[0] is Song {Index:7},"Sorting updates strip without dismissing it");
            front.ChangeOrder(false,"Added",false);
            Flush();
            ClickRow(front.MiniLists,2);
            Check(front.TinyPopup.IsOpen && front.Library.SelectedIndex==2,$"Choosing a playlist keeps the song column open (open={front.TinyPopup.IsOpen}, list={front.Library.SelectedIndex})");
            ClickRow(front.MiniLists,1);
            front.Display(tracks);
            Flush();
            ClickRow(front.TinySongs,2);
            Check(!front.TinyPopup.IsOpen && front.Songs.Tag as string=="id2" && front.TrackName.Text==tracks[2].Name,
                "Clicking a song closes the popup and previews the track");
            front.Apply(current);
            Press(front.MiniVolume);
            Check(front.TinyPopup.IsOpen && front.Volume.IsVisible && !front.TinySongs.IsVisible,"Strip reuses volume controls");
            Escape();
            Flush();
            Check(!front.TinyPopup.IsOpen,"Escape closes the strip popup");
            front.MiniSwitch.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Right) {
                RoutedEvent=UIElement.MouseRightButtonUpEvent });
            Flush();
            var modes=front.MiniSwitch.ContextMenu!;
            Check(modes.Items.Count==4 && modes.Items[2] is MenuItem {IsChecked:true},"Right click shows the active view");
            Check(modes.Items.OfType<MenuItem>().Select(item=>item.Header as string)
                .SequenceEqual(new[]{"完整視窗","迷你清單","精簡面板","單行播放列"}),"View names follow the switch order");
            SaveControl(modes,"Modes",(Brush)front.FindResource("PopupSurface"));
            SelectOrder(modes,1);
            Check(MatchesSize(430,367) && front.Songs.IsVisible && front.MiniSortTracks.IsVisible,"Choose five-track view directly");
            Check(front.SideHost.Child==front.AppearanceCard,"Compact views keep the settings card attached");
            Press(front.Gear);
            Check(front.SideSettings.IsOpen && front.AppearanceCard.IsVisible,"Mini settings reopen after choosing a view");
            front.ColorMode.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ((Button)front.Swatches.Children[2]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            front.Glass.Value=35;
            CaptureMini("MiniBlue");
            Check(front.SideSettings.IsOpen && front.AppearanceCard.IsVisible,"Mini settings stay open while adjusting color");
            SaveControl(front.SideHost,"MiniSettings",Brushes.LightGray);
            front.AccountBar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Flush();
            Check(front.Back.IsVisible && front.Connect.IsVisible && !front.SideSettings.IsOpen,"Account page has a no-restart exit");
            SaveControl(front.CanvasRoot,"AccountBack",Brushes.LightGray,1);
            Press(front.Back);
            Check(front.MiniLibrary.IsVisible && front.Songs.Items.Count==8 && front.Songs.Tag as string=="id1","Return to mini without restarting");
            Press(front.Gear);
            front.AccountBar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Flush();
            front.Client.Text="discard";
            Escape();
            Flush();
            Check(front.MiniLibrary.IsVisible && front.Client.Text=="" && front.Songs.Tag as string=="id1","Escape discards unsubmitted credentials without restarting");
            Press(front.MiniSwitch);
            Press(front.MiniSwitch);
            Press(front.MicroSwitch);
            Check(MatchesSize(945,650) && front.Seek.IsVisible && front.Volume.IsVisible &&
                front.Hex.Text=="#DDF5FF" && front.Glass.Value==35 && front.Library.SelectedIndex==1,"Restore size, playlist, color and opacity");
            ClickRow(front.Songs,3);
            Check(front.Songs.Tag as string=="id1","Full layout retains double click");
            Press(front.Gear);
            Check(front.AppearanceCard.IsVisible && front.Appearance.IsVisible && !front.SideSettings.IsOpen,
                "Appearance panel returns to regular window");
            Escape();
            Flush();
            Press(front.MiniSwitch);
            Press(front.MiniSortTracks);
            SelectOrder(front.MiniSortTracks.ContextMenu!,3);
            Check(front.Songs.Items[0] is Song {Index:7} && front.SortLabel.Text=="新增日期 ↓","Mini newest first");
            Press(front.MiniSwitch);
            Press(front.MiniSwitch);
            Press(front.MicroSwitch);
            Check(front.CanvasRoot.Clip is RectangleGeometry clip && clip.Rect.Size==front.CanvasRoot.RenderSize,
                "Rounded clip tracks resized bounds");
            Press(front.MaxButton);
            Check(front.WindowState==WindowState.Maximized,"Maximize");
            Press(front.MiniSwitch);
            Check(front.WindowState==WindowState.Normal && MatchesSize(430,367),"Maximized to mini");
            Press(front.MiniSwitch);
            Press(front.MiniSwitch);
            Press(front.MicroSwitch);
            Check(front.WindowState==WindowState.Maximized,"Micro back to maximized");
            Check(front.CanvasRoot.Clip==null && front.TitleTint.CornerRadius.TopLeft==0,"Square when maximized");
            Press(front.MaxButton);
            Check(front.CanvasRoot.Clip is RectangleGeometry { RadiusX:12 },"Round when restored");
            Check(front.TitleTint.CornerRadius==new CornerRadius(8) && front.TitleTint.Margin.Top==6 &&
                front.LibraryTint.CornerRadius.TopLeft==8 && front.SongPane.CornerRadius.TopRight==8,
                "Restore all four title corners and player contour");
            Check(front.WindowState==WindowState.Normal,"Restore");
            Press(front.MinButton);
            Check(front.WindowState==WindowState.Minimized,"Minimize");
            front.WindowState=WindowState.Normal;
            Flush();
            Press(front.CloseButton);
            Check(!front.IsVisible && WindowFromPoint(probe)==lower,"Close and return hit testing to the lower window");
            Check(store.Load() is {SongOrder:"Added",SongDescending:true,PlaylistOrder:"Name"},"Sort settings saved");
            var reopened=new MainWindow(store);
            reopened.Display(tracks);
            Check(reopened.SortLabel.Text=="新增日期 ↓" && reopened.Songs.Items[0] is Song {Index:7} &&
                (string)reopened.MiniSortTracks.ToolTip=="歌曲排序 · 新增日期 ↓","Shared order survives restart independently of playlist sorting");
            reopened.Close();
        }
        finally
        {
            if (front.IsVisible) front.Close();
            back.Close();
            app.Shutdown();
        }
    }
}

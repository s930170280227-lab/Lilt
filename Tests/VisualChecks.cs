using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Media.Imaging;
using Lilt;

static partial class Program
{
    static void WaveTests(LocalStore store)
    {
        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        store.Save(new Settings { AutoUpdate=false,DarkMode=true });
        var w=new MainWindow(store) { ShowActivated=false,ShowInTaskbar=false };
        var song=new Song(0,"sample","藍色公路","季晴","",221000,"",true,false,"track");
        var playing=new PlaybackState(new Device("test","Lilt",true,false,33,true),song,true,0,false,"off",default);
        static byte[] Frame(PlaybackWave wave)
        {
            var bmp=new RenderTargetBitmap(96,104,384,384,PixelFormats.Pbgra32);
            bmp.Render(wave);
            var pixels=new byte[96*104*4];
            bmp.CopyPixels(pixels,96*4,0);
            return pixels;
        }
        void Exercise(PlaybackWave wave,string name)
        {
            var rest=Frame(wave);
            var bounds=wave.RenderSize;
            Check(wave.IsVisible && rest.Any(b=>b!=0),name+" visible at rest");
            w.Apply(playing);
            Pump(190);
            var peak=Frame(wave);
            bool motion=SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
            Check(peak.SequenceEqual(rest)!=motion,name+" playback follows system motion preference");
            void Silence() { for (int i=0;i<60;i++) wave.Follow(0); }
            Silence();
            Pump(100);
            var quiet=Frame(wave);
            wave.Follow(.6f);
            var hit=Frame(wave);
            Check(hit.SequenceEqual(quiet)!=motion && wave.RenderSize==bounds,name+" responds immediately to a peak");
            Silence();
            Pump(100);
            Check(quiet.SequenceEqual(Frame(wave)),name+" silence settles without synthetic movement");
            // An active output may stop reporting, or keep repeating its last peak.
            Pump(850);
            var idle=Frame(wave);
            Pump(160);
            Check(idle.SequenceEqual(Frame(wave))!=motion,name+" keeps moving after the meter goes stale");
            for (int i=0;i<32;i++) { wave.Follow(.45f); Pump(30); }
            var flat=Frame(wave);
            for (int i=0;i<5;i++) { wave.Follow(.45f); Pump(30); }
            Check(flat.SequenceEqual(Frame(wave))!=motion,name+" repeated peaks cannot freeze playback");
            wave.Follow(.003f);
            var soft=Frame(wave);
            wave.Follow(.018f);
            Check(soft.SequenceEqual(Frame(wave))!=motion,name+" quiet transients immediately recover live motion");
            wave.Follow(null);
            Pump(200);
            Check(quiet.SequenceEqual(Frame(wave))!=motion,name+" fallback when local session vanishes");
            wave.Follow(.3f);
            SaveControl(wave,name+"Playing",Brushes.DarkSlateGray,6);
            w.Apply(playing with {Playing=false});
            wave.Follow(.9f);
            Pump(300);
            Check(Frame(wave).SequenceEqual(rest) && wave.RenderSize==bounds,name+" pause restores the logo without resizing");
            SaveControl(wave,name+"Paused",Brushes.DarkSlateGray,6);
        }
        try
        {
            w.Show();
            w.ShowPlayer();
            Pump(350);
            Exercise(w.TitleWave,"Title");
            w.Apply(playing);
            int resizes=0,mostResizes=0;
            IntPtr CountSizes(IntPtr hwnd,int message,IntPtr wp,IntPtr lp,ref bool handled)
            {
                if (message==5) resizes++; // WM_SIZE
                return IntPtr.Zero;
            }
            var source=(HwndSource)PresentationSource.FromVisual(w);
            source.AddHook(CountSizes);
            for(int i=0;i<7;i++)
            {
                resizes=0;
                var watch=Stopwatch.StartNew();
                (w.MicroSwitch.IsVisible ? w.MicroSwitch : w.MiniSwitch).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                double elapsed=watch.Elapsed.TotalMilliseconds;
                Pump(200);
                mostResizes=Math.Max(mostResizes,resizes);
                Console.WriteLine($"Switch {w.ActualWidth}x{w.ActualHeight}: {elapsed:F1} ms, {resizes} resizes");
            }
            source.RemoveHook(CountSizes);
            Check(mostResizes==1,"Each view change uses a single native resize");
            Check(!w.TitleWave.IsVisible && w.MicroWave.IsVisible,"Micro replaces the caption while playing");
            w.Apply(null);
            Pump(300);
            Exercise(w.MicroWave,"Micro");
            w.Apply(playing);
            Pump(200);
            SaveControl(w.CanvasRoot,"MicroBar",Brushes.LightGray);
            w.Notice.Text="正在確認播放狀態…";
            w.UpdateNotice();
            Pump(100);
            Check(!w.MicroWave.IsVisible && w.MicroNotice.IsVisible,"Notice takes the wave slot");
            w.Notice.Text="";
            w.UpdateNotice();
            Pump(200);
            var resumed=Frame(w.MicroWave);
            w.Apply(null);
            Pump(300);
            Check(w.MicroWave.IsVisible && resumed.SequenceEqual(Frame(w.MicroWave))==
                (!SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast),"Micro resumes after notice and stops on disconnect");
        }
        finally { w.Close(); app.Shutdown(); }
    }

    static void PaletteTests(LocalStore store)
    {
        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        var path=Path.Combine(store.Root,"settings.json");
        File.WriteAllText(path,"""{"DarkBackgroundColor":"#0C1925"}""");
        Check(store.Load().DarkBackgroundColor==Settings.Charcoal,"Old default upgrades to charcoal");
        File.WriteAllText(path,"""{"DarkBackgroundColor":"#321123"}""");
        Check(store.Load().DarkBackgroundColor=="#321123","Custom dark tint survives upgrade");
        store.Save(new Settings {DarkBackgroundColor="#0C1925"});
        Check(store.Load().DarkBackgroundColor=="#0C1925","Explicit blue can be selected again");
        store.Save(new Settings { AutoUpdate=false,DarkMode=true });
        var w=new MainWindow(store);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        string[] Colors()=>w.Swatches.Children.OfType<Button>().Select(b=>b.Tag).OfType<string>().ToArray();
        static bool PressSurface(UIElement target)
        {
            var e=new MouseButtonEventArgs(Mouse.PrimaryDevice,0,MouseButton.Left){RoutedEvent=Mouse.PreviewMouseDownEvent};
            target.RaiseEvent(e);
            return e.Handled;
        }
        void Blank()=>PressSurface(w.AppearanceCard);
        void Edit(string code)
        {
            Click(w.ColorPreview);
            w.Hex.Text=code;
            Blank();
        }
        void Theme()
        {
            w.Night.IsChecked=!w.Night.IsChecked;
            w.Night.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        Click(w.Gear);
        var initial=Colors();
        Check(initial.Length==6 && initial[0]=="#17181A","Dark defaults");
        RadioButton Pair(int i)=>(RadioButton)w.ColorPresets.Children[i];
        void Choose(int i)=>Pair(i).RaiseEvent(new RoutedEventArgs(RadioButton.ClickEvent));
        Check(w.ColorPresets.Children.Count==6 && Pair(0).IsChecked==true &&
            w.AdvancedColors.Visibility==Visibility.Collapsed,"Open on six combinations with charcoal mint checked");
        w.Glass.Value=24;
        Choose(5);
        Check(Pair(5).IsChecked==true && Pair(0).IsChecked==false && w.Hex.Text=="#141512" &&
            w.AccentHex.Text=="#FFE783" && w.Glass.Value==24 && Colors().SequenceEqual(initial),
            "A pair changes both colors without consuming swatches or resetting transparency");
        Click(w.Gear);
        w.Close();
        w=new MainWindow(store);
        Click(w.Gear);
        Check(Pair(5).IsChecked==true && Colors().SequenceEqual(initial),"Lemon preset persists without replacing a custom slot");
        Theme();
        Check(Pair(0).IsChecked==true && Pair(0).Content==null &&
            System.Windows.Automation.AutomationProperties.GetName(Pair(0))=="背景 #EFFAF9　強調色 #087D79",
            "Light pair has no visible label and exposes both colors to screen readers");
        Choose(3);
        Check(w.Hex.Text=="#FFE0EF" && w.AccentHex.Text=="#B82267","Light pair updates both fields");
        Theme();
        Check(Pair(5).IsChecked==true,"Switching back restores the selected dark pair");
        Click(w.ResetLook);
        Check(Pair(0).IsChecked==true && w.Glass.Value==0,"Restore default selects the first pair");
        Theme();
        Click(w.ResetLook);
        Theme();
        Click(w.ColorMode);
        Color BrushColor(string key)=>((SolidColorBrush)w.FindResource(key)).Color;
        void EditAccent(string code)
        {
            Click(w.AccentPreview);
            w.AccentHex.Text=code;
            Blank();
        }
        Check(w.AccentHex.Text=="#68DED0" && w.AccentSwatches.Children.Count==7,"Independent mint palette");
        Click((Button)w.AccentSwatches.Children[1]);
        Check(w.Hex.Text==Settings.Charcoal && w.AccentHex.Text=="#FFBC91" &&
            ((SolidColorBrush)w.Play.Background).Color.ToString()=="#FFFFBC91" &&
            ((SolidColorBrush)w.MicroWave.Stroke).Color==((SolidColorBrush)w.TitleWave.Stroke).Color &&
            BrushColor("Teal").ToString()=="#FFFFBC91","Peach reaches playback and both waves without tinting the background");
        Click((Button)w.Swatches.Children[1]);
        Click(w.ColorMode);
        Check(Pair(1).IsChecked==true,"Advanced edits match the corresponding preset");
        Click(w.ColorMode);
        EditAccent("001122");
        Check(BrushColor("ButtonText")==System.Windows.Media.Colors.White &&
            BrushColor("Teal")!=BrushColor("AccentFill"),"Dark custom fill has visible text and adjusted symbols");
        EditAccent("ffbb93");
        EditAccent("#xx");
        Check(w.AccentHex.Text=="#FFBB93" && BrushColor("ButtonText")==System.Windows.Media.Colors.Black &&
            Colors().SequenceEqual(initial),"Invalid accent restores last valid value and preserves background swatches");
        Click(w.ColorPreview);
        w.Hex.Text="123456";
        w.Hex.Text="400080";
        Check(Colors().SequenceEqual(initial),"No slots consumed during live preview");
        Blank();
        Check(w.Appearance.Visibility==Visibility.Visible && w.Hex.Visibility==Visibility.Collapsed &&
            w.ColorPreview.Visibility==Visibility.Visible && w.Hex.Text=="#400080","Blank area exits only the code editor");
        Check(Colors()[0]=="#400080" && Colors().Skip(1).SequenceEqual(initial.Skip(1)),"One new color replaces one slot");
        Check(w.AccentHex.Text=="#FFBB93" && BrushColor("AccentFill").ToString()=="#FFFFBB93",
            "Background edits leave the chosen accent intact");
        Check(PressSurface(w.AppearanceCard) && w.Appearance.Visibility==Visibility.Collapsed &&
            store.Load().DarkBackgroundColor=="#400080","Second blank click saves and closes the entire panel");
        Click(w.Gear);
        Check(w.ColorHeading.Text.Contains("自訂") && w.ColorPresets.Children.OfType<RadioButton>().All(p=>p.IsChecked==false),
            "Custom colors reopen without an unrelated preset selected");
        Click(w.ColorMode);
        w.CanvasRoot.Measure(new Size(1120,740));
        w.CanvasRoot.Arrange(new Rect(0,0,1120,740));
        w.CanvasRoot.UpdateLayout();
        foreach (var control in new UIElement[]{w.Night,w.Glass,w.ColorSample,w.Swatches.Children[0],w.ResetLook,w.Gear})
        {
            PressSurface(control);
            Check(w.Appearance.Visibility==Visibility.Visible,$"Control click keeps panel open: {((FrameworkElement)control).Name} {control.GetType().Name}");
        }
        Check(PressSurface(w.Appearance) && w.Appearance.Visibility==Visibility.Collapsed,
            "Outside click closes panel without passing through to songs");
        Click(w.Gear);
        Check(PressSurface(w.TitleTint) && w.Appearance.Visibility==Visibility.Collapsed,"Title bar space closes panel");
        Click(w.Gear);
        Click(w.ColorMode);
        Edit("#29625e");
        Edit("#400080");
        Edit("#1");
        Check(Colors()[1]=="#29625E" && Colors()[2]==initial[2] && w.Hex.Text=="#400080","Invalid and duplicate entries do not rotate");
        w.CanvasRoot.Measure(new Size(1120,740));
        w.CanvasRoot.Arrange(new Rect(0,0,1120,740));
        w.CanvasRoot.UpdateLayout();
        Pump(200);
        SaveControl(w.AppearanceCard,"Palette",(Brush)w.FindResource("PopupSurface"));
        foreach (var color in new[]{"#333366","#663366","#336633","#995522","#112233"}) Edit(color);
        Check(Colors().SequenceEqual(new[]{"#112233","#29625E","#333366","#663366","#336633","#995522"}),"Seventh color wraps to the first slot");
        Click((Button)w.Swatches.Children[1]);
        Check(w.Hex.Text=="#29625E","Updated swatch selects its current color");
        Theme();
        Check(Colors()[0]=="#EFFAF9","Light palette remains independent");
        Check(w.AccentHex.Text=="#087D79","Light accent independent of dark edits");
        EditAccent("#7442AA");
        Edit("#A1B2C3");
        Theme();
        Click(w.Gear);
        var expected=Colors();
        w.Close();
        w=new MainWindow(store);
        Click(w.Gear);
        Check(Colors().SequenceEqual(expected) && w.Hex.Text=="#29625E","Palette and selection survive restart");
        Check(w.AccentHex.Text=="#FFBB93" && w.AccentSwatches.Children.OfType<Button>().Any(b=>b.Tag as string=="#FFBB93"),
            "Accent and custom swatch survive restart");
        Click(w.ColorMode);
        Edit("#445566");
        Check(Colors()[1]=="#445566","Next slot survives restart");
        w.Glass.Value=46;
        Click(w.ResetLook);
        Check(Colors().SequenceEqual(initial) && w.Hex.Text==initial[0] && w.Glass.Value==0,"Restore original palette, background and opacity");
        Check(w.AccentHex.Text=="#68DED0","Reset restores original dark accent");
        Theme();
        Check(w.AccentHex.Text=="#7442AA","Reset leaves light accent intact");
        Check(Colors()[0]=="#A1B2C3","Reset leaves other theme intact");
        w.Close();
        store.Save(new Settings { DarkMode=true,AutoUpdate=false, DarkBackgroundColor="#123456",
            DarkPalette=new(){ Colors=["#123456","#10352F","#162B51","#32234B","#421F30","#422F21"],Next=1 },
            DarkAccents=new(){ Colors=["#68DED0","#FFB28B","#91C9FF","#C7ACFF","#FFA2B6","#F4D489"] } });
        w=new MainWindow(store);
        Check(w.Hex.Text=="#123456" && Colors()[1]=="#10352F" && ((Button)w.AccentSwatches.Children[1]).Tag as string=="#FFBC91",
            "Upgrade refreshes stock colors and preserves a customized palette and selection");
        w.Close();
        foreach (var accent in new[]{"#86DFFF","#DDAA77"})
        {
            store.Save(new Settings { DarkMode=true,AutoUpdate=false,DarkBackgroundColor="#142D45",DarkAccentColor=accent,
                DarkPalette=new(){ Colors=["#252423","#3C2636","#142D45","#421F3B","#292053","#123438"] } });
            w=new MainWindow(store);
            Check(w.Hex.Text==(accent=="#86DFFF" ? "#101923" : "#142D45") && w.AccentHex.Text==accent,
                "Only an exact previous dark preset changes its base for "+accent);
            w.Close();
        }
        app.Shutdown();
    }

    static void CapturePresets(MainWindow w,string file)
    {
        var size=w.CanvasRoot.RenderSize;
        var width=(int)Math.Ceiling(size.Width)+16;
        var height=(int)Math.Ceiling(size.Height)+16;
        var frame=new RenderTargetBitmap(width*3,height*2,96,96,PixelFormats.Pbgra32);
        for (int i=0;i<6;i++)
        {
            var choice=(RadioButton)w.ColorPresets.Children[i];
            choice.RaiseEvent(new RoutedEventArgs(RadioButton.ClickEvent));
            Pump(320);
            Check(choice.IsChecked==true && ((SolidColorBrush)w.Play.Background).Color==((SolidColorBrush)choice.BorderBrush).Color &&
                ((SolidColorBrush)w.CanvasRoot.Background).Color==((SolidColorBrush)choice.Background).Color,
                $"{file} {i+1} matches both swatches");
            var visual=new DrawingVisual();
            using (var ctx=visual.RenderOpen())
                ctx.DrawRectangle(new VisualBrush(w.CanvasRoot),null,new Rect(new Point(i%3*width+8,i/3*height+8),size));
            frame.Render(visual);
        }
        using var output=File.Create(file+".png");
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(frame));
        encoder.Save(output);
    }

    static void SaveControl(FrameworkElement control,string file,Brush background,int scale=2)
    {
        // Render popup roots directly so the shadow doesn't shift their content in a VisualBrush.
        bool popupRoot=control is ContextMenu || control.Parent is System.Windows.Controls.Primitives.Popup;
        var bounds=new Rect(control.RenderSize);
        var frame=new RenderTargetBitmap((int)Math.Ceiling(bounds.Width*scale),(int)Math.Ceiling(bounds.Height*scale),
            96*scale,96*scale,PixelFormats.Pbgra32);
        var surface=new DrawingVisual();
        using (var ctx=surface.RenderOpen())
        {
            ctx.DrawRectangle(background,null,bounds);
            if (!popupRoot)
                ctx.DrawRectangle(new VisualBrush(control) {Stretch=Stretch.None},null,bounds);
        }
        frame.Render(surface);
        if (popupRoot) frame.Render(control);
        using var output=File.Create(file+".png");
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(frame));
        encoder.Save(output);
    }

    static void CheckSortMenu(ContextMenu menu,string file)
    {
        Pump(240);
        Check(menu.IsOpen && menu.IsVisible,"Popup stays open after previous menu closes");
        var surface=(Border)menu.Template.FindName("Surface",menu);
        Check(surface.Background is SolidColorBrush {Color.A:255} && surface.CornerRadius.TopLeft==11,"Opaque rounded sort panel");
        var rows=menu.Items.OfType<MenuItem>().ToList();
        int expectedChecks=menu.Items.OfType<Separator>().Any() ? 2 : 1;
        Check(rows.Count(i=>i.IsChecked)==expectedChecks && rows.All(i=>i.ActualHeight>=33 && i.FontSize==14 &&
            ((UIElement)i.Template.FindName("Check",i)).IsVisible==i.IsChecked),"Only current field and direction show a check");
        Check(rows.All(i=>i.Foreground is SolidColorBrush b && b.Color==((SolidColorBrush)menu.FindResource(i.IsChecked?"Dark":"Ink")).Color),
            "Menu palette follows active theme");
        SaveControl(menu,file,(Brush)menu.FindResource("PopupSurface"),1);
    }

    static void CheckTransport(MainWindow w)
    {
        var bar=w.TransportBar;
        var face=new SolidColorBrush(Color.FromRgb(16,29,41));
        SaveControl(bar,"Controls",face);
        // Exercise the actual WPF pressed trigger without sending a playback command.
        var pressed=typeof(Button).GetProperty("IsPressed")!;
        foreach(var button in bar.Children.OfType<Button>())
        {
            var inset=(Border)button.Template.FindName("Inset",button);
            var lift=(Border)button.Template.FindName("Lift",button);
            var icon=(FrameworkElement)button.Content;
            var before=icon.TranslatePoint(new Point(),bar);
            pressed.SetValue(button,true);
            Pump(110);
            Check(inset.Opacity>.95 && lift.Opacity<.05 && before==icon.TranslatePoint(new Point(),bar),
                button.Name+" pressed depth without icon shift");
            if(button==w.Play) SaveControl(bar,"ControlsPressed",face);
            pressed.SetValue(button,false);
            Pump(220);
            Check(inset.Opacity<.05 && lift.Opacity>.95,button.Name+" release returns to raised state");
        }
    }

    // Record effective WPF values after template expansion and inheritance.
    static void Typography(Visual root, string name)
    {
        var lines = new SortedSet<string>(StringComparer.Ordinal);
        void Visit(DependencyObject node)
        {
            if (node is UIElement {Visibility: not Visibility.Visible}) return;
            if (node is TextBlock or TextBox or PasswordBox)
            {
                string text = node is TextBlock t ? t.Text : ((FrameworkElement)node).Name;
                lines.Add(string.Join("|",text,node.GetValue(TextElement.FontFamilyProperty),
                    node.GetValue(TextElement.FontSizeProperty),node.GetValue(TextElement.FontWeightProperty),
                    node.GetValue(TextBlock.LineHeightProperty),node.GetValue(TextElement.FontStretchProperty),
                    node.GetValue(System.Windows.Documents.Typography.KerningProperty)));
            }
            for (int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++) Visit(VisualTreeHelper.GetChild(node,i));
        }
        Visit(root);
        File.WriteAllLines(name+".type.txt",lines);
    }

    static void SwitchFrames(EclipseSwitch orbit)
    {
        // Sample the same WPF control and easing curve, without capturing the user's desktop.
        var animation=new GifBitmapEncoder();
        for (int i=0;i<=32;i++)
        {
            orbit.Move((1-Math.Cos(i*Math.PI/16))/2,TimeSpan.Zero);
            orbit.UpdateLayout();
            var frame=new RenderTargetBitmap(248,120,384,384,PixelFormats.Pbgra32);
            var background=new DrawingVisual();
            using (var dc=background.RenderOpen())
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(16,29,41)),null,new Rect(0,0,62,30));
            frame.Render(background);
            frame.Render(orbit);
            animation.Frames.Add(BitmapFrame.Create(frame));
        }
        // WPF writes zero delays. Set the graphic control blocks on our own 248x120 frames.
        using var encoded=new MemoryStream();
        animation.Save(encoded);
        var gif=encoded.ToArray();
        ReadOnlySpan<byte> frameStart=[0x21,0xf9,4,1,0,0,255,0,0x2c,0,0,0,0,248,0,120,0];
        int index=0;
        for(int i=13;i<=gif.Length-frameStart.Length;i++)
        {
            if (!gif.AsSpan(i).StartsWith(frameStart)) continue;
            gif[i+4]=(byte)(index%16==0 ? 68 : (index%2==0 ? 3 : 2));
            index++;
        }
        if(index==animation.Frames.Count && (gif[10]&128)==0)
        {
            using var preview=File.Create("Eclipse.gif");
            preview.Write(gif,0,13);
            preview.Write(new byte[]{0x21,255,11});
            preview.Write("NETSCAPE2.0"u8);
            preview.Write(new byte[]{3,1,0,0,0});
            preview.Write(gif,13,gif.Length-13);
        }
        else File.WriteAllBytes("Eclipse.gif",gif);
        var strip=new DrawingVisual();
        using (var ctx=strip.RenderOpen())
        {
            double old=orbit.Phase;
            for(int i=0;i<=4;i++)
            {
                orbit.Move(i/4d,TimeSpan.Zero);
                orbit.UpdateLayout();
                var sample=new RenderTargetBitmap(186,90,288,288,PixelFormats.Pbgra32);
                sample.Render(orbit);
                ctx.DrawImage(sample,new Rect(8+72*i,6,62,30));
            }
            orbit.Move(old,TimeSpan.Zero);
        }
        var result=new RenderTargetBitmap(1098,126,288,288,PixelFormats.Pbgra32);
        result.Render(strip);
        using var stream=File.Create("Eclipse.png");
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(result));
        encoder.Save(stream);
        Check(orbit.Phase==0 && stream.Length>2000,"Eclipse vector frames and sun restored");
    }

    static void Pump(int ms)
    {
        var frame=new DispatcherFrame();
        var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(ms)};
        timer.Tick+=(_,_)=>{timer.Stop();frame.Continue=false;};
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    static void MeasureTheme(MainWindow w)
    {
        var process=Process.GetCurrentProcess();
        void Sample(string label, int count, Action step)
        {
            var cpu=process.TotalProcessorTime;
            var elapsed=Stopwatch.StartNew();
            for (int i=0;i<count;i++)
            {
                step();
                Pump(500);
            }
            process.Refresh();
            Console.WriteLine($"PROFILE {label} wall={elapsed.ElapsedMilliseconds}ms cpu={(process.TotalProcessorTime-cpu).TotalMilliseconds:F0}ms private={process.PrivateMemorySize64/1048576.0:F1}MiB");
        }
        Sample("idle",4,()=>{});
        Sample("switch x4",4,()=>{
            w.Night.IsChecked=!w.Night.IsChecked;
            w.Night.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        });
        Sample("settled",4,()=>{});
        Sample("idle after settling",4,()=>{});
    }
}

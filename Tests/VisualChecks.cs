using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Media.Imaging;
using Lilt;

static partial class Program
{
    static void PaletteTests(LocalStore store)
    {
        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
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
        Check(initial.Length==6 && initial[0]=="#0C1925","Dark defaults");
        Click(w.ColorPreview);
        w.Hex.Text="123456";
        w.Hex.Text="400080";
        Check(Colors().SequenceEqual(initial),"No slots consumed during live preview");
        Blank();
        Check(w.Appearance.Visibility==Visibility.Visible && w.Hex.Visibility==Visibility.Collapsed &&
            w.ColorPreview.Visibility==Visibility.Visible && w.Hex.Text=="#400080","Blank area exits only the code editor");
        Check(Colors()[0]=="#400080" && Colors().Skip(1).SequenceEqual(initial.Skip(1)),"One new color replaces one slot");
        Check(PressSurface(w.AppearanceCard) && w.Appearance.Visibility==Visibility.Collapsed &&
            store.Load().DarkBackgroundColor=="#400080","Second blank click saves and closes the entire panel");
        Click(w.Gear);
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
        Edit("#A1B2C3");
        Theme();
        Click(w.Gear);
        var expected=Colors();
        w.Close();
        w=new MainWindow(store);
        Click(w.Gear);
        Check(Colors().SequenceEqual(expected) && w.Hex.Text=="#29625E","Palette and selection survive restart");
        Edit("#445566");
        Check(Colors()[1]=="#445566","Next slot survives restart");
        w.Glass.Value=46;
        Click(w.ResetLook);
        Check(Colors().SequenceEqual(initial) && w.Hex.Text==initial[0] && w.Glass.Value==0,"Restore original palette, background and opacity");
        Theme();
        Check(Colors()[0]=="#A1B2C3","Reset leaves other theme intact");
        w.Close();
        app.Shutdown();
    }

    static void SaveControl(FrameworkElement control,string file,Brush background,int scale=2)
    {
        var bounds=new Rect(control.RenderSize);
        var frame=new RenderTargetBitmap((int)Math.Ceiling(bounds.Width*scale),(int)Math.Ceiling(bounds.Height*scale),
            96*scale,96*scale,PixelFormats.Pbgra32);
        var surface=new DrawingVisual();
        using (var ctx=surface.RenderOpen())
        {
            ctx.DrawRectangle(background,null,bounds);
            if (control is not ContextMenu)
                ctx.DrawRectangle(new VisualBrush(control) {Stretch=Stretch.None},null,bounds);
        }
        frame.Render(surface);
        if (control is ContextMenu) frame.Render(control);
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

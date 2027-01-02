using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Lilt;

public partial class MainWindow
{
    CancellationTokenSource? meterStop;
    int meterProcess;

    void UpdateWaves()
    {
        bool motion=!closed && WindowState!=WindowState.Minimized &&
            SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
        bool playing=state?.Playing==true;
        int pid=playing && motion && LocalVolume && (TitleWave.IsVisible || MicroWave.IsVisible)
            ? soloist.ProcessId : 0;
        bool changed=pid!=meterProcess;
        if (changed)
        {
            meterStop?.Cancel();
            meterStop?.Dispose();
            meterStop=null;
            meterProcess=pid;
            if (pid!=0)
            {
                meterStop=new();
                var token=meterStop.Token;
                Task Report(float? peak) => Dispatcher.InvokeAsync(()=>{
                    if (token.IsCancellationRequested) return;
                    var wave=MicroWave.IsVisible ? MicroWave : TitleWave;
                    wave.Follow(peak);
                },DispatcherPriority.Render,token).Task;
                _=Task.Run(()=>SessionMeter.Watch(pid,Report,token),token);
            }
        }
        TitleWave.Update(playing,motion,changed);
        MicroWave.Update(playing,motion,changed);
    }

    void WindowSurfaceChanged(object sender,SizeChangedEventArgs e) => UpdateSilhouette();

    void UpdateSilhouette()
    {
        bool square=WindowState==WindowState.Maximized;
        CanvasRoot.Clip=square ? null : new RectangleGeometry(new Rect(CanvasRoot.RenderSize),12,12);
    }
}

// Animate the strokes inside a fixed box so song text and caption buttons never move.
public sealed class PlaybackWave : FrameworkElement
{
    public static readonly DependencyProperty StrokeProperty=System.Windows.Shapes.Shape.StrokeProperty.AddOwner(
        typeof(PlaybackWave),new FrameworkPropertyMetadata(null,FrameworkPropertyMetadataOptions.AffectsRender));
    public Brush Stroke { get=>(Brush)GetValue(StrokeProperty); set=>SetValue(StrokeProperty,value); }

    readonly ScaleTransform[] bars=[new(),new(),new(),new()];
    readonly DispatcherTimer signalCheck=new(DispatcherPriority.Render) { Interval=TimeSpan.FromMilliseconds(200) };
    bool running,live;
    double reference,average;
    float? lastPeak;
    long lastChange;

    public PlaybackWave()
    {
        // A session may stay active even when its peak meter stops updating.
        signalCheck.Tick+=(_,_)=>{
            if (Environment.TickCount64-lastChange<600) return;
            AnimatePlayback();
        };
    }

    internal void Update(bool playing,bool motion,bool reset=false)
    {
        if (!motion || !IsVisible)
        {
            signalCheck.Stop();
            lastPeak=null;
            foreach (var bar in bars)
            {
                if (bar.HasAnimatedProperties) bar.BeginAnimation(ScaleTransform.ScaleYProperty,null);
                bar.ScaleY=1;
            }
            running=live=false;
            return;
        }
        if (running==playing && !reset) return;
        lastPeak=null;
        running=playing;
        AnimatePlayback();
    }

    void AnimatePlayback()
    {
        signalCheck.Stop();
        live=false;
        // Independent periods keep the logo moving across playback refreshes.
        Move(bars[0],230,2.35,1.65);
        Move(bars[1],285,.38,.64);
        Move(bars[2],195,1.55,1.23);
        Move(bars[3],255,.42,.72);
    }

    internal void Follow(float? peak)
    {
        if (!running || !IsVisible) return;
        if (peak is not float sample || !float.IsFinite(sample))
        {
            lastPeak=null;
            if (live) AnimatePlayback();
            return;
        }
        // Ignore tiny fluctuations while on fallback. A fresh transient takes
        // over immediately, without waiting for another playback state update.
        if (lastPeak==null || Math.Abs(sample-lastPeak.Value)>Math.Max(.0001,sample*.025))
        {
            lastPeak=sample;
            lastChange=Environment.TickCount64;
        }
        else if (!live) return;
        if (!live)
        {
            live=true;
            signalCheck.Start();
            reference=average=0;
            foreach (var bar in bars)
            {
                double current=bar.ScaleY;
                bar.BeginAnimation(ScaleTransform.ScaleYProperty,null);
                bar.ScaleY=current;
            }
        }
        // Normalize against recent peaks, then emphasize attacks above the local
        // average. These are different response times, not frequency bands.
        double level=sample<.0001 ? 0 : sample;
        reference=Math.Max(.0005,Math.Max(level,reference*.98));
        double power=level/reference;
        double hit=Math.Clamp((power-average)*2.8,0,1);
        average+=(power-average)*.12;
        if (average<.001) average=0;
        void Track(int i,double target,double attack,double release)
        {
            var bar=bars[i];
            double delta=target-bar.ScaleY;
            bar.ScaleY=Math.Abs(delta)<.002 ? target : bar.ScaleY+delta*(delta>0 ? attack : release);
        }
        Track(0,.52+1.1*power+.73*hit,.92,.30);
        Track(1,.22+.78*power,.72,.24);
        Track(2,.36+.55*power+.64*hit,.95,.38);
        Track(3,.26+.43*average+.31*power,.54,.20);
    }

    void Move(ScaleTransform bar,int beat,double peak,double echo)
    {
        var animation=new DoubleAnimationUsingKeyFrames { FillBehavior=FillBehavior.Stop };
        void Key(int ms,double value) => animation.KeyFrames.Add(new EasingDoubleKeyFrame(
            value,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)),new SineEase { EasingMode=EasingMode.EaseInOut }));
        // A quick resume can interrupt the return to the resting shape.
        double start=bar.ScaleY;
        bar.ScaleY=1;
        Key(0,start);
        if (running)
        {
            Key(beat,peak);
            Key(beat*2,1);
            Key(beat*3,echo);
            Key(beat*4,start);
            animation.RepeatBehavior=RepeatBehavior.Forever;
        }
        else Key(180,1);
        Timeline.SetDesiredFrameRate(animation,30);
        bar.BeginAnimation(ScaleTransform.ScaleYProperty,animation);
    }

    protected override void OnRender(DrawingContext dc)
    {
        bool small=ActualHeight<20;
        var pen=new Pen(Stroke,small ? 2 : 3.4) { StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round };
        void Line(int i,double top,double bottom)
        {
            double x=2+i*(small ? 4 : 6);
            bars[i].CenterY=(top+bottom)/2;
            dc.DrawGeometry(null,pen,new LineGeometry(new Point(x,top),new Point(x,bottom),bars[i]));
        }
        if (small) { Line(0,5,9); Line(1,2,12); Line(2,4,10); Line(3,1,8); }
        else { Line(0,10,16); Line(1,3,22); Line(2,7,18); Line(3,1,14); }
    }
}

// Draw only the surface. Applying a bitmap effect to the whole pane also
// rasterizes its text, scrolling lists and the moving playback indicator.
public sealed class GlassPane : Border
{
    internal ImageBrush? CaptionLight { get; set; }
    bool darkGlass;
    internal void SetDarkGlass(bool dark)
    {
        if (darkGlass==dark) return;
        darkGlass=dark;
        InvalidateVisual();
    }

    // Blur the colored light once at a fixed resolution. Resizing, scrolling
    // and changing transparency only scale or blend the frozen texture.
    public static ImageBrush FrostedLight { get; }=CreateLight();
    public static ImageBrush NeutralLight { get; }=CreateNeutralLight();
    static ImageBrush CreateNeutralLight()
    {
        var grey=new FormatConvertedBitmap((BitmapSource)FrostedLight.ImageSource,PixelFormats.Gray8,null,0);
        var brush=new ImageBrush(grey);
        brush.Freeze();
        return brush;
    }
    static ImageBrush CreateLight()
    {
        var light=new DrawingVisual { Effect=new BlurEffect { Radius=36, KernelType=KernelType.Gaussian } };
        using (var dc=light.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(77,176,180),Color.FromRgb(88,133,191),30),
                null,new Rect(-40,-40,400,290));
            void Glow(byte r,byte g,byte b,double x,double y,double rx,double ry) =>
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(r,g,b)),null,new Point(x,y),rx,ry);
            Glow(65,208,183,26,27,72,62);
            Glow(173,169,236,279,38,79,88);
            Glow(191,242,246,111,72,59,40);
            Glow(64,147,207,61,195,86,77);
            Glow(73,202,194,294,192,85,58);
            Glow(161,210,241,193,171,42,50);
        }
        var bitmap=new RenderTargetBitmap(320,210,96,96,PixelFormats.Pbgra32);
        bitmap.Render(light);
        var brush=new ImageBrush(bitmap);
        brush.Freeze();
        return brush;
    }

    static readonly LinearGradientBrush CaptionReflection=new()
    {
        StartPoint=new Point(0,0),EndPoint=new Point(1,.12),
        GradientStops={
            new(Color.FromArgb(34,230,255,252),0),
            new(Color.FromArgb(3,245,255,255),.19),
            new(Color.FromArgb(38,245,255,255),.33),
            new(Color.FromArgb(6,245,255,255),.40),
            new(Color.FromArgb(0,245,255,255),.60),
            new(Color.FromArgb(29,235,249,255),.76),
            new(Color.FromArgb(4,235,249,255),.89)
        }
    };
    static readonly Pen CaptionEdge=new(new LinearGradientBrush(
        Color.FromArgb(0,219,248,255),Color.FromArgb(108,219,248,255),90),1);
    static readonly LinearGradientBrush Reflection=new()
    {
        StartPoint=new Point(0,0),EndPoint=new Point(1,.48),
        GradientStops={
            new(Color.FromArgb(53,231,255,254),0),
            new(Color.FromArgb(14,244,255,255),.25),
            new(Color.FromArgb(27,244,255,255),.36),
            new(Color.FromArgb(3,244,255,255),.49),
            new(Color.FromArgb(0,244,255,255),.7),
            new(Color.FromArgb(30,203,229,255),1)
        }
    };
    static readonly Pen Edge=new(new LinearGradientBrush {
        StartPoint=new Point(0,0),EndPoint=new Point(.12,1),
        GradientStops={
            new(Color.FromArgb(198,255,255,255),0),
            new(Color.FromArgb(94,238,254,255),.26),
            new(Color.FromArgb(38,209,236,255),.73),
            new(Color.FromArgb(80,231,249,255),1)
        }
    },1);
    // Concentric strokes leave the pane interior transparent. A darker lower
    // edge gives the shadow direction without gaps between strokes at high DPI.
    static readonly Pen[] Shadow=new byte[]{106,87,65,45,29,16,8,3}
        .Select(alpha=>new Pen(new LinearGradientBrush(
            Color.FromArgb((byte)(alpha/8),2,14,34),Color.FromArgb(alpha,2,14,34),90),1)).ToArray();

    static GlassPane()
    {
        CaptionReflection.Freeze();
        CaptionEdge.Freeze();
        Reflection.Freeze();
        Edge.Freeze();
        foreach (var pen in Shadow) pen.Freeze();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (SystemParameters.HighContrast || ActualWidth<2 || ActualHeight<2)
        {
            base.OnRender(dc);
            return;
        }
        var bounds=new Rect(RenderSize);
        var corners=CornerRadius;
        double radius=Math.Max(corners.TopLeft,corners.TopRight);
        // Maximized panes have a square edge flush with the window.
        bool squareEdge=corners!=new CornerRadius(radius);
        if (squareEdge)
        {
            double left=corners.TopLeft==0 ? 0 : Shadow.Length;
            double right=corners.TopRight==0 ? 0 : Shadow.Length;
            double bottom=corners.BottomLeft==0 && corners.BottomRight==0 ? 0 : Shadow.Length;
            var clip=new Rect(-left,-Shadow.Length,ActualWidth+left+right,ActualHeight+Shadow.Length+bottom);
            if (left==0) { bounds.X-=radius; bounds.Width+=radius; }
            if (right==0) bounds.Width+=radius;
            if (bottom==0) bounds.Height+=radius;
            dc.PushClip(new RectangleGeometry(clip));
        }
        for (int i=0;i<Shadow.Length;i++)
        {
            var outline=bounds;
            double spread=i+.5;
            outline.Inflate(spread,spread);
            dc.DrawRoundedRectangle(null,Shadow[i],outline,radius+spread,radius+spread);
        }
        base.OnRender(dc);
        // The opaque caption needs its own frost. Fade the rim out at the top
        // so it never forms a white line against the maximized window edge.
        if (darkGlass) dc.PushOpacity(.26);
        if (CaptionLight!=null)
        {
            dc.DrawRoundedRectangle(CaptionLight,null,bounds,radius,radius);
            dc.DrawRoundedRectangle(CaptionReflection,null,bounds,radius,radius);
        }
        bounds.Inflate(-.5,-.5);
        radius=Math.Max(0,radius-.5);
        if (CaptionLight!=null) dc.DrawRoundedRectangle(null,CaptionEdge,bounds,radius,radius);
        else dc.DrawRoundedRectangle(Reflection,Edge,bounds,radius,radius);
        if (darkGlass) dc.Pop();
        if (squareEdge) dc.Pop();
    }
}

public sealed class PlayingMarker : IMultiValueConverter
{
    public object Convert(object[] values,Type type,object parameter,CultureInfo culture) =>
        values is [string {Length:>0} id,string current] && id==current
            ? Visibility.Visible : Visibility.Collapsed;

    public object[] ConvertBack(object value,Type[] types,object parameter,CultureInfo culture) =>
        throw new NotSupportedException();
}

// Only the switch is redrawn during the eclipse. Phase is the sun's position, not elapsed time.
public sealed class EclipseSwitch : FrameworkElement
{
    public static readonly DependencyProperty PhaseProperty=DependencyProperty.Register(
        nameof(Phase),typeof(double),typeof(EclipseSwitch),
        new FrameworkPropertyMetadata(0d,FrameworkPropertyMetadataOptions.AffectsRender));
    public double Phase { get=>(double)GetValue(PhaseProperty); set=>SetValue(PhaseProperty,value); }

    internal void Move(double destination,TimeSpan duration)
    {
        double start=Phase;
        BeginAnimation(PhaseProperty,null);
        // WPF activates a new clock on the next render tick. Keep the sampled value until then.
        Phase=duration==TimeSpan.Zero ? destination : start;
        if (duration==TimeSpan.Zero) return;
        BeginAnimation(PhaseProperty,new DoubleAnimation(start,destination,duration) {
            EasingFunction=new SineEase {EasingMode=EasingMode.EaseInOut},FillBehavior=FillBehavior.HoldEnd
        });
    }

    protected override void OnRender(DrawingContext dc)
    {
        double p=Math.Clamp(Phase,0,1);
        Color Blend(Color a,Color b) => a+(b-a)*(float)p;
        var top=Blend(Color.FromRgb(88,159,177),Color.FromRgb(9,26,47));
        var bottom=Blend(Color.FromRgb(174,224,223),Color.FromRgb(38,74,96));
        var track=new LinearGradientBrush(top,bottom,90);
        if (ActualWidth<4 || ActualHeight<4) return;
        var area=new Rect(1.5,1.5,ActualWidth-3,ActualHeight-3);
        dc.DrawRoundedRectangle(track,new Pen(new SolidColorBrush(Color.FromArgb(75,86,145,157)),1),area,14,14);
        var center=new Point(15+(ActualWidth-30)*p,ActualHeight/2);
        var face=new SolidColorBrush(Blend(Color.FromRgb(255,232,156),Color.FromRgb(227,250,255)));
        if (p<.4)
        {
            dc.PushOpacity(1-p/.4);
            var ray=new Pen(Brushes.FloralWhite,1.25) { StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round };
            for (int i=0;i<8;i++)
            {
                var unit=new Vector(Math.Cos(i*Math.PI/4),Math.Sin(i*Math.PI/4));
                dc.DrawLine(ray,center+unit*9,center+unit*10.8);
            }
            dc.Pop();
        }
        else if (p>.6)
        {
            dc.PushOpacity((p-.6)/.4);
            dc.DrawEllipse(Brushes.Azure,null,new Point(14,11),1.1,1.1);
            dc.DrawEllipse(Brushes.Azure,null,new Point(22,18),.8,.8);
            dc.Pop();
        }

        double radius=7.2+2*p;
        var disc=new EllipseGeometry(center,radius,radius);
        // Offset the occluder past the centre, leaving a narrow rim before the crescent opens up.
        double offset=p<=.5 ? (1-2*p)*18 : -(p-.5)*10;
        var occluder=new EllipseGeometry(center+new Vector(offset,-Math.Abs(offset)*.56),radius-1.05,radius-1.05);
        dc.DrawGeometry(face,null,new CombinedGeometry(GeometryCombineMode.Exclude,disc,occluder));
        if (p>.12 && p<.88)
        {
            dc.PushOpacity(1-Math.Abs(p-.5)/.38);
            dc.PushClip(disc);
            dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(16,43,70)),null,occluder);
            dc.Pop();
            dc.Pop();
        }
    }
}

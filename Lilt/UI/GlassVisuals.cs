using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Lilt;

public partial class MainWindow
{
    void WindowSurfaceChanged(object sender,SizeChangedEventArgs e) => UpdateSilhouette();

    void UpdateSilhouette()
    {
        bool square=WindowState==WindowState.Maximized;
        CanvasRoot.Clip=square ? null : new RectangleGeometry(new Rect(CanvasRoot.RenderSize),12,12);
    }
}

// Draw only the surface. Applying a bitmap effect to the whole pane also
// rasterizes its text, scrolling lists and the moving playback indicator.
public sealed class GlassPane : Border
{
    static readonly LinearGradientBrush Reflection=new()
    {
        StartPoint=new Point(0,0),EndPoint=new Point(1,.65),
        GradientStops={
            new(Color.FromArgb(31,218,255,253),0),
            new(Color.FromArgb(8,245,255,255),.35),
            new(Color.FromArgb(0,245,255,255),.55),
            new(Color.FromArgb(16,177,205,255),1)
        }
    };
    static readonly Pen Edge=new(new LinearGradientBrush(
        Color.FromArgb(105,255,255,255),Color.FromArgb(24,214,238,255),90),1);
    // Concentric strokes leave the pane interior transparent. A darker lower
    // edge gives the shadow direction without gaps between strokes at high DPI.
    static readonly Pen[] Shadow=new byte[]{65,51,37,24,14,7,3}
        .Select(alpha=>new Pen(new LinearGradientBrush(
            Color.FromArgb((byte)(alpha/5),0,10,30),Color.FromArgb(alpha,0,10,30),90),1)).ToArray();

    static GlassPane()
    {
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
        bounds.Inflate(-.5,-.5);
        radius=Math.Max(0,radius-.5);
        dc.DrawRoundedRectangle(Reflection,Edge,bounds,radius,radius);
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

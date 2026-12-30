using System.Globalization;
using System.Windows;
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

using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Lilt;

public partial class MainWindow
{
    const string DefaultTint="#EFFAF9";
    const string DefaultNight="#0C1925";
    static string[] Defaults(bool dark) => dark
        ? [DefaultNight,"#10352F","#162B51","#32234B","#421F30","#422F21"]
        : [DefaultTint,"#89D7C3","#90BCE8","#C7ACE8","#F3B2AB","#F3D39A"];
    SwatchPalette Palette => settings.DarkMode ? settings.DarkPalette : settings.LightPalette;
    string? editStart;
    string Tint
    {
        get => settings.DarkMode ? settings.DarkBackgroundColor : settings.BackgroundColor;
        set { if (settings.DarkMode) settings.DarkBackgroundColor=value; else settings.BackgroundColor=value; }
    }
    static bool IsRgb(string code) => code is {Length:7} && code[0]=='#' && code.Skip(1).All(char.IsAsciiHexDigit);
    static Color Rgb(string code) => (Color)ColorConverter.ConvertFromString(code);

    static SwatchPalette LoadPalette(SwatchPalette? palette,bool dark,string tint)
    {
        var defaults=Defaults(dark);
        if (palette?.Colors==null || palette.Colors.Length!=defaults.Length ||
            palette.Colors.Any(code=>!IsRgb(code)) ||
            palette.Colors.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=defaults.Length)
            palette=new() { Colors=defaults };
        if (palette.Next<0 || palette.Next>=defaults.Length) palette.Next=0;
        RememberColor(palette,tint);
        return palette;
    }

    static void RememberColor(SwatchPalette palette,string code)
    {
        if (palette.Colors.Contains(code,StringComparer.OrdinalIgnoreCase)) return;
        palette.Colors[palette.Next]=code;
        palette.Next=(palette.Next+1)%palette.Colors.Length;
    }

    void InitializeAppearance()
    {
        if (!IsRgb(settings.BackgroundColor)) settings.BackgroundColor=DefaultTint;
        if (!IsRgb(settings.DarkBackgroundColor)) settings.DarkBackgroundColor=DefaultNight;
        settings.LightPalette=LoadPalette(settings.LightPalette,false,settings.BackgroundColor);
        settings.DarkPalette=LoadPalette(settings.DarkPalette,true,settings.DarkBackgroundColor);
        Night.IsChecked=settings.DarkMode;
        ApplyTheme();
        Glass.Value=settings.TransparencyPercent;
    }

    void ThemeChanged(object sender,RoutedEventArgs e)
    {
        FinishColorEdit();
        settings.DarkMode=Night.IsChecked==true;
        ApplyTheme();
    }

    bool applyingTheme;
    static readonly IEasingFunction Ease=new SineEase { EasingMode=EasingMode.EaseInOut };

    static SolidColorBrush Transition(Brush? current,Color target,TimeSpan duration)
    {
        var brush=new SolidColorBrush(target);
        if (duration>TimeSpan.Zero && current is SolidColorBrush from && from.Color!=target)
        {
            brush.Color=from.Color;
            var fade=new ColorAnimation(from.Color,target,duration) { EasingFunction=Ease,FillBehavior=FillBehavior.HoldEnd };
            Timeline.SetDesiredFrameRate(fade,30);
            brush.BeginAnimation(SolidColorBrush.ColorProperty,fade);
        }
        return brush;
    }

    void ApplyTheme()
    {
        bool dark=settings.DarkMode;
        string name=dark ? "Dark" : "Light";
        double destination=dark ? 1 : 0;
        bool animate=Night.IsVisible && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
        var duration=animate ? TimeSpan.FromMilliseconds(380*Math.Abs(destination-Orbit.Phase)) : TimeSpan.Zero;
        Orbit.Move(destination,duration);
        var next=new ResourceDictionary { Source=new Uri($"/Lilt;component/UI/{name}.xaml",UriKind.Relative) };
        if (duration>TimeSpan.Zero)
        {
            var transitionColors=new ResourceDictionary();
            foreach (object key in next.Keys)
            {
                var target=(SolidColorBrush)next[key];
                transitionColors[key]=Transition(TryFindResource(key) as Brush,target.Color,duration);
            }
            next=transitionColors;
        }
        Resources.MergedDictionaries[1]=next;
        string logo=dark ? "White" : "Black";
        Attribution.Source=new BitmapImage(new Uri($"pack://application:,,,/Lilt;component/UI/Spotify_Full_Logo_RGB_{logo}.png"));
        ShowMode();
        if (Swatches.Children.Count==0)
        {
            for (int i=0;i<Palette.Colors.Length;i++)
            {
                var chip=new Ellipse { Width=26,Height=26,StrokeThickness=1 };
                var b=new Button { Content=chip,Padding=new Thickness(0),Height=36 };
                b.Click+=(_,_)=>SelectColor((string)b.Tag);
                Swatches.Children.Add(b);
            }
            var custom=new Button { Content="＋",ToolTip="自訂顏色",Padding=new Thickness(0),FontSize=19 };
            custom.Click+=PickColor;
            Swatches.Children.Add(custom);
        }
        applyingTheme=true;
        try { Hex.Text=Tint; }
        finally { applyingTheme=false; }
        ApplyGlass(duration);
    }

    void WindowShortcut(object sender,KeyEventArgs e)
    {
        if (e.Key==Key.Escape)
        {
            if (AppearanceOpen) HideAppearance();
            else if (MiniOverlay.IsVisible) CloseMiniPanel();
            else if (Back.IsVisible && Back.IsEnabled && !busy) GoBack(sender,e);
            else return;
            e.Handled=true;
            return;
        }
        if (Keyboard.Modifiers!=ModifierKeys.Control || e.Key!=Key.OemComma) return;
        ToggleAppearance(sender,e);
        e.Handled=true;
    }

    bool choosingColor;
    bool AppearanceOpen => Appearance.Visibility==Visibility.Visible || SideSettings.IsOpen;
    void CloseSideSettings()
    {
        if (SideSettings.IsOpen && !closed) HideAppearance();
    }
    // Keep the card attached while the compact popup opens and closes. WPF
    // can finish closing its native popup after the next layout pass.
    void SetAppearanceHost(bool compact)
    {
        if (compact)
        {
            Appearance.Children.Remove(AppearanceCard);
            AppearanceCard.Margin=default;
            SideHost.Child=AppearanceCard;
        }
        else
        {
            SideHost.Child=null;
            AppearanceCard.Margin=new Thickness(0,5,145,0);
            Appearance.Children.Add(AppearanceCard);
        }
    }

    void ToggleAppearance(object sender,RoutedEventArgs e)
    {
        if (AppearanceOpen) { HideAppearance(); return; }
        CloseMiniPanel();
        if (mini)
        {
            if (!IsActive) Activate();
            SideSettings.VerticalOffset=Math.Max(0,(CanvasRoot.ActualHeight-328)/2);
            SideSettings.IsOpen=true;
            Fade(SideHost);
        }
        else
        {
            Appearance.Visibility=Visibility.Visible;
            Fade(Appearance);
        }
        Swatches.Children[0].Focus();
    }
    void HideAppearance()
    {
        FinishColorEdit();
        SideSettings.IsOpen=false;
        Appearance.Visibility=Visibility.Collapsed;
        if (micro) MicroSwitch.Focus();
        else Gear.Focus();
        try { store.Save(settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { MessageBox.Show(this,"無法儲存外觀設定。","Lilt"); }
    }
    void AppearanceMouseDown(object sender,MouseButtonEventArgs e)
    {
        if (!AppearanceOpen || e.ChangedButton!=MouseButton.Left || e.Handled) return;
        if (SideSettings.IsOpen && sender==CanvasRoot && !SideHost.IsMouseOver && !Gear.IsMouseOver)
        {
            HideAppearance();
            return;
        }
        for (var node=e.OriginalSource as DependencyObject; node!=null && node!=CanvasRoot;
             node=node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
        {
            if (node==Hex || node is ButtonBase or Slider) return;
            if (node==AppearanceCard && editStart!=null)
            {
                FinishColorEdit();
                e.Handled=true;
                return;
            }
        }
        e.Handled=true;
        HideAppearance();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // WindowChrome routes the draggable caption through Windows instead of WPF mouse events.
        HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(CaptionMouseDown);
    }
    IntPtr CaptionMouseDown(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam,ref bool handled)
    {
        const int WM_NCLBUTTONDOWN=0x00A1, HTCAPTION=2;
        if (message==WM_NCLBUTTONDOWN && wParam==HTCAPTION)
        {
            if (AppearanceOpen) HideAppearance();
            CloseMiniPanel();
        }
        return IntPtr.Zero;
    }
    void AppearanceKey(object sender,KeyEventArgs e)
    {
        if (e.Key==Key.Escape || (e.Key==Key.Enter && Hex.IsKeyboardFocused))
        {
            e.Handled=true;
            HideAppearance();
        }
    }
    void ResetAppearance(object sender,RoutedEventArgs e)
    {
        FinishColorEdit();
        Palette.Colors=Defaults(settings.DarkMode);
        Palette.Next=0;
        SelectColor(Palette.Colors[0]);
        Glass.Value=0;
    }
    void SelectColor(string code)
    {
        RememberColor(Palette,code);
        if (Hex.Text==code) ApplyGlass();
        else Hex.Text=code;
    }
    void EditColor(object sender,RoutedEventArgs e)
    {
        editStart=Tint;
        ColorPreview.Visibility=Visibility.Collapsed;
        Hex.Visibility=Visibility.Visible;
        Hex.Focus();
        Hex.SelectAll();
    }
    void FinishColorEdit()
    {
        if (editStart is not { } original) return;
        editStart=null;
        var code=NormalizedCode() ?? original;
        SelectColor(code);
        ColorPreview.Visibility=Visibility.Visible;
        Hex.Visibility=Visibility.Collapsed;
    }
    void NormalizeFields(object sender,KeyboardFocusChangedEventArgs e) => FinishColorEdit();
    string? NormalizedCode()
    {
        string code=Hex.Text.Trim().ToUpperInvariant();
        if (code.Length==6) code="#"+code;
        return IsRgb(code) ? code : null;
    }
    void ColorChanged(object sender,TextChangedEventArgs e)
    {
        if (applyingTheme || NormalizedCode() is not { } code) return;
        Tint=code;
        ApplyGlass();
    }
    void GlassChanged(object sender,RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return;
        settings.TransparencyPercent=(int)Math.Round(e.NewValue);
        ApplyGlass();
    }

    // Derive opaque list colors so a bright desktop behind the window cannot wash out the text.
    internal static (Color Hover,Color Selected,Color Accent) RowColors(Color tint,bool dark)
    {
        int min=Math.Min(tint.R,Math.Min(tint.G,tint.B));
        int range=Math.Max(tint.R,Math.Max(tint.G,tint.B))-min;
        byte Channel(byte c)=>(byte)((c-min)*255/Math.Max(1,range));
        var hue=range<8 ? Color.FromRgb(96,133,148) :
            Color.FromRgb(Channel(tint.R),Channel(tint.G),Channel(tint.B));
        static Color Blend(Color a,Color b,double amount)
        {
            byte Mix(byte x,byte y)=>(byte)Math.Round(x+(y-x)*amount);
            return Color.FromRgb(Mix(a.R,b.R),Mix(a.G,b.G),Mix(a.B,b.B));
        }
        var accent=dark ? Blend(hue,Colors.White,.65) : Blend(hue,Color.FromRgb(14,29,46),.77);
        var baseColor=Blend(dark ? Color.FromRgb(27,47,64) : Colors.White,tint,.33);
        var hover=Blend(baseColor,dark ? Colors.White : Color.FromRgb(42,57,72),dark ? .075 : .055);
        var selected=Blend(baseColor,accent,dark ? .18 : .16);
        return (hover,selected,accent);
    }

    void ApplyGlass(TimeSpan duration=default)
    {
        var color=Rgb(Tint);
        ColorSample.Background=Transition(ColorSample.Background,color,duration);
        int percent=SystemParameters.HighContrast ? 0 : settings.TransparencyPercent;
        GlassLabel.Text=SystemParameters.HighContrast ? "系統實色" : $"{percent}%";
        // InputSurface stays inside the rounded clip even when the user's tint reaches zero alpha.
        byte alpha=(byte)Math.Round((100-percent)*255d/100);
        CanvasRoot.Background=Transition(CanvasRoot.Background,Color.FromArgb(alpha,color.R,color.G,color.B),duration);
        // Let custom tints dominate and fade the light with the backdrop, down to clear glass.
        bool dark=settings.DarkMode;
        bool neutral=Tint.Equals(dark ? DefaultNight : DefaultTint,StringComparison.OrdinalIgnoreCase);
        double light=neutral ? (dark ? .19 : .78) : (dark ? .10 : .27);
        DoubleAnimation? FadeLight(double from,double to) =>
            duration>TimeSpan.Zero && from!=to ? new DoubleAnimation(from,to,duration)
                { EasingFunction=Ease,FillBehavior=FillBehavior.Stop } : null;
        double backdrop=SystemParameters.HighContrast ? 0 : light*(100-percent)/100;
        var fade=FadeLight(GlassLight.Opacity,backdrop);
        GlassLight.Opacity=backdrop;
        GlassLight.BeginAnimation(OpacityProperty,fade);
        // Share the cached pixels but keep the caption visible at 100% transparency.
        var caption=TitleTint.CaptionLight??=new ImageBrush(GlassPane.FrostedLight.ImageSource) {
            Viewbox=new Rect(0,.12,1,.31)
        };
        double strength=neutral ? (dark ? .17 : .35) : (dark ? .09 : .20);
        var captionFade=FadeLight(caption.Opacity,strength);
        caption.Opacity=strength;
        caption.BeginAnimation(Brush.OpacityProperty,captionFade);
        Color paper=dark ? Rgb("#142943") : Colors.White;
        Color surface(double tint,byte opacity)
        {
            if (SystemParameters.HighContrast) return paper;
            byte Tone(byte x,byte y) => (byte)Math.Round(x+(y-x)*tint);
            return Color.FromArgb(opacity,Tone(paper.R,color.R),Tone(paper.G,color.G),Tone(paper.B,color.B));
        }
        TitleTint.Background=Transition(TitleTint.Background,surface(.17,255),duration);
        // The caption stays opaque. Increase coverage over a visible desktop for legibility.
        byte coverage=(byte)Math.Round(218-(neutral ? 56 : 15)*(1-percent/100d));
        LibraryTint.Background=SongPane.Background=ControlPane.Background=
            Transition(SongPane.Background,surface(.17,coverage),duration);
        Setup.Background=Transition(Setup.Background,surface(.05,214),duration);
        var rows=RowColors(color,settings.DarkMode);
        void RowBrush(string key,Color target,string fallback)
        {
            Resources[key]=SystemParameters.HighContrast ? FindResource(fallback) :
                Transition(TryFindResource(key) as Brush,target,duration);
        }
        RowBrush("RowHover",rows.Hover,"Hover");
        RowBrush("RowSelected",rows.Selected,"Selected");
        RowBrush("RowAccent",rows.Accent,"Dark");
        for (int i=0;i<Palette.Colors.Length;i++)
        {
            var button=(Button)Swatches.Children[i];
            var chip=(Ellipse)button.Content;
            string code=Palette.Colors[i];
            if (button.Tag as string!=code)
            {
                button.Tag=code;
                chip.Fill=new SolidColorBrush(Rgb(code));
                System.Windows.Automation.AutomationProperties.SetName(button,code);
            }
            bool selected=string.Equals(code,Tint,StringComparison.OrdinalIgnoreCase);
            chip.Stroke=(Brush)FindResource(selected ? "Teal" : "FieldBorder");
            chip.StrokeThickness=selected ? 2.5 : 1;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ColorDialog
    {
        public uint Size;
        public IntPtr Owner,Instance;
        public uint Result;
        public IntPtr CustomColors;
        public uint Flags;
        public IntPtr Data,Hook,Template;
    }
    [DllImport("comdlg32.dll",EntryPoint="ChooseColorW")]
    static extern bool ChooseColor(ref ColorDialog dialog);

    void PickColor(object sender,RoutedEventArgs e)
    {
        var c=Rgb(Tint);
        var palette=Marshal.AllocHGlobal(16*sizeof(int));
        try
        {
            for (int i=0;i<16;i++) Marshal.WriteInt32(palette,i*4,0xFFFFFF);
            var dialog=new ColorDialog {
                Size=(uint)Marshal.SizeOf<ColorDialog>(), Owner=new WindowInteropHelper(this).Handle,
                CustomColors=palette,Flags=3,Result=(uint)(c.R | c.G<<8 | c.B<<16)
            };
            choosingColor=true;
            if (ChooseColor(ref dialog))
                SelectColor($"#{dialog.Result&255:X2}{(dialog.Result>>8)&255:X2}{(dialog.Result>>16)&255:X2}");
        }
        finally { choosingColor=false; Marshal.FreeHGlobal(palette); }
    }
}

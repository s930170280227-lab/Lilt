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
    const string DefaultNight=Settings.Charcoal;
    record ColorPair(string Background,string Accent);
    static readonly ColorPair[] DarkPairs=[
        new(DefaultNight,"#68DED0"),new("#1D1917","#FFBC91"),
        new("#101923","#86DFFF"),new("#1F171C","#FFA4D4"),
        new("#181724","#CFB0FF"),new("#141512","#FFE783")];
    static readonly string[] PreviousDarkTints=["#252423","#3C2636","#142D45","#421F3B","#292053","#123438"];
    static readonly ColorPair[] LightPairs=[
        new(DefaultTint,"#087D79"),new("#FFE4D6","#BE4031"),
        new("#DDF5FF","#006CA4"),new("#FFE0EF","#B82267"),
        new("#EFE3FF","#7440C0"),new("#FFF3BC","#985509")];
    static ColorPair[] Presets(bool dark) => dark ? DarkPairs : LightPairs;
    ColorPair[] Pairs => Presets(settings.DarkMode);
    static string[] AccentDefaults(bool dark) => Presets(dark).Select(p=>p.Accent).ToArray();
    static string[] Defaults(bool dark) => Presets(dark).Select(p=>p.Background).ToArray();
    SwatchPalette Palette => settings.DarkMode ? settings.DarkPalette : settings.LightPalette;
    SwatchPalette Accents => settings.DarkMode ? settings.DarkAccents : settings.LightAccents;
    string Accent
    {
        get => settings.DarkMode ? settings.DarkAccentColor : settings.AccentColor;
        set { if (settings.DarkMode) settings.DarkAccentColor=value; else settings.AccentColor=value; }
    }
    TextBox? editor;
    string? editStart;
    string Tint
    {
        get => settings.DarkMode ? settings.DarkBackgroundColor : settings.BackgroundColor;
        set { if (settings.DarkMode) settings.DarkBackgroundColor=value; else settings.BackgroundColor=value; }
    }
    static bool IsRgb(string code) => code is {Length:7} && code[0]=='#' && code.Skip(1).All(char.IsAsciiHexDigit);
    static Color Rgb(string code) => (Color)ColorConverter.ConvertFromString(code);

    static SwatchPalette LoadPalette(SwatchPalette? palette,string[] defaults,string tint)
    {
        if (palette?.Colors==null || palette.Colors.Length!=defaults.Length ||
            palette.Colors.Any(code=>!IsRgb(code)) ||
            palette.Colors.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=defaults.Length ||
            IsPreviousStockPalette(palette))
        {
            palette=new() { Colors=defaults };
            RememberColor(palette,tint);
        }
        if (palette.Next<0 || palette.Next>=defaults.Length) palette.Next=0;
        return palette;
    }

    // Update only complete sets of earlier built-in swatches. Keep edited palettes intact.
    static bool IsPreviousStockPalette(SwatchPalette palette) => palette.Next==0 && palette.Colors is
        [DefaultNight or "#252423","#10352F","#162B51","#32234B","#421F30","#422F21"] or
        [DefaultTint,"#89D7C3","#90BCE8","#C7ACE8","#F3B2AB","#F3D39A"] or
        ["#68DED0","#FFB28B","#91C9FF","#C7ACFF","#FFA2B6","#F4D489"] or
        ["#087D79","#BB5523","#296DC2","#7953BA","#B93F67","#916212"];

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
        if (!IsRgb(settings.AccentColor)) settings.AccentColor=AccentDefaults(false)[0];
        if (!IsRgb(settings.DarkAccentColor)) settings.DarkAccentColor=AccentDefaults(true)[0];
        // Only move intact preset pairs. A hand-picked tint or a custom swatch list stays as saved.
        if (settings.DarkPalette is { Next:0,Colors: not null } stock && stock.Colors.SequenceEqual(PreviousDarkTints))
        {
            int index=Array.IndexOf(PreviousDarkTints,settings.DarkBackgroundColor);
            if (index>=0 && settings.DarkAccentColor==DarkPairs[index].Accent)
                settings.DarkBackgroundColor=DarkPairs[index].Background;
            stock.Colors=Defaults(true);
        }
        settings.LightPalette=LoadPalette(settings.LightPalette,Defaults(false),settings.BackgroundColor);
        settings.DarkPalette=LoadPalette(settings.DarkPalette,Defaults(true),settings.DarkBackgroundColor);
        settings.LightAccents=LoadPalette(settings.LightAccents,AccentDefaults(false),settings.AccentColor);
        settings.DarkAccents=LoadPalette(settings.DarkAccents,AccentDefaults(true),settings.DarkAccentColor);
        CreateSwatches(Swatches,false);
        CreateSwatches(AccentSwatches,true);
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
            // WPF starts the clock on its next tick. Keep the displayed color until then.
            brush.Color=from.Color;
            var fade=new ColorAnimation(from.Color,target,duration) { EasingFunction=Ease };
            fade.Completed+=(_,_)=>{
                brush.Color=target;
                brush.BeginAnimation(SolidColorBrush.ColorProperty,null);
            };
            Timeline.SetDesiredFrameRate(fade,duration.TotalMilliseconds<=200 ? 60 : 30);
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
        SetAccentBrushes(next);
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
        foreach (var pane in new[]{TitleTint,Connecting,LibraryTint,SongPane,ControlPane,Setup})
            pane.SetDarkGlass(dark);
        BuildPresets();
        string logo=dark ? "White" : "Black";
        Attribution.Source=new BitmapImage(new Uri($"pack://application:,,,/Lilt;component/UI/Spotify_Full_Logo_RGB_{logo}.png"));
        ShowMode();
        SyncColorFields();
        ApplyGlass(duration);
    }

    void SyncColorFields()
    {
        applyingTheme=true;
        try { Hex.Text=Tint; AccentHex.Text=Accent; }
        finally { applyingTheme=false; }
    }

    void BuildPresets()
    {
        ColorPresets.Children.Clear();
        foreach (var pair in Pairs)
        {
            string description=$"背景 {pair.Background}　強調色 {pair.Accent}";
            var choice=new RadioButton {
                Tag=pair,ToolTip=description,
                Background=new SolidColorBrush(Rgb(pair.Background)),BorderBrush=new SolidColorBrush(Rgb(pair.Accent))
            };
            System.Windows.Automation.AutomationProperties.SetName(choice,description);
            choice.Click+=(_,_)=>{
                if (Tint==pair.Background && Accent==pair.Accent) return;
                var duration=choice.IsVisible && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast
                    ? TimeSpan.FromMilliseconds(200) : TimeSpan.Zero;
                Tint=pair.Background;
                Accent=pair.Accent;
                SyncColorFields();
                SetAccentBrushes(Resources.MergedDictionaries[1],duration);
                ShowMode();
                ApplyGlass(duration);
            };
            ColorPresets.Children.Add(choice);
        }
    }

    void RefreshPresets()
    {
        bool matched=false;
        foreach (RadioButton choice in ColorPresets.Children)
        {
            var pair=(ColorPair)choice.Tag;
            bool active=pair.Background.Equals(Tint,StringComparison.OrdinalIgnoreCase) &&
                pair.Accent.Equals(Accent,StringComparison.OrdinalIgnoreCase);
            choice.IsChecked=active;
            matched|=active;
        }
        ColorHeading.Text=AdvancedColors.Visibility==Visibility.Visible ? "進階調色" :
            matched ? "配色組合" : "配色組合 · 自訂";
    }

    void SwitchColorMode(object sender,RoutedEventArgs e) =>
        ShowAdvanced(AdvancedColors.Visibility!=Visibility.Visible);

    void ShowAdvanced(bool advanced)
    {
        FinishColorEdit();
        AdvancedColors.Visibility=advanced ? Visibility.Visible : Visibility.Collapsed;
        ColorPresets.Visibility=advanced ? Visibility.Collapsed : Visibility.Visible;
        ColorModeLabel.Text=advanced ? "返回組合" : "進階調色";
        ColorArrow.RenderTransform=advanced ? new RotateTransform(180) : Transform.Identity;
        System.Windows.Automation.AutomationProperties.SetName(ColorMode,ColorModeLabel.Text);
        RefreshPresets();
    }

    void CreateSwatches(UniformGrid grid,bool accent)
    {
        for (int i=0;i<Palette.Colors.Length;i++)
        {
            var chip=new Ellipse { Width=26,Height=26,StrokeThickness=1 };
            var b=new Button { Content=chip,Padding=new Thickness(0),Height=36 };
            b.Click+=(_,_)=>SelectColor((string)b.Tag,accent);
            grid.Children.Add(b);
        }
        string label=accent ? "自訂強調色" : "自訂背景色";
        var custom=new Button { Content="＋",ToolTip=label,Padding=new Thickness(0),FontSize=19 };
        System.Windows.Automation.AutomationProperties.SetName(custom,label);
        custom.Click+=(_,_)=>PickColor(accent);
        grid.Children.Add(custom);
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
        ShowAdvanced(false);
        if (mini)
        {
            if (!IsActive) Activate();
            SideHost.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            SideSettings.VerticalOffset=Math.Max(0,(CanvasRoot.ActualHeight-SideHost.DesiredSize.Height)/2);
            SideSettings.IsOpen=true;
            Fade(SideHost);
        }
        else
        {
            Appearance.Visibility=Visibility.Visible;
            Fade(Appearance);
        }
        ColorMode.Focus();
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
            if (node==Hex || node==AccentHex || node is ButtonBase or Slider) return;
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
        if (e.Key==Key.Escape || (e.Key==Key.Enter && editor?.IsKeyboardFocused==true))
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
        Accents.Colors=AccentDefaults(settings.DarkMode);
        Accents.Next=0;
        SelectColor(Accents.Colors[0],true);
        SelectColor(Palette.Colors[0]);
        Glass.Value=0;
    }
    void SelectColor(string code,bool accent=false)
    {
        RememberColor(accent ? Accents : Palette,code);
        var field=accent ? AccentHex : Hex;
        if (field.Text==code) ApplyGlass();
        else field.Text=code;
    }
    void EditColor(object sender,RoutedEventArgs e)
    {
        FinishColorEdit();
        bool accent=sender==AccentPreview;
        editor=accent ? AccentHex : Hex;
        editStart=accent ? Accent : Tint;
        ((Button)sender).Visibility=Visibility.Collapsed;
        editor.Visibility=Visibility.Visible;
        editor.Focus();
        editor.SelectAll();
    }
    void FinishColorEdit()
    {
        if (editor is not { } field || editStart is not { } original) return;
        editor=null;
        editStart=null;
        bool accent=field==AccentHex;
        SelectColor(NormalizedCode(field) ?? original,accent);
        (accent ? AccentPreview : ColorPreview).Visibility=Visibility.Visible;
        field.Visibility=Visibility.Collapsed;
    }
    void NormalizeFields(object sender,KeyboardFocusChangedEventArgs e) => FinishColorEdit();
    static string? NormalizedCode(TextBox field)
    {
        string code=field.Text.Trim().ToUpperInvariant();
        if (code.Length==6) code="#"+code;
        return IsRgb(code) ? code : null;
    }
    void ColorChanged(object sender,TextChangedEventArgs e)
    {
        if (applyingTheme || sender is not TextBox field || NormalizedCode(field) is not { } code) return;
        if (field==AccentHex)
        {
            Accent=code;
            SetAccentBrushes(Resources.MergedDictionaries[1]);
            ShowMode();
        }
        else Tint=code;
        ApplyGlass();
    }
    void GlassChanged(object sender,RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return;
        settings.TransparencyPercent=(int)Math.Round(e.NewValue);
        ApplyGlass();
    }

    static Color Blend(Color a,Color b,double amount)
    {
        byte Mix(byte x,byte y)=>(byte)Math.Round(x+(y-x)*amount);
        return Color.FromRgb(Mix(a.R,b.R),Mix(a.G,b.G),Mix(a.B,b.B));
    }

    static double Luminance(Color color)
    {
        static double Linear(double v) => v<=.04045 ? v/12.92 : Math.Pow((v+.055)/1.055,2.4);
        return .2126*Linear(color.R/255d)+.7152*Linear(color.G/255d)+.0722*Linear(color.B/255d);
    }

    // Keep the chosen fill exact. Adjust its text and the small foreground
    // symbols separately when a custom color would disappear into the surface.
    static Color Readable(Color color,Color surface,bool dark)
    {
        double background=Luminance(surface)+.05;
        for (int i=0;i<=20;i++)
        {
            var candidate=Blend(color,dark ? Colors.White : Colors.Black,i/20d);
            double value=Luminance(candidate)+.05;
            if ((dark ? value/background : background/value)>=4.5) return candidate;
        }
        return dark ? Colors.White : Colors.Black;
    }

    void SetAccentBrushes(ResourceDictionary theme,TimeSpan duration=default)
    {
        bool dark=settings.DarkMode;
        Color accent=Rgb(Accent);
        bool blackText=Luminance(accent)>.179;
        Color ink=blackText ? Colors.Black : Colors.White;
        Color paper=dark ? Rgb("#242529") : Colors.White;
        var foreground=Readable(accent,dark ? Rgb("#424140") : Rgb("#EDF2F3"),dark);
        void Put(string name,Color color) => theme[name]=duration>TimeSpan.Zero
            ? Transition(theme[name] as Brush,color,duration) : new SolidColorBrush(color);
        Put("AccentFill",accent);
        Put("ButtonText",ink);
        Put("AccentPressed",Blend(accent,blackText ? Colors.White : Colors.Black,.12));
        Put("AccentShadow",Color.FromArgb(148,(byte)(accent.R/5),(byte)(accent.G/5),(byte)(accent.B/5)));
        Put("AccentEdge",Color.FromArgb(100,foreground.R,foreground.G,foreground.B));
        Put("Teal",foreground);
        var link=Blend(foreground,dark ? Colors.White : Colors.Black,.14);
        Put("Dark",link);
        Put("UtilityIcon",dark ? Rgb("#CFD1D6") : link);
        Put("LibraryIcon",dark ? Rgb("#CFD1D6") : foreground);
        Put("Mint",Blend(paper,foreground,dark ? .16 : .12));
        Put("Selected",Blend(paper,foreground,.16));
        Put("Hover",Blend(paper,foreground,.09));
        Put("Side",Color.FromArgb(30,foreground.R,foreground.G,foreground.B));
        Put("AccentHover",Color.FromArgb(38,foreground.R,foreground.G,foreground.B));
    }

    void ApplyGlass(TimeSpan duration=default)
    {
        var color=Rgb(Tint);
        ColorSample.Background=Transition(ColorSample.Background,color,duration);
        AccentSample.Background=Transition(AccentSample.Background,Rgb(Accent),duration);
        int percent=SystemParameters.HighContrast ? 0 : settings.TransparencyPercent;
        GlassLabel.Text=SystemParameters.HighContrast ? "系統實色" : $"{percent}%";
        // InputSurface stays inside the rounded clip even when the user's tint reaches zero alpha.
        byte alpha=(byte)Math.Round((100-percent)*255d/100);
        CanvasRoot.Background=Transition(CanvasRoot.Background,Color.FromArgb(alpha,color.R,color.G,color.B),duration);
        // Let custom tints dominate and fade the light with the backdrop, down to clear glass.
        bool dark=settings.DarkMode;
        bool neutral=Tint.Equals(dark ? DefaultNight : DefaultTint,StringComparison.OrdinalIgnoreCase);
        var lighting=dark ? GlassPane.NeutralLight : GlassPane.FrostedLight;
        GlassLight.Background=lighting;
        double light=dark ? .022 : neutral ? .78 : .27;
        DoubleAnimation? FadeLight(double from,double to) =>
            duration>TimeSpan.Zero && from!=to ? new DoubleAnimation(from,to,duration)
                { EasingFunction=Ease,FillBehavior=FillBehavior.Stop } : null;
        double backdrop=SystemParameters.HighContrast ? 0 : light*(100-percent)/100;
        var fade=FadeLight(GlassLight.Opacity,backdrop);
        GlassLight.Opacity=backdrop;
        GlassLight.BeginAnimation(OpacityProperty,fade);
        // Share the cached pixels but keep the caption visible at 100% transparency.
        var caption=TitleTint.CaptionLight??=new ImageBrush(lighting.ImageSource) {
            Viewbox=new Rect(0,.12,1,.31)
        };
        caption.ImageSource=lighting.ImageSource;
        double strength=neutral ? (dark ? .065 : .35) : (dark ? .055 : .20);
        var captionFade=FadeLight(caption.Opacity,strength);
        caption.Opacity=strength;
        caption.BeginAnimation(Brush.OpacityProperty,captionFade);
        Color paper=dark ? Rgb("#292B2F") : Colors.White;
        Color surface(double tint,byte opacity)
        {
            if (SystemParameters.HighContrast) return paper;
            byte Tone(byte x,byte y) => (byte)Math.Round(x+(y-x)*tint);
            return Color.FromArgb(opacity,Tone(paper.R,color.R),Tone(paper.G,color.G),Tone(paper.B,color.B));
        }
        bool preset=Pairs.Any(p=>p.Background.Equals(Tint,StringComparison.OrdinalIgnoreCase));
        double tintStrength=dark && preset ? .34 : !dark && !neutral && preset ? .46 : .17;
        TitleTint.Background=Transition(TitleTint.Background,surface(tintStrength,255),duration);
        // The caption stays opaque. Increase coverage over a visible desktop for legibility.
        byte coverage=(byte)Math.Round(218-(!dark && neutral ? 56 : 15)*(1-percent/100d));
        LibraryTint.Background=SongPane.Background=ControlPane.Background=
            Transition(SongPane.Background,surface(tintStrength,coverage),duration);
        Setup.Background=Transition(Setup.Background,surface(.05,214),duration);
        var baseColor=Blend(paper,color,tintStrength);
        var highlight=Rgb(Accent);
        var hover=Blend(baseColor,dark ? Colors.White : Rgb("#2A3948"),dark ? .075 : .055);
        var selected=Blend(baseColor,highlight,dark ? .095 : .12);
        var rowAccent=Readable(highlight,selected,dark);
        void RowBrush(string key,Color target,string fallback)
        {
            Resources[key]=SystemParameters.HighContrast ? FindResource(fallback) :
                Transition(TryFindResource(key) as Brush,target,duration);
        }
        RowBrush("RowHover",hover,"Hover");
        RowBrush("RowSelected",selected,"Selected");
        RowBrush("RowAccent",rowAccent,"Dark");
        RefreshPresets();
        RefreshSwatches(Swatches,Palette,Tint,"背景");
        RefreshSwatches(AccentSwatches,Accents,Accent,"強調色");
    }

    void RefreshSwatches(UniformGrid grid,SwatchPalette palette,string current,string label)
    {
        for (int i=0;i<palette.Colors.Length;i++)
        {
            var button=(Button)grid.Children[i];
            var chip=(Ellipse)button.Content;
            string code=palette.Colors[i];
            if (button.Tag as string!=code)
            {
                button.Tag=code;
                chip.Fill=new SolidColorBrush(Rgb(code));
                button.ToolTip=code;
            }
            bool selected=string.Equals(code,current,StringComparison.OrdinalIgnoreCase);
            System.Windows.Automation.AutomationProperties.SetName(button,$"{label} {code}"+(selected ? " 已選取" : ""));
            chip.Stroke=(Brush)FindResource(selected ? "Ink" : "FieldBorder");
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

    void PickColor(bool accent)
    {
        var c=Rgb(accent ? Accent : Tint);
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
                SelectColor($"#{dialog.Result&255:X2}{(dialog.Result>>8)&255:X2}{(dialog.Result>>16)&255:X2}",accent);
        }
        finally { choosingColor=false; Marshal.FreeHGlobal(palette); }
    }
}

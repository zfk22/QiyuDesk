using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Threading;
using System.Xml.Serialization;
using Forms = System.Windows.Forms;
using Path = System.IO.Path;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Windows.Media.Effects;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using ShapePath = System.Windows.Shapes.Path;

// Dark mode reuses shaped glyphs for a small shadow on busy wallpapers.
// In light mode there is a single native text pass, with no offset copy.
sealed class FileLabel : Decorator
{
    public Brush stroke;
    public Brush umbra;
    static void Shade(DrawingContext dc, Drawing drawing, Brush side, Brush bottom)
    {
        var glyphs = drawing as GlyphRunDrawing;
        if (glyphs != null && glyphs.GlyphRun != null)
        {
            dc.PushTransform(new TranslateTransform(-.8, .45));
            dc.DrawGlyphRun(side, glyphs.GlyphRun);
            dc.Pop();
            dc.PushTransform(new TranslateTransform(.8, .45));
            dc.DrawGlyphRun(side, glyphs.GlyphRun);
            dc.Pop();
            dc.PushTransform(new TranslateTransform(0, 1.12));
            dc.DrawGlyphRun(bottom, glyphs.GlyphRun);
            dc.Pop();
            return;
        }
        var group = drawing as DrawingGroup;
        if (group == null)
            return;
        bool transformed = group.Transform != null && !group.Transform.Value.IsIdentity;
        if (transformed)
            dc.PushTransform(group.Transform);
        foreach (var child in group.Children)
            Shade(dc, child, side, bottom);
        if (transformed)
            dc.Pop();
    }
    public TextAlignment TextAlignment
    {
        set { ((TextBlock)Child).TextAlignment = value; }
    }
    protected override void OnRender(DrawingContext dc)
    {
        if (stroke == null || umbra == null)
            return;
        var label = Child as TextBlock;
        if (label == null || string.IsNullOrEmpty(label.Text))
            return;
        var glyphs = VisualTreeHelper.GetDrawing(label);
        if (glyphs == null)
            return;
        var p = VisualTreeHelper.GetOffset(label);
        dc.PushTransform(new TranslateTransform(p.X, p.Y));
        Shade(dc, glyphs, stroke, umbra);
        dc.Pop();
    }
}

// All visible cards share the same material, allowing live scrubbing without recreating controls.
sealed class GlassSkin
{
    public Brush Body, Sheen, Inner, Grain, Header, Caption;
    public Pen Rim;
    public Pen[] Shadow;
    public Brush[] Bloom = new Brush[6];
    public Pen[] Glint = new Pen[6];
    static ImageSource texture;
    static ImageSource Frost()
    {
        if (texture != null)
            return texture;
        const int n = 96;
        var data = new byte[n * n * 4];
        var seed = new Random(713);
        for (int index = 0; index < data.Length; index += 4)
        {
            byte value = (byte)(seed.Next(2) == 1 ? 255 : 0);
            data[index] = data[index + 1] = data[index + 2] = value;
            data[index + 3] = (byte)seed.Next(1, 9);
        }
        var image = BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgra32, null, data, n * 4);
        image.Freeze();
        texture = image;
        return image;
    }
    public bool light;
    static Color C(string hex)
    {
        return (Color)ColorConverter.ConvertFromString(hex);
    }
    static LinearGradientBrush Vertical(params string[] colors)
    {
        var g = new LinearGradientBrush { StartPoint = new Point(.23, 0), EndPoint = new Point(.32, 1) };
        for (int i = 0; i < colors.Length; i++)
            g.GradientStops.Add(new GradientStop(C(colors[i]), (double)i / (colors.Length - 1)));
        return g;
    }
    public GlassSkin(bool day)
    {
        light = day;
        Header = CaptionLight.Create(day);
        Caption = CaptionLight.Create(day);
        Grain = new ImageBrush(Frost()) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute,
                                          Viewport = new Rect(0, 0, 96, 96), Stretch = Stretch.Fill };
        string[] accents = { "#FFCD82", "#83C9FF", "#5EE6D2", "#C2ADFF", "#FF899E", "#B1E686" };
        for (int k = 0; k < 6; k++)
        {
            var col = C(accents[k]);
            var bright = Color.FromArgb(82, col.R, col.G, col.B);
            var tint = Color.FromArgb((byte)(day ? 63 : 43), col.R, col.G, col.B);
            var faded = Color.FromArgb(0, col.R, col.G, col.B);
            Bloom[k] = new RadialGradientBrush(tint, faded) { Center = new Point(.05, -.05),
                                                              GradientOrigin = new Point(.05, -.05),
                                                              RadiusX = .60, RadiusY = .64 };
            Glint[k] = new Pen(
                new LinearGradientBrush(
                    new GradientStopCollection { new GradientStop(bright, 0), new GradientStop(faded, .45),
                                                 new GradientStop(faded, .78),
                                                 new GradientStop(Color.FromArgb(58, col.R, col.G, col.B), 1) },
                    34),
                1.2);
        }
        Body = day ? Vertical("#FFFFFF", "#F7FAFD", "#F2F6FB", "#EBF1F7")
                   : Vertical("#243346", "#172534", "#101D2A", "#0C1725");
        // Keep lettering crisp on translucent light surfaces. The reflection
        // covers the glass, never the outlines of individual letters.
        var shine = new LinearGradientBrush { StartPoint = new Point(.03, 0), EndPoint = new Point(.97, .82) };
        if (day)
        {
            shine.StartPoint = new Point(.42, 0);
            shine.EndPoint = new Point(.56, 1);
        }
        shine.GradientStops.Add(new GradientStop(C(day ? "#D6FFFFFF" : "#20FFFFFF"), 0));
        shine.GradientStops.Add(new GradientStop(C(day ? "#88FAFCFF" : "#05FFFFFF"), .37));
        shine.GradientStops.Add(new GradientStop(C(day ? "#72F8FBFF" : "#00FFFFFF"), .69));
        shine.GradientStops.Add(new GradientStop(C(day ? "#A4FFFDFB" : "#0C90B5E7"), 1));
        Sheen = shine;
        Inner =
            Vertical(day ? "#EAFFFFFF" : "#32FFFFFF", "#00FFFFFF", "#00FFFFFF", day ? "#42FFFFFF" : "#12000000");
        Rim = new Pen(day ? Vertical("#F0FFFFFF", "#A8FFFFFF", "#7EACC2D4", "#78A5BFD3")
                          : Vertical("#93F1F9FF", "#48DBEBFF", "#20DBEBFF", "#36B2C8E3"),
                      1.0);
        Shadow = new Pen[7];
        for (int j = 0; j < 7; j++)
            Shadow[j] = new Pen(new SolidColorBrush(Color.FromArgb((byte)(day ? 12 : 16), 0, 6, 16)), 1.35);
    }
    public void Set(double value)
    {
        value = Math.Max(0, Math.Min(value, 1));
        Body.Opacity = value;
        // No minimum tint. All surfaces still reach full transparency.
        Sheen.Opacity = light ? Math.Min(value, .22) : value;
        Rim.Brush.Opacity = Math.Min(1, value * 1.14);
        Inner.Opacity = value;
        Grain.Opacity = value;
        for (int k = 0; k < 6; k++)
        {
            Bloom[k].Opacity = value;
            Glint[k].Brush.Opacity = value;
        }
        for (int i = 0; i < Shadow.Length; i++)
            Shadow[i].Brush.Opacity = value * (1.0 - i / (double)Shadow.Length);
    }
}
sealed class GlassBorder : Border
{
    // Layered windows pass input through zero-alpha pixels. A 1/255 hit
    // surface keeps borders usable even at the slider's transparent endpoint.
    static readonly Brush dragSurface = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
    public GlassSkin skin;
    public Brush resting;
    public bool glow, adjustable, adjusting, contentOnly, chrome;
    public Rect movingFace = Rect.Empty;
    public double movingRadius;
    public double FaceRadius { get { return movingFace.IsEmpty ? CornerRadius.TopLeft : movingRadius; } }
    public void SetFace(Rect face, double radius)
    {
        movingFace = face;
        movingRadius = radius;
        InvalidateVisual();
    }
    public void OnlyContent(bool value)
    {
        contentOnly = value;
        InvalidateVisual();
    }
    public int mark = -1;
    public Brush glowColor;
    Brush edgeLight;
    void LightEdge(bool show)
    {
        if (!glow || glowColor == null)
            return;
        double current = edgeLight == null ? 0 : edgeLight.Opacity;
        if (edgeLight == null)
            edgeLight = glowColor.CloneCurrentValue();
        else
            edgeLight.BeginAnimation(Brush.OpacityProperty, null);
        edgeLight.Opacity = show ? glowColor.Opacity : 0;
        UiMotion.From(edgeLight, Brush.OpacityProperty, current, edgeLight.Opacity, show ? 105 : 145);
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        if (contentOnly || ActualWidth < 5 || ActualHeight < 5 || skin == null)
            return;
        var face = movingFace.IsEmpty ? new Rect(RenderSize) : movingFace;
        double radius = Math.Min(Math.Min(face.Width, face.Height) / 2, FaceRadius);
        face.Inflate(-.5, -.5);
        for (int i = 0; i < 7; i++)
        {
            var rect = face;
            double spread = .9 + i * .92;
            rect.Inflate(spread, spread);
            rect.Offset(0, spread * .68);
            dc.DrawRoundedRectangle(null, skin.Shadow[i], rect, radius + spread, radius + spread);
        }
        if (adjustable)
            dc.DrawRoundedRectangle(dragSurface, null, face, radius, radius);
        dc.DrawRoundedRectangle(Background, null, face, radius, radius);
        dc.DrawRoundedRectangle(skin.Sheen, skin.Rim, face, radius, radius);
        if (mark >= 0)
        {
            dc.DrawRoundedRectangle(skin.Bloom[mark % 6], skin.Glint[mark % 6], face, radius, radius);
            dc.DrawRoundedRectangle(skin.Grain, null, face, radius, radius);
        }
        if (glow || mark >= 0 || chrome)
        {
            double h = chrome || face.Height < 114 ? face.Height : Math.Min(64, face.Height);
            dc.DrawRectangle(skin.Header, null, new Rect(face.Left + 3, face.Top, Math.Max(0, face.Width - 6), h));
        }
        var inner = face;
        inner.Inflate(-1, -1);
        dc.DrawRoundedRectangle(null, new Pen(skin.Inner, .8), inner, Math.Max(0, radius - 1),
                                Math.Max(0, radius - 1));
        if (BorderBrush != null && BorderBrush != resting)
            dc.DrawRoundedRectangle(null, new Pen(BorderBrush, 1.6), face, radius, radius);
        else if (glow && edgeLight != null)
            dc.DrawRoundedRectangle(null, new Pen(edgeLight, 1), face, radius, radius);
        if (adjustable && (IsMouseOver || adjusting))
        {
            // A quiet two-stroke corner grip, drawn without intercepting input.
            var grip = new Pen(adjusting ? BorderBrush : glowColor, 1.65);
            grip.StartLineCap = grip.EndLineCap = PenLineCap.Round;
            for (int i = 0; i < 2; i++)
            {
                double inset = i == 0 ? 8 : 12;
                dc.DrawLine(grip, new Point(ActualWidth - 18, ActualHeight - inset),
                            new Point(ActualWidth - inset, ActualHeight - 18));
            }
        }
    }
    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        LightEdge(true);
    }
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        LightEdge(false);
    }
}
partial class Qiyu
{
    Brush line, soft, well, action, actionInk;
    GlassSkin surface, toolsSkin, prefsSkin;
    SolidColorBrush sliderBacking;
    DropShadowEffect shadow;
    // Segoe UI has narrower Latin metrics. YaHei UI supplies the CJK glyphs.
    static readonly FontFamily LightTypeface = new FontFamily("Segoe UI, Microsoft YaHei UI");
    static readonly FontFamily DarkTypeface = new FontFamily("Microsoft YaHei UI");
    void SetTypeStyle()
    {
        FontFamily = cfg.light ? LightTypeface : DarkTypeface;
        if (cfg.light)
        {
            root.Language = System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN");
            TextOptions.SetTextRenderingMode(root, TextRenderingMode.Grayscale);
        }
        else
        {
            root.ClearValue(FrameworkElement.LanguageProperty);
            root.ClearValue(TextOptions.TextRenderingModeProperty);
        }
    }

    Border toast, layoutButton;
    void SyncLayoutButton()
    {
        if (layoutButton == null)
            return;
        string tip = cfg.compact ? "展开分区 · F6" : "紧凑视图 · F6";
        ((TextBlock)layoutButton.Child).Text = cfg.compact ? "\uE80A" : "\uE8FD";
        layoutButton.ToolTip = tip;
        AutomationProperties.SetName(layoutButton, tip);
    }
    TextBlock launchingText;
    StackPanel footerText;
    bool launching;
    string[] rich = { "#925008", "#145994", "#047565", "#5946A2", "#A23556", "#3E711D" };
    readonly Dictionary<string, Brush> brushes = new Dictionary<string, Brush>();
    Brush B(string hex)
    {
        Brush existing;
        if (brushes.TryGetValue(hex, out existing))
            return existing;
        var b = (Brush) new BrushConverter().ConvertFromString(hex);
        b.Freeze();
        brushes[hex] = b;
        return b;
    }
    void Palette()
    {
        if (surface != null && surface.light == cfg.light)
        {
            Tint();
            return;
        }
        SetTypeStyle();
        ink = B(cfg.light ? "#0B141E" : "#F9FCFF");
        muted = B(cfg.light ? "#1C2938" : "#D2DFED");
        accent = B(cfg.light ? "#003F38" : "#8CE6D3");
        action = B(cfg.light ? "#096E64" : "#94E7D9");
        actionInk = B(cfg.light ? "#FFFFFF" : "#0B302B");
        edge = B(cfg.light ? "#550F3744" : "#38FFFFFF");
        hover = B(cfg.light ? "#191A4A64" : "#25FFFFFF");
        line = B(cfg.light ? "#24143050" : "#2BFFFFFF");
        soft = B(cfg.light ? "#0E0E334B" : "#13FFFFFF");
        well = B(cfg.light ? "#180A3756" : "#45061221");
        surface = new GlassSkin(cfg.light);
        toolsSkin = new GlassSkin(cfg.light);
        sliderBacking = new SolidColorBrush(cfg.light ? Color.FromRgb(242, 247, 252) : Color.FromRgb(17, 30, 44));
        prefsSkin = new GlassSkin(cfg.light);
        prefsSkin.Set(.985);
        Tint();
        panel = surface.Body;
        shadow = null;
        if (!cfg.light)
        {
            shadow = new DropShadowEffect { Color = Color.FromRgb(0, 4, 12),
                                            BlurRadius = 4, ShadowDepth = 1, Direction = 270, Opacity = .87 };
            shadow.Freeze();
        }
    }
    void Tint()
    {
        // One value drives every desktop surface. Leave the content fully
        // opaque, including the slider, the clock and the file icons.
        double value = cfg.opacity / 100.0;
        surface.Set(value);
        toolsSkin.Set(value);
        double gain = cfg.readingLight ? CaptionLight.Strength(value, cfg.light) : 0;
        surface.Caption.Opacity = gain;
        surface.Header.Opacity = toolsSkin.Header.Opacity = gain * .73;
        // Only the slider track has a local contrast floor. Its background
        // composites with the toolbar instead of darkening the whole bar.
        double floor = cfg.frost > 0 ? .65 : .76;
        sliderBacking.Opacity = value >= floor ? 0 : (floor - value) / (1 - value);
        SetFrostStrength();
    }
    Brush GroupColor(int id)
    {
        return cfg.light ? B(rich[Math.Max(0, id) % 6]) : B(colors[Math.Max(0, id) % 6]);
    }
    TextBlock T(string text, double size, Brush color = null, bool strong = false)
    {
        // Use whole-DIP steps for small captions in the light type scale.
        if (cfg.light && (size == 11.5 || size == 12.5))
            size += .5;
        return new TextBlock { Text = text,
                               FontSize = size,
                               Foreground = color ?? ink,
                               FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
                               VerticalAlignment = VerticalAlignment.Center,
                               TextTrimming = TextTrimming.CharacterEllipsis };
    }
    FileLabel Readable(TextBlock t)
    {
        return new FileLabel { Child = t, VerticalAlignment = VerticalAlignment.Center,
                               stroke = cfg.light ? null : B("#4A000000"),
                               umbra = cfg.light ? null : B("#84000000") };
    }
    TextBlock Symbol(string s, double size, Brush b = null)
    {
        var t = T(s, size, b);
        t.FontFamily = new FontFamily("Segoe MDL2 Assets");
        return t;
    }
    GlassBorder Shell(UIElement child, int pad, int radius, GlassSkin material)
    {
        return new GlassBorder { skin = material,
                                 Background = material.Body,
                                 BorderBrush = edge,
                                 resting = edge,
                                 BorderThickness = new Thickness(1),
                                 CornerRadius = new CornerRadius(radius),
                                 Child = child,
                                 Padding = new Thickness(pad),
                                 glowColor = B(cfg.light ? "#DFFFFFFF" : "#6ADEECFF") };
    }
    GlassBorder Card(UIElement child, int pad = 0, int radius = 21)
    {
        return Shell(child, pad, radius, surface);
    }
    void AddChromeContrast(UIElement child)
    {
        if (child is TextBlock || child is TextBox)
        {
            if (child.Effect == null)
                child.Effect = shadow;
            return;
        }
        var group = child as Panel;
        if (group != null)
            foreach (UIElement next in group.Children)
                AddChromeContrast(next);
        var border = child as Border;
        if (border != null && border.Child != null)
            AddChromeContrast(border.Child);
    }
    GlassBorder Chrome(UIElement child, int pad = 0, int radius = 17)
    {
        if (shadow != null)
            AddChromeContrast(child);
        var chrome = Shell(child, pad, radius, toolsSkin);
        chrome.chrome = true;
        return chrome;
    }
    StackPanel Row()
    {
        return new StackPanel { Orientation = Orientation.Horizontal,
                                VerticalAlignment = VerticalAlignment.Center };
    }
    void Tap(FrameworkElement b, Action action)
    {
        b.Cursor = Cursors.Hand;
        bool down = false;
        b.MouseLeftButtonDown += (s, e) =>
        {
            if (e.ChangedButton != MouseButton.Left)
                return;
            down = true;
            ButtonFeedback(b, true, false);
            b.CaptureMouse();
            e.Handled = true;
        };
        b.MouseLeftButtonUp += (s, e) =>
        {
            bool ok = down && new Rect(b.RenderSize).Contains(e.GetPosition(b));
            down = false;
            if (b.IsMouseCaptured)
                b.ReleaseMouseCapture();
            e.Handled = true;
            ButtonFeedback(b, false, ok);
            if (ok)
                action();
        };
        b.LostMouseCapture += delegate
        {
            if (down)
                ButtonFeedback(b, false, false);
            down = false;
        };
        b.Focusable = true;
        b.KeyDown += (s, e) =>
        {
            if (e.Key == Key.Enter || e.Key == Key.Space)
            {
                e.Handled = true;
                ButtonFeedback(b, false, true);
                action();
            }
        };
    }
    // Expose the same navigation actions to keyboard users and Windows UI Automation
    // without replacing the custom hover, press and focus visuals.
    sealed class NavigationAction : Border
    {
        internal Action Activate;
        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this); }

        sealed class Peer : FrameworkElementAutomationPeer, IInvokeProvider
        {
            internal Peer(NavigationAction owner) : base(owner) { }
            protected override string GetClassNameCore() { return "Button"; }
            protected override AutomationControlType GetAutomationControlTypeCore() { return AutomationControlType.Button; }
            public override object GetPattern(PatternInterface pattern)
            {
                return pattern == PatternInterface.Invoke ? this : base.GetPattern(pattern);
            }
            public void Invoke()
            {
                var button = (NavigationAction)Owner;
                if (!button.IsEnabled)
                    throw new ElementNotEnabledException();
                button.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate {
                    if (button.IsVisible && button.IsEnabled)
                        button.Activate();
                }));
            }
        }
    }
    Border Btn(string label, Action click, string tip = "", bool icon = false, double w = 0, string navigation = null)
    {
        var t = icon ? Symbol(label, 16) : T(label, 13);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        Border b = navigation == null ? new Border() : new NavigationAction { Activate = click };
        if (navigation != null)
            AutomationProperties.SetAutomationId(b, navigation);
        b.Background = Brushes.Transparent;
        b.Child = t;
        b.CornerRadius = new CornerRadius(9);
        b.Padding = new Thickness(icon ? 7 : 10, 7, icon ? 7 : 10, 7);
        b.VerticalAlignment = VerticalAlignment.Center;
        if (w > 0)
            b.Width = w;
        else if (icon)
            b.Width = 34;
        if (tip != "")
            b.ToolTip = tip;
        AutomationProperties.SetName(b, tip == "" ? label : tip);
        b.MouseEnter += delegate
        {
            UiMotion.Hover(b, hover);
        };
        b.MouseLeave += delegate
        {
            UiMotion.Leave(b);
        };
        b.GotKeyboardFocus += delegate
        {
            b.Background = hover;
        };
        b.LostKeyboardFocus += delegate
        {
            b.Background = Brushes.Transparent;
        };
        ToolTipService.SetInitialShowDelay(b, 300);
        Tap(b, click);
        return b;
    }
    Border VRule()
    {
        return new Border { Height = 21, Width = 1, Background = line, Margin = new Thickness(7, 0, 7, 0),
                            VerticalAlignment = VerticalAlignment.Center };
    }
    void Add(DockPanel p, UIElement u, Dock d)
    {
        DockPanel.SetDock(u, d);
        p.Children.Add(u);
    }
    void Put(Grid p, UIElement u, int r, int c = 0)
    {
        Grid.SetColumn(u, c);
        Grid.SetRow(u, r);
        p.Children.Add(u);
    }
    void Rows(Grid g, params double[] heights)
    {
        foreach (double h in heights)
            g.RowDefinitions.Add(
                new RowDefinition { Height = h == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(h) });
    }
    void UpdateTime()
    {
        if (clock == null)
            return;
        var now = DateTime.Now;
        string hhmm = now.ToString("HH:mm");
        if (clock.Text == hhmm)
            return;
        clock.Text = hhmm;
        date.Text = now.ToString("M月d日  ddd", new System.Globalization.CultureInfo("zh-CN"));
    }
    void Status()
    {
        if (status == null)
            return;
        string str = (TrialWindow ? "独立试用" : activeDesk ? "桌面模式" : "预览模式") + "   ·   " + items.Count + " 项";
        if (status.Text != str)
            status.Text = str;
        bool fresh = DateTime.Now < expiry;
        if (!fresh)
            launching = false;
        bool arranging = sectionDrag != null && sectionDrag.active;
        bool inFooter = (launching || arranging) && launchingText != null;
        if (launchingText != null)
        {
            footerText.Visibility = inFooter ? Visibility.Hidden : Visibility.Visible;
            launchingText.Visibility = inFooter ? Visibility.Visible : Visibility.Collapsed;
            if (inFooter)
            {
                launchingText.MaxWidth = arranging ? Math.Min(Width * .75, 560) : Math.Min(Width * .46, 360);
                launchingText.Text = notice;
            }
        }
        if (toast != null)
        {
            toast.Visibility = fresh && !inFooter ? Visibility.Visible : Visibility.Collapsed;
            if (toast.Visibility == Visibility.Collapsed && toast.HasAnimatedProperties)
                toast.BeginAnimation(OpacityProperty, null);
            var text = (TextBlock)toast.Child;
            bool undoable = fresh && !inFooter && notice == undoNotice && history.Count != 0;
            toast.IsHitTestVisible = undoable;
            if (text.Text != notice)
            {
                text.Text = notice;
                if (undoable)
                {
                    text.Inlines.Clear();
                    text.Inlines.Add(new System.Windows.Documents.Run(notice.Substring(0, notice.Length - UndoSuffix.Length)));
                    text.Inlines.Add(new System.Windows.Documents.Run(UndoSuffix) { Foreground = accent });
                }
            }
        }
    }
    static readonly string[] outlines = {
        "M3,6 Q3,4 5,4 H10 L13,7 H20 Q22,7 22,9 V18 Q22,20 20,20 H5 Q3,20 3,18 Z M3,10 H22",
        "M6,3 H14 L19,8 V19 Q19,21 17,21 H6 Q4,21 4,19 V5 Q4,3 6,3 Z M14,3 V8 H19 M8,12 H15 M8,16 H14",
        "M8,6 L2,12 8,18 M16,6 L22,12 16,18 M14,3 L10,21",
        "M4,3 H9 V10 H3 V4 Q3,3 4,3 Z M14,3 H20 Q21,3 21,4 V10 H14 Z M3,14 H9 V21 H4 Q3,21 3,20 Z M14,14 H21 " +
            "V20 Q21,21 20,21 H14 Z",
        "M7,6 Q4,6 3,10 L1.8,16 Q1.8,19 4.5,19 Q6,19 9,15.5 H15 Q18,19 19.5,19 Q22.2,19 22.2,16 L21,10 Q20,6 " +
            "17,6 Z M6,10.9 H10 M8,9 V13 M15.5,11.9 H15.6 M18,9.7 H18.1",
        "M4,16 L16,4 Q18,2 20,4 Q22,6 20,8 L8,20 L3,21 Z M14,6 L18,10 M4,16 L8,20",
        "M12,3 L21,8 12,13 3,8 Z M3,12 L12,17 21,12 M3,16 L12,21 21,16"
    };
    static readonly Geometry[] icons = outlines
                                           .Select(z =>
                                                   {
                                                       var x = Geometry.Parse(z);
                                                       x.Freeze();
                                                       return x;
                                                   })
                                           .ToArray();
    Border GroupIcon(int id)
    {
        int i = id < 0 ? 1 : id < 6 ? id : 6;
        Brush col = GroupColor(id);
        var fill = (cfg.light ? B("#F7FAFF") : col).Clone();
        fill.Opacity = cfg.light ? .34 : .17;
        var stroke = col.Clone();
        stroke.Opacity = cfg.light ? .18 : .27;
        var path = new ShapePath { Data = icons[i],
                                   Width = 19,
                                   Height = 19,
                                   Stroke = col,
                                   StrokeThickness = 1.6,
                                   Stretch = Stretch.Uniform,
                                   StrokeLineJoin = PenLineJoin.Round,
                                   StrokeStartLineCap = PenLineCap.Round,
                                   StrokeEndLineCap = PenLineCap.Round,
                                   VerticalAlignment = VerticalAlignment.Center,
                                   HorizontalAlignment = HorizontalAlignment.Center };
        return new Border { Child = path,
                            Width = 32,
                            Height = 32,
                            BorderBrush = stroke,
                            BorderThickness = new Thickness(1),
                            Background = fill,
                            CornerRadius = new CornerRadius(10),
                            VerticalAlignment = VerticalAlignment.Center };
    }

    Item Codex
    {
        get {
            return items.FirstOrDefault(
                i => string.Equals(i.name, "Codex.lnk", StringComparison.OrdinalIgnoreCase));
        }
    }
    Border codexButton;
    void LayoutBoard()
    {
        FinishTransition();
        UiMotion.UserEnabled = cfg.animate && !motionFault && !safeMode;
        ClearSectionViews();
        QueueFrost();
        ClearSelection();
        Palette();
        root.Children.Clear();
        root.RowDefinitions.Clear();
        root.Background = null;
        dock = null;
        layoutButton = toast = null;
        launchingText = null;
        footerText = null;
        clock = null;
        date = null;
        status = null;
        search = null;
        codexButton = null;
        quickSlider = settingSlider = mistSlider = null;
        mistText = mistTitle = null;
        mistPill = null;
        mistChoices = null;
        samplePattern = null;
        quickText = settingText = null;
        sample = null;
        if (TrialWindow)
            Background = B(cfg.light ? "#DCE6EF" : "#10232E");
        if (backupOpen)
        {
            body.Children.Clear();
            root.Margin = new Thickness(8);
            RenderRecovery();
            return;
        }
        if (GuideOpen)
        {
            // No toolbar, dock or duplicate file targets until a mode is chosen.
            body.Children.Clear();
            root.Margin = new Thickness(8);
            root.Children.Add(guideFrame);
            return;
        }
        double margin = Width >= 1250 ? Width * .032 : Math.Max(5, Width * .017);
        root.Margin = new Thickness(margin, Math.Max(5, Height * .022), margin, Math.Max(4, Height * .012));
        if (focus)
        {
            var b = Chrome(Btn("\uE80F", ShowFocus, "展开栖屿 · F8", true), 6, 24);
            b.HorizontalAlignment = HorizontalAlignment.Center;
            b.VerticalAlignment = VerticalAlignment.Bottom;
            Put(root, b, 0);
            UiMotion.Pop(b.Child as FrameworkElement, 165, .9);
            return;
        }
        bool smallScreen = Height < 680;
        Rows(root, smallScreen ? 55 : 64, 0, smallScreen ? 61 : 74, smallScreen ? 1 : 27);
        var top = new Grid { Margin = new Thickness(7, 0, 7, 8) };
        var left = Row();
        left.HorizontalAlignment = HorizontalAlignment.Left;
        var time = Row();
        clock = T("", Width >= 1050 ? 26 : 22, null, true);
        clock.FontFamily = new FontFamily("Segoe UI Semibold");
        date = T("", 12.5, muted);
        date.Margin = new Thickness(11, 2, 0, 0);
        UpdateTime();
        time.Children.Add(clock);
        if (Width >= 1260)
            time.Children.Add(date);
        var ct = Chrome(time, 0, 17);
        ct.Height = smallScreen ? 47 : 56;
        ct.Padding = new Thickness(15, 0, 15, 0);
        left.Children.Add(ct);
        Item codex = Codex;
        if (codex != null && cfg.showCodex)
        {
            var r = Row();
            r.Children.Add(FileIcon(codex, 30));
            if (Width >= 960)
            {
                var tx = T("Codex", 14, null, true);
                tx.Margin = new Thickness(9, 0, 0, 0);
                r.Children.Add(tx);
            }
            var badge = Chrome(r, 0, 17);
            codexButton = badge;
            badge.Height = ct.Height;
            badge.Margin = new Thickness(10, 0, 0, 0);
            badge.Padding = new Thickness(13, 0, 13, 0);
            badge.ToolTip = "打开 Codex";
            AutomationProperties.SetName(badge, "打开 Codex");
            badge.glow = true;
            Tap(badge, delegate { Open(codex, badge); });
            badge.MouseRightButtonUp += (s, e) =>
            {
                e.Handled = true;
                Menu(codex, badge);
            };
            left.Children.Add(badge);
        }
        Put(top, left, 0);
        var input = new DockPanel();
        Add(input, Symbol("\uE721", 16, muted), Dock.Left);
        var ph = T(Width >= 1350 ? "搜索名称、后缀或拼音首字母" : "搜索桌面", 13, muted);
        ph.IsHitTestVisible = false;
        search = new TextBox { Text = query,
                               FontSize = 15,
                               Foreground = ink,
                               CaretBrush = ink,
                               Background = Brushes.Transparent,
                               BorderThickness = new Thickness(0),
                               VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(search, "搜索桌面");
        var field = new Grid { Margin = new Thickness(10, 0, 3, 0) };
        Put(field, ph, 0);
        Put(field, search, 0);
        var clear = Btn("\uE711", delegate {
            search.Clear();
            search.Focus();
        }, "清空", true);
        Add(input, clear, Dock.Right);
        var hintKey = new Border { Child = T("Ctrl  F", 11.5, muted),
                                   BorderThickness = new Thickness(1),
                                   BorderBrush = line,
                                   CornerRadius = new CornerRadius(6),
                                   Background = soft,
                                   VerticalAlignment = VerticalAlignment.Center,
                                   Padding = new Thickness(7, 3, 7, 3) };
        Add(input, hintKey, Dock.Right);
        Action hint = delegate
        {
            ph.Visibility = clear.Visibility = hintKey.Visibility = Visibility.Collapsed;
            if (search.Text == "")
            {
                ph.Visibility = Visibility.Visible;
                if (Width > 960)
                    hintKey.Visibility = Visibility.Visible;
            }
            else
                clear.Visibility = Visibility.Visible;
        };
        hint();
        search.TextChanged += delegate
        {
            hint();
            bool hadQuery = query != "";
            query = search.Text.Trim();
            setup = managing = allItems = false;
            detail = "";
            pages["@"] = 0;
            Draw();
            if (!hadQuery && query != "")
                RevealList(0, true);
            else if (hadQuery && query == "")
                BoardEntrance();
        };
        input.Children.Add(field);
        var ci = Chrome(input, 0, 17);
        ci.Padding = new Thickness(16, 0, 12, 0);
        ci.glow = true;
        ci.MouseLeftButtonDown += (s, e) =>
        {
            if (!search.IsKeyboardFocusWithin)
                search.Focus();
        };
        var tools = Row();
        if (Width >= 1000)
        {
            var adj = Row();
            if (Width >= 1190)
                adj.Children.Add(T("透明度", 12, muted));
            else
                adj.Children.Add(Symbol("\uE793", 15, muted));
            quickSlider = SliderControl(Width >= 1390 ? 116 : Width >= 1190 ? 94 : 76);
            var adjust = new Grid { Margin = new Thickness(6, 0, 0, 0) };
            Put(adjust,
                new Border { Height = 25, CornerRadius = new CornerRadius(9), Background = sliderBacking,
                             IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center },
                0);
            Put(adjust, quickSlider, 0);
            adj.Children.Add(adjust);
            quickText = T((100 - cfg.opacity) + "%", 12, cfg.light ? ink : accent, true);
            quickText.Width = 38;
            quickText.TextAlignment = TextAlignment.Center;
            adj.Children.Add(quickText);
            tools.Children.Add(adj);
            tools.Children.Add(VRule());
        }
        tools.Children.Add(Btn("\uE708", ShowFocus, "留白 · F8", true));
        layoutButton = Btn("", SwitchView, "", true);
        SyncLayoutButton();
        tools.Children.Add(layoutButton);
        tools.Children.Add(Btn("\uE713", delegate {
            if (setup)
                FocusMode(false);
            else
                Settings();
        }, "偏好设置 · Ctrl + ,", true, navigation: "OpenSettings"));
        tools.Children.Add(Btn("\uE921", HidePanel, TrialWindow || preview ? "最小化 · Esc" : "收起到托盘 · Esc", true));
        var tc = Chrome(tools, 0, 17);
        tc.Padding = new Thickness(Width >= 1190 ? 15 : 9, 0, 7, 0);
        tc.HorizontalAlignment = HorizontalAlignment.Right;
        Put(top, tc, 0);
        double tw = Width - 2 * margin - 14;
        var inf = new Size(double.PositiveInfinity, double.PositiveInfinity);
        tc.Measure(inf);
        left.Measure(inf);
        double avail = Math.Max(30, tw - tc.DesiredSize.Width - left.DesiredSize.Width - 24);
        ci.Width = Math.Min(420, Math.Min(avail, Width * .32));
        double sx = Math.Max(left.DesiredSize.Width + 12,
                             Math.Min((tw - ci.Width) / 2, tw - tc.DesiredSize.Width - ci.Width - 12));
        ci.Margin = new Thickness(sx, 0, 0, 0);
        ci.HorizontalAlignment = HorizontalAlignment.Left;
        Put(top, ci, 0);
        Put(root, top, 0);
        body = new Grid();
        body.SizeChanged += WorkspaceResized;
        Put(root, body, 1);
        status = T("", 11.5, muted);
        if (!smallScreen)
        {
            var foot = Row();
            foot.Children.Add(status);
            if (Width > 900)
                foot.Children.Add(
                    T("     ·     " + (preview ? "临时预览" : TrialWindow ? "数据与正式版分开保存" : hot ? "Ctrl + Alt + 空格   唤起" : "双击托盘唤起") +
                          (cfg.doubleBlank && mouseReady ? "     ·     双击空白处隐藏或唤出     ·     F6   布局"
                                                         : "     ·     F6   布局     ·     F8   留白"),
                      11.5, muted));
            footerText = foot;
            var footer = new Grid();
            Put(footer, foot, 0);
            launchingText = T("", 12, accent, true);
            launchingText.Visibility = Visibility.Collapsed;
            launchingText.HorizontalAlignment = HorizontalAlignment.Center;
            launchingText.MaxWidth = Math.Min(Width * .46, 360);
            Put(footer, launchingText, 0);
            var cf = Chrome(footer, 0, 13);
            cf.Padding = new Thickness(14, 0, 14, 0);
            cf.HorizontalAlignment = HorizontalAlignment.Center;
            Put(root, cf, 3);
        }
        toast = Shell(T("", 13, ink, true), 12, 14, prefsSkin);
        toast.HorizontalAlignment = HorizontalAlignment.Center;
        toast.VerticalAlignment = VerticalAlignment.Bottom;
        Panel.SetZIndex(toast, 12);
        toast.Margin = new Thickness(0, 0, 0, 6);
        toast.IsHitTestVisible = false;
        Tap(toast, delegate {
            if (toast != null && toast.IsHitTestVisible && notice == undoNotice)
                UndoLayout();
        });
        toast.Focusable = false;
        Put(root, toast, 1);
        Status();
        Draw();
    }
    GlassBorder Section(string group, List<Item> data, bool full, SectionView view = null)
    {
        int id = AllGroups().IndexOf(group);
        var card = Card(null, SectionInset(), 20);
        card.Margin = new Thickness(7);
        card.glow = true;
        card.mark = id;
        if (id >= 0)
        {
            var c = GroupColor(id).Clone();
            c.Opacity = .72;
            card.glowColor = c;
        }
        if (!full)
        {
            view.card = card;
            Accept(card, group);
        }
        WirePageGesture(card);
        card.MouseWheel += (s, e) =>
        {
            if (sectionDrag != null || pan != null || locked)
            {
                e.Handled = true;
                return;
            }
            e.Handled = WheelPage(card, -e.Delta, false, unchecked((uint)e.Timestamp));
        };
        if (full)
            card.Child = SectionContent(group, data, null);
        return card;
    }
    int SectionInset()
    {
        return Width < 1150 || Height < 720 ? 8 : 12;
    }
    int FullColumns()
    {
        return Math.Max(1, (int)(Width * .88 / 320));
    }
    int FullRows()
    {
        return Math.Max(1, (int)((Height * .94 - 257) / 65));
    }
    void TurnPage(string key, int total, int delta)
    {
        if (pan != null)
            FinishPage();
        int page = pages.ContainsKey(key) ? Math.Min(pages[key], total - 1) : 0;
        pages[key] = (page + delta % total + total) % total;
        ChangePage(key, delta);
    }
    UniformGrid FileGrid(List<Item> data, int rows, int cols, int index, bool full)
    {
        var grid = new FileRows { Rows = rows, Columns = cols, caption = surface.Caption, wide = full };
        int size = rows * cols;
        foreach (var item in data.Skip(index * size).Take(size))
            grid.Children.Add(Tile(item, false, full));
        return grid;
    }
    DockPanel SectionContent(string group, List<Item> data, SectionView view)
    {
        bool full = view == null;
        int id = AllGroups().IndexOf(group);
        double width = full ? Width : view.frame.Width;
        bool narrow = !full && width < 275;
        var parts = new SectionParts();
        var box = new DockPanel { Tag = parts };
        bool shortScreen = Height < 720;
        var head = new DockPanel { Height = shortScreen ? 34 : 40, Margin = new Thickness(3, 0, 0, 0),
                                  Background = Brushes.Transparent };
        if (full)
            Add(head, Btn("\uE72B", ReturnFromSection, "返回", true), Dock.Left);
        if (!narrow && id >= 0)
            Add(head, parts.icon = GroupIcon(id), Dock.Left);
        else if (id < 0)
            Add(head, Symbol(allItems ? "\uE80A" : "\uE721", 18, accent), Dock.Left);
        var title = Readable(T(group == "" ? (allItems ? "全部项目" : "搜索结果") : group,
                               Width < 1100 || narrow ? 14 : 15, ink, true));
        parts.title = title;
        title.Margin = new Thickness(narrow ? 1 : 10, 0, 1, 0);
        title.ToolTip = full ? "返回分区" : group + "  ·  单击展开，拖动移动，右键管理";
        if (full)
            Tap(title, ReturnFromSection);
        else
            EnableSectionKeyboard(title, view.spec);
        int cols = full ? FullColumns() : view.columns;
        int rows = full ? FullRows() : view.rows;
        int size = cols * rows;
        string key = full ? "@" + group : group;
        int total = Math.Max(1, (data.Count + size - 1) / size);
        int page = pages.ContainsKey(key) ? Math.Min(pages[key], total - 1) : 0;
        parts.pageIndex = page;
        parts.pageCount = total;
        parts.pageKey = key;
        parts.pageFactory = index => FileGrid(data, rows, cols, index, full);
        var nav = Row();
        if (total > 1)
        {
            double span = narrow ? 22 : width < 345 ? 24 : 27;
            var prev = Btn("\uE76B", delegate { TurnPage(key, total, -1); }, "上一页", true, span);
            ((TextBlock)prev.Child).FontSize = 11.5;
            prev.Padding = new Thickness(2, 5, 2, 5);
            var after = Btn("\uE76C", delegate { TurnPage(key, total, 1); }, "下一页", true, span);
            ((TextBlock)after.Child).FontSize = 11.5;
            after.Padding = prev.Padding;
            nav.Children.Add(prev);
            if (width >= 312 || full)
            {
                parts.labelWidth = 29 + (total.ToString().Length - 1) * 15;
                var caption = new Grid { Width = parts.labelWidth, Height = 28, Background = Brushes.Transparent,
                    Cursor = Cursors.ScrollWE, ToolTip = "左右拖动页码或文件间的空白处翻页，短拖可预览" };
                parts.pageGrip = caption;
                parts.pageLabel = T("", 11.5, muted);
                parts.pageLabel.TextAlignment = TextAlignment.Center;
                parts.pageLabel.TextTrimming = TextTrimming.None;
                caption.Children.Add(Readable(parts.pageLabel));
                parts.pageMarker = new Border { Height = 2, Width = 9, CornerRadius = new CornerRadius(1),
                    Background = accent, Opacity = 0, RenderTransform = new TranslateTransform(),
                    VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center };
                caption.Children.Add(parts.pageMarker);
                SetPageCaption(parts, page, total, false);
                nav.Children.Add(caption);
            }
            nav.Children.Add(after);
        }
        if (!full)
        {
            if (width >= 377)
                nav.Children.Add(Btn("\uE8A7", delegate { ExpandSection(group); }, "展开全部", true, 30));
            Border more = null;
            more = Btn("\uE712", delegate { ShowSectionMenu(view, more); }, "管理「" + group + "」分类栏", true,
                       narrow ? 25 : 30);
            more.Padding = new Thickness(3, 5, 3, 5);
            nav.Children.Add(more);
            view.header = head;
            view.tools = nav;
        }
        parts.navigation = nav;
        if (full)
            parts.back = (FrameworkElement)head.Children[0];
        Add(head, nav, Dock.Right);
        var titleArea = new DockPanel { LastChildFill = false };
        Add(titleArea, title, Dock.Left);
        if (width >= 345 || full)
        {
            var n = new Border { Background = cfg.light ? B("#55EFF5FC") : well,
                                 BorderBrush = cfg.light ? B("#15172D47") : null,
                                 BorderThickness = new Thickness(cfg.light ? 1 : 0),
                                 CornerRadius = new CornerRadius(8),
                                 Child = T(data.Count.ToString(), 11.5, muted, true),
                                 VerticalAlignment = VerticalAlignment.Center,
                                 Margin = new Thickness(7, 0, 0, 0),
                                 Padding = cfg.light ? new Thickness(6, 1, 6, 1) : new Thickness(7, 2, 7, 2) };
            parts.counter = n;
            Add(titleArea, n, Dock.Left);
        }
        head.Children.Add(titleArea);
        Add(box, head, Dock.Top);
        var rule = new LinearGradientBrush(
            new GradientStopCollection { new GradientStop(((SolidColorBrush)line).Color, 0),
                                         new GradientStop(((SolidColorBrush)line).Color, .57),
                                         new GradientStop(Colors.Transparent, 1) },
            0);
        rule.Opacity = .88;
        Add(box,
            new Border { Height = 1, Margin = new Thickness(4, shortScreen ? 3 : 7, 4, shortScreen ? 2 : 6),
                         Background = rule },
            Dock.Top);
        if (data.Count == 0)
        {
            var empty = Readable(
                T(group == "" ? "未找到匹配项，试试其他名称或扩展名" : "右键项目即可归入这个分区", 13, muted));
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            box.Children.Add(empty);
        }
        else
            box.Children.Add(FileGrid(data, rows, cols, page, full));
        parts.rule = (FrameworkElement)box.Children[1];
        parts.files = (FrameworkElement)box.Children[2];
        return box;
    }
}

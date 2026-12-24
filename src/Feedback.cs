using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Collections.Generic;

sealed class ActionTile : Border
{
    public Item Entry;
    public FrameworkElement Artwork;
    public bool selected, pressed, quick;
    public TranslateTransform lift;
    public void PrepareQuick()
    {
        quick = true;
        var el = Child as FrameworkElement;
        if (el != null)
        {
            lift = new TranslateTransform();
            el.RenderTransform = lift;
        }
    }
    public void Lift(double position, int ms)
    {
        if (lift == null || !UiMotion.Enabled)
            return;
        var a = new DoubleAnimation(position, TimeSpan.FromMilliseconds(ms)) {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        lift.BeginAnimation(TranslateTransform.YProperty, a);
    }
    public void Flick()
    {
        if (lift == null || !UiMotion.Enabled)
            return;
        var a = new DoubleAnimationUsingKeyFrames();
        a.KeyFrames.Add(new LinearDoubleKeyFrame(lift.Y, TimeSpan.Zero));
        a.KeyFrames.Add(new EasingDoubleKeyFrame(ActualHeight < 43 ? -3 : -5, TimeSpan.FromMilliseconds(105),
                                                 new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        a.KeyFrames.Add(new EasingDoubleKeyFrame(IsMouseOver ? -1.5 : 0, TimeSpan.FromMilliseconds(270),
                                                 new QuadraticEase { EasingMode = EasingMode.EaseInOut }));
        lift.BeginAnimation(TranslateTransform.YProperty, a);
    }
    public Brush activeColor, receiving;
    public static readonly DependencyProperty FlashProperty = DependencyProperty.Register(
        "Flash", typeof(double), typeof(ActionTile),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Flash
    {
        get {
            return (double)GetValue(FlashProperty);
        }
        set {
            SetValue(FlashProperty, value);
        }
    }
    public void SetState(bool isSelected, bool isPressed)
    {
        if (selected == isSelected && pressed == isPressed)
            return;
        selected = isSelected;
        pressed = isPressed;
        InvalidateVisual();
    }
    public void Launched()
    {
        BeginAnimation(FlashProperty, null);
        var a = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        a.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, TimeSpan.Zero));
        a.KeyFrames.Add(new LinearDoubleKeyFrame(1, TimeSpan.FromMilliseconds(quick ? 600 : 430)));
        if (UiMotion.Enabled)
            a.KeyFrames.Add(new LinearDoubleKeyFrame(0, TimeSpan.FromMilliseconds(quick ? 1230 : 1050)));
        else
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, TimeSpan.FromMilliseconds(750)));
        BeginAnimation(FlashProperty, a);
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth < 5 || ActualHeight < 5)
            return;
        var frame = new Rect(1, 1, ActualWidth - 2, ActualHeight - 2);
        var glow = Flash;
        if (receiving != null)
        {
            // Grow only the painted outline. The icon must not change its cell or padding.
            frame.Inflate(0, 3);
            dc.DrawRoundedRectangle(receiving, null, frame, 11, 11);
        }
        if (quick)
            frame.Inflate(-1, -.5);
        if (selected || pressed || glow > 0)
        {
            dc.PushOpacity(pressed ? (quick ? .42 : .36) : selected ? .19 : (quick ? .27 : .19) * glow);
            dc.DrawRoundedRectangle(activeColor, null, frame, 11, 11);
            dc.Pop();
            dc.PushOpacity(pressed ? 1 : selected ? .90 : glow);
            dc.DrawRoundedRectangle(null, new Pen(activeColor, pressed ? 2 : 1.45), frame, 11, 11);
            dc.Pop();
        }
        if (glow > 0)
        {
            double span = Math.Min(30, ActualWidth * .52) * (quick ? .47 + .53 * glow : 1);
            double x = (ActualWidth - span) / 2;
            dc.PushOpacity(glow);
            double y = ActualHeight - (quick ? 4.5 : 3.5);
            if (quick)
            {
                dc.PushOpacity(.31);
                dc.DrawRoundedRectangle(activeColor, null, new Rect(x - 3, y - 2, span + 6, 7), 3.5, 3.5);
                dc.Pop();
            }
            dc.DrawRoundedRectangle(activeColor, null, new Rect(x, y, span, 3.5), 1.7, 1.7);
            dc.Pop();
        }
    }
}

partial class Qiyu
{
    ActionTile selectedTile;
    string recentOpen = "";
    DateTime recentOpenTime;
    OpenMode recentMode;
    bool CanLaunch(string path, DateTime now, OpenMode mode = OpenMode.Normal)
    {
        if (mode == recentMode && PathEqual(path, recentOpen) && now >= recentOpenTime &&
            (now - recentOpenTime).TotalMilliseconds < 650)
            return false;
        recentMode = mode;
        recentOpen = path;
        recentOpenTime = now;
        return true;
    }
    static ScaleTransform GetScale(FrameworkElement el)
    {
        var s = el.RenderTransform as ScaleTransform;
        if (s == null || s.IsFrozen)
        {
            el.RenderTransformOrigin = new Point(.5, .5);
            s = new ScaleTransform(1, 1);
            el.RenderTransform = s;
        }
        return s;
    }
    static void ScaleTo(FrameworkElement el, double to, int millis)
    {
        if (el == null || !UiMotion.Enabled)
            return;
        var scale = GetScale(el);
        var anim = new DoubleAnimation(to, TimeSpan.FromMilliseconds(millis)) {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
    }
    static void Bounce(FrameworkElement el, bool large)
    {
        if (el == null || !UiMotion.Enabled)
            return;
        var scale = GetScale(el);
        var anim = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(scale.ScaleX, TimeSpan.Zero));
        if (scale.ScaleX > .97)
            anim.KeyFrames.Add(new LinearDoubleKeyFrame(large ? .89 : .95, TimeSpan.FromMilliseconds(30)));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(large ? 1.095 : 1.038, TimeSpan.FromMilliseconds(100),
                                                    new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(1, TimeSpan.FromMilliseconds(220),
                                                    new QuadraticEase { EasingMode = EasingMode.EaseInOut }));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
    }
    void ClearSelection()
    {
        if (selectedTile != null)
            selectedTile.SetState(false, false);
        selectedTile = null;
    }
    void BeginTilePress(ActionTile tile)
    {
        if (selectedTile != tile)
            ClearSelection();
        tile.SetState(tile.selected, true);
        tile.Lift(1.5, 45);
        ScaleTo(tile.Artwork, tile.quick ? .80 : .85, 55);
    }
    void EndTilePress(ActionTile tile, bool accepted, bool keep)
    {
        if (accepted)
        {
            if (keep)
            {
                ClearSelection();
                selectedTile = tile;
            }
            tile.SetState(keep, false);
            Bounce(tile.Artwork, true);
            tile.Flick();
        }
        else
        {
            tile.SetState(tile.selected, false);
            tile.Lift(0, 100);
            ScaleTo(tile.Artwork, 1, 100);
        }
    }
    static FrameworkElement ButtonFace(FrameworkElement button)
    {
        var border = button as Border;
        return border == null ? button : (border.Child as FrameworkElement) ?? button;
    }
    void ButtonFeedback(FrameworkElement b, bool press, bool accepted)
    {
        var tile = b as ActionTile;
        if (tile != null)
        {
            if (press)
                BeginTilePress(tile);
            else
                EndTilePress(tile, accepted, false);
            return;
        }
        var face = ButtonFace(b);
        if (press)
            ScaleTo(face, b.ActualWidth > 110 ? .96 : .88, 50);
        else if (accepted)
            Bounce(face, false);
        else
            ScaleTo(face, 1, 85);
        var glass = b as GlassBorder;
        if (glass != null)
            glass.BorderBrush = press ? accent : glass.resting;
    }
    ActionTile DockFolder()
    {
        var icon = Symbol("\uE838", 17);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var wrap = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        wrap.Children.Add(icon);
        var folder = new ActionTile { Child = wrap,
                                      Artwork = icon,
                                      activeColor = accent,
                                      Height = Height < 680 ? 39 : 50,
                                      Width = 40,
                                      CornerRadius = new CornerRadius(12),
                                      Background = Brushes.Transparent,
                                      ToolTip = "打开桌面文件夹" };
        folder.PrepareQuick();
        System.Windows.Automation.AutomationProperties.SetName(folder, "打开桌面文件夹");
        QuickHover(folder);
        Tap(folder, delegate {
            if (!CanLaunch(roots[0], DateTime.UtcNow))
                return;
            folder.Launched();
            LaunchNotice("桌面文件夹");
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate {
                                       if (!closing)
                                           Explore(roots[0], false);
                                   }));
        });
        return folder;
    }
    void QuickHover(ActionTile tile)
    {
        tile.MouseEnter += delegate
        {
            UiMotion.Hover(tile, hover);
            if (!tile.pressed && tile.Flash == 0)
            {
                tile.Lift(-1.5, 115);
                ScaleTo(tile.Artwork, 1.06, 115);
            }
        };
        tile.MouseLeave += delegate
        {
            UiMotion.Leave(tile);
            if (!tile.pressed)
            {
                tile.Lift(0, 140);
                ScaleTo(tile.Artwork, 1, 125);
            }
        };
    }
    void ShowLaunch(Item item, Border source, OpenMode mode = OpenMode.Normal)
    {
        var tile = source as ActionTile;
        if (tile != null)
            tile.Launched();
        if (source == codexButton && source != null)
        {
            var badge = (GlassBorder)source;
            badge.BorderBrush = accent;
            var end = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(810) };
            end.Tick += delegate
            {
                end.Stop();
                badge.BorderBrush = badge.resting;
            };
            end.Start();
        }
        LaunchNotice(item.Display, mode);
    }
    void LaunchNotice(string title, OpenMode mode = OpenMode.Normal)
    {
        launching = true;
        notice = (mode == OpenMode.ChooseApp       ? "选择打开方式   "
                  : mode == OpenMode.Administrator ? "请求管理员权限   "
                                                   : "正在打开   ") +
                 title;
        expiry = DateTime.Now.AddMilliseconds(1350);
        Status();
        if (toast != null)
        {
            toast.MaxWidth = Math.Min(440, Width * .6);
            if (UiMotion.Enabled)
            {
                var anim = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
                anim.KeyFrames.Add(new LinearDoubleKeyFrame(.74, TimeSpan.Zero));
                anim.KeyFrames.Add(new LinearDoubleKeyFrame(1, TimeSpan.FromMilliseconds(95)));
                anim.KeyFrames.Add(new LinearDoubleKeyFrame(1, TimeSpan.FromMilliseconds(1050)));
                anim.KeyFrames.Add(new LinearDoubleKeyFrame(0, TimeSpan.FromMilliseconds(1350)));
                var current = expiry;
                anim.Completed += delegate
                {
                    if (launching && current == expiry)
                    {
                        expiry = DateTime.MinValue;
                        Status();
                    }
                };
                UIElement target = (UIElement)launchingText ?? toast;
                target.BeginAnimation(OpacityProperty, anim);
            }
        }
    }
}

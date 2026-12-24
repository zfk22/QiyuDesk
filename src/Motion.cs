using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

// Short, compositor-friendly accents never own navigation, input or launch timing.
static class UiMotion
{
    public static bool UserEnabled = true;
    public static bool Enabled
    {
        get { return UserEnabled && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast; }
    }
    public static void From(Animatable target, DependencyProperty property, double from, double to, int ms, int delay = 0)
    {
        if (Enabled)
            target.BeginAnimation(property, Curve(from, to, ms, delay));
    }
    internal static DoubleAnimationUsingKeyFrames Curve(double from, double to, int duration, int delay)
    {
        var a = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, TimeSpan.Zero));
        if (delay > 0)
            a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, TimeSpan.FromMilliseconds(delay)));
        a.KeyFrames.Add(new EasingDoubleKeyFrame(to, TimeSpan.FromMilliseconds(duration + delay),
                                                 new CubicEase { EasingMode = EasingMode.EaseOut }));
        a.Freeze();
        return a;
    }
    public static void Fade(UIElement element, double from, int ms, int delay = 0)
    {
        if (Enabled && element != null)
            element.BeginAnimation(UIElement.OpacityProperty, Curve(from, 1, ms, delay));
    }
    // Dedicated wrappers only. Individual file artwork keeps its own click transform.
    public static void Enter(FrameworkElement element, double x, double y, int ms, int delay = 0, double alpha = .1)
    {
        if (!Enabled || element == null)
            return;
        var slide = new TranslateTransform();
        element.RenderTransform = slide;
        if (x != 0)
            From(slide, TranslateTransform.XProperty, x, 0, ms, delay);
        if (y != 0)
            From(slide, TranslateTransform.YProperty, y, 0, ms, delay);
        Fade(element, alpha, Math.Min(ms, 165), delay);
    }
    public static void Pop(FrameworkElement element, int ms, double start)
    {
        if (!Enabled || element == null)
            return;
        var scale = new ScaleTransform();
        element.RenderTransformOrigin = new Point(.5, .5);
        element.RenderTransform = scale;
        From(scale, ScaleTransform.ScaleXProperty, start, 1, ms);
        From(scale, ScaleTransform.ScaleYProperty, start, 1, ms);
        Fade(element, .32, ms);
    }
    public static void Hover(Border b, Brush highlighted)
    {
        if (!Enabled || !(highlighted is SolidColorBrush))
        {
            b.Background = highlighted;
            return;
        }
        var old = b.Background as SolidColorBrush;
        double current = old != null && !old.IsFrozen ? old.Opacity : 0;
        var brush = ((SolidColorBrush)highlighted).CloneCurrentValue();
        b.Background = brush;
        From(brush, Brush.OpacityProperty, current, 1, 105);
    }
    public static void Leave(Border b)
    {
        var brush = b.Background as SolidColorBrush;
        if (!Enabled || brush == null || brush.IsFrozen)
        {
            b.Background = Brushes.Transparent;
            return;
        }
        double current = brush.Opacity;
        brush.BeginAnimation(Brush.OpacityProperty, null);
        brush.Opacity = 0;
        From(brush, Brush.OpacityProperty, current, 0, 115);
    }
    public static void Menu(ContextMenu menu)
    {
        menu.Opened += delegate { Enter(menu, 0, -5, 128, 0, .42); };
    }
}

partial class Qiyu
{
    // One reversible timeline per window. Never keep a permanent render listener.
    enum MotionKind { Detail, Layout, Visibility, Removal }
    sealed class TimelineRun
    {
        public MotionKind kind;
        public bool forward;
        public double position, duration, start, forwardMs, backwardMs;
        public readonly Stopwatch time = new Stopwatch();
        public Action<double> sample;
        public Action<bool> settle;
        public Action<bool> changing;
        public string name;
        public int samples;
        public long workTicks;
        public readonly List<int> stamps = test ? new List<int>() : null;
    }
    TimelineRun transition;
    DispatcherTimer motionDeadline;
    bool motionFault;
    int liveClocks, lastMotionSamples;
    bool MotionReady
    {
        get { return UiMotion.Enabled && !motionFault && !closing && IsVisible &&
                     WindowState == WindowState.Normal && !locked && sectionDrag == null; }
    }
    static double Between(double a, double b, double p) { return a + (b - a) * p; }
    static double FadeRange(double t, double start, double end)
    {
        double x = Bound((t - start) / (end - start), 0, 1);
        return x * x * (3 - 2 * x);
    }
    // Zero speed at either end. More travel in the first half and a gentle brake.
    static double Travel(double t)
    {
        double k = 1 - t;
        return 1 - k * k * k * k * (1 + 4 * t);
    }
    void StartTransition(TimelineRun run, bool forward, int ms, int reverseMs = 0)
    {
        FinishTransition();
        transition = run;
        run.position = forward ? 0 : 1;
        run.forwardMs = ms;
        run.backwardMs = reverseMs > 0 ? reverseMs : ms;
        run.duration = forward ? run.forwardMs : run.backwardMs;
        run.forward = forward;
        try
        {
            run.changing(forward);
            run.sample(run.position);
            QueueFrost();
            if (!MotionReady)
            {
                FinishTransition();
                return;
            }
            CompositionTarget.Rendering += RenderTransition;
            liveClocks++;
            StartDeadline(run);
        }
        catch (Exception e)
        {
            MotionFailure(e);
        }
    }
    void StartDeadline(TimelineRun run)
    {
        run.start = run.position;
        run.time.Restart();
        if (motionDeadline == null)
        {
            motionDeadline = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(680) };
            motionDeadline.Tick += delegate { FinishTransition(); };
        }
        motionDeadline.Stop();
        motionDeadline.Start();
    }
    void ReverseTransition()
    {
        var run = transition;
        if (run == null)
            return;
        run.forward = !run.forward;
        run.duration = run.forward ? run.forwardMs : run.backwardMs;
        run.changing(run.forward);
        StartDeadline(run);
    }
    void RenderTransition(object sender, EventArgs e)
    {
        var run = transition;
        if (run == null)
            return;
        try
        {
            double step = run.time.Elapsed.TotalMilliseconds / run.duration;
            double t = run.start + (run.forward ? step : -step);
            if (!MotionReady || t >= 1 || t <= 0 && !run.forward)
            {
                FinishTransition();
                return;
            }
            run.position = Bound(t, 0, 1);
            long start = test ? Stopwatch.GetTimestamp() : 0;
            run.sample(run.position);
            run.samples++;
            FollowMotion();
            if (test)
            {
                run.workTicks += Stopwatch.GetTimestamp() - start;
                run.stamps.Add((int)run.time.ElapsedMilliseconds);
            }
        }
        catch (Exception ex)
        {
            MotionFailure(ex);
        }
    }
    void UnsubscribeTransition()
    {
        if (motionDeadline != null)
            motionDeadline.Stop();
        if (liveClocks > 0)
        {
            CompositionTarget.Rendering -= RenderTransition;
            liveClocks--;
        }
        transition = null;
    }
    void FinishTransition()
    {
        FinishPage();
        var run = transition;
        if (run == null)
            return;
        UnsubscribeTransition();
        run.time.Stop();
        lastMotionSamples = run.samples;
        try
        {
            run.settle(run.forward);
            if (!closing)
                QueueFrost();
        }
        catch (Exception ex)
        {
            MotionFailure(ex);
        }
    }
    void MotionFailure(Exception error)
    {
        // An animation failure must never leave an invisible or unclickable desktop.
        UnsubscribeTransition();
        motionFault = true;
        Log("Motion", error);
        root.Opacity = 1;
        root.IsHitTestVisible = true;
        if (closing)
            return;
        gestureHidden = !IsVisible;
        LayoutBoard();
    }
    void FollowMotion()
    {
        if (!ShowFrost || frost == null)
            return;
        try
        {
            frost.Animate(root.Opacity);
        }
        catch (Exception ex)
        {
            FrostFailed(ex);
        }
    }
    void ToggleBlank()
    {
        if (transition != null && transition.kind == MotionKind.Visibility)
        {
            ReverseTransition();
            return;
        }
        FinishTransition();
        bool show = !IsVisible || gestureHidden || WindowState == WindowState.Minimized || focus;
        if (show)
            ToggleBlankNow();
        if (!MotionReady)
        {
            if (!show)
                ToggleBlankNow();
            return;
        }
        requestedFront = false;
        StopLaunchWatch();
        panelClicks.Reset();
        wallpaperClicks.Reset();
        FadeDesktop(show, delegate
        {
            gestureHidden = true;
            FlushChanges();
            if (IsVisible)
                Hide();
            onDesktop = true;
        });
    }
    void FadeDesktop(bool show, Action conceal)
    {
        // The masks follow root opacity. Move only the content within the
        // glass, keeping window bounds, toolbar, dock and slider stationary.
        var rows = views.Select(v => new Piece((FrameworkElement)v.card.Child, true) {
            enter = (v.spec.slot % 6 / 3) * .10
        }).ToArray();
        var run = new TimelineRun {
            kind = MotionKind.Visibility,
            changing = visible => { root.IsHitTestVisible = visible; },
            sample = progress =>
            {
                root.Opacity = FadeRange(progress, 0, 1);
                foreach (var row in rows)
                {
                    double t = FadeRange(progress, row.enter, 1);
                    row.offset.Y = (t - 1) * 8;
                    row.element.Opacity = row.opacity * (.58 + .42 * t);
                }
            },
            settle = visible =>
            {
                foreach (var row in rows)
                    row.Restore();
                root.Opacity = 1;
                root.IsHitTestVisible = true;
                if (!visible && !closing)
                    conceal();
            }
        };
        StartTransition(run, show, 190, 150);
    }
    void BoardEntrance(int direction = 0)
    {
        if (!MotionReady)
            return;
        foreach (var view in views)
        {
            int delay = (view.spec.slot % 3) * 13 + (view.spec.slot % 6 / 3) * 15;
            UiMotion.Enter(view.card.Child as FrameworkElement, direction * 22, direction == 0 ? 8 : 0, 195, delay, .42);
        }
    }
    void ShowFocus()
    {
        if (transition != null && transition.kind == MotionKind.Visibility)
        {
            FinishTransition();
            if (!IsVisible)
                return;
        }
        FinishTransition();
        if (!focus && MotionReady)
            FadeDesktop(false, delegate { FocusMode(true); });
        else
        {
            FocusMode(!focus);
            if (!focus)
                BoardEntrance();
        }
    }
    static SectionParts ReadParts(GlassBorder b)
    {
        var child = b == null ? null : b.Child as FrameworkElement;
        return child == null ? null : child.Tag as SectionParts;
    }
    void RevealList(int direction, bool first)
    {
        if (!MotionReady)
            return;
        var card = body.Children.OfType<GlassBorder>().FirstOrDefault();
        var parts = ReadParts(card);
        if (parts == null)
            return;
        if (first)
            UiMotion.Enter(card.Child as FrameworkElement, 0, 7, 155, 0, .5);
        RevealFiles(parts, direction);
    }
    void RevealFiles(SectionParts parts, int direction)
    {
        if (!MotionReady || parts == null || parts.files == null)
            return;
        var group = parts.files as UniformGrid;
        if (group == null)
        {
            UiMotion.Enter(parts.files, 0, 8, 160);
            return;
        }
        int index = 0;
        foreach (var cell in group.Children.OfType<ActionTile>())
        {
            int row = index++ / Math.Max(1, group.Columns);
            UiMotion.Enter(cell, direction * 19, direction == 0 ? 9 : 0, 177, Math.Min(64, row * 11), .18);
        }
    }
    void WakeSection(SectionLayout section)
    {
        var view = views.FirstOrDefault(v => v.spec == section);
        if (view != null && MotionReady)
            UiMotion.Enter((FrameworkElement)view.card.Child, 0, 10, 203, 0, .18);
    }
    void FileArrival(Item item)
    {
        if (!MotionReady)
            return;
        var v = views.FirstOrDefault(x => x.spec.name == item.group);
        if (v == null)
            return;
        var parts = ReadParts(v.card);
        var grid = parts == null ? null : parts.files as UniformGrid;
        var tile = grid == null ? null : grid.Children.OfType<ActionTile>().FirstOrDefault(x => x.Entry == item);
        if (tile != null)
        {
            UiMotion.Enter(tile, 0, -7, 175, 0, .56);
            tile.Launched();
        }
        else if (parts != null && parts.counter != null)
            UiMotion.Pop(parts.counter, 185, .78);
    }
}

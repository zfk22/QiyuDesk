using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

partial class Qiyu
{
    // Only the two file grids participate in a flip. Keep the card, other
    // sections, app bar and blur masks live for fast wheel and arrow input.
    sealed class PageSlide
    {
        public DockPanel panel;
        public Grid layer;
        public FrameworkElement current, previous;
    }
    PageSlide pageSlide;
    void FinishPage()
    {
        var page = pageSlide;
        if (page == null)
            return;
        pageSlide = null;
        page.previous.BeginAnimation(OpacityProperty, null);
        page.current.BeginAnimation(OpacityProperty, null);
        page.current.RenderTransform = Transform.Identity;
        page.layer.Children.Clear();
        if (page.layer.Parent == page.panel)
        {
            page.panel.Children.Remove(page.layer);
            page.panel.Children.Add(page.current);
        }
    }
    void ChangePage(string key, int direction)
    {
        FinishTransition();
        ClearSelection();
        bool full = detail != "" || allItems || query != "";
        var v = full ? null : views.FirstOrDefault(x => x.spec.name == key);
        var card = full ? body.Children.OfType<GlassBorder>().FirstOrDefault() : v == null ? null : v.card;
        var before = ReadParts(card);
        if (card == null || before == null || before.files == null || (!full && v.small))
        {
            Draw();
            return;
        }
        var old = card.Child as DockPanel;
        var panel = full ? SectionContent(detail, Matches(), null) : SectionContent(key, v.data, v);
        card.Child = panel;
        if (!MotionReady || old == null)
            return;
        var after = (SectionParts)panel.Tag;
        var page = new PageSlide { previous = before.files, current = after.files, panel = panel,
                                   layer = new Grid { ClipToBounds = true } };
        pageSlide = page;
        old.Children.Remove(page.previous);
        page.previous.IsHitTestVisible = false;
        panel.Children.Remove(page.current);
        page.layer.Children.Add(page.previous);
        page.layer.Children.Add(page.current);
        panel.Children.Add(page.layer);
        var shift = new TranslateTransform();
        page.previous.RenderTransform = shift;
        UiMotion.From(shift, TranslateTransform.XProperty, 0, -direction * 25, 95);
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(88)) { FillBehavior = FillBehavior.HoldEnd };
        page.previous.BeginAnimation(OpacityProperty, fade);
        var arrival = new TranslateTransform();
        page.current.RenderTransform = arrival;
        var slide = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        slide.KeyFrames.Add(new DiscreteDoubleKeyFrame(direction * 25, TimeSpan.Zero));
        slide.KeyFrames.Add(new EasingDoubleKeyFrame(0, TimeSpan.FromMilliseconds(193),
                                                    new CubicEase { EasingMode = EasingMode.EaseOut }));
        slide.Completed += delegate { if (pageSlide == page) FinishPage(); };
        arrival.BeginAnimation(TranslateTransform.XProperty, slide);
        UiMotion.Fade(page.current, 0, 145, 56);
    }
    Dictionary<string, double> DockPositions()
    {
        if (!MotionReady || dock == null || !(dock.Child is StackPanel))
            return null;
        var prior = new Dictionary<string, double>(Files);
        foreach (var button in ((StackPanel)dock.Child).Children.OfType<ActionTile>())
            if (button.Entry != null)
                prior[button.Entry.path] = button.TranslatePoint(new Point(), root).X;
        return prior;
    }
    void ShiftPins(Dictionary<string, double> previous)
    {
        if (previous == null || !MotionReady || dock == null || !(dock.Child is StackPanel))
            return;
        root.UpdateLayout();
        foreach (var b in ((StackPanel)dock.Child).Children.OfType<ActionTile>())
        {
            if (b.Entry == null)
                continue;
            double oldX;
            if (!previous.TryGetValue(b.Entry.path, out oldX))
            {
                UiMotion.Enter(b, 0, -10, 205);
                continue;
            }
            double dx = oldX - b.TranslatePoint(new Point(), root).X;
            if (Math.Abs(dx) > .5)
                UiMotion.Enter(b, dx, 0, 185, 0, .92);
        }
    }
    void FadeRemoved(GlassBorder card)
    {
        if (!MotionReady || card == null || card.Parent != null)
            return;
        var host = body;
        card.IsHitTestVisible = false;
        var face = (FrameworkElement)card.Child;
        face.RenderTransformOrigin = new Point(.5, .5);
        var scale = new ScaleTransform();
        face.RenderTransform = scale;
        Panel.SetZIndex(card, 100);
        host.Children.Add(card);
        StartTransition(new TimelineRun {
            kind = MotionKind.Removal,
            changing = delegate {},
            sample = t =>
            {
                double fade = FadeRange(t, 0, 1);
                card.Opacity = 1 - fade;
                scale.ScaleX = scale.ScaleY = 1 - fade * .052;
            },
            settle = delegate { host.Children.Remove(card); }
        }, true, 162);
    }
}

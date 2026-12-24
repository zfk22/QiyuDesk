using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

partial class Qiyu
{
    // Two grids may be on screen. At most one more is needed for a new destination.
    // Their positions stay fixed on a common strip. Only its transform is animated.
    sealed class PageSlot
    {
        public FrameworkElement grid;
        public int index;
        public double x;
    }
    sealed class PageSlide
    {
        public string key;
        public SectionParts parts;
        public DockPanel panel;
        public Grid layer, strip;
        public FrameworkElement previous, current;
        public readonly TranslateTransform shift = new TranslateTransform();
        public readonly List<PageSlot> slots = new List<PageSlot>(3);
        public double width, start, end;
        public int revision;
        public PageSlot Add(FrameworkElement grid, int index, double x)
        {
            var slot = new PageSlot { grid = grid, index = index, x = x };
            grid.RenderTransform = new TranslateTransform(x, 0);
            strip.Children.Add(grid);
            slots.Add(slot);
            return slot;
        }
        public void Trim(double x)
        {
            for (int n = slots.Count - 1; n >= 0; n--)
            {
                PageSlot cell = slots[n];
                if (Math.Abs(x + cell.x) < width - .001)
                    continue;
                strip.Children.Remove(cell.grid);
                slots.RemoveAt(n);
            }
        }
    }
    PageSlide pageSlide;
    System.Windows.Threading.DispatcherTimer pageDeadline;

    PageSlide StartPage(string key, SectionParts parts, DockPanel panel)
    {
        var page = new PageSlide { key = key, parts = parts, panel = panel, current = parts.files,
                                   width = panel.ActualWidth, layer = new Grid { ClipToBounds = true },
                                   strip = new Grid() };
        page.strip.RenderTransform = page.shift;
        page.layer.Children.Add(page.strip);
        panel.Children.Remove(parts.files);
        page.Add(parts.files, parts.pageIndex, 0);
        panel.Children.Add(page.layer);
        pageSlide = page;
        return page;
    }
    void FinishPage()
    {
        ReleasePan();
        var page = pageSlide;
        if (page == null)
            return;
        pageSlide = null;
        if (pageDeadline != null)
            pageDeadline.Stop();
        page.shift.BeginAnimation(TranslateTransform.XProperty, null);
        page.strip.Children.Clear();
        page.current.RenderTransform = Transform.Identity;
        page.current.IsHitTestVisible = true;
        page.parts.files = page.current;
        if (page.layer.Parent == page.panel)
        {
            page.panel.Children.Remove(page.layer);
            page.panel.Children.Add(page.current);
        }
    }
    void SetPageCaption(SectionParts parts, int index, int total, bool animate)
    {
        parts.pageIndex = index;
        if (parts.pageLabel == null)
            return;
        parts.pageLabel.Text = (index + 1) + " / " + total;
        var line = parts.pageMarker;
        var offset = (TranslateTransform)line.RenderTransform;
        double x = offset.X;
        offset.BeginAnimation(TranslateTransform.XProperty, null);
        offset.X = (index / (double)Math.Max(1, total - 1) - .5) * Math.Max(0, parts.labelWidth - line.Width);
        line.BeginAnimation(OpacityProperty, null);
        if (!animate)
            return;
        UiMotion.From(offset, TranslateTransform.XProperty, x, offset.X, 178);
        line.BeginAnimation(OpacityProperty, UiMotion.Curve(.95, 0, 195, 265));
    }
    void SlideTo(PageSlide page, int target, int direction, Func<FrameworkElement> create)
    {
        // Sample the value currently visible, before replacing its animation clock.
        double x = page.shift.X;
        var slot = page.slots.FirstOrDefault(s => s.index == target);
        // On wraparound a cached grid can be wholly behind the viewport.
        // Reuse it at the leading edge instead of travelling backwards through
        // already passed pages. Visible neighbours always keep their position.
        if (slot == null || (x + slot.x) * direction <= -page.width + .001)
        {
            var recycled = slot == null ? null : slot.grid;
            page.Trim(x);
            double edgeX = direction > 0 ? page.slots.Max(s => s.x) : page.slots.Min(s => s.x);
            slot = page.Add(recycled ?? create(), target, edgeX + direction * page.width);
        }
        page.previous = page.current;
        page.current = page.parts.files = slot.grid;
        foreach (var cell in page.slots)
            cell.grid.IsHitTestVisible = cell == slot;
        page.start = x;
        page.end = -slot.x;
        int serial = ++page.revision;
        page.shift.BeginAnimation(TranslateTransform.XProperty, null);
        page.shift.X = x;
        double distance = Math.Abs(page.end - x) / page.width;
        if (distance < .0001)
        {
            FinishPage();
            return;
        }
        double ms = Bound((page.width > 750 ? 256 : 210) * Math.Sqrt(distance), 68, 292);
        var slide = new DoubleAnimation(x, page.end, TimeSpan.FromMilliseconds(ms)) {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        slide.Completed += delegate {
            if (pageSlide == page && serial == page.revision)
                FinishPage();
        };
        if (pageDeadline == null)
        {
            pageDeadline = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(660) };
            pageDeadline.Tick += delegate { FinishPage(); };
        }
        pageDeadline.Stop();
        pageDeadline.Start();
        page.shift.BeginAnimation(TranslateTransform.XProperty, slide);
    }
    void ChangePage(string key, int direction)
    {
        if (transition != null || (pageSlide != null && pageSlide.key != key))
            FinishTransition();
        ClearSelection();
        bool full = detail != "" || allItems || query != "";
        var v = full ? null : views.FirstOrDefault(x => x.spec.name == key);
        var card = full ? body.Children.OfType<GlassBorder>().FirstOrDefault() : v == null ? null : v.card;
        var parts = ReadParts(card);
        var panel = card == null ? null : card.Child as DockPanel;
        if (panel == null || parts == null || parts.files == null || (!full && (v == null || v.small)))
        {
            Draw();
            return;
        }
        if (pageSlide != null && (pageSlide.panel != panel || !MotionReady))
            FinishPage();
        int total = parts.pageCount;
        int target = pages[key] = Math.Min(total - 1, pages[key]);
        if (target == parts.pageIndex)
            return;
        bool animate = MotionReady && panel.ActualWidth > 1;
        Func<FrameworkElement> create = () => parts.pageFactory(target);
        if (!animate)
        {
            SetPageCaption(parts, target, total, false);
            panel.Children.Remove(parts.files);
            panel.Children.Add(parts.files = create());
            return;
        }
        var page = pageSlide;
        if (page == null)
            page = StartPage(key, parts, panel);
        SetPageCaption(parts, target, total, true);
        try
        {
            SlideTo(page, target, Math.Sign(direction), create);
        }
        catch (Exception error)
        {
            FinishPage();
            MotionFailure(error);
        }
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

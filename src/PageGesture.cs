using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

partial class Qiyu
{
    // A mouse drag across a page number or a gap between tiles previews the
    // adjacent page. Until release the logical page and hit targets stay put.
    sealed class PagePan
    {
        public GlassBorder owner;
        public SectionParts parts;
        public Point origin;
        public double offset;
        public bool started;
    }
    PagePan pan;
    bool CanPan(GlassBorder card, Point at)
    {
        if (locked || closing || sectionDrag != null || dragItem != null || transition != null ||
            pageSlide != null || pan != null || Mouse.Captured != null || !card.IsHitTestVisible)
            return false;
        var p = ReadParts(card);
        if (p == null || p.pageCount < 2 || p.files == null || p.files.ActualWidth <= 1)
            return false;
        if (p.pageGrip != null && new Rect(p.pageGrip.RenderSize).Contains(card.TranslatePoint(at, p.pageGrip)))
            return true;
        return new Rect(p.files.RenderSize).Contains(card.TranslatePoint(at, p.files)) &&
               EmptyPanelPoint(card.TranslatePoint(at, this));
    }
    void ReleasePan()
    {
        var old = pan;
        pan = null;
        if (old != null && old.owner.IsMouseCaptured)
            old.owner.ReleaseMouseCapture();
    }
    void TrackPan(Point point)
    {
        var drag = pan;
        if (drag == null)
            return;
        var delta = point - drag.origin;
        if (!drag.started)
        {
            if (Math.Abs(delta.Y) > 8 && Math.Abs(delta.Y) > Math.Abs(delta.X))
            {
                ReleasePan();
                return;
            }
            if (Math.Abs(delta.X) < Math.Max(6, SystemParameters.MinimumHorizontalDragDistance))
                return;
            drag.started = true;
            panelClicks.Reset();
            ClearSelection();
        }
        drag.offset = delta.X;
        if (!MotionReady)
            return;
        var parts = drag.parts;
        var page = pageSlide ?? StartPage(parts.pageKey, parts, (DockPanel)drag.owner.Child);
        int direction = delta.X < 0 ? 1 : -1;
        int index = (parts.pageIndex + direction + parts.pageCount) % parts.pageCount;
        var neighbor = page.slots.FirstOrDefault(s => s.index == index);
        if (neighbor == null)
            neighbor = page.Add(parts.pageFactory(index), index, direction * page.width);
        else if (neighbor.x * direction < 0)
        {
            // In a two-page group both neighbours are the same item grid.
            neighbor.x = direction * page.width;
            ((TranslateTransform)neighbor.grid.RenderTransform).X = neighbor.x;
        }
        page.layer.IsHitTestVisible = false;
        page.shift.X = Bound(delta.X, -page.width, page.width);
    }
    void EndPan()
    {
        var drag = pan;
        ReleasePan();
        if (drag == null || !drag.started)
            return;
        var p = drag.parts;
        var page = pageSlide;
        double width = page == null ? p.files.ActualWidth : page.width;
        int direction = drag.offset < 0 ? 1 : -1;
        bool commit = Math.Abs(drag.offset) >= Math.Min(210, width * .32);
        if (page != null)
            page.layer.IsHitTestVisible = true;
        if (commit)
            TurnPage(p.pageKey, p.pageCount, direction);
        else if (page != null && MotionReady)
            SlideTo(page, p.pageIndex, -direction, () => p.files);
        else
            FinishPage();
    }
    // Windows precision wheels can deliver a detent as several small
    // messages. Do not carry a partial gesture to a different card or axis.
    WeakReference wheelOwner;
    bool horizontal;
    uint wheelStamp;
    int wheelDelta;
    bool WheelPage(GlassBorder card, int delta, bool across, uint time)
    {
        if (card == null || delta == 0 || !card.IsHitTestVisible || !card.IsVisible ||
            sectionDrag != null || pan != null || locked || closing || transition != null)
            return false;
        var p = ReadParts(card);
        if (p == null || p.pageCount < 2)
            return false;
        if (wheelOwner == null || wheelOwner.Target != p || across != horizontal ||
            unchecked(time - wheelStamp) > 210 || Math.Sign(delta) != Math.Sign(wheelDelta))
            wheelDelta = 0;
        if (wheelOwner == null || wheelOwner.Target != p)
            wheelOwner = new WeakReference(p);
        horizontal = across;
        wheelStamp = time;
        wheelDelta += delta;
        int steps = wheelDelta / 120;
        wheelDelta %= 120;
        panelClicks.Reset();
        if (steps != 0)
            TurnPage(p.pageKey, p.pageCount, steps);
        return true;
    }
    bool HorizontalWheel(IntPtr value, IntPtr screen)
    {
        long flags = value.ToInt64(), xy = screen.ToInt64();
        if (!IsVisible || !IsEnabled || closing || (flags & 0xffff) != 0 || Mouse.Captured != null)
            return false;
        Point point = PointFromScreen(new Point(unchecked((short)xy), unchecked((short)(xy >> 16))));
        var hit = InputHitTest(point) as Visual;
        while (hit != null && hit != this)
        {
            var card = hit as GlassBorder;
            if (card != null)
                return WheelPage(card, unchecked((short)(flags >> 16)), true, unchecked((uint)Environment.TickCount));
            hit = VisualTreeHelper.GetParent(hit) as Visual;
        }
        return false;
    }
    void WirePageGesture(GlassBorder card)
    {
        card.MouseLeftButtonDown += (s, e) =>
        {
            if (!CanPan(card, e.GetPosition(card)) || !card.CaptureMouse())
                return;
            pan = new PagePan { owner = card, parts = ReadParts(card), origin = e.GetPosition(this) };
            e.Handled = true;
        };
        card.MouseMove += (s, e) =>
        {
            if (pan == null || pan.owner != card)
                return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                FinishPage();
                return;
            }
            try { TrackPan(e.GetPosition(this)); }
            catch (Exception error) { FinishPage(); MotionFailure(error); }
            e.Handled = true;
        };
        card.MouseLeftButtonUp += (s, e) =>
        {
            if (pan == null || pan.owner != card)
                return;
            try
            {
                TrackPan(e.GetPosition(this));
                EndPan();
            }
            catch (Exception error) { FinishPage(); MotionFailure(error); }
            e.Handled = true;
        };
        card.LostMouseCapture += delegate
        {
            if (pan != null && pan.owner == card && !card.IsMouseCaptured)
                FinishPage();
        };
    }
}

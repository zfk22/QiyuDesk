using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

partial class Qiyu
{
    // Drag coordinates, the cards and the overlay all use body-local DIPs.
    // Follow the raw pointer, never the previously snapped card.
    const double ResizeSnapRange = 5, ResizeReleaseRange = 8;
    struct EdgeMatch
    {
        public SectionView peer;
        public double position;
        public bool spacer;
    }
    static double AxisEdge(Rect r, bool x, bool start)
    {
        return x ? (start ? r.Left : r.Right) : (start ? r.Top : r.Bottom);
    }
    static double CrossDistance(Rect a, Rect b, bool x)
    {
        return x ? Math.Max(a.Top, b.Top) - Math.Min(a.Bottom, b.Bottom)
                 : Math.Max(a.Left, b.Left) - Math.Min(a.Right, b.Right);
    }

    double ResizeEdge(SectionDrag drag, Rect proposed, double raw, double low, double high, double maximum,
                      bool x, bool start, ref EdgeMatch match)
    {
        var previous = match;
        match = new EdgeMatch();
        // At a hard stop the cursor can travel beyond the work area. A guide
        // must not claim an alignment the size constraints cannot deliver.
        bool stop = raw <= low || raw >= high;
        double pos = Bound(raw, low, high);
        double best = stop ? .0001 : ResizeSnapRange + .0001;
        double offset = 0, nearest = double.PositiveInfinity;
        double gap = drag.view.small ? 10 : 14;
        if (!stop)
        {
            double edge = start ? 0 : maximum;
            if (Math.Abs(edge - pos) <= ResizeSnapRange)
            {
                best = Math.Abs(edge - pos);
                offset = edge - pos;
            }
        }
        foreach (var other in views)
        {
            if (other == drag.view || other.spec.removed || other.card.Visibility != Visibility.Visible)
                continue;
            Rect reference = other.frame;
            double separation = CrossDistance(proposed, reference, x);
            for (int kind = 0; kind < 2; kind++)
            {
                bool spacer = kind == 1;
                // A gutter is meaningful only when the facing edges overlap.
                // Leave room for the other axis to snap on a corner drag.
                if (spacer && separation > -(12 + ResizeReleaseRange))
                    continue;
                double value = spacer ? AxisEdge(reference, x, !start) + (start ? gap : -gap)
                                      : AxisEdge(reference, x, start);
                if (value < low || value > high)
                    continue;
                double distance = Math.Abs(value - pos);
                // Small hysteresis prevents flicker. A newly reached, exact
                // alignment still wins over the old, now distant reference.
                bool held = !stop && previous.peer == other && previous.spacer == spacer &&
                            distance <= ResizeReleaseRange;
                double score = held ? Math.Max(0, distance - (ResizeReleaseRange - ResizeSnapRange)) : distance;
                if (score > best + .00001)
                    continue;
                if (match.peer != null && Math.Abs(score - best) < .00001)
                {
                    // If a gutter and a true shared edge coincide, show the edge.
                    if (spacer && !match.spacer)
                        continue;
                    if (spacer == match.spacer && separation >= nearest)
                        continue;
                }
                best = score;
                nearest = separation;
                offset = value - pos;
                match = new EdgeMatch { peer = other, position = value, spacer = spacer };
            }
        }
        return Bound(pos + offset, low, high);
    }

    // A single transparent, non-interactive visual lives only for this gesture.
    // It never modifies card content, takes focus or opens another HWND.
    sealed class ResizeOverlay : FrameworkElement
    {
        readonly Pen under, ink;
        Rect active;
        EdgeMatch horizontal, vertical;
        Handle handle;
        public bool HasHorizontal { get { return horizontal.peer != null; } }
        public bool HasVertical { get { return vertical.peer != null; } }

        static Pen Stroke(Color color, double width)
        {
            var pen = new Pen(new SolidColorBrush(color), width) {
                StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round
            };
            pen.Freeze();
            return pen;
        }
        public ResizeOverlay(bool light)
        {
            IsHitTestVisible = false;
            Focusable = false;
            ClipToBounds = true;
            Panel.SetZIndex(this, int.MaxValue);
            bool contrast = SystemParameters.HighContrast;
            under = Stroke(contrast ? SystemColors.WindowColor :
                           light ? Color.FromArgb(218, 244, 255, 254) : Color.FromArgb(196, 6, 30, 39), 3.5);
            ink = Stroke(contrast ? SystemColors.WindowTextColor :
                         light ? Color.FromRgb(0, 104, 103) : Color.FromRgb(107, 255, 222), 1.5);
        }
        public void Refresh(SectionDrag drag, Rect r)
        {
            if (r == active && horizontal.peer == drag.yMatch.peer && vertical.peer == drag.xMatch.peer &&
                horizontal.spacer == drag.yMatch.spacer && vertical.spacer == drag.xMatch.spacer)
                return;
            active = r;
            handle = drag.handle;
            horizontal = drag.yMatch;
            vertical = drag.xMatch;
            Visibility = HasHorizontal || HasVertical ? Visibility.Visible : Visibility.Hidden;
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc)
        {
            if (HasHorizontal)
                DrawGuide(dc, horizontal, false, (handle & Handle.Top) != 0);
            if (HasVertical)
                DrawGuide(dc, vertical, true, (handle & Handle.Left) != 0);
        }
        // For a shared edge, connect the two borders. For a preserved gutter,
        // draw a short measure across the gap, never a false alignment line.
        void DrawGuide(DrawingContext dc, EdgeMatch hit, bool x, bool start)
        {
            Rect other = hit.peer.frame;
            Point a, b;
            if (hit.spacer)
            {
                double lo = Math.Max(AxisEdge(active, !x, true), AxisEdge(other, !x, true));
                double hi = Math.Min(AxisEdge(active, !x, false), AxisEdge(other, !x, false));
                if (hi - lo < 12)
                    return;
                double mid = (lo + hi) / 2;
                double far = AxisEdge(other, x, !start);
                a = x ? new Point(hit.position, mid) : new Point(mid, hit.position);
                b = x ? new Point(far, mid) : new Point(mid, far);
            }
            else
            {
                double lo = Math.Min(AxisEdge(active, !x, true), AxisEdge(other, !x, true)) + 4;
                double hi = Math.Max(AxisEdge(active, !x, false), AxisEdge(other, !x, false)) - 4;
                a = x ? new Point(hit.position, lo) : new Point(lo, hit.position);
                b = x ? new Point(hit.position, hi) : new Point(hi, hit.position);
            }
            Vector cap = (x != hit.spacer) ? new Vector(4, 0) : new Vector(0, 4);
            DrawStroke(dc, a, b, cap, under);
            DrawStroke(dc, a, b, cap, ink);
        }
        static void DrawStroke(DrawingContext dc, Point a, Point b, Vector cap, Pen pen)
        {
            dc.DrawLine(pen, a, b);
            dc.DrawLine(pen, a - cap, a + cap);
            dc.DrawLine(pen, b - cap, b + cap);
        }
    }
    void ShowResizeGuides(SectionDrag drag, Rect next)
    {
        if (drag.handle == Handle.Move)
            return;
        if (drag.overlay == null)
        {
            if (drag.xMatch.peer == null && drag.yMatch.peer == null)
                return;
            drag.overlay = new ResizeOverlay(cfg.light);
            body.Children.Add(drag.overlay);
        }
        drag.overlay.Refresh(drag, next);
    }
    void RefreshDragModifier(KeyEventArgs e)
    {
        if (sectionDrag == null || !sectionDrag.active ||
            (e.Key != Key.LeftShift && e.Key != Key.RightShift) || e.IsRepeat)
            return;
        TrackSectionDrag(sectionDrag.last, (Keyboard.Modifiers & ModifierKeys.Shift) == 0);
    }
}

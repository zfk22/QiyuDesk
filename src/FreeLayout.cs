using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

partial class Qiyu
{
    sealed class SectionView
    {
        public SectionLayout spec;
        public List<Item> data;
        public GlassBorder card;
        public FrameworkElement header, tools;
        public Rect frame;
        public int columns, rows, density = -1;
        public bool small;
    }
    [Flags]
    enum Handle { None = 0, Left = 1, Right = 2, Top = 4, Bottom = 8, Move = 16 }
    sealed class SectionDrag
    {
        public SectionView view;
        public Handle handle;
        public Rect initial;
        public Point pointer, last;
        public EdgeMatch xMatch, yMatch;
        public ResizeOverlay overlay;
        public bool active;
        public int oldZ;
        public SectionView swap;
        public Rect swapFrame;
    }
    readonly List<SectionView> views = new List<SectionView>();
    SectionDrag sectionDrag;

    Size Workspace()
    {
        // During a rebuild WPF has not measured the centre row yet.
        double w = body.ActualWidth, h = body.ActualHeight;
        if (w <= 1 || h <= 1)
        {
            w = Width - root.Margin.Left - root.Margin.Right;
            h = Height - root.Margin.Top - root.Margin.Bottom -
                root.RowDefinitions.Where(r => r.Height.IsAbsolute).Sum(r => r.Height.Value);
        }
        return new Size(Math.Max(1, w), Math.Max(1, h));
    }
    void WorkspaceResized(object sender, SizeChangedEventArgs e)
    {
        if (sender != body || views.Count == 0 || e.NewSize.Width <= 1 || e.NewSize.Height <= 1)
            return;
        FinishTransition();
        CancelSectionDrag();
        foreach (var v in views)
            PlaceSection(v, SectionRect(v.spec, v.small, e.NewSize));
        ClipLowerSections();
        QueueFrost();
    }
    static double Bound(double value, double low, double high)
    {
        return Math.Max(low, Math.Min(high, value));
    }
    Size MinimumSection(bool small, Size area)
    {
        double h = Height < 720 ? 131 : Height < 770 ? 151 : Height > 900 ? 176 : 170;
        return new Size(Math.Min(area.Width, small ? 122 : 192), Math.Min(area.Height, small ? 54 : h));
    }
    Rect SectionRect(SectionLayout spec, bool small, Size area)
    {
        var saved = spec.Bounds(small);
        int k = spec.slot % 6;
        double x, y, w, h;
        if (saved != null && saved.Valid())
        {
            x = saved.x * area.Width;
            y = saved.y * area.Height;
            w = saved.w * area.Width;
            h = saved.h * area.Height;
        }
        else if (small)
        {
            x = k * area.Width / 6 + 5;
            y = area.Height - 79;
            w = area.Width / 6 - 10;
            h = 72;
        }
        else
        {
            x = k % 3 * area.Width / 3 + 7;
            y = k / 3 * area.Height / 2 + 7;
            w = area.Width / 3 - 14;
            h = area.Height / 2 - 14;
        }
        Size min = MinimumSection(small, area);
        w = Bound(w, min.Width, area.Width);
        h = Bound(h, min.Height, area.Height);
        return new Rect(Bound(x, 0, area.Width - w), Bound(y, 0, area.Height - h), w, h);
    }
    void ClearSectionViews()
    {
        CancelSectionDrag();
        CancelFileDrag();
        views.Clear();
    }
    void DisplaySections()
    {
        var area = Workspace();
        foreach (var spec in cfg.sections.Where(s => !s.removed && s.slot / 6 == board))
        {
            var view = new SectionView { spec = spec, small = cfg.compact,
                                         data = items.Where(i => i.group == spec.name).ToList() };
            if (view.small)
            {
                var tile = Card(null, 0, 16);
                tile.glow = true;
                tile.mark = AllGroups().IndexOf(spec.name);
                tile.glowColor = GroupColor(tile.mark);
                tile.ToolTip = spec.name + "  ·  单击展开，拖动移动，右键管理";
                EnableSectionKeyboard(tile, spec);
                Accept(tile, spec.name);
                view.card = tile;
            }
            else
                Section(spec.name, view.data, false, view);
            views.Add(view);
            var b = view.card;
            b.adjustable = true;
            b.HorizontalAlignment = HorizontalAlignment.Left;
            b.VerticalAlignment = VerticalAlignment.Top;
            AutomationProperties.SetName(b, spec.name + " 分类栏");
            AutomationProperties.SetHelpText(b, "拖动标题移动，拖动边框调整大小并显示对齐线，按住 Shift 自由调整，右键打开分类栏菜单");
            Panel.SetZIndex(b, views.Count);
            PlaceSection(view, SectionRect(spec, view.small, area));
            WireSection(view);
            Put(body, b, 0);
        }
        ClipLowerSections();
    }
    // The glass itself remains translucent. Clip lower cards only where they
    // would otherwise show a second set of file names through a higher card.
    void ClipLowerSections()
    {
        foreach (var v in views)
        {
            Geometry visible = null;
            foreach (var upper in views)
            {
                if (Panel.GetZIndex(upper.card) <= Panel.GetZIndex(v.card) || !upper.frame.IntersectsWith(v.frame))
                    continue;
                if (visible == null)
                    visible = new RectangleGeometry(new Rect(-10, -10, v.frame.Width + 20, v.frame.Height + 24));
                var cut = upper.frame;
                cut.Offset(-v.frame.X, -v.frame.Y);
                double radius = upper.card.CornerRadius.TopLeft;
                visible = new CombinedGeometry(GeometryCombineMode.Exclude, visible,
                                               new RectangleGeometry(cut, radius, radius));
            }
            if (visible != null)
                visible.Freeze();
            if (visible != null || v.card.Clip != null)
                v.card.Clip = visible;
        }
    }
    void HighlightLocated(SectionLayout s)
    {
        var v = views.FirstOrDefault(x => x.spec == s);
        if (v == null)
            return;
        WakeSection(s);
        v.card.BorderBrush = accent;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1250) };
        timer.Tick += delegate
        {
            timer.Stop();
            if (!v.card.adjusting)
                v.card.BorderBrush = v.card.resting;
        };
        timer.Start();
    }
    FrameworkElement CompactContent(SectionView v, bool vertical)
    {
        var row = Row();
        row.Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal;
        row.HorizontalAlignment = HorizontalAlignment.Center;
        row.Children.Add(GroupIcon(v.card.mark));
        var labels = new StackPanel { Margin = vertical ? new Thickness(0, 7, 0, 0) : new Thickness(8, 0, 0, 0),
                                      VerticalAlignment = VerticalAlignment.Center };
        var name = Readable(T(v.spec.name, v.frame.Width >= 180 ? 14 : 12, ink, true));
        var count = Readable(T(v.data.Count + " 项", 12, muted));
        if (vertical)
            name.TextAlignment = count.TextAlignment = TextAlignment.Center;
        labels.Children.Add(name);
        labels.Children.Add(count);
        row.Children.Add(labels);
        row.Tag = new SectionParts { icon = (FrameworkElement)row.Children[0], title = name, counter = count };
        v.header = row;
        return row;
    }
    void PlaceSection(SectionView v, Rect r)
    {
        var b = v.card;
        v.frame = r;
        b.Margin = new Thickness(r.X, r.Y, 0, 0);
        b.Width = r.Width;
        b.Height = r.Height;
        // Only rebuild content at a row/column or header breakpoint. The same card
        // keeps mouse capture and its frosted backdrop throughout the gesture.
        if (v.small)
        {
            int style = r.Width < 163 && r.Height >= 103 ? 2 : r.Width >= 180 ? 1 : 0;
            if (v.density != style)
            {
                v.density = style;
                b.Child = CompactContent(v, style == 2);
            }
            var row = (StackPanel)b.Child;
            ((FrameworkElement)row.Children[1]).MaxWidth = Math.Max(1, r.Width - (style == 2 ? 12 : 52));
            return;
        }
        double inset = 2 * (SectionInset() + 1);
        int columns = Math.Max(1, (int)((r.Width - inset) / 100));
        double usable = r.Height - inset - (Height < 720 ? 40 : 54);
        double rowHeight = Height < 700 ? 68 : Height < 770 ? 73 : Height > 900 ? 96 : 90;
        int rows = Math.Max(1, (int)((usable + .01) / rowHeight));
        int density = r.Width < 275 ? 0 : r.Width < 312 ? 1 : r.Width < 345 ? 2 : r.Width < 377 ? 3 : 4;
        if (v.density == density && v.columns == columns && v.rows == rows)
            return;
        v.columns = columns;
        v.rows = rows;
        v.density = density;
        b.Child = SectionContent(v.spec.name, v.data, v);
    }

    static Handle EdgesAt(Point p, Size size)
    {
        // Larger corner hit zones make resizing comfortable at high display scaling.
        Handle x = p.X <= 18 ? Handle.Left : p.X >= size.Width - 18 ? Handle.Right : Handle.None;
        Handle y = p.Y <= 18 ? Handle.Top : p.Y >= size.Height - 18 ? Handle.Bottom : Handle.None;
        if (x != Handle.None && y != Handle.None)
            return x | y;
        if (p.X <= 7 || p.X >= size.Width - 7)
            return x;
        if (p.Y <= 7 || p.Y >= size.Height - 7)
            return y;
        return Handle.None;
    }
    Handle HitSection(SectionView v, Point p)
    {
        if (!new Rect(v.card.RenderSize).Contains(p))
            return Handle.None;
        var edgeHit = EdgesAt(p, v.card.RenderSize);
        if (edgeHit != Handle.None)
            return edgeHit;
        if (v.small)
            return Handle.Move;
        if (v.tools != null && new Rect(v.tools.RenderSize).Contains(v.card.TranslatePoint(p, v.tools)))
            return Handle.None;
        return p.Y <= v.card.Padding.Top + v.header.ActualHeight + 4 ? Handle.Move : Handle.None;
    }
    static Cursor GripCursor(Handle handle)
    {
        switch (handle)
        {
            case Handle.Move: return Cursors.SizeAll;
            case Handle.Top:
            case Handle.Bottom: return Cursors.SizeNS;
            case Handle.Left:
            case Handle.Right: return Cursors.SizeWE;
            case Handle.Left | Handle.Top:
            case Handle.Right | Handle.Bottom: return Cursors.SizeNWSE;
            case Handle.Left | Handle.Bottom:
            case Handle.Right | Handle.Top: return Cursors.SizeNESW;
            default: return null;
        }
    }
    bool OverSectionHandle(Point p)
    {
        return views.Any(v => HitSection(v, TranslatePoint(p, v.card)) != Handle.None);
    }

    // Magnetic guides are optional. Holding Shift bypasses alignment without
    // changing the pointer anchor or requiring a different editing mode.
    double SnapMoveAxis(SectionView v, double position, double span, bool xAxis, double maximum)
    {
        double gap = v.small ? 10 : 14;
        double best = 5.001, offset = 0;
        Action<double, double> testGuide = (value, target) =>
        {
            double d = Math.Abs(target - value);
            if (d < best)
            {
                best = d;
                offset = target - value;
            }
        };
        if (position <= 0 || position + span >= maximum)
            return position;
        testGuide(position, 0);
        testGuide(position + span, maximum);
        testGuide(position + span * .5, maximum * .5);
        foreach (var other in views)
        {
            if (other == v)
                continue;
            Rect reference = sectionDrag != null && other == sectionDrag.swap ? sectionDrag.swapFrame : other.frame;
            double a = xAxis ? reference.Left : reference.Top;
            double b = xAxis ? reference.Right : reference.Bottom;
            testGuide(position, a);
            testGuide(position, b + gap);
            testGuide(position + span, b);
            testGuide(position + span, a - gap);
        }
        return position + offset;
    }
    Rect DragBounds(SectionDrag drag, Point current, Size area, bool snap)
    {
        var v = drag.view;
        var original = drag.initial;
        var diff = current - drag.pointer;
        Size min = MinimumSection(v.small, area);
        if (drag.handle == Handle.Move)
        {
            double x = original.X + diff.X, y = original.Y + diff.Y;
            if (snap)
            {
                x = SnapMoveAxis(v, x, original.Width, true, area.Width);
                y = SnapMoveAxis(v, y, original.Height, false, area.Height);
            }
            return new Rect(Bound(x, 0, area.Width - original.Width), Bound(y, 0, area.Height - original.Height),
                            original.Width, original.Height);
        }
        double l = original.Left, t = original.Top, r = original.Right, b = original.Bottom;
        // Use the proposed rectangle for both axes, so the order of X/Y
        // processing never changes which adjacent gaps are eligible.
        bool left = (drag.handle & Handle.Left) != 0, top = (drag.handle & Handle.Top) != 0;
        bool right = (drag.handle & Handle.Right) != 0, bottom = (drag.handle & Handle.Bottom) != 0;
        double x1 = left ? Bound(l + diff.X, 0, r - min.Width) : l;
        double x2 = right ? Bound(r + diff.X, l + min.Width, area.Width) : r;
        double y1 = top ? Bound(t + diff.Y, 0, b - min.Height) : t;
        double y2 = bottom ? Bound(b + diff.Y, t + min.Height, area.Height) : b;
        var proposed = new Rect(x1, y1, x2 - x1, y2 - y1);
        if (!snap)
        {
            drag.xMatch = drag.yMatch = new EdgeMatch();
            return proposed;
        }
        if (left)
            l = ResizeEdge(drag, proposed, l + diff.X, 0, r - min.Width, area.Width, true, true, ref drag.xMatch);
        if (top)
            t = ResizeEdge(drag, proposed, t + diff.Y, 0, b - min.Height, area.Height, false, true, ref drag.yMatch);
        if (right)
            r = ResizeEdge(drag, proposed, r + diff.X, l + min.Width, area.Width, area.Width, true, false, ref drag.xMatch);
        if (bottom)
            b = ResizeEdge(drag, proposed, b + diff.Y, t + min.Height, area.Height, area.Height, false, false, ref drag.yMatch);
        return new Rect(l, t, r - l, b - t);
    }
    void BeginSectionDrag(SectionView v, Handle handle, Point p)
    {
        panelClicks.Reset();
        wallpaperClicks.Reset();
        sectionDrag = new SectionDrag { view = v, handle = handle, pointer = p, initial = v.frame,
                                        oldZ = Panel.GetZIndex(v.card) };
    }
    // Dropping one equally sized card almost exactly on another should not
    // make the second one disappear. Preview a swap, with Shift to opt out.
    bool PreviewSwap(SectionDrag drag, ref Rect next, bool snap)
    {
        SectionView target = null;
        if (snap && drag.handle == Handle.Move)
        {
            foreach (var other in views)
            {
                if (other == drag.view)
                    continue;
                var r = other == drag.swap ? drag.swapFrame : other.frame;
                if (Math.Abs(r.Width - next.Width) < 1 && Math.Abs(r.Height - next.Height) < 1 &&
                    Math.Abs(r.Left - next.Left) < Math.Min(36, next.Width * .14) &&
                    Math.Abs(r.Top - next.Top) < Math.Min(30, next.Height * .23) &&
                    (r.TopLeft - drag.initial.TopLeft).Length > 40)
                {
                    target = other;
                    next = r;
                    break;
                }
            }
        }
        if (target == drag.swap)
            return false;
        if (drag.swap != null)
            PlaceSection(drag.swap, drag.swapFrame);
        drag.swap = target;
        if (target != null)
        {
            drag.swapFrame = target.frame;
            PlaceSection(target, drag.initial);
        }
        return true;
    }
    void TrackSectionDrag(Point current, bool snap)
    {
        var drag = sectionDrag;
        if (drag == null)
            return;
        var v = drag.view;
        bool starting = !drag.active;
        if (starting)
        {
            var diff = current - drag.pointer;
            if (Math.Abs(diff.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(diff.Y) < SystemParameters.MinimumVerticalDragDistance)
                return;
            drag.active = true;
            Panel.SetZIndex(v.card, cfg.sections.Count + 1);
            v.card.adjusting = true;
            v.card.BorderBrush = GroupColor(v.card.mark);
            ToolTipService.SetIsEnabled(v.card, false);
        }
        drag.last = current;
        Size area = Workspace();
        Rect next = DragBounds(drag, current, area, snap);
        ShowResizeGuides(drag, next);
        bool swapChanged = PreviewSwap(drag, ref next, snap && new Rect(area).Contains(current));
        if (next == v.frame && !swapChanged && !starting)
            return;
        PlaceSection(v, next);
        ClipLowerSections();
        QueueFrost();
        string size = drag.handle == Handle.Move ? "移动中" : (int)Math.Round(next.Width) + " × " + (int)Math.Round(next.Height);
        string feedback = (drag.swap == null ? v.spec.name + "    " + size :
                           "松开与「" + drag.swap.spec.name + "」交换位置") +
                          "     ·     Shift 自由拖动     ·     Esc 取消";
        if (feedback != notice)
            Tell(feedback);
    }
    void FinishSectionDrag(bool accept, bool inside)
    {
        var drag = sectionDrag;
        if (drag == null)
            return;
        sectionDrag = null;
        if (drag.overlay != null)
        {
            var owner = drag.overlay.Parent as Panel;
            if (owner != null)
                owner.Children.Remove(drag.overlay);
            drag.overlay = null;
        }
        var v = drag.view;
        var b = v.card;
        if (b.IsMouseCaptured)
            b.ReleaseMouseCapture();
        if (!drag.active)
        {
            if (accept && inside && drag.handle == Handle.Move)
                ExpandSection(v.spec.name);
            return;
        }
        ToolTipService.SetIsEnabled(b, true);
        b.adjusting = false;
        b.BorderBrush = b.resting;
        Panel.SetZIndex(b, drag.oldZ);
        if (!accept || v.frame == drag.initial)
        {
            if (drag.swap != null)
                PlaceSection(drag.swap, drag.swapFrame);
            PlaceSection(v, drag.initial);
            expiry = DateTime.MinValue;
            Status();
        }
        else
        {
            RememberLayout();
            v.spec.SetBounds(v.small, SectionBounds.From(v.frame, Workspace()));
            if (drag.swap != null)
                drag.swap.spec.SetBounds(v.small, SectionBounds.From(drag.swap.frame, Workspace()));
            RaiseSection(v.spec);
            foreach (var entry in views)
                Panel.SetZIndex(entry.card, cfg.sections.IndexOf(entry.spec) + 1);
            Save();
            if (!pendingSave)
            {
                expiry = DateTime.MinValue;
                Status();
            }
        }
        ClipLowerSections();
        QueueFrost();
    }
    void CancelSectionDrag()
    {
        FinishSectionDrag(false, false);
    }
    void EnableSectionKeyboard(FrameworkElement element, SectionLayout s)
    {
        element.Focusable = true;
        element.KeyDown += (sender, e) =>
        {
            if (e.Key == Key.Enter || e.Key == Key.Space)
            {
                e.Handled = true;
                ExpandSection(s.name);
            }
        };
    }
    void WireSection(SectionView v)
    {
        var b = v.card;
        b.QueryCursor += (sender, e) =>
        {
            var mode = sectionDrag != null && sectionDrag.view == v ? sectionDrag.handle
                                                                     : HitSection(v, e.GetPosition(b));
            Cursor pointer = GripCursor(mode);
            if (pointer != null)
            {
                e.Cursor = pointer;
                e.Handled = true;
            }
        };
        b.PreviewMouseLeftButtonDown += (sender, e) =>
        {
            if (locked || closing || sectionDrag != null || dragItem != null)
                return;
            var mode = HitSection(v, e.GetPosition(b));
            if (mode == Handle.None)
                return;
            if (b.CaptureMouse())
            {
                if (Keyboard.FocusedElement is TextBox)
                    Focus();
                BeginSectionDrag(v, mode, e.GetPosition(body));
                e.Handled = true;
            }
        };
        b.PreviewMouseMove += (sender, e) =>
        {
            if (sectionDrag == null || sectionDrag.view != v)
                return;
            if (e.LeftButton != MouseButtonState.Pressed)
                CancelSectionDrag();
            else
                TrackSectionDrag(e.GetPosition(body), (Keyboard.Modifiers & ModifierKeys.Shift) == 0);
            e.Handled = true;
        };
        b.PreviewMouseLeftButtonUp += (sender, e) =>
        {
            if (sectionDrag == null || sectionDrag.view != v)
                return;
            TrackSectionDrag(e.GetPosition(body), (Keyboard.Modifiers & ModifierKeys.Shift) == 0);
            FinishSectionDrag(true, new Rect(b.RenderSize).Contains(e.GetPosition(b)));
            e.Handled = true;
        };
        b.LostMouseCapture += delegate
        {
            if (sectionDrag != null && sectionDrag.view == v && !b.IsMouseCaptured)
                CancelSectionDrag();
        };
        b.MouseRightButtonUp += (sender, e) =>
        {
            e.Handled = true;
            if (sectionDrag != null)
                CancelSectionDrag();
            else
                ShowSectionMenu(v, null);
        };
    }
}

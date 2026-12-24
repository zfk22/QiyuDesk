using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

partial class Qiyu
{
    // Named parts are real WPF elements. Fonts and icons are never enlarged
    // together with a bitmap of the card or a screenshot of the wallpaper.
    sealed class SectionParts
    {
        public FrameworkElement icon, title, counter, back, navigation, rule, files;
        public int pageIndex, pageCount;
        public FrameworkElement pageGrip;
        public string pageKey;
        public Func<int, FrameworkElement> pageFactory;
        public TextBlock pageLabel;
        public Border pageMarker;
        public double labelWidth;
    }
    sealed class Piece
    {
        public FrameworkElement element;
        public Transform original;
        public TranslateTransform offset;
        public Vector distance;
        public double opacity, enter;
        public bool shared, rightEdge;
        public Piece(FrameworkElement el, bool slide)
        {
            element = el;
            original = el.RenderTransform;
            opacity = (double)el.GetAnimationBaseValue(OpacityProperty);
            el.BeginAnimation(OpacityProperty, null);
            if (slide)
            {
                offset = new TranslateTransform();
                el.RenderTransform = offset;
            }
        }
        public void Restore()
        {
            if (offset != null)
                element.RenderTransform = original;
            element.Opacity = opacity;
        }
    }
    sealed class CardMorph
    {
        public GlassBorder small, large, skin;
        public Rect from, to;
        public double delay;
        public bool arrangeGrid;
        public double arch;
        FileRows destination;
        readonly List<FileMotion> files = new List<FileMotion>();
        readonly List<Piece> pieces = new List<Piece>();
        readonly List<Piece> outgoing = new List<Piece>();
        readonly RectangleGeometry window = new RectangleGeometry();
        readonly Geometry oldClip, newClip;
        readonly TranslateTransform smallOffset = new TranslateTransform(), largeOffset = new TranslateTransform();
        readonly Transform smallTransform, largeTransform;
        readonly int oldZ, newZ;
        public static Rect BoundsOf(FrameworkElement el, UIElement parent)
        {
            return new Rect(el.TranslatePoint(new Point(), parent), el.RenderSize);
        }
        void HideSource(FrameworkElement element)
        {
            if (element == null)
                return;
            outgoing.Add(new Piece(element, false));
            element.Opacity = 0;
        }
        void Share(FrameworkElement source, FrameworkElement target, double start)
        {
            if (target == null)
                return;
            if (source == null)
            {
                Appear(target, start, 4);
                return;
            }
            Point a = source.TranslatePoint(new Point(source.ActualWidth * .5, source.ActualHeight * .5), small);
            Point b = target.TranslatePoint(new Point(target.ActualWidth * .5, target.ActualHeight * .5), large);
            HideSource(source);
            pieces.Add(new Piece(target, true) { shared = true, distance = a - b });
        }
        void Appear(FrameworkElement el, double start, double dy, bool atRight = false)
        {
            if (el != null)
                pieces.Add(new Piece(el, dy != 0 || atRight) {
                    distance = new Vector(0, dy), enter = start, rightEdge = atRight });
        }
        // Each list icon and its label travel in the same cell. The text has
        // a reveal clip so that it cannot slide through a neighbouring icon.
        sealed class FileMotion
        {
            public ActionTile tile;
            public FrameworkElement text;
            public TranslateTransform shift;
            public Transform original, artTransform;
            public Point artOrigin;
            public ScaleTransform scale;
            public double firstScale, bend, halfSize;
            public FrameworkElement source;
            public bool changeRow;
            public Point endPoint;
            public RectangleGeometry reveal;
            public Geometry originalClip;
            public Vector delta;
            public double enter, column, row;
            public int columns;
            public bool shared;
            public double Radius(double size)
            {
                return halfSize * Between(firstScale, 1, size);
            }
            public Vector Flight(double dw, double dh, double t)
            {
                double progress = FadeRange(t, .01, .66);
                double settle = bend < 0 ? FadeRange(t, .226, .444) : FadeRange(t, .22, .392);
                return new Vector(Between(delta.X, dw * column, progress),
                                  Between(delta.Y, dh * row, progress) +
                                  bend * FadeRange(t, .02, .195) * (1 - settle));
            }
            public void Move(Rect frame, Rect end, double t)
            {
                double a = FadeRange(t, enter, Math.Min(1, enter + .345));
                double dw = frame.Width - end.Width, dh = frame.Height - end.Height;
                // The artwork keeps the source size at take-off. Never scale a label.
                double size = shared ? FadeRange(t, .015, .76) : a;
                scale.ScaleX = scale.ScaleY = Between(firstScale, 1, size);
                if (shared)
                {
                    var travel = Flight(dw, dh, t);
                    shift.X = travel.X;
                    shift.Y = travel.Y;
                    text.Opacity = a;
                }
                else
                {
                    if (source != null)
                        source.Opacity = 1 - FadeRange(t, 0, .18);
                    tile.Opacity = a;
                    if (a == 0)
                        return;
                    shift.X = dw * column + (1 - a) * (.5 - column) * 28;
                    shift.Y = dh * row + (1 - a) * ((.5 - row) * 18 + 3);
                }
                if (reveal != null)
                {
                    double width = Math.Max(60, tile.ActualWidth + (frame.Width - end.Width) / columns);
                    reveal.Rect = new Rect(-2, -4, width + 2, tile.ActualHeight + 8);
                }
            }
            public void Restore()
            {
                tile.RenderTransform = original;
                tile.Artwork.RenderTransform = artTransform;
                tile.Artwork.RenderTransformOrigin = artOrigin;
                tile.Clip = originalClip;
                tile.Opacity = 1;
                if (shared)
                    text.Opacity = 1;
            }
        }
        void PrepareFiles(SectionParts a, SectionParts b)
        {
            destination = b.files as FileRows;
            var grid = b.files as UniformGrid;
            if (grid == null)
            {
                Appear(b.files, .37, 10);
                return;
            }
            var prev = a.files as UniformGrid;
            var oldTiles = prev == null ? new ActionTile[0] : prev.Children.OfType<ActionTile>().ToArray();
            int columns = Math.Max(1, grid.Columns), rows = Math.Max(1, grid.Rows);
            int index = 0;
            foreach (var target in grid.Children.OfType<ActionTile>())
            {
                var match = oldTiles.FirstOrDefault(x => x.Entry == target.Entry);
                var row = target.Child as DockPanel;
                bool wide = row != null && row.Children.Count > 1;
                double r = index / columns;
                var file = new FileMotion { tile = target, original = target.RenderTransform,
                                            shift = new TranslateTransform(), columns = columns,
                                            column = (index % columns + (wide ? 0 : .5)) / columns,
                                            row = (r + .5) / rows, originalClip = target.Clip,
                                            enter = (wide ? .37 : .43) + .16 * r / Math.Max(1, rows - 1) };
                file.artTransform = target.Artwork.RenderTransform;
                file.artOrigin = target.Artwork.RenderTransformOrigin;
                file.firstScale = .84;
                file.scale = new ScaleTransform();
                target.Artwork.RenderTransformOrigin = new Point(.5, .5);
                target.Artwork.RenderTransform = file.scale;
                if (wide)
                {
                    file.reveal = new RectangleGeometry();
                    target.Clip = file.reveal;
                }
                if (match != null && wide)
                {
                    var icon = match.Artwork;
                    var art = target.Artwork;
                    Point start = icon.TranslatePoint(new Point(icon.ActualWidth * .5, icon.ActualHeight * .5), small);
                    Point end = art.TranslatePoint(new Point(art.ActualWidth * .5, art.ActualHeight * .5), large);
                    file.delta = start - end;
                    file.endPoint = end;
                    file.source = icon;
                    file.halfSize = art.ActualWidth * .5;
                    // Wrapped icons travel through the gap between rows before
                    // crossing a neighbour. The endpoints stay exact in reverse.
                    int oldRow = Array.IndexOf(oldTiles, match) / Math.Max(1, prev.Columns);
                    file.changeRow = oldRow != r;
                    if (prev.Columns != columns && file.changeRow)
                        file.bend = Math.Sign(r - oldRow) * Math.Min(44, prev.ActualHeight / prev.Rows * .42);
                    file.firstScale = Bound(icon.ActualWidth / Math.Max(1, art.ActualWidth), .75, 1.4);
                    file.shared = true;
                    file.text = (FrameworkElement)row.Children[1];
                    file.enter = .46 + .10 * r / Math.Max(1, rows - 1);
                    HideSource(icon);
                }
                target.RenderTransform = file.shift;
                files.Add(file);
                index++;
            }
            CheckPaths();
        }
        static double Progress(double t)
        {
            return .60 * FadeRange(t, 0, 1) + .40 * Travel(t);
        }
        // A user-resized grid can have many more columns than its detail
        // list. Check prospective paths once, never in the rendering loop.
        // Give the straight, same-row moves priority over wrapped ones.
        void CheckPaths()
        {
            if (!files.Any(x => x.shared && x.changeRow))
                return;
            var accepted = new List<FileMotion>();
            foreach (var f in files.Where(x => x.shared).OrderBy(x => x.changeRow))
            {
                bool crossing = false;
                if (f.changeRow)
                    for (int step = 1; step <= 32 && !crossing; step++)
                    {
                        double t = step * .02, remain = 1 - Progress(t);
                        double dw = (from.Width - to.Width) * remain;
                        double dh = (from.Height - to.Height) * remain;
                        Point center = f.endPoint + f.Flight(dw, dh, t);
                        double size = FadeRange(t, .015, .76);
                        double radius = f.Radius(size);
                        foreach (var prior in accepted)
                        {
                            var delta = center - (prior.endPoint + prior.Flight(dw, dh, t));
                            double span = radius + prior.Radius(size);
                            if (Math.Abs(delta.X) < span && Math.Abs(delta.Y) < span)
                            {
                                crossing = true;
                                break;
                            }
                        }
                    }
                if (!crossing)
                    accepted.Add(f);
                else
                {
                    f.shared = false;
                    f.enter = Math.Max(.49, f.enter);
                    f.firstScale = .84;
                }
            }
        }
        public CardMorph(GlassBorder a, GlassBorder b, GlassBorder shell, Grid host, int order, double lag)
        {
            small = a;
            large = b;
            skin = shell;
            delay = lag;
            oldClip = a.Clip;
            newClip = b.Clip;
            smallTransform = a.RenderTransform;
            largeTransform = b.RenderTransform;
            oldZ = Panel.GetZIndex(a);
            newZ = Panel.GetZIndex(b);
            from = BoundsOf(a, host);
            to = BoundsOf(b, host);
            var source = (SectionParts)((FrameworkElement)a.Child).Tag;
            var target = (SectionParts)((FrameworkElement)b.Child).Tag;
            Share(source.icon, target.icon, .22);
            Share(source.title, target.title, .18);
            Appear(target.back, .54, 0);
            Appear(target.counter, .55, 2);
            Appear(target.navigation, .46, 0, true);
            Appear(target.rule, .25, 0);
            PrepareFiles(source, target);
            a.OnlyContent(true);
            b.OnlyContent(true);
            a.Clip = null;
            b.Clip = window;
            a.RenderTransform = smallOffset;
            b.RenderTransform = largeOffset;
            a.IsHitTestVisible = b.IsHitTestVisible = false;
            shell.IsHitTestVisible = false;
            shell.mark = b.mark;
            Panel.SetZIndex(shell, order);
            Panel.SetZIndex(a, order + 1);
            Panel.SetZIndex(b, order + 2);
            host.Children.Add(shell);
        }
        public void Sample(double t)
        {
            t = Bound((t - delay) / (1 - delay), 0, 1);
            double p = Progress(t);
            double horizontal = arrangeGrid ? FadeRange(p, .18, 1) : p;
            double vertical = Between(from.Top, to.Top, p) - arch * (4 * p * (1 - p));
            Rect r = new Rect(Between(from.Left, to.Left, horizontal), vertical,
                              Between(from.Width, to.Width, horizontal), Between(from.Height, to.Height, p));
            double radius = Between(small.CornerRadius.TopLeft, large.CornerRadius.TopLeft, p);
            skin.SetFace(r, radius);
            window.Rect = new Rect(r.Size);
            window.RadiusX = window.RadiusY = radius;
            smallOffset.X = r.Left - from.Left;
            smallOffset.Y = r.Top - from.Top;
            largeOffset.X = r.Left - to.Left;
            largeOffset.Y = r.Top - to.Top;
            small.Opacity = 1 - FadeRange(t, .01, .315);
            if (destination != null)
                destination.tint.Opacity = FadeRange(t, .46, .94);
            foreach (var file in files)
                file.Move(r, to, t);
            foreach (var part in pieces)
            {
                double f = part.shared ? p : FadeRange(t, part.enter, Math.Min(1, part.enter + .43));
                if (!part.shared)
                    part.element.Opacity = f;
                if (part.offset != null)
                {
                    part.offset.X = part.rightEdge ? r.Width - to.Width : part.distance.X * (1 - f);
                    part.offset.Y = part.distance.Y * (1 - f);
                }
            }
        }
        public void Restore(Grid host)
        {
            host.Children.Remove(skin);
            small.OnlyContent(false);
            large.OnlyContent(false);
            small.IsHitTestVisible = large.IsHitTestVisible = true;
            small.RenderTransform = smallTransform;
            large.RenderTransform = largeTransform;
            small.Clip = oldClip;
            large.Clip = newClip;
            Panel.SetZIndex(small, oldZ);
            Panel.SetZIndex(large, newZ);
            small.Opacity = 1;
            if (destination != null)
                destination.tint.Opacity = 1;
            foreach (var file in files)
                file.Restore();
            foreach (var part in pieces)
                part.Restore();
            foreach (var part in outgoing)
                part.Restore();
        }
    }
    sealed class CompanionCard
    {
        readonly GlassBorder card;
        readonly Geometry clip;
        readonly RectangleGeometry hole = new RectangleGeometry();
        readonly Rect frame;
        public CompanionCard(GlassBorder b, Grid host)
        {
            card = b;
            clip = card.Clip;
            frame = CardMorph.BoundsOf(b, host);
            Geometry outer = clip ?? new RectangleGeometry(new Rect(-9, -9, frame.Width + 18, frame.Height + 22));
            card.Clip = new CombinedGeometry(GeometryCombineMode.Exclude, outer, hole);
            card.IsHitTestVisible = false;
        }
        public void Sample(double t, GlassBorder shell)
        {
            card.Opacity = 1 - FadeRange(t, 0, .4);
            if (card.Opacity == 0)
                return;
            Rect r = shell.movingFace;
            r.Offset(-frame.Left, -frame.Top);
            hole.Rect = r;
            hole.RadiusX = hole.RadiusY = shell.FaceRadius;
        }
        public void Restore()
        {
            card.Clip = clip;
            card.IsHitTestVisible = true;
            card.Opacity = 1;
        }
    }
    void OpenWithMotion(string group)
    {
        if (transition != null && transition.kind == MotionKind.Detail && transition.name == group)
        {
            if (!transition.forward)
                ReverseTransition();
            return;
        }
        FinishTransition();
        allItems = false;
        detail = group;
        if (!BeginDetail(group, true))
            Draw();
    }
    void ReturnFromSection()
    {
        if (transition != null && transition.kind == MotionKind.Detail)
        {
            if (transition.forward)
                ReverseTransition();
            return;
        }
        FinishTransition();
        string name = detail;
        if (name == "" || query != "" || allItems || !BeginDetail(name, false))
            FocusMode(false);
    }
    bool BeginDetail(string name, bool opening)
    {
        if (!MotionReady || setup || focus || query != "" || body.ActualWidth < 1)
            return false;
        var spec = Spec(name);
        if (spec == null || spec.removed || spec.slot / 6 != board)
            return false;
        try
        {
            ClearSelection();
            panelClicks.Reset();
            var host = body;
            GlassBorder full;
            if (opening)
            {
                if (!views.Any(x => x.spec.name == name))
                    return false;
                full = Section(name, Matches(), true);
                Put(host, full, 0);
            }
            else
            {
                full = host.Children.OfType<GlassBorder>().SingleOrDefault();
                if (full == null || views.Count > 0)
                    return false;
                DisplaySections();
            }
            host.UpdateLayout();
            var source = views.First(v => v.spec.name == name);
            var morph = new CardMorph(source.card, full, Card(null, 0, 20), host, 100, 0);
            var others = views.Where(v => v != source).Select(v => new CompanionCard(v.card, host)).ToArray();
            var run = new TimelineRun {
                kind = MotionKind.Detail, name = name,
                changing = toFull => { detail = toFull ? name : ""; },
                sample = t =>
                {
                    morph.Sample(t);
                    foreach (var other in others)
                        other.Sample(t, morph.skin);
                },
                settle = toFull =>
                {
                    morph.Restore(host);
                    foreach (var other in others)
                        other.Restore();
                    if (toFull)
                    {
                        foreach (var v in views)
                            host.Children.Remove(v.card);
                        views.Clear();
                    }
                    else
                        host.Children.Remove(full);
                }
            };
            StartTransition(run, opening, 318, 248);
            return true;
        }
        catch (Exception ex)
        {
            detail = opening ? name : "";
            MotionFailure(ex);
            return true;
        }
    }
    bool SwitchWithMotion()
    {
        if (transition != null && transition.kind == MotionKind.Layout)
        {
            ReverseTransition();
            return true;
        }
        FinishTransition();
        if (!MotionReady || focus || setup || query != "" || allItems)
            return false;
        if (detail != "")
        {
            cfg.compact = !cfg.compact;
            SyncLayoutButton();
            Save();
            ReturnFromSection();
            return true;
        }
        if (views.Count == 0 || body.ActualWidth < 1)
            return false;
        bool expanding = cfg.compact;
        try
        {
            ClearSelection();
            panelClicks.Reset();
            var host = body;
            var previous = views.ToList();
            views.Clear();
            cfg.compact = !expanding;
            DisplaySections();
            var next = views.ToList();
            var compact = expanding ? previous : next;
            var expanded = expanding ? next : previous;
            host.UpdateLayout();
            var pairs = new List<CardMorph>();
            for (int i = 0; i < expanded.Count; i++)
            {
                var card = expanded[i];
                var pill = compact.First(v => v.spec == card.spec);
                int z = Panel.GetZIndex(card.card);
                int slot = card.spec.slot % 6;
                bool regular = card.spec.expanded == null && card.spec.compact == null;
                double delay = regular ? (slot / 3) * .04 : 0;
                pairs.Add(new CardMorph(pill.card, card.card, Card(null, 0, 20), host, 20 + z * 3, delay) {
                    arrangeGrid = regular, arch = regular && slot < 3 ? Math.Min(host.ActualHeight * .18, 105) : 0
                });
            }
            var run = new TimelineRun {
                kind = MotionKind.Layout,
                changing = toGrid => { cfg.compact = !toGrid; SyncLayoutButton(); },
                sample = t =>
                {
                    foreach (var pair in pairs)
                        pair.Sample(t);
                },
                settle = toGrid =>
                {
                    foreach (var pair in pairs)
                    {
                        pair.Restore(host);
                        host.Children.Remove(toGrid ? pair.small : pair.large);
                    }
                    views.Clear();
                    views.AddRange(toGrid ? expanded : compact);
                    ClipLowerSections();
                    if (cfg.compact != expanding)
                        Save();
                }
            };
            StartTransition(run, expanding, 345, 300);
            return true;
        }
        catch (Exception ex)
        {
            cfg.compact = !expanding;
            Save();
            MotionFailure(ex);
            return true;
        }
    }
}

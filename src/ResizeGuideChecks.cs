using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;

partial class Qiyu
{
    // Reuse the real WPF resize handlers. Only --test enters this path.
    void CheckResizeGuides()
    {
        var old = cfg;
        double w = Width, h = Height;
        cfg = new Config { initialized = true, opacity = 50 };
        NormalizeSections(cfg);
        Width = 1516;
        Height = 804;
        board = 0;
        history.Clear();
        foreach (bool compact in new[] { false, true })
        {
            cfg.compact = compact;
            cfg.light = compact;
            FocusMode(false);
            Ready();
            CheckGuideEdges(compact);
        }
        Width = w;
        Height = h;
        history.Clear();
        pages.Clear();
        board = 0;
        cfg = old;
        expiry = DateTime.MinValue;
        Save();
        Scan();
        FocusMode(false);
        Ready();
    }
    static bool GuidePixels(ResizeOverlay overlay, Rect aligned, double scale)
    {
        var bitmap = new RenderTargetBitmap((int)(overlay.ActualWidth * scale),
            (int)(overlay.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(overlay);
        byte[] pixel = new byte[4];
        Func<double, double, byte> alpha = (x, y) =>
        {
            bitmap.CopyPixels(new Int32Rect((int)(x * scale), (int)(y * scale), 1, 1), pixel, 4, 0);
            return pixel[3];
        };
        return alpha(210, aligned.Bottom) > 70 && alpha(aligned.Right, 155) > 70 && alpha(180, 180) == 0;
    }
    void CheckGuideEdges(bool small)
    {
        string mode = small ? "compact " : "grid ";
        var v = CardFor(basics[0]);
        var right = CardFor(basics[1]);
        var below = CardFor(basics[3]);
        Rect target = new Rect(40, 48, 304, 228);
        Rect original = new Rect(60, 68, 264, 188);
        PlaceSection(v, original);
        PlaceSection(right, new Rect(382, 48, 305, 228));
        PlaceSection(below, new Rect(40, 315, 304, 220));
        PlaceSection(CardFor(basics[2]), new Rect(755, 40, 266, 200));
        PlaceSection(CardFor(basics[4]), new Rect(730, 326, 283, 222));
        PlaceSection(CardFor(basics[5]), new Rect(1090, 307, 240, 240));
        root.UpdateLayout();
        var before = views.Select(s => s.frame).ToArray();
        int writes = writeCount;
        foreach (var grip in new[] { Handle.Left, Handle.Top, Handle.Right, Handle.Bottom,
                     Handle.Top | Handle.Left, Handle.Top | Handle.Right,
                     Handle.Bottom | Handle.Left, Handle.Bottom | Handle.Right })
        {
            bool left = (grip & Handle.Left) != 0, top = (grip & Handle.Top) != 0;
            bool x = (grip & (Handle.Left | Handle.Right)) != 0;
            bool y = (grip & (Handle.Top | Handle.Bottom)) != 0;
            BeginSectionDrag(v, grip, new Point());
            TrackSectionDrag(new Point(x ? (left ? -17 : 17) : 0, y ? (top ? -17 : 17) : 0), true);
            root.UpdateLayout();
            var overlay = sectionDrag.overlay;
            Check(mode + "alignment and fixed opposite side " + grip,
                  overlay != null && overlay.HasHorizontal == y && overlay.HasVertical == x &&
                  overlay.IsVisible && !overlay.IsHitTestVisible && !overlay.Focusable &&
                  Panel.GetZIndex(overlay) > Panel.GetZIndex(v.card) &&
                  (!x || (sectionDrag.xMatch.peer == below && !sectionDrag.xMatch.spacer &&
                    AxisEdge(v.frame, true, left) == AxisEdge(target, true, left) &&
                    AxisEdge(v.frame, true, !left) == AxisEdge(original, true, !left))) &&
                  (!y || (sectionDrag.yMatch.peer == right && !sectionDrag.yMatch.spacer &&
                    AxisEdge(v.frame, false, top) == AxisEdge(target, false, top) &&
                    AxisEdge(v.frame, false, !top) == AxisEdge(original, false, !top))));
            CancelSectionDrag();
            Check(mode + "cancel removes guide and preserves neighbours " + grip,
                  sectionDrag == null && overlay.Parent == null && body.Children.Count == 6 &&
                  writeCount == writes && views.Select(s => s.frame).SequenceEqual(before));
        }

        BeginSectionDrag(v, Handle.Bottom | Handle.Right, new Point());
        TrackSectionDrag(new Point(14, 14), true);
        Check(mode + "at six DIPs still free on approach", sectionDrag.overlay == null &&
              v.frame.Right == 338 && v.frame.Bottom == 270);
        TrackSectionDrag(new Point(15, 15), true);
        var guide = sectionDrag.overlay;
        Check(mode + "five DIPs acquires both axes", guide != null && v.frame.Bottom == 276 && v.frame.Right == 344);
        TrackSectionDrag(new Point(27, 28), true);
        Check(mode + "hold alignment inside release threshold", v.frame.Bottom == 276 && v.frame.Right == 344);
        TrackSectionDrag(new Point(29, 21), true);
        Check(mode + "independent corner release", !guide.HasVertical && guide.HasHorizontal &&
              v.frame.Right == 353 && v.frame.Bottom == 276);
        TrackSectionDrag(new Point(29, 29), true);
        Check(mode + "nine DIPs releases without offset", !guide.IsVisible && v.frame.Right == 353 && v.frame.Bottom == 285);
        TrackSectionDrag(new Point(20, 20), true);
        TrackSectionDrag(new Point(20, 20), false);
        Check(mode + "Shift hides guides even at identical coordinates", !guide.IsVisible && v.frame.Right == 344);
        TrackSectionDrag(new Point(17, 19), false);
        Check(mode + "Shift gives exact free resize", !guide.IsVisible && v.frame.Right == 341 && v.frame.Bottom == 275);
        TrackSectionDrag(sectionDrag.last, true);
        root.UpdateLayout();
        Check(mode + "release Shift reacquires and reuses the visual",
              guide == sectionDrag.overlay && guide.HasHorizontal && guide.HasVertical &&
              guide.IsVisible && body.Children.Count == 7 && writeCount == writes);
        foreach (double scale in new[] { 1.0, 1.25, 1.5, 2.0 })
            Check(mode + "horizontal and vertical guide pixels at " + scale, GuidePixels(guide, target, scale));
        var esc = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this),
                                   Environment.TickCount, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        v.card.RaiseEvent(esc);
        Check(mode + "real Esc route cancels both guides", esc.Handled && sectionDrag == null &&
              guide.Parent == null && v.frame == original && writeCount == writes);
        BeginSectionDrag(v, Handle.Right, new Point());
        TrackSectionDrag(new Point(17, 0), true);
        guide = sectionDrag.overlay;
        v.card.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) {
            RoutedEvent = Mouse.LostMouseCaptureEvent
        });
        Check(mode + "lost mouse capture route cancels guide", guide.Parent == null && sectionDrag == null &&
              v.frame == original && writeCount == writes);

        double gutter = small ? 10 : 14;
        BeginSectionDrag(v, Handle.Right, new Point());
        TrackSectionDrag(new Point(right.frame.Left - gutter - original.Right + 2, 0), true);
        root.UpdateLayout();
        var gapOverlay = sectionDrag.overlay;
        Check(mode + "gutter measure only over actual gap", sectionDrag.xMatch.peer == right &&
              sectionDrag.xMatch.spacer && v.frame.Right == right.frame.Left - gutter &&
              AlphaAt(gapOverlay, right.frame.Left - gutter / 2, 162) > 70 &&
              AlphaAt(gapOverlay, v.frame.Right, 110) == 0);
        CancelSectionDrag();

        // The same X coordinate on a diagonal card should not attract this edge.
        var rowFrame = right.frame;
        PlaceSection(right, new Rect(right.frame.X, 305, right.frame.Width, 200));
        BeginSectionDrag(v, Handle.Right, new Point());
        TrackSectionDrag(new Point(right.frame.Left - gutter - original.Right + 2, 0), true);
        Check(mode + "diagonal card does not attract a phantom gutter",
              sectionDrag.overlay == null && Math.Abs(v.frame.Right - (right.frame.Left - gutter + 2)) < .01);
        CancelSectionDrag();
        PlaceSection(right, rowFrame);

        // The stock grid provides both an alignment and a gutter. Prioritize
        // the actual shared edge, independent of which card was visited first.
        PlaceSection(right, new Rect(target.Right + gutter, rowFrame.Top, rowFrame.Width, rowFrame.Height));
        BeginSectionDrag(v, Handle.Right, new Point());
        TrackSectionDrag(new Point(16, 0), true);
        Check(mode + "direct match beats a coincident gap",
              sectionDrag.xMatch.peer == below && !sectionDrag.xMatch.spacer);
        CancelSectionDrag();
        PlaceSection(right, rowFrame);

        var previous = below.frame;
        double minWidth = MinimumSection(small, Workspace()).Width;
        PlaceSection(below, new Rect(10, 310, original.Left + minWidth - 12, 213));
        BeginSectionDrag(v, Handle.Right, new Point());
        TrackSectionDrag(new Point(minWidth - original.Width - 2, 0), true);
        Check(mode + "invalid undersized target never shows a guide",
              v.frame.Width == minWidth && sectionDrag.xMatch.peer == null && sectionDrag.overlay == null);
        CancelSectionDrag();
        PlaceSection(below, previous);
        BeginSectionDrag(v, Handle.Move, new Point());
        TrackSectionDrag(new Point(20, 20), true);
        Check(mode + "title movement never attaches a resize overlay", sectionDrag.overlay == null);
        CancelSectionDrag();

        int cycles = Environment.GetCommandLineArgs().Contains("--guide-long") ? 1024 : 48;
        for (int i = 0; i < cycles; i++)
        {
            BeginSectionDrag(v, Handle.Right | Handle.Bottom, new Point());
            TrackSectionDrag(new Point(18, 16), true);
            var visual = sectionDrag.overlay;
            TrackSectionDrag(new Point(19, 17), true);
            if (visual == null || visual != sectionDrag.overlay || !visual.HasHorizontal || !visual.HasVertical)
                throw new InvalidOperationException("Guide reuse");
            CancelSectionDrag();
            if (visual.Parent != null || sectionDrag != null || body.Children.Count != 6)
                throw new InvalidOperationException("Guide leak");
        }
        Check(mode + cycles + " guide cycles, no writes or neighbour changes",
              writeCount == writes && views.Select(s => s.frame).SequenceEqual(before));

        BeginSectionDrag(v, Handle.Bottom, new Point());
        TrackSectionDrag(new Point(0, 17), true);
        var lastGuide = sectionDrag.overlay;
        FinishSectionDrag(true, true);
        var saved = ReadConfig(file).sections.Single(s => s.name == v.spec.name);
        Check(mode + "one save persists aligned edge, no stale overlay",
              writeCount == writes + 1 && lastGuide.Parent == null && body.Children.Count == 6 &&
              v.frame.Bottom == right.frame.Bottom && NearRect(SectionRect(saved, small, Workspace()), v.frame) &&
              views.Where(s => s != v).All(s => s.frame == before[views.IndexOf(s)]));
        UndoLayout();
        Ready();
        Check(mode + "undo cleans up guide and restores previous layout",
              sectionDrag == null && history.Count == 0 && body.Children.Count == 6 &&
              Spec(basics[0]).Bounds(small) == null);
        var live = CardFor(basics[0]);
        PlaceSection(live, original);
        PlaceSection(CardFor(basics[1]), rowFrame);
        BeginSectionDrag(live, Handle.Bottom, new Point());
        TrackSectionDrag(new Point(0, 19), true);
        var last = sectionDrag.overlay;
        Width -= 36;
        UpdateLayout();
        Check(mode + "workspace change removes active guides",
              last != null && last.Parent == null && sectionDrag == null && body.Children.Count == 6);
        Width += 36;
        UpdateLayout();
    }
}

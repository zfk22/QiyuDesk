using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Automation;

partial class Qiyu
{
    void WaitMotion()
    {
        var sw = Stopwatch.StartNew();
        while (transition != null && sw.ElapsedMilliseconds < 1500)
            Pump(17);
        if (transition != null || liveClocks != 0 || motionFault || (motionDeadline != null && motionDeadline.IsEnabled))
            throw new InvalidOperationException("Motion failed to release a transition");
        root.UpdateLayout();
    }
    void ProfileRun(string label, Action command)
    {
        var start = Stopwatch.StartNew();
        command();
        var run = transition;
        long setupMs = start.ElapsedMilliseconds;
        if (run == null)
            throw new InvalidOperationException("No transition " + label);
        WaitMotion();
        results.Add(label + " setup " + setupMs + "ms, duration " + start.ElapsedMilliseconds +
                    "ms, frames " + run.samples + ", handler total " +
                    (run.workTicks * 1000.0 / Stopwatch.Frequency).ToString("0.0") + "ms. Times " +
                    String.Join(",", run.stamps));
    }
    void MotionBench(string label)
    {
        int idle = 0;
        EventHandler tick = delegate { idle++; };
        CompositionTarget.Rendering += tick;
        try { Pump(380); }
        finally { CompositionTarget.Rendering -= tick; }
        results.Add(label + " tier " + (RenderCapability.Tier >> 16) + " idle frames/380ms " + idle);
        ProfileRun(label + " open", delegate { ExpandSection(basics[1]); });
        ProfileRun(label + " return", ReturnFromSection);
        ProfileRun(label + " to compact", SwitchView);
        ProfileRun(label + " to grid", SwitchView);
    }
    void MotionPreview(string name, double position)
    {
        transition.sample(position);
        root.UpdateLayout();
        FollowMotion();
        SnapshotOnColor(name);
    }
    void CheckMotion()
    {
        var args = Environment.GetCommandLineArgs();
        var key = basics[1];
        if (args.Contains("--no-motion"))
            cfg.animate = false;
        cfg.compact = false;
        FocusMode(false);
        Ready();
        if (!UiMotion.Enabled)
        {
            CheckPagePan(CardFor(key), false);
            ExpandSection(key);
            Check("reduced motion opens one usable section without starting an animation",
                  transition == null && liveClocks == 0 && body.Children.Count == 1 &&
                  body.Children[0].IsHitTestVisible && detail == key);
            ReturnFromSection();
            SwitchView();
            Check("reduced motion switches to compact instantly", cfg.compact && ValidLayoutButton(true) &&
                  transition == null && views.Count > 0 && views.All(v => v.small));
            SwitchView();
            ToggleBlank();
            Check("reduced motion hides immediately and leaves no timer", gestureHidden && !IsVisible &&
                  transition == null && (motionDeadline == null || !motionDeadline.IsEnabled));
            ToggleBlank();
            Ready();
            AssertStableBoard("reduced motion restores the desktop and all hit targets");
            return;
        }
        if (args.Contains("--motion-bench"))
        {
            MotionBench("outside");
            double savedLeft = Left, savedTop = Top;
            // A transparent two-unit strip reaches the leftmost virtual monitor.
            // All content stays outside. This measures WPF's on-display rendering path.
            Left = SystemParameters.VirtualScreenLeft - Width + 2;
            Top = SystemParameters.VirtualScreenTop;
            Pump(135);
            MotionBench("edge");
            int mist = cfg.frost;
            SetMist(0);
            Pump(100);
            MotionBench("clear");
            SetMist(mist);
            Left = savedLeft;
            Top = savedTop;
            Pump(125);
        }
        if (args.Contains("--motion-pictures"))
        {
            ExpandSection(key);
            MotionPreview("open-00", 0);
            MotionPreview("open-18", .18);
            MotionPreview("open-38", .38);
            MotionPreview("open-58", .58);
            MotionPreview("open-80", .80);
            MotionPreview("open-99", .99);
            FinishTransition();
            ReturnFromSection();
            FinishTransition();
            SwitchView();
            MotionPreview("layout-55", .55);
            MotionPreview("layout-28", .28);
            FinishTransition();
            ExpandSection(basics[4]);
            MotionPreview("compact-28", .28);
            MotionPreview("compact-55", .55);
            FinishTransition();
            ReturnFromSection();
            FinishTransition();
            SwitchView();
            FinishTransition();
            Ready();
        }
        var start = Stopwatch.StartNew();
        ExpandSection(key);
        results.Add("Start motion: " + start.ElapsedMilliseconds + " ms");
        Check("live detail animation created", transition != null && transition.kind == MotionKind.Detail);
        WaitMotion();
        results.Add("Expansion rendered " + lastMotionSamples + " samples over " + start.ElapsedMilliseconds + " ms");
        Check("detail ends at one fully interactive card", views.Count == 0 && body.Children.Count == 1 &&
              !((GlassBorder)body.Children[0]).contentOnly && body.Children[0].IsHitTestVisible);
        ReturnFromSection();
        WaitMotion();
        results.Add("Return frames " + lastMotionSamples);
        Check("all views restored", views.Count == 6 && body.Children.Count == 6 && detail == "");
        MotionInteractions();
    }
    void SeekMotion(double position)
    {
        var run = transition;
        if (run == null)
            throw new InvalidOperationException("no running transition");
        run.position = position;
        run.sample(position);
        root.UpdateLayout();
        FollowMotion();
    }
    GlassBorder ActiveFace()
    {
        return body.Children.OfType<GlassBorder>().Single(b => !b.movingFace.IsEmpty);
    }
    void AssertStableBoard(string step)
    {
        root.UpdateLayout();
        Check(step, transition == null && pageSlide == null && pan == null &&
              (pageDeadline == null || !pageDeadline.IsEnabled) && liveClocks == 0 && !motionFault &&
              (motionDeadline == null || !motionDeadline.IsEnabled) && root.Opacity == 1 &&
              IsVisible && root.IsHitTestVisible && detail == "" && query == "" && !setup && !focus &&
              views.Count == 6 && body.Children.Count == 6 && views.All(v => v.card.Parent == body &&
              v.card.IsHitTestVisible && v.card.Opacity == 1 && !v.card.contentOnly && v.small == cfg.compact &&
              v.card.movingFace.IsEmpty && InsideWorkspace(v.frame, Workspace())));
    }
    void WaitPage()
    {
        var sw = Stopwatch.StartNew();
        while (pageSlide != null && sw.ElapsedMilliseconds < 1000)
            Pump(17);
        if (pageSlide != null)
            throw new InvalidOperationException("page overlay leaked");
        root.UpdateLayout();
    }
    void CheckDetailPaths(string key, Size size, int customColumns)
    {
        Width = size.Width;
        Height = size.Height;
        FocusMode(false);
        Ready();
        var v = CardFor(key);
        if (customColumns != 0)
        {
            PlaceSection(v, new Rect(10, 10, 100 * customColumns + 38, 394));
            ClipLowerSections();
            root.UpdateLayout();
        }
        ExpandSection(key);
        root.UpdateLayout();
        var panel = (FileRows)body.Children.OfType<GlassBorder>()
            .Where(f => ReadParts(f) != null && !views.Any(x => x.card == f))
            .Select(f => ReadParts(f).files).Single();
        var dest = panel.Children.OfType<ActionTile>().ToArray();
        var rects = new Rect[dest.Length];
        double largest = 0;
        bool contained = true;
        int frames = customColumns == 0 ? 100 : 80;
        for (int k = 0; k <= frames; k++)
        {
            SeekMotion((double)k / frames);
            var bounds = ActiveFace().movingFace;
            bounds.Inflate(1, 1);
            for (int i = 0; i < dest.Length; i++)
            {
                var art = dest[i].Artwork;
                var box = art.TransformToAncestor(body).TransformBounds(new Rect(art.RenderSize));
                rects[i] = box;
                if (dest[i].Opacity < .35)
                    continue;
                contained &= bounds.Contains(box);
                for (int j = 0; j < i; j++)
                {
                    if (dest[j].Opacity < .35)
                        continue;
                    var cut = Rect.Intersect(box, rects[j]);
                    if (!cut.IsEmpty)
                        largest = Math.Max(largest, cut.Width * cut.Height / Math.Max(1, box.Width * box.Height));
                }
            }
        }
        Check("icon paths stay within the card without visible overlap at " + size.Width + "x" + size.Height +
              " (" + v.columns + " to " + panel.Columns + " columns, " + (frames + 1) + " samples)",
              contained && largest < .02);
        FinishTransition();
        ReturnFromSection();
        FinishTransition();
    }
    void CheckFlowSizes(string key)
    {
        if (!MotionReady)
            return;
        double w = Width, h = Height;
        foreach (var size in new[] { new Size(804, 570), new Size(1024, 660), new Size(1280, 700),
                                     new Size(1366, 728), new Size(1440, 810), new Size(1516, 804),
                                     new Size(1680, 900), new Size(1920, 1080) })
            CheckDetailPaths(key, size, 0);
        for (int columns = 1; columns <= 10; columns++)
            CheckDetailPaths(key, new Size(1516, 804), columns);
        Width = w;
        Height = h;
        FocusMode(false);
        Ready();
    }
    void CheckContinuousPaging(SectionView v)
    {
        var key = v.spec.name;
        var p = ReadParts(v.card);
        int total = p.pageCount;
        int saved = writeCount;
        Check("three-page fixture for cyclic page input", total == 3 && p.pageIndex == 0);
        WheelPage(v.card, 90, true, 10);
        WheelPage(v.card, 35, false, 21);
        WheelPage(v.card, 90, true, 28);
        WheelPage(v.card, 30, true, 280);
        Check("partial wheel input expires and does not leak across axes",
              p.pageIndex == 0 && pageSlide == null);
        WheelPage(v.card, 90, true, 305);
        Check("partial horizontal wheel deltas add to one page", p.pageIndex == 1);
        if (MotionReady)
        {
            var s = pageSlide;
            var original = s.previous;
            FreezePage(s, -s.width * .53);
            TurnPage(key, total, 1);
            FreezePage(s, -s.width * 1.83);
            TurnPage(key, total, 1);
            Check("cyclic forward scroll does not travel backwards through old pages",
                  pageSlide == s && s.current == original && s.end < s.start && s.slots.Count <= 3 &&
                  Math.Abs(s.start + s.width * 1.83) < .01);
            int count = Environment.GetCommandLineArgs().Contains("--page-long") ? 2048 : 82;
            int expected = 0;
            for (int k = 0; k < count; k++)
            {
                if (pageSlide != null)
                    FreezePage(pageSlide, Between(pageSlide.start, pageSlide.end, .15 + (k % 7) * .12));
                double last = pageSlide == null ? 0 : pageSlide.shift.X;
                int step = ((k / 9) % 2 == 0 ? 1 : -1) * (k % 11 == 0 ? -1 : 1);
                expected = (expected + step + total) % total;
                TurnPage(key, total, step);
                s = pageSlide;
                if (p.pageIndex != expected || pages[key] != expected)
                    throw new InvalidOperationException("wrong logical page " + k);
                if (s == null)
                    continue;
                double visible = s.slots.Sum(cell => Math.Max(0, s.width - Math.Abs(cell.x + s.start)));
                if (s.slots.Count > 3 || Math.Abs(visible - s.width) > .01 || Math.Abs(s.start - last) > .001 ||
                    s.slots.Count(c => c.grid.IsHitTestVisible) != 1 ||
                    !s.slots.Any(c => c.grid == s.current && c.index == expected) ||
                    s.slots.Select(c => c.x).Distinct().Count() != s.slots.Count)
                    throw new InvalidOperationException("page strip continuity " + k);
            }
            WaitPage();
            Check(count + " interrupted turns keep the viewport covered with one interactive destination",
                  p.pageIndex == expected && !pageDeadline.IsEnabled && p.files.Parent == v.card.Child);
        }
        // Real screen-space packing, including the negative off-screen test window.
        Point location = v.card.PointToScreen(new Point(45, 28));
        long packed = unchecked((ushort)(int)location.X) | ((long)unchecked((ushort)(int)location.Y) << 16);
        int from = p.pageIndex;
        bool handled = false;
        Hook(hwnd, 0x020E, new IntPtr(-120 << 16), new IntPtr(packed), ref handled);
        Check("signed screen coordinates and reversed horizontal wheel are routed to the hovered card",
              handled && p.pageIndex == (from - 1 + total) % total);
        FinishPage();
        if (p.pageIndex != 0)
            TurnPage(key, total, -p.pageIndex);
        FinishPage();
        pages.Remove(key);
        root.UpdateLayout();
        Check("after rapid turns the original page is usable with no disk writes",
              writeCount == saved && p.pageIndex == 0 && p.files.IsHitTestVisible &&
              ((FileRows)p.files).Children.OfType<ActionTile>().First().Entry == v.data[0]);
    }
    static void FreezePage(PageSlide page, double x)
    {
        page.shift.BeginAnimation(TranslateTransform.XProperty, null);
        page.shift.X = x;
    }
    void CheckReversiblePage(SectionView view)
    {
        var page = pageSlide;
        var parts = page.parts;
        var outgoing = page.previous;
        var incoming = page.current;
        var first = (FrameworkElement)page.panel.Children[0];
        double x = Between(page.start, page.end, .43);
        FreezePage(page, x);
        TurnPage(page.key, parts.pageCount, -1);
        Check("turning back at 43% starts on the visible frame and reuses the outgoing grid",
              pageSlide == page && Math.Abs(page.start - x) < .001 && page.current == outgoing &&
              !incoming.IsHitTestVisible && parts.pageIndex == 0 && page.end == 0 &&
              (parts.pageLabel == null || parts.pageLabel.Text.StartsWith("1 / ")));
        FreezePage(page, x / 2);
        TurnPage(page.key, parts.pageCount, 1);
        Check("second reversal preserves both grids, header and caption",
              pageSlide == page && page.current == incoming && page.slots.Count == 2 &&
              Math.Abs(page.start - x / 2) < .001 && first == page.panel.Children[0] &&
              first.Parent == view.card.Child && !outgoing.IsHitTestVisible && parts.pageIndex == 1);
    }
    void CheckPagePan(SectionView v, bool animated)
    {
        var p = ReadParts(v.card);
        if (p == null || p.pageCount < 2)
            return;
        root.UpdateLayout();
        int before = p.pageIndex, saves = writeCount;
        var original = p.files;
        double width = p.files.ActualWidth;
        int forward = (before + 1) % p.pageCount;
        var tile = ((UniformGrid)p.files).Children.OfType<ActionTile>().First();
        Point at = tile.TranslatePoint(new Point(tile.ActualWidth / 2, tile.ActualHeight / 2), v.card);
        Check("file tiles keep their own drag gesture and the page number accepts horizontal drag",
              !CanPan(v.card, at) && (p.pageGrip == null ||
              CanPan(v.card, p.pageGrip.TranslatePoint(new Point(7, 7), v.card))));
        pan = new PagePan { owner = v.card, parts = p };
        TrackPan(new Point(-width * .23, 0));
        if (animated)
        {
            Check("a short drag tracks the pointer and does not yet commit a page",
                  pageSlide != null && !pageSlide.layer.IsHitTestVisible && p.pageIndex == before &&
                  p.files == original && Math.Abs(pageSlide.shift.X + width * .23) < .01);
            TrackPan(new Point(width * .16, 3));
            Check("preview crosses the origin without an empty strip",
                  pageSlide.slots.Count <= 3 && pageSlide.slots.Any(s => s.x == -pageSlide.width));
        }
        EndPan();
        WaitPage();
        Check("a short drag springs back to the original content and releases the timer",
              p.files == original && p.pageIndex == before && pan == null && p.files.IsHitTestVisible &&
              (pageDeadline == null || !pageDeadline.IsEnabled));
        pan = new PagePan { owner = v.card, parts = p };
        TrackPan(new Point(width * .6, 0));
        FinishPage();
        Check("cancelling a preview does not commit a page", p.files == original && pan == null &&
              pageSlide == null && p.pageIndex == before && p.files.Parent == v.card.Child);
        pan = new PagePan { owner = v.card, parts = p };
        TrackPan(new Point(-width * .54, 3));
        EndPan();
        if (!animated)
            Check("reduced motion commits a long drag synchronously", pageSlide == null);
        WaitPage();
        Check("a deliberate drag commits exactly one page without writing settings",
              p.pageIndex == forward && pages[p.pageKey] == forward && p.files != original &&
              p.files.IsHitTestVisible && writeCount == saves);
        TurnPage(p.pageKey, p.pageCount, -1);
        WaitPage();
    }
    void MotionInteractions()
    {
        var key = basics[1];
        var previous = CardFor(key);
        var before = CardMorph.BoundsOf(previous.card, body);
        var oldDock = dock;
        var top = search;
        var slider = quickSlider;
        var group = SectionMenu(previous, null);
        FindAction(group, "展开「" + key + "」").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        var run = transition;
        Check("menu expansion begins on the clicked card",
              run != null && NearRect(ActiveFace().movingFace, before) && detail == key);
        root.UpdateLayout();
        var smallList = (UniformGrid)ReadParts(previous.card).files;
        var largeList = (UniformGrid)body.Children.OfType<GlassBorder>()
            .Where(b => !views.Any(v => v.card == b) && ReadParts(b) != null)
            .Select(b => ReadParts(b).files).Single();
        var home = smallList.Children.OfType<ActionTile>().First();
        var shared = largeList.Children.OfType<ActionTile>().First(t => t.Entry == home.Entry);
        Func<ActionTile, Point> center = b => b.Artwork.TranslatePoint(
            new Point(b.Artwork.ActualWidth * .5, b.Artwork.ActualHeight * .5), body);
        Check("detail starts with the icon at its original center and size",
              (center(home) - center(shared)).Length < 1.5 &&
              Math.Abs(shared.Artwork.RenderTransform.Value.M11 * shared.Artwork.ActualWidth -
                       home.Artwork.ActualWidth) < .1);
        var oldArea = before.Width * before.Height;
        for (int i = 1; i <= 20; i++)
        {
            SeekMotion(i * .05);
            var r = ActiveFace().movingFace;
            if (r.Width * r.Height < oldArea - .001 || !InsideWorkspace(r, Workspace()) ||
                root.Opacity != 1 || liveClocks != 1 || top != search || slider != quickSlider || oldDock != dock)
                throw new InvalidOperationException("invalid shared card frame " + i + ": " + r);
            oldArea = r.Width * r.Height;
        }
        var end = ActiveFace().movingFace;
        Check("20 intermediate bounds stay monotonic with stationary search, slider and dock",
              end.Width > before.Width && end.Height > before.Height);
        Check("artwork reaches native scale without scaling its text", shared.Artwork.RenderTransform.Value.IsIdentity &&
              shared.Child.RenderTransform.Value.IsIdentity);
        SeekMotion(.53);
        var middle = ActiveFace().movingFace;
        ReturnFromSection();
        Check("mid-flight return reverses the same frame", transition == run && !run.forward &&
              run.duration < run.forwardMs &&
              detail == "" && middle == ActiveFace().movingFace);
        WaitMotion();
        Check("cancelling detail preserves original controls and pointer hit targets",
              CardFor(key) == previous && NearRect(before, CardMorph.BoundsOf(previous.card, body)) &&
              HitSection(previous, new Point(44, 29)) == Handle.Move);
        AssertStableBoard("reversal settles completely");
        ExpandSection(key);
        Pump(95);
        if (transition != null && frost != null && frost.Visible)
            Check("one moving mask follows the selected section", frost.MovingCount == 1 && frost.Under(hwnd));
        FinishTransition();
        root.UpdateLayout();
        var full = (GlassBorder)body.Children[0];
        Check("expanded endpoint uses exact final size and original dock",
              NearRect(end, CardMorph.BoundsOf(full, body)) && dock == oldDock);
        ReturnFromSection();
        SeekMotion(.44);
        ExpandSection(key);
        FinishTransition();
        Check("reverse collapse on the same detail", detail == key && body.Children.Count == 1 && full == body.Children[0]);
        ReturnFromSection();
        WaitMotion();
        Pump(70);
        Check("restored glass has no temporary masks",
              frost == null || (!frost.Visible || frost.MovingCount == 0 && frost.Count >= 9));
        var card = CardFor(key);
        int size = card.rows * card.columns;
        int total = Math.Max(1, (card.data.Count + size - 1) / size);
        if (total > 1)
        {
            var untouched = CardFor(basics[0]).card;
            pages[key] = 0;
            TurnPage(key, total, 1);
            Check("page slide keeps other sections and dock in place",
                  pageSlide != null && pageSlide.previous.IsHitTestVisible == false &&
                  pageSlide.current.IsHitTestVisible && untouched == CardFor(basics[0]).card && oldDock == dock);
            CheckReversiblePage(card);
            for (int i = 0; i < 32; i++)
                TurnPage(key, total, i % 2 == 0 ? -1 : 1);
            WaitPage();
            var cells = (UniformGrid)ReadParts(card.card).files;
            Check("35 rapid page flips leave a single live grid at the correct page",
                  cells.Parent == card.card.Child && cells.Opacity == 1 && pages[key] == 1 &&
                  cells.Children.OfType<ActionTile>().First().Entry == card.data[size]);
            CheckPagePan(card, true);
            TurnPage(key, total, -1);
            ExpandSection(key);
            Check("expanding during page swipe removes the old overlay", pageSlide == null && transition != null);
            search.Text = items.First().Display;
            Check("typing interrupts the card without stale content", transition == null && query != "" &&
                  detail == "" && Matches().Count > 0 && body.Children.Count == 1);
            search.Clear();
            Ready();
        }
        AssertStableBoard("search exit clears in-flight content");
        int writes = writeCount;
        SwitchView();
        SeekMotion(.45);
        Check("layout handoff uses six live glass faces",
              body.Children.OfType<GlassBorder>().Count(b => !b.movingFace.IsEmpty) == 6);
        for (int i = 0; i < 99; i++)
            SwitchView();
        Check("100 F6 inputs reuse a single clock without disk churn",
              liveClocks == 1 && !cfg.compact && writeCount == writes);
        FinishTransition();
        AssertStableBoard("rapid switching has no leftover views");
        Check("cancelled F6 toggles do not write settings", writeCount == writes);
        Check("F6 reversal restores toolbar icon, tooltip and accessible name", ValidLayoutButton(false));
        SwitchView();
        WaitMotion();
        Check("compact view commits once and restores full input", cfg.compact && ReadConfig(file).compact &&
              writeCount == writes + 1 && views.All(v => v.card.IsHitTestVisible && v.small));
        Check("compact layout updates existing toolbar control", ValidLayoutButton(true));
        var pill = CardMorph.BoundsOf(CardFor(key).card, body);
        ExpandSection(key);
        Check("compact expansion originates on the pill", NearRect(pill, ActiveFace().movingFace));
        WaitMotion();
        ReturnFromSection();
        WaitMotion();
        Check("compact returns to saved position", NearRect(pill, CardMorph.BoundsOf(CardFor(key).card, body)));
        SwitchView();
        WaitMotion();
        AssertStableBoard("grid returns correctly from compact");
        CheckCustomAndToolbar(key);
        ToggleBlank();
        SeekMotion(.49);
        Check("fade preserves status and input is protected", root.Opacity > .35 && root.Opacity < .65 &&
              !root.IsHitTestVisible && !gestureHidden && IsVisible);
        ToggleBlank();
        WaitMotion();
        AssertStableBoard("interrupted hide cannot leave an invisible click blocker");
        ShowFocus();
        WaitMotion();
        Check("focus hides all other cards", focus && root.Children.Count == 1 && root.IsHitTestVisible);
        ShowFocus();
        Ready();
        AssertStableBoard("exit focus restores interactions");
        ExpandSection(key);
        SeekMotion(.46);
        Settings();
        Check("opening preferences cancels detail cleanly", setup && !motionFault && liveClocks == 0 &&
              settingSlider != null && body.Children.Count == 1);
        CheckPreferenceMotion();
        FocusMode(false);
        Ready();
        var removed = Spec(key);
        RemoveSection(removed);
        Check("deletion updates immediately and fades only a detached noninteractive shell",
              removed.removed && !Groups().Contains(key) && transition != null &&
              transition.kind == MotionKind.Removal && !body.Children[body.Children.Count - 1].IsHitTestVisible);
        UndoLayout();
        Ready();
        AssertStableBoard("undo during removal keeps all six cards live");
        bool originalStyle = cfg.light;
        var originalFrost = cfg.frost;
        var originalOpacity = cfg.opacity;
        foreach (int alpha in new[] { 0, 77, 100 })
        {
            cfg.light = !cfg.light;
            SetTransparency(alpha);
            SetMist(alpha == 0 ? 0 : 30);
            LayoutBoard();
            Ready();
            ExpandSection(key);
            SeekMotion(.46);
            Check("light/dark surface and no opacity jump at " + alpha + "%", transition != null &&
                  Math.Abs(ActiveFace().skin.Body.Opacity - (100 - alpha) / 100d) < .001 &&
                  Math.Abs(toolsSkin.Body.Opacity - surface.Body.Opacity) < .001);
            ReturnFromSection();
            FinishTransition();
        }
        cfg.light = originalStyle;
        SetTransparency(100 - originalOpacity);
        SetMist(originalFrost);
        FlushChanges();
        cfg.animate = false;
        Save();
        LayoutBoard();
        Ready();
        ExpandSection(key);
        Check("animation preference persists and opening remains available without animation",
              !ReadConfig(file).animate && !UiMotion.Enabled && detail == key && transition == null &&
              body.Children.Count == 1);
        ReturnFromSection();
        ToggleBlank();
        Check("no animation preference hides immediately", gestureHidden && !IsVisible && transition == null);
        ToggleBlank();
        cfg.animate = true;
        Save();
        LayoutBoard();
        Ready();
        Check("animation can be enabled again", UiMotion.Enabled && ReadConfig(file).animate);
        AssertStableBoard("disable and re-enable round trip");
        if (stress)
        {
            MotionStress();
            CheckInterruptedClock(key);
        }
    }
    bool ValidLayoutButton(bool small)
    {
        string tip = small ? "展开分区 · F6" : "紧凑视图 · F6";
        return layoutButton != null && Equals(layoutButton.ToolTip, tip) &&
               ((TextBlock)layoutButton.Child).Text == (small ? "\uE80A" : "\uE8FD") &&
               AutomationProperties.GetName(layoutButton) == tip;
    }
    void CheckCustomAndToolbar(string key)
    {
        var spec = Spec(key);
        var large = spec.expanded;
        var small = spec.compact;
        spec.expanded = new SectionBounds { x = .065, y = .38, w = .45, h = .48 };
        spec.compact = new SectionBounds { x = .43, y = .14, w = .35, h = .17 };
        LayoutBoard();
        Ready();
        var button = layoutButton;
        Rect moved = CardMorph.BoundsOf(CardFor(key).card, body);
        ExpandSection(key);
        Check("custom moved and resized card expands from its own bounds",
              NearRect(moved, ActiveFace().movingFace));
        FinishTransition();
        ReturnFromSection();
        SeekMotion(0);
        Check("custom return has no jump before completion", NearRect(moved, ActiveFace().movingFace));
        FinishTransition();
        AssertStableBoard("custom layout restores overlap clipping and input");
        ExpandSection(key);
        FinishTransition();
        SwitchView();
        SeekMotion(0);
        Check("F6 in detail targets the saved compact bounds and keeps the button",
              cfg.compact && layoutButton == button && ValidLayoutButton(true) &&
              NearRect(ActiveFace().movingFace, SectionRect(spec, true, Workspace())));
        FinishTransition();
        SwitchView();
        FinishTransition();
        Check("F6 preserves both layouts and the original button", !cfg.compact &&
              layoutButton == button && ValidLayoutButton(false) &&
              NearRect(moved, CardMorph.BoundsOf(CardFor(key).card, body)));
        spec.expanded = large;
        spec.compact = small;
        Save();
        LayoutBoard();
        Ready();
    }
    void CheckPreferenceMotion()
    {
        double height = Height;
        Height = 590;
        root.UpdateLayout();
        Pump(75);
        Func<ScrollViewer> scroller = () =>
            ((DockPanel)((GlassBorder)body.Children[0]).Child).Children.OfType<ScrollViewer>().Single();
        var scroll = scroller();
        scroll.ScrollToVerticalOffset(Math.Min(134, scroll.ScrollableHeight));
        root.UpdateLayout();
        Pump(50);
        var y = scroll.VerticalOffset;
        Draw();
        root.UpdateLayout();
        Pump(70);
        var current = scroller();
        Check("preferences refresh in place without replaying the entry or losing scroll position",
              y > 10 && Math.Abs(current.VerticalOffset - y) < 1 && !body.Children[0].HasAnimatedProperties);
        Height = height;
        root.UpdateLayout();
    }
    void CheckInterruptedClock(string key)
    {
        // Freeze progress while the dispatcher stays live, then inject an exception
        // in the isolated test process. The user's renderer and logs are never used.
        int originalWrites = writeCount;
        ExpandSection(key);
        var run = transition;
        run.time.Reset();
        run.start = .46;
        SeekMotion(.46);
        WaitMotion();
        Check("stalled progress reaches the intended end via the deadline",
              detail == key && body.Children.Count == 1 && body.Children[0].IsHitTestVisible &&
              !run.time.IsRunning && !motionDeadline.IsEnabled && !motionFault);
        ReturnFromSection();
        FinishTransition();
        ExpandSection(key);
        transition.sample = delegate { throw new InvalidOperationException("Intentional test render fault"); };
        RenderTransition(null, EventArgs.Empty);
        Ready();
        Check("injected rendering fault removes clocks and keeps the requested view clickable",
              motionFault && detail == key && !UiMotion.Enabled && transition == null &&
              !motionDeadline.IsEnabled && liveClocks == 0 && body.Children.Count == 1 &&
              root.Opacity == 1 && root.IsHitTestVisible && body.Children[0].IsHitTestVisible);
        ReturnFromSection();
        ExpandSection(key);
        ReturnFromSection();
        Ready();
        Check("fallback permits navigation without changing the saved animation option",
              motionFault && transition == null && detail == "" && views.Count == 6 &&
              views.All(v => v.card.IsHitTestVisible) && cfg.animate && writeCount == originalWrites);
        motionFault = false;
        LayoutBoard();
        Ready();
        AssertStableBoard("normal board restored after resilience tests");
    }
    void MotionStress()
    {
        Pump(480);
        var self = Process.GetCurrentProcess();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        self.Refresh();
        long baseline = GC.GetTotalMemory(false);
        int handles = self.HandleCount;
        int count = 0;
        int written = writeCount;
        var before = cfg.sections.Select(s => s.name + s.slot + s.removed).ToArray();
        var first = Stopwatch.StartNew();
        int repetitions = Environment.GetCommandLineArgs().Contains("--motion-long") ? 1024 : 64;
        for (int i = 0; i < repetitions; i++)
        {
            string key = basics[i % 6];
            ExpandSection(key);
            SeekMotion(.17 + .7 * (i % 12) / 12d);
            if (i % 3 == 0)
                FinishTransition();
            ReturnFromSection();
            SeekMotion(.35);
            FinishTransition();
            if (i % 4 == 0)
            {
                SwitchView();
                SeekMotion(.54);
                SwitchView();
                FinishTransition();
            }
            if (i % 8 == 0)
                Pump(23);
            if (transition != null || liveClocks != 0 || body.Children.Count != 6 ||
                views.Any(v => !v.card.IsHitTestVisible || v.card.contentOnly) || motionFault)
                throw new InvalidOperationException("motion stress " + i);
            count++;
        }
        Pump(520);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        self.Refresh();
        long delta = GC.GetTotalMemory(false) - baseline;
        int growth = self.HandleCount - handles;
        results.Add("Motion stress " + count + " cycles in " + first.ElapsedMilliseconds + "ms, managed delta " +
                    delta / 1024 + " KB, handle delta " + growth);
        Check(repetitions + " repeated animated openings, interruptions and returns",
              count == repetitions && !motionFault && writeCount == written &&
              before.SequenceEqual(cfg.sections.Select(s => s.name + s.slot + s.removed)));
        Check("animated transitions release temporary objects and handles", delta < 24 * 1024 * 1024 && growth < 85);
        AssertStableBoard("no render handler or watchdog left after stress");
    }
}

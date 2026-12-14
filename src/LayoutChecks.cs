using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Xml.Serialization;

partial class Qiyu
{
#if QA_ISOLATED
    bool wroteArrangement;
    void CheckIsolatedArrangement()
    {
        if (wroteArrangement || views.Count == 0 || !IsVisible || !activeDesk)
            return;
        bool prepare = Environment.GetCommandLineArgs().Contains("--arrange-test");
        if (prepare)
        {
            RemoveSection(Spec(basics[5]));
            root.UpdateLayout();
            var first = CardFor(basics[0]);
            BeginSectionDrag(first, Handle.Bottom | Handle.Right, new Point());
            TrackSectionDrag(new Point(-46, -29), false);
            FinishSectionDrag(true, true);
            BeginSectionDrag(first, Handle.Move, new Point());
            TrackSectionDrag(new Point(23, 15), false);
            FinishSectionDrag(true, true);
            root.UpdateLayout();
        }
        var saved = Spec(basics[0]).expanded;
        string result = views.Count + "|" + Spec(basics[5]).removed + "|" +
                        (saved == null ? "grid" : CardFor(basics[0]).frame.ToString(System.Globalization.CultureInfo.InvariantCulture));
        File.WriteAllText(Path.Combine(dir, "arrangement-" + System.Diagnostics.Process.GetCurrentProcess().Id + ".txt"), result);
        wroteArrangement = true;
    }
#endif
    static bool NearRect(Rect a, Rect b)
    {
        return Math.Abs(a.X - b.X) < 1.1 && Math.Abs(a.Y - b.Y) < 1.1 &&
               Math.Abs(a.Width - b.Width) < 1.1 && Math.Abs(a.Height - b.Height) < 1.1;
    }
    static bool InsideWorkspace(Rect r, Size area)
    {
        return r.Left >= -.01 && r.Top >= -.01 && r.Right <= area.Width + .01 &&
               r.Bottom <= area.Height + .01 && r.Width > 0 && r.Height > 0;
    }
    SectionView CardFor(string name)
    {
        return views.Single(v => v.spec.name == name);
    }
    void LayoutChecks()
    {
        // Exercise the same capture-independent handlers and menu delegates that
        // run on the real desktop. Never inject input into the user's session.
        var old = cfg;
        var originalWidth = Width;
        var originalHeight = Height;
        string[] frozenPaths = items.Select(i => i.path).OrderBy(p => p).ToArray();
        string[] originalPins = cfg.pins.ToArray();
        Save();
        cfg = ReadConfig(file);
        pages.Clear();
        board = 0;
        Width = 1516;
        Height = 804;
        cfg.compact = false;
        cfg.opacity = 42;
        FocusMode(false);
        Ready();
        Size area = Workspace();
        string first = basics[0];
        var v = CardFor(first);
        var firstFrame = v.frame;
        var neighbour = CardFor(basics[1]).frame;
        var size = v.card.RenderSize;
        var header = new Point(82, 27);
        Check("section header hit, double-click gesture excluded",
              HitSection(v, header) == Handle.Move && !EmptyPanelPoint(v.card.TranslatePoint(header, this)));
        var button = v.tools.TranslatePoint(new Point(8, v.tools.ActualHeight * .5), v.card);
        Check("pager controls remain clickable", HitSection(v, button) == Handle.None);
        var grid = ((DockPanel)v.card.Child).Children.OfType<UniformGrid>().Single();
        var tile = grid.Children.OfType<ActionTile>().First();
        Check("file drag still owns the middle of a tile",
              HitSection(v, tile.TranslatePoint(new Point(15, 17), v.card)) == Handle.None);
        var points = new Dictionary<Handle, Point> {
            { Handle.Left, new Point(2, 65) }, { Handle.Right, new Point(size.Width - 3, 65) },
            { Handle.Top, new Point(70, 5) }, { Handle.Bottom, new Point(70, size.Height - 4) },
            { Handle.Left | Handle.Top, new Point(10, 9) },
            { Handle.Left | Handle.Bottom, new Point(10, size.Height - 10) },
            { Handle.Right | Handle.Top, new Point(size.Width - 10, 9) },
            { Handle.Right | Handle.Bottom, new Point(size.Width - 10, size.Height - 10) }
        };
        foreach (var pair in points)
        {
            var edgeKind = pair.Key;
            var p = pair.Value;
            var state = new SectionDrag { view = v, initial = firstFrame, pointer = p, handle = edgeKind };
            var moved = DragBounds(state, p + new Vector(43, 29), area, false);
            Check("edge hit, cursor and fixed opposite side " + edgeKind,
                  HitSection(v, p) == edgeKind && GripCursor(edgeKind) != null &&
                  !EmptyPanelPoint(v.card.TranslatePoint(p, this)) &&
                  ((edgeKind & Handle.Left) != 0 || Math.Abs(moved.Left - firstFrame.Left) < .01) &&
                  ((edgeKind & Handle.Right) != 0 || Math.Abs(moved.Right - firstFrame.Right) < .01) &&
                  ((edgeKind & Handle.Top) != 0 || Math.Abs(moved.Top - firstFrame.Top) < .01) &&
                  ((edgeKind & Handle.Bottom) != 0 || Math.Abs(moved.Bottom - firstFrame.Bottom) < .01) &&
                  InsideWorkspace(moved, area) && !NearRect(moved, firstFrame));
        }
        var rnd = new Random(616);
        var min = MinimumSection(false, area);
        int cases = 0;
        foreach (var direction in points.Keys.Concat(new[] { Handle.Move }))
        {
            var drag = new SectionDrag { view = v, initial = firstFrame, pointer = header, handle = direction };
            for (var i = 0; i < 1200; i++)
            {
                var result = DragBounds(drag, new Point(rnd.Next(-2400, 2400), rnd.Next(-1200, 1200)), area, i % 2 == 0);
                if (!InsideWorkspace(result, area) || result.Width < min.Width - .01 || result.Height < min.Height - .01)
                    throw new InvalidOperationException("unbounded drag " + direction + " " + result);
                cases++;
            }
        }
        Check("10800 move and resize samples stayed in bounds", cases == 10800);
        int writes = writeCount;
        BeginSectionDrag(v, Handle.Move, header);
        TrackSectionDrag(header + new Vector(.2, .5), true);
        Check("sub-threshold motion does not drag", !sectionDrag.active && v.frame == firstFrame);
        TrackSectionDrag(new Point(10000, -10000), true);
        root.UpdateLayout();
        Check("drag to screen edge cannot lose header or dock", Math.Abs(v.frame.Right - area.Width) < .1 &&
              v.frame.Top == 0 && v.card.adjusting && v.card.IsVisible);
        CancelSectionDrag();
        root.UpdateLayout();
        Check("escape or lost capture restores position without write",
              NearRect(v.frame, firstFrame) && writeCount == writes && !v.card.adjusting && sectionDrag == null);
        var swapPointer = header + (neighbour.TopLeft - firstFrame.TopLeft);
        BeginSectionDrag(v, Handle.Move, header);
        TrackSectionDrag(swapPointer, true);
        Check("equal-size cards preview a swap", sectionDrag.swap == CardFor(basics[1]) &&
              NearRect(v.frame, neighbour) && NearRect(CardFor(basics[1]).frame, firstFrame));
        TrackSectionDrag(swapPointer, false);
        Check("Shift disables swapping and clips obscured icons", sectionDrag.swap == null &&
              NearRect(CardFor(basics[1]).frame, neighbour) && CardFor(basics[1]).card.Clip != null);
        CancelSectionDrag();
        Check("cancelling restores both cards and releases clipping", NearRect(v.frame, firstFrame) &&
              NearRect(CardFor(basics[1]).frame, neighbour) && views.All(x => x.card.Clip == null));
        BeginSectionDrag(v, Handle.Move, header);
        TrackSectionDrag(swapPointer, true);
        FinishSectionDrag(true, true);
        FocusMode(false);
        Ready();
        Check("pair swap persists through redraw",
              NearRect(CardFor(first).frame, neighbour) && NearRect(CardFor(basics[1]).frame, firstFrame));
        UndoLayout();
        Ready();
        v = CardFor(first);
        Check("one undo restores both swapped cards", NearRect(v.frame, firstFrame) &&
              NearRect(CardFor(basics[1]).frame, neighbour));
        writes = writeCount;
        BeginSectionDrag(v, Handle.Right | Handle.Bottom, new Point());
        var card = v.card;
        for (int i = 0; i < 160; i++)
            TrackSectionDrag(new Point(-1.43 * i, -.60 * i), false);
        root.UpdateLayout();
        Check("live resize preserves capture surface and defers disk writes",
              v.card == card && v.columns <= 2 && v.rows == 1 && writeCount == writes &&
              Math.Abs(v.card.ActualWidth - v.frame.Width) < 1);
        FinishSectionDrag(true, true);
        Rect resized = v.frame;
        Check("one write and persisted rectangle after 160 pointer samples",
              writeCount == writes + 1 && ReadConfig(file).sections.Single(x => x.name == first).expanded != null);
        Check("neighbour stays in its own position", CardFor(basics[1]).frame == neighbour);
        BeginSectionDrag(v, Handle.Move, header);
        TrackSectionDrag(header + new Vector(90, 64), false);
        FinishSectionDrag(true, true);
        root.UpdateLayout();
        var movedFrame = v.frame;
        Check("free movement preserves dimensions", v.frame.Size == resized.Size && v.frame.X == resized.X + 90 &&
              v.frame.Y == resized.Y + 64 && Panel.GetZIndex(v.card) > Panel.GetZIndex(CardFor(basics[2]).card));
        UndoLayout();
        Ready();
        v = CardFor(first);
        Check("undo movement restores just the last step", NearRect(v.frame, resized));
        BeginSectionDrag(v, Handle.Move, header);
        TrackSectionDrag(header + new Vector(90, 64), false);
        FinishSectionDrag(true, true);
        LoadConfig();
        Scan();
        FocusMode(false);
        Ready();
        Check("saved position and size survive XML reload and rescan", NearRect(CardFor(first).frame, movedFrame));
        Width = 1024;
        Height = 660;
        LayoutBoard();
        Ready();
        Check("position on smaller work area stays reachable", views.All(x => InsideWorkspace(x.frame, Workspace())) &&
              views.All(x => x.card.ActualWidth >= 190 && x.card.ActualHeight >= 130));
        Width = 1516;
        Height = 804;
        LayoutBoard();
        Ready();
        Check("resolution round trip does not drift", NearRect(CardFor(first).frame, movedFrame));
        v = CardFor(first);
        var context = SectionMenu(v, null);
        MenuPicture(context, "section-menu");
        Check("right-click offers delete, reset and manager",
              FindAction(context, "删除分类栏") != null && FindAction(context, "管理分类栏") != null &&
              FindAction(context, "还原位置和大小") != null);
        FindAction(context, "删除分类栏").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Ready();
        Check("remove built-in, no reflow, original slots and colours retained",
              !Groups().Contains(first) && views.Count == 5 && CardFor(basics[1]).card.mark == 1 &&
              CardFor(basics[1]).frame == neighbour && toast.IsHitTestVisible && cfg.pins.SequenceEqual(originalPins));
        var sampleItem = items.First(x => x.group == first);
        Check("deleted category not offered as a target",
              !FindAction(ItemMenu(sampleItem, dock), "归入分区").Items.OfType<MenuItem>().Any(x => Equals(x.Header, first)));
        ViewAllItems();
        Ready();
        Check("all-items view keeps removed-category files accessible", Matches().Count == items.Count &&
              Matches().Contains(sampleItem) && allItems);
        search.Text = sampleItem.name;
        Check("removed-category file remains searchable", Matches().Contains(sampleItem));
        FocusMode(false);
        LoadConfig();
        Scan();
        ManageSections();
        Ready();
        SnapshotOnColor("section-manager");
        var manager = (FrameworkElement)body.Children[0];
        Check("undo notification leaves management controls clear", toast.IsVisible && Grid.GetRow(toast) == 2 &&
              toast.TranslatePoint(new Point(), this).Y > manager.TranslatePoint(new Point(0, manager.ActualHeight), this).Y);
        Check("deleted state persists and can be managed", Spec(first).removed && managing && setup);
        RestoreSection(Spec(first));
        Ready();
        Check("restore recovers previous geometry and category", NearRect(CardFor(first).frame, movedFrame) &&
              Groups().Contains(first));
        ResetSectionPositions(Spec(first));
        Ready();
        Check("reset single section", NearRect(CardFor(first).frame, firstFrame));
        cfg.compact = true;
        LayoutBoard();
        Ready();
        v = CardFor(first);
        var beforeSmall = v.frame;
        Check("compact supports whole-card drag and corner resize",
              HitSection(v, new Point(35, 35)) == Handle.Move &&
              HitSection(v, new Point(12, 11)) == (Handle.Left | Handle.Top));
        BeginSectionDrag(v, Handle.Top | Handle.Right, new Point());
        TrackSectionDrag(new Point(-92, -111), false);
        FinishSectionDrag(true, true);
        BeginSectionDrag(v, Handle.Move, new Point());
        TrackSectionDrag(new Point(55, -44), false);
        FinishSectionDrag(true, true);
        Ready();
        Rect smallFrame = v.frame;
        Check("compact card reflows vertically and stays in bounds",
              ((StackPanel)v.card.Child).Orientation == Orientation.Vertical && InsideWorkspace(smallFrame, Workspace()));
        SnapshotOnColor("section-compact");
        SwitchView();
        WaitMotion();
        Ready();
        Check("compact arrangement is independent from expanded view", NearRect(CardFor(first).frame, firstFrame));
        SwitchView();
        WaitMotion();
        Ready();
        Check("compact dimensions persist across F6", NearRect(CardFor(first).frame, smallFrame));
        ResetSectionPositions(null);
        Ready();
        Check("reset current view to grid", NearRect(CardFor(first).frame, beforeSmall));
        SwitchView();
        WaitMotion();
        Ready();
        CreateSection("自定义分区");
        Ready();
        Check("seventh category has a second screen", board == 1 && views.Count == 1 && ActiveBoards().Count == 2);
        sampleItem = items.First(i => i.auto == first);
        Move(sampleItem, "自定义分区");
        var custom = Spec("自定义分区");
        RemoveSection(custom);
        Check("remove custom section returns files to automatic category without clearing rules",
              sampleItem.group == first && board == 0 && cfg.rules.Any(q => q.group == custom.name));
        RestoreSection(custom);
        Check("restore custom section reattaches manual assignment", sampleItem.group == custom.name && board == 1);
        RemoveSection(Spec(first));
        CreateSection("新项目");
        Check("adding after deletion uses the available slot", board == 0 && Spec("新项目").slot == 0);
        RestoreSection(Spec(first));
        Check("restore after replacement avoids duplicate slots",
              cfg.sections.Select(x => x.slot).Distinct().Count() == cfg.sections.Count);
        foreach (var current in cfg.sections.ToArray())
            RemoveSection(current);
        WaitMotion();
        Ready();
        Check("deleting final group preserves dock, empty state and manager",
              views.Count == 0 && Groups().Count == 0 && dock != null && dock.IsVisible &&
              body.Children.Count == 0 && FindAction(ItemMenu(sampleItem, dock), "归入分区") == null &&
              ((StackPanel)dock.Child).Children.OfType<Border>().Any(b => (b.Child as TextBlock) != null &&
                  ((TextBlock)b.Child).Text == "＋ 分类栏"));
        SnapshotOnColor("section-empty");
        UndoLayout();
        Check("undo last deletion recovers one section", Groups().Count == 1 && views.Count == 1);
        RestoreAllSections();
        Check("restore-all covers both built-in and custom groups", Groups().Count == 8 &&
              cfg.sections.All(s => !s.removed) && views.Count == 6);
        Check("no file paths or pins changed by layout operations",
              frozenPaths.SequenceEqual(items.Select(i => i.path).OrderBy(p => p)) && cfg.pins.SequenceEqual(originalPins));
        var oldSchema = Path.Combine(dir, "v15-layout.xml");
        File.WriteAllText(oldSchema, "<Config><custom><string>自定义</string></custom><opacity>27</opacity>" +
                           "<frost>30</frost><compact>false</compact><doubleBlank>true</doubleBlank></Config>");
        var legacy = ReadConfig(oldSchema);
        Check("v1.5 XML auto-migrates with all defaults and user preferences", legacy.sections.Count == 7 &&
              legacy.sections.All(x => !x.removed && x.expanded == null && x.compact == null) &&
              legacy.opacity == 27 && legacy.frost == 30 && !legacy.compact && legacy.doubleBlank);
        var invalid = Path.Combine(dir, "bad-bounds.xml");
        legacy.sections[0].expanded = new SectionBounds { x = double.NaN, y = -10, w = double.PositiveInfinity, h = 2 };
        legacy.sections[1].compact = new SectionBounds { x = .5, y = .1, w = 1, h = .3 };
        legacy.sections[2].slot = 0;
        legacy.sections[3].slot = int.MaxValue;
        legacy.sections.Add(legacy.sections[4].Copy());
        using (var stream = File.Create(invalid)) xml.Serialize(stream, legacy);
        legacy = ReadConfig(invalid);
        Check("invalid geometry, duplicates and out-of-range pages repaired", legacy.sections.Count == 7 &&
              legacy.sections.Select(s => s.slot).Distinct().Count() == 7 &&
              legacy.sections.All(s => s.expanded == null && s.compact == null && s.slot >= 0 && s.slot < 7));

        // Arrange a tall narrow card and two wide cards for the visual review.
        cfg = ReadConfig(oldSchema);
        cfg.pins = new List<string>(originalPins);
        cfg.initialized = true;
        cfg.opacity = 42;
        cfg.custom.Clear();
        Scan();
        board = 0;
        FocusMode(false);
        Ready();
        RemoveSection(Spec(basics[4]));
        RemoveSection(Spec(basics[5]));
        WaitMotion();
        v = CardFor(first);
        BeginSectionDrag(v, Handle.Bottom | Handle.Right, new Point());
        TrackSectionDrag(new Point(-178, 303), true);
        FinishSectionDrag(true, true);
        v = CardFor(basics[1]);
        BeginSectionDrag(v, Handle.Left, new Point());
        TrackSectionDrag(new Point(-178, 0), true);
        FinishSectionDrag(true, true);
        v = CardFor(basics[3]);
        BeginSectionDrag(v, Handle.Move, new Point());
        TrackSectionDrag(new Point(296, 0), true);
        FinishSectionDrag(true, true);
        v = CardFor(basics[3]);
        BeginSectionDrag(v, Handle.Right, new Point());
        TrackSectionDrag(new Point(178, 0), true);
        FinishSectionDrag(true, true);
        Ready();
        Pump(80);
        SnapshotOnColor("section-free");
        Check("variable aspect ratios adapt rows and columns", CardFor(first).rows > 3 &&
              CardFor(first).columns == 2 && CardFor(basics[1]).columns >= 5);
        Check("magnetic alignment respects gap", Math.Abs(CardFor(first).frame.Right + 14 - CardFor(basics[3]).frame.Left) < .1);
        Check("glass and hit areas track moved cards", views.All(x => NearRect(
              new Rect(x.card.TranslatePoint(new Point(), body), x.card.RenderSize), x.frame)) &&
              (frost == null || !frost.Visible || frost.Count >= views.Count + 3));
        v = CardFor(basics[2]);
        BeginSectionDrag(v, Handle.Right | Handle.Bottom, new Point());
        TrackSectionDrag(new Point(-2000, -2000), false);
        Ready();
        SnapshotOnColor("section-min");
        Check("resize feedback clears the workspace", !toast.IsVisible && launchingText.IsVisible &&
              launchingText.Text.Contains("×"));
        var minGrid = ((DockPanel)v.card.Child).Children.OfType<UniformGrid>().Single();
        var minItem = minGrid.Children.OfType<ActionTile>().First();
        Check("smallest card keeps navigation and one complete tile",
              v.columns == 1 && v.rows == 1 && v.tools.IsVisible && v.tools.ActualWidth > 56 &&
              minItem.ActualHeight <= minGrid.ActualHeight + 1 && minGrid.ActualHeight > 78);
        CancelSectionDrag();
        int previousWrites = writeCount;
        var handle = Handle.Right | Handle.Bottom;
        v = CardFor(basics[1]);
        var beforeCancel = v.frame;
        // Repeatedly cross column breakpoints, including overlapping the next panel.
        for (int i = 0; i < 40; i++)
        {
            BeginSectionDrag(v, handle, new Point());
            TrackSectionDrag(new Point(180, 150), true);
            TrackSectionDrag(new Point(-227, -83), false);
            CancelSectionDrag();
        }
        Ready();
        Check("40 interrupted resize cycles release overlays and keep XML unchanged",
              sectionDrag == null && v.frame == beforeCancel && views.All(e => e.card.Clip == null) &&
              writeCount == previousWrites);
        SetTransparency(100);
        root.UpdateLayout();
        var edge = new Point(4, v.card.ActualHeight * .5);
        var samplePoint = v.card.TranslatePoint(edge, this);
        byte gripPixel = AlphaAt(this, samplePoint.X, samplePoint.Y);
        results.Add("Clear edge alpha " + gripPixel + " at " + samplePoint + " mode " + HitSection(v, edge));
        Check("transparent edge still receives input without visible fill", gripPixel > 0 && gripPixel <= 3 &&
              HitSection(v, new Point(4, v.card.ActualHeight * .5)) == Handle.Left);
        SetTransparency(58);
        FlushChanges();
        Width = 804;
        Height = 570;
        cfg.light = true;
        ManageSections();
        Ready();
        var smallManager = (GlassBorder)body.Children[0];
        var holder = ((DockPanel)smallManager.Child).Children.OfType<ScrollViewer>().First();
        Check("compact display keeps section management scrollable", holder.ScrollableHeight > 0 &&
              holder.ViewportHeight > 100 && smallManager.ActualHeight <= body.ActualHeight);
        SnapshotOnColor("section-manager-small");
        Width = originalWidth;
        Height = originalHeight;
        cfg = old;
        history.Clear();
        pages.Clear();
        board = 0;
        expiry = DateTime.MinValue;
        Save();
        Scan();
        FocusMode(false);
        Ready();
    }
}

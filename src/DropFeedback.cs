using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

partial class Qiyu
{
    // A preview is a read-only drawing over one receiver. It never replaces
    // the element underneath the pointer or changes the stored assignment.
    sealed class DropPlan
    {
        public Item item, before;
        public Border owner;
        public SectionView view;
        public string group;
        public int page = -1;
        public bool full;
        public Grid layer;
        public FrameworkElement concealed;
        public double alpha;
        public Brush border;
        public string caption;
        public ActionTile arrival;
    }
    DropPlan hovering, dropped;
    int dropSerial;
    static bool SamePath(Item a, Item b)
    {
        return a != null && b != null && PathEqual(a.path, b.path);
    }
    Item PinAt(Border receiver, Point point)
    {
        var bar = receiver.Child as StackPanel;
        if (bar == null)
            return null;
        foreach (var tile in bar.Children.OfType<ActionTile>())
            if (tile.Entry != null && new Rect(tile.RenderSize).Contains(receiver.TranslatePoint(point, tile)))
                return tile.Entry;
        return null;
    }
    bool ActiveReceiver(DropPlan p)
    {
        if (p == null || p.item == null || closing || !IsVisible || !IsEnabled ||
            !items.Contains(p.item) || !p.owner.IsVisible || !p.owner.IsHitTestVisible)
            return false;
        if (p.group == null)
            return p.owner == dock && (p.before == null ||
                items.Contains(p.before) && cfg.pins.Any(x => PathEqual(x, p.before.path)));
        return p.view != null && views.Contains(p.view) && p.owner == p.view.card &&
               p.view.spec == Spec(p.group) && !p.view.spec.removed && p.item.group != p.group;
    }
    List<string> VisiblePinPaths()
    {
        return cfg.pins.Where(x => items.Any(i => PathEqual(i.path, x))).Distinct(Files).ToList();
    }
    bool TryPinOrder(DropPlan p, out List<string> next)
    {
        next = VisiblePinPaths();
        if (SamePath(p.item, p.before))
            return false;
        var original = next.ToArray();
        next.RemoveAll(x => PathEqual(x, p.item.path));
        if (next.Count >= 10)
        {
            p.full = true;
            return false;
        }
        int index = p.before == null ? next.Count : next.FindIndex(x => PathEqual(x, p.before.path));
        if (index < 0)
            return false;
        next.Insert(index, p.item.path);
        return !original.SequenceEqual(next, Files);
    }
    void ClearDropHint()
    {
        var p = hovering;
        hovering = null;
        if (p == null)
            return;
        if (p.layer != null)
            root.Children.Remove(p.layer);
        if (p.concealed != null)
            p.concealed.Opacity = p.alpha;
        p.owner.BorderBrush = p.border;
        if (p.caption != null)
        {
            var parts = ReadParts(p.view.card);
            if (parts != null && parts.pageLabel != null)
                parts.pageLabel.Text = p.caption;
        }
    }
    void CancelFileDrag()
    {
        ClearDropHint();
        dropped = null;
        dragItem = null;
    }
    void ConcealForDrop(DropPlan p, FrameworkElement el)
    {
        p.concealed = el;
        p.alpha = (double)el.GetAnimationBaseValue(OpacityProperty);
        el.BeginAnimation(OpacityProperty, null);
        el.Opacity = 0;
    }
    void PreviewFiles(DropPlan p)
    {
        var v = p.view;
        var parts = ReadParts(v.card);
        var panel = (DockPanel)v.card.Child;
        var data = items.Where(x => x.group == p.group || x == p.item).ToList();
        int size = Math.Max(1, v.columns * v.rows);
        p.page = data.IndexOf(p.item) / size;
        var after = FileGrid(data, v.rows, v.columns, p.page, false);
        var top = parts.rule.TranslatePoint(new Point(0, parts.rule.ActualHeight), v.card).Y +
                  parts.rule.Margin.Bottom;
        var corner = panel.TranslatePoint(new Point(), v.card);
        after.Margin = new Thickness(corner.X, top, corner.X, corner.Y);
        after.ClipToBounds = true;
        var old = parts.files as FileRows;
        var positions = new Dictionary<Item, int>();
        if (old != null)
            for (int n = 0; n < old.Children.Count; n++)
                positions[((ActionTile)old.Children[n]).Entry] = n;
        for (int k = 0; k < after.Children.Count; k++)
        {
            var tile = (ActionTile)after.Children[k];
            int previous;
            if (tile.Entry == p.item)
            {
                p.arrival = tile;
                tile.SetState(true, false);
                var stack = (StackPanel)tile.Child;
                var text = (TextBlock)((FileLabel)stack.Children[1]).Child;
                text.Text = "松手归入";
                text.FontWeight = FontWeights.SemiBold;
                if (Height >= 770)
                {
                    text.TextWrapping = TextWrapping.NoWrap;
                    text.Inlines.Add(new System.Windows.Documents.LineBreak());
                    text.Inlines.Add(new System.Windows.Documents.Run(p.item.Display) {
                        FontWeight = FontWeights.Normal, Foreground = muted, FontSize = 11.5 });
                }
                tile.receiving = B(cfg.light ? "#C5F0FFF9" : "#BF132C35");
                if (!motionFault)
                    UiMotion.Pop(tile.Artwork, 155, .82);
            }
            else if (!motionFault && (!positions.TryGetValue(tile.Entry, out previous) || previous != k))
            {
                bool sameRow = positions.ContainsKey(tile.Entry) && previous / v.columns == k / v.columns;
                UiMotion.Enter(tile, sameRow ? -panel.ActualWidth / v.columns : 0,
                               sameRow ? 0 : -7, 147, 0, sameRow ? .82 : .42);
            }
        }
        if (parts.pageLabel != null)
        {
            p.caption = parts.pageLabel.Text;
            parts.pageLabel.Text = (p.page + 1) + " / " + ((data.Count + size - 1) / size);
        }
        ConcealForDrop(p, parts.files);
        p.layer.Children.Add(after);
    }
    void DropBadge(DropPlan p)
    {
        var row = Row();
        bool pin = p.group == null;
        bool shortText = p.owner.ActualWidth < 155;
        if (!p.full && p.owner.ActualWidth >= 138)
        {
            var icon = FileIcon(p.item, 23);
            icon.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(icon);
        }
        string hint = p.full ? "常用栏已满  ·  最多 10 项" :
                      pin ? (p.before == null ? "松手放到常用栏末尾" : "松手插到此处") :
                      shortText ? "松手归入" : "松手归入「" + p.group + "」";
        var label = T(hint, 12.5, p.full ? (cfg.light ? B("#923E26") : B("#FFBE99")) : accent, true);
        label.MaxWidth = Math.Max(50, p.owner.ActualWidth - 65);
        row.Children.Add(label);
        var badge = new Border { Child = row, Background = B(cfg.light ? "#FAF1F9FA" : "#FA132632"),
                                 BorderBrush = p.full ? edge : accent, BorderThickness = new Thickness(1),
                                 CornerRadius = new CornerRadius(14), Padding = new Thickness(10, 5, 10, 5),
                                 VerticalAlignment = VerticalAlignment.Center,
                                 HorizontalAlignment = HorizontalAlignment.Center };
        if (pin)
        {
            badge.VerticalAlignment = VerticalAlignment.Top;
            badge.Margin = new Thickness(0, -42, 0, 0);
            if (!p.full)
            {
                var bar = (StackPanel)p.owner.Child;
                var neighbor = bar.Children.OfType<ActionTile>().FirstOrDefault(t => t.Entry == p.before);
                if (neighbor != null)
                {
                    var x = neighbor.TranslatePoint(new Point(), p.owner).X;
                    p.layer.Children.Add(new Border { Background = accent, Width = 3,
                        HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(x - 1.5, 10, 0, 10),
                        CornerRadius = new CornerRadius(2) });
                }
            }
        }
        else
            ConcealForDrop(p, (FrameworkElement)p.owner.Child);
        p.layer.Children.Add(badge);
        if (!motionFault)
            UiMotion.Enter(badge, 0, 5, 134, 0, .66);
    }
    bool PreviewReceiver(Border receiver, string group, Item before)
    {
        ++dropSerial;
        if (hovering != null && hovering.owner == receiver && hovering.item == dragItem && hovering.before == before &&
            ActiveReceiver(hovering))
            return !hovering.full;
        ClearDropHint();
        if (dragItem == null)
            return false;
        var p = new DropPlan { item = dragItem, owner = receiver, group = group, before = before,
                               view = group == null ? null : views.FirstOrDefault(x => x.card == receiver) };
        if (!ActiveReceiver(p))
            return false;
        List<string> order;
        if (group == null && !TryPinOrder(p, out order) && !p.full)
            return false;
        p.border = receiver.BorderBrush;
        hovering = p;
        var origin = receiver.TranslatePoint(new Point(), root);
        p.layer = new Grid { IsHitTestVisible = false, Focusable = false, Clip = receiver.Clip,
                             HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                             Margin = new Thickness(origin.X, origin.Y, 0, 0),
                             Width = receiver.ActualWidth, Height = receiver.ActualHeight };
        Panel.SetZIndex(p.layer, 200);
        Grid.SetRowSpan(p.layer, Math.Max(1, root.RowDefinitions.Count));
        if (p.view != null && !p.view.small)
            PreviewFiles(p);
        else
            DropBadge(p);
        receiver.BorderBrush = p.full ? (cfg.light ? B("#9A5329") : B("#FFBE99")) : accent;
        root.Children.Add(p.layer);
        return !p.full;
    }
    bool CommitDrop(DropPlan p)
    {
        if (!ActiveReceiver(p) || p.full)
            return false;
        if (p.group != null)
            Move(p.item, p.group, p.page);
        else
        {
            List<string> order;
            if (!TryPinOrder(p, out order))
                return false;
            var old = DockPositions();
            cfg.pins = order;
            Save();
            Draw();
            ShiftPins(old);
            var tile = ((StackPanel)dock.Child).Children.OfType<ActionTile>().FirstOrDefault(t => t.Entry == p.item);
            if (tile != null)
                tile.Launched();
        }
        return true;
    }
    void Accept(Border receiver, string group)
    {
        receiver.AllowDrop = true;
        DragEventHandler over = (sender, e) =>
        {
            var item = GetDrop(e);
            Item before = item != null && group == null ? PinAt(receiver, e.GetPosition(receiver)) : null;
            bool valid = item != null && (e.AllowedEffects & DragDropEffects.Link) != 0 &&
                         PreviewReceiver(receiver, group, before);
            e.Effects = valid ? DragDropEffects.Link : DragDropEffects.None;
            e.Handled = true;
        };
        receiver.PreviewDragEnter += over;
        receiver.PreviewDragOver += over;
        receiver.PreviewDragLeave += delegate
        {
            // A different child can receive DragEnter in this same input event.
            // Only clean up if the pointer really left the receiver.
            var serial = dropSerial;
            if (hovering != null && hovering.owner == receiver)
                Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate {
                    if (serial == dropSerial && hovering != null && hovering.owner == receiver)
                        ClearDropHint();
                }));
        };
        receiver.PreviewDrop += (s, e) =>
        {
            over(s, e);
            dropped = e.Effects == DragDropEffects.Link ? hovering : null;
            ClearDropHint();
        };
    }
    void DragFile(ActionTile source)
    {
        if (locked || closing || source.Entry == null)
            return;
        FinishTransition();
        panelClicks.Reset();
        wallpaperClicks.Reset();
        locked = true;
        dragItem = source.Entry;
        dropped = null;
        var result = DragDropEffects.None;
        double opacity = (double)source.GetAnimationBaseValue(OpacityProperty);
        source.BeginAnimation(OpacityProperty, null);
        source.Opacity = .58;
        QueryContinueDragEventHandler cancel = (s, e) =>
        {
            if (e.EscapePressed || dragItem == null || closing || e.Action == DragAction.Cancel)
            {
                CancelFileDrag();
                e.Action = DragAction.Cancel;
                e.Handled = true;
            }
        };
        source.QueryContinueDrag += cancel;
        try
        {
            // No file names, text or file-system paths are offered to other applications.
            var marker = new DataObject("QiyuDesk.InternalItem", "1");
            result = DragDrop.DoDragDrop(source, marker, DragDropEffects.Link);
        }
        catch (Exception error)
        {
            Log("Drag", error);
        }
        finally
        {
            source.QueryContinueDrag -= cancel;
            source.Opacity = opacity;
            CompleteFileDrag(result);
        }
    }
    bool CompleteFileDrag(DragDropEffects result)
    {
        // Do not rebuild the source while WPF is inside the native drag loop.
        var commit = dropped;
        CancelFileDrag();
        locked = false;
        return result == DragDropEffects.Link && commit != null && CommitDrop(commit);
    }
}

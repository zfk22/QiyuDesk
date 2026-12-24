using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

partial class Qiyu
{
    // Use the real WPF routed handlers, off screen, without injecting mouse
    // input or starting an OS drag over an application the user is working in.
    DragDropEffects SendDropEvent(FrameworkElement child, RoutedEvent evt)
    {
        var data = new DataObject("QiyuDesk.InternalItem", "1");
        var location = new Point(child.ActualWidth / 2, child.ActualHeight / 2);
        var e = (DragEventArgs)Activator.CreateInstance(typeof(DragEventArgs),
            BindingFlags.NonPublic | BindingFlags.Instance, null,
            new object[] { data, DragDropKeyStates.LeftMouseButton, DragDropEffects.Link, child, location }, null);
        e.RoutedEvent = evt;
        child.RaiseEvent(e);
        return e.Effects;
    }
    void CheckItemDrop()
    {
        FinishTransition();
        FlushChanges();
        var old = cfg;
        var oldItems = items;
        var oldPages = pages;
        int oldBoard = board;
        double oldWidth = Width, oldHeight = Height;
        var saves = history.ToArray();
        history.Clear();
        cfg = new Config { compact = false, initialized = true, opacity = 33,
                           animate = !Environment.GetCommandLineArgs().Contains("--no-motion") };
        NormalizeSections(cfg);
        board = 0;
        Width = 1516;
        Height = 804;
        pages = new Dictionary<string, int>();
        string folder = Path.Combine(dir, "drop-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var group = basics[1];
        items = Enumerable.Range(0, 22).Select(k => new Item {
            path = Path.Combine(folder, k + ".txt"), name = k + ".txt", time = DateTime.Today,
            auto = k == 11 ? basics[0] : group, group = k == 11 ? basics[0] : group
        }).ToList();
        var entry = items[11];
        File.WriteAllText(entry.path, "unchanged");
        var stamp = File.GetLastWriteTimeUtc(entry.path);
        for (int k = 0; k < 10; k++)
            cfg.pins.Add(items[k].path);
        FocusMode(false);
        Ready();
        CheckFlowSizes(group);
        var original = CardFor(basics[0]);
        var v = CardFor(group);
        CheckContinuousPaging(v);
        var parts = ReadParts(v.card);
        var receiver = (FileRows)parts.files;
        int initial = writeCount, children = root.Children.Count;
        Check("external drags cannot change desktop rules",
              SendDropEvent(receiver, DragDrop.PreviewDragOverEvent) == DragDropEffects.None &&
              hovering == null && cfg.rules.Count == 0);
        dragItem = entry;
        locked = true;
        Check("the original group is not a drop target",
              SendDropEvent(original.card, DragDrop.PreviewDragEnterEvent) == DragDropEffects.None);
        var first = (ActionTile)receiver.Children[0];
        Check("file content inherits the live drop surface", first.AllowDrop && first.Artwork.AllowDrop);
        Check("routed enter offers a local link without changing the assignment",
              SendDropEvent(first, DragDrop.PreviewDragEnterEvent) == DragDropEffects.Link &&
              hovering != null && hovering.arrival.Entry == entry && entry.group != group);
        root.UpdateLayout();
        var shown = hovering;
        var bounds = CardMorph.BoundsOf(v.card, root);
        for (int k = 0; k < 250; k++)
            SendDropEvent(receiver, DragDrop.PreviewDragOverEvent);
        Check("250 drag overs reuse one non-interactive preview at fixed bounds",
              shown == hovering && !shown.layer.IsHitTestVisible && shown.layer.IsVisible &&
              NearRect(bounds, CardMorph.BoundsOf(shown.layer, root)) && receiver.Opacity == 0 &&
              root.Children.Count == children + 1 && writeCount == initial && history.Count == 0);
        SendDropEvent(receiver, DragDrop.PreviewDragLeaveEvent);
        SendDropEvent(first, DragDrop.PreviewDragEnterEvent);
        Pump(35);
        Check("crossing child elements keeps the same preview", hovering == shown);
        SendDropEvent(receiver, DragDrop.PreviewDragLeaveEvent);
        Pump(35);
        Check("drag leave restores page, content, input and target border",
              hovering == null && receiver.Opacity == 1 && v.card.BorderBrush == v.card.resting &&
              root.Children.Count == children && parts.pageLabel.Text.StartsWith("1 / "));
        SendDropEvent(receiver, DragDrop.PreviewDragOverEvent);
        var empty = CardFor(basics[2]);
        SendDropEvent(empty.card, DragDrop.PreviewDragOverEvent);
        Check("crossing targets restores the previous page and previews an empty group",
              hovering.owner == empty.card && receiver.Opacity == 1 && hovering.arrival.Entry == entry);
        CancelFileDrag();
        Check("Escape or loss of focus leaves no target, saved change or stale delivery",
              !CompleteFileDrag(DragDropEffects.Link) && dragItem == null && hovering == null &&
              cfg.rules.Count == 0 && root.Children.Count == children && writeCount == initial);
        dragItem = entry;
        locked = true;
        SendDropEvent(receiver, DragDrop.PreviewDragOverEvent);
        SendDropEvent(receiver, DragDrop.PreviewDropEvent);
        v.spec.removed = true;
        Check("a target removed just before drop cannot receive the item",
              !CompleteFileDrag(DragDropEffects.Link) && entry.group == basics[0] && writeCount == initial);
        v.spec.removed = false;
        dragItem = entry;
        locked = true;
        SendDropEvent(receiver, DragDrop.PreviewDragOverEvent);
        root.UpdateLayout();
        var plan = hovering;
        Rect expectedBounds = CardMorph.BoundsOf(plan.arrival, root);
        Point predicted = plan.arrival.Artwork.TranslatePoint(new Point(), root);
        SendDropEvent(receiver, DragDrop.PreviewDropEvent);
        Check("native drop only queues the change until the source exits its drag loop",
              writeCount == initial && dropped == plan && hovering == null && entry.group != group);
        Check("one drop commits once, with a clickable undo and no duplicate rule",
              CompleteFileDrag(DragDropEffects.Link) && !CompleteFileDrag(DragDropEffects.Link) &&
              cfg.rules.Single().group == group && writeCount == initial + 1 && toast.IsHitTestVisible &&
              history.Count == 1 && ReadConfig(file).rules.Single().group == group);
        root.UpdateLayout();
        Pump(255);
        var landed = (FileRows)ReadParts(CardFor(group).card).files;
        var tile = landed.Children.OfType<ActionTile>().Single(b => b.Entry == entry);
        results.Add("Drop delta " + (tile.Artwork.TranslatePoint(new Point(), root) - predicted));
        Check("arrival page, bounds and icon match the preview even when the first page is full",
              plan.page > 0 && pages[group] == plan.page && NearRect(expectedBounds, CardMorph.BoundsOf(tile, root)) &&
              (tile.Artwork.TranslatePoint(new Point(), root) - predicted).Length < 1.5);
        UndoLayout();
        Ready();
        Check("undo restores the automatic rule and prior destination page",
              cfg.rules.Count == 0 && entry.group == entry.auto && history.Count == 0 &&
              !pages.ContainsKey(group) && !toast.IsHitTestVisible);
        Move(entry, basics[3]);
        Move(entry, group);
        UndoLayout();
        Check("undo restores a previous manual assignment exactly",
              entry.group == basics[3] && cfg.rules.Single().group == basics[3] && CanUndoAssignment);
        RemoveSection(Spec(basics[2]));
        UndoLayout();
        Ready();
        Check("layout undo preserves the older assignment and its history",
              !Spec(basics[2]).removed && entry.group == basics[3] && CanUndoAssignment);
        UndoLayout();
        Ready();
        Check("assignment undo does not replay layout changes", !Spec(basics[2]).removed &&
              cfg.rules.Count == 0 && entry.group == entry.auto && history.Count == 0);
        var copies = cfg.pins.ToArray();
        int count = writeCount;
        dragItem = entry;
        locked = true;
        var pin = ((StackPanel)dock.Child).Children.OfType<ActionTile>().First();
        Check("a full dock refuses an eleventh item and keeps all original pins",
              SendDropEvent(pin, DragDrop.PreviewDragOverEvent) == DragDropEffects.None &&
              hovering.full && !CompleteFileDrag(DragDropEffects.None) &&
              cfg.pins.SequenceEqual(copies) && count == writeCount);
        dragItem = items[8];
        locked = true;
        SendDropEvent(pin, DragDrop.PreviewDragOverEvent);
        SendDropEvent(pin, DragDrop.PreviewDropEvent);
        Check("a full dock can reorder by insertion without duplicating or losing an item",
              CompleteFileDrag(DragDropEffects.Link) && cfg.pins.First() == items[8].path &&
              cfg.pins.Distinct(Files).Count() == 10 && cfg.pins.Count == 10);
        Pin(items[8], false);
        Ready();
        dragItem = entry;
        locked = true;
        SendDropEvent(dock, DragDrop.PreviewDragOverEvent);
        SendDropEvent(dock, DragDrop.PreviewDropEvent);
        Check("adding a dock entry has no effect on category rules",
              CompleteFileDrag(DragDropEffects.Link) && cfg.pins.Contains(entry.path) &&
              cfg.pins.Count == 10 && cfg.rules.Count == 0);
        cfg.compact = true;
        FocusMode(false);
        Ready();
        var compact = CardFor(group);
        dragItem = entry;
        locked = true;
        SendDropEvent(compact.card, DragDrop.PreviewDragOverEvent);
        Check("compact cards preview without moving and restore on cancellation",
              hovering.owner == compact.card && compact.card.Child.Opacity == 0 &&
              !CompleteFileDrag(DragDropEffects.None) && compact.card.Child.Opacity == 1);
        Check("test file was neither moved nor changed by any drop or undo",
              File.ReadAllText(entry.path) == "unchanged" && File.GetLastWriteTimeUtc(entry.path) == stamp &&
              Directory.GetFileSystemEntries(folder).Length == 1 && hovering == null && dragItem == null && !locked);
        cfg = old;
        items = oldItems;
        Width = oldWidth;
        Height = oldHeight;
        board = oldBoard;
        pages = oldPages;
        expiry = DateTime.MinValue;
        history.Clear();
        history.AddRange(saves);
        Save();
        FocusMode(false);
        Ready();
    }
}

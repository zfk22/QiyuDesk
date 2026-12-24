using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Xml.Serialization;

// Store fractions of the usable desktop between the toolbar and the dock.
// A missing rectangle means "use the original grid cell" at any resolution.
public sealed class SectionBounds
{
    [XmlAttribute] public double x, y, w, h;
    public bool Valid()
    {
        return x >= 0 && y >= 0 && w > 0 && h > 0 && x + w <= 1.000001 && y + h <= 1.000001;
    }
    public static SectionBounds From(Rect r, Size area)
    {
        return new SectionBounds { x = r.X / area.Width, y = r.Y / area.Height,
                                   w = r.Width / area.Width, h = r.Height / area.Height };
    }
}

public sealed class SectionLayout
{
    [XmlAttribute] public string name;
    [XmlAttribute] public int slot;
    [XmlAttribute] public bool removed;
    public SectionBounds expanded, compact;

    // Bounds are immutable after construction. Replace them only on mouse-up.
    public SectionLayout Copy()
    {
        return (SectionLayout)MemberwiseClone();
    }
    public SectionBounds Bounds(bool small)
    {
        return small ? compact : expanded;
    }
    public void SetBounds(bool small, SectionBounds value)
    {
        if (small)
            compact = value;
        else
            expanded = value;
    }
}

partial class Qiyu
{
    bool managing, allItems;
    const string UndoSuffix = "     撤销  Ctrl + Z";
    string undoNotice;
    sealed class LayoutSnapshot
    {
        public List<SectionLayout> sections;
        public int board;
        public bool compact;
        public string movedPath, previousGroup, destination;
        public int previousPage;
    }
    readonly List<LayoutSnapshot> history = new List<LayoutSnapshot>();

    // Declared categories keep their identities and colours even after a deletion.
    // An empty slot can be reused by a new category without shifting its neighbours.
    List<string> AllGroups()
    {
        return basics.Concat(cfg.custom).ToList();
    }
    static int Vacancy(HashSet<int> occupied, int preferred)
    {
        if (preferred >= 0 && !occupied.Contains(preferred))
            return preferred;
        int i = 0;
        while (occupied.Contains(i))
            i++;
        return i;
    }
    void NormalizeSections(Config value)
    {
        var names = basics.Concat(value.custom).ToList();
        var missing = new HashSet<string>(names);
        var slots = new HashSet<int>();
        var cleaned = new List<SectionLayout>();
        foreach (var s in value.sections ?? new List<SectionLayout>())
        {
            if (s == null || !missing.Remove(s.name))
                continue;
            if (s.slot < 0 || s.slot >= names.Count)
                s.slot = names.IndexOf(s.name);
            if (s.expanded != null && !s.expanded.Valid())
                s.expanded = null;
            if (s.compact != null && !s.compact.Valid())
                s.compact = null;
            if (!s.removed)
            {
                s.slot = Vacancy(slots, s.slot);
                slots.Add(s.slot);
            }
            cleaned.Add(s);
        }
        foreach (var name in names.Where(missing.Contains))
        {
            int place = Vacancy(slots, -1);
            slots.Add(place);
            cleaned.Add(new SectionLayout { name = name, slot = place });
        }
        value.sections = cleaned;
    }
    List<string> Groups()
    {
        return cfg.sections.Where(s => !s.removed).OrderBy(s => s.slot).Select(s => s.name).ToList();
    }
    SectionLayout Spec(string group)
    {
        return cfg.sections.FirstOrDefault(s => s.name == group);
    }
    string AssignedGroup(Item i)
    {
        var rule = cfg.rules.FirstOrDefault(q => PathEqual(q.path, i.path));
        var target = rule == null ? null : Spec(rule.group);
        return target == null || target.removed ? i.auto : target.name;
    }
    List<int> ActiveBoards()
    {
        return cfg.sections.Where(s => !s.removed).Select(s => s.slot / 6).Distinct().OrderBy(x => x).ToList();
    }
    void PutHistory(LayoutSnapshot step)
    {
        if (history.Count >= 20)
            history.RemoveAt(0);
        history.Add(step);
    }
    void RememberLayout()
    {
        PutHistory(new LayoutSnapshot { sections = cfg.sections.Select(s => s.Copy()).ToList(),
                                        board = board, compact = cfg.compact });
    }
    bool CanUndoAssignment
    {
        get { return history.Count != 0 && history[history.Count - 1].movedPath != null; }
    }
    void SetAssignment(string path, string group)
    {
        cfg.rules.RemoveAll(r => PathEqual(r.path, path));
        if (group != null)
            cfg.rules.Add(new Rule { path = path, group = group });
    }
    void UndoAssignment(LayoutSnapshot step)
    {
        SetAssignment(step.movedPath, step.previousGroup);
        if (step.destination != null)
        {
            if (step.previousPage < 0)
                pages.Remove(step.destination);
            else
                pages[step.destination] = step.previousPage;
        }
        var item = items.FirstOrDefault(x => PathEqual(x.path, step.movedPath));
        if (item != null)
            item.group = AssignedGroup(item);
        undoNotice = null;
        Save();
        Draw();
        if (item != null)
            FileArrival(item);
        if (!pendingSave)
            Tell(step.previousGroup == null ? "已撤销归类，恢复自动分类" : "已撤销归类，恢复原分区");
    }
    void ApplyLayoutChange(string message, bool leaveManager = false)
    {
        foreach (var i in items)
            i.group = AssignedGroup(i);
        Save();
        if (leaveManager || !managing)
            FocusMode(false);
        else
            Draw();
        if (!pendingSave)
        {
            undoNotice = message.EndsWith(UndoSuffix, StringComparison.Ordinal) ? message : null;
            Tell(message);
        }
    }
    void UndoLayout()
    {
        if (history.Count == 0)
            return;
        var last = history[history.Count - 1];
        history.RemoveAt(history.Count - 1);
        if (last.movedPath != null)
        {
            UndoAssignment(last);
            return;
        }
        cfg.sections = last.sections;
        board = last.board;
        cfg.compact = last.compact;
        ApplyLayoutChange("已撤销上一步布局调整", true);
    }
    void RemoveSection(SectionLayout s)
    {
        if (s == null || s.removed || !cfg.sections.Contains(s))
            return;
        FinishTransition();
        var gone = views.FirstOrDefault(v => v.spec == s);
        int previousBoard = board;
        Grid oldBody = body;
        RememberLayout();
        s.removed = true;
        // Keep the rules for recovery. This operation has no file-system effects.
        ApplyLayoutChange("已删除「" + s.name + "」分类栏，文件保留" + UndoSuffix);
        if (gone != null && previousBoard == board && !setup && MotionReady)
        {
            // LayoutBoard detaches the old grid as a whole. Release the original
            // visual explicitly for the brief, read-only removal animation.
            oldBody.Children.Remove(gone.card);
            body.UpdateLayout();
            FadeRemoved(gone.card);
        }
    }
    void ReturnSection(SectionLayout s)
    {
        var used = new HashSet<int>(cfg.sections.Where(x => !x.removed).Select(x => x.slot));
        int place = Vacancy(used, s.slot);
        if (place != s.slot)
        {
            // A new category has taken this slot. Avoid covering it on restore.
            s.expanded = s.compact = null;
            s.slot = place;
        }
        s.removed = false;
    }
    void RestoreSection(SectionLayout s)
    {
        if (s == null || !s.removed || !cfg.sections.Contains(s))
            return;
        RememberLayout();
        ReturnSection(s);
        RaiseSection(s);
        board = s.slot / 6;
        ApplyLayoutChange("已恢复「" + s.name + "」", true);
        WakeSection(s);
    }
    void RestoreAllSections()
    {
        var gone = cfg.sections.Where(s => s.removed).ToList();
        if (gone.Count == 0)
            return;
        RememberLayout();
        foreach (var s in gone)
            ReturnSection(s);
        board = 0;
        ApplyLayoutChange("已恢复 " + gone.Count + " 个分类栏", true);
    }
    void ResetSectionPositions(SectionLayout only)
    {
        var chosen = cfg.sections.Where(s => !s.removed && (only == null || only == s) &&
                                             s.Bounds(cfg.compact) != null).ToList();
        if (chosen.Count == 0)
        {
            Tell("当前已是默认布局");
            return;
        }
        RememberLayout();
        foreach (var s in chosen)
            s.SetBounds(cfg.compact, null);
        if (only != null)
            RaiseSection(only);
        ApplyLayoutChange("已恢复默认位置和大小" + UndoSuffix, true);
    }
    void RaiseSection(SectionLayout s)
    {
        if (cfg.sections.Remove(s))
            cfg.sections.Add(s);
    }
    void LocateSection(SectionLayout s)
    {
        board = s.slot / 6;
        RaiseSection(s);
        Save();
        FocusMode(false);
        HighlightLocated(s);
    }
    void CreateSection(string raw)
    {
        var name = raw.Trim();
        if (name.Length == 0)
        {
            Tell("请先输入分类栏名称");
            return;
        }
        var existing = Spec(name);
        if (existing != null)
        {
            if (existing.removed)
                RestoreSection(existing);
            else
                Tell("已有同名分类栏");
            return;
        }
        // Undoing earlier arrangements must never drop a newly created definition.
        history.Clear();
        cfg.custom.Add(name);
        NormalizeSections(cfg);
        board = Spec(name).slot / 6;
        Save();
        FocusMode(false);
        HighlightLocated(Spec(name));
    }
    void ManageSections()
    {
        enteringPreferences = true;
        managerOffset = 0;
        ClearGestureState();
        setup = managing = true;
        focus = allItems = false;
        detail = query = "";
        LayoutBoard();
    }
    void ViewAllItems()
    {
        detail = query = "";
        managing = setup = focus = false;
        allItems = true;
        pages["@"] = 0;
        LayoutBoard();
        RevealList(0, true);
    }
    void ExpandSection(string name)
    {
        OpenWithMotion(name);
    }
}

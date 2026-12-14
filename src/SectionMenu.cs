using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Media;

partial class Qiyu
{
    ContextMenu SectionMenu(SectionView view, Border anchor)
    {
        var s = view.spec;
        var m = new ContextMenu { Style = (Style)FindResource("FileMenu"),
                                  FontSize = 13, FontFamily = FontFamily, Foreground = ink,
                                  Background = B(cfg.light ? "#FCFDFF" : "#182332"), BorderBrush = edge,
                                  PlacementTarget = anchor ?? view.card,
                                  Placement = anchor == null ? PlacementMode.MousePoint : PlacementMode.Bottom };
        m.Items.Add(CommandItem("展开「" + s.name + "」", "\uE8A7", delegate { ExpandSection(s.name); }, accent));
        m.Items.Add(CommandItem("全部项目", "\uE80A", ViewAllItems));
        SplitMenu(m);
        if (s.Bounds(cfg.compact) != null)
            m.Items.Add(CommandItem("还原位置和大小", "\uE72C", delegate { ResetSectionPositions(s); }));
        if (history.Count != 0)
            m.Items.Add(CommandItem("撤销上一步布局调整", "\uE7A7", UndoLayout));
        m.Items.Add(CommandItem("管理分类栏", "\uE8FD", ManageSections));
        SplitMenu(m);
        var delete = CommandItem("删除分类栏", "\uE74D", delegate { RemoveSection(s); },
                                 B(cfg.light ? "#AB3745" : "#FFA1AC"));
        delete.ToolTip = "文件留在原处，可以在“管理分类栏”中恢复";
        m.Items.Add(delete);
        return m;
    }
    void ShowSectionMenu(SectionView view, Border anchor)
    {
        if (locked || closing || sectionDrag != null || !views.Contains(view))
            return;
        panelClicks.Reset();
        var menu = SectionMenu(view, anchor);
        view.card.BorderBrush = GroupColor(view.card.mark);
        menu.Closed += delegate { view.card.BorderBrush = view.card.resting; };
        UiMotion.Menu(menu);
        menu.IsOpen = true;
    }
    Border SectionAction(string label, string name, Action action, bool primary = false)
    {
        var button = Btn(label, action);
        button.Padding = new Thickness(10, 6, 10, 6);
        var text = (TextBlock)button.Child;
        text.Foreground = primary ? accent : muted;
        AutomationProperties.SetName(button, label + "「" + name + "」");
        return button;
    }
    void SectionManager()
    {
        var layout = new DockPanel();
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 9) };
        Add(top, Btn("\uE72B", Settings, "偏好设置", true), Dock.Left);
        Add(top, Btn("\uE711", delegate { FocusMode(false); }, "关闭管理", true), Dock.Right);
        var heading = T("管理分类栏", 20, ink, true);
        heading.Margin = new Thickness(6, 0, 0, 0);
        top.Children.Add(heading);
        Add(layout, top, Dock.Top);
        var bottom = new DockPanel { Margin = new Thickness(1, 12, 1, 0) };
        Add(bottom, SelectButton("完成", true, delegate { FocusMode(false); }), Dock.Right);
        Add(bottom, Btn("重置" + (cfg.compact ? "紧凑" : "分区") + "布局",
                        delegate { ResetSectionPositions(null); }, "只还原当前视图的位置和大小"), Dock.Left);
        if (history.Count > 0)
            Add(bottom, Btn("撤销上一步", UndoLayout, "撤销布局调整 · Ctrl + Z"), Dock.Left);
        bottom.Children.Add(new Border());
        Add(layout, bottom, Dock.Bottom);

        var stack = new StackPanel { Margin = new Thickness(3, 0, 6, 0) };
        var info = T("拖动标题移动，拖四边或四角调整大小。删除分类栏会保留文件和归类记录。", 12.5, muted);
        info.TextWrapping = TextWrapping.Wrap;
        info.Margin = new Thickness(4, 1, 4, 10);
        stack.Children.Add(info);
        AddSectionEntry(stack);
        var ordered = cfg.sections.OrderBy(s => s.slot).ToList();
        foreach (bool deleted in new[] { false, true })
        {
            var group = ordered.Where(s => s.removed == deleted).ToList();
            if (group.Count == 0)
                continue;
            var row = new DockPanel { Margin = new Thickness(5, 11, 0, 3) };
            if (deleted)
                Add(row, Btn("全部恢复", RestoreAllSections), Dock.Right);
            var label = T((deleted ? "已删除" : "桌面上") + "   " + group.Count, 13, accent, true);
            label.MinHeight = 28;
            row.Children.Add(label);
            stack.Children.Add(row);
            foreach (var s in group)
            {
                var item = new DockPanel { Margin = new Thickness(4, 5, 1, 5), MinHeight = 35 };
                Add(item, GroupIcon(AllGroups().IndexOf(s.name)), Dock.Left);
                if (deleted)
                    Add(item, SectionAction("恢复", s.name, delegate { RestoreSection(s); }, true), Dock.Right);
                else
                {
                    Add(item, SectionAction("删除", s.name, delegate { RemoveSection(s); }), Dock.Right);
                    Add(item, SectionAction("定位", s.name, delegate { LocateSection(s); }, true), Dock.Right);
                    var count = T(items.Count(i => i.group == s.name) + " 项", 12, muted);
                    count.Margin = new Thickness(6, 0, 12, 0);
                    Add(item, count, Dock.Right);
                }
                var title = T(s.name, 14, ink, true);
                title.Margin = new Thickness(11, 0, 6, 0);
                item.Children.Add(title);
                stack.Children.Add(item);
            }
        }
        var scroll = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                                        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        layout.Children.Add(scroll);
        var frame = Shell(layout, 20, 22, prefsSkin);
        frame.Width = Math.Min(540, Width * .8);
        frame.Margin = new Thickness(6);
        frame.HorizontalAlignment = HorizontalAlignment.Center;
        frame.VerticalAlignment = VerticalAlignment.Center;
        Put(body, frame, 0);
        PreferenceSurface(scroll, frame, true);
    }
}

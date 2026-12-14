using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

partial class Qiyu
{
    Action<IntPtr, OpenMode, string> testOpen;
    static string OpenLabel(OpenMode mode)
    {
        switch (mode)
        {
        case OpenMode.Administrator:
            return "以管理员身份运行";
        case OpenMode.ChooseApp:
            return "打开方式…";
        default:
            return "打开";
        }
    }
    static ShellTarget ActionsFor(Item item)
    {
        try
        {
            return ShellTarget.Describe(item);
        }
        catch (Exception ex)
        {
            Log("ReadMenuTarget", ex);
            return new ShellTarget();
        }
    }
    void RequestOpen(Item item, OpenMode mode, ShellTarget selected)
    {
        if (mode == OpenMode.Normal)
        {
            RunShell(new ProcessStartInfo(item.path) { UseShellExecute = true,
                                                       WorkingDirectory = Path.GetDirectoryName(item.path) });
            return;
        }
        // An icon can be replaced while the menu is open. Don't apply an old
        // command to a newly retargeted shortcut.
        var current = ActionsFor(item);
        var file = current.For(mode);
        if (selected == null || string.IsNullOrEmpty(file) || !PathEqual(selected.For(mode), file) ||
            !PathEqual(current.TargetPath, selected.TargetPath) || !File.Exists(item.path) ||
            !File.Exists(current.TargetPath) || File.GetLastWriteTime(item.path) != item.time)
            throw new IOException("此项目已移动或更新，请刷新后重试。");
        if (test)
        {
            if (testOpen == null)
                throw new InvalidOperationException("未配置测试操作");
            testOpen(hwnd, mode, file);
        }
        else
            SystemOpen.Invoke(hwnd, mode, file);
    }

    void Open(Item i, Border source = null, OpenMode mode = OpenMode.Normal, ShellTarget selected = null)
    {
        if (locked || closing || !CanLaunch(i.path, DateTime.UtcNow, mode))
            return;
        if (activeDesk)
        {
            requestedFront = false;
            SettlePanel();
        }
        if (activeDesk && cfg.compact && detail != "" && mode == OpenMode.Normal)
            ReturnFromSection();
        ShowLaunch(i, source, mode);
        // Let WPF finish closing the popup before Windows owns the next dialog.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate {
                                   if (closing || locked)
                                       return;
                                   try
                                   {
                                       if (mode != OpenMode.Normal)
                                           locked = true;
                                       HandOff(delegate { RequestOpen(i, mode, selected); });
                                       if (!activeDesk && !test && mode != OpenMode.ChooseApp)
                                           HidePanel();
                                   }
                                   catch (Exception error)
                                   {
                                       recentOpen = "";
                                       launching = false;
                                       expiry = DateTime.MinValue;
                                       Status();
                                       var tile = source as ActionTile;
                                       if (tile != null)
                                           tile.BeginAnimation(ActionTile.FlashProperty, null);
                                       if (SystemOpen.Cancelled(error))
                                           return;
                                       if (mode != OpenMode.Normal)
                                       {
                                           string text = error is IOException ? error.Message
                                                                              : (mode == OpenMode.Administrator
                                                                                     ? "无法以管理员身份运行"
                                                                                     : "无法选择打开方式") +
                                                                                    " · " + error.Message;
                                           Tell(text);
                                       }
                                       else
                                           MessageBox.Show(this, error.Message, "无法打开 " + i.Display);
                                   }
                                   finally
                                   {
                                       if (mode != OpenMode.Normal)
                                           locked = false;
                                   }
                               }));
    }

    MenuItem CommandItem(string label, string glyph, Action click, Brush iconColor = null)
    {
        var mi = new MenuItem { Header = label, Style = (Style)FindResource("FileAction"),
                                Background = B(cfg.light ? "#FCFDFF" : "#182332"), BorderBrush = edge,
                                Foreground = ink };
        mi.Resources["MenuOver"] = B(cfg.light ? "#17117469" : "#24A3EBDC");
        mi.Resources["MenuDown"] = B(cfg.light ? "#30117469" : "#40A3EBDC");
        if (!string.IsNullOrEmpty(glyph))
            mi.Icon = Symbol(glyph, 15, iconColor ?? muted);
        AutomationProperties.SetName(mi, label);
        if (click != null)
            mi.Click += delegate
            {
                click();
            };
        return mi;
    }
    void SplitMenu(ContextMenu m)
    {
        m.Items.Add(new Separator { Style = (Style)FindResource("FileRule"), Background = line });
    }
    ContextMenu ItemMenu(Item i, Border source)
    {
        var target = ActionsFor(i);
        var m = new ContextMenu { Style = (Style)FindResource("FileMenu"),
                                  FontSize = 13,
                                  FontFamily = FontFamily,
                                  Foreground = ink,
                                  Background = B(cfg.light ? "#FCFDFF" : "#182332"),
                                  BorderBrush = edge,
                                  PlacementTarget = source,
                                  Placement = PlacementMode.MousePoint };
        m.Items.Add(CommandItem(OpenLabel(OpenMode.Normal), "\uE8A7", delegate { Open(i, source); }, accent));
        if (target.ChoiceFile != null)
            m.Items.Add(CommandItem(OpenLabel(OpenMode.ChooseApp), "\uE8A9",
                                    delegate { Open(i, source, OpenMode.ChooseApp, target); }, accent));
        if (target.AdminItem != null)
            m.Items.Add(CommandItem(OpenLabel(OpenMode.Administrator), "\uEA18", delegate {
                Open(i, source, OpenMode.Administrator, target);
            }, B(cfg.light ? "#A05C09" : "#FFD18C")));
        SplitMenu(m);
        bool pin = cfg.pins.Contains(i.path, StringComparer.OrdinalIgnoreCase);
        m.Items.Add(CommandItem(pin ? "取消固定" : "固定到常用栏", pin ? "\uE77A" : "\uE718",
                                delegate { Pin(i, !pin); }));
        var destinations = Groups();
        if (destinations.Count != 0)
        {
            var sub = CommandItem("归入分区", "\uE80A", null);
            m.Items.Add(sub);
            foreach (var g in destinations)
                sub.Items.Add(CommandItem(g, g == i.group ? "\uE73E" : null, delegate { Move(i, g); }, accent));
        }
        m.Items.Add(CommandItem("恢复自动分类", "\uE72C", delegate { Move(i, null); }));
        SplitMenu(m);
        m.Items.Add(CommandItem("打开所在位置", "\uE838", delegate { Explore(i.path, true); }));
        m.Items.Add(CommandItem("复制完整路径", "\uE8C8", delegate {
            try
            {
                Clipboard.SetText(i.path);
                Tell("已复制路径");
            }
            catch
            {
                Tell("剪贴板忙，请重试");
            }
        }));
        return m;
    }

    void Menu(Item i, Border source)
    {
        if (locked || closing)
            return;
        var m = ItemMenu(i, source);
        var tile = source as ActionTile;
        if (tile != null)
        {
            bool previous = tile.selected;
            tile.SetState(true, false);
            m.Closed += delegate
            {
                tile.SetState(previous, false);
            };
        }
        UiMotion.Menu(m);
        m.IsOpen = true;
    }
}

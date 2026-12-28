using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

partial class Qiyu
{
    int recoveryPage;
    bool lastPressInRecovery;
    bool recoveryError;
    const int PerPage = 4;
    Brush RecoveryInk { get { return SystemParameters.HighContrast ? SystemColors.WindowTextBrush : ink; } }
    Brush RecoveryMuted
    {
        get { return SystemParameters.HighContrast ? SystemColors.WindowTextBrush : B(cfg.light ? "#535F6C" : "#B8C4D0"); }
    }
    Brush RecoveryAccent
    {
        get { return SystemParameters.HighContrast ? SystemColors.WindowTextBrush : B(cfg.light ? "#006859" : "#8CE6D3"); }
    }
    Brush RecoveryAmber
    {
        get { return SystemParameters.HighContrast ? SystemColors.WindowTextBrush : B(cfg.light ? "#8F460D" : "#FFCC91"); }
    }

    Button RecoveryButton(string id, string label, Action run, bool primary = false, bool quiet = false)
    {
        bool contrast = SystemParameters.HighContrast;
        var control = new Button {
            Template = (ControlTemplate)FindResource("RecoveryButton"),
            Content = label,
            Padding = new Thickness(quiet ? 10 : 17, 0, quiet ? 10 : 17, 0),
            Height = quiet ? 32 : 37, MinWidth = quiet ? 0 : 68,
            FontSize = quiet ? 13 : 14, FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand,
            FocusVisualStyle = null,
            Background = primary ? (contrast ? SystemColors.HighlightBrush : action) :
                         quiet || contrast ? Brushes.Transparent : soft,
            Foreground = primary ? (contrast ? SystemColors.HighlightTextBrush : actionInk) :
                         quiet ? RecoveryMuted : RecoveryInk,
            BorderBrush = contrast ? SystemColors.WindowTextBrush : Brushes.Transparent
        };
        AutomationProperties.SetAutomationId(control, id);
        AutomationProperties.SetName(control, label);
        control.PreviewMouseLeftButtonDown += (s, e) => { if (e.ClickCount > 1) e.Handled = true; };
        control.PreviewKeyDown += (s, e) => {
            if (e.IsRepeat && (e.Key == Key.Space || e.Key == Key.Enter))
                e.Handled = true;
        };
        control.Click += delegate {
            if (backupOpen && control.IsVisible && control.IsEnabled && !closing)
                run();
        };
        return control;
    }

    void RecoveryFeedback(string message, bool error)
    {
        recoveryMessage = message;
        recoveryError = error;
        recoveryPage = 0;
        if (backupOpen)
            LayoutBoard();
        else
            Tell(message);
    }

    TextBlock RecoveryText(string label, double size, Brush brush, bool strong = false)
    {
        var t = T(label, size, brush, strong);
        t.TextTrimming = TextTrimming.None;
        t.TextWrapping = TextWrapping.Wrap;
        t.LineHeight = Math.Ceiling(size * 1.55);
        return t;
    }

    FrameworkElement RecoveryHero()
    {
        var row = new DockPanel();
        Brush tone = safeMode ? RecoveryAmber : RecoveryAccent;
        string glyph = safeMode ? "M12,2 L21,6 V11 Q21,18 12,22 Q3,18 3,11 V6 Z M8,12 L11,15 16,9" :
                                  "M4,4 V10 H10 M4,10 A9,9 0 1 1 5,18 M12,7 V13 L16,15";
        var mark = new Path { Data = Geometry.Parse(glyph), Stroke = tone, StrokeThickness = 1.85,
                              StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round,
                              StrokeEndLineCap = PenLineCap.Round, Width = 25, Height = 25 };
        Add(row, new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(15),
                              Background = SystemParameters.HighContrast ? Brushes.Transparent :
                                  B(safeMode ? "#21FBAC52" : "#2040D4B9"),
                              Child = mark, Margin = new Thickness(0, 0, 13, 0) }, Dock.Left);
        var button = !safeMode ? RecoveryButton("BackupNow", "立即备份", ManualBackup, true) :
                     profileBlocked ? RecoveryButton("RetryProfile", "重新读取", RetryProfile, true) :
                     brokenLayout ? RecoveryButton("ResetDamaged", "重建默认布局", ResetDamagedLayout) :
                                    RecoveryButton("ResumeNormal", "返回普通模式", ResumeNormal, true);
        button.Margin = new Thickness(12, 0, 0, 0);
        Add(row, button, Dock.Right);
        var summary = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        bool dailyReady = backedUpDate == DateTime.Today;
        string title = safeMode ? "已暂停加载桌面" : dailyReady ? "自动备份已开启" : "今日备份待完成";
        summary.Children.Add(RecoveryText(title, 16, RecoveryInk, true));
        if (safeMode || !dailyReady)
        {
            var detail = safeMode ? safetyReason : "请检查备份目录和磁盘空间，稍后会自动重试。";
            var info = RecoveryText(detail, 13, RecoveryMuted);
            info.Margin = new Thickness(0, 3, 0, 0);
            summary.Children.Add(info);
        }
        row.Children.Add(summary);
        return new Border { CornerRadius = new CornerRadius(20), Padding = new Thickness(16, 12, 16, 12),
                            Background = SystemParameters.HighContrast ? Brushes.Transparent :
                                B(safeMode ? (cfg.light ? "#FFF2DA" : "#362C26") :
                                             (cfg.light ? "#E0F3EE" : "#1C3334")),
                            Child = row, Margin = new Thickness(0, 16, 0, 0) };
    }

    FrameworkElement RecoveryRow(LayoutBackup entry, int index, ref bool retry)
    {
        Config layout = null;
        string unavailable = "备份缺失或校验未通过，已保留原文件";
        try { layout = vault.ReadCandidate(entry); }
        catch (Exception)
        {
            unavailable = "暂时无法读取，请解除占用或检查权限后重试";
            retry = true;
        }
        var row = new DockPanel { Margin = new Thickness(4, 0, 3, 0), MinHeight = 71 };
        var restore = RecoveryButton("RestorePoint" + index, layout == null ? "不可用" : "恢复",
                                     delegate { RestoreLayout(entry); });
        restore.IsEnabled = layout != null && !profileBlocked;
        restore.ToolTip = profileBlocked ? "请先重新读取当前配置" : layout == null ? unavailable :
            "先保存当前布局再恢复，可撤回。桌面上的文件不变。";
        AutomationProperties.SetName(restore, entry.When.ToString("yyyy-MM-dd HH:mm:ss") +
                                              " " + entry.Label + (layout == null ? "不可用" : " 恢复"));
        Add(row, restore, Dock.Right);
        var details = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = Row();
        string day = entry.When.Date == DateTime.Today ? "今天" :
                     entry.When.Date == DateTime.Today.AddDays(-1) ? "昨天" : entry.When.ToString("yyyy.MM.dd");
        name.Children.Add(T(day + "   " + entry.When.ToString("HH:mm:ss"), 15, RecoveryInk, true));
        var badge = T(entry.Label, 12, entry.Kind == "restore" ? RecoveryAmber : RecoveryAccent, true);
        badge.Margin = new Thickness(12, 1, 0, 0);
        name.Children.Add(badge);
        details.Children.Add(name);
        string line = layout == null ? unavailable :
                      (layout.compact ? "紧凑" : "分区") + "  ·  " + layout.sections.Count(x => !x.removed) +
                      " 个分类栏  ·  " + layout.pins.Count + " 个常用项  ·  透明度 " + (100 - layout.opacity) + "%" +
                      (entry.Version == "0.0.0" ? "" : "  ·  v" + entry.Version);
        var info = T(line, 12.5, layout == null ? RecoveryAmber : RecoveryMuted);
        info.Margin = new Thickness(0, 5, 0, 0);
        details.Children.Add(info);
        row.Children.Add(details);
        return row;
    }

    void RenderRecovery()
    {
        var all = new StackPanel { Width = 550 };
        var header = new DockPanel();
        var close = safeMode ? RecoveryButton("QuitRecovery", "退出栖屿", ExitFromMenu, false, true) :
                               RecoveryButton("CloseRecovery", "返回设置", CloseRecovery, false, true);
        Add(header, close, Dock.Right);
        header.Children.Add(T(safeMode ? "安全模式" : "备份与恢复", 24, RecoveryInk, true));
        all.Children.Add(header);
        if (safeMode)
        {
            string intro = profileBlocked ? "原文件已保留，读取成功前暂停覆盖和恢复。" :
                                            "可以先恢复一份布局，再选择返回普通模式。直接退出会保留安全模式。";
            var description = RecoveryText(intro, 14, RecoveryMuted);
            description.Margin = new Thickness(1, 7, 0, 0);
            all.Children.Add(description);
        }
        all.Children.Add(RecoveryHero());
        List<LayoutBackup> records;
        bool directoryBlocked = false;
        try { records = vault.List(); }
        catch (Exception)
        {
            records = new List<LayoutBackup>();
            directoryBlocked = true;
        }
        string note = directoryBlocked ? "暂时无法访问备份目录，请检查本地文件夹权限。" :
                      recoveryMessage.Length > 0 ? recoveryMessage : vaultWarning;
        if (note == "" && !safeMode && journal != null && journal.Interrupted)
            note = "上次未正常退出。如布局有变化，可以从下方找回。";
        if (note != "")
        {
            var tip = RecoveryText(note, 13, directoryBlocked || recoveryError || recoveryMessage == "" ? RecoveryAmber : RecoveryAccent);
            tip.Margin = new Thickness(4, 11, 4, 0);
            AutomationProperties.SetLiveSetting(tip, AutomationLiveSetting.Polite);
            AutomationProperties.SetAutomationId(tip, "RecoveryNotice");
            all.Children.Add(tip);
        }

        int pagesCount = Math.Max(1, (records.Count + PerPage - 1) / PerPage);
        recoveryPage = Math.Max(0, Math.Min(recoveryPage, pagesCount - 1));
        var bar = new DockPanel { Margin = new Thickness(3, 17, 0, 5) };
        var controls = Row();
        if (undoRestore != null && records.Any(x => x.PathName == undoRestore.PathName))
            controls.Children.Add(RecoveryButton("UndoRestore", "撤回上次恢复", delegate { RestoreLayout(undoRestore); },
                                                false, true));
        if (pagesCount > 1)
        {
            var previous = RecoveryButton("EarlierPage", "上一页", delegate { recoveryPage--; LayoutBoard(); }, false, true);
            previous.IsEnabled = recoveryPage > 0;
            controls.Children.Add(previous);
            controls.Children.Add(T((recoveryPage + 1) + " / " + pagesCount, 12, RecoveryMuted));
            var next = RecoveryButton("LaterPage", "下一页", delegate { recoveryPage++; LayoutBoard(); }, false, true);
            next.IsEnabled = recoveryPage < pagesCount - 1;
            controls.Children.Add(next);
        }
        if (controls.Children.Count != 0)
            Add(bar, controls, Dock.Right);
        bar.Children.Add(T("历史布局   " + records.Count, 16, RecoveryInk, true));
        all.Children.Add(bar);
        if (records.Count == 0)
        {
            var empty = RecoveryText("这里还没有可用备份。", 14, RecoveryMuted);
            empty.Margin = new Thickness(4, 20, 4, 24);
            all.Children.Add(empty);
        }
        bool retry = directoryBlocked;
        int count = 0;
        foreach (var entry in records.Skip(recoveryPage * PerPage).Take(PerPage))
        {
            if (count > 0)
                all.Children.Add(new Border { Height = 1, Background = line });
            all.Children.Add(RecoveryRow(entry, count++, ref retry));
        }
        all.Children.Add(new Border { Height = 1, Background = line, Margin = new Thickness(0, 3, 0, 14) });
        var lower = new DockPanel { LastChildFill = false };
        Add(lower, RecoveryButton("OpenBackups", "备份目录", delegate { Explore(vault.Folder, false); }, false, true), Dock.Left);
        Add(lower, RecoveryButton("OpenProfile", "配置目录", delegate { Explore(dir, false); }, false, true), Dock.Left);
        if (!safeMode)
            Add(lower, RecoveryButton("EnterSafety", "进入安全模式",
                delegate { EnterSafeMode("你已手动暂停普通模式。"); }), Dock.Right);
        if (!profileBlocked && (retry || (safeMode && (recoveryMessage.Length > 0 || brokenLayout))))
            Add(lower, RecoveryButton("ReloadBackups", "刷新列表", delegate {
                recoveryMessage = "";
                recoveryError = false;
                if (!safeMode && backedUpDate != DateTime.Today)
                {
                    nextBackupCheck = DateTime.MinValue;
                    MaintainDailyBackup(DateTime.Now);
                }
                else
                    LayoutBoard();
            }), Dock.Right);
        all.Children.Add(lower);
        var surface = new Border { CornerRadius = new CornerRadius(28), Padding = new Thickness(26, 23, 26, 20),
                                   Background = SystemParameters.HighContrast ? SystemColors.WindowBrush :
                                       B(cfg.light ? "#FBFCFE" : "#191D23"),
                                   BorderBrush = SystemParameters.HighContrast ? SystemColors.WindowTextBrush :
                                       B(cfg.light ? "#2811304A" : "#2AFFFFFF"),
                                   BorderThickness = new Thickness(1), Child = all };
        var view = new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = surface,
                                 HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        KeyboardNavigation.SetTabNavigation(view, KeyboardNavigationMode.Cycle);
        root.Children.Add(view);
    }
}

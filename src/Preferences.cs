using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Threading;
using System.Xml.Serialization;
using Forms = System.Windows.Forms;
using Path = System.IO.Path;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Windows.Automation;
partial class Qiyu
{
    Slider quickSlider, settingSlider, mistSlider;
    TextBlock quickText, settingText, mistText, mistTitle;
    GlassBorder sample;
    bool changing;
    Slider SliderControl(double width, bool isMist = false)
    {
        var s = new Slider { Style = (Style)FindResource("GlassSlider"),
                             Minimum = 0,
                             Maximum = 100,
                             Value = isMist ? cfg.frost : 100 - cfg.opacity,
                             SmallChange = 1,
                             LargeChange = 5,
                             TickFrequency = 1,
                             IsSnapToTickEnabled = true,
                             IsMoveToPointEnabled = false,
                             Cursor = Cursors.Hand,
                             Foreground = accent,
                             Background = B(cfg.light ? "#35133555" : "#48D9EDF9"),
                             Width = width,
                             ToolTip = isMist ? "向右拖动让框内壁纸更柔和，拉到最左端关闭雾化"
                                              : "同步调节顶栏、分区、常用栏和状态栏，方向键每次调 1%" };
        AutomationProperties.SetName(s, isMist ? "背景雾化" : "桌面面板透明度");
        AutomationProperties.SetHelpText(s, isMist ? "向右更柔和，向左更清晰" : "向右更透明，向左更实");
        s.ValueChanged += (sender, e) =>
        {
            if (isMist)
                SetMist((int)Math.Round(e.NewValue));
            else
                SetTransparency((int)Math.Round(e.NewValue));
        };
        // Dragging from the track and dragging from the thumb use identical coordinates.
        bool held = false;
        s.PreviewMouseLeftButtonDown += (sender, e) =>
        {
            if (e.ChangedButton != MouseButton.Left)
                return;
            e.Handled = true;
            s.Focus();
            held = s.CaptureMouse();
            SetFromPoint(s, e.GetPosition(s).X);
        };
        s.PreviewMouseMove += (sender, e) =>
        {
            if (held && s.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed)
            {
                SetFromPoint(s, e.GetPosition(s).X);
                e.Handled = true;
            }
        };
        s.PreviewMouseLeftButtonUp += (sender, e) =>
        {
            if (!held)
                return;
            SetFromPoint(s, e.GetPosition(s).X);
            held = false;
            s.ReleaseMouseCapture();
            e.Handled = true;
            FlushChanges();
        };
        s.LostMouseCapture += delegate
        {
            held = false;
            FlushChanges();
        };
        s.PreviewMouseWheel += (sender, e) =>
        {
            if (!s.IsKeyboardFocusWithin)
                return;
            s.Value += e.Delta > 0 ? 1 : -1;
            e.Handled = true;
        };
        return s;
    }
    void SetFromPoint(Slider s, double x)
    {
        s.Value = Math.Round(Math.Max(0, Math.Min(1, (x - 11) / Math.Max(1, s.ActualWidth - 22))) * 100);
    }
    static readonly int[] mistLevels = { 12, 31, 54 };
    Border mistPill;
    StackPanel mistChoices;
    Border ChooseMist()
    {
        var host = new Grid();
        mistPill = new Border { Width = 68, CornerRadius = new CornerRadius(9), IsHitTestVisible = false,
                                Background = B(cfg.light ? "#24098D78" : "#388CE6D3"),
                                RenderTransform = new TranslateTransform(), HorizontalAlignment = HorizontalAlignment.Left };
        host.Children.Add(mistPill);
        mistChoices = Row();
        var labels = new[] { "清透", "均衡", "柔雾" };
        for (int k = 0; k < labels.Length; k++)
        {
            int level = mistLevels[k];
            var choice = Btn(labels[k], () => SetMist(level),
                             labels[k] + "  ·  雾化 " + level + "%，保留当前透明度", false, 68);
            mistChoices.Children.Add(choice);
        }
        host.Children.Add(mistChoices);
        UpdateMistChoice(false);
        return new Border { Background = well, Padding = new Thickness(3),
                            CornerRadius = new CornerRadius(12), Child = host };
    }
    void UpdateMistChoice(bool animate)
    {
        if (mistPill == null)
            return;
        int index = Array.IndexOf(mistLevels, cfg.frost);
        mistTitle.Text = index < 0 ? "背景雾化  ·  自定" : "背景雾化";
        var move = (TranslateTransform)mistPill.RenderTransform;
        double prior = move.X;
        bool shown = mistPill.Opacity > 0;
        move.BeginAnimation(TranslateTransform.XProperty, null);
        mistPill.Opacity = index < 0 ? 0 : 1;
        if (index >= 0)
        {
            move.X = mistPill.Width * index;
            if (shown && animate && MotionReady)
                UiMotion.From(move, TranslateTransform.XProperty, prior, move.X, 173);
        }
        for (int i = 0; i < mistLevels.Length; i++)
        {
            var button = (Border)mistChoices.Children[i];
            var label = (TextBlock)button.Child;
            label.Foreground = i == index ? accent : muted;
            label.FontWeight = i == index ? FontWeights.SemiBold : FontWeights.Normal;
            AutomationProperties.SetItemStatus(button, i == index ? "已选中" : "");
        }
    }
    void ToggleReadingLight()
    {
        cfg.readingLight = !cfg.readingLight;
        Tint();
        Save();
        Draw();
    }
    void SetMist(int value)
    {
        value = Math.Max(0, Math.Min(100, value));
        if (cfg.frost == value)
            return;
        cfg.frost = value;
        UpdateMistChoice(true);
        if (mistText != null)
            mistText.Text = value + "%";
        if (mistSlider != null && mistSlider.Value != value)
            mistSlider.Value = value;
        if (samplePattern != null)
            samplePattern.Radius = cfg.frost * .14;
        Tint();
        ScheduleSave();
    }
    System.Windows.Media.Effects.BlurEffect samplePattern;
    void SetTransparency(int value)
    {
        if (changing)
            return;
        changing = true;
        try
        {
            int n = Math.Min(100, Math.Max(0, value));
            bool different = cfg.opacity != 100 - n;
            cfg.opacity = 100 - n;
            Tint();
            if (quickSlider != null)
                quickSlider.Value = n;
            if (settingSlider != null)
                settingSlider.Value = n;
            if (quickText != null)
                quickText.Text = n + "%";
            if (settingText != null)
                settingText.Text = n + "%";
            if (different)
                ScheduleSave();
        }
        finally
        {
            changing = false;
        }
    }
    Border SelectButton(string name, bool on, Action click)
    {
        var button = Btn(name, click);
        button.Padding = new Thickness(13, 6, 13, 6);
        var text = (TextBlock)button.Child;
        var rest = on ? action : Brushes.Transparent;
        button.Background = rest;
        text.Foreground = on ? actionInk : muted;
        if (on)
            text.FontWeight = FontWeights.SemiBold;
        button.MouseEnter += delegate
        {
            if (on)
                button.Background = rest;
        };
        button.MouseLeave += delegate
        {
            button.Background = rest;
        };
        button.GotKeyboardFocus += delegate
        {
            if (on)
                button.Background = rest;
        };
        button.LostKeyboardFocus += delegate
        {
            button.Background = rest;
        };
        return button;
    }
    Border Choose(string a, string b, bool second, Action change)
    {
        var row = Row();
        row.Children.Add(SelectButton(a, !second, delegate {
            if (second)
                change();
        }));
        row.Children.Add(SelectButton(b, second, delegate {
            if (!second)
                change();
        }));
        return new Border { Background = well, CornerRadius = new CornerRadius(11), Padding = new Thickness(3),
                            Child = row, VerticalAlignment = VerticalAlignment.Center };
    }
    bool enteringPreferences;
    double preferencesOffset, managerOffset;
    void PreferenceSurface(ScrollViewer scroll, GlassBorder frame, bool manager)
    {
        // Preserve scroll position when an option refreshes this same panel.
        double top = manager ? managerOffset : preferencesOffset;
        if (top > 0)
            scroll.ScrollToVerticalOffset(top);
        scroll.ScrollChanged += delegate
        {
            if (frame.Parent != body)
                return;
            if (manager)
                managerOffset = scroll.VerticalOffset;
            else
                preferencesOffset = scroll.VerticalOffset;
        };
        if (enteringPreferences && MotionReady)
            UiMotion.Enter(frame, manager ? 16 : 0, manager ? 0 : 13, 188, 0, .4);
        enteringPreferences = false;
    }
    void Options()
    {
        var all = new DockPanel();
        var stack = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(2, 0, 0, 15) };
        Add(head, Btn("\uE711", delegate { FocusMode(false); }, "关闭设置", true), Dock.Right);
        Add(head, Btn("管理分类栏", ManageSections, "新建、删除或恢复分类栏，重置位置与大小"), Dock.Right);
        Add(head, T("偏好设置", 21, ink, true), Dock.Left);
        head.Children.Add(new TextBlock { Text = "栖屿   " + typeof(Qiyu).Assembly.GetName().Version.ToString(3),
                                          Margin = new Thickness(12, 4, 0, 0), FontSize = 12,
                                          VerticalAlignment = VerticalAlignment.Center, Foreground = muted });
        Add(all, head, Dock.Top);
        var lower = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 10, 0, 0) };
        Add(lower, SelectButton("完成", true, delegate { FocusMode(false); }), Dock.Right);
        Add(lower, Btn("退出栖屿", ExitFromMenu), Dock.Left);
        Add(lower, Btn("使用引导", delegate { BeginGuide(true); }, "重看三步引导，不会更改桌面模式"), Dock.Left);
        if (!Qiyu.preview)
            Add(lower, Btn("备份与恢复", OpenRecovery, "备份布局、恢复历史版本或进入安全模式",
                           navigation: "OpenRecovery"), Dock.Left);
        Add(all, lower, Dock.Bottom);
        Action<string, FrameworkElement> lineItem = (title, ctl) =>
        {
            var row = new DockPanel { Margin = new Thickness(4, 5, 4, 5), MinHeight = 33 };
            Add(row, ctl, Dock.Right);
            row.Children.Add(T(title, 14));
            stack.Children.Add(row);
        };
        Action divider = delegate
        {
            stack.Children.Add(
                new Border { Height = 1, Background = line, Margin = new Thickness(4, 11, 4, 11) });
        };
        var bar = new DockPanel { Margin = new Thickness(4, 0, 5, 0) };
        settingText = T((100 - cfg.opacity) + "%", 15, accent, true);
        Add(bar, settingText, Dock.Right);
        bar.Children.Add(T("桌面面板透明度", 15, ink, true));
        stack.Children.Add(bar);
        settingSlider = SliderControl(double.NaN);
        settingSlider.Margin = new Thickness(1, 4, 1, 0);
        stack.Children.Add(settingSlider);
        var scale = new DockPanel { Margin = new Thickness(4, 0, 5, 9) };
        Add(scale, T("透明", 11.5, muted), Dock.Right);
        scale.Children.Add(T("实色", 11.5, muted));
        stack.Children.Add(scale);
        mistTitle = T("背景雾化", 15, ink, true);
        lineItem("玻璃质感", ChooseMist());
        var mistBar = new DockPanel { Margin = new Thickness(4, 0, 5, 0) };
        mistText = T(cfg.frost + "%", 15, accent, true);
        Add(mistBar, mistText, Dock.Right);
        mistBar.Children.Add(mistTitle);
        stack.Children.Add(mistBar);
        mistSlider = SliderControl(double.NaN, true);
        mistSlider.Margin = new Thickness(1, 4, 1, 0);
        stack.Children.Add(mistSlider);
        var mistScale = new DockPanel { Margin = new Thickness(4, 0, 5, 9) };
        Add(mistScale, T("柔和", 11.5, muted), Dock.Right);
        mistScale.Children.Add(T(frostOff ? "系统未启用背景模糊，已使用半透明底色" : "清晰", 11.5, muted));
        stack.Children.Add(mistScale);
        // The preview card sits on a two-tone strip, separate from the readable settings surface.
        var backing = new Grid { Height = 65, Margin = new Thickness(3, 0, 3, 9) };
        var gradient = new LinearGradientBrush(
            new GradientStopCollection { new GradientStop(Color.FromRgb(28, 61, 90), 0),
                                         new GradientStop(Color.FromRgb(66, 142, 151), .45),
                                         new GradientStop(Color.FromRgb(226, 169, 108), 1) },
            24);
        Put(backing, new Border { CornerRadius = new CornerRadius(16), Background = gradient }, 0);
        var bands = new LinearGradientBrush { StartPoint = new Point(.12, 0), EndPoint = new Point(.88, .26),
                                              SpreadMethod = GradientSpreadMethod.Reflect };
        bands.GradientStops.Add(new GradientStop(Color.FromArgb(80, 248, 241, 196), .32));
        bands.GradientStops.Add(new GradientStop(Color.FromArgb(100, 35, 119, 153), .38));
        bands.GradientStops.Add(new GradientStop(Color.FromArgb(100, 21, 68, 116), .41));
        bands.GradientStops.Add(new GradientStop(Color.FromArgb(135, 255, 211, 138), .45));
        bands.GradientStops.Add(new GradientStop(Color.FromArgb(135, 250, 227, 184), .59));
        bands.GradientStops.Add(new GradientStop(Color.FromArgb(115, 7, 75, 105), .60));
        bands.GradientStops.Add(new GradientStop(Color.FromArgb(105, 7, 64, 87), .65));
        samplePattern = new System.Windows.Media.Effects.BlurEffect { Radius = cfg.frost * .14 };
        Put(backing,
            new Border { CornerRadius = new CornerRadius(14), Background = bands, Effect = samplePattern,
                         Margin = new Thickness(6, 5, 6, 5) },
            0);
        var preview = Row();
        preview.Children.Add(GroupIcon(0));
        var previewName = Readable(T("项目文件夹", 14, null, true));
        previewName.Margin = new Thickness(10, 0, 12, 0);
        preview.Children.Add(previewName);
        preview.Children.Add(Readable(T("实时预览", 12, muted)));
        sample = Card(preview, 0, 13);
        sample.mark = 0;
        sample.Margin = new Thickness(10, 7, 10, 7);
        sample.Padding = new Thickness(12, 0, 12, 0);
        Put(backing, sample, 0);
        stack.Children.Add(backing);
        lineItem("文字衬底", Choose("关闭", "开启", cfg.readingLight, ToggleReadingLight));
        lineItem("外观", Choose("深色", "浅色", cfg.light, delegate {
                     cfg.light = !cfg.light;
                     Save();
                     LayoutBoard();
                 }));
        lineItem("桌面布局", Choose("分区", "紧凑", cfg.compact, delegate {
                     cfg.compact = !cfg.compact;
                     Save();
                     LayoutBoard();
                 }));
        lineItem("界面动效", Choose("关闭", "开启", cfg.animate, delegate {
                     FinishTransition();
                     cfg.animate = !cfg.animate;
                     UiMotion.UserEnabled = cfg.animate && !motionFault;
                     Save();
                     Draw();
                 }));
        lineItem("分区内打开方式", Choose("双击", "单击", cfg.single, delegate {
                     cfg.single = !cfg.single;
                     Save();
                     Draw();
                 }));
        if (Codex != null)
            lineItem("左上角 Codex 图标", Choose("隐藏", "显示", cfg.showCodex, delegate {
                         cfg.showCodex = !cfg.showCodex;
                         Save();
                         LayoutBoard();
                     }));
        divider();
        if (!TrialWindow && !Qiyu.preview)
        {
            lineItem("桌面模式", Choose("关闭", "开启", cfg.autoDesk, delegate {
                         if (cfg.autoDesk)
                             Release();
                         else
                             EnableDesk(true);
                         Draw();
                     }));
            var hint = T(activeDesk     ? "原生桌面图标已隐藏，退出栖屿时自动恢复。"
                         : cfg.autoDesk ? "等待连接桌面。请先退出 iTop。"
                                        : "开启后会隐藏原生图标，保留动态壁纸。",
                         12, muted);
            hint.Margin = new Thickness(4, 0, 4, 7);
            stack.Children.Add(hint);
            lineItem("双击空白处隐藏或唤出", Choose("关闭", "开启", cfg.doubleBlank, ToggleSetting));
            lineItem("开机启动", Choose("关闭", "开启", Startup(), ToggleStartup));
        }
        else
            lineItem(Qiyu.preview ? "临时预览" : "独立试用", T("不会接管桌面或修改开机启动", 12, muted));
        divider();
        var guide = T("拖标题移动，拖边框缩放。在页码或文件间空白处横拖可预览相邻页。", 12, muted);
        guide.Margin = new Thickness(4, 4, 4, 8);
        stack.Children.Add(guide);
        AddSectionEntry(stack);
        var scroll = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                                        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        all.Children.Add(scroll);
        var frame = Shell(all, 20, 22, prefsSkin);
        frame.Width = Math.Min(540, Width * .76);
        frame.Margin = new Thickness(6);
        frame.HorizontalAlignment = HorizontalAlignment.Center;
        frame.VerticalAlignment = VerticalAlignment.Center;
        Put(body, frame, 0);
        PreferenceSurface(scroll, frame, false);
        Grid.SetRowSpan(body, 2);
    }
    void AddSectionEntry(StackPanel stack)
    {
        var entry = new DockPanel { Margin = new Thickness(4, 4, 4, 4) };
        var field = new Grid();
        var tb = new TextBox { MaxLength = 10,
                               FontSize = 14,
                               Background = Brushes.Transparent,
                               Foreground = ink,
                               BorderThickness = new Thickness(0),
                               CaretBrush = ink,
                               Padding = new Thickness(7, 6, 7, 6) };
        var placeholder = T("输入分类栏名称", 13, muted);
        placeholder.IsHitTestVisible = false;
        placeholder.Margin = new Thickness(10, 0, 0, 0);
        tb.TextChanged += delegate
        {
            placeholder.Visibility = tb.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        };
        Put(field, placeholder, 0);
        Put(field, tb, 0);
        Action create = delegate
        {
            CreateSection(tb.Text);
        };
        tb.KeyDown += (s, e) =>
        {
            if (e.Key == Key.Enter)
            {
                create();
                e.Handled = true;
            }
        };
        Add(entry, Btn("＋  新建分类栏", create), Dock.Right);
        entry.Children.Add(new Border { Child = field, Background = well, CornerRadius = new CornerRadius(10),
                                        BorderThickness = new Thickness(1), BorderBrush = line });
        stack.Children.Add(entry);
    }
}

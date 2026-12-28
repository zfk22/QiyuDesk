using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Qiyu
{
    Viewbox guideFrame;
    Grid guidePage;
    int guideStep;
    bool guideReview;
    bool GuideOpen { get { return guideFrame != null; } }
    static bool NeedsGuide(Config c) { return c.guidePending && !c.autoDesk; }

    T GuidePart<T>(string name) where T : FrameworkElement
    {
        return (T)guidePage.FindName(name);
    }

    void BeginGuide(bool review)
    {
        if (GuideOpen)
            return;
        ClearGestureState();
        FinishTransition();
        guideReview = review;
        using (var stream = typeof(Qiyu).Assembly.GetManifestResourceStream("FirstRun.xaml"))
            guidePage = (Grid)System.Windows.Markup.XamlReader.Load(stream);
        bool contrast = SystemParameters.HighContrast;
        guidePage.Resources["Ink"] = contrast ? SystemColors.WindowTextBrush : ink;
        guidePage.Resources["Muted"] = contrast ? SystemColors.WindowTextBrush :
            B(cfg.light ? "#505968" : "#BDC3CC");
        guidePage.Resources["Accent"] = contrast ? SystemColors.HighlightBrush : action;
        guidePage.Resources["AccentText"] = contrast ? SystemColors.HighlightTextBrush : actionInk;
        guidePage.Resources["Surface"] = contrast ? SystemColors.WindowBrush :
            B(cfg.light ? "#FBFBFC" : "#191B20");
        guidePage.Resources["Outline"] = contrast ? SystemColors.WindowTextBrush : Brushes.Transparent;
        guidePage.Resources["TileFill"] = contrast ? SystemColors.ControlBrush :
            B(cfg.light ? "#DCFFFFFF" : "#B72A303B");
        guidePage.Resources["Sky"] = contrast ? Colors.Transparent :
            ((SolidColorBrush)B(cfg.light ? "#9EAFCEFF" : "#784865AB")).Color;
        guidePage.Resources["Mist"] = contrast ? Colors.Transparent :
            ((SolidColorBrush)B(cfg.light ? "#97A9F1E2" : "#6654BCAB")).Color;
        guidePage.Resources["DotColor"] = contrast ? SystemColors.WindowTextBrush :
            B(cfg.light ? "#330C1D30" : "#47FFFFFF");
        guidePage.Resources["Highlight"] = contrast ? SystemColors.WindowBrush :
            B(cfg.light ? "#C8F2E9" : "#435EDFCC");
        guidePage.Resources["Hover"] = contrast ? SystemColors.ControlDarkBrush : hover;
        guidePage.Resources["Soft"] = contrast ? SystemColors.WindowBrush : soft;
        // The notification area uses the close-up bird even at high DPI.
        using (var icon = ReadTrayIcon(new System.Drawing.Size(40, 40)))
        {
            var bird = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty,
                                                            BitmapSizeOptions.FromEmptyOptions());
            bird.Freeze();
            GuidePart<Image>("Brand").Source = GuidePart<Image>("TrayBird").Source = bird;
        }
        // Read the system arrow as a borrowed cursor. Do not destroy the shared handle.
        var pointer = GuidePart<Image>("Pointer");
        try
        {
            var arrow = Imaging.CreateBitmapSourceFromHIcon(System.Windows.Forms.Cursors.Arrow.Handle,
                                                            Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            arrow.Freeze();
            pointer.Source = arrow;
        }
        catch (Exception ex)
        {
            Log("GuideCursor", ex);
            pointer.Visibility = Visibility.Collapsed;
        }
        guideFrame = new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = guidePage,
                                   VerticalAlignment = VerticalAlignment.Center,
                                   HorizontalAlignment = HorizontalAlignment.Center };
        if (review)
            GuidePart<Button>("ReturnToSettings").Click += delegate { FinishGuide(); };
        GuidePart<Button>("Back").Click += delegate { SetGuideStep(guideStep - 1); };
        var next = GuidePart<Button>("Next");
        next.Click += delegate { SetGuideStep(guideStep + 1); };
        var done = GuidePart<Button>("Done");
        done.Content = review ? "返回设置" : TrialWindow ? "进入独立试用" : "先预览";
        if (review || TrialWindow)
            done.Style = (Style)guidePage.Resources["Primary"];
        done.Click += delegate { FinishGuide(); };
        var enable = GuidePart<Button>("Enable");
        // A double-click on Next must not skip a page or choose a mode.
        MouseButtonEventHandler ignoreRepeat = (s, e) => { if (e.ClickCount > 1) e.Handled = true; };
        next.PreviewMouseLeftButtonDown += ignoreRepeat;
        done.PreviewMouseLeftButtonDown += ignoreRepeat;
        enable.PreviewMouseLeftButtonDown += ignoreRepeat;
        enable.Click += delegate { ChooseGuideDesktop(); };
        guideStep = -1;
        LayoutBoard();
        SetGuideStep(0);
    }

    void SetGuideStep(int step)
    {
        if (!GuideOpen || step < 0 || step > 2 || Math.Abs(step - guideStep) != 1)
            return;
        int previous = guideStep;
        guideStep = step;
        bool last = step == 2;
        var title = GuidePart<TextBlock>("Heading");
        var copy = GuidePart<TextBlock>("Explanation");
        if (step == 0)
        {
            title.Text = "预览模式";
            copy.Text = "Windows 桌面和分类栏会同时显示图标。\n两边打开的是同一份文件，文件仍在原处。";
        }
        else if (step == 1)
        {
            title.Text = "桌面模式";
            copy.Text = "点右上角齿轮，开启「桌面模式」就能隐藏原图标。\n壁纸照常播放，关掉这个选项就能恢复图标。";
        }
        else
        {
            title.Text = "安全退出";
            copy.Text = "右击任务栏里的小白鸟，找不到时先点右下角的 ∧。\n选「退出栖屿」还原图标。选「恢复原桌面」则留在后台。";
        }
        if (TrialWindow)
        {
            if (step == 0)
                copy.Text = "试用窗口会显示桌面上的文件和快捷方式。\n它们指向原文件，分类和偏好单独保存。";
            else if (step == 1)
                copy.Text = "正式版可隐藏原图标并保留动态壁纸。\n试用版只在窗口内运行，不会接管桌面。";
            else
                copy.Text = "试用时点窗口右上角的 × 即可退出。\n正式版可右击任务栏的小白鸟，选择「退出栖屿」。";
        }
        for (int i = 0; i < 3; i++)
        {
            var marker = GuidePart<Border>("Marker" + i);
            marker.Width = i == step ? 20 : 6;
            marker.Background = (Brush)guidePage.Resources[step == i ? "Accent" : "DotColor"];
        }
        GuidePart<StackPanel>("Identity").Visibility = step == 0 ? Visibility.Visible : Visibility.Collapsed;
        GuidePart<FrameworkElement>("Originals").Visibility = step == 0 ? Visibility.Visible : Visibility.Collapsed;
        GuidePart<FrameworkElement>("ModeSwitch").Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        GuidePart<FrameworkElement>("Section").Visibility = last ? Visibility.Collapsed : Visibility.Visible;
        GuidePart<FrameworkElement>("TrayMenu").Visibility = last ? Visibility.Visible : Visibility.Collapsed;
        if (guideReview)
            GuidePart<Button>("ReturnToSettings").Visibility = last ? Visibility.Collapsed : Visibility.Visible;
        GuidePart<Button>("Back").Visibility = step == 0 ? Visibility.Hidden : Visibility.Visible;
        GuidePart<Button>("Next").Visibility = last ? Visibility.Collapsed : Visibility.Visible;
        GuidePart<Button>("Done").Visibility = last ? Visibility.Visible : Visibility.Collapsed;
        GuidePart<Button>("Enable").Visibility = last && !guideReview && !TrialWindow ? Visibility.Visible : Visibility.Collapsed;
        if (TrialWindow && !guideReview)
            GuideHint("进入试用后，点右上角的「备份与恢复」即可体验。");
        else
            GuideHint(step > 0 && !guideReview && Itop()
                    ? "检测到 iTop 正在运行。请先退出 iTop，再开启桌面模式。" : "");
        var primary = GuidePart<Button>(last ? "Done" : "Next");
        // Enter on the last page is always safe. Desktop mode requires an explicit choice.
        GuidePart<Button>("Next").IsDefault = !last;
        GuidePart<Button>("Done").IsDefault = last;
        string summary = "第 " + (step + 1) + " 步，共 3 步。" + title.Text + "。" + copy.Text;
        AutomationProperties.SetName(guidePage, summary);
        AutomationProperties.SetHelpText(primary, summary);
        if (IsActive)
            primary.Focus();
        if (MotionReady)
        {
            if (previous < 0)
                UiMotion.Enter(guidePage, 0, 7, 185, 0, .68);
            else
            {
                UiMotion.Enter(GuidePart<Grid>("Caption"), step > previous ? 10 : -10, 0, 175, 0, .36);
                UiMotion.Enter(GuidePart<FrameworkElement>(last ? "TrayMenu" : step == 0 ? "Originals" : "ModeSwitch"),
                               0, 5, 165, 0, .36);
                if (step == 1)
                    UiMotion.Enter(GuidePart<FrameworkElement>("SwitchThumb"), -18, 0, 224, 40, 1);
                if (last)
                {
                    UiMotion.Enter(GuidePart<Image>("Pointer"), -57, 69, 260, 35, 0);
                    UiMotion.Fade(GuidePart<Border>("ExitHighlight"), 0, 130, 175);
                }
            }
        }
    }

    void GuideHint(string message)
    {
        var hint = GuidePart<TextBlock>("Hint");
        hint.Text = message;
        hint.Visibility = message == "" ? Visibility.Collapsed : Visibility.Visible;
    }

    void GuideKeys(KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None)
            return;
        if (e.IsRepeat && (e.Key == Key.Enter || e.Key == Key.Space || e.Key == Key.Escape ||
                           e.Key == Key.Left || e.Key == Key.Right))
            e.Handled = true;
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (guideReview)
                FinishGuide();
            else if (guideStep > 0)
                SetGuideStep(guideStep - 1);
            else
                GuideHint("点「下一步」继续，或按 Alt + F4 退出，下次再看。");
        }
        else if (e.Key == Key.Left || e.Key == Key.Right)
        {
            e.Handled = true;
            SetGuideStep(guideStep + (e.Key == Key.Left ? -1 : 1));
        }
    }

    void ChooseGuideDesktop()
    {
        if (!GuideOpen || guideStep != 2 || guideReview || TrialWindow || !NeedsGuide(cfg))
            return;
        EnableDesk(true);
        if (!activeDesk)
        {
            GuideHint(test || preview ? "当前仅供预览，未更改桌面。" : notice);
            return;
        }
        FinishGuide();
    }

    void FinishGuide()
    {
        // Only the final mode choice can complete an initial walkthrough.
        if (!GuideOpen || (!guideReview && guideStep != 2))
            return;
        bool review = guideReview;
        guideFrame = null;
        guidePage = null;
        ClearGestureState();
        if (!review && cfg.guidePending)
        {
            cfg.guidePending = false;
            Save();
        }
        MaintainDailyBackup(DateTime.Now);
        LayoutBoard();
        if (!review && TrialWindow)
            Tell("独立试用中。点击右上角「备份与恢复」即可开始。");
        else if (!review && !activeDesk && !pendingSave)
            Tell("当前为预览模式。要隐藏原图标，请在右上角「设置」中开启「桌面模式」。");
    }
}

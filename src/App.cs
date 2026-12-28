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
#if QIYU_TRIAL
[assembly:System.Reflection.AssemblyTitle("栖屿桌面试用版")]
[assembly:System.Reflection.AssemblyFileVersion("1.11.0.1")]
[assembly:System.Reflection.AssemblyProduct("栖屿桌面 · 独立试用")]
#else
[assembly:System.Reflection.AssemblyTitle("栖屿桌面")]
#endif
[assembly:System.Reflection.AssemblyVersion("1.11.0.0")]
public class Item
{
    public string path, name, group, auto, initials;
    public DateTime time;
    public bool folder;
    public string Display
    {
        get {
            return Regex.Replace(name, @"\.(lnk|url)$", "", RegexOptions.IgnoreCase);
        }
    }
}
public class Rule
{
    public string path, group;
}
public class Config
{
    public List<string> pins = new List<string>(), custom = new List<string>();
    public List<SectionLayout> sections = new List<SectionLayout>();
    public List<Rule> rules = new List<Rule>();
    public bool compact = true, showCodex = true, doubleBlank = true, animate = true;
    public bool autoDesk, light, single, initialized;
    // Missing in older layouts, which must never be treated as new installs.
    [System.ComponentModel.DefaultValue(false)]
    public bool guidePending;
    [System.ComponentModel.DefaultValue(true)]
    public bool readingLight = true;
    public int opacity = 86, frost = 30;
}
partial class Qiyu : Window
{
    static string exe = Forms.Application.ExecutablePath;
    static bool test, stress;
    static bool preview, checkStart;
    static string dir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QiyuDesk");
    static string file
    {
        get {
            return Path.Combine(dir, "layout.xml");
        }
    }
    static XmlSerializer xml = new XmlSerializer(typeof(Config));
    static string session = "Local\\QiyuDesk_13D2";
    static EventWaitHandle wake;
    static void Guard(string[] args)
    {
        var h = new IntPtr(long.Parse(args[2]));
        bool changed = false;
        try
        {
            using (var p = Process.GetProcessById(int.Parse(args[1]))) using (
                var stop = EventWaitHandle.OpenExisting(args[3]))
            {
                if (Desk.List() != h || !Desk.IsWindowVisible(h))
                    return;
                changed = Desk.ShowWindowAsync(h, 0);
                while (!p.WaitForExit(250) && !stop.WaitOne(0))
                {
                }
            }
        }
        finally
        {
            if (changed)
                Desk.Restore(h);
        }
    }
    [STAThread]
    public static void Main(string[] args)
    {
        try
        {
            if (trialBuild)
            {
                dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                   "QiyuDesk-Trial");
                session += "_Trial";
            }
#if QA_ISOLATED
            dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "qa-config");
            session +=
                "QA" +
                Path.GetFileName(Path.GetDirectoryName(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'))) +
                "_" + new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory).Name;
#endif
            if (args.Length == 4 && args[0] == "--guard")
            {
                if (!trialBuild)
                    Guard(args);
                return;
            }
            preview = args.Contains("--preview") || args.Contains("--gesture-preview");
            checkStart = args.Contains("--verify-start");
            if (preview)
            {
                dir = Path.Combine(Path.GetTempPath(), "QiyuPreview", Process.GetCurrentProcess().Id.ToString());
                session += "Preview";
            }
            test = args.Contains("--test");
            stress = args.Contains("--stress") && test;
            if (test)
            {
                dir = Path.GetFullPath("testdata");
                session += "test" + Process.GetCurrentProcess().Id;
            }
            if (!test && !preview && StartDesktopSession(args))
                return;
            bool created;
            wake = new EventWaitHandle(false, EventResetMode.AutoReset, session, out created);
            bool requestSafety = args.Contains("--safe-mode");
            if (!created)
            {
                if (requestSafety)
                {
                    EventWaitHandle request;
                    if (EventWaitHandle.TryOpenExisting(session + "_Safe", out request))
                        using (request) request.Set();
                }
                if (!args.Contains("--startup"))
                    wake.Set();
                return;
            }
            if (!test && !preview)
            {
                safeRequest = new EventWaitHandle(false, EventResetMode.AutoReset, session + "_Safe");
                BeginProtectedSession(requestSafety);
            }
            var app = new Application();
            if (!test && !preview)
            {
                using (var self = Process.GetCurrentProcess())
                    desktopPid = self.Id;
                RecordLifetime("start mode=" + launchMode + " job=" + JobState());
                app.SessionEnding += (sender, end) => { exitReason = "session-" + end.ReasonSessionEnding; };
            }
            app.DispatcherUnhandledException += (sender, error) =>
            {
                if (test)
                {
                    File.WriteAllText("error.log", error.Exception.ToString());
                    Environment.ExitCode = 1;
                    error.Handled = true;
                    app.Shutdown(1);
                    return;
                }
                exitReason = "ui-error";
                Log("UI", error.Exception);
            };
            int result = app.Run(new Qiyu(!TrialWindow && args.Contains("--startup")));
            if (!test && !preview)
            {
                if (result == 0 && exitReason != "ui-error")
                    EndProtectedSession();
                RecordLifetime("exit reason=" + exitReason + " code=" + result);
            }
        }
        catch (Exception e)
        {
            Environment.ExitCode = 1;
            if (test)
                File.WriteAllText("error.log", e.ToString());
            else if (!args.Contains("--guard"))
            {
                if (desktopPid != 0)
                    RecordLifetime("exit reason=error");
                Log("Start", e);
                MessageBox.Show(e.Message, "栖屿桌面");
            }
        }
    }
    Config cfg = new Config();
    string[] basics = { "项目文件夹", "文档与资料", "开发与网络", "日常应用", "游戏娱乐", "创作与工具" };
    string[] glyph = { "\uE838", "\uE8A5", "\uE943", "\uECAA", "\uE7FC", "\uE790" };
    string[] colors = { "#FFD48D", "#96CAFF", "#86E0D1", "#C4B4FF", "#FFACAF", "#B8E39D" };
    string[] roots = { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                       Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory) };
    List<Item> items = new List<Item>();
    Dictionary<string, int> pages = new Dictionary<string, int>();

    List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
    Forms.NotifyIcon tray;
    System.Drawing.Size trayRequest;
    EventWaitHandle stop;
    Process helper;
    IntPtr watched;
    DateTime checkAt;
    IntPtr hwnd;
    volatile bool dirty;
    volatile bool closing;
    bool hot, focus, activeDesk, started, setup, locked, waitingForShell;
    string detail = "", query = "", notice = "";
    DateTime expiry, skip;
    int board;
    Grid root = new Grid(), body = new Grid();
    TextBlock clock, date, status;
    TextBox search;
    DispatcherTimer timer = new DispatcherTimer();
    Brush ink, muted, panel, hover, accent, edge;

    string Classify(Item i)
    {
        if (i.folder)
            return basics[0];
        string n = i.name.ToLowerInvariant(), ext = Path.GetExtension(n);
        if (ext == ".pkt" || Regex.IsMatch(n, "^(linux|sed|mysql)|网络实训|拓扑|web集群"))
            return basics[2];
        if (Regex.IsMatch(ext, @"^\.(docx?|dotx?|pptx?|xlsx?|pdf|txt|md|csv|rtf|et|wps|zip|rar|7z)$"))
            return basics[1];
        if (Regex.IsMatch(n, "studio code|gns3|packet " +
                                 "tracer|pycharm|vmware|securecrt|winscp|putty|phpstudy|openfrp|开发者|nmap|" +
                                 "dreamweaver|clash|atrust|锐捷|t3 code|python"))
            return basics[2];
        if (Regex.IsMatch(n, "steam|游戏|英雄联盟|wegame|riot|epic|league|pico park|无畏|黑盒|双影|ori " +
                                 "and|加速器|模拟器|wallpaper engine"))
            return basics[4];
        if (Regex.IsMatch(n, "adobe|剪映|录制|geforce|g hub|vgn|visio|typora|libreoffice|内存|mem " +
                                 "reduct|itop|电脑管家|向日葵|todesk|codex|chatppt") ||
            !Regex.IsMatch(ext, @"^\.(lnk|url)$"))
            return basics[5];
        return basics[3];
    }
    static readonly int[] bounds = { -20319, -20284, -19776, -19219, -18711, -18527, -18240, -17923,
                                     -17418, -16475, -16213, -15641, -15166, -14923, -14915, -14631,
                                     -14150, -14091, -13319, -12839, -12557, -11848, -11056 };
    static string Initials(string s)
    {
        var sb = new System.Text.StringBuilder();
        var gb = System.Text.Encoding.GetEncoding(936);
        foreach (char ch in s)
        {
            if (ch < 128)
            {
                if (char.IsLetterOrDigit(ch))
                    sb.Append(ch);
                continue;
            }
            var a = gb.GetBytes(new[] { ch });
            if (a.Length != 2)
                continue;
            int code = a[0] * 256 + a[1] - 65536;
            if (code > -10247)
                continue;
            for (int j = bounds.Length - 1; j >= 0; j--)
                if (code >= bounds[j])
                {
                    sb.Append("abcdefghjklmnopqrstwxyz"[j]);
                    break;
                }
        }
        return sb.ToString();
    }
    void Scan()
    {
        NormalizeSections(cfg);
        var list = new List<Item>();
        bool failed = false;
        foreach (string d in roots.Distinct())
            try
            {
                foreach (var f in new DirectoryInfo(d).EnumerateFileSystemInfos())
                    try
                    {
                        if ((f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 ||
                            f.Name.StartsWith("~$"))
                            continue;
                        var i = new Item { path = f.FullName, name = f.Name, time = f.LastWriteTime,
                                           folder = (f.Attributes & FileAttributes.Directory) != 0 };
                        i.initials = Initials(i.Display);
                        i.auto = Classify(i);
                        i.group = AssignedGroup(i);
                        list.Add(i);
                    }
                    catch
                    {
                        failed = true;
                    }
            }
            catch
            {
                failed = true;
            }
        items = list.OrderByDescending(i => i.time).ThenBy(i => i.name).ToList();
        ReconcileIcons();
        if (!cfg.initialized)
        {
            foreach (string n in new[] { "Codex", "微信", "Google Chrome", "剪映专业版", "百度网盘",
                                         "Visual Studio Code", "QQ", "Typora" })
            {
                var i = items.FirstOrDefault(v => v.Display == n);
                if (i != null)
                    cfg.pins.Add(i.path);
            }
            cfg.initialized = true;
            Save();
        }
        if (failed)
            Tell("部分项目无法读取，可按 F5 重试");
    }
    void Tell(string s)
    {
        if (launching && launchingText != null)
            launchingText.BeginAnimation(OpacityProperty, null);
        launching = false;
        if (toast != null)
        {
            toast.BeginAnimation(OpacityProperty, null);
            if (MotionReady && sectionDrag == null && s != notice)
                UiMotion.Enter(toast.Child as FrameworkElement, 0, 5, 135, 0, .45);
        }
        notice = s;
        expiry = DateTime.Now.AddSeconds(4);
        Status();
    }
    bool Itop()
    {
#if QA_ISOLATED
        return false;
#else
        var ps = Process.GetProcessesByName("iEasyDesk");
        foreach (var p in ps)
            p.Dispose();
        return ps.Length > 0;
#endif
    }

    Qiyu(bool startup)
    {
        Title = "栖屿桌面";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        using (var stream = typeof(Qiyu).Assembly.GetManifestResourceStream("Theme.xaml"))
            Resources.MergedDictionaries.Add((ResourceDictionary)System.Windows.Markup.XamlReader.Load(stream));
        PrepareProfile();
        UiMotion.UserEnabled = cfg.animate && !safeMode;
        if (TrialWindow)
        {
            Title = "栖屿桌面  " + BuildNumber + "   ·   独立试用";
            AllowsTransparency = false;
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanMinimize;
            ShowInTaskbar = true;
        }
        if (!safeMode)
            StartBoard();
        Fit();
        Content = root;
        Palette();
        if (!safeMode && !TrialWindow && (cfg.autoDesk || startup) && !preview && !test)
            ShowActivated = false;
        if (preview)
        {
            ShowInTaskbar = true;
            Title = "栖屿桌面 · 交互预览";
            cfg.autoDesk = false;
            cfg.opacity = 60;
            cfg.compact = false;
        }
        if (test)
        {
            ShowActivated = false;
            Left = -20000;
            Top = -20000;
        }
#if QA_ISOLATED
        ShowActivated = false;
        Left = -15000;
        Top = -15000;
#endif
        SourceInitialized += delegate
        {
            hwnd = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(hwnd).AddHook(Hook);
            ConfigureHotkey();
        };
        Loaded += delegate
        {
            if (started)
                return;
            started = true;
            if (!test && !preview && !TrialWindow)
            {
                tray = new Forms.NotifyIcon { Text = "栖屿桌面 · 双击唤起" };
                RefreshTrayIcon();
                tray.Visible = true;
                tray.DoubleClick += delegate
                {
                    Reveal();
                };
                var m = new Forms.ContextMenuStrip();
                tray.ContextMenuStrip = m;
                m.Items.Add("打开栖屿", null, delegate { Reveal(); });
                m.Items.Add("隐藏 / 展开", null, delegate {
                    if (mouseReady)
                        ToggleBlank();
                    else if (!IsVisible || focus)
                        Reveal();
                    else
                        HidePanel();
                });
                m.Items.Add("设置", null, delegate {
                    Reveal();
                    Settings();
                });
                m.Items.Add("备份与恢复", null, delegate { Reveal(); OpenRecovery(); });
                m.Items.Add("恢复原桌面", null, delegate {
                    if (safeMode)
                        Reveal();
                    else
                    {
                        Release();
                        HidePanel();
                    }
                });
                m.Items.Add("退出栖屿", null, delegate { ExitFromMenu(); });
            }
            if (!test && !preview)
            {
                SystemParameters.StaticPropertyChanged += ScreenChange;
                if (!safeMode)
                {
                    Watch();
                    if (cfg.autoDesk && !TrialWindow)
                        EnableDesk(false);
                }
            }
            if (!safeMode && !test && !preview && NeedsGuide(cfg))
                BeginGuide(false);
            else
                LayoutBoard();
            if (test)
            {
                RunTests();
                return;
            }
            if (preview)
            {
                if (Environment.GetCommandLineArgs().Contains("--gesture-preview"))
                    StartGesturePreview();
                return;
            }
            if (startup && !activeDesk && !safeMode)
            {
                HidePanel();
                waitingForShell = cfg.autoDesk;
            }
            else if (!safeMode && !TrialWindow && !startup && !GuideOpen && Itop())
                Tell("检测到 iTop。请先退出 iTop，再开启桌面模式。");
            AnnounceProtection();
#if QA_ISOLATED
            if (tray != null)
                tray.Visible = false;
#endif
            if (activeDesk)
                QueueSettle();
            timer.Interval = TimeSpan.FromMilliseconds(400);
            timer.Tick += Tick;
            timer.Start();
        };
        IsVisibleChanged += delegate
        {
            if (!IsVisible)
                FinishTransition();
            QueueFrost();
        };
        StateChanged += delegate
        {
            if (WindowState == WindowState.Minimized)
                FinishTransition();
            QueueFrost();
            QueueSettle();
        };
        SizeChanged += delegate
        {
            QueueFrost();
        };
        LocationChanged += delegate
        {
            QueueFrost();
        };
        Activated += OnPanelActivated;
        Deactivated += OnPanelDeactivated;
        Deactivated += delegate
        {
            CancelSectionDrag();
            CancelFileDrag();
            if (pan != null)
                FinishPage();
        };
        PreviewKeyDown += Keys;
        PreviewKeyUp += (sender, e) => RefreshDragModifier(e);
        PreviewMouseDown += (sender, e) =>
        {
            // A second press on a just-dismissed Restore button must not open the file behind it.
            if (e.ChangedButton == MouseButton.Left)
            {
                if (!backupOpen && lastPressInRecovery && e.ClickCount > 1)
                {
                    e.Handled = true;
                    return;
                }
                lastPressInRecovery = backupOpen;
            }
            ClearSelection();
        };
        PreviewMouseDown += PanelDown;
        PreviewMouseUp += PanelUp;
        PreviewMouseMove += PanelMove;
        PreviewMouseWheel += delegate
        {
            panelClicks.Reset();
        };
        Closing += delegate
        {
            CancelSectionDrag();
            CancelFileDrag();
            closing = true;
            FinishTransition();
            RemoveFrost();
            StopLaunchWatch();
            ConfigureGesture();
            FlushChanges();
            StopIcons();
            timer.Stop();
            SystemParameters.StaticPropertyChanged -= ScreenChange;
            ConfigureHotkey();
            StopGuard();
            if (tray != null)
            {
                tray.Visible = false;
                tray.ContextMenuStrip.Dispose();
                tray.Icon.Dispose();
                tray.Dispose();
            }
            foreach (var w in watchers)
                w.Dispose();
        };
    }
    void ConfigureHotkey()
    {
#if !QA_ISOLATED
        bool wanted = !safeMode && !trialBuild && !preview && !test && !closing && hwnd != IntPtr.Zero;
        if (!wanted && hot)
        {
            Desk.UnregisterHotKey(hwnd, 17);
            hot = false;
        }
        else if (wanted && !hot)
            hot = Desk.RegisterHotKey(hwnd, 17, 0x4003, 32);
#else
        hot = false;
#endif
    }
    void Fit()
    {
        var r = SystemParameters.WorkArea;
        Left = r.Left + 10;
        Top = r.Top + 10;
        Width = r.Width - 20;
        Height = r.Height - 20;
        if (TrialWindow)
        {
            Width = Math.Min(1260, r.Width - 56);
            Height = Math.Min(800, r.Height - 52);
            Left = r.Left + (r.Width - Width) / 2;
            Top = r.Top + (r.Height - Height) / 2;
        }
    }
    // Explorer chooses the size of the full application icon. The notification area
    // always needs the close-up, even on displays where a small icon is 48 px or larger.
    static System.Drawing.Icon ReadTrayIcon(System.Drawing.Size size)
    {
        using (var stream = typeof(Qiyu).Assembly.GetManifestResourceStream("tray.ico"))
            return new System.Drawing.Icon(stream, size);
    }
    void RefreshTrayIcon()
    {
        if (closing || tray == null)
            return;
        var size = Forms.SystemInformation.SmallIconSize;
        var previous = tray.Icon;
        if (previous != null && trayRequest == size)
            return;
        System.Drawing.Icon next;
        try
        {
            next = ReadTrayIcon(size);
        }
        catch (Exception ex)
        {
            Log("TrayIcon", ex);
            if (previous != null)
                return;
            next = System.Drawing.Icon.ExtractAssociatedIcon(exe) ??
                   (System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone();
        }
        tray.Icon = next;
        trayRequest = size;
        if (previous != null)
            previous.Dispose();
    }
    void ScreenChange(object o, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == "WorkArea" && !closing)
            Dispatcher.BeginInvoke(new Action(delegate {
                if (!closing)
                {
                    Fit();
                    LayoutBoard();
                }
            }));
    }
    IntPtr Hook(IntPtr w, int msg, IntPtr a, IntPtr b, ref bool handled)
    {
        if (msg == 0x0046 || msg == 0x0047)
            KeepWindowPosition(msg, b);
        if (msg == 0x031E || msg == 0x007E || msg == 0x0320)
            Dispatcher.BeginInvoke(new Action(FrostChanged));
        // Let Windows finish applying display or scale changes before reading the new metrics.
        if (tray != null && !closing && (msg == 0x02E0 || msg == 0x007E || msg == 0x001A))
            Dispatcher.BeginInvoke(new Action(RefreshTrayIcon));
        if (msg == 0x020E) // WM_MOUSEHWHEEL, only messages addressed to this window.
            handled = HorizontalWheel(a, b);
        if (msg == 0xFF && mouseReady)
            ReadDesktopClick(b);
        if (msg == 0x1A && mouseReady)
        {
            BlankDesktop.Load(wallpaperClicks);
            BlankDesktop.Load(panelClicks);
        }
        if (msg == 0x312 && a.ToInt32() == 17 && hot)
        {
            handled = true;
            if (IsVisible && IsActive && !focus)
                HidePanel();
            else
            {
                Reveal();
                if (search != null)
                {
                    search.Focus();
                    search.SelectAll();
                }
            }
        }
        return IntPtr.Zero;
    }
    bool onDesktop;

    void Release()
    {
        waitingForShell = false;
        StopGuard();
        cfg.autoDesk = false;
        Save();
        Tell("已恢复原桌面");
    }
    void HidePanel()
    {
        FinishTransition();
        CancelSectionDrag();
        CancelFileDrag();
        waitingForShell = false;
        requestedFront = false;
        StopLaunchWatch();
        panelClicks.Reset();
        wallpaperClicks.Reset();
        if (preview || TrialWindow)
        {
            WindowState = WindowState.Minimized;
            return;
        }
        FlushChanges();
        skip = DateTime.UtcNow.AddSeconds(1);
        Hide();
        onDesktop = true;
        if (mouseReady)
            gestureHidden = true;
    }
    void Reveal()
    {
        FinishTransition();
        waitingForShell = false;
        StopLaunchWatch();
        requestedFront = activeDesk;
        ClearGestureState();
        WindowState = WindowState.Normal;
        Show();
        if (!Activate())
            requestedFront = false;
        if (!GuideOpen && !backupOpen)
            FocusMode(false);
    }
    void SwitchView()
    {
        if (SwitchWithMotion())
            return;
        FinishTransition();
        cfg.compact = !cfg.compact;
        Save();
        FocusMode(false);
    }
    void FocusMode(bool f)
    {
        FinishTransition();
        bool returning = setup || query != "" || allItems;
        ClearGestureState();
        allItems = managing = false;
        focus = f;
        setup = false;
        detail = query = "";
        LayoutBoard();
        if (returning && !focus)
            BoardEntrance();
    }
    void Keys(object o, KeyEventArgs e)
    {
        if (backupOpen)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                CloseRecovery();
            }
            return;
        }
        if (GuideOpen)
        {
            GuideKeys(e);
            return;
        }
        if (dragItem != null)
        {
            if (e.Key == Key.Escape)
                CancelFileDrag();
            e.Handled = true;
            return;
        }
        if (pan != null)
        {
            FinishPage();
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                return;
            }
        }
        if (sectionDrag != null)
        {
            if (e.Key == Key.Escape)
                CancelSectionDrag();
            else
                RefreshDragModifier(e);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control &&
            !(Keyboard.FocusedElement is TextBox) && !focus &&
            (CanUndoAssignment || (query == "" && detail == "" && !allItems)))
            UndoLayout();
        else if (e.Key == Key.Escape)
        {
            if (detail != "" && !setup && query == "")
                ReturnFromSection();
            else if (focus || setup || allItems || query != "" || transition != null)
                FocusMode(false);
            else
                HidePanel();
        }
        else if (e.Key == Key.F6)
            SwitchView();
        else if (e.Key == Key.F8)
            ShowFocus();
        else if (e.Key == Key.F5)
        {
            RefreshIcons();
            Scan();
            LayoutBoard();
            Tell("已刷新桌面");
        }
        else if (e.Key == Key.OemComma && Keyboard.Modifiers == ModifierKeys.Control)
        {
            Settings();
        }
        else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            FocusMode(false);
            search.Focus();
            search.SelectAll();
        }
        else if (e.Key == Key.Enter && search != null && search.IsKeyboardFocused && query != "")
        {
            var i = Matches().FirstOrDefault();
            if (i != null)
                Open(i);
        }
        else
            return;
        e.Handled = true;
    }

    List<Item> Matches()
    {
        var words = query.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        return items
            .Where(i => (detail == "" || detail == i.group) &&
                        words.All(w => (i.name + " " + i.group + " " + i.initials)
                                           .IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0))
            .OrderByDescending(i => i.Display.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }
    Border dock;
    void Draw()
    {
        if (GuideOpen || backupOpen)
            return;
        FinishTransition();
        ClearSectionViews();
        QueueFrost();
        ClearSelection();
        if (focus)
            return;
        if (dock != null)
            root.Children.Remove(dock);
        body.Children.Clear();
        body.RowDefinitions.Clear();
        body.ColumnDefinitions.Clear();
        Grid.SetRowSpan(body, 1);
        // The management card has a dedicated notification row where the dock normally sits.
        if (toast != null)
        {
            Grid.SetRow(toast, managing ? 2 : 1);
            toast.VerticalAlignment = managing ? VerticalAlignment.Center : VerticalAlignment.Bottom;
        }
        if (setup)
        {
            if (managing)
                SectionManager();
            else
                Options();
            return;
        }
        var screens = ActiveBoards();
        if (!screens.Contains(board))
            board = screens.Count > 0 ? screens[0] : 0;
        if (query != "" || detail != "" || allItems)
            Put(body, Section(detail, Matches(), true), 0);
        else if (screens.Count > 0)
            DisplaySections();
        var bar = Row();
        if (screens.Count > 1)
        {
            int current = screens.IndexOf(board);
            bar.Children.Add(Btn("\uE76B", delegate {
                board = screens[(current + screens.Count - 1) % screens.Count];
                FocusMode(false);
                BoardEntrance(-1);
            }, "上一屏", true));
            bar.Children.Add(T((current + 1) + " / " + screens.Count, 13));
            bar.Children.Add(Btn("\uE76C", delegate {
                board = screens[(current + 1) % screens.Count];
                FocusMode(false);
                BoardEntrance(1);
            }, "下一屏", true));
        }
        if (cfg.sections.Any(s => s.removed))
        {
            bar.Children.Add(Btn("\uE80A", ViewAllItems, "全部项目（含已删除分类栏中的文件）", true));
            if (screens.Count == 0)
                bar.Children.Add(Btn("＋ 分类栏", ManageSections, "新建或恢复分类栏"));
            bar.Children.Add(VRule());
        }
        bar.Children.Add(T("  常用  ", 13, accent, true));
        bar.Children.Add(VRule());
        foreach (var path in cfg.pins)
        {
            var i = items.FirstOrDefault(v => PathEqual(v.path, path));
            if (i != null)
                bar.Children.Add(Tile(i, true));
        }
        bar.Children.Add(VRule());
        bar.Children.Add(DockFolder());
        dock = Chrome(bar, 5, 19);
        dock.Margin = new Thickness(0, 5, 0, 5);
        dock.HorizontalAlignment = HorizontalAlignment.Center;
        Accept(dock, null);
        Put(root, dock, 2);
    }
    void Pin(Item i, bool add)
    {
        var oldPins = DockPositions();
        cfg.pins.RemoveAll(p => !items.Any(v => PathEqual(v.path, p)));
        if (add && !cfg.pins.Contains(i.path, StringComparer.OrdinalIgnoreCase))
        {
            if (cfg.pins.Count >= 10)
            {
                Tell("常用栏已满，右键可取消固定");
                return;
            }
            cfg.pins.Add(i.path);
        }
        else if (!add)
            cfg.pins.RemoveAll(pinPath => PathEqual(pinPath, i.path));
        Save();
        Draw();
        ShiftPins(oldPins);
    }
    void Move(Item i, string group, int page = -1)
    {
        var rule = cfg.rules.FirstOrDefault(r => PathEqual(r.path, i.path));
        string old = rule == null ? null : rule.group;
        if (old == group)
            return;
        var step = new LayoutSnapshot { movedPath = i.path, previousGroup = old };
        if (group != null && page >= 0)
        {
            step.destination = group;
            step.previousPage = pages.ContainsKey(group) ? pages[group] : -1;
            pages[group] = page;
        }
        PutHistory(step);
        SetAssignment(i.path, group);
        i.group = group ?? i.auto;
        Save();
        Draw();
        FileArrival(i);
        if (!pendingSave)
        {
            undoNotice = (group == null ? "已恢复自动分类" : "已归入「" + i.group + "」") + UndoSuffix;
            Tell(undoNotice);
        }
    }
    bool ShouldLaunch(bool small, int count)
    {
        return (small || cfg.single) ? count == 1 : count == 2;
    }
    Border Tile(Item i, bool small, bool wide = false)
    {
        var a = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        double sz = small ? 31 : wide ? 32 : Height < 700 ? 28 : Height > 900 ? 40 : 34;
        a.Children.Add(FileIcon(i, sz));
        if (!small && !wide)
        {
            var label = T(i.Display, Height < 700 ? 12 : 12.5);
            label.HorizontalAlignment = HorizontalAlignment.Stretch;
            label.TextAlignment = TextAlignment.Center;
            label.Margin = new Thickness(4, 6, 4, 0);
            if (Height >= 770)
            {
                label.TextWrapping = TextWrapping.Wrap;
                label.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
                label.LineHeight = cfg.light ? 17.6 : 17;
                label.MaxHeight = 36;
                label.Height = 36;
            }
            a.Children.Add(Readable(label));
        }
        var b = new ActionTile { Entry = i,
                                 Artwork = (FrameworkElement)a.Children[0],
                                 activeColor = accent,
                                 Child = a,
                                 CornerRadius = new CornerRadius(12),
                                 Background = Brushes.Transparent,
                                 Cursor = Cursors.Hand,
                                 ToolTip = i.name + "\n" + i.group + "  ·  " + i.time.ToString("yyyy/MM/dd") +
                                           "\n" + i.path };
        if (!wide && !small)
        {
            // Keep the space between file tiles free for the desktop gesture.
            b.Margin = new Thickness(5, 2, 5, 2);
            b.VerticalAlignment = VerticalAlignment.Center;
            b.Padding = new Thickness(1, 2, 1, 2);
        }
        if (wide)
        {
            var row = new DockPanel { Margin = new Thickness(10, 4, 10, 4) };
            b.Child = null;
            a.Margin = new Thickness(0, 0, 12, 0);
            Add(row, a, Dock.Left);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(Readable(T(i.Display, 13, null, true)));
            var info = Readable(T(i.group + "   ·   " + i.time.ToString("yyyy.MM.dd"), 11.5, muted));
            if (cfg.light)
                info.Margin = new Thickness(0, 2, 0, 0);
            text.Children.Add(info);
            row.Children.Add(text);
            b.Child = null;
            b.Child = row;
        }
        if (small)
        {
            b.Width = Width < 970 ? 39 : Width < 1100 ? 44 : 50;
            b.Height = Height < 680 ? 39 : 50;
            b.PrepareQuick();
            QuickHover(b);
        }
        ToolTipService.SetInitialShowDelay(b, small ? 430 : 320);
        if (small)
            b.ToolTip = i.Display;
        else
        {
            b.MouseEnter += delegate
            {
                UiMotion.Hover(b, hover);
            };
            b.MouseLeave += delegate
            {
                UiMotion.Leave(b);
            };
        }
        b.MouseRightButtonUp += (s, e) =>
        {
            e.Handled = true;
            Menu(i, b);
        };
        Point p = new Point();
        bool down = false;
        int count = 0;
        b.MouseLeftButtonDown += (s, e) =>
        {
            p = e.GetPosition(this);
            BeginTilePress(b);
            down = true;
            count = e.ClickCount;
            b.CaptureMouse();
            e.Handled = true;
        };
        b.MouseMove += (s, e) =>
        {
            if (down && e.LeftButton == MouseButtonState.Pressed && (p - e.GetPosition(this)).Length > 7)
            {
                down = false;
                EndTilePress(b, false, false);
                b.ReleaseMouseCapture();
                DragFile(b);
            }
        };
        b.LostMouseCapture += delegate
        {
            if (down)
                EndTilePress(b, false, false);
            down = false;
        };
        b.MouseLeftButtonUp += (s, e) =>
        {
            bool ok = down && new Rect(b.RenderSize).Contains(e.GetPosition(b));
            down = false;
            if (b.IsMouseCaptured)
                b.ReleaseMouseCapture();
            EndTilePress(b, ok, !small && !cfg.single);
            if (ok && ShouldLaunch(small, count))
                Open(i, b);
            e.Handled = true;
        };
        return b;
    }

    void Settings()
    {
        if (safeMode)
            return;
        if (backupOpen)
            backupOpen = false;
        if (GuideOpen)
        {
            if (guideReview)
                FinishGuide();
            else
                GuideHint("请先完成三步引导并选择模式，再打开设置。");
            return;
        }
        ClearTrialTip();
        enteringPreferences = true;
        if (!managing)
            preferencesOffset = 0;
        ClearGestureState();
        allItems = managing = false;
        focus = false;
        setup = true;
        detail = query = "";
        LayoutBoard();
    }
    bool Startup()
    {
        if (test || preview || trialBuild)
            return false;
        using (var k = Registry.CurrentUser.OpenSubKey(
                   @"Software\Microsoft\Windows\CurrentVersion\Run")) return k != null &&
            k.GetValue("QiyuDesk") as string == "\"" + exe + "\" --startup";
    }
    void ToggleStartup()
    {
        if (preview || test || trialBuild || safeMode)
            return;
        try
        {
            bool enabled = Startup();
            using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
            {
                if (enabled)
                    k.DeleteValue("QiyuDesk", false);
                else
                    k.SetValue("QiyuDesk", "\"" + exe + "\" --startup");
            }
        }
        catch (Exception e)
        {
            Tell(e.Message);
        }
        Draw();
    }
}

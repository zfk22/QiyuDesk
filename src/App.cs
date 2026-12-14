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
[assembly:System.Reflection.AssemblyTitle("栖屿桌面")]
[assembly:System.Reflection.AssemblyVersion("1.4.0.0")]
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
    public List<Rule> rules = new List<Rule>();
    public bool compact = true, showCodex = true, doubleBlank = true;
    public bool autoDesk, light, single, initialized;
    public int opacity = 86, frost = 92;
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
#if QA_ISOLATED
            dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "qa-config");
            session +=
                "QA" +
                Path.GetFileName(Path.GetDirectoryName(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'))) +
                "_" + new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory).Name;
#endif
            if (args.Length == 4 && args[0] == "--guard")
            {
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
            bool created;
            wake = new EventWaitHandle(false, EventResetMode.AutoReset, session, out created);
            if (!created)
            {
                if (!args.Contains("--startup"))
                    wake.Set();
                return;
            }
            var app = new Application();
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
                Log("UI", error.Exception);
            };
            app.Run(new Qiyu(args.Contains("--startup")));
        }
        catch (Exception e)
        {
            Environment.ExitCode = 1;
            if (test)
                File.WriteAllText("error.log", e.ToString());
            else if (!args.Contains("--guard"))
            {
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
                        var r = cfg.rules.FirstOrDefault(q => PathEqual(q.path, i.path));
                        i.group = r == null || !Groups().Contains(r.group) ? i.auto : r.group;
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
    List<string> Groups()
    {
        return basics.Concat(cfg.custom).ToList();
    }

    void Tell(string s)
    {
        launching = false;
        if (toast != null)
            toast.BeginAnimation(OpacityProperty, null);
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
        LoadConfig();
        StartIcons();
        Scan();
        Fit();
        Content = root;
        Palette();
        if (cfg.autoDesk && !preview && !test)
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
#if QA_ISOLATED
            hot = false;
#else
            hot = !preview && !test && Desk.RegisterHotKey(hwnd, 17, 0x4003, 32);
#endif
        };
        Loaded += delegate
        {
            if (started)
                return;
            started = true;
            if (!test && !preview)
            {
                tray = new Forms.NotifyIcon { Icon = System.Drawing.Icon.ExtractAssociatedIcon(exe),
                                              Text = "栖屿桌面 · 双击唤起", Visible = true };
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
                m.Items.Add("恢复原桌面", null, delegate {
                    Release();
                    HidePanel();
                });
                m.Items.Add("退出栖屿", null, delegate { Close(); });
                Watch();
                SystemParameters.StaticPropertyChanged += ScreenChange;
                if (cfg.autoDesk)
                    EnableDesk(false);
            }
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
            if (startup && !activeDesk)
            {
                HidePanel();
                waitingForShell = cfg.autoDesk;
            }
            else if (Itop() && !startup)
                Welcome();
#if QA_ISOLATED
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
            QueueFrost();
        };
        StateChanged += delegate
        {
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
        PreviewKeyDown += Keys;
        PreviewMouseDown += delegate
        {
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
            closing = true;
            RemoveFrost();
            StopLaunchWatch();
            ConfigureGesture();
            FlushChanges();
            StopIcons();
            timer.Stop();
            SystemParameters.StaticPropertyChanged -= ScreenChange;
            if (hot)
                Desk.UnregisterHotKey(hwnd, 17);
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
    void Fit()
    {
        var r = SystemParameters.WorkArea;
        Left = r.Left + 10;
        Top = r.Top + 10;
        Width = r.Width - 20;
        Height = r.Height - 20;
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
        if (msg == 0xFF && mouseReady)
            ReadDesktopClick(b);
        if (msg == 0x1A && mouseReady)
        {
            BlankDesktop.Load(wallpaperClicks);
            BlankDesktop.Load(panelClicks);
        }
        if (msg == 0x312 && a.ToInt32() == 17)
        {
            handled = true;
            if (IsVisible && IsActive && !focus)
                HidePanel();
            else
            {
                Reveal();
                search.Focus();
                search.SelectAll();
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
        waitingForShell = false;
        requestedFront = false;
        StopLaunchWatch();
        panelClicks.Reset();
        wallpaperClicks.Reset();
        if (preview)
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
        waitingForShell = false;
        StopLaunchWatch();
        requestedFront = activeDesk;
        ClearGestureState();
        WindowState = WindowState.Normal;
        Show();
        if (!Activate())
            requestedFront = false;
        FocusMode(false);
    }
    void SwitchView()
    {
        cfg.compact = !cfg.compact;
        Save();
        FocusMode(false);
    }
    void FocusMode(bool f)
    {
        ClearGestureState();
        focus = f;
        setup = false;
        detail = query = "";
        LayoutBoard();
    }
    void Keys(object o, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (focus || setup || detail != "" || query != "")
                FocusMode(false);
            else
                HidePanel();
        }
        else if (e.Key == Key.F6)
            SwitchView();
        else if (e.Key == Key.F8)
            FocusMode(!focus);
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
        if (setup)
        {
            Options();
            return;
        }
        var groups = Groups();
        if (board * 6 >= groups.Count)
            board = 0;
        if (query != "" || detail != "")
            Put(body, Section(detail, Matches(), true), 0);
        else if (cfg.compact)
        {
            var strip = new UniformGrid { Columns = 6, Rows = 1, Height = 86,
                                          VerticalAlignment = VerticalAlignment.Bottom };
            foreach (var g in groups.Skip(board * 6).Take(6))
            {
                int id = groups.IndexOf(g);
                var count = items.Count(i => i.group == g);
                var row = Row();
                row.HorizontalAlignment = HorizontalAlignment.Center;
                var color = GroupColor(id);
                row.Children.Add(GroupIcon(id));
                var text = new StackPanel { Margin = new Thickness(10, 0, 0, 0),
                                            MaxWidth = Math.Max(56, Width * .11 - 32) };
                text.Children.Add(Readable(T(g, Width > 1200 ? 14 : 12, ink, true)));
                text.Children.Add(Readable(T(count + " 项", 12, muted)));
                row.Children.Add(text);
                var tile = Card(row, 0, 16);
                tile.mark = id;
                tile.Margin = new Thickness(5, 7, 5, 7);
                tile.Cursor = Cursors.Hand;
                tile.ToolTip = g + " · 单击展开";
                tile.MouseEnter += delegate
                {
                    tile.BorderBrush = color;
                };
                tile.MouseLeave += delegate
                {
                    tile.BorderBrush = edge;
                };
                Tap(tile, delegate {
                    detail = g;
                    Draw();
                });
                Accept(tile, g);
                strip.Children.Add(tile);
            }
            Put(body, strip, 0);
        }
        else
        {
            Rows(body, 0, 0);
            for (int j = 0; j < 3; j++)
                body.ColumnDefinitions.Add(new ColumnDefinition());
            int k = 0;
            foreach (var g in groups.Skip(board * 6).Take(6))
            {
                Put(body, Section(g, items.Where(i => i.group == g).ToList(), false), k / 3, k % 3);
                k++;
            }
            if (k < 6)
            {
                var add = Card(Btn("＋   新建分区", Settings), 18);
                add.Margin = new Thickness(7);
                Put(body, add, k / 3, k % 3);
            }
        }
        var bar = Row();
        if (groups.Count > 6)
        {
            bar.Children.Add(Btn("\uE76B", delegate {
                board = board == 0 ? (groups.Count - 1) / 6 : board - 1;
                FocusMode(false);
            }, "上一屏", true));
            bar.Children.Add(T((board + 1) + " / " + ((groups.Count + 5) / 6), 13));
            bar.Children.Add(Btn("\uE76C", delegate {
                board = (board + 1) % ((groups.Count + 5) / 6);
                FocusMode(false);
            }, "下一屏", true));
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
    void Accept(Border b, string g)
    {
        b.AllowDrop = true;
        b.DragOver += (s, e) =>
        {
            e.Effects = dragItem != null ? DragDropEffects.Link : DragDropEffects.None;
            if (e.Effects != DragDropEffects.None)
                b.BorderBrush = accent;
            e.Handled = true;
        };
        b.DragLeave += delegate
        {
            b.BorderBrush = edge;
        };
        b.Drop += (s, e) =>
        {
            b.BorderBrush = edge;
            var i = GetDrop(e);
            if (i != null)
            {
                if (g == null)
                    Pin(i, true);
                else
                    Move(i, g);
            }
            e.Handled = true;
        };
    }
    void Pin(Item i, bool add)
    {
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
    }
    void Move(Item i, string group)
    {
        cfg.rules.RemoveAll(r => PathEqual(r.path, i.path));
        if (group != null)
            cfg.rules.Add(new Rule { path = i.path, group = group });
        i.group = group ?? i.auto;
        Save();
        Draw();
        Tell("已归入「" + i.group + "」 · 文件位置未改变");
    }
    void Open(Item i, Border source = null)
    {
        if (!CanLaunch(i.path, DateTime.UtcNow))
            return;
        if (activeDesk)
        {
            requestedFront = false;
            SettlePanel();
        }
        if (activeDesk && cfg.compact && detail != "")
            FocusMode(false);
        ShowLaunch(i, source);
        // Let the press and launch indication reach the compositor before ShellExecute.
        Dispatcher.BeginInvoke(
            DispatcherPriority.Background, new Action(delegate {
                if (closing)
                    return;
                try
                {
                    HandOff(delegate {
                        RunShell(new ProcessStartInfo(
                            i.path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(i.path) });
                    });
                    if (!activeDesk)
                        HidePanel();
                }
                catch (Exception e)
                {
                    recentOpen = "";
                    launching = false;
                    expiry = DateTime.MinValue;
                    Status();
                    MessageBox.Show(this, e.Message, "无法打开 " + i.Display);
                }
            }));
    }
    void Menu(Item i, Border b)
    {
        var m = new ContextMenu { FontSize = 14, Padding = new Thickness(4) };
        Action<ItemsControl, string, Action> add = (parent, label, action) =>
        {
            var mi = new MenuItem { Header = label, Padding = new Thickness(9, 5, 12, 5) };
            mi.Click += delegate
            {
                action();
            };
            parent.Items.Add(mi);
        };
        add(m, "打开", delegate { Open(i, b); });
        bool pin = cfg.pins.Contains(i.path, StringComparer.OrdinalIgnoreCase);
        add(m, pin ? "取消固定" : "固定到常用栏", delegate { Pin(i, !pin); });
        var sub = new MenuItem { Header = "归入分区" };
        m.Items.Add(sub);
        foreach (var g in Groups())
            add(sub, (g == i.group ? "✓  " : "    ") + g, delegate { Move(i, g); });
        add(m, "恢复自动分类", delegate { Move(i, null); });
        add(m, "打开所在位置", delegate { Explore(i.path, true); });
        add(m, "复制完整路径", delegate {
            try
            {
                Clipboard.SetText(i.path);
                Tell("已复制路径");
            }
            catch
            {
                Tell("剪贴板忙，请重试");
            }
        });
        m.PlacementTarget = b;
        m.Placement = PlacementMode.MousePoint;
        m.IsOpen = true;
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
            Readable(label);
            label.HorizontalAlignment = HorizontalAlignment.Stretch;
            label.TextAlignment = TextAlignment.Center;
            label.Margin = new Thickness(4, 6, 4, 0);
            if (Height >= 770)
            {
                label.TextWrapping = TextWrapping.Wrap;
                label.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
                label.LineHeight = 17;
                label.MaxHeight = 36;
                label.Height = 36;
            }
            a.Children.Add(label);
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
            text.Children.Add(Readable(T(i.group + "   ·   " + i.time.ToString("yyyy.MM.dd"), 11.5, muted)));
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
            b.AllowDrop = true;
            b.Drop += (s, e) =>
            {
                var from = GetDrop(e);
                if (from == null || PathEqual(from.path, i.path))
                    return;
                if (!cfg.pins.Contains(from.path) && cfg.pins.Count >= 10)
                {
                    Tell("常用栏已满");
                    e.Handled = true;
                    return;
                }
                cfg.pins.RemoveAll(pinPath => PathEqual(pinPath, from.path));
                int idx = cfg.pins.FindIndex(pinPath => PathEqual(pinPath, i.path));
                if (idx < 0)
                    return;
                cfg.pins.Insert(idx, from.path);
                e.Handled = true;
                if (dock != null)
                    dock.BorderBrush = edge;
                Save();
                Draw();
            };
        }
        ToolTipService.SetInitialShowDelay(b, small ? 430 : 320);
        if (small)
            b.ToolTip = i.Display;
        else
        {
            b.MouseEnter += delegate
            {
                b.Background = hover;
            };
            b.MouseLeave += delegate
            {
                b.Background = Brushes.Transparent;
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
                locked = true;
                try
                {
                    dragItem = i;
                    DragDrop.DoDragDrop(b, i.Display, DragDropEffects.Link);
                }
                catch (Exception err)
                {
                    Log("Drag", err);
                }
                finally
                {
                    dragItem = null;
                    locked = false;
                }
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

    void Welcome()
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(T("栖屿桌面", 25, ink, true));
        var note = T("已为你整理 " + items.Count + " 个桌面项目。文件都留在原位。", 15, accent);
        note.Margin = new Thickness(0, 12, 0, 10);
        stack.Children.Add(note);
        var guide = T("检测到 iTop 正在运行，当前仅预览分区。\n想让壁纸露出来，请先从托盘退出 " +
                          "iTop，再点右上角齿轮，启用桌面模式。Wallpaper Engine 可以一直开着。",
                      14, muted);
        guide.TextWrapping = TextWrapping.Wrap;
        guide.LineHeight = 25;
        stack.Children.Add(guide);
        var actions = Row();
        actions.Margin = new Thickness(0, 16, 0, 0);
        actions.Children.Add(Btn("先看分区  →", delegate {
            cfg.compact = false;
            FocusMode(false);
        }));
        actions.Children.Add(Btn("紧凑视图", delegate {
            cfg.compact = true;
            FocusMode(false);
        }));
        actions.Children.Add(Btn("打开设置", Settings));
        stack.Children.Add(actions);
        var shell = Card(stack, 28);
        shell.MaxWidth = 480;
        shell.VerticalAlignment = VerticalAlignment.Center;
        Put(body, shell, 0);
    }
    void Settings()
    {
        ClearGestureState();
        focus = false;
        setup = true;
        detail = query = "";
        LayoutBoard();
    }
    bool Startup()
    {
        if (test || preview)
            return false;
        using (var k = Registry.CurrentUser.OpenSubKey(
                   @"Software\Microsoft\Windows\CurrentVersion\Run")) return k != null &&
            k.GetValue("QiyuDesk") as string == "\"" + exe + "\" --startup";
    }
    void ToggleStartup()
    {
        if (preview || test)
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

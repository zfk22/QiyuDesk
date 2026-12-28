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
partial class Qiyu
{
    readonly List<string> results = new List<string>();
    void Check(string name, bool ok)
    {
        if (!ok)
            throw new InvalidOperationException(name + " failed");
        results.Add("PASS " + name);
    }
    void Shot(string name)
    {
        root.UpdateLayout();
        var v = new RenderTargetBitmap((int)Width, (int)Height, 96, 96, PixelFormats.Pbgra32);
        v.Render(this);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(v));
        using (var f = File.Create(name + ".png")) enc.Save(f);
    }
    void Pump(int ms)
    {
        var frame = new DispatcherFrame();
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += delegate
        {
            t.Stop();
            frame.Continue = false;
        };
        t.Start();
        Dispatcher.PushFrame(frame);
    }
    void Ready()
    {
        var sw = Stopwatch.StartNew();
        while (waiting.Count > 0 && sw.ElapsedMilliseconds < 12000)
            Pump(35);
        root.UpdateLayout();
    }
    void GestureChecks()
    {
        var seq = new BlankClick { Interval = 500, LimitX = 3, LimitY = 3, DragX = 5, DragY = 5 };
        seq.Down(22, 40, 100);
        Check("one click is inert", !seq.Up(22, 40, 110));
        seq.Down(24, 41, 220);
        Check("nearby double click accepted", seq.Up(24, 41, 235));
        seq.Down(24, 41, 248);
        Check("third click does not flip back", !seq.Up(24, 41, 262));
        seq.Down(24, 41, 813);
        Check("slow clicks ignored", !seq.Up(24, 41, 840));
        seq.Down(65, 90, 896);
        Check("distant clicks ignored", !seq.Up(65, 90, 911));
        seq.Down(65, 90, 1000);
        seq.Move(90, 100);
        Check("drag out and back ignored", !seq.Up(65, 90, 1020));
        seq.Down(65, 90, 1450);
        Check("long press ignored", !seq.Up(65, 90, 2050));
        seq.Down(1, 1, uint.MaxValue - 90);
        seq.Up(1, 1, uint.MaxValue - 80);
        seq.Down(1, 1, 30);
        Check("timestamp wrap safe", seq.Up(1, 1, 50));
        int pairs = 0;
        for (uint i = 0; i < 1000; i++)
        {
            uint at = 2000 + i * 600;
            seq.Down(20, 20, at);
            if (seq.Up(20, 20, at + 40))
                pairs++;
            seq.Down(20, 21, at + 120);
            if (seq.Up(20, 21, at + 150))
                pairs++;
        }
        Check("1000 double clicks produce 1000 toggles", pairs == 1000);
        Func<FrameworkElement, Point> center = x =>
            x.TranslatePoint(new Point(x.ActualWidth * .5, x.ActualHeight * .5), this);
        Check("background accepted", EmptyPanelPoint(new Point(3, 10)));
        Check("search excluded", !EmptyPanelPoint(center(search)));
        Check("slider excluded", quickSlider == null || !EmptyPanelPoint(center(quickSlider)));
        Check("Codex excluded", codexButton == null || !EmptyPanelPoint(center(codexButton)));
        Check("dock excluded", !EmptyPanelPoint(center(dock)));
        var card = body.Children.OfType<GlassBorder>().First();
        var cells = ((DockPanel)card.Child).Children.OfType<UniformGrid>().First();
        var tile = cells.Children.OfType<Border>().First();
        Check("file excluded", !EmptyPanelPoint(center(tile)));
        Check("inter-tile gap recognized",
              EmptyPanelPoint(cells.TranslatePoint(new Point(1, cells.ActualHeight * .50), this)));
        var which = basics[0];
        pages[which] = 1;
        Draw();
        root.UpdateLayout();
        var savedBody = body;
        for (int k = 0; k < 12; k++)
        {
            ToggleBlank();
            WaitMotion();
            onDesktop = false;
            if (!gestureHidden || IsVisible || ShouldShowOnReturn(true))
                throw new InvalidOperationException("unwanted reopen");
            ToggleBlank();
            WaitMotion();
            if (gestureHidden || !IsVisible || body != savedBody || pages[which] != 1)
                throw new InvalidOperationException("state lost");
        }
        Check("hidden stays hidden across returns, 12 hide/show cycles preserve pages",
              pages[which] == 1 && body == savedBody);
        pages[which] = 0;
        Draw();
        root.UpdateLayout();
        cfg.doubleBlank = false;
        Save();
        Check("opt-out persists", !ReadConfig(file).doubleBlank);
        cfg.doubleBlank = true;
        Save();
        Check("gesture enabled after save", ReadConfig(file).doubleBlank);
    }
    void FeedbackChecks()
    {
        Ready();
        Pump(75);
        var card = body.Children.OfType<GlassBorder>().First();
        var cells = ((DockPanel)card.Child).Children.OfType<UniformGrid>().First();
        var tile = cells.Children.OfType<ActionTile>().First();
        var allPins = ((StackPanel)dock.Child).Children.OfType<ActionTile>().ToArray();
        var pin = allPins.FirstOrDefault(x => x.Entry != null);
        Check("dock folder has feedback", allPins.Last().quick && allPins.Last().Artwork != null);
        Check("dock pins have full hit height", allPins.All(z => z.quick && z.ActualHeight >= 38));
        BeginTilePress(tile);
        Pump(98);
        Check("press scale and highlight",
              tile.pressed && (!UiMotion.Enabled || GetScale(tile.Artwork).ScaleX < .97));
        EndTilePress(tile, true, true);
        Pump(105);
        Check("single selection without launch", tile.selected && tile.Flash == 0 && !tile.pressed);
        SnapshotOnColor("selection");
        ClearSelection();
        BeginTilePress(tile);
        EndTilePress(tile, false, false);
        Pump(135);
        Check("drag cancel resets selection", !tile.selected && !tile.pressed && tile.Flash == 0);
        ShowLaunch(tile.Entry, tile);
        Pump(100);
        Check("launch highlight and text",
              tile.Flash > .65 && ((launchingText != null && launchingText.IsVisible &&
                                    launchingText.Text.Contains(tile.Entry.Display) &&
                                    toast.Visibility == Visibility.Collapsed) ||
                                   (launchingText == null && toast.IsVisible &&
                                    ((TextBlock)toast.Child).Text.Contains(tile.Entry.Display))));
        SnapshotOnColor("launch");
        if (pin != null)
        {
            BeginTilePress(pin);
            Pump(100);
            Check("dock compresses on press",
                  pin.pressed && (!UiMotion.Enabled || GetScale(pin.Artwork).ScaleX < .91));
            SnapshotOnColor("dockdown");
            EndTilePress(pin, true, false);
            ShowLaunch(pin.Entry, pin);
            Pump(112);
            Check("dock rebounds with launch marker",
                  !pin.pressed && !pin.selected && pin.Flash > .5 &&
                      (!UiMotion.Enabled || pin.lift.Y < -.15));
            SnapshotOnColor("dockup");
            Pump(1500);
            Status();
            Check("dock marker clears", pin.Flash < .01 && !launching &&
                                            toast.Visibility == Visibility.Collapsed &&
                                            Math.Abs(pin.lift.Y) < .1);
        }
        Tell("已归入分区");
        Check("normal message survives earlier fade",
              toast.Opacity > .98 && toast.Visibility == Visibility.Visible);
        expiry = DateTime.MinValue;
        Status();
        var now = DateTime.UtcNow;
        Check("suppress duplicate launches, keep other items",
              CanLaunch("test-a", now) && !CanLaunch("TEST-A", now.AddMilliseconds(180)) &&
                  CanLaunch("test-b", now.AddMilliseconds(190)) && CanLaunch("test-b", now.AddMilliseconds(905)));
        Check("single and double click routes", ShouldLaunch(true, 1) && !ShouldLaunch(true, 2) &&
                                                    !ShouldLaunch(false, 1) && ShouldLaunch(false, 2));
        cfg.single = true;
        Check("single click option filters second click", ShouldLaunch(false, 1) && !ShouldLaunch(false, 2));
        cfg.single = false;
    }
    [DllImport("user32.dll", EntryPoint = "SetWindowPos")]
    static extern bool PlaceFixture(IntPtr w, IntPtr after, int x, int y, int width, int height, uint flags);
    void LayerChecks()
    {
#if !QA_ISOLATED
        // A real desktop may already have a live Qiyu instance maintaining
        // the bottom slot. Give this test its own offscreen shell boundary.
        var host = new Window { Left = -22700,
                                Top = -21000,
                                Width = 530,
                                Height = 420,
                                ShowInTaskbar = false,
                                ShowActivated = false,
                                ResizeMode = ResizeMode.NoResize,
                                WindowStyle = WindowStyle.None };
        var fixture = new Window { Left = -21000,
                                   Top = -20000,
                                   Width = 280,
                                   Height = 390,
                                   ShowInTaskbar = false,
                                   ShowActivated = false,
                                   ResizeMode = ResizeMode.NoResize,
                                   WindowStyle = WindowStyle.None };
        const uint flags = 0x0213;
        var oldForeground = Desk.GetForegroundWindow();
        try
        {
            host.Show();
            IntPtr list = new WindowInteropHelper(host).Handle;
            fixture.Show();
            IntPtr login = new WindowInteropHelper(fixture).Handle;
            Check("test host below popup",
                  PlaceFixture(list, login, 0, 0, 0, 0, flags) && Desk.Ahead(login, list));
            watched = list;
            activeDesk = true;
            requestedFront = true;
            Check("offscreen window simulates covered login",
                  PlaceFixture(hwnd, IntPtr.Zero, 0, 0, 0, 0, flags) && Desk.Ahead(hwnd, login));
            HandOff(delegate { Check("panel yields before shell launch", Desk.Ahead(login, hwnd)); });
            Check("panel stays below after handoff",
                  Desk.Ahead(login, hwnd) && !requestedFront && !Desk.IsTopmost(hwnd));
            Check("place simulated delayed popup",
                  PlaceFixture(login, hwnd, 0, 0, 0, 0, flags) && Desk.Ahead(hwnd, login));
            Pump(265);
            Check("delayed login restored above panel",
                  Desk.Ahead(login, hwnd) && Desk.IsAtDesktop(hwnd, list, FrostHandle));
            StopLaunchWatch();
            for (int i = 0; i < 25; i++)
            {
                PlaceFixture(hwnd, IntPtr.Zero, 0, 0, 0, 0, flags);
                if (!Desk.Ahead(login, hwnd))
                    throw new InvalidOperationException("unsolicited raise " + i);
            }
            Check("25 unsolicited raises blocked", Desk.Ahead(login, hwnd));
            fixture.Hide();
            Pump(30);
            fixture.Show();
            PlaceFixture(login, hwnd, 0, 0, 0, 0, flags);
            Check("reuse popup under panel", Desk.Ahead(hwnd, login));
            MonitorLayer();
            Check("reused and late popup above panel", Desk.Ahead(login, hwnd));
            ToggleBlank();
            WaitMotion();
            Check("glass hides with panel", gestureHidden && !IsVisible && (frost == null || !frost.Visible));
            ToggleBlank();
            WaitMotion();
            Pump(95);
            Check("reopen below application", IsVisible && !gestureHidden && Desk.Ahead(login, hwnd) &&
                                                  Desk.IsAtDesktop(hwnd, list, FrostHandle));
            Check("explicit request can show panel", RaiseForTest(login));
            HandOff(delegate {});
            Pump(50);
            Check("resume normal stacking after explicit summon",
                  Desk.Ahead(login, hwnd) && !Desk.IsTopmost(hwnd));
            Check("fixture did not take focus",
                  Desk.GetForegroundWindow() != login && Desk.GetForegroundWindow() != hwnd);
            results.Add("Foreground unchanged during checks " + (oldForeground == Desk.GetForegroundWindow()));
        }
        finally
        {
            activeDesk = false;
            watched = IntPtr.Zero;
            requestedFront = false;
            StopLaunchWatch();
            fixture.Close();
            host.Close();
        }
#endif
    }
    bool RaiseForTest(IntPtr target)
    {
        requestedFront = true;
        return PlaceFixture(hwnd, IntPtr.Zero, 0, 0, 0, 0, 0x0213) && Desk.Ahead(hwnd, target);
    }
    void FrostChecks()
    {
#if !QA_ISOLATED
        Pump(140);
        if (!FrostLayer.Available())
        {
            results.Add("SKIP Windows transparency unavailable");
            return;
        }
        Check("rounded backdrop behind panel",
              frost != null && frost.Under(hwnd) && !Desk.IsTopmost(frost.Handle));
        results.Add("Rounded masks " + frost.Count);
        Check("six sections and dock masks", frost.Count >= 9);
        IntPtr layer = frost.Handle;
        int savedMist = cfg.frost;
        SetMist(0);
        Pump(30);
        Check("zero frost disables native layer", !frost.Visible);
        SetMist(85);
        Pump(95);
        Check("restoring frost reuses layer", frost.Visible && frost.Under(hwnd) && frost.Handle == layer);
        cfg.compact = true;
        LayoutBoard();
        Pump(100);
        Check("compact view masks follow layout", frost.Count >= 9 && frost.Under(hwnd));
        cfg.compact = false;
        FocusMode(true);
        Pump(96);
        Check("focus view only masks button", frost.Count == 1);
        FocusMode(false);
        Pump(96);
        Check("restore all masks", frost.Count >= 9 && frost.Handle == layer);
        Settings();
        Pump(100);
        Check("mist slider arranged",
              mistSlider != null && mistSlider.ActualWidth > 150 && mistSlider.Value == 85);
        int a = cfg.opacity;
        for (int i = 0; i < 500; i++)
            SetFromPoint(mistSlider, 11 + (mistSlider.ActualWidth - 22) * (i % 101) / 100.0);
        SetFromPoint(mistSlider, 11 + (mistSlider.ActualWidth - 22) * .64);
        FlushChanges();
        Check("mist slider saves independently",
              cfg.frost == 64 && cfg.opacity == a && ReadConfig(file).frost == 64 && mistText.Text == "64%");
        SetMist(savedMist);
        FlushChanges();
        FocusMode(false);
        Pump(80);
        Check("after scrubbing one layer remains", frost.Under(hwnd) && frost.Handle == layer);
#endif
    }
    static void MakeTestShortcut(string file, string target, string args)
    {
        object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
        object link = null;
        try
        {
            link = shell.GetType().InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod,
                                                null, shell, new object[] { file });
            Action<string, string> set = (name, value) => link.GetType().InvokeMember(
                name, System.Reflection.BindingFlags.SetProperty, null, link, new object[] { value });
            set("TargetPath", target);
            if (!string.IsNullOrEmpty(args))
                set("Arguments", args);
            set("WorkingDirectory", Path.GetDirectoryName(target));
            link.GetType().InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, link, null);
        }
        finally
        {
            if (link != null)
                Marshal.FinalReleaseComObject(link);
            Marshal.FinalReleaseComObject(shell);
        }
    }
    static Item MockItem(string path)
    {
        return new Item { path = path, name = Path.GetFileName(path), folder = Directory.Exists(path),
                          group = "文档与资料", time = File.GetLastWriteTime(path) };
    }
    static MenuItem FindAction(ContextMenu m, string title)
    {
        return m.Items.OfType<MenuItem>().FirstOrDefault(x => Equals(x.Header, title));
    }
    static void ClickAction(ContextMenu menu, OpenMode mode)
    {
        var command = FindAction(menu, OpenLabel(mode));
        if (command == null)
            throw new InvalidOperationException("Missing command " + mode);
        command.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, command));
    }
    void MenuPicture(ContextMenu menu, string name)
    {
        menu.Visibility = Visibility.Visible;
        menu.ApplyTemplate();
        menu.Measure(new Size(510, 640));
        menu.Arrange(new Rect(new Point(0, 0), menu.DesiredSize));
        menu.UpdateLayout();
        if (menu.ActualHeight < 110 || menu.ActualWidth < 180)
            throw new InvalidOperationException("menu size " + menu.RenderSize);
        var bmp =
            new RenderTargetBitmap((int)Math.Ceiling(menu.ActualWidth * 1.5),
                                   (int)Math.Ceiling(menu.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
        bmp.Render(menu);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using (var file = File.Create(name + ".png")) enc.Save(file);
        foreach (var child in menu.Items.OfType<MenuItem>())
        {
            if (child.ActualHeight < 28 || child.ActualWidth < 150)
                throw new InvalidOperationException("menu row " + child.Header + " " + child.RenderSize);
        }
    }
    void MenuChecks()
    {
        string tmp = Path.Combine(dir, "menu-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        string doc = Path.Combine(tmp, "测试 文档 & #1.txt");
        File.WriteAllText(doc, "local test");
        string docLink = Path.Combine(tmp, "文件 链接.lnk"), appLink = Path.Combine(tmp, "程序 链接.lnk");
        string folderLink = Path.Combine(tmp, "目录.lnk");
        MakeTestShortcut(docLink, doc, "");
        MakeTestShortcut(appLink, exe, "--test");
        MakeTestShortcut(folderLink, tmp, "");
        var app = MockItem(exe);
        var fileItem = MockItem(doc);
        var target = ShellTarget.Describe(MockItem(appLink));
        Check("shortcut preserves original link for runas",
              PathEqual(target.TargetPath, exe) && target.AdminItem == appLink && target.ChoiceFile == null);
        var link = ShellTarget.Describe(MockItem(docLink));
        Check("file shortcut selects the document", link.ChoiceFile == doc && link.AdminItem == null);
        var folder = ShellTarget.Describe(MockItem(folderLink));
        Check("folder link has no invalid verbs", folder.AdminItem == null && folder.ChoiceFile == null);
        Check("namespace app accepts a single identity",
              ShellTarget.AppIdentity(@"""shell:AppsFolder\Package_123!App""") != null &&
                  ShellTarget.AppIdentity(@"shell:AppsFolder\Package_123!App -bad") == null);
        var itemMenu = ItemMenu(fileItem, null);
        var appMenu = ItemMenu(app, null);
        Check("documents offer Open With and no elevation",
              FindAction(itemMenu, "打开方式…") != null && FindAction(itemMenu, "以管理员身份运行") == null);
        Check("exe offers elevation and no file picker",
              FindAction(appMenu, "以管理员身份运行") != null && FindAction(appMenu, "打开方式…") == null);
        var dual = ItemMenu(MockItem(Path.Combine(tmp, "示例.CMD")), null);
        Check("editable command files offer both commands",
              FindAction(dual, "打开方式…") != null && FindAction(dual, "以管理员身份运行") != null);
        foreach (string name in new[] { tmp, Path.Combine(tmp, "文件.url"), Path.Combine(tmp, "链接.lnk") })
        {
            var cm = ItemMenu(MockItem(name), null);
            if (FindAction(cm, "以管理员身份运行") != null || FindAction(cm, "打开方式…") != null ||
                FindAction(cm, "打开") == null)
                throw new InvalidOperationException("invalid action target");
        }
        Check("folders, URL links and missing links retain normal open", true);
        Check("original menu retained", FindAction(itemMenu, "固定到常用栏") != null &&
                                            FindAction(itemMenu, "归入分区").Items.Count == Groups().Count &&
                                            FindAction(itemMenu, "打开所在位置") != null &&
                                            FindAction(itemMenu, "复制完整路径") != null);
        MenuPicture(itemMenu, "menu-file");
        MenuPicture(appMenu, "menu-app");
        MenuPicture(dual, "menu-dual");
        cfg.light = true;
        Palette();
        MenuPicture(ItemMenu(app, null), "menu-light");
        cfg.light = false;
        Palette();
        LayoutBoard();
        Ready();
        Check("dark and light menu layout", true);
        var proc = SystemOpen.Administrator(hwnd, appLink);
        var openAs = SystemOpen.Picker(doc);
        Check("native runas request is explicit and unmodified",
              proc.Verb == "runas" && proc.Owner == hwnd && proc.File == appLink && proc.Parameters == null &&
                  proc.Mask == 12 && proc.Size == 112);
        Check("picker uses single-file execution", openAs.Flags == 4 && openAs.File == doc &&
                                                       openAs.Class == null &&
                                                       Marshal.SizeOf(typeof(SystemOpen.OpenAsInfo)) == 24);
        Check("UAC cancel distinguished from permission denied",
              SystemOpen.Cancelled(new System.ComponentModel.Win32Exception(1223)) &&
                  !SystemOpen.Cancelled(new System.ComponentModel.Win32Exception(5)));
        int cancelled = 0;
        foreach (int hr in new[] { 1, unchecked((int)0x800704C7), unchecked((int)0x80004004) })
        {
            try
            {
                SystemOpen.CheckPickerResult(hr);
            }
            catch (OperationCanceledException)
            {
                cancelled++;
            }
        }
        Check("picker cancellation codes", cancelled == 3);
        var old = File.ReadAllText(file);
        string got = null;
        int calls = 0;
        OpenMode selected = OpenMode.Normal;
        testOpen = delegate(IntPtr owner, OpenMode action, string path)
        {
            if (owner != hwnd || !locked)
                throw new InvalidOperationException("owner not ready");
            calls++;
            got = path;
            selected = action;
            if (action == OpenMode.Administrator)
                throw new System.ComponentModel.Win32Exception(1223);
            SystemOpen.CheckPickerResult(unchecked((int)0x800704C7));
        };
        try
        {
            var tile = (ActionTile)Tile(fileItem, false);
            var row = (ActionTile)Tile(MockItem(docLink), false, true);
            var pinned = (ActionTile)Tile(MockItem(appLink), true);
            ClickAction(ItemMenu(tile.Entry, tile), OpenMode.ChooseApp);
            Pump(148);
            Check("section picker routes and cancels cleanly", calls == 1 && selected == OpenMode.ChooseApp &&
                                                                   got == doc && !launching && !locked &&
                                                                   tile.Flash == 0);
            ClickAction(ItemMenu(row.Entry, row), OpenMode.ChooseApp);
            Pump(125);
            Check("list picker uses the actual document",
                  calls == 2 && selected == OpenMode.ChooseApp && got == doc && !locked);
            var pm = ItemMenu(pinned.Entry, pinned);
            ClickAction(pm, OpenMode.Administrator);
            ClickAction(pm, OpenMode.Administrator);
            Pump(138);
            Check("dock elevation dispatches once and cancels safely",
                  calls == 3 && selected == OpenMode.Administrator && got == appLink && !locked && !launching &&
                      recentOpen == "");
            ClickAction(pm, OpenMode.Administrator);
            Pump(110);
            Check("retry allowed after UAC cancellation", calls == 4);
            if (Codex != null && codexButton != null)
            {
                var special = ActionsFor(Codex);
                if (special.AdminItem != null)
                {
                    ClickAction(ItemMenu(Codex, codexButton), OpenMode.Administrator);
                    Pump(135);
                    Check(
                        "Codex entry uses correct app identity",
                        calls == 5 && got == special.AdminItem && selected == OpenMode.Administrator &&
                            (!special.TargetPath.EndsWith(@"\explorer.exe", StringComparison.OrdinalIgnoreCase) ||
                             got.StartsWith("shell:AppsFolder", StringComparison.OrdinalIgnoreCase)));
                }
            }
            int before = calls;
            MakeTestShortcut(appLink, doc, "");
            ClickAction(pm, OpenMode.Administrator);
            Pump(135);
            Check("retargeted link cannot reuse prior elevated action",
                  calls == before && !locked && notice.Contains("更新"));
            Check("actions preserve preferences", old == File.ReadAllText(file));
            int elevated = 0, choices = 0, links = 0;
            var sw = Stopwatch.StartNew();
            foreach (var item in items)
            {
                var a = ActionsFor(item);
                if (a.ChoiceFile != null)
                    choices++;
                if (a.AdminItem != null)
                    elevated++;
                if (item.name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && a.AdminItem != null)
                    links++;
            }
            results.Add("Menu coverage: picker " + choices + ", runas " + elevated + ", app links " + links +
                        ", read time " + sw.ElapsedMilliseconds + "ms");
        }
        finally
        {
            testOpen = null;
            expiry = DateTime.MinValue;
            Status();
            recentOpen = "";
        }
    }
    void SyncChecks()
    {
        bool origCompact = cfg.compact, origLight = cfg.light;
        int a = cfg.opacity, mist = cfg.frost;
        var priorW = Width;
        var priorH = Height;
        Width = 1516;
        Height = 804;
        cfg.frost = 30;
        cfg.compact = true;
        cfg.light = false;
        LayoutBoard();
        Ready();
        Pump(120);
        var frames = new List<GlassBorder>();
        CollectGlass(root, frames);
        var tools = frames.Where(b => b.skin == toolsSkin).ToList();
        int expected = codexButton != null ? 6 : 5;
        Check("clock, shortcut, search, controls, dock and status collected",
              tools.Count == expected && tools.Contains(dock) && tools.Any(b => b.IsAncestorOf(status)) &&
                  tools.Any(b => b.IsAncestorOf(search)) && tools.Any(b => b.IsAncestorOf(clock)));
        var savedSlider = quickSlider;
        var rail = quickSlider.Background;
        var thumb = quickSlider.Foreground;
        foreach (int level in new[] { 0, 50, 77, 100, 77 })
        {
            quickSlider.Value = level;
            Pump(80);
            root.UpdateLayout();
            double opacity = (100 - level) / 100d;
            var trans = frames.Select(x => x.Background.Opacity).ToArray();
            Check("all surface brushes follow " + level + "% transparency",
                  trans.All(x => Math.Abs(x - opacity) < .0001));
            root.UpdateLayout();
            var full = new RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, PixelFormats.Pbgra32);
            full.Render(this);
            var alpha =
                tools
                    .Select(b =>
                            {
                                Point local = b.TranslatePoint(new Point(4, b.ActualHeight / 2), this);
                                var pixel = new byte[4];
                                full.CopyPixels(new Int32Rect((int)local.X, (int)local.Y, 1, 1), pixel, 4, 0);
                                return (int)pixel[3];
                            })
                    .ToArray();
            results.Add("Chrome alpha at " + level +
                        " percent transparency: " + string.Join("/", alpha.Select(x => x.ToString())));
            Check("painted toolbar opacity " + level + "%", alpha.All(x => Math.Abs(x - opacity * 255) < 18));
            double net = opacity + sliderBacking.Opacity * (1 - opacity);
            Check("slider readable, no faded icons at " + level + "%",
                  net >= .649 && quickSlider == savedSlider && quickSlider.Opacity == 1 &&
                      quickSlider.Background == rail && quickSlider.Foreground == thumb &&
                      quickText.Text == level + "%" && status.Opacity == 1 && clock.Opacity == 1 &&
                      dock.Opacity == 1 && search.Opacity == 1);
            if (frost != null)
            {
                if (level == 100)
                    Check("fully transparent desktop has no residual blur", !frost.Visible);
                else
                    Check("all masks follow the same opacity at " + level + "%",
                          frost.Visible && frost.Count == frames.Count &&
                              frost.MatchesOpacity(.3f * Math.Min(1, (100 - level) / 25f)));
            }
            if (level == 100)
                SnapshotOnColor("transparent");
        }
        SnapshotOnColor("synced-compact");
        cfg.compact = false;
        LayoutBoard();
        Ready();
        Pump(82);
        SnapshotOnColor("synced-grid");
        Check("grid keeps 77% transparency",
              toolsSkin.Body.Opacity == surface.Body.Opacity && quickSlider.Value == 77);
        cfg.light = true;
        LayoutBoard();
        Pump(85);
        Check("day mode keeps synchronized opacity",
              Math.Abs(toolsSkin.Body.Opacity - .23) < .001 && toolsSkin.Body.Opacity == surface.Body.Opacity);
        SnapshotOnColor("synced-day");
        Settings();
        Pump(85);
        settingSlider.Value = 89;
        Pump(75);
        Check("settings change updates all live surfaces, not dialog",
              Math.Abs(toolsSkin.Body.Opacity - .11) < .001 && surface.Body.Opacity == toolsSkin.Body.Opacity &&
                  prefsSkin.Body.Opacity > .97 && quickSlider.Value == 89);
        cfg.light = origLight;
        cfg.compact = origCompact;
        cfg.frost = mist;
        Width = priorW;
        Height = priorH;
        SetTransparency(100 - a);
        FlushChanges();
        FocusMode(false);
        Ready();
        Pump(120);
    }
    void CheckTrayIcons()
    {
        foreach (int n in new[] { 16, 20, 24, 28, 30, 32, 36, 40, 44, 48, 56, 60, 64 })
        {
            using (var icon = ReadTrayIcon(new System.Drawing.Size(n, n)))
            using (var pixels = icon.ToBitmap())
            {
                int white = 0;
                bool neutral = true;
                for (int y = 0; y < n; ++y)
                    for (int x = 0; x < n; ++x)
                    {
                        var c = pixels.GetPixel(x, y);
                        if (c.A != 255)
                            continue;
                        neutral &= c.R == c.G && c.G == c.B;
                        if (c.R > 240)
                            white++;
                    }
                Check("black and white bird in notification area " + n + "px",
                      icon.Width == n && icon.Height == n && icon.Handle != IntPtr.Zero && neutral &&
                      pixels.GetPixel(0, 0).A < 12 &&
                      pixels.GetPixel(n / 2, 1).ToArgb() == System.Drawing.Color.Black.ToArgb() &&
                      white > n * n / 14 && white < n * n / 2);
            }
        }
    }
    void RunTests()
    {
        Dispatcher.BeginInvoke(
            DispatcherPriority.ApplicationIdle, new Action(delegate {
                try
                {
                    if (Environment.GetCommandLineArgs().Contains("--recovery-only"))
                    {
                        CheckRecovery();
                        File.WriteAllLines("pass.log", results.ToArray());
                        Close();
                        return;
                    }
                    if (Environment.GetCommandLineArgs().Contains("--first-run-only"))
                    {
                        CheckFirstRun();
                        File.WriteAllLines("pass.log", results.ToArray());
                        Close();
                        return;
                    }
                    if (Environment.GetCommandLineArgs().Contains("--tray-only"))
                    {
                        CheckTrayIcons();
                        File.WriteAllLines("pass.log", results.ToArray());
                        Close();
                        return;
                    }
                    cfg.compact = false;
                    cfg.opacity = 60;
                    cfg.showCodex = true;
                    cfg.light = false;
                    cfg.autoDesk = false;
                    LayoutBoard();
                    Ready();
                    if (Environment.GetCommandLineArgs().Contains("--drop-only"))
                    {
                        CheckItemDrop();
                        File.WriteAllLines("pass.log", results.ToArray());
                        Close();
                        return;
                    }
                    if (Environment.GetCommandLineArgs().Contains("--guides-only"))
                    {
                        CheckResizeGuides();
                        File.WriteAllLines("pass.log", results.ToArray());
                        Close();
                        return;
                    }
                    if (Environment.GetCommandLineArgs().Contains("--type-only"))
                    {
                        CheckDayType();
                        CheckMistControl();
                        File.WriteAllLines("pass.log", results.ToArray());
                        Close();
                        return;
                    }
                    if (Environment.GetCommandLineArgs().Contains("--motion-only"))
                    {
                        CheckMotion();
                        File.WriteAllLines("pass.log", results.ToArray());
                        Close();
                        return;
                    }
                    CheckTrayIcons();
                    Shot("grid");
                    results.Add("Items " + items.Count + " icons " + cache.Count);
                    Check("desktop scanned", items.Count > 0);
                    Check("allowed launcher can start a desktop session",
                          CanLaunchIndependently(new string[0], 0x2800) &&
                          CanLaunchIndependently(new[] { "--startup", "--verify-start" }, 0x2800));
                    Check("allowed independent launch preserves safe mode requests",
                          CanLaunchIndependently(new[] { "--safe-mode" }, 0x2800) &&
                          CanLaunchIndependently(new[] { "--startup", "--safe-mode" }, 0x2800));
                    Check("regular and restricted jobs keep their policy",
                          !new uint[] { 0, 0x0800, 0x2000, 0x2808, 0x4000, 0x6000 }.Any(
                              flags => CanLaunchIndependently(new[] { "--startup" }, flags)));
                    Check("no extra launch for helper, tools, or child",
                          !new[] { "--guard", "--preview", "--gesture-preview", "--test", DesktopChild, "sample" }
                              .Any(arg => CanLaunchIndependently(new[] { "--startup", arg }, 0x2800)));
                    Check("code shortcut",
                          Codex == null || codexButton != null && cache.ContainsKey(IconKey(Codex)));
                    GestureChecks();
                    FeedbackChecks();
                    MenuChecks();
                    FrostChecks();
                    SyncChecks();
                    CheckDayType();
                    CheckMistControl();
                    LayerChecks();
                    LayoutChecks();
                    CheckItemDrop();
                    CheckResizeGuides();
                    CheckMotion();
                    Settings();
                    Shot("settings");
                    FocusMode(false);
                    cfg.compact = true;
                    LayoutBoard();
                    Shot("compact");
                    cfg.compact = false;
                    LayoutBoard();
                    search.Text = "pkt";
                    Ready();
                    Shot("results");
                    Check("file search", Matches().Count == items.Count(i => i.name.ToLower().Contains("pkt")));
                    Check("pinyin", Initials("微信") == "wx" && Initials("百度网盘") == "bdwp");
                    FocusMode(false);
                    if (stress)
                        Stress();
                    File.WriteAllLines("pass.log", results.ToArray());
                }
                catch (Exception e)
                {
                    File.WriteAllLines("checks.log", results.ToArray());
                    File.WriteAllText("error.log", e.ToString());
                    Environment.ExitCode = 1;
                }
                Close();
            }));
    }
    byte AlphaAt(FrameworkElement el, double x, double y)
    {
        root.UpdateLayout();
        var canvas =
            new RenderTargetBitmap((int)el.ActualWidth, (int)el.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        canvas.Render(el);
        var pixels = new byte[4];
        canvas.CopyPixels(new Int32Rect((int)x, (int)y, 1, 1), pixels, 4, 0);
        return pixels[3];
    }
    void SnapshotOnColor(string name)
    {
        Brush was = Background;
        Background = new LinearGradientBrush(
            new GradientStopCollection { new GradientStop(Color.FromRgb(28, 76, 87), 0),
                                         new GradientStop(Color.FromRgb(172, 100, 78), .32),
                                         new GradientStop(Color.FromRgb(246, 186, 112), .56),
                                         new GradientStop(Color.FromRgb(44, 69, 106), .78),
                                         new GradientStop(Color.FromRgb(18, 35, 65), 1) },
            26);
        Shot(name);
        Background = was;
    }
    void Stress()
    {
        var time = Stopwatch.StartNew();
        root.UpdateLayout();
        var firstWidth = Width;
        var firstHeight = Height;
        if (Width < 1200)
        {
            Width = 1516;
            Height = 804;
            LayoutBoard();
            root.UpdateLayout();
        }
        Check("live range", quickSlider != null && quickSlider.ActualWidth > 45 && quickSlider.Value == 40);
        var card = body.Children.OfType<GlassBorder>().First();
        int before = writeCount;
        SetFromPoint(quickSlider, 0);
        byte opaque = AlphaAt(card, card.ActualWidth * .5, card.ActualHeight - 9);
        SetFromPoint(quickSlider, quickSlider.ActualWidth / 2);
        byte mid = AlphaAt(card, card.ActualWidth * .5, card.ActualHeight - 9);
        SetFromPoint(quickSlider, quickSlider.ActualWidth);
        byte clear = AlphaAt(card, card.ActualWidth * .5, card.ActualHeight - 9);
        results.Add("At 0/50/100 percent transparency, alpha was " + opaque + "/" + mid + "/" + clear);
        Check("actual card paint at min, midpoint and max",
              opaque >= 250 && mid >= 112 && mid < 170 && clear <= 4);
        Check("same card survives scrub", Object.ReferenceEquals(card, body.Children[0]));
        for (int i = 0; i < 5000; i++)
            SetFromPoint(quickSlider, 11 + (quickSlider.ActualWidth - 22) * (i % 101) / 100.0);
        quickSlider.Value = 44;
        Check("no writes during 5000 pointer samples", writeCount == before && cfg.opacity == 56);
        Pump(520);
        Check("one deferred write", writeCount == before + 1 && ReadConfig(file).opacity == 56);
        Settings();
        root.UpdateLayout();
        Check("settings slider arranged", settingSlider.ActualWidth > 150 && settingSlider.Value == 44);
        SetFromPoint(settingSlider, 11 + (settingSlider.ActualWidth - 22) * .72);
        FlushChanges();
        Check("both sliders in sync", quickSlider.Value == 72 && settingSlider.Value == 72 && cfg.opacity == 28 &&
                                          settingText.Text == "72%");
        SetTransparency(40);
        FlushChanges();
        FocusMode(false);
        Ready();
        SnapshotOnColor("glass");
        SetTransparency(76);
        SnapshotOnColor("thin");
        SetTransparency(40);
        cfg.light = true;
        LayoutBoard();
        SnapshotOnColor("light");
        cfg.light = false;
        LayoutBoard();
        int[] widths = { 804, 1024, 1280, 1366, 1516, 1440 };
        int[] heights = { 570, 660, 700, 728, 804, 860 };
        for (int i = 0; i < widths.Length; i++)
        {
            Width = widths[i];
            Height = heights[i];
            LayoutBoard();
            root.UpdateLayout();
            Ready();
            var header = (Grid)root.Children[0];
            var boxes = header.Children.Cast<FrameworkElement>()
                            .Select(b => new Rect(b.TranslatePoint(new Point(), this), b.RenderSize))
                            .ToList();
            bool overlap = boxes[0].IntersectsWith(boxes[1]) || boxes[0].IntersectsWith(boxes[2]) ||
                           boxes[1].IntersectsWith(boxes[2]);
            results.Add("Header " + string.Join(" | ", boxes.Select(z => z.ToString())) + " height " + Height +
                        " actual " + ActualHeight + " root " + root.ActualHeight + " body " +
                        body.ActualHeight + " cells " + body.Children.Count);
            if (overlap || body.ActualHeight < Height * .67)
                Shot("overlap" + i);
            Check("layout " + widths[i] + "x" + heights[i],
                  !overlap && body.Children.Count == 6 && body.ActualHeight > Height * .67 &&
                      Math.Abs(ActualWidth - widths[i]) < 1 && Math.Abs(ActualHeight - heights[i]) < 1);
            if (i == 0 || i == 1 || i == 3 || i == 5)
                Shot("size" + widths[i]);
        }
        Width = firstWidth;
        Height = firstHeight;
        LayoutBoard();
        root.UpdateLayout();
        var startData = items.First();
        string original = startData.group;
        cfg.custom.Add("测试分类");
        Move(startData, "测试分类");
        Scan();
        Check("move survives refresh", items.First(i => i.path == startData.path).group == "测试分类");
        Move(items.First(i => i.path == startData.path), null);
        cfg.custom.Clear();
        Save();
        LoadConfig();
        Scan();
        Check("automatic grouping restored", items.First(i => i.path == startData.path).group == original);
        string[] preserved = cfg.pins.ToArray();
        cfg.opacity = 61;
        Save();
        cfg.opacity = 39;
        Save();
        File.WriteAllText(file, "<broken>");
        LoadConfig();
        Check("malformed layout falls back to last valid backup",
              cfg.opacity == 61 && preserved.SequenceEqual(cfg.pins) && ReadConfig(file).opacity == 61);
        cfg.opacity = 60;
        Save();
        var originalRoots = roots;
        string sandbox = Path.Combine(dir, "dummy-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sandbox);
        roots = new[] { sandbox };
        Watch();
        for (int i = 0; i < 200; i++)
            File.WriteAllText(Path.Combine(sandbox, "test" + i + ".txt"), "");
        for (int i = 0; i < 60; i++)
            File.Move(Path.Combine(sandbox, "test" + i + ".txt"), Path.Combine(sandbox, "note" + i + ".md"));
        for (int i = 60; i < 130; i++)
            File.Delete(Path.Combine(sandbox, "test" + i + ".txt"));
        Pump(620);
        PollDesktopFiles();
        Ready();
        Check("330 file events, 130 remain",
              items.Count == 130 && items.Count(i => i.name.EndsWith(".md")) == 60);
        foreach (var w in watchers)
            w.Dispose();
        watchers.Clear();
        roots = originalRoots;
        Scan();
        LayoutBoard();
        Ready();
        Check("desktop unchanged", items.Any(i => i.path == startData.path));
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var self = Process.GetCurrentProcess();
        long mem0 = GC.GetTotalMemory(false);
        int handles = self.HandleCount;
        for (int i = 0; i < 120; i++)
        {
            switch (i % 6)
            {
            case 0:
                cfg.compact = false;
                FocusMode(false);
                break;
            case 1:
                cfg.compact = true;
                FocusMode(false);
                break;
            case 2:
                Settings();
                break;
            case 3:
                FocusMode(true);
                break;
            case 4:
                FocusMode(false);
                search.Text = (i % 3 == 0 ? "doc" : "wx");
                break;
            case 5:
                cfg.light = !cfg.light;
                FocusMode(false);
                break;
            }
            root.UpdateLayout();
            if (i % 12 == 0)
                Pump(10);
        }
        cfg.light = false;
        cfg.compact = false;
        FocusMode(false);
        Ready();
        Pump(250);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        self.Refresh();
        long mem1 = GC.GetTotalMemory(false);
        results.Add("Managed memory delta " + (mem1 - mem0) / 1024 + " KB, handles delta " +
                    (self.HandleCount - handles));
        Check("120 transitions, bounded managed memory", mem1 - mem0 < 32 * 1024 * 1024);
        Check("handle growth bounded", self.HandleCount - handles < 100);
        Check("theme and visibility restored", body.Children.Count == 6 && cfg.opacity == 60 && !focus && !setup);
        SetTransparency(31);
        FlushChanges();
        Check("flush before close", ReadConfig(file).opacity == 69);
        SetTransparency(40);
        FlushChanges();
        results.Add("Elapsed " + time.ElapsedMilliseconds + " ms");
    }
}

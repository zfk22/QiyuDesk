using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

// A pair of complete clicks, not just two presses. All coordinates are physical pixels.
sealed class BlankClick
{
    public int LimitX, LimitY, DragX, DragY;
    public uint Interval;
    bool held, ready, pair;
    int originX, originY, firstX, firstY;
    uint originTime, firstTime;
    public bool Tracking
    {
        get {
            return held;
        }
    }
    public void Reset()
    {
        held = ready = pair = false;
    }
    static bool In(int x, int y, int a, int b, int dx, int dy)
    {
        return Math.Abs(x - a) <= dx && Math.Abs(y - b) <= dy;
    }
    public void Down(int x, int y, uint time)
    {
        if (held)
            Reset();
        pair = ready && unchecked(time - firstTime) <= Interval && In(x, y, firstX, firstY, LimitX, LimitY);
        originX = x;
        originY = y;
        originTime = time;
        held = true;
        ready = false;
    }
    public void Move(int x, int y)
    {
        if (held && !In(x, y, originX, originY, DragX, DragY))
            Reset();
    }
    public bool Up(int x, int y, uint time)
    {
        Move(x, y);
        if (!held || unchecked(time - originTime) > Interval)
        {
            Reset();
            return false;
        }
        held = false;
        if (pair)
        {
            Reset();
            return true;
        }
        firstX = originX;
        firstY = originY;
        firstTime = originTime;
        ready = true;
        return false;
    }
}
static class BlankDesktop
{
    [StructLayout(LayoutKind.Sequential)]
    struct MouseDevice
    {
        public ushort page, usage;
        public uint flags;
        public IntPtr target;
    }
    // x64 RAWINPUTHEADER followed by RAWMOUSE. No keyboard registration.
    [StructLayout(LayoutKind.Explicit, Size = 48)]
    struct Packet
    {
        [FieldOffset(0)]
        public uint type;
        [FieldOffset(28)]
        public ushort buttons;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Pos
    {
        public int X, Y;
    }
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterRawInputDevices(ref MouseDevice device, uint count, uint size);
    [DllImport("user32.dll")]
    static extern uint GetRawInputData(IntPtr data, uint command, out Packet packet, ref uint size,
                                       uint headerSize);
    [DllImport("user32.dll")]
    static extern uint GetMessagePos();
    [DllImport("user32.dll")]
    public static extern uint GetMessageTime();
    [DllImport("user32.dll")]
    static extern uint GetDoubleClickTime();
    [DllImport("user32.dll")]
    static extern int GetSystemMetrics(int id);
    [DllImport("user32.dll")]
    public static extern IntPtr WindowFromPoint(Pos p);
    [DllImport("user32.dll")]
    static extern IntPtr GetAncestor(IntPtr h, uint relation);
    [DllImport("user32.dll")]
    static extern IntPtr GetShellWindow();
    public static bool Attach(IntPtr h)
    {
        var device = new MouseDevice { page = 1, usage = 2, flags = h == IntPtr.Zero ? 1u : 0x100u, target = h };
        return RegisterRawInputDevices(ref device, 1, (uint)Marshal.SizeOf(typeof(MouseDevice)));
    }
    public static void Load(BlankClick clicks)
    {
        clicks.Interval = GetDoubleClickTime();
        clicks.LimitX = Math.Max(2, GetSystemMetrics(36) / 2);
        clicks.LimitY = Math.Max(2, GetSystemMetrics(37) / 2);
        clicks.DragX = Math.Max(2, GetSystemMetrics(68));
        clicks.DragY = Math.Max(2, GetSystemMetrics(69));
    }
    public static int Read(IntPtr data)
    {
        uint size = 48;
        Packet msg;
        if (GetRawInputData(data, 0x10000003, out msg, ref size, 24) != 48 || msg.type != 0)
            return -1;
        if (msg.buttons == 0)
            return 0;
        if (GetSystemMetrics(23) != 0)
        {
            if (msg.buttons == 4)
                return 1;
            if (msg.buttons == 8)
                return 2;
            return 3;
        }
        return msg.buttons == 1 ? 1 : msg.buttons == 2 ? 2 : 3;
    }
    public static Pos Position()
    {
        uint xy = GetMessagePos();
        return new Pos { X = unchecked((short)(xy & 0xffff)), Y = unchecked((short)(xy >> 16)) };
    }
    public static bool CheckDesktopTarget(IntPtr list)
    {
        if (list == IntPtr.Zero)
            return false;
        return IsWallpaper(GetAncestor(list, 1), list) && IsWallpaper(GetAncestor(list, 2), list);
    }
    public static bool IsWallpaper(IntPtr hit, IntPtr list)
    {
        if (hit == IntPtr.Zero || list == IntPtr.Zero || hit == list)
            return false;
        var root = GetAncestor(list, 2);
        if (root == IntPtr.Zero)
            return false;
        if (hit == root || hit == GetAncestor(list, 1) || hit == GetShellWindow())
            return true;
        // Wallpaper Engine can receive the click instead of the shell on some desktops.
        string kind = Desk.Class(hit);
        if (!kind.StartsWith("WPEDesktop", StringComparison.Ordinal))
            return false;
        string host = Desk.Class(GetAncestor(hit, 2));
        return host == "WorkerW" || host == "Progman";
    }
}
partial class Qiyu
{
    readonly BlankClick wallpaperClicks = new BlankClick();
    readonly BlankClick panelClicks = new BlankClick();
    bool gestureHidden, mouseReady, toggleQueued;
    bool DesktopGesture
    {
        get {
            return !safeMode && !TrialWindow && cfg.doubleBlank && (activeDesk || padHandle != IntPtr.Zero);
        }
    }
    bool UsableGesture
    {
        get {
            return DesktopGesture && mouseReady && !GuideOpen && !backupOpen && !closing && !locked && sectionDrag == null && IsEnabled;
        }
    }
    void ConfigureGesture()
    {
        panelClicks.Reset();
        wallpaperClicks.Reset();
        bool wanted = DesktopGesture && !closing && !test;
#if QA_ISOLATED
        wanted = false;
#endif
        if (mouseReady == wanted)
            return;
        if (wanted)
        {
            BlankDesktop.Load(wallpaperClicks);
            BlankDesktop.Load(panelClicks);
            mouseReady = BlankDesktop.Attach(hwnd);
            if (!mouseReady)
                Tell("双击暂不可用，请从托盘唤起");
        }
        else
        {
            BlankDesktop.Attach(IntPtr.Zero);
            mouseReady = false;
        }
    }
    // Empty card padding and the transparent seams between cards count. Clickable controls never do.
    bool EmptyPanelPoint(Point p)
    {
        if (setup || locked || p.X < 0 || p.Y < 0 || p.X >= ActualWidth || p.Y >= ActualHeight)
            return false;
        if (transition != null || pageSlide != null || sectionDrag != null || OverSectionHandle(p))
            return false;
        var hit = InputHitTest(p) as DependencyObject;
        if (hit == null || hit == this || hit == root)
            return true;
        while (hit != null && hit != this)
        {
            var el = hit as FrameworkElement;
            if (el != null && (el.Focusable || el.Cursor == Cursors.Hand || el.Cursor == Cursors.ScrollWE || el is TextBox || el is Slider ||
                               el is ButtonBase || el is Thumb || el is Image || el is TextBlock || el == dock))
                return false;
            var frame = hit as GlassBorder;
            if (frame != null)
                return frame.skin == surface && frame.glow;
            if (hit == root || hit == body)
                return true;
            if (!(hit is Visual))
                return false;
            hit = VisualTreeHelper.GetParent(hit);
        }
        return true;
    }
    void PanelDown(object sender, MouseButtonEventArgs e)
    {
        if (!UsableGesture || e.ChangedButton != MouseButton.Left || !EmptyPanelPoint(e.GetPosition(this)))
        {
            panelClicks.Reset();
            return;
        }
        Point p = PointToScreen(e.GetPosition(this));
        panelClicks.Down((int)p.X, (int)p.Y, unchecked((uint)e.Timestamp));
    }
    void PanelUp(object sender, MouseButtonEventArgs e)
    {
        if (!UsableGesture || !panelClicks.Tracking || e.ChangedButton != MouseButton.Left ||
            !EmptyPanelPoint(e.GetPosition(this)))
        {
            panelClicks.Reset();
            return;
        }
        Point p = PointToScreen(e.GetPosition(this));
        if (panelClicks.Up((int)p.X, (int)p.Y, unchecked((uint)e.Timestamp)))
            QueueToggle();
    }
    void PanelMove(object sender, MouseEventArgs e)
    {
        if (!panelClicks.Tracking)
            return;
        Point p = PointToScreen(e.GetPosition(this));
        panelClicks.Move((int)p.X, (int)p.Y);
    }
    void ReadDesktopClick(IntPtr packet)
    {
        if (!mouseReady || closing)
            return;
        int edgeKind = BlankDesktop.Read(packet);
        if (edgeKind < 0 || edgeKind == 0 && !wallpaperClicks.Tracking)
            return;
        if (!UsableGesture || edgeKind == 3)
        {
            wallpaperClicks.Reset();
            panelClicks.Reset();
            return;
        }
        var p = BlankDesktop.Position();
        if (edgeKind == 0)
        {
            wallpaperClicks.Move(p.X, p.Y);
            return;
        }
        if (edgeKind == 2 && !wallpaperClicks.Tracking)
            return;
        var actual = BlankDesktop.WindowFromPoint(p);
        bool desktop = padHandle != IntPtr.Zero ? actual == padHandle : BlankDesktop.IsWallpaper(actual, watched);
        if (!desktop)
        {
            wallpaperClicks.Reset();
            if (actual != hwnd)
                panelClicks.Reset();
            return;
        }
        panelClicks.Reset();
        uint time = BlankDesktop.GetMessageTime();
        if (edgeKind == 1)
            wallpaperClicks.Down(p.X, p.Y, time);
        else if (wallpaperClicks.Up(p.X, p.Y, time))
            QueueToggle();
    }
    bool ShouldShowOnReturn(bool home)
    {
        return !gestureHidden && home && (!onDesktop || WindowState == WindowState.Minimized) &&
               DateTime.UtcNow > skip && !locked;
    }
    void QueueToggle()
    {
        if (toggleQueued || !UsableGesture)
            return;
        toggleQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate {
                                   toggleQueued = false;
                                   if (UsableGesture)
                                       ToggleBlank();
                               }));
    }
    void ToggleBlankNow()
    {
        requestedFront = false;
        StopLaunchWatch();
        panelClicks.Reset();
        wallpaperClicks.Reset();
        if (!IsVisible || gestureHidden || WindowState == WindowState.Minimized || focus)
        {
            gestureHidden = false;
            if (focus)
                FocusMode(false);
            WindowState = WindowState.Normal;
            bool activate = ShowActivated;
            ShowActivated = false;
            if (!IsVisible)
                Show();
            ShowActivated = activate;
            if (activeDesk)
                SettlePanel();
            if (preview)
                Activate();
            onDesktop = true;
        }
        else
        {
            gestureHidden = true;
            FlushChanges();
            Hide();
            onDesktop = true;
        }
    }
    void ClearGestureState()
    {
        gestureHidden = false;
        panelClicks.Reset();
        wallpaperClicks.Reset();
    }
    void ToggleSetting()
    {
        cfg.doubleBlank = !cfg.doubleBlank;
        ConfigureGesture();
        Save();
        LayoutBoard();
    }
    IntPtr padHandle;
    Window demo;
    void StartGesturePreview()
    {
        if (!preview)
            return;
        var label = new TextBlock { Text = "双击此处模拟桌面空白处",
                                    FontSize = 17,
                                    Foreground = Brushes.White,
                                    HorizontalAlignment = HorizontalAlignment.Center,
                                    VerticalAlignment = VerticalAlignment.Center,
                                    IsHitTestVisible = false };
        demo = new Window { Title = "栖屿 · 空白区域测试",
                            Width = 600,
                            Height = 360,
                            WindowStartupLocation = WindowStartupLocation.CenterScreen,
                            Background = new SolidColorBrush(Color.FromRgb(28, 60, 76)),
                            Content = label,
                            ShowActivated = false };
        demo.Closed += delegate
        {
            if (!closing)
                Close();
        };
        Closing += delegate
        {
            if (demo.IsVisible)
                demo.Close();
        };
        demo.Show();
        padHandle = new WindowInteropHelper(demo).Handle;
        ConfigureGesture();
        LayoutBoard();
        Activate();
    }
}

using System;
using System.Runtime.InteropServices;
using System.Text;
public class Desk
{
    public delegate bool CB(IntPtr h, IntPtr a);
    [DllImport("user32.dll")]
    public static extern bool EnumWindows(CB cb, IntPtr a);
    [DllImport("user32.dll")]
    public static extern IntPtr FindWindowEx(IntPtr p, IntPtr after, string cls, string name);
    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")]
    public static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
    public static string Class(IntPtr h)
    {
        var sb = new StringBuilder(256);
        GetClassName(h, sb, 256);
        return sb.ToString();
    }
    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    public static extern bool ShowWindowAsync(IntPtr h, int n);
    [DllImport("user32.dll")]
    public static extern bool RegisterHotKey(IntPtr h, int id, uint m, uint k);
    [DllImport("user32.dll")]
    public static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr SHGetFileInfo(string path, uint attrs, out Info info, uint size, uint flags);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct Info
    {
        public IntPtr icon;
        public int index;
        public uint attr;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string display;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string type;
    }
    [DllImport("user32.dll")]
    public static extern bool DestroyIcon(IntPtr h);
    public static IntPtr List()
    {
#if QA_ISOLATED
        try
        {
            return new IntPtr(long.Parse(System.IO.File.ReadAllText(
                System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "mock-handle.txt"))));
        }
        catch
        {
            return IntPtr.Zero;
        }
#else
        IntPtr list = IntPtr.Zero;
        EnumWindows(delegate(IntPtr h, IntPtr unused) {
            if (Class(h) == "WorkerW" || Class(h) == "Progman")
            {
                var v = FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (v != IntPtr.Zero)
                    list = FindWindowEx(v, IntPtr.Zero, "SysListView32", null);
            }
            return list == IntPtr.Zero;
        }, IntPtr.Zero);
        return list;
#endif
    }
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")]
    static extern IntPtr GetAncestor(IntPtr window, uint relation);
    [DllImport("user32.dll")]
    static extern IntPtr GetWindow(IntPtr window, uint kind);
    [DllImport("user32.dll")]
    public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")]
    static extern IntPtr GetWindowLongPtr(IntPtr h, int index);
    const uint GW_HWNDNEXT = 2, GW_HWNDPREV = 3;
    const uint orderFlags = 0x0001 | 0x0002 | 0x0010 | 0x0200;
    public static bool Ahead(IntPtr first, IntPtr second)
    {
        if (first == IntPtr.Zero || second == IntPtr.Zero || first == second)
            return false;
        bool seen = false, foundBoth = false;
        EnumWindows(delegate(IntPtr h, IntPtr unused) {
            if (h == first)
                seen = true;
            if (h == second)
            {
                foundBoth = seen;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return foundBoth;
    }
    static bool IsInDesktopBand(IntPtr panel, IntPtr host, IntPtr decoration)
    {
        if (panel == IntPtr.Zero || host == IntPtr.Zero)
            return false;
        // A single native call in the usual case. Invisible helper HWNDs
        // between us and the desktop do not justify a redraw.
        var next = GetWindow(panel, GW_HWNDNEXT);
        for (int n = 0; n < 768 && next != IntPtr.Zero && next != panel; n++)
        {
            if (next == host)
                return true;
            if (next != decoration && IsWindowVisible(next) && !IsIconic(next))
                return false;
            next = GetWindow(next, GW_HWNDNEXT);
        }
        return false;
    }
    public static bool IsAtDesktop(IntPtr panel, IntPtr list, IntPtr decoration = default(IntPtr))
    {
        return list != IntPtr.Zero && IsInDesktopBand(panel, GetAncestor(list, 2), decoration);
    }
    public static void OnDesktop(IntPtr panel, IntPtr list, IntPtr decoration = default(IntPtr))
    {
#if !QA_ISOLATED
        if (panel == IntPtr.Zero || list == IntPtr.Zero || !IsWindowVisible(panel) || IsIconic(panel))
            return;
        var host = GetAncestor(list, 2);
        if (host == IntPtr.Zero || host == panel || IsInDesktopBand(panel, host, decoration))
            return;
        // HWND_BOTTOM never changes any other window's size, focus or topmost state.
        SetWindowPos(panel, new IntPtr(1), 0, 0, 0, 0, orderFlags);
        if (IsInDesktopBand(panel, host, decoration))
            return;
        // Some Explorer versions allow normal windows behind WorkerW.
        // Place our own HWND just before the icon host on those builds.
        var previous = GetWindow(host, GW_HWNDPREV);
        if (previous != panel && previous != IntPtr.Zero && !IsTopmost(previous))
            SetWindowPos(panel, previous, 0, 0, 0, 0, orderFlags);
#endif
    }
    public static bool IsTopmost(IntPtr h)
    {
        return (GetWindowLongPtr(h, -20).ToInt64() & 0x8) != 0;
    }
    public static bool AboveDesktop(IntPtr panel, IntPtr list)
    {
        return list != IntPtr.Zero && Ahead(panel, GetAncestor(list, 2));
    }
    public static void Restore(IntPtr h)
    {
        if (h != IntPtr.Zero && List() == h && !IsWindowVisible(h))
            ShowWindowAsync(h, 5);
    }
}

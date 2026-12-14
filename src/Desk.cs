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
    static bool AheadOfShell(IntPtr panel, IntPtr host)
    {
        bool seen = false;
        EnumWindows(delegate(IntPtr h, IntPtr unused) {
            if (h == panel)
                seen = true;
            return h != host && !seen;
        }, IntPtr.Zero);
        return seen;
    }
    public static void OnDesktop(IntPtr panel, IntPtr list)
    {
#if !QA_ISOLATED
        if (panel == IntPtr.Zero || list == IntPtr.Zero || !IsWindowVisible(panel))
            return;
        var host = GetAncestor(list, 2);
        if (host == IntPtr.Zero || host == panel)
            return;
        // Change only our own z-order, never the shell or the wallpaper.
        const uint flags = 0x0001 | 0x0002 | 0x0010 | 0x0200 | 0x4000;
        SetWindowPos(panel, new IntPtr(1), 0, 0, 0, 0, flags);
        if (!AheadOfShell(panel, host))
        {
            var previous = GetWindow(host, 3);
            if (previous != panel)
                SetWindowPos(panel, previous, 0, 0, 0, 0, flags);
        }
#endif
    }
    public static bool AboveDesktop(IntPtr panel, IntPtr list)
    {
        return list != IntPtr.Zero && AheadOfShell(panel, GetAncestor(list, 2));
    }
    public static void Restore(IntPtr h)
    {
        if (h != IntPtr.Zero && List() == h && !IsWindowVisible(h))
            ShowWindowAsync(h, 5);
    }
}

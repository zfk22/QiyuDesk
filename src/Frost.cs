using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using Wuc = Windows.UI.Composition;
using System.Numerics;

// One non-activating, input-transparent composition target, positioned just
// behind the WPF content. Only the rounded rectangles sample the background.
// No wallpaper files, desktop screenshots or polling of wallpaper frames.
sealed class FrostLayer : IDisposable
{
    [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICompositorDesktopInterop
    {
        void CreateDesktopWindowTarget(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool top, out IntPtr target);
    }
    [StructLayout(LayoutKind.Sequential)]
    struct QueueOptions
    {
        public int size, thread, apartment;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Data
    {
        public int attribute;
        public IntPtr pointer, size;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Bounds
    {
        public int l, t, r, b;
    }
    [DllImport("CoreMessaging.dll")]
    static extern int CreateDispatcherQueueController(QueueOptions opt, out IntPtr ctl);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateWindowEx(int ex, string cls, string title, uint style, int x, int y, int w, int h,
                                        IntPtr owner, IntPtr menu, IntPtr instance, IntPtr p);
    [DllImport("user32.dll")]
    static extern bool SetLayeredWindowAttributes(IntPtr w, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")]
    static extern bool SetWindowCompositionAttribute(IntPtr w, ref Data data);
    [DllImport("user32.dll")]
    static extern bool DestroyWindow(IntPtr w);
    [DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr w, int cmd);
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr w, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")]
    static extern IntPtr GetWindow(IntPtr w, int type);
    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr w, out Bounds r);
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr w, int key, ref int value, int len);
    [DllImport("ntdll.dll")]
    static extern int RtlGetVersion(IntPtr info);
    static int WindowsBuild()
    {
        IntPtr info = Marshal.AllocHGlobal(284);
        try
        {
            Marshal.WriteInt32(info, 284);
            return RtlGetVersion(info) == 0 ? Marshal.ReadInt32(info, 12) : 0;
        }
        finally
        {
            Marshal.FreeHGlobal(info);
        }
    }
    public static bool Available()
    {
        return !SystemParameters.HighContrast && !System.Windows.Forms.SystemInformation.TerminalServerSession &&
               Convert.ToInt32(
                   Registry.GetValue(
                       @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                       "EnableTransparency", 1) ??
                   1) != 0 &&
               WindowsBuild() >= 18362;
    }
    static bool HostBackdrop(IntPtr h)
    {
        if (WindowsBuild() >= 22000)
        {
            int enabled = 1;
            return DwmSetWindowAttribute(h, 17, ref enabled, 4) == 0;
        }
        // Windows 10 host backdrop. The full-window acrylic policy would also
        // blur the uncovered gaps. Only expose the backdrop to the compositor.
        var a = new Data { attribute = 19, pointer = Marshal.AllocHGlobal(16), size = new IntPtr(16) };
        try
        {
            Marshal.Copy(new int[] { 5, 0, 0, 0 }, 0, a.pointer, 4);
            return SetWindowCompositionAttribute(h, ref a);
        }
        finally
        {
            Marshal.FreeHGlobal(a.pointer);
        }
    }
    public IntPtr Handle { get; private set; }
    public bool Visible
    {
        get {
            return Handle != IntPtr.Zero && Desk.IsWindowVisible(Handle);
        }
    }
    public bool Under(IntPtr panel)
    {
        return Visible && GetWindow(panel, 2) == Handle;
    }
    public int Count
    {
        get {
            return count;
        }
    }
    int count;
    static Windows.System.DispatcherQueueController controller;
    Wuc.Compositor compositor;
    Wuc.Desktop.DesktopWindowTarget target;
    Wuc.ContainerVisual root;
    Wuc.CompositionBackdropBrush back;
    sealed class Slot : IDisposable
    {
        public Wuc.SpriteVisual sprite;
        public Wuc.CompositionRoundedRectangleGeometry geo;
        public Wuc.CompositionGeometricClip clip;
        public void Dispose()
        {
            if (sprite != null)
                sprite.Dispose();
            if (clip != null)
                clip.Dispose();
            if (geo != null)
                geo.Dispose();
        }
    }
    readonly List<Slot> shapes = new List<Slot>();
    public void Start()
    {
        if (controller == null && Windows.System.DispatcherQueue.GetForCurrentThread() == null)
        {
            IntPtr ctl;
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(
                new QueueOptions { size = 12, thread = 2, apartment = 2 }, out ctl));
            try
            {
                controller = (Windows.System.DispatcherQueueController)Marshal.GetObjectForIUnknown(ctl);
            }
            finally
            {
                Marshal.Release(ctl);
            }
        }
        // WS_EX_NOACTIVATE | NOREDIRECTIONBITMAP | LAYERED | TOOLWINDOW | TRANSPARENT
        Handle = CreateWindowEx(0x082800A0, "Static", "", 0x80000000, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero,
                                IntPtr.Zero, IntPtr.Zero);
        if (Handle == IntPtr.Zero || !SetLayeredWindowAttributes(Handle, 0, 255, 2) || !HostBackdrop(Handle))
            throw new InvalidOperationException("Host backdrop unavailable");
        compositor = new Wuc.Compositor();
        IntPtr ptr;
        ((ICompositorDesktopInterop)(object)compositor).CreateDesktopWindowTarget(Handle, false, out ptr);
        try
        {
            target = (Wuc.Desktop.DesktopWindowTarget)Marshal.GetObjectForIUnknown(ptr);
        }
        finally
        {
            Marshal.Release(ptr);
        }
        root = compositor.CreateContainerVisual();
        target.Root = root;
        back = compositor.CreateHostBackdropBrush();
    }
    internal bool MatchesOpacity(float value)
    {
        for (int i = 0; i < count; i++)
            if (Math.Abs(shapes[i].sprite.Opacity - value) > .001f)
                return false;
        return count > 0;
    }
    public void Strength(int strength, int opacity)
    {
        float fraction = Math.Min(1, Math.Max(0, strength / 100f));
        float glass = fraction * Math.Min(1, opacity / 25f);
        for (int i = 0; i < count; i++)
        {
            var sh = shapes[i];
            sh.sprite.Opacity = glass;
        }
    }
    public void Layout(IntPtr panel, List<GlassBorder> frames, int strength, int opacity)
    {
        Bounds r;
        if (!GetWindowRect(panel, out r))
        {
            Hide();
            return;
        }
        count = 0;
        foreach (var b in frames)
        {
            var pos = b.PointToScreen(new Point(0, 0));
            var end = b.PointToScreen(new Point(b.ActualWidth, b.ActualHeight));
            float sx = (float)(end.X - pos.X), sy = (float)(end.Y - pos.Y);
            if (sx < 3 || sy < 3)
                continue;
            if (shapes.Count <= count)
            {
                var obj = new Slot();
                shapes.Add(obj);
                obj.sprite = compositor.CreateSpriteVisual();
                obj.geo = compositor.CreateRoundedRectangleGeometry();
                obj.clip = compositor.CreateGeometricClip(obj.geo);
                obj.sprite.Clip = obj.clip;
                obj.sprite.Brush = back;
                root.Children.InsertAtTop(obj.sprite);
            }
            var slot = shapes[count++];
            float radius = (float)Math.Max(
                0, Math.Min(Math.Min(sx, sy) / 2, b.CornerRadius.TopLeft * sx / b.ActualWidth) - .5);
            var size = new Vector2(sx - 1, sy - 1);
            slot.sprite.Offset = new Vector3((float)(pos.X - r.l) + .5f, (float)(pos.Y - r.t) + .5f, 0);
            slot.sprite.Size = size;
            slot.geo.Size = size;
            slot.geo.CornerRadius = new Vector2(radius);
            slot.sprite.IsVisible = true;
        }
        for (int i = count; i < shapes.Count; i++)
            shapes[i].sprite.IsVisible = false;
        Strength(strength, opacity);
        if (count == 0 || strength <= 0)
        {
            Hide();
            return;
        }
        // Only adjust this private layer, never an application or Explorer HWND.
        if (!SetWindowPos(Handle, panel, r.l, r.t, r.r - r.l, r.b - r.t, 0x0250))
            Hide();
    }
    public void Align(IntPtr panel)
    {
        if (Visible && GetWindow(panel, 2) != Handle)
            if (!SetWindowPos(Handle, panel, 0, 0, 0, 0, 0x0213))
                Hide();
    }
    public void Hide()
    {
        if (Visible)
            ShowWindow(Handle, 0);
    }
    public void Dispose()
    {
        Hide();
        try
        {
            if (target != null)
                target.Root = null;
            if (root != null)
                root.Children.RemoveAll();
            foreach (var s in shapes)
                s.Dispose();
            shapes.Clear();
            if (back != null)
                back.Dispose();
            if (root != null)
                root.Dispose();
            if (target != null)
                target.Dispose();
            if (compositor != null)
                compositor.Dispose();
        }
        finally
        {
            if (Handle != IntPtr.Zero)
                DestroyWindow(Handle);
            Handle = IntPtr.Zero;
        }
    }
}

partial class Qiyu
{
    FrostLayer frost;
#if !QA_ISOLATED
    bool frostPending;
#endif
    bool frostOff;
    IntPtr FrostHandle
    {
        get {
            return frost != null ? frost.Handle : IntPtr.Zero;
        }
    }
    bool ShowFrost
    {
        get {
            return !closing && IsVisible && !gestureHidden && WindowState != WindowState.Minimized &&
                   cfg.frost > 0 && cfg.opacity > 0 && hwnd != IntPtr.Zero;
        }
    }
    void CollectGlass(FrameworkElement element, List<GlassBorder> list)
    {
        if (element == null || !element.IsVisible)
            return;
        var b = element as GlassBorder;
        if (b != null)
        {
            if (b != toast && b.skin != prefsSkin && b.ActualWidth > 1 && b.ActualHeight > 1)
                list.Add(b);
            return;
        }
        var p = element as Panel;
        if (p != null)
            foreach (UIElement child in p.Children)
                CollectGlass(child as FrameworkElement, list);
    }
    void RemoveFrost()
    {
        if (frost == null)
            return;
        var old = frost;
        frost = null;
        try
        {
            old.Dispose();
        }
        catch (Exception e)
        {
            Log("FrostClose", e);
        }
    }
    void FrostFailed(Exception e)
    {
        frostOff = true;
        RemoveFrost();
        Log("Frost", e);
    }
    void QueueFrost()
    {
#if !QA_ISOLATED
        if (!ShowFrost)
        {
            if (frost != null)
                frost.Hide();
            return;
        }
        if (frostPending || frostOff || Dispatcher.HasShutdownStarted)
            return;
        frostPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate {
                                   frostPending = false;
                                   if (!ShowFrost || frostOff)
                                       return;
                                   try
                                   {
                                       var cards = new List<GlassBorder>();
                                       CollectGlass(root, cards);
                                       if (cards.Count == 0)
                                       {
                                           if (frost != null)
                                               frost.Hide();
                                           return;
                                       }
                                       if (frost == null)
                                       {
                                           if (!FrostLayer.Available())
                                           {
                                               frostOff = true;
                                               return;
                                           }
                                           frost = new FrostLayer();
                                           frost.Start();
                                       }
                                       frost.Layout(hwnd, cards, cfg.frost, cfg.opacity);
                                   }
                                   catch (Exception e)
                                   {
                                       FrostFailed(e);
                                   }
                               }));
#endif
    }
    void AlignFrost()
    {
        if (frost == null)
            return;
        if (!ShowFrost)
        {
            frost.Hide();
            return;
        }
        if (!frost.Visible)
        {
            QueueFrost();
            return;
        }
        frost.Align(hwnd);
    }
    void SetFrostStrength()
    {
        if (!ShowFrost)
        {
            if (frost != null)
                frost.Hide();
            return;
        }
        if (frost == null || !frost.Visible)
        {
            QueueFrost();
            return;
        }
        try
        {
            frost.Strength(cfg.frost, cfg.opacity);
        }
        catch (Exception e)
        {
            FrostFailed(e);
        }
    }
    void FrostChanged()
    {
        if (closing)
            return;
        frostOff = false;
        RemoveFrost();
        QueueFrost();
    }
}

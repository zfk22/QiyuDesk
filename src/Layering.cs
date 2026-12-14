using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.IO;

partial class Qiyu
{
    // The normal panel lives immediately above the desktop. Only a deliberate
    // hotkey/tray request may temporarily put it above application windows.
    bool requestedFront, applyingOrder, orderPending;
    DispatcherTimer launchWatch;
    int checksLeft;
    bool AtDesktop
    {
        get {
            return activeDesk && !requestedFront && !closing && hwnd != IntPtr.Zero && watched != IntPtr.Zero;
        }
    }

    void SettlePanel()
    {
        if (!AtDesktop || !IsVisible || WindowState == WindowState.Minimized || applyingOrder || gestureHidden)
            return;
        applyingOrder = true;
        try
        {
            Desk.OnDesktop(hwnd, watched, FrostHandle);
            AlignFrost();
        }
        finally
        {
            applyingOrder = false;
        }
    }
    void QueueSettle()
    {
        if (orderPending || !AtDesktop || applyingOrder || Dispatcher.HasShutdownStarted)
            return;
        orderPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate {
                                   orderPending = false;
                                   SettlePanel();
                               }));
    }
    void OnPanelActivated(object sender, EventArgs e)
    {
        if (AtDesktop)
            QueueSettle();
        else
            QueueFrost();
    }
    void OnPanelDeactivated(object sender, EventArgs e)
    {
        requestedFront = false;
        QueueSettle();
    }

    void KeepWindowPosition(int msg, IntPtr parameter)
    {
        if (!AtDesktop || applyingOrder || parameter == IntPtr.Zero)
            return;
        // WM_WINDOWPOSCHANGING precedes ordinary mouse activation. Preserve
        // our current Z order without suppressing input, size or focus changes.
        if (msg == 0x0046)
        {
            int offset = 2 * IntPtr.Size + 16;
            int flags = Marshal.ReadInt32(parameter, offset);
            const int noZOrder = 0x0004;
            if ((flags & noZOrder) == 0)
            {
                Marshal.WriteInt32(parameter, offset, flags | noZOrder);
                QueueSettle();
            }
        }
        else if (msg == 0x0047)
        {
            // An application may ask Windows to skip WM_WINDOWPOSCHANGING.
            int flags = Marshal.ReadInt32(parameter, 2 * IntPtr.Size + 16);
            if ((flags & 0x0004) == 0)
                QueueSettle();
        }
    }
    void StopLaunchWatch()
    {
        if (launchWatch != null)
            launchWatch.Stop();
        checksLeft = 0;
    }
    void StartLaunchWatch()
    {
        if (!AtDesktop || !IsVisible)
            return;
        if (launchWatch == null)
        {
            launchWatch = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
            launchWatch.Interval = TimeSpan.FromMilliseconds(85);
            launchWatch.Tick += delegate
            {
                if (!AtDesktop || !IsVisible || checksLeft <= 0)
                {
                    StopLaunchWatch();
                    return;
                }
                checksLeft--;
                SettlePanel();
                if (checksLeft == 0)
                    StopLaunchWatch();
            };
        }
        checksLeft = 14;
        launchWatch.Start();
    }
    void HandOff(Action open)
    {
        // ShellExecute can hand off to a running single instance or a launcher
        // which later creates its own login dialog. Do not rely on a process ID.
        requestedFront = false;
        FlushChanges();
        SettlePanel();
        try
        {
            open();
        }
        finally
        {
            SettlePanel();
            QueueSettle();
            StartLaunchWatch();
        }
    }
    static void RunShell(ProcessStartInfo command)
    {
        using (var child = Process.Start(command)) {}
    }
    void MonitorLayer()
    {
        if (!activeDesk)
            return;
        if (requestedFront)
        {
            if (!IsActive || Desk.GetForegroundWindow() != hwnd)
                requestedFront = false;
            else
                return;
        }
        SettlePanel();
    }
}

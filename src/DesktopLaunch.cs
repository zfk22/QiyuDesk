using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

partial class Qiyu
{
    // An installer or command runner can own a temporary job for all its children.
    // Only leave the specific lifetime-only job whose owner explicitly permits it.
    const uint JobKillOnClose = 0x2000, JobAllowsIndependentChild = 0x0800;
    const uint CreateIndependentChild = 0x01000000; // CREATE_BREAKAWAY_FROM_JOB
    const int JobObjectBasicLimitInformation = 2;
    const string DesktopChild = "--qiyu-session";
    static string launchMode = "direct", exitReason = "window";
    static int desktopPid;

    [StructLayout(LayoutKind.Sequential)]
    struct BasicJobLimits
    {
        public long processTime, jobTime;
        public uint flags;
        public UIntPtr minWorkingSet, maxWorkingSet;
        public uint activeProcessLimit;
        public UIntPtr affinity;
        public uint priority, scheduling;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct StartupInfo
    {
        public int size;
        public IntPtr reserved, desktop, title;
        public uint x, y, width, height, cols, rows, fill, flags;
        public ushort show, reservedLength;
        public IntPtr reservedData, input, output, error;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct ChildInfo
    {
        public IntPtr process, thread;
        public uint processId, threadId;
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool QueryInformationJobObject(IntPtr job, int infoClass, out BasicJobLimits limits,
                                                 int size, IntPtr returned);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool IsProcessInJob(IntPtr process, IntPtr job, out bool inJob);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    static extern bool CreateProcessW(string application, StringBuilder command, IntPtr processAttributes,
                                      IntPtr threadAttributes, bool inheritHandles, uint flags,
                                      IntPtr environment, string directory, ref StartupInfo startup, out ChildInfo info);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);

    static string JobState()
    {
        using (var self = Process.GetCurrentProcess())
        {
            bool member;
            if (!IsProcessInJob(self.Handle, IntPtr.Zero, out member))
                return "unknown";
            if (!member)
                return "none";
            BasicJobLimits limits;
            return TryJobLimits(out limits) ? "0x" + limits.flags.ToString("X") : "member";
        }
    }
    static bool TryJobLimits(out BasicJobLimits limits)
    {
        return QueryInformationJobObject(IntPtr.Zero, JobObjectBasicLimitInformation, out limits,
                                         Marshal.SizeOf(typeof(BasicJobLimits)), IntPtr.Zero);
    }
    static bool CanLaunchIndependently(string[] args, uint limits)
    {
        if (limits != (JobKillOnClose | JobAllowsIndependentChild))
            return false;
        // No forwarding of arbitrary arguments, guard, test, preview or child invocations.
        foreach (var arg in args)
            if (arg != "--startup" && arg != "--verify-start" && arg != "--safe-mode")
                return false;
        return true;
    }
    static bool StartDesktopSession(string[] args)
    {
        if (Array.IndexOf(args, DesktopChild) >= 0)
        {
            launchMode = "independent";
            return false;
        }
#if QA_ISOLATED
        // Normal QA cases need a directly owned process. The lifetime test exercises the release path.
        if (!checkStart)
            return false;
#endif
        try
        {
            BasicJobLimits limits;
            if (Debugger.IsAttached || !TryJobLimits(out limits) || !CanLaunchIndependently(args, limits.flags))
                return false;

            // A second launch should signal the existing desktop without creating another child.
            EventWaitHandle existing;
            if (EventWaitHandle.TryOpenExisting(session, out existing))
            {
                existing.Dispose();
                return false;
            }
            // Relaunch this exact binary under the same user, at most once, before touching icons or settings.
            var argsForChild = new StringBuilder("\"" + exe + "\" " + DesktopChild);
            if (Array.IndexOf(args, "--startup") >= 0)
                argsForChild.Append(" --startup");
            if (checkStart)
                argsForChild.Append(" --verify-start");
            if (Array.IndexOf(args, "--safe-mode") >= 0)
                argsForChild.Append(" --safe-mode");
            var start = new StartupInfo { size = Marshal.SizeOf(typeof(StartupInfo)) };
            ChildInfo child;
            if (!CreateProcessW(exe, argsForChild, IntPtr.Zero, IntPtr.Zero, false, CreateIndependentChild,
                                IntPtr.Zero, Path.GetDirectoryName(exe), ref start, out child))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            CloseHandle(child.thread);
            CloseHandle(child.process);
            return true;
        }
        catch (Exception error)
        {
            // A failed handoff must not prevent a regular, user-controlled launch.
            launchMode = "fallback";
            Log("Launch", error);
            return false;
        }
    }

    // Only the active instance writes this small local log. A forced termination cannot run a finally block.
    static void RecordLifetime(string state)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "lifetime.log");
            if (File.Exists(path) && new FileInfo(path).Length > 32768)
                File.WriteAllText(path, "");
            File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " +
                               typeof(Qiyu).Assembly.GetName().Version + " pid=" + desktopPid + " " +
                               state + Environment.NewLine);
        }
        catch (Exception) { /* Diagnostics must not affect login or exit. */ }
    }
    void ExitFromMenu()
    {
        exitReason = "menu";
        Close();
    }
}

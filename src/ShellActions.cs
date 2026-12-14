using System;
using System.IO;
using System.Text;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text.RegularExpressions;

enum OpenMode
{
    Normal,
    ChooseApp,
    Administrator
}

// Read a shortcut only when its menu is requested. Do not resolve, modify or
// run a shortcut while discovering which commands make sense for its target.
sealed class ShellTarget
{
    public string ChoiceFile { get; private set; }
    public string AdminItem { get; private set; }
    public string TargetPath { get; private set; }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class LinkObject
    {
    }
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLinkW
    {
        [PreserveSig]
        int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int size, IntPtr findData,
                    uint flags);
        void GetIDList(out IntPtr list);
        void SetIDList(IntPtr list);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int size);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int size);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int size);
    }
    static string LinkPath(string path, out string explorerArgs)
    {
        explorerArgs = "";
        object obj = new LinkObject();
        try
        {
            ((IPersistFile)obj).Load(path, 0);
            var link = (IShellLinkW)obj;
            var value = new StringBuilder(32768);
            const uint SLGP_RAWPATH = 4;
            if (link.GetPath(value, value.Capacity, IntPtr.Zero, SLGP_RAWPATH) != 0 || value.Length == 0)
                return null;
            string result = Environment.ExpandEnvironmentVariables(value.ToString());
            if (IsExplorer(result))
            {
                value.Length = 0;
                link.GetArguments(value, value.Capacity);
                explorerArgs = value.ToString();
            }
            return result;
        }
        finally
        {
            Marshal.FinalReleaseComObject(obj);
        }
    }
    static bool IsExplorer(string path)
    {
        return string.Equals(
            path, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
            StringComparison.OrdinalIgnoreCase);
    }
    internal static string AppIdentity(string args)
    {
        // A shell namespace target is a single app identity, never a command line.
        string text = (args ?? "").Trim();
        if (text.Length >= 2 && text[0] == '"' && text[text.Length - 1] == '"')
            text = text.Substring(1, text.Length - 2);
        return Regex.IsMatch(text, @"\Ashell:AppsFolder\\[A-Za-z0-9._-]+![A-Za-z0-9._-]+\z",
                             RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
                   ? text
                   : null;
    }
    public static ShellTarget Describe(Item item)
    {
        var result = new ShellTarget();
        if (item == null || item.folder || string.IsNullOrEmpty(item.path))
            return result;
        string target = item.path;
        bool link = string.Equals(Path.GetExtension(target), ".lnk", StringComparison.OrdinalIgnoreCase);
        if (link)
        {
            string explorerArgs;
            try
            {
                target = LinkPath(target, out explorerArgs);
            }
            catch (COMException)
            {
                return result;
            }
            catch (IOException)
            {
                return result;
            }
            catch (UnauthorizedAccessException)
            {
                return result;
            }
            catch (ArgumentException)
            {
                return result;
            }
            if (string.IsNullOrEmpty(target))
                return result;
            if (IsExplorer(target))
            {
                result.TargetPath = target;
                result.AdminItem = AppIdentity(explorerArgs);
                return result;
            }
            if (!Path.IsPathRooted(target) || target.StartsWith(@"\\", StringComparison.Ordinal))
                return result;
            if (Directory.Exists(target))
                return result;
        }
        result.TargetPath = target;
        string ext = Path.GetExtension(target).ToLowerInvariant();
        switch (ext)
        {
        case ".exe":
        case ".com":
        case ".msc":
        case ".cpl":
            result.AdminItem = item.path;
            break;
        case ".bat":
        case ".cmd":
            result.AdminItem = item.path;
            result.ChoiceFile = target;
            break;
        case ".lnk":
        case ".url":
        case ".website":
        case ".appref-ms":
        case ".pif":
        case ".scr":
            break;
        default:
            result.ChoiceFile = target;
            break;
        }
        return result;
    }
    public string For(OpenMode mode)
    {
        return mode == OpenMode.ChooseApp ? ChoiceFile : mode == OpenMode.Administrator ? AdminItem : null;
    }
}

// These operations are only reached through an explicit menu command. Windows
// owns both dialogs. No default association or permanent elevation is written.
static class SystemOpen
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct OpenAsInfo
    {
        public string File, Class;
        public uint Flags;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct ExecuteInfo
    {
        public int Size;
        public uint Mask;
        public IntPtr Owner;
        public string Verb, File, Parameters, Directory;
        public int Show;
        public IntPtr Instance, IdList, Class, Key;
        public uint HotKey;
        public IntPtr Icon, Process;
    }
    [DllImport("shell32.dll", ExactSpelling = true)]
    static extern int SHOpenWithDialog(IntPtr owner, [In] ref OpenAsInfo info);
    [DllImport("shell32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    static extern bool ShellExecuteExW(ref ExecuteInfo info);
    internal static OpenAsInfo Picker(string file)
    {
        const uint OAIF_EXEC = 0x00000004;
        return new OpenAsInfo { File = file, Flags = OAIF_EXEC };
    }
    internal static ExecuteInfo Administrator(IntPtr owner, string file)
    {
        // Let the Shell invoke the native 'runas' verb on the original link.
        // This keeps its own working directory, arguments and window settings.
        const uint SEE_MASK_INVOKEIDLIST = 0x0000000C;
        return new ExecuteInfo { Size = Marshal.SizeOf(typeof(ExecuteInfo)),
                                 Mask = SEE_MASK_INVOKEIDLIST,
                                 Owner = owner,
                                 Verb = "runas",
                                 File = file,
                                 Show = 1 };
    }
    internal static bool Cancelled(Exception error)
    {
        var win = error as Win32Exception;
        return error is OperationCanceledException || (win != null && win.NativeErrorCode == 1223) ||
               error.HResult == unchecked((int)0x800704C7) || error.HResult == unchecked((int)0x80004004);
    }
    internal static void CheckPickerResult(int hr)
    {
        if (hr == 1 || hr == unchecked((int)0x800704C7) || hr == unchecked((int)0x80004004))
            throw new OperationCanceledException();
        if (hr < 0)
            Marshal.ThrowExceptionForHR(hr, new IntPtr(-1));
    }
    internal static void Invoke(IntPtr owner, OpenMode mode, string path)
    {
        if (string.IsNullOrEmpty(path))
            throw new ArgumentException("项目已更改，请重新打开右键菜单。");
        if (mode == OpenMode.ChooseApp)
        {
            var info = Picker(path);
            CheckPickerResult(SHOpenWithDialog(owner, ref info));
        }
        else if (mode == OpenMode.Administrator)
        {
            var info = Administrator(owner, path);
            if (!ShellExecuteExW(ref info))
            {
                int code = Marshal.GetLastWin32Error();
                throw new Win32Exception(code == 0 ? 1155 : code);
            }
        }
        else
            throw new ArgumentOutOfRangeException("mode");
    }
}

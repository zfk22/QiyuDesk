using System;
using System.Runtime.InteropServices;
using System.Text;
public class Desk {
 public delegate bool CB(IntPtr h,IntPtr a);
 [DllImport("user32.dll")] public static extern bool EnumWindows(CB cb,IntPtr a);
 [DllImport("user32.dll")] public static extern IntPtr FindWindowEx(IntPtr p,IntPtr after,string cls,string name);
 [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")] public static extern int GetClassName(IntPtr h,StringBuilder sb,int n);
 [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
 public static string Class(IntPtr h){var sb=new StringBuilder(256);GetClassName(h,sb,256);return sb.ToString();}
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr h,int n);
 [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h,int id,uint m,uint k);
 [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h,int id);
 [DllImport("shell32.dll",CharSet=CharSet.Unicode)] public static extern IntPtr SHGetFileInfo(string path,uint attrs,out Info info,uint size,uint flags);
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] public struct Info{
 public IntPtr icon; public int index;public uint attr;
 [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string display;
 [MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)]public string type;}
 [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
 public static IntPtr List(){IntPtr list=IntPtr.Zero;
 EnumWindows(delegate(IntPtr h,IntPtr unused){
 if(Class(h)=="WorkerW"||Class(h)=="Progman"){
 var v=FindWindowEx(h,IntPtr.Zero,"SHELLDLL_DefView",null);
 if(v!=IntPtr.Zero) list=FindWindowEx(v,IntPtr.Zero,"SysListView32",null);}
 return list==IntPtr.Zero;},IntPtr.Zero);return list;}
 public static void Restore(IntPtr h){if(h!=IntPtr.Zero&&List()==h&&!IsWindowVisible(h))ShowWindowAsync(h,5);}
}

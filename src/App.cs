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
using Forms=System.Windows.Forms;
using Path=System.IO.Path;
using Microsoft.Win32;
using System.Runtime.InteropServices;
[assembly:System.Reflection.AssemblyTitle("栖屿桌面")]
[assembly:System.Reflection.AssemblyVersion("1.0.0.0")]
public class Item{
 public string path,name,group,auto,initials;public DateTime time;public bool folder;
 public string Display{get{return Regex.Replace(name,@"\.(lnk|url)$","",RegexOptions.IgnoreCase);}}
}
public class Rule{public string path,group;}
public class Config{
 public List<string> pins=new List<string>(),custom=new List<string>();
 public List<Rule> rules=new List<Rule>();
 public bool compact=true;
 public bool autoDesk,light,single,initialized;
 public int opacity=86;
}
class Qiyu:Window{
 static string exe=Forms.Application.ExecutablePath;
 static bool test;
 static string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QiyuDesk");
 static string file{get{return Path.Combine(dir,"layout.xml");}}
 static XmlSerializer xml=new XmlSerializer(typeof(Config));
 static string session="Local\\QiyuDesk_13D2";
 static EventWaitHandle wake;
 static void Guard(string[] args){
 var h=new IntPtr(long.Parse(args[2]));
 bool changed=false;try{using(var p=Process.GetProcessById(int.Parse(args[1])))
 using(var stop=EventWaitHandle.OpenExisting(args[3])){
 if(Desk.List()!=h||!Desk.IsWindowVisible(h))return;
 changed=Desk.ShowWindowAsync(h,0);
 while(!p.WaitForExit(250)&&!stop.WaitOne(0)){}
 }}finally{if(changed)Desk.Restore(h);}
 }
 [STAThread]public static void Main(string[] args){
 try{
 if(args.Length==4&&args[0]=="--guard"){Guard(args);return;}
 test=args.Contains("--test");if(test){dir=Path.GetFullPath("testdata");session+="test";}
 bool created;wake=new EventWaitHandle(false,EventResetMode.AutoReset,session,out created);
 if(!created){wake.Set();return;}
 var app=new Application();
 app.Run(new Qiyu(args.Contains("--startup")));
 }catch(Exception e){if(test)File.WriteAllText("error.log",e.ToString());else if(!args.Contains("--guard"))MessageBox.Show(e.Message,"栖屿桌面");}
 }
 Config cfg=new Config();
 string[] basics={"项目文件夹","文档与资料","开发与网络","日常应用","游戏娱乐","创作与工具"};
 string[] glyph={"\uE838","\uE8A5","\uE943","\uECAA","\uE7FC","\uE790"};
 string[] colors={"#FFD48D","#96CAFF","#86E0D1","#C4B4FF","#FFACAF","#B8E39D"};
 string[] roots={Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)};
 List<Item> items=new List<Item>();
 Dictionary<string,int> pages=new Dictionary<string,int>();
 Dictionary<string,ImageSource> cache=new Dictionary<string,ImageSource>();
 List<FileSystemWatcher> watchers=new List<FileSystemWatcher>();
 Forms.NotifyIcon tray;
 EventWaitHandle stop;
 Process helper;
 IntPtr watched;
 DateTime checkAt;
 IntPtr hwnd;
 volatile bool dirty;
 bool hot,focus,activeDesk,started,closing,setup,locked;
 string detail="",query="",notice="";
 DateTime expiry,skip;
 int board;
 Grid root=new Grid(),body=new Grid();
 TextBlock clock,date,status;
 TextBox search;
 DispatcherTimer timer=new DispatcherTimer();
 Brush ink,muted,panel,hover,accent,edge;
 Brush B(string hex){return (Brush)new BrushConverter().ConvertFromString(hex);}
 void Palette(){
 ink=B(cfg.light?"#102C37":"#F5F9FC");muted=B(cfg.light?"#395565":"#BFD0DC");
 accent=B(cfg.light?"#006957":"#8AE7CF");
 edge=B(cfg.light?"#550F3744":"#38FFFFFF");hover=B(cfg.light?"#25135769":"#24FFFFFF");
 panel=B("#"+(cfg.opacity*255/100).ToString("X2")+(cfg.light?"F5FAFF":"10212F"));
 }
 void LoadConfig(){
 Directory.CreateDirectory(dir);if(!File.Exists(file))return;
 try{using(var f=File.OpenRead(file))cfg=(Config)xml.Deserialize(f);}
 catch{File.Copy(file,file+".damaged."+DateTime.Now.Ticks);cfg=new Config();}
 cfg.opacity=Math.Max(55,Math.Min(98,cfg.opacity));
 }
 void Save(){
 try{using(var f=File.Create(file+".tmp"))xml.Serialize(f,cfg);
 if(File.Exists(file))File.Replace(file+".tmp",file,file+".bak");else File.Move(file+".tmp",file);}
 catch(Exception e){Tell("布局未能保存  "+e.Message);}
 }
 string Classify(Item i){
 if(i.folder)return basics[0];
 string n=i.name.ToLowerInvariant(),ext=Path.GetExtension(n);
 if(ext==".pkt"||Regex.IsMatch(n,"^(linux|sed|mysql)|网络实训|拓扑|web集群"))return basics[2];
 if(Regex.IsMatch(ext,@"^\.(docx?|dotx?|pptx?|xlsx?|pdf|txt|md|csv|rtf|et|wps|zip|rar|7z)$"))return basics[1];
 if(Regex.IsMatch(n,"studio code|gns3|packet tracer|pycharm|vmware|securecrt|winscp|putty|phpstudy|openfrp|开发者|nmap|dreamweaver|clash|atrust|锐捷|t3 code|python"))return basics[2];
 if(Regex.IsMatch(n,"steam|游戏|英雄联盟|wegame|riot|epic|league|pico park|无畏|黑盒|双影|ori and|加速器|模拟器|wallpaper engine"))return basics[4];
 if(Regex.IsMatch(n,"adobe|剪映|录制|geforce|g hub|vgn|visio|typora|libreoffice|内存|mem reduct|itop|电脑管家|向日葵|todesk|codex|chatppt")||!Regex.IsMatch(ext,@"^\.(lnk|url)$"))return basics[5];
 return basics[3];}
 static readonly int[] bounds={-20319,-20284,-19776,-19219,-18711,-18527,-18240,-17923,-17418,-16475,-16213,-15641,-15166,-14923,-14915,-14631,-14150,-14091,-13319,-12839,-12557,-11848,-11056};
 static string Initials(string s){
 var sb=new System.Text.StringBuilder();var gb=System.Text.Encoding.GetEncoding(936);
 foreach(char ch in s){
 if(ch<128){if(char.IsLetterOrDigit(ch))sb.Append(ch);continue;}
 var a=gb.GetBytes(new[]{ch});if(a.Length!=2)continue;int code=a[0]*256+a[1]-65536;
 if(code> -10247)continue;
 for(int j=bounds.Length-1;j>=0;j--)if(code>=bounds[j]){sb.Append("abcdefghjklmnopqrstwxyz"[j]);break;}
 }return sb.ToString();}
 void Scan(){
 var list=new List<Item>();bool failed=false;
 foreach(string d in roots.Distinct())try{
 foreach(var f in new DirectoryInfo(d).EnumerateFileSystemInfos())try{
 if((f.Attributes&(FileAttributes.Hidden|FileAttributes.System))!=0||f.Name.StartsWith("~$"))continue;
 var i=new Item{path=f.FullName,name=f.Name,time=f.LastWriteTime,folder=(f.Attributes&FileAttributes.Directory)!=0};
 i.initials=Initials(i.Display);i.auto=Classify(i);var r=cfg.rules.FirstOrDefault(q=>q.path==i.path);
 i.group=r==null||!Groups().Contains(r.group)?i.auto:r.group;list.Add(i);
 }catch{failed=true;}
 }catch{failed=true;}
 items=list.OrderByDescending(i=>i.time).ThenBy(i=>i.name).ToList();
 if(!cfg.initialized){
 foreach(string n in new[]{"Codex","微信","Google Chrome","剪映专业版","百度网盘","Visual Studio Code","QQ","Typora"}){
 var i=items.FirstOrDefault(v=>v.Display==n);if(i!=null)cfg.pins.Add(i.path);}
 cfg.initialized=true;Save();}
 if(failed)Tell("部分项目无法读取，可按 F5 重试");
 }
 List<string> Groups(){return basics.Concat(cfg.custom).ToList();}
 void Watch(){
 foreach(var d in roots)try{var w=new FileSystemWatcher(d);
 w.Created+=Change;w.Deleted+=Change;w.Renamed+=Change;w.Changed+=Change;w.Error+=delegate{dirty=true;};
 w.EnableRaisingEvents=true;watchers.Add(w);}catch{}
 }
 void Change(object o,FileSystemEventArgs a){dirty=true;}
 void Tell(string s){notice=s;expiry=DateTime.Now.AddSeconds(4);Status();}
 bool Itop(){var ps=Process.GetProcessesByName("iEasyDesk");foreach(var p in ps)p.Dispose();return ps.Length>0;}
 void Status(){if(status!=null)status.Text=DateTime.Now<expiry?notice:
 (activeDesk?"桌面模式":"预览模式")+"   ·   "+items.Count+" 项    /    "+(hot?"Ctrl + Alt + Space 唤起":"双击托盘唤起")+"    /    F8 留白";}

 Qiyu(bool startup){
 Title="栖屿桌面";WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
 ResizeMode=ResizeMode.NoResize;ShowInTaskbar=false;FontFamily=new FontFamily("Microsoft YaHei UI");
 LoadConfig();Scan();Fit();Content=root;Palette();
 SourceInitialized+=delegate{
 hwnd=new WindowInteropHelper(this).Handle;
 HwndSource.FromHwnd(hwnd).AddHook(Hook);
 hot=!test&&Desk.RegisterHotKey(hwnd,17,0x4003,32);
 };
 Loaded+=delegate{
 if(started)return;started=true;
 if(!test){
 tray=new Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(exe),Text="栖屿桌面 · 双击唤起",Visible=true};
 tray.DoubleClick+=delegate{Reveal();};
 var m=new Forms.ContextMenuStrip();tray.ContextMenuStrip=m;
 m.Items.Add("打开栖屿",null,delegate{Reveal();});
 m.Items.Add("留白 / 展开",null,delegate{Show();Activate();FocusMode(!focus);});
 m.Items.Add("设置",null,delegate{Reveal();Settings();});
 m.Items.Add("恢复原桌面",null,delegate{Release();HidePanel();});
 m.Items.Add("退出栖屿",null,delegate{Close();});
 Watch();SystemParameters.StaticPropertyChanged+=ScreenChange;
 if(cfg.autoDesk)EnableDesk(false);}
 LayoutBoard();
 if(test){RunTests();return;}
 if(startup&&!activeDesk)HidePanel();
 else if(Itop()&&!startup)Welcome();
 timer.Interval=TimeSpan.FromMilliseconds(400);timer.Tick+=Tick;timer.Start();
 };
 PreviewKeyDown+=Keys;
 Closing+=delegate{closing=true;timer.Stop();SystemParameters.StaticPropertyChanged-=ScreenChange;
 if(hot)Desk.UnregisterHotKey(hwnd,17);StopGuard();
 if(tray!=null){tray.Visible=false;tray.Dispose();}foreach(var w in watchers)w.Dispose();};
 }
 void Fit(){var r=SystemParameters.WorkArea;Left=r.Left+10;Top=r.Top+10;Width=r.Width-20;Height=r.Height-20;}
 void ScreenChange(object o,System.ComponentModel.PropertyChangedEventArgs e){if(e.PropertyName=="WorkArea")Dispatcher.BeginInvoke(new Action(delegate{Fit();LayoutBoard();}));}
 IntPtr Hook(IntPtr w,int msg,IntPtr a,IntPtr b,ref bool handled){
 if(msg==0x312&&a.ToInt32()==17){handled=true;if(IsVisible&&IsActive&&!focus)HidePanel();else{Reveal();search.Focus();search.SelectAll();}}
 return IntPtr.Zero;}
 bool onDesktop;
 void Tick(object o,EventArgs a){
 if(closing)return;
 if(wake.WaitOne(0))Reveal();
 if(dirty&&!locked){dirty=false;Scan();if(!setup)Draw();}
 UpdateTime();Status();
 if(activeDesk){
 if(DateTime.Now>=checkAt){
 checkAt=DateTime.Now.AddSeconds(3);
 if(Itop()||Desk.List()!=watched||(helper!=null&&(helper.HasExited||Desk.IsWindowVisible(watched)))){
 StopGuard();Tell("桌面环境已变化，已切回预览模式");if(setup)Draw();return;}}
 var f=Desk.GetForegroundWindow();var c=Desk.Class(f);
 bool home=c=="Progman"||c=="WorkerW";
 if(home&&(!onDesktop||WindowState==WindowState.Minimized)&&DateTime.Now>skip){if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
 if(!IsVisible)Show();Activate();}
 onDesktop=home||f==hwnd;}
 }
 void StopGuard(){
 if(stop!=null){stop.Set();stop.Dispose();stop=null;}
 if(helper!=null){try{helper.WaitForExit(1000);}catch{}helper.Dispose();helper=null;Desk.Restore(watched);}
 activeDesk=false;}
 void EnableDesk(bool interactive){
 if(activeDesk||test)return;
 if(Itop()){if(interactive)MessageBox.Show(this,"请先在任务栏托盘退出 iTop Easy Desktop，再开启桌面模式。无需卸载，也不用关闭 Wallpaper Engine。","栖屿桌面");return;}
 var h=Desk.List();if(h==IntPtr.Zero){Tell("没有找到 Windows 桌面，请稍后再试");return;}
 watched=h;checkAt=DateTime.Now.AddSeconds(4);
 if(Desk.IsWindowVisible(h)){
 try{string id=session+Guid.NewGuid().ToString("N");stop=new EventWaitHandle(false,EventResetMode.ManualReset,id);
 helper=Process.Start(new ProcessStartInfo(exe,"--guard "+Process.GetCurrentProcess().Id+" "+h+" "+id){UseShellExecute=false});}
 catch{StopGuard();Tell("无法启动图标恢复进程");return;}}
 activeDesk=cfg.autoDesk=true;Save();Tell("已启用桌面模式 · 退出时自动恢复图标");
 }
 void Release(){StopGuard();cfg.autoDesk=false;Save();Tell("已恢复原桌面");}
 void HidePanel(){skip=DateTime.Now.AddSeconds(1);Hide();onDesktop=true;}
 void Reveal(){WindowState=WindowState.Normal;Show();Activate();FocusMode(false);}
 void SwitchView(){cfg.compact=!cfg.compact;Save();FocusMode(false);}
 void FocusMode(bool f){focus=f;setup=false;detail=query="";LayoutBoard();}
 void Keys(object o,KeyEventArgs e){
 if(e.Key==Key.Escape){if(focus||setup||detail!=""||query!="")FocusMode(false);else HidePanel();}
 else if(e.Key==Key.F6)SwitchView();
 else if(e.Key==Key.F8)FocusMode(!focus);
 else if(e.Key==Key.F5){cache.Clear();Scan();Draw();}
 else if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){FocusMode(false);search.Focus();search.SelectAll();}
 else if(e.Key==Key.Enter&&search!=null&&search.IsKeyboardFocused&&query!=""){var i=Matches().FirstOrDefault();if(i!=null)Open(i);}
 else return;e.Handled=true;}
 TextBlock T(string s,double size,Brush b=null,bool strong=false){
 return new TextBlock{Text=s,FontSize=size,Foreground=b??ink,FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,
 VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};}
 TextBlock Symbol(string s,double size,Brush b=null){var t=T(s,size,b);t.FontFamily=new FontFamily("Segoe MDL2 Assets");return t;}
 Border Card(UIElement child,int pad=0,int radius=21){return new Border{Background=panel,BorderBrush=edge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(radius),Child=child,Padding=new Thickness(pad)};}
 StackPanel Row(){return new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};}
 Border Btn(string label,Action click,string tip="",bool icon=false,double w=0){
 var t=icon?Symbol(label,17):T(label,13);t.HorizontalAlignment=HorizontalAlignment.Center;
 var b=new Border{Background=Brushes.Transparent,Child=t,CornerRadius=new CornerRadius(10),Padding=new Thickness(10,6,10,6),Cursor=Cursors.Hand,VerticalAlignment=VerticalAlignment.Center};
 if(w>0)b.Width=w;if(tip!="")b.ToolTip=tip;
 b.MouseEnter+=delegate{b.Background=hover;};b.MouseLeave+=delegate{b.Background=Brushes.Transparent;};
 b.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;click();};return b;}
 void Add(DockPanel p,UIElement u,Dock d){DockPanel.SetDock(u,d);p.Children.Add(u);}
 void Put(Grid p,UIElement u,int r,int c=0){Grid.SetColumn(u,c);Grid.SetRow(u,r);p.Children.Add(u);}
 void Rows(Grid g,params double[] heights){foreach(double h in heights)g.RowDefinitions.Add(new RowDefinition{Height=h==0?new GridLength(1,GridUnitType.Star):new GridLength(h)});}
 void UpdateTime(){if(clock==null)return;var now=DateTime.Now;clock.Text=now.ToString("HH:mm");date.Text=now.ToString("M月d日  dddd",new System.Globalization.CultureInfo("zh-CN"));}
 void LayoutBoard(){
 Palette();root.Children.Clear();root.RowDefinitions.Clear();root.Background=null;
 root.Margin=new Thickness(Math.Max(5,Width*.035),Math.Max(6,Height*.033),Math.Max(5,Width*.035),Math.Max(4,Height*.016));
 if(focus){
 var b=Card(Btn("\uE80F",delegate{FocusMode(false);},"展开栖屿 · F8",true),6,24);b.HorizontalAlignment=HorizontalAlignment.Center;b.VerticalAlignment=VerticalAlignment.Bottom;Put(root,b,0);return;}
 Rows(root,70,0,76,32);
 var top=new Grid{Margin=new Thickness(8,0,8,8)};
 var time=Row();clock=T("",29,null,true);date=T("",13,muted);date.Margin=new Thickness(14,4,4,0);UpdateTime();
 time.Children.Add(clock);if(Width>1040)time.Children.Add(date);
 var ct=Card(time,0,19);ct.Padding=new Thickness(19,0,19,0);ct.HorizontalAlignment=HorizontalAlignment.Left;Put(top,ct,0);
 var input=new DockPanel();Add(input,Symbol("\uE721",18,muted),Dock.Left);
 var ph=T("搜索名称、扩展名或拼音首字母",14,muted);ph.IsHitTestVisible=false;
 search=new TextBox{Text=query,FontSize=15,Foreground=ink,CaretBrush=ink,Background=Brushes.Transparent,BorderThickness=new Thickness(0),VerticalContentAlignment=VerticalAlignment.Center};
 var field=new Grid{Margin=new Thickness(14,0,0,0)};Put(field,ph,0);Put(field,search,0);
 var clear=Btn("\uE711",delegate{search.Clear();search.Focus();},"清空",true);Add(input,clear,Dock.Right);
 Action hint=delegate{ph.Visibility=clear.Visibility=Visibility.Collapsed;if(search.Text=="")ph.Visibility=Visibility.Visible;else clear.Visibility=Visibility.Visible;};hint();
 search.TextChanged+=delegate{hint();query=search.Text.Trim();setup=false;detail="";pages["@"]=0;Draw();};input.Children.Add(field);
 var ci=Card(input,0,19);ci.Padding=new Thickness(18,0,8,0);ci.Width=Math.Min(460,Width*.35);ci.HorizontalAlignment=HorizontalAlignment.Center;Put(top,ci,0);
 var tools=Row();
 tools.Children.Add(Btn("\uE708",delegate{FocusMode(true);},"留白 · F8",true));
 tools.Children.Add(Btn(cfg.compact?"\uE80A":"\uE8FD",SwitchView,cfg.compact?"展开六个分区 · F6":"紧凑视图 · F6",true));
 tools.Children.Add(Btn("\uE713",Settings,"设置与桌面模式",true));
 tools.Children.Add(Btn("\uE921",HidePanel,"收起到托盘 · Esc",true));
 var tc=Card(tools,8,19);tc.HorizontalAlignment=HorizontalAlignment.Right;Put(top,tc,0);Put(root,top,0);
 body=new Grid();Put(root,body,1);status=T("",12,muted);Status();
 var foot=Row();foot.Children.Add(status);
 if(Width>1000)foot.Children.Add(T("    /    F6 切换视图",12,muted));
 var cf=Card(foot,0,14);cf.Padding=new Thickness(14,0,14,0);cf.HorizontalAlignment=HorizontalAlignment.Center;Put(root,cf,3);
 Draw();}

 List<Item> Matches(){
 var words=query.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
 return items.Where(i=>(detail==""||detail==i.group)&&words.All(w=>(i.name+" "+i.group+" "+i.initials).IndexOf(w,StringComparison.OrdinalIgnoreCase)>=0)).OrderByDescending(i=>i.Display.StartsWith(query,StringComparison.OrdinalIgnoreCase)).ToList();}
 Border dock;
 void Draw(){
 if(focus)return;
 if(dock!=null)root.Children.Remove(dock);
 body.Children.Clear();body.RowDefinitions.Clear();body.ColumnDefinitions.Clear();
 if(setup){Options();return;}
 var groups=Groups();if(board*6>=groups.Count)board=0;
 if(query!=""||detail!="")Put(body,Section(detail,Matches(),true),0);
 else if(cfg.compact){
 var strip=new UniformGrid{Columns=6,Rows=1,Height=86,VerticalAlignment=VerticalAlignment.Bottom};
 foreach(var g in groups.Skip(board*6).Take(6)){
 int id=groups.IndexOf(g);
 var count=items.Count(i=>i.group==g);
 var row=Row();row.HorizontalAlignment=HorizontalAlignment.Center;
 var color=cfg.light?B("#155A68"):B(colors[id%6]);
 row.Children.Add(Symbol(id<6?glyph[id]:"\\uE8B7",19,color));
 var text=new StackPanel{Margin=new Thickness(10,0,0,0),MaxWidth=Math.Max(56,Width*.11-32)};
 text.Children.Add(T(g,Width>1200?14:12,ink,true));text.Children.Add(T(count+" 项",12,muted));
 row.Children.Add(text);
 var tile=Card(row,0,18);tile.Margin=new Thickness(5,7,5,7);tile.Cursor=Cursors.Hand;
 tile.ToolTip=g+" · 单击展开";
 tile.MouseEnter+=delegate{tile.BorderBrush=color;};tile.MouseLeave+=delegate{tile.BorderBrush=edge;};
 tile.MouseLeftButtonUp+=delegate{detail=g;Draw();};
 Accept(tile,g);strip.Children.Add(tile);}
 Put(body,strip,0);
 }
 else{
 Rows(body,0,0);for(int j=0;j<3;j++)body.ColumnDefinitions.Add(new ColumnDefinition());
 int k=0;
 foreach(var g in groups.Skip(board*6).Take(6)){
 Put(body,Section(g,items.Where(i=>i.group==g).ToList(),false),k/3,k%3);k++;}
 if(k<6)Put(body,Card(Btn("＋   新建分区",Settings),18),k/3,k%3);}
 var bar=Row();
 if(groups.Count>6){bar.Children.Add(Btn("\uE76B",delegate{board=board==0?(groups.Count-1)/6:board-1;FocusMode(false);},"上一屏",true));
 bar.Children.Add(T((board+1)+" / "+((groups.Count+5)/6),13));
 bar.Children.Add(Btn("\uE76C",delegate{board=(board+1)%((groups.Count+5)/6);FocusMode(false);},"下一屏",true));}
 bar.Children.Add(T("  常用  ",13,accent,true));
 foreach(var path in cfg.pins){var i=items.FirstOrDefault(v=>v.path==path);if(i!=null)bar.Children.Add(Tile(i,true));}
 bar.Children.Add(Btn("\uE8B7",delegate{Process.Start("explorer.exe","\""+roots[0]+"\"");},"在资源管理器中打开桌面",true));
 dock=Card(bar,5,21);dock.Margin=new Thickness(0,6,0,8);dock.HorizontalAlignment=HorizontalAlignment.Center;Accept(dock,null);Put(root,dock,2);
 }
 Border Section(string group,List<Item> data,bool full){
 int id=Groups().IndexOf(group);var box=new DockPanel();
 var head=new DockPanel{Height=37,Margin=new Thickness(4,0,0,6)};
 if(full)Add(head,Btn("\uE72B",delegate{FocusMode(false);},"返回",true),Dock.Left);
 var color=cfg.light?B("#155A68"):B(colors[id<0?1:id%6]);
 Add(head,Symbol(id<0?"\uE721":id<6?glyph[id]:"\uE8B7",18,color),Dock.Left);
 var title=T("  "+(group==""?"搜索结果":group)+"   "+data.Count,15,ink,true);
 title.ToolTip=full?"返回分区":"展开分区";title.Cursor=Cursors.Hand;title.MouseLeftButtonUp+=delegate{if(full)FocusMode(false);else{detail=group;Draw();}};
 int cols=full?Math.Max(4,(int)(Width*.88/116)):Width>=1380?4:3;
 int rows=full?Math.Max(2,(int)((Height*.94-270)/98)):2;
 int size=cols*rows;
 if(full){cols=Math.Max(2,(int)(Width*.88/320));rows=Math.Max(2,(int)((Height*.94-283)/65));size=cols*rows;}
 string key=full?"@"+group:group;
 int total=Math.Max(1,(data.Count+size-1)/size);int page=pages.ContainsKey(key)?Math.Min(pages[key],total-1):0;
 Action<int> next=n=>{pages[key]=(page+n+total)%total;Draw();};
 var nav=Row();
 if(total>1){
 nav.Children.Add(Btn("‹",delegate{next(-1);},"上一页",false,30));
 nav.Children.Add(T((page+1)+"/"+total,12,muted));
 nav.Children.Add(Btn("›",delegate{next(1);},"下一页",false,30));}
 if(!full&&Width>1150)nav.Children.Add(Btn("\uE8A7",delegate{detail=group;Draw();},"展开全部",true));
 Add(head,nav,Dock.Right);head.Children.Add(title);Add(box,head,Dock.Top);
 var grid=new UniformGrid{Rows=rows,Columns=cols};
 foreach(var i in data.Skip(page*size).Take(size))grid.Children.Add(Tile(i,false,full));
 if(data.Count==0){var empty=T(group==""?"没有找到匹配项目，试试文件扩展名":"拖动桌面项目到这里，或右键选择分区",13,muted);empty.HorizontalAlignment=HorizontalAlignment.Center;box.Children.Add(empty);}
 else box.Children.Add(grid);
 var b=Card(box,Width<1200?8:13);b.Margin=new Thickness(8);
 if(group!=""&&!full)Accept(b,group);if(total>1)b.MouseWheel+=(s,e)=>{next(e.Delta<0?1:-1);e.Handled=true;};
 return b;}
 void Accept(Border b,string g){
 b.AllowDrop=true;b.DragOver+=(s,e)=>{e.Effects=e.Data.GetDataPresent(typeof(Item))?DragDropEffects.Link:DragDropEffects.None;
 if(e.Effects!=DragDropEffects.None)b.BorderBrush=accent;e.Handled=true;};
 b.DragLeave+=delegate{b.BorderBrush=edge;};
 b.Drop+=(s,e)=>{b.BorderBrush=edge;var i=e.Data.GetData(typeof(Item)) as Item;if(i!=null){if(g==null)Pin(i,true);else Move(i,g);}e.Handled=true;};}
 void Pin(Item i,bool add){
 cfg.pins.RemoveAll(p=>!items.Any(v=>v.path==p));
 if(add&&!cfg.pins.Contains(i.path)){
 if(cfg.pins.Count>=10){Tell("常用栏已满，右键可取消固定");return;}
 cfg.pins.Add(i.path);}else if(!add)cfg.pins.Remove(i.path);
 Save();Draw();}
 void Move(Item i,string group){
 cfg.rules.RemoveAll(r=>r.path==i.path);
 if(group!=null)cfg.rules.Add(new Rule{path=i.path,group=group});
 i.group=group??i.auto;Save();Draw();Tell("已归入「"+i.group+"」 · 文件位置未改变");}
 void Open(Item i){
 try{Process.Start(new ProcessStartInfo(i.path){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(i.path)});if(!activeDesk)HidePanel();else if(cfg.compact)FocusMode(false);}
 catch(Exception e){MessageBox.Show(this,e.Message,"无法打开 "+i.Display);}}
 void Menu(Item i,Border b){
 var m=new ContextMenu{FontSize=14,Padding=new Thickness(4)};
 Action<ItemsControl,string,Action> add=(parent,label,action)=>{var mi=new MenuItem{Header=label,Padding=new Thickness(9,5,12,5)};mi.Click+=delegate{action();};parent.Items.Add(mi);};
 add(m,"打开",delegate{Open(i);});bool pin=cfg.pins.Contains(i.path);
 add(m,pin?"取消固定":"固定到常用栏",delegate{Pin(i,!pin);});
 var sub=new MenuItem{Header="归入分区"};m.Items.Add(sub);
 foreach(var g in Groups())add(sub,(g==i.group?"✓  ":"    ")+g,delegate{Move(i,g);});
 add(m,"恢复自动分类",delegate{Move(i,null);});
 add(m,"打开所在位置",delegate{Process.Start("explorer.exe","/select,\""+i.path+"\"");});
 add(m,"复制完整路径",delegate{try{Clipboard.SetText(i.path);Tell("已复制路径");}catch{Tell("剪贴板忙，请重试");}});
 m.PlacementTarget=b;m.Placement=PlacementMode.MousePoint;m.IsOpen=true;}
 ImageSource IconFor(Item item){
 ImageSource result;if(cache.TryGetValue(item.path,out result))return result;
 Desk.Info info=new Desk.Info();try{
 Desk.SHGetFileInfo(item.path,0,out info,(uint)Marshal.SizeOf(typeof(Desk.Info)),0x100);
 if(info.icon!=IntPtr.Zero){result=Imaging.CreateBitmapSourceFromHIcon(info.icon,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());result.Freeze();cache[item.path]=result;}
 }catch{}finally{if(info.icon!=IntPtr.Zero)Desk.DestroyIcon(info.icon);}return result;}
 Border Tile(Item i,bool small,bool wide=false){
 var a=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
 double sz=small?31:Height<720?29:36;
 var src=IconFor(i);if(src!=null)a.Children.Add(new Image{Source=src,Width=sz,Height=sz});else a.Children.Add(Symbol("\uE8A5",25));
 if(!small&&!wide){
 var label=T(i.Display,12.5);label.HorizontalAlignment=HorizontalAlignment.Stretch;label.TextAlignment=TextAlignment.Center;
 label.Margin=new Thickness(4,6,4,0);a.Children.Add(label);}
 var b=new Border{Child=a,CornerRadius=new CornerRadius(12),Background=Brushes.Transparent,Cursor=Cursors.Hand,
 ToolTip=i.name+"\n"+i.group+"  ·  "+i.time.ToString("yyyy/MM/dd")+"\n"+i.path};
 if(wide){
 var row=new DockPanel{Margin=new Thickness(10,4,10,4)};
 b.Child=null;a.Margin=new Thickness(0,0,12,0);Add(row,a,Dock.Left);
 var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
 text.Children.Add(T(i.Display,13));
 text.Children.Add(T(i.group+"  ·  "+i.time.ToString("yyyy.MM.dd"),11,muted));
 row.Children.Add(text);b.Child=null;b.Child=row;}
 if(small){
 b.Width=Width<1100?42:53;
 b.AllowDrop=true;b.Drop+=(s,e)=>{
 var from=e.Data.GetData(typeof(Item)) as Item;if(from==null||from.path==i.path)return;
 if(!cfg.pins.Contains(from.path)&&cfg.pins.Count>=10){Tell("常用栏已满");e.Handled=true;return;}
 cfg.pins.Remove(from.path);cfg.pins.Insert(cfg.pins.IndexOf(i.path),from.path);e.Handled=true;
 if(dock!=null)dock.BorderBrush=edge;Save();Draw();};}
 ToolTipService.SetInitialShowDelay(b,320);
 b.MouseEnter+=delegate{b.Background=hover;};b.MouseLeave+=delegate{b.Background=Brushes.Transparent;};
 b.MouseRightButtonUp+=(s,e)=>{e.Handled=true;Menu(i,b);};
 Point p=new Point();bool down=false;int count=0;
 b.MouseLeftButtonDown+=(s,e)=>{p=e.GetPosition(this);down=true;count=e.ClickCount;b.CaptureMouse();e.Handled=true;};
 b.MouseMove+=(s,e)=>{if(down&&e.LeftButton==MouseButtonState.Pressed&&(p-e.GetPosition(this)).Length>7){
 down=false;b.ReleaseMouseCapture();locked=true;try{DragDrop.DoDragDrop(b,i,DragDropEffects.Link);}finally{locked=false;}}};
 b.MouseLeftButtonUp+=(s,e)=>{b.ReleaseMouseCapture();bool ok=down&&b.IsMouseOver;down=false;
 if(ok&&((small||cfg.single)?count==1:count==2))Open(i);e.Handled=true;};
 return b;}

 void Welcome(){
 var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
 stack.Children.Add(T("栖屿桌面",25,ink,true));
 var note=T("已为你整理 "+items.Count+" 个桌面项目。文件都留在原位。",15,accent);note.Margin=new Thickness(0,12,0,10);stack.Children.Add(note);
 var guide=T("检测到 iTop 正在运行，当前仅预览分区。\\n想让壁纸露出来，请先从托盘退出 iTop，再点右上角齿轮，启用桌面模式。Wallpaper Engine 可以一直开着。",14,muted);
 guide.TextWrapping=TextWrapping.Wrap;guide.LineHeight=25;stack.Children.Add(guide);
 var actions=Row();actions.Margin=new Thickness(0,16,0,0);
 actions.Children.Add(Btn("先看分区  →",delegate{cfg.compact=false;FocusMode(false);}));
 actions.Children.Add(Btn("紧凑视图",delegate{cfg.compact=true;FocusMode(false);}));
 actions.Children.Add(Btn("打开设置",Settings));stack.Children.Add(actions);
 var shell=Card(stack,28);shell.MaxWidth=480;shell.VerticalAlignment=VerticalAlignment.Center;Put(body,shell,0);}
 void Settings(){focus=false;setup=true;detail=query="";LayoutBoard();}
 bool Startup(){using(var k=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))return k!=null&&k.GetValue("QiyuDesk")as string=="\""+exe+"\" --startup";}
 void ToggleStartup(){
 try{bool enabled=Startup();using(var k=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")){
 if(enabled)k.DeleteValue("QiyuDesk",false);else k.SetValue("QiyuDesk","\""+exe+"\" --startup");}}
 catch(Exception e){Tell(e.Message);}Draw();}
 void Options(){
 var stack=new StackPanel();
 var head=Row();head.Children.Add(Btn("\uE72B",delegate{FocusMode(false);},"返回",true));
 head.Children.Add(T("  栖屿桌面   /   偏好设置",21,null,true));stack.Children.Add(head);
 Action<string,string,Action> line=(label,value,click)=>{
 var r=new DockPanel{Margin=new Thickness(6,8,6,4)};var button=Btn(value,click);button.Background=hover;
 button.MouseLeave+=delegate{button.Background=hover;};Add(r,button,Dock.Right);r.Children.Add(T(label,14));stack.Children.Add(r);};
 line("回到桌面时展开栖屿，临时隐藏系统图标",activeDesk?"恢复原桌面":"启用桌面模式",delegate{if(activeDesk)Release();else EnableDesk(true);Draw();});
 var msg=T("首次启用前请退出 iTop。退出栖屿会恢复原图标，动态壁纸保持原样。",12,muted);msg.Margin=new Thickness(6);msg.TextWrapping=TextWrapping.Wrap;stack.Children.Add(msg);
 line("桌面布局 · F6",cfg.compact?"紧凑视图":"分区视图",delegate{cfg.compact=!cfg.compact;Save();Draw();});
 line("登录 Windows 后在托盘启动",Startup()?"已开启":"已关闭",ToggleStartup);
 line("打开分区里的项目",cfg.single?"单击":"双击",delegate{cfg.single=!cfg.single;Save();Draw();});
 line("卡片外观",cfg.light?"浅色":"深色",delegate{cfg.light=!cfg.light;Save();LayoutBoard();});
 line("卡片不透明度 · 点击切换",cfg.opacity+"%",delegate{cfg.opacity=cfg.opacity==86?96:cfg.opacity==96?60:cfg.opacity==60?74:86;Save();LayoutBoard();});
 var entry=new DockPanel{Margin=new Thickness(6,14,6,6)};
 var tb=new TextBox{MaxLength=10,FontSize=14,Background=hover,Foreground=ink,BorderBrush=edge,CaretBrush=ink,Padding=new Thickness(9,6,9,6),ToolTip="输入分区名称，最多 10 字"};
 Add(entry,Btn("＋  新建分区",delegate{var g=tb.Text.Trim();if(g==""||Groups().Contains(g)){Tell("请输入未使用的分区名称");return;}
 cfg.custom.Add(g);Save();board=(Groups().Count-1)/6;FocusMode(false);},"输入左侧名称后点击"),Dock.Right);entry.Children.Add(tb);stack.Children.Add(entry);
 foreach(var name in cfg.custom)line(name,"撤销分区",delegate{
 if(MessageBox.Show(this,"「"+name+"」中的项目将恢复自动分类，文件保持原位。继续吗？","撤销分区",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
 cfg.rules.RemoveAll(r=>r.group==name);cfg.custom.Remove(name);Save();Scan();Draw();});
 var end=Row();end.Margin=new Thickness(0,12,0,0);
 end.Children.Add(Btn("返回桌面",delegate{FocusMode(false);}));
 end.Children.Add(Btn("打开配置目录",delegate{Process.Start("explorer.exe","\""+dir+"\"");}));
 end.Children.Add(Btn("退出栖屿",delegate{Close();}));stack.Children.Add(end);
 var scroll=new ScrollViewer{Content=stack,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
 var shell=Card(scroll,24);shell.MaxWidth=680;shell.Margin=new Thickness(10);Put(body,shell,0);}
 void Shot(string name){
 root.UpdateLayout();var v=new RenderTargetBitmap((int)Width,(int)Height,96,96,PixelFormats.Pbgra32);
 v.Render(this);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(v));using(var f=File.Create(name+".png"))enc.Save(f);}
 void RunTests(){
 Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{
 try{
 cfg.compact=true;LayoutBoard();Shot("islands");Welcome();Shot("welcome");cfg.compact=false;LayoutBoard();Shot("preview");Settings();Shot("options");FocusMode(false);search.Text="pkt";Shot("search");
 if(Matches().Count!=items.Count(i=>i.name.ToLower().Contains("pkt")))throw new Exception("search");
 if(Initials("微信")!="wx"||Initials("百度网盘")!="bdwp")throw new Exception("pinyin");
 FocusMode(false);var i1=items.First();var orig=i1.group;cfg.custom.Add("测试区");Move(i1,"测试区");Scan();
 if(items.First(i=>i.path==i1.path).group!="测试区")throw new Exception("group");
 Move(items.First(i=>i.path==i1.path),null);cfg.custom.Clear();Save();LoadConfig();Scan();
 if(items.First(i=>i.path==i1.path).group!=orig)throw new Exception("restore");
 Width=1024;Height=660;LayoutBoard();Shot("compact");FocusMode(true);Shot("focus");cfg.compact=true;Save();
 File.WriteAllText("pass.log",items.Count+" items, "+cache.Count+" icons, "+string.Join(", ",items.GroupBy(i=>i.group).Select(g=>g.Key+"="+g.Count())));
 }catch(Exception e){File.WriteAllText("error.log",e.ToString());}Close();}));}
}

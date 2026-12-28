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
using System.Collections.Concurrent;
using System.Xml;
partial class Qiyu
{
    static readonly StringComparer Files = StringComparer.OrdinalIgnoreCase;
    static bool PathEqual(string a, string b)
    {
        return Files.Equals(a, b);
    }
    static void Log(string place, Exception e)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "diagnostics.log");
            if (File.Exists(path) && new FileInfo(path).Length > 256 * 1024)
                File.Copy(path, path + ".old", true);
            if (File.Exists(path) && new FileInfo(path).Length > 256 * 1024)
                File.WriteAllText(path, "");
            File.AppendAllText(path, DateTime.Now.ToString("s") + " " + place + " " + e.GetType().Name + " " +
                                         e.Message + Environment.NewLine);
        }
        catch
        {
        }
    }
    Config ReadConfig(string path)
    {
        return ParseConfig(RecoveryFiles.Read(path));
    }
    static readonly HashSet<string> LayoutFields = new HashSet<string>(
        typeof(Config).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
                      .Select(field => field.Name), StringComparer.Ordinal);

    // XmlSerializer accepts empty and unrelated elements as a default Config.
    // The first Scan would then replace the last good .bak with the empty document.
    static void RequireLayoutField(byte[] bytes, XmlReaderSettings settings)
    {
        using (var stream = new MemoryStream(bytes, false))
        using (var reader = XmlReader.Create(stream, settings))
        {
            while (reader.Read())
                if (reader.NodeType == XmlNodeType.Element && reader.Depth == 1 &&
                    reader.NamespaceURI.Length == 0 && LayoutFields.Contains(reader.LocalName))
                    return;
        }
        throw new InvalidDataException("布局中没有可识别的设置");
    }

    Config ParseConfig(byte[] bytes)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                                               MaxCharactersInDocument = 4194304 };
        RequireLayoutField(bytes, settings);
        using (var f = new MemoryStream(bytes, false)) using (var reader = XmlReader.Create(f, settings))
        {
            var value = (Config)xml.Deserialize(reader);
            if (value == null)
                throw new InvalidDataException("空配置");
            value.opacity = Math.Max(0, Math.Min(100, value.opacity));
            value.frost = Math.Max(0, Math.Min(100, value.frost));
            value.custom = (value.custom ?? new List<string>())
                               .Where(x => !string.IsNullOrWhiteSpace(x) && !basics.Contains(x))
                               .Distinct()
                               .ToList();
            value.pins = (value.pins ?? new List<string>())
                             .Where(x => !string.IsNullOrWhiteSpace(x))
                             .Distinct(Files)
                             .Take(10)
                             .ToList();
            value.rules = (value.rules ?? new List<Rule>())
                              .Where(x => x != null && !String.IsNullOrWhiteSpace(x.path) &&
                                          (value.custom.Contains(x.group) || basics.Contains(x.group)))
                              .ToList();
            NormalizeSections(value);
            return value;
        }
    }
    bool recovered;

    // A sharing violation, permission error or unavailable disk is not a corrupt layout.
    // Propagate access errors to the recovery screen without queuing a write from a stale copy.
    Config TryReadLayout(string path, string source, ref bool exists)
    {
        try { return ReadConfig(path); }
        catch (FileNotFoundException) { return null; }
        catch (InvalidDataException e) { Log(source, e); }
        catch (InvalidOperationException e) { Log(source, e); }
        catch (XmlException e) { Log(source, e); }
        exists = true;
        return null;
    }

    void LoadConfig()
    {
        Directory.CreateDirectory(dir);
        bool hadLayout = false;
        var primary = TryReadLayout(file, "ReadLayout", ref hadLayout);
        if (primary != null)
        {
            cfg = primary;
            return;
        }
        var spare = TryReadLayout(file + ".bak", "ReadBackup", ref hadLayout);
        if (spare != null)
        {
            PreserveDamaged();
            cfg = spare;
            recovered = true;
            Save();
            if (pendingSave && vault != null)
                throw new IOException("无法安全写入备用布局");
            Tell("已从备份还原布局");
            return;
        }
        // Pin initialization and completion of the three steps are separate milestones.
        cfg = new Config { guidePending = true };
        RecoverMissingProfile(hadLayout);
    }
    bool pendingSave;
    DispatcherTimer later;
    int writeCount;
    void ScheduleSave()
    {
        pendingSave = true;
        if (later == null)
        {
            later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(330) };
            later.Tick += delegate
            {
                FlushChanges();
            };
        }
        later.Stop();
        later.Start();
    }
    void FlushChanges()
    {
        if (later != null)
            later.Stop();
        if (pendingSave)
            Save();
    }
    void Save()
    {
        if (later != null)
            later.Stop();
        try
        {
            if (brokenLayout)
                throw new InvalidOperationException("受损布局正在等待恢复");
            RecoveryFiles.Commit(file, LayoutBytes(cfg), recovered ? null : file + ".bak");
            recovered = false;
            pendingSave = false;
            writeCount++;
        }
        catch (Exception e)
        {
            pendingSave = true;
            Log("Save", e);
            Tell("保存失败，退出前将重试。请检查配置目录");
        }
    }
    Item dragItem;
    Item GetDrop(DragEventArgs e)
    {
        return dragItem != null && items.Contains(dragItem) ? dragItem : null;
    }
    void Explore(string path, bool select)
    {
        try
        {
            HandOff(delegate {
                RunShell(new ProcessStartInfo("explorer.exe", (select ? "/select," : "") + "\"" + path +
                                                                  "\"") { UseShellExecute = true });
            });
        }
        catch (Exception e)
        {
            Log("Explorer", e);
            Tell("暂时无法打开文件夹");
        }
    }

    // All shell icon extraction is isolated on a background STA. A slow link cannot stop input.
    class IconRequest
    {
        public string path, key;
        public List<WeakReference> targets = new List<WeakReference>();
    }
    readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>(Files);
    readonly Dictionary<string, IconRequest> waiting = new Dictionary<string, IconRequest>(Files);
    readonly BlockingCollection<IconRequest> requests = new BlockingCollection<IconRequest>();
    Thread iconWorker;
    static string IconKey(Item i)
    {
        return i.path + "|" + i.time.Ticks;
    }
    void ReconcileIcons()
    {
        if (cache.Count == 0)
            return;
        var valid = new HashSet<string>(items.Select(IconKey), Files);
        foreach (var k in cache.Keys.Where(x => !valid.Contains(x)).ToArray())
            cache.Remove(k);
    }
    void StartIcons()
    {
        iconWorker = new Thread(delegate() {
            foreach (var req in requests.GetConsumingEnumerable())
            {
                if (closing)
                    return;
                ImageSource src = ExtractIcon(req.path);
                if (closing || Dispatcher.HasShutdownStarted)
                    return;
                var ready = req;
                try
                {
                    Dispatcher.BeginInvoke(DispatcherPriority.Background,
                                           new Action(delegate { DeliverIcon(ready, src); }));
                }
                catch (InvalidOperationException)
                {
                    return;
                }
            }
        });
        iconWorker.IsBackground = true;
        iconWorker.Name = "Shell icons";
        iconWorker.SetApartmentState(ApartmentState.STA);
        iconWorker.Start();
    }
    void RefreshIcons()
    {
        cache.Clear();
        waiting.Clear();
        IconRequest dummy;
        while (requests.TryTake(out dummy))
        {
        }
    }
    void StopIcons()
    {
        requests.CompleteAdding();
        waiting.Clear();
    }
    static readonly string codexArtwork =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QiyuDesk",
                     "icons", "Codex.png");
    static ImageSource ExtractIcon(string path)
    {
        Desk.Info info = new Desk.Info();
        try
        {
            // Use the unbadged, locally installed app icon when available.
            if (String.Equals(Path.GetFileName(path), "Codex.lnk", StringComparison.OrdinalIgnoreCase))
            {
                if (File.Exists(codexArtwork))
                    try
                    {
                        using (var f = File.OpenRead(codexArtwork))
                        {
                            var png = BitmapFrame.Create(f, BitmapCreateOptions.PreservePixelFormat,
                                                         BitmapCacheOption.OnLoad);
                            var pixels = new WriteableBitmap(png);
                            pixels.Freeze();
                            return pixels;
                        }
                    }
                    catch
                    {
                    }
                string stable =
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                 "QiyuDesk", "icons", "Codex.ico");
                if (File.Exists(stable))
                    try
                    {
                        using (var stream = File.OpenRead(stable))
                        {
                            var dec = new IconBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat,
                                                            BitmapCacheOption.OnLoad);
                            var best = dec.Frames.OrderBy(f => Math.Abs(f.PixelWidth - 64))
                                           .ThenByDescending(f => f.Format.BitsPerPixel)
                                           .First();
                            var copy = new WriteableBitmap(best);
                            copy.Freeze();
                            return copy;
                        }
                    }
                    catch
                    {
                    }
            }
            Desk.SHGetFileInfo(path, 0, out info, (uint)Marshal.SizeOf(typeof(Desk.Info)), 0x100);
            if (info.icon != IntPtr.Zero)
            {
                var bitmap = Imaging.CreateBitmapSourceFromHIcon(info.icon, Int32Rect.Empty,
                                                                 BitmapSizeOptions.FromEmptyOptions());
                bitmap.Freeze();
                return bitmap;
            }
        }
        catch (Exception e)
        {
            Log("ReadIcon", e);
        }
        finally
        {
            if (info.icon != IntPtr.Zero)
                Desk.DestroyIcon(info.icon);
        }
        return null;
    }
    void DeliverIcon(IconRequest req, ImageSource src)
    {
        IconRequest current;
        if (closing || !waiting.TryGetValue(req.key, out current) || current != req)
            return;
        waiting.Remove(req.key);
        if (src == null)
            return;
        cache[req.key] = src;
        foreach (var weak in req.targets)
        {
            var image = weak.Target as Image;
            if (image == null)
                continue;
            image.Source = src;
            var parent = image.Parent as Grid;
            if (parent != null && parent.Children.Count > 1)
                parent.Children[0].Visibility = Visibility.Collapsed;
        }
    }
    FrameworkElement FileIcon(Item item, double size)
    {
        var g = new Grid { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center };
        bool codex = String.Equals(item.name, "Codex.lnk", StringComparison.OrdinalIgnoreCase) &&
                     File.Exists(codexArtwork);
        if (codex)
            size = Math.Round(size * .78);
        var im = new Image { Width = size, Height = size, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
        string key = IconKey(item);
        ImageSource src;
        if (cache.TryGetValue(key, out src))
            im.Source = src;
        else
        {
            var fallback = Symbol(item.folder ? "\uE838" : "\uE8A5", size * .76, muted);
            fallback.HorizontalAlignment = HorizontalAlignment.Center;
            g.Children.Add(fallback);
            IconRequest pending;
            if (!closing && !waiting.TryGetValue(key, out pending))
            {
                pending = new IconRequest { path = item.path, key = key };
                waiting[key] = pending;
                requests.Add(pending);
            }
            if (!closing)
                waiting[key].targets.Add(new WeakReference(im));
        }
        g.Children.Add(im);
        if (codex)
            return new Border { Child = g,
                                Background = B("#F21B2531"),
                                BorderBrush = B("#4FFFFFFF"),
                                BorderThickness = new Thickness(1),
                                CornerRadius = new CornerRadius(9),
                                HorizontalAlignment = HorizontalAlignment.Center,
                                VerticalAlignment = VerticalAlignment.Center };
        return g;
    }
    long changedAt;
    volatile bool refreshWatch;
    DateTime watchRetry;
    void Watch()
    {
        foreach (var old in watchers)
            old.Dispose();
        watchers.Clear();
        refreshWatch = false;
        foreach (var d in roots.Distinct(Files))
            try
            {
                var w = new FileSystemWatcher(d) { NotifyFilter =
                                                       NotifyFilters.FileName | NotifyFilters.DirectoryName |
                                                       NotifyFilters.LastWrite | NotifyFilters.Attributes };
                w.Created += Change;
                w.Deleted += Change;
                w.Renamed += Change;
                w.Changed += Change;
                w.Error += delegate
                {
                    refreshWatch = true;
                    dirty = true;
                };
                w.EnableRaisingEvents = true;
                watchers.Add(w);
            }
            catch (Exception e)
            {
                refreshWatch = true;
                Log("Watch", e);
            }
        watchRetry = DateTime.UtcNow.AddSeconds(30);
    }
    void Change(object o, FileSystemEventArgs args)
    {
        Interlocked.Exchange(ref changedAt, DateTime.UtcNow.Ticks);
        dirty = true;
    }
    void PollDesktopFiles()
    {
        if (refreshWatch && DateTime.UtcNow >= watchRetry)
        {
            Watch();
            dirty = true;
        }
        if (!dirty || locked || transition != null || sectionDrag != null || Mouse.Captured != null ||
            DateTime.UtcNow.Ticks - Interlocked.Read(ref changedAt) < TimeSpan.TicksPerMillisecond * 150)
            return;
        dirty = false;
        Scan();
        if (!setup && !focus && !GuideOpen && !backupOpen)
            LayoutBoardPreservingSearch();
    }
    void LayoutBoardPreservingSearch()
    {
        bool editing = search != null && search.IsKeyboardFocusWithin;
        int start = search == null ? 0 : search.SelectionStart;
        int length = search == null ? 0 : search.SelectionLength;
        string text = search == null ? "" : search.Text;
        LayoutBoard();
        if (editing)
        {
            if (text != search.Text)
                search.Text = text;
            search.Focus();
            search.Select(Math.Min(start, text.Length), Math.Max(0, Math.Min(length, text.Length - start)));
        }
    }

    // Respect already hidden icon lists. Reconnect after the shell is rebuilt.
    DateTime iTopCheck;
    readonly DateTime startTime = DateTime.UtcNow;
    int guardFailures;
#if QA_ISOLATED
    string reportedState;
#endif
    void Tick(object sender, EventArgs args)
    {
        if (closing)
            return;
        if (safeRequest != null && !locked && !savingRecovery && safeRequest.WaitOne(0))
        {
            if (!safeMode)
                EnterSafeMode("已按你的请求暂停普通模式。");
            if (!IsVisible)
                Reveal();
        }
        if (wake.WaitOne(0))
        {
#if QA_ISOLATED
            File.WriteAllText(Path.Combine(dir, "awake-" + desktopPid + ".txt"), "single");
#else
            Reveal();
#endif
        }
#if QA_ISOLATED
        CheckIsolatedArrangement();
        string state = hwnd + "|" + (helper == null ? 0 : helper.Id) + "|" + cfg.opacity;
        if (state != reportedState)
        {
            RecoveryFiles.Commit(Path.Combine(dir, "state.txt"), System.Text.Encoding.UTF8.GetBytes(state));
            reportedState = state;
        }
#endif
        if (safeMode)
            return;
        MaintainDailyBackup(DateTime.Now);
        PollDesktopFiles();
        UpdateTime();
        Status();
        MonitorLayer();
        if (checkStart && DateTime.UtcNow > startTime.AddSeconds(5))
        {
            checkStart = false;
            try
            {
                File.WriteAllLines(Path.Combine(dir, "last-start.txt"), new[] {
                    "Version " + typeof(Qiyu).Assembly.GetName().Version,
                    "Process " + desktopPid,
                    "Tray icon px " + (tray == null || tray.Icon == null ? 0 : tray.Icon.Width),
                    "Launch " + launchMode,
                    "Job " + JobState(),
                    "Desktop " + activeDesk,
                    "Icons hidden " + (watched != IntPtr.Zero && !Desk.IsWindowVisible(watched)),
                    "Guard " + (helper != null && !helper.HasExited),
                    "Panel " + Desk.IsWindowVisible(hwnd),
                    "Above shell " + Desk.AboveDesktop(hwnd, watched),
                    "Below application windows " + Desk.IsAtDesktop(hwnd, watched, FrostHandle),
                    "Frost visible " + (frost != null && frost.Visible),
                    "Frost aligned " + (frost != null && frost.Under(hwnd)),
                    "Frost count " + (frost == null ? 0 : frost.Count),
                    "Frost strength " + cfg.frost,
                    "Startup " + Startup(),
                    "Light theme " + cfg.light,
                    "Typeface " + FontFamily.Source,
                    "Text rendering " + TextOptions.GetTextRenderingMode(root),
                    "Toolbar text matches theme " +
                        (clock != null && search != null && clock.Effect == shadow &&
                         search.Effect == shadow && (shadow == null) == cfg.light),
                    "Animations enabled " + UiMotion.Enabled,
                    "Motion healthy " + !motionFault,
                    "Motion idle " + (transition == null && pan == null && pageSlide == null && liveClocks == 0 &&
                                      (pageDeadline == null || !pageDeadline.IsEnabled) &&
                                      (motionDeadline == null || !motionDeadline.IsEnabled)),
                    "Drop idle " + (hovering == null && dropped == null && dragItem == null),
                    "Text backing " + cfg.readingLight,
                    "Panel topmost " + Desk.IsTopmost(hwnd),
                    "Codex visible " + (codexButton != null && codexButton.IsVisible && Codex != null &&
                                        cache.ContainsKey(IconKey(Codex))),
                    "Items " + items.Count,
                    "Visible sections " + views.Count,
                    "Removed sections " + cfg.sections.Count(s => s.removed),
                    "Layout bounds valid " + views.All(v => InsideWorkspace(v.frame, Workspace())),
                    "Pins " + cfg.pins.Count,
                    "Saved opacity " + cfg.opacity,
                    "Toolbar transparency " + Math.Round(100 * (1 - toolsSkin.Body.Opacity)),
                    "Synchronized surfaces " + (Math.Abs(toolsSkin.Body.Opacity - surface.Body.Opacity) < .001),
                    "All glass aligned " +
                        (frost != null && frost.Visible &&
                         frost.MatchesOpacity(cfg.frost / 100f * Math.Min(1, cfg.opacity / 25f))),
                    "Slider transparency " + (quickSlider == null ? "hidden" : quickSlider.Value.ToString()),
                    "Pending icons " + waiting.Count,
                    "Blank gesture " + mouseReady,
                    "Double click time " + wallpaperClicks.Interval,
                    "Gesture hidden " + gestureHidden,
                    "Shell targets recognized " + BlankDesktop.CheckDesktopTarget(watched)
                });
            }
            catch (Exception e)
            {
                Log("StartCheck", e);
            }
        }
        if (TrialWindow || (!cfg.autoDesk && !activeDesk))
            return;
        if (DateTime.UtcNow >= checkAt)
        {
            checkAt = DateTime.UtcNow.AddSeconds(3);
            if (DateTime.UtcNow >= iTopCheck)
            {
                iTopCheck = DateTime.UtcNow.AddSeconds(10);
                if (Itop())
                {
                    if (activeDesk)
                    {
                        StopGuard();
                        Tell("检测到 iTop，已暂停桌面模式");
                        if (setup)
                            Draw();
                    }
                    checkAt = iTopCheck;
                    return;
                }
            }
            var h = Desk.List();
            if (activeDesk && (h == IntPtr.Zero || watched != h))
            {
                StopGuard();
                Tell("正在重新连接系统桌面");
                guardFailures = 0;
            }
            if (activeDesk && helper != null && (helper.HasExited || Desk.IsWindowVisible(watched)))
            {
                StopGuard();
                guardFailures++;
                if (guardFailures >= 3)
                {
                    Tell("系统暂时无法隐藏图标，稍后自动重试");
                    checkAt = DateTime.UtcNow.AddSeconds(60);
                    guardFailures = 0;
                    if (setup)
                        Draw();
                    return;
                }
                checkAt = DateTime.UtcNow.AddSeconds(1);
                return;
            }
            if (activeDesk && helper == null && Desk.IsWindowVisible(h))
                activeDesk = false;
            if (!activeDesk && h != IntPtr.Zero)
            {
                EnableDesk(false);
                if (setup)
                    Draw();
            }
            else if (activeDesk)
                guardFailures = 0;
        }
        if (!activeDesk)
            return;
        var f = Desk.GetForegroundWindow();
        var c = Desk.Class(f);
        bool home = c == "Progman" || c == "WorkerW";
        if (ShouldShowOnReturn(home))
        {
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            if (!IsVisible)
                Show();
            SettlePanel();
            // Do not steal focus from other work when the desktop comes back.
        }
        onDesktop = home || f == hwnd;
    }
    void StopGuard()
    {
        StopLaunchWatch();
        requestedFront = false;
        if (stop != null)
        {
            stop.Set();
            stop.Dispose();
            stop = null;
        }
        if (helper != null)
        {
            try
            {
                helper.WaitForExit(850);
            }
            catch
            {
            }
            helper.Dispose();
            helper = null;
            Desk.Restore(watched);
        }
        watched = IntPtr.Zero;
        activeDesk = false;
        ConfigureGesture();
    }
    void EnableDesk(bool interactive)
    {
        if (activeDesk || test || preview || trialBuild || safeMode)
            return;
        if (Itop())
        {
            checkAt = DateTime.UtcNow.AddSeconds(10);
            if (interactive && GuideOpen)
                Tell("请先从托盘退出 iTop，再试一次。你也可以先预览。");
            else if (interactive)
                MessageBox.Show(this, "请从任务栏托盘退出 iTop 后再启用桌面模式。Wallpaper Engine 可以保持运行。",
                                "栖屿桌面");
            return;
        }
        var h = Desk.List();
        if (h == IntPtr.Zero)
        {
            Tell("等待 Windows 桌面就绪");
            return;
        }
        watched = h;
        checkAt = DateTime.UtcNow.AddSeconds(4);
        if (Desk.IsWindowVisible(h))
        {
            try
            {
                string id = session + Guid.NewGuid().ToString("N");
                stop = new EventWaitHandle(false, EventResetMode.ManualReset, id);
                using (var self = Process.GetCurrentProcess()) helper = Process.Start(
                    new ProcessStartInfo(exe, "--guard " + self.Id + " " + h + " " +
                                                  id) { UseShellExecute = false, CreateNoWindow = true });
                if (helper == null)
                    throw new InvalidOperationException("图标保护不可用");
            }
            catch (Exception e)
            {
                Log("DesktopGuard", e);
                StopGuard();
                Tell("未能启动图标恢复进程");
                return;
            }
        }
        activeDesk = true;
        ConfigureGesture();
        if (waitingForShell)
        {
            waitingForShell = false;
            ClearGestureState();
            ShowActivated = false;
            if (!IsVisible)
                Show();
            SettlePanel();
            Status();
        }
        QueueSettle();
        if (!cfg.autoDesk)
        {
            cfg.autoDesk = true;
            cfg.guidePending = false;
            Save();
        }
        if (interactive)
            Tell("桌面模式已开启，退出时恢复原图标");
    }
}

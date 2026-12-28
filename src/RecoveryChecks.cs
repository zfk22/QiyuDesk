using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Qiyu
{
    static bool Rejects(Action attempt)
    {
        try { attempt(); return false; }
        catch (Exception) { return true; }
    }

    void CheckJournal(string folder)
    {
        Func<bool, RunJournal> boot = request => {
            var record = new RunJournal(folder);
            record.Begin(request);
            return record;
        };
        var current = boot(false);
        Check("fresh journal begins normally", !current.Interrupted && !current.Safe && current.Interruptions == 0);
        current.End();
        current = boot(false);
        Check("clean exit leaves no warning", !current.Safe && !current.Interrupted);
        current = boot(false);
        Check("one interrupted run only warns", !current.Safe && current.Interrupted && current.Interruptions == 1);
        current.End();
        current = boot(false);
        Check("clean exit breaks a crash sequence", !current.Safe && current.Interruptions == 0);
        boot(false);
        current = boot(false);
        Check("two consecutive failures stop the board", current.Safe && current.Interruptions == 2);
        current.Resume();
        current = boot(false);
        Check("failed resume returns straight to safety", current.Safe && current.Interruptions == 2);
        current.End();
        current = boot(false);
        Check("explicitly closing safe mode keeps it paused", current.Safe && !current.Interrupted);
        current.Resume();
        current.End();
        current = boot(false);
        Check("successful normal run clears safety state", !current.Safe && !current.Interrupted);
        current.End();
        current = boot(true);
        Check("manual recovery launch pauses without counting a crash", current.Safe && current.Interruptions == 0);
        current.Resume();
        current.Pause();
        current = boot(false);
        Check("interrupted recovery stays in recovery", current.Safe && current.Interrupted);
        string state = Path.Combine(folder, "run.state");
        File.WriteAllText(state, "garbage");
        current = boot(false);
        Check("malformed state defaults to safe", current.Safe && current.Uncertain);
        File.WriteAllBytes(state, new byte[90]);
        current = boot(false);
        Check("oversized marker cannot force desktop mode", current.Safe && current.Uncertain);
        current.Resume();
        current.End();
        Check("no staging leftovers", !Directory.GetFiles(folder, "*.tmp").Any());
    }

    void CheckVault(string folder)
    {
        DateTime now = DateTime.Today.AddHours(8);
        var store = new BackupVault(folder, BuildNumber, ParseConfig);
        var doc = LayoutBytes(new Config { initialized = true, opacity = 24 });
        string another = Path.Combine(folder, "backups", "notes.xml");
        var keep = store.Save("manual", doc, now.AddDays(-18));
        File.WriteAllText(another, "unrelated");
        var invalid = store.Save("daily", doc, now.AddDays(-16));
        File.WriteAllText(invalid.PathName, "<Config/>");
        for (int n = 10; n >= 0; --n)
            store.Daily(now.AddDays(-n), () => doc);
        var records = store.List();
        Check("automatic retention covers today and six previous dates",
              records.Count(x => x.Kind == "daily" && store.Valid(x)) == 7 &&
              records.Where(x => x.Kind == "daily" && store.Valid(x)).Min(x => x.When) == now.AddDays(-6));
        Check("manual snapshots and unrecognized files survive rotation",
              store.Valid(keep) && File.ReadAllText(another) == "unrelated" && records.Count == 9);
        Check("rotation never erases evidence of corruption",
              !store.Valid(invalid) && File.Exists(invalid.PathName));
        int calls = 0;
        store.Daily(now.AddMinutes(1), () => { calls++; return doc; });
        Check("relaunch on same day does not resnapshot", calls == 0);
        var today = records.First(x => x.When.Date == now.Date);
        using (var held = new FileStream(today.PathName, FileMode.Open, FileAccess.Read, FileShare.None))
            Check("unavailable daily snapshot defers rotation without duplicates",
                  Rejects(() => store.Daily(now.AddMinutes(2), () => { calls++; return doc; })) &&
                  calls == 0 && store.List().Count == records.Count);
        store.Daily(now.AddMinutes(3), () => { calls++; return doc; });
        Check("daily retry reuses unlocked record", calls == 0 && store.Valid(today));
        File.WriteAllBytes(today.PathName, LayoutBytes(new Config { initialized = true, opacity = 90 }));
        Check("altered but valid XML rejected by digest", !store.Valid(today));
        store.Daily(now.AddMinutes(2), () => { calls++; return doc; });
        Check("corrupted daily record can be replaced without deleting it",
              calls == 1 && !store.Valid(today) && store.List().Count(x => x.When.Date == now.Date && store.Valid(x)) == 1);
        int before = store.List().Count;
        Check("refused snapshot never prunes older history",
              Rejects(() => store.Daily(now.AddDays(21), () => new byte[2])) && store.List().Count == before);
        Check("reject DTD even with a self-contained document",
              Rejects(() => store.Save("manual", Encoding.UTF8.GetBytes("<!DOCTYPE Config><Config/>"), now)));
        Check("empty layout rejected before it becomes a restore point",
              Rejects(() => store.Save("manual", Encoding.UTF8.GetBytes("<Config/>"), now)));
        Check("size guard runs before deserialization",
              Rejects(() => store.Save("manual", new byte[8388609], now)) && store.List().Count == before);
        var outside = Path.Combine(folder, Path.GetFileName(keep.PathName));
        File.Copy(keep.PathName, outside);
        Check("reject candidates outside controlled directory",
              !store.Valid(new LayoutBackup { PathName = outside, Hash = keep.Hash }));
        for (int n = 0; n < 15; n++)
            store.Save("restore", doc, now.AddSeconds(n));
        store.TrimUndo();
        Check("last ten rollback snapshots and manual history retained independently",
              store.List().Count(x => x.Kind == "restore") == 10 && store.Valid(keep) &&
              store.List().Where(x => x.Kind == "restore").Min(x => x.When) == now.AddSeconds(5));
        var earlier = new BackupVault(folder, "1.9.1", ParseConfig);
        var path = Path.Combine(folder, "current.xml");
        var bin = Path.Combine(folder, "mock-image.bin");
        File.WriteAllBytes(path, doc);
        File.WriteAllText(bin, "first");
        earlier.PrepareVersion(path, bin, now);
        File.WriteAllText(bin, "next");
        store.PrepareVersion(path, bin, now.AddHours(1));
        store.PrepareVersion(path, bin, now.AddHours(2));
        Check("previous layout is protected exactly once at a version change",
              store.List().Count(x => x.Kind == "initial") == 1 &&
              store.List().Count(x => x.Kind == "upgrade" && x.Version == "1.9.1") == 1);
        Check("version change keeps both application archives without executing them",
              File.ReadAllText(Path.Combine(store.Folder, "QiyuDesk-1.9.1.exe.bak")) == "first" &&
              File.ReadAllText(Path.Combine(store.Folder, "QiyuDesk-" + BuildNumber + ".exe.bak")) == "next");
        Check("version capture preserves original layout bytes", File.ReadAllBytes(path).SequenceEqual(doc));
        var archive = Path.Combine(store.Folder, "QiyuDesk-" + BuildNumber + ".exe.bak");
        File.WriteAllText(archive, "corrupt");
        store.PrepareVersion(path, bin, now.AddHours(3));
        Check("a damaged program archive is repaired without rotating layout history",
              File.ReadAllText(archive) == "next" && store.List().Count(x => x.Kind == "upgrade") == 1);
        var occupied = Path.Combine(folder, "occupied");
        File.WriteAllText(occupied, "full");
        var unavailable = new BackupVault(occupied, BuildNumber, ParseConfig);
        Check("an unwritable destination is reported, never assumed successful",
              Rejects(() => unavailable.Save("manual", doc, now)) && File.ReadAllText(occupied) == "full");
    }

    Button RecoveryControl(string id)
    {
        root.UpdateLayout();
        return TextTree(root).OfType<Button>().SingleOrDefault(b => AutomationProperties.GetAutomationId(b) == id);
    }

    void ChooseRecovery(string id)
    {
        Button button = RecoveryControl(id);
        if (button == null || !button.IsVisible || !button.IsEnabled)
            throw new InvalidOperationException("Unavailable recovery action " + id);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        root.UpdateLayout();
    }

    void CheckRecoverySummary()
    {
        root.UpdateLayout();
        var labels = TextTree(root).OfType<TextBlock>().Where(t => t.IsVisible).ToArray();
        var title = labels.Single(t => t.Text == "备份与恢复");
        var automatic = labels.Single(t => t.Text == "自动备份已开启");
        var action = RecoveryControl("BackupNow");
        Func<FrameworkElement, double> center = control =>
            control.TranslatePoint(new Point(0, control.ActualHeight / 2), root).Y;
        string mode = cfg.light ? "light" : "dark";
        Check(mode + " header contains only its title and action above the status card",
              labels.Where(t => center(t) < center(automatic) - 20)
                    .All(t => t == title || t.Text == "返回设置"));
        Check(mode + " ready state is one centered row with an actionable button",
              Math.Abs(center(automatic) - center(action)) < 2 && action.IsEnabled &&
              labels.Where(t => Math.Abs(center(t) - center(automatic)) < 30)
                    .All(t => t == automatic || t.Text == "立即备份"));
    }

    void RecoveryShot(string filename)
    {
        root.UpdateLayout();
        var view = (Viewbox)root.Children[0];
        var target = (FrameworkElement)view.Child;
        var bounds = new Rect(target.RenderSize);
        var layer = new DrawingVisual();
        using (var dc = layer.RenderOpen())
            dc.DrawRectangle(new VisualBrush(target) { Stretch = Stretch.Fill }, null, bounds);
        const double scale = 1.5;
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(bounds.Width * scale),
                                         (int)Math.Ceiling(bounds.Height * scale),
                                         96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bmp.Render(layer);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using (var f = File.Create(filename + ".png")) enc.Save(f);
    }

    void UseRecoveryTestProfile(string folder)
    {
        dir = folder;
        Directory.CreateDirectory(dir);
        vault = new BackupVault(dir, BuildNumber, ParseConfig);
        journal = new RunJournal(dir);
        journal.Begin(false);
        cfg = new Config { initialized = true, opacity = 33, compact = false };
        NormalizeSections(cfg);
        backedUpDate = nextBackupCheck = DateTime.MinValue;
        undoRestore = null;
        recoveryMessage = safetyReason = vaultWarning = "";
        backupOpen = safeMode = brokenLayout = profileBlocked = pendingSave = recovered = journalFault = false;
        ResetViewState();
    }

    NavigationAction NavigationControl(string id)
    {
        root.UpdateLayout();
        return TextTree(root).OfType<NavigationAction>().SingleOrDefault(b => b.IsVisible &&
               AutomationProperties.GetAutomationId(b) == id);
    }

    void VisitBackups()
    {
        if (!setup)
            Settings();
        OpenRecovery();
    }

    void CheckRecoveryUI(string folder)
    {
        UseRecoveryTestProfile(folder);
        cfg.guidePending = true;
        MaintainDailyBackup(DateTime.Now);
        Check("unconfirmed onboarding cannot replace backups", vault.List().Count == 0);
        cfg.guidePending = false;
        string sample = Path.Combine(roots[0], "sample.txt");
        File.WriteAllText(sample, "original");
        for (int i = 0; i < 6; ++i)
            cfg.pins.Add(Path.Combine(roots[0], "sample" + i + ".txt"));
        cfg.opacity = 45;
        vault.Daily(DateTime.Now.AddDays(-2), () => LayoutBytes(cfg));
        cfg.opacity = 30;
        cfg.compact = true;
        vault.Daily(DateTime.Now.AddDays(-1), () => LayoutBytes(cfg));
        cfg.opacity = 23;
        cfg.compact = false;
        MaintainDailyBackup(DateTime.Now.AddMinutes(-1).Date == DateTime.Today ?
                            DateTime.Now.AddMinutes(-1) : DateTime.Today);
        cfg.opacity = 33;
        cfg.custom.Add("收藏夹");
        cfg.rules.Add(new Rule { path = sample, group = cfg.custom[0] });
        NormalizeSections(cfg);
        cfg.sections[0].expanded = new SectionBounds { x = .12, y = .23, w = .41, h = .37 };
        cfg.sections[1].removed = true;
        Save();
        Scan();
        LayoutBoard();
        OpenRecovery();
        Check("no recovery control or direct navigation from the desktop",
              NavigationControl("OpenRecovery") == null && !backupOpen &&
              !TextTree(root).OfType<TextBlock>().Any(t => t.Text == "备份与恢复"));
        Check("gear opens settings and exposes one backup action",
              GuideKey(NavigationControl("OpenSettings"), Key.Enter, Keyboard.KeyDownEvent) &&
              setup && NavigationControl("OpenRecovery") != null);
        preview = true;
        LayoutBoard();
        OpenRecovery();
        Check("temporary preview omits unavailable actions without changing normal preview",
              !backupOpen && NavigationControl("OpenRecovery") == null &&
              !TextTree(root).OfType<TextBlock>().Any(t => t.Text == "开机启动" || t.Text == "桌面模式"));
        preview = false;
        LayoutBoard();
        Check("keyboard activates the settings backup action",
              GuideKey(NavigationControl("OpenRecovery"), Key.Space, Keyboard.KeyDownEvent) &&
              backupOpen && (string)RecoveryControl("CloseRecovery").Content == "返回设置");
        Check("full backup panel replaces all active file targets", backupOpen && root.Children.Count == 1 &&
              views.Count == 0 && dock == null && search == null && RecoveryControl("BackupNow").IsEnabled);
        CheckRecoverySummary();
        RecoveryShot("backups");
        ChooseRecovery("BackupNow");
        var selected = vault.List().First();
        Check("manual button captures current layout", selected.Kind == "manual" && vault.Load(selected).opacity == 33);
        ChooseRecovery("CloseRecovery");
        Check("close returns to settings", !backupOpen && !safeMode && setup && NavigationControl("OpenRecovery") != null);
        Check("closing settings leaves a clean board",
              GuideKey(NavigationControl("OpenSettings"), Key.Enter, Keyboard.KeyDownEvent) &&
              !setup && search != null && NavigationControl("OpenRecovery") == null);
        cfg = new Config { initialized = true, light = true, opacity = 61, compact = true };
        NormalizeSections(cfg);
        Save();
        VisitBackups();
        cfg.opacity = 66;
        ScheduleSave();
        ChooseRecovery("RestorePoint0");
        Check("one click restores layout, opacity and theme", cfg.opacity == 33 && !cfg.light && !cfg.compact &&
              !backupOpen && !pendingSave && !later.IsEnabled && ReadConfig(file).opacity == 33);
        Check("section bounds, removals, rules, pins and custom groups survive",
              cfg.sections[0].expanded.x == .12 && cfg.sections[1].removed && cfg.custom.Single() == "收藏夹" &&
              cfg.pins.Count == 6 && cfg.rules.Single().path == sample && items.Single().group == "收藏夹");
        Check("undo point includes edits not yet flushed", undoRestore != null && vault.Load(undoRestore).opacity == 66);
        Check("previous disk version and actual desktop file remain intact",
              ReadConfig(file + ".bak").opacity == 61 && File.ReadAllText(sample) == "original");
        Pump(400);
        Check("old debounce cannot overwrite restored layout", ReadConfig(file).opacity == 33);
        VisitBackups();
        Check("history paginated after restore", !RecoveryControl("EarlierPage").IsEnabled &&
              RecoveryControl("LaterPage").IsEnabled && RecoveryControl("UndoRestore").IsEnabled);
        ChooseRecovery("LaterPage");
        Check("last page is bounded", recoveryPage == 1 && !RecoveryControl("LaterPage").IsEnabled &&
              RecoveryControl("RestorePoint0").IsEnabled);
        ChooseRecovery("EarlierPage");
        ChooseRecovery("UndoRestore");
        Check("undo restores the pre-click state", !backupOpen && cfg.light && cfg.compact && cfg.opacity == 66 &&
              cfg.pins.Count == 0 && ReadConfig(file).opacity == 66);
        VisitBackups();
        CheckRecoverySummary();
        RecoveryShot("backups-light");
        byte[] unchanged = File.ReadAllBytes(file);
        using (var held = new FileStream(selected.PathName, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Check("temporarily locked snapshot reports retry instead of corruption",
                  !RestoreLayout(selected) && recoveryMessage.Contains("占用") &&
                  RecoveryControl("ReloadBackups").IsEnabled && File.ReadAllBytes(file).SequenceEqual(unchanged));
        }
        ChooseRecovery("ReloadBackups");
        Check("unlock refresh clears the error and leaves the profile untouched",
              RecoveryControl("ReloadBackups") == null && !recoveryError && vault.Valid(selected) &&
              File.ReadAllBytes(file).SequenceEqual(unchanged));
        var changed = vault.Save("manual", LayoutBytes(cfg), DateTime.Now.AddMinutes(2));
        File.WriteAllText(changed.PathName, "<Config/>");
        Check("mutation between display and click refuses restore",
              !RestoreLayout(changed) && recoveryError && cfg.opacity == 66 && File.ReadAllBytes(file).SequenceEqual(unchanged));
        Check("failed integrity check disables restore action", !RecoveryControl("RestorePoint0").IsEnabled);
        int undoCount = vault.List().Count(x => x.Kind == "restore");
        using (var occupied = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
            Check("locked current file cancels restore without mutating memory",
                  !RestoreLayout(selected) && cfg.opacity == 66 && recoveryError && !savingRecovery);
        Check("failed restore creates no spurious undo record", vault.List().Count(x => x.Kind == "restore") == undoCount);
        Check("failed swap leaves disk unchanged and no temporary file",
              File.ReadAllBytes(file).SequenceEqual(unchanged) && !Directory.GetFiles(dir, "*.tmp").Any());
        var dailyRecord = vault.List().First(x => x.Kind == "daily" && x.When.Date == DateTime.Today);
        backedUpDate = DateTime.MinValue;
        DateTime retryTime = DateTime.Today.AddHours(12);
        using (var busy = new FileStream(dailyRecord.PathName, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            MaintainDailyBackup(retryTime);
            root.UpdateLayout();
            Check("open panel reports a blocked daily backup without reopening",
                  TextTree(root).OfType<TextBlock>().Any(t => t.IsVisible && t.Text == "今日备份待完成") &&
                  nextBackupCheck == retryTime.AddMinutes(5));
        }
        MaintainDailyBackup(retryTime.AddMinutes(4));
        Check("blocked daily backup waits for the retry interval", backedUpDate == DateTime.MinValue);
        MaintainDailyBackup(retryTime.AddMinutes(5));
        root.UpdateLayout();
        Check("successful retry refreshes the open panel and preserves history",
              TextTree(root).OfType<TextBlock>().Any(t => t.IsVisible && t.Text == "自动备份已开启") &&
              vault.Valid(dailyRecord) && vault.List().Count(x => x.Kind == "daily") == 3);
        var goodVault = vault;
        string blocked = Path.Combine(dir, "blocked");
        File.WriteAllText(blocked, "busy");
        vault = new BackupVault(blocked, BuildNumber, ParseConfig);
        backedUpDate = DateTime.MinValue;
        LayoutBoard();
        root.UpdateLayout();
        Check("unavailable storage still explains how to retry",
              TextTree(root).OfType<TextBlock>().Any(t => t.IsVisible && t.Text.Contains("自动重试")));
        ManualBackup();
        Check("manual write errors leave the current file untouched", recoveryError && !savingRecovery &&
              File.ReadAllBytes(file).SequenceEqual(unchanged) && File.ReadAllText(blocked) == "busy");
        vault = goodVault;
        RecoveryFeedback("", false);
        ChooseRecovery("EnterSafety");
        Check("manual safety releases desktop and suspends watches", safeMode && backupOpen && journal.Safe &&
              watchers.Count == 0 && !activeDesk && helper == null && !mouseReady && !UiMotion.UserEnabled);
        int count = vault.List().Count;
        MaintainDailyBackup(DateTime.Now.AddDays(2));
        Check("safe mode cannot rotate history or reactivate desktop", vault.List().Count == count && !activeDesk);
        CloseRecovery();
        Check("closing the sheet cannot dismiss safety", backupOpen && safeMode && RecoveryControl("CloseRecovery") == null);
        Check("restoring from safety does not start the normal board", RestoreLayout(selected) && backupOpen &&
              safeMode && !activeDesk && helper == null && cfg.opacity == 33);
        Check("safe recovery offers explicit resume", RecoveryControl("ResumeNormal").IsEnabled && !recoveryError);
        RecoveryShot("recovered");
        ChooseRecovery("ResumeNormal");
        Check("explicit resume refreshes board and clears pause", !backupOpen && !safeMode && !journal.Safe &&
              search != null && cfg.opacity == 33 && cfg.light == false);
        double oldHeight = Height;
        Height = 565;
        Settings();
        root.UpdateLayout();
        var scroll = TextTree(body).OfType<ScrollViewer>().OrderByDescending(s => s.ScrollableHeight).First();
        scroll.ScrollToVerticalOffset(92);
        Pump(75);
        double before = scroll.VerticalOffset;
        OpenRecovery();
        Check("Escape returns from history to settings",
              GuideKey(RecoveryControl("CloseRecovery"), Key.Escape, Keyboard.PreviewKeyDownEvent) &&
              setup && !backupOpen);
        Pump(75);
        var returned = TextTree(body).OfType<ScrollViewer>().OrderByDescending(s => s.ScrollableHeight).First();
        Check("return to settings preserves scroll position", before > 0 && Math.Abs(before - returned.VerticalOffset) < 2);
        Height = oldHeight;
        LayoutBoard();
        Check("tests never modify desktop files", File.ReadAllText(sample) == "original");
        var daily = vault.List().First(x => x.When.Date == DateTime.Today && x.Kind == "daily");
        File.WriteAllText(daily.PathName, "broken");
        OpenRecovery();
        Check("opening recovery rechecks the current day instead of trusting cached success",
              !vault.Valid(daily) && vault.List().Count(x => x.Kind == "daily" && x.When.Date == DateTime.Today &&
              vault.Valid(x)) == 1 && backedUpDate == DateTime.Today);
        CloseRecovery();
    }

    void StressRecovery(string folder)
    {
        UseRecoveryTestProfile(folder);
        cfg.animate = false;
        cfg.opacity = 58;
        Save();
        var stamp = DateTime.Now.AddMinutes(-15);
        var older = new Config { initialized = true, animate = false, light = true, autoDesk = true, opacity = 16 };
        NormalizeSections(older);
        var point = vault.Save("manual", LayoutBytes(older), stamp);
        MaintainDailyBackup(stamp);
        MaintainDailyBackup(stamp.AddDays(1));
        Check("midnight while open creates the next daily restore point", vault.List().Count(e => e.Kind == "daily") == 2);
        for (int n = 0; n < 32; ++n)
        {
            VisitBackups();
            if (!RestoreLayout(point) || !cfg.light || cfg.autoDesk || cfg.opacity != 16 || undoRestore == null)
                throw new InvalidOperationException("Restore loop failed at " + n);
            VisitBackups();
            ChooseRecovery("UndoRestore");
            if (cfg.opacity != 58 || cfg.light || cfg.autoDesk || ReadConfig(file).opacity != 58 ||
                backupOpen || pendingSave || savingRecovery || activeDesk || helper != null)
                throw new InvalidOperationException("Undo loop failed at " + n);
            if ((n + 1) % 4 == 0)
            {
                VisitBackups();
                ChooseRecovery("EnterSafety");
                ChooseRecovery("ResumeNormal");
                Pump(15);
            }
        }
        Check("32 restore and undo cycles preserve disk, theme and overlay settings",
              cfg.opacity == 58 && !cfg.light && !cfg.autoDesk && !pendingSave);
        Check("eight manual pause and resume cycles release stale UI and desktop services",
              !safeMode && !journal.Safe && !backupOpen && helper == null && !activeDesk &&
              watchers.Count == 0 && search != null && !mouseReady && history.Count == 0);
        Check("repeated recovery keeps the latest ten pre-restore points only",
              vault.List().Count(e => e.Kind == "restore" && vault.Valid(e)) == 10 && vault.Valid(point) &&
              vault.List().Count(e => e.Kind == "manual") == 1);
        Check("stress leaves no staging files",
              !Directory.GetFiles(folder, "*.tmp", SearchOption.AllDirectories).Any());
    }

    void CheckRecoveryFallbacks(string baseDir)
    {
        UseRecoveryTestProfile(Path.Combine(baseDir, "fallback"));
        cfg.opacity = 72;
        cfg.autoDesk = true;
        Save();
        var preserved = vault.Save("manual", LayoutBytes(cfg), DateTime.Now.AddDays(-1));
        cfg.opacity = 51;
        Save();
        var last = vault.Save("manual", LayoutBytes(cfg), DateTime.Now);
        File.WriteAllText(file, "<truncated");
        LoadConfig();
        Check("older two-file backup remains first choice", !safeMode && cfg.opacity == 72 &&
              ReadConfig(file).opacity == 72 && ReadConfig(file + ".bak").opacity == 72);
        File.WriteAllText(file, "<broken");
        File.WriteAllText(file + ".bak", "bad");
        File.WriteAllText(last.PathName, "bad");
        LoadConfig();
        Check("history fallback skips invalid candidates and pauses automatically",
              safeMode && journal.Safe && !brokenLayout && !cfg.autoDesk && cfg.opacity == 72 &&
              vault.Valid(preserved) && !vault.Valid(last) && !ReadConfig(file).autoDesk);
        Check("corrupted primary preserved separately", Directory.GetFiles(dir, "*.damaged.*").Any());
        UseRecoveryTestProfile(Path.Combine(baseDir, "corrupt"));
        File.WriteAllText(file, "bad primary");
        File.WriteAllText(file + ".bak", "bad fallback");
        LoadConfig();
        Check("no viable history preserves both original files", brokenLayout && safeMode && !cfg.initialized &&
              File.ReadAllText(file) == "bad primary" && File.ReadAllText(file + ".bak") == "bad fallback");
        backupOpen = true;
        LayoutBoard();
        ResumeNormal();
        Check("unreadable data cannot silently activate normal mode",
              safeMode && !activeDesk && RecoveryControl("ResetDamaged") != null && RecoveryControl("ResumeNormal") == null);
        ChooseRecovery("ResetDamaged");
        Check("explicit repair keeps damaged material and safe mode",
              safeMode && !brokenLayout && !ReadConfig(file).autoDesk && !ReadConfig(file).initialized &&
              Directory.GetFiles(dir, "*.damaged.*").Any(p => File.ReadAllText(p) == "bad primary"));
        Check("repair of a blank profile cannot bypass onboarding", NeedsGuide(ReadConfig(file)));
        UseRecoveryTestProfile(Path.Combine(baseDir, "sharing"));
        cfg.opacity = 48;
        Save();
        cfg.opacity = 91;
        Save();
        var point = vault.Save("daily", LayoutBytes(cfg), DateTime.Now);
        byte[] latest = File.ReadAllBytes(file);
        using (var lockedFile = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            PrepareProfile();
            LayoutBoard();
            Check("locked primary enters read-only recovery instead of loading the old fallback",
                  safeMode && backupOpen && profileBlocked && !pendingSave && RecoveryControl("RetryProfile").IsEnabled &&
                  RecoveryControl("ResetDamaged") == null && !RecoveryControl("RestorePoint0").IsEnabled);
            Check("locked file reason remains visible",
                  TextTree(root).OfType<TextBlock>().Any(t => t.IsVisible && t.Text == safetyReason));
            Check("locked primary prevents keyboard and direct restore", !RestoreLayout(point));
            ChooseRecovery("RetryProfile");
            Check("unsuccessful reread stays paused without queuing writes", safeMode && !pendingSave && profileBlocked);
        }
        ChooseRecovery("RetryProfile");
        Check("unlock reloads the newest data without changing either file",
              safeMode && !profileBlocked && !brokenLayout && !pendingSave && cfg.opacity == 91 &&
              File.ReadAllBytes(file).SequenceEqual(latest) && ReadConfig(file + ".bak").opacity == 48 &&
              RecoveryControl("ResumeNormal").IsEnabled && !Directory.GetFiles(dir, "*.damaged.*").Any());
        UseRecoveryTestProfile(Path.Combine(baseDir, "empty-layout"));
        cfg.opacity = 47;
        Save();
        cfg.opacity = 69;
        Save();
        File.WriteAllText(file, "<Config>  </Config>");
        LoadConfig();
        if (!cfg.initialized) Scan();
        Check("empty element pair uses valid spare without overwriting it",
              ReadConfig(file).opacity == 47 && ReadConfig(file + ".bak").opacity == 47);
        Check("unrelated or nested settings cannot seed a blank profile",
              Rejects(() => ParseConfig(Encoding.UTF8.GetBytes("<Config><unknown/></Config>"))) &&
              Rejects(() => ParseConfig(Encoding.UTF8.GetBytes("<Config><future><opacity>80</opacity></future></Config>"))) &&
              Rejects(() => ParseConfig(Encoding.UTF8.GetBytes("<Config><opacity xmlns='other'>80</opacity></Config>"))));
        Check("older and extended layouts retain their recognized settings",
              ParseConfig(Encoding.UTF8.GetBytes("<Config><extra/><opacity>42</opacity></Config>")).opacity == 42);
        UseRecoveryTestProfile(Path.Combine(baseDir, "busy-history"));
        cfg.opacity = 23;
        vault.Save("daily", LayoutBytes(cfg), DateTime.Now.AddDays(-1));
        cfg.opacity = 86;
        var busyEntry = vault.Save("manual", LayoutBytes(cfg), DateTime.Now);
        File.WriteAllText(file, "unreadable primary");
        File.WriteAllText(file + ".bak", "unreadable spare");
        using (var busy = new FileStream(busyEntry.PathName, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            PrepareProfile();
            LayoutBoard();
            Check("newest unavailable snapshot blocks silent fallback to a stale one",
                  safeMode && profileBlocked && !pendingSave && RecoveryControl("RetryProfile").IsEnabled &&
                  File.ReadAllText(file) == "unreadable primary" &&
                  File.ReadAllText(file + ".bak") == "unreadable spare");
        }
        ChooseRecovery("RetryProfile");
        Check("retry after access returns uses the newest valid snapshot and stays paused",
              safeMode && !profileBlocked && !brokenLayout && cfg.opacity == 86 &&
              ReadConfig(file).opacity == 86 && !cfg.autoDesk && !activeDesk);
        UseRecoveryTestProfile(Path.Combine(baseDir, "two-crashes"));
        cfg.opacity = 28;
        Save();
        vault.Save("daily", LayoutBytes(cfg), DateTime.Now.AddDays(-2));
        cfg.compact = true;
        cfg.opacity = 34;
        vault.Save("daily", LayoutBytes(cfg), DateTime.Now.AddDays(-1));
        cfg.opacity = 23;
        cfg.compact = false;
        vault.Save("manual", LayoutBytes(cfg), DateTime.Now);
        BeginProtectedSession(false);
        BeginProtectedSession(false);
        PrepareProfile();
        LayoutBoard();
        Check("protected startup enters recovery immediately after two interrupted sessions",
              safeMode && backupOpen && journal.Interruptions == 2 && safetyReason.Contains("连续 2") &&
              RecoveryControl("QuitRecovery").IsEnabled && RecoveryControl("ResumeNormal").IsEnabled);
        RecoveryShot("safe-mode");
        Width = 526;
        Height = 370;
        LayoutBoard();
        root.UpdateLayout();
        var view = (Viewbox)root.Children[0];
        var r = view.TransformToAncestor(root).TransformBounds(new Rect(view.RenderSize));
        Check("recovery fits small screens", r.Width <= root.ActualWidth + 1 && r.Height <= root.ActualHeight + 1 &&
              RecoveryControl("RestorePoint0").IsVisible && RecoveryControl("ResumeNormal").IsVisible);
        EndProtectedSession();
        journal = null;
    }

    void CheckRecovery()
    {
        string baseDir = Path.Combine(dir, "recovery-" + Guid.NewGuid().ToString("N"));
        roots = new[] { Path.Combine(baseDir, "sample-desktop") };
        Directory.CreateDirectory(roots[0]);
        CheckJournal(Path.Combine(baseDir, "journal"));
        CheckVault(Path.Combine(baseDir, "retention"));
        CheckRecoveryUI(Path.Combine(baseDir, "ui"));
        if (stress)
            StressRecovery(Path.Combine(baseDir, "loop"));
        CheckRecoveryFallbacks(baseDir);
    }
}

using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Threading;
using System.Windows.Media;
using System.Windows.Threading;

partial class Qiyu
{
#if QIYU_TRIAL
    static readonly bool trialBuild = true;
#else
    static readonly bool trialBuild = false;
#endif
    static bool TrialWindow { get { return trialBuild && !test && !preview; } }
    static string BuildNumber { get { return typeof(Qiyu).Assembly.GetName().Version.ToString(3); } }
    static RunJournal journal;
    static bool journalFault;
    static EventWaitHandle safeRequest;
    BackupVault vault;
    bool safeMode, backupOpen, brokenLayout, profileBlocked, savingRecovery, trialImport;
    string safetyReason = "", vaultWarning = "", recoveryMessage = "";
    DateTime nextBackupCheck = DateTime.MinValue, backedUpDate = DateTime.MinValue;
    LayoutBackup undoRestore;

    static void BeginProtectedSession(bool request)
    {
        journal = new RunJournal(dir);
        try
        {
            journal.Begin(request);
        }
        catch (Exception e)
        {
            Log("RunMarker", e);
            journalFault = true;
        }
    }

    static void EndProtectedSession()
    {
        if (journal == null || journalFault)
            return;
        try { journal.End(); }
        catch (Exception e) { Log("CleanExit", e); }
    }

    static byte[] LayoutBytes(Config value)
    {
        using (var buffer = new MemoryStream())
        {
            xml.Serialize(buffer, value);
            return buffer.ToArray();
        }
    }

    void ImportTrialLayout()
    {
        if (File.Exists(file) || File.Exists(file + ".bak") || Directory.Exists(vault.Folder))
            return;
#if QA_ISOLATED
        string source = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "sample-layout.xml");
#else
        string source = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                     "QiyuDesk", "layout.xml");
#endif
        if (!File.Exists(source))
            return;
        try
        {
            // One-way import. No official profile path is passed to a writer.
            Config copy = ReadConfig(source);
            copy.autoDesk = false;
            RecoveryFiles.Commit(file, LayoutBytes(copy));
            trialImport = true;
        }
        catch (Exception e)
        {
            Log("TrialImport", e);
            vaultWarning = "未能读取已有布局，试用版使用独立配置。";
        }
    }

    void PrepareProfile()
    {
        if (journal != null)
        {
            vault = new BackupVault(dir, BuildNumber, ParseConfig);
            safeMode = journalFault || journal.Safe;
            if (journalFault || journal.Uncertain)
                safetyReason = "启动记录不可用，已暂停桌面接管。";
            else if (journal.Interrupted && journal.Interruptions >= 2)
                safetyReason = "检测到连续 " + journal.Interruptions + " 次未正常退出。";
            else if (safeMode)
                safetyReason = "普通模式已暂停。";
            if (TrialWindow)
                ImportTrialLayout();
        }
        try { LoadConfig(); }
        catch (Exception e)
        {
            if (vault == null)
                throw;
            Log("ProfileAccess", e);
            cfg = new Config();
            pendingSave = recovered = false;
            profileBlocked = brokenLayout = true;
            safetyReason = "布局或备份暂时无法访问。请解除占用或检查权限后重新读取。";
            PauseJournal();
        }
        if (vault == null)
            return;
        if (TrialWindow)
            cfg.autoDesk = false;
        if (!brokenLayout)
        {
            try
            {
                vault.PrepareVersion(trialImport ? null : file, exe, DateTime.Now);
            }
            catch (Exception e)
            {
                Log("VersionBackup", e);
                vaultWarning = "版本保护未完成，请检查备份目录和磁盘空间。";
            }
        }
        if (safeMode)
        {
            NormalizeSections(cfg);
            backupOpen = true;
        }
    }

    void RetryProfile()
    {
        if (!safeMode || !profileBlocked || savingRecovery || closing)
            return;
        profileBlocked = brokenLayout = false;
        recoveryMessage = vaultWarning = "";
        PrepareProfile();
        if (!brokenLayout)
            RecoveryFeedback("配置已重新读取，确认后可返回普通模式。", false);
        else
            LayoutBoard();
    }

    void RecoverMissingProfile(bool hadLayout)
    {
        if (vault == null)
            return;
        try
        {
            var entries = vault.List();
            if (!hadLayout && entries.Count == 0)
                return;
            foreach (var entry in entries)
            {
                Config candidate = vault.ReadCandidate(entry);
                if (candidate == null)
                    continue;
                // Never reconnect a historical desktop silently after losing both live files.
                candidate.autoDesk = false;
                PreserveDamaged();
                RecoveryFiles.Commit(file, LayoutBytes(candidate));
                cfg = candidate;
                safetyReason = "当前布局不可用，已找回 " + entry.When.ToString("MM 月 dd 日 HH:mm") + " 的备份。";
                PauseJournal();
                return;
            }
        }
        catch (Exception e)
        {
            Log("HistoryFallback", e);
            throw new IOException("暂时不能读取备份或保存找回的布局", e);
        }
        // Do not let Scan seed and overwrite an unreadable layout with defaults.
        brokenLayout = true;
        cfg = new Config();
        safetyReason = "未找到可用的布局。已保留原文件，等待你选择恢复方式。";
        PauseJournal();
    }

    void PauseJournal()
    {
        safeMode = true;
        if (journal == null)
            return;
        try { journal.Pause(); }
        catch (Exception e) { Log("PauseMarker", e); journalFault = true; }
    }

    void MaintainDailyBackup(DateTime now)
    {
        if (vault == null || safeMode || brokenLayout || cfg.guidePending || !cfg.initialized ||
            savingRecovery || closing || backedUpDate == now.Date || now < nextBackupCheck)
            return;
        nextBackupCheck = now.AddMinutes(5);
        try
        {
            vault.Daily(now, () => LayoutBytes(cfg));
            backedUpDate = now.Date;
            nextBackupCheck = DateTime.MinValue;
        }
        catch (Exception e)
        {
            Log("DailyBackup", e);
            Tell("每日备份未完成，将在 5 分钟后重试。");
        }
        // The panel may remain open across midnight or a scheduled retry.
        if (backupOpen)
            LayoutBoard();
    }

    const string TrialCopyNote = "已复制原布局供试用。这里的修改不会写回正式版。";

    void ClearTrialTip()
    {
        if (TrialWindow && notice == TrialCopyNote)
        {
            notice = "";
            expiry = DateTime.MinValue;
        }
    }

    void AnnounceProtection()
    {
        if (journal == null || safeMode || GuideOpen)
            return;
        if (journal.Interrupted)
            Tell("上次未正常退出。如需找回布局，请打开设置中的「备份与恢复」。");
        else if (vaultWarning.Length > 0)
            Tell(vaultWarning);
        else if (trialImport)
            Tell(TrialCopyNote);
    }

    void StartBoard()
    {
        if (iconWorker == null)
            StartIcons();
        Scan();
        MaintainDailyBackup(DateTime.Now);
    }

    void ResetViewState()
    {
        CancelSectionDrag();
        CancelFileDrag();
        FinishTransition();
        ClearGestureState();
        pages.Clear();
        history.Clear();
        undoNotice = null;
        board = 0;
        managing = allItems = setup = focus = false;
        query = detail = "";
        preferencesOffset = managerOffset = 0;
        notice = "";
        expiry = DateTime.MinValue;
    }

    void EnterSafeMode(string reason)
    {
        if (safeMode || savingRecovery || locked || closing)
            return;
        FlushChanges();
        if (pendingSave)
        {
            const string error = "布局尚未保存，请检查磁盘权限后再试。";
            if (GuideOpen)
                GuideHint(error);
            else
                RecoveryFeedback(error, true);
            return;
        }
        // A second process may request safety before the first-run choice is made.
        // Dismiss only the visual, keeping guidePending intact for the next normal start.
        guideFrame = null;
        guidePage = null;
        PauseJournal();
        ConfigureHotkey();
        safetyReason = reason;
        waitingForShell = false;
        StopGuard();
        RemoveFrost();
        foreach (var watcher in watchers)
            watcher.Dispose();
        watchers.Clear();
        RefreshIcons();
        ResetViewState();
        recoveryMessage = "";
        recoveryPage = 0;
        recoveryError = false;
        backupOpen = true;
        LayoutBoard();
    }

    void ResumeNormal()
    {
        if (!safeMode || brokenLayout || savingRecovery || closing)
            return;
        try
        {
            if (journal != null)
                journal.Resume();
            journalFault = false;
        }
        catch (Exception e)
        {
            Log("ResumeMarker", e);
            RecoveryFeedback("无法写入启动记录，已保留安全模式。请检查目录权限。", true);
            return;
        }
        safeMode = backupOpen = false;
        ConfigureHotkey();
        safetyReason = recoveryMessage = "";
        ResetViewState();
        UiMotion.UserEnabled = cfg.animate && !motionFault;
        StartBoard();
        if (!test && !preview)
        {
            Watch();
            if (cfg.autoDesk && !TrialWindow)
                EnableDesk(false);
        }
        if (NeedsGuide(cfg))
            BeginGuide(false);
        else
        {
            LayoutBoard();
            Tell("已返回普通模式");
        }
    }

    void OpenRecovery()
    {
        if (preview || !setup || managing || GuideOpen || backupOpen || safeMode || closing || savingRecovery ||
            locked || sectionDrag != null || dragItem != null)
            return;
        if (vault == null)
            vault = new BackupVault(dir, BuildNumber, ParseConfig);
        FlushChanges();
        // External changes to the backup directory must not leave a stale "ready" indicator.
        backedUpDate = DateTime.MinValue;
        MaintainDailyBackup(DateTime.Now);
        FinishTransition();
        ClearGestureState();
        recoveryMessage = "";
        recoveryPage = 0;
        recoveryError = false;
        backupOpen = true;
        LayoutBoard();
    }

    void CloseRecovery()
    {
        if (!backupOpen || safeMode || savingRecovery)
            return;
        backupOpen = false;
        setup = true;
        LayoutBoard();
    }

    void ManualBackup()
    {
        if (vault == null || savingRecovery || brokenLayout || !cfg.initialized || cfg.guidePending)
            return;
        savingRecovery = true;
        try
        {
            var record = vault.Save("manual", LayoutBytes(cfg), DateTime.Now);
            RecoveryFeedback("已保存 " + record.When.ToString("HH:mm:ss") + " 的布局。", false);
        }
        catch (Exception e)
        {
            Log("ManualBackup", e);
            RecoveryFeedback("备份未完成。请检查可用空间和备份目录权限。", true);
        }
        finally { savingRecovery = false; }
    }

    // Commit the historical configuration only after the current in-memory
    // state (including pending edits) has its own verified undo snapshot.
    bool RestoreLayout(LayoutBackup entry)
    {
        if (entry == null || vault == null || savingRecovery || profileBlocked || GuideOpen || closing)
            return false;
        savingRecovery = true;
        Config replacement;
        LayoutBackup previous = null;
        try
        {
            try { replacement = vault.ReadCandidate(entry); }
            catch (Exception e)
            {
                Log("CheckBackup", e);
                RecoveryFeedback("暂时无法读取这份备份。请解除占用或检查权限后重试。", true);
                return false;
            }
            if (replacement == null)
            {
                RecoveryFeedback("这份备份已损坏或不再可用。当前布局未改动，请换一份。", true);
                return false;
            }
            bool wouldHide = !trialBuild && !brokenLayout && cfg.autoDesk;
            replacement.autoDesk = wouldHide;
            replacement.guidePending = !brokenLayout && cfg.guidePending;
            replacement.initialized = true;
            var next = LayoutBytes(replacement);
            ParseConfig(next);
            // Reject an already locked or read-only destination before creating undo records.
            // The atomic commit below still handles a lock acquired after this check.
            if (File.Exists(file))
            {
                if ((File.GetAttributes(file) & FileAttributes.ReadOnly) != 0)
                    throw new UnauthorizedAccessException("布局文件为只读");
                using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)) { }
            }
            if (!brokenLayout && cfg.initialized)
                previous = vault.Save("restore", LayoutBytes(cfg), DateTime.Now);
            if (brokenLayout)
                PreserveDamaged();
            RecoveryFiles.Commit(file, next, brokenLayout || recovered ? null : file + ".bak");
        }
        catch (Exception e)
        {
            Log("RestoreLayout", e);
            RecoveryFeedback("无法安全写入备份或布局。原布局已保留，请检查文件占用、磁盘空间和目录权限。", true);
            return false;
        }
        finally { savingRecovery = false; }

        if (later != null)
            later.Stop();
        pendingSave = recovered = brokenLayout = false;
        writeCount++;
        cfg = replacement;
        undoRestore = previous;
        ResetViewState();
        ConfigureGesture();
        try { vault.TrimUndo(); }
        catch (Exception e) { Log("TrimBackup", e); }
        var result = "已恢复 " + entry.When.ToString("MM 月 dd 日 HH:mm") + " 的布局";
        if (safeMode)
        {
            safetyReason = "布局已恢复，确认后可返回普通模式。";
            RecoveryFeedback(result + "。", false);
        }
        else
        {
            backupOpen = false;
            Scan();
            LayoutBoard();
            Tell(result + (previous == null ? "" : "。可在设置的「备份与恢复」中撤回。"));
        }
        return true;
    }

    void PreserveDamaged()
    {
        if (File.Exists(file))
            File.Copy(file, file + ".damaged." + DateTime.UtcNow.Ticks);
    }

    void ResetDamagedLayout()
    {
        if (!safeMode || !brokenLayout || profileBlocked || savingRecovery)
            return;
        var clean = new Config { guidePending = true };
        NormalizeSections(clean);
        try
        {
            PreserveDamaged();
            RecoveryFiles.Commit(file, LayoutBytes(clean));
        }
        catch (Exception e)
        {
            Log("KeepDamagedLayout", e);
            RecoveryFeedback("无法保留原文件，已取消重建。请先检查目录权限。", true);
            return;
        }
        cfg = clean;
        brokenLayout = recovered = pendingSave = false;
        safetyReason = "已保留原文件并准备好默认布局。";
        RecoveryFeedback("返回普通模式即可使用默认布局。", false);
    }
}

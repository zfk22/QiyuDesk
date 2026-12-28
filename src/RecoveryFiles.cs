using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

// All persistent writes are staged beside their destination. A failed write
// never removes the old copy, and an incomplete .tmp is not a restore point.
internal static class RecoveryFiles
{
    internal static void Commit(string path, byte[] bytes, string fallback = null)
    {
        string folder = Path.GetDirectoryName(path);
        Directory.CreateDirectory(folder);
        string staging = Path.Combine(folder, ".qiyu-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var f = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                f.Write(bytes, 0, bytes.Length);
                f.Flush(true);
            }
            if (File.Exists(path))
                File.Replace(staging, path, fallback);
            else
                File.Move(staging, path);
        }
        finally
        {
            try { if (File.Exists(staging)) File.Delete(staging); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal static byte[] Read(string path, int limit = 8388608)
    {
        using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (f.Length == 0 || f.Length > limit)
                throw new InvalidDataException("文件大小异常");
            var data = new byte[(int)f.Length];
            for (int at = 0; at < data.Length; )
            {
                int count = f.Read(data, at, data.Length - at);
                if (count == 0)
                    throw new EndOfStreamException();
                at += count;
            }
            return data;
        }
    }

    internal static string Digest(byte[] bytes)
    {
        using (var hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }
}

// Only the instance that owns the session may arm this marker. It has its
// own file because an invalid layout must not break crash-loop detection.
internal sealed class RunJournal
{
    const int Threshold = 2;
    readonly string marker;
    internal int Interruptions { get; private set; }
    internal bool Safe { get; private set; }
    internal bool Uncertain { get; private set; }
    internal bool Interrupted { get; private set; }

    internal RunJournal(string folder)
    {
        marker = Path.Combine(folder, "run.state");
    }

    void Write(string kind, int count)
    {
        RecoveryFiles.Commit(marker, Encoding.ASCII.GetBytes(kind + "|" + count.ToString(CultureInfo.InvariantCulture)));
    }

    internal void Begin(bool requested)
    {
        int count = 0;
        if (File.Exists(marker))
        {
            try
            {
                string[] fields = Encoding.ASCII.GetString(RecoveryFiles.Read(marker, 64)).Split('|');
                if (fields.Length != 2 || !int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture,
                                                        out count) || count < 0 || count > 99)
                    throw new InvalidDataException("启动记录无效");
                string state = fields[0];
                Interrupted = state == "running" || state == "safe";
                Safe = state == "safe" || state == "paused";
                if (Interrupted)
                    count = Math.Min(99, count + 1);
                else if (state == "clean")
                    count = 0;
                else if (state != "paused")
                    throw new InvalidDataException("启动状态无效");
            }
            catch (Exception)
            {
                Uncertain = Safe = true;
                count = 0;
            }
        }
        Interruptions = count;
        Safe = requested || Safe || count >= Threshold;
        Write(Safe ? "safe" : "running", count);
    }

    internal void Pause()
    {
        Safe = true;
        Write("safe", Interruptions);
    }

    internal void Resume()
    {
        // A failed attempt to leave a crash loop goes straight back to safety.
        int carry = Math.Min(Interruptions, Threshold - 1);
        Write("running", carry);
        Interruptions = carry;
        Uncertain = Safe = Interrupted = false;
    }

    internal void End()
    {
        // Quit from recovery must not reactivate a broken desktop at next login.
        Write(Safe ? "paused" : "clean", Safe ? Interruptions : 0);
    }
}

internal sealed class LayoutBackup
{
    internal string PathName, Kind, Version, Hash;
    internal DateTime When;
    internal string Label
    {
        get
        {
            switch (Kind)
            {
                case "daily": return "每日自动";
                case "manual": return "手动备份";
                case "restore": return "恢复前";
                case "upgrade": return "升级前";
                default: return "首次保护";
            }
        }
    }
}

// Snapshots are ordinary layout XMLs. The name commits the date, source,
// build and a checksum of the bytes, without copying any desktop item.
internal sealed class BackupVault
{
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    const string Stamp = "yyyyMMdd-HHmmssfff";
    static readonly Regex Pattern = new Regex(
        @"^(daily|manual|restore|upgrade|initial)_(\d{8}-\d{9})_(\d{1,5}\.\d{1,5}\.\d{1,5})_([a-f0-9]{64})\.xml$",
        RegexOptions.CultureInvariant);
    internal readonly string Folder;
    readonly string version;
    readonly Func<byte[], Config> parse;

    internal BackupVault(string profile, string build, Func<byte[], Config> parser)
    {
        Folder = Path.Combine(profile, "backups");
        version = build;
        parse = parser;
    }

    void EnsureFolder()
    {
        Directory.CreateDirectory(Folder);
        if ((File.GetAttributes(Folder) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("备份目录不能是文件夹链接");
    }

    LayoutBackup Entry(string path)
    {
        var m = Pattern.Match(Path.GetFileName(path));
        DateTime when;
        if (!m.Success || !DateTime.TryParseExact(m.Groups[2].Value, Stamp, Invariant, DateTimeStyles.None, out when))
            return null;
        return new LayoutBackup { PathName = path, Kind = m.Groups[1].Value, When = when,
                                  Version = m.Groups[3].Value, Hash = m.Groups[4].Value };
    }

    internal List<LayoutBackup> List()
    {
        EnsureFolder();
        return Directory.GetFiles(Folder, "*.xml", SearchOption.TopDirectoryOnly)
                        .Select(Entry).Where(x => x != null).OrderByDescending(x => x.When).ToList();
    }

    internal Config Load(LayoutBackup entry)
    {
        EnsureFolder();
        if (entry == null || Entry(entry.PathName) == null ||
            !string.Equals(Path.GetDirectoryName(Path.GetFullPath(entry.PathName)), Path.GetFullPath(Folder),
                           StringComparison.OrdinalIgnoreCase) ||
            (File.GetAttributes(entry.PathName) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("备份路径无效");
        var bytes = RecoveryFiles.Read(entry.PathName);
        if (RecoveryFiles.Digest(bytes) != entry.Hash)
            throw new InvalidDataException("备份内容不完整");
        return parse(bytes);
    }

    // Skip missing or malformed data only. An unreadable snapshot may still be the newest
    // valid copy. Let the caller retry before falling back, rotating, or capturing another.
    internal Config ReadCandidate(LayoutBackup entry)
    {
        try { return Load(entry); }
        catch (FileNotFoundException) { return null; }
        catch (InvalidDataException) { return null; }
        catch (InvalidOperationException) { return null; }
        catch (System.Xml.XmlException) { return null; }
    }

    internal bool Valid(LayoutBackup entry)
    {
        try { return Load(entry) != null; }
        catch (Exception) { return false; }
    }

    internal LayoutBackup Save(string kind, byte[] bytes, DateTime now, string from = null)
    {
        if (bytes.Length > 8388608)
            throw new InvalidDataException("布局超过备份大小限制");
        parse(bytes);
        EnsureFolder();
        string name = kind + "_" + now.ToString(Stamp, Invariant) + "_" + (from ?? version) + "_" +
                      RecoveryFiles.Digest(bytes) + ".xml";
        var entry = Entry(Path.Combine(Folder, name));
        if (entry == null)
            throw new InvalidDataException("无效的备份标识");
        if (!File.Exists(entry.PathName))
            RecoveryFiles.Commit(entry.PathName, bytes);
        Load(entry);
        return entry;
    }

    internal void Daily(DateTime now, Func<byte[]> snapshot)
    {
        var daily = List().Where(x => x.Kind == "daily").ToList();
        if (!daily.Any(x => x.When.Date == now.Date && ReadCandidate(x) != null))
            daily.Add(Save("daily", snapshot(), now));

        // Prune only our intact automatic snapshots, never a user's own XML
        // or the sole copy of a day before a new snapshot is verified.
        foreach (var item in daily.Where(x => x.When.Date < now.Date.AddDays(-6)))
            if (Valid(item))
                File.Delete(item.PathName);
    }

    internal void TrimUndo()
    {
        foreach (var item in List().Where(x => x.Kind == "restore").Where(Valid).Skip(10))
            File.Delete(item.PathName);
    }

    // Portable apps may be overwritten while stopped. Cache this executable
    // while it is still available. Archived binaries are never launched here.
    internal void PrepareVersion(string layout, string executable, DateTime now)
    {
        EnsureFolder();
        string marker = Path.Combine(Folder, "version.txt");
        string last = "";
        if (File.Exists(marker))
        {
            try { last = Encoding.ASCII.GetString(RecoveryFiles.Read(marker, 64)).Trim(); }
            catch (InvalidDataException) { /* Recover unknown metadata as a first capture. */ }
        }
        string program = Path.Combine(Folder, "QiyuDesk-" + version + ".exe.bak");
        if (last != version && File.Exists(layout))
        {
            Version old;
            bool known = Version.TryParse(last, out old) && old.Build >= 0;
            var bytes = RecoveryFiles.Read(layout);
            Save(known ? "upgrade" : "initial", bytes, now, known ? old.ToString(3) : "0.0.0");
        }
        byte[] image = RecoveryFiles.Read(executable, 32 * 1024 * 1024);
        if (last == version && File.Exists(program))
        {
            try
            {
                if (RecoveryFiles.Digest(image) == RecoveryFiles.Digest(RecoveryFiles.Read(program, 32 * 1024 * 1024)))
                    return;
            }
            catch (InvalidDataException) { /* Repair an empty or truncated cache from the running image. */ }
        }
        RecoveryFiles.Commit(program, image);
        if (RecoveryFiles.Digest(image) != RecoveryFiles.Digest(RecoveryFiles.Read(program, 32 * 1024 * 1024)))
            throw new IOException("程序备份未通过校验");
        RecoveryFiles.Commit(marker, Encoding.ASCII.GetBytes(version));
    }
}

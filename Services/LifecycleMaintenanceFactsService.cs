using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace XinSpect;

/// <summary>生命週期與維護：保留既有鍵；缺少對照表或欄位來源時不製造成功零值。</summary>
public static class LifecycleMaintenanceFactsService
{
    private const string CatLifecycle = "生命週期";
    private const string CatUpdate = "更新";
    private const string CatMaintenance = "維護";

    public const string OsEolKey = "el.os";
    public const string DriverEolKey = "el.driver.summary";
    public const string BiosEolKey = "el.bios";
    public const string AdvisoryKey = "el.advisory.summary";
    public const string EolDashKey = "el.dash";
    public const string DepsKey = "in.deps.integrity";
    public const string InstallDurationKey = "uf.duration.summary";
    public const string DriverUpdateKey = "uf.driver.summary";
    public const string UpdateSizeKey = "uf.size.summary";
    public const string TaskResultKey = "dm.taskres.summary";
    public const string HiddenTaskKey = "dm.hidden.summary";

    // Compatibility label for supplied legacy records, not proof of an installed knowledge pack.
    public const string SnapshotDate = "2026-10-13";
    private const string SuppliedSnapshot = "快照日期未由來源提供；既有標籤 " + SnapshotDate + " 不是來源時間";

    public sealed record EolState(string Product, string Version, string? EolDate, int DaysRemaining, bool Known);
    public sealed record DriverEolState(int Drivers, int KnownEol, int NearEol);
    public sealed record AdvisoryState(int Entries, int Matches);
    public sealed record DepsState(int LoadedDlls, int SignedDlls, int UnsignedDlls, int NotChecked);
    public sealed record InstallDurationState(int Updates, double AverageMinutes, int LongestMinutes);
    public sealed record DriverUpdateState(int DriverUpdates, int FirmwareUpdates, int OtherUpdates);
    public sealed record UpdateSizeState(int Updates, long TotalBytes, int MaxBytes);
    public sealed record TaskResultState(int TotalTasks, int SuccessCodes, int NonSuccessCodes, int UnknownCodes);
    public sealed record HiddenTaskState(int Tasks, int HiddenTasks, int HiddenWithLogonTrigger);

    public delegate EolState? EolProbe();
    public delegate DriverEolState? DriverEolProbe();
    public delegate AdvisoryState? AdvisoryProbe();
    public delegate DepsState? DepsProbe();
    public delegate IReadOnlyList<(string Title, DateTimeOffset Installed, double Minutes)>? UpdateHistoryProbe();
    public delegate TaskResultState? TaskResultProbe();
    public delegate HiddenTaskState? HiddenTaskProbe();

    public static IReadOnlyList<HardwareFact> Collect(DateTimeOffset at) =>
    [
        OsEolFact(at), DriverEolFact(at), BiosEolFact(at), AdvisoryFact(at), EolDashFact(at),
        DepsFact(at), InstallDurationFact(at), DriverUpdateFact(at), UpdateSizeFact(at), TaskResultFact(at), HiddenTaskFact(at),
    ];

    public static HardwareFact OsEolFact(DateTimeOffset at, EolProbe? probe = null)
        => EolFact(at, OsEolKey, "OS EOL 對照", probe);

    public static HardwareFact BiosEolFact(DateTimeOffset at, EolProbe? probe = null)
        => EolFact(at, BiosEolKey, "BIOS EOL", probe);

    private static HardwareFact EolFact(DateTimeOffset at, string key, string name, EolProbe? probe)
    {
        if (probe is null) return Unsupported(at, key, CatLifecycle, name,
            "本版未接入具產品／版本適用範圍的 EOL 離線表；組建號或 BIOS 版本不足以推定支援終日");
        return Project(at, key, CatLifecycle, name, () => probe(), s =>
        {
            if (string.IsNullOrWhiteSpace(s.Product) || string.IsNullOrWhiteSpace(s.Version))
                return Unavailable(at, key, CatLifecycle, name, FactAvailability.Unknown, "缺少產品或版本身份，無法對照 EOL");
            bool known = s.Known && !string.IsNullOrWhiteSpace(s.EolDate);
            if (known && !DateOnly.TryParseExact(s.EolDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                throw new FormatException();
            string text = known
                ? $"{s.Product} {s.Version}；離線表 EOL {s.EolDate}；距今 {s.DaysRemaining} 天。{SuppliedSnapshot}；離線表可能落後，不代填。"
                : $"{s.Product} {s.Version}；離線表未確認，{SuppliedSnapshot}。查無≠永久支援；查無不代填。";
            return new HardwareFact(key, CatLifecycle, name, text, "", "提供的 EOL 對照結果（產品／版本）",
                FactTrustLevel.Reported, false, at, known ? s.DaysRemaining : null,
                known ? FactAvailability.Present : FactAvailability.Unknown, known ? null : "未取得已確認的 EOL 日期");
        });
    }

    public static HardwareFact DriverEolFact(DateTimeOffset at, DriverEolProbe? probe = null)
    {
        if (probe is null) return Unsupported(at, DriverEolKey, CatLifecycle, "驅動 EOL", "本版未接入驅動產品／版本支援狀態離線表；列舉驅動不等於完成 EOL 對照");
        return Project(at, DriverEolKey, CatLifecycle, "驅動 EOL", () => probe(), s =>
        {
            Require(s.Drivers >= 0 && s.KnownEol >= 0 && s.NearEol >= 0 && s.KnownEol <= s.Drivers && s.NearEol <= s.KnownEol);
            return new HardwareFact(DriverEolKey, CatLifecycle, "驅動 EOL", $"驅動 {s.Drivers}、離線表有 EOL {s.KnownEol}、近期到期 {s.NearEol}。覆蓋有限聲明；{SuppliedSnapshot}，查無不代填。", "個", "提供的驅動 EOL 對照結果", FactTrustLevel.Reported, false, at, s.Drivers);
        });
    }

    public static HardwareFact AdvisoryFact(DateTimeOffset at, AdvisoryProbe? probe = null)
    {
        if (probe is null) return Unsupported(at, AdvisoryKey, CatLifecycle, "韌體公告對照", "本版未接入韌體廠商公告表及裝置版本比對；未對照不等於命中 0 筆");
        return Project(at, AdvisoryKey, CatLifecycle, "韌體公告對照", () => probe(), s =>
        {
            Require(s.Entries >= 0 && s.Matches >= 0 && s.Matches <= s.Entries);
            return new HardwareFact(AdvisoryKey, CatLifecycle, "韌體公告對照", $"離線公告 {s.Entries} 筆、命中 {s.Matches} 筆；{SuppliedSnapshot}。查無≠沒有公告；只列計數不列公告內容。", "筆", "提供的韌體公告對照結果", FactTrustLevel.Reported, false, at, s.Matches);
        });
    }

    public static HardwareFact EolDashFact(DateTimeOffset at)
        => Unsupported(at, EolDashKey, CatLifecycle, "EOL 儀表頁", "本版未接入 OS／驅動／BIOS／公告對照來源的彙總；不自行推測 EOL，也不把四個分類當成四筆成功對照");

    public static HardwareFact DepsFact(DateTimeOffset at, DepsProbe? probe = null)
        => Project(at, DepsKey, CatLifecycle, "依賴完整性", () => (probe ?? new DepsProbe(ReadDeps))(), s =>
        {
            Require(s.LoadedDlls >= 0 && s.SignedDlls >= 0 && s.UnsignedDlls >= 0 && s.NotChecked >= 0
                && (long)s.SignedDlls + s.UnsignedDlls + s.NotChecked == s.LoadedDlls);
            bool complete = s.NotChecked == 0;
            return new HardwareFact(DepsKey, CatLifecycle, "依賴完整性", $"載入模組 {s.LoadedDlls}：簽章驗證通過 {s.SignedDlls}、未通過驗證 {s.UnsignedDlls}、未檢查 {s.NotChecked}。未簽章不是惡意判決；驗證未通過亦不等於未簽章。", "個", "Process.Modules＋Authenticode（唯讀；目前程序）", FactTrustLevel.Reported, false, at, complete ? s.LoadedDlls : null, complete ? FactAvailability.Present : FactAvailability.Unknown, complete ? null : "部分模組未取得簽章驗證結果，不能宣稱完整驗證");
        });

    private static DepsState ReadDeps()
    {
        int loaded = 0, signed = 0, failed = 0, notChecked = 0;
        using var process = Process.GetCurrentProcess();
        foreach (ProcessModule module in process.Modules)
        {
            loaded++;
            string? path = module.FileName;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) { notChecked++; continue; }
            var verdict = KernelModuleService.VerifyGenericAuthenticode(path);
            if (verdict.Ok == true) signed++;
            else if (verdict.Ok == false) failed++;
            else notChecked++;
        }
        return new(loaded, signed, failed, notChecked);
    }

    public static HardwareFact InstallDurationFact(DateTimeOffset at, UpdateHistoryProbe? probe = null)
    {
        if (probe is null) return Unsupported(at, InstallDurationKey, CatUpdate, "安裝時長歷史", "本版未接入安裝開始／結束或耗時來源；QuickFixEngineering 安裝日期不是安裝時長");
        return Project(at, InstallDurationKey, CatUpdate, "安裝時長歷史", () => probe(), rows =>
        {
            if (rows.Count == 0) return Unavailable(at, InstallDurationKey, CatUpdate, "安裝時長歷史", FactAvailability.Unknown, "更新歷史為空，未取得時長樣本");
            Require(rows.All(r => double.IsFinite(r.Minutes) && r.Minutes >= 0));
            double avg = rows.Average(r => r.Minutes), max = rows.Max(r => r.Minutes);
            Require(double.IsFinite(avg));
            return new HardwareFact(InstallDurationKey, CatUpdate, "安裝時長歷史", $"更新 {rows.Count} 筆、平均 {avg:0.#} 分鐘、最長 {max:0.#} 分鐘。只讀安裝時間欄位，不列更新標題。", "分鐘", "提供的更新安裝耗時樣本", FactTrustLevel.Reported, false, at, rows.Count);
        });
    }

    public static HardwareFact DriverUpdateFact(DateTimeOffset at, UpdateHistoryProbe? probe = null)
    {
        if (probe is null) return Unsupported(at, DriverUpdateKey, CatUpdate, "驅動更新分類", "本版此鍵未接入含標題的更新歷史；QuickFixEngineering 不提供 Title，也不能代表完整驅動更新歷史");
        return Project(at, DriverUpdateKey, CatUpdate, "驅動更新分類", () => probe(), rows =>
        {
            if (rows.Any(r => string.IsNullOrWhiteSpace(r.Title)))
                return Unavailable(at, DriverUpdateKey, CatUpdate, "驅動更新分類", FactAvailability.Unknown, "部分更新缺少分類標題，不能當成其他更新");
            int driver = 0, firmware = 0, other = 0;
            foreach (var row in rows)
                if (row.Title.Contains("firmware", StringComparison.OrdinalIgnoreCase) || row.Title.Contains("BIOS", StringComparison.OrdinalIgnoreCase)) firmware++;
                else if (row.Title.Contains("driver", StringComparison.OrdinalIgnoreCase)) driver++;
                else other++;
            return new HardwareFact(DriverUpdateKey, CatUpdate, "驅動更新分類", $"驅動 {driver}、韌體 {firmware}、其他 {other}。只依標題分類，不列標題；分類≠品質判定。", "筆", "提供的更新歷史標題分類（唯讀）", FactTrustLevel.Derived, false, at, rows.Count);
        });
    }

    public static HardwareFact UpdateSizeFact(DateTimeOffset at, UpdateHistoryProbe? probe = null)
    {
        if (probe is null) return Unsupported(at, UpdateSizeKey, CatUpdate, "累積更新大小史", "本版未接入更新大小來源；現有更新歷史接縫沒有 bytes 欄位");
        return Project(at, UpdateSizeKey, CatUpdate, "累積更新大小史", () => probe(), rows =>
            new HardwareFact(UpdateSizeKey, CatUpdate, "累積更新大小史", $"更新 {rows.Count} 筆；提供的歷史沒有大小欄位，因此不報 bytes。FormatVersion 1；不代填。", "", "提供的更新歷史（不含大小）", FactTrustLevel.Unknown, false, at, null, FactAvailability.Unknown, "更新歷史接縫不提供套件大小——沒有值就不造值"));
    }

    public static HardwareFact TaskResultFact(DateTimeOffset at, TaskResultProbe? probe = null)
    {
        if (probe is null) return Unsupported(at, TaskResultKey, CatMaintenance, "任務結果碼全列", "本版未接入 Task Scheduler LastTaskResult；工作定義 XML 不包含上次執行結果碼");
        return Project(at, TaskResultKey, CatMaintenance, "任務結果碼全列", () => probe(), s =>
        {
            Require(s.TotalTasks >= 0 && s.SuccessCodes >= 0 && s.NonSuccessCodes >= 0 && s.UnknownCodes >= 0
                && (long)s.SuccessCodes + s.NonSuccessCodes + s.UnknownCodes == s.TotalTasks);
            bool complete = s.UnknownCodes == 0;
            return new HardwareFact(TaskResultKey, CatMaintenance, "任務結果碼全列", $"排程工作 {s.TotalTasks}：成功碼 {s.SuccessCodes}、非成功碼 {s.NonSuccessCodes}、未知碼 {s.UnknownCodes}。結果碼≠故障判決；不列工作名稱。", "項", "提供的 Task Scheduler 執行結果碼", FactTrustLevel.Reported, false, at, complete ? s.TotalTasks : null, complete ? FactAvailability.Present : FactAvailability.Unknown, complete ? null : "部分工作缺少結果碼，不能宣稱結果碼全列");
        });
    }

    public static HardwareFact HiddenTaskFact(DateTimeOffset at, HiddenTaskProbe? probe = null)
        => Project(at, HiddenTaskKey, CatMaintenance, "隱藏任務偵測", () => (probe ?? new HiddenTaskProbe(ReadHiddenTask))(), s =>
        {
            Require(s.Tasks >= 0 && s.HiddenTasks >= 0 && s.HiddenWithLogonTrigger >= 0 && s.HiddenTasks <= s.Tasks && s.HiddenWithLogonTrigger <= s.HiddenTasks);
            return new HardwareFact(HiddenTaskKey, CatMaintenance, "隱藏任務偵測", $"排程工作 {s.Tasks}、隱藏 {s.HiddenTasks}、隱藏且有登入觸發 {s.HiddenWithLogonTrigger}。隱藏≠惡意；不列工作名稱或命令。", "項", "Task Scheduler XML（唯讀；目前權限可見工作，不保證系統全量）", FactTrustLevel.Reported, false, at, s.HiddenTasks);
        });

    private static HiddenTaskState ReadHiddenTask() => ParseHiddenTasks(RunTaskQuery());

    // Task Scheduler schema: Hidden defaults to false; LogonTrigger is a trigger element.
    private static HiddenTaskState ParseHiddenTasks(string xml)
    {
        using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings
        { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = OutputLimit });
        var root = XDocument.Load(reader).Root ?? throw new FormatException();
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        IEnumerable<XElement> tasks;
        if (root.Name == ns + "Task") tasks = [root];
        else if (root.Name.LocalName == "Tasks" && (root.Name.Namespace == ns || root.Name.Namespace == XNamespace.None))
        {
            Require(root.Elements().All(e => e.Name == ns + "Task"));
            tasks = root.Elements(ns + "Task");
        }
        else throw new FormatException();
        int total = 0, hidden = 0, hiddenLogon = 0;
        foreach (var task in tasks)
        {
            total++;
            Require(task.Elements().All(e => e.Name.Namespace == ns));
            Require(task.Elements(ns + "Settings").Count() <= 1 && task.Elements(ns + "Triggers").Count() <= 1);
            var settings = task.Element(ns + "Settings");
            Require(settings is null || settings.Elements().All(e => e.Name.Namespace == ns));
            var flags = settings?.Elements(ns + "Hidden").ToArray() ?? [];
            Require(flags.Length <= 1);
            Require(flags.Length == 0 || !flags[0].HasElements);
            bool isHidden = flags.Length == 1 && XmlConvert.ToBoolean(flags[0].Value.Trim());
            if (!isHidden) continue;
            hidden++;
            if (task.Element(ns + "Triggers")?.Elements(ns + "LogonTrigger").Any() == true) hiddenLogon++;
        }
        return new(total, hidden, hiddenLogon);
    }

    private const int OutputLimit = 8 * 1024 * 1024;
    private static string RunTaskQuery()
    {
        var psi = new ProcessStartInfo("schtasks.exe")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string arg in new[] { "/query", "/xml", "ONE" }) psi.ArgumentList.Add(arg);
        using var process = Process.Start(psi) ?? throw new IOException();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var output = ReadOutput(process.StandardOutput, timeout.Token);
        var errors = ReadOutput(process.StandardError, timeout.Token);
        try
        {
            process.WaitForExitAsync(timeout.Token).GetAwaiter().GetResult();
            string xml = output.GetAwaiter().GetResult();
            _ = errors.GetAwaiter().GetResult();
            if (process.ExitCode != 0) throw new IOException("Task query failed");
            return xml;
        }
        finally
        {
            timeout.Cancel();
            if (!process.HasExited) { try { process.Kill(true); } catch { } }
            // Observe both asynchronous pipe readers before disposing their process streams.
            try { Task.WhenAll(output, errors).GetAwaiter().GetResult(); } catch { }
        }
    }

    private static async Task<string> ReadOutput(StreamReader reader, CancellationToken cancellation)
    {
        var text = new StringBuilder();
        var buffer = new char[4096];
        int count;
        while ((count = await reader.ReadAsync(buffer.AsMemory(), cancellation).ConfigureAwait(false)) != 0)
        {
            if (text.Length > OutputLimit - count) throw new IOException("Task query output exceeded limit");
            text.Append(buffer, 0, count);
        }
        return text.ToString();
    }

    private static HardwareFact Project<T>(DateTimeOffset at, string key, string category, string name, Func<T?> probe, Func<T, HardwareFact> project) where T : class
    {
        try
        {
            T? state = probe();
            return state is null
                ? Unavailable(at, key, category, name, FactAvailability.Unknown, "已提供來源，但未取得可確認的資料")
                : project(state);
        }
        catch (Exception ex)
        {
            bool denied = ex is UnauthorizedAccessException or SecurityException
                || ex is Win32Exception { NativeErrorCode: 5 }
                || ex is ManagementException { ErrorCode: ManagementStatus.AccessDenied }
                || ex is COMException { HResult: unchecked((int)0x80070005) };
            return Unavailable(at, key, category, name, denied ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError,
                denied ? "來源存取權限不足；不把失敗當成零值" : "來源讀取失敗或資料格式／計數不合法；不發布部分結果或成功零值");
        }
    }

    private static void Require(bool valid) { if (!valid) throw new FormatException(); }
    private static HardwareFact Unsupported(DateTimeOffset at, string key, string category, string name, string reason)
        => Unavailable(at, key, category, name, FactAvailability.NotSupported, reason);
    private static HardwareFact Unavailable(DateTimeOffset at, string key, string category, string name, FactAvailability availability, string reason)
        => new(key, category, name, availability == FactAvailability.Unknown ? HardwareSnapshotService.UnknownStatusValue : "", "", "本機唯讀探測", FactTrustLevel.Unknown, false, at, null, availability, reason);
}

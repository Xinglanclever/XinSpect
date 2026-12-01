using System.Diagnostics;
using System.IO;
using System.Management;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace XinSpect;

/// <summary>Vol2 第 223–232 項：LiveKernelReports、WER、懸掛、PendingFileRename、WinSxS、還原點、備份、資源耗盡、逐行程 I/O、連結審計。</summary>
/// <remarks>全部唯讀；不刪除、不修復、不觸發還原或備份；只列計數與分類，不列使用者檔名或路徑。</remarks>
public static class RecoveryInventoryFactsService
{
    private const string CatRecovery = "恢復";
    private const string CatSystem = "Windows 系統";
    private const string CatStorage = "儲存";

    public const string LiveKernelKey = "rc.lkr.summary";
    public const string WerKey = "rc.wer.summary";
    public const string HangKey = "rc.hang.summary";
    public const string PendingKey = "rc.pending";
    public const string WinSxsKey = "rc.winsxs.summary";
    public const string RestorePointKey = "rc.rp.summary";
    public const string BackupKey = "rc.backup.summary";
    public const string ExhaustKey = "rc.exhaust.summary";
    public const string ProcessIoKey = "rc.io.summary";
    public const string LinkKey = "rc.link.summary";

    public sealed record LiveKernelState(int Reports, int Minidumps, int Other);
    public sealed record WerState(int Reports, int AppCrash, int KernelCrash);
    public sealed record HangState(int HangEvents, int LastDays);
    public sealed record PendingState(int PendingFileRenameValues, int PendingSessionValues);
    public sealed record WinSxsState(int PendingPackages, int CorruptPackages, int SupersededPackages);
    public sealed record RestorePointState(int RestorePoints, DateTimeOffset? Latest);
    public sealed record BackupState(int? FileHistoryEnabled, int? SystemRestoreEnabled, int VolumeShadowCopies);
    public sealed record ExhaustState(int ResourceExhaustionEvents, int MemoryEvents, int HandleEvents);
    public sealed record ProcessIoState(int Samples, int ProcessCount, long TotalBytes);
    public sealed record LinkState(int ReparsePoints, int Junctions, int Symlinks, int Broken);

    public delegate LiveKernelState? LiveKernelProbe();
    public delegate WerState? WerProbe();
    public delegate HangState? HangProbe();
    public delegate PendingState? PendingProbe();
    public delegate WinSxsState? WinSxsProbe();
    public delegate RestorePointState? RestorePointProbe();
    public delegate BackupState? BackupProbe();
    public delegate ExhaustState? ExhaustProbe();
    public delegate ProcessIoState? ProcessIoProbe();
    public delegate LinkState? LinkProbe();

    public static IReadOnlyList<HardwareFact> Collect(DateTimeOffset at) =>
    [
        LiveKernelFact(at), WerFact(at), HangFact(at), PendingFact(at), WinSxsFact(at),
        RestorePointFact(at), BackupFact(at), ExhaustFact(at), ProcessIoFact(at), LinkFact(at),
    ];

    public static HardwareFact LiveKernelFact(DateTimeOffset at, LiveKernelProbe? probe = null)
    {
        LiveKernelState? s; try { s = (probe ?? new LiveKernelProbe(ReadLiveKernel))(); } catch { s = null; }
        if (s is null) return Unavailable(at, LiveKernelKey, CatRecovery, "LiveKernelReports", FactAvailability.ReadError, "LiveKernelReports 讀取失敗——不猜核心報告");
        return new HardwareFact(LiveKernelKey, CatRecovery, "LiveKernelReports", $"LiveKernel 報告 {s.Reports}：minidump {s.Minidumps}、其他 {s.Other}。只列計數與類型；不讀 dump 內容。", "個", @"%SystemRoot%\LiveKernelReports（只讀 metadata）", FactTrustLevel.Reported, false, at, s.Reports);
    }

    private static LiveKernelState ReadLiveKernel()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "LiveKernelReports");
        if (!Directory.Exists(dir)) return new(0, 0, 0);
        int total = 0, dump = 0, other = 0;
        foreach (string f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
        {
            total++;
            if (f.EndsWith(".dmp", StringComparison.OrdinalIgnoreCase)) dump++; else other++;
        }
        return new(total, dump, other);
    }

    public static HardwareFact WerFact(DateTimeOffset at, WerProbe? probe = null)
    {
        WerState? s; try { s = (probe ?? new WerProbe(ReadWer))(); } catch { s = null; }
        if (s is null) return Unavailable(at, WerKey, CatRecovery, "WER 崩潰史聚合", FactAvailability.ReadError, "WER 目錄讀取失敗——不猜崩潰史");
        return new HardwareFact(WerKey, CatRecovery, "WER 崩潰史聚合", $"WER 報告 {s.Reports}：應用程式崩潰 {s.AppCrash}、核心崩潰 {s.KernelCrash}。只列計數與分類，不列程式名稱或使用者路徑。", "份", "WER ReportArchive／ReportQueue（metadata）", FactTrustLevel.Reported, false, at, s.Reports);
    }

    private static WerState ReadWer()
    {
        int total = 0, app = 0, kernel = 0;
        foreach (string root in new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows\WER\ReportArchive"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows\WER\ReportQueue"),
        })
        {
            if (!Directory.Exists(root)) continue;
            foreach (string d in Directory.EnumerateDirectories(root))
            {
                total++;
                string name = Path.GetFileName(d);
                if (name.Contains("Kernel", StringComparison.OrdinalIgnoreCase)) kernel++; else app++;
            }
        }
        return new(total, app, kernel);
    }

    public static HardwareFact HangFact(DateTimeOffset at, HangProbe? probe = null)
    {
        HangState? s; try { s = (probe ?? new HangProbe(ReadHang))(); } catch { s = null; }
        if (s is null) return Unavailable(at, HangKey, CatRecovery, "懸掛歷史", FactAvailability.ReadError, "懸掛事件讀取失敗——不猜懸掛次數");
        return new HardwareFact(HangKey, CatRecovery, "懸掛歷史", $"近 {s.LastDays} 天 Event 1002 懸掛事件 {s.HangEvents} 筆。事件是痕跡不是根因；不讀事件內容。", "筆", "Application 1002（只讀計數）", FactTrustLevel.Reported, false, at, s.HangEvents);
    }

    private static HangState ReadHang()
    {
        int n = 0;
        try
        {
            var q = new System.Diagnostics.Eventing.Reader.EventLogQuery("Application", System.Diagnostics.Eventing.Reader.PathType.LogName,
                "*[System[(EventID=1002)]]") { ReverseDirection = true };
            using var r = new System.Diagnostics.Eventing.Reader.EventLogReader(q);
            for (int i = 0; i < 500; i++) { using var e = r.ReadEvent(); if (e is null) break; n++; }
        }
        catch { return new(0, 30); }
        return new(n, 30);
    }

    public static HardwareFact PendingFact(DateTimeOffset at, PendingProbe? probe = null)
    {
        PendingState? s; try { s = (probe ?? new PendingProbe(ReadPending))(); } catch { s = null; }
        if (s is null) return Unavailable(at, PendingKey, CatRecovery, "PendingFileRename 審計", FactAvailability.ReadError, "PendingFileRename 讀取失敗——不猜重啟現場");
        return new HardwareFact(PendingKey, CatRecovery, "PendingFileRename 審計", $"PendingFileRenameOperations {s.PendingFileRenameValues} 項、PendingSessionManager {s.PendingSessionValues} 項。只報計數，不列檔名或路徑。", "項", @"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager", FactTrustLevel.Reported, false, at, s.PendingFileRenameValues);
    }

    private static PendingState ReadPending()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager");
        int p = k?.GetValue("PendingFileRenameOperations") is string[] a ? a.Length : 0;
        int s = k?.GetValue("PendingSessionManagerOperations") is string[] b ? b.Length : 0;
        return new(p, s);
    }

    public static HardwareFact WinSxsFact(DateTimeOffset at, WinSxsProbe? probe = null)
    {
        WinSxsState? s; try { s = (probe ?? new WinSxsProbe(ReadWinSxs))(); } catch { s = null; }
        if (s is null) return Unavailable(at, WinSxsKey, CatRecovery, "WinSxS 健康", FactAvailability.ReadError, "WinSxS 狀態讀取失敗——不猜元件健康");
        return new HardwareFact(WinSxsKey, CatRecovery, "WinSxS 健康", $"CBS pending {s.PendingPackages}、損壞 {s.CorruptPackages}、被取代 {s.SupersededPackages}。只讀 CBS 狀態，不清理、不修復。", "項", @"CBS.log／WinSxS（只讀計數）", FactTrustLevel.Reported, false, at, s.PendingPackages);
    }

    private static WinSxsState ReadWinSxs()
    {
        string log = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Logs\CBS\CBS.log");
        if (!File.Exists(log)) return new(0, 0, 0);
        int pending = 0, corrupt = 0, superseded = 0;
        try
        {
            foreach (string line in File.ReadLines(log).Take(20000))
            {
                if (line.Contains("pending", StringComparison.OrdinalIgnoreCase)) pending++;
                else if (line.Contains("corrupt", StringComparison.OrdinalIgnoreCase)) corrupt++;
                else if (line.Contains("superseded", StringComparison.OrdinalIgnoreCase)) superseded++;
            }
        }
        catch { }
        return new(pending, corrupt, superseded);
    }

    public static HardwareFact RestorePointFact(DateTimeOffset at, RestorePointProbe? probe = null)
    {
        RestorePointState? s; try { s = (probe ?? new RestorePointProbe(ReadRestorePoints))(); } catch { s = null; }
        if (s is null) return Unavailable(at, RestorePointKey, CatRecovery, "還原點清單", FactAvailability.NotApplicable, "系統還原未啟用或無法列出——沒有可列出的還原點");
        return new HardwareFact(RestorePointKey, CatRecovery, "還原點清單", $"還原點 {s.RestorePoints} 個" + (s.Latest is null ? "；最近時間未回報。" : $"；最近 {s.Latest:yyyy-MM-dd HH:mm}。") + "只讀清單，不建立或還原。", "個", "SystemRestore WMI（唯讀）", FactTrustLevel.Reported, false, at, s.RestorePoints);
    }

    private static RestorePointState? ReadRestorePoints()
    {
        try
        {
            int n = 0; DateTimeOffset? latest = null;
            using var s = new ManagementObjectSearcher(@"root\default", "SELECT CreationTime FROM SystemRestore");
            foreach (ManagementObject o in s.Get()) using (o)
            {
                n++;
                if (o["CreationTime"] is string t && DateTimeOffset.TryParse(t, out var dt) && (latest is null || dt > latest)) latest = dt;
            }
            return new(n, latest);
        }
        catch { return null; }
    }

    public static HardwareFact BackupFact(DateTimeOffset at, BackupProbe? probe = null)
    {
        BackupState? s; try { s = (probe ?? new BackupProbe(ReadBackup))(); } catch { s = null; }
        if (s is null) return Unavailable(at, BackupKey, CatRecovery, "備份狀態事實", FactAvailability.ReadError, "備份設定讀取失敗——不猜備份狀態");
        return new HardwareFact(BackupKey, CatRecovery, "備份狀態事實", $"檔案歷程 {Raw(s.FileHistoryEnabled)}、系統還原 {Raw(s.SystemRestoreEnabled)}、VSS 陰影 {s.VolumeShadowCopies}。只讀開關與數量，不執行備份或還原。", "", "FileHistory／SystemRestore／VSS（唯讀）", FactTrustLevel.Reported, false, at);
    }

    private static BackupState ReadBackup()
    {
        int? fh = ReadInt(@"SOFTWARE\Microsoft\Windows\CurrentVersion\FileHistory", "Enabled");
        int? sr = ReadInt(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore", "RPSessionInterval");
        int vss = 0;
        try
        {
            using var s = new ManagementObjectSearcher("SELECT ID FROM Win32_ShadowCopy");
            foreach (ManagementObject o in s.Get()) using (o) vss++;
        }
        catch { }
        return new(fh, sr, vss);
    }

    public static HardwareFact ExhaustFact(DateTimeOffset at, ExhaustProbe? probe = null)
    {
        if (probe is null) return ReadExhaustFact(at);
        ExhaustState? state;
        try { state = probe(); }
        catch (Exception error)
        {
            return ExhaustUnavailable(at, ExhaustDirectAvailability(error), ExhaustFailureReason(error));
        }
        if (state is null)
            return ExhaustUnavailable(at, FactAvailability.ReadError, "資源耗盡事件供應摘要未回傳資料；不以零值代填。");
        if (state.ResourceExhaustionEvents < 0 || state.MemoryEvents < 0 || state.HandleEvents < 0)
            return ExhaustUnavailable(at, FactAvailability.ReadError, "資源耗盡事件供應摘要有負計數；未發布成功數值。");
        return new HardwareFact(ExhaustKey, CatRecovery, "資源耗盡事件",
            $"Resource-Exhaustion 事件 {state.ResourceExhaustionEvents}：記憶體 {state.MemoryEvents}、控制代碼 {state.HandleEvents}。" +
            "供應摘要的 provider、期間、分類方法與來源更新時間未驗證；事件是痕跡不是根因，筆數不是獨立事故數。",
            "筆", "呼叫端供應摘要（來源／期間／分類方法未驗證）", FactTrustLevel.Reported, false, at, state.ResourceExhaustionEvents);
    }

    internal const int ExhaustEventLimit = 500;
    internal static readonly TimeSpan ExhaustReadTimeout = TimeSpan.FromMilliseconds(250);
    internal static readonly TimeSpan ExhaustReadBudget = TimeSpan.FromSeconds(2);
    internal const string ExhaustEventProvider = "Microsoft-Windows-Resource-Exhaustion-Detector";
    internal sealed record ExhaustInventory(int Events, int LowVirtualMemoryWarnings, DateTimeOffset CutoffUtc, bool HasMore);

    internal interface IExhaustEventReader : IDisposable
    {
        // null is EOF only. A read timeout or failure must throw, never return a clean empty result.
        IExhaustEventRecord? ReadEvent(TimeSpan timeout);
    }

    internal interface IExhaustEventRecord : IDisposable
    {
        string? ProviderName { get; }
        int Id { get; }
        DateTimeOffset? TimeCreated { get; }
    }

    internal static string ExhaustEventQuery(DateTimeOffset cutoff)
        => "*[System[Provider[@Name='" + ExhaustEventProvider + "'] and TimeCreated[@SystemTime <= '" +
            cutoff.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ", System.Globalization.CultureInfo.InvariantCulture) + "']]]";

    internal static HardwareFact ReadExhaustFact(DateTimeOffset at,
        Func<string, IExhaustEventReader>? readerFactory = null, Func<TimeSpan>? elapsed = null)
    {
        ExhaustInventory inventory;
        try { inventory = ReadExhaustEvents(at, readerFactory, elapsed); }
        catch (Exception error)
        {
            return ExhaustUnavailable(at, ExhaustReadAvailability(error), ExhaustFailureReason(error));
        }
        string text = $"Resource-Exhaustion provider 事件 {inventory.Events} 筆；其中 ID 2004 低虛擬記憶體警告 {inventory.LowVirtualMemoryWarnings} 筆。" +
            $"範圍：System 目前保留記錄，事件時間截至 {inventory.CutoffUtc.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fffffff", System.Globalization.CultureInfo.InvariantCulture)} UTC；按記錄逆序最多 {ExhaustEventLimit} 筆。" +
            (inventory.HasMore ? "另有符合記錄未計入（已截斷）。" : "查詢已到尾端；不保證歷史完整。") +
            "列舉不是原子快照；已清除／覆寫記錄不在範圍。控制代碼事件分類未建立，不以零值代填分類。" +
            "事件是痕跡不是根因，筆數不是獨立事故數；來源更新時間未知。";
        // The bounded inventory is real, but this legacy summary's complete handle classification is not implemented.
        // Both fields keep the counts/scope because EvidenceFactRow displays the reason for Unknown facts.
        return new HardwareFact(ExhaustKey, CatRecovery, "資源耗盡事件", text, "筆",
            "System／Microsoft-Windows-Resource-Exhaustion-Detector（EventLogReader 唯讀盤點；來源更新時間未知）",
            FactTrustLevel.Reported, false, at, null, FactAvailability.Unknown, text);
    }

    /// <summary>Reads at most 500 retained provider records plus one owned lookahead record.
    /// ID 2004 means a low-virtual-memory warning, not physical RAM exhaustion or a root cause.
    /// See the Microsoft memory-leak troubleshooting specification sealed with the R408 candidate.
    /// The single monotonic two-second budget is cooperative: no native call is hard-cancelled,
    /// no worker/retry is created, and acquired resources are cleaned even after expiry.</summary>
    internal static ExhaustInventory ReadExhaustEvents(DateTimeOffset cutoff,
        Func<string, IExhaustEventReader>? readerFactory = null, Func<TimeSpan>? elapsed = null)
    {
        var budget = new ExhaustElapsedBudget(elapsed);
        IExhaustEventReader? reader = null;
        ExhaustFailure? primary = null;
        List<ExhaustFailure> cleanup = [];
        List<ExhaustFailure> supervision = [];
        int count = 0, warnings = 0;
        bool hasMore = false;
        string stage = "QueryBefore";

        void CheckCleanupBudget(string boundary)
        {
            try { budget.Check(); }
            catch (Exception error) { supervision.Add(new(boundary, error)); }
        }
        void CloseOwned(IDisposable resource, string owner)
        {
            CheckCleanupBudget(owner + "DisposeBefore");
            try { resource.Dispose(); }
            catch (Exception error) { cleanup.Add(new(owner + "Dispose", error)); }
            CheckCleanupBudget(owner + "DisposeAfter");
        }
        void CapturePrimary(Exception error)
        {
            if (error is ExhaustReadException ownedFailure)
            {
                primary = ownedFailure.Primary;
                cleanup.AddRange(ownedFailure.CleanupFailures);
                supervision.AddRange(ownedFailure.SupervisionFailures);
            }
            else primary = new(stage, error); // Never unwrap an ordinary exception's InnerException.
        }

        try
        {
            budget.Check();
            string query = ExhaustEventQuery(cutoff);
            stage = "QueryAfter"; budget.Check();
            stage = "OpenBefore"; budget.Check();
            stage = "Open";
            reader = (readerFactory ?? (queryText => new SystemExhaustEventReader(queryText)))(query);
            if (reader is null) throw new InvalidDataException("Resource-exhaustion reader was not provided.");
            stage = "OpenAfter"; budget.Check();
            for (int index = 0; index <= ExhaustEventLimit; index++)
            {
                IExhaustEventRecord? record = null;
                try
                {
                    stage = "ReadBefore";
                    TimeSpan timeout = budget.NextReadTimeout();
                    stage = "Read"; record = reader.ReadEvent(timeout);
                    stage = "ReadAfter"; budget.Check();
                    if (record is null)
                    {
                        stage = "Eof"; budget.Check();
                        break;
                    }
                    stage = "ProviderBefore"; budget.Check();
                    stage = "Provider"; string? provider = record.ProviderName;
                    stage = "ProviderAfter"; budget.Check();
                    if (!string.Equals(provider, ExhaustEventProvider, StringComparison.Ordinal))
                        throw new InvalidDataException("Resource-exhaustion provider metadata does not match the query.");
                    stage = "IdBefore"; budget.Check();
                    stage = "Id"; int id = record.Id;
                    stage = "IdAfter"; budget.Check();
                    // EventLog's system EventID is a UInt16 (upstream NativeWrapper.EvtRender system properties).
                    if ((uint)id > ushort.MaxValue)
                        throw new InvalidDataException("Resource-exhaustion event identifier is outside the native UInt16 range.");
                    stage = "TimeBefore"; budget.Check();
                    stage = "Time"; DateTimeOffset? created = record.TimeCreated;
                    stage = "TimeAfter"; budget.Check();
                    if (created is null || created.Value > cutoff)
                        throw new InvalidDataException("Resource-exhaustion event time is missing or beyond the query cutoff.");
                    if (index == ExhaustEventLimit) hasMore = true;
                    else
                    {
                        count++;
                        if (id == 2004) warnings++;
                    }
                    stage = "CountAfter"; budget.Check();
                }
                finally
                {
                    // Includes the 501st record and a record returned just before the budget expires.
                    if (record is not null) CloseOwned(record, "Record");
                }
                if (hasMore || cleanup.Count != 0 || supervision.Count != 0) break;
            }
        }
        catch (Exception error) { CapturePrimary(error); }
        finally
        {
            if (reader is not null) CloseOwned(reader, "Reader");
        }
        // Also observe failure paths where Open threw before returning an owned reader.
        CheckCleanupBudget("CompletionAfter");
        if (primary is not null || cleanup.Count != 0 || supervision.Count != 0)
            throw new ExhaustReadException(primary, cleanup.ToArray(), supervision.ToArray());
        return new(count, warnings, cutoff.ToUniversalTime(), hasMore);
    }

    private sealed class ExhaustElapsedBudget
    {
        private readonly Func<TimeSpan> _elapsed;
        private TimeSpan? _previous;
        internal ExhaustElapsedBudget(Func<TimeSpan>? elapsed)
        {
            long start = Stopwatch.GetTimestamp();
            _elapsed = elapsed ?? (() => Stopwatch.GetElapsedTime(start));
        }
        private TimeSpan Remaining()
        {
            TimeSpan now;
            try { now = _elapsed(); }
            catch (Exception error) { throw new ExhaustClockPolicyException(error); }
            if (now < TimeSpan.Zero || _previous is { } previous && now < previous)
                throw new ExhaustClockPolicyException(null);
            _previous = now;
            if (now >= ExhaustReadBudget) throw new ExhaustBudgetExceededException();
            return ExhaustReadBudget - now;
        }
        internal void Check() => _ = Remaining();
        internal TimeSpan NextReadTimeout()
        {
            TimeSpan remaining = Remaining();
            return remaining < ExhaustReadTimeout ? remaining : ExhaustReadTimeout;
        }
    }

    internal sealed class ExhaustBudgetExceededException() : TimeoutException("Resource-exhaustion cooperative read budget exceeded.");
    internal sealed class ExhaustClockPolicyException(Exception? clockError)
        : Exception("Resource-exhaustion elapsed clock failed its policy.")
    {
        public Exception? ClockError { get; } = clockError;
    }
    internal sealed record ExhaustFailure(string Stage, Exception Error);
    internal sealed class ExhaustReadException : Exception
    {
        internal ExhaustReadException(ExhaustFailure? primary, ExhaustFailure[] cleanup, ExhaustFailure[] supervision)
            : base("Resource-exhaustion event read did not complete.")
        {
            Primary = primary;
            CleanupFailures = Array.AsReadOnly(cleanup);
            SupervisionFailures = Array.AsReadOnly(supervision);
        }
        public ExhaustFailure? Primary { get; }
        public IReadOnlyList<ExhaustFailure> CleanupFailures { get; }
        public IReadOnlyList<ExhaustFailure> SupervisionFailures { get; }
    }

    private sealed class SystemExhaustEventReader : IExhaustEventReader
    {
        private readonly System.Diagnostics.Eventing.Reader.EventLogReader _reader;
        internal SystemExhaustEventReader(string query)
        {
            var log = new System.Diagnostics.Eventing.Reader.EventLogQuery("System", System.Diagnostics.Eventing.Reader.PathType.LogName, query)
                { ReverseDirection = true, TolerateQueryErrors = false };
            _reader = new(log);
            try { _reader.BatchSize = 1; }
            catch (Exception error)
            {
                List<ExhaustFailure> cleanup = [];
                try { _reader.Dispose(); }
                catch (Exception cleanupError) { cleanup.Add(new("ReaderDispose", cleanupError)); }
                throw new ExhaustReadException(new("ReaderSetup", error), cleanup.ToArray(), []);
            }
        }
        public IExhaustEventRecord? ReadEvent(TimeSpan timeout)
        {
            // .NET EvtNext maps only ERROR_NO_MORE_ITEMS to EOF; timeout errors throw.
            var record = _reader.ReadEvent(timeout);
            if (record is null) return null;
            try { return new SystemExhaustEventRecord(record); }
            catch (Exception error)
            {
                List<ExhaustFailure> cleanup = [];
                try { record.Dispose(); }
                catch (Exception cleanupError) { cleanup.Add(new("RecordDispose", cleanupError)); }
                throw new ExhaustReadException(new("RecordWrap", error), cleanup.ToArray(), []);
            }
        }
        public void Dispose() => _reader.Dispose();
    }

    private sealed class SystemExhaustEventRecord(System.Diagnostics.Eventing.Reader.EventRecord record) : IExhaustEventRecord
    {
        public string? ProviderName => record.ProviderName;
        public int Id => record.Id;
        public DateTimeOffset? TimeCreated
        {
            get
            {
                var created = record.TimeCreated;
                if (created is null) return null;
                if (created.Value.Kind == DateTimeKind.Unspecified)
                    throw new InvalidDataException("Resource-exhaustion event time has no UTC/local interpretation.");
                return new DateTimeOffset(created.Value).ToUniversalTime();
            }
        }
        public void Dispose() => record.Dispose();
    }

    private static FactAvailability ExhaustDirectAvailability(Exception error)
        => error is UnauthorizedAccessException or System.Security.SecurityException
            || error is System.ComponentModel.Win32Exception { NativeErrorCode: 5 }
            || error.HResult == unchecked((int)0x80070005)
            ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError;

    private static FactAvailability ExhaustReadAvailability(Exception error)
    {
        if (error is not ExhaustReadException failure) return ExhaustDirectAvailability(error);
        if (failure.Primary?.Error is ExhaustClockPolicyException
            || failure.SupervisionFailures.Any(item => item.Error is ExhaustClockPolicyException))
            return FactAvailability.ReadError;
        return failure.Primary is { } primary ? ExhaustDirectAvailability(primary.Error) : FactAvailability.ReadError;
    }

    private static string ExhaustErrorName(Exception error)
    {
        string name = error.GetType().Name;
        return name.Length <= 48 ? name : name[..48];
    }

    private static string ExhaustFailureReason(Exception error)
    {
        const string prefix = "資源耗盡事件未完整確認；不以零值或部分計數代填。";
        if (error is not ExhaustReadException failure)
            return prefix + $" 供應摘要失敗：{ExhaustErrorName(error)}。";
        string reason = prefix;
        if (failure.Primary is { } primary)
            reason += $" 主失敗 {primary.Stage}/{ExhaustErrorName(primary.Error)}。";
        if (failure.CleanupFailures.Count != 0)
            reason += $" 清理失敗 {failure.CleanupFailures.Count}：" +
                string.Join("、", failure.CleanupFailures.Select(item => item.Stage + "/" + ExhaustErrorName(item.Error))) + "。";
        if (failure.SupervisionFailures.Count != 0)
        {
            var first = failure.SupervisionFailures.FirstOrDefault(item => item.Error is ExhaustClockPolicyException)
                ?? failure.SupervisionFailures[0];
            reason += $" 預算／時鐘檢查失敗 {failure.SupervisionFailures.Count}：{first.Stage}/{ExhaustErrorName(first.Error)}。";
        }
        if (failure.Primary?.Error is ExhaustClockPolicyException
            || failure.SupervisionFailures.Any(item => item.Error is ExhaustClockPolicyException))
            reason += "elapsed 時鐘為負、倒退或讀取失敗；狀態 ReadError，原失敗與清理資訊仍保留。";
        return reason + "兩秒為協作式檢查，未硬取消在途操作。";
    }

    private static HardwareFact ExhaustUnavailable(DateTimeOffset at, FactAvailability availability, string reason)
        => new(ExhaustKey, CatRecovery, "資源耗盡事件", "", "筆", "資源耗盡事件來源（唯讀；失敗不代填）",
            FactTrustLevel.Unknown, false, at, null, availability, reason);

    public static HardwareFact ProcessIoFact(DateTimeOffset at, ProcessIoProbe? probe = null)
    {
        ProcessIoState? s;
        try { s = (probe ?? new ProcessIoProbe(ReadProcessIo))(); }
        catch (Exception error)
        {
            return ProcessIoUnavailable(at, ProcessIoReadAvailability(error), ProcessIoFailureReason(error));
        }
        if (s is null)
            return ProcessIoUnavailable(at, FactAvailability.ReadError, "行程 I/O 提供者未回傳摘要；不猜排行或累計量。");
        if (s.Samples < 0 || s.ProcessCount < 0 || s.TotalBytes < 0)
            return ProcessIoUnavailable(at, FactAvailability.ReadError, "行程 I/O 提供者回報負計數或負累計量；未發布成功數值。");
        if (s.Samples == 0)
            return ProcessIoUnavailable(at, FactAvailability.Unknown, "行程 I/O 沒有可確認樣本；不能把未取得樣本解讀為已知零 I/O。");
        return new HardwareFact(ProcessIoKey, CatRecovery, "逐行程 I/O 排行",
            $"樣本 {s.Samples}、程序 {s.ProcessCount}、累計讀寫 I/O {s.TotalBytes} bytes。" +
            "只報聚合，不列程序名稱；來源當下可列舉程序的累計量不包含已退出程序，" +
            "不是全機 since-boot 總量，也不是 bytes/s。未提供採樣期間，不產生排行，非即時取樣。",
            "bytes", "Win32_Process.ReadTransferCount／WriteTransferCount（可見程序；來源更新時間未知）",
            FactTrustLevel.Reported, false, at, s.TotalBytes);
    }

    internal const string ProcessIoQuery = "SELECT ReadTransferCount, WriteTransferCount FROM Win32_Process";
    internal const int ProcessIoRowLimit = 65_536;
    internal static readonly TimeSpan ProcessIoTimeBudget = TimeSpan.FromSeconds(5);

    private static ProcessIoState ReadProcessIo()
    {
        var elapsed = Stopwatch.StartNew();
        Func<TimeSpan> readElapsed = () => elapsed.Elapsed;
        return SummarizeProcessIoRows(new ProcessIoEnumerable(() => CheckProcessIoBudget(readElapsed)), readElapsed);
    }

    private sealed class ProcessIoEnumerable(Action checkBudget) : IEnumerable<(object? ReadBytes, object? WriteBytes)>
    {
        public IEnumerator<(object? ReadBytes, object? WriteBytes)> GetEnumerator() => new ProcessIoEnumerator(checkBudget);

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    // Lazy acquisition leaves each successfully acquired resource owned even if the next step fails.
    // A row is read and disposed before exposing its scalar counters to the reducer.
    private sealed class ProcessIoEnumerator(Action checkBudget) : IEnumerator<(object? ReadBytes, object? WriteBytes)>
    {
        private ManagementObjectSearcher? _searcher;
        private ManagementObjectCollection? _rows;
        private System.Collections.IEnumerator? _rowEnumerator;
        private bool _opened;
        private bool _disposed;

        public (object? ReadBytes, object? WriteBytes) Current
        {
            get
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                checkBudget();
                if (_rowEnumerator!.Current is not ManagementObject row)
                    throw new InvalidDataException("Process I/O row was not a ManagementObject.");
                return ReadProcessIoRowAndDispose(() =>
                {
                    checkBudget();
                    object? read = row["ReadTransferCount"];
                    checkBudget();
                    object? written = row["WriteTransferCount"];
                    checkBudget();
                    return (read, written);
                }, row.Dispose);
            }
        }

        object System.Collections.IEnumerator.Current => Current;

        public bool MoveNext()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            checkBudget();
            OpenIfNeeded();
            bool hasRow = _rowEnumerator!.MoveNext();
            checkBudget();
            return hasRow;
        }

        public void Reset() => throw new NotSupportedException();

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            var rowEnumerator = _rowEnumerator as IDisposable;
            var rows = _rows;
            var searcher = _searcher;
            _rowEnumerator = null;
            _rows = null;
            _searcher = null;

            DisposeProcessIoResources(rowEnumerator, rows, searcher);
        }

        private void OpenIfNeeded()
        {
            if (_opened) return;
            _opened = true;
            checkBudget();
            var options = new System.Management.EnumerationOptions
            {
                ReturnImmediately = true,
                Rewindable = false,
                Timeout = ProcessIoTimeBudget,
            };
            _searcher = new ManagementObjectSearcher("root\\CIMV2", ProcessIoQuery, options);
            checkBudget();
            _rows = _searcher.Get();
            checkBudget();
            _rowEnumerator = _rows.GetEnumerator();
            checkBudget();
        }
    }

    // Pure seams used by the native reader and deterministic, non-WMI lifecycle fixtures.
    internal static (object? ReadBytes, object? WriteBytes) ReadProcessIoRowAndDispose(
        Func<(object? ReadBytes, object? WriteBytes)> read, Action dispose)
    {
        (object? ReadBytes, object? WriteBytes) counters = default;
        Exception? readError = null;
        Exception? cleanupError = null;
        try { counters = read(); }
        catch (Exception error) { readError = error; }
        try { dispose(); }
        catch (Exception error) { cleanupError = error; }
        ThrowProcessIoFailure(readError, cleanupError);
        return counters;
    }

    internal static void DisposeProcessIoResources(params IDisposable?[] resources)
    {
        List<Exception>? errors = null;
        foreach (var resource in resources)
        {
            if (resource is null) continue;
            try { resource.Dispose(); }
            catch (Exception error) { (errors ??= []).Add(error); }
        }
        if (errors is not null)
            throw new ProcessIoCleanupException(null,
                errors.Count == 1 ? errors[0] : new AggregateException(errors));
    }

    // No partial summary is returned if row acquisition, conversion, accumulation or disposal fails.
    // Checks are cooperative and cannot interrupt a blocked provider call.
    internal static ProcessIoState SummarizeProcessIoRows(
        IEnumerable<(object? ReadBytes, object? WriteBytes)> rows,
        Func<TimeSpan>? elapsed = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        Stopwatch? localStopwatch = elapsed is null ? Stopwatch.StartNew() : null;
        TimeSpan Elapsed() => elapsed?.Invoke() ?? localStopwatch!.Elapsed;
        int count = 0;
        long total = 0;
        IEnumerator<(object? ReadBytes, object? WriteBytes)>? enumerator = null;
        Exception? enumerationError = null;
        Exception? cleanupError = null;
        try
        {
            CheckProcessIoBudget(Elapsed);
            enumerator = rows.GetEnumerator();
            if (enumerator is null)
                throw new InvalidDataException("Process I/O enumerator was not created.");
            CheckProcessIoBudget(Elapsed);
            while (true)
            {
                CheckProcessIoBudget(Elapsed);
                bool hasRow = enumerator.MoveNext();
                CheckProcessIoBudget(Elapsed);
                if (!hasRow) break;
                if (count == ProcessIoRowLimit)
                    throw new ProcessIoRowLimitExceededException();
                var row = enumerator.Current;
                CheckProcessIoBudget(Elapsed);
                long read = ProcessIoCounter(row.ReadBytes);
                long written = ProcessIoCounter(row.WriteBytes);
                CheckProcessIoBudget(Elapsed);
                total = checked(total + checked(read + written));
                count = checked(count + 1);
                CheckProcessIoBudget(Elapsed);
            }
        }
        catch (Exception error) { enumerationError = error; }
        finally
        {
            if (enumerator is not null)
            {
                try { enumerator.Dispose(); }
                catch (Exception error) { cleanupError = error; }
                if (enumerationError is null && cleanupError is null)
                {
                    try { CheckProcessIoBudget(Elapsed); }
                    catch (Exception error) { enumerationError = error; }
                }
            }
        }
        ThrowProcessIoFailure(enumerationError, cleanupError);
        return new(count, count, total);
    }

    private static void CheckProcessIoBudget(Func<TimeSpan> elapsed)
    {
        if (elapsed() >= ProcessIoTimeBudget)
            throw new ProcessIoBudgetExceededException();
    }

    internal sealed class ProcessIoBudgetExceededException() : TimeoutException("Process I/O cooperative time budget exceeded.");
    internal sealed class ProcessIoRowLimitExceededException() : IOException("Process I/O row budget exceeded.");

    private static void ThrowProcessIoFailure(Exception? operationError, Exception? cleanupError)
    {
        if (operationError is not null)
        {
            if (cleanupError is not null)
                throw new ProcessIoCleanupException(operationError, cleanupError);
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(operationError).Throw();
        }
        if (cleanupError is not null)
            throw new ProcessIoCleanupException(null, cleanupError);
    }

    private sealed class ProcessIoCleanupException(Exception? operationError, Exception cleanupError)
        : Exception(operationError is null
            ? "Process I/O resource cleanup failed."
            : "Process I/O operation and resource cleanup both failed.", operationError ?? cleanupError)
    {
        public Exception? OperationError { get; } = operationError;
        public Exception CleanupError { get; } = cleanupError;
    }

    private static FactAvailability ProcessIoReadAvailability(Exception error)
    {
        if (error is ProcessIoCleanupException failure)
            return failure.OperationError is null
                ? FactAvailability.ReadError : ProcessIoReadAvailability(failure.OperationError);
        return error is UnauthorizedAccessException or System.Security.SecurityException
            || error is ManagementException { ErrorCode: ManagementStatus.AccessDenied }
            || error is System.ComponentModel.Win32Exception { NativeErrorCode: 5 }
            || error.HResult == unchecked((int)0x80070005)
            ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError;
    }

    private static string ProcessIoFailureReason(Exception error)
    {
        bool cleanupFailed = false;
        while (error is ProcessIoCleanupException failure)
        {
            cleanupFailed = true;
            if (failure.OperationError is null)
                return "行程 I/O 資源清理失敗；本批未完整確認，不以零值或部分累計量代填。";
            error = failure.OperationError;
        }
        string reason = error switch
        {
            ProcessIoBudgetExceededException => "行程 I/O 協作式五秒時間預算超出；本批未完整確認，不以零值或部分累計量代填。",
            ProcessIoRowLimitExceededException => $"行程 I/O 超出 {ProcessIoRowLimit} 列協作式上限；本批未完整確認，不以零值或部分累計量代填。",
            _ when ProcessIoReadAvailability(error) == FactAvailability.InsufficientPrivilege => "行程 I/O 來源明確拒絕存取；本批未完整確認，不以零值或部分累計量代填。",
            _ => "行程 I/O 列舉或讀取失敗；本批未完整確認，不以零值或部分累計量代填。",
        };
        if (cleanupFailed)
            reason += " 資源清理亦失敗；保留原讀取失敗分類。";
        return reason;
    }

    private static long ProcessIoCounter(object? value) => value switch
    {
        ulong number when number <= (ulong)long.MaxValue => (long)number,
        long number when number >= 0 => number,
        uint number => number,
        int number when number >= 0 => number,
        _ => throw new InvalidDataException("Process I/O byte counter is missing, malformed or outside the supported Int64 range."),
    };

    private static HardwareFact ProcessIoUnavailable(DateTimeOffset at, FactAvailability availability, string reason)
        => new(ProcessIoKey, CatRecovery, "逐行程 I/O 排行",
            availability == FactAvailability.Unknown ? HardwareSnapshotService.UnknownStatusValue : "",
            "", "Win32_Process.ReadTransferCount／WriteTransferCount（只讀聚合）", FactTrustLevel.Unknown,
            false, at, null, availability, reason);

    public static HardwareFact LinkFact(DateTimeOffset at, LinkProbe? probe = null)
    {
        LinkState? s; try { s = (probe ?? new LinkProbe(ReadLinks))(); } catch { s = null; }
        if (s is null) return Unavailable(at, LinkKey, CatRecovery, "連結審計", FactAvailability.ReadError, "連結審計讀取失敗——不猜孤兒連結");
        return new HardwareFact(LinkKey, CatRecovery, "連結審計", $"重解析點 {s.ReparsePoints}、junction {s.Junctions}、symlink {s.Symlinks}、破損 {s.Broken}。只讀 metadata，不列目標路徑；破損是風險面不是判決。", "個", @"C:\ 根目錄與常見程式目錄（metadata）", FactTrustLevel.Reported, false, at, s.ReparsePoints);
    }

    private static LinkState ReadLinks()
    {
        int reparse = 0, junctions = 0, symlinks = 0, broken = 0;
        foreach (string root in new[] { @"C:\Program Files", @"C:\Program Files (x86)", @"C:\ProgramData" })
        {
            if (!Directory.Exists(root)) continue;
            foreach (string d in Directory.EnumerateDirectories(root))
            {
                try
                {
                    var info = new DirectoryInfo(d);
                    if ((info.Attributes & FileAttributes.ReparsePoint) == 0) continue;
                    reparse++;
                    if (info.LinkTarget is null) broken++;
                    else if (info.LinkTarget.StartsWith(@"\??\")) junctions++;
                    else symlinks++;
                }
                catch { }
            }
        }
        return new(reparse, junctions, symlinks, broken);
    }

    private static int? ReadInt(string path, string name) { try { using var k = Registry.LocalMachine.OpenSubKey(path); return k?.GetValue(name) is { } v ? Convert.ToInt32(v) : null; } catch { return null; } }
    private static string Raw(int? v) => v?.ToString() ?? "未設定";
    private static HardwareFact Unavailable(DateTimeOffset at, string key, string category, string name, FactAvailability availability, string reason)
        => new(key, category, name, "", "", "本機唯讀探測", FactTrustLevel.Unknown, false, at, null, availability, reason);
}

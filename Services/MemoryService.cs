using System.Runtime.InteropServices;

namespace XinSpect;

public enum MemOp { EmptyWorkingSets, FlushModified, PurgeStandby, PurgeLowPriorityStandby, DeepClean }

/// <summary>GiB snapshots. Standby is already included in available physical memory.</summary>
public sealed record MemStats(
    double TotalGB, double AvailGB, double UsedGB, int LoadPercent,
    double StandbyGB, double ModifiedGB, double FreeGB, double CommitUsedGB, double CommitLimitGB)
{
    // Legacy positional construction has no verified native provenance by default.
    public FactAvailability PhysicalAvailability { get; init; } = FactAvailability.Unknown;
    public FactAvailability MemoryListsAvailability { get; init; } = FactAvailability.Unknown;
    public FactAvailability CommitAvailability { get; init; } = FactAvailability.Unknown;
    public string PhysicalReason { get; init; } = "尚未取得有效實體記憶體樣本。";
    public string MemoryListsReason { get; init; } = "尚未取得有效記憶體清單。";
    public string CommitReason { get; init; } = "尚未取得有效認可樣本。";
    public DateTimeOffset? SampleStartedUtc { get; init; }
    public DateTimeOffset? SampleCompletedUtc { get; init; }
    public bool PhysicalOk => PhysicalAvailability == FactAvailability.Present
        && double.IsFinite(TotalGB) && TotalGB > 0 && double.IsFinite(AvailGB) && AvailGB >= 0 && AvailGB <= TotalGB;
    public bool MemoryListsOk => MemoryListsAvailability == FactAvailability.Present && double.IsFinite(StandbyGB) && StandbyGB >= 0;
    public bool CommitOk => CommitAvailability == FactAvailability.Present && double.IsFinite(CommitUsedGB)
        && CommitUsedGB >= 0 && double.IsFinite(CommitLimitGB) && CommitLimitGB >= CommitUsedGB;

    internal bool TryAvailableBytes(out long bytes, out string reason)
    {
        double raw = AvailGB * (1024.0 * 1024 * 1024);
        bytes = 0;
        reason = PhysicalReason;
        if (!PhysicalOk || !double.IsFinite(raw) || raw >= long.MaxValue)
        {
            if (string.IsNullOrWhiteSpace(reason)) reason = "可用記憶體樣本無效或超過可配置範圍。";
            return false;
        }
        bytes = (long)raw;
        reason = "";
        return true;
    }
}

internal readonly record struct MemoryDistribution(double UnavailableGB, double StandbyGB, double OtherAvailableGB)
{
    internal static bool TryCreate(MemStats stats, out MemoryDistribution distribution, out string reason)
    {
        distribution = default;
        reason = "";
        if (!stats.PhysicalOk) { reason = stats.PhysicalReason; return false; }
        if (!stats.MemoryListsOk) { reason = stats.MemoryListsReason; return false; }
        if (stats.StandbyGB > stats.AvailGB)
        { reason = "待命大於總可用；不同 API 快照不一致，請重新整理。"; return false; }
        distribution = new(stats.TotalGB - stats.AvailGB, stats.StandbyGB, stats.AvailGB - stats.StandbyGB);
        return true;
    }
}

public enum MemoryCleanupOutcome { Succeeded, PartiallySucceeded, Failed, Rejected }
public enum MemoryCleanupStepState { Succeeded, Failed, NotRun }
public sealed record MemoryCleanupStep(int Command, string Name, MemoryCleanupStepState State, int? NtStatus, string Reason);
public sealed record MemoryCleanupReport(MemOp Operation, MemoryCleanupOutcome Outcome,
    IReadOnlyList<MemoryCleanupStep> Steps, MemStats? Before, MemStats? After, DateTimeOffset StartedUtc,
    TimeSpan ObservationWindow, double? AvailableChangeGB, double? StandbyChangeGB, string Message);

/// <summary>Native memory-list commands, with per-step outcomes and timed snapshot observations.</summary>
public sealed class MemoryService : ObservableObject
{
    private readonly MemoryNativeReader _reader;
    private readonly TimeProvider _time;
    private bool _privileged;
    public MemoryService() : this(new MemoryNativeReader()) { }
    internal MemoryService(MemoryNativeReader reader, TimeProvider? time = null)
    { _reader = reader; _time = time ?? TimeProvider.System; }
    private string _status = "";
    public string Status { get => _status; private set => SetProperty(ref _status, value); }

    public MemStats ReadStats()
    {
        var started = _time.GetUtcNow();
        var performance = _reader.ReadPerformance();
        var lists = _reader.ReadLists(performance.Value?.PageSize ?? _reader.FallbackPageSize);
        var p = performance.Value;
        var l = lists.Value;
        double used = p is null ? double.NaN : p.TotalGB - p.AvailableGB;
        return new MemStats(p?.TotalGB ?? double.NaN, p?.AvailableGB ?? double.NaN, used,
            p is null ? -1 : (int)Math.Clamp(100 * used / p.TotalGB, 0, 100),
            l?.StandbyGB ?? double.NaN, l is null ? double.NaN : l.ModifiedGB + l.ModifiedNoWriteGB,
            l is null ? double.NaN : l.ZeroGB + l.FreeGB, p?.CommitGB ?? double.NaN, p?.LimitGB ?? double.NaN)
        {
            PhysicalAvailability = performance.Availability, CommitAvailability = performance.Availability,
            MemoryListsAvailability = lists.Availability, PhysicalReason = performance.Reason,
            CommitReason = performance.Reason, MemoryListsReason = lists.Reason,
            SampleStartedUtc = started, SampleCompletedUtc = _time.GetUtcNow(),
        };
    }

    public (bool ok, string message) Run(MemOp op)
    {
        var result = RunDetailed(op);
        return (result.Outcome == MemoryCleanupOutcome.Succeeded, result.Message);
    }

    public MemoryCleanupReport RunDetailed(MemOp op)
    {
        var started = _time.GetUtcNow();
        long stamp = _time.GetTimestamp();
        var commands = op switch
        {
            MemOp.EmptyWorkingSets => new[] { 2 }, MemOp.FlushModified => new[] { 3 },
            MemOp.PurgeStandby => new[] { 4 }, MemOp.PurgeLowPriorityStandby => new[] { 5 },
            MemOp.DeepClean => new[] { 2, 3, 4 }, _ => Array.Empty<int>(),
        };
        var steps = commands.Select(c => new MemoryCleanupStep(c, StepName(c), MemoryCleanupStepState.NotRun, null, "未執行")).ToArray();
        if (commands.Length == 0) return Finish(MemoryCleanupOutcome.Rejected, null, null, "無效的記憶體整理操作。");
        try
        {
            if (!_privileged)
            {
                if (!_reader.Api.EnableProfilePrivilege(out int error))
                    return Finish(MemoryCleanupOutcome.Rejected, null, null,
                        $"無法啟用 SeProfileSingleProcessPrivilege（Win32 錯誤 {error}）；各步未執行。");
                _privileged = true;
            }
        }
        catch (Exception ex)
        { return Finish(MemoryCleanupOutcome.Rejected, null, null, $"權限檢查失敗：{ex.GetType().Name}：{ex.Message}；各步未執行。"); }
        stamp = _time.GetTimestamp(); // The observation starts with the first snapshot, after privilege setup.
        var before = ReadStats();
        for (int i = 0; i < steps.Length; i++)
        {
            try
            {
                int status = _reader.Api.SetMemoryList(commands[i]);
                steps[i] = steps[i] with
                {
                    State = status == 0 ? MemoryCleanupStepState.Succeeded : MemoryCleanupStepState.Failed,
                    NtStatus = status, Reason = status == 0 ? "命令回傳成功" : $"NTSTATUS 0x{(uint)status:X8}",
                };
                if (status != 0) break;
            }
            catch (Exception ex)
            {
                steps[i] = steps[i] with { State = MemoryCleanupStepState.Failed, Reason = $"{ex.GetType().Name}：{ex.Message}" };
                break;
            }
        }
        // A fixed sleep cannot establish completion of OS background page movement.
        var after = ReadStats();
        int succeeded = steps.Count(s => s.State == MemoryCleanupStepState.Succeeded);
        var outcome = succeeded == steps.Length ? MemoryCleanupOutcome.Succeeded
            : succeeded > 0 ? MemoryCleanupOutcome.PartiallySucceeded : MemoryCleanupOutcome.Failed;
        return Finish(outcome, before, after, outcome switch
        {
            MemoryCleanupOutcome.Succeeded => "整理命令已全部回傳成功。",
            MemoryCleanupOutcome.PartiallySucceeded => "整理部分完成；先前成功步驟已生效，未回滾。",
            _ => "整理命令失敗。",
        });

        MemoryCleanupReport Finish(MemoryCleanupOutcome result, MemStats? first, MemStats? last, string lead)
        {
            var elapsed = _time.GetElapsedTime(stamp);
            double? available = first?.PhysicalOk == true && last?.PhysicalOk == true ? last.AvailGB - first.AvailGB : null;
            double? standby = first?.MemoryListsOk == true && last?.MemoryListsOk == true ? last.StandbyGB - first.StandbyGB : null;
            string msg = lead;
            if (steps.Length > 0)
                msg += " " + string.Join("；", steps.Select(s => $"{s.Name}：{s.State switch { MemoryCleanupStepState.Succeeded => "成功", MemoryCleanupStepState.Failed => "失敗", _ => "未執行" }}（{s.Reason}）"));
            if (first is not null && last is not null)
                msg += $" 觀察窗口 {elapsed.TotalMilliseconds:0.###} ms："
                    + (available.HasValue ? $"可用變化 {available.Value:+0.00;-0.00;0.00} GB" : $"可用變化不可讀（{first.PhysicalReason}{last.PhysicalReason}）")
                    + (standby.HasValue ? $"；待命變化 {standby.Value:+0.00;-0.00;0.00} GB。" : $"；待命變化不可讀（{first.MemoryListsReason}{last.MemoryListsReason}）。")
                    + "快照受背景活動影響，不代表持續節省、操作造成的淨釋放或背景頁面搬移已完成。";
            Status = msg;
            return new(op, result, Array.AsReadOnly(steps), first, last, started, elapsed, available, standby, msg);
        }
    }
    private static string StepName(int command) => command switch
    { 2 => "清空工作集", 3 => "刷新已修改頁面", 4 => "清除待命快取", 5 => "清除低優先待命", _ => "未知命令" };
}

// Microsoft PERFORMANCE_INFORMATION: DWORD at both ends, ten SIZE_T counters.
[StructLayout(LayoutKind.Sequential)]
internal struct MemoryPerformanceInformation
{
    public uint cb;
    public nuint CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable;
    public nuint SystemCache, KernelTotal, KernelPaged, KernelNonpaged, PageSize;
    public uint HandleCount, ProcessCount, ThreadCount;
}

// Archived phnt layout: 22 SIZE_T fields. Internal Windows API, not a stable SDK ABI.
[StructLayout(LayoutKind.Sequential)]
internal struct MemoryListInformation
{
    public nuint ZeroPageCount, FreePageCount, ModifiedPageCount, ModifiedNoWritePageCount, BadPageCount;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8, ArraySubType = UnmanagedType.SysUInt)]
    public nuint[] PageCountByPriority;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8, ArraySubType = UnmanagedType.SysUInt)]
    public nuint[] RepurposedPagesByPriority;
    public nuint ModifiedPageCountPageFile;
}

[StructLayout(LayoutKind.Sequential)]
internal struct MemoryPoolPerformancePrefix
{
    public long IdleProcessTime, IoReadTransferCount, IoWriteTransferCount, IoOtherTransferCount;
    public uint IoReadOperationCount, IoWriteOperationCount, IoOtherOperationCount;
    public uint AvailablePages, CommittedPages, CommitLimit, PeakCommitment;
    public uint PageFaultCount, CopyOnWriteCount, TransitionCount, CacheTransitionCount, DemandZeroCount;
    public uint PageReadCount, PageReadIoCount, CacheReadCount, CacheIoCount;
    public uint DirtyPagesWriteCount, DirtyWriteIoCount, MappedPagesWriteCount, MappedWriteIoCount;
    public uint PagedPoolPages, NonPagedPoolPages;
}

internal interface IMemoryNativeApi
{
    bool GetPerformanceInfo(out MemoryPerformanceInformation info, out int error);
    int QuerySystemInformation(int infoClass, IntPtr buffer, int length, out int returnLength);
    bool EnableProfilePrivilege(out int error);
    int SetMemoryList(int command);
}

internal sealed record MemoryNativeResult<T>(T? Value, FactAvailability Availability, string Reason) where T : class
{
    public static MemoryNativeResult<T> Present(T value) => new(value, FactAvailability.Present, "");
    public static MemoryNativeResult<T> Failure(FactAvailability state, string reason) => new(null, state, reason);
}
internal sealed record MemoryPerformanceSample(double TotalGB, double AvailableGB, double CommitGB, double LimitGB, double PeakGB, ulong PageSize);
internal sealed record MemoryListSample(double ZeroGB, double FreeGB, double ModifiedGB, double ModifiedNoWriteGB,
    double BadGB, double[] StandbyByPriorityGB, double StandbyGB);
internal sealed record MemoryPoolSample(double PagedGB, double NonPagedGB);

/// <summary>Shared system-scope reader. Failed reads never carry a successful numeric sample.</summary>
internal sealed class MemoryNativeReader
{
    internal const int ListInformationClass = 0x50;
    private const double GiB = 1024.0 * 1024 * 1024;
    internal IMemoryNativeApi Api { get; }
    internal ulong FallbackPageSize { get; }
    internal MemoryNativeReader(IMemoryNativeApi? api = null, ulong? fallbackPageSize = null)
    { Api = api ?? WindowsMemoryNativeApi.Instance; FallbackPageSize = fallbackPageSize ?? (ulong)Environment.SystemPageSize; }

    internal MemoryNativeResult<MemoryPerformanceSample> ReadPerformance()
    {
        try
        {
            if (!Api.GetPerformanceInfo(out var raw, out int error))
                return MemoryNativeResult<MemoryPerformanceSample>.Failure(Win32State(error), $"GetPerformanceInfo，Win32 錯誤 {error}");
            if (raw.PageSize == 0 || raw.PhysicalTotal == 0 || raw.PhysicalAvailable > raw.PhysicalTotal || raw.CommitTotal > raw.CommitLimit)
                return MemoryNativeResult<MemoryPerformanceSample>.Failure(FactAvailability.ReadError,
                    "GetPerformanceInfo 回傳無效頁面大小、總頁數或計數關係。");
            // Peak is historical; a later reduction in commit limit is allowed.
            return MemoryNativeResult<MemoryPerformanceSample>.Present(new(
                GB(raw.PhysicalTotal, raw.PageSize), GB(raw.PhysicalAvailable, raw.PageSize),
                GB(raw.CommitTotal, raw.PageSize), GB(raw.CommitLimit, raw.PageSize), GB(raw.CommitPeak, raw.PageSize), (ulong)raw.PageSize));
        }
        catch (Exception ex)
        { return MemoryNativeResult<MemoryPerformanceSample>.Failure(ExceptionState(ex), $"GetPerformanceInfo：{ex.GetType().Name}：{ex.Message}"); }
    }

    internal MemoryNativeResult<MemoryListSample> ReadLists(ulong pageSize)
    {
        try
        {
            if (pageSize == 0) throw new InvalidOperationException("頁面大小為零。");
            var read = Query<MemoryListInformation>(ListInformationClass, Marshal.SizeOf<MemoryListInformation>(), exactLength: true);
            if (read.State != FactAvailability.Present) return MemoryNativeResult<MemoryListSample>.Failure(read.State, read.Reason);
            var raw = read.Value;
            if (raw.PageCountByPriority is not { Length: 8 } || raw.RepurposedPagesByPriority is not { Length: 8 })
                throw new InvalidOperationException("待命優先級陣列長度不符。");
            ulong standby = 0;
            var priorities = new double[8];
            for (int i = 0; i < 8; i++)
            {
                standby = checked(standby + (ulong)raw.PageCountByPriority[i]);
                priorities[i] = GB((ulong)raw.PageCountByPriority[i], pageSize);
            }
            _ = GB(checked((ulong)raw.ZeroPageCount + (ulong)raw.FreePageCount), pageSize);
            _ = GB(checked((ulong)raw.ModifiedPageCount + (ulong)raw.ModifiedNoWritePageCount), pageSize);
            return MemoryNativeResult<MemoryListSample>.Present(new(
                GB((ulong)raw.ZeroPageCount, pageSize), GB((ulong)raw.FreePageCount, pageSize),
                GB((ulong)raw.ModifiedPageCount, pageSize), GB((ulong)raw.ModifiedNoWritePageCount, pageSize),
                GB((ulong)raw.BadPageCount, pageSize), priorities, GB(standby, pageSize)));
        }
        catch (Exception ex)
        { return MemoryNativeResult<MemoryListSample>.Failure(ExceptionState(ex), $"SystemMemoryListInformation：{ex.GetType().Name}：{ex.Message}"); }
    }

    internal MemoryNativeResult<MemoryPoolSample> ReadPool(ulong pageSize)
    {
        try
        {
            if (pageSize == 0) throw new InvalidOperationException("頁面大小為零。");
            var read = Query<MemoryPoolPerformancePrefix>(2, 4096, exactLength: false);
            return read.State == FactAvailability.Present
                ? MemoryNativeResult<MemoryPoolSample>.Present(new(GB(read.Value.PagedPoolPages, pageSize), GB(read.Value.NonPagedPoolPages, pageSize)))
                : MemoryNativeResult<MemoryPoolSample>.Failure(read.State, read.Reason);
        }
        catch (Exception ex)
        { return MemoryNativeResult<MemoryPoolSample>.Failure(ExceptionState(ex), $"SystemPerformanceInformation：{ex.GetType().Name}：{ex.Message}"); }
    }

    private (T Value, FactAvailability State, string Reason) Query<T>(int infoClass, int size, bool exactLength) where T : struct
    {
        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.Copy(new byte[size], 0, buffer, size);
            int status = Api.QuerySystemInformation(infoClass, buffer, size, out int returned);
            if (status != 0) return (default, NtState(status), $"NtQuerySystemInformation({infoClass})：NTSTATUS 0x{(uint)status:X8}");
            int expected = Marshal.SizeOf<T>();
            if (returned < expected || returned > size || (exactLength && returned != expected))
                return (default, FactAvailability.ReadError,
                    $"NtQuerySystemInformation({infoClass}) 回傳長度 {returned}，預期{(exactLength ? "等於" : "至少")} {expected}、緩衝區 {size}。");
            return (Marshal.PtrToStructure<T>(buffer), FactAvailability.Present, "");
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
    private static double GB(ulong pages, ulong size) => checked(pages * size) / GiB;
    internal static FactAvailability Win32State(int error) => error is 5 or 1300 or 1314 ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError;
    internal static FactAvailability NtState(int status) => (uint)status switch
    {
        0xC0000022 or 0xC0000061 => FactAvailability.InsufficientPrivilege,
        0xC0000002 or 0xC0000003 or 0xC00000BB => FactAvailability.NotSupported,
        _ => FactAvailability.ReadError,
    };
    internal static FactAvailability ExceptionState(Exception ex) => ex switch
    {
        DllNotFoundException or EntryPointNotFoundException or PlatformNotSupportedException => FactAvailability.NotSupported,
        UnauthorizedAccessException => FactAvailability.InsufficientPrivilege,
        _ => FactAvailability.ReadError,
    };
}

internal sealed class WindowsMemoryNativeApi : IMemoryNativeApi
{
    internal static readonly WindowsMemoryNativeApi Instance = new();
    public bool GetPerformanceInfo(out MemoryPerformanceInformation info, out int error)
    {
        uint size = (uint)Marshal.SizeOf<MemoryPerformanceInformation>();
        info = new() { cb = size };
        bool ok = NativeGetPerformanceInfo(ref info, size);
        error = ok ? 0 : Marshal.GetLastWin32Error();
        return ok;
    }
    public int QuerySystemInformation(int infoClass, IntPtr buffer, int length, out int returnLength)
        => NtQuerySystemInformation(infoClass, buffer, length, out returnLength);
    public int SetMemoryList(int command) => NtSetSystemInformation(MemoryNativeReader.ListInformationClass, ref command, sizeof(int));
    public bool EnableProfilePrivilege(out int error)
    {
        error = 0;
        if (!OpenProcessToken(GetCurrentProcess(), 0x20 | 0x08, out IntPtr token))
        { error = Marshal.GetLastWin32Error(); return false; }
        try
        {
            if (!LookupPrivilegeValue(null, "SeProfileSingleProcessPrivilege", out Luid luid))
            { error = Marshal.GetLastWin32Error(); return false; }
            var privileges = new TokenPrivileges { Count = 1, Luid = luid, Attributes = 2 };
            bool adjusted = AdjustTokenPrivileges(token, false, ref privileges, 0, IntPtr.Zero, IntPtr.Zero);
            error = Marshal.GetLastWin32Error(); // true can still mean ERROR_NOT_ALL_ASSIGNED.
            return adjusted && error == 0;
        }
        finally { CloseHandle(token); }
    }
    [DllImport("psapi.dll", EntryPoint = "GetPerformanceInfo", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool NativeGetPerformanceInfo(ref MemoryPerformanceInformation info, uint cb);
    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int infoClass, IntPtr buffer, int length, out int returnLength);
    [DllImport("ntdll.dll")]
    private static extern int NtSetSystemInformation(int infoClass, ref int command, int length);
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool LookupPrivilegeValue(string? system, string name, out Luid luid);
    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TokenPrivileges state, int length, IntPtr previous, IntPtr returned);
    [StructLayout(LayoutKind.Sequential)] private struct Luid { public uint Low; public int High; }
    [StructLayout(LayoutKind.Sequential)] private struct TokenPrivileges { public uint Count; public Luid Luid; public uint Attributes; }
}

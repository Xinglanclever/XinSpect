namespace XinSpect;

/// <summary>Read-only native pool/list details; commit uses shared system-scope GetPerformanceInfo.</summary>
public static class MemoryPoolService
{
    public sealed record PoolSnapshot(double PagedPoolMB, double NonPagedPoolMB, double ZeroedMB, double FreeMB,
        double ModifiedMB, double ModifiedNoWriteMB, double BadMB, double[] StandbyByPriorityMB,
        double CommitUsedMB, double CommitLimitMB, bool PerfPagesOk, bool MemoryListsOk, bool CommitOk)
    {
        public double StandbyTotalMB => StandbyByPriorityMB.Sum();
        public FactAvailability PerfPagesAvailability { get; init; } = FactAvailability.Unknown;
        public FactAvailability MemoryListsAvailability { get; init; } = FactAvailability.Unknown;
        public FactAvailability CommitAvailability { get; init; } = FactAvailability.Unknown;
        public string PerfPagesReason { get; init; } = "尚未讀取。";
        public string MemoryListsReason { get; init; } = "尚未讀取。";
        public string CommitReason { get; init; } = "尚未讀取。";
        public DateTimeOffset SampleStartedUtc { get; init; }
        public DateTimeOffset SampleCompletedUtc { get; init; }
    }
    public static PoolSnapshot? Read() => Read(new MemoryNativeReader());
    internal static PoolSnapshot? Read(MemoryNativeReader reader)
    {
        var started = DateTimeOffset.UtcNow;
        var performance = reader.ReadPerformance();
        ulong pageSize = performance.Value?.PageSize ?? reader.FallbackPageSize;
        var pool = reader.ReadPool(pageSize);
        var lists = reader.ReadLists(pageSize);
        if (pool.Value is null && lists.Value is null) return null;
        var p = pool.Value;
        var l = lists.Value;
        var c = performance.Value;
        return new PoolSnapshot(p?.PagedGB * 1024 ?? double.NaN, p?.NonPagedGB * 1024 ?? double.NaN,
            l?.ZeroGB * 1024 ?? double.NaN, l?.FreeGB * 1024 ?? double.NaN,
            l?.ModifiedGB * 1024 ?? double.NaN, l?.ModifiedNoWriteGB * 1024 ?? double.NaN,
            l?.BadGB * 1024 ?? double.NaN, l?.StandbyByPriorityGB.Select(x => x * 1024).ToArray() ?? Enumerable.Repeat(double.NaN, 8).ToArray(),
            c?.CommitGB * 1024 ?? double.NaN, c?.LimitGB * 1024 ?? double.NaN, p is not null, l is not null, c is not null)
        {
            PerfPagesAvailability = pool.Availability, MemoryListsAvailability = lists.Availability,
            CommitAvailability = performance.Availability, PerfPagesReason = pool.Reason,
            MemoryListsReason = lists.Reason, CommitReason = performance.Reason,
            SampleStartedUtc = started, SampleCompletedUtc = DateTimeOffset.UtcNow,
        };
    }
    public static string StandbyLabel(int priority, double mb) => $"P{priority} {mb:0} MB";
}

namespace XinSpect;

/// <summary>
/// NVMe SMART／Health Information（log page 0x02）的型別化快照。
/// </summary>
/// <remarks>
/// 顯示用的資料列與驗機規則需要的是同一份數值，差別只在前者要格式化、後者要做算術。
/// 讓兩邊各自從位移取值，就是 1.9.1-B1 那個 bug 的成因（同一個檔案裡兩套位移，一套對一套錯，
/// 而且錯的那套帶了三個發佈版）。所以位移只在這裡出現一次，兩邊都從這個快照拿。
/// </remarks>
public readonly record struct NvmeHealthSnapshot(
    byte CriticalWarning,
    ushort CompositeTempKelvin,
    byte AvailableSparePercent,
    byte SpareThresholdPercent,
    byte PercentageUsed,
    ulong DataUnitsRead,
    ulong DataUnitsWritten,
    ulong HostReadCommands,
    ulong HostWriteCommands,
    ulong PowerCycles,
    ulong PowerOnHours,
    ulong UnsafeShutdowns,
    ulong MediaErrors,
    ulong ErrorLogEntries)
{
    /// <summary>綜合溫度（°C）；讀不到時為 null——不要拿 -273 這種換算殘渣充數。</summary>
    public int? CompositeTempCelsius => CompositeTempKelvin > 0 ? CompositeTempKelvin - 273 : null;

    // Keep raw spare bytes for diagnostics; only the normalized 0..100 domain is usable.
    // PercentageUsed has a different domain and deliberately is not filtered here.
    public byte? ValidAvailableSparePercent => NvmeHealth.ValidSparePercent(AvailableSparePercent);
    public byte? ValidSpareThresholdPercent => NvmeHealth.ValidSparePercent(SpareThresholdPercent);

    // Additive metadata: old manual positional snapshots retain their explicitly supplied numeric semantics,
    // including zero. Raw Decode always sets a non-legacy state after examining the full 16-byte field.
    public NvmeDataUnitState DataUnitsReadState { get; init; }
    public NvmeDataUnitState DataUnitsWrittenState { get; init; }
    public bool DataUnitsWrittenUsable => DataUnitsWrittenState is NvmeDataUnitState.LegacyUnspecified or NvmeDataUnitState.Reported;

    // Non-DU zero is a valid count. These states independently qualify each retained low64 scalar.
    public NvmeCounterState PowerCyclesState { get; init; }
    public NvmeCounterState PowerOnHoursState { get; init; }
    public NvmeCounterState UnsafeShutdownsState { get; init; }
    public NvmeCounterState MediaErrorsState { get; init; }
    public NvmeCounterState ErrorLogEntriesState { get; init; }
    public bool PowerCyclesUsable => NvmeHealth.CounterUsable(PowerCyclesState);
    public bool PowerOnHoursUsable => NvmeHealth.CounterUsable(PowerOnHoursState);
    public bool UnsafeShutdownsUsable => NvmeHealth.CounterUsable(UnsafeShutdownsState);
    public bool MediaErrorsUsable => NvmeHealth.CounterUsable(MediaErrorsState);
    public bool ErrorLogEntriesUsable => NvmeHealth.CounterUsable(ErrorLogEntriesState);

    // Legacy low64 arithmetic APIs; these do not establish that a raw counter is reported/representable.
    public double DataWrittenGiB => NvmeHealth.DataUnitsToGiB(DataUnitsWritten);
    public double DataReadGiB => NvmeHealth.DataUnitsToGiB(DataUnitsRead);
}

/// <summary>Data Units field state; unsupported high bits are distinct from an unreported all-zero field.</summary>
public enum NvmeDataUnitState
{
    LegacyUnspecified = 0,
    NotReported = 1,
    Reported = 2,
    UnsupportedHighBits = 3,
}

/// <summary>Completeness/range metadata for non-DU counters; zero remains reported.</summary>
public enum NvmeCounterState
{
    LegacyUnspecified = 0,
    Reported = 1,
    UnsupportedHighBits = 2,
    // Reserved for a narrower consumer projection, e.g. ulong hours into legacy long hours.
    UnsupportedRange = 3,
}

/// <summary>健康紀錄（512 位元組）→ <see cref="NvmeHealthSnapshot"/>。純函式，零硬體相依。</summary>
public static class NvmeHealth
{
    public const int LogSize = 512;

    /// <summary>
    /// 解出整份快照；長度不足回 <c>null</c>。
    /// **不要在長度不足時回一組零**——那會讓「讀不到」與「全新的碟」看起來一模一樣。
    /// </summary>
    public static NvmeHealthSnapshot? Decode(byte[] log)
    {
        if (log is null || log.Length < LogSize) return null;

        return new NvmeHealthSnapshot(
            CriticalWarning: log[NvmeLogDecoder.OffCriticalWarning],
            CompositeTempKelvin: NvmeLogDecoder.Le16(log, NvmeLogDecoder.OffCompositeTemp),
            AvailableSparePercent: log[NvmeLogDecoder.OffAvailableSpare],
            SpareThresholdPercent: log[NvmeLogDecoder.OffSpareThreshold],
            PercentageUsed: log[NvmeLogDecoder.OffPercentageUsed],
            DataUnitsRead: NvmeLogDecoder.Counter128Low(log, NvmeLogDecoder.OffDataUnitsRead),
            DataUnitsWritten: NvmeLogDecoder.Counter128Low(log, NvmeLogDecoder.OffDataUnitsWritten),
            HostReadCommands: NvmeLogDecoder.Counter128Low(log, NvmeLogDecoder.OffHostReadCommands),
            HostWriteCommands: NvmeLogDecoder.Counter128Low(log, NvmeLogDecoder.OffHostWriteCommands),
            PowerCycles: NvmeLogDecoder.Counter128Low(log, NvmeLogDecoder.OffPowerCycles),
            PowerOnHours: NvmeLogDecoder.Counter128Low(log, NvmeLogDecoder.OffPowerOnHours),
            UnsafeShutdowns: NvmeLogDecoder.Counter128Low(log, NvmeLogDecoder.OffUnsafeShutdowns),
            MediaErrors: NvmeLogDecoder.Counter128Low(log, NvmeLogDecoder.OffMediaErrors),
            ErrorLogEntries: NvmeLogDecoder.Counter128Low(log, NvmeLogDecoder.OffErrorLogEntries))
        {
            DataUnitsReadState = DataUnitState(log, NvmeLogDecoder.OffDataUnitsRead),
            DataUnitsWrittenState = DataUnitState(log, NvmeLogDecoder.OffDataUnitsWritten),
            PowerCyclesState = CounterState(log, NvmeLogDecoder.OffPowerCycles),
            PowerOnHoursState = CounterState(log, NvmeLogDecoder.OffPowerOnHours),
            UnsafeShutdownsState = CounterState(log, NvmeLogDecoder.OffUnsafeShutdowns),
            MediaErrorsState = CounterState(log, NvmeLogDecoder.OffMediaErrors),
            ErrorLogEntriesState = CounterState(log, NvmeLogDecoder.OffErrorLogEntries),
        };
    }

    // libnvme types.h nvme_smart_log: avail_spare/spare_thresh are normalized 0..100 percentages.
    internal static byte? ValidSparePercent(byte? raw) => raw is <= 100 ? raw : null;

    internal const ulong MaxExactDoubleInteger = 1UL << 53;
    internal static bool FitsExactDouble(ulong value) => value <= MaxExactDoubleInteger;
    internal static bool CounterUsable(NvmeCounterState state) =>
        state is NvmeCounterState.LegacyUnspecified or NvmeCounterState.Reported;

    private static NvmeCounterState CounterState(byte[] log, int offset)
    {
        for (int i = 8; i < 16; i++)
            if (log[offset + i] != 0) return NvmeCounterState.UnsupportedHighBits;
        return NvmeCounterState.Reported;
    }

    private static NvmeDataUnitState DataUnitState(byte[] log, int offset)
    {
        // Any nonzero high half is reported but unsupported by the existing low64 arithmetic.
        for (int i = 8; i < 16; i++)
            if (log[offset + i] != 0) return NvmeDataUnitState.UnsupportedHighBits;
        return NvmeLogDecoder.Counter128Low(log, offset) == 0
            ? NvmeDataUnitState.NotReported : NvmeDataUnitState.Reported;
    }

    /// <summary>
    /// Data Units 近似換算 GiB：一單位＝1000 × 512 位元組（不是 1024 × 512），原欄位向上取整。
    /// 純數學函式保留 0→0；可用性與高半部限制另由 snapshot metadata 表達。
    /// </summary>
    public static double DataUnitsToGiB(ulong units) => units * 1000.0 * 512 / (1024.0 * 1024 * 1024);
}

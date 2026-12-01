using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32;

namespace XinSpect;

/// <summary>Vol2 第 273–282 項：服務 SDDL、混插一致性、SMBIOS RAS、驅動清單、規則命中史、UWP 權限、SDK 盤點、VRR 交叉、電池健康、NIC 錯誤趨勢。</summary>
/// <remarks>全部唯讀；權限與不一致是風險面不是判決；不列服務名稱、記憶體序號、UWP 套件名稱或 NIC 位址。</remarks>
public static class PlatformGovernanceFactsService
{
    private const string CatSecurity = "安全性";
    private const string CatMemory = "記憶體";
    private const string CatSystem = "Windows 系統";
    private const string CatGovernance = "診斷治理";
    private const string CatPrivacy = "隱私與遥測";
    private const string CatDev = "環境與開發";
    private const string CatDisplay = "顯示卡";
    private const string CatPower = "電源與恢復";
    private const string CatNetwork = "網路";

    public const string SddlKey = "sa.sddl.summary";
    public const string MixMatchKey = "mem.mixmatch.summary";
    public const string RasKey = "mem.ras.summary";
    public const string DriverListKey = "ws.driver.summary";
    public const string RuleHistoryKey = "hist.rules.summary";
    public const string UwpKey = "pv.uwp.summary";
    public const string SdkKey = "dv.sdk.summary";
    public const string VrrKey = "gd.vrr.summary";
    public const string BatteryKey = "pw.battery.summary";
    public const string NicTrendKey = "hist.nicerr.summary";

    public sealed record SddlState(int Services, int NonAdminReconfigurable, int WorldWritable);
    public sealed record MixMatchState(int Modules, int Manufacturers, int BatchSpread, int SpeedSpread);
    public sealed record RasState(int MemoryDevices, int PatrolScrubCapable, int ExtendedSpeedSupported, int InconsistentPairs);
    public sealed record DriverListState(int Drivers, int Signed, int Unsigned, int ProblemDevices)
    {
        public bool ProblemDevicesCollected { get; init; } = true;
        // Internal collection metadata does not change the positional public probe contract.
        internal bool EnumerationComplete { get; init; } = true;
        internal FactAvailability CollectionAvailability { get; init; } = FactAvailability.Present;
        internal string? CollectionReason { get; init; }
    }
    public sealed record RuleHistoryState(int Snapshots, int RuleHits, int RulesWithHistory);
    public sealed record UwpState(int Packages, int WithBroadCapabilities, int SystemCapabilities, int UserCapabilities);
    public sealed record SdkState(int Jdks, int Pythons, int Nodes, int Dotnets);
    public sealed record VrrState(int Adapters, int VrrCapable, int VrrEnabled, int Mismatches);
    /// <summary>電池健康樣本。<c>CycleCount</c> 可空：沒回報與「0 次」是不同的斷言（第 316 輪修）。</summary>
    public sealed record BatteryState(int Batteries, int? DesignCapacity, int? FullChargeCapacity, int? CycleCount, double? HealthPercent);
    public sealed record NicTrendState(int Adapters, long Discards, long Errors, int AdaptersWithErrors);

    public delegate SddlState? SddlProbe();
    public delegate MixMatchState? MixMatchProbe();
    public delegate RasState? RasProbe();
    public delegate DriverListState? DriverListProbe();
    public delegate RuleHistoryState? RuleHistoryProbe();
    public delegate UwpState? UwpProbe();
    public delegate SdkState? SdkProbe();
    public delegate VrrState? VrrProbe();
    public delegate BatteryState? BatteryProbe();
    public delegate NicTrendState? NicTrendProbe();

    // The legacy public API retains its ten governance facts and nominal-speed summary.
    public static IReadOnlyList<HardwareFact> Collect(DateTimeOffset at) =>
        CollectGovernance(at, null);

    private static IReadOnlyList<HardwareFact> CollectGovernance(DateTimeOffset at, MixMatchProbe? mixMatch) =>
    [
        SddlFact(at), MixMatchFact(at, mixMatch), RasFact(at), DriverListFact(at), RuleHistoryFact(at),
        UwpFact(at), SdkFact(at), VrrFact(at), BatteryFact(at), NicTrendFact(at),
    ];

    internal sealed record PublicationBatch(IReadOnlyList<HardwareFact> GovernanceFacts,
        IReadOnlyList<HardwareFact> MemoryTimingFacts, bool MemoryReadComplete);

    internal static PublicationBatch CollectPublicationBatch(DateTimeOffset at,
        Func<PhysicalMemorySnapshot>? readMemory = null,
        Func<DateTimeOffset, MixMatchState, IReadOnlyList<HardwareFact>>? collectGovernance = null)
    {
        // One materialized WMI batch serves both quantities. No second default MixMatch read.
        var snapshot = (readMemory ?? PhysicalMemorySnapshotSource.ReadForThisMachine)();
        var governance = collectGovernance is null
            ? CollectGovernance(at, () => snapshot.LegacySummary)
            : collectGovernance(at, snapshot.LegacySummary);
        var memory = PhysicalMemorySnapshotSource.ProjectConfiguredRate(snapshot, at);
        // The callback still receives the retained legacy counters, but cannot certify an incomplete batch.
        // Map the existing key in place so custom governance ordering and unrelated facts are preserved.
        var publishedGovernance = governance.Select(f => f.Key == MixMatchKey
            ? ApplyMixMatchAvailability(f, snapshot) : f).ToArray();
        return new(Array.AsReadOnly(publishedGovernance), Array.AsReadOnly(memory.ToArray()), snapshot.Complete);
    }

    public static HardwareFact SddlFact(DateTimeOffset at, SddlProbe? probe = null)
    {
        SddlState? s; try { s = (probe ?? new SddlProbe(ReadSddl))(); } catch { s = null; }
        if (s is null) return Unavailable(at, SddlKey, CatSecurity, "服務 SDDL 權限審計", FactAvailability.ReadError, "服務安全描述元讀取失敗——不猜權限");
        return new HardwareFact(SddlKey, CatSecurity, "服務 SDDL 權限審計", $"服務 {s.Services}、非 admin 可重配置 {s.NonAdminReconfigurable}、World 可寫 {s.WorldWritable}。權限事實非漏洞判決；不列服務名稱。", "個", "服務 SDDL（QueryServiceObjectSecurity，唯讀）", FactTrustLevel.Reported, false, at, s.Services);
    }

    /// <summary>
    /// 服務 SDDL：逐服務讀其安全性描述元（<c>QueryServiceObjectSecurity</c>），數出
    /// 「非 admin 可重配置」與「World 可寫」。
    /// <para>
    /// 先前這裡只數 Win32_Service 的服務數、另兩欄固定 0 並標 Present——等於在每台機器上斷言
    /// 一次沒發生過的權限讀取，而「World 可寫 0」會被讀成「沒有服務是 World 可寫」。那不是缺一欄
    /// 的問題，是把「沒讀」講成「沒有」（與 FirmwareAudit 的 SPI 權限回報同一種病）。
    /// </para>
    /// <para>
    /// <b>讀不到就回 null 走 ReadError</b>，不由這裡自行降級成 0：這個方法的呼叫端
    ///（<see cref="SddlFact"/>）已經有 Unavailable 分支，讓它去說「讀不到」比在這裡編一個值誠實。
    /// </para>
    /// </summary>
    private static SddlState? ReadSddl()
    {
        try
        {
            int services = 0, reconfigurable = 0, world = 0, denied = 0, skipped = 0;
            foreach (string name in ServiceNames())
            {
                services++;
                IntPtr svc = OpenServiceW(Scm, name, ServiceQueryConfig | ReadControl);
                if (svc == IntPtr.Zero) { denied++; continue; }
                try
                {
                    var sd = QuerySecurityDescriptor(svc);
                    if (sd is null) { skipped++; continue; }
                    var (reconf, worldWritable) = CountWritableAces(sd);
                    if (reconf) reconfigurable++;
                    if (worldWritable) world++;
                }
                finally { CloseServiceHandle(svc); }
            }
            // 一個都沒讀到＝這一輪沒有發生任何權限讀取：不拿 services 冒充成果，讓呼叫端標 ReadError。
            if (services > 0 && denied + skipped == services) return null;
            return new(services, reconfigurable, world);
        }
        catch { return null; }
    }

    /// <summary>
    /// 非 admin 可重配置／World 可寫的判定。回傳（此服務是否非 admin 可重配置, 是否 World 可寫）。
    /// <para>
    /// 「可重配置」＝具備 <c>WRITE_DAC</c>（改權限）、<c>WRITE_OWNER</c> 或
    /// <c>SERVICE_CHANGE_CONFIG</c>（改啟動設定）任一；只算 <b>AccessAllowed</b> 的 ACE，
    /// 拒絕項不是權限。判「非 admin」靠 SID 而非名稱——名稱會被在地化，SID 不會。
    /// </para>
    /// </summary>
    internal static (bool Reconfigurable, bool WorldWritable) CountWritableAces(RawSecurityDescriptor sd)
    {
        bool reconf = false, world = false;
        if (sd.DiscretionaryAcl is null) return (false, false);
        foreach (GenericAce ace in sd.DiscretionaryAcl)
        {
            if (ace is not CommonAce ca || ca.AceQualifier != AceQualifier.AccessAllowed) continue;
            if ((ca.AccessMask & WriteDac) == 0 && (ca.AccessMask & WriteOwner) == 0
                && (ca.AccessMask & ServiceChangeConfig) == 0) continue;
            SecurityIdentifier sid = ca.SecurityIdentifier;
            if (sid.IsWellKnown(WellKnownSidType.WorldSid)) world = true;
            if (IsNonAdminPrincipal(sid)) reconf = true;
        }
        return (reconf, world);
    }

    /// <summary>
    /// 非管理員身分：一般使用者、已驗證使用者、Power Users、World，以及<b>本機 Users／Power Users 群組</b>。
    /// <para>
    /// World（Everyone）要算進來：它當然不是管理員，而且是最寬的那一種。漏掉它會讓
    /// 「非 admin 可重配置」少報——一檯機器上真的踩過這個（服務 SDDL 的 WRITE_DAC 給 World）。
    /// </para>
    /// <para>
    /// 本機 Users／Power Users 要按 SID 比對（<c>S-1-5-32-545</c>／<c>S-1-5-32-547</c>）：
    /// 服務 SDDL 常以相對識別碼寫成這兩個群組，而 <see cref="SecurityIdentifier.IsWellKnown"/>
    /// 對它們回 false，只看 WellKnown 會漏掉大多數「非 admin 可重配置」的服務。
    /// </para>
    /// </summary>
    internal static bool IsNonAdminPrincipal(SecurityIdentifier sid) =>
        sid.IsWellKnown(WellKnownSidType.WorldSid)
        || sid.IsWellKnown(WellKnownSidType.BuiltinUsersSid)
        || sid.IsWellKnown(WellKnownSidType.BuiltinPowerUsersSid)
        || sid.IsWellKnown(WellKnownSidType.AuthenticatedUserSid)
        || sid.Value is "S-1-5-32-545" or "S-1-5-32-547";

    /// <summary>登錄中的服務名稱清單（<c>HKLM\SYSTEM\CurrentControlSet\Services</c> 的子鍵）。</summary>
    internal static IReadOnlyList<string> ServiceNames()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services");
            return key?.GetSubKeyNames() ?? [];
        }
        catch { return []; }
    }

    /// <summary>讀一個服務的安全性描述元原始位元組；長度查詢失敗或緩衝不足就回 null。</summary>
    internal static RawSecurityDescriptor? QuerySecurityDescriptor(IntPtr service)
    {
        uint needed = 0;
        QueryServiceObjectSecurity(service, DaclSecurityInformation, null, 0, ref needed);
        if (needed == 0) return null;
        var buffer = new byte[needed];
        uint got = needed;
        if (!QueryServiceObjectSecurity(service, DaclSecurityInformation, buffer, needed, ref got)) return null;
        try { return new RawSecurityDescriptor(buffer, 0); }
        catch { return null; }   // 描述元格式不認識＝沒讀到，不猜
    }

    private static IntPtr _scm;

    /// <summary>
    /// 服務控制管理員句柄（<c>SC_MANAGER_CONNECT</c>）。<b>刻意不關</b>：它是唯讀查詢用的
    /// 共用句柄，只在第一次使用時開啟；行程結束由作業系統回收。
    /// </summary>
    internal static IntPtr Scm
    {
        get
        {
            if (_scm == IntPtr.Zero) _scm = OpenSCManagerW(null, null, ScManagerConnect);
            return _scm;
        }
    }

    internal const uint ScManagerConnect = 0x0001;
    internal const uint ServiceQueryConfig = 0x0001;
    /// <summary>READ_CONTROL：沒有它，QueryServiceObjectSecurity 一律回「存取被拒」。</summary>
    internal const uint ReadControl = 0x00020000;
    internal const uint DaclSecurityInformation = 0x00000004;
    internal const uint WriteDac = 0x00020000;
    internal const uint WriteOwner = 0x00040000;
    internal const uint ServiceChangeConfig = 0x00000002;
    internal const uint ServiceStart = 0x00000010;

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern IntPtr OpenSCManagerW(string? machine, string? database, uint access);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern IntPtr OpenServiceW(IntPtr scManager, string serviceName, uint access);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool QueryServiceObjectSecurity(IntPtr service, uint securityInformation,
        byte[]? securityDescriptor, uint bufferSize, ref uint bytesNeeded);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CloseServiceHandle(IntPtr handle);

    public static HardwareFact MixMatchFact(DateTimeOffset at, MixMatchProbe? probe = null)
    {
        PhysicalMemorySnapshot? snapshot = null;
        MixMatchState? s;
        try
        {
            if (probe is null) { snapshot = ReadMixMatch(); s = snapshot.LegacySummary; }
            else s = probe();
        }
        catch { s = null; }
        if (s is null) return Unavailable(at, MixMatchKey, CatMemory, "混插一致性審計", FactAvailability.ReadError, "記憶體 SPD／SMBIOS 讀取失敗——不猜混插");
        var fact = new HardwareFact(MixMatchKey, CatMemory, "混插一致性審計", $"模組 {s.Modules}、製造商 {s.Manufacturers} 家、批次跨度 {s.BatchSpread}、速度跨度 {s.SpeedSpread}。不一致≠故障；不列序號。", "個", "SPD／SMBIOS（唯讀）", FactTrustLevel.Reported, false, at, s.Modules);
        return snapshot is null ? fact : ApplyMixMatchAvailability(fact, snapshot);
    }

    private static PhysicalMemorySnapshot ReadMixMatch()
        => PhysicalMemorySnapshotSource.ReadForThisMachine();

    private static HardwareFact ApplyMixMatchAvailability(HardwareFact fact, PhysicalMemorySnapshot snapshot)
    {
        if (snapshot.Complete && snapshot.Availability == FactAvailability.Present) return fact;
        var availability = FactStateLattice.Weakest(fact.Availability,
            snapshot.Availability == FactAvailability.Present ? FactAvailability.Unknown : snapshot.Availability);
        return fact with
        {
            Availability = availability,
            NumericValue = null,
            Trust = FactTrustLevel.Unknown,
            Value = snapshot.LegacySummary.Modules > 0
                ? fact.Value + " 本批未完整確認；以上僅為保留資料，不代表全機混插結論。"
                : availability == FactAvailability.Unknown ? HardwareSnapshotService.UnknownStatusValue : "",
            UnavailableReason = snapshot.Reason ?? "未取得完整且已確認的 WMI 實體記憶體批次；不猜混插。",
        };
    }

    public static HardwareFact RasFact(DateTimeOffset at, RasProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, RasKey, CatMemory, "SMBIOS RAS 全欄位", FactAvailability.NotSupported,
                "本版未接入具完整欄位定義的 SMBIOS RAS 提供者；既有 Type 16／17 解碼不能代填 patrol scrub 或一致性計數。");

        RasState? s;
        try { s = probe(); }
        catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException
            || error is ManagementException { ErrorCode: ManagementStatus.AccessDenied }
            || error is System.ComponentModel.Win32Exception { NativeErrorCode: 5 }
            || error.HResult == unchecked((int)0x80070005))
        {
            return Unavailable(at, RasKey, CatMemory, "SMBIOS RAS 全欄位", FactAvailability.InsufficientPrivilege,
                "提供者明確拒絕存取；未發布零值或部分摘要。");
        }
        catch
        {
            return Unavailable(at, RasKey, CatMemory, "SMBIOS RAS 全欄位", FactAvailability.ReadError,
                "提供者讀取失敗；未發布零值或部分摘要。");
        }
        if (s is null)
            return Unavailable(at, RasKey, CatMemory, "SMBIOS RAS 全欄位", FactAvailability.ReadError,
                "提供者未回傳摘要；無法確認計數，不以零值填補。");
        if (s.MemoryDevices < 0 || s.PatrolScrubCapable < 0 || s.ExtendedSpeedSupported < 0 || s.InconsistentPairs < 0)
            return Unavailable(at, RasKey, CatMemory, "SMBIOS RAS 全欄位", FactAvailability.ReadError,
                "提供者回報負計數；未發布無效摘要。");
        return new HardwareFact(RasKey, CatMemory, "SMBIOS RAS 全欄位", $"Type17 記憶體裝置 {s.MemoryDevices}、patrol scrub 能力 {s.PatrolScrubCapable}、延伸速度 {s.ExtendedSpeedSupported}、兩欄不一致 {s.InconsistentPairs}。不一致並列不自動裁決。", "項", "提供者 SMBIOS RAS 摘要（採集通路與來源更新時間未驗證）", FactTrustLevel.Reported, false, at, s.MemoryDevices);
    }

    public static HardwareFact DriverListFact(DateTimeOffset at, DriverListProbe? probe = null)
    {
        DriverListState? s;
        try { s = (probe ?? new DriverListProbe(ReadDriverList))(); }
        catch (Exception error) { return DriverListFailure(at, DriverReadAvailability(error)); }
        if (s is null) return DriverListFailure(at, FactAvailability.ReadError);
        if (s.Drivers < 0 || s.Signed < 0 || s.Unsigned < 0 || s.ProblemDevices < 0
            || (long)s.Signed + s.Unsigned != s.Drivers)
            return DriverListFailure(at, FactAvailability.ReadError, "驅動記錄總數、簽章分類或問題裝置計數無效；未發布摘要。");

        string problemDevices = s.ProblemDevicesCollected ? $"問題裝置 {s.ProblemDevices}" : "問題裝置未採集";
        string value = $"驅動 {s.Drivers}、已簽章 {s.Signed}、未簽章 {s.Unsigned}、{problemDevices}。簽章核心復用；不列驅動名稱。"
            + "驅動數是 Win32_PnPSignedDriver 記錄數，不是唯一驅動套件數；簽章不構成安全判決。";
        if (!s.EnumerationComplete || s.CollectionAvailability != FactAvailability.Present)
        {
            var availability = s.CollectionAvailability == FactAvailability.Present
                ? FactAvailability.ReadError : s.CollectionAvailability;
            return new(DriverListKey, CatSystem, "設備驅動清單", s.Drivers > 0
                ? value + " 本批未完整列舉；以上僅為已保留記錄，不代表全機統計。"
                : availability == FactAvailability.Unknown ? HardwareSnapshotService.UnknownStatusValue : "",
                "個", "Win32_PnPSignedDriver.IsSigned（唯讀；部分列舉）", FactTrustLevel.Reported, false, at, null,
                availability, s.CollectionReason ?? "本批驅動清單未完整確認；不沿用完整摘要或以零代填。");
        }
        return new(DriverListKey, CatSystem, "設備驅動清單", value, "個",
            "Win32_PnPSignedDriver.IsSigned（唯讀；目前權限可見記錄；來源更新時間未知）",
            FactTrustLevel.Reported, false, at, s.Drivers);
    }

    private static DriverListState ReadDriverList()
        => CollectDriverListSnapshot(ReadDriverSignatureStates);

    private static IEnumerable<bool?> ReadDriverSignatureStates()
        => new DriverSignatureEnumerable();

    private sealed class DriverSignatureEnumerable : IEnumerable<bool?>
    {
        public IEnumerator<bool?> GetEnumerator() => new DriverSignatureEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class DriverSignatureEnumerator : IEnumerator<bool?>
    {
        private ManagementObjectSearcher? _searcher;
        private ManagementObjectCollection? _rows;
        private System.Collections.IEnumerator? _rowEnumerator;
        private bool _opened;
        private bool _disposed;

        public bool? Current { get; private set; }

        object? System.Collections.IEnumerator.Current => Current;

        public bool MoveNext()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            OpenIfNeeded();
            if (!_rowEnumerator!.MoveNext())
            {
                Current = null;
                return false;
            }

            if (_rowEnumerator.Current is not ManagementObject item)
                throw new InvalidDataException("Driver inventory row was not a ManagementObject.");

            Current = ReadDriverSignatureAndDispose(
                () => item["IsSigned"] is bool signed ? signed : null,
                item.Dispose);
            return true;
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

            DisposeDriverResources(rowEnumerator, rows, searcher);
        }

        private void OpenIfNeeded()
        {
            if (_opened) return;
            _opened = true;
            _searcher = new ManagementObjectSearcher("SELECT IsSigned FROM Win32_PnPSignedDriver");
            _rows = _searcher.Get();
            _rowEnumerator = _rows.GetEnumerator();
        }
    }

    // Used by the native enumerator and its synthetic regression to prove an item read
    // error remains primary when disposing that same item also fails.
    internal static bool? ReadDriverSignatureAndDispose(Func<bool?> read, Action dispose)
    {
        bool? signature = null;
        Exception? readError = null;
        Exception? cleanupError = null;
        try { signature = read(); }
        catch (Exception error) { readError = error; }
        try { dispose(); }
        catch (Exception error) { cleanupError = error; }

        if (readError is not null)
        {
            if (cleanupError is not null)
                throw new DriverCollectionCleanupException(readError, cleanupError);
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(readError).Throw();
        }
        if (cleanupError is not null)
            throw new DriverCollectionCleanupException(null, cleanupError);
        return signature;
    }

    internal static void DisposeDriverResources(params IDisposable?[] resources)
    {
        List<Exception>? errors = null;
        foreach (var resource in resources)
        {
            if (resource is null) continue;
            try { resource.Dispose(); }
            catch (Exception error) { (errors ??= []).Add(error); }
        }
        if (errors is null) return;
        throw new DriverCollectionCleanupException(null,
            errors.Count == 1 ? errors[0] : new AggregateException(errors));
    }

    private sealed class DriverCollectionCleanupException(Exception? operationError, Exception cleanupError)
        : Exception(operationError is null
            ? "Driver inventory resource cleanup failed."
            : "Driver inventory operation and resource cleanup both failed.", operationError ?? cleanupError)
    {
        public Exception? OperationError { get; } = operationError;
        public Exception CleanupError { get; } = cleanupError;
    }

    internal const int DriverInventoryRowLimit = 65536;
    internal static readonly TimeSpan DriverInventoryReadBudget = TimeSpan.FromSeconds(5);
    private const string DriverRowLimitExceededMessage = "Driver inventory row budget exceeded.";
    private const string DriverSignatureStateInvalidMessage = "Driver signature state is missing or malformed.";
    private sealed class DriverInventoryBudgetExceededException()
        : TimeoutException("Driver inventory read budget exceeded.");

    // The time/row bounds are cooperative checks between synchronous calls. Get/MoveNext,
    // property access and disposal may block beyond this budget; no worker/retry is abandoned.
    internal static DriverListState CollectDriverListSnapshot(Func<IEnumerable<bool?>> readRows,
        Func<TimeSpan>? elapsed = null)
    {
        int drivers = 0, signed = 0, unsigned = 0;
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        elapsed ??= () => System.Diagnostics.Stopwatch.GetElapsedTime(started);
        IEnumerator<bool?>? enumerator = null;
        Exception? enumerationError = null;
        Exception? cleanupError = null;
        try
        {
            var rows = readRows();
            enumerator = rows.GetEnumerator();
            if (enumerator is null)
                throw new InvalidDataException("Driver inventory enumerator was not created.");

            while (true)
            {
                CheckBudget();
                if (!enumerator.MoveNext())
                    break;
                bool? signatureState = enumerator.Current;
                if (drivers == DriverInventoryRowLimit)
                {
                    enumerationError = new InvalidDataException(DriverRowLimitExceededMessage);
                    break;
                }
                if (signatureState is null)
                {
                    enumerationError = new InvalidDataException(DriverSignatureStateInvalidMessage);
                    break;
                }
                drivers++;
                if (signatureState.Value) signed++; else unsigned++;
            }
            if (enumerationError is null)
                CheckBudget();
        }
        catch (Exception error)
        {
            enumerationError = error;
        }
        finally
        {
            if (enumerator is not null)
            {
                try { enumerator.Dispose(); }
                catch (Exception error) { cleanupError = error; }
            }
        }

        // Disposal is part of the bounded collection operation. A successful iterator
        // cleanup that crosses the cooperative deadline must not publish a complete count.
        if (enumerationError is null && cleanupError is null)
        {
            try { CheckBudget(); }
            catch (Exception error) { enumerationError = error; }
        }

        if (enumerationError is not null || cleanupError is not null)
        {
            Exception classificationError = enumerationError ?? cleanupError!;
            var availability = DriverReadAvailability(classificationError);
            var reason = enumerationError is null
                ? "驅動清單列舉完成後資源清理失敗；本批未完整確認，不發布全機計數。"
                : DriverCollectionFailureReason(enumerationError);
            if (enumerationError is not null && cleanupError is not null)
                reason += " 列舉器剩餘資源清理亦失敗；本批仍維持原採集失敗分類。";
            return new(drivers, signed, unsigned, 0)
            {
                ProblemDevicesCollected = false,
                EnumerationComplete = false,
                CollectionAvailability = availability,
                CollectionReason = reason,
            };
        }

        return new(drivers, signed, unsigned, 0) { ProblemDevicesCollected = false };

        void CheckBudget()
        {
            if (elapsed() >= DriverInventoryReadBudget)
                throw new DriverInventoryBudgetExceededException();
        }
    }

    // Existing strict reducer remains strict for callers/tests that require a complete batch.
    internal static DriverListState SummarizeDriverList(IEnumerable<bool?> signatureStates)
    {
        var snapshot = CollectDriverListSnapshot(() => signatureStates);
        if (!snapshot.EnumerationComplete)
            throw new InvalidDataException("Driver inventory batch is incomplete.");
        return snapshot;
    }

    private static FactAvailability DriverReadAvailability(Exception error)
    {
        if (error is DriverCollectionCleanupException cleanupFailure)
            return cleanupFailure.OperationError is null
                ? FactAvailability.ReadError : DriverReadAvailability(cleanupFailure.OperationError);

        return error is UnauthorizedAccessException or System.Security.SecurityException
            || error is ManagementException { ErrorCode: ManagementStatus.AccessDenied }
            || error is System.ComponentModel.Win32Exception { NativeErrorCode: 5 }
            || error.HResult == unchecked((int)0x80070005)
            ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError;
    }

    private static string DriverCollectionFailureReason(Exception error)
    {
        var cleanupFailure = error as DriverCollectionCleanupException;
        if (cleanupFailure is { OperationError: null })
            return "驅動清單資源清理失敗；本批未完整確認，不發布全機計數。";
        Exception operationError = cleanupFailure?.OperationError ?? error;
        string reason;
        if (DriverReadAvailability(operationError) == FactAvailability.InsufficientPrivilege)
            reason = "驅動清單來源明確拒絕存取；本批未完整列舉，不發布全機計數。";
        else if (operationError is DriverInventoryBudgetExceededException)
            reason = "驅動清單超出協作式讀取預算；未發布全機計數。";
        else if (operationError is TimeoutException)
            reason = "驅動清單來源讀取逾時；本批未完整確認，不發布全機計數。";
        else if (operationError is OperationCanceledException)
            reason = "驅動清單列舉取消；未發布全機計數。";
        else if (operationError is InvalidDataException dataError
            && string.Equals(dataError.Message, DriverRowLimitExceededMessage, StringComparison.Ordinal))
            reason = $"驅動清單超出 {DriverInventoryRowLimit} 列協作式上限；未發布全機計數。";
        else if (operationError is InvalidDataException)
            reason = "驅動簽章欄缺失或格式無效；未發布全機計數。";
        else
            reason = "驅動清單列舉失敗；本批未完整確認，不發布全機計數。";

        if (cleanupFailure is not null)
            reason += " 資源清理亦失敗；本批仍維持原採集失敗分類。";
        return reason;
    }

    private static HardwareFact DriverListFailure(DateTimeOffset at, FactAvailability availability, string? reason = null)
        => Unavailable(at, DriverListKey, CatSystem, "設備驅動清單", availability, reason
            ?? (availability == FactAvailability.InsufficientPrivilege
                ? "驅動清單來源明確拒絕存取；未發布零值或部分摘要。"
                : "驅動清單讀取失敗；未發布零值或部分摘要。"));

    public static HardwareFact RuleHistoryFact(DateTimeOffset at, RuleHistoryProbe? probe = null)
    {
        RuleHistoryState? s; try { s = (probe ?? new RuleHistoryProbe(ReadRuleHistory))(); } catch { s = null; }
        if (s is null) return Unavailable(at, RuleHistoryKey, CatGovernance, "規則命中歷史", FactAvailability.NotApplicable, "沒有快照可查規則命中史——目前不偽造歷史");
        return new HardwareFact(RuleHistoryKey, CatGovernance, "規則命中歷史", $"快照 {s.Snapshots}、命中 {s.RuleHits}、有歷史的規則 {s.RulesWithHistory}。規則結果≠事實；FormatVersion 1，完全不虛構快照。", "筆", "既有快照＋規則結果（唯讀）", FactTrustLevel.Derived, false, at, s.RuleHits);
    }

    private static RuleHistoryState? ReadRuleHistory()
    {
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XinSpect", "snapshots");
            if (!Directory.Exists(dir)) return null;
            int n = Directory.EnumerateFiles(dir, "*.json").Count();
            return new(n, 0, 0);
        }
        catch { return null; }
    }

    public static HardwareFact UwpFact(DateTimeOffset at, UwpProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, UwpKey, CatPrivacy, "UWP 權限概覽", FactAvailability.NotSupported,
                "本版未接入 AppX manifest 權限列舉與分類提供者；未列舉不等於套件或權限為零。");

        UwpState? s;
        try { s = probe(); }
        catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException
            || error is ManagementException { ErrorCode: ManagementStatus.AccessDenied }
            || error is System.ComponentModel.Win32Exception { NativeErrorCode: 5 }
            || error.HResult == unchecked((int)0x80070005))
        {
            return Unavailable(at, UwpKey, CatPrivacy, "UWP 權限概覽", FactAvailability.InsufficientPrivilege,
                "提供者明確拒絕存取；未發布零值或部分摘要。");
        }
        catch
        {
            return Unavailable(at, UwpKey, CatPrivacy, "UWP 權限概覽", FactAvailability.ReadError,
                "提供者讀取失敗；未發布零值或部分摘要。");
        }
        if (s is null)
            return Unavailable(at, UwpKey, CatPrivacy, "UWP 權限概覽", FactAvailability.ReadError,
                "提供者未回傳摘要；無法確認計數，不以零值填補。");
        if (s.Packages < 0 || s.WithBroadCapabilities < 0 || s.SystemCapabilities < 0 || s.UserCapabilities < 0)
            return Unavailable(at, UwpKey, CatPrivacy, "UWP 權限概覽", FactAvailability.ReadError,
                "提供者回報負計數；未發布無效摘要。");
        return new HardwareFact(UwpKey, CatPrivacy, "UWP 權限概覽", $"套件 {s.Packages}、廣權限 {s.WithBroadCapabilities}、系統 {s.SystemCapabilities}、使用者 {s.UserCapabilities}。只報權限計數，不列套件名稱。", "個", "提供者 AppX manifest 權限摘要（採集通路與來源更新時間未驗證）", FactTrustLevel.Reported, false, at, s.Packages);
    }

    public static HardwareFact SdkFact(DateTimeOffset at, SdkProbe? probe = null)
    {
        SdkState? s; try { s = (probe ?? new SdkProbe(ReadSdk))(); } catch { s = null; }
        if (s is null) return Unavailable(at, SdkKey, CatDev, "SDK 盤點", FactAvailability.ReadError, "SDK 盤點失敗——不猜工具鏈");
        return new HardwareFact(SdkKey, CatDev, "SDK 盤點", $"JDK {s.Jdks}、Python {s.Pythons}、Node {s.Nodes}、.NET {s.Dotnets}。只列計數與存在性，不代表專案使用。", "個", "PATH／登錄 SDK 探測（唯讀）", FactTrustLevel.Reported, false, at, s.Jdks + s.Pythons + s.Nodes + s.Dotnets);
    }

    private static SdkState ReadSdk()
    {
        int java = 0, py = 0, node = 0, net = 0;
        string path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (string d in path.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Directory.Exists(d)) continue;
            string n = Path.GetFileName(d).ToLowerInvariant();
            if (n.Contains("java") || n.Contains("jdk")) java++;
            else if (n.Contains("python")) py++;
            else if (n.Contains("node")) node++;
            else if (n.Contains("dotnet")) net++;
        }
        return new(java, py, node, net);
    }

    public static HardwareFact VrrFact(DateTimeOffset at, VrrProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, VrrKey, CatDisplay, "VRR 交叉", FactAvailability.NotSupported,
                "本版未接入同一顯示路徑的 VRR 能力與啟用狀態提供者；顯示卡列舉或遊戲登錄設定不能代填。");

        VrrState? s;
        try { s = probe(); }
        catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException
            || error is ManagementException { ErrorCode: ManagementStatus.AccessDenied }
            || error is System.ComponentModel.Win32Exception { NativeErrorCode: 5 }
            || error.HResult == unchecked((int)0x80070005))
        {
            return Unavailable(at, VrrKey, CatDisplay, "VRR 交叉", FactAvailability.InsufficientPrivilege,
                "提供者明確拒絕存取；未發布零值或部分摘要。");
        }
        catch
        {
            return Unavailable(at, VrrKey, CatDisplay, "VRR 交叉", FactAvailability.ReadError,
                "提供者讀取失敗；未發布零值或部分摘要。");
        }
        if (s is null)
            return Unavailable(at, VrrKey, CatDisplay, "VRR 交叉", FactAvailability.ReadError,
                "提供者未回傳摘要；無法確認計數，不以零值填補。");
        if (s.Adapters < 0 || s.VrrCapable < 0 || s.VrrEnabled < 0 || s.Mismatches < 0)
            return Unavailable(at, VrrKey, CatDisplay, "VRR 交叉", FactAvailability.ReadError,
                "提供者回報負計數；未發布無效摘要。");
        return new HardwareFact(VrrKey, CatDisplay, "VRR 交叉", $"顯示卡 {s.Adapters}、能力 {s.VrrCapable}、啟用 {s.VrrEnabled}、不一致 {s.Mismatches}。能力 vs 啟用並列，不代為判定。", "張", "提供者 VRR 能力／啟用摘要（路徑綁定與來源更新時間未驗證）", FactTrustLevel.Reported, false, at, s.Adapters);
    }

    public static HardwareFact BatteryFact(DateTimeOffset at, BatteryProbe? probe = null)
    {
        BatteryState? s; try { s = (probe ?? new BatteryProbe(ReadBattery))(); } catch { s = null; }
        if (s is null) return Unavailable(at, BatteryKey, CatPower, "電池健康", FactAvailability.NotApplicable, "沒有電池——桌機不適用，不是讀取失敗");
        double? health = s.DesignCapacity is int d && d > 0 && s.FullChargeCapacity is int f ? f * 100.0 / d : null;
        return new HardwareFact(BatteryKey, CatPower, "電池健康", $"電池 {s.Batteries}、設計容量 {(s.DesignCapacity is int dc ? dc + " mWh" : "未回報")}、滿充 {(s.FullChargeCapacity is int fc ? fc + " mWh" : "未回報")}、循環 {(s.CycleCount is int cy ? cy + " 次" : "未回報")}、健康 {(health is double h ? h.ToString("0.#") + "%" : "未回報")}。只讀，不預測剩餘壽命。", "個", "Win32_Battery／BatteryStaticData（唯讀）", FactTrustLevel.Measured, false, at, s.Batteries);
    }

    private static BatteryState? ReadBattery()
    {
        int batteries = 0; int? design = null, full = null; int? cycles = null;
        try
        {
            using var s = new ManagementObjectSearcher("SELECT DesignCapacity, FullChargeCapacity FROM Win32_Battery");
            foreach (ManagementObject o in s.Get()) using (o)
            {
                batteries++;
                if (o["DesignCapacity"] is not null) design = Convert.ToInt32(o["DesignCapacity"]);
                if (o["FullChargeCapacity"] is not null) full = Convert.ToInt32(o["FullChargeCapacity"]);
            }
        }
        catch { }
        if (batteries == 0) return null;
        // 循環次數在 root\WMI 的 BatteryCycleCount，不在 Win32_Battery；
        // 先前這裡固定傳 0，於是每一台有電池的機器都被寫成「循環 0」——那不是沒讀到，是編出來的。
        try
        {
            using var s = new ManagementObjectSearcher("root\\WMI", "SELECT CycleCount FROM BatteryCycleCount");
            foreach (ManagementObject o in s.Get()) using (o)
            {
                if (o["CycleCount"] is null) continue;
                int value = Convert.ToInt32(o["CycleCount"]);
                if (value > 0) { cycles = value; break; }
            }
        }
        catch { /* 部分機型沒有這個類別：留 null，由事實層說「未回報」 */ }

        return new(batteries, design, full, cycles, null);
    }

    public static HardwareFact NicTrendFact(DateTimeOffset at, NicTrendProbe? probe = null)
    {
        NicTrendState? s; try { s = (probe ?? new NicTrendProbe(ReadNicTrend))(); } catch { s = null; }
        if (s is null) return Unavailable(at, NicTrendKey, CatNetwork, "NIC 錯誤計數趨勢", FactAvailability.ReadError, "NIC 錯誤計數讀取失敗——不猜趨勢");
        return new HardwareFact(NicTrendKey, CatNetwork, "NIC 錯誤計數趨勢", $"網卡 {s.Adapters}、丟棄 {s.Discards}、錯誤 {s.Errors}、有錯誤網卡 {s.AdaptersWithErrors}。只接既有健康讀數，不列 MAC 或名稱。", "個", "NIC 統計（唯讀）", FactTrustLevel.Reported, false, at, s.Errors);
    }

    private static NicTrendState ReadNicTrend()
    {
        int adapters = 0, withErrors = 0; long discards = 0, errors = 0;
        try
        {
            using var s = new ManagementObjectSearcher("SELECT DiscardedPackets, PacketsReceivedErrors FROM Win32_PerfFormattedData_Tcpip_NetworkInterface");
            foreach (ManagementObject o in s.Get()) using (o)
            {
                adapters++;
                long d = ToLong(o["DiscardedPackets"]), e = ToLong(o["PacketsReceivedErrors"]);
                discards += d; errors += e;
                if (d + e > 0) withErrors++;
            }
        }
        catch { }
        return new(adapters, discards, errors, withErrors);
    }

    private static long ToLong(object? v) { try { return v is null ? 0 : Convert.ToInt64(v); } catch { return 0; } }
    private static HardwareFact Unavailable(DateTimeOffset at, string key, string category, string name, FactAvailability availability, string reason)
        => new(key, category, name, "", "", "本機唯讀探測", FactTrustLevel.Unknown, false, at, null, availability, reason);
}

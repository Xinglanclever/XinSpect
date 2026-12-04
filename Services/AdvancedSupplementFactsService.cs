using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Security.Cryptography;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Win32;

namespace XinSpect;

/// <summary>
/// Vol2 先進補充批次（第 163–172 項）：CM-005 快取共享拓撲、DV-002 巢狀虛擬化能力、
/// DV-003 .NET／VC++ 執行階段、PW-008 排程喚醒對照、GD-004 多螢幕拓撲快照、
/// DK-005 匿名 ID 穩定性、DK-009 匯出／匯入往返、SC-004 I/O 來源聚合、
/// MU-003 DRM 就緒、MU-006 空間音訊。
/// </summary>
/// <remarks>
/// <para><b>全部唯讀</b>：CPUID／登錄／WMI／schtasks XML／DisplayConfig 只讀；不啟動或停止服務、
/// 不切換電源計畫、不改任務、不開啟音訊或顯示裝置。</para>
/// <para><b>誠實界線</b>：讀不到用 <see cref="FactAvailability.ReadError"/> 附原因，不用 0／false
/// 冒充；0 個項目只有在來源真的回報空集合時才是值。序號、UUID、產品金鑰與本機路徑不進值。</para>
/// </remarks>
public static class AdvancedSupplementFactsService
{
    private const string CatTopology = "處理器與平台";
    private const string CatVirtualization = "虛擬化";
    private const string CatRuntime = "環境與開發";
    private const string CatPower = "電源與恢復";
    private const string CatDisplay = "顯示卡";
    private const string CatGovernance = "診斷治理";
    private const string CatStorage = "儲存";
    private const string CatMedia = "多媒體";

    public const string CacheShareKey = "cm.cache.share.summary";
    public const string NestedVirtualizationKey = "dv.nested";
    public const string RuntimeStackKey = "dv.runtime.summary";
    public const string WakeTaskKey = "pw.waketask.summary";
    public const string MonitorTopologyKey = "hist.mon.summary";
    public const string AnonymousIdKey = "dk.anon.stability";
    public const string RoundTripKey = "dk.roundtrip";
    public const string DiskIoKey = "sc.io.summary";
    public const string SpatialAudioKey = "mu.spatial.summary";
    public const string DrmKey = "mu.drm.summary";

    public const string MonitorTopologyFormatVersion = "mon-v1";

    public sealed record CacheShareRow(string Level, long CapacityBytes, uint SharedLogical, bool Inclusive);
    public sealed record NestedVirtualizationState(bool HypervisorPresent, bool? FirmwareVirtualizationEnabled,
        string VbsStatus, int OptionalFeatureCount);
    public sealed record MonitorTopology(int X, int Y, int Width, int Height, uint DpiX, uint DpiY, bool Primary);
    public sealed record DiskIoSource(string Name, long ReadBytes, long WriteBytes);
    public sealed record SpatialAudioState(int EndpointCount, int SpatialEnabledEndpoints);
    public sealed record DrmState(bool Registered, string? Version);

    public delegate IReadOnlyList<CacheShareRow>? CacheShareProbe();
    public delegate NestedVirtualizationState? NestedVirtualizationProbe();
    public delegate IReadOnlyDictionary<string, string>? RuntimeProbe();
    public delegate string? WakeTaskProbe();
    public delegate IReadOnlyList<MonitorTopology>? MonitorTopologyProbe();
    public delegate string? AnonymousIdentityProbe();
    public delegate IReadOnlyDictionary<string, string>? RoundTripProbe();
    public delegate IReadOnlyList<DiskIoSource>? DiskIoProbe();
    public delegate SpatialAudioState? SpatialAudioProbe();
    public delegate DrmState? DrmProbe();

    public static IReadOnlyList<HardwareFact> Collect(DateTimeOffset at)
    {
        var facts = new List<HardwareFact>(10)
        {
            CacheShareFact(at),
            NestedVirtualizationFact(at),
            RuntimeStackFact(at),
            WakeTaskFact(at),
            MonitorTopologyFact(at),
            AnonymousIdFact(at),
            RoundTripFact(at),
            DiskIoFact(at),
            SpatialAudioFact(at),
            DrmFact(at),
        };
        return facts;
    }

    // ── CM-005 快取共享拓撲 ───────────────────────────────────────────────

    /// <summary>
    /// CPUID leaf 0x04 的共享遮罩。SharedLogical 是硬體回報的可定址邏輯處理器上界，
    /// 不是實體核心數；輸出文字會明說這個界線。
    /// </summary>
    public static HardwareFact CacheShareFact(DateTimeOffset at, CacheShareProbe? probe = null)
    {
        bool supplied = probe is not null;
        CacheShareRow[]? rows;
        try
        {
            // Enumerating supplied rows is part of the read. Copy one bounded frame
            // before validation/sorting; an extra row detects the publication limit.
            var reported = (probe ?? new CacheShareProbe(ReadCacheSharing))();
            rows = reported?.Take(65).ToArray();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException
            or Win32Exception { NativeErrorCode: 5 })
        {
            return Unavailable(at, CacheShareKey, CatTopology, "快取共享拓撲", FactAvailability.InsufficientPrivilege,
                "快取描述元提供者明確拒絕存取；未取得可用資料");
        }
        catch (Exception)
        {
            return Unavailable(at, CacheShareKey, CatTopology, "快取共享拓撲", FactAvailability.ReadError,
                "快取描述元提供者讀取或列舉失敗；不把失敗當成不支援");
        }
        if (rows is null)
            return Unavailable(at, CacheShareKey, CatTopology, "快取共享拓撲", FactAvailability.NotSupported,
                "CPUID leaf 0x04 不可用或超出最大葉位——不猜快取共享關係");
        if (rows.Length == 0)
            return Unavailable(at, CacheShareKey, CatTopology, "快取共享拓撲", FactAvailability.NotApplicable,
                "提供者回報 0 個快取描述元（0 是值，不是讀取失敗）");
        if (rows.Length > 64)
            return Unavailable(at, CacheShareKey, CatTopology, "快取共享拓撲", FactAvailability.ReadError,
                "快取描述元超出本摘要的 64 筆預算；不發布截斷的成功計數");
        // Leaf 4 EAX[25:14]+1 is a 1..4096 addressable-ID upper bound.
        // A supplied label/size is still a report, not independently verified topology.
        if (rows.Any(r => r is null || string.IsNullOrWhiteSpace(r.Level)
            || r.CapacityBytes <= 0 || r.SharedLogical is 0 or > 4096))
            return Unavailable(at, CacheShareKey, CatTopology, "快取共享拓撲", FactAvailability.ReadError,
                "快取描述元含缺列、缺層級、非正容量或無效共享上界；不發布正常數字");

        var ordered = rows.OrderBy(r => r.Level, StringComparer.Ordinal).ThenByDescending(r => r.CapacityBytes).ToList();
        string text = string.Join("；", ordered.Select(r =>
            $"{r.Level} {FormatBytes(r.CapacityBytes)}・最多 {r.SharedLogical} 邏輯處理器" + (r.Inclusive ? "・含括" : "・非含括")));
        return new HardwareFact(CacheShareKey, CatTopology, "快取共享拓撲",
            text + "。界線：SharedLogical 是 CPUID 回報的上界（常被向上取成 2 的冪次），不是實際核心數或目前排程關係。"
                + "本摘要未驗證逐核或封裝覆蓋；描述元容量不能當成整機總量。",
            "", supplied ? "呼叫端快取描述元提供者" : "CPUID leaf 0x04（當次執行處理器）",
            supplied ? FactTrustLevel.Reported : FactTrustLevel.Derived, false, at, ordered.Count);
    }

    private static IReadOnlyList<CacheShareRow>? ReadCacheSharing()
    {
        if (!X86Base.IsSupported) return null;
        uint maxStd = (uint)X86Base.CpuId(0, 0).Eax;
        if (maxStd < 0x04) return null;
        return ReadCacheSharing(sub =>
        {
            var r = X86Base.CpuId(0x04, (int)sub);
            return new CpuIdResult((uint)r.Eax, (uint)r.Ebx, (uint)r.Ecx, (uint)r.Edx);
        });
    }

    internal static IReadOnlyList<CacheShareRow> ReadCacheSharing(Func<uint, CpuIdResult> read)
    {
        var rows = new List<CacheShareRow>();
        for (uint sub = 0; sub < 64; sub++)
        {
            var r = read(sub);
            var raw = CpuIdService.Decoder.DecodeCacheGeometry(r.Eax, r.Ebx, r.Ecx, r.Edx);
            if (raw is null) return rows;
            if (raw.Value.Type > 3 || raw.Value.Level == 0)
                throw new InvalidDataException("CPUID leaf 4 含未識別的快取型別／層級");
            rows.Add(new CacheShareRow(raw.Value.LevelName, raw.Value.CapacityBytes64, raw.Value.SharedLogical,
                (raw.Value.EdxFlags & 0x2) != 0));
        }
        throw new InvalidDataException("CPUID leaf 4 在 64 個子葉預算內未觀察到 type 0 終止");
    }

    // ── DV-002 巢狀虛擬化能力 ─────────────────────────────────────────────

    public static HardwareFact NestedVirtualizationFact(DateTimeOffset at, NestedVirtualizationProbe? probe = null)
    {
        NestedVirtualizationState? state;
        try { state = (probe ?? new NestedVirtualizationProbe(ReadNestedVirtualization))(); }
        catch { state = null; }
        if (state is null)
            return Unavailable(at, NestedVirtualizationKey, CatVirtualization, "巢狀虛擬化能力", FactAvailability.ReadError,
                "Hypervisor／VBS／WMI 虛擬化能力查詢失敗——讀不到不推算");

        string fw = state.FirmwareVirtualizationEnabled switch
        {
            true => "已啟用",
            false => "未啟用",
            null => "未回報",
        };
        string optional = state.OptionalFeatureCount < 0 ? "未回報" : state.OptionalFeatureCount.ToString(CultureInfo.InvariantCulture) + " 項";
        return new HardwareFact(NestedVirtualizationKey, CatVirtualization, "巢狀虛擬化能力",
            $"Hypervisor 存在={YesNo(state.HypervisorPresent)}；韌體虛擬化={fw}；VBS={Clean(state.VbsStatus)}；" +
            $"虛擬化相關選用功能={optional}。界線：這些是能力與平台狀態的輸入，不宣稱來賓 VM 一定能巢狀執行，也不判隔離強度。",
            "", "Win32_ComputerSystem／Win32_Processor／Win32_DeviceGuard／Win32_OptionalFeature", FactTrustLevel.Reported,
            false, at, null, FactAvailability.Present);
    }

    private static NestedVirtualizationState? ReadNestedVirtualization()
    {
        try
        {
            bool hypervisor = false;
            bool? firmware = null;
            using (var searcher = new ManagementObjectSearcher("SELECT HypervisorPresent FROM Win32_ComputerSystem"))
            foreach (ManagementObject o in searcher.Get())
                using (o)
                    hypervisor = o["HypervisorPresent"] is bool b && b;

            using (var searcher = new ManagementObjectSearcher("SELECT VirtualizationFirmwareEnabled FROM Win32_Processor"))
            foreach (ManagementObject o in searcher.Get())
                using (o)
                    if (o["VirtualizationFirmwareEnabled"] is bool b)
                        firmware = b;

            string vbs = "未回報";
            try
            {
                using var searcher = new ManagementObjectSearcher(
                    "SELECT VirtualizationBasedSecurityStatus FROM Win32_DeviceGuard");
                foreach (ManagementObject o in searcher.Get())
                    using (o)
                        vbs = o["VirtualizationBasedSecurityStatus"]?.ToString() ?? "未回報";
            }
            catch { /* Device Guard 類別可能不存在；保留未回報 */ }

            int optional = -1;
            try
            {
                using var searcher = new ManagementObjectSearcher(
                    "SELECT Name FROM Win32_OptionalFeature WHERE InstallState=1");
                int n = 0;
                foreach (ManagementObject o in searcher.Get())
                    using (o)
                        n++;
                optional = n;
            }
            catch { /* 選用功能通道可能不可用；不把失敗讀成 0 */ }

            return new NestedVirtualizationState(hypervisor, firmware, vbs, optional);
        }
        catch { return null; }
    }

    // ── DV-003 .NET／VC++ 執行階段 ────────────────────────────────────────

    public static HardwareFact RuntimeStackFact(DateTimeOffset at, RuntimeProbe? probe = null)
    {
        IReadOnlyDictionary<string, string>? map;
        try { map = (probe ?? new RuntimeProbe(ReadRuntimeStack))(); }
        catch { map = null; }
        if (map is null)
            return Unavailable(at, RuntimeStackKey, CatRuntime, ".NET／VC++ 執行階段", FactAvailability.ReadError,
                "執行階段登錄或目前 CLR 查詢失敗——讀不到不推測已安裝版本");
        if (map.Count == 0)
            return Unavailable(at, RuntimeStackKey, CatRuntime, ".NET／VC++ 執行階段", FactAvailability.NotApplicable,
                "登錄沒有回報 .NET Framework／VC++ 執行階段（0 是值；不代表其他封裝形式不存在）");

        string text = string.Join("、", map.OrderBy(k => k.Key, StringComparer.Ordinal)
            .Select(k => $"{k.Key}={Clean(k.Value)}"));
        return new HardwareFact(RuntimeStackKey, CatRuntime, ".NET／VC++ 執行階段",
            text + "。界線：登錄與目前程序 CLR 版本只說明這些元件被回報；不代表專案或應用程式實際使用該版本，也不做 EOL 判決。",
            "項", @"HKLM\SOFTWARE\Microsoft\NET Framework Setup／VisualStudio VC Runtimes＋RuntimeInformation",
            FactTrustLevel.Reported, false, at, map.Count);
    }

    private static IReadOnlyDictionary<string, string> ReadRuntimeStack()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        map["CLR"] = RuntimeInformation.FrameworkDescription;
        map["目前 CLR 版本"] = Environment.Version.ToString();

        using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full"))
        {
            string? version = key?.GetValue("Version")?.ToString();
            object? release = key?.GetValue("Release");
            if (!string.IsNullOrWhiteSpace(version))
                map[".NET Framework 4.x"] = release is null ? version : $"{version}（Release {release}）";
        }

        AddRuntimeRegistryValue(map, "VC++ x64", @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64");
        AddRuntimeRegistryValue(map, "VC++ x86", @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x86");
        AddRuntimeRegistryValue(map, "VC++ x64（WOW6432）", @"SOFTWARE\WOW6432Node\Microsoft\VisualStudio\14.0\VC\Runtimes\x64");
        AddRuntimeRegistryValue(map, "VC++ x86（WOW6432）", @"SOFTWARE\WOW6432Node\Microsoft\VisualStudio\14.0\VC\Runtimes\x86");
        return map;
    }

    private static void AddRuntimeRegistryValue(IDictionary<string, string> map, string label, string path)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(path);
            string? value = key?.GetValue("Version")?.ToString();
            if (!string.IsNullOrWhiteSpace(value)) map[label] = value;
        }
        catch { /* 單一路徑失敗不影響其他執行階段事實 */ }
    }

    // ── PW-008 排程喚醒對照 ───────────────────────────────────────────────

    public static HardwareFact WakeTaskFact(DateTimeOffset at, WakeTaskProbe? probe = null)
    {
        string? xml;
        try { xml = (probe ?? new WakeTaskProbe(ReadWakeTaskXml))(); }
        catch { xml = null; }
        if (xml is null)
            return Unavailable(at, WakeTaskKey, CatPower, "排程喚醒對照", FactAvailability.ReadError,
                "schtasks /query /xml 讀取失敗——不猜有哪些任務可喚醒電腦");

        int wakeTasks;
        try
        {
            var doc = XDocument.Parse(xml);
            wakeTasks = doc.Descendants()
                .Where(e => e.Name.LocalName.Equals("WakeToRun", StringComparison.OrdinalIgnoreCase))
                .Count(e => string.Equals(e.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return Unavailable(at, WakeTaskKey, CatPower, "排程喚醒對照", FactAvailability.ReadError,
                "schtasks XML 格式無法解析——不把解析失敗讀成沒有喚醒任務");
        }

        return new HardwareFact(WakeTaskKey, CatPower, "排程喚醒對照",
            $"WakeToRun=true 的排程工作 {wakeTasks} 個。界線：只陳述任務設定，不代表電腦一定會被喚醒，也不列出任務名稱或命令。",
            "個", "schtasks.exe /query /xml ONE（唯讀 XML，不修改任務）", FactTrustLevel.Reported, false, at, wakeTasks);
    }

    private static string? ReadWakeTaskXml() => RunProcess("schtasks.exe", ["/query", "/xml", "ONE"], 15000);

    // ── GD-004 多螢幕拓撲快照 ─────────────────────────────────────────────

    public static HardwareFact MonitorTopologyFact(DateTimeOffset at, MonitorTopologyProbe? probe = null)
    {
        IReadOnlyList<MonitorTopology>? monitors;
        try { monitors = (probe ?? new MonitorTopologyProbe(ReadMonitorTopology))(); }
        catch { monitors = null; }
        if (monitors is null)
            return Unavailable(at, MonitorTopologyKey, CatDisplay, "多螢幕拓撲快照", FactAvailability.ReadError,
                "EnumDisplayMonitors／GetMonitorInfo 讀取失敗——不猜螢幕數量或排列");
        if (monitors.Count == 0)
            return Unavailable(at, MonitorTopologyKey, CatDisplay, "多螢幕拓撲快照", FactAvailability.NotApplicable,
                "作業系統沒有回報任何顯示器（0 是值，不是讀取失敗）");

        var sorted = monitors.OrderBy(m => m.X).ThenBy(m => m.Y).ToList();
        string text = string.Join("；", sorted.Select((m, i) =>
            $"#{i + 1}{(m.Primary ? "主" : "")} {m.Width}×{m.Height}@({m.X},{m.Y})" +
            (m.DpiX == 0 || m.DpiY == 0 ? " DPI未回報" : $" {m.DpiX}/{m.DpiY} DPI")));
        return new HardwareFact(MonitorTopologyKey, CatDisplay, "多螢幕拓撲快照",
            $"{sorted.Count} 個顯示器：{text}。拓撲格式 {MonitorTopologyFormatVersion}；只記排列與 DPI，不記序號、EDID 或畫面內容。",
            "個", "EnumDisplayMonitors／GetMonitorInfo／GetDpiForMonitor（唯讀）", FactTrustLevel.Measured, false, at,
            sorted.Count);
    }

    private static IReadOnlyList<MonitorTopology>? ReadMonitorTopology()
    {
        var result = new List<MonitorTopology>();
        bool Callback(IntPtr monitor, IntPtr hdc, ref NativeRect rect, IntPtr data)
        {
            try
            {
                var info = new MonitorInfoEx { cbSize = Marshal.SizeOf<MonitorInfoEx>() };
                if (!GetMonitorInfo(monitor, ref info)) return true;
                uint dpiX = 0, dpiY = 0;
                try { _ = GetDpiForMonitor(monitor, 0, out dpiX, out dpiY); }
                catch { /* shcore 不存在時 DPI 未回報 */ }
                result.Add(new MonitorTopology(info.rcMonitor.Left, info.rcMonitor.Top,
                    info.rcMonitor.Right - info.rcMonitor.Left, info.rcMonitor.Bottom - info.rcMonitor.Top,
                    dpiX, dpiY, (info.dwFlags & 1) != 0));
            }
            catch { /* 單一監視器失敗不讓整組讀值冒充空集合 */ }
            return true;
        }

        if (!EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, Callback, IntPtr.Zero)) return null;
        return result;
    }

    // ── DK-005 匿名 ID 穩定性 ─────────────────────────────────────────────

    public static HardwareFact AnonymousIdFact(DateTimeOffset at, AnonymousIdentityProbe? probe = null)
    {
        string? identity;
        try { identity = (probe ?? new AnonymousIdentityProbe(ReadAnonymousIdentity))(); }
        catch { identity = null; }
        if (identity is null)
            return Unavailable(at, AnonymousIdKey, CatGovernance, "匿名 ID 穩定性", FactAvailability.ReadError,
                "匿名識別來源讀取失敗——不產生可能漂移的假 ID");
        if (string.IsNullOrWhiteSpace(identity))
            return Unavailable(at, AnonymousIdKey, CatGovernance, "匿名 ID 穩定性", FactAvailability.NotApplicable,
                "沒有可用的匿名識別欄位（0 是值；不讀序號或 UUID）");

        string normalized = NormalizeIdentity(identity);
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized))).ToLowerInvariant();
        return new HardwareFact(AnonymousIdKey, CatGovernance, "匿名 ID 穩定性",
            $"匿名識別 {hash[..16]}（16 位十六進位）。以正規化硬體描述計算；同一組描述穩定，不用序號、UUID、產品金鑰或路徑。" +
            "界線：這是可重現識別輔助，不是跨機器唯一性保證；來源改變時會如實漂移。",
            "", "Win32_ComputerSystem／Win32_Processor 的正常化描述＋SHA-256", FactTrustLevel.Derived, false, at);
    }

    private static string? ReadAnonymousIdentity()
    {
        try
        {
            string manufacturer = "", model = "", cpu = "";
            using (var searcher = new ManagementObjectSearcher("SELECT Manufacturer, Model FROM Win32_ComputerSystem"))
            foreach (ManagementObject o in searcher.Get())
                using (o)
                {
                    manufacturer = o["Manufacturer"]?.ToString() ?? "";
                    model = o["Model"]?.ToString() ?? "";
                }
            using (var searcher = new ManagementObjectSearcher("SELECT Name FROM Win32_Processor"))
            foreach (ManagementObject o in searcher.Get())
                using (o) cpu = o["Name"]?.ToString() ?? "";
            return $"{manufacturer}|{model}|{cpu}";
        }
        catch { return null; }
    }

    private static string NormalizeIdentity(string value) =>
        string.Join("|", value.Split('|').Select(p => p.Trim().ToUpperInvariant()));

    // ── DK-009 匯出／匯入往返 ─────────────────────────────────────────────

    public static HardwareFact RoundTripFact(DateTimeOffset at, RoundTripProbe? probe = null)
    {
        IReadOnlyDictionary<string, string>? values;
        try { values = (probe ?? new RoundTripProbe(ReadRoundTripValues))(); }
        catch { values = null; }
        if (values is null)
            return Unavailable(at, RoundTripKey, CatGovernance, "匯出／匯入往返", FactAvailability.ReadError,
                "設定／歷史往返來源讀取失敗——不宣稱往返成功");

        var ordered = values.OrderBy(k => k.Key, StringComparer.Ordinal)
            .ToDictionary(k => k.Key, k => k.Value, StringComparer.Ordinal);
        string json = JsonSerializer.Serialize(ordered);
        Dictionary<string, string>? parsed;
        try { parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(json); }
        catch { parsed = null; }
        if (parsed is null)
            return Unavailable(at, RoundTripKey, CatGovernance, "匯出／匯入往返", FactAvailability.ReadError,
                "JSON 匯出後無法重新解析——往返失敗，不留下假成功");

        bool equal = parsed.Count == ordered.Count && parsed.All(kv => ordered.TryGetValue(kv.Key, out var v) && v == kv.Value);
        string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant()[..12];
        return new HardwareFact(RoundTripKey, CatGovernance, "匯出／匯入往返",
            equal
                ? $"往返 {parsed.Count} 個鍵成功；內容 digest {digest}（不列出值）。界線：驗證序列化/解析一致性，不代表外部檔案系統或備份媒體可靠。"
                : $"往返 {parsed.Count} 個鍵後內容不一致；digest {digest}。這不是成功，應保留原始匯出物再查。",
            "鍵", "System.Text.Json 記憶體往返（不寫檔）", FactTrustLevel.Derived, false, at, parsed.Count);
    }

    private static IReadOnlyDictionary<string, string> ReadRoundTripValues()
    {
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["schema"] = "xinspect-governance-v1",
            ["anonymous"] = "true",
            ["source"] = "read-only",
        };
    }

    // ── SC-004 誰在動硬碟 ─────────────────────────────────────────────────

    public static HardwareFact DiskIoFact(DateTimeOffset at, DiskIoProbe? probe = null)
    {
        try
        {
            var sources = (probe ?? new DiskIoProbe(ReadDiskIoSources))();
            if (sources is null)
                return Unavailable(at, DiskIoKey, CatStorage, "誰在動硬碟", FactAvailability.ReadError,
                    "程序 I/O 提供者未回傳樣本清單；不以成功零值或部分結果代填");
            int reportedCount = sources.Count;
            if (reportedCount < 0 || reportedCount > ProcessIoRowLimit) throw new InvalidDataException();
            var elapsed = Stopwatch.StartNew();
            var snapshot = WithProcessIoResourceAndBudget(sources.GetEnumerator,
                cursor => ReadProcessIoRows(cursor.MoveNext, () => cursor.Current, () => elapsed.Elapsed),
                () => elapsed.Elapsed);
            if (snapshot.Count != reportedCount) throw new InvalidDataException();
            EnsureProcessIoWithinBudget(() => elapsed.Elapsed);
            long totalRead = 0, totalWrite = 0;
            var ranked = new List<(string Name, long Total)>(snapshot.Count);
            foreach (var row in snapshot)
            {
                if (row is null || string.IsNullOrWhiteSpace(row.Name) || row.ReadBytes < 0 || row.WriteBytes < 0)
                    throw new InvalidDataException();
                totalRead = checked(totalRead + row.ReadBytes);
                totalWrite = checked(totalWrite + row.WriteBytes);
                ranked.Add((row.Name, checked(row.ReadBytes + row.WriteBytes)));
                EnsureProcessIoWithinBudget(() => elapsed.Elapsed);
            }
            string top = string.Join("、", ranked.OrderByDescending(s => s.Total)
                .ThenBy(s => s.Name, StringComparer.Ordinal).Take(5)
                .Select(s => $"{Clean(s.Name)} {FormatBytes(s.Total)}"));
            string source = probe is null
                ? "Win32_Process.Name／ReadTransferCount／WriteTransferCount（唯讀）"
                : "提供的程序累計 I/O 樣本（提供者及來源時間未驗證）";
            var fact = new HardwareFact(DiskIoKey, CatStorage, "誰在動硬碟",
                $"程序 I/O 樣本 {snapshot.Count} 筆；累計讀 {FormatBytes(totalRead)}、寫 {FormatBytes(totalWrite)}" +
                (top.Length > 0 ? $"；前五大：{top}" : "；目前沒有可列出程序") +
                "。界線：這是列舉到的目前程序各自生命週期累計，包含檔案、網路與裝置 I/O；不是開機以來全機總量或磁碟專屬流量，也不是即時磁碟佔用率，不把單一程序當根因。" +
                "列舉非原子，已結束／不可見程序不在範圍；來源更新時間未知，MeasuredAtUtc 為本次投影時間。",
                "筆", source, FactTrustLevel.Reported, false, at, snapshot.Count);
            EnsureProcessIoWithinBudget(() => elapsed.Elapsed);
            return fact;
        }
        catch (Exception ex)
        {
            FactAvailability availability = ProcessIoFailureAvailability(ex);
            string reason = availability switch
            {
                FactAvailability.InsufficientPrivilege => "程序 I/O 主讀取遭明確拒絕存取；不發布部分結果",
                FactAvailability.NotSupported => "本平台未提供所需的 Win32_Process 程序 I/O 來源",
                _ => "程序 I/O 讀取、格式、計數或協作式預算檢查失敗；不發布部分結果或成功零值",
            };
            if (ProcessIoHasCleanupFailure(ex)) reason += "；另有資源清理失敗，主讀取與清理錯誤分開保留";
            return Unavailable(at, DiskIoKey, CatStorage, "誰在動硬碟", availability, reason);
        }
    }

    internal const string ProcessIoQuery = "SELECT Name, ReadTransferCount, WriteTransferCount FROM Win32_Process";
    internal const int ProcessIoRowLimit = 65_536;
    internal static readonly TimeSpan ProcessIoTimeBudget = TimeSpan.FromSeconds(5);

    private static IReadOnlyList<DiskIoSource> ReadDiskIoSources()
    {
        var elapsed = Stopwatch.StartNew();
        // WMI Timeout and the stopwatch are cooperative; a native call or Dispose can still block.
        var options = CreateProcessIoEnumerationOptions();
        return WithProcessIoResourceAndBudget(
            () => new ManagementObjectSearcher("root\\CIMV2", ProcessIoQuery, options),
            searcher => WithProcessIoResource(searcher.Get,
                collection => WithProcessIoResource(collection.GetEnumerator,
                    cursor => ReadProcessIoRows(cursor.MoveNext,
                        () => WithProcessIoResource(() => cursor.Current,
                            row => ParseProcessIoRow(row["Name"], row["ReadTransferCount"], row["WriteTransferCount"])),
                        () => elapsed.Elapsed))),
            () => elapsed.Elapsed);
    }

    internal static System.Management.EnumerationOptions CreateProcessIoEnumerationOptions() => new()
    { ReturnImmediately = true, Rewindable = false, Timeout = ProcessIoTimeBudget };

    internal static IReadOnlyList<DiskIoSource> ReadProcessIoRows(Func<bool> moveNext, Func<DiskIoSource> current, Func<TimeSpan> elapsed)
    {
        var rows = new List<DiskIoSource>();
        while (true)
        {
            if (elapsed() >= ProcessIoTimeBudget) throw new TimeoutException();
            bool hasRow = moveNext();
            if (elapsed() >= ProcessIoTimeBudget) throw new TimeoutException();
            if (!hasRow) return rows;
            if (rows.Count == ProcessIoRowLimit) throw new InvalidDataException();
            rows.Add(current());
            if (elapsed() >= ProcessIoTimeBudget) throw new TimeoutException();
        }
    }

    internal static DiskIoSource ParseProcessIoRow(object? name, object? read, object? write)
    {
        // System.Management maps CIM uint64 to UInt64. Other types/missing data are not zero.
        if (name is not string text || string.IsNullOrWhiteSpace(text)
            || read is not ulong readBytes || readBytes > long.MaxValue
            || write is not ulong writeBytes || writeBytes > long.MaxValue)
            throw new InvalidDataException();
        return new DiskIoSource(text, (long)readBytes, (long)writeBytes);
    }

    internal sealed class ProcessIoReadFailure(Exception? primary, Exception? cleanup) : Exception("Process I/O acquisition or cleanup failed", primary)
    {
        internal Exception? Primary { get; } = primary;
        internal Exception? Cleanup { get; } = cleanup;
    }

    internal static TResult WithProcessIoResource<TResource, TResult>(Func<TResource> acquire, Func<TResource, TResult> read)
        where TResource : class, IDisposable
    {
        TResource? resource = null;
        TResult result = default!;
        Exception? primary = null, cleanup = null;
        try { resource = acquire(); result = read(resource); }
        catch (Exception ex) { primary = ex; }
        try { resource?.Dispose(); }
        catch (Exception ex) { cleanup = ex; }
        if (primary is not null || cleanup is not null) throw new ProcessIoReadFailure(primary, cleanup);
        return result;
    }

    internal static TResult WithProcessIoResourceAndBudget<TResource, TResult>(
        Func<TResource> acquire, Func<TResource, TResult> read, Func<TimeSpan> elapsed)
        where TResource : class, IDisposable
    {
        TResult result = WithProcessIoResource(acquire, read);
        EnsureProcessIoWithinBudget(elapsed);
        return result;
    }

    internal static void EnsureProcessIoWithinBudget(Func<TimeSpan> elapsed)
    {
        if (elapsed() >= ProcessIoTimeBudget) throw new TimeoutException();
    }

    private static FactAvailability ProcessIoFailureAvailability(Exception error)
    {
        // Cleanup-only denial is a cleanup failure, not evidence that acquisition needs elevation.
        if (error is ProcessIoReadFailure failure)
            return failure.Primary is null ? FactAvailability.ReadError : ProcessIoFailureAvailability(failure.Primary);
        if (error is UnauthorizedAccessException or SecurityException
            || error is Win32Exception { NativeErrorCode: 5 }
            || error is ManagementException { ErrorCode: ManagementStatus.AccessDenied }
            || error.HResult == unchecked((int)0x80070005))
            return FactAvailability.InsufficientPrivilege;
        if (error is PlatformNotSupportedException
            || error is ManagementException { ErrorCode: ManagementStatus.InvalidClass or ManagementStatus.InvalidNamespace or ManagementStatus.ProviderNotFound or ManagementStatus.NotSupported })
            return FactAvailability.NotSupported;
        return FactAvailability.ReadError;
    }

    private static bool ProcessIoHasCleanupFailure(Exception error)
        => error is ProcessIoReadFailure failure
            && (failure.Cleanup is not null || (failure.Primary is not null && ProcessIoHasCleanupFailure(failure.Primary)));

    // ── MU-003 DRM 就讀 ───────────────────────────────────────────────────

    public static HardwareFact DrmFact(DateTimeOffset at, DrmProbe? probe = null)
    {
        DrmState? state;
        try { state = (probe ?? new DrmProbe(ReadDrm))(); }
        catch { state = null; }
        if (state is null)
            return Unavailable(at, DrmKey, CatMedia, "DRM 就緒", FactAvailability.ReadError,
                "PlayReady 登錄讀取失敗——不把未知讀成未安裝");
        if (!state.Registered)
            return Unavailable(at, DrmKey, CatMedia, "DRM 就緒", FactAvailability.NotApplicable,
                "沒有 PlayReady 登錄（0 是值；不代表其他 DRM 或串流服務一定不可用）");
        return new HardwareFact(DrmKey, CatMedia, "DRM 就緒",
            $"PlayReady 已登錄；版本 {Clean(state.Version)}。界線：這只說明媒體 DRM 元件存在，不測播放、不讀授權或內容金鑰。",
            "", @"HKLM\SOFTWARE\Microsoft\PlayReady", FactTrustLevel.Reported, false, at);
    }

    private static DrmState? ReadDrm()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\PlayReady")
                ?? Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Microsoft\PlayReady");
            if (key is null) return new DrmState(false, null);
            string? version = key.GetValue("CurrentVersion")?.ToString()
                ?? key.GetValue("Version")?.ToString();
            return new DrmState(true, version);
        }
        catch { return null; }
    }

    // ── MU-006 空間音訊 ───────────────────────────────────────────────────

    public static HardwareFact SpatialAudioFact(DateTimeOffset at, SpatialAudioProbe? probe = null)
    {
        SpatialAudioState? state;
        try { state = (probe ?? new SpatialAudioProbe(ReadSpatialAudio))(); }
        catch { state = null; }
        if (state is null)
            return Unavailable(at, SpatialAudioKey, CatMedia, "空間音訊", FactAvailability.ReadError,
                "MMDevices 音訊端點登錄讀取失敗——不猜空間音訊是否可用");
        if (state.EndpointCount == 0)
            return Unavailable(at, SpatialAudioKey, CatMedia, "空間音訊", FactAvailability.NotApplicable,
                "沒有渲染音訊端點（0 是值；沒有端點不等於空間音訊格式不支援）");
        return new HardwareFact(SpatialAudioKey, CatMedia, "空間音訊",
            $"渲染端點 {state.EndpointCount} 個，登錄宣告啟用空間音訊者 {state.SpatialEnabledEndpoints} 個。" +
            "界線：只讀端點登錄，不開音訊裝置、不測試空間效果，也不判音質。",
            "個", @"HKLM\...\MMDevices\Audio\Render（只讀端點屬性）", FactTrustLevel.Reported, false, at,
            state.EndpointCount);
    }

    private static SpatialAudioState? ReadSpatialAudio()
    {
        try
        {
            using var root = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render");
            if (root is null) return new SpatialAudioState(0, 0);
            int endpoints = 0, spatial = 0;
            foreach (string endpoint in root.GetSubKeyNames())
            {
                using var sub = root.OpenSubKey(endpoint);
                if (sub is null) continue;
                endpoints++;
                if (EndpointDeclaresSpatial(sub)) spatial++;
            }
            return new SpatialAudioState(endpoints, spatial);
        }
        catch { return null; }
    }

    private static bool EndpointDeclaresSpatial(RegistryKey endpoint)
    {
        using var properties = endpoint.OpenSubKey("Properties");
        if (properties is null) return false;
        foreach (string name in properties.GetValueNames())
        {
            if (!name.Contains("Spatial", StringComparison.OrdinalIgnoreCase)) continue;
            object? value = properties.GetValue(name);
            if (value is int i && i != 0) return true;
            if (value is bool b && b) return true;
            if (value is string s && (s.Equals("1", StringComparison.Ordinal) ||
                                     s.Contains("enabled", StringComparison.OrdinalIgnoreCase)))
                return true;
        }
        return false;
    }

    // ── 共用工具 ──────────────────────────────────────────────────────────

    private static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024L * 1024) return $"{bytes / 1024.0:0.#} KiB";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024):0.#} MiB";
        return $"{bytes / (1024.0 * 1024 * 1024):0.##} GiB";
    }

    private static string Clean(string? value) => string.IsNullOrWhiteSpace(value) ? "未回報" : value.Trim();
    private static string YesNo(bool value) => value ? "是" : "否";

    /// <summary>
    /// 唯讀執行外部工具並取回標準輸出（第 330 輪，修 D4）。
    /// </summary>
    /// <remarks>
    /// 先前這一版<b>重導了 stderr 卻一次都不讀</b>，而且先 <c>ReadToEnd()</c> 才
    /// <c>WaitForExit(timeout)</c>：子行程往 stderr 寫滿 4 KB 就鎖死，逾時那行永遠到不了。
    /// 現在改走 <see cref="ProcessRunner"/>，兩個串流都在等逾時之前開始讀。
    /// <b>這是整檔共用的工具</b>，所以改這裡等於一次修掉所有呼叫端。
    /// </remarks>
    private static string? RunProcess(string fileName, string[] args, int timeoutMs)
    {
        var run = ProcessRunner.Run(fileName, args, timeoutMs);
        return run.Succeeded ? run.Stdout : null;
    }

    private static HardwareFact Unavailable(DateTimeOffset at, string key, string category, string name,
        FactAvailability availability, string reason)
        => new(key, category, name, "", "", "本機唯讀探測", FactTrustLevel.Unknown, false, at, null, availability, reason);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public int cbSize;
        public NativeRect rcMonitor;
        public NativeRect rcWork;
        public uint dwFlags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, ref NativeRect rect, IntPtr data);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfoEx info);

    [DllImport("shcore.dll", SetLastError = true)]
    private static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);
}

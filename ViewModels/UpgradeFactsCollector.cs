namespace XinSpect;

/// <summary>
/// 把主檢視模型上的真實讀值搬進 <see cref="UpgradeFacts"/>，供 <see cref="UpgradeAdvisor"/> 規則引擎分析。
/// 這裡只做搬運與單位換算：讀不到的欄位一律留 null／0／空字串，讓引擎自行略過對應規則——
/// 絕不以「一般情況」補值，也不在此處下任何結論。
/// </summary>
internal static class UpgradeFactsCollector
{
    /// <summary>長期樣本的查詢窗（小時）。超出保留天數時查詢自然只會回傳現有資料。</summary>
    private const int WindowHours = 72;

    public static UpgradeFacts Collect(MainViewModel vm)
    {
        var f = new UpgradeFacts();
        var live = vm.Live;
        var frame = live?.CurrentSensorFrame;
        Memory(vm, f, live, frame);
        Compute(vm, f, live, frame);
        Storage(vm, f, live, frame);
        Platform(vm, f);
        History(vm, f);
        return f;
    }

    /// <summary>把「—」與空白一律視為「沒讀到」。</summary>
    private static string Clean(string? s)
        => string.IsNullOrWhiteSpace(s) || s == "—" ? "" : s.Trim();

    // ── 記憶體 ──────────────────────────────────────────────────────────────

    private static void Memory(MainViewModel vm, UpgradeFacts f, SensorService? live, SensorFrame? frame)
    {
        var mods = vm.Modules;
        f.MemModules = mods.Count;
        // 沒有 SMBIOS 模組表（虛擬機或權限不足）時，退回感測引擎回報的實體總量
        f.MemTotalGb = MemoryCapacity(mods.Sum(m => m.CapacityGB), live, frame);
        f.MemChannelsText = Clean(vm.Timings.ChannelsText);
        // 保留同一模組的兩欄配對；分別取 Max 會拼出不存在的組合，也會掩蓋缺值。
        // 只代表本次清單一致的原始 WMI 回報，未驗完整盤點、單位或設定檔狀態。
        var rates = mods.Select(m => (Configured: m.ConfiguredSpeedMHz, RawSpeed: m.RatedSpeedMHz))
            .Distinct().ToArray();
        if (rates is [{ Configured: > 0, RawSpeed: > 0 } rate])
        {
            f.MemSpeedMhz = rate.Configured;
            f.MemRatedMhz = rate.RawSpeed;
        }
    }

    // ── 處理器與顯示卡 ──────────────────────────────────────────────────────

    internal static double MemoryCapacity(double moduleTotalGb, SensorService? live, SensorFrame? frame = null)
        => double.IsFinite(moduleTotalGb) && moduleTotalGb > 0
            ? moduleTotalGb
            : live?.CaptureMemorySnapshot(frame).TotalGb ?? 0;

    private static void Compute(MainViewModel vm, UpgradeFacts f, SensorService? live, SensorFrame? frame)
    {
        f.CpuName = Clean(vm.Cpu.Name);
        f.CpuCores = vm.Cpu.Cores;
        f.CpuThreads = vm.Cpu.Threads;

        CollectLiveGpu(live, f, frame);
    }

    internal static void CollectLiveGpu(SensorService? live, UpgradeFacts facts, SensorFrame? frame = null)
    {
        var names = live?.CaptureGpuInventoryNames() ?? [];
        facts.HasGpu = names.Length > 0;
        facts.GpuName = Clean(names.FirstOrDefault());
        // Capacity is an independent positive total, not a requirement for a valid used/total pair.
        facts.GpuVramGb = live?.CaptureGpuDiagnosticSnapshot(frame).TotalMb / 1024.0 ?? 0;
        facts.HasDiscreteGpu = HasDiscrete(names);
    }

    /// <summary>
    /// 是否有獨立顯示卡。判不出來時一律回傳 true——寧可少給一條建議，
    /// 也不要對已經有獨顯的機器喊「加一張獨立顯示卡」。
    /// </summary>
    private static bool HasDiscrete(string[] names)
    {
        if (names.Length == 0) return true;   // 沒讀到顯示卡就不下判斷

        string[] discrete = ["geforce", "rtx", "gtx", "quadro", "tesla", "titan",
                             "radeon rx", "radeon pro", "firepro", "instinct", "arc a", "arc b"];
        string[] integrated = ["uhd graphics", "hd graphics", "iris", "vega graphics",
                               "radeon graphics", "basic display", "basic render"];

        foreach (string name in names)
        {
            string n = name.ToLowerInvariant();
            if (discrete.Any(n.Contains)) return true;
        }
        // An unrecognised name already returns true conservatively, irrespective of VRAM size.
        return !names.All(name => integrated.Any(name.ToLowerInvariant().Contains));
    }

    // ── 儲存 ────────────────────────────────────────────────────────────────

    private static void Storage(MainViewModel vm, UpgradeFacts f, SensorService? live, SensorFrame? frame)
    {
        var disks = vm.PhysicalDisks;
        f.DiskCount = disks.Count;
        f.HddCount = disks.Count(d => d.Kind == DiskKind.Hdd);
        var c = vm.Volumes.Volumes.FirstOrDefault(v => v.Name.StartsWith('C'));

        // 系統碟位置用 WMI 關聯查（邏輯磁碟 → 分割區 → 實體磁碟）；查不到才退成「只有唯一一顆
        // 放得進 C:」的容量比對。兩者都不可用就誠實地「不知道」，不再用「磁碟 0 就是系統碟」
        // 這條慣例——它讓一台系統裝在 NVMe、磁碟 0 是機械硬碟的機器被建議「換系統碟」。
        var loc = DiskInfoService.LocateSystemDisk(disks, c?.TotalBytes ?? 0);
        f.SystemDiskKnown = loc is not null;
        f.SystemDiskIsHdd = loc is { Kind: DiskKind.Hdd };
        if (loc is not null)
            f.SystemDiskLabel = $"{Clean($"磁碟 {loc.Index} {loc.Model}")}（{KindZh(loc.Kind)}）"
                              + (loc.Inferred ? "・容量比對推測" : "・分割區關聯查得");

        f.SystemFreePercent = c is { TotalBytes: > 0 } ? 100.0 * c.FreeBytes / c.TotalBytes : -1;

        CollectLiveStorage(live, f, frame);

        var bad = disks.FirstOrDefault(d => d.HealthSeverity >= Severity.Warning);
        if (bad is not null)
        {
            f.DiskHealthWarning = true;
            f.DiskHealthDetail = Clean(bad.HealthDetail).Length > 0
                ? $"{bad.Model}：{bad.HealthDetail}" : bad.Model;
        }
    }

    internal static void CollectLiveStorage(SensorService? live, UpgradeFacts facts, SensorFrame? frame = null)
    {
        frame ??= live?.CurrentSensorFrame;
        facts.WorstDiskLife = live?.CaptureStorageLifeSnapshot(frame).RemainingPercent;
        facts.MaxDiskTempC = live?.CaptureAuxiliaryTemperatureSnapshot(frame).DriveC;
    }

    private static string KindZh(DiskKind kind) => kind switch
    {
        DiskKind.NvmeSsd => "NVMe SSD",
        DiskKind.SataSsd => "SATA SSD",
        DiskKind.Hdd => "機械硬碟",
        _ => "介面未判定",
    };

    // ── 平台 ────────────────────────────────────────────────────────────────

    private static void Platform(MainViewModel vm, UpgradeFacts f)
    {
        f.PowerPlan = Clean(vm.Profiles.PowerPlanText);
        // 有電池即視為筆電；讀不到電池資訊時維持 false（建議文字會用桌機版說法）
        try { f.IsLaptop = new BatteryService().Read().Present; } catch { }
    }

    // ── 長期樣本 ────────────────────────────────────────────────────────────

    private static void History(MainViewModel vm, UpgradeFacts f)
    {
        f.ThrottleSeen = vm.Events.All.Any(e => e.Kind == EventKind.Throttle);

        var to = DateTime.UtcNow;
        var series = vm.History.Query(to.AddHours(-WindowHours), to);
        if (series.Count == 0) return;

        // 分鐘級取樣：一點約一分鐘；秒級：一點約一秒（<60 筆秒級＝不滿一分鐘，算 1 而非 0）
        f.HistoryMinutes = series.SecondLevel ? Math.Max(series.Count / 60, 1) : series.Count;

        f.CpuLoadP95 = P95(series, HistoryMetrics.CpuLoad);
        f.CpuTempP95 = P95(series, HistoryMetrics.CpuTemp);
        f.CpuTempMax = Max(series, HistoryMetrics.CpuTemp);
        f.MemLoadP95 = P95(series, HistoryMetrics.MemLoad);
        f.GpuLoadP95 = P95(series, HistoryMetrics.GpuLoad);
        f.GpuTempP95 = P95(series, HistoryMetrics.GpuTemp);
    }

    // 這台機器沒有該項讀值時（HasData 為 false），一律回傳 null 而非 0，避免被當成「真的很低」
    private static double? P95(HistorySeries s, int metric)
        => s.HasData(metric) ? s.Summarize(metric).P95 : null;

    private static double? Max(HistorySeries s, int metric)
        => s.HasData(metric) ? s.Summarize(metric).Max : null;
}

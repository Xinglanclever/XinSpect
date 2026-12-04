using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using LibreHardwareMonitor.Hardware;

namespace XinSpect;

/// <summary>走訪 LHM 硬體樹並更新每個節點的感測器數值。</summary>
internal sealed class UpdateVisitor(Action<IHardware, SensorAcquisition>? updated = null,
    Func<long>? timestamp = null) : IVisitor
{
    private readonly Func<long> _timestamp = timestamp ?? Stopwatch.GetTimestamp;
    public void VisitComputer(IComputer computer) => computer.Traverse(this);
    public void VisitHardware(IHardware hardware)
    {
        long started = _timestamp();
        hardware.Update();
        updated?.Invoke(hardware, new SensorAcquisition(started, _timestamp()));
        foreach (var sub in hardware.SubHardware) sub.Accept(this);
    }
    public void VisitSensor(ISensor sensor) { }
    public void VisitParameter(IParameter parameter) { }
}

/// <summary>
/// 以 LibreHardwareMonitorLib 讀取即時感測器（溫度 / 負載 / 頻率 / 電壓 / 風扇 / 電力）。
/// 初始化時快取感測器參考，之後每次 Refresh() 就地更新繫結物件，避免重建集合造成閃爍。
/// </summary>
public sealed partial class SensorService : ObservableObject, IDisposable
{
    private readonly IComputer _computer;
    private readonly Action _closeComputer;
    private readonly Func<long> _timestamp;
    private readonly UpdateVisitor _visitor;
    private readonly List<(ISensor s, SensorRow row)> _sensorRows = new();

    // Poll() 於背景執行緒走訪硬體樹，Dispose() 於 UI 執行緒關閉 LHM；關閉視窗時兩者可能並行，
    // 以此鎖與旗標序列化，避免關閉瞬間背景 Poll 存取已 Close 的原生控制代碼而崩潰。
    private readonly object _pollLock = new();
    private volatile bool _disposed;
    private IReadOnlyList<CoreTemperatureSample> _coreTemperatureSamples = Array.Empty<CoreTemperatureSample>();

    private sealed class CoreBind { public int Index, LoadCandidates; public ISensor? Clk, Load, Temp; public CoreRow Row = null!; }
    private sealed class GpuBind { public ISensor? Temp, HotSpot, VramTemp, Load, CoreClk, MemClk, Fan, FanRpm, Power, VramUsed, VramTotal; public GpuRow Row = null!; }
    private sealed class StorageBind { public ISensor? Temp, Life, Used, Activity; public bool LifeConsumed; public StorageRow Row = null!; }

    private readonly List<CoreBind> _cores = new();
    private readonly List<GpuBind> _gpuBinds = new();
    private readonly List<StorageBind> _diskBinds = new();

    private ISensor? _cpuLoad, _cpuPkgTemp, _cpuPower, _cpuVolt, _cpuBus;
    private ISensor? _vrmTemp;   // 主機板 VRM / MOS 溫度（超頻模組用；LHM 於 SuperIO 子硬體曝露）
    private readonly List<ISensor> _coreTempFallback = new();
    private ISensor? _memLoad, _memUsed, _memAvail;

    public ObservableCollection<CoreRow> CpuCores { get; } = new();
    public ObservableCollection<GpuRow> Gpus { get; } = new();
    public ObservableCollection<StorageRow> Drives { get; } = new();
    public ObservableCollection<SensorRow> AllSensors { get; } = new();

    public string CpuName { get; private set; } = "—";

    internal bool HasComparableIntelCoreOrder
    {
        get
        {
            lock (_pollLock)
            {
                if (_disposed) return false;
                var cpus = _computer.Hardware.Where(hw => hw.HardwareType == HardwareType.Cpu).ToArray();
                return cpus.Length == 1
                    && cpus[0].Identifier.ToString().StartsWith("/intelcpu/", StringComparison.Ordinal)
                    && !cpus[0].Sensors.Any(s => s.Name.StartsWith("P-Core #", StringComparison.Ordinal)
                        || s.Name.StartsWith("E-Core #", StringComparison.Ordinal));
            }
        }
    }

    public IReadOnlyList<CoreTemperatureSample> CaptureCoreTemperatureSamples()
    {
        lock (_pollLock)
        {
            return _disposed ? Array.Empty<CoreTemperatureSample>() : _coreTemperatureSamples.ToArray();
        }
    }

    private void CaptureUpdatedCpu(IHardware hardware, SensorAcquisition acquisition)
    {
        if (hardware.HardwareType != HardwareType.Cpu || !HasComparableIntelCoreOrder) return;
        DateTimeOffset capturedAt = DateTimeOffset.UtcNow;
        var samples = hardware.Sensors
            .Where(sensor => sensor.SensorType == SensorType.Temperature)
            .Select(sensor => SensorCrossCheckService.LhmCoreIndex(sensor.Name) is int index
                && index >= 0 && Val(sensor) is double value
                ? new CoreTemperatureSample("LHM", hardware.Name, index, value, capturedAt, acquisition) : null)
            .Where(sample => sample is not null).Select(sample => sample!).ToArray();
        var captured = new SensorAcquisition(acquisition.StartedTimestamp, _timestamp());
        _coreTemperatureSamples = samples.Select(sample => sample with { Acquisition = captured }).ToArray();
    }

    public SensorService() : this(cpuOnly: false) { }

    internal SensorService(bool cpuOnly) : this(new Computer
    {
        IsCpuEnabled = true,
        IsGpuEnabled = !cpuOnly,
        IsMemoryEnabled = !cpuOnly,
        IsMotherboardEnabled = !cpuOnly,
        IsStorageEnabled = !cpuOnly,
        IsControllerEnabled = !cpuOnly,
    }) { }

    private SensorService(Computer computer) : this(computer, computer.Open, computer.Close) { }

    internal SensorService(IComputer computer, Action open, Action close, Func<long>? timestamp = null)
    {
        _computer = computer;
        _closeComputer = close;
        _timestamp = timestamp ?? Stopwatch.GetTimestamp;
        _visitor = new UpdateVisitor(CaptureUpdatedCpu, _timestamp);
        try
        {
            open();
            Poll();
            BuildCache();
            Publish();
        }
        catch
        {
            _closeComputer();
            throw;
        }
    }

    // ---- 初始化快取 -------------------------------------------------------

    private void BuildCache()
    {
        foreach (var hw in _computer.Hardware)
        {
            EnumerateSensors(hw, hw.Name);

            switch (hw.HardwareType)
            {
                case HardwareType.Cpu:
                    _cpuDeviceCount++;
                    CpuName = hw.Name;
                    BuildCpu(hw);
                    break;
                case HardwareType.Memory:
                    _memoryDeviceCount++;
                    // 需精確比對：LHM 的實體記憶體名為「Memory」「Memory Used/Available」，
                    // 另有「Virtual Memory…」（認可負載/交換）。用 Contains 會誤中虛擬記憶體，故改用完全比對。
                    _memLoad = Exact(hw, SensorType.Load, "Memory");
                    _memUsed = Exact(hw, SensorType.Data, "Memory Used");
                    _memAvail = Exact(hw, SensorType.Data, "Memory Available");
                    break;
                case HardwareType.GpuNvidia:
                case HardwareType.GpuAmd:
                case HardwareType.GpuIntel:
                    BuildGpu(hw);
                    break;
                case HardwareType.Storage:
                    BuildStorage(hw);
                    break;
                case HardwareType.Motherboard:
                    _motherboardDeviceCount++;
                    // VRM/MOS 溫度多半位於主機板底下的 SuperIO 子硬體，需向下搜尋
                    _vrmTemp = FirstDeep(hw, SensorType.Temperature, "VRM", "VR MOS", "MOS", "VCORE MOS", "CPU VRM");
                    break;
            }
        }

        // 感測器分頁：把列舉到的所有感測列一次性加入繫結集合（之後每秒就地更新其數值）
        foreach (var (_, row) in _sensorRows)
            AllSensors.Add(row);

        // 系統風扇控制：列舉主機板／SuperIO 上可由軟體寫入的風扇（顯示卡風扇由顯示卡超頻頁以 NVML 控制）
        CollectFanControls();
        RebuildSensorObservations();
    }

    private void BuildCpu(IHardware hw)
    {
        _cpuLoad = First(hw, SensorType.Load, "CPU Total") ?? First(hw, SensorType.Load, "Total");
        _cpuPkgTemp = First(hw, SensorType.Temperature, "CPU Package", "Package", "Core (Tctl/Tdie)", "Core Max", "Core Average");
        _cpuPower = First(hw, SensorType.Power, "CPU Package", "Package");
        _cpuVolt = First(hw, SensorType.Voltage, "CPU Core", "Vcore", "Core");
        _cpuBus = First(hw, SensorType.Clock, "Bus Speed");

        var byIndex = new SortedDictionary<int, CoreBind>();
        CoreBind Bind(int i)
        {
            if (!byIndex.TryGetValue(i, out var b))
            {
                b = new CoreBind { Index = i, Row = new CoreRow($"核心 #{i}") };
                byIndex[i] = b;
            }
            return b;
        }

        foreach (var s in hw.Sensors)
        {
            int idx = CoreIndex(s.Name);
            if (s.SensorType == SensorType.Temperature && idx < 0)
                _coreTempFallback.Add(s);
            if (idx < 0) continue;
            var b = Bind(idx);
            switch (s.SensorType)
            {
                case SensorType.Clock: b.Clk = s; break;
                case SensorType.Load: b.LoadCandidates++; b.Load ??= s; break;
                case SensorType.Temperature when !s.Name.Contains("TjMax", StringComparison.OrdinalIgnoreCase):
                    b.Temp = s;
                    break;
            }
        }

        foreach (var b in byIndex.Values)
        {
            _cores.Add(b);
            CpuCores.Add(b.Row);
        }
    }

    private void BuildGpu(IHardware hw)
    {
        var b = new GpuBind
        {
            Row = new GpuRow(hw.Name) { VendorText = VendorZh(hw.HardwareType) },
            Temp = First(hw, SensorType.Temperature, "GPU Core", "GPU"),
            HotSpot = First(hw, SensorType.Temperature, "GPU Hot Spot", "Hot Spot", "Junction"),
            VramTemp = First(hw, SensorType.Temperature, "GPU Memory", "Memory Junction", "VRAM"),
            Load = First(hw, SensorType.Load, "GPU Core", "GPU", "D3D 3D"),
            CoreClk = First(hw, SensorType.Clock, "GPU Core"),
            MemClk = First(hw, SensorType.Clock, "GPU Memory"),
            FanRpm = First(hw, SensorType.Fan, "GPU", "Fan"),
            Fan = First(hw, SensorType.Control, "GPU Fan", "Fan"),
            Power = First(hw, SensorType.Power, "GPU Package", "GPU Power", "GPU"),
            VramUsed = First(hw, SensorType.SmallData, "GPU Memory Used", "D3D Dedicated Memory Used"),
            VramTotal = First(hw, SensorType.SmallData, "GPU Memory Total"),
        };
        _gpuBinds.Add(b);
        Gpus.Add(b.Row);
    }

    private void BuildStorage(IHardware hw)
    {
        // NVMe 於 LHM 曝露「Percentage Used」（已耗損%，0＝全新）；SATA SSD 曝露「Remaining Life」（剩餘%）。
        // 兩者語意相反，先記錄本磁碟採用的是哪一種，Publish 時據此換算為統一的「剩餘壽命%」。
        var life = First(hw, SensorType.Level, "Remaining Life", "Percentage Used", "Life");
        var b = new StorageBind
        {
            Row = new StorageRow(hw.Name)
            {
                TypeText = "儲存裝置",
                CapacityText = "—",
            },
            Temp = First(hw, SensorType.Temperature, "Temperature", "Drive"),
            Life = life,
            LifeConsumed = life is not null && life.Name.Contains("Percentage Used", StringComparison.OrdinalIgnoreCase),
            Used = First(hw, SensorType.Load, "Used Space", "Used"),
            // 磁碟活動時間％（LHM 對多數 SSD/NVMe/HDD 曝露「Total Activity」）
            Activity = First(hw, SensorType.Load, "Total Activity", "Activity"),
        };
        _diskBinds.Add(b);
        Drives.Add(b.Row);
    }

    private void EnumerateSensors(IHardware hw, string group)
    {
        foreach (var s in hw.Sensors.OrderBy(x => x.SensorType).ThenBy(x => x.Name))
            _sensorRows.Add((s, CreateSensorRow(hw, s, group)));
        foreach (var sub in hw.SubHardware)
            EnumerateSensors(sub, $"{group} / {sub.Name}");
    }

    // ---- 每秒更新 ---------------------------------------------------------

    /// <summary>
    /// 是否已切換到「感測器」總表分頁。整表逐列 ToString 格式化是每秒最重的一段工作，
    /// 未顯示時略過（由 MainWindow 於切頁時設定）。
    /// </summary>
    public bool DetailedSensorsVisible { get; set; }

    /// <summary>
    /// 重工（可於背景執行緒呼叫）：走訪整棵 LHM 硬體樹，更新所有節點的原始感測值。
    /// 此為造成 UI 卡頓的主因，務必在背景執行緒執行。
    /// </summary>
    public void Poll()
    {
        lock (_pollLock)
        {
            if (_disposed) return;   // 已釋放後遲到的背景 Poll 直接略過
            long pollStarted = _timestamp();
            _coreTemperatureSamples = Array.Empty<CoreTemperatureSample>();
            try
            {
                _computer.Accept(_visitor);
                CaptureMemoryControllerPoll(DateTimeOffset.UtcNow);
                CaptureSensorPoll(true, startedTimestamp: pollStarted);
            }
            catch (Exception ex)
            {
                _coreTemperatureSamples = Array.Empty<CoreTemperatureSample>();
                InvalidateMemoryControllerPoll();
                CaptureSensorPoll(false, "本拍 provider 輪詢失敗：" + ex.GetType().Name, pollStarted);
                throw;
            }
        }
    }

    /// <summary>
    /// 輕工（須於 UI 執行緒呼叫）：讀取 Poll() 已更新的數值、格式化並就地寫入繫結物件，
    /// 最後觸發總覽用純量的變更通知。
    /// </summary>
    public void Publish()
    {
        PublishSensorObservations();

        foreach (var b in _cores)
        {
            b.Row.ClockMHz = Val(b.Clk) ?? 0;
            b.Row.LoadPercent = Val(b.Load) ?? 0;
            b.Row.TempC = Val(b.Temp);
        }

        foreach (var b in _gpuBinds)
        {
            b.Row.TempC = Val(b.Temp);
            b.Row.HotSpotC = Val(b.HotSpot);
            b.Row.VramTempC = Val(b.VramTemp);
            b.Row.LoadPercent = Val(b.Load) ?? 0;
            b.Row.CoreClockMHz = Val(b.CoreClk) ?? 0;
            b.Row.MemClockMHz = Val(b.MemClk) ?? 0;
            b.Row.FanPercent = Val(b.Fan) ?? 0;
            b.Row.PowerW = Val(b.Power) ?? 0;
            b.Row.VramUsedMB = Val(b.VramUsed) ?? 0;
            b.Row.VramTotalMB = Val(b.VramTotal) ?? 0;
        }

        // 系統風扇：即時輸出%與轉速（僅「系統風扇控制」分頁可見時才更新，省去無謂開銷）
        if (FanControlsVisible) TickFans();

        foreach (var b in _diskBinds)
        {
            b.Row.TempC = Val(b.Temp);
            var life = Val(b.Life);
            // 「已耗損%」換算為「剩餘壽命%」；「Remaining Life」則直接採用。
            b.Row.RemainingLife = life is double lv ? (b.LifeConsumed ? Math.Clamp(100 - lv, 0, 100) : lv) : null;
            b.Row.UsedPercent = Val(b.Used);
            double act = Val(b.Activity) ?? 0;
            b.Row.ActivityPercent = act;
            b.Row.ActivityHist.Push(act);          // 每秒累積活動時間走勢（未顯示時圖層不重繪）
        }

        OnPropertyChanged(nameof(CpuPackagePowerSensorW));
        OnPropertyChanged(nameof(CpuPackagePowerSensorText));
        OnPropertyChanged(nameof(CpuPowerText));
        OnPropertyChanged(nameof(CpuPowerStateText));
        OnPropertyChanged(nameof(CpuVoltText));
        OnPropertyChanged(nameof(CpuVoltage));
        OnPropertyChanged(nameof(CpuPowerW));
        OnPropertyChanged(nameof(VrmTempC));
        OnPropertyChanged(nameof(HasGpu));
        OnPropertyChanged(nameof(PrimaryGpu));
        OnPropertyChanged(nameof(GpuLoadText));
        OnPropertyChanged(nameof(GpuTempText));
    }

    /// <summary>同步全刷（Poll + Publish）；供建構時初始化與相容呼叫使用。</summary>
    public void Refresh() { Poll(); Publish(); }

    /// <summary>
    /// 以 WMI 實體磁碟資訊補上容量與類型（LHM 不提供），並填入 HDD 的 S.M.A.R.T. 磁區健康。
    /// 依型號比對 LHM 磁碟列與實體磁碟；重複型號依序配對（配對後即從候選移除）。
    /// 須於 UI 執行緒呼叫（會觸發繫結變更通知）。
    /// </summary>
    public void ApplyDiskInfo(IReadOnlyList<PhysicalDiskInfo> disks)
    {
        var pool = disks.ToList();
        var unmatchedLhm = new List<StorageRow>();
        foreach (var row in Drives)
        {
            int idx = FindDiskMatch(pool, row.Name);
            if (idx < 0) { unmatchedLhm.Add(row); continue; }
            var d = pool[idx];
            pool.RemoveAt(idx);

            if (d.SizeBytes > 0) row.CapacityText = d.CapacityText;
            if (!string.IsNullOrEmpty(d.TypeText)) row.TypeText = d.TypeText;
            // 僅 HDD 由 S.M.A.R.T. 磁區狀態決定健康；SSD/NVMe 的健康由剩餘壽命於健康總評衍生
            if (d.Kind == DiskKind.Hdd)
            {
                row.HealthSeverity = d.HealthSeverity;
                row.HealthDetail = d.HealthDetail;
            }
            CopyDeep(d, row);
        }

        // LHM 列舉到但 WMI 沒有的裝置：如果也沒有任何即時感測值，就移除——
        // 可能是 SCSI passthrough 的虛擬影子裝置，留著只會出現一整列「—」讓人困惑。
        foreach (var ghost in unmatchedLhm)
        {
            var bind = _diskBinds.FirstOrDefault(b => ReferenceEquals(b.Row, ghost));
            bool hasAnySensor = bind is not null
                && (bind.Temp is not null || bind.Life is not null || bind.Used is not null || bind.Activity is not null);
            if (!hasAnySensor) { Drives.Remove(ghost); if (bind is not null) _diskBinds.Remove(bind); }
        }

        // 未與 LHM 感測器配對的實體磁碟（例：LHM 未列舉者）仍以無即時值的列補入，
        // 避免「整合」後反而漏顯示——資料一律真實，取不到的即時欄位留白。
        foreach (var d in pool)
        {
            var row = new StorageRow(d.Model)
            {
                TypeText = string.IsNullOrEmpty(d.TypeText) ? "儲存裝置" : d.TypeText,
                CapacityText = d.CapacityText,
            };
            if (d.Kind == DiskKind.Hdd)
            {
                row.HealthSeverity = d.HealthSeverity;
                row.HealthDetail = d.HealthDetail;
            }
            CopyDeep(d, row);
            Drives.Add(row);
        }
    }

    // 將 WMI 深度靜態欄位併入即時列，讓儲存分頁單一區塊即涵蓋摘要與深度資訊。
    private static void CopyDeep(PhysicalDiskInfo d, StorageRow row)
    {
        row.Model = string.IsNullOrEmpty(d.Model) ? "—" : d.Model;
        row.SerialNumber = d.SerialNumber;
        row.Firmware = d.Firmware;
        row.InterfaceType = d.InterfaceType;
        row.BusText = d.BusText;
        row.PartitionsText = d.PartitionsText;
        row.SectorText = d.SectorText;
        row.MediaType = d.MediaType;
        row.CountText = d.CountText;
        row.DiskIndex = d.Index;
    }


    private static int FindDiskMatch(List<PhysicalDiskInfo> pool, string name)
    {
        string n = NormModel(name);
        for (int i = 0; i < pool.Count; i++)
            if (NormModel(pool[i].Model) == n) return i;                 // 完全相同（去空白/大小寫）
        for (int i = 0; i < pool.Count; i++)                            // 互相包含（LHM 名稱有時較長/較短）
        {
            string m = NormModel(pool[i].Model);
            if (m.Length > 3 && (n.Contains(m) || m.Contains(n))) return i;
        }
        return -1;
    }

    private static string NormModel(string s) =>
        new string((s ?? "").ToUpperInvariant().Where(c => !char.IsWhiteSpace(c)).ToArray());

    // ---- 總覽用純量 -------------------------------------------------------

    // Keep numeric compatibility for older workload consumers; UI uses nullable
    // observations and explicit availability instead of interpreting absence as idle.
    public double? CpuLoadValue => CaptureCpuDiagnosticSnapshot().LoadPercent;
    public bool HasCpuLoad => CpuLoadValue.HasValue;
    public double CpuLoad => CpuLoadValue ?? 0;
    public string CpuLoadText => CpuLoadValue is double p ? $"{p:0} %" : "—";
    public Severity CpuLoadSeverity => CpuLoadValue is double p ? Health.Load(p) : Severity.Neutral;

    public double? CpuTemp => CaptureCpuDiagnosticSnapshot().TemperatureC;
    public bool HasCpuTemp => CpuTemp.HasValue;
    public string CpuTempText => CpuTemp is double t ? $"{t:0} °C" : "—";
    public double CpuTempPercent => CpuTemp is double t ? Math.Clamp(t, 0, 100) : 0;
    public Severity CpuTempSeverity => Health.Cpu(CpuTemp);

    public double? CpuClockValue => CaptureCpuDiagnosticSnapshot().ClockMhz;
    public double CpuClock => CpuClockValue ?? 0;
    public string CpuClockText => CpuClockValue is double clock ? $"{clock:0} MHz" : "—";
    /// <summary>Current plausible CPU-package sensor reading from LHM; not gated by RAPL validation and not used for validated analyses.</summary>
    public double? CpuPackagePowerSensorW => Val(_cpuPower);
    public string CpuPackagePowerSensorText => FormatCpuPackagePowerSensorText(CpuPackagePowerSensorW, RaplEnergyGate.Verdict);

    // Keep trust beside the number: a provenance paragraph below it must not make an
    // unverified report look like measured package power. Retain the raw value above
    // for diagnostics, but suppress a counter already known not to respond to load.
    internal static string FormatCpuPackagePowerSensorText(double? reportedPower, RaplGateVerdict verdict) =>
        reportedPower is not double p ? "—" : verdict switch
        {
            RaplGateVerdict.Trusted => $"{p:0.#} W",
            RaplGateVerdict.NotResponding => "—（驗證未通過）",
            _ => $"{p:0.#} W（未驗證）",
        };

    public string CpuPowerText => CpuPowerW is double p and > 0 ? $"{p:0.#} W" : "—";
    public string CpuVoltText => Val(_cpuVolt) is double v and > 0 ? $"{v:0.###} V" : "—";
    public string CpuBusText => Val(_cpuBus) is double b and > 0 ? $"{b:0.#} MHz" : "—";

    // 超頻模組用的數值型讀值（非格式化字串）：取不到回 null，絕不填假值。
    public double? CpuVoltage => Val(_cpuVolt);
    /// <summary>Only reads cached RAPL validation; passive UI/history reads never start a CPU load.</summary>
    public double? CpuPowerW => RaplEnergyGate.ValidatedPower(Val(_cpuPower));

    /// <summary>Reports sensor provenance and cached RAPL validation state without starting a diagnostic.</summary>
    public string CpuPowerStateText
    {
        get
        {
            if (_cpuPower is null)
                return "來源：LibreHardwareMonitor；未提供 CPU Package／Package 功耗感測器，無可用讀值。";

            string source = $"來源：LibreHardwareMonitor「{_cpuPower.Name}」即時感測器";
            if (Val(_cpuPower) is not double reportedPower)
                return $"{source}；目前未回有效讀值。RAPL 狀態：{RaplEnergyGate.StateText}";

            return RaplEnergyGate.Verdict switch
            {
                RaplGateVerdict.Trusted => $"{source}；RAPL 能量計已通過負載響應檢查，非獨立功率計校準。",
                RaplGateVerdict.NotResponding => $"{source}；未採用上報值 {reportedPower:0.#} W：能量計驗證未通過。RAPL 狀態：{RaplEnergyGate.StateText}",
                _ => $"{source}；上報值未驗證，不代表已確認的實際封裝功耗。RAPL 驗證狀態：{RaplEnergyGate.StateText}",
            };
        }
    }
    public double? VrmTempC => Val(_vrmTemp);

    // Numeric legacy APIs retain 0 for absence; presentation and decisions use nullable observations.
    public double? MemLoadValue => CaptureMemorySnapshot().LoadPercent;
    public bool HasMemLoad => MemLoadValue.HasValue;
    public double? MemUsedGBValue => CaptureMemorySnapshot().UsedGb;
    public double? MemAvailGBValue => CaptureMemorySnapshot().AvailableGb;
    public double? MemTotalGBValue => CaptureMemorySnapshot().TotalGb;
    public double MemLoad => MemLoadValue ?? 0;
    public string MemLoadText => MemLoadValue is double p ? $"{p:0} %" : "—";
    public Severity MemLoadSeverity => MemLoadValue is double p ? Health.Load(p) : Severity.Neutral;
    public double MemUsedGB => MemUsedGBValue ?? 0;
    public double MemAvailGB => MemAvailGBValue ?? 0;
    public double MemTotalGB => MemTotalGBValue ?? 0;
    public string MemUsageText
    {
        get
        {
            var memory = CaptureMemorySnapshot();
            return memory.UsedGb is double used && memory.TotalGb is double total
                ? $"{used:0.0} / {total:0.0} GB" : "—";
        }
    }

    public bool HasGpu => _gpuBinds.Count > 0;
    public bool HasDrives => _diskBinds.Count > 0;
    public GpuRow? PrimaryGpu => Gpus.Count > 0 ? Gpus[0] : null;
    public string GpuLoadText => PrimaryGpu?.LoadText ?? "—";
    public string GpuTempText => PrimaryGpu?.TempText ?? "—";

    // ---- 靜態工具 ---------------------------------------------------------

    /// <summary>
    /// 取單一感測器的當前值，並通過 <see cref="SensorSanity"/> 合理性閘門。
    /// 讀不到或值不可能為真（NaN／±∞／哨兵值／離譜跳點）時回 <c>null</c>——絕不代換為 0。
    /// </summary>
    private static double? Val(ISensor? s) => s is null ? null : SensorSanity.Plausible(s.SensorType, s.Value);

    private static int CoreIndex(string name)
    {
        var m = CoreRegex().Match(name);
        // 名稱中的數字可能長到溢出 int（LHM 名稱由硬體字串拼成），故用 TryParse 而非 Parse
        return m.Success && int.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, out int i) ? i : -1;
    }

    private static ISensor? First(IHardware hw, SensorType type, params string[] nameContains)
    {
        var of = hw.Sensors.Where(s => s.SensorType == type).ToList();
        foreach (var want in nameContains)
        {
            var hit = of.FirstOrDefault(s => s.Name.Contains(want, StringComparison.OrdinalIgnoreCase));
            if (hit != null) return hit;
        }
        return nameContains.Length == 0 ? of.FirstOrDefault() : null;
    }

    /// <summary>以感測器名稱完全比對取值（避免 Contains 誤中同前綴的相似感測器，如 Virtual Memory）。</summary>
    private static ISensor? Exact(IHardware hw, SensorType type, string name)
        => hw.Sensors.FirstOrDefault(s => s.SensorType == type &&
               s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>如 <see cref="First"/>，但會遞迴向下搜尋子硬體（VRM 溫度常在 SuperIO 子節點）。</summary>
    private static ISensor? FirstDeep(IHardware hw, SensorType type, params string[] nameContains)
    {
        var hit = First(hw, type, nameContains);
        if (hit != null) return hit;
        foreach (var sub in hw.SubHardware)
        {
            hit = FirstDeep(sub, type, nameContains);
            if (hit != null) return hit;
        }
        return null;
    }

    // 感測器總表的單格文字。與 Val() 走同一道合理性閘門：哨兵值與雜訊一律顯示「—」，
    // 不讓總表變成唯一會出現假數字的地方（LHM 累積的 Min/Max 尤其容易留著哨兵值）。
    private static string Fmt(float? value, SensorType type)
    {
        if (SensorSanity.Plausible(type, value) is not double v) return "—";
        return type switch
        {
            SensorType.Temperature => $"{v:0.0} °C",
            SensorType.Load or SensorType.Control or SensorType.Level => $"{v:0.0} %",
            SensorType.Clock => $"{v:0.0} MHz",
            SensorType.Voltage => $"{v:0.000} V",
            SensorType.Power => $"{v:0.0} W",
            SensorType.Fan => $"{v:0} RPM",
            SensorType.Current => $"{v:0.000} A",
            SensorType.Data => $"{v:0.00} GB",
            SensorType.SmallData => $"{v:0} MB",
            SensorType.Throughput => v > 1_048_576 ? $"{v / 1_048_576:0.0} MB/s" : $"{v / 1024:0.0} KB/s",
            SensorType.Frequency => $"{v:0.0} Hz",
            _ => v.ToString("0.##", CultureInfo.InvariantCulture),
        };
    }

    private static string UnitOf(SensorType t) => t switch
    {
        SensorType.Temperature => "°C",
        SensorType.Load or SensorType.Control or SensorType.Level => "%",
        SensorType.Clock => "MHz",
        SensorType.Voltage => "V",
        SensorType.Power => "W",
        SensorType.Fan => "RPM",
        SensorType.Data => "GB",
        SensorType.SmallData => "MB",
        SensorType.Current => "A",
        SensorType.Throughput => "B/s",
        SensorType.Frequency => "Hz",
        _ => "",
    };

    private static string TypeZh(SensorType t) => t switch
    {
        SensorType.Temperature => "溫度",
        SensorType.Load => "負載",
        SensorType.Clock => "頻率",
        SensorType.Voltage => "電壓",
        SensorType.Power => "功耗",
        SensorType.Fan => "風扇",
        SensorType.Control => "風扇控制",
        SensorType.Level => "水位",
        SensorType.Current => "電流",
        SensorType.Data => "資料",
        SensorType.SmallData => "資料",
        SensorType.Throughput => "傳輸率",
        SensorType.Frequency => "頻率",
        _ => t.ToString(),
    };

    private static string VendorZh(HardwareType t) => t switch
    {
        HardwareType.GpuNvidia => "NVIDIA",
        HardwareType.GpuAmd => "AMD",
        HardwareType.GpuIntel => "Intel",
        _ => "—",
    };

    [GeneratedRegex(@"#(\d+)")]
    private static partial Regex CoreRegex();

    public void Dispose()
    {
        lock (_pollLock)   // 等待任何在途的背景 Poll 結束後再關閉，杜絕關閉瞬間的競態
        {
            if (_disposed) return;
            _disposed = true;
            InvalidateMemoryControllerPoll();
            CaptureSensorPoll(false, "感測器服務已關閉；最後觀測不可當成新讀值。");
            Volatile.Write(ref _currentSensorFrame, _pendingSensorFrame);
            // 關閉硬體前，先把所有被手動接管的系統風扇交回 BIOS／自動控制，避免風扇卡在固定轉速
            try { RestoreAllFansToAuto(); } catch { }
            try { _closeComputer(); } catch { }
        }
    }
}

namespace XinSpect;

/// <summary>溫度 / 負載的健康分級，對應 dataviz 的 status 配色（good/warning/serious/critical）。</summary>
public enum Severity { Neutral, Good, Warning, Serious, Critical }

/// <summary>系統 / 主機板 / BIOS 靜態資訊（開機時由 WMI 讀取一次）。</summary>
public sealed class SystemSummary
{
    public string OsName { get; set; } = "—";
    public string OsVersion { get; set; } = "—";
    public string OsArch { get; set; } = "—";
    public string HostName { get; set; } = "—";
    public string UserName { get; set; } = "—";
    public string InstallDate { get; set; } = "—";
    public string BootTime { get; set; } = "—";
    public string Uptime { get; set; } = "—";
    public string SystemManufacturer { get; set; } = "—";
    public string SystemModel { get; set; } = "—";
    public string BoardVendor { get; set; } = "—";
    public string BoardModel { get; set; } = "—";
    public string BoardVersion { get; set; } = "—";
    public string BoardSerial { get; set; } = "—";
    public string BiosVendor { get; set; } = "—";
    public string BiosVersion { get; set; } = "—";
    public string BiosDate { get; set; } = "—";
    public string SystemSku { get; set; } = "—";
    public string SystemUuid { get; set; } = "—";
    public string SystemType { get; set; } = "—";      // 例：x64-based PC
    public int LogicalProcessors { get; set; }         // ComputerSystem 邏輯處理器數

    public Brand BoardBrand => Brands.Resolve(BoardVendor, BoardModel);
}

/// <summary>處理器靜態規格（WMI）。即時數值放在 SensorService。</summary>
public sealed class CpuStatic
{
    public string Name { get; set; } = "—";
    public string Manufacturer { get; set; } = "—";
    public int Cores { get; set; }
    public int Threads { get; set; }
    public string Socket { get; set; } = "—";
    public double MaxClockMHz { get; set; }
    public string L2Cache { get; set; } = "—";
    public string L3Cache { get; set; } = "—";
    public string ProcessorId { get; set; } = "—";
    public string Description { get; set; } = "—";

    // ── 深度識別（由 WMI Win32_Processor 補入）──────────────────────────────
    public int EnabledCores { get; set; }             // 已啟用實體核心
    public string Family { get; set; } = "—";         // CPUID 家族（由 Description 解析）
    public string ModelNo { get; set; } = "—";        // CPUID 型號
    public string SteppingId { get; set; } = "—";     // CPUID 步進
    public string Revision { get; set; } = "—";       // 處理器修訂
    public int AddressWidth { get; set; }             // 位址寬度（位元）
    public int DataWidth { get; set; }                // 資料寬度（位元）
    public double ExtClockMHz { get; set; }           // 外頻 / 基準匯流排（MHz）
    public double CurrentVoltage { get; set; }        // WMI 回報電壓（V，粗略）
    public string Virtualization { get; set; } = "—"; // 韌體虛擬化 (VT-x/AMD-V) 開關
    public string Slat { get; set; } = "—";           // 二階位址轉譯 (EPT/NPT)
    public string Version { get; set; } = "—";        // 處理器版本字串

    public string AddressWidthText => AddressWidth > 0 ? $"{AddressWidth} 位元" : "—";
    public string DataWidthText => DataWidth > 0 ? $"{DataWidth} 位元" : "—";
    public string ExtClockText => ExtClockMHz > 0 ? $"{ExtClockMHz:0} MHz" : "—";
    public string CurrentVoltageText => CurrentVoltage > 0 ? $"{CurrentVoltage:0.###} V" : "—";
    public string EnabledCoresText => EnabledCores > 0 ? $"{EnabledCores} 核" : "—";

    /// <summary>
    /// 總覽「詳細資訊」那一列用的單行摘要：核心、執行緒、L2、L3。
    /// 缺的那一段直接略過，不留「L2 —」——留白會讓人以為這顆 CPU 沒有 L2。
    /// </summary>
    public string SummaryText
    {
        get
        {
            var parts = new List<string>(4);
            if (Cores > 0) parts.Add($"{Cores} 核心");
            if (Threads > 0) parts.Add($"{Threads} 執行緒");
            if (L2Cache is not ("—" or "")) parts.Add($"L2 {L2Cache}");
            if (L3Cache is not ("—" or "")) parts.Add($"L3 {L3Cache}");
            return parts.Count > 0 ? string.Join("・", parts) : "—";
        }
    }

    public Brand Brand => Brands.Resolve(Manufacturer, Name, Description);
}

/// <summary>CPU 快取/拓撲的一列（由 Win32 GetLogicalProcessorInformationEx 匯總，全為真實系統資料）。</summary>
public sealed class CpuCacheRow
{
    public string Label { get; set; } = "—";    // 例：L1 資料快取
    public string Detail { get; set; } = "—";    // 例：8 × 32 KB ・ 8-way ・ 64 B 行 ・ 每核心獨立
}

/// <summary>CPU 拓撲與快取階層（Win32 原生查詢；不依賴 CPU-Z 報告，永遠可讀）。</summary>
public sealed class CpuTopology
{
    public bool Loaded { get; set; }
    public int PhysicalPackages { get; set; }
    public int PhysicalCores { get; set; }
    public int LogicalProcessors { get; set; }
    public int NumaNodes { get; set; }
    public int ProcessorGroups { get; set; }
    public bool Smt { get; set; }
    public List<CpuCacheRow> Caches { get; } = new();
    public List<string> Features { get; } = new();   // IsProcessorFeaturePresent 回報的平台能力

    public string PackagesText => PhysicalPackages > 0 ? $"{PhysicalPackages} 個" : "—";
    public string CoresText => PhysicalCores > 0 ? $"{PhysicalCores} 核" : "—";
    public string LogicalText => LogicalProcessors > 0 ? $"{LogicalProcessors} 執行緒" : "—";
    public string NumaText => NumaNodes > 0 ? $"{NumaNodes} 個節點" : "—";
    public string GroupsText => ProcessorGroups > 0 ? $"{ProcessorGroups} 組" : "—";
    public string SmtText => PhysicalCores > 0
        ? (Smt ? "啟用（同步多執行緒 / 超執行緒）" : "停用（每核心一執行緒）") : "—";
    public string FeaturesText => Features.Count > 0 ? string.Join("、", Features) : "—";
    public bool HasCaches => Caches.Count > 0;
}

/// <summary>單一記憶體模組（WMI Win32_PhysicalMemory）。</summary>
public sealed class MemoryModuleInfo
{
    public string Slot { get; set; } = "—";
    public string Manufacturer { get; set; } = "—";
    public string PartNumber { get; set; } = "—";
    public double CapacityGB { get; set; }
    // Public names retained for compatibility; WMI raw fields are not measured clocks or SPD profiles.
    public int ConfiguredSpeedMHz { get; set; } // Win32_PhysicalMemory.ConfiguredClockSpeed
    public int RatedSpeedMHz { get; set; }      // Win32_PhysicalMemory.Speed; units not verified
    public string FormFactor { get; set; } = "—";
    public string MemoryType { get; set; } = "—";
    public string Voltage { get; set; } = "—";

    public string CapacityText => $"{CapacityGB:0.#} GB";
    public string SpeedText => (ConfiguredSpeedMHz, RatedSpeedMHz) switch
    {
        (> 0, > 0) => $"WMI 設定 {ConfiguredSpeedMHz} / Speed {RatedSpeedMHz}（原始值，單位未核實）",
        (> 0, _) => $"WMI 設定 {ConfiguredSpeedMHz}（原始值，單位未核實）",
        (_, > 0) => $"WMI Speed {RatedSpeedMHz}（原始值，單位未核實）",
        _ => "—",
    };

    public Brand Brand => Brands.Resolve(Manufacturer, PartNumber);

    /// <summary>總覽「詳細資訊」用的單行摘要：廠商、料號、容量、頻率（缺值的段落略過，不留「・」空位）。</summary>
    public string DisplayText
    {
        get
        {
            var parts = new List<string>(4);
            if (Manufacturer is not ("—" or "")) parts.Add(Manufacturer);
            if (PartNumber is not ("—" or "")) parts.Add(PartNumber);
            if (CapacityGB > 0) parts.Add(CapacityText);
            if (ConfiguredSpeedMHz > 0 || RatedSpeedMHz > 0) parts.Add(SpeedText);
            return parts.Count > 0 ? string.Join("・", parts) : "—";
        }
    }
}

/// <summary>記憶體時序（CPU-Z 報告、SPD 直讀或 WMI 原生來源——來源那一列會寫明是哪一個）。</summary>
public sealed class MemoryTimings : ObservableObject
{
    /// <summary>Keep original current/controller observations separate from resolved configured rates.</summary>
    public MemoryControllerSnapshot Controller { get; set; } = MemoryControllerSnapshot.Empty;

    /// <summary>SPD 的 JEDEC 能力表，不是控制器目前運行時序。</summary>
    public bool IsJedecReference { get; set; }

    // Per-quantity provenance survives priority resolution and snapshot projection.
    public string TimingFactSource { get; set; } = "";
    public FactTrustLevel? TimingFactTrust { get; set; }
    public FactAvailability TimingFactAvailability { get; set; } = FactAvailability.Unknown;
    public string? TimingFactReason { get; set; }
    public string RateFactSource { get; set; } = "";
    public FactTrustLevel? RateFactTrust { get; set; }
    public FactAvailability RateFactAvailability { get; set; } = FactAvailability.Unknown;
    public string? RateFactReason { get; set; }
    public bool RateIsConfigured { get; set; }
    public bool RateIsJedecReference { get; set; }

    private string _status = "尚未讀取";
    public string Status { get => _status; set => SetProperty(ref _status, value); }

    private string _sourceText = "";
    /// <summary>資料來源（例：「CPU-Z 報告」「SPD 直讀（JEDEC）」「Windows 設定速率（WMI）」）。</summary>
    public string SourceText { get => _sourceText; set => SetProperty(ref _sourceText, value); }

    private bool _loaded;
    public bool Loaded { get => _loaded; set => SetProperty(ref _loaded, value); }

    public string MemoryTypeText { get; set; } = "—";
    public string ChannelsText { get; set; } = "—";
    public double DramFrequencyMHz { get; set; }
    public string DataRateText { get; set; } = "—";     // 例：DDR4-3600
    public string CL { get; set; } = "—";
    public string TRCD { get; set; } = "—";
    public string TRP { get; set; } = "—";
    public string TRAS { get; set; } = "—";
    public string TRFC { get; set; } = "—";
    public string CommandRate { get; set; } = "—";
    public string UncoreText { get; set; } = "—";

    // 次要時序與晶片組記憶體概況（CPU-Z Chipset 區塊）
    public string TCCD { get; set; } = "—";
    public string TCCDL { get; set; } = "—";
    public string TCCDWR { get; set; } = "—";
    public string TCCDWRL { get; set; } = "—";
    public string MemorySizeText { get; set; } = "—";
    public string HostBridge { get; set; } = "—";

    public string FrequencyText => DramFrequencyMHz > 0 ? $"{DramFrequencyMHz:0.#} MHz" : "—";
    /// <summary>時序摘要字串，例：16-22-22-38 2T。</summary>
    public string PrimaryTimingsText =>
        Loaded ? (IsJedecReference ? "JEDEC 基準：" : "") + $"{CL}-{TRCD}-{TRP}-{TRAS}" + (CommandRate != "—" ? $"  {CommandRate}" : "") : "—";

    public void RaiseAll()
    {
        OnPropertyChanged(nameof(MemoryTypeText));
        OnPropertyChanged(nameof(ChannelsText));
        OnPropertyChanged(nameof(FrequencyText));
        OnPropertyChanged(nameof(DataRateText));
        OnPropertyChanged(nameof(CL));
        OnPropertyChanged(nameof(TRCD));
        OnPropertyChanged(nameof(TRP));
        OnPropertyChanged(nameof(TRAS));
        OnPropertyChanged(nameof(TRFC));
        OnPropertyChanged(nameof(CommandRate));
        OnPropertyChanged(nameof(UncoreText));
        OnPropertyChanged(nameof(TCCD));
        OnPropertyChanged(nameof(TCCDL));
        OnPropertyChanged(nameof(TCCDWR));
        OnPropertyChanged(nameof(TCCDWRL));
        OnPropertyChanged(nameof(MemorySizeText));
        OnPropertyChanged(nameof(HostBridge));
        OnPropertyChanged(nameof(PrimaryTimingsText));
        OnPropertyChanged(nameof(SourceText));
    }
}

/// <summary>單一 CPU 核心的即時數值列。同時是核心熱區圖的一格（<see cref="ICoreHeatCell"/>）。</summary>
public sealed class CoreRow : ObservableObject, ICoreHeatCell
{
    public CoreRow(string name) => Name = name;
    public string Name { get; }

    private double _clock;
    public double ClockMHz { get => _clock; set { if (SetProperty(ref _clock, value)) OnPropertyChanged(nameof(ClockText)); } }

    private double _load;
    public double LoadPercent { get => _load; set { if (SetProperty(ref _load, value)) OnPropertyChanged(nameof(LoadText)); } }

    private double? _temp;
    public double? TempC { get => _temp; set { if (SetProperty(ref _temp, value)) { OnPropertyChanged(nameof(TempText)); OnPropertyChanged(nameof(TempSeverity)); } } }

    public string ClockText => _clock > 0 ? $"{_clock:0} MHz" : "—";
    public string LoadText => $"{_load:0} %";
    public string TempText => _temp.HasValue ? $"{_temp:0} °C" : "—";
    public Severity TempSeverity => Health.Cpu(_temp);
    // 注意：Name／TempC／LoadPercent 同時是 ICoreHeatCell 的契約（核心熱區圖的格子）與這張列的顯示來源。
    // 要改名就一次改兩個地方，契約測試會擋（Tests/CoreHeatmapTests）。
}

internal readonly record struct GpuRowObservation(double? LoadPercent, double? TemperatureC, double? HotSpotC,
    double? VramTemperatureC, double? CoreClockMhz, double? MemoryClockMhz, double? FanPercent,
    double? PowerW, double? UsedMb, double? TotalMb)
{
    internal string LoadText => LoadPercent is double value ? $"{value:0} %" : "—";
    internal string TempText => TemperatureC is double value ? $"{value:0} °C" : "—";
    internal string HotSpotText => HotSpotC is double value ? $"{value:0} °C" : "—";
    internal string VramTempText => VramTemperatureC is double value ? $"{value:0} °C" : "—";
    internal string CoreClockText => CoreClockMhz is double value ? $"{value:0} MHz" : "—";
    internal string MemClockText => MemoryClockMhz is double value ? $"{value:0} MHz" : "—";
    internal string FanText => FanPercent is double value ? $"{value:0} %" : "—";
    internal string PowerText => PowerW is double value ? $"{value:0.#} W" : "—";
    internal string VramText => UsedMb is double used && TotalMb is double total ? $"{used:0} / {total:0} MB"
        : UsedMb is double knownUsed ? $"{knownUsed:0} MB（總量未知）"
        : TotalMb is double knownTotal ? $"— / {knownTotal:0} MB（已用未知）" : "—";
}

/// <summary>顯示卡即時列。服務綁定列的讀值取自發布觀測；手工建立的列保留相容設定介面。</summary>
public sealed class GpuRow : ObservableObject
{
    public GpuRow(string name) => Name = name;
    public string Name { get; }
    public string VendorText { get; set; } = "—";
    private Func<GpuRowObservation>? _published;
    internal void BindPublished(Func<GpuRowObservation> capture) => _published = capture;
    internal GpuRowObservation CaptureObservation() => _published is not null ? _published()
        : new(_load, _temp, _hotSpot, _vramTemp, _coreClock > 0 ? _coreClock : null,
            _memClock > 0 ? _memClock : null, _fan > 0 ? _fan : null, _power > 0 ? _power : null,
            _vramUsed > 0 || _vramTotal > 0 ? _vramUsed : null, _vramTotal > 0 ? _vramTotal : null);
    public double? LoadValue => CaptureObservation().LoadPercent;
    public bool HasLoad => LoadValue.HasValue;
    internal void NotifyPublishedObservation()
    {
        foreach (string name in new[] { nameof(CoreClockMHz), nameof(MemClockMHz), nameof(LoadPercent),
            nameof(LoadValue), nameof(HasLoad), nameof(TempC), nameof(HotSpotC), nameof(VramTempC),
            nameof(FanPercent), nameof(VramUsedMB), nameof(VramTotalMB), nameof(PowerW),
            nameof(CoreClockText), nameof(MemClockText), nameof(LoadText), nameof(TempText),
            nameof(HotSpotText), nameof(VramTempText), nameof(FanText), nameof(PowerText),
            nameof(VramText), nameof(TempSeverity) }) OnPropertyChanged(name);
    }

    private double _coreClock; public double CoreClockMHz { get => _published is null ? _coreClock : CaptureObservation().CoreClockMhz ?? 0; set { if (SetProperty(ref _coreClock, value)) OnPropertyChanged(nameof(CoreClockText)); } }
    private double _memClock;  public double MemClockMHz  { get => _published is null ? _memClock : CaptureObservation().MemoryClockMhz ?? 0;  set { if (SetProperty(ref _memClock, value)) OnPropertyChanged(nameof(MemClockText)); } }
    private double _load;      public double LoadPercent  { get => _published is null ? _load : CaptureObservation().LoadPercent ?? 0;      set { if (SetProperty(ref _load, value)) { OnPropertyChanged(nameof(LoadText)); OnPropertyChanged(nameof(LoadValue)); OnPropertyChanged(nameof(HasLoad)); } } }
    private double? _temp;     public double? TempC       { get => _published is null ? _temp : CaptureObservation().TemperatureC;      set { if (SetProperty(ref _temp, value)) { OnPropertyChanged(nameof(TempText)); OnPropertyChanged(nameof(TempSeverity)); } } }
    private double? _hotSpot;  public double? HotSpotC    { get => _published is null ? _hotSpot : CaptureObservation().HotSpotC;   set { if (SetProperty(ref _hotSpot, value)) OnPropertyChanged(nameof(HotSpotText)); } }
    private double? _vramTemp; public double? VramTempC   { get => _published is null ? _vramTemp : CaptureObservation().VramTemperatureC;  set { if (SetProperty(ref _vramTemp, value)) OnPropertyChanged(nameof(VramTempText)); } }
    private double _fan;       public double FanPercent   { get => _published is null ? _fan : CaptureObservation().FanPercent ?? 0;       set { if (SetProperty(ref _fan, value)) OnPropertyChanged(nameof(FanText)); } }
    private double _vramUsed;  public double VramUsedMB   { get => _published is null ? _vramUsed : CaptureObservation().UsedMb ?? 0;  set { if (SetProperty(ref _vramUsed, value)) OnPropertyChanged(nameof(VramText)); } }
    private double _vramTotal; public double VramTotalMB  { get => _published is null ? _vramTotal : CaptureObservation().TotalMb ?? 0; set { if (SetProperty(ref _vramTotal, value)) OnPropertyChanged(nameof(VramText)); } }
    private double _power;     public double PowerW       { get => _published is null ? _power : CaptureObservation().PowerW ?? 0;     set { if (SetProperty(ref _power, value)) OnPropertyChanged(nameof(PowerText)); } }

    public string CoreClockText => CaptureObservation().CoreClockText;
    public string MemClockText => CaptureObservation().MemClockText;
    public string LoadText => CaptureObservation().LoadText;
    public string TempText => CaptureObservation().TempText;
    public string HotSpotText => CaptureObservation().HotSpotText;
    public string VramTempText => CaptureObservation().VramTempText;
    public string FanText => CaptureObservation().FanText;
    public string PowerText => CaptureObservation().PowerText;
    public string VramText => CaptureObservation().VramText;
    public Severity TempSeverity => Health.Gpu(CaptureObservation().TemperatureC);
    public Brand Brand => Brands.Resolve(Name, VendorText);
}

/// <summary>儲存裝置即時列。</summary>
public sealed class StorageRow : ObservableObject
{
    public StorageRow(string name) => Name = name;
    public string Name { get; }

    private string _type = "—";
    public string TypeText { get => _type; set => SetProperty(ref _type, value); }

    private string _capacity = "—";
    public string CapacityText { get => _capacity; set => SetProperty(ref _capacity, value); }

    // HDD 由 S.M.A.R.T. 磁區狀態決定健康；SSD/NVMe 維持 Neutral（其健康由剩餘壽命於健康總評衍生）
    private Severity _health = Severity.Neutral;
    public Severity HealthSeverity { get => _health; set { if (SetProperty(ref _health, value)) OnPropertyChanged(nameof(LifeText)); } }
    public string HealthDetail { get; set; } = "";

    private double? _temp;   public double? TempC { get => _temp; set { if (SetProperty(ref _temp, value)) { OnPropertyChanged(nameof(TempText)); OnPropertyChanged(nameof(TempSeverity)); } } }
    private double? _life;   public double? RemainingLife { get => _life; set { if (SetProperty(ref _life, value)) OnPropertyChanged(nameof(LifeText)); } }
    private double? _used;   public double? UsedPercent { get => _used; set { if (SetProperty(ref _used, value)) OnPropertyChanged(nameof(UsedText)); } }

    private double _activity; public double ActivityPercent { get => _activity; set { if (SetProperty(ref _activity, value)) OnPropertyChanged(nameof(ActivityText)); } }
    /// <summary>此磁碟的活動時間（％）近 90 秒走勢，供「磁碟活動」曲線圖使用。</summary>
    public MetricHistory ActivityHist { get; } = new(90, "%", 100);
    public string ActivityText => $"{_activity:0} %";

    public string TempText => _temp.HasValue ? $"{_temp:0} °C" : "—";
    // SSD/NVMe 顯示剩餘壽命%；HDD 無壽命%，改以 S.M.A.R.T. 磁區狀態文字呈現
    public string LifeText => _life.HasValue ? $"{_life:0} %"
        : _health switch { Severity.Warning => "注意", Severity.Serious => "警示", Severity.Critical => "故障風險", Severity.Good => "良好", _ => "—" };
    public string UsedText => _used.HasValue ? $"{_used:0} %" : "—";
    public Severity TempSeverity => Health.Disk(_temp);
    public Brand Brand => Brands.Resolve(Name);

    // ── 深度靜態資訊（由 WMI Win32_DiskDrive 於 ApplyDiskInfo 併入，消除與獨立區塊的重複顯示）──
    public string Model { get; set; } = "—";
    public string SerialNumber { get; set; } = "—";
    public string Firmware { get; set; } = "—";
    public string InterfaceType { get; set; } = "—";
    public string BusText { get; set; } = "—";
    public string PartitionsText { get; set; } = "—";
    public string SectorText { get; set; } = "—";
    public string MediaType { get; set; } = "—";
    public string CountText { get; set; } = "—";

    /// <summary>實體磁碟編號（Win32_DiskDrive.Index），供 S.M.A.R.T. 直讀結果回填時比對。</summary>
    public int DiskIndex { get; set; } = -1;

    private string? _identifySerial;
    /// <summary>
    /// 裝置自己回報的序號（NVMe Identify Controller／ATA IDENTIFY DEVICE）。
    /// 只有使用者在 S.M.A.R.T. 區塊按過「讀取」才會有——進頁不主動對每顆磁碟發 IOCTL，
    /// 因為部分儲存堆疊對協定查詢不回應（見 StorageSmartService 的斷路器）。
    /// </summary>
    public string? IdentifySerial
    {
        get => _identifySerial;
        set
        {
            if (!SetProperty(ref _identifySerial, value)) return;
            OnPropertyChanged(nameof(SerialText));
            OnPropertyChanged(nameof(SerialLabel));
        }
    }

    /// <summary>序號：直讀到裝置回報值就用它，否則退回 WMI 的值。</summary>
    public string SerialText => string.IsNullOrWhiteSpace(_identifySerial) ? SerialNumber : _identifySerial!;

    /// <summary>來源如實標注：WMI 那串是 Windows 重組過的十六進位，跟裝置標籤上印的常常不是同一個東西。</summary>
    public string SerialLabel => string.IsNullOrWhiteSpace(_identifySerial) ? "序號（WMI）" : "序號（裝置直讀）";
    /// <summary>顯示卡片時作為標題的裝置型號（無深度資料時退回感測器名稱）。</summary>
    public string DisplayModel => Model != "—" ? Model : Name;
    public string HealthText => string.IsNullOrEmpty(HealthDetail) ? LifeText : HealthDetail;
}

/// <summary>感測器總表中的一列（對應 LHM 的單一 ISensor）。</summary>
public sealed class SensorRow : ObservableObject
{
    public SensorRow(string group, string name, string typeText, string unit,
        string? id = null, string? deviceId = null, string? deviceName = null)
    {
        Group = group; Name = name; TypeText = typeText; Unit = unit;
        Id = id ?? "session/" + Guid.NewGuid().ToString("N");
        DeviceId = deviceId ?? ""; DeviceName = deviceName ?? group;
    }
    public string Id { get; }
    public string DeviceId { get; }
    public string DeviceName { get; }
    public string Group { get; }
    public string Name { get; }
    public string TypeText { get; }
    public string Unit { get; }

    private bool _selectedForLog;
    public bool IsSelectedForLog { get => _selectedForLog; set => SetProperty(ref _selectedForLog, value); }
    public SensorReading? Reading { get; private set; }
    public double? NumericValue => Reading?.IsUsable == true ? Reading.Value : null;
    public string StateText => Reading is null ? "尚未取得"
        : Reading.Availability switch
        {
            FactAvailability.Present => "可用（來源上報）",
            FactAvailability.Unknown => "未確認",
            FactAvailability.NotApplicable => "不適用",
            FactAvailability.NotSupported => "未支援",
            FactAvailability.InsufficientPrivilege => "權限不足",
            _ => "讀取失敗",
        };
    public string SourceText => Reading?.Source ?? "—";
    public string EvidenceText => Reading is not { } r ? "尚未取得感測器讀值"
        : $"ID：{Id}\n裝置：{DeviceId}\n來源：{r.Source}\n狀態：{r.Availability} / {r.Trust}"
            + $"\n本程式取得（UTC）：{r.ReadAtUtc:O}\n來源更新時間："
            + (r.SourceUpdatedAtUtc?.ToString("O") ?? "未知") + "\n" + r.Reason;

    private string _average = "—";
    public string AverageText { get => _average; set => SetProperty(ref _average, value); }
    private long _sampleCount;
    public long SampleCount { get => _sampleCount; private set => SetProperty(ref _sampleCount, value); }

    internal void ApplyObservation(SensorReading reading, SensorStatistics? statistics)
    {
        Reading = reading;
        string raw = SensorValueText.Format(reading.Value, Unit);
        ValueText = reading.IsUsable ? raw : reading.Value.HasValue ? raw + "（未確認）" : "—";
        MinText = SensorValueText.Format(statistics?.Minimum, Unit);
        MaxText = SensorValueText.Format(statistics?.Maximum, Unit);
        AverageText = SensorValueText.Format(statistics?.Average, Unit);
        SampleCount = statistics?.Count ?? 0;
        OnPropertyChanged(nameof(Reading)); OnPropertyChanged(nameof(NumericValue));
        OnPropertyChanged(nameof(StateText)); OnPropertyChanged(nameof(SourceText)); OnPropertyChanged(nameof(EvidenceText));
    }

    private string _value = "—";
    public string ValueText { get => _value; set => SetProperty(ref _value, value); }

    private string _min = "—";
    public string MinText { get => _min; set => SetProperty(ref _min, value); }

    private string _max = "—";
    public string MaxText { get => _max; set => SetProperty(ref _max, value); }
}

/// <summary>溫度分級門檻（集中管理，供 gauge 與資料列共用）。</summary>
public static class Health
{
    public static Severity Cpu(double? t) => Classify(t, 80, 90, 100);
    public static Severity Gpu(double? t) => Classify(t, 60, 75, 87);
    public static Severity Disk(double? t) => Classify(t, 45, 55, 65);

    public static Severity Load(double p)
        => p >= 95 ? Severity.Critical : p >= 80 ? Severity.Serious : p >= 50 ? Severity.Warning : Severity.Good;

    /// <summary>磁碟已用空間分級（較負載寬鬆：日常高占用屬正常）。</summary>
    public static Severity Space(double pct)
        => pct >= 95 ? Severity.Critical : pct >= 85 ? Severity.Serious : pct >= 70 ? Severity.Warning : Severity.Good;

    private static Severity Classify(double? v, double warn, double serious, double crit)
    {
        if (!v.HasValue) return Severity.Neutral;
        double t = v.Value;
        if (t >= crit) return Severity.Critical;
        if (t >= serious) return Severity.Serious;
        if (t >= warn) return Severity.Warning;
        return Severity.Good;
    }
}

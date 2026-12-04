using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;

namespace XinSpect;

/// <summary>
/// 主檢視模型：整個應用程式的資料繫結門面。
/// </summary>
/// <remarks>
/// 2.0 把原先塞在本類別裡的三大段行為拆了出去，只留下繫結表面與少量門面方法：
/// <list type="bullet">
/// <item><see cref="StartupSequence"/>：開機分階段偵測與載入（WMI／感測器／磁碟／色域／超頻引擎／深度規格）。</item>
/// <item><see cref="MetricsPump"/>：每秒的感測輪詢、走勢推入、記錄與警示。</item>
/// <item><see cref="AiSnapshotBuilder"/>：交給 AI 的硬體＋即時數據文字快照。</item>
/// </list>
/// 各屬性 setter 放寬為 internal 即為此拆分服務；對外（XAML 繫結）的路徑與名稱完全未變。
/// </remarks>
public sealed class MainViewModel : ObservableObject
{
    private MetricsPump? _pump;
    private readonly SemaphoreSlim _reinitializeGate = new(1, 1);
    private bool _isReinitializing;

    /// <summary>全機重新擷取期間設為 true，供各頁共用停用狀態。</summary>
    public bool IsReinitializing
    {
        get => _isReinitializing;
        private set
        {
            if (SetProperty(ref _isReinitializing, value)) OnPropertyChanged(nameof(CanReinitialize));
        }
    }

    public bool CanReinitialize => !IsReinitializing;

    private SensorService? _live;
    public SensorService? Live
    {
        get => _live;
        internal set
        {
            if (ReferenceEquals(_live, value)) return;
            if (_live is not null)
                foreach (var row in _live.AllSensors) row.PropertyChanged -= SensorSelectionChanged;
            if (!SetProperty(ref _live, value)) return;
            if (value is null) return;
            SetSensorLogSelection(Settings.SensorLogSelection);
            foreach (var row in value.AllSensors) row.PropertyChanged += SensorSelectionChanged;
        }
    }
    private bool _restoringSensorSelection;
    private void SensorSelectionChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (!_restoringSensorSelection && args.PropertyName == nameof(SensorRow.IsSelectedForLog) && Live is { } live)
            Settings.SetSensorLogSelection(live.AllSensors.Where(r => r.IsSelectedForLog).Select(r => r.Id));
    }
    public void SetSensorLogSelection(IEnumerable<string> ids)
    {
        var selected = ids.ToHashSet(StringComparer.Ordinal);
        _restoringSensorSelection = true;
        try
        {
            if (Live is { } live)
                foreach (var row in live.AllSensors) row.IsSelectedForLog = selected.Contains(row.Id);
        }
        finally { _restoringSensorSelection = false; }
        Settings.SetSensorLogSelection(selected);
    }

    private NetworkService? _net;
    public NetworkService? Net { get => _net; internal set => SetProperty(ref _net, value); }

    private SystemSummary _system = new();
    public SystemSummary System { get => _system; internal set => SetProperty(ref _system, value); }

    private CpuStatic _cpu = new();
    public CpuStatic Cpu { get => _cpu; internal set => SetProperty(ref _cpu, value); }

    private string? _uarchText;

    /// <summary>
    /// 處理器頁「微架構」那一行：Golden Cove、Zen 4、Cypress Cove……（大小核會寫成「P 核 ＋ E 核」）。
    /// 首次讀取時向 CPUID 問一次就快取——簽章與廠商字串在一台機器上不會變，不必每幀重問。
    /// 問不到就照實寫「未收錄／CPUID 不可用」，不挑一個最像的填。
    /// </summary>
    public string UarchText => _uarchText ??= CpuGeneration.ReadSignature() is { } sig
        ? (CpuFirmwareFactsService.UarchShortText(sig, CpuUarchTable.ReadVendor()) ?? "對照表未收錄——不猜")
        : "CPUID 不可用（非 x86 環境）";

    private CpuTopology _cpuTopology = new();
    public CpuTopology CpuTopology { get => _cpuTopology; internal set => SetProperty(ref _cpuTopology, value); }

    public ObservableCollection<MemoryModuleInfo> Modules { get; } = new();

    /// <summary>磁碟區容量（甜甜圈圖 / 健康總評用）。開機即建立，之後每數秒更新已用量。</summary>
    public VolumeService Volumes { get; } = new();

    /// <summary>健康總評：每秒由即時感測值 + 磁碟容量彙整為狀態燈與綜合分數。</summary>
    public HealthReport Health { get; } = new();

    private UpgradeReport _upgrade = new();
    /// <summary>
    /// 升級建議：由本機讀值推出的瓶頸判定與依優先度排序的建議清單。
    /// </summary>
    /// <remarks>
    /// 不隨每秒心跳重算——它的輸入包含歷史統計，秒級更新只會讓文字跳動而不會更準；
    /// 改由健康總評頁進入時與使用者按「重新分析」時各算一次（<see cref="RefreshUpgrade"/>）。
    /// 初始值是一份空分析：在硬體偵測完成前它會誠實說「資料不足」，而不是先給一個猜出來的結論。
    /// </remarks>
    public UpgradeReport Upgrade { get => _upgrade; private set => SetProperty(ref _upgrade, value); }

    /// <summary>依當下讀值重算升級建議。失敗時保留上一份結果，不清成空白。</summary>
    public void RefreshUpgrade()
    {
        try { Upgrade = UpgradeAdvisor.Analyze(UpgradeFactsCollector.Collect(this)); }
        catch { /* 取值失敗就沿用上一份分析 */ }
    }

    private BottleneckReport _bottleneck = new();
    /// <summary>
    /// 卡點診斷：把散在各頁的讀值合起來看一次，回答「現在是什麼在拖住這台機器」。
    /// </summary>
    /// <remarks>
    /// 與 <see cref="Upgrade"/> 分工不同：升級建議談的是「換什麼硬體會有感」，這裡談的是
    /// 「不換硬體、現在就卡在哪」。它的輸入含即時讀值，所以瓶頸診斷頁在停留期間會定期重算；
    /// 其他頁不算，避免沒人看的時候還在耗電。初始值是一份空分析。
    /// </remarks>
    public BottleneckReport Bottleneck { get => _bottleneck; private set => SetProperty(ref _bottleneck, value); }

    /// <summary>依當下讀值重算卡點診斷。失敗時保留上一份結果，不清成空白。</summary>
    public void RefreshBottleneck()
    {
        try { Bottleneck = BottleneckAnalyzer.Analyze(BottleneckFactsCollector.Collect(this)); }
        catch { /* 取值失敗就沿用上一份分析 */ }
    }

    /// <summary>
    /// 跑分紀錄簿：本機歷次成績的落地紀錄，是曦覽唯一承認的跑分基準。
    /// </summary>
    /// <remarks>
    /// <see cref="Bench"/>、<see cref="Chess"/>、<see cref="SuperPi"/> 共用同一實例（於建構式指派，
    /// 初始式先於建構式執行故必定已就緒），如此才不會出現多份物件同時讀寫同一個檔案。
    /// </remarks>
    public BenchLog Benchmarks { get; } = new();

    /// <summary>綜合效能測試（單/多執行緒運算 + 記憶體頻寬）。使用者手動觸發。</summary>
    public BenchService Bench { get; }

    /// <summary>深測中心：同一 Run Session 的多域深測、證據卡與本機歷史。</summary>
    public DeepBenchViewModel DeepBench { get; internal set; }

    /// <summary>烤機（穩定度壓力測試）：全執行緒滿載，觀察高負載下的溫度 / 頻率 / 降頻。</summary>
    public StressTestService Stress { get; } = new();
    /// <summary>快取 / 記憶體延遲測試（指標追逐法，推估 L1/L2/L3/RAM 延遲）。</summary>
    public CacheBenchService Cache { get; } = new();

    /// <summary>每實體核心溫度熱力圖（CPU 分頁卡片，由每秒脈動驅動）。</summary>
    public CoreTempMapService? CoreTempMap { get; internal set; }

    /// <summary>外部感測器服務：HWiNFO / AIDA64 / Core Temp 共享記憶體讀取。</summary>
    public ExternalSensorService ExternalSensors { get; } = new();

    /// <summary>核心到核心延遲矩陣：原子交換往返延遲的 N×N 熱圖（CPU 分頁卡片，使用者手動觸發）。</summary>
    public CoreLatencyService CoreLatency { get; } = new();

    /// <summary>CPUID 晶片直讀：快取幾何、指令集位元、標稱頻率與拓樸（CPU 分頁卡片，建構即讀取、零特權）。</summary>
    public CpuIdService CpuId { get; } = new();

    /// <summary>記憶體延遲曲線：半倍頻步進的指標追逐，邊界由曲線推導並與 CPUID 宣稱並列。</summary>
    public LatencyCurveService LatencyCurve { get; } = new();

    /// <summary>記憶體頻寬與負載延遲：STREAM 式四種型態逐級加執行緒＋MLC 式重壓下延遲（效能測試分頁卡片）。</summary>
    public MemBandwidthService MemBandwidth { get; } = new();

    /// <summary>SMBIOS 原始表全解：插槽使用狀態、記憶體條序號／型號／Rank 等 WMI 未轉譯的欄位。</summary>
    public SmbiosService Smbios { get; } = new();

    private DimmLayoutView? _dimms;
    /// <summary>
    /// 記憶體插槽配置圖：從 SMBIOS Type 17 的 Locator 命名推斷通道分組。
    /// SMBIOS 在建構時一次讀完就不會再變（插拔記憶體要關機），所以算一次快取起來。
    /// </summary>
    /// <summary>插槽配置圖。平台層錯誤更正類型一併帶入——它與模組自己的 ECC 位元是兩個獨立欄位，
    /// 判讀時要分開陳述（見 DimmEccJudge）。</summary>
    public DimmLayoutView Dimms => _dimms ??= DimmLayout.Build(Smbios.MemoryDevices, Smbios.EcType);

    /// <summary>WHEA 硬體錯誤紀錄：事件檢視器 Microsoft-Windows-WHEA-Logger 的近 30 天彙整（零特權）。</summary>
    public WheaErrorService Whea { get; } = new();

    /// <summary>可靠性歷史：非預期關機、藍屏、應用程式當機與開機耗時的近 30 天時間軸。</summary>
    public ReliabilityHistoryService Reliability { get; } = new();

    /// <summary>S.M.A.R.T. 原始資料直讀：NVMe log page 0x02／SATA SMART READ DATA（儲存分頁卡片）。</summary>
    public StorageSmartService DiskSmart { get; } = new();

    /// <summary>幀時間擷取：ETW 訂閱 DXGI Present（實用工具子頁，零注入）。</summary>
    public FrameTimeService FrameTime { get; } = new();

    /// <summary>DPC／ISR 延遲排行：ETW 核心追蹤（實用工具子頁）。</summary>
    public DpcLatencyService DpcLatency { get; } = new();

    /// <summary>
    /// 執行緒遷移與排程落點：執行緒在核心之間彈跳得多兇，以及每一跳丟掉哪一層快取（ETW，需管理員）。
    /// </summary>
    public ThreadMigrationService Migration { get; } = new();

    /// <summary>PCIe 鏈路實況：目前協商的速度／寬度對裝置能力（實用工具子頁，唯讀 PCI 設定空間）。</summary>
    public PcieLinkService PcieLink { get; } = new();

    /// <summary>
    /// Resizable BAR 實況：顯示卡的記憶體視窗是否已被撐開（與 PcieLink 同頁，但走的是
    /// Windows 回報的「已指派資源」而不是 PCI 設定空間——ReBAR 的能力結構在 0x100 之後，
    /// 傳統的 0xCF8／0xCFC 機制到不了那裡）。
    /// </summary>
    public ResizableBarService ResizableBar { get; } = new();

    /// <summary>USB 鏈路真相：埠能力、裝置能力與目前速度三者對照（實用工具子頁，唯讀集線器查詢）。</summary>
    public UsbLinkService UsbLink { get; } = new();

    /// <summary>NVMe 電源狀態：宣告的省電行為對實測的「閒置後第一筆讀取」。</summary>
    public NvmePowerService NvmePower { get; } = new();

    /// <summary>顯示鏈路真相：目前模式需要多少頻寬、色彩有沒有被壓。</summary>
    public DisplayLinkService DisplayLink { get; } = new();

    /// <summary>大頁與位址轉換成本：同一份亂序鏈在 4 KB 頁與大頁上各跑一次。</summary>
    public LargePageService LargePage { get; } = new();

    /// <summary>L3 未命中與 DRAM 實際流量：架構效能事件＋自我驗證（記憶體分頁卡片）。</summary>
    public DramTrafficService DramTraffic { get; } = new();

    /// <summary>隱形停頓：SMI 次數與 C-state 駐留（CPU 分頁卡片，全唯讀 MSR）。</summary>
    public InvisibleStallService InvisibleStall { get; } = new();

    /// <summary>開機耗時分解：是誰比平常慢（健康分頁卡片，唯讀事件記錄）。</summary>
    public BootBreakdownService BootBreakdown { get; } = new();

    /// <summary>睡眠與喚醒診斷：為什麼自己醒來、為什麼睡不下去（實用工具子頁，powercfg 唯讀查詢）。</summary>
    public SleepDiagnosticsService Sleep { get; } = new();

    /// <summary>網卡進階屬性與 RSS 接收佇列（實用工具子頁，唯讀 WMI）。</summary>
    public NetAdapterService NetAdapter { get; } = new();

    /// <summary>Windows 授權狀態：是不是正版、重裝會不會掉、能不能轉移（實用工具子頁，唯讀 WMI）。</summary>
    public LicenseService License { get; } = new();

    /// <summary>這台機器多老了：安裝日期／韌體日期／磁碟通電時數三個線索的推估（健康分頁卡片）。</summary>
    public MachineAgeService MachineAge { get; } = new();


    /// <summary>驅動程式稽核：已安裝驅動的簽章狀態與驅動日期（實用工具子頁，唯讀 WMI）。</summary>
    public DriverAuditService DriverAudit { get; } = new();

    /// <summary>SATA / eSATA 分析：AHCI 控制器與 SATA 磁碟的世代、速度與 NCQ（實用工具子頁，唯讀 WMI）。</summary>
    public SataAnalysisService SataAnalysis { get; } = new();

    /// <summary>進階驅動分析：分類彙總、年齡分布、重複偵測與已知問題驅動（實用工具子頁，唯讀）。</summary>
    public DriverAnalysisService DriverAnalysis { get; } = new();


    /// <summary>PCIe 進階分析：頻寬計算、通道分配、拆分偵測（實用工具子頁）。</summary>
    public PcieAnalysisService PcieAnalysis { get; } = new();

    /// <summary>供電模組分析：VRM 相位、GPU 供電與電源接頭（實用工具子頁）。</summary>
    public PowerDeliveryService PowerDelivery { get; } = new();

    /// <summary>晶片組分析：型號偵測、北橋南橋功能（實用工具子頁）。</summary>
    public ChipsetAnalysisService ChipsetAnalysis { get; } = new();

    /// <summary>作業系統分析：版本、授權、更新與安全態勢，收攏在一頁（唯讀 WMI／登錄檔）。</summary>
    public OsAnalysisService OsAnalysis { get; } = new();

    /// <summary>SLC 快取耗盡曲線：持續寫入與斷崖偵測（儲存分頁卡片）。</summary>
    public SlcCacheBenchService SlcCache { get; } = new();

    /// <summary>黏滯節流位元：封裝溫度牆／功耗牆的自開機以來紀錄（CPU 分頁卡片，唯讀 MSR）。</summary>
    public ThermalStickyService ThermalSticky { get; } = new();

    /// <summary>機器檢查銀行（MCA）：逐核逐銀行的已修正／不可修正錯誤計數（健康分頁卡片，唯讀 MSR）。</summary>
    public McaService Mca { get; } = new();

    /// <summary>安全緩解狀態：ARCH_CAPABILITIES 免疫位元＋SPEC_CTRL 目前啟用（CPU 分頁卡片，唯讀 MSR）。</summary>
    public CpuSecurityService CpuSecurity { get; } = new();

    /// <summary>逐核時間歸因：閒置／使用者／核心／DPC／中斷（CPU 分頁卡片，NtQuerySystemInformation，零特權）。</summary>
    public CoreTimeService CoreTime { get; } = new();

    /// <summary>電源政策實況：核心停放／ASPM／USB 選擇性暫停與逐核頻率上限（健康分頁卡片，零特權唯讀）。</summary>
    public PowerPolicyService PowerPolicy { get; } = new();


    /// <summary>記憶體真實面貌：認可尖峰 vs 實體（記憶體分頁卡片，零特權）。</summary>
    public MemoryTruthService MemoryTruth { get; } = new();

    private MemoryPoolService.PoolSnapshot? _poolSnapshot;
    /// <summary>核心記憶體池細目（Paged/Nonpaged/Standby 各優先級，RAMMap 式直讀）。</summary>
    public MemoryPoolService.PoolSnapshot? PoolSnapshot {
        get => _poolSnapshot;
        internal set
        {
            if (SetProperty(ref _poolSnapshot, value))
            {
                OnPropertyChanged(nameof(PoolPagedText));
                OnPropertyChanged(nameof(PoolNonPagedText));
                OnPropertyChanged(nameof(PoolCommitText));
                OnPropertyChanged(nameof(PoolZeroedText));
                OnPropertyChanged(nameof(PoolFreeText));
                OnPropertyChanged(nameof(PoolModifiedText));
                OnPropertyChanged(nameof(PoolStandbyLabels));
            }
        }
    }
    public string PoolPagedText => _poolSnapshot?.PerfPagesOk != true ? "—" : $"{_poolSnapshot.PagedPoolMB:0} MB";
    public string PoolNonPagedText => _poolSnapshot?.PerfPagesOk != true ? "—" : $"{_poolSnapshot.NonPagedPoolMB:0} MB";
    public string PoolCommitText => _poolSnapshot?.CommitOk != true ? "—" : $"{_poolSnapshot.CommitUsedMB:0} / {_poolSnapshot.CommitLimitMB:0} MB";
    public string PoolZeroedText => _poolSnapshot?.MemoryListsOk != true ? "—" : $"{_poolSnapshot.ZeroedMB:0} MB";
    public string PoolFreeText => _poolSnapshot?.MemoryListsOk != true ? "—" : $"{_poolSnapshot.FreeMB:0} MB";
    public string PoolModifiedText => _poolSnapshot?.MemoryListsOk != true ? "—" : $"{_poolSnapshot.ModifiedMB:0} MB";
    public System.Collections.ObjectModel.ObservableCollection<string> PoolStandbyLabels { get; } = new();

    /// <summary>Intel RDT 監測：逐核心 L3 占用與記憶體頻寬（CPU 分頁卡片，需 MSR 寫入）。</summary>
    public RdtService Rdt { get; } = new();

    /// <summary>Top-down Level 1：逐實體核心的管線四桶歸因（效能分頁卡片，需 PMU 編程）。</summary>
    public TopDownService TopDown { get; } = new();

    /// <summary>頻率真相：倍頻表、實測 BCLK、逐核有效時脈（CPU 分頁卡片，MSR 唯讀）。</summary>
    public FrequencyTruthService FreqTruth { get; } = new();

    /// <summary>效能天花板：硬性上限直讀 ＋ 自製負載撞牆 ＋ 限制原因歸因（獨立分頁，MSR 唯讀）。</summary>
    public CeilingService Ceiling { get; } = new();

    /// <summary>計時器地基：QPC 來源、解析度、Invariant TSC（健康分頁卡片，零特權）。</summary>
    public TimerFoundationService TimerFoundation { get; } = new();

    /// <summary>平台可信度：hypervisor／VBS／HVCI 是否介入，決定所有 MSR 卡片的可信度（健康分頁卡片，零特權）。</summary>
    public PlatformTrustService PlatformTrust { get; } = new();

    /// <summary>藍色中隊核心模組：安全態勢評估（Everest 功能）。</summary>
    public BlueSquadronModule BlueSquadron { get; } = new();



    /// <summary>硬體時間膠囊：保存來源、可信度與時間，並驗證後逐欄比較。</summary>
    public EvidenceLabService EvidenceLab { get; } = new();

    private HomeHealthSummary? _homeSummary;

    /// <summary>
    /// 首頁健康摘要卡（U10-UI-0048／<c>ui.home.healthcards</c>）：六態分布、缺源（非 Present）筆數
    /// 與交叉對帳的矛盾清單。<b>只陳述既有事實、不合成評分、不給紅綠燈</b>——
    /// 輸入就是 <see cref="EvidenceLabService.AllFacts"/>（同一份，不新增讀取），
    /// 事實尚未載入時如實顯示「尚未擷取」。快取到事實集變動為止：
    /// AllFacts 的取得成本不小，不能跟著每秒心跳重算。
    /// </summary>
    public HomeHealthSummary HomeSummary
        => _homeSummary ??= HomeHealthSummaryService.Aggregate(EvidenceLab.AllFacts);

    private void InvalidateHomeSummary()
    {
        _homeSummary = null;
        OnPropertyChanged(nameof(HomeSummary));
    }

    /// <summary>
    /// 事實總表：把本版實作的每一把事實鍵攤成可搜尋的表（含「本輪未收集」的那一群）。
    /// <para>
    /// 它掛在這裡而不是由檢視自己 new 一個：全站檢視都以 <c>MainViewModel</c> 當 DataContext，
    /// 而且 UI 煙霧測試會把所有頁的 DataContext 統一換成它——把服務藏進檢視自己的欄位，
    /// 繫結路徑就會在煙霧測試裡全部失效（那一套測試正是用來抓這種事的）。
    /// </para>
    /// </summary>
    public FactAtlasService FactAtlas { get; } = new();

    /// <summary>PCI／SPD／裝置／電源／儲存的客觀證據審計與長期時間軸。</summary>
    public HardwareEvidenceViewModel HardwareEvidence { get; }

    /// <summary>韌體與開機信任鏈：Secure Boot 四態、Hypervisor、微碼（主機板分頁卡片）。</summary>
    public FirmwareService Firmware { get; } = new();

    /// <summary>BIOS／Intel ME 韌體與微碼：唯讀直讀（含 MKHI 直詢 ME 韌體版本）＋官方刷寫路徑導向，本身不寫韌體。</summary>
    public BiosMeService BiosMe { get; } = new();

    /// <summary>記憶體圖樣檢測（寫入／回讀比對，抓卡死位元、鄰位干擾與位址解碼錯誤）。</summary>
    public MemoryTestService MemTest { get; } = new();

    /// <summary>SuperPI 圓周率運算（Chudnovsky 級數＋二分裂解，耗時即分數）。</summary>
    public SuperPiService SuperPi { get; }

    /// <summary>磁碟讀寫效能測試（循序 / 隨機 4K，MB/s 與 IOPS）。</summary>
    public DiskBenchService DiskBench { get; } = new();

    /// <summary>系統工具箱（內建 Windows 工具啟動 + 第三方工具官方導向）。</summary>
    public ToolboxService Toolbox { get; } = new();

    /// <summary>一鍵裝機：依分類批次安裝常用軟體（透過 Windows 內建 winget）。</summary>
    public WingetService Winget { get; } = new();

    /// <summary>NPU 檢測：偵測 Intel／AMD／Qualcomm NPU 並回報驅動與估計算力（實用工具子頁）。</summary>
    public NpuDetectionService NpuDetection { get; } = new();

    /// <summary>系統引導修復：執行 SFC、DISM、CHKDSK 等標準修復命令並記錄輸出（實用工具子頁）。</summary>
    public BootRepairService BootRepair { get; } = new();

    /// <summary>CPU 腳座腳位參考：偵測腳座型號並提供腳位分類與關鍵規格（實用工具子頁，唯讀 WMI）。</summary>
    public CpuPinoutService CpuPinout { get; }

    /// <summary>DIMM 插槽定義：各世代 DIMM 的腳位數、電壓、頻率範圍與關鍵差異（實用工具子頁，唯讀 WMI）。</summary>
    public DimmReferenceService DimmReference { get; }

    /// <summary>M.2 / U.2 介面分析：Key 定義、尺寸對照與已安裝插槽偵測（實用工具子頁，SMBIOS 唯讀）。</summary>
    public M2AnalysisService M2Analysis { get; }

    // ── 螢幕色域（EDID 解析，開機背景讀取一次）──────────────────────────────
    private IReadOnlyList<MonitorGamutInfo> _monitors = new List<MonitorGamutInfo>();
    public IReadOnlyList<MonitorGamutInfo> Monitors { get => _monitors; internal set { if (SetProperty(ref _monitors, value)) { OnPropertyChanged(nameof(HasMonitors)); OnPropertyChanged(nameof(HasNoMonitors)); } } }
    public bool HasMonitors => _monitors.Count > 0;
    public bool HasNoMonitors => _monitors.Count == 0;

    private MemoryTimings _timings = new() { Status = "讀取中…" };
    public MemoryTimings Timings { get => _timings; internal set => SetProperty(ref _timings, value); }

    // 由 CPU-Z 報告解析出的深度規格（讀取一次後整體指派，指派即觸發繫結更新）
    private CpuDetail _cpuDetail = new();
    public CpuDetail CpuDetail { get => _cpuDetail; internal set => SetProperty(ref _cpuDetail, value); }

    private MainboardDetail _mainboard = new();
    public MainboardDetail Mainboard { get => _mainboard; internal set => SetProperty(ref _mainboard, value); }

    private IReadOnlyList<SpdModule> _spdModules = new List<SpdModule>();
    public IReadOnlyList<SpdModule> SpdModules { get => _spdModules; internal set { if (SetProperty(ref _spdModules, value)) OnPropertyChanged(nameof(HasSpdModules)); } }
    public bool HasSpdModules => _spdModules.Count > 0;

    private string _spdReadStatusText = "";
    public string SpdReadStatusText
    {
        get => _spdReadStatusText;
        internal set
        {
            if (SetProperty(ref _spdReadStatusText, value)) OnPropertyChanged(nameof(HasSpdReadStatus));
        }
    }
    public bool HasSpdReadStatus => !string.IsNullOrWhiteSpace(_spdReadStatusText);

    private IReadOnlyList<SpdDirectRead> _directSpdReads = Array.Empty<SpdDirectRead>();
    /// <summary>原生 SMBus 讀回的 SPD 位元組與解碼結果；供證據稽核交叉核對，不以 CPU-Z 顯示模型反推。</summary>
    public IReadOnlyList<SpdDirectRead> DirectSpdReads { get => _directSpdReads; internal set => SetProperty(ref _directSpdReads, value); }

    private IReadOnlyList<SpdDirectRead5> _directSpdReads5 = Array.Empty<SpdDirectRead5>();
    /// <summary>DDR5 模組的直讀結果（SPD5118 hub 通路）。與 DDR4 分列——解碼器標「未在本機驗證」。</summary>
    public IReadOnlyList<SpdDirectRead5> DirectSpdReads5 { get => _directSpdReads5; internal set => SetProperty(ref _directSpdReads5, value); }

    private IReadOnlyList<SpdModule> _cpuzSpdModules = Array.Empty<SpdModule>();
    /// <summary>CPU-Z 報告的獨立 SPD 解讀；即使畫面優先採原生 SPD，稽核仍保留它作交叉證據。</summary>
    public IReadOnlyList<SpdModule> CpuzSpdModules { get => _cpuzSpdModules; internal set => SetProperty(ref _cpuzSpdModules, value); }

    private IReadOnlyList<GpuDetail> _gpuDetails = new List<GpuDetail>();
    public IReadOnlyList<GpuDetail> GpuDetails { get => _gpuDetails; internal set { if (SetProperty(ref _gpuDetails, value)) OnPropertyChanged(nameof(HasGpuDetails)); } }
    public bool HasGpuDetails => _gpuDetails.Count > 0;

    private IReadOnlyList<GpuCodecService.GpuCodecInfo> _gpuCodecs = Array.Empty<GpuCodecService.GpuCodecInfo>();
    /// <summary>GPU 硬解／編碼能力矩陣（D3D11 VideoDevice 列舉 + MFT 硬體編碼器）。</summary>
    public IReadOnlyList<GpuCodecService.GpuCodecInfo> GpuCodecs { get => _gpuCodecs; internal set { if (SetProperty(ref _gpuCodecs, value)) OnPropertyChanged(nameof(HasGpuCodecs)); } }
    public bool HasGpuCodecs => _gpuCodecs.Any(a => a.Error is null && a.DecoderProfiles.Count > 0);

    /// <summary>原生棋類節點吞吐跑分（中國象棋／西洋棋 perft，無執行緒上限，逐輪核對節點數）。</summary>
    public ChessBenchService Chess { get; }

    /// <summary>Windows 體驗指數（WinSAT）：讀取快取分數，可手動重新評分。</summary>
    public WinsatService Winsat { get; } = new();
    /// <summary>超頻模組（測試版）：透過 Intel XTU 引擎對硬體進行真實寫入，並即時監測電壓/溫度/頻率。</summary>
    public OverclockService Overclock { get; } = new();

    /// <summary>顯示卡超頻模組（測試版）：NVML（功耗上限／風扇）＋ NVAPI（核心/顯示記憶體頻率偏移、溫度上限）真實寫入與即時遙測。</summary>
    public GpuOcService GpuOc { get; } = new();

    /// <summary>內建終端機：常駐 cmd／PowerShell 行程，重導向 I/O 執行真實指令（不模擬輸出）。</summary>
    public TerminalService Terminal { get; } = new();

    /// <summary>集中式使用者設定（更新間隔／開機自啟／預設紀年／記錄與警示閾值），JSON 持久化。</summary>
    public SettingsService Settings { get; } = new();

    /// <summary>感測器記錄：依設定間隔把即時感測值持續寫入 CSV。</summary>
    public SensorLogService SensorLog { get; } = new();

    /// <summary>溫度／負載警示：超過使用者閾值時記錄事件並發系統匣通知。</summary>
    public AlertService Alerts { get; } = new();

    /// <summary>歷史倉：秒級近況常駐記憶體、分鐘級極值落地磁碟，供歷史回放頁查詢數週。</summary>
    public HistoryStore History { get; } = new();

    /// <summary>事件時間軸：警示／降頻／磁碟壽命／藍屏彙整成單一時序並持久化。</summary>
    public EventsService Events { get; } = new();

    /// <summary>風扇曲線：每顆可控風扇一條溫度→轉速曲線，由每秒脈動負責真實寫入硬體。</summary>
    public FanCurveService FanCurves { get; } = new();

    /// <summary>場景設定檔：一鍵把風扇曲線、Windows 電源計劃與顯示卡功耗／溫度上限調成同一取向。</summary>
    public ProfileService Profiles { get; } = new();

    /// <summary>歷史回放：時間窗操作（區間、縮放、平移、跟隨）與每項指標的統計。</summary>
    public HistoryViewModel HistoryView { get; }

    /// <summary>
    /// 降級紀錄：把 <see cref="Diag"/> 收下的「已接住、功能降級」例外搬上設定頁。
    /// 沒有這條路，那些紀錄就只是寫給沒人看的檔案。
    /// </summary>
    public DiagViewModel Diagnostics { get; } = new();

    /// <summary>環境自檢：偵測各功能所需執行階段／驅動／服務是否就緒，缺少者附官方取得連結。</summary>
    public EnvCheckService EnvCheck { get; } = new();

    /// <summary>覆蓋申報：事實鍵的對帳覆蓋與知識表收錄率（純讀檔，不碰硬體）。</summary>
    public CoverageService Coverage { get; } = new();

    /// <summary>驅動就緒器：WinRing0／LHM 驅動狀態偵測與一鍵修復（設定頁）。</summary>
    public DriverReadyService DriverReady { get; } = new();

    /// <summary>AI 評價：把真實硬體規格與即時感測數據交給使用者自選的 AI 模型（本機免費 Ollama 或 OpenAI 相容 API）評價。</summary>
    public AiService Ai { get; }

    /// <summary>留言建議：關於頁那張卡片，把使用者自己打的字送到作者的中轉（只送那些字，不夾任何硬體資訊）。</summary>
    public FeedbackService Feedback { get; } = new();

    /// <summary>主板分析：WMI 讀型號 → AI 查詳細規格，附圖片確認流程（沿用共用 AiService）。</summary>
    public MotherboardAnalysisService MotherboardAnalysis { get; private set; } = null!;

    /// <summary>顯卡分析：與主板分析同模式，對象換成顯示卡。</summary>
    public GpuAnalysisService GpuAnalysis { get; private set; } = null!;

    /// <summary>總覽儀表板版面：使用者自選要顯示哪些磁貼、以什麼順序排（持久化於設定）。</summary>
    public DashboardLayout Dashboard { get; }

    /// <summary>主殼工程列的 RING0 膠囊文字：驅動就緒與否如實反映，不編造「已掛載」。</summary>
    public string Ring0Capsule => $"RING0: {DriverReady.WinRing0Status}";

    /// <summary>主殼工程列的藍色中隊膠囊文字：防線就緒數／總數，未載入時顯示 —。</summary>
    public string BlueSquadronCapsule
    {
        get
        {
            // 〔修復 v3.20〕膠囊語意如實化（原本恆印 6/6 ACTIVE 的死代碼地雷拆除）：
            // DefenseLines 的 Active 是初始硬編碼 true，全案沒有任何程式路徑依真實狀態改寫它；
            // Bridge 未連線時六條防線更是整個沒在跑——拿硬編碼值數出「6/6 ACTIVE」是編造。
            // 未連線（BridgeAvailable 是模組自己維護的連線真相）一律如實回「—（未連線）」；
            // 連線時逐線的真實 ACTIVE 欄位也不存在（態勢評估只回寫分數），本次不加功能、不造新欄位，
            // 故仍以 DefenseLines 現值計數——該局限在此如實聲明。
            if (!BlueSquadron.BridgeAvailable) return "BLUESQUADRON: —（未連線）";
            int active = BlueSquadron.DefenseLines.Count(l => l.Active);
            int total = BlueSquadron.DefenseLines.Count;
            return total == 0 ? "BLUESQUADRON: —" : $"BLUESQUADRON: {active}/{total} ACTIVE";
        }
    }

    /// <summary>事件時間軸磁貼的空狀態開關：有任何事件才列列表，否則顯示「尚未有事件」。</summary>
    public bool HasRecentEvents => Events.All.Count > 0;

    public MainViewModel() : this(new CpuPinoutService(autoDetect: false),
        new DimmReferenceService(autoDetect: false), new M2AnalysisService(autoDetect: false)) { }

    internal MainViewModel(CpuPinoutService cpuPinout, DimmReferenceService dimmReference,
        M2AnalysisService m2Analysis)
    {
        ArgumentNullException.ThrowIfNull(cpuPinout);
        ArgumentNullException.ThrowIfNull(dimmReference);
        ArgumentNullException.ThrowIfNull(m2Analysis);
        CpuPinout = cpuPinout;
        DimmReference = dimmReference;
        M2Analysis = m2Analysis;
        HardwareOperationGate.Bind(Settings);
        // 主殼瑞士工程列：RING0 膠囊要跟著驅動探測狀態走（DriverReady 屬於本次執行的探測結果）
        DriverReady.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(DriverReadyService.WinRing0Severity) or nameof(DriverReadyService.WinRing0Status))
                OnPropertyChanged(nameof(Ring0Capsule));
        };
        BlueSquadron.Posture.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SecurityPostureService.Status) or nameof(SecurityPostureService.ScoreText))
                OnPropertyChanged(nameof(BlueSquadronCapsule));
        };

        // 三個跑分服務共用同一本紀錄簿：分數的唯一誠實基準是本機自己的歷次成績
        Bench = new BenchService(Benchmarks);
        Chess = new ChessBenchService(Benchmarks);
        SuperPi = new SuperPiService(Benchmarks);
        DeepBench = new DeepBenchViewModel(Cache, MemBandwidth, CoreLatency, new DeepBenchRunStore(),
            topDown: TopDown, advancedDiagnosticsEnabled: () => Settings.AdvancedDiagnosticsEnabled,
            confirmCatConsent: () => CatFeatureGate.Confirm(Shell.Main));
        Settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SettingsService.AdvancedDiagnosticsEnabled)
                or nameof(SettingsService.HighRiskHardwareOperationsEnabled)
                or nameof(SettingsService.CanUseHighRiskHardwareOperations))
            {
                DeepBench.RefreshPolicy();
                Overclock.RefreshPolicy();
                GpuOc.RefreshPolicy();
                Stress.RefreshPolicy();
                TopDown.RefreshPolicy();
                Rdt.RefreshPolicy();
                DramTraffic.RefreshPolicy();
                MemTest.RefreshPolicy();
                LargePage.RefreshPolicy();
                BlueSquadron.Posture.RefreshPolicy();
            }
            if (e.PropertyName == nameof(SettingsService.AdvancedDiagnosticsEnabled)
                && Settings.AdvancedDiagnosticsEnabled)
            {
                _ = StartupSequence.LoadDeepSpecsAsync(this);
                if (!EnvCheck.HasRun && !EnvCheck.IsRunning) _ = StartupSequence.RunStartupEnvCheckAsync(this);
            }
            else if (e.PropertyName == nameof(SettingsService.AdvancedDiagnosticsEnabled))
            {
                StartupSequence.DisableDeepSpecs(this);
            }
        };
        // 深測中心儲存根預設值（2026-10-03）：可寫的暫存子目錄——空白儲存根會讓六個儲存測項全數被擋。
        // 預設在生產接線給（單元測試直接建 VM 保持空白，避免誤跑真實測試陣列）；使用者仍可改路徑或用瀏覽挑選。
        DeepBench.StorageRoot = global::System.IO.Path.Combine(global::System.IO.Path.GetTempPath(), "XinSpectDeepBench");
        HardwareEvidence = new HardwareEvidenceViewModel(this);

        // 切語言時紀年名稱清單要跟著換（簡體少民國、英語走翻譯表）；掛一次，之後每次切換自動生效。
        // 狀態列與時鐘也一起重算：兩者都是程式產生的字串、不在視覺樹上，不通知就停在舊語言。
        LanguageService.NotifyLanguageDependentLists = RefreshLanguagePresentation;

        Ai = new AiService(Settings) { SnapshotProvider = BuildAiSnapshot };
        // 診斷代理的本機工具箱：全部唯讀，讀的就是畫面上這同一份即時物件。
        Ai.Tools = AiToolboxBuilder.Build(this);

        // 主板／顯卡分析共用同一個 AiService（必須在 Ai 建立之後才初始化）
        MotherboardAnalysis = new MotherboardAnalysisService(Ai);
        GpuAnalysis = new GpuAnalysisService(Ai);

        // 主動診斷：警示觸發時自動請 AI 分析一次。預設關閉，只有使用者在設定頁明示開啟才會送出請求；
        // 同一項目的觸發間隔由 AlertService 自行節流。
        Alerts.Diagnose = (label, message) =>
        {
            if (!Settings.AiProactive) return;
            _ = Ai.ProactiveAsync(label, message);
        };
        HistoryView = new HistoryViewModel(History, Events, Settings);
        FanCurves.Events = Events;

        // S.M.A.R.T. 直讀到裝置自己回報的序號時，回填到儲存頁的卡片：WMI 那串是 Windows 重組過的
        // 十六進位，裝置自己說的才是外殼標籤上那個。讀過哪顆才換哪顆，不主動對每顆磁碟發 IOCTL。
        DiskSmart.SerialResolved += (index, serial) =>
        {
            var row = Live?.Drives.FirstOrDefault(d => d.DiskIndex == index);
            if (row is not null) row.IdentifySerial = serial;
        };

        // 總覽磁貼版面：樣板要靠磁貼身上的 Vm 才接得回既有繫結，故必須在建構式（而非初始式）建立
        Dashboard = new DashboardLayout(this, Settings);

        // 健康摘要卡（U10-UI-0048）跟著事實集走：證據實驗室每載入／比較一輪，AllFacts 就變一次，
        // 快照即失效，下次繫結讀取時用新事實重算（不在這裡急著重算——AllFacts 取得不便宜）。
        EvidenceLab.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(EvidenceLabService.AllFacts) or nameof(EvidenceLabService.ReconcileSummary))
                InvalidateHomeSummary();
        };

        // 場景設定檔要真正動到硬體，把三個執行者交給它（缺少者由它自行如實略過）
        Profiles.Events = Events;
        Profiles.Fans = FanCurves;
        Profiles.Gpu = GpuOc;

        // 歷史倉的開關與保留天數跟隨設定；歷史倉關檔或補上新分鐘時通知回放頁重畫
        History.Enabled = Settings.HistoryEnabled;
        History.RetentionDays = Settings.HistoryRetentionDays;
        Settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SettingsService.HistoryEnabled)) History.Enabled = Settings.HistoryEnabled;
            else if (e.PropertyName == nameof(SettingsService.HistoryRetentionDays))
                History.RetentionDays = Settings.HistoryRetentionDays;
        };
    }

    // 即時走勢緩衝（供 HistoryGraph 繪製）
    public MetricHistory CpuLoadHist { get; } = new(90, "%", 100);
    public MetricHistory CpuTempHist { get; } = new(90, "°C", 100);
    public MetricHistory MemHist { get; } = new(90, "%", 100);
    public MetricHistory GpuHist { get; } = new(90, "%", 100);
    public MetricHistory GpuTempHist { get; } = new(90, "°C", 100);
    public MetricHistory GpuVramHist { get; } = new(90, "MB", null);
    public MetricHistory CpuClockHist { get; } = new(90, "MHz", null);

    /// <summary>各邏輯處理器即時使用率（仿工作管理員的格狀曲線；獨立於 LHM，直接取系統計時）。</summary>
    public CpuCoreUsageService CoreLoads { get; } = new(90);

    private string _statusText = "初始化中…";
    /// <summary>
    /// 底部狀態列文字。外殼（頁面載入失敗等）與開機序列亦會寫入，故 setter 為公開。
    /// 一律以繁中原文存入、讀出時才過 <see cref="LanguageService.TComposite"/>——
    /// 狀態列是程式拼出來的（不在視覺樹上），以前繁簡英三種模式都停在繁中；
    /// 這樣改只要切語言時通知一次，不必回頭追每一處寫入點。2026-10-08 修。
    /// </summary>
    public string StatusText
    {
        get => LanguageService.TComposite(_statusText);
        set => SetProperty(ref _statusText, value);
    }

    private double _startupSeconds;
    /// <summary>
    /// 本次啟動的實測耗時（秒）：由 <see cref="StartupSequence"/> 以計時器量得，0 表示尚未量到。
    /// 狀態列只報這個真實數字，不寫死「約 N 秒」之類的估計值。
    /// </summary>
    public double StartupSeconds
    {
        get => _startupSeconds;
        internal set { if (SetProperty(ref _startupSeconds, value)) OnPropertyChanged(nameof(StartupText)); }
    }

    /// <summary>啟動耗時的顯示文字；還沒量到時為空字串。</summary>
    public string StartupText => _startupSeconds > 0 ? $"啟動耗時 {_startupSeconds:0.0} 秒" : "";

    private string _clock = "";
    public string Clock { get => _clock; internal set => SetProperty(ref _clock, value); }
    // 紀年切換：預設西元；變更時立即重新格式化時鐘，不必等下一拍
    private EraMode _era = EraMode.Gregorian;
    private bool _refreshingEraOptions;
    /// <summary>目前紀年（供 <see cref="MetricsPump"/> 每拍格式化時鐘）。</summary>
    internal EraMode Era => _era;
    private static AppLanguage EraLanguage => LanguageService.IsEnglish ? AppLanguage.English
        : LanguageService.IsSimplified ? AppLanguage.Simplified : AppLanguage.Traditional;
    private AppLanguage? _eraNamesLanguage;
    private IReadOnlyList<string>? _eraNames;
    public IReadOnlyList<string> EraNames
    {
        get
        {
            var language = EraLanguage;
            if (_eraNames is null || _eraNamesLanguage != language)
            {
                _eraNames = Array.AsReadOnly(EraCalendar.GetNames(language));
                _eraNamesLanguage = language;
            }
            return _eraNames;
        }
    }
    public string EraDescription => EraCalendar.Description(EraLanguage, _era);
    public string SelectedEraName
    {
        get => EraNames[EraIndex];
        set
        {
            if (_refreshingEraOptions || string.IsNullOrEmpty(value)) return;
            int index = Array.IndexOf(EraNames.ToArray(), value);
            if (index >= 0) EraIndex = index;
        }
    }

    internal void RefreshLanguagePresentation()
    {
        _refreshingEraOptions = true;
        try
        {
            ApplySavedEra();
            OnPropertyChanged(nameof(EraNames));
            OnPropertyChanged(nameof(EraIndex));
            OnPropertyChanged(nameof(SelectedEraName));
        }
        finally { _refreshingEraOptions = false; }
        NotifyTitleChanged();
        OnPropertyChanged(nameof(StatusText));
        UpdateClock();
    }

    public int EraIndex
    {
        // 簡體模式的名單少了民國——索引與列舉值不對應，必須經過顯示清單映射，
        // 否則「選宣統套到黃帝」的錯位會讓切換看起來像卡住（2026-10-07 修正）。
        get => EraCalendar.IndexOf(EraLanguage, _era);
        set
        {
            if (_refreshingEraOptions || value < 0) return; // ItemsSource replacement must not overwrite saved preferences.
            var mode = EraCalendar.FromIndex(EraLanguage, value);
            if (_era == mode) return;
            _era = mode;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedEraName));
            OnPropertyChanged(nameof(EraDescription));
            Settings.DefaultEra = (int)mode;   // 保存為下次啟動的預設紀年（存列舉值，不是顯示索引）
            UpdateClock();
        }
    }

    /// <summary>依目前紀年重新格式化時鐘文字（切換紀年時立即套用，其後由每秒脈動維持）。</summary>
    internal void UpdateClock() => Clock = EraCalendar.Format(DateTime.Now, _era);

    /// <summary>套用已存設定中的預設紀年（開機序列最前呼叫）。</summary>
    internal void ApplySavedEra()
    {
        var saved = EraCalendar.Coerce(Settings.DefaultEra);
        _era = EraCalendar.ForLanguage(EraLanguage, saved);
        OnPropertyChanged(nameof(EraIndex));
        if (!_refreshingEraOptions) OnPropertyChanged(nameof(SelectedEraName));
        OnPropertyChanged(nameof(EraDescription));
    }

    public string AppTitle => ThemeService.Theme == AppTheme.ExtremeEdition
        ? AppInfo.HeaderTitle(LanguageService.IsSimplified) : AppInfo.Name;
    public string AppSubtitle => ThemeService.Theme == AppTheme.ExtremeEdition
        ? "" : LanguageService.T("硬體資訊總覽");

    /// <summary>主題切換後由外殼呼叫，重新通知標題繫結更新。</summary>
    public void NotifyTitleChanged()
    {
        OnPropertyChanged(nameof(AppTitle));
        OnPropertyChanged(nameof(AppSubtitle));
    }

    // ── 音效卡 / 網路卡偵測（WMI，開機背景讀取一次）────────────────────────────
    private IReadOnlyList<string> _soundDevices = new List<string>();
    public IReadOnlyList<string> SoundDevices { get => _soundDevices; internal set { if (SetProperty(ref _soundDevices, value)) OnPropertyChanged(nameof(HasSoundDevices)); } }
    public bool HasSoundDevices => _soundDevices.Count > 0;

    private IReadOnlyList<NicInfo> _installedNics = new List<NicInfo>();
    public IReadOnlyList<NicInfo> InstalledNics { get => _installedNics; internal set { if (SetProperty(ref _installedNics, value)) OnPropertyChanged(nameof(HasInstalledNics)); } }
    public bool HasInstalledNics => _installedNics.Count > 0;

    // ── 實體磁碟深度靜態資訊（WMI Win32_DiskDrive，開機背景讀取一次）──────────
    private IReadOnlyList<PhysicalDiskInfo> _physicalDisks = new List<PhysicalDiskInfo>();
    public IReadOnlyList<PhysicalDiskInfo> PhysicalDisks { get => _physicalDisks; internal set { if (SetProperty(ref _physicalDisks, value)) OnPropertyChanged(nameof(HasPhysicalDisks)); } }
    public bool HasPhysicalDisks => _physicalDisks.Count > 0;
    // ── CUDA 版本（無 NVIDIA CUDA 驅動時顯示 ****）───────────────────────────
    private string _cudaVersion = "****";
    public string CudaVersion { get => _cudaVersion; internal set => SetProperty(ref _cudaVersion, value); }

    // ── 磁碟活動走勢的「全部顯示 / 單獨顯示（可切換硬碟）」切換 ──────────────
    // 用獨立的 CollectionView 過濾（不動到裝置清單所用的預設檢視）。
    private ICollectionView? _diskActivityView;
    public ICollectionView? DiskActivityView { get => _diskActivityView; internal set => SetProperty(ref _diskActivityView, value); }

    private IReadOnlyList<string> _diskViewChoices = new List<string>();
    public IReadOnlyList<string> DiskViewChoices { get => _diskViewChoices; internal set => SetProperty(ref _diskViewChoices, value); }

    private int _diskViewIndex;
    public int DiskViewIndex
    {
        get => _diskViewIndex;
        set { if (SetProperty(ref _diskViewIndex, value)) DiskActivityView?.Refresh(); }
    }

    // ===== 生命週期 =====

    /// <summary>開機：跑分階段偵測序列，並啟動每秒脈動。</summary>
    public void Initialize()
    {
        _pump = new MetricsPump(this);

        // 事件時間軸：記一筆本次啟動，並開始鏡射警示服務的新增事件
        try { Events.NoteAppStart(); Events.AttachAlerts(Alerts); } catch { /* 事件為附加功能 */ }

        // 射後不理：序列內部逐步以 try/catch 降級，不會逸出例外
        _ = StartupSequence.RunAsync(this, _pump);
    }

    /// <summary>所有功能一鍵初始化：重新執行各模組的偵測與載入（不重建每秒計時器），供設定頁「一鍵初始化」重整。</summary>
    public async Task ReinitializeAllAsync()
    {
        if (!await _reinitializeGate.WaitAsync(0)) return;

        try
        {
            IsReinitializing = true;
            await StartupSequence.ReinitializeAsync(this);
        }
        finally
        {
            IsReinitializing = false;
            _reinitializeGate.Release();
        }
    }

    /// <summary>建立磁碟活動走勢的可切換檢視（獨立 CollectionView，過濾不影響裝置清單）。</summary>
    internal void SetupDiskActivityView()
    {
        if (Live is null) return;

        var choices = new List<string> { "全部顯示" };
        choices.AddRange(Live.Drives.Select(d => d.Name));
        DiskViewChoices = choices;

        var view = new CollectionViewSource { Source = Live.Drives }.View;
        view.Filter = o =>
        {
            if (_diskViewIndex <= 0) return true;                          // 全部顯示
            return o is StorageRow r
                   && _diskViewIndex < _diskViewChoices.Count
                   && r.Name == _diskViewChoices[_diskViewIndex];          // 單獨顯示所選硬碟
        };
        DiskActivityView = view;
    }

    /// <summary>為 AI 評價彙整一份精簡的硬體＋即時數據文字快照（全為真實讀值）。</summary>
    public string BuildAiSnapshot() => AiSnapshotBuilder.Build(this);

    /// <summary>彙整目前所有資訊並匯出報告（HTML／Markdown／純文字，依所選副檔名）。</summary>
    public void ExportReport()
    {
        try
        {
            var path = ReportService.Export(this);
            if (path is not null) StatusText = "報告已匯出：" + path;
        }
        catch (Exception ex)
        {
            StatusText = "匯出失敗：" + ex.Message;
        }
    }

    public void Stop()
    {
        _pump?.Stop();
        try { Net?.Dispose(); } catch { /* 解除網路變更事件，不影響其餘收尾 */ }
        try { Events.NoteAppStop(); } catch { /* 事件為附加功能 */ }
        try { History.Flush(); } catch { /* 未關閉的分鐘寫不進去只損失最後一分鐘 */ }
        try { SensorLog.StopLogging(); } catch { /* 停止記錄並關檔失敗不影響關閉 */ }
        try { FanCurves.DisableAll(); } catch { /* 交還風扇自動控制失敗，SensorService.Dispose 會再試一次 */ }
        try { Overclock.Dispose(); } catch { /* 釋放超頻引擎（重設監測 / 卸載 SDK）失敗不影響關閉 */ }
        try { GpuOc.Dispose(); } catch { /* 釋放顯示卡超頻引擎（卸載 NVML/NVAPI）失敗不影響關閉 */ }
        try { Terminal.Dispose(); } catch { /* 終止常駐 Shell 行程失敗不影響關閉 */ }
        try { BlueSquadron?.Dispose(); } catch { /* 停止守護進程與輪詢失敗不影響關閉 */ }   // 〔修復 v3.20〕退出收尾原碼漏了這一顆
    }
}

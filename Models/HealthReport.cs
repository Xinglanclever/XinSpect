using System.Collections.ObjectModel;

namespace XinSpect;

/// <summary>健康總評中的單一指標列（狀態燈 + 數值 + 明細）。就地更新，避免集合重建。</summary>
public sealed class HealthItem : ObservableObject
{
    public HealthItem(string label) => Label = label;
    public string Label { get; }

    private string _value = "—";
    public string ValueText { get => _value; set => SetProperty(ref _value, value); }

    private string _detail = "";
    public string Detail { get => _detail; set => SetProperty(ref _detail, value); }

    private Severity _sev = Severity.Neutral;
    public Severity Severity
    {
        get => _sev;
        set { if (SetProperty(ref _sev, value)) OnPropertyChanged(nameof(StatusText)); }
    }

    public string StatusText => _sev switch
    {
        Severity.Good => "良好",
        Severity.Warning => "注意",
        Severity.Serious => "偏高",
        Severity.Critical => "警示",
        _ => "—",
    };
}

/// <summary>
/// 健康總評：彙整 CPU/GPU/磁碟溫度、負載、磁碟空間與壽命為狀態燈清單，
/// 並依各項嚴重度扣分算出 0–100 綜合分數與整體評語。每秒由 MainViewModel 更新。
/// </summary>
public sealed class HealthReport : ObservableObject
{
    public ObservableCollection<HealthItem> Items { get; } = new();

    private readonly HealthItem _cpuT = new("CPU 溫度");
    private readonly HealthItem _cpuL = new("CPU 負載");
    private readonly HealthItem _gpuT = new("GPU 溫度");
    private readonly HealthItem _memL = new("記憶體負載");
    private readonly HealthItem _diskT = new("磁碟溫度");
    private readonly HealthItem _diskS = new("磁碟空間");
    private readonly HealthItem _diskLife = new("磁碟壽命／健康");

    public HealthReport()
    {
        Items.Add(_cpuT); Items.Add(_cpuL); Items.Add(_gpuT);
        Items.Add(_memL); Items.Add(_diskT); Items.Add(_diskS); Items.Add(_diskLife);
    }

    private int _score = 100;
    public int Score { get => _score; private set { if (SetProperty(ref _score, value)) OnPropertyChanged(nameof(ScoreText)); } }
    public string ScoreText => _score.ToString();

    private Severity _scoreSev = Severity.Good;
    public Severity ScoreSeverity { get => _scoreSev; private set => SetProperty(ref _scoreSev, value); }

    private string _summary = "尚未評估";
    public string Summary { get => _summary; private set => SetProperty(ref _summary, value); }

    private string _advice = "";
    public string Advice { get => _advice; private set => SetProperty(ref _advice, value); }

    public void Update(SensorService? live, VolumeService vols) => Update(live, vols.Volumes);

    internal void Update(SensorService? live, IEnumerable<VolumeInfo> volumes)
    {
        // Capture before observable item updates can publish another provider poll.
        var frame = live?.CurrentSensorFrame;
        var cpu = live?.CaptureCpuDiagnosticSnapshot(frame);
        var gpu = live?.CaptureGpuDiagnosticSnapshot(frame);
        var memory = live?.CaptureMemorySnapshot(frame);
        var auxiliary = live?.CaptureAuxiliaryTemperatureSnapshot(frame);
        var storageLife = live?.CaptureStorageLifeSnapshot(frame);
        // SMART inventory has its own unknown source-update time; it is not this sensor poll.
        var cachedDiskHealth = live?.Drives.Select(d => (d.HealthSeverity, d.Name, d.HealthDetail)).ToArray() ?? [];
        string gpuName = live?.PrimaryGpu?.Name ?? "";
        bool gpuEnumerated = live?.HasGpu == true;
        int penalty = 0;

        void Set(HealthItem it, string value, Severity sev, string detail = "")
        {
            it.ValueText = value;
            it.Severity = sev;
            it.Detail = detail;
            penalty += sev switch
            {
                Severity.Warning => 8,
                Severity.Serious => 18,
                Severity.Critical => 32,
                _ => 0,
            };
        }

        // CPU 溫度 / 負載
        Set(_cpuT, cpu?.TemperatureC is double ct ? $"{ct:0} °C" : "—", Health.Cpu(cpu?.TemperatureC),
            cpu?.TemperatureC is not null ? "" : "本拍未取得有效的 CPU 溫度；尚未確認。");
        Set(_cpuL, cpu?.LoadPercent is double cl ? $"{cl:0} %" : "—",
            cpu?.LoadPercent is double cpuLoad ? Health.Load(cpuLoad) : Severity.Neutral,
            cpu?.LoadPercent is not null ? "" : "本拍未取得有效的 CPU 負載；尚未確認。");

        // GPU 溫度
        string gpuDetail = gpuName;
        if (gpu?.TemperatureC is null)
            gpuDetail += (gpuDetail.Length > 0 ? "；" : "") + (gpuEnumerated
                ? "本拍未取得有效的 GPU 溫度；尚未確認。"
                : "感測服務未列舉顯示卡；不能據此確認硬體不存在。");
        Set(_gpuT, gpu?.TemperatureC is double gt ? $"{gt:0} °C" : "—", Health.Gpu(gpu?.TemperatureC), gpuDetail);

        // 記憶體負載
        bool hasMemoryLoad = memory?.LoadPercent is not null;
        string memoryDetail = memory?.UsedGb is double used && memory?.TotalGb is double total
            ? $"{used:0.0} / {total:0.0} GB" : "記憶體容量讀值不完整；總量未確認。";
        if (!hasMemoryLoad) memoryDetail += " 本拍未取得有效的記憶體使用率。";
        Set(_memL, memory?.LoadPercent is double load ? $"{load:0} %" : "—",
            memory?.LoadPercent is double percent ? Health.Load(percent) : Severity.Neutral, memoryDetail);

        // 磁碟溫度：僅為同拍可用上報樣本的最大值，不聲稱完整裝置覆蓋。
        Set(_diskT, auxiliary?.DriveC is double mdt ? $"{mdt:0} °C" : "—", Health.Disk(auxiliary?.DriveC),
            auxiliary?.DriveC is not null ? $"{auxiliary?.DriveName}；本拍可用上報溫度的最大值，非完整裝置覆蓋。"
                : "本拍未取得有效的儲存溫度；尚未確認。");

        // 磁碟空間（取最滿）
        VolumeInfo? fullest = null;
        foreach (var v in volumes)
            if (fullest is null || v.UsedFraction > fullest.UsedFraction) fullest = v;
        if (fullest is not null)
            Set(_diskS, $"{fullest.Name} {fullest.UsedFraction * 100:0}%", Health.Space(fullest.UsedFraction * 100), fullest.FreeText);
        else
            Set(_diskS, "—", Severity.Neutral);

        // 磁碟壽命／健康：SSD/NVMe 取最低剩餘壽命；HDD 取 S.M.A.R.T. 磁區健康；兩者取較嚴重者
        double? minLife = storageLife?.RemainingPercent;
        string lifeDisk = storageLife?.DriveName ?? "";
        Severity diskSev = Severity.Neutral; string sevDisk = ""; string sevDetail = "";
        foreach (var d in cachedDiskHealth)
        {
            if ((int)d.HealthSeverity > (int)diskSev) { diskSev = d.HealthSeverity; sevDisk = d.Name; sevDetail = d.HealthDetail; }
        }
        Severity lifeSev = LifeSeverity(minLife);
        Severity combined = (Severity)Math.Max((int)lifeSev, (int)diskSev);
        string diskVal = minLife is double ml ? $"{ml:0} %"
                       : diskSev switch
                       {
                           Severity.Neutral => "—",
                           Severity.Good => "既有 S.M.A.R.T. 未見警示",
                           _ => "既有 S.M.A.R.T. 警示",
                       };

        // 明細<b>兩件都寫、而且各自帶自己的磁碟名</b>。從前這裡只挑「比較嚴重」的那一顆寫，
        // 於是「67% 剩餘壽命」（180 GB 的 SATA SSD）配上「ST1000LM024：待對映磁區 1」——
        // 百分比和磁碟名來自不同的兩顆，讀者只能靠猜。
        var parts = new List<string>();
        if (minLife is double life) parts.Add($"可用上報樣本最低剩餘壽命 {life:0}%：{lifeDisk}；非完整裝置覆蓋，非剩餘時間保證。");
        else parts.Add("本拍未取得有效的剩餘壽命；尚未確認，不以缺值推定健康。");
        if (diskSev != Severity.Neutral)
            parts.Add("既有 S.M.A.R.T. 盤點（來源更新時間未知）："
                + (sevDetail.Length > 0 ? $"{sevDisk}：{sevDetail}"
                    : $"{sevDisk}：{(diskSev >= Severity.Warning ? "S.M.A.R.T. 警示" : "S.M.A.R.T. 未見警示")}"));
        Set(_diskLife, diskVal, combined, string.Join(" ・ ", parts));

        // 綜合分數與評語
        int score = Math.Clamp(100 - penalty, 0, 100);
        Score = score;
        ScoreSeverity = score >= 85 ? Severity.Good : score >= 70 ? Severity.Warning : score >= 50 ? Severity.Serious : Severity.Critical;
        Summary = ScoreSeverity switch
        {
            Severity.Good => "已取得的指標未見高風險。",
            Severity.Warning => "整體正常，部分指標偏高，建議留意。",
            Severity.Serious => "多項指標偏高，建議檢查散熱與負載。",
            _ => "偵測到警示指標，建議立即檢查散熱與磁碟。",
        };
        var unconfirmed = new List<string>();
        if (cpu?.TemperatureC is null) unconfirmed.Add("CPU 溫度尚未確認");
        if (cpu?.LoadPercent is null) unconfirmed.Add("CPU 負載尚未確認");
        if (gpu?.TemperatureC is null) unconfirmed.Add("GPU 溫度尚未確認");
        if (!hasMemoryLoad) unconfirmed.Add("記憶體負載尚未確認");
        string missing = string.Join("；", unconfirmed);
        if (unconfirmed.Count > 0) Summary += " " + missing + "。";

        var flagged = Items.Where(i => i.Severity is Severity.Serious or Severity.Critical).Select(i => i.Label).ToList();
        Advice = flagged.Count > 0 ? "需留意：" + string.Join("、", flagged) : "已取得的指標未見需立即處理的異常。";
        if (unconfirmed.Count > 0) Advice = flagged.Count > 0 ? Advice + "；" + missing + "。" : missing + "。";
    }

    private static Severity LifeSeverity(double? life)
        => !life.HasValue ? Severity.Neutral
         : life >= 50 ? Severity.Good
         : life >= 25 ? Severity.Warning
         : life >= 10 ? Severity.Serious
         : Severity.Critical;
}

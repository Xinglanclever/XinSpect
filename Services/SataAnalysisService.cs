using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Security;

namespace XinSpect;

/// <summary>
/// 以 WMI 列舉 SATA／AHCI 名稱候選；未讀取的鏈路、模式與能力保持未確認。全程唯讀。
/// </summary>
public sealed class SataAnalysisService : ObservableObject
{
    private readonly Func<Task<SataScanResult>> _scan;
    private int _refreshing;
    internal const int MaximumRowsPerSource = 4096;
    internal static readonly TimeSpan SourceBudget = TimeSpan.FromSeconds(5);

    public SataAnalysisService() : this(() => Task.Run(ScanAll)) { }
    internal SataAnalysisService(Func<Task<SataScanResult>> scan) => _scan = scan ?? throw new ArgumentNullException(nameof(scan));

    public ObservableCollection<SataControllerRow> Controllers { get; } = [];
    public ObservableCollection<SataDriveRow> Drives { get; } = [];

    private bool _loading;
    public bool IsLoading { get => _loading; private set { if (SetProperty(ref _loading, value)) OnPropertyChanged(nameof(CanRefresh)); } }
    public bool CanRefresh => !_loading;

    private string _status = "尚未讀取。按「重新掃描」列出 SATA 控制器與磁碟（唯讀）。";
    public string Status { get => _status; private set => SetProperty(ref _status, value); }

    private string _summary = "—";
    public string Summary { get => _summary; private set => SetProperty(ref _summary, value); }

    public void Refresh() => _ = RefreshAsync();

    internal async Task RefreshAsync()
    {
        // Acquire before notifications: a bound callback may try to refresh again.
        if (Interlocked.CompareExchange(ref _refreshing, 1, 0) != 0) return;
        try
        {
            IsLoading = true;
            Controllers.Clear();
            Drives.Clear();
            Summary = "—";
            Status = "查詢 SATA 控制器與磁碟中…同步 WMI 可能阻塞；沒有硬取消保證。";
            var result = await _scan();
            foreach (var c in result.Controllers) Controllers.Add(c);
            foreach (var d in result.Drives) Drives.Add(d);
            Summary = result.Summary;
            Status = result.Status;
        }
        catch (Exception ex)
        {
            Controllers.Clear();
            Drives.Clear();
            var failure = FailedStage("SATA 掃描", 0, ex);
            Summary = "本次盤點無法完成；未保留上次結果，也不能據此判定沒有 SATA 硬體。";
            Status = failure.Text;
        }
        finally
        {
            try { IsLoading = false; }
            finally { Interlocked.Exchange(ref _refreshing, 0); }
        }
    }

    // ── 速度參考（靜態資料） ──
    public static IReadOnlyList<SataSpeedRef> SpeedReference { get; } =
    [
        new("SATA I",   "1.5 Gbps", "150 MB/s",  "~120 MB/s"),
        new("SATA II",  "3.0 Gbps", "300 MB/s",  "~250 MB/s"),
        new("SATA III", "6.0 Gbps", "600 MB/s",  "~550 MB/s"),
    ];

    // ── 掃描邏輯 ──
    private static SataScanResult ScanAll() => ScanAll(ReadControllers, ReadSataDiskNames, ReadDrives);

    // The production path and injected regressions use the same independent stages.
    internal static SataScanResult ScanAll(Action<Action<SataControllerRow>> readControllers,
        Action<Action<string>> readSataNames, Action<IReadOnlySet<string>, Action<SataDriveRow>> readDrives)
    {
        List<SataControllerRow> controllers = [];
        List<string> names = [];
        List<SataDriveRow> drives = [];
        var controllerStage = ReadStage("Win32_PnPEntity", readControllers, controllers);
        var storageStage = ReadStage("MSFT_PhysicalDisk", readSataNames, names);
        var sataNames = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        var diskStage = ReadStage<SataDriveRow>("Win32_DiskDrive", observe => readDrives(sataNames, observe), drives);
        return new(controllers.ToArray(), drives.ToArray(), [controllerStage, storageStage, diskStage]);
    }

    private static SataScanStage ReadStage<T>(string source, Action<Action<T>> read, List<T> observed)
    {
        try
        {
            read(observed.Add);
            return new(source, FactAvailability.Present, observed.Count, "本次列舉完成");
        }
        catch (Exception ex) { return FailedStage(source, observed.Count, ex); }
    }

    private static SataScanStage FailedStage(string source, int observed, Exception error)
    {
        bool denied = error is UnauthorizedAccessException or SecurityException
            || error is ManagementException { ErrorCode: ManagementStatus.AccessDenied }
            || error is COMException { HResult: unchecked((int)0x80070005) };
        return error is SataEnumerationLimitException limit
            ? new(source, FactAvailability.Unknown, observed, limit.RowLimit ? "達本次4096列合作式上限；範圍不完整" : "達本次5秒合作式預算；範圍不完整")
            : new(source, denied ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError, observed,
                denied ? "存取被拒；範圍不完整" : error is TimeoutException ? "查詢回報逾時；範圍不完整" : "讀取或清理失敗；範圍不完整");
    }

    private static void ReadControllers(Action<SataControllerRow> observe)
    {
        ReadWmi("root\\CIMV2",
            "SELECT Name, Manufacturer, PNPDeviceID, Status FROM Win32_PnPEntity " +
            "WHERE PNPClass='HDC' OR PNPClass='SCSIAdapter'", o =>
        {
            var name = (o["Name"] as string)?.Trim() ?? "";
            if (name.Length == 0 || !(name.Contains("AHCI", StringComparison.OrdinalIgnoreCase)
                || name.Contains("SATA", StringComparison.OrdinalIgnoreCase))) return;
            observe(ProjectController(name, (o["Manufacturer"] as string)?.Trim() ?? "",
                (o["PNPDeviceID"] as string) ?? "", (o["Status"] as string) ?? ""));
        });
    }

    private static void ReadDrives(IReadOnlySet<string> sataNames, Action<SataDriveRow> observe)
    {
        ReadWmi("root\\CIMV2",
            "SELECT Model, SerialNumber, FirmwareRevision, Size, MediaType, PNPDeviceID, InterfaceType FROM Win32_DiskDrive", o =>
        {
            var model = (o["Model"] as string)?.Trim() ?? "(未知)";
            var iface = (o["InterfaceType"] as string)?.Trim() ?? "";
            bool match = sataNames.Contains(model);
            if (!(iface.Equals("IDE", StringComparison.OrdinalIgnoreCase)
                || iface.Equals("SATA", StringComparison.OrdinalIgnoreCase) || match)) return;
            observe(ProjectDrive(model, (o["SerialNumber"] as string)?.Trim() ?? "",
                (o["FirmwareRevision"] as string)?.Trim() ?? "", Convert.ToInt64(o["Size"] ?? 0),
                (o["MediaType"] as string) ?? "", (o["PNPDeviceID"] as string) ?? "", iface, match));
        });
    }

    /// <summary>
    /// 從儲存命名空間取得「匯流排回報 SATA（BusType 11）」的磁碟型號候選集合。
    /// Win32_DiskDrive 的 InterfaceType 在 AHCI 模式下對 SATA 碟多半回報 SCSI，
    /// 同型號不保證同一實體；跨提供者的名稱命中只作盤點線索，不填鏈路或能力值。
    /// </summary>
    private static void ReadSataDiskNames(Action<string> observe)
    {
        ReadWmi(@"\\localhost\ROOT\Microsoft\Windows\Storage",
            "SELECT FriendlyName, BusType FROM MSFT_PhysicalDisk", o =>
        {
            if (Convert.ToUInt16(o["BusType"] ?? 0) != 11) return;
            var friendly = (o["FriendlyName"] as string)?.Trim();
            if (!string.IsNullOrEmpty(friendly)) observe(friendly);
        });
    }

    private static void ReadWmi(string scope, string query, Action<ManagementObject> visit)
    {
        using var searcher = new ManagementObjectSearcher(scope, query,
            new System.Management.EnumerationOptions { Timeout = SourceBudget, Rewindable = false, BlockSize = 1 });
        var clock = Stopwatch.StartNew();
        using var rows = searcher.Get();
        CheckEnumerationBudget(0, clock.Elapsed);
        int seen = 0;
        foreach (ManagementObject row in rows)
        {
            using (row)
            {
                CheckEnumerationBudget(seen, clock.Elapsed);
                seen++;
                visit(row);
            }
        }
        // The enumerator may have fetched the next row before the budget check; no fields are visited.
        // Natural completion after4096 processed rows remains a completed query.
        if (clock.Elapsed >= SourceBudget) throw new SataEnumerationLimitException(false);
    }

    internal static void CheckEnumerationBudget(int rowsRead, TimeSpan elapsed)
    {
        if (rowsRead >= MaximumRowsPerSource) throw new SataEnumerationLimitException(true);
        if (elapsed >= SourceBudget) throw new SataEnumerationLimitException(false);
    }

    // These projections are used by ScanAll; injected tests never instantiate a WMI object.
    internal static SataControllerRow ProjectController(string name, string manufacturer, string pnp, string status) => new()
    {
        Name = name, Manufacturer = manufacturer, VendorId = ExtractPnp(pnp, "VEN_"),
        DeviceId = ExtractPnp(pnp, "DEV_"), Status = status, IsAhci = null, AhciVersion = "未確認",
    };

    internal static SataDriveRow ProjectDrive(string model, string serial, string firmware, long bytes,
        string mediaType, string pnp, string interfaceType, bool sameModelReportedSata) => new()
    {
        Model = model, Serial = serial, Firmware = firmware, CapacityText = FormatSize(bytes),
        MediaType = mediaType, PnpId = pnp, NcqSupport = null,
        EvidenceText = (interfaceType.Equals("SATA", StringComparison.OrdinalIgnoreCase)
            ? "Win32_DiskDrive.InterfaceType 回報 SATA"
            : interfaceType.Equals("IDE", StringComparison.OrdinalIgnoreCase)
                ? "Win32_DiskDrive.InterfaceType 回報 IDE；尚未區分 ATA／SATA"
                : sameModelReportedSata
                    ? "MSFT_PhysicalDisk 有同名 SATA 回報；型號相同未確認同一實體"
                    : "未確認 SATA 來源")
            + "；未讀 SATA 鏈路或 IDENTIFY NCQ 能力，不能由型號、容量或控制器名稱推定。",
    };

    private static string ExtractPnp(string pnp, string prefix)
    {
        int i = pnp.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
        if (i < 0) return "";
        int start = i + prefix.Length;
        int end = pnp.IndexOf('&', start);
        if (end < 0) end = pnp.Length;
        return pnp[start..Math.Min(start + 4, end)];
    }

    private static string FormatSize(long bytes)
    {
        if (bytes <= 0) return "未知";
        double gib = bytes / 1_073_741_824.0;
        return gib >= 1024 ? $"{gib / 1024:F1} TiB" : $"{gib:F0} GiB";
    }
}

// ── 資料型別 ──
public sealed class SataControllerRow
{
    public required string Name         { get; init; }
    public required string Manufacturer { get; init; }
    public required string VendorId     { get; init; }
    public required string DeviceId     { get; init; }
    public required string AhciVersion  { get; init; }
    public required bool?  IsAhci       { get; init; }
    public required string Status       { get; init; }
    public string TypeText => IsAhci switch { true => "AHCI", false => "非 AHCI", null => "未確認" };
    public string EvidenceText => "WMI 控制器名稱盤點；未讀控制器模式與 AHCI 版本，不由廠牌推定。";
}

public sealed class SataDriveRow
{
    public required string Model           { get; init; }
    public required string Serial          { get; init; }
    public required string Firmware        { get; init; }
    public required string CapacityText    { get; init; }
    public required string MediaType       { get; init; }
    public          string Generation      { get; set; } = "未確認";
    public          string NegotiatedSpeed { get; set; } = "未確認";
    public required bool?  NcqSupport      { get; init; }
    public required string PnpId           { get; init; }
    public string NcqText => NcqSupport switch { true => "支援", false => "不支援", null => "未確認" };
    public string EvidenceText { get; init; } = "來源尚未確認";
}

public sealed record SataSpeedRef(string Generation, string RawBandwidth, string TheoreticalMax, string PracticalMax);

internal sealed class SataEnumerationLimitException(bool rowLimit) : Exception
{
    internal bool RowLimit { get; } = rowLimit;
}

internal sealed record SataScanStage(string Source, FactAvailability Availability, int ObservedCount, string Detail)
{
    internal bool Complete => Availability == FactAvailability.Present;
    internal string Text => $"{Source}：{Detail}（本次已觀察候選 {ObservedCount} 筆）";
}

internal sealed record SataScanResult(IReadOnlyList<SataControllerRow> Controllers,
    IReadOnlyList<SataDriveRow> Drives, IReadOnlyList<SataScanStage> Stages)
{
    internal bool Complete => Stages.Count == 3 && Stages.All(s => s.Complete);
    internal string Summary => $"本次已觀察：{Controllers.Count} 個控制器名稱候選、{Drives.Count} 個磁碟候選；"
        + $"來源列舉 {Stages.Count(s => s.Complete)}/3 完成。未列出不代表沒有 SATA 硬體；"
        + "WMI 名稱／介面盤點不證明實際 AHCI 模式、SATA 世代、協商速度或 NCQ 能力。";
    internal string Status => (Complete ? "本次查詢完成；僅涵蓋既有候選範圍。" : "盤點不完整；只保留本次已觀察候選。")
        + string.Join("；", Stages.Select(s => s.Text))
        + "。來源更新時間未知；各來源依序讀取，未保證同拍。同步 WMI 可能阻塞，合作式預算不等於硬取消。";
}

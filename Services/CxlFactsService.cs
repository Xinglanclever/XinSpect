namespace XinSpect;

/// <summary>
/// WP19 CXL 事實：ACPI CEDT 韌體宣告的固定記憶體窗口。表列無 CEDT 時為 NotApplicable；
/// 不以表存在與否推定端點在線，也不把窗口大小當成已安裝或可用記憶體容量。
/// </summary>
public static class CxlFactsService
{
    private const string Category = "系統與軟體";
    private const string Source = "ACPI CEDT 韌體宣告＋CFMWS 結構解碼（不代表裝置在線或實測容量）";

    public static IReadOnlyList<HardwareFact> Collect(DateTimeOffset at, IAcpiTableSource acpi)
    {
        if (!acpi.Available)
            return [new HardwareFact("cxl.cfmws.count", Category, "CXL 固定記憶體窗口", "", "",
                Source, FactTrustLevel.Unknown, false, at, null, FactAvailability.InsufficientPrivilege,
                acpi.UnavailableReason ?? "無法列舉 ACPI 表")];

        var tables = acpi.ReadAll();
        if (!acpi.Available)
            return [new HardwareFact("cxl.cfmws.count", Category, "CXL 固定記憶體窗口", "", "",
                Source, FactTrustLevel.Unknown, false, at, null, FactAvailability.ReadError,
                acpi.UnavailableReason ?? "讀取 ACPI 表時來源失效")];

        byte[]? cedt = null;
        foreach (var table in tables)
        {
            if (table.AsSpan().StartsWith("CEDT"u8))
            {
                cedt = table;
                break;
            }
        }

        if (cedt is null)
        {
            return [new HardwareFact("cxl.cfmws.count", Category, "CXL 固定記憶體窗口", "", "",
                Source, FactTrustLevel.Unknown, false, at, null, FactAvailability.NotApplicable,
                "表列裡沒有 CEDT：韌體未提供 CXL 固定記憶體窗口宣告，無法據此判斷端點是否存在或在線")];
        }

        var windows = CedtDecoder.DecodeCfmws(cedt, out string? unavailableReason);
        if (unavailableReason is not null)
            return [new HardwareFact("cxl.cfmws.count", Category, "CXL 固定記憶體窗口", "無法完整解碼 CEDT 窗口宣告", "個",
                Source, FactTrustLevel.Unknown, false, at, null, FactAvailability.ReadError, unavailableReason)];
        var facts = new List<HardwareFact>
        {
            new("cxl.cfmws.count", Category, "CXL 固定記憶體窗口", windows.Count.ToString(), "個",
                Source, FactTrustLevel.Reported, false, at, windows.Count),
        };
        for (int i = 0; i < windows.Count; i++)
        {
            var w = windows[i];
            facts.Add(new HardwareFact($"cxl.cfmws.{i}", Category, $"CXL 窗口 {i}",
                $"韌體宣告基底 0x{w.BaseHpa:X}・窗口大小 {FormatSize(w.WindowSize)}・交叉 {w.InterleaveWays} 路",
                "", Source, FactTrustLevel.Reported, false, at, (double)w.WindowSize));
        }
        return facts;
    }

    private static string FormatSize(ulong bytes) => bytes switch
    {
        _ when bytes % (1UL << 30) == 0 => $"{bytes >> 30} GiB",
        _ when bytes % (1UL << 20) == 0 => $"{bytes >> 20} MiB",
        _ => $"{bytes} B",
    };
}

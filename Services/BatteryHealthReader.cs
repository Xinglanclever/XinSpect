using System.Management;

namespace XinSpect;

/// <summary>電池健康的唯讀讀取（BT-0002～BT-0004）；只有可確認為同一實例的欄位才形成單一健康樣本。</summary>
/// <remarks>
/// DesignedCapacity／FullChargedCapacity 沿用既有 mWh 單位；CycleCount 是次數，已回報的 0 必須保留。
/// 沒有電池、可選類別未回報、讀取失敗與無法建立單一電池範圍分開處理；不以首列順序配對。
/// </remarks>
public static class BatteryHealthReader
{
    internal enum Field { Design, Full, Cycle }
    internal sealed record Row(string? InstanceName, object? Value);
    internal const int MaximumRows = 64;

    /// <summary>保留既有公開入口；正式 WMI 與測試使用同一個列舉、身份與數值投影。</summary>
    public static (BatteryHealthFactsService.Sample? Sample, string? Reason) TryRead()
        => TryRead(CountBatteries, QueryRows);

    internal static (BatteryHealthFactsService.Sample? Sample, string? Reason) TryRead(
        Func<int> countBatteries, Func<Field, IEnumerable<Row>> query)
    {
        try
        {
            int batteries = countBatteries();
            if (batteries < 0 || batteries > MaximumRows)
                throw new InvalidOperationException("電池計數超出可處理範圍。");
            if (batteries == 0)
                return (new BatteryHealthFactsService.Sample(0, null, null, null), null);
            if (batteries > 1)
                return Unscoped(batteries, "偵測到多顆電池；目前健康欄位是單一電池純量，未選取或聚合任一顆，不發布容量、損耗或循環數值。");

            // Each optional WMI class is materialized completely before any of its values are used.
            // A failed enumeration cannot leave its first row masquerading as a complete result.
            Row[][] groups = [ReadRows(query, Field.Design), ReadRows(query, Field.Full), ReadRows(query, Field.Cycle)];
            if (groups.Any(rows => rows.Length > MaximumRows))
                return Unscoped(batteries, "電池健康查詢超過列數上限；無法確認單一實例，不發布純量數值。");

            string? identity = null;
            foreach (Row[] rows in groups)
            {
                if (rows.Length > 1)
                    return Unscoped(batteries, "電池健康查詢回報多列或重複實例；無法唯一配對，不發布純量數值。");
                foreach (Row? row in rows)
                {
                    if (row is null || string.IsNullOrWhiteSpace(row.InstanceName))
                        return Unscoped(batteries, "電池健康資料缺少 InstanceName；無法確認各欄屬於同一顆電池，不發布純量數值。");
                    if (identity is not null && !string.Equals(identity, row.InstanceName, StringComparison.Ordinal))
                        return Unscoped(batteries, "電池健康資料的 InstanceName 不一致；無法確認各欄屬於同一顆電池，不發布純量數值。");
                    identity = row.InstanceName;
                }
            }

            return (new BatteryHealthFactsService.Sample(batteries,
                Number(groups[0], allowZero: false), Number(groups[1], allowZero: false),
                Number(groups[2], allowZero: true)), null);
        }
        catch (Exception ex)
        {
            return (null, UserFacingError.Describe(ex));
        }
    }

    private static (BatteryHealthFactsService.Sample? Sample, string? Reason) Unscoped(int batteries, string reason)
        => (new BatteryHealthFactsService.Sample(batteries, null, null, null)
            { ScalarUnavailableReason = reason }, null);

    private static Row[] ReadRows(Func<Field, IEnumerable<Row>> query, Field field)
    {
        try
        {
            // One extra row detects truncation; Take disposes the production iterator on the cap.
            return query(field).Take(MaximumRows + 1).ToArray();
        }
        catch
        {
            // Preserve the existing optional-class policy: an unavailable class leaves its field
            // unknown. The whole failed enumeration is discarded, including any earlier row.
            return [];
        }
    }

    private static long? Number(Row[] rows, bool allowZero)
    {
        if (rows.Length != 1 || rows[0].Value is not { } raw) return null;
        try
        {
            long value = Convert.ToInt64(raw);
            return value > 0 || (allowZero && value == 0) ? value : null;
        }
        catch { return null; }
    }

    private static int CountBatteries()
    {
        using var searcher = new ManagementObjectSearcher("root\\CIMV2", "SELECT Name FROM Win32_Battery");
        using var rows = searcher.Get();
        int count = 0;
        foreach (ManagementObject row in rows)
        {
            using (row)
            {
                if (++count > MaximumRows)
                    throw new InvalidOperationException("電池計數超出列數上限。");
            }
        }
        return count;
    }

    private static IEnumerable<Row> QueryRows(Field field)
    {
        var (className, property) = field switch
        {
            Field.Design => ("BatteryStaticData", "DesignedCapacity"),
            Field.Full => ("BatteryFullChargedCapacity", "FullChargedCapacity"),
            Field.Cycle => ("BatteryCycleCount", "CycleCount"),
            _ => throw new ArgumentOutOfRangeException(nameof(field)),
        };
        using var searcher = new ManagementObjectSearcher("root\\WMI", $"SELECT InstanceName, {property} FROM {className}");
        using var rows = searcher.Get();
        foreach (ManagementObject row in rows)
        {
            using (row)
                yield return new Row(row["InstanceName"] as string, row[property]);
        }
    }
}

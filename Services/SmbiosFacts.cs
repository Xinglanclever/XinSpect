namespace XinSpect;

/// <summary>
/// SMBIOS 結構 → 型別化事實。
/// </summary>
/// <remarks>
/// 位移全部照 SMBIOS 規格寫死並在註解與 <see cref="VerifyFact.Method"/> 裡標明，
/// 這樣測試（與日後看程式的人）核對得動。既有的 <c>SmbiosService</c> 產出的是給人看的字串列；
/// 這裡產出的是給規則做算術的數值，兩者刻意分開——把格式化過的字串再解析回數字是這類程式
/// 最常見的爛法。
/// <para>
/// 每個欄位在取用前都先確認結構長度夠：SMBIOS 2.3 的 Type 17 只到 +0x1A，
/// 擴充容量（+0x1C）與實際運行速度（+0x20）是後來的版本才加的。長度不夠就當那個事實不存在，
/// 不要讀出界，也不要拿 0 充數。
/// </para>
/// </remarks>
public static class SmbiosFacts
{
    // Type 17（Memory Device）欄位位移
    private const int DimmMinimumLength = 0x15; // SMBIOS 2.1 的完整早期格式區
    private const int DimmSize = 0x0C;          // word：bit15 0＝MB、1＝KB；0x7FFF＝改看擴充容量
    private const int DimmSpeed = 0x15;         // word：標稱速度 MT/s
    private const int DimmManufacturer = 0x17;  // 字串索引
    private const int DimmSerial = 0x18;        // 字串索引
    private const int DimmPart = 0x1A;          // 字串索引
    private const int DimmExtendedSize = 0x1C;  // dword：MB（SMBIOS 2.7+）
    private const int DimmConfigured = 0x20;    // word：實際運行速度 MT/s（SMBIOS 2.7+）

    // Type 16（Physical Memory Array）欄位位移
    private const int ArrayErrorCorrection = 0x06;  // byte：3=無 4=同位元 5=單位元ECC 6=多位元ECC 7=CRC
    private const int ArrayMaxCapacity = 0x07;  // dword：KB
    private const int ArrayDeviceCount = 0x0D;  // word：插槽數

    // Type 17（Memory Device）ECC 相關
    private const int DimmTotalWidth = 0x08;    // word：含 ECC 的總資料寬度(bits)；0xFFFF=未知
    private const int DimmDataWidth = 0x0A;     // word：不含 ECC 的資料寬度(bits)；0xFFFF=未知

    public static List<VerifyFact> From(IEnumerable<SmbiosStruct> structs, DateTime now)
    {
        var list = new List<VerifyFact>();
        var all = structs as IList<SmbiosStruct> ?? structs.ToList();

        // 先區分已知空槽、已知容量與未解列；後段身分欄位不是母集合的門檻。
        var devices = all.Where(s => s.Type == 17)
            .Select(s => (Struct: s, Size: SizeMiB(s))).ToList();
        var dimms = devices.Where(d => d.Size is > 0).Select(d => d.Struct).ToList();
        bool populationKnown = devices.All(d => d.Size.HasValue);
        if (dimms.Count > 0)
        {
            if (populationKnown)
                list.Add(Number(FactId.DimmCount, dimms.Count, "", "SMBIOS Type 17 逐筆計數（容量非 0）", now));
            if (Strings(FactId.DimmManufacturers, dimms, DimmManufacturer, now, populationKnown) is { } makers)
                list.Add(makers);
            if (Strings(FactId.DimmSerials, dimms, DimmSerial, now, populationKnown) is { } serials)
                list.Add(serials);
            if (Strings(FactId.DimmPartNumbers, dimms, DimmPart, now, populationKnown) is { } parts)
                list.Add(parts);
            if (populationKnown)
                list.Add(Number(FactId.DimmSizeTotalMiB, devices.Sum(d => d.Size!.Value), "MiB",
                    $"SMBIOS Type 17 +0x{DimmSize:X2}／+0x{DimmExtendedSize:X2} 加總", now));

            // 一台機器可能插著速度不同的模組；取最高的當「標稱」，因為那才是被降下來的那一邊。
            uint rated = dimms.Max(d => SmbiosService.EffectiveSpeed(d, DimmSpeed, 0x54));
            if (rated > 0)
                list.Add(Number(FactId.DimmSpeedMts, rated, "MT/s", $"SMBIOS Type 17 +0x{DimmSpeed:X2}", now));

            var withConfigured = dimms.Where(d => d.Length > DimmConfigured + 1).ToList();
            if (withConfigured.Count > 0)
            {
                uint cur = withConfigured.Max(d => SmbiosService.EffectiveSpeed(d, DimmConfigured, 0x58));
                if (cur > 0)
                    list.Add(Number(FactId.DimmConfiguredMts, cur, "MT/s",
                        $"SMBIOS Type 17 +0x{DimmConfigured:X2}", now));
            }
        }

        var array = all.FirstOrDefault(s => s.Type == 16 && s.Length > ArrayDeviceCount + 1);
        if (array is not null)
        {
            uint legacyMax = array.DwordAt(ArrayMaxCapacity);
            double? maximum = legacyMax == 0x80000000
                ? array.Length >= 0x17 ? BitConverter.ToUInt64(array.Data, 0x0F) / (1024.0 * 1024) : null
                : legacyMax / 1024.0;
            if (maximum is > 0)
                list.Add(Number(FactId.ArrayMaxCapacityMiB, maximum.Value, "MiB",
                    "SMBIOS Type 16 最大容量：KB@0x07 或擴充 bytes@0x0F", now));
            list.Add(Number(FactId.ArraySlotCount, array.WordAt(ArrayDeviceCount), "",
                $"SMBIOS Type 16 +0x{ArrayDeviceCount:X2}", now));

            // ECC 一致性(R-MEM-05)需要兩邊:陣列宣稱的錯誤更正型別,與模組實際有沒有 ECC 位元。
            if (array.Length > ArrayErrorCorrection)
                list.Add(Number(FactId.MemEccType, array.ByteAt(ArrayErrorCorrection), "",
                    $"SMBIOS Type 16 +0x{ArrayErrorCorrection:X2}（錯誤更正型別碼）", now));
        }

        // 模組是否帶 ECC 位元:任一條的總寬度 > 資料寬度(如 72 vs 64)即有 ECC 位元。
        // 兩者皆非 0xFFFF(未知)才判得出;全部未知就不產出這個事實,讓規則判「無法判定」。
        var widthKnown = dimms.Where(d => d.Length > DimmDataWidth + 1
            && d.WordAt(DimmTotalWidth) is not (0 or 0xFFFF)
            && d.WordAt(DimmDataWidth) is not (0 or 0xFFFF)
            && d.WordAt(DimmTotalWidth) >= d.WordAt(DimmDataWidth)).ToList();
        if (widthKnown.Count > 0)
        {
            bool eccBits = widthKnown.Any(d => d.WordAt(DimmTotalWidth) > d.WordAt(DimmDataWidth));
            if (eccBits || (populationKnown && widthKnown.Count == dimms.Count))
                list.Add(Number(FactId.MemEccBitsPresent, eccBits ? 1 : 0, "",
                    $"SMBIOS Type 17 +0x{DimmTotalWidth:X2} 總寬度 vs +0x{DimmDataWidth:X2} 資料寬度", now));
        }
        return list;
    }

    /// <summary>
    /// Type 17 +0x0C 的容量：bit15 為 0 時單位是 MB、為 1 時是 KB；
    /// 值為 0x7FFF 代表容量放在 +0x1C 的擴充欄位（單位 MB）；0 是已知空槽，null 是未解。
    /// </summary>
    private static double? SizeMiB(SmbiosStruct d)
    {
        if (d.Length < DimmMinimumLength) return null;
        ushort raw = d.WordAt(DimmSize);
        if (raw == 0) return 0;
        if (raw == 0xFFFF) return null;
        if (raw == 0x7FFF)
        {
            if (d.Length <= DimmExtendedSize + 3) return null;
            uint extended = d.DwordAt(DimmExtendedSize) & 0x7FFFFFFF;
            return extended > 0 ? extended : null;
        }
        double size = (raw & 0x8000) != 0 ? (raw & 0x7FFF) / 1024.0 : raw;
        return size > 0 ? size : null;
    }

    /// <summary>逐條字串保留位置；任一模組缺欄位或值就省略該身份事實，不讓佔位符進入判定。</summary>
    private static VerifyFact? Strings(FactId id, List<SmbiosStruct> dimms, int offset,
        DateTime now, bool populationKnown)
    {
        var parts = new List<string>();
        foreach (var d in dimms)
        {
            if (d.Length <= offset) return null;
            string s = (d.GetString(d.ByteAt(offset)) ?? "").Trim();
            if (s.Length == 0) return null;
            parts.Add(s);
        }
        return new(id, FactCatalog.Name(id), string.Join("|", parts), null, "",
            FactSource.Smbios, $"SMBIOS Type 17 +0x{offset:X2}（字串索引）"
                + (populationKnown ? "" : "；僅已知正容量模組，容量母集合未完整"), false,
            FactTrust.FirmwareReported, now);
    }

    private static VerifyFact Number(FactId id, double n, string unit, string method, DateTime now)
        => new(id, FactCatalog.Name(id),
            n.ToString("0.##") + (unit.Length > 0 ? " " + unit : ""), n, unit,
            FactSource.Smbios, method, false, FactTrust.FirmwareReported, now);
}

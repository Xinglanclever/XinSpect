namespace XinSpect;

/// <summary>ATA IDENTIFY DEVICE 解出來的識別資料。</summary>
/// <param name="RotationRate">
/// 標稱轉速（word 217）：<c>1</c>＝非旋轉裝置、<c>0x0401–0xFFFE</c>＝實際轉速 rpm、
/// <c>0</c> 與 <c>0xFFFF</c>＝未回報。**未回報就是未回報**，不要推論成任何一種。
/// </param>
public sealed record AtaIdentifyInfo(
    string Model,
    string Firmware,
    string Serial,
    ulong TotalLba,
    ushort RotationRate,
    int AcsMajorVersion,
    bool DownloadMicrocodeSupported = false,
    bool DownloadMicrocodeDmaSupported = false,
    bool CommandSetSupportValid = false,
    bool AdditionalSupportValid = false)
{
    /// <summary>規格明訂 <c>0x0001</c> 代表非旋轉裝置（固態）。</summary>
    public bool IsSolidState => RotationRate == 1;

    /// <summary>有標稱轉速才算機械碟；未回報與保留值都不算。</summary>
    public bool IsMechanical => RotationRate is >= 0x0401 and <= 0xFFFE;

    public long LogicalSectorBytes { get; init; } = 512;
    public long PhysicalSectorBytes { get; init; } = 512;

    /// <summary>當前可定址容量（十進位 GB，依 IDENTIFY 的邏輯磁區大小換算）。</summary>
    public double CapacityGB => TotalLba * (double)LogicalSectorBytes / 1_000_000_000;

    /// <summary>
    /// 韌體更新命令能力：有效來源欄位的支援位為真才為真；兩個欄位都有效且皆為假才是明確的假。
    /// 原始支援布林仍保留讀到的位元，但無效欄位不能支持能力判定。其餘回 <c>null</c>。
    /// </summary>
    public bool? FirmwareUpdateCapability =>
        (CommandSetSupportValid && DownloadMicrocodeSupported) || (AdditionalSupportValid && DownloadMicrocodeDmaSupported)
            ? true
            : CommandSetSupportValid && AdditionalSupportValid
                ? false
                : null;
}

/// <summary>
/// IDENTIFY DEVICE（256 words＝512 位元組）的解碼器。純函式，零硬體相依。
/// </summary>
/// <remarks>
/// 讀取端是 <c>StorageSmartService.TryReadAtaIdentify</c>（走 SMART_RCV_DRIVE_DATA ＋ 0xEC 簽章，
/// 並經 <see cref="DiskIo"/> 的看門狗）。這裡只負責把位元組變成值。
/// <para>
/// <b>最重要的一條規則</b>：整片 0 必須判成「讀不到」。部分 USB 外接盒與 RAID 控制器不轉送
/// ATA 指令，回的就是一片 0；若把它解成「標稱轉速 0」，驗機規則就會據此推出「這是固態碟」
/// 這種憑空捏造的結論——那正是這類工具最容易騙人的地方。判斷依據取型號字串：
/// 任何真實裝置都會回報型號。
/// </para>
/// </remarks>
public static class AtaIdentify
{
    public const int DataSize = 512;

    private const int WordSerial = 10;      // 10 words＝20 字元
    private const int WordFirmware = 23;    // 4 words＝8 字元
    private const int WordModel = 27;       // 20 words＝40 字元
    private const int WordLba28 = 60;       // dword：28 位元可定址磁區數（舊上限）
    private const int WordCommandSetSupport = 83; // bit0＝DOWNLOAD MICROCODE 支援
    private const int WordAdditionalSupport = 69; // bit8＝DOWNLOAD MICROCODE DMA 支援
    private const int WordTranslationFieldsValid = 53; // bit1＝words 70:64 有效（含 word 69）
    private const int WordVersion = 80;     // 主要版本位元圖
    private const int WordLba48 = 100;      // 4 words：48 位元可定址磁區數
    private const int WordRotation = 217;   // 標稱轉速

    [SpecRef("ATA/ATAPI Command Set（ACS）IDENTIFY DEVICE：word 53 bit1＝words 70:64 valid、word 69 bit8＝Download Microcode DMA supported、word 83 bit0＝Download Microcode supported、word 217＝nominal media rotation rate；Windows SDK 10.0.28000.0 km/ata.h")]
    public static AtaIdentifyInfo? Decode(byte[] d)
    {
        if (d is null || d.Length < DataSize) return null;

        string model = AtaString(d, WordModel, 20);
        if (model.Length == 0) return null;   // 一片 0／未轉送指令 → 讀不到，不是「轉速 0」

        // words 100–103 是 64 位元欄位，但規格只定義低 48 位元，高位必須遮掉
        ulong lba48 = BitConverter.ToUInt64(d, WordLba48 * 2) & 0x0000_FFFF_FFFF_FFFFul;
        uint lba28 = BitConverter.ToUInt32(d, WordLba28 * 2);

        ushort word53 = BitConverter.ToUInt16(d, WordTranslationFieldsValid * 2);
        ushort word69 = BitConverter.ToUInt16(d, WordAdditionalSupport * 2);
        ushort word83 = BitConverter.ToUInt16(d, WordCommandSetSupport * 2);
        var geometry = DecodeSectorGeometry(d);

        return new AtaIdentifyInfo(
            model,
            AtaString(d, WordFirmware, 4),
            AtaString(d, WordSerial, 10),
            lba48 > 0 ? lba48 : lba28,
            BitConverter.ToUInt16(d, WordRotation * 2),
            HighestVersionBit(BitConverter.ToUInt16(d, WordVersion * 2)),
            (word83 & 0x0001) != 0,
            (word69 & 0x0100) != 0,
            ((word83 >> 14) & 0x0003) == 0x0001,
            (word53 & 0x0002) != 0)
        {
            LogicalSectorBytes = geometry.LogicalBytes,
            PhysicalSectorBytes = geometry.PhysicalBytes,
        };
    }

    // Shared by typed IDENTIFY and SMART rows; invalid word106 retains the established 512-byte fallback.
    internal readonly record struct SectorGeometry(long LogicalBytes, long PhysicalBytes);

    internal static SectorGeometry DecodeSectorGeometry(byte[] d)
    {
        ushort word106 = BitConverter.ToUInt16(d, 106 * 2);
        long logical = 512;
        if ((word106 & 0xD000) == 0x5000)
        {
            uint words = BitConverter.ToUInt32(d, 117 * 2);
            if (words > 256) logical = words * 2L;
        }
        int exponent = (word106 & 0xE000) == 0x6000 ? word106 & 0x000F : 0;
        return new SectorGeometry(logical, logical * (1L << exponent));
    }

    /// <summary>ATA 的字串欄位以 word 為單位交換位元組（規格如此，不是誰寫錯了）。</summary>
    private static string AtaString(byte[] d, int firstWord, int words)
    {
        var chars = new char[words * 2];
        for (int i = 0; i < words; i++)
        {
            chars[i * 2] = (char)d[(firstWord + i) * 2 + 1];
            chars[i * 2 + 1] = (char)d[(firstWord + i) * 2];
        }
        return new string(chars).Trim('\0', ' ');
    }

    /// <summary>word 80 是版本位元圖；取最高設定位元。0 與 0xFFFF 都是未回報。</summary>
    internal static int HighestVersionBit(ushort word80)
    {
        if (word80 is 0 or 0xFFFF) return 0;
        int highest = 0;
        for (int bit = 1; bit <= 15; bit++)
            if ((word80 & (1 << bit)) != 0) highest = bit;
        return highest;
    }
}

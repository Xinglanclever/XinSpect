namespace XinSpect;

/// <summary>FPDT 的階段識別；秒數為 null 表示目前來源沒有可解讀的目標效能紀錄。</summary>
/// <param name="Phase">階段名稱（Firmware Basic Boot 等，原文不譯）。</param>
/// <param name="FirmwareSeconds">秒數；null 不代表 0 秒或目標紀錄不存在。</param>
public sealed record FpdtPhase(string Phase, double? FirmwareSeconds);

/// <summary>FPDT 開機效能指標的可見性：<c>fw.fpdt.post</c>。</summary>
/// <remarks>
/// ACPI FPDT 主表在標準 36B 表頭之後放 pointer records，不是內嵌 FBPT。
/// record header 是 u16 type、u8 length、u8 revision；type 0 的 16B record
/// 在 +8 放實體 FBPT 位址。FBPT 另有 8B 表頭，其 Basic Boot runtime record 是 type 2。
/// 出處：Linux ACPICA include/acpi/actbl1.h，commit
/// 693c2e04e3f1d4c59af236e1211b7b8cb165a790，L1499–1522、L1545–1577。
/// IAcpiTableSource 不提供該實體指標對應的 FBPT payload；本服務不解參照、不讀實體記憶體，
/// 也不把位址或來源不可見換算成秒數。韌體自報的時長與 OS 開機耗時仍是不同量測點。
/// </remarks>
public static class AcpiFpdtFactsService
{
    private const string Cat = "韌體";

    /// <summary>FW-024 FPDT 韌體 POST 時長。</summary>
    public const string PostKey = "fw.fpdt.post";
    /// <summary>主表簽章。</summary>
    public const string TableSignature = "FPDT";
    /// <summary>由實體指標指向的獨立開機效能表簽章。</summary>
    public const string BootPerformanceSignature = "FBPT";
    /// <summary>獨立 FBPT 內的 Basic Boot runtime record 類型，本接縫不解碼其 payload。</summary>
    public const uint TypeBasicBoot = 0x00000002;
    /// <summary>Performance Record Structure 表頭：u16 type＋u8 length＋u8 revision。</summary>
    public const int RecordHeaderLength = 4;
    /// <summary>Basic Boot runtime record 表頭後的 reserved 4B＋五個 u64 時間欄位；本接縫不解碼。</summary>
    public const int BasicBootFixedLength = 44;

    /// <summary>
    /// 辨識標準 FPDT 的 Basic Boot pointer；僅有 pointer 時回一筆 null 秒數的階段。
    /// 缺表、沒有 boot pointer 或結構損壞回空；需區分原因的呼叫端使用 Collect。
    /// 本方法不把獨立 FBPT 當成 FPDT 主表的 inline payload。
    /// </summary>
    [SpecRef("Linux ACPICA include/acpi/actbl1.h@693c2e04e3f1d4c59af236e1211b7b8cb165a790 L1499–1522: FPDT record header4, type0 boot pointer16, address u64@8; L1566–1577: Basic Boot payload is not part of FPDT")]
    public static IReadOnlyList<FpdtPhase> Decode(byte[]? table)
    {
        var pointers = InspectPointers(table);
        return pointers.Issue is null && pointers.Boot
            ? [new FpdtPhase("Firmware Basic Boot", null)]
            : [];
    }

    private static (bool Boot, bool S3, bool Other, string? Issue) InspectPointers(byte[]? table)
    {
        if (table is null || table.Length < AcpiTable.HeaderLength ||
            !table.AsSpan(0, 4).SequenceEqual("FPDT"u8))
            return (false, false, false, "FPDT 表頭不足 36 bytes 或簽章不符");
        if (!AcpiTable.TryParseHeader(table, out var header) ||
            header.Length < AcpiTable.HeaderLength || header.Length > table.Length)
            return (false, false, false, "FPDT 宣告長度超出目前表位元組或短於標準表頭");
        if (!header.ChecksumValid)
            return (false, false, false, "FPDT 宣告範圍的校驗和不符");

        int length = (int)header.Length;
        bool boot = false, s3 = false, other = false;
        int offset = AcpiTable.HeaderLength;
        while (offset < length)
        {
            int remaining = length - offset;
            if (remaining < RecordHeaderLength)
                return (false, false, false, "FPDT 尾端不足 4B record header");
            ushort type = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(table.AsSpan(offset, 2));
            int recordLength = table[offset + 2];
            if (recordLength < RecordHeaderLength || recordLength > remaining)
                return (false, false, false, "FPDT record length 小於 4B 或超出宣告表尾");
            if (type is 0 or 1)
            {
                if (recordLength < 16)
                    return (false, false, false, "FPDT pointer record 不足固定 16B");
                // 只辨識 pointer 種類；+8 的實體位址不解參照，也不當作時間。
                if (type == 0) boot = true;
                else s3 = true;
            }
            else other = true; // 未知 record 只按已驗證的 length 略過。
            offset += recordLength;
        }
        return (boot, s3, other, null);
    }

    /// <summary>缺表是不適用；有效 boot pointer 的目標 payload 未由目前來源提供時不出秒數。</summary>
    public static HardwareFact Collect(IAcpiTableSource acpi, DateTimeOffset at)
    {
        if (!acpi.Available)
            return Unavailable(at, FactAvailability.InsufficientPrivilege,
                (acpi.UnavailableReason ?? "無法列舉 ACPI 表") + "——讀不到就是不猜 POST 時長");

        var tables = acpi.ReadAll();
        if (!acpi.Available)
            return Unavailable(at, FactAvailability.ReadError,
                (acpi.UnavailableReason ?? "讀取 ACPI 表時來源失效") + "——讀不到就是不猜 POST 時長");

        byte[]? fpdt = null;
        foreach (var t in tables)
            if (t.Length >= 4 && t.AsSpan(0, 4).SequenceEqual("FPDT"u8))
            {
                fpdt = t;
                break;
            }

        if (fpdt is null)
            return Unavailable(at, FactAvailability.NotApplicable,
                "本平台無 FPDT（Firmware Performance Data Table）——不適用，不是 0 秒。" +
                "沒有這張表與「POST 花了 0 秒」是天差地別：前者是韌體沒提供，" +
                "後者是一個可看見的訊號；兩者不可互相冒充");

        var pointers = InspectPointers(fpdt);
        if (pointers.Issue is not null)
            return Unavailable(at, FactAvailability.ReadError, pointers.Issue + "——結構不完整，不推論紀錄缺席或秒數");
        if (pointers.Boot)
            return Unavailable(at, FactAvailability.NotSupported,
                "FPDT 已提供 Firmware Basic Boot pointer（類型 0），但目前 IAcpiTableSource 接縫不提供" +
                "該實體指標對應的 FBPT payload；本版未解參照，無法計算秒數，不以 0 秒代替。" +
                "韌體自報的時長與作業系統觀察的開機時長是不同的量測點；本項不定義「幾秒才算慢」");
        if (pointers.Other)
            return Unavailable(at, FactAvailability.NotSupported,
                "FPDT 未列類型 0 boot pointer，含本版未識別的 record 類型；不推測目標 payload 或秒數");
        return Unavailable(at, FactAvailability.NotApplicable, pointers.S3
            ? "FPDT 只有 S3 Performance Table pointer（類型 1），未列 Basic Boot pointer；不出 POST 秒數"
            : "FPDT 宣告範圍沒有 pointer records，未列 Basic Boot pointer；缺席就不出值，不是 0 秒");
    }

    private static HardwareFact Unavailable(DateTimeOffset at, FactAvailability availability, string reason)
        => new(PostKey, Cat, "FPDT 韌體開機階段", "", "", "ACPI FPDT／FBPT（唯讀）",
            FactTrustLevel.Unknown, false, at, null, availability, reason);
}

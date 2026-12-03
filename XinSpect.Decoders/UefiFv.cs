using System;
using System.Collections.Generic;
using System.Text;

namespace XinSpect;

/// <summary>FFS 檔案裡一個區段（section）的解碼結果。<see cref="Extra"/> 是補充說明（例如 GUID_DEFINED 的引擎名與資料位移）。</summary>
/// <summary>
/// 一個區段的解碼結果。<see cref="DataOffset"/> 是<b>區段資料在整份輸入裡的位元組位移</b>
/// （略過完整區段表頭之後的起點；GUID_DEFINED依DataOffset）。它存在的理由是：有些區段的內容需要交給別的解碼器
/// ——例如 PE32 區段要交給 <see cref="PeInspect"/>——而那些解碼器要的是位元組，
/// 不是給人看的字串。
/// </summary>
public sealed record UefiFvSection(string TypeName, ulong Size, string? Extra, ulong DataOffset)
{
    /// <summary>共通表頭長度：一般為4，ExtendedSize格式為8；舊初始化方式維持一般表頭。</summary>
    public int CommonHeaderSize { get; init; } = 4;
}

/// <summary>只描述已提供 FFS 內的頂層區段串流，不代表 FV／全映像掃描或巢狀內容完整。</summary>
public enum UefiSectionWalkStatus { Unknown, Complete, Stopped, NotApplicable }

/// <summary>FV 頂層的一個 FFS 檔案。<see cref="UiName"/> 來自 USER_INTERFACE 區段（UTF-16LE），沒有就為 null。</summary>
public sealed record UefiFvFile(
    string Guid, string TypeName, ulong Size, bool HeaderChecksumOk, bool Deleted,
    string? UiName, IReadOnlyList<UefiFvSection> Sections)
{
    /// <summary>舊建構方式保留 Unknown；RAW FFS 沒有區段串流，為 NotApplicable。</summary>
    public UefiSectionWalkStatus SectionWalkStatus { get; init; }
    /// <summary>早停時的固定、有界原因；已解碼的 prefix 仍保留在 Sections。</summary>
    public string? SectionStopReason { get; init; }
}

/// <summary>一個韌體磁碟區（FV）的解碼結果。<see cref="SkippedCount"/> 是 FFS 表頭／長度截斷或損壞造成的早停數；
/// <see cref="ChecksumMismatchCount"/> 是表頭校驗和不符合規格的檔案數——如實呈現，不拒收也不掩蓋。
/// <see cref="ExtHeader"/> 只代表非零 ExtHeaderOffset 宣告；無效延伸表頭由 FileWalkComplete／FileStopReason 表達。</summary>
public sealed record UefiFvInfo(
    int Index, ulong Offset, string FileSystemGuid, ulong Length, int Revision,
    int FileCount, int SkippedCount, int ChecksumMismatchCount, bool HeaderChecksumOk, bool ExtHeader,
    IReadOnlyList<UefiFvFile> Files)
{
    /// <summary>本 FV 內 FFS 容器走訪的覆蓋；legacy 未提供為 null，不推論完整。</summary>
    public bool? FileWalkComplete { get; init; }
    public string? FileStopReason { get; init; }
}

/// <summary>僅限輸入位元組的 8-byte 對齊頂層候選；不代表巢狀 FV 或 FFS 內容完整。</summary>
public sealed record UefiFvScanResult(IReadOnlyList<UefiFvInfo> Volumes, bool ScanComplete,
    int CandidatesSeen, ulong? StopOffset, string? StopReason)
{
    public string Description => ScanComplete
        ? "頂層 FV 候選掃描完成（8-byte 對齊；已辨識 FV 內部不重掃）"
        : $"頂層 FV 候選掃描早停於 0x{StopOffset:X}；已見 {CandidatesSeen} 個候選、保留 {Volumes.Count} 個 FV；"
            + (StopReason is { Length: > 0 } reason ? reason[..Math.Min(160, reason.Length)] : "原因未知")
            + "；後續未掃描，總數未知";
}

/// <summary>
/// UEFI 韌體磁碟區（FV）與 FFS 檔案／區段的純解碼器：輸入一段唯讀讀回的內容（BIOS 區或使用者提供的映像），
/// 輸出可導覽的 FV → FFS 檔案 → 區段樹（GUID、型別、位移、大小）。
/// </summary>
/// <remarks>
/// <para>
/// <b>這個解碼器做什麼、不做什麼：</b>它只回答「這段內容依 UEFI PI 規格長成什麼結構」。
/// GUID_DEFINED／COMPRESSION 區段<b>只列出、不解壓</b>——解壓是另一件事，需要引入解壓引擎；
/// 解不開的位元組如實標示（略過數、校驗和不符數），不猜、不用 0 補齊。
/// 結構存在與否不構成對韌體真偽的判決。
/// </para>
/// <para>
/// <b>區段／檔案型別的未收錄原則：</b>型別對照表只收錄有把握的子集，未收錄的代碼一律顯示原始
/// 16 進位（「未收錄 (0xXX)」），不猜名字——與 PciKnowledge 的處理同一條規矩。
/// </para>
/// </remarks>
public static class UefiFv
{
    /// <summary>'_FVH' 簽章（SIGNATURE_32('_','F','V','H')＝0x4856465F；記憶體位元組序＝5F 46 56 48），在 FV 標頭位移 0x28。</summary>
    public const uint FvhSignature = 0x4856465F;

    /// <summary>FFS 狀態位元（erase polarity 處理<b>之後</b>的意義）。</summary>
    public const byte StateHeaderConstruction = 0x01;
    public const byte StateHeaderValid = 0x02;
    public const byte StateDataValid = 0x04;
    public const byte StateDeleted = 0x10;
    public const byte StateHeaderInvalid = 0x20;

    /// <summary>FFS 屬性：FFS3 大檔（Size 欄為 0xFFFFFF 時改讀 ExtendedSize u64）。</summary>
    public const byte FileAttribLargeFile = 0x01;

    /// <summary>FFS 檔案型別：FFS_PAD（對齊填充，不列為檔案）。</summary>
    public const byte FileTypePad = 0xF0;

    /// <summary>區段型別：使用者介面名（UTF-16LE）、GUID_DEFINED、COMPRESSION、FIRMWARE_VOLUME_IMAGE。</summary>
    public const byte SectTypeCompression = 0x01;
    public const byte SectTypeGuidDefined = 0x02;
    public const byte SectTypeUserInterface = 0x15;
    public const byte SectTypeFvImage = 0x17;

    /// <summary>LZMA 自訂解壓 GUID（EDK II 慣例）：GUID_DEFINED 區段引用它時只標名，不展開資料。</summary>
    public static readonly Guid GuidLzmaCustomDecompress = new("EE4E5898-3914-4259-9D6E-DC7BD79403CF");

    /// <summary>CRC32 引導抽取 GUID（PI Spec 定義的標準引導引擎之一）。</summary>
    public static readonly Guid GuidCrc32GuidedSection = new("FC1BCDB0-7D31-49AA-936A-A4600D9DD083");

    /// <summary>GUID 的 16 位元組二進位轉標準文字形（前 3 欄位小端序由 Guid 建構子處理；統一大寫，與專案其他 GUID 輸出一致）。</summary>
    [SpecRef("UEFI Specification 2.10 Appendix A（GUID 的混合端序文字形）；.NET Guid(byte[]) 依同樣的端序規則解讀前 3 欄位")]
    public static string FormatGuid(byte[] raw16) => new Guid(raw16).ToString().ToUpperInvariant();

    [SpecRef("UEFI PI Specification, Vol. 3, §2.1.4 EFI_FFS_FILE_HEADER.Type 的檔案型別表；未收錄代碼如實顯示原始值，不猜名稱")]
    public static string FileTypeName(byte type) => type switch
    {
        0x01 => "RAW",
        0x02 => "FREEFORM",
        0x03 => "SECURITY_CORE",
        0x04 => "PEI_CORE",
        0x05 => "DXE_CORE",
        0x06 => "PEIM",
        0x07 => "DRIVER",
        0x08 => "COMBINED_PEIM_DRIVER",
        0x09 => "APPLICATION",
        0x0A => "SMM",
        0x0B => "FIRMWARE_VOLUME_IMAGE",
        0x0C => "COMBINED_SMM_DXE",
        0x0D => "SMM_CORE",
        0xF0 => "FFS_PAD",
        _ => $"未收錄 (0x{type:X2})",
    };

    [SpecRef("UEFI PI Specification, Vol. 3, §2.1.5 EFI_COMMON_SECTION_HEADER.Type 的區段型別表；未收錄代碼如實顯示原始值")]
    public static string SectionTypeName(byte type) => type switch
    {
        0x01 => "COMPRESSION",
        0x02 => "GUID_DEFINED",
        0x03 => "DISPOSABLE",
        0x10 => "PE32",
        0x11 => "PIC",
        0x12 => "TE",
        0x13 => "DXE_DEPEX",
        0x14 => "VERSION",
        0x15 => "USER_INTERFACE",
        0x16 => "COMPATIBILITY16",
        0x17 => "FIRMWARE_VOLUME_IMAGE",
        0x18 => "FREEFORM_SUBTYPE_GUID",
        0x19 => "RAW",
        0x1B => "PEI_DEPEX",
        0x1C => "SMM_DEPEX",
        _ => $"未收錄 (0x{type:X2})",
    };

    /// <summary>
    /// 在一段內容裡依序找出 FV 並解碼頂層結構。找不到任何 '_FVH' 標記時回空清單——
    /// 「沒有找到」是如實的答案，不是錯誤。
    /// </summary>
    [SpecRef("UEFI PI Specification, Vol. 3, §2.1.1 EFI_FIRMWARE_VOLUME_HEADER（ZeroVector/FileSystemGuid/FvLength/Signature/Attributes/HeaderLength/Checksum/ExtHeaderOffset/BlockMap；"
           + "Checksum 欄使標頭所有 u16 總和為 0）；§2.1.2 EFI_FIRMWARE_VOLUME_EXT_HEADER（FvName＋ExtHeaderSize，檔案從延伸標頭之後開始）")]
    public static IReadOnlyList<UefiFvInfo> DecodeFvs(byte[] data) => DecodeFvsDetailed(data).Volumes;

    /// <summary>8-byte 對齊的頂層 FV 候選掃描；保留 prefix 與早停，不掃描已辨識 FV 內部的巢狀內容。</summary>
    [SpecRef("UEFI PI Specification Vol.3 §2.1.1 EFI_FIRMWARE_VOLUME_HEADER：Signature @0x28、FvLength、HeaderLength；本版保守停止於無效候選，不恢復掃描")]
    public static UefiFvScanResult DecodeFvsDetailed(byte[] data)
    {
        var result = new List<UefiFvInfo>();
        ulong pos = 0;
        int index = 0;
        int candidates = 0;
        while (pos + 0x2C <= (ulong)data.Length)
        {
            if (BitConverter.ToUInt32(data, (int)pos + 0x28) != FvhSignature)
            {
                pos += 8; // FV 以 8 位元組對齊；掃描也以 8 為步長
                continue;
            }
            candidates++;
            if (pos + 0x40 > (ulong)data.Length)
                return new(result, false, candidates, pos, "_FVH 候選的基本表頭截斷");

            ulong fvLen = BitConverter.ToUInt64(data, (int)pos + 0x20);
            int headerLength = BitConverter.ToUInt16(data, (int)pos + 0x30);
            // 標頭長度至少要容納一個 block map 終止項（0x38 + 8）；FV 長度至少涵蓋標頭且不越出輸入——
            // 不滿足就是標記巧合或結構損壞，停在這裡如實收場，不繼續漫遊。
            if (headerLength < 0x40 || pos + (ulong)headerLength > (ulong)data.Length ||
                fvLen < (ulong)headerLength || fvLen > (ulong)data.Length - pos)
                return new(result, false, candidates, pos, "_FVH 候選的表頭或磁碟區長度無效／超出輸入");

            var fvs = ParseFv(data, pos, index);
            result.Add(fvs);
            index++;
            pos = Align8(pos + fvLen);
        }
        return new(result, true, candidates, null, null);
    }

    private static UefiFvInfo ParseFv(byte[] data, ulong pos, int index)
    {
        ulong fvLen = BitConverter.ToUInt64(data, (int)pos + 0x20);
        uint attributes = BitConverter.ToUInt32(data, (int)pos + 0x2C);
        int headerLength = BitConverter.ToUInt16(data, (int)pos + 0x30);
        ushort extHeaderOffset = BitConverter.ToUInt16(data, (int)pos + 0x34);
        int revision = data[(int)pos + 0x37];
        bool erasePolarity = (attributes & 0x0000_0800) != 0; // EFI_FVB2_ERASE_POLARITY

        // 標頭校驗：標頭內所有 u16 總和必須為 0
        bool headerChecksumOk;
        uint sum = 0;
        for (int i = 0; i + 2 <= headerLength; i += 2) sum += BitConverter.ToUInt16(data, (int)pos + i);
        headerChecksumOk = (sum & 0xFFFF) == 0;

        bool extHeader = extHeaderOffset != 0;
        ulong filesStart = Align8(pos + (uint)headerLength);
        string? fileStopReason = null;
        if (extHeader)
            fileStopReason = ResolveExtendedFilesStart(data, pos, fvLen, headerLength, extHeaderOffset, out filesStart);

        var files = new List<UefiFvFile>();
        int skipped = 0, checksumMismatch = 0;
        byte erasedByte = erasePolarity ? (byte)0xFF : (byte)0;
        ulong p = filesStart;
        ulong fvEnd = pos + fvLen;
        while (fileStopReason is null && p + 0x18 <= fvEnd)
        {
            // HEADER_INVALID 不等於自由空間；真正抹除區域須符合 erase polarity。
            // 不恢復掃描可疑尾段，但也不能讓未走訪 suffix 冒充完整。
            if (IsErased(data, p, p + 0x18, erasedByte))
            {
                if (!IsErased(data, p, fvEnd, erasedByte)) fileStopReason = "抹除表頭後仍有非抹除資料";
                p = fvEnd;
                break;
            }
            int state = data[(int)p + 0x17];
            if (erasePolarity) state = ~state & 0xFF; // 抹除極性 1：位元反相後才是邏輯值
            if ((state & StateHeaderInvalid) != 0) { fileStopReason = "FFS 表頭狀態無效，尾段未走訪"; break; }

            byte type = data[(int)p + 0x12];
            byte attribs = data[(int)p + 0x13];
            ulong size = (ulong)data[(int)p + 0x14] | ((ulong)data[(int)p + 0x15] << 8) | ((ulong)data[(int)p + 0x16] << 16);
            ulong headerSize = 0x18;
            bool large = size == 0xFF_FF_FF && (attribs & FileAttribLargeFile) != 0;
            if (large)
            {
                if (p + 0x20 > fvEnd) { skipped++; fileStopReason = "延伸 FFS 表頭截斷"; break; }
                size = BitConverter.ToUInt64(data, (int)p + 0x18);
                headerSize = 0x20;
            }
            if (size < headerSize || size > fvEnd - p)
            { skipped++; fileStopReason = "FFS 長度無效或超出磁碟區"; break; }

            bool deleted = (state & StateDeleted) != 0;
            bool dataValid = (state & StateDataValid) != 0;
            if (dataValid && type != FileTypePad)
            {
                bool ok = VerifyHeaderChecksum(data, (int)p, (int)headerSize);
                if (!ok) checksumMismatch++;
                // RAW FFS 並非 section stream：edk2 FwVolRead.c（同一固定 commit）的
                // FvReadFileSection 對 RAW 直接回 EFI_NOT_FOUND，不把 payload 巧合當區段。
                string? sectionStopReason = null;
                UefiFvSection[] sections = type == 0x01 ? [] : DecodeSections(data, (int)(p + headerSize),
                    (int)(p + size) - (int)(p + headerSize), out sectionStopReason);
                string? uiName = null;
                foreach (var s in sections)
                    if (s.TypeName == "USER_INTERFACE") { uiName = s.Extra; break; }
                var guidBytes = new byte[16];
                Array.Copy(data, (int)p, guidBytes, 0, 16);
                files.Add(new UefiFvFile(FormatGuid(guidBytes), FileTypeName(type), size, ok, deleted,
                    uiName, sections)
                {
                    SectionWalkStatus = type == 0x01 ? UefiSectionWalkStatus.NotApplicable
                        : sectionStopReason is null ? UefiSectionWalkStatus.Complete : UefiSectionWalkStatus.Stopped,
                    SectionStopReason = sectionStopReason,
                });
            }

            p = Align8(p + size);
        }

        if (fileStopReason is null && p < fvEnd && !IsErased(data, p, fvEnd, erasedByte))
            fileStopReason = "FFS 尾端不足基本表頭且並非抹除資料";

        var guidFs = new byte[16];
        Array.Copy(data, (int)pos + 0x10, guidFs, 0, 16);
        return new UefiFvInfo(index, pos, FormatGuid(guidFs), fvLen, revision,
            files.Count, skipped, checksumMismatch, headerChecksumOk, extHeader, files)
        { FileWalkComplete = fileStopReason is null, FileStopReason = fileStopReason };
    }

    [SpecRef("UEFI PI 1.8A Vol.3 §3.2.1/3.2.2：ExtHeaderOffset相對FV起點、4-byte對齊；ExtHeaderSize為UINT32且包含GUID＋UINT32固定20 bytes；"
           + "edk2 Pei/FwVol/FwVol.c commit9816c5cd6d79895342b19886afc0160878b71f4c：首FFS取延伸表頭結尾後8-byte對齊；無效宣告停止而不fallback是本版保守政策")]
    private static string? ResolveExtendedFilesStart(byte[] data, ulong pos, ulong fvLength,
        int headerLength, ushort offset, out ulong filesStart)
    {
        filesStart = pos; // 失敗時不使用此值；呼叫端須停止FFS走訪，不能退回普通表頭結尾。
        if ((offset & 3) != 0) return "FV 延伸表頭位移未對齊 4 bytes";
        if (offset < 0x38) return "FV 延伸表頭與固定表頭重疊";
        if ((ulong)offset > fvLength || fvLength - offset < 20)
            return "FV 延伸表頭固定結構超出磁碟區";
        uint size = BitConverter.ToUInt32(data, (int)(pos + offset) + 16);
        if (size < 20) return $"FV 延伸表頭長度 {size} 小於固定結構 20 bytes";
        if ((ulong)size > fvLength - offset)
            return $"FV 延伸表頭長度 0x{size:X} 超出磁碟區";
        filesStart = Align8(pos + offset + size);
        // 不要求offset大於HeaderLength：完整表頭可涵蓋延伸結構或對齊填充。
        // 但FFS不能從已宣告的FV表頭內重新開始；只檢查實際對齊後的起點。
        if (filesStart < pos + (uint)headerLength)
            return "FV 延伸表頭對齊後的 FFS 起點落在 FV 表頭內";
        return null;
    }

    private static bool IsErased(byte[] data, ulong start, ulong end, byte erasedByte)
    {
        for (ulong i = start; i < end; i++)
            if (data[(int)i] != erasedByte) return false;
        return true;
    }

    /// <summary>
    /// FFS 表頭校驗和：表頭全部位元組（<b>File 欄與 State 欄視為 0</b>）總和必須為 0。
    /// 無完整基本表頭或範圍無效時回false；校驗不符亦如實呈現，不拒收整個檔案。
    /// </summary>
    [SpecRef("UEFI PI Specification, Vol. 3, §2.1.4 EFI_FFS_FILE_HEADER.IntegrityCheck：Header 校驗把 IntegrityCheck.Checksum.File 與 State 兩欄視為 0 後使表頭總和為 0；"
           + "File 校驗在 FFS_ATTRIB_CHECKSUM 未設時為固定值 0xAA（FFS_FIXED_CHECKSUM）；基本FFS header為24 bytes，核對edk2 PiFirmwareFile.h commit9816c5cd6d79895342b19886afc0160878b71f4c")]
    public static bool VerifyHeaderChecksum(byte[] data, int offset, int headerLength)
    {
        if (offset < 0 || headerLength < 0x18 || offset > data.Length - headerLength) return false;
        int sum = 0;
        for (int i = 0; i < headerLength; i++)
        {
            byte b = data[offset + i];
            if (i == 0x11 || i == 0x17) b = 0; // IntegrityCheck.Checksum.File、State
            sum += b;
        }
        return (sum & 0xFF) == 0;
    }

    [SpecRef("edk2 MdePkg/Include/Pi/PiFirmwareFile.h commit9816c5cd6d79895342b19886afc0160878b71f4c：EFI_COMMON_SECTION_HEADER2.ExtendedSize為UINT32；"
           + "GUID_DEFINED的GUID/DataOffset/Attributes接在共通表頭之後，DataOffset從區段起算；COMPRESSION為共通表頭+UINT32 UncompressedLength+UINT8 CompressionType")]
    private static UefiFvSection[] DecodeSections(byte[] data, int start, int length, out string? stopReason)
    {
        var sections = new List<UefiFvSection>();
        int p = start;
        int end = start + length;
        stopReason = null;
        while (p < end)
        {
            if (end - p < 4) { stopReason = "共通區段表頭截斷"; break; }
            ulong size = (ulong)data[p] | ((ulong)data[p + 1] << 8) | ((ulong)data[p + 2] << 16);
            int headerSize = 4;
            if (size == 0xFF_FF_FF)
            {
                if (end - p < 8) { stopReason = "延伸區段表頭截斷"; break; }
                size = BitConverter.ToUInt32(data, p + 4);
                headerSize = 8;
            }
            if (size < (ulong)headerSize) { stopReason = "區段長度小於表頭"; break; }
            if (size > (ulong)(end - p)) { stopReason = "區段長度超出檔案"; break; }
            byte type = data[p + 3];

            string? extra = null;
            int payloadStart = p + headerSize;
            if (type == SectTypeUserInterface)
                extra = DecodeUiName(data, p + headerSize, (int)((ulong)p + size) - (p + headerSize));
            else if (type == SectTypeGuidDefined)
            {
                // 子表頭必須在本區段內，不能借用下一區段的位元組。
                if (size < (ulong)(headerSize + 20)) { stopReason = "GUID_DEFINED 子表頭截斷"; break; }
                var guid = new Guid(data[(p + headerSize)..(p + headerSize + 16)]);
                ushort dataOffset = BitConverter.ToUInt16(data, p + headerSize + 16);
                if (dataOffset < headerSize + 20 || (ulong)dataOffset > size)
                { stopReason = "GUID_DEFINED 資料位移超界"; break; }
                payloadStart = p + dataOffset;
                string name = guid == GuidLzmaCustomDecompress ? "LZMA 壓縮"
                    : guid == GuidCrc32GuidedSection ? "CRC32 引導"
                    : $"未收錄引擎 {guid.ToString().ToUpperInvariant()}";
                extra = $"{name}；資料自區段起 0x{dataOffset:X}（只列出，不解壓）";
            }
            else if (type == SectTypeCompression)
            {
                if (size < (ulong)(headerSize + 5)) { stopReason = "COMPRESSION 子表頭截斷"; break; }
                uint uncomp = BitConverter.ToUInt32(data, p + headerSize);
                byte compressionType = data[p + headerSize + 4];
                payloadStart = p + headerSize + 5;
                extra = $"聲明解壓後 {uncomp} bytes、壓縮型別 0x{compressionType:X2}（只列出，不解壓）";
            }
            else if (type == SectTypeFvImage)
            {
                extra = "巢狀 FV（只列出，不遞迴）";
            }

            sections.Add(new UefiFvSection(SectionTypeName(type), size, extra,
                (ulong)payloadStart) { CommonHeaderSize = headerSize });
            // 只略過已解區段之後的 0–3 bytes 對齊，不把其後短表頭當自然結束。
            // 用 long 對齊，避免接近 int.MaxValue 的位移加 3 回繞。
            p = (int)Math.Min(end, ((long)p + (long)size + 3) & ~3L);
        }
        return sections.ToArray();
    }

    private static string DecodeUiName(byte[] data, int start, int length)
    {
        // UTF-16LE，遇到補零處停止——尾段對齊造成的補零不是名字的一部分
        var sb = new StringBuilder();
        for (int i = 0; i + 1 < length; i += 2)
        {
            char c = (char)(data[start + i] | (data[start + i + 1] << 8));
            if (c == '\0') break;
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static ulong Align8(ulong v) => (v + 7) & ~7UL;
}

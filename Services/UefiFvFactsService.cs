using System.Text;

namespace XinSpect;

/// <summary>UEFI FV 卡片的一列：FV 名、明細（GUID／長度／修訂／檔案數）、頂層檔案清單（有上限，不無限長）。</summary>
public sealed record UefiFvRow(string FvName, string Detail, string Files);

/// <summary>
/// UEFI 韌體磁碟區結構（FV／FFS）：唯讀讀回 SPI 快閃的 BIOS 區，依 UEFI PI 規格解析出
/// FV → FFS 檔案 → 區段的頂層樹。輸入也可以是使用者提供的映像（DecodeFvs 是純解碼器）。
/// </summary>
/// <remarks>
/// <para>
/// <b>誠實界線：</b>結構存在與否不構成對韌體真偽的判決；GUID_DEFINED／COMPRESSION 區段
/// <b>只列出、不解壓</b>——解壓需要引入解壓引擎，不是本服務的事。表頭校驗和不符合規格的
/// 檔案如實計數呈現，不拒收也不掩蓋（實測過的韌體有不符個案）。BIOS 區找不到任何
/// _FVH 標記時如實回 0 並說明可能是整顆壓縮映像，不猜。
/// </para>
/// <para>
/// <b>事實鍵的形狀：</b><c>ufv.bios.count</c> 是固定鍵（總數）；每個 FV 的摘要鍵
/// <c>ufv.fv.{i}.summary</c> 是動態鍵（FV 數隨平台而變），與 storage.reliability 的逐碟鍵同一處理。
/// </para>
/// </remarks>
public static class UefiFvFactsService
{
    private const string Category = "韌體安全";
    public const string CountKey = "ufv.bios.count";
    private const string Source = "記憶體映射快閃 BIOS 區（唯讀）÷ UEFI PI FV/FFS";

    /// <summary>本版讀取上限（BIOS 區）：超過就如實拒讀，不假裝讀完。</summary>
    private const ulong ReadCapBytes = 64 * 1024 * 1024;

    /// <summary>事實總數上限：1 總數 + 8 個 FV 摘要——極端多 FV 的平台不再展開，摘要明說「等」。</summary>
    private const int MaxFacts = 9;

    /// <summary>摘要文字裡列出的檔案數上限。</summary>
    private const int MaxFilesInText = 12;

    public static IReadOnlyList<HardwareFact> Collect(IPciConfigReader pci, IMmioReader mmio, DateTimeOffset at)
    {
        var access = SpiFlashService.ReadController(pci, mmio, out var availability, out string error);
        if (access is null)
            return [Unavailable(at, availability, error)];

        var fregs = Enumerable.Range(0, 6).Select(i => BitConverter.ToUInt32(access.Block, 0x54 + i * 4)).ToArray();
        var map = SpiFlashMap.Decode(fregs);
        if (map is null)
            return [Unavailable(at, FactAvailability.NotApplicable,
                "FREG0-5 全空或範圍異常——無從推導快閃大小與映射基底，不猜")];

        if (map.BiosOffsetBytes is not ulong biosOffset || map.BiosLengthBytes is not ulong biosLength)
            return [Unavailable(at, FactAvailability.NotApplicable,
                "BIOS 區未配置（FREG1 空）——沒有 FV 結構可談，不猜")];

        if (biosLength > ReadCapBytes)
            return [Unavailable(at, FactAvailability.NotSupported,
                $"BIOS 區 {SizeText(biosLength)} 超出本版讀取上限（{SizeText(ReadCapBytes)}）——如實拒讀，不假裝讀完")];

        var (bytes, chunked, readError) = SpiFlashHashService.ReadRange(mmio, map.MappedBase + biosOffset, biosLength);
        if (bytes is null)
            return [Unavailable(at, FactAvailability.ReadError, $"BIOS 區讀取失敗：{readError}")];

        return CollectFromBytes(bytes, chunked, at);
    }

    /// <summary>從已讀回的 BIOS 區內容產出事實；讀取通路與解析分離，測試不必碰真驅動。</summary>
    internal static IReadOnlyList<HardwareFact> CollectFromBytes(byte[] biosBytes, bool chunked, DateTimeOffset at)
    {
        var scan = UefiFv.DecodeFvsDetailed(biosBytes);
        var fvs = scan.Volumes;
        var facts = new List<HardwareFact>(Math.Min(fvs.Count, MaxFacts - 1) + 1)
        {
            CountFact(scan, biosBytes, chunked, at),
        };
        foreach (var fv in fvs.Take(MaxFacts - 1))
            facts.Add(new HardwareFact(
                $"ufv.fv.{fv.Index}.summary", Category, $"UEFI FV #{fv.Index}", SummaryText(fv), "",
                Source, FactTrustLevel.Measured, false, at));
        // P2-037 走訪缺口：SkippedCount 本來就在解碼器的輸出裡，但沒有任何地方用它。
        // 這一項把它接出來——**「走到自由空間」不是缺口（那是 FV 的正常結尾），
        // 而 SkippedCount 只記截斷與損壞那兩種**，所以它是有意義的訊號。
        facts.AddRange(UefiParseGapsFactsService.Collect(at, fvs));
        // P2-035 PE32 模組清單：**不新增 PE 解碼器**——把區段交給既有的 PeInspect。
        // 那需要區段資料的位移，所以 UefiFvSection 加了 DataOffset（只加欄位、不改行為）。
        facts.AddRange(UefiPeModuleFactsService.Collect(at, fvs, biosBytes));
        // P2-034 映像結構樹：把既有的三層結構彙總成一把可讀的鍵。
        // **用一把固定鍵而不是第 24 個動態家族**——FamilyCap 就是 23。
        facts.AddRange(UefiSectionTreeFactsService.Collect(at, fvs));
        // U10-FW-0050（第 270 輪）：FV/FFS 分解現況對照——同一份 fvs 的第三個消費者，
        // 不重讀 SPI；「分解過」與「只列不解」的界線寫在服務裡。
        facts.Add(FirmwareFvCrossFactsService.Collect(at, fvs, scan));
        return facts;
    }

    private static HardwareFact CountFact(UefiFvScanResult scan, byte[] biosBytes, bool chunked, DateTimeOffset at)
    {
        var fvs = scan.Volumes;
        var text = new StringBuilder();
        text.Append($"BIOS 區 {SizeText((ulong)biosBytes.Length)} 內辨識出 {fvs.Count} 個韌體磁碟區（FV）");
        text.Append("。" + scan.Description);
        if (fvs.Count == 0 && scan.ScanComplete)
        {
            text.Append("。未找到可辨識的 _FVH 標記——BIOS 區可能是整顆壓縮映像或非 FV 佈局；如實回 0，不猜");
        }
        else if (fvs.Count > 0)
        {
            text.Append("。" + UefiSectionCoverage.ChecksumText(fvs));
            text.Append("。" + UefiSectionCoverage.Read(fvs).Description);
        }
        if (chunked) text.Append("。分塊讀取（4096-byte 粒度）");
        text.Append("。結構存在與否不構成對韌體真偽的判決；壓縮區段只列出不解壓");

        return new HardwareFact(CountKey, Category, "UEFI 韌體磁碟區（FV）總數", text.ToString(), "",
            Source, scan.ScanComplete ? FactTrustLevel.Measured : FactTrustLevel.Unknown, false, at,
            scan.ScanComplete ? fvs.Count : null,
            scan.ScanComplete ? FactAvailability.Present : FactAvailability.Unknown,
            scan.ScanComplete ? null : scan.Description);
    }

    private static string SummaryText(UefiFvInfo fv)
    {
        var text = new StringBuilder();
        text.Append($"GUID {fv.FileSystemGuid}、長 {SizeText(fv.Length)}、修訂 {fv.Revision}、已列頂層 FFS 檔案 {fv.FileCount} 個");
        if (fv.SkippedCount > 0) text.Append($"（FFS 表頭／長度截斷或損壞，走訪早停 {fv.SkippedCount} 處）");
        text.Append(fv.HeaderChecksumOk ? "、FV 表頭校驗和過" : "、FV 表頭校驗和不符");
        if (fv.ExtHeader) text.Append("、宣告延伸標頭");
        if (fv.Files.Count > 0)
        {
            text.Append("。檔案：");
            text.Append(string.Join("、", fv.Files.Take(MaxFilesInText).Select(FileLabel)));
            if (fv.Files.Count > MaxFilesInText) text.Append($" 等 {fv.Files.Count} 個");
        }
        text.Append("。" + UefiSectionCoverage.Read([fv]).Description);
        return text.ToString();
    }

    private static string FileLabel(UefiFvFile f)
    {
        string name = f.UiName ?? f.Guid[..8].ToUpperInvariant();
        return $"{name}（{f.TypeName}）";
    }

    /// <summary>供 UI 顯示的 FV 明細列；讀不到時回空清單，由呼叫端用事實的三態呈現原因（不在這裡臆測）。</summary>
    public static IReadOnlyList<UefiFvRow> DescribeRows(IPciConfigReader pci, IMmioReader mmio)
    {
        var access = SpiFlashService.ReadController(pci, mmio, out _, out _);
        if (access is null) return [];
        var fregs = Enumerable.Range(0, 6).Select(i => BitConverter.ToUInt32(access.Block, 0x54 + i * 4)).ToArray();
        var map = SpiFlashMap.Decode(fregs);
        if (map is null || map.BiosOffsetBytes is not ulong biosOffset || map.BiosLengthBytes is not ulong biosLength
            || biosLength > ReadCapBytes) return [];
        var (bytes, _, _) = SpiFlashHashService.ReadRange(mmio, map.MappedBase + biosOffset, biosLength);
        if (bytes is null) return [];

        var scan = UefiFv.DecodeFvsDetailed(bytes);
        var fvs = scan.Volumes;
        var rows = new List<UefiFvRow>(fvs.Count);
        foreach (var fv in fvs)
        {
            string detail = $"GUID {fv.FileSystemGuid} ・ 長 {SizeText(fv.Length)} ・ 修訂 {fv.Revision} ・ 已列檔案 {fv.FileCount}"
                + (fv.SkippedCount > 0 ? $" ・ 略過 {fv.SkippedCount}" : "")
                + " ・ " + UefiSectionCoverage.ChecksumText([fv])
                + " ・ " + UefiSectionCoverage.Read([fv]).Description
                + " ・ " + scan.Description;
            string files = fv.Files.Count == 0
                ? fv.FileWalkComplete == false ? "（未列出檔案；FFS 走訪未完成）" : "（無已生效檔案）"
                : string.Join("、", fv.Files.Take(16).Select(FileLabel)) + (fv.Files.Count > 16 ? $" 等 {fv.Files.Count} 個" : "");
            rows.Add(new UefiFvRow($"FV {fv.Index}", detail, files));
        }
        return rows;
    }

    private static string SizeText(ulong bytes) =>
        bytes >= (1UL << 20) ? $"{bytes >> 20} MiB" : $"{bytes >> 10} KiB";

    private static HardwareFact Unavailable(DateTimeOffset at, FactAvailability availability, string reason) =>
        new(CountKey, Category, "UEFI 韌體磁碟區（FV）總數", "", "", Source, FactTrustLevel.Unknown, false, at, null, availability, reason);
}

/// <summary>同一份 FV 結果的頂層區段覆蓋資訊；不重新解析或推論整張映像完整。</summary>
internal sealed record UefiSectionCoverage(int CompleteFiles, int StoppedFiles, int UnknownFiles,
    int RawFiles, int MissingRows, int CountMismatches, int FfsStops, int UnknownFileWalks, string StopReasons)
{
    public bool HasUnknown => UnknownFiles > 0 || MissingRows > 0 || CountMismatches > 0 || UnknownFileWalks > 0;
    public bool IsComplete => !HasUnknown && StoppedFiles == 0 && FfsStops == 0;
    public string Description
    {
        get
        {
            string detail = $"頂層區段覆蓋：完成 {CompleteFiles} 個檔案、RAW 無區段 {RawFiles} 個、"
        + $"早停 {StoppedFiles} 個、完整度未知 {UnknownFiles} 個"
        + (MissingRows > 0 ? $"；缺少 {MissingRows} 筆檔案明細" : "")
        + (CountMismatches > 0 ? $"；{CountMismatches} 個 FV 的檔案計數不一致" : "")
        + (FfsStops > 0 ? $"；FFS 容器走訪早停 {FfsStops} 處" : "")
        + (UnknownFileWalks > 0 ? $"；{UnknownFileWalks} 個 FV 的 FFS 覆蓋未知" : "")
        + (StopReasons.Length > 0 ? $"；停止原因：{StopReasons}" : "");
            // 亦用於 Unknown 的理由欄：為各 consumer 的補充文字保留 512 字元契約預算。
            return (detail.Length > 240 ? detail[..239] + "…" : detail)
                + "。僅限已提供 FV 的頂層檔案，不保證全映像 FV 掃描完整";
        }
    }

    public static UefiSectionCoverage Read(IReadOnlyList<UefiFvInfo> fvs)
    {
        var files = fvs.SelectMany(f => f.Files).ToList();
        int complete = files.Count(f => f.SectionWalkStatus == UefiSectionWalkStatus.Complete);
        int stopped = files.Count(f => f.SectionWalkStatus == UefiSectionWalkStatus.Stopped);
        int raw = files.Count(f => f.SectionWalkStatus == UefiSectionWalkStatus.NotApplicable && f.TypeName == "RAW");
        string reasons = string.Join("、", fvs.Where(f => f.FileWalkComplete == false).Select(f => f.FileStopReason)
            .Concat(files.Where(f => f.SectionWalkStatus == UefiSectionWalkStatus.Stopped).Select(f => f.SectionStopReason))
            .Select(r => r is { Length: > 0 } reason ? reason[..Math.Min(80, reason.Length)] : "原因未提供")
            .Distinct(StringComparer.Ordinal).Take(3));
        return new(complete, stopped, files.Count - complete - stopped - raw, raw,
            fvs.Sum(f => Math.Max(0, f.FileCount - f.Files.Count)),
            fvs.Count(f => f.FileCount != f.Files.Count),
            fvs.Sum(f => f.SkippedCount) + fvs.Count(f => f.FileWalkComplete == false && f.SkippedCount == 0),
            fvs.Count(f => f.FileWalkComplete is null), reasons);
    }

    public static string ChecksumText(IReadOnlyList<UefiFvInfo> fvs)
    {
        int fvMismatch = fvs.Count(f => !f.HeaderChecksumOk);
        int ffsMismatch = fvs.Sum(f => f.ChecksumMismatchCount);
        return (fvMismatch > 0 ? $"FV 表頭校驗和不符 {fvMismatch} 個（如實呈現，不拒收）" : "FV 表頭校驗和全過")
            + "；" + (ffsMismatch > 0 ? $"FFS 表頭校驗和不符 {ffsMismatch} 個（如實呈現，不拒收）" : "已列 FFS 表頭校驗和全過");
    }
}

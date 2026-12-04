using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace XinSpect;

/// <summary>
/// 開機磁區讀取的結果。<c>Data</c> 為 null 時看 <c>Error</c>：非 0 是 Win32 錯誤碼，
/// 0 且 <c>BytesRead</c> 小於 512 則是<b>短讀</b>——兩者要分開講，因為「打不開」與「讀不滿」
/// 的處置完全不同。
/// </summary>
public sealed record BootSectorReadResult(byte[]? Data, uint Error, int BytesRead = 0,
    int RequestedBytes = NtfsBootSectorDecoder.SectorBytes, string? FailureReason = null, bool TargetUnknown = false);

/// <summary>
/// 系統卷冊開機欄位的注入接縫：生產唯讀開啟系統卷冊，讀卷首4KiB並只解前512B，
/// 測試餵合成位元組，不碰磁碟。
/// </summary>
public interface IBootSectorProbe
{
    BootSectorReadResult Read();
}

/// <summary>
/// 生產通路：從系統卷冊位移0唯讀4KiB，以64KiB對齊緩衝供512–4096-byte邏輯扇區。
/// </summary>
/// <remarks>
/// 與 <see cref="SystemVolumeProbe"/> 一樣只碰系統碟（多卷冊屬明示觸發），
/// 但走的是 <c>ReadFile</c> 不是 <c>DeviceIoControl</c>——這一條要的是<b>磁碟上寫的字</b>，
/// 不是驅動對它的看法。
/// </remarks>
public sealed class SystemBootSectorProbe : IBootSectorProbe
{
    private const uint GenericRead = 0x80000000;
    private const uint ShareReadWrite = 0x00000003;
    private const uint OpenExisting = 3;
    private const uint NoBuffering = 0x20000000;
    internal const int NativeReadBytes = 4096;
    internal const int BufferAlignment = 65536;
    private readonly Func<string, SafeFileHandle> _open;
    private readonly NativeBootRead _read;
    private readonly Func<int> _lastError;
    private readonly Func<int, IntPtr> _allocate;
    private readonly Action<IntPtr> _free;
    private readonly Func<string?> _resolvePath;
    internal delegate bool NativeBootRead(SafeFileHandle handle, IntPtr buffer, uint requested, out uint read);

    public SystemBootSectorProbe() : this(
        path => CreateFileW(path, GenericRead, ShareReadWrite, IntPtr.Zero, OpenExisting, NoBuffering, IntPtr.Zero),
        (SafeFileHandle handle, IntPtr buffer, uint requested, out uint read) =>
            ReadFile(handle, buffer, requested, out read, IntPtr.Zero), Marshal.GetLastWin32Error) { }

    internal SystemBootSectorProbe(Func<string, SafeFileHandle> open, NativeBootRead read, Func<int> lastError,
        Func<int, IntPtr>? allocate = null, Action<IntPtr>? free = null, Func<string?>? resolvePath = null)
    {
        _open = open; _read = read; _lastError = lastError;
        _allocate = allocate ?? Marshal.AllocHGlobal; _free = free ?? Marshal.FreeHGlobal;
        _resolvePath = resolvePath ?? SystemVolumeProbe.SystemVolumeDevicePath;
    }

    /// <summary>
    /// 查詢目標：與 <see cref="SystemVolumeProbe.SystemVolume"/> <b>同一個裝置</b>——
    /// 直接沿用它的解析，不另外寫一份「系統碟在哪」。
    /// </summary>
    /// <remarks>
    /// 兩處各自寫一份推導，遲早會一個改了一個沒改：那時 FSCTL 讀的是 D:、
    /// 開機磁區讀的是 C:，而兩把鍵都標「系統碟」。
    /// </remarks>
    public static string? SystemVolume => SystemVolumeProbe.SystemVolume;

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "CreateFileW")]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadFile(SafeFileHandle handle, IntPtr buffer, uint bytesToRead,
        out uint bytesRead, IntPtr overlapped);

    public BootSectorReadResult Read()
    {
        string? path = _resolvePath();
        if (string.IsNullOrWhiteSpace(path))
            return new BootSectorReadResult(null, 0, 0, NativeReadBytes, "系統卷冊裝置路徑未知；未呼叫CreateFileW，不猜C:", TargetUnknown: true);
        using var handle = _open(path);
        if (handle.IsInvalid) return new BootSectorReadResult(null, (uint)_lastError(), 0, NativeReadBytes, "CreateFileW開啟系統卷冊失敗");
        // One bounded synchronous call. Overallocate once to align without relying on GC placement.
        IntPtr allocation = _allocate(NativeReadBytes + BufferAlignment - 1);
        try
        {
            nuint mask = BufferAlignment - 1;
            IntPtr aligned = (IntPtr)(((nuint)allocation + mask) & ~mask);
            if (!_read(handle, aligned, NativeReadBytes, out uint read))
                return new BootSectorReadResult(null, (uint)_lastError(), 0, NativeReadBytes, "ReadFile回報失敗");
            if (read > NativeReadBytes) return new BootSectorReadResult(null, 13, 0, NativeReadBytes);
            if (read != NativeReadBytes) return new BootSectorReadResult(null, 0, (int)read, NativeReadBytes);
            var buffer = new byte[NativeReadBytes];
            Marshal.Copy(aligned, buffer, 0, buffer.Length);
            return new BootSectorReadResult(buffer, 0, (int)read, NativeReadBytes);
        }
        finally
        {
            _free(allocation);
        }
    }
}

/// <summary>
/// NTFS 開機磁區的 BPB 事實（U10 第三圈 FS-0001）與 MFT／MFTMirr 起點事實（FS-0002）。
/// </summary>
/// <remarks>
/// <para>
/// <b>這兩把鍵存在的理由是同一個：既有事實只有「驅動怎麼說」這一邊。</b>
/// <see cref="NtfsVolumeFactsService"/> 讀的是 <c>FSCTL_GET_NTFS_VOLUME_DATA</c>——
/// 那是 Windows 解析後的看法；而開機磁區是<b>磁碟自己寫的字</b>。
/// 兩者是同一件事的兩個來源，於是「一致」才有意義、「不一致」才抓得到。
/// </para>
/// <para>
/// <b>界線（寫在值裡，不是寫在這裡就算）：</b>唯讀卷首4KiB，只解前512B；<b>備份開機磁區在卷尾，本版未讀</b>，
/// 所以本服務只能說「開機磁區這樣說」，不能說「兩個開機磁區一致」；
/// 只解析已知 BPB，<b>不解析 MFT 內容</b>（前綴其他位元組不解碼，逐條解析屬明示觸發）；
/// <b>卷序號刻意不列</b>（與 <c>fs.mft.stat</c> 同一條界線：機器識別資訊）——
/// 但仍會拿它跟驅動端比對，只印「一致／不一致」不印值。
/// </para>
/// </remarks>
public static class NtfsBootSectorFactsService
{
    public const string Category = "檔案鑑識";
    public const string BpbKey = "fs.ntfs.bpb";
    public const string MftLayoutKey = "fs.ntfs.mft.layout";

    private const string Source = "系統卷冊起點唯讀前綴＋NTFS BPB 前512B解碼";

    /// <summary>沒有驅動端資料可比對時，MFT 位置那把鍵的理由。</summary>
    private const string NoDriverSide = "驅動端 FSCTL_GET_NTFS_VOLUME_DATA 這一輪讀不到，"
        + "只有開機磁區一邊——單邊不叫對帳，所以這裡不給「一致」也不給「不一致」";

    public static IReadOnlyList<HardwareFact> CollectForThisMachine(
        DateTimeOffset at, IBootSectorProbe? probe = null, NtfsVolumeData? driverSide = null) =>
        Collect(at, (probe ?? new SystemBootSectorProbe()).Read(), driverSide);

    public static IReadOnlyList<HardwareFact> Collect(
        DateTimeOffset at, BootSectorReadResult read, NtfsVolumeData? driverSide)
    {
        if (read.Error != 0 || read.FailureReason is not null || read.TargetUnknown || read.Data is null)
        {
            return read.Error != 0 || read.FailureReason is not null || read.TargetUnknown
                ? [
                    Unreadable(BpbKey, "NTFS 開機磁區 BPB", at, read.Error, read.FailureReason, read.TargetUnknown && read.Error == 0),
                    Unreadable(MftLayoutKey, "NTFS MFT／MFTMirr 起點", at, read.Error, read.FailureReason, read.TargetUnknown && read.Error == 0),
                ]
                : [
                    ShortRead(BpbKey, "NTFS 開機磁區 BPB", at, read.BytesRead, read.RequestedBytes),
                    ShortRead(MftLayoutKey, "NTFS MFT／MFTMirr 起點", at, read.BytesRead, read.RequestedBytes),
                ];
        }
        // The native byte count, not the allocated array length, defines the returned evidence.
        if (read.RequestedBytes < NtfsBootSectorDecoder.SectorBytes || read.RequestedBytes > 65536
            || read.BytesRead < 0 || read.BytesRead > read.Data.Length || read.BytesRead > read.RequestedBytes)
            return
            [
                InvalidCount(BpbKey, "NTFS 開機磁區 BPB", at, read.BytesRead, read.Data.Length, read.RequestedBytes),
                InvalidCount(MftLayoutKey, "NTFS MFT／MFTMirr 起點", at, read.BytesRead, read.Data.Length, read.RequestedBytes),
            ];
        if (read.BytesRead < read.RequestedBytes)
            return
            [
                ShortRead(BpbKey, "NTFS 開機磁區 BPB", at, read.BytesRead, read.RequestedBytes),
                ShortRead(MftLayoutKey, "NTFS MFT／MFTMirr 起點", at, read.BytesRead, read.RequestedBytes),
            ];

        var info = NtfsBootSectorDecoder.Parse(read.Data);
        if (info is null)
            return
            [
                TooShort(BpbKey, "NTFS 開機磁區 BPB", at, read.Data.Length),
                TooShort(MftLayoutKey, "NTFS MFT／MFTMirr 起點", at, read.Data.Length),
            ];

        if (!info.OemIdValid)
        {
            // Eight untrusted bytes cannot prove that a volume is non-NTFS: the header may be damaged.
            string evidence = string.Concat(read.Data.Skip(NtfsBootSectorDecoder.OemIdOffset)
                .Take(NtfsBootSectorDecoder.OemIdLength).Select(b =>
                    b is >= 0x20 and <= 0x7E && b is not (0x60 or 0x3C or 0x3E or 0x26)
                        ? ((char)b).ToString() : $@"\x{b:X2}"));
            return
            [
                UnconfirmedFormat(BpbKey, "NTFS 開機磁區 BPB", at, evidence),
                UnconfirmedFormat(MftLayoutKey, "NTFS MFT／MFTMirr 起點", at, evidence),
            ];
        }

        return [BpbFact(info, at, read), MftLayoutFact(info, driverSide, at)];
    }

    // ── FS-0001：BPB 逐欄 ────────────────────────────────────────────────

    private static HardwareFact BpbFact(NtfsBootSectorInfo b, DateTimeOffset at, BootSectorReadResult read)
    {
        string cluster = b.BytesPerCluster is { } c
            ? $"{c} B"
            : $"算不出來（每扇區 {b.BytesPerSector} B／每叢號誌 0x{b.SectorsPerCluster:X2} 不是合法幾何或超出本版2MiB範圍——**不乘**）";
        long? mftRecord = b.BytesPerMftRecord;
        string mftRecordText = mftRecord is { } mr
            ? $"{mr} B（號誌欄 {b.ClustersPerMftRecord}）"
            : $"算不出來（號誌欄 {b.ClustersPerMftRecord} 不對應本版512–65536 B二位冪記錄大小——**不乘**）";
        string indexBuffer = b.BytesPerIndexBuffer is { } ib
            ? $"{ib} B（號誌欄 {b.ClustersPerIndexBuffer}）"
            : $"未宣告／算不出來（號誌欄 {b.ClustersPerIndexBuffer}）";

        string value =
            $"系統碟 {SystemVolumeProbe.SystemDriveText()} 開機欄位（只解析前{NtfsBootSectorDecoder.SectorBytes}位元組；本次要求 {read.RequestedBytes} B／實得 {read.BytesRead} B）：OEM `{b.OemId}`"
            + $"・每扇區 {b.BytesPerSector} B・每叢 {b.SectorsPerClusterCount?.ToString() ?? b.SectorsPerCluster.ToString()} 扇區"
            + (b.SectorsPerCluster > 128 ? $"（號誌 0x{b.SectorsPerCluster:X2}）" : "") + $"＝{cluster}"
            + $"・保留扇區 {b.ReservedSectors}・媒體描述符 0x{b.MediaDescriptor:X2}"
            + $"・每磁軌 {b.SectorsPerTrack} 扇區／磁頭 {b.Heads}（歷史欄位，不代表現況）"
            + $"・隱藏扇區 {b.HiddenSectors:N0}"
            + $"・總扇區 {b.TotalSectors:N0}"
            + $"・每 MFT 記錄 {mftRecordText}・每索引緩衝區 {indexBuffer}"
            + $"・結尾標記 {(b.EndMarkerValid ? "0xAA55（在）" : "**不是 0xAA55**——原始欄位未確認，不當作正常量測")}"
            + "・界線：唯讀卷首前綴（可跨數個邏輯扇區），只解析前512B（**備份開機磁區在卷尾，本版未讀**，不能說「兩個開機磁區一致」）"
            + "・0x50 的校驗和欄本版**不宣稱**它是哪一種校驗，也不以未核校驗替內容背書"
            + "・卷序號刻意不列（機器識別資訊，與 fs.mft.stat 同一條界線）";

        string? issue = BootIssue(b);
        return new HardwareFact(BpbKey, Category, "NTFS 開機磁區 BPB（磁區 0）", value, "扇區",
            Source, FactTrustLevel.Measured, false, at, issue is null ? (double)b.TotalSectors : null,
            issue is null ? FactAvailability.Present : FactAvailability.Unknown, issue);
    }

    // ── FS-0002：MFT／MFTMirr 起點＋與驅動端對帳 ─────────────────────────

    private static HardwareFact MftLayoutFact(NtfsBootSectorInfo b, NtfsVolumeData? driver, DateTimeOffset at)
    {
        string? issue = BootIssue(b);
        ulong? totalClusters = b.GeometryValid && b.TotalSectors > 0 ? b.TotalSectors / b.SectorsPerClusterCount!.Value : null;
        if (totalClusters is { } clusters && (b.MftLcn >= clusters || b.MftMirrLcn >= clusters))
            issue ??= "開機磁區的 MFT／MFTMirr 起點在卷外，保留原始欄位，不確認其位置";
        issue ??= driver is null ? NoDriverSide : DriverComparisonIssue(b, driver, totalClusters);
        bool comparable = issue is null;
        string mftVerdict = driver is null
            ? string.Empty
            : !comparable ? "無法核對" : b.MftLcn == (ulong)driver.MftStartLcn ? "一致" : "**不一致**";
        string mirrVerdict = driver is null
            ? string.Empty
            : !comparable ? "無法核對" : b.MftMirrLcn == (ulong)driver.Mft2StartLcn ? "一致" : "**不一致**";
        string mftPair = driver is null
            ? b.MftLcn.ToString("N0")
            : b.MftLcn.ToString("N0") + "／驅動 " + driver.MftStartLcn.ToString("N0") + "（" + mftVerdict + "）";
        string mirrPair = driver is null
            ? b.MftMirrLcn.ToString("N0")
            : b.MftMirrLcn.ToString("N0") + "／驅動 " + driver.Mft2StartLcn.ToString("N0") + "（" + mirrVerdict + "）";

        // 卷內自洽：MFT 與 MFTMirr 都必須落在「這顆卷冊的叢數」之內。
        // 叢數取自開機磁區自己的總扇區÷每叢扇區——用同一個來源驗同一個來源，
        // 所以這條只能抓「自己內部矛盾」，抓不到「兩個來源一起錯」。
        string bounds;
        if (totalClusters is null)
        {
            bounds = "叢數算不出來（總扇區 0 或幾何不合法）——不判在不在卷內";
        }
        else
        {
            // Divide sectors directly. Multiplying by sector bytes first can wrap UInt64.
            bool mftInside = b.MftLcn < totalClusters.Value;
            bool mirrInside = b.MftMirrLcn < totalClusters.Value;
            bounds = $"叢數 {totalClusters:N0}：MFT 起始 {(mftInside ? "在卷內" : "**在卷外**")}、"
                + $"MFTMirr 起始 {(mirrInside ? "在卷內" : "**在卷外**")}";
        }

        string serial = driver is null
            ? "無法比對（驅動端讀不到）"
            : b.VolumeSerialNumber == driver.VolumeSerialNumber
                ? comparable ? "一致（值不列）" : "值相同但尚未確認（值不列）"
                : "**不一致**（值不列）";

        string value = $"系統碟 {SystemVolumeProbe.SystemDriveText()} MFT 起始 LCN：{mftPair}；MFTMirr 起始 LCN：{mirrPair}"
            + $"・卷序號兩來源：{serial}"
            + $"・卷內自洽：{bounds}"
            + "・界線：LCN 是叢號不是位元組位移（換算需乘每叢位元組，兩者都列在 fs.ntfs.bpb）；"
            + "兩個來源一致不代表 MFT 內容正確——那只證明「開機磁區與驅動對同一組起點有共識」，"
            + "內容正確性要靠逐條解析（屬明示觸發，本版未做）；兩邊都經Windows卷冊通路，非獨立硬體驗證";

        if (!comparable)
            return new HardwareFact(MftLayoutKey, Category, "NTFS MFT／MFTMirr 起點", value, "LCN",
                Source, FactTrustLevel.Derived, false, at, null,
                FactAvailability.Unknown, issue);

        return new HardwareFact(MftLayoutKey, Category, "NTFS MFT／MFTMirr 起點", value, "LCN",
            Source, FactTrustLevel.Measured, false, at, (double)b.MftLcn);
    }

    private static string? BootIssue(NtfsBootSectorInfo b)
    {
        if (!b.EndMarkerValid) return "開機磁區結尾標記不是 0xAA55，原始欄位未確認";
        if (!b.GeometryValid) return "開機磁區幾何不合法或超出本版支援範圍，原始欄位未確認";
        if (b.TotalSectors == 0) return "開機磁區總扇區為 0，無法確認卷冊範圍";
        if (b.BytesPerMftRecord is null) return "每筆 MFT 記錄大小無法解碼，原始欄位未確認";
        if (b.ClustersPerIndexBuffer != 0 && b.BytesPerIndexBuffer is null)
            return "索引緩衝區大小超出本版解碼範圍，原始欄位未確認";
        return null;
    }

    private static string? DriverComparisonIssue(NtfsBootSectorInfo b, NtfsVolumeData driver, ulong? clusters)
    {
        if (b.VolumeSerialNumber != driver.VolumeSerialNumber)
            return "卷序號不一致，可能不是同一卷冊或同一狀態；不跨身份核對起點（序號值不列）";
        if (NtfsVolumeDecoder.VolumeDataIssue(driver) is { } invalid)
            return "驅動卷冊資料未通過有效性檢查：" + invalid;
        if (b.BytesPerSector != driver.BytesPerSector || b.BytesPerCluster != driver.BytesPerCluster
            || driver.NumberSectors <= 0 || b.TotalSectors != (ulong)driver.NumberSectors
            || driver.TotalClusters <= 0 || clusters != (ulong)driver.TotalClusters)
            return "開機磁區與驅動的扇區／叢大小或卷冊範圍不同，LCN 來源範圍不可比，不判起點一致";
        if (driver.MftStartLcn < 0 || driver.Mft2StartLcn < 0
            || (ulong)driver.MftStartLcn >= clusters || (ulong)driver.Mft2StartLcn >= clusters)
            return "驅動端 MFT／MFTMirr 起點為負數或在卷外，不當作可比較位置";
        return null;
    }

    // ── 非 Present 的三種情形 ────────────────────────────────────────────

    private static HardwareFact Unreadable(string key, string name, DateTimeOffset at, uint error, string? why, bool targetUnknown) =>
        new(key, Category, name, targetUnknown ? "尚未確認（系統卷冊路徑未知）" : "", "", Source, FactTrustLevel.Unknown, false, at, null,
            error == 5 ? FactAvailability.InsufficientPrivilege : targetUnknown ? FactAvailability.Unknown : FactAvailability.ReadError,
            (why ?? "開機磁區讀不到") + (error == 0 ? "" : $"（Win32 錯誤 {error}）") + "——讀不到不等於沒有；"
            + "本鍵需要對系統卷冊的唯讀開啟權（管理員），沒有就是 InsufficientPrivilege 而不是「卷冊不存在」");

    private static HardwareFact TooShort(string key, string name, DateTimeOffset at, int bytes) =>
        new(key, Category, name, "", "", Source, FactTrustLevel.Unknown, false, at, null,
            FactAvailability.ReadError,
            $"只讀到 {bytes} 位元組（< {NtfsBootSectorDecoder.SectorBytes}）——不猜欄位。"
            + "短讀在正常碟上不該發生，出現時先懷疑讀取路徑而不是卷冊");

    private static HardwareFact ShortRead(string key, string name, DateTimeOffset at, int bytes, int requested) =>
        new(key, Category, name, "", "", Source, FactTrustLevel.Unknown, false, at, null,
            FactAvailability.ReadError,
            $"短讀：要求 {requested} 位元組、實際拿到 {bytes} 位元組（Win32 沒報錯）——"
            + "「打不開」與「讀不滿」是兩件事，這裡是後者；不拿不足的位元組去猜欄位");

    private static HardwareFact InvalidCount(string key, string name, DateTimeOffset at, int bytes, int allocated, int requested) =>
        new(key, Category, name, "", "", Source, FactTrustLevel.Unknown, false, at, null,
            FactAvailability.ReadError, $"回傳長度 {bytes}、要求 {requested} 與緩衝長度 {allocated} 矛盾或超出本版預算——不猜欄位");

    private static HardwareFact UnconfirmedFormat(string key, string name, DateTimeOffset at, string oemEvidence) =>
        new(key, Category, name, $"尚未確認（卷首 OEM 欄位：{oemEvidence}）", "", Source,
            FactTrustLevel.Unknown, false, at, null, FactAvailability.Unknown,
            $"開機磁區的 OEM 欄位為 {oemEvidence}，不是 `NTFS    `；"
            + "僅憑此欄位無法區分非 NTFS 與開機欄位損壞，不判本機不適用，也不解讀 NTFS 欄位；"
            + "只保留 8 位元組的轉義證據，不列卷序號");
}

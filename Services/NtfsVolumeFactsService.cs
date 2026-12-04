using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace XinSpect;

/// <summary>卷冊層查詢結果：失敗保留階段原因；尚未確認目標時不發 I/O，也不捏造 Win32 錯誤碼。</summary>
public sealed record VolumeProbeResult(byte[]? Data, uint Error, string? FailureReason = null, bool TargetUnknown = false);

/// <summary>系統卷冊的注入式查詢接縫：生產走 CreateFileW＋DeviceIoControl，測試餵假結果。</summary>
public interface IVolumeProbe
{
    /// <summary>對系統卷冊發出一個 FSCTL，回輸出緩衝與錯誤碼。開檔失敗回 (null, 開檔錯誤碼)。</summary>
    VolumeProbeResult Query(uint fsctl, uint minOutputBytes);
}

/// <summary>生產通路：唯讀開啟 \\.\C: 後 DeviceIoControl，用完即關。</summary>
public sealed class SystemVolumeProbe : IVolumeProbe
{
    public const uint GenericRead = 0x80000000;
    public const uint ShareReadWrite = 0x00000003;
    public const uint OpenExisting = 3;
    internal const uint MaxOutputBytes = 64 * 1024;
    private readonly Func<string, SafeFileHandle> _open;
    private readonly VolumeQuery _query;
    private readonly Func<int> _lastError;
    private readonly Func<string?> _resolvePath;
    internal delegate bool VolumeQuery(SafeFileHandle handle, uint code, byte[] buffer, out uint returned);

    public SystemVolumeProbe() : this(
        path => CreateFileW(path, GenericRead, ShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero),
        (SafeFileHandle handle, uint code, byte[] buffer, out uint returned) =>
            DeviceIoControl(handle, code, IntPtr.Zero, 0, buffer, (uint)buffer.Length, out returned, IntPtr.Zero),
        Marshal.GetLastWin32Error) { }

    // Inject only the native boundary; tests keep the real ownership and result-slicing path.
    internal SystemVolumeProbe(Func<string, SafeFileHandle> open, VolumeQuery query, Func<int> lastError,
        Func<string?>? resolvePath = null)
    {
        _open = open; _query = query; _lastError = lastError; _resolvePath = resolvePath ?? SystemVolumeDevicePath;
    }

    /// <summary>FSCTL_GET_NTFS_VOLUME_DATA＝CTL_CODE(FILE_DEVICE_FILE_SYSTEM,25,METHOD_BUFFERED,FILE_ANY_ACCESS)。</summary>
    public const uint FsctlGetNtfsVolumeData = 0x00090064;

    /// <summary>FSCTL_QUERY_USN_JOURNAL＝CTL_CODE(FILE_DEVICE_FILE_SYSTEM,61,METHOD_BUFFERED,FILE_ANY_ACCESS)。</summary>
    public const uint FsctlQueryUsnJournal = 0x000900F4;

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "CreateFileW")]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle handle, uint code, IntPtr inBuf, uint inSize,
        byte[] outBuf, uint outSize, out uint returned, IntPtr overlapped);

    /// <summary>
    /// 查詢目標：<b>系統卷冊</b>——由 <see cref="Environment.SystemDirectory"/> 推出磁碟機代號，
    /// 不是寫死 C:。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 為什麼要算：Windows 可以裝在 D:（多系統、自訂安裝、VM 映像）。寫死 C: 的程式
    /// 在那些機器上會去讀<b>另一個卷冊</b>的 BPB 與 FSCTL，然後把結果標成「系統碟」——
    /// 那不是讀不到，是<b>讀錯了還說得很有把握</b>，比三態失敗更糟。
    /// </para>
    /// <para>
    /// 推不出來時保持未知，不退回C:；讀取入口在開檔前回報原因。
    /// </para>
    /// </remarks>
    public static string? SystemVolume => SystemVolumeDevicePath();

    /// <summary>系統磁碟機代號（<c>D:</c> 這種兩字元形式）；推不出來回 <c>null</c>。</summary>
    public static string? SystemDriveLetter() => SystemDriveLetter(Environment.SystemDirectory);

    internal static string? SystemDriveLetter(string? systemDirectory)
    {
        if (string.IsNullOrWhiteSpace(systemDirectory) || systemDirectory.Contains('\0')) return null;
        string? root;
        try { root = System.IO.Path.GetPathRoot(systemDirectory); }
        catch (ArgumentException) { return null; }
        if (root is not { Length: >= 3 } || !char.IsAsciiLetter(root[0]) || root[1] != ':'
            || root[2] is not ('\\' or '/')) return null;
        return char.ToUpperInvariant(root[0]) + ":";
    }

    /// <summary>系統卷冊的裝置路徑（裝置命名空間形式）；推不出來回 <c>null</c>。</summary>
    public static string? SystemVolumeDevicePath()
    {
        string? letter = SystemDriveLetter();
        return letter is null ? null : @"\\.\" + letter;
    }

    /// <summary>回報用的磁碟機代號文字（<c>C:</c>／<c>D:</c>）；推不出來回「未知代號」。</summary>
    public static string SystemDriveText() => SystemDriveLetter() ?? "未知代號";


    public VolumeProbeResult Query(uint fsctl, uint minOutputBytes)
    {
        if (minOutputBytes > MaxOutputBytes) throw new ArgumentOutOfRangeException(nameof(minOutputBytes));
        string? path = _resolvePath();
        if (string.IsNullOrWhiteSpace(path)) return new VolumeProbeResult(null, 0, "系統卷冊裝置路徑未知；未呼叫CreateFileW，不猜C:", TargetUnknown: true);
        using var handle = _open(path);
        if (handle.IsInvalid) return new VolumeProbeResult(null, (uint)_lastError(), "CreateFileW開啟系統卷冊失敗");
        var buf = new byte[(int)Math.Max(minOutputBytes, 256u)];
        if (!_query(handle, fsctl, buf, out uint returned))
            return new VolumeProbeResult(null, (uint)_lastError(), "DeviceIoControl回報失敗");
        // A successful API call is not permission to slice outside the supplied buffer.
        if (returned > buf.Length) return new VolumeProbeResult(null, 13); // ERROR_INVALID_DATA
        return new VolumeProbeResult(buf[..(int)returned], 0);
    }
}

/// <summary>
/// NTFS 卷冊層事實服務（Vol 2 批次 B／FS-006 $MFT 統計＋FS-014 USN 篩選器狀態）。
/// <para>
/// 對已確認路徑的系統卷冊發兩個<b>唯讀</b> FSCTL（winioctl.h 出處已核），解析交
/// <see cref="NtfsVolumeDecoder"/>。<b>界線</b>：MFT 記錄數是長度÷記錄大小的估算（沒有逐條解析）；
/// USN 只報日誌的存在性與規模（內容讀回屬 FS-005 明示觸發，本版未做）；只掃系統碟（多卷冊屬明示觸發）；
/// 卷序號是機器識別資訊，刻意不列入值。
/// </para>
/// </summary>
public static class NtfsVolumeFactsService
{
    public const string Category = "檔案鑑識";
    public const string MftKey = "fs.mft.stat";
    public const string UsnKey = "fs.usn.state";

    /// <summary>ERROR_JOURNAL_DELETE_IN_PROGRESS（winerror.h）。</summary>
    public const uint ErrorJournalDeleteInProgress = 1178;

    /// <summary>ERROR_JOURNAL_NOT_ACTIVE（winerror.h）。</summary>
    public const uint ErrorJournalNotActive = 1179;

    private const string Source = "系統卷冊 FSCTL（唯讀）＋金標解碼器";

    public static IReadOnlyList<HardwareFact> CollectForThisMachine(DateTimeOffset at, IVolumeProbe? probe = null) =>
        Collect(at, probe ?? new SystemVolumeProbe());

    /// <summary>
    /// 同 <see cref="CollectForThisMachine(DateTimeOffset, IVolumeProbe)"/>，但把<b>這一次</b>解析到的
    /// 卷冊資料交出去，讓開機磁區那一側（<see cref="NtfsBootSectorFactsService"/>）不必再發一次 FSCTL。
    /// </summary>
    /// <remarks>
    /// 為什麼要這個 <c>out</c>：對帳的兩邊必須是<b>同一輪的同一份資料</b>。
    /// 若兩支服務各發一次 <c>FSCTL_GET_NTFS_VOLUME_DATA</c>，兩次之間卷冊可能剛好被掛載／卸載，
    /// 於是「不一致」可能只是兩次讀取之間世界變了——那是自己製造的假訊號。
    /// </remarks>
    public static IReadOnlyList<HardwareFact> CollectForThisMachine(
        DateTimeOffset at, IVolumeProbe? probe, out NtfsVolumeData? driverSide) =>
        Collect(at, probe ?? new SystemVolumeProbe(), out driverSide);

    public static IReadOnlyList<HardwareFact> Collect(DateTimeOffset at, IVolumeProbe probe) =>
        Collect(at, probe, out _);

    public static IReadOnlyList<HardwareFact> Collect(
        DateTimeOffset at, IVolumeProbe probe, out NtfsVolumeData? driverSide)
    {
        var mft = CollectMft(at, probe, out driverSide);
        var usn = CollectUsn(at, probe);
        return mft.Concat(usn).ToList();
    }

    private static IReadOnlyList<HardwareFact> CollectMft(
        DateTimeOffset at, IVolumeProbe probe, out NtfsVolumeData? driverSide)
    {
        driverSide = null;
        var r = probe.Query(SystemVolumeProbe.FsctlGetNtfsVolumeData, NtfsVolumeDecoder.VolumeDataBytes);
        if (r.Error != 0 || r.FailureReason is not null || r.TargetUnknown || r.Data is null)
            return [MftUnavailable(at, r.Error, r.FailureReason ?? "MFT 卷冊資料讀取失敗", r.TargetUnknown && r.Error == 0)];

        var v = NtfsVolumeDecoder.ParseVolumeData(r.Data);
        if (v is null)
            return [MftUnavailable(at, 0, $"輸出僅 {r.Data.Length} 位元組（< {NtfsVolumeDecoder.VolumeDataBytes}）——不猜欄位")];
        if (NtfsVolumeDecoder.VolumeDataIssue(v) is { } issue)
            return [MftUnavailable(at, 0, "NTFS卷冊輸出未通過有效性檢查：" + issue)];
        driverSide = v;

        long? records = NtfsVolumeDecoder.EstimateRecords(v);
        double usedPct = 100.0 * (v.TotalClusters - v.FreeClusters) / v.TotalClusters;
        string value = $"系統碟 {SystemVolumeProbe.SystemDriveText()} MFT 有效長度 {v.MftValidDataLength / 1048576.0:N1} MiB・記錄大小 {v.BytesPerFileRecordSegment} B"
            + "・記錄數≈" + (records is { } rec ? rec.ToString("N0") + "（長÷大小，估算未逐條解析）" : "無法估算（長度或記錄大小未確認）")
            + $"・叢 總 {v.TotalClusters:N0}／自由 {v.FreeClusters:N0}（已用 {usedPct:F1}%）"
            + $"・扇區 {v.BytesPerSector} B／簇 {v.BytesPerCluster} B・卷序號刻意不列（機器識別資訊）"
            + "・界線：統計是卷冊層事實，記錄數是估算；只掃系統碟（多卷冊屬明示觸發）；MFT 逐條解析屬明示觸發，本版未做";
        return
        [
            new HardwareFact(MftKey, Category, "NTFS MFT 卷冊統計", value, "條", Source,
                FactTrustLevel.Derived, false, at, records),
        ];
    }

    private static HardwareFact MftUnavailable(DateTimeOffset at, uint error, string why, bool targetUnknown = false) =>
        new(MftKey, Category, "NTFS MFT 卷冊統計", targetUnknown ? "尚未確認（系統卷冊路徑未知）" : "", "條", Source,
            FactTrustLevel.Unknown, false, at, null,
            error == 5 ? FactAvailability.InsufficientPrivilege : targetUnknown ? FactAvailability.Unknown : FactAvailability.ReadError,
            why + (error == 0 ? "" : "（Win32 錯誤 " + error + "）") + "——讀不到不等於沒有");

    private static IReadOnlyList<HardwareFact> CollectUsn(DateTimeOffset at, IVolumeProbe probe)
    {
        var r = probe.Query(SystemVolumeProbe.FsctlQueryUsnJournal, NtfsVolumeDecoder.UsnJournalV0Bytes);
        if (r.Error != 0 || r.FailureReason is not null || r.TargetUnknown || r.Data is null)
        {
            if (r.Error == ErrorJournalNotActive)
                return
                [
                    new HardwareFact(UsnKey, Category, "USN 變更日誌狀態", "", "", Source,
                        FactTrustLevel.Derived, false, at, null, FactAvailability.NotApplicable,
                        "系統碟 USN 日誌未啟用（錯誤 " + ErrorJournalNotActive + " ERROR_JOURNAL_NOT_ACTIVE）——如實；"
                        + "不是「沒有檔案變更」"),
                ];
            if (r.Error == ErrorJournalDeleteInProgress)
                return
                [
                    new HardwareFact(UsnKey, Category, "USN 變更日誌狀態", "", "", Source,
                        FactTrustLevel.Unknown, false, at, null, FactAvailability.ReadError,
                        "USN 日誌刪除進行中（錯誤 " + ErrorJournalDeleteInProgress + "）——過渡狀態，重查才知結果"),
                ];
            return
            [
                new HardwareFact(UsnKey, Category, "USN 變更日誌狀態",
                    r.TargetUnknown && r.Error == 0 ? "尚未確認（系統卷冊路徑未知）" : "", "", Source,
                    FactTrustLevel.Unknown, false, at, null,
                    r.Error == 5 ? FactAvailability.InsufficientPrivilege
                        : r.TargetUnknown && r.Error == 0 ? FactAvailability.Unknown : FactAvailability.ReadError,
                    (r.FailureReason ?? "USN 日誌查詢失敗")
                    + (r.Error == 0 ? "" : "（Win32 錯誤 " + r.Error + "）") + "——讀不到不等於沒有"),
            ];
        }

        var u = NtfsVolumeDecoder.ParseUsnJournal(r.Data);
        if (u is null)
            return
            [
                new HardwareFact(UsnKey, Category, "USN 變更日誌狀態", "", "", Source,
                    FactTrustLevel.Unknown, false, at, null, FactAvailability.ReadError,
                    $"USN 輸出 {r.Data.Length} 位元組：需要完整已知結構（V0 56／V1 64／V2 80）；截斷或未知版型不猜欄位"),
            ];

        long span = u.NextUsn - u.FirstUsn;
        string value = $"系統碟 {SystemVolumeProbe.SystemDriveText()} USN 日誌啟用（{u.Version}）：ID 0x{u.UsnJournalId:X}・FirstUsn {u.FirstUsn}・NextUsn {u.NextUsn}"
            + "・跨度≈" + (span / 1048576.0).ToString("N1") + " MiB（Next−First）"
            + "・上限 " + (u.MaximumSize / 1048576.0).ToString("N0") + " MiB・配置增量 " + (u.AllocationDelta / 1048576.0).ToString("N0") + " MiB"
            + (u.MaxUsn is { } m ? "・MaxUsn " + m : "")
            + "・界線：這是日誌的存在性與規模，不是內容；內容讀回屬 FS-005 明示觸發，本版未做";
        return
        [
            new HardwareFact(UsnKey, Category, "USN 變更日誌狀態", value, "", Source,
                FactTrustLevel.Derived, false, at, span),
        ];
    }
}

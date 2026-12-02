using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Text;

namespace XinSpect;

/// <summary>裝置下拉選單的一列。</summary>
public sealed class SmartDriveRow
{
    public SmartDriveRow(int index, string label) { Index = index; Label = label; }
    public int Index { get; }
    public string Label { get; }

    /// <summary>下拉項目的自動化名稱取自 ToString（DisplayMemberPath 只影響畫面），沒有這行會唸成型別名稱。</summary>
    public override string ToString() => Label;
}

/// <summary>一列 S.M.A.R.T. 資料：NVMe 時填 Name／ValueText，SATA 時四欄都填。</summary>
public sealed class SmartRow
{
    public SmartRow(string name, string valueText, string worstText, string rawText,
                    byte id = 0, ulong? rawValue = null)
    { Name = name; ValueText = valueText; WorstText = worstText; RawText = rawText; Id = id; RawValue = rawValue; }
    public string Name { get; }
    public string ValueText { get; }
    public string WorstText { get; }
    public string RawText { get; }

    /// <summary>SATA 屬性編號（9＝通電時間、12＝電源循環…）；NVMe 與分隔列為 0。</summary>
    public byte Id { get; }

    /// <summary>原始值的小端整數；沒有數值意義時為 <c>null</c>——**不要用 0 代替**。</summary>
    public ulong? RawValue { get; }
}

/// <summary>
/// S.M.A.R.T. 原始資料直讀：NVMe 走 <c>IOCTL_STORAGE_QUERY_PROPERTY</c>（StorageDeviceProtocolSpecificProperty，
/// log page 0x02 健康紀錄）；SATA 走經典的 <c>SMART_RCV_DRIVE_DATA</c>（disk.sys 代理，久經驗證的路線）。
/// </summary>
/// <remarks>
/// 誠實界線：SATA 屬性的「原始值」一律以六位元組原樣列出（十六進位＋小端整數），<b>不套任何廠商公式</b>
/// ——不同廠商對同一 ID 的 raw 定義不同，換算就是猜。
/// 安全界線：<b>刻意不使用原始 ATA_PASS-THROUGH</b>——實機測試發現特定驅動會無視逾時直接卡死 IRP，
/// 監控工具把使用者磁碟弄掛是不可接受的；SMART_RCV_DRIVE_DATA 由磁碟類別驅動代理，無此風險。
/// 匯流排預檢（StorageDeviceProperty 的 BusType）不通過者直接顯示不支援，不送可能卡住的命令。
/// </remarks>
public sealed class StorageSmartService : ObservableObject
{
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(IntPtr device, uint ioControlCode, byte[]? inBuffer, uint inSize,
        byte[] outBuffer, uint outSize, out uint returned, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CancelIoEx(IntPtr device, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateEvent(IntPtr attributes, bool manualReset, bool initialState, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetOverlappedResult(IntPtr device, IntPtr overlapped, out uint transferred, bool wait);

    [DllImport("kernel32.dll", EntryPoint = "RtlZeroMemory")]
    private static extern void ZeroMemory(IntPtr destination, UIntPtr length);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    private const uint GenericRead = 0x80000000;
    private const uint OpenExisting = 3;
    private const uint ShareReadWrite = 0x1 | 0x2;
    private const uint FileFlagOverlapped = 0x40000000;
    private const uint ErrorIOPending = 997;
    private const uint Infinite = 0xFFFFFFFF;

    /// <summary>
    /// x64 OVERLAPPED 的正確佈局（winbase.h）：Internal=0、InternalHigh=8、Offset=16、OffsetHigh=20、
    /// hEvent=24、sizeof=32。<b>不再手寫偏移</b>：配置用 <see cref="Marshal.SizeOf{T}"/>、
    /// hEvent 寫入用 <see cref="Marshal.StructureToPtr{T}"/>，欄位偏移以
    /// <see cref="Marshal.OffsetOf{T}(string)"/> 在單元測試釘死（見 patch-02 驗證步驟）。
    /// 曾經手寫 `WriteIntPtr(ov, IntPtr.Size, evt)` 把 hEvent 寫進 offset 8——那是 InternalHigh，
    /// 完成時被核心回寫覆蓋、真正收到 IRP 信號的 hEvent 恆為 NULL，每筆 NVMe 紀錄頁查詢都假性逾時。
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Overlapped64
    {
        public IntPtr Internal;      // offset 0：完成狀態（NTSTATUS）
        public IntPtr InternalHigh;  // offset 8：實際傳輸位元組數（核心完成時回寫）
        public uint Offset;          // offset 16：檔案偏移低 32 位（IOCTL 路徑不用，須為 0）
        public uint OffsetHigh;      // offset 20：檔案偏移高 32 位（IOCTL 路徑不用，須為 0）
        public IntPtr hEvent;        // offset 24：完成信號事件（x64 在 20→24 之間有對齊填充）
    }

    /// <summary>OVERLAPPED 大小以結構宣告推導（x64 = 32），不再手寫。</summary>
    private static readonly int OverlappedSize = Marshal.SizeOf<Overlapped64>();

    /// <summary>取消後仍等不到 IRP 完成的寬限；再等不到就把 ov／evt／buf 一起洩漏（見 ReadNvmeLogCore 註解）。</summary>
    private const uint CancelGraceMs = 2500;

    /// <summary>NVMe 紀錄頁查詢的等待上限；逾時就真的取消 I/O。</summary>
    private const uint NvmeLogTimeoutMs = 3000;

    /// <summary>
    /// NVMe 紀錄頁查詢<b>外層</b>上限：內層 <see cref="NvmeLogTimeoutMs"/> 只有在呼叫真的走到那次等待時
    /// 才擋得住；實測（2026-10-18）本機 <c>PhysicalDrive 2／4</c> 卡在<b>開檔或 IOCTL 本身</b>，
    /// 呼叫執行緒永遠拿不回控制權。預算＝內層等待 3.0 秒＋取消後 2.5 秒＋餘裕。
    /// </summary>
    private const int NvmeOuterBudgetMs = 6000;
    private const uint IoctlStorageQueryProperty = 0x2D1400;
    private const uint IoctlSmartRcvDriveData = 0x7C82C;   // CTL_CODE(IOCTL_DISK_BASE, 0x220B, METHOD_BUFFERED, FILE_READ_ACCESS)
    private const uint PropertyIdDeviceProperty = 0;
    public const uint NvmeLogPageHealth = 0x02;
    public const uint NvmeLogPageError = 0x01;   // 錯誤資訊紀錄
    /// <summary>
    /// 韌體槽資訊紀錄（Firmware Slot Information）。出處：Linux <c>include/linux/nvme.h</c> 的
    /// <c>NVME_LOG_FW_SLOT = 0x03</c> 與 <c>struct nvme_fw_slot_info_log</c>（<c>afi</c> ＋ <c>rsvd1[7]</c>
    /// ＋ <c>frs[7]</c>）；libnvme <c>src/nvme/types.h</c> 的 <c>struct nvme_firmware_slot</c> 寫成
    /// <c>char frs[7][8]</c>，兩份都指向 512 位元組、七個槽、每槽八個 ASCII 字元。
    /// <b>唯一使用它的地方是 P2-098 <c>pdev.fw.updatable</c></b>（見 <see cref="NvmeFwSlot"/>）。
    /// </summary>
    public const uint NvmeLogPageFirmwareSlot = 0x03;

    private bool _busy;
    public bool IsBusy { get => _busy; private set { if (SetProperty(ref _busy, value)) OnPropertyChanged(nameof(CanRead)); } }
    public bool CanRead => !_busy;

    private string _status = "選擇實體磁碟後按「讀取」。";
    public string Status { get => _status; private set => SetProperty(ref _status, value); }

    private string _kindText = "—";
    /// <summary>資料來源類別（NVMe 健康紀錄／ATA S.M.A.R.T.），誠實標明量的路徑。</summary>
    public string KindText { get => _kindText; private set => SetProperty(ref _kindText, value); }

    public ObservableCollection<SmartDriveRow> Drives { get; } = [];

    public ObservableCollection<SmartRow> Rows { get; } = [];

    /// <summary>
    /// 直讀到裝置自己回報的序號時發出（磁碟編號, 序號）。
    /// WMI 給的序號是 Windows 重組過的十六進位，與裝置自己說的常常不一樣；有真值就該用真值。
    /// </summary>
    public event Action<int, string>? SerialResolved;

    public StorageSmartService() => _ = RefreshDrivesAsync();

    /// <summary>重新列舉實體磁碟（Win32_DiskDrive：Index／型號／容量）。</summary>
    public async Task RefreshDrivesAsync()
    {
        try
        {
            var (list, models) = await Task.Run(() =>
            {
                var result = new List<SmartDriveRow>();
                var driveModels = new Dictionary<int, string>();
                using var searcher = new System.Management.ManagementObjectSearcher(
                    "SELECT Index, Model, Size FROM Win32_DiskDrive");
                foreach (var d in searcher.Get())
                {
                    var idx = Convert.ToInt32(d["Index"]);
                    var model = d["Model"]?.ToString() ?? "—";
                    var size = d["Size"] is null ? 0 : Convert.ToInt64(d["Size"]);
                    result.Add(new SmartDriveRow(idx, $"磁碟 {idx}：{model}（{size / 1024.0 / 1024 / 1024:0.#} GB）"));
                    driveModels[idx] = model;
                }
                return (result.OrderBy(r => r.Index).ToList(), (IReadOnlyDictionary<int, string>)driveModels);
            });
            _driveModels = models;
            Drives.Clear();
            foreach (var r in list) Drives.Add(r);
        }
        catch (Exception ex)
        {
            Status = "無法列舉實體磁碟：" + ex.Message;
        }
    }

    /// <summary>磁碟編號→型號（Win32_DiskDrive.Model，列舉時一併記下；只讀快照，列舉後整體換替）。</summary>
    private IReadOnlyDictionary<int, string> _driveModels = new Dictionary<int, string>();

    /// <summary>查詢未回應（逾時未完成）的磁碟：本次執行不再嘗試，避免每次都留下一個卡死的執行緒。</summary>
    private readonly HashSet<int> _noResponse = new();

    /// <summary>
    /// 依下拉選單目前的索引讀取。選單以 XAML 字面值指定 SelectedIndex 時，會在 ItemsSource
    /// （繫結、且 DataContext 由外殼延遲繼承）還空著時被強制成 -1 且不會自己回到 0——
    /// 舊版就是因此按下「讀取」完全沒反應。索引無效時退回第一顆，清單為空時如實回報並重新列舉。
    /// </summary>
    /// <returns>實際使用的選單索引；清單為空時回傳 -1。</returns>
    public int ReadSelected(int uiIndex)
    {
        if (Drives.Count == 0)
        {
            Status = "尚未列舉到實體磁碟（Win32_DiskDrive 無結果）；正在重新列舉，稍候再按一次。";
            _ = RefreshDrivesAsync();
            return -1;
        }
        int i = uiIndex >= 0 && uiIndex < Drives.Count ? uiIndex : 0;
        Read(Drives[i].Index);
        return i;
    }

    /// <summary>讀取指定實體磁碟的 SMART：先判匯流排，NVMe 走協定查詢、SATA/ATA 走 SMART_RCV_DRIVE_DATA。</summary>
    public void Read(int physicalDriveIndex)
    {
        if (IsBusy) return;
        _ = ReadAsync(physicalDriveIndex);
    }

    private async Task ReadAsync(int index)
    {
        IsBusy = true;
        Rows.Clear();
        if (_noResponse.Contains(index))
        {
            KindText = "—";
            Status = "此磁碟先前查詢未回應（已放棄）。直讀在此儲存堆疊上不支援，不影響磁碟本身；這不是磁碟沒有 SMART。";
            IsBusy = false;
            return;
        }
        Status = $"讀取 \\\\.\\PHYSICALDRIVE{index} …";
        try
        {
            var task = Task.Run(() =>
            {
                var bus = TryGetBusType(index, out string busName);
                // 通道判定問 ChannelOf；虛擬層與 SAS 不推定能接受 NVMe／ATA 命令。
                return ChannelOf(bus) switch
                {
                    StorageBusChannel.Nvme => TryReadNvmeLog(index) is { } nvme
                        ? ("NVMe 健康紀錄（log page 0x02，DeviceIoControl 直讀；匯流排 " + busName + "）", DecodeNvmeHealth(nvme)
                           .Concat(new[] { new SmartRow("── 硬體識別 ──", "", "", "") })
                           .Concat(TryReadNvmeIdentify(index) is { } nvi ? DecodeNvmeIdentify(nvi) : new[] { new SmartRow("NVMe Identify Controller", "不支援（儲存堆疊未回應協定查詢）", "", "") })
                           .Concat(new[] { new SmartRow("── 錯誤紀錄 ──", "", "", "") })
                           // 「這顆碟開始要壞了」最早的證據在 log page 0x01；讀不到就說讀不到，不猜
                           .Concat(TryReadNvmeLog(index, NvmeLogPageError) is { } errs
                               ? DecodeNvmeErrorLog(errs)
                               : new[] { new SmartRow("錯誤資訊紀錄（log page 0x01）", "讀不到（儲存堆疊未回應這一頁的協定查詢；USB 外接盒多半不轉發 NVMe 命令）", "", "") })
                           .ToList())
                        : throw new InvalidOperationException("NVMe 裝置的健康紀錄讀取失敗（儲存堆疊未回應協定查詢）。"),
                    StorageBusChannel.Ata => TryReadAtaSmartClassic(index) is { } ata
                        ? ("ATA S.M.A.R.T. 屬性（SMART_RCV_DRIVE_DATA，原始欄位照列；匯流排 " + busName + "）",
                           DecodeAtaAttributes(ata, _driveModels.TryGetValue(index, out var driveModel) ? driveModel : null)
                           .Concat(new[] { new SmartRow("── 硬體識別 ──", "", "", "") })
                           .Concat(TryReadAtaIdentify(index) is { } ati ? DecodeAtaIdentify(ati) : new[] { new SmartRow("ATA IDENTIFY DEVICE", "不支援（驅動拒絕命令）", "", "") })
                           .ToList())
                        : throw new InvalidOperationException(
                            "此磁碟不支援直讀（驅動拒絕 SMART_RCV_DRIVE_DATA）——" +
                            "這是此儲存控制器不開放此命令，不代表磁碟本身有問題。" +
                            "需要時可用磁碟原廠工具（如 Kingston SSD Manager）查看 SMART。"),
                    _ => throw new InvalidOperationException($"此匯流排（{busName}）不支援 SMART 直讀；不送可能卡住的原始命令。"),
                };
            }, CancellationToken.None);

            // 斷路器：部分儲存堆疊（實測：本機 Server 2025 + Intel NVMe）對協定查詢不回應且無視逾時。
            // 15 秒未完成就放棄並標記——UI 不能陪它卡死；卡住的執行緒由系統收留（每次每磁碟至多一條）。
            var done = await Task.WhenAny(task, Task.Delay(15000));
            if (done != task)
            {
                _noResponse.Add(index);
                KindText = "—";
                Status = "直讀查詢未回應（15 秒），已放棄並標記此磁碟。此儲存堆疊不支援直讀；這不是磁碟沒有 SMART，需要時請用磁碟原廠工具。";
                return;
            }

            // 已完成，await 不會等待；用 await 而非 Result 是為了讓失敗訊息保持原句——
            // Result 會包成 AggregateException，畫面上就會多出一句「One or more errors occurred.」
            var (kind, rows) = await task;
            KindText = kind;
            foreach (var r in rows) Rows.Add(r);
            Status = "讀取完成。";
            // 識別資料裡有裝置自己回報的序號就往外送，讓儲存卡片改用真值（沒讀就不主動發 IOCTL）
            if (SerialFromRows(rows) is { } serial) SerialResolved?.Invoke(index, serial);
        }
        catch (Exception ex)
        {
            KindText = "—";
            Status = "讀取失敗：" + ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    // ── 共用：開啟實體磁碟與匯流排偵測 ─────────────────────────────────────

    private static IntPtr OpenDrive(int index)
    {
        var h = CreateFile($@"\\.\PHYSICALDRIVE{index}", GenericRead, ShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        return h == new IntPtr(-1) ? IntPtr.Zero : h;
    }

    // ── 共用：受看門狗保護的協定查詢（外加斷路器） ────────────────────────

    /// <summary>
    /// 受看門狗保護的協定查詢，外加「問過不回來就別再問」的斷路器。
    /// </summary>
    /// <remarks>
    /// 回傳值與直接 <see cref="DiskIo.Guarded{T}"/> 完全相同——跳過時回 <c>null</c>，而逾時本來也是回
    /// <c>null</c>，呼叫端拿到的判定逐字不變。省下的是<b>重複等待</b>與<b>每輪都要再洩一條卡死執行緒</b>。
    /// <paramref name="op"/> 是鍵的一半，必須分辨「哪一條查詢」：同一顆碟的匯流排型別讀得到
    /// （毫秒級）而 NVMe 健康紀錄逾時，是兩件不同的事，混用同一個鍵會把好的那條也一起放棄。
    /// 背景與取捨寫在 <see cref="StorageProbeBreaker"/>。
    /// </remarks>
    private static T? GuardedRead<T>(int index, string op, Func<T?> read) where T : class
    {
        if (StorageProbeBreaker.ShouldSkip(index, op)) { StorageProbeBreaker.CountSkip(); return null; }
        var (value, timedOut) = DiskIo.GuardedProbe(read);
        if (timedOut) StorageProbeBreaker.Trip(index, op);
        return value;
    }

    /// <summary><see cref="GuardedRead{T}"/> 的實值型別版本；語意相同。</summary>
    private static T? GuardedReadValue<T>(int index, string op, Func<T?> read) where T : struct
    {
        if (StorageProbeBreaker.ShouldSkip(index, op)) { StorageProbeBreaker.CountSkip(); return null; }
        var (value, timedOut) = DiskIo.GuardedProbeValue(read);
        if (timedOut) StorageProbeBreaker.Trip(index, op);
        return value;
    }

    /// <summary>
    /// 匯流排分出來的<b>通道</b>：決定「用哪一套命令集問這顆裝置」。
    /// 本專案只有兩條可引用的直讀路徑（NVMe 協定查詢、ATA 命令集），其餘一律 <see cref="None"/>。
    /// </summary>
    public enum StorageBusChannel
    {
        /// <summary>沒有對應的唯讀查詢路徑（USB 外接盒、RAID 虛擬碟、虛擬磁碟、未知）。</summary>
        None,
        /// <summary>NVMe 協定查詢（IOCTL_STORAGE_QUERY_PROPERTY 加上 ProtocolType = 3）。</summary>
        Nvme,
        /// <summary>ATA／SATA 命令集（SMART_RCV_DRIVE_DATA／IDENTIFY DEVICE）。</summary>
        Ata,
    }

    /// <summary>
    /// STORAGE_BUS_TYPE 的數值→通道，<b>全專案唯一一份</b>（SMART 直讀與 P2-098 可更新性都問這裡）。
    ///
    /// <para>
    /// 17＝BusTypeNvme 才走現有 NVMe 協定通道；3＝BusTypeAta、11＝BusTypeSata 走 ATA。
    /// 16＝BusTypeSpaces 只表示 Storage Spaces 虛擬層，不證明底層裝置協定；
    /// 10＝BusTypeSas 也不證明是可接受 ATA 命令的 SATA 裝置。
    /// 本專案尚未為這兩者核定 pass-through 通道，回 None 並保留原始匯流排名稱，
    /// 不把「尚無通道」冒充硬體不支援 SMART。
    /// </para>
    ///
    /// <para>
    /// <b>出處：</b>本機 Windows SDK 的 <c>um/winioctl.h</c>（10.0.28000.0）
    /// 的 <c>typedef enum _STORAGE_BUS_TYPE</c>，值由 0 起逐項加一。
    /// 2026-10-19 以本機實測對照過：CIM 的 <c>MSFT_PhysicalDisk.BusType</c> 對同一批碟給出
    /// NVMe＝17、SATA＝11，與該列舉一致（見 <c>GATE-LOG-266</c>）。
    /// </para>
    /// </summary>
    public static StorageBusChannel ChannelOf(uint bus) => bus switch
    {
        17 => StorageBusChannel.Nvme,
        3 or 11 => StorageBusChannel.Ata,
        _ => StorageBusChannel.None,
    };

    /// <summary>
    /// STORAGE_BUS_TYPE 的數值→名稱，<b>全專案唯一一份</b>。
    ///
    /// <para>
    /// <b>這一輪修掉的缺陷（2026-10-19）：</b>原本專案裡有<b>兩份</b>這種對照表
    /// （這裡的 ReadBusTypeCore 與 <see cref="DiskInfoService"/> 的 BusZh），
    /// 兩份都從列舉中段開始<b>位移一格</b>，而且彼此不一致：同一顆碟在兩個畫面可以標成不同匯流排
    /// （例：17 在這裡被寫成「SCM/NVMe 類」；DiskInfoService 把 12 寫成 SAS、13 寫成 SD）。
    /// 逐項核對 SDK 列舉後更正，並讓 <see cref="DiskInfoService"/> 改呼叫這裡——
    /// <b>兩份表遲早會再漂開一次，收斂成一份才是修法</b>（論述見 <c>GATE-LOG-266</c>）。
    /// </para>
    /// </summary>
    public static string BusTypeName(uint bus) => bus switch
    {
        1 => "SCSI", 2 => "ATAPI", 3 => "ATA", 4 => "IEEE 1394", 5 => "SSA", 6 => "Fibre Channel",
        7 => "USB", 8 => "RAID", 9 => "iSCSI", 10 => "SAS", 11 => "SATA", 12 => "SD", 13 => "MMC",
        14 => "Virtual（虛擬磁碟）", 15 => "FileBackedVirtual（檔案後端虛擬磁碟）",
        16 => "Storage Spaces", 17 => "NVMe", 18 => "SCM", 19 => "UFS", 20 => "NVMe over Fabrics",
        _ => bus > 0 ? $"BusType {bus}（不在已知列舉內）" : "未知",
    };

    /// <summary>StorageDeviceProperty 的 BusType（STORAGE_DEVICE_DESCRIPTOR 的位元組 @28）：
    /// 通道判定見 <see cref="ChannelOf"/>、名稱見 <see cref="BusTypeName"/>，兩者都不在這裡寫第二份。失敗回 0。</summary>
    /// <remarks>走 <see cref="DiskIo.GuardedValue"/>：某些碟的 IOCTL 會卡在核心裡不回來，卡住就當讀不到。</remarks>
    public static uint TryGetBusType(int index, out string busName)
    {
        var got = GuardedReadValue(index, nameof(TryGetBusType), () => ReadBusTypeCore(index));
        busName = got?.Name ?? "未知";
        return got?.Bus ?? 0;
    }

    private static (uint Bus, string Name)? ReadBusTypeCore(int index)
    {
        var handle = OpenDrive(index);
        if (handle == IntPtr.Zero) return null;
        try
        {
            var buf = new byte[512];
            BitConverter.GetBytes(PropertyIdDeviceProperty).CopyTo(buf, 0);   // StorageDeviceProperty
            BitConverter.GetBytes(0u).CopyTo(buf, 4);                         // PropertyStandardQuery
            if (!DeviceIoControl(handle, IoctlStorageQueryProperty, buf, (uint)buf.Length, buf, (uint)buf.Length, out uint ret, IntPtr.Zero)
                || ret < 32)
                return null;
            byte bus = buf[28];   // BusType 是一個位元組（offset 24 是 SerialNumberOffset，別讀錯）
            // 名稱一律問 BusTypeName（唯一一份，逐項對準 SDK 的 STORAGE_BUS_TYPE）
            return (bus, BusTypeName(bus));
        }
        finally { CloseHandle(handle); }
    }

    /// <summary>
    /// 以 <b>overlapped</b> 模式開啟 <c>\\.\PHYSICALDRIVE{index}</c>：這是磁碟 I/O 唯一能真的取消的路。
    /// </summary>
    /// <remarks>
    /// 原本用 <c>OpenExisting</c> 同步開啟，配合 <see cref="DiskIo.Guarded{T}"/> 的「逾時就不等它」策略。
    /// 2026-10-14 傾印（<c>work/hangdiag.ps1</c>）顯示那個策略有洞：<c>Task.Wait(timeout)</c> 逾時後，
    /// 執行緒其實卡在 <c>DeviceIoControl</c> 的核心不可中斷等待，<b>永遠不釋放</b>——每讀一顆逾時的碟就洩一條，
    /// 一路把執行緒集區吃光，最後整個行程沒有一條執行緒能繼續，全套測試連結果都印不出來。
    /// 逾時放棄只是「呼叫端不等」，不是「I/O 結束」。
    /// </remarks>
    private static IntPtr OpenDriveOverlapped(int index)
    {
        var h = CreateFile($@"\\.\PHYSICALDRIVE{index}", GenericRead, ShareReadWrite, IntPtr.Zero,
            OpenExisting, FileFlagOverlapped, IntPtr.Zero);
        return h == new IntPtr(-1) ? IntPtr.Zero : h;
    }

    /// <summary>同步的 <c>DeviceIoControl</c>；呼叫端負責確保 <paramref name="overlapped"/> 不為 0。</summary>
    [DllImport("kernel32.dll", EntryPoint = nameof(DeviceIoControl), SetLastError = true)]
    private static extern bool DeviceIoControlSync(IntPtr device, uint ioControlCode, byte[]? inBuffer, uint inSize,
        byte[] outBuffer, uint outSize, out uint returned, IntPtr overlapped);

    /// <summary>非託管緩衝版本：給 IRP 生命週期超出 P/Invoke 呼叫的 overlapped I/O 用（審計 #16）。</summary>
    [DllImport("kernel32.dll", EntryPoint = nameof(DeviceIoControl), SetLastError = true)]
    private static extern bool DeviceIoControlNative(IntPtr device, uint ioControlCode, IntPtr inBuffer, uint inSize,
        IntPtr outBuffer, uint outSize, out uint returned, IntPtr overlapped);

    // ── NVMe ───────────────────────────────────────────────────────────────

    /// <summary>
    /// 以 StorageDeviceProtocolSpecificProperty 取指定 NVMe 紀錄頁 512 位元組；失敗或逾時回 null。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>兩層防護，缺一不可</b>：內層是 <see cref="ReadNvmeLogCore"/> 的 overlapped I/O——
    /// <c>WaitForSingleObject</c> 逾時後真的 <c>CancelIoEx</c>；沒讀到再由
    /// <see cref="StorageProbeBreaker.Report"/> 記帳。
    /// </para>
    /// <para>
    /// <b>外層上限是 2026-10-18 補上的，因為內層的前提被實測推翻。</b>內層能取消的前提是
    /// 「呼叫會走到那次等待」；本機實測（逐顆磁碟計時，見 <c>Tests/NvmeOverlappedIoTests</c>）
    /// <c>PhysicalDrive 2／4</c> 的呼叫做不到那一步——它卡在<b>開檔或 IOCTL 本身</b>，
    /// 於是 <c>CancelIoEx</c> 根本沒機會送出，呼叫執行緒永遠不回來。後果不是「這一項讀不到」，
    /// 而是整條收集鏈卡死：headless <c>--json</c> 跑 35 分鐘沒有輸出、行程連
    /// <c>taskkill /F</c> 都殺不掉（停留在核心不可中斷等待）。
    /// </para>
    /// <para>
    /// <b>為什麼可以直接洩執行緒（2026-10-14 的禁令在這裡有條件解禁）</b>：那條禁令的成因是
    /// 「同一條查詢被反覆呼叫，每輪多洩一條，把執行緒集區吃光」。現在兩個條件都不成立——
    /// ① 逾時會 <see cref="StorageProbeBreaker.Trip"/>，冷卻期間整條查詢直接跳過，
    /// 一顆碟一條查詢一個冷卻期內最多洩一條；② 這裡用<b>專屬執行緒</b>而不是執行緒集區，
    /// 就算真的洩掉，也不會餓死集區（那正是 2026-10-14 傾印裡整份行程連結果都印不出來的原因）。
    /// 交換的是「一條背景執行緒永遠不回來」換「呼叫端一定拿得回控制權」——後者才是
    /// 「讀不到」能被誠實回報的前提。
    /// </para>
    /// <para>
    /// <b>取消是「請求」不是「保證」</b>：<c>CancelIoEx</c> 會立即讓呼叫端拿回控制權，但底層 IRP
    /// 仍可能被卡在驅動的取消常式裡。
    /// </para>
    /// </remarks>
    public static byte[]? TryReadNvmeLog(int index, uint logPage = NvmeLogPageHealth)
    {
        string op = $"{nameof(TryReadNvmeLog)}.{logPage}";
        if (StorageProbeBreaker.ShouldSkip(index, op)) { StorageProbeBreaker.CountSkip(); return null; }

        var probe = BoundedProbeValue(() => ReadNvmeLogCore(index, logPage), NvmeOuterBudgetMs);
        byte[]? log = null;
        bool timedOut = true;   // 外層逾時時 probe.Value 為 null，這裡的初值就是那個情況的答案
        if (probe.Value is { } inner) { log = inner.Log; timedOut = inner.TimedOut || probe.TimedOut; }
        StorageProbeBreaker.Report(index, op, log is not null && !timedOut);
        return log;
    }

    /// <summary>
    /// 在<b>專屬</b>執行緒上跑 <paramref name="read"/>，最多等 <paramref name="budgetMs"/>；
    /// 逾時就把那條執行緒留在原地（中止不了，理由見 <see cref="NvmeOuterBudgetMs"/>）。
    /// </summary>
    /// <remarks>
    /// 刻意不用 <c>Task.Run</c>／<see cref="DiskIo.GuardedProbe{T}"/>：那裡借的是執行緒集區，
    /// 而集區被卡死的查詢吃光時，整個行程連一行輸出都印不出來（2026-10-14 傾印）。
    /// 逾時回 <c>TimedOut=true</c>；讀取自己拋例外回讀不到但不標逾時——
    /// 「裝置回一句不支援」與「裝置不回來」是兩件事，把它們混在一起會讓斷路器放棄本來讀得到的地方。
    /// </remarks>
    private static (T? Value, bool TimedOut) BoundedProbeValue<T>(Func<T> read, int budgetMs) where T : struct
    {
        T result = default;
        var t = new System.Threading.Thread(() =>
        {
            try { result = read(); }
            catch { /* 讀取自己拋例外：不是逾時，由呼叫端記成讀不到 */ }
        })
        { IsBackground = true, Name = "XinSpect-nvme-probe" };
        t.Start();
        return t.Join(budgetMs) ? (result, false) : (null, true);
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    private static (byte[]? Log, bool TimedOut) ReadNvmeLogCore(int index, uint logPage)
    {
        var handle = OpenDriveOverlapped(index);
        if (handle == IntPtr.Zero) return (null, false);

        // 事件與重疊結構手動配置：這條路徑沒有 SafeHandle，出事時靠 finally 逐一釋放。
        // P1-3 原則：ov／evt／buf 三塊是同一條 IRP 的寫回目標，生命週期必須同進退——
        // IRP 還在跑就一塊都不能釋放（核心會回寫 ov、信號 evt）；IRP 確定結束才能全釋放。
        IntPtr evt = IntPtr.Zero, ov = IntPtr.Zero, buf = IntPtr.Zero;
        bool irpStillOutstanding = false;   // 逾時且寬限期內沒等到完成：三塊資源一起刻意洩漏
        try
        {
            evt = CreateEvent(IntPtr.Zero, true, false, null);
            if (evt == IntPtr.Zero) return (null, false);
            ov = Marshal.AllocHGlobal(OverlappedSize);
            ZeroMemory(ov, (UIntPtr)OverlappedSize);
            // P1-2 修正：以正確宣告的結構填值再整塊拷進非託管記憶體，hEvent 落在 offset 24；
            // Offset/OffsetHigh 保持 0（DeviceIoControl 的 IOCTL 不用檔案偏移，但不可是垃圾值）。
            var ovInit = new Overlapped64 { hEvent = evt };
            Marshal.StructureToPtr(ovInit, ov, false);

            var scope = logPage == NvmeLogPageHealth ? NvmeProtocolScope.Device : NvmeProtocolScope.Adapter;
            var cmd = NvmeProtocolQuery.CreateRequest(NvmeProtocolQuery.LogPage, logPage, 512, scope);
            int bufLen = cmd.Length;
            // 審計 #16：緩衝區改非託管——managed 陣列在 P/Invoke 返回後即解除 pinning，
            // 而逾時路徑的 IRP 可能之後才完成並寫入原位址（堆積毀損）。非託管緩衝在逾時路徑
            // 上刻意洩漏（斷路器不再重問，洩漏有界約 560 bytes／每次卡死的碟），IRP 想多晚完成都安全。
            IntPtr bufLocal = Marshal.AllocHGlobal(bufLen);
            buf = bufLocal;
            ZeroMemory(buf, (UIntPtr)bufLen);
            Marshal.Copy(cmd, 0, buf, bufLen);

            // METHOD_BUFFERED：輸入與輸出共用同一緩衝區，命令頭必須以輸入傳入才會到達驅動
            bool ok = DeviceIoControlNative(handle, IoctlStorageQueryProperty, buf, (uint)bufLen, buf, (uint)bufLen, out uint ret, ov);
            if (!ok)
            {
                uint err = (uint)Marshal.GetLastWin32Error();
                if (err != ErrorIOPending)
                {
                    Marshal.FreeHGlobal(buf); buf = IntPtr.Zero;   // IRP 未送出，立即安全釋放
                    return (null, false);
                }

                // 還在跑：等它，最多 NvmeLogTimeoutMs。逾時就 CancelIoEx 請求取消。
                // 取消是「請求」不是「保證」（本機實測取消請求可能卡在裝置逾時佇列），
                // 所以取消後以事件等待為準：等到信號＝IRP 已了結，三塊資源可安全釋放；
                // 寬限期內仍沒信號＝IRP 還在核心手上，ov／evt／buf 一起刻意洩漏——
                // 寫進已釋放的記憶體或信號已關閉的控制代碼，比洩漏約 570 bytes 更糟；
                // 斷路器保證同一顆碟不再重問，洩漏有界（2026-10-14 慣例：洩有界之漏，換不毀堆）。
                uint wait = WaitForSingleObject(evt, NvmeLogTimeoutMs);
                if (wait != 0 /* WAIT_OBJECT_0 */)
                {
                    CancelIoEx(handle, ov);
                    uint grace = WaitForSingleObject(evt, CancelGraceMs);   // P1-3：以「等完成事件」取代裸 sleep
                    if (grace != 0 /* WAIT_OBJECT_0 */)
                        irpStillOutstanding = true;   // finally 據此跳過釋放，整組洩漏
                    return (null, true);
                }
                if (!GetOverlappedResult(handle, ov, out ret, false))
                {
                    Marshal.FreeHGlobal(buf); buf = IntPtr.Zero;      // IRP 已結束，安全釋放
                    return (null, false);
                }
            }

            if (ret > (uint)bufLen)
            {
                Marshal.FreeHGlobal(buf); buf = IntPtr.Zero;
                return (null, false);
            }
            var response = new byte[(int)ret];
            Marshal.Copy(buf, response, 0, response.Length);
            var log = NvmeProtocolQuery.ReadPayload(response, ret, NvmeProtocolQuery.LogPage, 512);
            Marshal.FreeHGlobal(buf); buf = IntPtr.Zero;
            return (log, false);
        }
        finally
        {
            // P1-3：IRP 未了結時 ov／evt（連同 buf）一起留給核心——它還要回寫 ov、信號 evt。
            if (buf != IntPtr.Zero) { /* irpStillOutstanding：刻意洩漏（有界，斷路器把關） */ }
            if (!irpStillOutstanding)
            {
                if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf);
                if (ov != IntPtr.Zero) Marshal.FreeHGlobal(ov);
                if (evt != IntPtr.Zero) CloseHandle(evt);
            }
            CloseHandle(handle);
        }
    }

    /// <summary>NVMe 健康紀錄（512B）→ 資料列。位移依 NVMe 1.3+ 規格的 SMART / Health Information log。</summary>
    public static List<SmartRow> DecodeNvmeHealth(byte[] log)
    {
        // 位移只在 NvmeHealth／NvmeLogDecoder 出現一次。1.9.1 之前這裡自己算位移，而且錯了兩處：
        // 關鍵警告被當成 2 位元組（規格是 1），把溫度／備用空間／已使用壽命整批推後一格；
        // 128 位元計數器被當成 8 位元組，把寫入量之後的每一個計數器都推錯位置。
        // 那個 bug 帶了三個發佈版，正因為「顯示」與「取值」各有一套位移，一套對一套錯。
        var h = NvmeHealth.Decode(log)
            ?? throw new InvalidOperationException("NVMe 健康紀錄長度不足 512 位元組。");

        string DuText(ulong units, NvmeDataUnitState state)
        {
            if (state == NvmeDataUnitState.NotReported) return "未回報（完整 128-bit 欄位為 0）";
            if (state == NvmeDataUnitState.UnsupportedHighBits) return "已回報，但超出本工具低 64-bit 換算能力（高半部非零）";
            double bytes = units * 512000.0;   // 1 單位 = 1000 × 512 位元組；原欄位向上取整
            return bytes >= 1e12 ? $"≈{bytes / 1e12:0.000} TB（{units:N0} 單位；向上取整）"
                 : bytes >= 1e9 ? $"≈{bytes / 1e9:0.0} GB（{units:N0} 單位；向上取整）"
                 : $"≈{bytes / 1e6:0} MB（{units:N0} 單位；向上取整）";
        }

        static string CounterText(ulong value, NvmeCounterState state, string suffix = "") => state switch
        {
            NvmeCounterState.LegacyUnspecified or NvmeCounterState.Reported => $"{value:N0}{suffix}",
            NvmeCounterState.UnsupportedHighBits => "不可用（128 位元高半部非零；超出本程式 64 位元計數範圍）",
            _ => "不可用（計數狀態不支援）",
        };

        static string SpareText(byte raw, byte? valid) => valid is { } value
            ? $"{value}%" : $"未知（raw={raw}；超出 0–100%）";

        var warns = NvmeLogDecoder.CriticalWarnings(h.CriticalWarning);

        var rows = new List<SmartRow>
        {
            // 原始位元組照留（0x00 就是「沒有任何警告」），但底下逐條說出到底哪一位元亮了
            new("關鍵警告", warns.Count == 0 ? $"無（0x{h.CriticalWarning:X2}）"
                                            : $"{warns.Count} 項（0x{h.CriticalWarning:X2}）", "", ""),
        };
        foreach (var w in warns)
            rows.Add(new SmartRow($"　└ 位元 {w.Bit}：{w.Name}", w.Meaning, "", ""));

        rows.Add(new("溫度（綜合）", h.CompositeTempCelsius is { } c ? $"{c} °C" : "—", "", ""));
        rows.Add(new("可用備用空間",
            $"{SpareText(h.AvailableSparePercent, h.ValidAvailableSparePercent)}（門檻 {SpareText(h.SpareThresholdPercent, h.ValidSpareThresholdPercent)}）", "", ""));
        rows.Add(new("已使用壽命（Percentage Used）", $"{h.PercentageUsed}%", "", ""));
        rows.Add(new("累計讀取（Data Units Read）", DuText(h.DataUnitsRead, h.DataUnitsReadState), "", ""));
        rows.Add(new("累計寫入（Data Units Written）", DuText(h.DataUnitsWritten, h.DataUnitsWrittenState), "", ""));
        rows.Add(new("通電時間", CounterText(h.PowerOnHours, h.PowerOnHoursState, " 小時（0 代表不足一小時）"), "", ""));
        rows.Add(new("電源循環", CounterText(h.PowerCycles, h.PowerCyclesState, " 次"), "", ""));
        rows.Add(new("不安全關機", CounterText(h.UnsafeShutdowns, h.UnsafeShutdownsState, " 次"), "", ""));
        rows.Add(new("媒體與資料完整性錯誤", CounterText(h.MediaErrors, h.MediaErrorsState), "", ""));
        rows.Add(new("錯誤資訊紀錄項目", CounterText(h.ErrorLogEntries, h.ErrorLogEntriesState), "", ""));
        return rows;
    }

    /// <summary>
    /// 錯誤資訊紀錄（log page 0x01）→ 資料列。空槽位（錯誤計數 0）不列。
    /// </summary>
    /// <remarks>
    /// 這是「這顆碟開始要壞了」最早的證據所在：每一筆記著出錯的命令、狀態碼與 LBA，
    /// 而 Windows 完全不看它。讀不到就要說讀不到——USB 外接盒多半不轉發 NVMe 命令。
    /// </remarks>
    public static List<SmartRow> DecodeNvmeErrorLog(byte[] log)
    {
        var entries = NvmeLogDecoder.ErrorEntries(log);
        if (entries.Count == 0)
            return [new SmartRow("錯誤資訊紀錄（log page 0x01）", "沒有任何一筆有效紀錄（本次回覆）；無法據此判定完整錯誤歷史。", "", "")];

        var rows = new List<SmartRow>
        {
            new("錯誤資訊紀錄（log page 0x01）", $"{entries.Count} 筆（最新的在最前面）", "", ""),
        };
        foreach (var e in entries)
            rows.Add(new SmartRow($"　└ {e.CountText}", $"{e.StatusText}（{e.RawStatusText}）"
                + $" ・ LBA {e.LbaText} ・ 命名空間 {e.NamespaceText} ・ {e.QueueText}", "", ""));
        return rows;
    }

    // ── SATA／ATA ──────────────────────────────────────────────────────────

    /// <summary>以 SMART_RCV_DRIVE_DATA 取 512 位元組屬性表；失敗回 null（不使用會卡死的 ATA_PASS-THROUGH）。</summary>
    /// <summary>
    /// 斷路器的查詢鍵（磁碟, 查詢）中的「查詢」那一半，<b>與 <see cref="TryReadAtaSmartClassic"/> 的
    /// <c>GuardedRead</c> 逐字相同</b>（同一個 <c>nameof</c>）。給外層自己先問「這一輪該不該直接跳過」的
    /// 呼叫端用（<see cref="SmartLookupProbe"/>，第 274 輪）——字串若在兩處各寫一份，遲早會漂開，
    /// 那時斷路器就會變成永遠不跳過、或永遠跳過。
    /// </summary>
    public const string AtaAttributesOp = nameof(TryReadAtaSmartClassic);

    /// <summary>ATA SMART READ DATA（512B）；失敗或逾時回 null。走看門狗，見 Services/DiskIo.cs。</summary>
    private static byte[]? TryReadAtaSmartClassic(int index)
        => GuardedRead(index, AtaAttributesOp, () => ReadAtaSmartClassicCore(index));

    private static byte[]? ReadAtaSmartClassicCore(int index)
    {
        var handle = OpenDrive(index);
        if (handle == IntPtr.Zero) return null;
        try
        {
            // SENDCMDINPARAMS：cBufferSize(4)＋暫存器區(8)＋磁碟號(1)＋保留(3)＝16，bBuffer 另計
            var input = new byte[16 + 512];
            BitConverter.GetBytes(512u).CopyTo(input, 0);   // cBufferSize
            input[4] = 0xD0;    // bFeaturesReg = SMART
            input[5] = 0x01;    // bSectorCountReg = 1
            input[6] = 0x01;    // bSectorNumberReg = 1
            input[7] = 0x4F;    // bCylLowReg（SMART 簽章）
            input[8] = 0xC2;    // bCylHighReg
            input[9] = 0xA0;    // bDriveHeadReg
            input[10] = 0xB0;   // bCommandReg = SMART
            input[12] = (byte)index;   // bDriveNumber

            var output = new byte[16 + 512];   // SENDCMDOUTPARAMS：cBufferSize(4)＋DriverStatus(12)＋資料
            if (!DeviceIoControl(handle, IoctlSmartRcvDriveData, input, (uint)input.Length, output, (uint)output.Length, out uint ret, IntPtr.Zero))
                return null;
            if (output[4] != 0)   // bDriverError 非零＝驅動回報失敗
                return null;
            if (ret < 16 + 512) return null;
            var sector = new byte[512];
            Array.Copy(output, 16, sector, 0, 512);
            return sector;
        }
        finally { CloseHandle(handle); }
    }

    /// <summary>SATA SMART READ DATA（512B）→ 30 筆屬性：ID、現值、最差、原始六位元組（十六進位原樣＋小端整數）。</summary>
    /// <remarks>
    /// <paramref name="driveModel"/> 是 Win32_DiskDrive 的 Model（呼叫端從列舉快照帶入）；
    /// Intel/Solidigm 與 HGST 先核對完整型號；其餘六組沿用既有補強路徑。
    /// </remarks>
    public static List<SmartRow> DecodeAtaAttributes(byte[] sector, string? driveModel = null)
    {
        if (sector.Length < 512) throw new InvalidOperationException("SMART 屬性表長度不足 512 位元組。");
        var rows = new List<SmartRow>();
        for (int i = 0; i < 30; i++)
        {
            int o = 2 + i * 12;
            byte id = sector[o];
            if (id == 0) continue;   // 未使用的槽位
            byte value = sector[o + 3];
            byte worst = sector[o + 4];
            var raw = new byte[6];
            Array.Copy(sector, o + 5, raw, 0, 6);
            ulong le = 0;
            for (int k = 5; k >= 0; k--) le = (le << 8) | raw[k];
            string hex = Convert.ToHexString(raw);
            string attrName = AttributeName(id, driveModel);
            string rawText = $"{hex}（LE: {le:N0}）";
            // 型號限定知識優先於通稱（如 Intel 241 不是 LBA）。原始六位元組始終照列。
            if (attrName != AttributeName(id)
                && TryVendorFromModel(driveModel, out SmartVendor vendor)
                && SmartAttributeKnowledge.LookupForModel(vendor, driveModel, id) is { } info)
                rawText += $"；raw：{info.RawSemantics}";
            rows.Add(new SmartRow(
                $"{id} {attrName}",
                value.ToString(),
                worst.ToString(),
                rawText,
                id, le));           // 編號與數值一併帶出,供驗機規則對帳
        }
        return rows;
    }

    /// <summary>
    /// SATA SMART 屬性(帶編號與原始值);讀不到或逾時回 <c>null</c>。
    /// **不回空清單**——空清單會被誤讀成「讀到了,但這顆碟沒有任何屬性」,那是另一回事。
    /// </summary>
    public static IReadOnlyList<SmartRow>? TryReadAtaAttributes(int index)
        => TryReadAtaAttributes(index, null);

    /// <summary>
    /// 與單參版同一條讀取，但把 <paramref name="driveModel"/> 帶進解碼（第 274 輪）。
    /// </summary>
    /// <remarks>
    /// <b>為什麼需要這個重載：</b><see cref="DecodeAtaAttributes"/> 的「廠商自訂」補強路徑要看型號
    /// （<see cref="TryVendorFromModel"/> → <c>SmartAttributeKnowledge.Lookup</c>），而單參版永遠用
    /// <c>null</c> 解碼——headless 的 <c>ata.smart.attr.lookup</c> 若走單參版，
    /// 統計到的「命中」會永遠是 0（每一筆廠商自訂都只會是「未收錄」），那是一個<b>看起來正常、
    /// 實際上錯的數字</b>，比不接線更糟。
    /// <b>不新增第二條讀取路徑</b>：這裡與單參版呼叫同一個 <see cref="TryReadAtaSmartClassic"/>。
    /// </remarks>
    public static IReadOnlyList<SmartRow>? TryReadAtaAttributes(int index, string? driveModel)
    {
        byte[]? sector = TryReadAtaSmartClassic(index);
        return sector is null || sector.Length < 512 ? null : DecodeAtaAttributes(sector, driveModel);
    }

    /// <summary>ATA SMART READ THRESHOLDS（0xD1 簽章，512B 門檻表）；失敗回 null。與 READ DATA 同一 ioctl 通路。</summary>
    public static byte[]? TryReadAtaThresholds(int index)
        => GuardedRead(index, nameof(TryReadAtaThresholds), () => ReadAtaThresholdsCore(index));

    private static byte[]? ReadAtaThresholdsCore(int index)
    {
        var handle = OpenDrive(index);
        if (handle == IntPtr.Zero) return null;
        try
        {
            var input = new byte[16 + 512];
            BitConverter.GetBytes(512u).CopyTo(input, 0);
            input[4] = 0xD1;    // bFeaturesReg = SMART READ THRESHOLDS
            input[5] = 0x01;    // bSectorCountReg = 1
            input[6] = 0x01;    // bSectorNumberReg = 1
            input[7] = 0x4F;    // bCylLowReg（SMART 簽章）
            input[8] = 0xC2;    // bCylHighReg
            input[9] = 0xA0;    // bDriveHeadReg
            input[10] = 0xB0;   // bCommandReg = SMART
            input[12] = (byte)index;

            var output = new byte[16 + 512];
            if (!DeviceIoControl(handle, IoctlSmartRcvDriveData, input, (uint)input.Length, output, (uint)output.Length, out uint ret, IntPtr.Zero))
                return null;
            if (output[4] != 0) return null;
            if (ret < 16 + 512) return null;
            var sector = new byte[512];
            Array.Copy(output, 16, sector, 0, 512);
            return sector;
        }
        finally { CloseHandle(handle); }
    }

    /// <summary>SMART READ THRESHOLDS 表：每筆 12 bytes（ID@0、門檻@1），version 2 bytes 起。回 ID→門檻。</summary>
    public static Dictionary<byte, byte> DecodeAtaThresholds(byte[] sector)
    {
        var map = new Dictionary<byte, byte>();
        if (sector is null || sector.Length < 512) return map;
        for (int off = 2; off + 12 <= 512 && off <= 2 + 29 * 12; off += 12)
        {
            byte id = sector[off];
            if (id == 0) continue;
            map[id] = sector[off + 1];
        }
        return map;
    }

    /// <summary>門檻評比結果：屬性 ID、現值、門檻。<b>現值 ≤ 門檻（門檻非 0）＝現正低於門檻（failing now）</b>。</summary>
    public sealed record FailingNowRow(byte Id, string Name, long Value, long Threshold);

    /// <summary>
    /// 現值對門檻評比。門檻 0＝SMART 規範「無門檻」，不參與評比（不猜）；
    /// 現值僅使用 8-bit normalized ValueText，不使用 raw 計數器。
    /// </summary>
    public static IReadOnlyList<FailingNowRow> EvaluateFailingNow(IEnumerable<SmartRow> attrs,
        IReadOnlyDictionary<byte, byte> thresholds)
    {
        var failing = new List<FailingNowRow>();
        foreach (var a in attrs)
        {
            if (a.Id == 0) continue;
            if (!thresholds.TryGetValue(a.Id, out byte th) || th == 0) continue;
            // 審計 #28：門檻評比用 normalized 現值（ATA 規格），不是 48 位元 raw 值——
            // raw=0 的重配置扇區會誤判「現正低於門檻」，因為 normalized 100 > 門檻 5。
            if (!TryNormalizedValue(a, out byte normalized)) continue;
            if (normalized <= th) failing.Add(new FailingNowRow(a.Id, a.Name, normalized, th));
        }
        return failing;
    }

    internal static bool TryNormalizedValue(SmartRow row, out byte value) =>
        byte.TryParse(row.ValueText, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);

    /// <summary>NVMe WCTEMP 評比狀態。</summary>
    public enum WctempState { Normal, Warning, NotProvided }

    /// <summary>WCTEMP 對照結果。</summary>
    public sealed record WctempVerdict(WctempState State, int ThresholdC, int CompositeC);

    /// <summary>
    /// NVMe 溫度門檻對照：WCTEMP 在 Identify Controller 偏移 0x10A（u16 LE，Kelvin；0＝未提供）。
    /// 合成溫度 ≥ WCTEMP＝警告。
    /// </summary>
    public static WctempVerdict EvaluateWctemp(int? compositeTempC, byte[] identifyController)
    {
        if (compositeTempC is null || identifyController is null || identifyController.Length < 0x10C)
            return new WctempVerdict(WctempState.NotProvided, 0, compositeTempC ?? 0);
        ushort wctemp = BitConverter.ToUInt16(identifyController, 0x10A);
        if (wctemp == 0) return new WctempVerdict(WctempState.NotProvided, 0, compositeTempC.Value);
        int thresholdC = wctemp - 273;
        return new WctempVerdict(compositeTempC >= thresholdC ? WctempState.Warning : WctempState.Normal, thresholdC, compositeTempC.Value);
    }

    /// <summary>NVMe 健康紀錄的型別化快照;讀不到、逾時或長度不足回 <c>null</c>。</summary>
    public static NvmeHealthSnapshot? TryReadNvmeHealth(int index)
        => TryReadNvmeLog(index) is { } log ? NvmeHealth.Decode(log) : null;

    /// <summary>常見屬性 ID 的通稱；不認得的 ID 顯示「廠商自訂」——不猜定義。</summary>
    public static string AttributeName(byte id) => id switch
    {
        1 => "讀取錯誤率", 5 => "重配置磁區數", 9 => "通電時間", 12 => "電源循環",
        184 => "端對端錯誤", 187 => "回報的不可修正錯誤", 188 => "命令逾時", 190 => "氣流溫度",
        194 => "溫度", 195 => "硬體 ECC 修正", 196 => "重配置事件數", 197 => "待定磁區數",
        198 => "離線不可修正", 199 => "UDMA CRC 錯誤", 233 => "媒體損耗指標",
        241 => "累計寫入 LBA", 242 => "累計讀取 LBA",
        _ => "廠商自訂",
    };

    /// <summary>
    /// 帶裝置型號的屬性名（第 270 輪 SMART 知識包的顯示接線）。
    /// Intel/Solidigm 與 HGST 的完整型號知識優先於通稱，避免把 32 MiB 單位叫作 LBA。
    /// 型號未核出時不猜衝突 ID；其餘六組維持既有「廠商自訂」補強路徑。
    /// </summary>
    public static string AttributeName(byte id, string? driveModel)
    {
        string known = AttributeName(id);
        if (TryVendorFromModel(driveModel, out SmartVendor vendor))
        {
            if (SmartAttributeKnowledge.RequiresModelScope(vendor))
            {
                if (SmartAttributeKnowledge.LookupForModel(vendor, driveModel, id) is { } scoped)
                    return $"廠商自訂（{scoped.Name}）";
                // 品牌不足以決定這些 ID 的語意；例如 OEM Intel 233 可是寫入量，NVMe 也不適用 ATA 表。
                return id is 190 or 192 or 233 or 241 or 242 ? "廠商自訂" : known;
            }
            if (known == "廠商自訂" && SmartAttributeKnowledge.LookupForModel(vendor, driveModel, id) is { } info)
                return $"廠商自訂（{info.Name}）";
        }
        return known;
    }

    /// <summary>裝置型號 → SMART 知識表的品牌群。認不得的回 false（未知廠商不是錯誤）。</summary>
    public static bool TryVendorFromModel(string? model, out SmartVendor vendor)
    {
        string m = (model ?? "").Trim();
        if (m.Length == 0) { vendor = default; return false; }
        if (m.Contains("Samsung", StringComparison.OrdinalIgnoreCase)) { vendor = SmartVendor.Samsung; return true; }
        if (m.Contains("Seagate", StringComparison.OrdinalIgnoreCase)) { vendor = SmartVendor.Seagate; return true; }
        if (m.Contains("SanDisk", StringComparison.OrdinalIgnoreCase)) { vendor = SmartVendor.SanDisk; return true; }
        if (m.Contains("Kingston", StringComparison.OrdinalIgnoreCase)) { vendor = SmartVendor.Kingston; return true; }
        if (m.Contains("Crucial", StringComparison.OrdinalIgnoreCase)
            || m.Contains("Micron", StringComparison.OrdinalIgnoreCase)) { vendor = SmartVendor.Micron; return true; }
        if (m.StartsWith("Solidigm ", StringComparison.OrdinalIgnoreCase)
            || m.StartsWith("Intel ", StringComparison.OrdinalIgnoreCase)
            || m.Equals("Intel", StringComparison.OrdinalIgnoreCase)
            || m.Equals("Solidigm", StringComparison.OrdinalIgnoreCase)
            // OEM 可能不帶 Intel 品牌；只辨認廠商，不授予型號知識表適用性。
            || m.StartsWith("SSDSC", StringComparison.OrdinalIgnoreCase)) { vendor = SmartVendor.IntelSolidigm; return true; }
        if (m.StartsWith("HGST ", StringComparison.OrdinalIgnoreCase)
            || m.Equals("HGST", StringComparison.OrdinalIgnoreCase)) { vendor = SmartVendor.Hgst; return true; }
        if (m.Contains("Western Digital", StringComparison.OrdinalIgnoreCase)
            || m.Contains("WDC", StringComparison.OrdinalIgnoreCase)
            || m.StartsWith("WD", StringComparison.OrdinalIgnoreCase)) { vendor = SmartVendor.WesternDigital; return true; }
        vendor = default;
        return false;
    }

    // ── 硬體識別：NVMe Identify Controller + SATA IDENTIFY DEVICE ─────────

    /// <summary>
    /// 從識別列中取出裝置自己回報的序號（NVMe Identify 與 ATA IDENTIFY 的序號列都以「序號」起頭）。
    /// 找不到或韌體回空字串時回傳 null——沒讀到就別假裝讀到了。
    /// </summary>
    public static string? SerialFromRows(IEnumerable<SmartRow> rows)
    {
        foreach (var r in rows)
        {
            if (!r.Name.StartsWith("序號", StringComparison.Ordinal)) continue;
            string v = r.ValueText.Trim();
            // 只在字串全為可列印 ASCII（0x20–0x7E）時才回填——解碼失敗留下的亂碼絕不拿去蓋掉 WMI 的真值。
            if (v.Length > 0 && v.All(c => c is >= ' ' and <= '~')) return v;
        }
        return null;
    }

    /// <summary>
    /// 讀一顆磁碟的累計通電小時；讀不到回 0。
    /// </summary>
    /// <remarks>
    /// NVMe 取健康紀錄（log 0x02）偏移 0x80 的 128 位元計數器的低 64 位元；
    /// SATA 取屬性 9（通電時間）的原始值低三個位元組——那是業界通用的小時數，
    /// 不套任何廠商公式。讀不到就回 0，由呼叫端顯示「讀不到」，不猜。
    /// </remarks>
    public static long TryReadPowerOnHours(int index)
        => ReadPowerOnHours(TryGetBusType(index, out _),
            () => TryReadNvmeLog(index), () => TryReadAtaSmartClassic(index));

    // Production routing/decoding; injected delegates replace only native reads in tests.
    internal static long ReadPowerOnHours(uint bus, Func<byte[]?> readNvme, Func<byte[]?> readAta)
    {

        if (ChannelOf(bus) == StorageBusChannel.Nvme)   // 〔修復 v3.21〕審計 P4-2：走 ChannelOf 單一事實來源，不硬寫 16/17
        {
            byte[]? log = readNvme();
            if (log is null || log.Length < 0x88) return 0;
            ulong v = 0;
            for (int i = 7; i >= 0; i--) v = (v << 8) | log[0x80 + i];
            return v > long.MaxValue ? 0 : (long)v;
        }

        if (ChannelOf(bus) != StorageBusChannel.Ata) return 0;

        byte[]? sector = readAta();
        if (sector is null || sector.Length < 362) return 0;
        // SMART 資料區：偏移 2 起，每 12 位元組一筆屬性；[0]=ID、[5..7]=原始值低三位元組
        for (int o = 2; o + 12 <= 362; o += 12)
        {
            if (sector[o] != 9) continue;
            return sector[o + 5] | (sector[o + 6] << 8) | (sector[o + 7] << 16);
        }
        return 0;
    }

    private const uint NvmeCnsController = 1;       // CNS=1 為 Controller

    /// <summary>
    /// 嘗試取 NVMe Get Features 的資料區（例如 FID 0x0C＝APST 的 256 位元組表）。
    /// </summary>
    /// <remarks>
    /// Windows 只對一部分 Feature 開放這條唯讀查詢，多數機器會直接失敗——那是常態，不是缺陷。
    /// 失敗回 null，由呼叫端如實說明「讀不到」，不要拿規格書的預設值頂替。
    /// </remarks>
    public static byte[]? TryReadNvmeFeature(int index, uint featureId, int length)
    {
        // 在開裝置／建立背景工作前驗證長度，避免非法請求變成靜默讀不到。
        var request = NvmeProtocolQuery.CreateRequest(NvmeProtocolQuery.Feature, featureId, length,
            NvmeProtocolScope.Adapter);
        return GuardedRead(index, $"{nameof(TryReadNvmeFeature)}.{featureId}.{length}",
            () => ReadNvmeProtocolCore(index, request, NvmeProtocolQuery.Feature, length));
    }

    private static byte[]? ReadNvmeProtocolCore(int index, byte[] request, uint dataType, int length)
    {
        var handle = OpenDrive(index);
        if (handle == IntPtr.Zero) return null;
        try
        {
            if (!DeviceIoControl(handle, IoctlStorageQueryProperty, request, (uint)request.Length,
                request, (uint)request.Length, out uint ret, IntPtr.Zero))
                return null;
            return NvmeProtocolQuery.ReadPayload(request, ret, dataType, length);
        }
        finally { CloseHandle(handle); }
    }

    /// <summary>
    /// 取得 NVMe Identify Controller 資料區（4096B；不包含另一次 Identify Namespace List 的結果）。
    /// 失敗回 null。
    /// </summary>
    public static byte[]? TryReadNvmeIdentify(int index)
        => GuardedRead(index, nameof(TryReadNvmeIdentify), () => ReadNvmeProtocolCore(index,
            NvmeProtocolQuery.CreateRequest(NvmeProtocolQuery.Identify, NvmeCnsController, 4096,
                NvmeProtocolScope.Adapter),
            NvmeProtocolQuery.Identify, 4096));

    /// <summary>
    /// 取得 ATA IDENTIFY DEVICE 結果（512B）。用 SMART 0xEC 簽章走 SMART_RCV_DRIVE_DATA 同一路徑。
    /// 失敗回 null。
    /// </summary>
    public static byte[]? TryReadAtaIdentify(int index)
        => GuardedRead(index, nameof(TryReadAtaIdentify), () => ReadAtaIdentifyCore(index));

    private static byte[]? ReadAtaIdentifyCore(int index)
    {
        var handle = OpenDrive(index);
        if (handle == IntPtr.Zero) return null;
        try
        {
            var input = new byte[16 + 512];
            BitConverter.GetBytes(512u).CopyTo(input, 0);
            input[4] = 0x00;   // bFeaturesReg
            input[5] = 0x01;   // bSectorCountReg
            input[6] = 0x01;   // bSectorNumberReg
            input[7] = 0x4F;   // bCylLowReg
            input[8] = 0xC2;   // bCylHighReg
            input[9] = 0xA0;   // bDriveHeadReg
            input[10] = 0xEC;  // bCommandReg = IDENTIFY DEVICE
            input[12] = (byte)index;

            var output = new byte[16 + 512];
            if (!DeviceIoControl(handle, IoctlSmartRcvDriveData, input, (uint)input.Length, output, (uint)output.Length, out uint ret, IntPtr.Zero))
                return null;
            if (output[4] != 0) return null;
            if (ret < 16 + 512) return null;
            var data = new byte[512];
            Array.Copy(output, 16, data, 0, 512);
            return data;
        }
        finally { CloseHandle(handle); }
    }

    /// <summary>NVMe Identify Controller（4096B）→ 識別資訊列。位元組位移依 NVMe 1.3+ 規格。</summary>
    public static List<SmartRow> DecodeNvmeIdentify(byte[] data)
    {
        if (data.Length < 4096) throw new InvalidOperationException("NVMe Identify Controller 長度不足 4096 位元組。");

        // 字串欄位是「一字元一位元組」的連續 ASCII、空格補位（不是每 2 位元組取 1——那是先前的 bug，
        // 只讀到半截字串）。空格由 Trim 收尾；少數韌體以 NUL 補位，故遇 0 也停。
        string AsciiString(int offset, int byteLen)
        {
            var chars = new char[byteLen];
            int w = 0;
            for (int i = 0; i < byteLen; i++)
            {
                byte b = data[offset + i];
                if (b == 0) break;
                chars[w++] = (char)b;
            }
            return new string(chars, 0, w).Trim();
        }

        // TNVMCAP is the full unsigned little-endian 16-byte subsystem capacity in bytes (libnvme nvme_id_ctrl).
        var tnvmcap = new System.Numerics.BigInteger(data.AsSpan(280, 16), isUnsigned: true, isBigEndian: false);

        var rows = new List<SmartRow>
        {
            new("廠商（Vendor ID）", $"0x{BitConverter.ToUInt16(data, 0):X4}", "", ""),
            new("型號（Model）", AsciiString(24, 40), "", ""),
            new("序號（Serial）", AsciiString(4, 20), "", ""),
            new("韌體版本（Firmware）", AsciiString(64, 8), "", ""),
            new("總命名空間數（NN）", $"{BitConverter.ToUInt32(data, 516)}", "", ""),
            new("容量（TNVMCAP）", tnvmcap > 0 ? $"{tnvmcap:N0} 位元組（≈{(double)tnvmcap / 1e9:0.0} GB）" : "—", "", ""),
            new("最大資料傳輸大小（MDTS）",
                data[77] == 0 ? "控制器未宣告 MDTS 上限（MDTS=0；不代表儲存堆疊無其他限制）"
                : data[77] < 32 ? $"{1UL << data[77]:N0} 頁（每頁由 CAP.MPSMIN 決定；未讀 CAP，實際位元組數未知）"
                : $"0x{data[77]:X2}（慣用範圍外，如實列原始值）", "", ""),
        };
        return rows;
    }

    /// <summary>ATA IDENTIFY DEVICE（512B）→ 識別資訊列。位移依 ATA/ATAPI-8 規格，word 為 16 位元小端。</summary>
    public static List<SmartRow> DecodeAtaIdentify(byte[] data)
    {
        if (data.Length < 512) throw new InvalidOperationException("ATA IDENTIFY DEVICE 長度不足 512 位元組。");

        ushort Le16(int o) => (ushort)(data[o] | (data[o + 1] << 8));
        uint Le32(int o) => (uint)data[o] | ((uint)data[o + 1] << 8) | ((uint)data[o + 2] << 16) | ((uint)data[o + 3] << 24);
        // 每個 16 位元 word 內為大端——首字元在高位元組。先前只取偶數（低）位元組且方向反了，
        // 讀出來是半截且錯位的亂碼。正解逐 word 先取高位元組、再取低位元組（同 Linux ata_id_string）。
        static string AsciiString(byte[] d, int offset, int wordCount)
        {
            var chars = new char[wordCount * 2];
            int w = 0;
            for (int i = 0; i < wordCount; i++)
            {
                chars[w++] = (char)d[offset + i * 2 + 1];   // 高位元組 = 該 word 的前一字元
                chars[w++] = (char)d[offset + i * 2];       // 低位元組 = 後一字元
            }
            return new string(chars, 0, w).Replace('\0', ' ').Trim();
        }

        // Word 0：General configuration。bit 15 = 0 才是 ATA 裝置；= 1 是 ATAPI／非 ATA。先前判反了。
        bool isAta = (Le16(0) & 0x8000) == 0;
        // Words 10-19：Serial；23-26：Firmware；27-46：Model。
        // TRIM：word80 已知版本 >=7 且 word169 bit0；word69 bit14 不是此支援位。
        // DevSleep：word76 有效且 word78 bit8；bit5 是 ATAPI asynchronous notification。
        // Words 100-103：Total logical sectors（8-byte 欄位，僅低48位有效）。
        // Words 106/117-118：有效邏輯 bytes 與 physical/logical 的2次方比例，不把單一bit當4K。
        // Word 217：Nominal media rotation rate (SSD = 0x0001)
        // Word 128：Security status
        ulong totalLba = (Le32(2 * 100) | ((ulong)Le32(2 * 102) << 32)) & 0x0000_FFFF_FFFF_FFFFUL;
        var geometry = AtaIdentify.DecodeSectorGeometry(data);
        static string SectorText(long bytes) => bytes % 1024 == 0 ? $"{bytes / 1024:N0} KiB" : $"{bytes:N0} B";
        ushort versions = Le16(2 * 80);
        int major = versions == 0xFFFF ? 0 : AtaIdentify.HighestVersionBit((ushort)(versions & 0x7FFF));
        string trim = major == 0 ? "未回報（ATA 版本未知）"
            : major >= 7 && (Le16(2 * 169) & 1) != 0 ? "是（Data Set Management）" : "否";
        ushort sata = Le16(2 * 76);
        string devSleep = sata is 0 or 0xFFFF ? "未回報（SATA 能力欄無效）"
            : (Le16(2 * 78) & 0x0100) != 0 ? "是" : "否";

        var typedIdentify = AtaIdentify.Decode(data);
        string rotationText;
        if (typedIdentify is not { } rotation)
            rotationText = $"未知（raw=0x{Le16(2 * 217):X4}；識別資料不可用）";
        else if (rotation.IsSolidState) rotationText = "SSD（無旋轉）";
        else if (rotation.IsMechanical) rotationText = $"{rotation.RotationRate} RPM";
        else rotationText = rotation.RotationRate is 0 or 0xFFFF
            ? "未回報" : $"保留／未知（raw=0x{rotation.RotationRate:X4}）";

        var rows = new List<SmartRow>
        {
            new("型號（Model）", AsciiString(data, 2 * 27, 20), "", ""),
            new("序號（Serial）", AsciiString(data, 2 * 10, 10), "", ""),
            new("韌體（Firmware）", AsciiString(data, 2 * 23, 4), "", ""),
            new("裝置類型", isAta ? "ATA" : "ATAPI／未知", "", ""),
            new("最大 LBA（48-bit）", totalLba != 0
                ? $"{totalLba:N0} 磁區（≈{totalLba * (double)geometry.LogicalBytes / 1e12:0.00} TB）"
                : "—", "", ""),
            new("邏輯磁區大小", SectorText(geometry.LogicalBytes), "", ""),
            new("實體磁區大小", SectorText(geometry.PhysicalBytes), "", ""),
            new("支援 TRIM", trim, "", ""),
            new("支援 DevSleep", devSleep, "", ""),
            new("媒體旋轉率（Word 217）", rotationText, "", ""),
            new("安全狀態（Word 128）", $"0x{Le16(2 * 128):X4}（0x0001 = 支援、0x0002 = 已啟用）", "", ""),
            new("ATA 版本（Word 80）", $"0x{Le16(2 * 80):X4}（位 15:8 = 最高支援版本）", "", ""),
        };
        return rows;
    }
}

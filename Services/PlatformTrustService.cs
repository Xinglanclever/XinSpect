using System.Collections.ObjectModel;
using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;

namespace XinSpect;

/// <summary>一列平台可信度事實。</summary>
public sealed class TrustRow
{
    public TrustRow(string key, string value, string note = "") { Key = key; Value = value; Note = note; }
    public string Key { get; }
    public string Value { get; }
    public string Note { get; }
}

/// <summary>CPUID宣告與簽章分開保留；簽章失敗不得抹掉已讀到的存在位。</summary>
internal sealed record HypervisorEvidence(bool? Declaration, string Detail, string? Signature, string SignatureDetail);

/// <summary>
/// 平台宣告與讀值資格：CPUID、Win32_DeviceGuard及TSC宣告各自陳列。
/// 存在位或VBS狀態不認證MSR／TSC／PMU原生性；實際來源與介面限制須逐項核對。
/// </summary>
/// <remarks>
/// 資料來源：CPUID 0x1 ECX 位 31（hypervisor 存在）＋ 0x40000000 簽章（<b>只有在位 31 為 1 時才能讀</b>——
/// 未宣告時不讀該葉，避免把不相符的回傳內容當作廠商簽章）、
/// <c>Win32_DeviceGuard</c>（VBS／HVCI 的設定與執行狀態）、<c>NtQuerySystemInformation(103)</c>
/// （核心程式碼完整性選項）、CPUID 0x80000007 EDX 位 8（Invariant TSC）。
/// 誠實界線：只讀，保留來源宣告與缺值；不認證安全狀態、主客角色或全部讀值。
/// </remarks>
public sealed class PlatformTrustService : ObservableObject
{
    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int cls, IntPtr buffer, int length, out int returned);

    private const int SystemCodeIntegrityInformation = 103;

    private bool _loading;
    public bool IsLoading { get => _loading; private set { if (SetProperty(ref _loading, value)) OnPropertyChanged(nameof(CanRefresh)); } }
    public bool CanRefresh => !_loading;

    private string _status = "尚未讀取。";
    public string Status { get => _status; private set => SetProperty(ref _status, value); }

    private string _verdict = "—";
    /// <summary>各項來源宣告與讀值資格的限制，不把缺值視為未宣告。</summary>
    public string Verdict { get => _verdict; private set => SetProperty(ref _verdict, value); }

    public ObservableCollection<TrustRow> Rows { get; } = [];

    public void Refresh()
    {
        if (_loading) return;
        _ = RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        IsLoading = true;
        Status = "讀取中…";
        try
        {
            var (rows, verdict) = await Task.Run(ReadAll);
            Rows.Clear();
            foreach (var r in rows) Rows.Add(r);
            Verdict = verdict;
            Status = "讀取完成（全部唯讀）。";
        }
        catch (Exception ex)
        {
            Status = "讀取失敗：" + ex.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }

    private (List<TrustRow> Rows, string Verdict) ReadAll()
    {
        var rows = new List<TrustRow>();

        // ── 1. Hypervisor ──
        var hyper = ReadHypervisorEvidence();
        rows.AddRange(BuildHypervisorRows(hyper));

        // ── 2. VBS／HVCI（Win32_DeviceGuard）──
        uint? vbsStatus = null;
        try
        {
            using var searcher = new ManagementObjectSearcher(
                @"root\Microsoft\Windows\DeviceGuard", "SELECT * FROM Win32_DeviceGuard");
            bool found = false;
            foreach (ManagementObject m in searcher.Get())
            {
                found = true;
                vbsStatus = ToUInt(m["VirtualizationBasedSecurityStatus"]);
                var configured = ToUIntArray(m["SecurityServicesConfigured"]);
                var running = ToUIntArray(m["SecurityServicesRunning"]);
                var available = ToUIntArray(m["AvailableSecurityProperties"]);

                rows.Add(new TrustRow("VBS 狀態", PlatformTrustDecoder.DescribeVbsStatus(vbsStatus),
                    "VBS 狀態為 2 才表示回報執行中；0／1／未知與 CPUID 分開列示。"));
                rows.Add(new TrustRow("已設定的安全服務", PlatformTrustDecoder.DescribeServices(configured),
                    "「已設定」是政策要求，不代表真的跑起來了。"));
                rows.Add(new TrustRow("正在執行的安全服務", PlatformTrustDecoder.DescribeServices(running),
                    "Win32_DeviceGuard 的執行中服務自述；不據此認證所有 MSR／PMU 讀值。"));
                rows.Add(new TrustRow("平台可用的安全屬性", PlatformTrustDecoder.DescribeProperties(available),
                    "硬體／韌體具備的條件，與是否啟用無關。"));
                break;
            }
            if (!found)
                rows.Add(new TrustRow("Win32_DeviceGuard", "—（查詢成功但沒有實例）", "此 Windows 版本可能未提供該類別。"));
        }
        catch (Exception ex)
        {
            rows.Add(new TrustRow("Win32_DeviceGuard", "—（" + ex.Message + "）", "讀不到就是讀不到，不推測 VBS 狀態。"));
        }

        // ── 3. 核心程式碼完整性（NtQuerySystemInformation 103）──
        rows.Add(ReadCodeIntegrity());

        // ── 4. CPUID恆定TSC宣告，缺葉／失敗保留未知 ──
        bool? invariantTsc = FinalInventoryFactsService.ReadInvariantTsc();
        rows.Add(BuildInvariantTscRow(invariantTsc));

        return (rows, PlatformTrustDecoder.Verdict(hyper.Declaration, vbsStatus, invariantTsc));
    }

    internal static HypervisorEvidence ReadHypervisorEvidence()
        => ReadHypervisorEvidence(X86Base.IsSupported, (leaf, subleaf) => X86Base.CpuId(leaf, subleaf));

    internal static HypervisorEvidence ReadHypervisorEvidence(bool x86Supported,
        Func<int, int, (int Eax, int Ebx, int Ecx, int Edx)> reader)
    {
        if (!x86Supported)
            return new(null, "本平台不支援 x86 CPUID；未取得存在位。", null, "");

        uint maximum;
        try { maximum = (uint)reader(0, 0).Eax; }
        catch (Exception ex)
        {
            return new(null, $"CPUID(0) 讀取失敗（{ex.GetType().Name}）。", null, "");
        }
        string maximumRaw = $"CPUID(0).EAX=0x{maximum:X8}.";
        if (maximum < 1)
            return new(null, "最大基本葉未涵蓋 leaf 1；未取得存在位。\n" + maximumRaw, null, "");

        uint ecx;
        try { ecx = (uint)reader(1, 0).Ecx; }
        catch (Exception ex)
        {
            return new(null, $"CPUID(1) 讀取失敗（{ex.GetType().Name}）。\n" + maximumRaw, null, "");
        }
        string declarationRaw = maximumRaw + $" CPUID(1).ECX=0x{ecx:X8}.";
        if ((ecx & 0x8000_0000) == 0) return new(false, declarationRaw, null, "");

        try
        {
            var r = reader(0x40000000, 0);
            string raw = $"CPUID(0x40000000): EAX=0x{(uint)r.Eax:X8}, EBX=0x{(uint)r.Ebx:X8}, ECX=0x{(uint)r.Ecx:X8}, EDX=0x{(uint)r.Edx:X8}.";
            string signature = PlatformTrustDecoder.HypervisorSignature((uint)r.Ebx, (uint)r.Ecx, (uint)r.Edx);
            return signature.Length == 0
                ? new(true, declarationRaw, null, "簽章空白或格式不符；保留原始暫存器。\n" + raw)
                : new(true, declarationRaw, signature, raw);
        }
        catch (Exception ex)
        {
            return new(true, declarationRaw, null, $"CPUID(0x40000000) 讀取失敗（{ex.GetType().Name}）。");
        }
    }

    internal static List<TrustRow> BuildHypervisorRows(HypervisorEvidence evidence)
    {
        var rows = new List<TrustRow>
        {
            new("Hypervisor 存在位（CPUID 1 ECX 位 31）",
                evidence.Declaration switch { true => "是（CPUID 自述）", false => "否（未宣告）", null => "—（未取得）" },
                PlatformTrustDecoder.DescribeHypervisorDeclaration(evidence.Declaration) + "\n" + evidence.Detail)
        };
        if (evidence.Declaration is true)
            rows.Add(new TrustRow("Hypervisor 簽章（CPUID 0x40000000）",
                evidence.Signature is null ? "—（未取得可用簽章）" : PlatformTrustDecoder.HypervisorVendor(evidence.Signature),
                "簽章僅供診斷；未核實介面、根分割區或客體角色。\n"
                + (evidence.Signature is null ? "" : $"原始簽章「{evidence.Signature}」。\n") + evidence.SignatureDetail));
        rows.Add(new TrustRow("讀值資格", PlatformTrustDecoder.DescribeHypervisorReadScope()));
        return rows;
    }

    internal static TrustRow BuildInvariantTscRow(bool? declaration)
        => new("Invariant TSC（CPUID 0x80000007 EDX 位 8）",
            PlatformTrustDecoder.DescribeInvariantTsc(declaration));

    private static TrustRow ReadCodeIntegrity()
        => ReadCodeIntegrity((cls, buffer, length) =>
        {
            int status = NtQuerySystemInformation(cls, buffer, length, out int returned);
            return (status, returned);
        });

    internal static TrustRow ReadCodeIntegrity(Func<int, IntPtr, int, (int Status, int Returned)> query)
    {
        IntPtr buffer = Marshal.AllocHGlobal(8);
        try
        {
            Marshal.WriteInt32(buffer, 0, 8);       // SYSTEM_CODEINTEGRITY_INFORMATION.Length 必須先填
            Marshal.WriteInt32(buffer, 4, 0);
            var (rc, returned) = query(SystemCodeIntegrityInformation, buffer, 8);
            if (rc != 0)
                return new TrustRow("核心程式碼完整性（NtQSI 103）", $"—（NTSTATUS 0x{rc:X8}）", "讀取失敗，不推測狀態。");
            if (returned != 8)
                return new TrustRow("核心程式碼完整性（NtQSI 103）", $"—（回傳長度不符：{returned}，預期 8）", "未解碼選項，不推測狀態。");
            int structureLength = Marshal.ReadInt32(buffer, 0);
            if (structureLength != 8)
                return new TrustRow("核心程式碼完整性（NtQSI 103）", $"—（結構長度不符：{structureLength}，預期 8）", "未解碼選項，不推測狀態。");
            uint options = (uint)Marshal.ReadInt32(buffer, 4);
            return new TrustRow("核心程式碼完整性（NtQSI 103）",
                PlatformTrustDecoder.DescribeCodeIntegrity(options), $"原始 Options＝0x{options:X8}。");
        }
        catch (Exception ex)
        {
            return new TrustRow("核心程式碼完整性（NtQSI 103）", $"—（讀取失敗：{ex.GetType().Name}）", "讀取失敗，不推測狀態。");
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static uint? ToUInt(object? v)
    {
        try { return v is null ? null : Convert.ToUInt32(v); }
        catch { return null; }
    }

    internal static uint[]? ToUIntArray(object? v)
    {
        if (v is not Array array || array.Rank != 1) return null;
        var result = new uint[array.Length];
        int index = 0;
        foreach (object? item in array)
        {
            uint? value = item switch
            {
                byte n => n,
                ushort n => n,
                uint n => n,
                sbyte n when n >= 0 => (uint)n,
                short n when n >= 0 => (uint)n,
                int n when n >= 0 => (uint)n,
                long n when n is >= 0 and <= uint.MaxValue => (uint)n,
                ulong n when n <= uint.MaxValue => (uint)n,
                _ => null
            };
            if (value is null) return null;
            result[index++] = value.Value;
        }
        return result;
    }
}

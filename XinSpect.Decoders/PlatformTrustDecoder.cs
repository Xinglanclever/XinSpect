using System.Buffers.Binary;
using System.Text;

namespace XinSpect;

/// <summary>平台可信度的解碼純函式（單元測試涵蓋，不接觸硬體）。</summary>
public static class PlatformTrustDecoder
{
    /// <summary>把 CPUID 0x40000000 的 EBX/ECX/EDX 併回 12 位元組 ASCII 簽章。</summary>
    [SpecRef("Microsoft TLFS Feature and Interface Discovery：CPUID1 ECX31宣告後讀40000000h EBX:ECX:EDX；vendor ID僅供診斷。本方法拒絕非可列印ASCII與內嵌NUL，原暫存器另保留")]
    public static string HypervisorSignature(uint ebx, uint ecx, uint edx)
    {
        Span<byte> bytes = stackalloc byte[12];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, ebx);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[4..], ecx);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes[8..], edx);
        int length = bytes.Length;
        while (length > 0 && bytes[length - 1] is 0 or 0x20) length--;
        foreach (byte value in bytes[..length])
            if (value is < 0x20 or > 0x7E) return string.Empty;
        return Encoding.ASCII.GetString(bytes[..length]);
    }

    [SpecRef("Microsoft TLFS Feature and Interface Discovery及各hypervisor診斷簽章；本表只是名稱對照，未知可列印簽章原樣回傳，不判定相容性或主客角色")]
    public static string HypervisorVendor(string signature) => signature switch
    {
        "Microsoft Hv" => "Microsoft Hyper-V",
        "KVMKVMKVM" => "KVM",
        "VMwareVMware" => "VMware",
        "XenVMMXenVMM" => "Xen",
        "VBoxVBoxVBox" => "VirtualBox",
        "prl hyperv" => "Parallels",
        "TCGTCGTCGTCG" => "QEMU（TCG 模擬）",
        "" => "—（簽章為空）",
        _ => signature,
    };

    /// <summary>Win32_DeviceGuard.VirtualizationBasedSecurityStatus：0 未啟用、1 已啟用但未執行、2 已啟用並執行。</summary>
    [SpecRef("Microsoft 文件 Win32_DeviceGuard：VirtualizationBasedSecurityStatus＝0 未啟用、1 已啟用未執行、2 已啟用並執行")]
    public static string DescribeVbsStatus(uint? status) => status switch
    {
        null => "—（讀不到）",
        0 => "未啟用",
        1 => "已啟用但未執行",
        2 => "已啟用並正在執行",
        _ => $"未知代碼 {status}",
    };

    /// <summary>Win32_DeviceGuard.SecurityServicesConfigured／Running 的服務代碼。</summary>
    [SpecRef("Microsoft 文件 Win32_DeviceGuard：SecurityServicesConfigured／Running 的服務代碼（1 Credential Guard、2 HVCI…）")]
    public static string ServiceName(uint code) => code switch
    {
        0 => "無",
        1 => "Credential Guard",
        2 => "記憶體完整性（HVCI）",
        3 => "System Guard 安全啟動",
        4 => "SMM 韌體量測",
        5 => "核心模式硬體強制堆疊保護",
        6 => "核心模式硬體強制堆疊保護（稽核）",
        7 => "Hypervisor 強制分頁轉譯",
        _ => $"未知代碼 {code}",
    };

    /// <summary>Win32_DeviceGuard.AvailableSecurityProperties 的屬性代碼。</summary>
    [SpecRef("Microsoft 文件 Win32_DeviceGuard：AvailableSecurityProperties 屬性代碼表")]
    public static string PropertyName(uint code) => code switch
    {
        1 => "Hypervisor 支援",
        2 => "Secure Boot",
        3 => "DMA 保護",
        4 => "安全記憶體覆寫",
        5 => "UEFI 程式碼唯讀",
        6 => "SMM 安全緩解 1.0",
        7 => "模式化執行控制（MBEC）",
        8 => "APIC 虛擬化",
        _ => $"未知代碼 {code}",
    };

    [SpecRef("Microsoft 文件 Win32_DeviceGuard：SecurityServicesConfigured／Running 陣列的呈現方式（「已設定」≠「執行中」）")]
    public static string DescribeServices(uint[]? codes)
    {
        if (codes is null) return "—（讀不到）";
        var real = codes.Where(c => c != 0).ToArray();
        return real.Length == 0 ? "無（空清單或僅含 0）" : string.Join("、", real.Select(ServiceName));
    }

    [SpecRef("Microsoft 文件 Win32_DeviceGuard：AvailableSecurityProperties 陣列的呈現方式")]
    public static string DescribeProperties(uint[]? codes)
        => codes is null || codes.Length == 0 ? "—（讀不到或為空）" : string.Join("、", codes.Select(PropertyName));

    /// <summary>SYSTEM_CODEINTEGRITY_INFORMATION.CodeIntegrityOptions 的旗標。</summary>
    public static readonly (uint Flag, string Name)[] CodeIntegrityFlags =
    {
        (0x0001, "已啟用"),
        (0x0002, "測試簽章模式（testsigning）"),
        (0x0004, "使用者模式程式碼完整性（UMCI）"),
        (0x0008, "UMCI 稽核模式"),
        (0x0010, "UMCI 排除路徑"),
        (0x0020, "測試版建置"),
        (0x0040, "預生產建置"),
        (0x0080, "核心除錯模式"),
        (0x0100, "Flight 建置"),
        (0x0200, "Flighting 已啟用"),
        (0x0400, "HVCI 核心模式已啟用"),
        (0x0800, "HVCI 核心模式稽核"),
        (0x1000, "HVCI 嚴格模式"),
        (0x2000, "HVCI IUM"),
        (0x4000, "WHQL 強制"),
        (0x8000, "WHQL 稽核模式"),
    };

    [SpecRef("SYSTEM_CODEINTEGRITY_INFORMATION（NtQuerySystemInformation 103）的 CodeIntegrityOptions 旗標；位元值照 Microsoft 文件與 wdm.h 慣例")]
    public static string DescribeCodeIntegrity(uint options)
    {
        if (options == 0) return "未啟用（Options 為 0）";
        var on = CodeIntegrityFlags.Where(f => (options & f.Flag) != 0).Select(f => f.Name).ToList();
        uint known = 0;
        foreach (var flag in CodeIntegrityFlags) known |= flag.Flag;
        uint unknown = options & ~known;
        if (unknown != 0) on.Add($"未識別位元 0x{unknown:X8}");
        return string.Join("、", on);
    }

    /// <summary>CPUID宣告與實測／OS時間源資格分開；null是未取得，不等於bit0。</summary>
    [SpecRef("Intel319433-063 Table1-3 CPUID80000007h EDX8；Microsoft Acquiring high-resolution time stamps：QPC時間源由Windows選擇")]
    public static string DescribeInvariantTsc(bool? declaration) => declaration switch
    {
        true => "CPUID 回報支援 Invariant TSC（EDX 位 8＝1）；跨核心同步、頻率換算與量測精度尚未驗證。",
        false => "CPUID 未宣告支援 Invariant TSC（EDX 位 8＝0）；不能據此判定 TSC 必然變速，QPC 適用性由 Windows 選擇的時間源決定。",
        null => "未取得可用的 Invariant TSC 宣告；未把缺值當作位 8＝0，不據此判定 QPC 或其他量測精度。"
    };

    [SpecRef("Microsoft TLFS Feature and Interface Discovery：CPUID存在位與診斷簽章不認證各個MSR／PMU／TSC讀值；本專案來源範圍契約")]
    public static string DescribeHypervisorDeclaration(bool? declaration) => declaration switch
    {
        true => "CPUID 宣告存在 hypervisor（leaf 1 ECX 位 31＝1）。",
        false => "CPUID 未宣告存在 hypervisor（leaf 1 ECX 位 31＝0）；未據此證明裸機或原生讀值。",
        null => "未取得可用的 hypervisor 宣告；不以缺值當作位 31＝0。"
    };

    [SpecRef("Microsoft TLFS Feature and Interface Discovery：vendor ID僅供診斷，介面識別才定義功能；CPUID／VBS不能單獨認證個別讀值")]
    public static string DescribeHypervisorReadScope()
        => "MSR、PMU 與 TSC 需逐項核對實際來源、虛擬化介面與量測條件；存在位、VBS 狀態或廠商簽章均不能單獨證明原生讀值或讀值失真。";

    /// <summary>獨立保留CPUID、VBS與TSC輸入，不以宣告推定裸機、主客角色或讀值資格。</summary>
    [SpecRef("Microsoft TLFS Feature and Interface Discovery；Win32_DeviceGuard VirtualizationBasedSecurityStatus；本專案來源範圍契約")]
    public static string Verdict(bool hypervisorPresent, uint? vbsStatus, bool invariantTsc)
        => Verdict((bool?)hypervisorPresent, vbsStatus, (bool?)invariantTsc);

    [SpecRef("Microsoft TLFS Feature and Interface Discovery；Win32_DeviceGuard VBS三態；保留可空TSC宣告的舊介面並轉交共同判讀")]
    public static string Verdict(bool hypervisorPresent, uint? vbsStatus, bool? invariantTsc)
        => Verdict((bool?)hypervisorPresent, vbsStatus, invariantTsc);

    [SpecRef("Microsoft TLFS Feature and Interface Discovery；Win32_DeviceGuard VBS三態；缺宣告不等於clear bit，不由三來源推定個別讀值原生性")]
    public static string Verdict(bool? hypervisorPresent, uint? vbsStatus, bool? invariantTsc)
    {
        string disagreement = hypervisorPresent is false && vbsStatus == 2
            ? "VBS 回報執行中，但 CPUID 未宣告存在 hypervisor；兩項來源不一致，未判定原因。" : "";
        string warning = hypervisorPresent is true || disagreement.Length > 0 ? "⚠ " : "";
        return warning + DescribeHypervisorDeclaration(hypervisorPresent)
            + $"VBS 狀態：{DescribeVbsStatus(vbsStatus)}。" + disagreement
            + DescribeHypervisorReadScope() + DescribeInvariantTsc(invariantTsc);
    }
}

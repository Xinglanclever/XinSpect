namespace XinSpect;

/// <summary>PCIe AER（進階錯誤回報）狀態。純解碼：給完整 4KB 擴充組態空間位元組，找出 AER 能力並讀其錯誤狀態位。</summary>
public readonly record struct AerStatus(
    uint UncorrectableStatus,
    uint CorrectableStatus,
    bool HasUncorrectable,
    bool HasCorrectable,
    uint? FirstUncorrectableSourceId,
    uint? FirstCorrectableSourceId);

/// <summary>
/// PCIe AER 解碼器（純函式）。AER 在擴充組態空間（&gt;0xFF），WinRing0 的 legacy 0xCF8/0xCFC 到不了，
/// 只有 ECAM/MMIO（Phase 3 的自家驅動）讀得到——此處只負責「拿到 4KB 後怎麼解」，實讀由服務層注入。
/// </summary>
public static class PcieAer
{
    public const int ExtConfigStart = 0x100;
    public const ushort ExtCapIdAer = 0x0001;

    /// <summary>走擴充能力鏈結串列（從 0x100 起）找 AER（cap id 0x0001）；找不到或越界回 null。防環、防越界。</summary>
    [SpecRef("PCI Express Base Spec, 擴充能力鏈（Extended Capability）：表頭 CapID bits[15:0]、Next Cap Offset bits[31:20]，自 ECAM 0x100 起；ECAM 機制見 PCIe Spec §7.2.2 與 ACPI MCFG 表")]
    public static int? FindAerCapOffset(ReadOnlySpan<byte> config4k)
    {
        int offset = ExtConfigStart;
        var seen = new HashSet<int>();
        while (offset >= ExtConfigStart && offset + 4 <= config4k.Length && seen.Add(offset))
        {
            uint header = BitConverter.ToUInt32(config4k[offset..(offset + 4)]);
            ushort capId = (ushort)(header & 0xFFFF);
            if (capId == 0) return null;               // 空表頭 = 無擴充能力
            if (capId == ExtCapIdAer) return offset;
            int next = (int)((header >> 20) & 0xFFF);
            if (next == 0) return null;
            offset = next;
        }
        return null;
    }

    /// <summary>
    /// 解 AER：Uncorrectable Error Status @+0x04、Correctable Error Status @+0x10；
    /// Root Port／RCEC 另依 Root Error Status @+0x30 bits0/2 決定來源是否有效；
    /// Error Source Identification @+0x34 的低16位為可修正、高16位為未修正，來源0亦有效。
    /// 本地狀態越界回 null；來源欄位缺失或裝置類型不適用時以 null 表示「不宣稱」。
    /// </summary>
    [SpecRef("PCI Express Base Spec, AER：本地 UES@+0x04／CES@+0x10；Root Status@+0x30 bit0 COR_RCV／bit2 UNCOR_RCV；"
           + "Error Source ID@+0x34 低16為correctable／高16為uncorrectable，BDF為bus[15:8]/dev[7:3]/fn[2:0]；+0x38為TLP Prefix Log。"
           + "PCIe Capability@+0x02 bits[7:4] type4 Root Port／type0xA RCEC；核對 Linux pci_regs.h／drivers/pci/pcie/aer.c commit693c2e04e3f1d4c59af236e1211b7b8cb165a790")]
    public static AerStatus? DecodeAer(ReadOnlySpan<byte> config4k, int aerOffset)
    {
        if (aerOffset < ExtConfigStart || aerOffset > config4k.Length - 0x14) return null;
        uint unc = BitConverter.ToUInt32(config4k[(aerOffset + 0x04)..(aerOffset + 0x08)]);
        uint corr = BitConverter.ToUInt32(config4k[(aerOffset + 0x10)..(aerOffset + 0x14)]);

        uint? firstUnc = null, firstCorr = null;
        uint aerHeader = BitConverter.ToUInt32(config4k[aerOffset..(aerOffset + 4)]);
        int aerVersion = (int)((aerHeader >> 16) & 0xF);
        if (aerOffset <= config4k.Length - 0x38 && (aerHeader & 0xFFFF) == ExtCapIdAer
            && aerVersion is 1 or 2)
        {
            // Local known-layout policy: versions 1/2 only; future versions are not presumed invalid.
            // They simply do not justify a root-source claim until their layout is supported.
            // Root-only registers are not meaningful for endpoints or other PCIe port types.
            var pcie = PciCapabilities.Enumerate(config4k).FirstOrDefault(c => !c.Extended && c.Id == 0x10);
            if (pcie.Offset is >= 0x40 and <= 0xFC && (config4k[0x0E] & 0x7F) <= 1)
            {
                ushort flags = BitConverter.ToUInt16(config4k[(pcie.Offset + 2)..(pcie.Offset + 4)]);
                int type = (flags >> 4) & 0xF;
                if ((flags & 0xF) is 1 or 2 && type is 4 or 0xA)
                {
                    uint rootStatus = BitConverter.ToUInt32(config4k[(aerOffset + 0x30)..(aerOffset + 0x34)]);
                    uint sources = BitConverter.ToUInt32(config4k[(aerOffset + 0x34)..(aerOffset + 0x38)]);
                    if ((rootStatus & 0x4) != 0) firstUnc = sources >> 16;
                    if ((rootStatus & 0x1) != 0) firstCorr = sources & 0xFFFF;
                }
            }
        }

        return new AerStatus(unc, corr, unc != 0, corr != 0, firstUnc, firstCorr);
    }
}

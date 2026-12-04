using System.Runtime.Intrinsics.X86;

namespace XinSpect;

/// <summary>
/// CPUID 宣告與 Windows 拓撲回報的驗機事實（改標與拼裝偵測）。來源與信任分別標示，
/// 局部快取描述元不能當成整機總量；「矽晶推算基礎頻率」另需 MSR 0xCE，走
/// <see cref="FrequencyTruthService.MeasureSiliconBaseMhz"/> 的唯讀量測。
/// </summary>
/// <remarks>
/// <b>唯讀</b>：只讀 CPUID、Windows 拓撲與（經橋接的）MSR，絕不寫。未知的快取總量保留說明及 null numeric。
/// </remarks>
public static class CpuIdVerifyFacts
{
    public static IReadOnlyList<VerifyFact> Collect(DateTime now)
    {
        var list = new List<VerifyFact>();
        if (!X86Base.IsSupported) return list;

        uint maxExtendedLeaf = (uint)X86Base.CpuId(unchecked((int)0x80000000), 0).Eax;
        list.AddRange(ReadBrandFacts(maxExtendedLeaf, leaf =>
        {
            var r = X86Base.CpuId(unchecked((int)leaf), 0);
            return new CpuIdResult((uint)r.Eax, (uint)r.Ebx, (uint)r.Ecx, (uint)r.Edx);
        }, now));

        int hyp = ((uint)X86Base.CpuId(1, 0).Ecx & 0x8000_0000u) != 0 ? 1 : 0;
        list.Add(Cpuid(FactId.HypervisorPresent, hyp == 1 ? "是" : "否", hyp, "", "CPUID 1 ECX 位 31", now));

        uint maxBasicLeaf = MaxLeaf();
        if (maxBasicLeaf >= 0x16)
        {
            uint baseMhz = (uint)X86Base.CpuId(0x16, 0).Eax & 0xFFFF;
            if (baseMhz > 0)
                list.Add(Cpuid(FactId.CpuBrandClaimedMhz, $"{baseMhz} MHz", baseMhz, "MHz", "CPUID 0x16 EAX", now));
        }

        list.AddRange(ReadCacheVerificationFacts(maxBasicLeaf, (leaf, subleaf) =>
        {
            var r = X86Base.CpuId(unchecked((int)leaf), unchecked((int)subleaf));
            return new CpuIdResult((uint)r.Eax, (uint)r.Ebx, (uint)r.Ecx, (uint)r.Edx);
        }, SafeTopology(), now));

        if (FrequencyTruthService.MeasureSiliconBaseMhz() is { } sil && sil > 0)
            list.Add(new VerifyFact(FactId.CpuSiliconBaseMhz, FactCatalog.Name(FactId.CpuSiliconBaseMhz),
                $"{sil:N0} MHz", sil, "MHz", FactSource.Msr,
                "MSR 0xCE 最大非睿頻倍頻 × 實測 BCLK", true, FactTrust.Native, now));

        return list;
    }

    private static VerifyFact Cpuid(FactId id, string value, double? num, string unit, string method, DateTime now)
        => new(id, FactCatalog.Name(id), value, num, unit, FactSource.Cpuid, method, false, FactTrust.Native, now);

    private static uint MaxLeaf() => (uint)X86Base.CpuId(0, 0).Eax;

    internal static IReadOnlyList<VerifyFact> ReadBrandFacts(uint maxExtendedLeaf, Func<uint, CpuIdResult> read, DateTime now)
    {
        string brand = CpuIdService.ReadBrandText(maxExtendedLeaf, read);
        return brand == "—" ? []
            : [Cpuid(FactId.CpuBrandString, brand, null, "", "CPUID 0x80000002–4", now)];
    }

    private static CpuTopology? SafeTopology()
    {
        try { return CpuTopologyService.Build(); }
        catch (Exception ex) { Diag.Swallow("CpuIdVerifyFacts.Topology", ex, "Windows 拓撲讀不到，核心數維持缺值"); return null; }
    }

    // Production collection uses this same path. No processor affinity is established:
    // even successive subleaf calls need not describe the same logical processor.
    internal static IReadOnlyList<VerifyFact> ReadCacheVerificationFacts(uint maxBasicLeaf,
        Func<uint, uint, CpuIdResult> read, CpuTopology? topology, DateTime now)
    {
        var list = new List<VerifyFact>(ReadCacheFacts(maxBasicLeaf, subleaf => read(4, subleaf), now));
        double? cores = topology is { Loaded: true, PhysicalCores: > 0 } ? topology.PhysicalCores : null;
        list.Add(new(FactId.CpuPhysicalCores, FactCatalog.Name(FactId.CpuPhysicalCores),
            cores is { } n ? $"{n:0}（Windows 拓撲回報）" : "未取得可用的 Windows 核心數",
            cores, "", FactSource.Derived,
            "GetLogicalProcessorInformationEx(RelationAll) 核心關係計數；未與 CPUID 快取共享域對應",
            false, FactTrust.Derived, now));

        double? hybrid = null;
        string hybridText = "未取得混合架構宣告（最大基本葉小於 7）";
        if (maxBasicLeaf >= 7)
        {
            try
            {
                hybrid = (read(7, 0).Edx >> 15) & 1;
                hybridText = hybrid == 1 ? "是（CPUID 宣告混合架構）" : "否（CPUID 未宣告混合架構）";
            }
            catch (Exception ex) { hybridText = $"混合架構宣告讀取失敗（{ex.GetType().Name}）"; }
        }
        list.Add(Cpuid(FactId.CpuIsHybrid, hybridText, hybrid, "", "CPUID 7.0 EDX 位 15；只代表能力宣告", now));
        return list;
    }

    private static IReadOnlyList<VerifyFact> ReadCacheFacts(uint maxBasicLeaf,
        Func<uint, CpuIdResult> read, DateTime now)
    {
        var l2 = new List<string>();
        var l3 = new List<string>();
        string coverage = "最大基本葉小於 4，未讀取快取描述元";
        if (maxBasicLeaf >= 4)
        {
            coverage = "已達 16 個子葉預算，尚未觀察到 type 0 終止；列舉可能不完整";
            for (uint subleaf = 0; subleaf < 16; subleaf++)
            {
                try
                {
                    var r = read(subleaf);
                    uint type = r.Eax & 0x1F, level = (r.Eax >> 5) & 7;
                    if (type == 0)
                    {
                        coverage = $"在子葉 {subleaf} 觀察到 type 0 終止（僅本次呼叫序列）";
                        break;
                    }
                    string raw = $"EAX=0x{r.Eax:X8}, EBX=0x{r.Ebx:X8}, ECX=0x{r.Ecx:X8}, EDX=0x{r.Edx:X8}";
                    if (type > 3 || level == 0)
                    {
                        coverage = $"子葉 {subleaf} 含未識別的型別／層級（{raw}）；停止解讀";
                        break;
                    }
                    var g = CpuIdService.Decoder.DecodeCacheGeometry(r.Eax, r.Ebx, r.Ecx, r.Edx)!.Value;
                    string observation = $"子葉 {subleaf}: type {g.Type}, {g.CapacityBytes} B, {g.Sets} sets, 共享 ID 上界 {g.SharedLogical}（{raw}）";
                    if (g.Level == 2) l2.Add(observation);
                    else if (g.Level == 3) l3.Add(observation);
                }
                catch (Exception ex)
                {
                    coverage = $"子葉 {subleaf} 讀取／解碼失敗（{ex.GetType().Name}）；先前描述元僅為部分觀察";
                    break;
                }
            }
        }

        VerifyFact Local(FactId id, int level, List<string> observations)
        {
            string observed = observations.Count > 0 ? string.Join("；", observations)
                : $"本次範圍未取得 L{level} 描述元；不代表全機沒有該層快取";
            return new(id, FactCatalog.Name(id), $"整機總量未核實；{observed}；{coverage}", null, "B", FactSource.Cpuid,
                "CPUID leaf 4；未固定處理器親和性，未建立逐核／封裝／共享域覆蓋；未乘 Windows 核心數或合計描述元",
                false, FactTrust.Derived, now);
        }
        return [Local(FactId.CpuL3Bytes, 3, l3), Local(FactId.CpuL2TotalBytes, 2, l2)];
    }
}

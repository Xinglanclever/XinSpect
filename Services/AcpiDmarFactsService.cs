using System;
using System.Collections.Generic;
using System.Linq;

namespace XinSpect;

/// <summary>DMAR 韌體範圍宣告；不認證全機覆蓋、OS 啟用或實際 DMA 保護。</summary>
public static class AcpiDmarFactsService
{
    public const string SummaryKey = "ac.dmar.summary";
    public const string DrhdKey = "ac.dmar.drhd";
    public const string RmrrKey = "ac.dmar.rmrr";
    public const string AtsrKey = "ac.dmar.atsr";
    public const string CoverageKey = "ac.dmar.coverage";
    public const string UnrecordedKey = "ac.dmar.unrecorded";

    private const string Category = "韌體";
    private const string Source = "ACPI 表列（DMAR，韌體回報）";

    /// <summary>完整格式才發布計數；缺表不推論沒有 IOMMU，壞尾不發布成功零。</summary>
    public static IReadOnlyList<HardwareFact> Collect(IAcpiTableSource source, DateTimeOffset at)
    {
        if (!source.Available)
            return [Unavailable(SummaryKey, "DMAR 彙總", at, FactAvailability.NotSupported,
                "ACPI 表來源不可用（需要管理員權限或韌體不提供）")];
        var tables = source.ReadAll();
        if (!source.Available)
            return [Unavailable(SummaryKey, "DMAR 彙總", at, FactAvailability.ReadError,
                source.UnavailableReason ?? "讀取 ACPI 表時來源失效")];
        byte[]? dmar = null;
        foreach (var table in tables)
        {
            // Signature is enough to identify a truncated DMAR; the parser must reject its size.
            if (table.Length >= 4 && string.Equals(System.Text.Encoding.ASCII.GetString(table, 0, 4),
                "DMAR", StringComparison.OrdinalIgnoreCase))
            {
                dmar = table;
                break;
            }
        }
        if (dmar is null)
            return [Unavailable(SummaryKey, "DMAR 彙總", at, FactAvailability.NotApplicable,
                "表列裡沒有 DMAR——此平台未提供 DMA 重映射表；"
                + "沒有這張表不代表沒有 IOMMU，只代表韌體沒有用它描述範圍")];
        var h = AcpiDmar.Header(dmar);
        if (h is null)
            return [Unavailable(SummaryKey, "DMAR 彙總", at, FactAvailability.ReadError,
                "DMAR 表短於表頭所需長度——如實拒解，不猜")];
        var parsed = AcpiDmar.Parse(dmar);
        if (!parsed.Complete)
            return [Unavailable(SummaryKey, "DMAR 彙總", at, FactAvailability.ReadError,
                $"DMAR 解析不完整：位移 {parsed.IssueOffset}，{parsed.Issue}"
                + $"已驗證前綴 {parsed.Structures.Count} 個子結構，不作完整總數或零 RMRR 宣告。")];
        if (parsed.Structures.Count == 0)
            return [Unavailable(SummaryKey, "DMAR 彙總", at, FactAvailability.ReadError,
                "DMAR 沒有任何可走訪的子結構——宣告與資料不符")];
        var drhds = AcpiDmar.Drhds(dmar);
        var rmrrs = AcpiDmar.Rmrrs(dmar);
        var atsrs = AcpiDmar.Atsrs(dmar);
        var counts = AcpiDmar.CountByType(dmar);
        return
        [
            Summary(at, h.Value, drhds, rmrrs, parsed.Structures.Count),
            DrhdFact(at, drhds),
            RmrrFact(at, rmrrs),
            AtsrFact(at, atsrs),
            CoverageFact(at, drhds),
            UnrecordedFact(at, counts),
        ];
    }

    private static HardwareFact Summary(DateTimeOffset at, (byte HostAddressWidth, byte Flags) h,
        IReadOnlyList<DmarDrhd> drhds, IReadOnlyList<DmarRmrr> rmrrs, int structures)
    {
        int widthBits = (int)h.HostAddressWidth + 1;
        string value = $"韌體回報主機位址寬度 {widthBits} 位元（編碼 {h.HostAddressWidth}）；"
            + $"{drhds.Count} 個硬體單位、{rmrrs.Count} 個保留記憶體區域、共 {structures} 個子結構；"
            + $"中斷重映射 {((h.Flags & 1) != 0 ? "已宣告" : "未宣告")}、"
            + $"x2APIC 退出 {((h.Flags & 2) != 0 ? "有" : "無")}、"
            + $"DMA 控制平台選入 {((h.Flags & 4) != 0 ? "有" : "無")}；"
            + (drhds.Count == 0 ? "沒有宣告轉譯範圍；" : "")
            + "僅韌體宣告，未驗證 OS 啟用或實際 DMA 保護。";
        return new(SummaryKey, Category, "DMAR 彙總", value, "個", Source,
            FactTrustLevel.Reported, false, at, drhds.Count, FactAvailability.Present, null);
    }

    private static HardwareFact DrhdFact(DateTimeOffset at, IReadOnlyList<DmarDrhd> drhds)
    {
        if (drhds.Count == 0)
            return new(DrhdKey, Category, "IOMMU 硬體單位", "表裡沒有硬體單位結構", "個", Source,
                FactTrustLevel.Reported, false, at, null, FactAvailability.Unknown,
                "這份表沒有宣告轉譯範圍；與「IOMMU 沒有運作」是兩件事，本表只能回答前者。");
        string value = string.Join("；", drhds.Select(d =>
            $"段 {d.Segment} 基底 0x{d.RegisterBase:X}、旗標 0x{d.Flags:X2}"
            + (d.IncludeAllPciDevicesInSegment ? "（INCLUDE_ALL：該 segment 全部 PCI 裝置）" : "（使用明確 scopes）")
            + $"、{d.ScopeEntries.Count} 個 scope" + ScopeText(d.ScopeEntries)));
        return new(DrhdKey, Category, "IOMMU 硬體單位", value, "個", Source,
            FactTrustLevel.Reported, false, at, drhds.Count, FactAvailability.Present, null);
    }

    private static HardwareFact RmrrFact(DateTimeOffset at, IReadOnlyList<DmarRmrr> rmrrs)
    {
        if (rmrrs.Count == 0)
            return new(RmrrKey, Category, "保留記憶體區域（韌體宣告）",
                "完整 DMAR 未宣告 RMRR；不代表沒有其他路徑繞過轉譯或已驗證 DMA 保護。", "個", Source,
                FactTrustLevel.Reported, false, at, 0, FactAvailability.Present, null);
        var parts = rmrrs.Select(r =>
        {
            ulong size = r.Limit >= r.BaseAddress ? r.Limit - r.BaseAddress + 1 : 0;
            return $"段 {r.Segment} 0x{r.BaseAddress:X}–0x{r.Limit:X}"
                + $"（{size / (1024.0 * 1024.0):0.0} MB、{r.ScopeEntries.Count} 個 scope）"
                + ScopeText(r.ScopeEntries);
        });
        return new(RmrrKey, Category, "保留記憶體區域（韌體宣告）", string.Join("；", parts), "個", Source,
            FactTrustLevel.Reported, false, at, null, FactAvailability.Unknown,
            "這一項只陳述韌體宣告了 RMRR；未驗證 OS 對應、實際 DMA 轉譯或保護，不能據此認定存在繞過路徑。");
    }

    private static HardwareFact AtsrFact(DateTimeOffset at, IReadOnlyList<DmarAtsr> atsrs)
    {
        if (atsrs.Count == 0)
            return new(AtsrKey, Category, "位址轉譯服務", "完整 DMAR 未宣告 ATSR", "個", Source,
                FactTrustLevel.Reported, false, at, null, FactAvailability.NotApplicable,
                "沒有 ATSR 宣告，不能據此判定 ATS 已啟用或禁用。");
        string value = string.Join("；", atsrs.Select(a =>
            $"段 {a.Segment}、旗標 0x{a.Flags:X2}、"
            + (a.AllPortsInSegment ? "ALL_PORTS：該 segment 全部 root ports" : $"明確列出的 root-port scopes：{a.ScopeEntries.Count} 個 scope")
            + ScopeText(a.ScopeEntries)))
            + "；這是韌體回報的能力範圍，未驗證 ATS 是否啟用。";
        return new(AtsrKey, Category, "位址轉譯服務", value, "個", Source,
            FactTrustLevel.Reported, false, at, atsrs.Count, FactAvailability.Present, null);
    }

    private static HardwareFact CoverageFact(DateTimeOffset at, IReadOnlyList<DmarDrhd> drhds)
    {
        string value = drhds.Count == 0 ? "尚未確認全機覆蓋（表裡沒有 DRHD）"
            : string.Join("；", drhds.GroupBy(d => d.Segment).OrderBy(g => g.Key).Select(g =>
                $"段 {g.Key}：{g.Count(d => d.IncludeAllPciDevicesInSegment)} 個 INCLUDE_ALL 單位、"
                + $"{g.Sum(d => d.ScopeEntries.Count)} 個明確 scope"));
        return new(CoverageKey, Category, "裝置範圍覆蓋", value, "", Source,
            FactTrustLevel.Reported, false, at, null, FactAvailability.Unknown,
            "未比對目前 PCI 拓撲與各 segment 的排除規則，無法確認全機覆蓋。"
            + "INCLUDE_ALL 僅限同一 segment；未設旗標仍可用明確 scopes，不表示已存在 DMA 缺口。"
            + "僅韌體範圍宣告，未驗證 OS 啟用或實際 DMA 保護。");
    }

    private static string ScopeText(IReadOnlyList<DmarDeviceScope> scopes)
        => scopes.Count == 0 ? "" : "［" + string.Join("；", scopes.Select(s =>
            $"scope 類型 {s.Type}、起始 bus 0x{s.StartBus:X2}、列舉 ID {s.EnumerationId}、"
            + "PCI path " + (s.PciPath.Count == 0 ? "未列節點"
                : string.Join("/", s.PciPath.Select(p => $"{p.Device:X2}.{p.Function}"))))) + "］";

    private static HardwareFact UnrecordedFact(DateTimeOffset at, IReadOnlyDictionary<ushort, int> counts)
    {
        var unknown = counts.Where(kv => AcpiDmar.DescribeType(kv.Key) is null).ToList();
        if (unknown.Count == 0)
            return new(UnrecordedKey, Category, "未收錄的子結構型別", "表中沒有未知的子結構型別", "種", Source,
                FactTrustLevel.Reported, false, at, 0, FactAvailability.Present, null);
        return new(UnrecordedKey, Category, "未收錄的子結構型別",
            string.Join("、", unknown.Select(kv => $"型別 {kv.Key}（{kv.Value} 個）")), "種", Source,
            FactTrustLevel.Reported, false, at, null, FactAvailability.Unknown,
            "有本版未收錄的子結構型別——它們只被計數、沒有被解讀（未收錄不等於表有問題）。");
    }

    private static HardwareFact Unavailable(string key, string name, DateTimeOffset at,
        FactAvailability availability, string reason) =>
        new(key, Category, name, "", "", Source, FactTrustLevel.Unknown, false, at,
            null, availability, reason);
}

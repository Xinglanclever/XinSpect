namespace XinSpect;

/// <summary>
/// PCIe 鏈路的驗機事實：取最劣一條（現行寬度／速度 vs 裝置能力），供 R-LNK-01 對帳。
/// </summary>
/// <remarks>
/// <b>唯讀</b>：走 <see cref="WinRing0Bridge"/> 讀 PCI 設定空間，只讀不寫。橋接不可用／非管理員時
/// <see cref="PcieLinkService.ScanAll"/> 會拋例外，呼叫端（<see cref="MachineVerdictService.FromLive"/>）
/// 吞掉即可——不產出事實，引擎自然判「無法判定」。任一列自身欄位未校核時，不發布整組最劣鏈路事實；
/// 所有列都可比較時，按原始欄位重算最劣的一條，不信任外部列的嚴重度或輸入順序。
/// </remarks>
public static class PcieVerifyFacts
{
    public static IReadOnlyList<VerifyFact> Collect(DateTime now)
    {
        var (_, rows, _) = PcieLinkService.ScanAll();
        return FromRows(rows, now);
    }

    /// <summary>正式收集器使用的純投影；不跳過未知列後宣稱已取得整體最劣鏈路。</summary>
    internal static IReadOnlyList<VerifyFact> FromRows(IReadOnlyList<PcieLinkRow> rows, DateTime now)
    {
        if (rows.Count == 0 || rows.Any(r => !PcieLinkDecoder.ValidComparison(r.CurSpeed, r.CurWidth, r.MaxSpeed, r.MaxWidth)))
            return [];
        // 與既有掃描契約相同：寬度不足優先，再速度較低；同級保留輸入順序。
        var w = rows.OrderByDescending(r => r.CurWidth < r.MaxWidth ? 2 : r.CurSpeed < r.MaxSpeed ? 1 : 0).First();
        return
        [
            Fact(FactId.PcieCurWidth, w.CurWidth, "x", now),
            Fact(FactId.PcieMaxWidth, w.MaxWidth, "x", now),
            Fact(FactId.PcieCurSpeed, w.CurSpeed, "Gen", now),
            Fact(FactId.PcieMaxSpeed, w.MaxSpeed, "Gen", now),
        ];
    }

    private static VerifyFact Fact(FactId id, int v, string unit, DateTime now)
        => new(id, FactCatalog.Name(id), unit == "Gen" ? $"Gen{v}" : $"x{v}", v, unit,
               FactSource.PciConfig, "PCIe 能力結構：Link Capabilities（+0x0C）／Link Status（+0x12）",
               true, FactTrust.Native, now);
}

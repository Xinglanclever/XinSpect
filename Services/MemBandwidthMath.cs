namespace XinSpect;

/// <summary>一條頻寬量測結果（某個核心數下的某種存取型態）。</summary>
public sealed class MemBandwidthRow
{
    public MemBandwidthRow(string kernel, int threads, double gbps, double barFraction, string note)
    {
        Kernel = kernel; Threads = threads; Gbps = gbps; BarFraction = barFraction; Note = note;
    }
    /// <summary>存取型態（讀取／複製／相加／三元運算…）。</summary>
    public string Kernel { get; }
    public int Threads { get; }
    public double Gbps { get; }
    /// <summary>長條長度：以本輪最高頻寬為滿格。</summary>
    public double BarFraction { get; }
    /// <summary>對理論上限的比例文字，無法對照時為「—」。</summary>
    public string Note { get; }

    public string ThreadsText => $"{Threads} 執行緒";
    public string GbpsText => MemBandwidthMath.FormatGbps(Gbps);
}

/// <summary>一條負載延遲結果（施加 N 個頻寬壓力執行緒時的延遲與同時達成的頻寬）。</summary>
public sealed class LoadedLatencyRow
{
    public LoadedLatencyRow(int loaders, double gbps, double latencyNs, double barFraction)
    {
        Loaders = loaders; Gbps = gbps; LatencyNs = latencyNs; BarFraction = barFraction;
    }
    public int Loaders { get; }
    public double Gbps { get; }
    public double LatencyNs { get; }
    public double BarFraction { get; }

    public string LoadText => Loaders == 0 ? "無負載" : $"{Loaders} 執行緒施壓";
    public string GbpsText => Loaders == 0 ? "—" : MemBandwidthMath.FormatGbps(Gbps);
    public string LatencyText => MemBandwidthMath.FormatLatencyNs(LatencyNs);
}

/// <summary>
/// 記憶體頻寬與負載延遲的純函式部分：理論上限推算、達成率、執行緒階梯、判讀。
/// </summary>
/// <remarks>
/// <para>
/// PerModulePeakGbps／AssumedPeakGbps 保留既有API，僅供明確假設的64-bit資料路徑算式：
/// MT/s × 8位元組；呼叫端必須自己提供已知單位與獨立路徑數，不能把模組數視為已啟用通道數。
/// </para>
/// <para>
/// 生產量測入口只有WMI清單，缺少核實單位、通道與資料寬度，故不採用上述假設當分母，
/// 也不以單一程式的吞吐量診斷插槽或定義正常範圍。保留量測與同輪相對曲線。
/// </para>
/// </remarks>
public static class MemBandwidthMath
{
    /// <summary>一支 64 位元模組在該 MT/s 下的理論上限（GB/s）。速度不明回 0。</summary>
    public static double PerModulePeakGbps(int mtPerSecond)
        => mtPerSecond <= 0 ? 0 : mtPerSecond * 8.0 / 1000.0;

    /// <summary>整機理論上限（GB/s）＝每支上限 × 模組數（假設每支各佔一個通道）。</summary>
    public static double AssumedPeakGbps(int mtPerSecond, int modules)
        => modules <= 0 ? 0 : PerModulePeakGbps(mtPerSecond) * modules;

    /// <summary>把「搬了幾位元組、花了幾秒」換成 GB/s（十進位 GB，與 STREAM 一致）。</summary>
    public static double Gbps(double bytesMoved, double seconds)
    {
        if (!double.IsFinite(bytesMoved) || !double.IsFinite(seconds) || seconds <= 0 || bytesMoved <= 0) return 0;
        double result = bytesMoved / seconds / 1e9;
        return double.IsFinite(result) ? result : 0;
    }

    /// <summary>達成率（實測 ÷ 理論上限）。上限不明回 0，不硬掰。</summary>
    public static double Efficiency(double measuredGbps, double peakGbps)
    {
        if (!double.IsFinite(measuredGbps) || !double.IsFinite(peakGbps) || peakGbps <= 0 || measuredGbps <= 0) return 0;
        double result = measuredGbps / peakGbps;
        return double.IsFinite(result) ? result : 0;
    }

    /// <summary>
    /// 執行緒階梯：1、2、4、8…到邏輯處理器數，最後補上邏輯處理器數本身（若不是 2 的次方）。
    /// </summary>
    public static int[] ThreadLadder(int logicalCount)
    {
        if (logicalCount <= 1) return [1];
        var list = new List<int>();
        for (long t = 1; t < logicalCount; t *= 2) list.Add((int)t);
        list.Add(logicalCount);
        return [.. list];
    }

    /// <summary>GB/s 的顯示文字；量不到時是「—」而不是 0.00。</summary>
    public static string FormatGbps(double gbps)
        => !double.IsFinite(gbps) || gbps <= 0 ? "—" : $"{gbps:0.00} GB/s";

    internal static string FormatLatencyNs(double ns)
        => !double.IsFinite(ns) || ns <= 0 ? "—"
         : ns < 0.05 ? $"{ns:G6} ns" : $"{ns:0.0} ns";

    /// <summary>
    /// 把 <paramref name="n"/> 個元素切成 <paramref name="threads"/> 段，回傳第 <paramref name="index"/>
    /// 段的 [Lo, Hi)（起點對齊向量寬度 <paramref name="width"/>，最後一段吃到底）。
    /// </summary>
    /// <remarks>
    /// 為什麼要有這個函式：施壓／量測的每條執行緒都必須讀<b>自己那一段</b>。
    /// 若所有執行緒讀同一段，第一條把快取行拉進 L3 之後，其餘全部變成快取命中，
    /// 但每條仍各自記帳一整份位元組——於是「達成頻寬」會超過這台機器物理上做得到的上限。
    /// 這裡把切法集中成一處純函式並以單元測試釘住「互斥且覆蓋」，避免同樣的記帳錯誤再犯。
    /// </remarks>
    public static (int Lo, int Hi) Slice(int n, int threads, int index, int width = 1)
    {
        if (n <= 0 || threads <= 0 || index < 0 || index >= threads) return (0, 0);
        int w = Math.Max(1, width);
        int slice = Math.Max(w, (n / threads) / w * w);
        int lo = Math.Min(n, (int)Math.Min((long)index * slice, n));
        int hi = index == threads - 1 ? n : (int)Math.Min(n, (long)lo + slice);
        return (lo, Math.Max(lo, hi));
    }

    /// <summary>
    /// 負載延遲的施壓等級：0（無負載）、1、2、4…到「邏輯處理器數 − 1」——
    /// 少建一條施壓執行緒；未設定親和性，這不保證保留獨立實體核心或隔離排程影響。
    /// </summary>
    public static int[] LoadLadder(int logicalCount)
    {
        if (logicalCount <= 1) return [0];
        var list = new List<int> { 0 };
        int max = logicalCount - 1;
        for (long t = 1; t < max; t *= 2) list.Add((int)t);
        list.Add(max);
        return [.. list];
    }

    /// <summary>對理論上限的比例文字（給每一列用）；上限不明回「—」。</summary>
    public static string EfficiencyNote(double measuredGbps, double peakGbps)
    {
        double eff = Efficiency(measuredGbps, peakGbps);
        return eff <= 0 ? "—" : $"{eff:0%}";
    }

    /// <summary>一個存取型態在各執行緒數下的頻寬，供飽和曲線使用。</summary>
    public sealed class ThreadScalePoint
    {
        public ThreadScalePoint(int threads, double gbps) { Threads = threads; Gbps = gbps; }
        public int Threads { get; }
        public double Gbps { get; }
        public string ThreadsText => $"{Threads} 執行緒";
        public string GbpsText => MemBandwidthMath.FormatGbps(Gbps);
        /// <summary>是否為飽和點本身（該型態的下一個執行緒不再顯著增益）。</summary>
        public bool IsSaturation { get; set; }
    }

    /// <summary>飽和分析結果：每個存取型態的單點曲線，加上判讀文字。</summary>
    public sealed class ThreadScaleAnalysis
    {
        public ThreadScaleAnalysis(IReadOnlyList<ThreadScalePoint> read, IReadOnlyList<ThreadScalePoint> copy,
                                   IReadOnlyList<ThreadScalePoint> add, IReadOnlyList<ThreadScalePoint> triad,
                                   string saturationText)
        {
            Read = read; Copy = copy; Add = add; Triad = triad; SaturationText = saturationText;
        }
        public IReadOnlyList<ThreadScalePoint> Read { get; }
        public IReadOnlyList<ThreadScalePoint> Copy { get; }
        public IReadOnlyList<ThreadScalePoint> Add { get; }
        public IReadOnlyList<ThreadScalePoint> Triad { get; }
        public string SaturationText { get; }
    }

    /// <summary>
    /// 由某一種存取型態的「執行緒數 → 頻寬」序列推導飽和點：當某一級的增益 &lt; 5% 且之後不再顯著超過，
    /// 就判定那一級已飽和。回傳「飽和所在執行緒數」，資料不足或無增益時回 0。
    /// </summary>
    public static int SaturationThreads(IReadOnlyList<(int Threads, double Gbps)> points)
    {
        var sorted = points.Where(p => p.Threads > 0 && double.IsFinite(p.Gbps) && p.Gbps > 0)
            .OrderBy(p => p.Threads).ToList();
        if (sorted.Count < 2 || sorted.Select(p => p.Threads).Distinct().Count() != sorted.Count) return 0;
        double prev = sorted[0].Gbps;
        for (int i = 1; i < sorted.Count; i++)
        {
            double gain = sorted[i].Gbps / Math.Max(prev, 1e-9) - 1.0;
            if (gain < 0.05 && sorted.Skip(i).All(p => p.Gbps < prev * 1.05))
            {
                return sorted[i - 1].Threads;
            }
            prev = sorted[i].Gbps;
        }
        return 0;
    }

    /// <summary>
    /// 由四種存取型態的原始序列組裝飽和分析：標記每條曲線的飽和點，並給出一句判讀。
    /// </summary>
    public static ThreadScaleAnalysis BuildThreadScaleAnalysis(
        IReadOnlyList<(int Threads, double Gbps)> read,
        IReadOnlyList<(int Threads, double Gbps)> copy,
        IReadOnlyList<(int Threads, double Gbps)> add,
        IReadOnlyList<(int Threads, double Gbps)> triad)
    {
        var r = WithSaturation(read);
        var c = WithSaturation(copy);
        var a = WithSaturation(add);
        var t = WithSaturation(triad);

        // 以「讀取」曲線為代表做判讀（最純真的頻寬量測），四條一起看更全面
        int sat = SaturationThreads(read);
        string text = sat > 0
            ? $"以讀取頻寬為代表，約在 {sat} 執行緒時觀察到平台（後續已測點增益 < 5%）；曲線本身無法確認瓶頸來源。"
            : "在有效的已測點中未確認飽和點，需更多資料。";
        // 若四條曲線的最高頻寬接近理論上限而飽和很低，補充說明
        return new ThreadScaleAnalysis(r, c, a, t, text);
    }

    private static List<ThreadScalePoint> WithSaturation(IReadOnlyList<(int Threads, double Gbps)> points)
    {
        var list = points.OrderBy(p => p.Threads)
                         .Select(p => new ThreadScalePoint(p.Threads, p.Gbps))
                         .ToList();
        int sat = SaturationThreads(points);
        foreach (var p in list) p.IsSaturation = sat > 0 && p.Threads == sat && double.IsFinite(p.Gbps) && p.Gbps > 0;
        return list;
    }

    /// <summary>
    /// 保留實測結果；既有參數不包含核實的單位、通道與資料寬度，Severity 0表示未作配置診斷。
    /// </summary>
    /// <remarks>
    /// 參數名稱保留相容；WMI原始值與模組清單列數不足以建立有效理論分母。
    /// </remarks>
    public static (string Text, int Severity) Judge(double bestGbps, int mtPerSecond, int modules)
    {
        if (!double.IsFinite(bestGbps) || bestGbps <= 0) return ("—（沒有量到頻寬）", 0);
        return ($"實測最高 {FormatGbps(bestGbps)}。WMI 設定速率（ConfiguredClockSpeed／Reported）的單位、有效通道數與資料寬度尚未核實；只保留本程式量測結果，不做達成率判讀，也不據此診斷模組配置。", 0);
    }

    /// <summary>比較唯一有效基線與已測有效負載點；差異不構成瓶頸因果或升級建議。</summary>
    public static string SummarizeLoaded(IReadOnlyList<LoadedLatencyRow> rows)
    {
        if (rows.Count == 0)
            return "尚未量測負載延遲。";

        var idleRows = rows.Where(r => r.Loaders == 0).ToList();
        var candidates = rows.Where(r => r.Loaders != 0).ToList();
        var loaded = candidates.Where(r => r.Loaders > 0 && double.IsFinite(r.LatencyNs) && r.LatencyNs > 0).ToList();
        if (idleRows.Count != 1 || !double.IsFinite(idleRows[0].LatencyNs) || idleRows[0].LatencyNs <= 0 || loaded.Count == 0)
            return "負載延遲資料不足（需要唯一且有效的無負載基線與至少一個有效負載點），不做對照。";

        var idle = idleRows[0];
        var worst = loaded.OrderByDescending(r => r.LatencyNs).First();
        double ratio = worst.LatencyNs / idle.LatencyNs;
        string ratioText = double.IsFinite(ratio) && ratio > 0
            ? $"{(ratio < 0.05 ? ratio.ToString("G6") : ratio.ToString("0.0"))} 倍" : "倍數無法表示";
        string head = $"無負載 {idle.LatencyText} → 已測有效負載點中，{worst.LoadText}時延遲最高為 {worst.LatencyText}（{ratioText}，當時達成 {FormatGbps(worst.Gbps)}）。";
        string coverage = loaded.Count < candidates.Count ? $"有效負載點 {loaded.Count}/{candidates.Count}；無效點已排除。" : "";
        return head + coverage + "此為本程式已測點的比較，無法單憑此曲線確認瓶頸來源或升級方向；排程、快取與負載分布等因素尚未隔離。";
    }
}

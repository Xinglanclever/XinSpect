namespace XinSpect;

/// <summary>
/// 記憶體真實面貌（認可部分）：`GetPerformanceInfo` 的認可總量／上限／尖峰。
/// 「已使用 12 GB」這種說法掩蓋一半事實——認可（Commit）才是程式真正要求過、
/// 系統必須保證有地方放的量。尖峰只與目前實體總量比較；不據此還原尖峰時的實體配置。
/// </summary>
/// <remarks>
/// 誠實界線：本卡片量的是**認可帳面**，不是「真的寫出了多少頁面到磁碟」——
/// 後者要看 Memory\Pages Output/sec 之類的計數器，本卡片不宣稱。
/// 尖峰是「開機至今的累積最大值」，不是現在的狀態。
/// </remarks>
public sealed class MemoryTruthService : ObservableObject
{
    private readonly MemoryNativeReader _reader;
    public MemoryTruthService() : this(new MemoryNativeReader()) { }
    internal MemoryTruthService(MemoryNativeReader reader) => _reader = reader;
    private FactAvailability _availability = FactAvailability.Unknown;
    public FactAvailability Availability { get => _availability; private set => SetProperty(ref _availability, value); }

    private string _commitText = "—";
    /// <summary>目前認可與認可上限。</summary>
    public string CommitText { get => _commitText; private set => SetProperty(ref _commitText, value); }

    private string _peakText = "—";
    /// <summary>認可尖峰與實體記憶體總量的對照。</summary>
    public string PeakText { get => _peakText; private set => SetProperty(ref _peakText, value); }

    private string _pageSizeText = "—";
    /// <summary>頁面大小（量到的，不是假設 4 KB）。</summary>
    public string PageSizeText { get => _pageSizeText; private set => SetProperty(ref _pageSizeText, value); }

    private string _verdict = "—";
    /// <summary>判定短語。</summary>
    public string Verdict { get => _verdict; private set => SetProperty(ref _verdict, value); }

    private string _verdictText = "尚未讀取。";
    /// <summary>判定說明（含量測界線）。</summary>
    public string VerdictText { get => _verdictText; private set => SetProperty(ref _verdictText, value); }

    private MemoryTruthMath.Reading? _reading;
    /// <summary>最後一次成功讀到的數值（GB）；<c>null</c> ＝還沒讀到過（或上次讀取失敗）。</summary>
    /// <remarks>畫面用上面那些字串就夠了；<see cref="BottleneckAnalyzer"/> 需要的是能比大小的數字。</remarks>
    public MemoryTruthMath.Reading? Reading { get => _reading; private set => SetProperty(ref _reading, value); }

    /// <summary>重讀一次。失敗時如實顯示失敗原因，不留舊值假裝成功。</summary>
    public void Refresh()
    {
        try
        {
            var sample = _reader.ReadPerformance();
            Availability = sample.Availability;
            if (sample.Value is not { } pi)
            {
                CommitText = PeakText = PageSizeText = Verdict = "—";
                VerdictText = $"讀取失敗（{sample.Reason}）。";
                Reading = null;
                return;
            }

            var r = new MemoryTruthMath.Reading(pi.CommitGB, pi.LimitGB, pi.PeakGB, pi.TotalGB);
            Reading = r;
            CommitText = $"{r.CommitGb:0.0} / 上限 {r.LimitGb:0.0} GB";
            PeakText = $"{r.PeakGb:0.0} GB（目前實體 {r.PhysicalGb:0.0} GB）";
            PageSizeText = $"{pi.PageSize / 1024.0:0} KB";

            var (exceeded, verdict) = MemoryTruthMath.Judge(r.PeakGb, r.PhysicalGb);
            Verdict = verdict;
            VerdictText = exceeded
                ? $"認可尖峰 {r.PeakGb:0.0} GB 超過目前實體 {r.PhysicalGb:0.0} GB。"
                  + "尖峰是開機至今的最大認可量；當時實體配置未知，不能據此判斷當時是否記憶體不足或真的寫盤。"
                : $"認可尖峰 {r.PeakGb:0.0} GB 未超過目前實體 {r.PhysicalGb:0.0} GB。"
                  + "這是認可帳面與目前配置的比較，不能證明歷史實體容量或磁碟讀寫情況。";
        }
        catch (Exception ex)
        {
            Availability = MemoryNativeReader.ExceptionState(ex);
            CommitText = PeakText = PageSizeText = Verdict = "—";
            VerdictText = "讀取失敗：" + ex.Message;
            Reading = null;
        }
    }
}

/// <summary>認可數值換算與判定（純函式，單元測試涵蓋）。</summary>
public static class MemoryTruthMath
{
    /// <summary>單位換算結果（GB）。</summary>
    public readonly record struct Reading(double CommitGb, double LimitGb, double PeakGb, double PhysicalGb);

    /// <summary>
    /// 把頁數換算成 GB；無效的零頁面大小明確拒絕，不回填正常零讀數。
    /// </summary>
    public static Reading ToGigabytes(nuint commitPages, nuint limitPages, nuint peakPages, nuint physicalPages, nuint pageSizeBytes)
    {
        if (pageSizeBytes == 0) throw new ArgumentOutOfRangeException(nameof(pageSizeBytes), "頁面大小不可為零。");
        const double gib = 1024.0 * 1024.0 * 1024.0;
        double ps = pageSizeBytes;
        return new Reading(commitPages * ps / gib, limitPages * ps / gib, peakPages * ps / gib, physicalPages * ps / gib);
    }

    /// <summary>純函式：判定認可尖峰是否超過實體記憶體。</summary>
    public static (bool Exceeded, string Verdict) Judge(double peakGb, double physGb)
        => peakGb > physGb ? (true, "尖峰超過目前實體") : (false, "未超過目前實體");
}

using Xunit;
using XinSpect;

namespace XinSpect.Tests;

/// <summary>
/// 卡點診斷引擎：純規則，餵資料袋就能驗，不需要任何硬體。
/// 這裡刻意連「沒量到的東西不能當成沒問題」一起測——那是這個引擎唯一不能退讓的性質。
/// </summary>
public class BottleneckAnalyzerTests
{
    [Fact]
    public void 全空的資料袋不會生出任何卡點()
    {
        var r = BottleneckAnalyzer.Analyze(new BottleneckFacts());

        Assert.False(r.HasFindings);
        Assert.Equal(Severity.Good, r.Severity);
        Assert.Contains("沒有明顯卡點", r.Headline);
        // 但必須明講這只是「沒踩到判斷線」，不是「這台機器沒有極限」
        Assert.Contains("不是", r.Detail);
        Assert.True(r.HasUnknowns);
    }

    [Fact]
    public void 正在降頻是最高優先()
    {
        var f = new BottleneckFacts { ThermalLogSeen = true, ThrottlingNow = true, CpuLoad = 100 };
        var r = BottleneckAnalyzer.Analyze(f);

        Assert.Equal(BottleneckKind.Thermal, r.Findings[0].Kind);
        Assert.Equal(Severity.Critical, r.Findings[0].Severity);
        Assert.Contains("最該先看", r.Findings[0].PriorityText);
        Assert.Contains("降頻", r.Headline);
    }

    [Fact]
    public void 黏滯位元不可信時不採用那三個位元()
    {
        var f = new BottleneckFacts { StickyUnreliable = true, ThermalLogSeen = true, ThrottlingNow = true };
        var r = BottleneckAnalyzer.Analyze(f);

        Assert.DoesNotContain(r.Findings, x => x.Kind == BottleneckKind.Thermal);
        Assert.Contains(r.Unknowns, u => u.Contains("可信"));
    }

    [Fact]
    public void 溫度門檻用使用者自己設的值()
    {
        var mine = new BottleneckFacts { CpuTempC = 82, CpuTempThreshold = 80 };
        Assert.Contains(BottleneckAnalyzer.Analyze(mine).Findings, x => x.Title.Contains("超過你設的門檻"));

        var loose = new BottleneckFacts { CpuTempC = 82, CpuTempThreshold = 100 };
        Assert.DoesNotContain(BottleneckAnalyzer.Analyze(loose).Findings, x => x.Title.Contains("超過你設的門檻"));
    }

    [Fact]
    public void 風扇被下令卻沒轉是嚴重問題()
    {
        var r = BottleneckAnalyzer.Analyze(new BottleneckFacts { FanCount = 3, FansCommandedButStopped = 1 });
        var hit = Assert.Single(r.Findings, x => x.Title.Contains("沒在轉"));
        Assert.Equal(Severity.Serious, hit.Severity);
    }

    [Fact]
    public void 最高負載高中位數低只指出分佈不均()
    {
        var f = new BottleneckFacts { CoreCount = 16, MaxCoreLoad = 99, MedianCoreLoad = 10 };
        var r = BottleneckAnalyzer.Analyze(f);

        Assert.Contains(r.Findings, x => x.Title.Contains("分佈不均"));
        Assert.DoesNotContain(r.Findings, x => x.Title.Contains("中位數偏高"));
    }

    [Fact]
    public void 中位數偏高與低中位數的分佈不均不會同時成立()
    {
        var f = new BottleneckFacts { CoreCount = 8, MaxCoreLoad = 99, MedianCoreLoad = 95 };
        var r = BottleneckAnalyzer.Analyze(f);

        Assert.Contains(r.Findings, x => x.Title.Contains("中位數偏高"));
        Assert.DoesNotContain(r.Findings, x => x.Title.Contains("分佈不均"));
    }

    [Fact]
    public void 顯示卡滿載而處理器閒著算卡在顯示卡()
    {
        var r = BottleneckAnalyzer.Analyze(new BottleneckFacts { GpuLoad = 99, CpuLoad = 40 });
        Assert.Contains(r.Findings, x => x.Kind == BottleneckKind.Gpu && x.Title.Contains("顯示卡"));
    }

    [Fact]
    public void 兩者都滿載時不歸咎顯示卡()
    {
        var r = BottleneckAnalyzer.Analyze(new BottleneckFacts { GpuLoad = 99, CpuLoad = 95 });
        Assert.DoesNotContain(r.Findings, x => x.Title == "卡在顯示卡");
    }

    [Fact]
    public void 不可修正的MCA事件壓過其他一切()
    {
        var f = new BottleneckFacts { McaUncorrected = 1, McaCorrectedBanks = 3, CpuTempC = 95, CpuTempThreshold = 90 };
        var r = BottleneckAnalyzer.Analyze(f);

        Assert.Equal(BottleneckKind.Platform, r.Findings[0].Kind);
        Assert.Equal(Severity.Critical, r.Findings[0].Severity);
        // 有不可修正事件時就不用再提可修正計數，避免稀釋掉重點
        Assert.DoesNotContain(r.Findings, x => x.Title.Contains("已修正"));
    }

    [Fact]
    public void 電源政策只轉述服務自己標記的項目()
    {
        var f = new BottleneckFacts();
        f.PolicyFlags.Add(("處理器最大狀態", "50%"));
        var r = BottleneckAnalyzer.Analyze(f);

        var hit = Assert.Single(r.Findings, x => x.Kind == BottleneckKind.Policy);
        Assert.Contains("處理器最大狀態", hit.Evidence);
        Assert.Contains("50%", hit.Evidence);
    }

    [Fact]
    public void 沒有政策旗標就不生成政策卡點()
    {
        var r = BottleneckAnalyzer.Analyze(new BottleneckFacts { PowerPlanName = "平衡" });
        Assert.DoesNotContain(r.Findings, x => x.Kind == BottleneckKind.Policy);
    }

    [Fact]
    public void 每一條卡點都要有依據與做法()
    {
        var f = new BottleneckFacts
        {
            CpuTempC = 95, CpuTempThreshold = 90, MemLoad = 96, MemLoadThreshold = 92,
            MaxDpcPercent = 12, GpuLoad = 99, CpuLoad = 20, McaCorrectedBanks = 2,
            CoreCount = 8, MaxCoreLoad = 99, MedianCoreLoad = 5,
        };
        var r = BottleneckAnalyzer.Analyze(f);

        Assert.True(r.Findings.Count >= 5);
        Assert.All(r.Findings, x =>
        {
            Assert.NotEmpty(x.Title);
            Assert.NotEmpty(x.Evidence);
            Assert.NotEmpty(x.Advice);
            Assert.NotEmpty(x.KindText);
        });
    }

    [Fact]
    public void 卡點依分數由高到低排序()
    {
        var f = new BottleneckFacts
        {
            CpuTempC = 95, CpuTempThreshold = 90,     // 86 分
            MaxInterruptPercent = 12,                  // 66 分
            FanCount = 2, FansCommandedButStopped = 1, // 90 分
        };
        var r = BottleneckAnalyzer.Analyze(f);

        var scores = r.Findings.Select(x => x.Score).ToList();
        Assert.Equal(scores.OrderByDescending(x => x), scores);
    }

    [Fact]
    public void 沒讀到的資料源會被列進未納入判斷()
    {
        var r = BottleneckAnalyzer.Analyze(new BottleneckFacts());
        string all = string.Join("\n", r.Unknowns);

        Assert.Contains("溫度", all);
        Assert.Contains("DPC", all);
        Assert.True(r.Unknowns.Count >= 5);
    }

    [Fact]
    public void 資料越齊信心說明越正面()
    {
        string thin = BottleneckAnalyzer.Analyze(new BottleneckFacts()).Confidence;
        var rich = new BottleneckFacts
        {
            CpuLoad = 30, CpuTempC = 60, CpuPowerW = 45, MemLoad = 50, GpuLoad = 20,
            ThermalLogSeen = false, PowerLimitLogSeen = false, ThrottlingNow = false,
            MaxDpcPercent = 1, TdBackend = 20, CeilingHasVerdict = true, CeilingHeadline = "在標準內",
            McaUncorrected = 0, McaCorrectedBanks = 0, CommitGb = 12, HistoryMinutes = 240,
        };
        string full = BottleneckAnalyzer.Analyze(rich).Confidence;

        Assert.NotEqual(thin, full);
        Assert.NotEmpty(full);
    }

    [Theory]
    [InlineData(0, "不到 1 分鐘")]
    [InlineData(45, "45 分鐘")]
    [InlineData(60, "1 小時")]
    [InlineData(150, "2 小時 30 分鐘")]
    public void 時間長度講人話(int minutes, string text)
        => Assert.Equal(text, BottleneckAnalyzer.Span(minutes));

    [Fact]
    public void MemoryLoadEqualityIsReachedAndDoesNotAssertPagingOrCausation()
    {
        var result = BottleneckAnalyzer.Analyze(new BottleneckFacts { MemLoad = 90, MemLoadThreshold = 90 });
        var finding = Assert.Single(result.Findings);
        Assert.Contains("已達到", finding.Title);
        Assert.Contains("90", finding.Evidence);
        Assert.Contains("單次讀值不能證明", finding.Advice);
        Assert.Contains("分頁 I/O", finding.Advice);
        Assert.DoesNotContain("磁碟速度", finding.Advice);
    }

    [Fact]
    public void CommitAbovePhysicalIsAnAccountObservationWithBoundedAdvice()
    {
        var result = BottleneckAnalyzer.Analyze(new BottleneckFacts
            { CommitGb = 40, PhysicalGb = 32, CommitLimitGb = 64, CommitPeakGb = 48 });
        var finding = Assert.Single(result.Findings);
        Assert.Equal(Severity.Warning, finding.Severity);
        Assert.Contains("認可總量", finding.Title);
        Assert.Contains("40.0", finding.Evidence);
        Assert.Contains("未必全部駐留或已被存取", finding.Advice);
        Assert.Contains("同時段", finding.Advice);
        Assert.DoesNotContain("磁碟等級", finding.Advice);
        Assert.DoesNotContain("含分頁檔", finding.Evidence);
    }

    [Fact]
    public void MissingCommitLimitDoesNotEraseValidComparisonOrInventItsValue()
    {
        var result = BottleneckAnalyzer.Analyze(new BottleneckFacts { CommitGb = 40, PhysicalGb = 32 });
        var finding = Assert.Single(result.Findings);
        Assert.DoesNotContain("上限", finding.Evidence);
        Assert.Contains(result.Unknowns, x => x.Contains("未讀到目前認可上限"));
        Assert.Contains(result.Unknowns, x => x.Contains("缺少開機至今認可尖峰"));
    }

    [Fact]
    public void HighP95IsADistributionAndDoesNotMeanAlwaysFullOrGuaranteedUpgrade()
    {
        var result = BottleneckAnalyzer.Analyze(new BottleneckFacts
            { HistoryMinutes = 60, MemLoadP95 = 95, MemLoadThreshold = 92 });
        var finding = Assert.Single(result.Findings);
        Assert.Contains("高分位", finding.Title);
        Assert.Contains("95 百分位", finding.Evidence);
        Assert.Contains("不能證明一直滿載", finding.Advice);
        Assert.Contains("增加容量一定改善", finding.Advice);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1.0)]
    [InlineData(101.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void InvalidCurrentMemoryLoadIsUnknownAndCannotCountAsLive(double? load)
    {
        var result = BottleneckAnalyzer.Analyze(new BottleneckFacts { MemLoad = load, MemLoadThreshold = 0 });
        Assert.DoesNotContain(result.Findings, x => x.Kind == BottleneckKind.Memory);
        Assert.Contains(result.Unknowns, x => x.Contains("缺少有效的記憶體使用率"));
        Assert.Contains("用了 0 類", result.Confidence);
    }

    [Theory]
    [InlineData(-1.0)]
    [InlineData(101.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void InvalidMemoryThresholdCannotProduceCurrentOrHistoricalWarnings(double threshold)
    {
        var result = BottleneckAnalyzer.Analyze(new BottleneckFacts
            { MemLoad = 99, HistoryMinutes = 60, MemLoadP95 = 99, MemLoadThreshold = threshold });
        Assert.DoesNotContain(result.Findings, x => x.Kind == BottleneckKind.Memory);
        Assert.Contains(result.Unknowns, x => x.Contains("門檻無效"));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-1.0)]
    [InlineData(101.0)]
    public void InvalidMemoryP95IsReportedMissingEvenWithOtherLongHistory(double p95)
    {
        var result = BottleneckAnalyzer.Analyze(new BottleneckFacts { HistoryMinutes = 60, MemLoadP95 = p95 });
        Assert.DoesNotContain(result.Findings, x => x.Kind == BottleneckKind.Memory);
        Assert.Contains(result.Unknowns, x => x.Contains("高分位缺失或無效"));
    }

    [Theory]
    [InlineData(double.PositiveInfinity, 32.0, 64.0, 48.0)]
    [InlineData(double.NaN, 32.0, 64.0, 48.0)]
    [InlineData(-1.0, 32.0, 64.0, 48.0)]
    [InlineData(40.0, 0.0, 64.0, 48.0)]
    [InlineData(40.0, double.NaN, 64.0, 48.0)]
    [InlineData(40.0, double.PositiveInfinity, 64.0, 48.0)]
    [InlineData(40.0, 32.0, 0.0, 48.0)]
    [InlineData(40.0, 32.0, double.NaN, 48.0)]
    [InlineData(40.0, 32.0, 39.0, 48.0)]
    [InlineData(40.0, 32.0, 64.0, 39.0)]
    [InlineData(40.0, 32.0, 64.0, double.NaN)]
    public void InvalidOrContradictoryAccountsCannotProduceMemoryFindingsOrDeepConfidence(
        double commit, double physical, double limit, double peak)
    {
        var result = BottleneckAnalyzer.Analyze(new BottleneckFacts
            { CommitGb = commit, PhysicalGb = physical, CommitLimitGb = limit, CommitPeakGb = peak });
        Assert.DoesNotContain(result.Findings, x => x.Kind == BottleneckKind.Memory);
        Assert.Contains(result.Unknowns, x => x.Contains("無效數值或互相矛盾"));
        Assert.Contains("沒有任何深入量測", result.Confidence);
    }

    [Fact]
    public void HistoricalPeakMayExceedTodaysLimitAndMissingCurrentIsStillExplicit()
    {
        var result = BottleneckAnalyzer.Analyze(new BottleneckFacts
            { CommitGb = null, CommitPeakGb = 80, CommitLimitGb = 64, PhysicalGb = 32 });
        var finding = Assert.Single(result.Findings);
        Assert.Contains("尖峰", finding.Title);
        Assert.Contains("當時實體配置未知", finding.Advice);
        Assert.Contains(result.Unknowns, x => x.Contains("缺少有效的目前認可量"));
        Assert.Contains("已有深入資料進帳", result.Confidence);
    }

    [Fact]
    public void TrueZeroAndEqualityRemainValidRatherThanMissing()
    {
        var zero = BottleneckAnalyzer.Analyze(new BottleneckFacts
            { MemLoad = 0, CommitGb = 0, CommitPeakGb = 0, CommitLimitGb = 64, PhysicalGb = 32 });
        Assert.DoesNotContain(zero.Findings, x => x.Kind == BottleneckKind.Memory);
        Assert.DoesNotContain(zero.Unknowns, x => x.Contains("缺少有效的記憶體使用率") || x.Contains("認可"));
        Assert.Contains("用了 1 類", zero.Confidence);
        var equal = BottleneckAnalyzer.Analyze(new BottleneckFacts
            { CommitGb = 32, CommitPeakGb = 32, CommitLimitGb = 32, PhysicalGb = 32 });
        Assert.DoesNotContain(equal.Findings, x => x.Kind == BottleneckKind.Memory);
    }

    [Fact]
    public void MissingPhysicalPreventsComparisonButNotOtherValidMemoryEvidence()
    {
        var result = BottleneckAnalyzer.Analyze(new BottleneckFacts
            { CommitGb = 40, CommitPeakGb = 48, MemLoad = 95, MemLoadThreshold = 92, MemTotalGb = double.NaN });
        var finding = Assert.Single(result.Findings);
        Assert.Contains("使用率", finding.Title);
        Assert.DoesNotContain("NaN", finding.Evidence);
        Assert.Contains(result.Unknowns, x => x.Contains("缺少目前實體容量"));
        Assert.Contains(result.Unknowns, x => x.Contains("即時記憶體總量無效"));
    }

    [Theory]
    [InlineData(0, 100.0, 95.0)]
    [InlineData(4, null, 95.0)]
    [InlineData(4, 100.0, null)]
    [InlineData(4, 101.0, 95.0)]
    [InlineData(4, 100.0, -1.0)]
    [InlineData(4, double.PositiveInfinity, 95.0)]
    [InlineData(4, 100.0, double.NaN)]
    [InlineData(4, 90.0, 95.0)]
    [InlineData(4, 100.0, 101.0)]
    public void InvalidCoreLoadDistributionDoesNotCreateLoadFindings(int count, double? maximum, double? median)
    {
        var report = BottleneckAnalyzer.Analyze(new BottleneckFacts
            { CoreCount = count, MaxCoreLoad = maximum, MedianCoreLoad = median });
        Assert.DoesNotContain(report.Findings, x => x.Title.Contains("逐核負載"));
        Assert.Contains(report.Unknowns, x => x.Contains("已列舉逐核負載樣本"));
    }

    [Fact]
    public void HighMedianDoesNotClaimEveryCoreIsSaturatedOrEstablishThePerformanceLimit()
    {
        // Both [0, 95, 95, 95] and [95, 95, 95, 95] have these summaries.
        var report = BottleneckAnalyzer.Analyze(new BottleneckFacts { CoreCount = 4, MaxCoreLoad = 95, MedianCoreLoad = 95 });
        var finding = Assert.Single(report.Findings, x => x.Title.Contains("中位數偏高"));
        Assert.Contains("已列舉", finding.Evidence); Assert.Contains("不能證明每顆核心都滿載", finding.Evidence);
        Assert.Contains("尚未確認", finding.Advice); Assert.DoesNotContain("全核都吃滿", finding.Title);
    }

    [Fact]
    public void UnevenDistributionDoesNotProveASingleBusyThreadOrAnUpgradeBenefit()
    {
        // [0, 0, 0, 0, 100, 100] also has maximum100/median0.
        var report = BottleneckAnalyzer.Analyze(new BottleneckFacts { CoreCount = 6, MaxCoreLoad = 100, MedianCoreLoad = 0 });
        var finding = Assert.Single(report.Findings, x => x.Title.Contains("分佈不均"));
        Assert.Contains("不能證明只有一個忙碌執行緒", finding.Evidence);
        Assert.Contains("不能證明單執行緒瓶頸", finding.Advice); Assert.Contains("不足以判定", finding.Advice);
        Assert.DoesNotContain("卡在單一執行緒", finding.Title);
    }

    [Fact]
    public void PriorityOrderingDoesNotEstablishCausalityBetweenConcurrentFindings()
    {
        var result = BottleneckAnalyzer.Analyze(new BottleneckFacts
            { MemLoad = 99, CpuLoad = 100, CoreCount = 8, MaxCoreLoad = 100, MedianCoreLoad = 100 });
        Assert.True(result.Findings.Count >= 2);
        Assert.Contains("檢視優先度", result.Detail);
        Assert.Contains("不能", result.Detail);
        Assert.DoesNotContain("是因、", result.Detail);
    }
}

/// <summary>七段數字的段落遮罩：字形對不對，用「幾段亮著」與「彼此不重複」驗。</summary>
public class OutlineDigitsTests
{
    private static int Bits(int mask)
    {
        int n = 0;
        for (int i = 0; i < 8; i++) if ((mask & (1 << i)) != 0) n++;
        return n;
    }

    [Fact]
    public void 八是七段全亮()
    {
        Assert.Equal(7, Bits(OutlineDigits.MaskOf('8')));
        Assert.Equal(127, OutlineDigits.MaskOf('8'));
    }

    [Fact]
    public void 一只亮兩段()
        => Assert.Equal(2, Bits(OutlineDigits.MaskOf('1')));

    [Fact]
    public void 減號只亮中間一段()
        => Assert.Equal(1, Bits(OutlineDigits.MaskOf('-')));

    [Fact]
    public void 十個數字的字形彼此不同()
    {
        var masks = "0123456789".Select(OutlineDigits.MaskOf).ToList();
        Assert.Equal(10, masks.Distinct().Count());
    }

    [Fact]
    public void 未知字元整格熄燈而不是亂亮()
    {
        Assert.Equal(0, OutlineDigits.MaskOf('x'));
        Assert.Equal(0, OutlineDigits.MaskOf(' '));
        Assert.Equal(0, OutlineDigits.MaskOf('#'));
    }

    [Fact]
    public void 每個數字都至少亮兩段()
        => Assert.All("0123456789", c => Assert.True(Bits(OutlineDigits.MaskOf(c)) >= 2));
}

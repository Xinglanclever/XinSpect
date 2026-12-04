using Xunit;

namespace XinSpect.Tests;

public class MemBandwidthLoadedEvidenceTests
{
    private static LoadedLatencyRow Row(int loaders, double ns, double gbps = 30)
        => new(loaders, gbps, ns, 1);

    [Theory]
    [InlineData(140, "1.8")]
    [InlineData(240, "3.0")]
    [InlineData(260, "3.3")]
    [InlineData(40, "0.5")]
    public void ObservedLoadedComparisonDoesNotDiagnoseHardwareOrAUniversalNormalRange(double ns, string ratio)
    {
        string text = MemBandwidthMath.SummarizeLoaded([Row(0, 80, 0), Row(2, ns)]);
        Assert.Contains("80.0 ns", text);
        Assert.Contains($"{ns:0.0} ns", text);
        Assert.Contains(ratio + " 倍", text);
        Assert.Contains("已測有效負載點", text);
        Assert.Contains("無法單憑此曲線確認瓶頸來源或升級方向", text);
        Assert.DoesNotContain("常見範圍", text);
        Assert.DoesNotContain("不是往 CPU", text);
        Assert.DoesNotContain("必然", text);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(0)]
    [InlineData(-1)]
    public void InvalidLatencyCannotBecomeDisplayedMeasurementOrComparison(double ns)
    {
        Assert.Equal("—", Row(2, ns).LatencyText);
        Assert.Contains("資料不足", MemBandwidthMath.SummarizeLoaded([Row(0, ns), Row(2, 140)]));
        Assert.Contains("資料不足", MemBandwidthMath.SummarizeLoaded([Row(0, 80), Row(2, ns)]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MultipleIdleRowsCannotSelectAnArbitraryBaseline(bool reverse)
    {
        var rows = new[] { Row(0, 80), Row(0, 100), Row(2, 260) };
        if (reverse) Array.Reverse(rows);
        string text = MemBandwidthMath.SummarizeLoaded(rows);
        Assert.Contains("資料不足", text);
        Assert.Contains("唯一", text);
        Assert.DoesNotContain(" 倍", text);
    }

    [Fact]
    public void InvalidLoadedPointsKeepTheValidSubsetWithVisibleCoverage()
    {
        string text = MemBandwidthMath.SummarizeLoaded([Row(0, 80), Row(2, 140), Row(8, double.NaN), Row(-1, 1000)]);
        Assert.Contains("有效負載點 1/3", text);
        Assert.Contains("2 執行緒施壓", text);
        Assert.Contains("140.0 ns", text);
        Assert.DoesNotContain("滿載", text);
        Assert.DoesNotContain("1000", text);
    }

    [Fact]
    public void UnrepresentableRatioKeepsMeasuredLatencyWithoutInfinityOrRoundedZero()
    {
        var idle = Row(0, double.Epsilon);
        string text = MemBandwidthMath.SummarizeLoaded([idle, Row(2, double.MaxValue)]);
        Assert.NotEqual("0.0 ns", idle.LatencyText);
        Assert.Contains(idle.LatencyText, text);
        Assert.Contains("倍數無法表示", text);
        Assert.DoesNotContain("Infinity", text);
        Assert.DoesNotContain("NaN", text);
        Assert.DoesNotContain("∞", text);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(0)]
    public void MissingThroughputDoesNotEraseAValidLatencyPair(double gbps)
    {
        string text = MemBandwidthMath.SummarizeLoaded([Row(0, 80), Row(2, 140, gbps)]);
        Assert.Contains("140.0 ns", text);
        Assert.Contains("1.8 倍", text);
        Assert.Contains("當時達成 —", text);
        Assert.DoesNotContain("資料不足", text);
    }

    [Fact]
    public void InitialBenchmarkNoteKeepsTheComparisonBasisUnverified()
    {
        var service = new MemBandwidthService(() => throw new InvalidOperationException("No acquisition in this test."));
        Assert.Contains("未核實", service.PeakNote);
        Assert.DoesNotContain("理論上限：", service.PeakNote);
    }
}

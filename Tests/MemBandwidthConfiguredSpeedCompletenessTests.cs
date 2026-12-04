using Xunit;
using XinSpect;

namespace XinSpect.Tests;

/// <summary>只用 managed 模組模型驗正式共用的設定速率選擇與文字；不啟動 RunAsync 或 WMI。</summary>
public class MemBandwidthConfiguredSpeedCompletenessTests
{
    [Theory]
    [InlineData(3200, 2)]
    [InlineData(3200, 4)]
    [InlineData(0, 0)]
    public void WmiOnlyComparisonNoteCannotEstablishTheoreticalBandwidth(int rawConfigured, int modules)
    {
        string note = MemBandwidthService.BuildPeakNote(rawConfigured, modules);
        Assert.Contains("單位", note);
        Assert.Contains("通道", note);
        Assert.Contains("不做理論上限與達成率對照", note);
        Assert.DoesNotContain(" MT/s", note);
        Assert.DoesNotContain(" GB/s", note);
        if (rawConfigured > 0) Assert.Contains(rawConfigured.ToString(), note);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void InvalidListedCapacityCannotBeDiscardedToCreateACompleteBasis(double capacity)
    {
        var facts = MemBandwidthService.SelectConfiguredModuleFacts([
            Module(16, 3200, 3600), Module(capacity, 3200, 3600),
        ]);
        Assert.Equal((0, 2), facts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MixedRawRatesDoNotBecomeAnInferredMachineRate(bool reverse)
    {
        var modules = new[] { Module(16, 3200, 3600), Module(16, 2400, 3600) };
        if (reverse) Array.Reverse(modules);
        Assert.Equal((0, 2), MemBandwidthService.SelectConfiguredModuleFacts(modules));
    }

    private static MemoryModuleInfo Module(double capacityGb, int configured, int rated)
        => new() { CapacityGB = capacityGb, ConfiguredSpeedMHz = configured, RatedSpeedMHz = rated };

    private static void AssertComparisonUnavailable(IReadOnlyList<MemoryModuleInfo> modules, int installedCount)
    {
        var facts = MemBandwidthService.SelectConfiguredModuleFacts(modules);
        Assert.Equal(0, facts.MtPerSecond);
        Assert.Equal(installedCount, facts.Modules);

        double peak = MemBandwidthMath.AssumedPeakGbps(facts.MtPerSecond, facts.Modules);
        Assert.Equal(0, peak);
        var row = new MemBandwidthRow("讀取", 1, 35.0, 1, MemBandwidthMath.EfficiencyNote(35.0, peak));
        Assert.Equal("35.00 GB/s", row.GbpsText);
        Assert.Equal("—", row.Note);

        string note = MemBandwidthService.BuildPeakNote(facts.MtPerSecond, facts.Modules);
        Assert.Contains("清單", note);
        Assert.Contains("WMI 設定速率", note);
        Assert.Contains("Reported", note);
        Assert.Contains("不做理論上限與達成率對照", note);
        Assert.DoesNotContain("SMBIOS", note);
        Assert.DoesNotContain("實際運行", note);

        var verdict = MemBandwidthMath.Judge(row.Gbps, facts.MtPerSecond, facts.Modules);
        Assert.Equal(0, verdict.Severity);
        Assert.Contains("35.00 GB/s", verdict.Text);
        Assert.Contains("WMI 設定速率", verdict.Text);
        Assert.Contains("Reported", verdict.Text);
        Assert.Contains("不做達成率判讀", verdict.Text);
        Assert.DoesNotContain("SMBIOS", verdict.Text);
        Assert.DoesNotContain("實際運行", verdict.Text);
        Assert.DoesNotContain("%", verdict.Text);
    }

    [Fact]
    public void EmptyModuleListKeepsMeasuredBandwidthWithoutComparison()
        => AssertComparisonUnavailable([], 0);

    [Fact]
    public void AllInstalledConfiguredSpeedsMissingDisablesComparison()
        => AssertComparisonUnavailable([Module(16, 0, 0), Module(32, 0, 0)], 2);

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void RatedOnlyOrInvalidConfiguredSpeedCannotSupplyTheBasis(int configured)
        => AssertComparisonUnavailable([Module(16, configured, 3200)], 1);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingInstalledRowInvalidatesTheWholeBasisRegardlessOfOrder(bool missingFirst)
    {
        var known = Module(16, 3200, 3600);
        var missing = Module(16, 0, 0);
        MemoryModuleInfo[] modules = missingFirst ? [missing, known] : [known, missing];
        AssertComparisonUnavailable(modules, 2);
    }

    [Fact]
    public void RatedSpeedDoesNotRescueOneMissingRowInAnOtherwiseKnownList()
        => AssertComparisonUnavailable([Module(16, 3200, 3600), Module(16, 0, 4800)], 2);

    [Fact]
    public void UnknownCapacityRowsRemainPartOfTheIncompleteListedBasis()
    {
        var facts = MemBandwidthService.SelectConfiguredModuleFacts(
            [Module(0, 0, 6000), Module(16, 3200, 3600), Module(-1, 0, 6400)]);
        Assert.Equal((0, 3), facts);
        Assert.Equal(0, MemBandwidthMath.AssumedPeakGbps(facts.MtPerSecond, facts.Modules));
    }

    [Fact]
    public void OnlyNonInstalledRowsDoNotCreateAConfiguredBasis()
        => AssertComparisonUnavailable([Module(0, 6400, 6400), Module(-1, 3200, 3600)], 2);

    [Fact]
    public void MixedConfiguredReportsDoNotSupplyACommonRawValue()
    {
        var facts = MemBandwidthService.SelectConfiguredModuleFacts(
            [Module(16, 3200, 4800), Module(32, 3000, 6000)]);
        Assert.Equal((0, 2), facts);
        double peak = MemBandwidthMath.AssumedPeakGbps(facts.MtPerSecond, facts.Modules);
        Assert.Equal(0, peak);
        Assert.Equal("—", MemBandwidthMath.EfficiencyNote(36.0, peak));
        Assert.Contains("未取得完整一致", MemBandwidthService.BuildPeakNote(facts.MtPerSecond, facts.Modules));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2133)]
    [InlineData(3600)]
    public void GenuineConfiguredValueTakesPrecedenceOverAnyRatedValue(int rated)
    {
        var facts = MemBandwidthService.SelectConfiguredModuleFacts([Module(16, 3200, rated)]);
        Assert.Equal((3200, 1), facts);
        double peak = MemBandwidthMath.AssumedPeakGbps(facts.MtPerSecond, facts.Modules);
        Assert.Equal(25.6, peak, 6);
        Assert.Equal("50%", MemBandwidthMath.EfficiencyNote(12.8, peak));
    }

    [Fact]
    public void CompleteConfiguredListFeedsTheProductionNoteAndExistingMath()
    {
        var modules = new[] { Module(16, 3200, 3600), Module(16, 3200, 3600) };
        var facts = MemBandwidthService.SelectConfiguredModuleFacts(modules);
        Assert.Equal((3200, 2), facts);
        double peak = MemBandwidthMath.AssumedPeakGbps(facts.MtPerSecond, facts.Modules);
        Assert.Equal(51.2, peak, 6);
        Assert.Equal("70%", MemBandwidthMath.EfficiencyNote(35.84, peak));

        string note = MemBandwidthService.BuildPeakNote(facts.MtPerSecond, facts.Modules);
        Assert.Contains("WMI ConfiguredClockSpeed 原始回報（Reported）", note);
        Assert.Contains("2 支模組", note);
        Assert.Contains("共同原始值 3200", note);
        Assert.DoesNotContain(" GB/s", note);
        Assert.DoesNotContain(" MT/s", note);
        Assert.Contains("有效通道數與資料寬度尚未核實", note);
        Assert.Contains("設定速率不是即時量測", note);
        Assert.Contains("來源更新時間未確認", note);
        Assert.DoesNotContain("SMBIOS", note);
        Assert.DoesNotContain("實際運行", note);
        Assert.Equal(3200, modules[0].ConfiguredSpeedMHz);
        Assert.Equal(3600, modules[0].RatedSpeedMHz);
    }

    [Fact]
    public void ProductionRowProjectionKeepsMeasuredCurvesWithoutAnInventedDenominator()
    {
        var rows = MemBandwidthService.BuildMeasuredRows([
            ("讀取", 1, 8), ("讀取", 2, 16), ("複製", 1, double.NaN),
            ("複製", 2, double.PositiveInfinity), ("相加", 1, -1),
        ]);
        Assert.Equal(5, rows.Count);
        Assert.Equal(8, rows[0].Gbps);
        Assert.Equal(16, rows[1].Gbps);
        Assert.Equal(0.5, rows[0].BarFraction);
        Assert.Equal(1, rows[1].BarFraction);
        Assert.All(rows, row => Assert.Equal("—", row.Note));
        Assert.All(rows, row => Assert.True(double.IsFinite(row.BarFraction)));
        Assert.All(rows.Skip(2), row => Assert.Equal("—", row.GbpsText));
    }
}

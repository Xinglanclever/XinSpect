using Xunit;

namespace XinSpect.Tests;

// Synthetic register/row shapes only. No bridge, hardware access or native acquisition.
public class PcieAcquisitionTruthTests
{
    private static readonly DateTime Now = new(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc);

    private static PcieLinkRow Row(int curSpeed, int curWidth, int maxSpeed, int maxWidth,
        int severity = 0, string verdict = "caller-supplied", string location = "03:00.0")
        => new("synthetic", location, "endpoint", curSpeed, curWidth, maxSpeed, maxWidth, verdict, severity);

    private static PcieLinkRow DecodedRow(uint capability, ushort status)
    {
        var m = PcieLinkDecoder.DecodeLinkCap(capability);
        var c = PcieLinkDecoder.DecodeLinkStatus(status);
        var j = PcieLinkDecoder.Judge(c.Speed, c.Width, m.Speed, m.Width);
        return Row(c.Speed, c.Width, m.Speed, m.Width, j.Severity, j.Text);
    }

    private static PcieTopologyFunction Child(int maximumSpeed = 4, int maximumWidth = 16)
        => new(new(3, 0, 0), 0u, null, 0, maximumSpeed, maximumWidth, 0, false);

    [Theory]
    [InlineData(0, 16, 4, 16)]
    [InlineData(4, 0, 4, 16)]
    [InlineData(4, 16, 0, 16)]
    [InlineData(4, 16, 4, 0)]
    [InlineData(0, 0, 0, 0)]
    [InlineData(7, 16, 7, 16)]
    [InlineData(4, 16, 7, 16)]
    [InlineData(4, 3, 4, 16)]
    [InlineData(4, 16, 4, 63)]
    [InlineData(4, 3, 4, 3)]
    [InlineData(5, 16, 4, 16)]
    [InlineData(4, 16, 4, 8)]
    [InlineData(-1, 16, 4, 16)]
    public void InvalidRawComparisonStaysUnknownAcrossExposedProjections(int cs, int cw, int ms, int mw)
    {
        Assert.False(PcieLinkDecoder.ValidComparison(cs, cw, ms, mw));
        var judged = PcieLinkDecoder.Judge(cs, cw, ms, mw);
        Assert.Equal(0, judged.Severity);
        Assert.DoesNotContain("已達裝置能力", judged.Text);
        Assert.DoesNotContain("⚠", judged.Text);
        var row = Row(cs, cw, ms, mw, 2, "已達裝置能力");
        var summary = PcieLinkDecoder.Summarize([row]);
        Assert.Contains("1 條未校核", summary);
        Assert.Contains("0 條可校核", summary);
        Assert.DoesNotContain("全部與", summary);
        Assert.False(row.BandwidthEstimateAvailable);
        Assert.Empty(PcieVerifyFacts.FromRows([row], Now));
    }

    [Fact]
    public void CurrentVerifiedSpeedAndWidthDomainIsShared()
    {
        foreach (int speed in new[] { 1, 2, 3, 4, 5, 6 })
        foreach (int width in new[] { 1, 2, 4, 8, 12, 16, 32 })
        {
            Assert.True(PcieLinkDecoder.ValidComparison(speed, width, speed, width));
            Assert.Equal(speed <= 5, Row(speed, width, speed, width).BandwidthEstimateAvailable);
        }
    }

    [Theory]
    [InlineData(4, 16, 4, 16, 0)]
    [InlineData(1, 16, 4, 16, 1)]
    [InlineData(4, 8, 4, 16, 2)]
    [InlineData(1, 8, 4, 16, 2)]
    public void ValidJudgmentsKeepExistingPriority(int cs, int cw, int ms, int mw, int expected)
    {
        Assert.True(PcieLinkDecoder.ValidComparison(cs, cw, ms, mw));
        Assert.Equal(expected, PcieLinkDecoder.Judge(cs, cw, ms, mw).Severity);
        Assert.True(Row(cs, cw, ms, mw).BandwidthEstimateAvailable);
    }

    [Theory]
    [InlineData(0x0104u, 0x0080)]
    [InlineData(0x0104u, 0x0004)]
    [InlineData(0x0104u, 0x0105)]
    [InlineData(0x0034u, 0x0034)]
    public void RealDecodedFieldShapesCannotPublishMatch(uint cap, int status)
    {
        var row = DecodedRow(cap, (ushort)status);
        Assert.False(PcieLinkDecoder.ValidComparison(row.CurSpeed, row.CurWidth, row.MaxSpeed, row.MaxWidth));
        Assert.DoesNotContain("已達裝置能力", row.Verdict);
        Assert.Contains("1 條未校核", PcieLinkDecoder.Summarize([row]));
        Assert.False(row.BandwidthEstimateAvailable);
        Assert.Empty(PcieVerifyFacts.FromRows([row], Now));
    }

    [Fact]
    public void SummaryUsesRawComparisonInsteadOfCallerSeverityOrText()
    {
        var match = Row(4, 16, 4, 16, 2, "寬度不足");
        var slow = Row(1, 16, 4, 16, 0, "已達裝置能力");
        var narrow = Row(4, 8, 4, 16, 0, "已達裝置能力");
        string summary = PcieLinkDecoder.Summarize([match, slow, narrow]);
        Assert.Contains("1 條的寬度低於裝置能力", summary);
        Assert.Contains("1 條速度較低", summary);
        Assert.DoesNotContain("全部與", summary);
        Assert.Contains("全部與裝置能力相符", PcieLinkDecoder.Summarize([match]));
    }

    [Fact]
    public void MixedCoveragePreservesKnownNarrowSlowAndMatchWithoutClaimingAll()
    {
        string summary = PcieLinkDecoder.Summarize([
            Row(4, 8, 4, 16, 0), Row(1, 16, 4, 16, 0),
            Row(4, 16, 4, 16, 2), Row(4, 0, 4, 16, 2)]);
        Assert.Contains("3 條可校核", summary);
        Assert.Contains("1 條寬度低於裝置能力", summary);
        Assert.Contains("1 條速度較低且原因未確認", summary);
        Assert.Contains("1 條速度與寬度相符", summary);
        Assert.Contains("1 條未校核", summary);
        Assert.DoesNotContain("全部與", summary);
    }

    [Fact]
    public void SlowPlusUnknownCannotClaimAllWidthsMatch()
    {
        string summary = PcieLinkDecoder.Summarize([Row(1, 16, 4, 16), Row(4, 0, 4, 16)]);
        Assert.Contains("1 條速度較低且原因未確認", summary);
        Assert.Contains("1 條未校核", summary);
        Assert.DoesNotContain("寬度全部", summary);
    }

    [Fact]
    public void EmptyProjectionAndSummaryKeepNoReadSemantics()
    {
        Assert.Empty(PcieVerifyFacts.FromRows([], Now));
        Assert.Contains("沒有讀到", PcieLinkDecoder.Summarize([]));
        Assert.DoesNotContain("全部與", PcieLinkDecoder.Summarize([]));
    }

    [Fact]
    public void MissingParentDoesNotInvalidateVerifiedOwnComparison()
    {
        var row = DecodedRow(0x0104u, 0x0104);
        var result = Assert.Single(PcieLinkService.ApplyTopology([row], [Child()]));
        Assert.Contains("上游未知", result.GapEvidence);
        Assert.Contains("已達裝置能力", result.Verdict);
        Assert.Contains("全部與裝置能力相符", PcieLinkDecoder.Summarize([result]));
        Assert.True(result.BandwidthEstimateAvailable);
        Assert.Equal(4, PcieVerifyFacts.FromRows([result], Now).Count);
    }

    [Fact]
    public void ParentConflictOnlyChangesAttributionNotValidOwnComparison()
    {
        var row = DecodedRow(0x0104u, 0x0104);
        var parent = new PcieTopologyFunction(new(2, 1, 0), 1u << 16,
            2u | (3u << 8) | (3u << 16), 6, 3, 8, 0, false);
        var result = Assert.Single(PcieLinkService.ApplyTopology([row], [Child(), parent]));
        Assert.Equal("未判定", result.GapKindText);
        Assert.Contains("拒絕歸因", result.GapEvidence);
        Assert.Contains("已達裝置能力", result.Verdict);
        Assert.Contains("全部與裝置能力相符", PcieLinkDecoder.Summarize([result]));
        Assert.Equal(4, PcieVerifyFacts.FromRows([result], Now).Count);
    }

    [Fact]
    public void ApplyTopologyCannotPreserveCallerSuccessForInvalidOwnFields()
    {
        var invalid = Row(5, 16, 4, 16, 2, "已達裝置能力");
        var result = Assert.Single(PcieLinkService.ApplyTopology([invalid], [Child()]));
        Assert.Equal("未判定", result.GapKindText);
        Assert.DoesNotContain("已達裝置能力", result.Verdict);
        Assert.Contains("未校核", result.Verdict);
        Assert.Equal(0, result.Severity);
    }

    [Fact]
    public void MathematicalFractionClampIsPreservedWhileDisplayIsUnavailable()
    {
        Assert.Equal(1d, PcieLinkDecoder.BandwidthFraction(5, 16, 4, 16));
        Assert.False(Row(5, 16, 4, 16).BandwidthEstimateAvailable);
        Assert.Equal(0d, PcieLinkDecoder.BandwidthFraction(6, 16, 6, 16));
        Assert.False(Row(6, 16, 6, 16).BandwidthEstimateAvailable);
        Assert.Contains("未校核", Row(6, 16, 6, 16).BandwidthEstimateLabel);
    }

    [Fact]
    public void CollectorWithholdsEntireAggregateWhenAnyRowIsInvalidRegardlessOfPosition()
    {
        var valid = Row(4, 8, 4, 16, 2);
        var invalid = Row(4, 0, 4, 16, 0);
        Assert.Empty(PcieVerifyFacts.FromRows([valid, invalid], Now));
        Assert.Empty(PcieVerifyFacts.FromRows([invalid, valid], Now));
    }

    [Fact]
    public void CollectorRecomputesWorstRowFromRawFieldsAndKeepsMetadata()
    {
        var match = Row(4, 16, 4, 16, 99);
        var slow = Row(1, 16, 4, 16, 100);
        var narrow = Row(4, 8, 4, 16, -1);
        var facts = PcieVerifyFacts.FromRows([match, slow, narrow], Now);
        Assert.Equal(new[] { FactId.PcieCurWidth, FactId.PcieMaxWidth, FactId.PcieCurSpeed, FactId.PcieMaxSpeed },
            facts.Select(f => f.Id).ToArray());
        Assert.Equal(8d, facts.Single(f => f.Id == FactId.PcieCurWidth).Numeric);
        Assert.Equal(16d, facts.Single(f => f.Id == FactId.PcieMaxWidth).Numeric);
        Assert.Equal(4d, facts.Single(f => f.Id == FactId.PcieCurSpeed).Numeric);
        Assert.All(facts, f =>
        {
            Assert.Equal(FactTrust.Native, f.Trust);
            Assert.Equal(FactSource.PciConfig, f.Source);
            Assert.Equal(Now, f.ReadAt);
            Assert.True(f.NeedsAdmin);
            Assert.Contains("Link Capabilities", f.Method);
        });
    }

    [Fact]
    public void CollectorKeepsSameGradeInputOrderAndValidGen6Evidence()
    {
        var first = Row(6, 8, 6, 16, -1);
        var later = Row(1, 4, 6, 16, 99);
        var facts = PcieVerifyFacts.FromRows([first, later], Now);
        Assert.Equal(8d, facts.Single(f => f.Id == FactId.PcieCurWidth).Numeric);
        Assert.Equal(6d, facts.Single(f => f.Id == FactId.PcieCurSpeed).Numeric);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void MissingErrorRegisterIsUnknownRatherThanObservedClean(bool deviceRead, bool legacyRead)
    {
        var result = PcieLinkDecoder.DecodeErrorStatus(deviceRead ? 0u : null, legacyRead ? 0u : null);
        Assert.Equal(0, result.Severity);
        Assert.Contains("讀取覆蓋未知", result.Text);
        Assert.DoesNotContain("沒有偵測到錯誤", result.Text);
        if (!deviceRead) Assert.Contains("PCIe 裝置狀態", result.Text);
        if (!legacyRead) Assert.Contains("傳統 PCI 狀態", result.Text);
    }

    [Theory]
    [InlineData(true, 0x00010000u, "可修正錯誤", 1)]
    [InlineData(true, 0x00020000u, "不可修正", 2)]
    [InlineData(true, 0x00040000u, "致命錯誤", 2)]
    [InlineData(true, 0x00080000u, "不支援的請求", 1)]
    [InlineData(false, 0x80000000u, "同位錯誤", 2)]
    [InlineData(false, 0x40000000u, "系統錯誤", 2)]
    [InlineData(false, 0x08000000u, "發出目標中止", 1)]
    public void KnownPositiveErrorSurvivesIncompleteCoverage(bool devicePresent, uint dword, string flag, int severity)
    {
        var result = PcieLinkDecoder.DecodeErrorStatus(devicePresent ? dword : null, devicePresent ? null : dword);
        Assert.Equal(severity, result.Severity);
        Assert.Contains(flag, result.Text);
        Assert.Contains("讀取覆蓋未知", result.Text);
        Assert.Contains(devicePresent ? "傳統 PCI 狀態" : "PCIe 裝置狀態", result.Text);
        Assert.DoesNotContain("沒有偵測到錯誤", result.Text);
    }

    [Fact]
    public void SuccessfullyReadZeroRegistersKeepCleanDecoderContract()
    {
        Assert.Equal(PcieLinkDecoder.DecodeErrorFlags(0, 0), PcieLinkDecoder.DecodeErrorStatus(0u, 0u));
        // Low DWORD halves contain controls and are not status flags.
        Assert.Equal(PcieLinkDecoder.DecodeErrorFlags(0, 0), PcieLinkDecoder.DecodeErrorStatus(0xFFFFu, 0xFFFFu));
        Assert.Contains("沒有偵測到錯誤", PcieLinkDecoder.DecodeErrorStatus(0u, 0u).Text);
    }

    [Fact]
    public void FullyReadPositiveFlagsKeepCombinedLegacyDecoderResult()
    {
        var expected = PcieLinkDecoder.DecodeErrorFlags(0x0005, 0x8000);
        Assert.Equal(expected, PcieLinkDecoder.DecodeErrorStatus(0x0005FFFFu, 0x8000FFFFu));
    }

    [Fact]
    public void AuxAndPendingDoNotBecomeFakeErrorsWhenOtherSourceIsUnknown()
    {
        Assert.Equal(PcieLinkDecoder.DecodeErrorFlags(0x0030, 0), PcieLinkDecoder.DecodeErrorStatus(0x00300000u, 0u));
        var unknown = PcieLinkDecoder.DecodeErrorStatus(0x00300000u, null);
        Assert.Equal(0, unknown.Severity);
        Assert.Contains("讀取覆蓋未知", unknown.Text);
        Assert.DoesNotContain("沒有偵測到錯誤", unknown.Text);
        Assert.DoesNotContain("可修正", unknown.Text);
        Assert.DoesNotContain("致命", unknown.Text);
    }

    [Fact]
    public void LegacyConstructorDefaultRemainsUnreadAndNeutral()
    {
        var row = Row(4, 16, 4, 16);
        Assert.Equal("未讀取", row.ErrorText);
        Assert.Equal(0, row.ErrorSeverity);
        Assert.NotEqual(PcieLinkDecoder.DecodeErrorStatus(0u, 0u).Text, row.ErrorText);
    }
}

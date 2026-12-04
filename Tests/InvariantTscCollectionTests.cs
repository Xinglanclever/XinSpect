using Xunit;

namespace XinSpect.Tests;

public sealed class InvariantTscCollectionTests
{
    [Theory]
    [InlineData(0u)]
    [InlineData(0x80000006u)]
    public void MissingExtendedLeafStaysUnknownWithoutReadingUnsupportedLeaf(uint maximumExtendedLeaf)
    {
        var calls = new List<uint>();
        var row = TimerFoundationService.ReadInvariantTscRow(leaf =>
        {
            calls.Add(leaf);
            Assert.Equal(0x80000000u, leaf);
            return (maximumExtendedLeaf, 0u);
        });
        Assert.Equal(new[] { 0x80000000u }, calls);
        Assert.Contains("未取得可用", row.Value);
        Assert.DoesNotContain("EDX 位 8＝0", row.Value);
    }

    [Theory]
    [InlineData(0u, false)]
    [InlineData(0x100u, true)]
    [InlineData(0x80000000u, false)]
    public void ActualTimerRowReadsMaximumThenDeclarationOnce(uint edx, bool expected)
    {
        var calls = new List<uint>();
        var row = TimerFoundationService.ReadInvariantTscRow(leaf =>
        {
            calls.Add(leaf);
            return leaf == 0x80000000 ? (0x80000007u, 0u) : (0u, edx);
        });
        Assert.Equal(new[] { 0x80000000u, 0x80000007u }, calls);
        Assert.Equal(PlatformTrustDecoder.DescribeInvariantTsc(expected), row.Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReaderFailureStaysUnknownAndDoesNotExposePrivateDetails(bool failSecondRead)
    {
        var row = TimerFoundationService.ReadInvariantTscRow(leaf =>
        {
            if (!failSecondRead || leaf == 0x80000007)
                throw new InvalidOperationException("private-machine-marker");
            return (0x80000007u, 0u);
        });
        Assert.Equal(PlatformTrustDecoder.DescribeInvariantTsc(null), row.Value);
        Assert.DoesNotContain("private-machine-marker", row.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    [InlineData(true)]
    public void TrustRowAndVerdictUseTheSameThreeDeclarationStates(bool? declaration)
    {
        var row = PlatformTrustService.BuildInvariantTscRow(declaration);
        string expected = PlatformTrustDecoder.DescribeInvariantTsc(declaration);
        Assert.Equal(expected, row.Value);
        string verdict = PlatformTrustDecoder.Verdict(true, null, declaration);
        Assert.EndsWith(expected, verdict);
        Assert.DoesNotContain("時間基準成立", verdict);
    }

    [Fact]
    public void OldBoolVerdictSignatureRetainsTheSameDeclaredBooleanSemantics()
    {
        Assert.Equal(PlatformTrustDecoder.Verdict(false, 0, true), PlatformTrustDecoder.Verdict(false, 0, (bool?)true));
        Assert.Equal(PlatformTrustDecoder.Verdict(false, 0, false), PlatformTrustDecoder.Verdict(false, 0, (bool?)false));
    }

    [Theory]
    [InlineData(null, "not obtained")]
    [InlineData(false, "QPC")]
    [InlineData(true, "unverified")]
    public void DeclarationDescriptionIsTranslatedWithoutLosingItsLimits(bool? declaration, string expected)
    {
        string english = EnglishStrings.TranslateProductText(PlatformTrustDecoder.DescribeInvariantTsc(declaration));
        Assert.Contains(expected, english);
        Assert.DoesNotContain("未宣告支援", english);
        Assert.DoesNotContain("尚未驗證", english);
        Assert.DoesNotContain("未取得可用", english);
    }
}

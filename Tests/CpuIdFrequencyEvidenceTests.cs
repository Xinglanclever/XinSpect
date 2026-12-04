using Xunit;

namespace XinSpect.Tests;

public class CpuIdFrequencyEvidenceTests
{
    // Fails if reserved high bits become MHz or a missing base hides usable max/bus fields.
    [Theory]
    [InlineData(0xAAAA0898u, 0xBBBB1130u, 0xCCCC0064u, "基準 2200 MHz ・ 最大 4400 MHz ・ 匯流排 100 MHz")]
    [InlineData(0xFFFF0000u, 0xFFFF0000u, 0xFFFF0000u, "—")]
    [InlineData(0u, 4400u, 100u, "最大 4400 MHz ・ 匯流排 100 MHz")]
    [InlineData(2200u, 0u, 0u, "基準 2200 MHz")]
    [InlineData(0u, 4400u, 0u, "最大 4400 MHz")]
    [InlineData(0u, 0u, 100u, "匯流排 100 MHz")]
    [InlineData(0u, 0u, 0u, "—")]
    public void Leaf16UsesOnlyDefinedBitsAndPreservesIndependentFields(uint eax, uint ebx, uint ecx, string expected)
        => Assert.Equal(expected, CpuIdService.Decoder.DecodeFreq16(eax, ebx, ecx));

    // Literal fixtures distinguish the TSC quantity and retain positive sub-Hz values.
    [Theory]
    [InlineData(2u, 175u, 24_000_000u, "2.100 GHz")]
    [InlineData(3u, 125u, 24_000_000u, "1.000 GHz")]
    [InlineData(1u, 1u, 1u, "1 Hz")]
    [InlineData(uint.MaxValue, 1u, 1u, "2.32831E-10 Hz")]
    public void Leaf15NamesTheTscQuantityAndKeepsItsReportedBasis(uint denominator, uint numerator, uint crystal, string expectedFrequency)
    {
        string text = CpuIdService.Decoder.DecodeFreq15(denominator, numerator, crystal);
        Assert.StartsWith("TSC ", text);
        Assert.Contains(expectedFrequency, text);
        Assert.Contains($"{numerator}/{denominator}", text);
        Assert.Contains("非核心／BCLK 實測", text);
    }

    [Theory]
    [InlineData(0u, 175u, 24_000_000u)]
    [InlineData(2u, 0u, 24_000_000u)]
    [InlineData(2u, 175u, 0u)]
    public void MissingLeaf15RatioOrCrystalDoesNotInventAFrequency(uint denominator, uint numerator, uint crystal)
        => Assert.Equal("—", CpuIdService.Decoder.DecodeFreq15(denominator, numerator, crystal));
}

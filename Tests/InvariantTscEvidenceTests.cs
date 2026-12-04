using Xunit;

namespace XinSpect.Tests;

public sealed class InvariantTscEvidenceTests
{
    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(0x80000000u)]
    [InlineData(0xFFFFFEFFu)]
    public void ClearDeclarationDoesNotProveVariableTscOrInvalidQpc(uint edx)
    {
        string text = CpuIdService.Decoder.DecodeInvariantTsc(edx);
        Assert.Contains("未宣告支援", text);
        Assert.Contains("QPC", text);
        Assert.DoesNotContain("TSC 會隨頻率變動", text);
        Assert.DoesNotContain("都不可信", text);
    }

    [Theory]
    [InlineData(0x100u)]
    [InlineData(0xFFFFFFFFu)]
    public void SetDeclarationDoesNotCertifyClockOrMeasurementAccuracy(uint edx)
    {
        string text = CpuIdService.Decoder.DecodeInvariantTsc(edx);
        Assert.Contains("CPUID 回報", text);
        Assert.Contains("尚未驗證", text);
        Assert.DoesNotContain("換算時間成立", text);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void PlatformVerdictCannotUpgradeDeclarationToTimingCertification(bool hypervisor, bool invariant)
    {
        string text = PlatformTrustDecoder.Verdict(hypervisor, hypervisor ? 2u : 0u, invariant);
        Assert.Contains(invariant ? "尚未驗證" : "未宣告支援", text);
        Assert.DoesNotContain("時間基準成立", text);
        Assert.DoesNotContain("都不可信", text);
    }
}

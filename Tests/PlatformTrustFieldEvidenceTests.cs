using Xunit;

namespace XinSpect.Tests;

public sealed class PlatformTrustFieldEvidenceTests
{
    [Fact]
    public void MissingServicesRemainUnknownInsteadOfAnEmptyKnownList()
    {
        Assert.Equal("—（讀不到）", PlatformTrustDecoder.DescribeServices(null));
        Assert.DoesNotContain("無（", PlatformTrustDecoder.DescribeServices(null));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ActualEmptyOrExplicitZeroServicesRemainKnownEmpty(int mode)
        => Assert.Equal("無（空清單或僅含 0）", PlatformTrustDecoder.DescribeServices(mode == 0 ? [] : [0]));

    [Theory]
    [InlineData(6u, "核心模式硬體強制堆疊保護（稽核）")]
    [InlineData(7u, "Hypervisor 強制分頁轉譯")]
    public void ServiceNumbersFollowTheWindowsProviderSchema(uint code, string expected)
        => Assert.Equal(expected, PlatformTrustDecoder.ServiceName(code));

    [Theory]
    [InlineData(0x00010000u)]
    [InlineData(0x80000000u)]
    [InlineData(0x80010000u)]
    public void UnknownIntegrityOptionsAreNotCalledDisabled(uint mask)
    {
        string text = PlatformTrustDecoder.DescribeCodeIntegrity(mask);
        Assert.Contains("未識別位元", text);
        Assert.Contains($"0x{mask:X8}", text);
        Assert.DoesNotContain("未啟用", text);
        Assert.DoesNotContain("Options 為 0", text);
    }

    [Fact]
    public void UnknownOptionsSurviveAlongsideKnownFlags()
    {
        string text = PlatformTrustDecoder.DescribeCodeIntegrity(0x80000005);
        Assert.Contains("已啟用", text);
        Assert.Contains("使用者模式程式碼完整性（UMCI）", text);
        Assert.Contains("未識別位元 0x80000000", text);
    }

    [Fact]
    public void LiteralZeroStillMeansNoIntegrityOptionsAreSet()
        => Assert.Equal("未啟用（Options 為 0）", PlatformTrustDecoder.DescribeCodeIntegrity(0));
}

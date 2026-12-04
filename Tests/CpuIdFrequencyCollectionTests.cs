using Xunit;

namespace XinSpect.Tests;

public class CpuIdFrequencyCollectionTests
{
    [Fact]
    public void UnsupportedFrequencyLeavesAreNeverRead()
    {
        string text = CpuIdService.ReadFrequencyText(0x14, _ => throw new InvalidOperationException("Unexpected CPUID read"));
        Assert.StartsWith("—", text);
        Assert.Contains("未提供", text);
    }

    [Fact]
    public void Leaf15OnlyPublishesTscWithoutQueryingLeaf16()
    {
        var reads = new List<uint>();
        string text = CpuIdService.ReadFrequencyText(0x15, leaf =>
        {
            reads.Add(leaf);
            Assert.Equal(0x15u, leaf);
            return new(2, 175, 24_000_000, 0);
        });
        Assert.Equal(new uint[] { 0x15 }, reads);
        Assert.Contains("TSC 2.100 GHz", text);
        Assert.DoesNotContain("CPUID 0x16", text);
    }

    [Fact]
    public void SupportedLeavesPublishBothDistinctQuantitiesOnce()
    {
        var reads = new List<uint>();
        string text = CpuIdService.ReadFrequencyText(0x16, leaf =>
        {
            reads.Add(leaf);
            return leaf switch
            {
                0x16 => new(2200, 4400, 100, 0),
                0x15 => new(2, 175, 24_000_000, 0),
                _ => throw new InvalidOperationException("Unexpected CPUID leaf")
            };
        });
        Assert.Equal(new uint[] { 0x16, 0x15 }, reads);
        Assert.Contains("CPUID 0x16 處理器／匯流排宣告頻率：基準 2200 MHz", text);
        Assert.Contains("CPUID 0x15 TSC 頻率：TSC 2.100 GHz", text);
        Assert.Contains(Environment.NewLine, text);
        string english = EnglishStrings.TranslateProductText(text);
        Assert.Contains("processor/bus declared frequency: Base 2200 MHz", english);
        Assert.Contains("not a core/BCLK measurement", english);
        Assert.DoesNotContain("晶振", english);
        Assert.DoesNotContain("匯流排", english);
    }

    [Fact]
    public void MissingLeaf16ValuesDoNotEraseAvailableTscEvidence()
    {
        string text = CpuIdService.ReadFrequencyText(0x16, leaf => leaf == 0x16
            ? new(0, 0, 0, 0) : new(2, 175, 24_000_000, 0));
        Assert.Contains("CPUID 0x16 處理器／匯流排宣告頻率：—", text);
        Assert.Contains("TSC 2.100 GHz", text);
    }

    [Fact]
    public void MissingCrystalDoesNotTurnLeaf16IntoATscMeasurement()
    {
        string text = CpuIdService.ReadFrequencyText(0x16, leaf => leaf == 0x16
            ? new(2200, 4400, 100, 0) : new(2, 175, 0, 0));
        Assert.Contains("基準 2200 MHz", text);
        Assert.Contains("CPUID 0x15 TSC 頻率：—", text);
        Assert.DoesNotContain("TSC 2200", text);
    }

    [Fact]
    public void PartialLeaf16KeepsItsBusFieldAlongsideIndependentTsc()
    {
        string text = CpuIdService.ReadFrequencyText(0x16, leaf => leaf == 0x16
            ? new(0, 0, 0xFFFF0064, 0) : new(3, 125, 24_000_000, 0));
        Assert.Contains("CPUID 0x16 處理器／匯流排宣告頻率：匯流排 100 MHz", text);
        Assert.Contains("TSC 1.000 GHz", text);
        Assert.DoesNotContain("基準 0", text);
    }
}

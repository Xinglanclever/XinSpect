using Xunit;

namespace XinSpect.Tests;

public sealed class CpuIdXSaveEvidenceTests
{
    [Theory]
    [InlineData(0u, "壓縮格式大小未宣告可用")]
    [InlineData(1u, "壓縮格式大小未宣告可用")]
    [InlineData(2u, "目前啟用 XCR0 的壓縮格式")]
    [InlineData(4u, "壓縮格式大小未宣告可用")]
    [InlineData(8u, "目前啟用 XCR0／IA32_XSS 的壓縮格式")]
    [InlineData(10u, "目前啟用 XCR0／IA32_XSS 的壓縮格式")]
    [InlineData(16u, "壓縮格式大小未宣告可用")]
    [InlineData(31u, "目前啟用 XCR0／IA32_XSS 的壓縮格式")]
    public void CompactedSizeMeaningDependsOnXsavesOrXsavec(uint flags, string expectedScope)
    {
        string text = CpuIdService.Decoder.DecodeXSaveExtras(flags, 2688, 0x100).Value;
        Assert.Contains(expectedScope, text);
        Assert.Contains("2,688", text);
        Assert.Contains("Processor Trace", text);
        Assert.DoesNotContain("全部支援", text);
    }

    [Theory]
    [InlineData(int.MinValue)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(63)]
    [InlineData(int.MaxValue)]
    public void ComponentOutsideCurrentEnumerationBudgetDoesNotBecomeUsableRow(int index)
        => Assert.Null(CpuIdService.Decoder.DecodeXSaveComponent(index, 256, 576, 0));

    [Theory]
    [InlineData(2u)]
    [InlineData(3u)]
    public void AlignmentRequirementIsQualifiedAsCompactedFormat(uint ecx)
    {
        var row = CpuIdService.Decoder.DecodeXSaveComponent(8, 128, 4096, ecx);
        Assert.NotNull(row);
        Assert.Contains("壓縮格式需 64 位元組對齊", row.Value);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(62)]
    public void CurrentEnumerationBoundaryRetainsValidRows(int index)
    {
        var row = CpuIdService.Decoder.DecodeXSaveComponent(index, 256, 576, 0);
        Assert.NotNull(row);
        Assert.Contains("256 位元組", row.Value);
        Assert.Contains("位移 576", row.Value);
    }

    [Fact]
    public void Bit63RetainsRawMaskWithoutClaimingDefinedComponentSupport()
    {
        string text = CpuIdService.Decoder.DecodeXSaveMain(0, 0x80000000, 0, 0).Value;
        Assert.Contains("0x8000000000000000", text);
        Assert.Contains("位 63 原始回報", text);
        Assert.Contains("未作元件支援判定", text);
    }
}

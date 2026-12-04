using Xunit;

namespace XinSpect.Tests;

public sealed class CpuIdXSaveCollectionTests
{
    [Theory]
    [InlineData(0u)]
    [InlineData(12u)]
    public void MissingMaximumLeafDoesNotInvokeAnyXsaveReader(uint maximumLeaf)
        => Assert.Empty(CpuIdService.ReadXSaveRows(maximumLeaf, (_, _) =>
            throw new InvalidOperationException("Unsupported leaf.")));

    [Theory]
    [InlineData(0u)]
    [InlineData(0x08000000u)]
    public void MissingXsaveCapabilityDoesNotQueryLeafD(uint leafOneEcx)
    {
        var calls = new List<(uint, int)>();
        var rows = CpuIdService.ReadXSaveRows(13, (leaf, sub) =>
        {
            calls.Add((leaf, sub));
            return new CpuIdResult(0, 0, leafOneEcx, 0);
        });
        Assert.Equal(new[] { (1u, 0) }, calls);
        Assert.Empty(rows);
    }

    [Fact]
    public void XsaveDeclarationDoesNotRequireOsxsaveToReadCapabilities()
    {
        var calls = new List<(uint, int)>();
        var rows = CpuIdService.ReadXSaveRows(13, (leaf, sub) =>
        {
            calls.Add((leaf, sub));
            return leaf == 1 ? new CpuIdResult(0, 0, 0x04000000, 0) : default;
        });
        Assert.Equal(new[] { (1u, 0), (13u, 0), (13u, 1) }, calls);
        Assert.Equal(2, rows.Count);
    }

    [Fact]
    public void SparseUserAndSupervisorBitmapsReadEachSupportedComponentOnce()
    {
        var calls = new List<(uint, int)>();
        var rows = CpuIdService.ReadXSaveRows(13, (leaf, sub) =>
        {
            calls.Add((leaf, sub));
            if (leaf == 1) return new CpuIdResult(0, 0, 0x04000000, 0);
            return sub switch
            {
                0 => new CpuIdResult(0x24, 576, 2688, 0x40000000),
                1 => new CpuIdResult(8, 2688, 0x100, 0),
                _ => new CpuIdResult((uint)sub * 64, 576, sub == 8 ? 1u : 0u, 0)
            };
        });
        Assert.Equal(new[] { (1u, 0), (13u, 0), (13u, 1), (13u, 2), (13u, 5), (13u, 8), (13u, 62) }, calls);
        Assert.Equal(6, rows.Count);
        Assert.Contains(rows, row => row.Key.Contains("0x0D/62"));
        var supervisor = Assert.Single(rows, row => row.Key.Contains("0x0D/8"));
        Assert.DoesNotContain("位移", supervisor.Value);
    }

    [Fact]
    public void ZeroSizeDoesNotStopLaterDeclaredComponents()
    {
        var rows = CpuIdService.ReadXSaveRows(13, (leaf, sub) => leaf == 1
            ? new CpuIdResult(0, 0, 0x04000000, 0)
            : sub switch
            {
                0 => new CpuIdResult(0x24, 0, 0, 0),
                5 => new CpuIdResult(64, 576, 0, 0),
                _ => default
            });
        Assert.DoesNotContain(rows, row => row.Key.Contains("0x0D/2"));
        Assert.Contains(rows, row => row.Key.Contains("0x0D/5"));
    }

    [Fact]
    public void AmbiguousBit63AndReservedSupervisorHighBitsStayRawWithoutExtraQueries()
    {
        var calls = new List<(uint, int)>();
        var rows = CpuIdService.ReadXSaveRows(13, (leaf, sub) =>
        {
            calls.Add((leaf, sub));
            return leaf == 1 ? new CpuIdResult(0, 0, 0x04000000, 0)
                : sub == 0 ? new CpuIdResult(0, 0, 0, 0x80000000)
                : new CpuIdResult(8, 0, 0, 0x80000001);
        });
        Assert.Equal(new[] { (1u, 0), (13u, 0), (13u, 1) }, calls);
        Assert.Equal(2, rows.Count);
        Assert.Contains("位 63 原始回報", rows[0].Value);
        Assert.Contains("0x80000001", rows[1].Value);
        Assert.Contains("未作支援判定", rows[1].Value);
        Assert.DoesNotContain("元件 32", rows[1].Value);
        Assert.DoesNotContain("元件 63", rows[1].Value);
    }

    [Fact]
    public void ComponentReportedByBothBitmapsIsOnlyReadOnce()
    {
        int components = 0;
        var rows = CpuIdService.ReadXSaveRows(13, (leaf, sub) =>
        {
            if (leaf == 1) return new CpuIdResult(0, 0, 0x04000000, 0);
            if (sub == 0) return new CpuIdResult(0x100, 0, 0, 0);
            if (sub == 1) return new CpuIdResult(8, 0, 0x100, 0);
            components++;
            return new CpuIdResult(128, 0, 1, 0);
        });
        Assert.Equal(1, components);
        Assert.Equal(3, rows.Count);
    }

    [Fact]
    public void ExistingThreeArgumentDecoderRetainsZeroHighWordSemantics()
        => Assert.Equal(CpuIdService.Decoder.DecodeXSaveExtras(15, 2688, 0x100).Value,
            CpuIdService.Decoder.DecodeXSaveExtras(15, 2688, 0x100, 0).Value);

    [Fact]
    public void CompactedSizeAndReservedHighWordTranslateWithoutChangingRawValues()
    {
        string text = CpuIdService.Decoder.DecodeXSaveExtras(8, 2688, 0x100, 0x80000001).Value;
        string english = EnglishStrings.TranslateProductText(text);
        Assert.Contains("Compacted format", english);
        Assert.Contains("reserved in this specification revision", english);
        Assert.Contains("2,688", english);
        Assert.Contains("0x80000001", english);
        Assert.DoesNotContain("壓縮格式", english);
        Assert.DoesNotContain("未作支援判定", english);
    }

    [Fact]
    public void ReadFailurePropagatesInsteadOfPublishingSuccessfulPartialRows()
    {
        var error = new InvalidOperationException("fixture");
        Assert.Same(error, Assert.Throws<InvalidOperationException>(() =>
            CpuIdService.ReadXSaveRows(13, (leaf, sub) => leaf == 1
                ? new CpuIdResult(0, 0, 0x04000000, 0) : sub == 0 ? default : throw error)));
    }
}

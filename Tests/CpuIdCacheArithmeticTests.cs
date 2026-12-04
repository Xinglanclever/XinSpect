using System.Globalization;
using Xunit;

namespace XinSpect.Tests;

public sealed class CpuIdCacheArithmeticTests
{
    [Fact]
    public void EcxMaximumRemainsTwoToThe32SetsInPublishedRow()
    {
        var row = CpuIdService.Decoder.DecodeCacheSubleaf(0x63, 0, uint.MaxValue, 0);
        Assert.NotNull(row);
        Assert.Equal("4294967296", row.Sets.Replace(CultureInfo.CurrentCulture.NumberFormat.NumberGroupSeparator, ""));
        Assert.Equal("4096 MB", row.Capacity);
    }

    [Fact]
    public void LegacyUintSetsProjectionRejectsUnrepresentableCountWithoutReturningTerminator()
        => Assert.Throws<OverflowException>(() => CpuIdService.Decoder.DecodeCacheRaw(0x63, 0, uint.MaxValue, 0));

    [Theory]
    [InlineData(0x7FFFFFFFu)]
    [InlineData(0x80000000u)]
    [InlineData(0xFFFFFFFEu)]
    public void LegacyLongCapacityThrowsInsteadOfReturningANegativeProduct(uint ecx)
    {
        var raw = CpuIdService.Decoder.DecodeCacheRaw(0x63, uint.MaxValue, ecx, 0);
        Assert.NotNull(raw);
        Assert.Throws<OverflowException>(() => raw.Value.CapacityBytes);
        Assert.Throws<OverflowException>(() => raw.Value.ToRow());
    }

    [Fact]
    public void DirectPublicRawGeometryCannotWrapAnOversizedProductIntoAPositiveCapacity()
    {
        var raw = new CpuIdService.Decoder.RawCache(3, 3, 1, uint.MaxValue, uint.MaxValue, 2, uint.MaxValue, 0);
        Assert.Throws<OverflowException>(() => raw.CapacityBytes);
    }
}

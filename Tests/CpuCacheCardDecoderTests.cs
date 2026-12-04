using System.IO;
using Xunit;

namespace XinSpect.Tests;

public sealed class CpuCacheCardDecoderTests
{
    [Theory]
    [InlineData(0x24u)] // Reserved type4, level1.
    [InlineData(0x7Fu)] // Reserved type31, level3.
    [InlineData(0x03u)] // Unified type3, reserved level0.
    public void InvalidRawDescriptorsNeverBecomeNormalCacheRows(uint eax)
    {
        Assert.Throws<InvalidDataException>(() => CpuIdService.Decoder.DecodeCacheSubleaf(eax, 63, 0, 0));
        Assert.Throws<InvalidDataException>(() => CpuIdService.Decoder.DecodeCacheRaw(eax, 63, 0, 0));
    }

    [Theory]
    [InlineData(0x21u, "L1 資料")]
    [InlineData(0x63u, "L3 統一")]
    [InlineData(0xE3u, "L7 統一")]
    public void ValidDeclaredTypesAndAllEncodedNonzeroLevelsRemainUsable(uint eax, string level)
    {
        var row = CpuIdService.Decoder.DecodeCacheSubleaf(eax, 63, 0, 0);
        Assert.NotNull(row);
        Assert.Equal(level, row.Level);
        Assert.Equal("64 B", row.Capacity);
    }

    [Fact]
    public void NullTypeStillTerminatesEvenWhenLevelAndOtherBitsAreSet()
    {
        Assert.Null(CpuIdService.Decoder.DecodeCacheSubleaf(0xFFFFFFE0, uint.MaxValue, uint.MaxValue, uint.MaxValue));
        Assert.Null(CpuIdService.Decoder.DecodeCacheRaw(0xFFFFFFE0, uint.MaxValue, uint.MaxValue, uint.MaxValue));
    }

    [Theory]
    [InlineData(4u, 3u)]
    [InlineData(3u, 0u)]
    public void ManualLegacyRowsCannotBypassGeometryValidity(uint type, uint level)
    {
        var raw = new CpuIdService.Decoder.RawCache(type, level, 1, 1, 1, 64, 1, 0);
        Assert.Throws<InvalidDataException>(() => raw.ToRow());
    }
}

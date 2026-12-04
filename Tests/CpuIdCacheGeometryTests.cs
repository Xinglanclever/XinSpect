using System.Globalization;
using Xunit;

namespace XinSpect.Tests;

public sealed class CpuIdCacheGeometryTests
{
    [Theory]
    [InlineData(0u, 0u, 1UL, "1")]
    [InlineData(0u, uint.MaxValue, 4294967296UL, "4294967296")]
    [InlineData(uint.MaxValue, uint.MaxValue, 4294967296UL, "18446744073709551616")]
    [InlineData(uint.MaxValue, 0x7FFFFFFEu, 2147483647UL, "9223372032559808512")]
    [InlineData(uint.MaxValue, 0x7FFFFFFFu, 2147483648UL, "9223372036854775808")]
    [InlineData(uint.MaxValue, 0x80000000u, 2147483649UL, "9223372041149743104")]
    public void GeometryMatchesLiteralSetCountsAndExactProducts(uint ebx, uint ecx, ulong sets, string capacity)
    {
        var decoded = CpuIdService.Decoder.DecodeCacheGeometry(0x63, ebx, ecx, 0);
        Assert.NotNull(decoded);
        Assert.Equal(sets, decoded.Value.Sets);
        Assert.Equal(UInt128.Parse(capacity, CultureInfo.InvariantCulture), decoded.Value.CapacityBytes);
    }

    [Fact]
    public void FullArchitecturalProductStillPublishesNonzeroCapacityAndAllSets()
    {
        var row = CpuIdService.Decoder.DecodeCacheSubleaf(0x63, uint.MaxValue, uint.MaxValue, 2);
        Assert.NotNull(row);
        Assert.Equal("17592186044416 MB", row.Capacity);
        Assert.Equal("4294967296", row.Sets.Replace(CultureInfo.CurrentCulture.NumberFormat.NumberGroupSeparator, ""));
        Assert.Equal("含括", row.Inclusive);
    }

    [Fact]
    public void LegacyPositionalApiAndNormalGeometryRemainUsable()
    {
        var raw = new CpuIdService.Decoder.RawCache(3, 3, 64, 16, 1, 64, 8192, 2);
        var (type, level, shared, ways, partitions, line, sets, edx) = raw;
        Assert.Equal((3u, 3u, 64u, 16u, 1u, 64u, 8192u, 2u), (type, level, shared, ways, partitions, line, sets, edx));
        Assert.Equal(8388608L, raw.CapacityBytes);
        Assert.Equal("8 MB", raw.ToRow().Capacity);
        Assert.Equal("最多 64 執行緒", raw.ToRow().Shared);
    }

    [Fact]
    public void SummaryCollectorAcceptsTwoToThe32SetsWhenItsCapacityFitsLong()
    {
        var calls = new List<uint>();
        var rows = AdvancedSupplementFactsService.ReadCacheSharing(sub =>
        {
            calls.Add(sub);
            return sub == 0 ? new CpuIdResult(0x63, 63, uint.MaxValue, 2) : default;
        });
        Assert.Equal(new[] { 0u, 1u }, calls);
        var row = Assert.Single(rows);
        Assert.Equal(274877906944L, row.CapacityBytes);
        Assert.True(row.Inclusive);
    }

    [Theory]
    [InlineData(0x7FFFFFFFu)]
    [InlineData(uint.MaxValue)]
    public void SummaryCollectorFailureDoesNotPublishOverflowAsPositiveOrEmptySuccess(uint ecx)
    {
        var fact = AdvancedSupplementFactsService.CacheShareFact(DateTimeOffset.UnixEpoch,
            () => AdvancedSupplementFactsService.ReadCacheSharing(_ => new CpuIdResult(0x63, uint.MaxValue, ecx, 0)));
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("讀取或列舉失敗", fact.UnavailableReason);
    }

    [Fact]
    public void LatencyCollectorAcceptsWideSetsWithoutNarrowingThemToZero()
    {
        var rows = LatencyCurveService.ReadClaimedCaches(sub => sub == 0 ? new CpuIdResult(0x63, 63, uint.MaxValue, 0) : default);
        Assert.Equal(("L3 統一", 274877906944L), Assert.Single(rows));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LatencyCollectorDiscardsPartialClaimsOnOverflowOrReadFailure(bool nativeFailure)
    {
        var rows = LatencyCurveService.ReadClaimedCaches(sub => sub switch
        {
            0 => new CpuIdResult(0x21, (7u << 22) | 63, 63, 0),
            _ when nativeFailure => throw new InvalidOperationException("private-cache-marker"),
            _ => new CpuIdResult(0x63, uint.MaxValue, uint.MaxValue, 0),
        });
        Assert.Empty(rows);
    }

    [Fact]
    public void TerminatorDoesNotDecodeEvenWhenOtherRegistersContainOverflowValues()
    {
        Assert.Null(CpuIdService.Decoder.DecodeCacheGeometry(0, uint.MaxValue, uint.MaxValue, uint.MaxValue));
        Assert.Null(CpuIdService.Decoder.DecodeCacheRaw(0, uint.MaxValue, uint.MaxValue, uint.MaxValue));
        Assert.Null(CpuIdService.Decoder.DecodeCacheSubleaf(0, uint.MaxValue, uint.MaxValue, uint.MaxValue));
        int summaryReads = 0, latencyReads = 0;
        Assert.Empty(AdvancedSupplementFactsService.ReadCacheSharing(_ => { summaryReads++; return default; }));
        Assert.Empty(LatencyCurveService.ReadClaimedCaches(_ => { latencyReads++; return default; }));
        Assert.Equal(1, summaryReads);
        Assert.Equal(1, latencyReads);
    }

    [Fact]
    public void ArithmeticMigrationKeepsExisting64SubleafConsumerBudgets()
    {
        int summaryReads = 0, latencyReads = 0;
        var summary = AdvancedSupplementFactsService.ReadCacheSharing(_ => { summaryReads++; return new CpuIdResult(0x63, 0, 0, 0); });
        var latency = LatencyCurveService.ReadClaimedCaches(_ => { latencyReads++; return new CpuIdResult(0x63, 0, 0, 0); });
        Assert.Equal(64, summaryReads);
        Assert.Equal(64, latencyReads);
        Assert.Equal(64, summary.Count);
        Assert.Equal(64, latency.Count);
    }
}

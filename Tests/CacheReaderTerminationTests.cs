using System.IO;
using Xunit;

namespace XinSpect.Tests;

public sealed class CacheReaderTerminationTests
{
    [Fact]
    public void SummaryReaderRejectsAnUnterminatedPrefixWithoutReadingSubleaf64()
    {
        int calls = 0;
        Assert.Throws<InvalidDataException>(() => AdvancedSupplementFactsService.ReadCacheSharing(sub =>
        {
            Assert.True(sub < 64);
            calls++;
            return new(0x63, 63, 1023, 0);
        }));
        Assert.Equal(64, calls);
    }

    [Fact]
    public void SummaryPublicationCannotTurnNativeBudgetExhaustionIntoReportedSuccess()
    {
        var fact = AdvancedSupplementFactsService.CacheShareFact(DateTimeOffset.UnixEpoch,
            () => AdvancedSupplementFactsService.ReadCacheSharing(_ => new(0x63, 63, 1023, 0)));
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
    }

    [Fact]
    public void LatencyReaderDiscardsTheUnterminatedPrefixWithinItsReadBudget()
    {
        int calls = 0;
        var claims = LatencyCurveService.ReadClaimedCaches(sub =>
        {
            Assert.True(sub < 64);
            calls++;
            return new(0x63, 63, 1023, 0);
        });
        Assert.Equal(64, calls);
        Assert.Empty(claims);
    }

    [Theory]
    [InlineData(0x64u)]
    [InlineData(0x03u)]
    public void SummaryReaderRejectsUnrecognizedTypeOrLevelAfterAValidRow(uint eax)
    {
        int calls = 0;
        Assert.Throws<InvalidDataException>(() => AdvancedSupplementFactsService.ReadCacheSharing(sub =>
        {
            calls++;
            return sub == 0 ? new(0x63, 63, 1023, 0) : sub == 1 ? new(eax, 63, 1023, 0) : default;
        }));
        Assert.Equal(2, calls);
    }

    [Theory]
    [InlineData(0x64u)]
    [InlineData(0x03u)]
    public void LatencyReaderDoesNotKeepPartialClaimsWhenGeometryIsUnrecognized(uint eax)
    {
        int calls = 0;
        var claims = LatencyCurveService.ReadClaimedCaches(sub =>
        {
            calls++;
            return sub == 0 ? new(0x63, 63, 1023, 0) : sub == 1 ? new(eax, 63, 1023, 0) : default;
        });
        Assert.Equal(2, calls);
        Assert.Empty(claims);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(63u)]
    public void TerminatorWithinBudgetRetainsExactlyTheObservedValidRows(uint terminator)
    {
        int summaryCalls = 0, latencyCalls = 0;
        CpuIdResult Read(uint sub) => sub == terminator
            ? new(0, uint.MaxValue, uint.MaxValue, uint.MaxValue) : new(0x63, 63, 1023, 0);
        var summary = AdvancedSupplementFactsService.ReadCacheSharing(sub => { summaryCalls++; return Read(sub); });
        var latency = LatencyCurveService.ReadClaimedCaches(sub => { latencyCalls++; return Read(sub); });
        Assert.Equal((int)terminator + 1, summaryCalls);
        Assert.Equal((int)terminator + 1, latencyCalls);
        Assert.Equal((int)terminator, summary.Count);
        Assert.Equal((int)terminator, latency.Count);
        Assert.All(summary, row => Assert.Equal(65536L, row.CapacityBytes));
        Assert.All(latency, row => Assert.Equal(("L3 統一", 65536L), row));
    }
}

using Xunit;

namespace XinSpect.Tests;

public sealed class LatencyCacheLeafGuardTests
{
    [Theory]
    [InlineData(0u)]
    [InlineData(3u)]
    public void Leaf4IsNotReadWhenItExceedsMaximumBasicLeaf(uint maxBasicLeaf)
        => Assert.Empty(LatencyCurveService.ReadClaimedCaches(maxBasicLeaf,
            _ => throw new InvalidOperationException("Unsupported leaf4 request")));

    [Theory]
    [InlineData(4u)]
    [InlineData(0x16u)]
    public void SupportedLeafRetainsTheExactClaimAndStopsAtItsTerminator(uint maxBasicLeaf)
    {
        var calls = new List<uint>();
        var claims = LatencyCurveService.ReadClaimedCaches(maxBasicLeaf, sub =>
        {
            calls.Add(sub);
            return sub == 0 ? new(0x63, 63, 1023, 0) : default;
        });
        Assert.Equal(new uint[] { 0, 1 }, calls);
        Assert.Equal(("L3 統一", 65536L), Assert.Single(claims));
    }
}

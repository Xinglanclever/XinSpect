using Xunit;

namespace XinSpect.Tests;

public class MemBandwidthLadderBoundaryTests
{
    [Theory]
    [InlineData(1_073_741_825)]
    [InlineData(int.MaxValue)]
    public void ExtremePositiveCountsReturnFiniteOrderedLadders(int logicalCount)
    {
        var threads = MemBandwidthMath.ThreadLadder(logicalCount);
        var load = MemBandwidthMath.LoadLadder(logicalCount);
        Assert.InRange(threads.Length, 1, 32);
        Assert.InRange(load.Length, 1, 33);
        Assert.Equal(logicalCount, threads[^1]);
        Assert.Equal(logicalCount - 1, load[^1]);
        Assert.Equal(threads.Distinct().OrderBy(x => x), threads);
        Assert.Equal(load.Distinct().OrderBy(x => x), load);
        Assert.All(threads, n => Assert.InRange(n, 1, logicalCount));
        Assert.All(load, n => Assert.InRange(n, 0, logicalCount - 1));
        Assert.Contains(1 << 30, threads);
    }

    [Theory]
    [InlineData(int.MinValue)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void NonpositiveCountsKeepTheExistingSingleThreadAndIdleOnlyFallback(int logicalCount)
    {
        Assert.Equal(new[] { 1 }, MemBandwidthMath.ThreadLadder(logicalCount));
        Assert.Equal(new[] { 0 }, MemBandwidthMath.LoadLadder(logicalCount));
    }
}

using Xunit;

namespace XinSpect.Tests;

public class MemBandwidthScaleEvidenceTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RepeatedThreadLevelsCannotEstablishAUniquePlateau(bool reverse)
    {
        var points = new (int Threads, double Gbps)[] { (1, 10), (1, 10.1), (2, 10.2) };
        if (reverse) Array.Reverse(points);
        Assert.Equal(0, MemBandwidthMath.SaturationThreads(points));
        var analysis = MemBandwidthMath.BuildThreadScaleAnalysis(points, [], [], []);
        Assert.Equal(3, analysis.Read.Count);
        Assert.DoesNotContain(analysis.Read, p => p.IsSaturation);
        Assert.Contains("未確認飽和點", analysis.SaturationText);
    }

    [Fact]
    public void AnInvalidRawPointCannotReceiveTheValidReadPlateauMarker()
    {
        var analysis = MemBandwidthMath.BuildThreadScaleAnalysis([(1, 10), (1, double.NaN), (2, 10.1)], [], [], []);
        Assert.Equal(3, analysis.Read.Count);
        var marked = Assert.Single(analysis.Read.Where(p => p.IsSaturation));
        Assert.Equal(1, marked.Threads);
        Assert.Equal(10, marked.Gbps);
        Assert.False(analysis.Read.Single(p => double.IsNaN(p.Gbps)).IsSaturation);
    }
}

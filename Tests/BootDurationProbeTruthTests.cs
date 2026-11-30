using System.IO;
using System.Security;
using Xunit;

namespace XinSpect.Tests;

// Existing public API only: compiles and runs with literal old BootTimingFactsService source.
// These checks establish probe failure classification; they do not prove the native positional-reader defect.
public class BootDurationProbeTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("unauthorized", FactAvailability.InsufficientPrivilege)]
    [InlineData("security", FactAvailability.InsufficientPrivilege)]
    [InlineData("io", FactAvailability.ReadError)]
    [InlineData("timeout", FactAvailability.ReadError)]
    public void ProbeFailuresPreservePermissionVersusReadError(string kind, FactAvailability expected)
    {
        Exception failure = kind switch
        {
            "unauthorized" => new UnauthorizedAccessException("denied"),
            "security" => new SecurityException("denied"),
            "io" => new IOException("event log read failed"),
            "timeout" => new TimeoutException("event log wait expired"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        var fact = BootTimingFactsService.Collect(At, bootEventProbe: () => throw failure, lastBootProbe: () => null)
            .Single(row => row.Key == "boot.duration_ms");

        Assert.Equal(expected, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Equal("", fact.Value);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
    }

    [Fact]
    public void MissingEventRemainsNotSupportedWithoutAZeroDuration()
    {
        var fact = BootTimingFactsService.Collect(At, bootEventProbe: () => null, lastBootProbe: () => null)
            .Single(row => row.Key == "boot.duration_ms");

        Assert.Equal(FactAvailability.NotSupported, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Equal("", fact.Value);
        Assert.Contains("沒有開機事件", fact.UnavailableReason);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(uint.MaxValue)]
    public void GenuineUInt32BoundaryDurationsRemainPresent(uint milliseconds)
    {
        var fact = BootTimingFactsService.Collect(At, bootEventProbe: () => milliseconds, lastBootProbe: () => null)
            .Single(row => row.Key == "boot.duration_ms");

        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal((double)milliseconds, fact.NumericValue);
        Assert.Null(fact.UnavailableReason);
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security;
using Xunit;

namespace XinSpect.Tests;

// Existing public seams only: these regressions compile against the original source.
public class DeepBenchProbeTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    [InlineData(6)] [InlineData(7)] [InlineData(8)] [InlineData(9)]
    public void NoProvider_IsUnsupportedWithoutAnInventedMeasurement(int family)
        => CheckUnavailable(Default(family), FactAvailability.NotSupported);

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    [InlineData(5)] [InlineData(6)] [InlineData(7)] [InlineData(8)] [InlineData(9)]
    public void ProvidedProbeWithoutSample_IsUnknown(int family)
        => CheckUnavailable(Provided(family, () => null), FactAvailability.Unknown);

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    [InlineData(5)] [InlineData(6)] [InlineData(7)] [InlineData(8)] [InlineData(9)]
    public void ProbeExceptions_PreserveFailureClassWithoutPublishingZero(int family)
    {
        CheckUnavailable(Provided(family, () => throw new IOException("synthetic failure")), FactAvailability.ReadError);
        CheckUnavailable(Provided(family, () => throw new UnauthorizedAccessException()), FactAvailability.InsufficientPrivilege);
        CheckUnavailable(Provided(family, () => throw new SecurityException()), FactAvailability.InsufficientPrivilege);
    }

    [Theory]
    [InlineData(double.NaN)] [InlineData(double.PositiveInfinity)] [InlineData(double.NegativeInfinity)]
    public void NonfiniteMeasurements_AreRejectedAcrossAllNumericMeasurementSeams(double value)
    {
        HardwareFact[] facts =
        [
            DeepBenchMethodology2FactsService.PingFact(At, () => ("fixture", value, 0)),
            DeepBenchMethodology2FactsService.PingFact(At, () => ("fixture", 0, value)),
            DeepBenchMethodology2FactsService.BenchDriftFact(At, () => (value, 2)),
            DeepBenchMethodology2FactsService.GpuFp16Fact(At, () => (value, 0, true)),
            DeepBenchMethodology2FactsService.GpuFp16Fact(At, () => (0, value, true)),
            DeepBenchMethodology2FactsService.FanZonesFact(At, () => [("fan", value)]),
            DeepBenchMethodology2FactsService.UsbThroughputFact(At, () => (value, 0, true)),
            DeepBenchMethodology2FactsService.UsbThroughputFact(At, () => (0, value, true)),
            DeepBenchMethodology2FactsService.BootAllPhasesFact(At, () => [("phase", value)]),
        ];
        foreach (var fact in facts) CheckUnavailable(fact, FactAvailability.ReadError);
    }

    [Fact]
    public void InvalidCountsLabelsAndBaselineDate_AreRejected()
    {
        HardwareFact[] facts =
        [
            DeepBenchMethodology2FactsService.PingFact(At, () => (" ", 1, 0)),
            DeepBenchMethodology2FactsService.PingFact(At, () => ("fixture", -1, 0)),
            DeepBenchMethodology2FactsService.BenchDriftFact(At, () => (0, 0)),
            DeepBenchMethodology2FactsService.BenchDriftFact(At, () => (0, 1)),
            DeepBenchMethodology2FactsService.GpuFp16Fact(At, () => (-1, 1, true)),
            DeepBenchMethodology2FactsService.FanZonesFact(At, () => [(" ", 0)]),
            DeepBenchMethodology2FactsService.UsbThroughputFact(At, () => (0, -1, true)),
            DeepBenchMethodology2FactsService.BootAllPhasesFact(At, () => [("phase", -1)]),
            DeepBenchMethodology2FactsService.BootAllPhasesFact(At, () => [("p", 1), ("p", 2)]),
            DeepBenchMethodology2FactsService.BootAllPhasesFact(At, () => [("a", double.MaxValue), ("b", double.MaxValue)]),
            DeepBenchMethodology2FactsService.SurfaceFact(At, () => (0, -1, 0)),
            DeepBenchMethodology2FactsService.ShareFact(At, () => (-1, 0)),
            DeepBenchMethodology2FactsService.ShareFact(At, () => (1, 2)),
            DeepBenchMethodology2FactsService.BaselineFact(At, () => (-1, "2026-12-01")),
            DeepBenchMethodology2FactsService.BaselineFact(At, () => (1, "2026-02-30")),
            DeepBenchMethodology2FactsService.BaselineFact(At, () => (1, "")),
            DeepBenchMethodology2FactsService.GradeFact(At, () => (0, 0, -1, "B")),
            DeepBenchMethodology2FactsService.GradeFact(At, () => (0, 0, 0, "—")),
        ];
        foreach (var fact in facts) CheckUnavailable(fact, FactAvailability.ReadError);
    }

    [Fact]
    public void EmptyCollections_AreMissingEvidence_NotMissingHardware()
    {
        CheckUnavailable(DeepBenchMethodology2FactsService.FanZonesFact(At, () => []), FactAvailability.Unknown);
        CheckUnavailable(DeepBenchMethodology2FactsService.BootAllPhasesFact(At, () => []), FactAvailability.Unknown);
    }

    [Fact]
    public void ValidZeroAndSignedDrift_ArePreserved()
    {
        HardwareFact[] zeroFacts =
        [
            DeepBenchMethodology2FactsService.PingFact(At, () => ("fixture", 0, 0)),
            DeepBenchMethodology2FactsService.BenchDriftFact(At, () => (0, 2)),
            DeepBenchMethodology2FactsService.GpuFp16Fact(At, () => (0, 0, true)),
            DeepBenchMethodology2FactsService.FanZonesFact(At, () => [("fan", 0)]),
            DeepBenchMethodology2FactsService.UsbThroughputFact(At, () => (0, 0, true)),
            DeepBenchMethodology2FactsService.BootAllPhasesFact(At, () => [("phase", 0)]),
            DeepBenchMethodology2FactsService.SurfaceFact(At, () => (0, 0, 0)),
            DeepBenchMethodology2FactsService.ShareFact(At, () => (0, 0)),
            DeepBenchMethodology2FactsService.BaselineFact(At, () => (0, "2026-12-01")),
            DeepBenchMethodology2FactsService.GradeFact(At, () => (0, 0, 0, "B")),
        ];
        foreach (var fact in zeroFacts)
        {
            Assert.Equal(FactAvailability.Present, fact.Availability);
            Assert.Equal(0, fact.NumericValue);
        }
        var signed = DeepBenchMethodology2FactsService.BenchDriftFact(At, () => (-2.5, 3));
        Assert.Equal(FactAvailability.Present, signed.Availability);
        Assert.Equal(-2.5, signed.NumericValue);
    }

    [Fact]
    public void ExplicitUnsupportedGpuAndDeniedUsbConsent_KeepTheirMeaning()
    {
        CheckUnavailable(DeepBenchMethodology2FactsService.GpuFp16Fact(At, () => (0, 0, false)), FactAvailability.NotSupported);
        CheckUnavailable(DeepBenchMethodology2FactsService.UsbThroughputFact(At, () => (0, 0, false)), FactAvailability.NotApplicable);
    }

    [Fact]
    public void BootUsesReportedTrustAndDoesNotClaimCompleteFirmwareCoverage()
    {
        var fact = DeepBenchMethodology2FactsService.BootAllPhasesFact(At, () => [("main", 12000), ("post", 3000)]);
        Assert.Equal(15000, fact.NumericValue);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.DoesNotContain("Event 100 之外的完整階段", fact.Value);
    }

    private static HardwareFact Default(int family) => family switch
    {
        0 => DeepBenchMethodology2FactsService.PingFact(At),
        1 => DeepBenchMethodology2FactsService.BenchDriftFact(At),
        2 => DeepBenchMethodology2FactsService.GpuFp16Fact(At),
        3 => DeepBenchMethodology2FactsService.FanZonesFact(At),
        4 => DeepBenchMethodology2FactsService.UsbThroughputFact(At),
        6 => DeepBenchMethodology2FactsService.SurfaceFact(At),
        7 => DeepBenchMethodology2FactsService.ShareFact(At),
        8 => DeepBenchMethodology2FactsService.BaselineFact(At),
        9 => DeepBenchMethodology2FactsService.GradeFact(At),
        _ => throw new ArgumentOutOfRangeException(nameof(family)),
    };

    private static HardwareFact Provided(int family, Func<object?> outcome) => family switch
    {
        0 => DeepBenchMethodology2FactsService.PingFact(At, () => ((string, double, double)?)outcome()),
        1 => DeepBenchMethodology2FactsService.BenchDriftFact(At, () => ((double, int)?)outcome()),
        2 => DeepBenchMethodology2FactsService.GpuFp16Fact(At, () => ((double, double, bool)?)outcome()),
        3 => DeepBenchMethodology2FactsService.FanZonesFact(At, () => (IReadOnlyList<(string, double)>?)outcome()),
        4 => DeepBenchMethodology2FactsService.UsbThroughputFact(At, () => ((double, double, bool)?)outcome()),
        5 => DeepBenchMethodology2FactsService.BootAllPhasesFact(At, () => (IReadOnlyList<(string, double)>?)outcome()),
        6 => DeepBenchMethodology2FactsService.SurfaceFact(At, () => ((int, int, int)?)outcome()),
        7 => DeepBenchMethodology2FactsService.ShareFact(At, () => ((int, int)?)outcome()),
        8 => DeepBenchMethodology2FactsService.BaselineFact(At, () => ((int, string)?)outcome()),
        9 => DeepBenchMethodology2FactsService.GradeFact(At, () => ((int, int, int, string)?)outcome()),
        _ => throw new ArgumentOutOfRangeException(nameof(family)),
    };

    private static void CheckUnavailable(HardwareFact fact, FactAvailability expected)
    {
        Assert.Equal(expected, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
    }
}

// New parser checks are separated so literal-old-source negative runs can exclude this class.
public class DeepBenchBootEventParserTests
{
    private static IReadOnlyList<(string Phase, double Ms)> Parse(string xml)
    {
        var method = typeof(DeepBenchMethodology2FactsService).GetMethod("ParseBootEventXml", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);
        try { return (IReadOnlyList<(string, double)>)method.Invoke(null, [xml])!; }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        { throw exception.InnerException; }
    }

    private static string Event(string fields, string provider = "Microsoft-Windows-Diagnostics-Performance", int id = 100)
        => $"<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><Provider Name='{provider}'/><EventID>{id}</EventID></System><EventData>{fields}</EventData></Event>";

    [Fact]
    public void NamesDeterminePhases_RegardlessOfOrder_AndTotalIsNotSummedTwice()
    {
        var rows = Parse(Event("<Data Name='BootPostBootTime'>3000</Data><Data Name='BootTime'>15000</Data><Data Name='MainPathBootTime'>12000</Data>"));
        Assert.Equal(2, rows.Count);
        Assert.Equal(15000, rows.Sum(row => row.Ms));
        Assert.Equal(12000, rows[0].Ms);
        Assert.Equal(3000, rows[1].Ms);
    }

    [Theory]
    [InlineData("<Data Name='BootTime'>0</Data>")]
    [InlineData("<Data Name='BootTime'>4</Data><Data Name='MainPathBootTime'>2</Data><Data Name='BootPostBootTime'>3</Data>")]
    [InlineData("<Data Name='BootTime'>5</Data><Data Name='MainPathBootTime'>2</Data><Data Name='BootPostBootTime'>-3</Data>")]
    [InlineData("<Data Name='BootTime'>5</Data><Data Name='MainPathBootTime'>2</Data><Data Name='BootPostBootTime'>NaN</Data>")]
    [InlineData("<Data Name='BootTime'>5</Data><Data Name='MainPathBootTime'>2</Data><Data Name='BootPostBootTime'>3</Data><Data Name='BootTime'>5</Data>")]
    public void MissingMalformedDuplicateOrInconsistentFields_AreReadErrors(string fields)
    {
        var at = DateTimeOffset.UnixEpoch;
        var fact = DeepBenchMethodology2FactsService.BootAllPhasesFact(at, () => Parse(Event(fields)));
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
    }

    [Fact]
    public void ProviderAndEventId_AreVerifiedAndRealZeroIsKept()
    {
        const string fields = "<Data Name='BootTime'>0</Data><Data Name='MainPathBootTime'>0</Data><Data Name='BootPostBootTime'>0</Data>";
        Assert.Equal(0, Parse(Event(fields)).Sum(row => row.Ms));
        Assert.Throws<InvalidDataException>(() => Parse(Event(fields, "Other")));
        Assert.Throws<InvalidDataException>(() => Parse(Event(fields, id: 101)));
    }
}

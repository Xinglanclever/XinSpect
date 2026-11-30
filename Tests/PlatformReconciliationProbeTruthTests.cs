using System;
using System.Collections.Generic;
using System.IO;
using Xunit;
using P = XinSpect.PlatformReconciliationFactsService;

namespace XinSpect.Tests;

public class PlatformReconciliationProbeTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("eff")]
    [InlineData("mrc")]
    [InlineData("lat")]
    [InlineData("tlb")]
    [InlineData("sym")]
    [InlineData("volt")]
    public void MissingProviderIsUnsupportedAndCarriesNoSuccessfulZero(string kind)
    {
        HardwareFact fact = kind switch
        {
            "eff" => P.EffCurveFact(At), "mrc" => P.MrcFact(At),
            "lat" => P.MemLatFact(At), "tlb" => P.TlbFact(At),
            "sym" => P.CoreSymFact(At), _ => P.VoltFact(At),
        };
        AssertUnavailable(fact, FactAvailability.NotSupported);
        Assert.Contains("本版未接入", fact.UnavailableReason);
    }

    [Theory]
    [InlineData("turbo")]
    [InlineData("eff")]
    [InlineData("mrc")]
    [InlineData("lat")]
    [InlineData("tlb")]
    [InlineData("sym")]
    [InlineData("volt")]
    [InlineData("step")]
    [InlineData("aff")]
    [InlineData("numa")]
    public void SuppliedProviderWithoutSampleRemainsUnknown(string kind)
        => AssertUnavailable(ProbeWithoutSample(kind), FactAvailability.Unknown);

    [Theory]
    [InlineData("turbo")]
    [InlineData("eff")]
    [InlineData("mrc")]
    [InlineData("lat")]
    [InlineData("tlb")]
    [InlineData("sym")]
    [InlineData("volt")]
    [InlineData("step")]
    [InlineData("aff")]
    [InlineData("numa")]
    public void ProbeFailurePreservesEvidenceClassAndDoesNotExposePrivateMessage(string kind)
    {
        foreach (var (error, expected) in new (Exception, FactAvailability)[]
        {
            (new IOException("private-fixture-path"), FactAvailability.ReadError),
            (new UnauthorizedAccessException("private-fixture-path"), FactAvailability.InsufficientPrivilege),
            (new NotSupportedException("private-fixture-path"), FactAvailability.NotSupported),
        })
        {
            HardwareFact fact = ProbeWithoutSample(kind, error);
            AssertUnavailable(fact, expected);
            Assert.DoesNotContain("private-fixture-path", fact.UnavailableReason);
        }
    }

    [Fact]
    public void MrcCompleteEmptyInventoryIsARealZeroAndNotMissingProvider()
    {
        var empty = P.MrcFact(At, () => new(0, 0, 0));
        Assert.Equal(FactAvailability.Present, empty.Availability);
        Assert.Equal(0d, empty.NumericValue);
        Assert.Contains("位元組 0", empty.Value);
        AssertUnavailable(P.MrcFact(At), FactAvailability.NotSupported);
        AssertUnavailable(P.MrcFact(At, () => null), FactAvailability.Unknown);
    }

    [Theory]
    [InlineData(-1, 0, 0L)]
    [InlineData(1, -1, 0L)]
    [InlineData(1, 2, 4096L)]
    [InlineData(1, 1, -1L)]
    [InlineData(0, 0, 4096L)]
    public void MrcRejectsContradictoryInventory(int files, int hashes, long bytes)
        => AssertUnavailable(P.MrcFact(At, () => new(files, hashes, bytes)), FactAvailability.ReadError);

    [Theory]
    [InlineData("turbo")]
    [InlineData("eff")]
    [InlineData("lat")]
    [InlineData("tlb")]
    [InlineData("sym")]
    [InlineData("volt")]
    [InlineData("step")]
    [InlineData("aff")]
    [InlineData("numa")]
    public void InvalidOrIncompletePayloadNeverPublishesPresent(string kind)
    {
        HardwareFact[] facts = kind switch
        {
            "turbo" => [P.TurboFact(At, () => new(0, 0, false, true)), P.TurboFact(At, () => new(9, 42, false, true)), P.TurboFact(At, () => new(1, 256, false, true)), P.TurboFact(At, () => new(1, 42, false, false))],
            "eff" => [P.EffCurveFact(At, () => [new(double.NaN, 50), new(4000, 90)]), P.EffCurveFact(At, () => [new(3000, double.PositiveInfinity), new(4000, 90)]), P.EffCurveFact(At, () => [new(0, 50), new(4000, 90)]), P.EffCurveFact(At, () => [new(3000, -1), new(4000, 90)])],
            "lat" => [P.MemLatFact(At, () => [new("RAM", double.NaN)]), P.MemLatFact(At, () => [new("RAM", 0)]), P.MemLatFact(At, () => [new(" ", 80)])],
            "tlb" => [P.TlbFact(At, () => [new(0, false, 12)]), P.TlbFact(At, () => [new(4096, false, double.PositiveInfinity)]), P.TlbFact(At, () => [new(4096, false, -1)])],
            "sym" => [P.CoreSymFact(At, () => new(0, 3500, 4200, 20)), P.CoreSymFact(At, () => new(8, 4200, 3500, 20)), P.CoreSymFact(At, () => new(8, 3500, 4200, double.NaN)), P.CoreSymFact(At, () => new(8, 3500, 4200, -1))],
            "volt" => [P.VoltFact(At, () => new(double.PositiveInfinity, null, null, true)), P.VoltFact(At, () => new(null, double.NaN, null, true)), P.VoltFact(At, () => new(null, null, -1, true)), P.VoltFact(At, () => new(1.05, null, null, false))],
            "step" => [P.SteppingFact(At, () => (-1, 0x55, 4)), P.SteppingFact(At, () => (6, 0x155, 4)), P.SteppingFact(At, () => (6, 0x55, 16))],
            "aff" => [P.AffinityFact(At, () => new(10, 2, 3, 4)), P.AffinityFact(At, () => new(10, -1, 3, 8)), P.AffinityFact(At, () => new(int.MaxValue, int.MaxValue, int.MaxValue, 1))],
            _ => [P.NumaProcFact(At, () => new(0, 10, 0, false)), P.NumaProcFact(At, () => new(2, 10, 11, false)), P.NumaProcFact(At, () => new(1, 10, 1, true)), P.NumaProcFact(At, () => new(2, 10, 0, true)), P.NumaProcFact(At, () => new(1, 10, 0, false))],
        };
        foreach (var fact in facts) AssertUnavailable(fact, FactAvailability.ReadError);
    }

    [Fact]
    public void EmptyAndSinglePointMeasurementsRemainUnknown()
    {
        AssertUnavailable(P.EffCurveFact(At, () => []), FactAvailability.Unknown);
        AssertUnavailable(P.EffCurveFact(At, () => [new(3000, 50)]), FactAvailability.Unknown);
        AssertUnavailable(P.MemLatFact(At, () => []), FactAvailability.Unknown);
        AssertUnavailable(P.TlbFact(At, () => []), FactAvailability.Unknown);
        AssertUnavailable(P.VoltFact(At, () => new(null, null, null, true)), FactAvailability.Unknown);
    }

    [Fact]
    public void LegitimateSamplesAndZerosArePreserved()
    {
        HardwareFact[] facts =
        [
            P.TurboFact(At, () => new(3, 42, true, true)),
            P.EffCurveFact(At, () => [new(3000, 0), new(4000, 90)]),
            P.MrcFact(At, () => new(2, 1, 4096)),
            P.MemLatFact(At, () => [new("L1", 1.2), new("RAM", 80)]),
            P.TlbFact(At, () => [new(4096, false, 12.5)]),
            P.CoreSymFact(At, () => new(8, 3500, 3500, 0)),
            P.VoltFact(At, () => new(0, 1.1, null, true)),
            P.SteppingFact(At, () => (6, 0x55, 4)),
            P.AffinityFact(At, () => new(10, 0, 3, 7)),
            P.NumaProcFact(At, () => new(2, 10, 0, false)),
        ];
        Assert.All(facts, f => Assert.Equal(FactAvailability.Present, f.Availability));
        Assert.Equal(2d, facts[2].NumericValue);
        Assert.Equal(0d, facts[5].NumericValue);
        Assert.Equal(0d, facts[6].NumericValue);
        Assert.Equal(0d, facts[8].NumericValue);
        Assert.Equal(0d, facts[9].NumericValue);
        Assert.Contains("功耗 0", facts[1].Value);
        Assert.Contains("不是記憶體規格", facts[3].Value);
        Assert.DoesNotContain("AVX offset", facts[0].Name);
    }

    [Fact]
    public void NumaNotApplicableRequiresConsistentSingleNodeEvidenceAndHasNoDistributionCount()
    {
        var fact = P.NumaProcFact(At, () => new(1, 10, 0, true));
        Assert.Equal(FactAvailability.NotApplicable, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("未驗證不代表可用", fact.UnavailableReason);
    }

    [Fact]
    public void ProductionPublicationRetainsKeysAndDoesNotTurnMissingCollectorsIntoSuccessfulFacts()
    {
        var service = new EvidenceLabService();
        service.LoadPlatformReconciliation();
        var facts = service.PlatformReconciliationFacts;
        Assert.Equal(10, facts.Count);
        foreach (string key in new[] { P.EffCurveKey, P.MrcKey, P.MemLatKey, P.TlbKey, P.CoreSymKey, P.VoltKey })
            AssertUnavailable(Assert.Single(facts, f => f.Key == key), FactAvailability.NotSupported);
        var numa = Assert.Single(facts, f => f.Key == P.NumaProcKey);
        Assert.NotEqual(FactAvailability.Present, numa.Availability);
        Assert.Null(numa.NumericValue);
    }

    private static HardwareFact ProbeWithoutSample(string kind, Exception? error = null)
    {
        T? Missing<T>() where T : class => error is null ? null : throw error;
        (int, int, int)? Signature() => error is null ? null : throw error;
        return kind switch
        {
            "turbo" => P.TurboFact(At, () => Missing<P.TurboState>()),
            "eff" => P.EffCurveFact(At, () => Missing<IReadOnlyList<P.EffPoint>>()),
            "mrc" => P.MrcFact(At, () => Missing<P.MrcSnapshot>()),
            "lat" => P.MemLatFact(At, () => Missing<IReadOnlyList<P.LatencyPoint>>()),
            "tlb" => P.TlbFact(At, () => Missing<IReadOnlyList<P.TlbBreakPoint>>()),
            "sym" => P.CoreSymFact(At, () => Missing<P.CoreSymState>()),
            "volt" => P.VoltFact(At, () => Missing<P.VoltState>()),
            "step" => P.SteppingFact(At, Signature),
            "aff" => P.AffinityFact(At, () => Missing<P.AffinityState>()),
            _ => P.NumaProcFact(At, () => Missing<P.NumaProcState>()),
        };
    }

    private static void AssertUnavailable(HardwareFact fact, FactAvailability expected)
    {
        Assert.Equal(expected, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Equal(expected == FactAvailability.Unknown ? HardwareSnapshotService.UnknownStatusValue : "", fact.Value);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
    }
}

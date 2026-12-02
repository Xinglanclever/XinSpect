using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;
using Governance = XinSpect.EngineeringGovernanceFactsService;
using static XinSpect.Tests.GovernanceTruthFixtures;

namespace XinSpect.Tests;

/// <summary>Production pure helper plus scoped source wiring; never enables, clears or replaces global Session.</summary>
public sealed class GovernanceLatencyTruthTests
{
    private static TelemetryScan[] Scans(params double[] durations)
        => durations.Select((duration, index) => new TelemetryScan(At.AddSeconds(index), duration, 10, 0, 0)).ToArray();

    private static void Common(HardwareFact fact)
        => Metadata(fact, Governance.P95Key, "效能 p95 儀表", "ms");

    public static IEnumerable<object[]> ValidSamples()
    {
        yield return [new double[] { 10, 20, 30, 100 }, 25d, 89.5d];
        yield return [new double[] { 100, 20, 10, 30 }, 25d, 89.5d];
        yield return [new double[] { 7.25 }, 7.25d, 7.25d];
        yield return [new double[] { 5, 5, 5, 5 }, 5d, 5d];
        yield return [new double[] { 0 }, 0d, 0d];
        yield return [new double[] { double.MaxValue }, double.MaxValue, double.MaxValue];
        yield return [Enumerable.Range(1, 500).Select(x => (double)x).ToArray(), 250.5d, 475.05d];
    }

    [Theory]
    [MemberData(nameof(ValidSamples))]
    public void ProductionHelper_ComputesActualInterpolatedPercentilesWithoutMutatingInput(double[] durations, double p50, double p95)
    {
        var scans = Scans(durations);
        var original = scans.ToArray();
        var result = Governance.SummarizeLatency(scans);
        Assert.True(result.HasValue);
        Assert.Equal(p50, result.Value.P50, 10);
        Assert.Equal(p95, result.Value.P95, 10);
        Assert.Equal(durations.Length, result.Value.Samples);
        Assert.Equal(original, scans);
        Assert.Equal(durations, scans.Select(scan => scan.DurationMs));
        if (durations.Length == 4 && durations.Contains(100))
        {
            Assert.Equal(40d, durations.Average());
            Assert.NotEqual(40d, result.Value.P50);
            Assert.NotEqual(40d, result.Value.P95);
        }
        // This supplied projection is Reported; the separate source guard covers the default reader wiring.
        var fact = Governance.P95Fact(At, () => result);
        Common(fact);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal(result.Value.P95, fact.NumericValue);
        SnapshotRetained(fact);
    }

    [Fact]
    public void ProductionHelper_EmptyInputReturnsNoSampleBeforeGenericPercentileCanInventZero()
    {
        Assert.Null(Governance.SummarizeLatency(Array.Empty<TelemetryScan>()));
        int calls = 0;
        var fact = Governance.P95Fact(At, () =>
        {
            calls++;
            return Governance.SummarizeLatency(Array.Empty<TelemetryScan>());
        });
        Common(fact);
        Unavailable(fact, FactAvailability.NotApplicable);
        Assert.Contains("不給 0 冒充", fact.UnavailableReason);
        SnapshotRetained(fact);
        Assert.Equal(1, calls);
    }

    public static IEnumerable<object[]> InvalidDurations()
    {
        yield return [new double[] { 10, double.NaN, 100 }];
        yield return [new double[] { 10, double.PositiveInfinity, 100 }];
        yield return [new double[] { 10, double.NegativeInfinity, 100 }];
        yield return [new double[] { 10, -1, 100 }];
    }

    [Theory]
    [MemberData(nameof(InvalidDurations))]
    public void ProductionHelper_RejectsWholeInvalidSetInsteadOfFilteringOrReportingNoSamples(double[] durations)
    {
        var scans = Scans(durations);
        var original = scans.ToArray();
        Assert.Throws<ArgumentException>(() => Governance.SummarizeLatency(scans));
        int calls = 0;
        var fact = Governance.P95Fact(At, () => { calls++; return Governance.SummarizeLatency(scans); });
        Common(fact);
        Unavailable(fact, FactAvailability.ReadError);
        Assert.Contains(nameof(ArgumentException), fact.UnavailableReason);
        Assert.Equal(original, scans);
        SnapshotRetained(fact);
        Assert.Equal(1, calls);
    }

    [Fact]
    public void ProductionHelper_NullListOrEntryIsInvalidRatherThanEmpty()
    {
        Assert.Throws<ArgumentNullException>(() => Governance.SummarizeLatency(null!));
        Assert.Throws<ArgumentException>(() => Governance.SummarizeLatency(new TelemetryScan[] { null! }));
    }

    [Theory]
    [InlineData(0d, 0d, 1)]
    [InlineData(120d, 480d, 50)]
    [InlineData(100d, 20d, 2)]
    [InlineData(100d, 0d, 1)]
    [InlineData(double.MaxValue, double.MaxValue, int.MaxValue)]
    public void SuppliedSummary_RemainsReportedAndDoesNotGainUnspecifiedCrossFieldConstraints(double p50, double p95, int count)
    {
        int calls = 0;
        var fact = Governance.P95Fact(At, () => { calls++; return (p50, p95, count); });
        Common(fact);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal(p95, fact.NumericValue);
        Assert.Null(fact.UnavailableReason);
        Assert.Contains("呼叫端", fact.Source);
        Assert.Contains("提供者回報", fact.Value);
        Assert.Contains("未獨立驗證", fact.Value);
        Assert.Contains("來源更新時間未驗證", fact.Source);
        Assert.Contains("本次投影時間", fact.Value);
        Assert.Contains("遙測預設關閉", fact.Value);
        Assert.DoesNotContain("SelfTelemetry", fact.Source);
        SnapshotRetained(fact);
        Assert.Equal(1, calls);
    }

    [Fact]
    public void SuppliedNullableNull_RemainsNotApplicableAndIsCalledOnce()
    {
        int calls = 0;
        var fact = Governance.P95Fact(At, () => { calls++; return default; });
        Common(fact);
        Unavailable(fact, FactAvailability.NotApplicable);
        Assert.Contains("不給 0 冒充", fact.UnavailableReason);
        SnapshotRetained(fact);
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData(0d, 0d)]
    [InlineData(120d, 480d)]
    public void SuppliedFiniteNonnegativeSummaryWithNoSamples_DoesNotPublishPercentiles(double p50, double p95)
    {
        int calls = 0;
        var fact = Governance.P95Fact(At, () => { calls++; return (p50, p95, 0); });
        Common(fact);
        Unavailable(fact, FactAvailability.NotApplicable);
        Assert.Contains("沒有樣本", fact.UnavailableReason);
        SnapshotRetained(fact);
        Assert.Equal(1, calls);
    }

    public static IEnumerable<object[]> InvalidSummaries()
    {
        yield return [double.NaN, 1d, 1];
        yield return [1d, double.NaN, 1];
        yield return [double.PositiveInfinity, 1d, 1];
        yield return [1d, double.PositiveInfinity, 1];
        yield return [double.NegativeInfinity, 1d, 1];
        yield return [1d, double.NegativeInfinity, 1];
        yield return [-1d, 1d, 1];
        yield return [1d, -1d, 1];
        yield return [0d, 0d, -1];
        yield return [0d, 0d, int.MinValue];
        yield return [double.NaN, 0d, 0];
        yield return [0d, -1d, 0];
    }

    [Theory]
    [MemberData(nameof(InvalidSummaries))]
    public void InvalidSuppliedSummary_IsReadErrorBeforeJsonEvenWhenCountIsZero(double p50, double p95, int count)
    {
        int calls = 0;
        var fact = Governance.P95Fact(At, () => { calls++; return (p50, p95, count); });
        Common(fact);
        Unavailable(fact, FactAvailability.ReadError);
        Assert.Contains("拒絕發布分位數", fact.UnavailableReason);
        SnapshotRetained(fact);
        Assert.Equal(1, calls);
    }

    [Theory]
    [MemberData(nameof(ErrorCases), MemberType = typeof(GovernanceTruthFixtures))]
    public void DirectExceptions_AreNotCollapsedIntoNoSampleNotApplicable(string kind, FactAvailability expected)
    {
        var error = FixtureException(kind);
        int calls = 0;
        var fact = Governance.P95Fact(At, () => { calls++; throw error; });
        Common(fact);
        Unavailable(fact, expected);
        Assert.Contains(error.GetType().Name, fact.UnavailableReason);
        Assert.Contains(expected == FactAvailability.InsufficientPrivilege ? "拒絕存取" : "讀取失敗", fact.UnavailableReason);
        SnapshotRetained(fact);
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("zero-count")]
    [InlineData("valid-zero")]
    [InlineData("valid")]
    [InlineData("negative-count")]
    [InlineData("nan")]
    [InlineData("denied")]
    [InlineData("wrapper")]
    public void Collect_ProjectsLatencyOnceAndPreservesOtherNineRecordsWithControlledProbes(string scenario)
    {
        Governance.LatencyProbe latency = scenario switch
        {
            "null" => () => null,
            "zero-count" => () => (0, 0, 0),
            "valid-zero" => () => (0, 0, 1),
            "valid" => () => Governance.SummarizeLatency(Scans(10, 20, 30, 100)),
            "negative-count" => () => (0, 0, -1),
            "nan" => () => (0, double.NaN, 4),
            "denied" => () => throw new UnauthorizedAccessException(Private),
            "wrapper" => () => throw new InvalidOperationException(Private, new UnauthorizedAccessException(Private)),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };
        var calls = new int[10];
        var facts = CollectManaged(latency, () => ("v-supplied", false), () => (3, false), calls);
        Assert.Equal(Keys, facts.Select(f => f.Key));
        Assert.Equal(10, facts.Select(f => f.Key).Distinct(StringComparer.Ordinal).Count());
        AssertSiblings(facts);
        Assert.Equal(Governance.P95Fact(At, latency), facts[0]);
        Assert.Equal(Governance.KnowledgeFact(At, () => ("v-supplied", false)), facts[6]);
        Assert.Equal(Governance.CorpusFact(At, () => (3, false)), facts[9]);
        SnapshotRetained(facts.ToArray());
        Assert.All(calls, callCount => Assert.Equal(1, callCount));
    }

    [Fact]
    public void DefaultReader_SourceWiresTheTestedPureHelperToTheExistingBoundedScansCopy()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "XinSpect.csproj")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        string source = File.ReadAllText(Path.Combine(directory!.FullName, "Services", "EngineeringGovernanceFactsService.cs"));
        int readerStart = source.IndexOf("    private static (double, double, int)? ReadLatency()", StringComparison.Ordinal);
        Assert.True(readerStart >= 0);
        int readerEnd = source.IndexOf("    // ── EG-006", readerStart, StringComparison.Ordinal);
        Assert.True(readerEnd > readerStart);
        string readerAndHelper = source[readerStart..readerEnd];
        Assert.Contains("return SummarizeLatency(SelfTelemetry.Session.Scans);", readerAndHelper);
        Assert.Contains("HistorySeries.Percentile(durations, 50)", readerAndHelper);
        Assert.Contains("HistorySeries.Percentile(durations, 95)", readerAndHelper);
        Assert.DoesNotContain(".Summary(", readerAndHelper);
        Assert.DoesNotContain("AvgDurationMs", readerAndHelper);
        Assert.DoesNotContain(".Enable(", readerAndHelper);
        Assert.DoesNotContain(".Disable(", readerAndHelper);
        Assert.DoesNotContain(".RecordScan(", readerAndHelper);
        int factStart = source.IndexOf("    public static HardwareFact P95Fact(", StringComparison.Ordinal);
        Assert.True(factStart >= 0 && factStart < readerStart);
        string projection = source[factStart..readerStart];
        Assert.Contains("(probe ?? ReadLatency)()", projection);
        Assert.Contains("probe is null ? FactTrustLevel.Derived : FactTrustLevel.Reported", projection);
        Assert.Contains("ReloadInto 掃描耗時紀錄的本機有界副本", projection);
        Assert.Contains("不代表整個應用程式冷啟動或每頁延遲", projection);
        Assert.Contains("呼叫端延遲分位摘要提供者", projection);
    }
}

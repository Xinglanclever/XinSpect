using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;
using XinSpect;

namespace XinSpect.Tests;

/// <summary>R389: unavailable engineering evidence must not become a successful zero or checkout claim.</summary>
public sealed class EngineeringGovernanceProbeTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 4, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Default_collection_preserves_keys_without_fabricating_repository_or_validation_results()
    {
        var facts = EngineeringGovernance2FactsService.Collect(At);
        Assert.Equal(14, facts.Count);
        Assert.Equal(14, facts.Select(f => f.Key).Distinct(StringComparer.Ordinal).Count());
        var missing = facts.Where(f => f.Key != EngineeringGovernance2FactsService.SelfTelKey).ToArray();
        Assert.Equal(13, missing.Length);
        Assert.All(missing, f => AssertUnavailable(f, FactAvailability.NotSupported));
        var telemetry = Assert.Single(facts, f => f.Key == EngineeringGovernance2FactsService.SelfTelKey);
        Assert.Equal(FactAvailability.Present, telemetry.Availability);
        Assert.Equal(SelfTelemetry.Session.Enabled ? 1d : 0d, telemetry.NumericValue);
        Assert.Equal(FactTrustLevel.Reported, telemetry.Trust);
    }

    [Theory]
    [InlineData(0, FactAvailability.Unknown)]
    [InlineData(1, FactAvailability.ReadError)]
    [InlineData(2, FactAvailability.InsufficientPrivilege)]
    [InlineData(3, FactAvailability.InsufficientPrivilege)]
    public void Missing_samples_failures_and_denied_access_remain_distinct_for_every_provider(int mode, FactAvailability expected)
    {
        var facts = EngineeringGovernance2FactsService.Collect(At,
            ci: () => Read<(bool, bool)>(mode),
            prTemplate: () => Read<(bool, bool)>(mode),
            perfRegress: () => Read<(double, bool)>(mode),
            docsLinks: () => Read<(int, int)>(mode),
            security: () => Read<(bool, bool)>(mode),
            pageNav: () => Read<(int, int)>(mode),
            arm64: () => Read<(bool, bool)>(mode),
            winBranch: () => Read<(int, bool)>(mode),
            fuzz: () => Read<(int, int)>(mode),
            realCorpus: () => Read<(int, int, bool)>(mode),
            coverage: () => Read<(double, bool)>(mode),
            keyDocs: () => Read<(int, bool)>(mode),
            snapshotMatrix: () => Read<(int, int)>(mode),
            selfTel: () => Read<(bool, bool)>(mode));
        Assert.Equal(14, facts.Count);
        Assert.All(facts, f =>
        {
            AssertUnavailable(f, expected);
            Assert.DoesNotContain("private-provider-detail", f.UnavailableReason ?? "");
        });
    }

    private static T? Read<T>(int mode) where T : struct => mode switch
    {
        0 => null,
        1 => throw new InvalidOperationException("private-provider-detail"),
        2 => throw new UnauthorizedAccessException("private-provider-detail"),
        3 => throw new System.Security.SecurityException("private-provider-detail"),
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-1d)]
    [InlineData(0d)]
    public void Startup_regression_requires_a_positive_finite_observation(double value)
        => AssertUnavailable(EngineeringGovernance2FactsService.PerfRegressFact(At, () => (value, true)), FactAvailability.ReadError);

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-0.1d)]
    [InlineData(100.1d)]
    public void Coverage_rejects_nonfinite_and_out_of_range_percentages(double value)
        => AssertUnavailable(EngineeringGovernance2FactsService.CoverageFact(At, () => (value, true)), FactAvailability.ReadError);

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(1, -1)]
    [InlineData(1, 2)]
    public void Subset_counts_cannot_be_negative_or_exceed_the_observed_population(int total, int subset)
    {
        AssertUnavailable(EngineeringGovernance2FactsService.DocsLinksFact(At, () => (total, subset)), FactAvailability.ReadError);
        AssertUnavailable(EngineeringGovernance2FactsService.PageNavFact(At, () => (total, subset)), FactAvailability.ReadError);
        AssertUnavailable(EngineeringGovernance2FactsService.RealCorpusFact(At, () => (total, subset, true)), FactAvailability.ReadError);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(1, -1)]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    public void Fuzz_counts_must_describe_a_consistent_harness_and_format_scope(int harnesses, int formats)
        => AssertUnavailable(EngineeringGovernance2FactsService.FuzzFact(At, () => (harnesses, formats)), FactAvailability.ReadError);

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(2, -1)]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    public void Snapshot_matrix_rejects_invalid_scope_or_count(int versions, int combinations)
        => AssertUnavailable(EngineeringGovernance2FactsService.SnapshotMatrixFact(At, () => (versions, combinations)), FactAvailability.ReadError);

    [Fact]
    public void Negative_inventory_counts_and_tested_missing_arm_path_are_rejected()
    {
        AssertUnavailable(EngineeringGovernance2FactsService.WinBranchFact(At, () => (-1, true)), FactAvailability.ReadError);
        AssertUnavailable(EngineeringGovernance2FactsService.KeyDocsFact(At, () => (-1, true)), FactAvailability.ReadError);
        AssertUnavailable(EngineeringGovernance2FactsService.Arm64Fact(At, () => (false, true)), FactAvailability.ReadError);
    }

    [Fact]
    public void Empty_validation_samples_are_unknown_while_confirmed_empty_scope_is_not_applicable()
    {
        AssertUnavailable(EngineeringGovernance2FactsService.DocsLinksFact(At, () => (0, 0)), FactAvailability.Unknown);
        AssertUnavailable(EngineeringGovernance2FactsService.SnapshotMatrixFact(At, () => (2, 0)), FactAvailability.Unknown);
        AssertUnavailable(EngineeringGovernance2FactsService.FuzzFact(At, () => (0, 0)), FactAvailability.NotApplicable);
        AssertUnavailable(EngineeringGovernance2FactsService.SnapshotMatrixFact(At, () => (1, 0)), FactAvailability.NotApplicable);
    }

    [Fact]
    public void Confirmed_zero_counts_false_states_and_nonzero_samples_remain_present()
    {
        var facts = EngineeringGovernance2FactsService.Collect(At,
            ci: () => (false, false), prTemplate: () => (false, false),
            perfRegress: () => (145.2, false), docsLinks: () => (312, 0),
            security: () => (false, false), pageNav: () => (0, 0),
            arm64: () => (false, false), winBranch: () => (0, false),
            fuzz: () => (5, 3), realCorpus: () => (12, 0, false),
            coverage: () => (0, false), keyDocs: () => (0, false),
            snapshotMatrix: () => (4, 12), selfTel: () => (false, true));
        Assert.All(facts, f =>
        {
            Assert.Equal(FactAvailability.Present, f.Availability);
            Assert.Equal(At, f.MeasuredAtUtc);
        });
        double[] expected = [0, 0, 145.2, 0, 0, 0, 0, 0, 5, 0, 0, 0, 12, 0];
        Assert.Equal(expected, facts.Select(f => f.NumericValue!.Value));
        Assert.DoesNotContain("本專案目前靠本機全套測試把關", facts[0].Value);
    }

    [Fact]
    public void Nonlocal_telemetry_and_non_generated_docs_do_not_assert_local_only_or_generation()
    {
        var telemetry = EngineeringGovernance2FactsService.SelfTelFact(At, () => (true, false));
        Assert.Equal(FactAvailability.Present, telemetry.Availability);
        Assert.Contains("只記本機=否", telemetry.Value);
        Assert.DoesNotContain("本機遙測只記數字與時間、不上傳", telemetry.Value);
        var docs = EngineeringGovernance2FactsService.KeyDocsFact(At, () => (10, false));
        Assert.Equal(FactAvailability.Present, docs.Availability);
        Assert.Contains("由程式產生=否", docs.Value);
        Assert.DoesNotContain("鍵文件與目錄同源", docs.Value);
    }

    [Fact]
    public void Evidence_lab_publication_and_snapshot_json_preserve_unavailable_engineering_evidence()
    {
        var lab = new EvidenceLabService();
        lab.LoadEngineeringGovernance2();
        var facts = lab.EngineeringGovernance2Facts;
        Assert.Equal(14, facts.Count);
        var snapshot = HardwareSnapshotService.Create("r389-test", facts, false);
        using var json = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        var rows = json.RootElement.GetProperty("facts").EnumerateArray().ToArray();
        Assert.Equal(14, rows.Length);
        foreach (var fact in facts.Where(f => f.Key != EngineeringGovernance2FactsService.SelfTelKey))
        {
            AssertUnavailable(fact, FactAvailability.NotSupported);
            var row = Assert.Single(rows, r => r.GetProperty("key").GetString() == fact.Key);
            Assert.Equal("NotSupported", row.GetProperty("availability").GetString());
            Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
            Assert.Equal(fact.UnavailableReason, row.GetProperty("unavailableReason").GetString());
        }
    }

    private static void AssertUnavailable(HardwareFact fact, FactAvailability availability)
    {
        Assert.Equal(availability, fact.Availability);
        Assert.Null(fact.NumericValue);
        if (availability == FactAvailability.Unknown)
            Assert.Equal("尚未確認（未取得可用樣本）", fact.Value);
        else
            Assert.Empty(fact.Value);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
    }
}

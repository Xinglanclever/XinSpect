using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using Xunit;
using XinSpect;

namespace XinSpect.Tests;

public sealed class UserExperienceProbeTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NoProviders_PreservesTenKeysWithoutInventingTelemetry()
    {
        var facts = UserExperience2FactsService.Collect(At);
        Assert.Equal(10, facts.Count);
        Assert.Equal(10, facts.Select(f => f.Key).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(new[] { "ux.copy", "ux.dpi", "ux.eco", "ux.errors", "ux.help.search",
            "ux.keybrowser", "ux.palette", "ux.provenance", "ux.theme", "ux.uia" },
            facts.Select(f => f.Key).OrderBy(k => k, StringComparer.Ordinal));
        Assert.All(facts, f => AssertUnavailable(f, FactAvailability.NotSupported));
    }

    [Fact]
    public void ProductionPublication_PreservesUnwiredProbeStates()
    {
        var service = new EvidenceLabService();
        service.LoadUserExperience2();
        Assert.Equal(10, service.UserExperience2Facts.Count);
        Assert.All(service.UserExperience2Facts, f =>
        {
            Assert.Equal(FactAvailability.NotSupported, f.Availability);
            Assert.Null(f.NumericValue);
        });
    }

    [Fact]
    public void SuppliedProvidersWithoutEvidence_AreUnknown()
    {
        var facts = UserExperience2FactsService.Collect(At,
            provenance: () => null, palette: () => null, helpSearch: () => null,
            uia: () => null, dpi: () => null, theme: () => null, eco: () => null,
            errors: () => null, keyBrowser: () => null, copy: () => null);
        Assert.All(facts, f => AssertUnavailable(f, FactAvailability.Unknown));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SuppliedProviderAccessDenied_IsInsufficientPrivilege(bool securityException)
    {
        Exception failure = securityException ? new SecurityException("private fixture")
            : new UnauthorizedAccessException("private fixture");
        Assert.All(CollectThrowing(failure), f => AssertUnavailable(f, FactAvailability.InsufficientPrivilege));
    }

    [Fact]
    public void SuppliedProviderFailure_IsReadErrorAndDoesNotLeakExceptionText()
        => Assert.All(CollectThrowing(new IOException("private fixture")),
            f => AssertUnavailable(f, FactAvailability.ReadError));

    [Theory]
    [InlineData("anchors")]
    [InlineData("unresolved-negative")]
    [InlineData("unresolved-exceeds-total")]
    [InlineData("commands")]
    [InlineData("entries")]
    [InlineData("elements")]
    [InlineData("unnamed-negative")]
    [InlineData("unnamed-exceeds-total")]
    [InlineData("baselines")]
    [InlineData("interval")]
    [InlineData("errors")]
    [InlineData("keys")]
    public void InvalidProviderValues_AreReadError(string scenario)
    {
        HardwareFact fact = scenario switch
        {
            "anchors" => UserExperience2FactsService.ProvenanceFact(At, () => (-1, 0)),
            "unresolved-negative" => UserExperience2FactsService.ProvenanceFact(At, () => (1, -1)),
            "unresolved-exceeds-total" => UserExperience2FactsService.ProvenanceFact(At, () => (1, 2)),
            "commands" => UserExperience2FactsService.PaletteFact(At, () => (-1, true)),
            "entries" => UserExperience2FactsService.HelpSearchFact(At, () => (-1, true)),
            "elements" => UserExperience2FactsService.UiaFact(At, () => (-1, 0)),
            "unnamed-negative" => UserExperience2FactsService.UiaFact(At, () => (1, -1)),
            "unnamed-exceeds-total" => UserExperience2FactsService.UiaFact(At, () => (1, 2)),
            "baselines" => UserExperience2FactsService.DpiFact(At, () => (-1, true)),
            "interval" => UserExperience2FactsService.EcoFact(At, () => (-1, true)),
            "errors" => UserExperience2FactsService.ErrorsFact(At, () => (-1, true)),
            "keys" => UserExperience2FactsService.KeyBrowserFact(At, () => (-1, true)),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };
        AssertUnavailable(fact, FactAvailability.ReadError);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void NonfiniteInterval_DoesNotEnterFactTelemetry(double interval)
        => AssertUnavailable(UserExperience2FactsService.EcoFact(At, () => (interval, true)),
            FactAvailability.ReadError);

    [Theory]
    [InlineData("uia")]
    [InlineData("dpi")]
    [InlineData("eco")]
    public void NoMeasurementSamples_CannotAssertPassingGateOrBudget(string scenario)
    {
        HardwareFact fact = scenario switch
        {
            "uia" => UserExperience2FactsService.UiaFact(At, () => (0, 0)),
            "dpi" => UserExperience2FactsService.DpiFact(At, () => (0, true)),
            "eco" => UserExperience2FactsService.EcoFact(At, () => (0, true)),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };
        AssertUnavailable(fact, FactAvailability.Unknown);
    }

    [Fact]
    public void ActualEmptyInventoriesAndMeasuredZeroIssues_RemainPresent()
    {
        HardwareFact[] facts =
        [
            UserExperience2FactsService.ProvenanceFact(At, () => (0, 0)),
            UserExperience2FactsService.PaletteFact(At, () => (0, false)),
            UserExperience2FactsService.HelpSearchFact(At, () => (0, true)),
            UserExperience2FactsService.ErrorsFact(At, () => (0, false)),
            UserExperience2FactsService.KeyBrowserFact(At, () => (0, false)),
            UserExperience2FactsService.UiaFact(At, () => (25, 0)),
            UserExperience2FactsService.ThemeFact(At, () => (false, false)),
            UserExperience2FactsService.CopyFact(At, () => (false, false)),
        ];
        Assert.All(facts, f =>
        {
            Assert.Equal(FactAvailability.Present, f.Availability);
            Assert.Equal(0d, f.NumericValue);
            Assert.Equal(FactTrustLevel.Reported, f.Trust);
        });
        Assert.Contains("唯讀重掃=否", facts[3].Value);
    }

    [Fact]
    public void ValidSuppliedEvidence_PreservesValuesAndTimestamp()
    {
        var facts = UserExperience2FactsService.Collect(At,
            provenance: () => (10, 2), palette: () => (25, true), helpSearch: () => (80, true),
            uia: () => (200, 3), dpi: () => (2, false), theme: () => (true, true),
            eco: () => (30, false), errors: () => (5, true), keyBrowser: () => (727, true),
            copy: () => (true, true));
        Assert.Equal(new double?[] { 10, 25, 80, 3, 2, 1, 30, 5, 727, 1 }, facts.Select(f => f.NumericValue));
        Assert.All(facts, f =>
        {
            Assert.Equal(FactAvailability.Present, f.Availability);
            Assert.Equal(At, f.MeasuredAtUtc);
            Assert.Equal(FactTrustLevel.Reported, f.Trust);
        });
        Assert.Contains("全部相符=否", facts[4].Value);
        Assert.Contains("在效能預算內=否", facts[6].Value);
    }

    private static IReadOnlyList<HardwareFact> CollectThrowing(Exception failure)
        => UserExperience2FactsService.Collect(At,
            provenance: () => throw failure, palette: () => throw failure, helpSearch: () => throw failure,
            uia: () => throw failure, dpi: () => throw failure, theme: () => throw failure,
            eco: () => throw failure, errors: () => throw failure, keyBrowser: () => throw failure,
            copy: () => throw failure);

    private static void AssertUnavailable(HardwareFact fact, FactAvailability expected)
    {
        Assert.Equal(expected, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
        Assert.DoesNotContain("private fixture", fact.UnavailableReason, StringComparison.Ordinal);
    }
}

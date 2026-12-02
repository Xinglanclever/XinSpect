using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;
using XinSpect;
using SeasonSamples = XinSpect.BaselineForecastFactsService.SeasonSamples;

namespace XinSpect.Tests;

/// <summary>僅注入既有 public managed 入口；不讀歷史倉，不主張 default loader 或原生重現。</summary>
public class SeasonSampleTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);

    private static HardwareFact Read(SeasonSamples? samples)
    {
        int calls = 0;
        var fact = BaselineForecastFactsService.SeasonFact(At, () => { calls++; return samples; });
        Assert.Equal(1, calls);
        return fact;
    }

    private static void AssertUnavailable(HardwareFact fact, FactAvailability availability, string reason)
    {
        Assert.Equal(BaselineForecastFactsService.SeasonKey, fact.Key);
        Assert.Equal(availability, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Equal(string.Empty, fact.Value);
        Assert.Contains(reason, fact.UnavailableReason);
        Assert.DoesNotContain("已如實收斂", fact.UnavailableReason);
        Assert.Equal(At, fact.MeasuredAtUtc);
    }

    [Theory]
    [InlineData(true, true, "日間與夜間")]
    [InlineData(true, false, "日間沒有樣本")]
    [InlineData(false, true, "夜間沒有樣本")]
    public void EnoughDaysDoesNotTurnMissingSidesIntoZero(bool noDay, bool noNight, string reason)
    {
        var fact = Read(new SeasonSamples(noDay ? [] : [30d], noNight ? [] : [30d], 14));
        AssertUnavailable(fact, FactAvailability.NotApplicable, reason);
        Assert.Contains("不以", fact.UnavailableReason);
        Assert.DoesNotContain("日間均 0", fact.Value);
        Assert.DoesNotContain("沒有明顯日夜差", fact.Value);
    }

    [Theory]
    [InlineData(double.NaN, true)]
    [InlineData(double.PositiveInfinity, false)]
    [InlineData(double.NegativeInfinity, true)]
    public void NonFiniteSamplesCannotBecomeSeasonStatistics(double invalid, bool inDay)
    {
        var fact = Read(new SeasonSamples(inDay ? [invalid] : [30d], inDay ? [30d] : [invalid], 14));
        AssertUnavailable(fact, FactAvailability.ReadError, "非有限值");
    }

    [Fact]
    public void FiniteInputsWithOverflowingDifferenceAreReadError()
        => AssertUnavailable(Read(new SeasonSamples([double.MaxValue], [-double.MaxValue], 14)),
            FactAvailability.ReadError, "溫差不是有限值");

    [Theory]
    [InlineData(0d, 0d, 0d)]
    [InlineData(-10d, -20d, 10d)]
    public void RealZeroAndNegativeCelsiusRemainValid(double day, double night, double expected)
    {
        var fact = Read(new SeasonSamples([day], [night], 14));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Derived, fact.Trust);
        Assert.Equal(expected, fact.NumericValue);
        Assert.Equal("°C", fact.Unit);
        Assert.Contains("粗粒度代理", fact.Value);
        Assert.Null(fact.UnavailableReason);
    }

    [Fact]
    public void DayAndNightGroupsDoNotNeedEqualLengths()
    {
        var fact = Read(new SeasonSamples([40d, 42d], [39d], 14));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(2d, fact.NumericValue);
        Assert.Contains("日間均 41", fact.Value);
        Assert.Contains("夜間均 39", fact.Value);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NullCollectionDoesNotEscapeTheProbeCatch(bool nullDay)
        => AssertUnavailable(Read(new SeasonSamples(nullDay ? null! : [30d], nullDay ? [30d] : null!, 14)),
            FactAvailability.ReadError, "集合缺失");

    [Fact]
    public void NullAndThrowKeepTheExistingNotApplicableContract()
    {
        AssertUnavailable(Read(null), FactAvailability.NotApplicable, "沒有日夜分離");
        int calls = 0;
        var thrown = BaselineForecastFactsService.SeasonFact(At, () =>
        {
            calls++;
            throw new InvalidOperationException("managed fixture");
        });
        Assert.Equal(1, calls);
        AssertUnavailable(thrown, FactAvailability.NotApplicable, "沒有日夜分離");
    }

    [Fact]
    public void ThirteenDayGateStillPrecedesCollectionEvaluation()
        => AssertUnavailable(Read(new SeasonSamples(null!, null!, 13)),
            FactAvailability.NotApplicable, "只涵蓋 13 天");

    [Fact]
    public void ControlledCollectAndSnapshotKeepTheMissingSeasonUncalculable()
    {
        int tempCalls = 0, seasonCalls = 0, bootCalls = 0, qualityCalls = 0;
        var facts = BaselineForecastFactsService.Collect(At,
            temp: () => { tempCalls++; return new(Enumerable.Range(0, 30).Select(i => 40d + i).ToArray(), 5); },
            season: () => { seasonCalls++; return new([], [30d], 14); },
            boot: () => { bootCalls++; return new([10000d, 11000d, 12000d]); },
            quality: () => { qualityCalls++; return new(3, 3, [30, 30, 30], "fixture"); });
        Assert.Equal((1, 1, 1, 1), (tempCalls, seasonCalls, bootCalls, qualityCalls));
        Assert.Equal(5, facts.Count);
        Assert.Equal(5, facts.Select(f => f.Key).Distinct(StringComparer.Ordinal).Count());
        var season = Assert.Single(facts, f => f.Key == BaselineForecastFactsService.SeasonKey);
        AssertUnavailable(season, FactAvailability.NotApplicable, "日間沒有樣本");
        Assert.All(facts.Where(f => f.Key != season.Key), f => Assert.Equal(FactAvailability.Present, f.Availability));
        Assert.Contains("不可得 1 條", Assert.Single(facts, f => f.Key == BaselineForecastFactsService.ConfidenceKey).Value);

        var snapshot = HardwareSnapshotService.Create("season-managed-fixture", facts, includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        Assert.Equal(5, snapshot.Facts.Count);
        var saved = Assert.Single(snapshot.Facts, f => f.Key == season.Key);
        Assert.Equal(FactAvailability.NotApplicable, saved.Availability);
        Assert.Null(saved.NumericValue);
        Assert.Equal(season.UnavailableReason, saved.UnavailableReason);
        using var json = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        var row = Assert.Single(json.RootElement.GetProperty("facts").EnumerateArray(),
            f => f.GetProperty("key").GetString() == season.Key);
        Assert.Equal("NotApplicable", row.GetProperty("availability").GetString());
        Assert.Equal("Unknown", row.GetProperty("trust").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
        Assert.Equal(season.UnavailableReason, row.GetProperty("unavailableReason").GetString());
    }
}

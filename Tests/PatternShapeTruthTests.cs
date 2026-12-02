using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;
using XinSpect;
using PatternState = XinSpect.DevDiagAndCorrelationFactsService.PatternState;

namespace XinSpect.Tests;

/// <summary>僅用 managed 分群結果測既有入口，不啟動分群演算法、歷史採集器或 default loader。</summary>
public class PatternShapeTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
    private static double[] Samples(int count = 30) => Enumerable.Repeat(50d, count).ToArray();

    private static HardwareFact Read(PatternState? state)
    {
        int calls = 0;
        var fact = DevDiagAndCorrelationFactsService.PatternFact(At, () => { calls++; return state; });
        Assert.Equal(1, calls);
        return fact;
    }

    private static void AssertUnavailable(HardwareFact fact, FactAvailability availability, string reason)
    {
        Assert.Equal(DevDiagAndCorrelationFactsService.PatternKey, fact.Key);
        Assert.Equal(availability, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Equal(string.Empty, fact.Value);
        Assert.Contains(reason, fact.UnavailableReason);
        Assert.DoesNotContain("已如實收斂", fact.UnavailableReason);
        Assert.Equal(At, fact.MeasuredAtUtc);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void InvalidMultiGroupShapeIsRejectedBeforeIndexOrMax(int shape)
    {
        var state = shape switch
        {
            0 => new PatternState(Samples(), 2, [], []),
            1 => new PatternState(Samples(), 2, [30], [20d, 80d]),
            2 => new PatternState(Samples(), 3, [15, 15], [20d, 80d]),
            _ => new PatternState(Samples(), 2, [10, 10, 10], [20d, 80d]),
        };
        AssertUnavailable(Read(state), FactAvailability.ReadError, "集合長度不一致");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NegativeClusterOrGroupSizeIsNotAValidClassification(bool negativeClusters)
    {
        var state = negativeClusters
            ? new PatternState(Samples(), -1, [15, 15], [20d, 80d])
            : new PatternState(Samples(), 2, [-1, 31], [20d, 80d]);
        AssertUnavailable(Read(state), FactAvailability.ReadError, "不可為負數");
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void NonFiniteCentersCannotLeakIntoSuccessText(double invalid)
        => AssertUnavailable(Read(new PatternState(Samples(), 2, [15, 15], [20d, invalid])),
            FactAvailability.ReadError, "中心值含非有限值");

    [Fact]
    public void SamplesFiniteGuardIsLimitedToPotentialMultiGroupSuccess()
    {
        double[] invalid = Samples();
        invalid[0] = double.NaN;
        AssertUnavailable(Read(new PatternState(invalid, 2, [15, 15], [20d, 80d])),
            FactAvailability.ReadError, "負載樣本含非有限值");
        AssertUnavailable(Read(new PatternState(invalid, 1, [30], [50d])),
            FactAvailability.NotApplicable, "只有一種負載型態");
        AssertUnavailable(Read(new PatternState(invalid.Take(29).ToArray(), 2, [14, 15], [20d, 80d])),
            FactAvailability.NotApplicable, "樣本 29 點");
    }

    [Fact]
    public void FiniteCentersWithOverflowingDistanceAreReadError()
        => AssertUnavailable(Read(new PatternState(Samples(), 2, [15, 15], [-double.MaxValue, double.MaxValue])),
            FactAvailability.ReadError, "群間距不是有限值");

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void NullCollectionsDoNotEscapeTheProbeCatch(int missing)
    {
        var state = new PatternState(missing == 0 ? null! : Samples(), 2,
            missing == 1 ? null! : [15, 15], missing == 2 ? null! : [20d, 80d]);
        AssertUnavailable(Read(state), FactAvailability.ReadError, "集合缺失");
    }

    [Fact]
    public void NullAndThrowKeepTheExistingNotApplicableContract()
    {
        AssertUnavailable(Read(null), FactAvailability.NotApplicable, "沒有負載樣本");
        int calls = 0;
        var thrown = DevDiagAndCorrelationFactsService.PatternFact(At, () =>
        {
            calls++;
            throw new InvalidOperationException("managed fixture");
        });
        Assert.Equal(1, calls);
        AssertUnavailable(thrown, FactAvailability.NotApplicable, "沒有負載樣本");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void NonnegativeZeroOrOneGroupRetainsTheExistingNotApplicableBoundary(int clusters)
        => AssertUnavailable(Read(new PatternState(Samples(), clusters, clusters == 0 ? [] : [30],
            clusters == 0 ? [] : [50d])), FactAvailability.NotApplicable, "沒有可區分的模式");

    [Fact]
    public void ThirtyFiniteSamplesDoNotAddLoadRangeOrGroupSizeTotalPolicies()
    {
        var fact = Read(new PatternState(Enumerable.Repeat(-10d, 30).ToArray(), 2, [0, 5], [-20d, 80d]));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Derived, fact.Trust);
        Assert.Equal(2d, fact.NumericValue);
        Assert.Contains("樣本 30 點・分為 2 群", fact.Value);
        Assert.Contains("群間距 100", fact.Value);
        Assert.Contains("（0 點）", fact.Value);
        Assert.Contains("推測級聲明", fact.Value);
        Assert.Contains("不對每一群貼標籤", fact.Value);
        Assert.Null(fact.UnavailableReason);
    }

    [Fact]
    public void ControlledCollectAndSnapshotPreserveMalformedPatternAsReadError()
    {
        int processCalls = 0, handleCalls = 0, pairCalls = 0, patternCalls = 0;
        var values = Enumerable.Range(0, 30).Select(i => 40d + i).ToArray();
        var facts = DevDiagAndCorrelationFactsService.Collect(At,
            processes: () => { processCalls++; return [new("fixture", 3, 0, 0)]; },
            handles: () => { handleCalls++; return new(Enumerable.Range(0, 30).Select(i => 100 + i).ToArray(), 5); },
            pair: () => { pairCalls++; return new(values, values, "A", "B", 5); },
            pattern: () => { patternCalls++; return new(Samples(), 2, [30], [20d, 80d]); });
        Assert.Equal((1, 1, 1, 1), (processCalls, handleCalls, pairCalls, patternCalls));
        Assert.Equal(4, facts.Count);
        Assert.Equal(4, facts.Select(f => f.Key).Distinct(StringComparer.Ordinal).Count());
        var pattern = Assert.Single(facts, f => f.Key == DevDiagAndCorrelationFactsService.PatternKey);
        AssertUnavailable(pattern, FactAvailability.ReadError, "集合長度不一致");
        Assert.All(facts.Where(f => f.Key != pattern.Key), f => Assert.Equal(FactAvailability.Present, f.Availability));

        var snapshot = HardwareSnapshotService.Create("pattern-managed-fixture", facts, includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        Assert.Equal(4, snapshot.Facts.Count);
        var saved = Assert.Single(snapshot.Facts, f => f.Key == pattern.Key);
        Assert.Equal(FactAvailability.ReadError, saved.Availability);
        Assert.Null(saved.NumericValue);
        Assert.Equal(pattern.UnavailableReason, saved.UnavailableReason);
        using var json = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        var row = Assert.Single(json.RootElement.GetProperty("facts").EnumerateArray(),
            f => f.GetProperty("key").GetString() == pattern.Key);
        Assert.Equal("ReadError", row.GetProperty("availability").GetString());
        Assert.Equal("Unknown", row.GetProperty("trust").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
        Assert.Equal(pattern.UnavailableReason, row.GetProperty("unavailableReason").GetString());
    }
}

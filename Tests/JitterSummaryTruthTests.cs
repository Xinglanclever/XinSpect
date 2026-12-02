using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;
using XinSpect;

namespace XinSpect.Tests;

/// <summary>Caller-supplied managed summaries only; no target lookup, ping, network or default collector execution.</summary>
public sealed class JitterSummaryTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
    private const string Source = "使用者指定的目標（opt-in 出網，白名單）";
    private const string SampleReason = "抖動摘要樣本數必須大於 0；零或負樣本不代表量到零抖動";
    private static readonly string[] Keys =
    [
        "tu.thermresp", "tu.pfreq", "tu.vdroop", "tu.memhold", "tu.battery", "tu.ups",
        "hist.pktloss", "tu.rawpack", "tu.matrix", "tu.nightly", "tu.jitter",
    ];

    private static string ScalarReason(string field) => field switch
    {
        "p50" => "抖動摘要 p50 必須是有限且非負的毫秒值",
        "p95" => "抖動摘要 p95 必須是有限且非負的毫秒值",
        "jitter" => "抖動摘要抖動必須是有限且非負的毫秒值",
        "loss" => "抖動摘要損失率必須是 0 至 1 之間的有限比例",
        _ => throw new ArgumentOutOfRangeException(nameof(field)),
    };

    private static void Common(HardwareFact fact)
    {
        Assert.Equal("tu.jitter", fact.Key);
        Assert.Equal("網路", fact.Category);
        Assert.Equal("本機抖動量測", fact.Name);
        Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.False(fact.Sensitive);
    }

    private static void Invalid(HardwareFact fact, string reason)
    {
        Common(fact);
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Empty(fact.Value);
        Assert.Equal("ms", fact.Unit);
        Assert.Equal(Source, fact.Source);
        Assert.Equal(reason, fact.UnavailableReason);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ZeroOrNegativeSamplesAreReadErrorRatherThanSuccessfulZero(int samples)
    {
        int calls = 0;
        var fact = DeepBenchSecondWaveFactsService.JitterFact(At, () =>
        {
            calls++;
            return ("fixture", samples, 0d, 0d, 0d, 0d);
        });
        Assert.Equal(1, calls);
        Invalid(fact, SampleReason);
    }

    public static IEnumerable<object[]> InvalidScalars()
    {
        // Each field must be validated even when the scalar NumericValue (jitter) would be finite.
        foreach (string field in new[] { "p50", "p95", "jitter", "loss" })
            foreach (double value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -0.25d })
                yield return new object[] { field, value };
        yield return new object[] { "loss", 1.0001d };
    }

    [Theory]
    [MemberData(nameof(InvalidScalars))]
    public void InvalidStatisticIsRejectedBeforeFormatting(string field, double value)
    {
        var summary = (Target: "fixture", Samples: 20, P50Ms: 10d, P95Ms: 20d, JitterMs: 2d, LossRate: 0d);
        switch (field)
        {
            case "p50": summary.P50Ms = value; break;
            case "p95": summary.P95Ms = value; break;
            case "jitter": summary.JitterMs = value; break;
            case "loss": summary.LossRate = value; break;
            default: throw new ArgumentOutOfRangeException(nameof(field));
        }
        int calls = 0;
        var fact = DeepBenchSecondWaveFactsService.JitterFact(At, () => { calls++; return summary; });
        Assert.Equal(1, calls);
        Invalid(fact, ScalarReason(field));
    }

    [Theory]
    [InlineData("omitted")]
    [InlineData("explicit-null")]
    [InlineData("returned-null")]
    [InlineData("throw")]
    public void MissingAndThrownProbeKeepTheOriginalOptInState(string scenario)
    {
        int calls = 0;
        DeepBenchSecondWaveFactsService.JitterProbe? probe = scenario switch
        {
            "omitted" or "explicit-null" => null,
            "returned-null" => () => { calls++; return null; },
            "throw" => () => { calls++; throw new InvalidOperationException("PRIVATE-JITTER-FAILURE"); },
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };
        var fact = scenario == "omitted"
            ? DeepBenchSecondWaveFactsService.JitterFact(At)
            : DeepBenchSecondWaveFactsService.JitterFact(At, probe);
        Assert.Equal(scenario is "omitted" or "explicit-null" ? 0 : 1, calls);
        Common(fact);
        Assert.Equal(FactAvailability.NotApplicable, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Empty(fact.Value);
        Assert.Empty(fact.Unit);
        Assert.Equal("—", fact.Source);
        Assert.Equal("opt-in 白名單模式：需使用者明確指定目標才出網——未指定＝絕不出網。" +
            "未指定時不報「抖動 0 ms」：0 代表量到很穩，與「沒量」是完全不同的兩件事", fact.UnavailableReason);
    }

    [Theory]
    [InlineData(1, 0d)]
    [InlineData(19, 1d)]
    [InlineData(20, 0d)]
    public void PositiveSampleBoundariesKeepRealZeroAndTheExistingWarning(int samples, double loss)
    {
        int calls = 0;
        var fact = DeepBenchSecondWaveFactsService.JitterFact(At, () =>
        {
            calls++;
            return ("fixture", samples, 0d, 0d, 0d, loss);
        });
        Assert.Equal(1, calls);
        Common(fact);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Measured, fact.Trust);
        Assert.Equal("ms", fact.Unit);
        Assert.Equal(Source, fact.Source);
        Assert.Equal(0d, fact.NumericValue);
        Assert.Null(fact.UnavailableReason);
        Assert.Contains("p50 0 ms・p95 0 ms・抖動 0 ms", fact.Value);
        Assert.Contains("損失 " + loss.ToString("P1"), fact.Value);
        Assert.Equal(20, DeepBenchSecondWaveFactsService.MinJitterSamples);
        if (samples < 20)
        {
            Assert.Contains($"樣本僅 {samples} 個（低於 20）", fact.Value);
            Assert.Contains("統計意義有限", fact.Value);
        }
        else
        {
            Assert.Contains("樣本 20 個", fact.Value);
            Assert.DoesNotContain("統計意義有限", fact.Value);
        }
    }

    [Fact]
    public void NegativeZeroRemainsValidWithoutClamping()
    {
        double zero = BitConverter.Int64BitsToDouble(long.MinValue);
        var fact = DeepBenchSecondWaveFactsService.JitterFact(At, () => ("fixture", 1, zero, zero, zero, zero));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Measured, fact.Trust);
        Assert.Equal(long.MinValue, BitConverter.DoubleToInt64Bits(fact.NumericValue!.Value));
        Assert.Contains("樣本僅 1 個", fact.Value);
    }

    [Fact]
    public void FiniteValuesDoNotAcquirePercentileOrderingOrFullLossDelayPolicy()
    {
        var fact = DeepBenchSecondWaveFactsService.JitterFact(At, () => ("fixture", 20, 10d, 5d, 2d, 1d));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Measured, fact.Trust);
        Assert.Equal(2d, fact.NumericValue);
        Assert.Contains("p50 10 ms・p95 5 ms・抖動 2 ms", fact.Value);
        Assert.Contains("損失 " + 1d.ToString("P1"), fact.Value);
    }

    private static IReadOnlyList<HardwareFact> CollectWith(DeepBenchSecondWaveFactsService.JitterProbe jitter, int[] calls)
        => DeepBenchSecondWaveFactsService.Collect(At,
            thermResp: () => { calls[0]++; return null; },
            pFreq: () => { calls[1]++; return null; },
            vdroop: () => { calls[2]++; return null; },
            memHold: () => { calls[3]++; return null; },
            battery: () => { calls[4]++; return null; },
            ups: () => { calls[5]++; return null; },
            pktLoss: () => { calls[6]++; return null; },
            rawPack: () => { calls[7]++; return null; },
            matrix: () => { calls[8]++; return null; },
            nightly: () => { calls[9]++; return null; },
            jitter: () => { calls[10]++; return jitter(); });

    [Theory]
    [InlineData("zero-samples")]
    [InlineData("nonfinite-text")]
    [InlineData("valid-zero")]
    public void ControlledCollectKeepsElevenKeysAndSnapshotJsonRetainsTheJitterState(string scenario)
    {
        DeepBenchSecondWaveFactsService.JitterProbe probe = scenario switch
        {
            "zero-samples" => () => ("fixture", 0, 0d, 0d, 0d, 0d),
            "nonfinite-text" => () => ("fixture", 20, double.NaN, 20d, 2d, 0d),
            "valid-zero" => () => ("fixture", 20, 0d, 0d, 0d, 0d),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };
        var calls = new int[11];
        var facts = CollectWith(probe, calls);
        Assert.Equal(Keys, facts.Select(f => f.Key).ToArray());
        Assert.All(calls, count => Assert.Equal(1, count));
        var fact = facts.Single(f => f.Key == "tu.jitter");
        if (scenario == "zero-samples") Invalid(fact, SampleReason);
        else if (scenario == "nonfinite-text") Invalid(fact, ScalarReason("p50"));
        else
        {
            Assert.Equal(FactAvailability.Present, fact.Availability);
            Assert.Equal(0d, fact.NumericValue);
        }

        var snapshot = HardwareSnapshotService.Create("fixture-jitter-summary", facts, includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        Assert.Equal(11, snapshot.Facts.Count);
        var saved = snapshot.Facts.Single(f => f.Key == fact.Key);
        Assert.Equal(fact.Value, saved.Value);
        Assert.Equal(fact.Unit, saved.Unit);
        Assert.Equal(fact.Source, saved.Source);
        Assert.Equal(fact.Trust, saved.Trust);
        Assert.Equal(fact.Availability, saved.Availability);
        Assert.Equal(fact.NumericValue, saved.NumericValue);
        Assert.Equal(fact.UnavailableReason, saved.UnavailableReason);
        string serialized = HardwareSnapshotService.ToJson(snapshot);
        Assert.DoesNotContain("NaN", serialized);
        Assert.DoesNotContain("Infinity", serialized);
        using var json = JsonDocument.Parse(serialized);
        var row = json.RootElement.GetProperty("facts").EnumerateArray()
            .Single(x => x.GetProperty("key").GetString() == fact.Key);
        Assert.Equal(fact.Value, row.GetProperty("value").GetString());
        Assert.Equal(fact.Unit, row.GetProperty("unit").GetString());
        Assert.Equal(fact.Source, row.GetProperty("source").GetString());
        Assert.Equal(fact.Trust.ToString(), row.GetProperty("trust").GetString());
        if (fact.Availability == FactAvailability.Present)
        {
            Assert.False(row.TryGetProperty("availability", out _));
            Assert.False(row.TryGetProperty("unavailableReason", out _));
            Assert.Equal(0d, row.GetProperty("numericValue").GetDouble());
        }
        else
        {
            Assert.Equal("ReadError", row.GetProperty("availability").GetString());
            Assert.Equal(fact.UnavailableReason, row.GetProperty("unavailableReason").GetString());
            Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
        }
    }
}

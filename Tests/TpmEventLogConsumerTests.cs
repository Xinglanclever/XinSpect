using Xunit;

namespace XinSpect.Tests;

/// <summary>Unrun injected consumer cases for the actual parser path; no native calls.</summary>
public class TpmEventLogConsumerTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);

    private static IReadOnlyList<HardwareFact> Facts(byte[] log) => TpmFactsService.Collect(At,
        createContext: () => (nint)1, submit: (_, _) => (1u, [], 0u), readLog: _ => log);

    [Fact]
    public void LiteralLogReachesRealSummaryHistogramAndTypesConsumers()
    {
        var facts = Facts(TpmEventLogFixture.CompleteBoth());
        var summary = Assert.Single(facts, f => f.Key == "tpm.tcg_log");
        Assert.Equal(FactAvailability.Present, summary.Availability);
        Assert.Equal(3, summary.NumericValue); // Includes SpecID metadata.
        Assert.Contains("PCR 覆蓋 0、2、7", summary.Value);
        Assert.Equal(3, Assert.Single(facts, f => f.Key == TpmLogFactsService.SummaryKey).NumericValue);
        Assert.Equal(3, Assert.Single(facts, f => f.Key == TpmLogFactsService.HistogramKey).NumericValue);
        Assert.Equal(1, Assert.Single(facts, f => f.Key == "tpm.ev.type.3").NumericValue);
        Assert.Equal(1, Assert.Single(facts, f => f.Key == "tpm.ev.type.4").NumericValue);
        Assert.Equal(1, Assert.Single(facts, f => f.Key == "tpm.ev.type.2147483655").NumericValue);
    }

    [Theory]
    [InlineData(false, FactAvailability.ReadError)]
    [InlineData(true, FactAvailability.NotSupported)]
    public void EmptyFailedWalkPropagatesClassificationThroughEverySummary(bool unsupported, FactAvailability expected)
    {
        var log = unsupported ? TpmEventLogFixture.SpecIdSha256() : new byte[31];
        if (unsupported) log[32] = 0x58;
        var facts = Facts(log);
        foreach (string key in new[] { "tpm.tcg_log", TpmLogFactsService.SummaryKey, TpmLogFactsService.HistogramKey, TpmEventTypesFactsService.TypesKey })
        {
            var fact = Assert.Single(facts, f => f.Key == key);
            Assert.Equal(expected, fact.Availability);
            Assert.Null(fact.NumericValue);
            Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
        }
        Assert.DoesNotContain(facts, f => f.Key.StartsWith("tpm.ev.type."));
    }

    [Fact]
    public void MalformedTailKeepsExplicitPartialStatisticsButNotCompleteLogCount()
    {
        var facts = Facts(TpmEventLogFixture.CompleteBoth()[..^1]);
        var summary = Assert.Single(facts, f => f.Key == "tpm.tcg_log");
        Assert.Equal(FactAvailability.ReadError, summary.Availability);
        Assert.Null(summary.NumericValue);
        Assert.Contains("2 筆完整事件", summary.Value);
        var partial = Assert.Single(facts, f => f.Key == TpmLogFactsService.SummaryKey);
        Assert.Equal(FactAvailability.Present, partial.Availability);
        Assert.Equal(2, partial.NumericValue);
        Assert.Contains("走到哪算到哪", partial.Value);
        Assert.Null(partial.UnavailableReason); // Present model appends context to Value, then clears reason.
        Assert.Contains("走到哪算到哪", Assert.Single(facts, f => f.Key == TpmEventTypesFactsService.TypesKey).Value);
        Assert.DoesNotContain(facts, f => f.Key == "tpm.ev.type.2147483655");
    }

    [Theory]
    [InlineData(false, FactAvailability.ReadError)]
    [InlineData(true, FactAvailability.NotSupported)]
    public void FailedWalkNeverReadsPcrOrPublishesPrefixMatch(bool unsupported, FactAvailability expected)
    {
        var log = unsupported ? TpmEventLogFixture.SpecIdSha256() : TpmEventLogFixture.CompleteSha256().Concat(new byte[] { 1 }).ToArray();
        if (unsupported) log[53] = 3;
        int submits = 0;
        var facts = TpmReplayFactsService.Collect(At, createContext: () => (nint)1,
            submit: (_, _) => { submits++; throw new InvalidOperationException("A failed walk must not reach TPM submit"); }, readLog: _ => log);
        Assert.Equal(0, submits);
        var summary = Assert.Single(facts);
        Assert.Equal(TpmReplayFactsService.SummaryKey, summary.Key);
        Assert.Equal(expected, summary.Availability);
        Assert.Null(summary.NumericValue);
        Assert.False(string.IsNullOrWhiteSpace(summary.Value));
        Assert.Contains("未執行 PCR 比對", summary.UnavailableReason);
    }

    [Fact]
    public void CompleteLiteralLogUsesIndependentPcr1AnswerAndNeverExtendsSpecMetadata()
    {
        var answer = Convert.FromHexString("993C8C46DD00FB6594E11C6D5F847443B481512DB06CA290457290E52F3FC6A3");
        int submits = 0;
        var facts = TpmReplayFactsService.Collect(At, createContext: () => (nint)1,
            submit: (_, cmd) =>
            {
                submits++;
                Assert.Equal(new byte[] { 0x80, 0x01, 0, 0, 0, 20, 0, 0, 1, 0x7E, 0, 0, 0, 1, 0, 0x0B, 3, 2, 0, 0 }, cmd);
                var response = TpmWireFixture.Pcr(answer, 1); return (0u, response, (uint)response.Length);
            }, readLog: _ => TpmEventLogFixture.CompleteSha256());
        Assert.Equal(1, submits);
        var summary = Assert.Single(facts, f => f.Key == TpmReplayFactsService.SummaryKey);
        Assert.Equal(FactAvailability.Present, summary.Availability);
        Assert.Equal(1, summary.NumericValue);
        Assert.Contains("事件 2 個", summary.Value);
        Assert.Contains("既有重放模型", summary.Value);
        Assert.Contains("未獨立驗證", summary.Value);
        Assert.Equal(FactAvailability.NotApplicable, Assert.Single(facts, f => f.Key == "tpm.replay.pcr.sha256.0").Availability);
        Assert.Contains("SHA-256 一致", Assert.Single(facts, f => f.Key == "tpm.replay.pcr.sha256.1").Value);
    }
}

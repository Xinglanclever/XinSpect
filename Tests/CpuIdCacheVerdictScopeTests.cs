using Xunit;

namespace XinSpect.Tests;

public sealed class CpuIdCacheVerdictScopeTests
{
    private static VerifyFact Fact(FactId id, double? value) => new(id, FactCatalog.Name(id),
        value?.ToString() ?? "整機範圍未核實；保留局部描述元", value, "", FactSource.Derived,
        "Synthetic caller observation; no verified cache domains/model reference", false, FactTrust.Derived, DateTime.UnixEpoch);

    private static VerifyFact[] Facts(double? l3 = 25952256, double? l2 = 18874368,
        double? cores = 18, double? hybrid = 0)
        => [Fact(FactId.CpuL3Bytes, l3), Fact(FactId.CpuL2TotalBytes, l2),
            Fact(FactId.CpuPhysicalCores, cores), Fact(FactId.CpuIsHybrid, hybrid)];

    private static void UnreadWithEvidence(VerifyFact[] facts)
    {
        var finding = VerifyEngine.Run(new VerifyFacts(facts)).Single(f => f.Id == "R-CPU-03");
        Assert.Equal(VerifyVerdict.Unread, finding.Verdict);
        Assert.Equal(Severity.Neutral, finding.Severity);
        Assert.Equal(facts, finding.Evidence);
        Assert.False(string.IsNullOrWhiteSpace(finding.Explanation));
    }

    [Theory]
    [InlineData(FactId.CpuL3Bytes)]
    [InlineData(FactId.CpuL2TotalBytes)]
    [InlineData(FactId.CpuPhysicalCores)]
    [InlineData(FactId.CpuIsHybrid)]
    public void MissingNumericCoverageIsUnreadAndKeepsTheObservedEvidence(FactId id)
    {
        var facts = Facts();
        int index = Array.FindIndex(facts, f => f.Id == id);
        facts[index] = Fact(id, null);
        UnreadWithEvidence(facts);
    }

    [Theory]
    [InlineData(FactId.CpuL3Bytes, double.NaN)]
    [InlineData(FactId.CpuL2TotalBytes, double.PositiveInfinity)]
    [InlineData(FactId.CpuL3Bytes, -1)]
    [InlineData(FactId.CpuPhysicalCores, 0)]
    [InlineData(FactId.CpuPhysicalCores, 1.5)]
    [InlineData(FactId.CpuIsHybrid, 2)]
    public void InvalidNumbersNeverBecomeAnAuthenticityVerdict(FactId id, double value)
    {
        var facts = Facts();
        int index = Array.FindIndex(facts, f => f.Id == id);
        facts[index] = Fact(id, value);
        UnreadWithEvidence(facts);
    }

    [Theory]
    [InlineData(25952256, 18874368, 18, 0)]
    [InlineData(0, 18874368, 18, 0)]
    [InlineData(25952256, 10000000, 18, 0)]
    [InlineData(0, 18874368, 18, 1)]
    [InlineData(25952256, 10000000, 18, 1)]
    public void NumericTotalsWithoutDomainAndModelEvidenceCannotProveAnomalyOrMatch(
        double l3, double l2, double cores, double hybrid)
        => UnreadWithEvidence(Facts(l3, l2, cores, hybrid));
}

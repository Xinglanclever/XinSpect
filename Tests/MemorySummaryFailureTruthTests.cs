using System.IO;
using Xunit;

namespace XinSpect.Tests;

// Same public/internal call signatures as the original source, so negative control needs no test rewrite.
// All source failures are offline fixtures; the default path is exercised while a fixture owns single-flight.
public sealed class MemorySummaryFailureTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    private static PhysicalMemoryRawRow Row(int? configured = 4400, int nominal = 5600, string vendor = "B")
        => new(field => field switch
        {
            "Manufacturer" => vendor,
            "Speed" => nominal,
            "ConfiguredClockSpeed" => configured,
            "SMBIOSMemoryType" => 26,
            "Capacity" => 8UL * 1024 * 1024 * 1024,
            _ => throw new InvalidOperationException("unexpected fixture column"),
        });

    private static IReadOnlyList<HardwareFact> Governance(DateTimeOffset at,
        PlatformGovernanceFactsService.MixMatchState summary)
        => [PlatformGovernanceFactsService.MixMatchFact(at, () => summary)];

    private static PlatformGovernanceFactsService.PublicationBatch Batch(PhysicalMemorySnapshot snapshot)
        => PlatformGovernanceFactsService.CollectPublicationBatch(At, () => snapshot, Governance);

    private static HardwareFact Summary(PlatformGovernanceFactsService.PublicationBatch batch)
        => Assert.Single(batch.GovernanceFacts, f => f.Key == PlatformGovernanceFactsService.MixMatchKey);

    private static IEnumerable<PhysicalMemoryRawRow> Partial(bool denied)
    {
        yield return Row(4400, 4800, "A");
        yield return Row(4400, 5600, "B");
        if (denied) throw new UnauthorizedAccessException("SECRET-FAILURE");
        throw new IOException("SECRET-FAILURE");
    }

    [Theory]
    [InlineData(false, FactAvailability.ReadError)]
    [InlineData(true, FactAvailability.InsufficientPrivilege)]
    public void FailureBeforeFirstRowCannotPublishSuccessfulZeroAndPreservesProducerOrder(
        bool denied, FactAvailability expected)
    {
        var snapshot = PhysicalMemorySnapshotSource.ReadRows(() => denied
            ? throw new UnauthorizedAccessException("SECRET-FAILURE")
            : throw new IOException("SECRET-FAILURE"));
        var before = new HardwareFact("fixture.before", "fixture", "before", "unchanged", "", "fixture",
            FactTrustLevel.Reported, false, At, 7);
        var after = before with { Key = "fixture.after", NumericValue = 9 };
        int reads = 0, governanceCalls = 0;
        var batch = PlatformGovernanceFactsService.CollectPublicationBatch(At,
            () => { reads++; return snapshot; }, (at, legacy) =>
            {
                governanceCalls++;
                Assert.Equal(new PlatformGovernanceFactsService.MixMatchState(0, 0, 0, 0), legacy);
                return [before, PlatformGovernanceFactsService.MixMatchFact(at, () => legacy), after];
            });
        Assert.Equal(1, reads);
        Assert.Equal(1, governanceCalls);
        Assert.False(batch.MemoryReadComplete);
        Assert.Equal(new[] { "fixture.before", PlatformGovernanceFactsService.MixMatchKey, "fixture.after" },
            batch.GovernanceFacts.Select(f => f.Key));
        Assert.Same(before, batch.GovernanceFacts[0]);
        Assert.Same(after, batch.GovernanceFacts[2]);
        var summary = Summary(batch);
        Assert.Equal(expected, summary.Availability);
        Assert.Null(summary.NumericValue);
        Assert.Equal("", summary.Value);
        Assert.Equal(FactTrustLevel.Unknown, summary.Trust);
        Assert.Equal(snapshot.Reason, summary.UnavailableReason);
        Assert.DoesNotContain("SECRET-FAILURE", summary.UnavailableReason);
        Assert.Equal(expected, Assert.Single(batch.MemoryTimingFacts).Availability);
    }

    [Theory]
    [InlineData(false, FactAvailability.ReadError)]
    [InlineData(true, FactAvailability.InsufficientPrivilege)]
    public void PartialEnumerationPreservesActualLegacyCountersWithoutCertifyingWholeMachine(
        bool denied, FactAvailability expected)
    {
        var snapshot = PhysicalMemorySnapshotSource.ReadRows(() => Partial(denied));
        Assert.Equal(new PlatformGovernanceFactsService.MixMatchState(2, 2, 0, 800), snapshot.LegacySummary);
        var summary = Summary(Batch(snapshot));
        Assert.Equal(expected, summary.Availability);
        Assert.Null(summary.NumericValue);
        Assert.Contains("模組 2、製造商 2 家、批次跨度 0、速度跨度 800", summary.Value);
        Assert.Contains("不代表全機", summary.Value);
        Assert.Equal(snapshot.Reason, summary.UnavailableReason);
        Assert.DoesNotContain("SECRET-FAILURE", summary.UnavailableReason);
    }

    [Fact]
    public void NominalFieldFailureRetainsTheOriginalIncrementAndManufacturerEvidenceAsPartialOnly()
    {
        var bad = new PhysicalMemoryRawRow(field => field switch
        {
            "Manufacturer" => "A",
            "Speed" => "not a nominal speed",
            _ => throw new InvalidOperationException("must not consume new fields"),
        });
        var snapshot = PhysicalMemorySnapshotSource.ReadRows(() => new[] { bad, Row() });
        Assert.Equal(new PlatformGovernanceFactsService.MixMatchState(1, 1, 0, 0), snapshot.LegacySummary);
        var summary = Summary(Batch(snapshot));
        Assert.Equal(FactAvailability.ReadError, summary.Availability);
        Assert.Null(summary.NumericValue);
        Assert.Contains("模組 1、製造商 1 家", summary.Value);
        Assert.Contains("FormatException", summary.UnavailableReason);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(3200)]
    public void MissingOrMixedConfiguredRateDoesNotInvalidateCompleteNominalSummary(int? firstRate)
    {
        var snapshot = PhysicalMemorySnapshotSource.ReadRows(() =>
            new[] { Row(firstRate, 4800, "A"), Row(4400, 5600, "B") });
        Assert.True(snapshot.Complete);
        var batch = Batch(snapshot);
        var summary = Summary(batch);
        Assert.Equal(FactAvailability.Present, summary.Availability);
        Assert.Equal(2.0, summary.NumericValue);
        Assert.Equal(FactTrustLevel.Reported, summary.Trust);
        Assert.Contains("速度跨度 800", summary.Value);
        Assert.Null(summary.UnavailableReason);
        Assert.Equal(FactAvailability.Unknown, Assert.Single(batch.MemoryTimingFacts).Availability);
    }

    [Fact]
    public void NewFieldFailureKeepsNominalEvidenceButCannotPublishAnOverallSuccessfulBatch()
    {
        var valid = Row(4400, 4800, "A");
        var bad = new PhysicalMemoryRawRow(field => field == "ConfiguredClockSpeed"
            ? throw new FormatException("SECRET-FIELD") : valid.Read(field));
        var snapshot = PhysicalMemorySnapshotSource.ReadRows(() => new[] { bad, Row() });
        var summary = Summary(Batch(snapshot));
        Assert.Equal(FactAvailability.ReadError, summary.Availability);
        Assert.Null(summary.NumericValue);
        Assert.Contains("模組 2、製造商 2 家、批次跨度 0、速度跨度 800", summary.Value);
        Assert.DoesNotContain("SECRET-FIELD", summary.UnavailableReason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TimeoutAndBlockedDefaultReadNeverPublishSuccessfulZero(bool defaultRead)
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        Thread? worker = null;
        IEnumerable<PhysicalMemoryRawRow> Blocking()
        {
            worker = Thread.CurrentThread;
            entered.Set();
            if (!release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("fixture release");
            yield return Row();
        }
        try
        {
            var timedOut = PhysicalMemorySnapshotSource.ReadBounded(Blocking, 100);
            Assert.True(entered.Wait(TimeSpan.FromSeconds(5)));
            Assert.False(timedOut.Complete);
            var summary = defaultRead ? PlatformGovernanceFactsService.MixMatchFact(At) : Summary(Batch(timedOut));
            Assert.Equal(FactAvailability.ReadError, summary.Availability);
            Assert.Null(summary.NumericValue);
            Assert.Equal("", summary.Value);
            Assert.Contains(defaultRead ? "未重發查詢" : "逾時", summary.UnavailableReason);
        }
        finally
        {
            release.Set();
            if (worker is not null) Assert.True(worker.Join(TimeSpan.FromSeconds(5)));
        }
    }

    [Fact]
    public void EvidenceLabAllFactsPreservesFailedSummaryStateAndPartialEvidence()
    {
        var lab = new EvidenceLabService();
        var snapshot = PhysicalMemorySnapshotSource.ReadRows(() => Partial(false));
        var lease = lab.BeginPlatformGovernanceCollection(0, CancellationToken.None);
        Assert.False(lab.CollectPlatformGovernance(lease, () => Batch(snapshot)));
        var summary = Assert.Single(lab.AllFacts, f => f.Key == PlatformGovernanceFactsService.MixMatchKey);
        Assert.Equal(FactAvailability.ReadError, summary.Availability);
        Assert.Null(summary.NumericValue);
        Assert.Contains("模組 2、製造商 2 家", summary.Value);
        Assert.Same(Assert.Single(lab.PlatformGovernanceFacts), summary);
    }
}

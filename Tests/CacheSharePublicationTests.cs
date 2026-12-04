using System.Collections;
using System.ComponentModel;
using System.Security;
using System.Text.Json;
using Xunit;

namespace XinSpect.Tests;

// The fixtures exercise the original public publication API without native CPUID or affinity changes.
public sealed class CacheSharePublicationTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    // Missing validation used to turn malformed provider data into a Present count.
    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    [InlineData(long.MinValue)]
    public void NonpositiveCapacityCannotBecomeAPresentCache(long bytes)
        => AssertUnavailable(AdvancedSupplementFactsService.CacheShareFact(At,
            () => [new("L3 統一", bytes, 2, false)]), FactAvailability.ReadError);

    [Theory]
    [InlineData(0u)]
    [InlineData(4097u)]
    [InlineData(uint.MaxValue)]
    public void SharingMustFitTheDefinedTwelveBitPlusOneField(uint sharing)
        => AssertUnavailable(AdvancedSupplementFactsService.CacheShareFact(At,
            () => [new("L3 統一", 32L * 1024 * 1024, sharing, true)]), FactAvailability.ReadError);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t")]
    public void UnidentifiedRowsCannotBecomePresent(string? label)
        => AssertUnavailable(AdvancedSupplementFactsService.CacheShareFact(At,
            () => [new(label!, 1024, 2, false)]), FactAvailability.ReadError);

    [Fact]
    public void NullRowIsAReadErrorInsteadOfAnEscapingNullReference()
        => AssertUnavailable(AdvancedSupplementFactsService.CacheShareFact(At,
            () => [null!]), FactAvailability.ReadError);

    [Fact]
    public void OneMalformedRowCannotHideInsideAnOtherwiseUsableCount()
        => AssertUnavailable(AdvancedSupplementFactsService.CacheShareFact(At,
            () => [new("L2 統一", 1024 * 1024, 2, false), new("L3 統一", 0, 4, true)]), FactAvailability.ReadError);

    [Fact]
    public void DescriptorBudgetRejectsSixtyFiveRowsInsteadOfClaimingCompleteSuccess()
        => AssertUnavailable(AdvancedSupplementFactsService.CacheShareFact(At,
            () => Enumerable.Repeat(new AdvancedSupplementFactsService.CacheShareRow("L2 統一", 1024, 2, false), 65).ToArray()),
            FactAvailability.ReadError);

    public static IEnumerable<object[]> Failures()
    {
        yield return [new UnauthorizedAccessException("private-fixture"), FactAvailability.InsufficientPrivilege];
        yield return [new SecurityException("private-fixture"), FactAvailability.InsufficientPrivilege];
        yield return [new Win32Exception(5, "private-fixture"), FactAvailability.InsufficientPrivilege];
        yield return [new Win32Exception(13, "private-fixture"), FactAvailability.ReadError];
        yield return [new InvalidOperationException("private-fixture"), FactAvailability.ReadError];
        yield return [new OperationCanceledException("private-fixture"), FactAvailability.ReadError];
        yield return [new InvalidOperationException("private-fixture", new UnauthorizedAccessException()), FactAvailability.ReadError];
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public void ProviderFailureDoesNotBecomeUnsupportedOrExposePrivateDiagnostics(Exception error, FactAvailability expected)
    {
        int calls = 0;
        var fact = AdvancedSupplementFactsService.CacheShareFact(At, () => { calls++; throw error; });
        Assert.Equal(1, calls);
        AssertUnavailable(fact, expected);
        Assert.DoesNotContain("private-fixture", fact.UnavailableReason);
    }

    [Fact]
    public void FailedEnumerationIsPartOfTheReadAndMustNotEscape()
        => AssertUnavailable(AdvancedSupplementFactsService.CacheShareFact(At,
            () => new BrokenRows()), FactAvailability.ReadError);

    [Fact]
    public void ValidDescriptorsKeepIndividualCapacitiesAndReportedProviderScope()
    {
        int calls = 0;
        var fact = AdvancedSupplementFactsService.CacheShareFact(At, () =>
        {
            calls++;
            return [new("L3 統一", 32L * 1024 * 1024, 64, true), new("L3 統一", 16L * 1024 * 1024, 32, false)];
        });
        Assert.Equal(1, calls);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Contains("呼叫端", fact.Source);
        Assert.Equal(2d, fact.NumericValue);
        Assert.Contains("32 MiB", fact.Value);
        Assert.Contains("16 MiB", fact.Value);
        Assert.DoesNotContain("48 MiB", fact.Value);
        Assert.Contains("不是實際核心數", fact.Value);
        Assert.Contains("整機總量", fact.Value);
        Assert.Null(fact.UnavailableReason);
        var snapshot = HardwareSnapshotService.Create("cache-share-fixture", [fact], includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        using var json = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        Assert.Contains("Reported", json.RootElement.GetRawText());
    }

    [Fact]
    public void MaximumDefinedSharingAndLargePositiveCapacityAreKeptWithoutAnInventedCeiling()
    {
        var fact = AdvancedSupplementFactsService.CacheShareFact(At,
            () => [new("L3 統一", long.MaxValue, 4096, true)]);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(1d, fact.NumericValue);
        Assert.Contains("最多 4096 邏輯處理器", fact.Value);
    }

    [Fact]
    public void NullUnsupportedAndSuccessfulEmptyRemainDifferentUnavailableStates()
    {
        AssertUnavailable(AdvancedSupplementFactsService.CacheShareFact(At, () => null), FactAvailability.NotSupported);
        var empty = AdvancedSupplementFactsService.CacheShareFact(At, () => []);
        AssertUnavailable(empty, FactAvailability.NotApplicable);
        Assert.Contains("0 是值", empty.UnavailableReason);
    }

    private static void AssertUnavailable(HardwareFact fact, FactAvailability state)
    {
        Assert.Equal(state, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
        Assert.Equal(At, fact.MeasuredAtUtc);
        var snapshot = HardwareSnapshotService.Create("cache-share-fixture", [fact], includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
    }

    private sealed class BrokenRows : IReadOnlyList<AdvancedSupplementFactsService.CacheShareRow>
    {
        public int Count => 1;
        public AdvancedSupplementFactsService.CacheShareRow this[int index] => throw new InvalidOperationException("private-fixture");
        public IEnumerator<AdvancedSupplementFactsService.CacheShareRow> GetEnumerator() => throw new InvalidOperationException("private-fixture");
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

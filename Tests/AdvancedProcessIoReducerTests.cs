using System.ComponentModel;
using System.IO;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Candidate-only seams: stage after source for strict field, budget and ownership checks.</summary>
public sealed class AdvancedProcessIoReducerTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NativeQueryUsesDocumentedCumulativeProcessProperties()
    {
        Assert.Equal("SELECT Name, ReadTransferCount, WriteTransferCount FROM Win32_Process", AdvancedSupplementFactsService.ProcessIoQuery);
        Assert.DoesNotContain("PerfFormattedData", AdvancedSupplementFactsService.ProcessIoQuery);
    }

    [Fact]
    public void NativeEnumerationUsesTheDeclaredCooperativeTimeoutOptions()
    {
        var options = AdvancedSupplementFactsService.CreateProcessIoEnumerationOptions();
        Assert.True(options.ReturnImmediately);
        Assert.False(options.Rewindable);
        Assert.Equal(AdvancedSupplementFactsService.ProcessIoTimeBudget, options.Timeout);
    }

    [Fact]
    public void ExactCimUInt64FieldsPreserveZeroAndRepresentableMaximum()
    {
        var row = AdvancedSupplementFactsService.ParseProcessIoRow("p", 0UL, (ulong)long.MaxValue);
        Assert.Equal(new AdvancedSupplementFactsService.DiskIoSource("p", 0, long.MaxValue), row);
        Assert.Equal(new AdvancedSupplementFactsService.DiskIoSource("_Total", 1, 2),
            AdvancedSupplementFactsService.ParseProcessIoRow("_Total", 1UL, 2UL));
    }

    public static IEnumerable<object?[]> InvalidCounters()
    {
        object?[] invalid = [null, 0, 0U, 0L, -1L, "0", 0d, double.NaN, double.PositiveInfinity, false, decimal.Zero, ulong.MaxValue];
        foreach (object? field in invalid)
        {
            yield return [field, 0UL];
            yield return [0UL, field];
        }
    }

    [Theory]
    [MemberData(nameof(InvalidCounters))]
    public void WrongCimTypeOrUnrepresentableCounterIsNeverZero(object? read, object? write)
        => Assert.Throws<InvalidDataException>(() => AdvancedSupplementFactsService.ParseProcessIoRow("p", read, write));

    [Fact]
    public void MissingOrNonStringIdentityRejectsTheWholeRow()
    {
        foreach (object? name in new object?[] { null, "", " ", 42 })
            Assert.Throws<InvalidDataException>(() => AdvancedSupplementFactsService.ParseProcessIoRow(name, 0UL, 0UL));
    }

    [Fact]
    public void RowLimitAcceptsExactlyTheLimitButRejectsNextWithoutReadingIt()
    {
        int moves = 0, reads = 0;
        var rows = AdvancedSupplementFactsService.ReadProcessIoRows(
            () => ++moves <= AdvancedSupplementFactsService.ProcessIoRowLimit,
            () => { reads++; return new("p", 0, 0); }, () => TimeSpan.Zero);
        Assert.Equal(AdvancedSupplementFactsService.ProcessIoRowLimit, rows.Count);
        Assert.Equal(rows.Count, reads);
        Assert.Equal(rows.Count + 1, moves);
        moves = reads = 0;
        Assert.Throws<InvalidDataException>(() => AdvancedSupplementFactsService.ReadProcessIoRows(
            () => { moves++; return true; },
            () => { reads++; return new("p", 0, 0); }, () => TimeSpan.Zero));
        Assert.Equal(AdvancedSupplementFactsService.ProcessIoRowLimit + 1, moves);
        Assert.Equal(AdvancedSupplementFactsService.ProcessIoRowLimit, reads);
    }

    [Fact]
    public void ExpiredBudgetDoesNotStartEnumeration()
    {
        int moves = 0;
        Assert.Throws<TimeoutException>(() => AdvancedSupplementFactsService.ReadProcessIoRows(
            () => { moves++; return true; }, () => new("p", 0, 0),
            () => AdvancedSupplementFactsService.ProcessIoTimeBudget));
        Assert.Equal(0, moves);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BudgetIsCheckedAfterMoveNextEvenWhenEnumerationEnds(bool hasRow)
    {
        bool moved = false;
        int reads = 0;
        Assert.Throws<TimeoutException>(() => AdvancedSupplementFactsService.ReadProcessIoRows(
            () => { moved = true; return hasRow; },
            () => { reads++; return new("p", 0, 0); },
            () => moved ? AdvancedSupplementFactsService.ProcessIoTimeBudget : TimeSpan.Zero));
        Assert.Equal(0, reads);
    }

    [Fact]
    public void BudgetIsCheckedAfterCurrentAndPartialRowsAreNotReturned()
    {
        bool read = false;
        Assert.Throws<TimeoutException>(() => AdvancedSupplementFactsService.ReadProcessIoRows(() => true,
            () => { read = true; return new("p", 0, 0); },
            () => read ? AdvancedSupplementFactsService.ProcessIoTimeBudget : TimeSpan.Zero));
    }

    [Fact]
    public void ResourcePrimaryAndCleanupAreRetainedAsSeparateExceptions()
    {
        var primary = new UnauthorizedAccessException();
        var cleanup = new IOException();
        var resource = new Resource(cleanup);
        var error = Assert.Throws<AdvancedSupplementFactsService.ProcessIoReadFailure>(() =>
            AdvancedSupplementFactsService.WithProcessIoResource<Resource, int>(() => resource, _ => throw primary));
        Assert.Same(primary, error.Primary);
        Assert.Same(cleanup, error.Cleanup);
        Assert.Equal(1, resource.Disposals);
    }

    [Fact]
    public void BudgetIsCheckedAfterSuccessfulFinalResourceCleanup()
    {
        TimeSpan elapsed = TimeSpan.Zero;
        var resource = new Resource(null, () => elapsed = AdvancedSupplementFactsService.ProcessIoTimeBudget);
        var fact = AdvancedSupplementFactsService.DiskIoFact(At, () =>
            AdvancedSupplementFactsService.WithProcessIoResourceAndBudget<Resource, IReadOnlyList<AdvancedSupplementFactsService.DiskIoSource>>(
                () => resource, _ => [new("p", 1, 1)], () => elapsed));
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Equal(1, resource.Disposals);
    }

    [Fact]
    public void EveryNestedResourceDisposesAndPrimaryDenialSurvivesAllCleanupErrors()
    {
        var row = new Resource(new IOException());
        var iterator = new Resource(new IOException());
        var collection = new Resource(new IOException());
        var searcher = new Resource(new IOException());
        var fact = AdvancedSupplementFactsService.DiskIoFact(At, () =>
            AdvancedSupplementFactsService.WithProcessIoResource(() => searcher, acquiredSearcher =>
                AdvancedSupplementFactsService.WithProcessIoResource(() => collection, acquiredCollection =>
                    AdvancedSupplementFactsService.WithProcessIoResource(() => iterator, acquiredIterator =>
                        AdvancedSupplementFactsService.WithProcessIoResource<Resource, IReadOnlyList<AdvancedSupplementFactsService.DiskIoSource>>(
                            () => row, acquiredRow => throw new Win32Exception(5))))));
        Assert.Equal(FactAvailability.InsufficientPrivilege, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("清理失敗", fact.UnavailableReason);
        Assert.All(new[] { row, iterator, collection, searcher }, r => Assert.Equal(1, r.Disposals));
    }

    [Fact]
    public void CleanupOnlyFailureCannotBecomePrivilegeOrSuccess()
    {
        var row = new Resource(new UnauthorizedAccessException());
        var fact = AdvancedSupplementFactsService.DiskIoFact(At, () =>
            AdvancedSupplementFactsService.WithProcessIoResource<Resource, IReadOnlyList<AdvancedSupplementFactsService.DiskIoSource>>(
                () => row, _ => []));
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("清理失敗", fact.UnavailableReason);
    }

    [Fact]
    public void AcquisitionFailureDoesNotDisposeAResourceThatWasNeverAcquired()
    {
        bool read = false;
        var error = Assert.Throws<AdvancedSupplementFactsService.ProcessIoReadFailure>(() =>
            AdvancedSupplementFactsService.WithProcessIoResource<Resource, int>(
                () => throw new UnauthorizedAccessException(), _ => { read = true; return 0; }));
        Assert.IsType<UnauthorizedAccessException>(error.Primary);
        Assert.Null(error.Cleanup);
        Assert.False(read);
    }

    private sealed class Resource(Exception? cleanup, Action? onDispose = null) : IDisposable
    {
        internal int Disposals;
        public void Dispose()
        {
            Disposals++;
            onDispose?.Invoke();
            if (cleanup is not null) throw cleanup;
        }
    }
}

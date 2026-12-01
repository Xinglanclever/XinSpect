using System.Collections;
using System.IO;
using System.ComponentModel;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using Xunit;

namespace XinSpect.Tests;

// Candidate-only internal seam tests. Exclude this file from original-source negative controls.
// The production reader calls the same reducer; these fixtures do not query WMI.
public sealed class RecoveryProcessIoReaderTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 1, 0, 0, TimeSpan.Zero);

    [Fact]
    public void MixedNonnegativeIntegralCountersAreSummedOnceWithoutRatesOrNames()
    {
        (object? ReadBytes, object? WriteBytes)[] rows = [(1UL, 2UL), (3L, 4L), (5U, 6), (0, 0UL)];
        var state = RecoveryInventoryFactsService.SummarizeProcessIoRows(rows);
        Assert.Equal(new RecoveryInventoryFactsService.ProcessIoState(4, 4, 21), state);
        var fact = RecoveryInventoryFactsService.ProcessIoFact(At, () => state);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(21d, fact.NumericValue);
    }

    [Fact]
    public void EmptyCompletedEnumerationIsNotKnownZeroWithoutAnySamples()
    {
        var state = RecoveryInventoryFactsService.SummarizeProcessIoRows(Array.Empty<(object?, object?)>());
        Assert.Equal(new RecoveryInventoryFactsService.ProcessIoState(0, 0, 0), state);
        var fact = RecoveryInventoryFactsService.ProcessIoFact(At, () => state);
        Assert.Equal(FactAvailability.Unknown, fact.Availability);
        Assert.Null(fact.NumericValue);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void MissingMalformedNegativeOrOutOfRangeCountersAreNotCoercedToZero(int kind)
    {
        object? invalid = kind switch
        {
            0 => null,
            1 => "12",
            2 => 1.25,
            3 => true,
            4 => -1L,
            5 => ulong.MaxValue,
            6 => double.NaN,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        foreach (bool badRead in new[] { false, true })
        {
            (object?, object?)[] rows = [(1UL, 2UL), badRead ? (invalid, 3UL) : (3UL, invalid)];
            var fact = RecoveryInventoryFactsService.ProcessIoFact(At,
                () => RecoveryInventoryFactsService.SummarizeProcessIoRows(rows));
            Assert.Equal(FactAvailability.ReadError, fact.Availability);
            Assert.Null(fact.NumericValue);
            Assert.DoesNotContain("累計讀寫 I/O 3", fact.Value);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PerRowOrBatchInt64OverflowDoesNotWrapToSuccess(bool acrossRows)
    {
        (object?, object?)[] rows = acrossRows ? [(long.MaxValue, 0), (1, 0)] : [(long.MaxValue, 1)];
        var fact = RecoveryInventoryFactsService.ProcessIoFact(At,
            () => RecoveryInventoryFactsService.SummarizeProcessIoRows(rows));
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
    }

    [Fact]
    public void MidEnumerationFailureCannotPublishAnAccumulatedPrefix()
    {
        var fact = RecoveryInventoryFactsService.ProcessIoFact(At,
            () => RecoveryInventoryFactsService.SummarizeProcessIoRows(Rows()));
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);

        static IEnumerable<(object?, object?)> Rows()
        {
            yield return (1024UL, 2048UL);
            throw new IOException("PRIVATE-ROW-FAILURE");
        }
    }

    [Fact]
    public void EnumeratorCleanupFailureDoesNotPublishCompleteOrPartialBytes()
    {
        var rows = new CleanupFailureRows();
        var fact = RecoveryInventoryFactsService.ProcessIoFact(At,
            () => RecoveryInventoryFactsService.SummarizeProcessIoRows(rows));
        Assert.Equal(1, rows.Disposals);
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    public void PrimaryDenialSurvivesMoveNextOrCurrentAndGenericCleanup(int kind, bool fromCurrent)
    {
        var primary = Denial(kind);
        var cleanup = new IOException("PRIVATE-CLEANUP-IO");
        var rows = new FaultRows(primary, cleanup, fromCurrent);
        var error = Assert.ThrowsAny<Exception>(() => RecoveryInventoryFactsService.SummarizeProcessIoRows(rows));
        Assert.Same(primary, ErrorProperty(error, "OperationError"));
        Assert.Same(primary, error.InnerException);
        Assert.Same(cleanup, ErrorProperty(error, "CleanupError"));
        Assert.Equal(1, rows.GetEnumeratorCalls);
        Assert.Equal(2, rows.MoveNextCalls);
        Assert.Equal(fromCurrent ? 2 : 1, rows.CurrentCalls);
        Assert.Equal(1, rows.Disposals);
        AssertFailure(error, FactAvailability.InsufficientPrivilege, combined: true);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    public void PrimaryReadErrorIsNotReclassifiedByDenialDuringCleanup(int kind, bool fromCurrent)
    {
        var primary = new IOException("PRIVATE-PRIMARY-IO");
        var cleanup = Denial(kind);
        var rows = new FaultRows(primary, cleanup, fromCurrent);
        var error = Assert.ThrowsAny<Exception>(() => RecoveryInventoryFactsService.SummarizeProcessIoRows(rows));
        Assert.Same(primary, ErrorProperty(error, "OperationError"));
        Assert.Same(cleanup, ErrorProperty(error, "CleanupError"));
        Assert.Equal(1, rows.Disposals);
        AssertFailure(error, FactAvailability.ReadError, combined: true);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void CleanupOnlyFailureIsReadErrorEvenWhenItsShapeIsDenial(int kind)
    {
        Exception cleanup = kind == 5 ? new IOException("PRIVATE-CLEANUP-IO") : Denial(kind);
        var rows = new FaultRows(null, cleanup);
        var enumeration = Assert.ThrowsAny<Exception>(() => RecoveryInventoryFactsService.SummarizeProcessIoRows(rows));
        Assert.Null(ErrorProperty(enumeration, "OperationError"));
        Assert.Same(cleanup, ErrorProperty(enumeration, "CleanupError"));
        Assert.Equal(1, rows.Disposals);
        AssertFailure(enumeration, FactAvailability.ReadError, cleanupOnly: true);

        int reads = 0, disposals = 0;
        var row = Assert.ThrowsAny<Exception>(() => RecoveryInventoryFactsService.ReadProcessIoRowAndDispose(
            () => { reads++; return (1UL, 2UL); },
            () => { disposals++; throw cleanup; }));
        Assert.Equal(1, reads);
        Assert.Equal(1, disposals);
        Assert.Null(ErrorProperty(row, "OperationError"));
        Assert.Same(cleanup, ErrorProperty(row, "CleanupError"));
        AssertFailure(row, FactAvailability.ReadError, cleanupOnly: true);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void RowReadDenialRemainsPrimaryThroughItsOwnCleanup(int kind)
    {
        foreach (bool cleanupFails in new[] { false, true })
        {
            var primary = Denial(kind);
            var cleanup = new IOException("PRIVATE-ROW-DISPOSE");
            int reads = 0, disposals = 0;
            var error = Assert.ThrowsAny<Exception>(() => RecoveryInventoryFactsService.ReadProcessIoRowAndDispose(
                () => { reads++; throw primary; },
                () => { disposals++; if (cleanupFails) throw cleanup; }));
            Assert.Equal(1, reads);
            Assert.Equal(1, disposals);
            if (cleanupFails)
            {
                Assert.Same(primary, ErrorProperty(error, "OperationError"));
                Assert.Same(cleanup, ErrorProperty(error, "CleanupError"));
            }
            else Assert.Same(primary, error);
            AssertFailure(error, FactAvailability.InsufficientPrivilege, combined: cleanupFails);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void RowReadErrorIsNotReclassifiedByDenialFromRowDisposal(int kind)
    {
        var primary = new IOException("PRIVATE-ROW-READ");
        var cleanup = Denial(kind);
        int disposals = 0;
        var error = Assert.ThrowsAny<Exception>(() => RecoveryInventoryFactsService.ReadProcessIoRowAndDispose(
            () => throw primary, () => { disposals++; throw cleanup; }));
        Assert.Equal(1, disposals);
        Assert.Same(primary, ErrorProperty(error, "OperationError"));
        Assert.Same(cleanup, ErrorProperty(error, "CleanupError"));
        AssertFailure(error, FactAvailability.ReadError, combined: true);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ResourceDisposalAttemptsEveryOwnedResourceAfterEarlierFailures(int pattern)
    {
        var attempts = new List<string>();
        var first = new IOException("PRIVATE-ENUMERATOR-DISPOSE");
        var second = new UnauthorizedAccessException("PRIVATE-COLLECTION-DISPOSE");
        var third = new IOException("PRIVATE-SEARCHER-DISPOSE");
        Exception?[] errors = pattern switch
        {
            0 => [first, null, null],
            1 => [null, second, null],
            _ => [first, second, third],
        };
        var resources = new[]
        {
            new TrackedResource("enumerator", attempts, errors[0]),
            new TrackedResource("collection", attempts, errors[1]),
            new TrackedResource("searcher", attempts, errors[2]),
        };
        var error = Assert.ThrowsAny<Exception>(() => RecoveryInventoryFactsService.DisposeProcessIoResources(resources));
        Assert.Equal(new[] { "enumerator", "collection", "searcher" }, attempts);
        Assert.All(resources, resource => Assert.Equal(1, resource.Disposals));
        var cleanup = Assert.IsAssignableFrom<Exception>(ErrorProperty(error, "CleanupError"));
        if (pattern == 2)
            Assert.Equal(new Exception[] { first, second, third }, Assert.IsType<AggregateException>(cleanup).InnerExceptions);
        else Assert.Same(errors[pattern], cleanup);
        AssertFailure(error, FactAvailability.ReadError, cleanupOnly: true);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void NestedRowAndEnumeratorResourceFailuresRetainPrimaryAndAllCleanupErrors(int kind)
    {
        var primary = Denial(kind);
        var rowCleanup = new IOException("PRIVATE-ROW-DISPOSE");
        int rowDisposals = 0;
        var rowFailure = Assert.ThrowsAny<Exception>(() => RecoveryInventoryFactsService.ReadProcessIoRowAndDispose(
            () => throw primary, () => { rowDisposals++; throw rowCleanup; }));
        var attempts = new List<string>();
        var firstCleanup = new IOException("PRIVATE-ENUMERATOR-DISPOSE");
        var secondCleanup = new SecurityException("PRIVATE-COLLECTION-DISPOSE");
        var thirdCleanup = new IOException("PRIVATE-SEARCHER-DISPOSE");
        var resources = new[]
        {
            new TrackedResource("enumerator", attempts, firstCleanup),
            new TrackedResource("collection", attempts, secondCleanup),
            new TrackedResource("searcher", attempts, thirdCleanup),
        };
        var rows = new FaultRows(rowFailure, null,
            disposeAction: () => RecoveryInventoryFactsService.DisposeProcessIoResources(resources));
        var error = Assert.ThrowsAny<Exception>(() => RecoveryInventoryFactsService.SummarizeProcessIoRows(rows));
        Assert.Same(rowFailure, ErrorProperty(error, "OperationError"));
        Assert.Same(primary, ErrorProperty(rowFailure, "OperationError"));
        Assert.Same(rowCleanup, ErrorProperty(rowFailure, "CleanupError"));
        var outerCleanup = Assert.IsAssignableFrom<Exception>(ErrorProperty(error, "CleanupError"));
        var aggregate = Assert.IsType<AggregateException>(ErrorProperty(outerCleanup, "CleanupError"));
        Assert.Equal(new Exception[] { firstCleanup, secondCleanup, thirdCleanup }, aggregate.InnerExceptions);
        Assert.Equal(1, rowDisposals);
        Assert.Equal(1, rows.Disposals);
        Assert.Equal(new[] { "enumerator", "collection", "searcher" }, attempts);
        Assert.All(resources, resource => Assert.Equal(1, resource.Disposals));
        AssertFailure(error, FactAvailability.InsufficientPrivilege, combined: true);
    }

    [Fact]
    public void CounterConversionErrorRemainsPrimaryAheadOfCleanupDenial()
    {
        var cleanup = Denial(0);
        var rows = new FaultRows(null, cleanup, invalidCounter: true);
        var error = Assert.ThrowsAny<Exception>(() => RecoveryInventoryFactsService.SummarizeProcessIoRows(rows));
        Assert.IsType<InvalidDataException>(ErrorProperty(error, "OperationError"));
        Assert.Same(cleanup, ErrorProperty(error, "CleanupError"));
        Assert.Equal(1, rows.Disposals);
        AssertFailure(error, FactAvailability.ReadError, combined: true);
    }

    [Fact]
    public void SuccessfulRowReadDisposesExactlyOnceBeforeReturningItsCounters()
    {
        var attempts = new List<string>();
        var counters = RecoveryInventoryFactsService.ReadProcessIoRowAndDispose(
            () => { attempts.Add("read"); return (3UL, 4UL); }, () => attempts.Add("dispose"));
        Assert.Equal(new[] { "read", "dispose" }, attempts);
        Assert.Equal(3UL, Assert.IsType<ulong>(counters.ReadBytes));
        Assert.Equal(4UL, Assert.IsType<ulong>(counters.WriteBytes));
    }

    [Fact]
    public void ResourceDisposalSkipsUnacquiredSlotsAndCompletesEveryAcquiredOne()
    {
        var attempts = new List<string>();
        var collection = new TrackedResource("collection", attempts, null);
        var searcher = new TrackedResource("searcher", attempts, null);
        RecoveryInventoryFactsService.DisposeProcessIoResources(null, collection, searcher);
        Assert.Equal(new[] { "collection", "searcher" }, attempts);
        Assert.Equal(1, collection.Disposals);
        Assert.Equal(1, searcher.Disposals);
    }

    [Fact]
    public void RowBudgetRejectsTheNextRowWithoutReadingItsCurrentValue()
    {
        var rows = new BudgetRows(RecoveryInventoryFactsService.ProcessIoRowLimit + 1);
        var error = Assert.ThrowsAny<Exception>(() => RecoveryInventoryFactsService.SummarizeProcessIoRows(rows, () => TimeSpan.Zero));
        Assert.IsType<RecoveryInventoryFactsService.ProcessIoRowLimitExceededException>(error);
        Assert.Equal(RecoveryInventoryFactsService.ProcessIoRowLimit + 1, rows.MoveNextCalls);
        Assert.Equal(RecoveryInventoryFactsService.ProcessIoRowLimit, rows.CurrentCalls);
        Assert.Equal(1, rows.Disposals);
        AssertFailure(error, FactAvailability.ReadError);
    }

    [Fact]
    public void ExpiredMonotonicBudgetStopsBeforeTheFirstMoveNext()
    {
        var rows = new BudgetRows(1);
        var error = Assert.ThrowsAny<Exception>(() => RecoveryInventoryFactsService.SummarizeProcessIoRows(rows,
            () => RecoveryInventoryFactsService.ProcessIoTimeBudget));
        Assert.IsType<RecoveryInventoryFactsService.ProcessIoBudgetExceededException>(error);
        Assert.Equal(0, rows.GetEnumeratorCalls);
        Assert.Equal(0, rows.MoveNextCalls);
        Assert.Equal(0, rows.CurrentCalls);
        Assert.Equal(0, rows.Disposals);
        AssertFailure(error, FactAvailability.ReadError);
    }

    [Fact]
    public void BudgetPolicyKeepsTheOriginalQueryAndExplicitConstants()
    {
        Assert.Equal("SELECT ReadTransferCount, WriteTransferCount FROM Win32_Process", RecoveryInventoryFactsService.ProcessIoQuery);
        Assert.Equal(65_536, RecoveryInventoryFactsService.ProcessIoRowLimit);
        Assert.Equal(TimeSpan.FromSeconds(5), RecoveryInventoryFactsService.ProcessIoTimeBudget);
    }

    [Fact]
    public void ExactRowBudgetMayCompleteWithoutTruncation()
    {
        var rows = new BudgetRows(RecoveryInventoryFactsService.ProcessIoRowLimit);
        var state = RecoveryInventoryFactsService.SummarizeProcessIoRows(rows, () => TimeSpan.Zero);
        Assert.Equal(new RecoveryInventoryFactsService.ProcessIoState(
            RecoveryInventoryFactsService.ProcessIoRowLimit,
            RecoveryInventoryFactsService.ProcessIoRowLimit,
            3L * RecoveryInventoryFactsService.ProcessIoRowLimit), state);
        Assert.Equal(RecoveryInventoryFactsService.ProcessIoRowLimit + 1, rows.MoveNextCalls);
        Assert.Equal(RecoveryInventoryFactsService.ProcessIoRowLimit, rows.CurrentCalls);
        Assert.Equal(1, rows.Disposals);
    }

    [Fact]
    public void EnumeratorAcquisitionUsesTheSameBudgetAndStillDisposesAfterExpiry()
    {
        TimeSpan elapsed = TimeSpan.Zero;
        var rows = new BudgetRows(1, onGetEnumerator: () => elapsed = RecoveryInventoryFactsService.ProcessIoTimeBudget);
        var error = Assert.Throws<RecoveryInventoryFactsService.ProcessIoBudgetExceededException>(() =>
            RecoveryInventoryFactsService.SummarizeProcessIoRows(rows, () => elapsed));
        Assert.Equal(1, rows.GetEnumeratorCalls);
        Assert.Equal(0, rows.MoveNextCalls);
        Assert.Equal(0, rows.CurrentCalls);
        Assert.Equal(1, rows.Disposals);
        AssertFailure(error, FactAvailability.ReadError);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReturningMoveNextIsCheckedBeforeCurrentEvenAtEndOfEnumeration(bool hasRow)
    {
        TimeSpan elapsed = TimeSpan.Zero;
        var rows = new BudgetRows(hasRow ? 1 : 0,
            onMoveNext: () => elapsed = RecoveryInventoryFactsService.ProcessIoTimeBudget);
        var error = Assert.Throws<RecoveryInventoryFactsService.ProcessIoBudgetExceededException>(() =>
            RecoveryInventoryFactsService.SummarizeProcessIoRows(rows, () => elapsed));
        Assert.Equal(1, rows.MoveNextCalls);
        Assert.Equal(0, rows.CurrentCalls);
        Assert.Equal(1, rows.Disposals);
        AssertFailure(error, FactAvailability.ReadError);
    }

    [Fact]
    public void ReturningCurrentThatExceedsBudgetCannotPublishItsPrefix()
    {
        TimeSpan elapsed = TimeSpan.Zero;
        var rows = new BudgetRows(2, onCurrent: () => elapsed = RecoveryInventoryFactsService.ProcessIoTimeBudget);
        var error = Assert.Throws<RecoveryInventoryFactsService.ProcessIoBudgetExceededException>(() =>
            RecoveryInventoryFactsService.SummarizeProcessIoRows(rows, () => elapsed));
        Assert.Equal(1, rows.MoveNextCalls);
        Assert.Equal(1, rows.CurrentCalls);
        Assert.Equal(1, rows.Disposals);
        AssertFailure(error, FactAvailability.ReadError);
    }

    [Fact]
    public void SuccessfulCleanupCrossingBudgetCannotPublishCompletedBytes()
    {
        TimeSpan elapsed = TimeSpan.Zero;
        var rows = new BudgetRows(1, onDispose: () => elapsed = RecoveryInventoryFactsService.ProcessIoTimeBudget);
        var error = Assert.Throws<RecoveryInventoryFactsService.ProcessIoBudgetExceededException>(() =>
            RecoveryInventoryFactsService.SummarizeProcessIoRows(rows, () => elapsed));
        Assert.Equal(2, rows.MoveNextCalls);
        Assert.Equal(1, rows.CurrentCalls);
        Assert.Equal(1, rows.Disposals);
        AssertFailure(error, FactAvailability.ReadError);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TimeOrRowBudgetRemainsPrimaryWhenCleanupIsDenied(bool rowLimit)
    {
        TimeSpan elapsed = TimeSpan.Zero;
        var cleanup = Denial(0);
        var rows = new BudgetRows(rowLimit ? RecoveryInventoryFactsService.ProcessIoRowLimit + 1 : 1,
            onMoveNext: rowLimit ? null : () => elapsed = RecoveryInventoryFactsService.ProcessIoTimeBudget,
            onDispose: () => throw cleanup);
        var error = Assert.ThrowsAny<Exception>(() => RecoveryInventoryFactsService.SummarizeProcessIoRows(rows, () => elapsed));
        if (rowLimit) Assert.IsType<RecoveryInventoryFactsService.ProcessIoRowLimitExceededException>(ErrorProperty(error, "OperationError"));
        else Assert.IsType<RecoveryInventoryFactsService.ProcessIoBudgetExceededException>(ErrorProperty(error, "OperationError"));
        Assert.Same(cleanup, ErrorProperty(error, "CleanupError"));
        Assert.Equal(1, rows.Disposals);
        AssertFailure(error, FactAvailability.ReadError, combined: true);
    }

    [Fact]
    public void EarlierReadDenialSurvivesElapsedBudgetAndLaterCleanupFailure()
    {
        TimeSpan elapsed = TimeSpan.Zero;
        var primary = Denial(0);
        var cleanup = new IOException("PRIVATE-BUDGET-CLEANUP");
        var rows = new BudgetRows(1,
            onMoveNext: () => { elapsed = RecoveryInventoryFactsService.ProcessIoTimeBudget; throw primary; },
            onDispose: () => throw cleanup);
        var error = Assert.ThrowsAny<Exception>(() => RecoveryInventoryFactsService.SummarizeProcessIoRows(rows, () => elapsed));
        Assert.Same(primary, ErrorProperty(error, "OperationError"));
        Assert.Same(cleanup, ErrorProperty(error, "CleanupError"));
        Assert.Equal(1, rows.Disposals);
        AssertFailure(error, FactAvailability.InsufficientPrivilege, combined: true);
    }

    [Fact]
    public void CancellationFromEnumerationRemainsReadErrorAndRetainsCleanupFailure()
    {
        var primary = new OperationCanceledException("PRIVATE-CANCELLED");
        var cleanup = Denial(0);
        var rows = new BudgetRows(1, onMoveNext: () => throw primary, onDispose: () => throw cleanup);
        var error = Assert.ThrowsAny<Exception>(() => RecoveryInventoryFactsService.SummarizeProcessIoRows(rows, () => TimeSpan.Zero));
        Assert.Same(primary, ErrorProperty(error, "OperationError"));
        Assert.Same(cleanup, ErrorProperty(error, "CleanupError"));
        Assert.Equal(1, rows.Disposals);
        AssertFailure(error, FactAvailability.ReadError, combined: true);
    }

    [Fact]
    public void BudgetStrictlyBelowTheThresholdCanCompleteEmptyInternalState()
    {
        var elapsed = RecoveryInventoryFactsService.ProcessIoTimeBudget - TimeSpan.FromTicks(1);
        var rows = new BudgetRows(0);
        Assert.Equal(new RecoveryInventoryFactsService.ProcessIoState(0, 0, 0),
            RecoveryInventoryFactsService.SummarizeProcessIoRows(rows, () => elapsed));
        Assert.Equal(1, rows.MoveNextCalls);
        Assert.Equal(1, rows.Disposals);
    }
    [Fact]
    public void MissingEnumeratorCannotPublishKnownZero()
    {
        var error = Assert.ThrowsAny<Exception>(() => RecoveryInventoryFactsService.SummarizeProcessIoRows(new MissingEnumeratorRows()));
        AssertFailure(error, FactAvailability.ReadError);
    }

    private static void AssertFailure(Exception error, FactAvailability expected, bool combined = false, bool cleanupOnly = false)
    {
        int calls = 0;
        var fact = RecoveryInventoryFactsService.ProcessIoFact(At, () => { calls++; throw error; });
        Assert.Equal(1, calls);
        Assert.Equal(expected, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.Equal(RecoveryInventoryFactsService.ProcessIoKey, fact.Key);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
        Assert.DoesNotContain("PRIVATE-", fact.Value + fact.Source + fact.UnavailableReason);
        if (combined) Assert.Contains("資源清理亦失敗", fact.UnavailableReason);
        if (cleanupOnly) Assert.Contains("資源清理失敗", fact.UnavailableReason);
        if (expected == FactAvailability.InsufficientPrivilege) Assert.Contains("拒絕存取", fact.UnavailableReason);
    }

    // Inspect retained exception identities without making the production wrapper a public API.
    private static Exception? ErrorProperty(Exception error, string name)
    {
        var property = error.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance)
            ?? throw new InvalidOperationException("Expected failure metadata was not found.");
        return (Exception?)property.GetValue(error);
    }

    private static Exception Denial(int kind) => kind switch
    {
        0 => new UnauthorizedAccessException("PRIVATE-ACCESS-DENIED"),
        1 => new SecurityException("PRIVATE-SECURITY-DENIED"),
        2 => new Win32Exception(5, "PRIVATE-WIN32-DENIED"),
        3 => new COMException("PRIVATE-HRESULT-DENIED", unchecked((int)0x80070005)),
        4 => ManagementAccessDenied(),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static ManagementException ManagementAccessDenied()
    {
        var constructor = typeof(ManagementException).GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic, null,
            [typeof(ManagementStatus), typeof(string), typeof(ManagementBaseObject)], null)
            ?? throw new InvalidOperationException("ManagementException status constructor was not found.");
        var error = (ManagementException)constructor.Invoke([ManagementStatus.AccessDenied, "PRIVATE-WMI-DENIED", null]);
        Assert.Equal(ManagementStatus.AccessDenied, error.ErrorCode);
        return error;
    }

    private sealed class FaultRows(Exception? primary, Exception? cleanup, bool fromCurrent = false,
        Action? disposeAction = null, bool invalidCounter = false) : IEnumerable<(object?, object?)>
    {
        private readonly Exception? _primary = primary;
        private readonly Exception? _cleanup = cleanup;
        private readonly bool _fromCurrent = fromCurrent;
        private readonly Action? _disposeAction = disposeAction;
        private readonly bool _invalidCounter = invalidCounter;
        public int GetEnumeratorCalls { get; private set; }
        public int MoveNextCalls { get; private set; }
        public int CurrentCalls { get; private set; }
        public int Disposals { get; private set; }
        public IEnumerator<(object?, object?)> GetEnumerator() { GetEnumeratorCalls++; return new Enumerator(this); }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        private sealed class Enumerator(FaultRows owner) : IEnumerator<(object?, object?)>
        {
            private int position;
            public (object?, object?) Current
            {
                get
                {
                    owner.CurrentCalls++;
                    if (position == 2 && owner._fromCurrent && owner._primary is not null) throw owner._primary;
                    return position == 2 && owner._invalidCounter ? (null, 1UL) : (1024UL, 2048UL);
                }
            }
            object IEnumerator.Current => Current;
            public bool MoveNext()
            {
                owner.MoveNextCalls++;
                position++;
                if (position == 1) return true;
                if (position == 2)
                {
                    if (!owner._fromCurrent && owner._primary is not null) throw owner._primary;
                    return owner._fromCurrent && owner._primary is not null || owner._invalidCounter;
                }
                return false;
            }
            public void Reset() => throw new NotSupportedException();
            public void Dispose()
            {
                owner.Disposals++;
                owner._disposeAction?.Invoke();
                if (owner._cleanup is not null) throw owner._cleanup;
            }
        }
    }

    private sealed class TrackedResource(string name, List<string> attempts, Exception? error) : IDisposable
    {
        public int Disposals { get; private set; }
        public void Dispose()
        {
            Disposals++;
            attempts.Add(name);
            if (error is not null) throw error;
        }
    }

    private sealed class BudgetRows(int count, Action? onGetEnumerator = null, Action? onMoveNext = null,
        Action? onCurrent = null, Action? onDispose = null) : IEnumerable<(object?, object?)>
    {
        private readonly int _count = count;
        private readonly Action? _onGetEnumerator = onGetEnumerator;
        private readonly Action? _onMoveNext = onMoveNext;
        private readonly Action? _onCurrent = onCurrent;
        private readonly Action? _onDispose = onDispose;
        public int GetEnumeratorCalls { get; private set; }
        public int MoveNextCalls { get; private set; }
        public int CurrentCalls { get; private set; }
        public int Disposals { get; private set; }
        public IEnumerator<(object?, object?)> GetEnumerator()
        {
            GetEnumeratorCalls++;
            _onGetEnumerator?.Invoke();
            return new Enumerator(this);
        }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        private sealed class Enumerator(BudgetRows owner) : IEnumerator<(object?, object?)>
        {
            private int _position;
            public (object?, object?) Current
            {
                get { owner.CurrentCalls++; owner._onCurrent?.Invoke(); return (1UL, 2UL); }
            }
            object IEnumerator.Current => Current;
            public bool MoveNext()
            {
                owner.MoveNextCalls++;
                owner._onMoveNext?.Invoke();
                return ++_position <= owner._count;
            }
            public void Reset() => throw new NotSupportedException();
            public void Dispose() { owner.Disposals++; owner._onDispose?.Invoke(); }
        }
    }
    private sealed class MissingEnumeratorRows : IEnumerable<(object?, object?)>
    {
        public IEnumerator<(object?, object?)> GetEnumerator() => null!;
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class CleanupFailureRows : IEnumerable<(object?, object?)>
    {
        public int Disposals { get; private set; }
        public IEnumerator<(object?, object?)> GetEnumerator() => new Enumerator(this);
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        private sealed class Enumerator(CleanupFailureRows owner) : IEnumerator<(object?, object?)>
        {
            private bool moved;
            public (object?, object?) Current => (1UL, 2UL);
            object IEnumerator.Current => Current;
            public bool MoveNext() { if (moved) return false; moved = true; return true; }
            public void Reset() => throw new NotSupportedException();
            public void Dispose() { owner.Disposals++; throw new IOException("PRIVATE-CLEANUP-FAILURE"); }
        }
    }
}

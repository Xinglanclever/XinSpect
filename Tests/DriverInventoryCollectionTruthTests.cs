using System.Collections;
using System.IO;
using System.Management;
using System.Reflection;
using Xunit;

namespace XinSpect.Tests;

// Tests the same reducer used by the candidate's native default path. These new internal
// seams do not exist in pre-candidate source and are not original-API negative controls.
public class DriverInventoryCollectionTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CompleteEnumerationPreservesRealEmptyOrMixedCounts(bool empty)
    {
        var snapshot = Read(() => empty ? [] : new bool?[] { true, false, true });
        Assert.True(snapshot.EnumerationComplete);
        Assert.False(snapshot.ProblemDevicesCollected);
        var fact = Fact(snapshot);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(empty ? 0d : 3d, fact.NumericValue);
        Assert.Contains("問題裝置未採集", fact.Value);
        Assert.DoesNotContain("問題裝置 0", fact.Value);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void FailedEnumerationCannotPublishCompleteZeroOrPartialCount(bool partial, bool denied)
    {
        IEnumerable<bool?> Rows()
        {
            if (partial) { yield return true; yield return false; }
            if (denied) throw new UnauthorizedAccessException("PRIVATE-NAME");
            throw new IOException("PRIVATE-NAME");
        }
        var snapshot = Read(Rows);
        Assert.False(snapshot.EnumerationComplete);
        Assert.Equal(partial ? 2 : 0, snapshot.Drivers);
        var fact = Fact(snapshot);
        Assert.Equal(denied ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
        if (partial)
        {
            Assert.Contains("驅動 2、已簽章 1、未簽章 1", fact.Value);
            Assert.Contains("不代表全機統計", fact.Value);
        }
        else Assert.Empty(fact.Value);
        Assert.DoesNotContain("PRIVATE-NAME", fact.UnavailableReason);
    }

    [Fact]
    public void MissingSignatureDoesNotCountAsUnsignedAndKeepsConfirmedPrefixOnly()
    {
        var snapshot = Read(() => new bool?[] { true, null, false });
        Assert.False(snapshot.EnumerationComplete);
        Assert.Equal((1, 1, 0), (snapshot.Drivers, snapshot.Signed, snapshot.Unsigned));
        var fact = Fact(snapshot);
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("不代表全機統計", fact.Value);
    }

    [Fact]
    public void ElapsedBudgetAfterLastRowStillRejectsCompleteCount()
    {
        int checks = 0;
        var snapshot = PlatformGovernanceFactsService.CollectDriverListSnapshot(
            () => new bool?[] { true },
            () => ++checks <= 2 ? TimeSpan.Zero : PlatformGovernanceFactsService.DriverInventoryReadBudget);
        Assert.False(snapshot.EnumerationComplete);
        Assert.Equal(1, snapshot.Drivers);
        Assert.Equal(FactAvailability.ReadError, Fact(snapshot).Availability);
        Assert.Contains("協作式讀取預算", snapshot.CollectionReason);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ElapsedBudgetCrossedOnlyDuringSuccessfulDisposeRejectsCompleteCount(int rowCount)
    {
        var rows = new FaultingRows(rowCount, null, null);
        var snapshot = PlatformGovernanceFactsService.CollectDriverListSnapshot(
            () => rows,
            () => rows.Disposed
                ? PlatformGovernanceFactsService.DriverInventoryReadBudget
                : TimeSpan.Zero);
        Assert.True(rows.Disposed);
        Assert.False(snapshot.EnumerationComplete);
        Assert.Equal(rowCount, snapshot.Drivers);
        Assert.Equal(FactAvailability.ReadError, Fact(snapshot).Availability);
        Assert.Contains("協作式讀取預算", snapshot.CollectionReason);
    }

    [Fact]
    public void RowLimitRetainsBoundedPrefixWithoutTreatingTruncationAsComplete()
    {
        int limit = PlatformGovernanceFactsService.DriverInventoryRowLimit;
        var snapshot = Read(() => Enumerable.Repeat<bool?>(true, limit + 1));
        Assert.False(snapshot.EnumerationComplete);
        Assert.Equal(limit, snapshot.Drivers);
        Assert.Null(Fact(snapshot).NumericValue);
    }

    [Fact]
    public void RowLimitFailureSurvivesCleanupFailure()
    {
        int limit = PlatformGovernanceFactsService.DriverInventoryRowLimit;
        var rows = new FaultingRows(limit + 1, null, new IOException("PRIVATE-CLEANUP"));
        var snapshot = Read(() => rows);
        var fact = Fact(snapshot);
        Assert.True(rows.Disposed);
        Assert.False(snapshot.EnumerationComplete);
        Assert.Equal(limit, snapshot.Drivers);
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains($"超出 {limit} 列協作式上限", snapshot.CollectionReason);
        Assert.Contains("資源清理亦失敗", snapshot.CollectionReason);
    }

    [Fact]
    public void EnumeratorCleanupFailureDoesNotPublishCompleteInventory()
    {
        var rows = new FaultingRows(1, null, new IOException("PRIVATE-CLEANUP"));
        var snapshot = Read(() => rows);
        Assert.True(rows.Disposed);
        Assert.False(snapshot.EnumerationComplete);
        Assert.Equal(1, snapshot.Drivers);
        var fact = Fact(snapshot);
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("資源清理失敗", fact.UnavailableReason);
        Assert.DoesNotContain("PRIVATE-CLEANUP", fact.UnavailableReason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PrimaryAccessDeniedClassificationSurvivesCleanupFailure(bool wmiShaped)
    {
        Exception primary = wmiShaped
            ? CreateManagementAccessDenied("PRIVATE-PRIMARY")
            : new UnauthorizedAccessException("PRIVATE-PRIMARY");
        var rows = new FaultingRows(1, primary, new IOException("PRIVATE-CLEANUP"));
        var snapshot = Read(() => rows);
        var fact = Fact(snapshot);
        Assert.False(snapshot.EnumerationComplete);
        Assert.Equal(1, snapshot.Drivers);
        Assert.Equal(FactAvailability.InsufficientPrivilege, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("明確拒絕存取", fact.UnavailableReason);
        Assert.Contains("資源清理亦失敗", fact.UnavailableReason);
        Assert.DoesNotContain("PRIVATE-PRIMARY", fact.UnavailableReason);
        Assert.DoesNotContain("PRIVATE-CLEANUP", fact.UnavailableReason);
    }

    [Fact]
    public void PrimaryTimeoutClassificationSurvivesCleanupFailure()
    {
        var rows = new FaultingRows(1, new TimeoutException("PRIVATE-PRIMARY"), new IOException("PRIVATE-CLEANUP"));
        var snapshot = Read(() => rows);
        var fact = Fact(snapshot);
        Assert.False(snapshot.EnumerationComplete);
        Assert.Equal(1, snapshot.Drivers);
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("來源讀取逾時", fact.UnavailableReason);
        Assert.DoesNotContain("協作式讀取預算", fact.UnavailableReason);
        Assert.Contains("資源清理亦失敗", fact.UnavailableReason);
    }

    [Fact]
    public void EvidenceLabAllFactsRetainsDriverFailureAndPartialEvidence()
    {
        IEnumerable<bool?> Rows() { yield return true; throw new IOException("PRIVATE-NAME"); }
        var fact = Fact(Read(Rows));
        var lab = new EvidenceLabService();
        var lease = lab.BeginPlatformGovernanceCollection(0, CancellationToken.None);
        Assert.True(lab.CollectPlatformGovernance(lease, () =>
            new PlatformGovernanceFactsService.PublicationBatch([fact], [], true)));
        // This bool qualifies the memory batch only; it does not certify every governance fact.
        Assert.Same(fact, Assert.Single(lab.AllFacts, f => f.Key == PlatformGovernanceFactsService.DriverListKey));
        Assert.Equal(FactAvailability.ReadError, Assert.Single(lab.PlatformGovernanceFacts).Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("不代表全機統計", fact.Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeItemReadFailureSurvivesSameItemCleanupFailure(bool wmiShaped)
    {
        bool disposed = false;
        Exception primary = wmiShaped
            ? CreateManagementAccessDenied("PRIVATE-PRIMARY")
            : new UnauthorizedAccessException("PRIVATE-PRIMARY");
        IEnumerable<bool?> Rows()
        {
            yield return true;
            yield return PlatformGovernanceFactsService.ReadDriverSignatureAndDispose(
                () => throw primary,
                () => { disposed = true; throw new IOException("PRIVATE-CLEANUP"); });
        }

        var snapshot = Read(Rows);
        var fact = Fact(snapshot);
        Assert.True(disposed);
        Assert.False(snapshot.EnumerationComplete);
        Assert.Equal(1, snapshot.Drivers);
        Assert.Equal(FactAvailability.InsufficientPrivilege, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("明確拒絕存取", fact.UnavailableReason);
        Assert.Contains("資源清理亦失敗", fact.UnavailableReason);
        Assert.DoesNotContain("PRIVATE-PRIMARY", fact.UnavailableReason);
        Assert.DoesNotContain("PRIVATE-CLEANUP", fact.UnavailableReason);
    }

    [Fact]
    public void EveryNativeResourceIsDisposedEvenWhenMultipleCleanupCallsFail()
    {
        var disposed = new List<int>();
        var first = new CallbackDisposable(() =>
        {
            disposed.Add(1);
            throw new UnauthorizedAccessException("PRIVATE-FIRST");
        });
        var second = new CallbackDisposable(() =>
        {
            disposed.Add(2);
            throw new IOException("PRIVATE-SECOND");
        });
        var third = new CallbackDisposable(() => disposed.Add(3));
        var fact = PlatformGovernanceFactsService.DriverListFact(At, () =>
        {
            PlatformGovernanceFactsService.DisposeDriverResources(first, second, third);
            return new(0, 0, 0, 0);
        });

        Assert.Equal(new[] { 1, 2, 3 }, disposed);
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Empty(fact.Value);
        Assert.DoesNotContain("PRIVATE-FIRST", fact.UnavailableReason);
        Assert.DoesNotContain("PRIVATE-SECOND", fact.UnavailableReason);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(2, true)]
    public void CleanupFailureAloneCannotClaimSourceAccessWasDenied(int resourceCount, bool allDenied)
    {
        int disposed = 0;
        var resources = Enumerable.Range(0, resourceCount).Select(index =>
            (IDisposable)new CallbackDisposable(() =>
            {
                disposed++;
                if (allDenied || index == 0) throw new UnauthorizedAccessException("PRIVATE-CLEANUP");
                throw new IOException("PRIVATE-CLEANUP");
            })).ToArray();
        var fact = PlatformGovernanceFactsService.DriverListFact(At, () =>
        {
            PlatformGovernanceFactsService.DisposeDriverResources(resources);
            return new(0, 0, 0, 0);
        });

        Assert.Equal(resourceCount, disposed);
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Empty(fact.Value);
        Assert.DoesNotContain("明確拒絕存取", fact.UnavailableReason);
        Assert.DoesNotContain("PRIVATE-CLEANUP", fact.UnavailableReason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeItemSuccessfulReadIsDisposedAndCleanupFailureCannotPublishCount(bool cleanupFails)
    {
        bool disposed = false;
        IEnumerable<bool?> Rows()
        {
            yield return PlatformGovernanceFactsService.ReadDriverSignatureAndDispose(
                () => true,
                () => { disposed = true; if (cleanupFails) throw new IOException("PRIVATE-CLEANUP"); });
        }

        var snapshot = Read(Rows);
        var fact = Fact(snapshot);
        Assert.True(disposed);
        Assert.Equal(!cleanupFails, snapshot.EnumerationComplete);
        Assert.Equal(cleanupFails ? FactAvailability.ReadError : FactAvailability.Present, fact.Availability);
        if (cleanupFails) Assert.Null(fact.NumericValue);
        else Assert.Equal(1d, fact.NumericValue);
        Assert.DoesNotContain("PRIVATE-CLEANUP", fact.UnavailableReason ?? "");
    }

    private static PlatformGovernanceFactsService.DriverListState Read(Func<IEnumerable<bool?>> rows)
        => PlatformGovernanceFactsService.CollectDriverListSnapshot(rows, () => TimeSpan.Zero);

    private static ManagementException CreateManagementAccessDenied(string message)
    {
        var constructor = typeof(ManagementException).GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic, null,
            [typeof(ManagementStatus), typeof(string), typeof(ManagementBaseObject)], null)
            ?? throw new InvalidOperationException("ManagementException status constructor was not found.");
        return (ManagementException)constructor.Invoke([ManagementStatus.AccessDenied, message, null]);
    }

    private static HardwareFact Fact(PlatformGovernanceFactsService.DriverListState snapshot)
        => PlatformGovernanceFactsService.DriverListFact(At, () => snapshot);

    private sealed class CallbackDisposable(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }

    private sealed class FaultingRows(int rowCount, Exception? moveNextFailure, Exception? disposeFailure) : IEnumerable<bool?>
    {
        public bool Disposed { get; private set; }

        public IEnumerator<bool?> GetEnumerator()
            => new FaultingEnumerator(rowCount, moveNextFailure, disposeFailure, () => Disposed = true);

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        private sealed class FaultingEnumerator(
            int rowCount, Exception? moveNextFailure, Exception? disposeFailure, Action onDispose) : IEnumerator<bool?>
        {
            private int _yielded;
            public bool? Current { get; private set; }
            object? IEnumerator.Current => Current;

            public bool MoveNext()
            {
                if (_yielded < rowCount)
                {
                    _yielded++;
                    Current = true;
                    return true;
                }
                if (moveNextFailure is not null)
                    throw moveNextFailure;
                return false;
            }

            public void Reset() => throw new NotSupportedException();

            public void Dispose()
            {
                onDispose();
                if (disposeFailure is not null)
                    throw disposeFailure;
            }
        }
    }
}

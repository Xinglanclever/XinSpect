using System.Collections;
using System.ComponentModel;
using System.IO;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.Json;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Only pre-existing public API: can be staged before the candidate source.</summary>
public sealed class AdvancedProcessIoTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CumulativeProcessIoIsNotClaimedAsSinceBootDiskOnlyActivity()
    {
        var fact = Read(() => [new("p", 1024, 2048)]);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(AdvancedSupplementFactsService.DiskIoKey, fact.Key);
        Assert.Equal(1d, fact.NumericValue);
        Assert.Equal("筆", fact.Unit);
        Assert.Contains("生命週期累計", fact.Value);
        Assert.Contains("檔案、網路與裝置 I/O", fact.Value);
        Assert.Contains("列舉非原子", fact.Value);
        Assert.Contains("來源更新時間未知", fact.Value);
        Assert.Contains("不把單一程序當根因", fact.Value);
        Assert.DoesNotContain("since-boot", fact.Value);
        Assert.DoesNotContain("PerfFormattedData", fact.Source);
        Assert.Contains("提供", fact.Source);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    [InlineData(long.MinValue, long.MaxValue)]
    public void NegativeCountersAreNotClampedToZero(long read, long write)
        => AssertUnavailable(Read(() => [new("p", read, write)]), FactAvailability.ReadError);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void MissingProcessIdentityIsNotSuccessfulInventory(string? name)
        => AssertUnavailable(Read(() => [new(name!, 0, 0)]), FactAvailability.ReadError);

    [Fact]
    public void NullRowDoesNotEscapeFactBoundary()
    {
        HardwareFact? fact = null;
        var error = Record.Exception(() => fact = Read(() => [null!]));
        Assert.Null(error);
        AssertUnavailable(fact!, FactAvailability.ReadError);
    }

    [Fact]
    public void PerProcessCounterSumOverflowDoesNotWrapRankingOrEscape()
    {
        HardwareFact? fact = null;
        var error = Record.Exception(() => fact = Read(() => [new("p", long.MaxValue, 1)]));
        Assert.Null(error);
        AssertUnavailable(fact!, FactAvailability.ReadError);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AggregateOverflowIsAnUnavailableFact(bool readAxis)
    {
        HardwareFact? fact = null;
        var error = Record.Exception(() => fact = Read(() => readAxis
            ? [new("a", long.MaxValue, 0), new("b", 1, 0)]
            : [new("a", 0, long.MaxValue), new("b", 0, 1)]));
        Assert.Null(error);
        AssertUnavailable(fact!, FactAvailability.ReadError);
    }

    [Fact]
    public void CompleteEmptyAndActualZeroCountersRemainPresent()
    {
        var empty = Read(() => []);
        Assert.Equal(FactAvailability.Present, empty.Availability);
        Assert.Equal(0d, empty.NumericValue);
        Assert.Contains("0 筆", empty.Value);
        var zero = Read(() => [new("a", 0, 0)]);
        Assert.Equal(FactAvailability.Present, zero.Availability);
        Assert.Equal(1d, zero.NumericValue);
        Assert.Contains("累計讀 0 B、寫 0 B", zero.Value);
    }

    [Fact]
    public void SuppliedNullRetainsOriginalReadErrorAndSnapshotPublication()
    {
        var fact = Read(() => null);
        AssertUnavailable(fact, FactAvailability.ReadError);
        var snapshot = HardwareSnapshotService.Create("advanced-process-io-null", new[] { fact }, includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        using var json = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        var retained = Assert.Single(json.RootElement.GetProperty("facts").EnumerateArray().ToArray(),
            row => row.GetProperty("key").GetString() == AdvancedSupplementFactsService.DiskIoKey);
        Assert.Equal("ReadError", retained.GetProperty("availability").GetString());
        Assert.Equal(JsonValueKind.Null, retained.GetProperty("numericValue").ValueKind);
        Assert.Equal(fact.UnavailableReason, retained.GetProperty("unavailableReason").GetString());
    }

    [Fact]
    public void ExplicitDenialsAreInsufficientPrivilege()
    {
        Exception[] denied = [new UnauthorizedAccessException(), new SecurityException(),
            new Win32Exception(5), new COMException("private", unchecked((int)0x80070005)),
            new ExternalException("private", unchecked((int)0x80070005)),
            ManagementError(ManagementStatus.AccessDenied)];
        foreach (var error in denied)
        {
            var fact = Read(() => throw error);
            AssertUnavailable(fact, FactAvailability.InsufficientPrivilege);
            Assert.DoesNotContain("private", fact.UnavailableReason ?? "");
        }
    }

    [Fact]
    public void NonComAccessDeniedHResultRetainsPrimaryAndDoesNotPromoteCleanup()
    {
        var primaryRows = new ThrowingRows(
            new ExternalException("private", unchecked((int)0x80070005)), new IOException());
        var primary = Read(() => primaryRows);
        AssertUnavailable(primary, FactAvailability.InsufficientPrivilege);
        Assert.Contains("清理失敗", primary.UnavailableReason);
        Assert.DoesNotContain("private", primary.UnavailableReason ?? "");
        Assert.True(primaryRows.Disposed);

        var cleanupRows = new ThrowingRows(null,
            new ExternalException("private", unchecked((int)0x80070005)));
        var cleanup = Read(() => cleanupRows);
        AssertUnavailable(cleanup, FactAvailability.ReadError);
        Assert.Contains("清理失敗", cleanup.UnavailableReason);
        Assert.DoesNotContain("private", cleanup.UnavailableReason ?? "");
        Assert.True(cleanupRows.Disposed);
    }

    [Fact]
    public void MissingPlatformProviderIsNotSupported()
    {
        Exception[] unsupported = [new PlatformNotSupportedException(),
            ManagementError(ManagementStatus.InvalidClass),
            ManagementError(ManagementStatus.InvalidNamespace),
            ManagementError(ManagementStatus.ProviderNotFound)];
        foreach (var error in unsupported)
            AssertUnavailable(Read(() => throw error), FactAvailability.NotSupported);
    }

    [Fact]
    public void GenericFailureRemainsReadErrorWithoutSensitiveMessage()
    {
        var fact = Read(() => throw new IOException("private process detail"));
        AssertUnavailable(fact, FactAvailability.ReadError);
        Assert.DoesNotContain("private", fact.UnavailableReason ?? "");
    }

    [Fact]
    public void PrimaryDenialSurvivesEnumeratorCleanupFailure()
    {
        var rows = new ThrowingRows(new UnauthorizedAccessException(), new IOException());
        var fact = Read(() => rows);
        AssertUnavailable(fact, FactAvailability.InsufficientPrivilege);
        Assert.Contains("清理失敗", fact.UnavailableReason);
        Assert.True(rows.Disposed);
    }

    [Fact]
    public void CleanupDenialDoesNotPromoteSuccessfulAcquisitionToPrivilegeFailure()
    {
        var rows = new ThrowingRows(null, new UnauthorizedAccessException());
        var fact = Read(() => rows);
        AssertUnavailable(fact, FactAvailability.ReadError);
        Assert.Contains("清理失敗", fact.UnavailableReason);
        Assert.True(rows.Disposed);
    }

    [Fact]
    public void PartialEnumerationIsNotACompleteSuccessfulInventory()
    {
        var rows = new ThrowingRows(new IOException(), null);
        var fact = Read(() => rows);
        AssertUnavailable(fact, FactAvailability.ReadError);
        Assert.True(rows.Disposed);
    }

    [Fact]
    public void CountEnumerationDisagreementCannotSucceed()
    {
        var rows = new ThrowingRows(null, null, reportedCount: 2);
        AssertUnavailable(Read(() => rows), FactAvailability.ReadError);
    }

    [Fact]
    public void OversizedSuppliedInventoryDoesNotYieldAPartialTopFive()
    {
        var rows = new ThrowingRows(null, null, reportedCount: 65_537);
        AssertUnavailable(Read(() => rows), FactAvailability.ReadError);
    }

    private static HardwareFact Read(AdvancedSupplementFactsService.DiskIoProbe probe)
        => AdvancedSupplementFactsService.DiskIoFact(At, probe);

    private static ManagementException ManagementError(ManagementStatus status)
    {
        var constructor = typeof(ManagementException).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null,
            [typeof(ManagementStatus), typeof(string), typeof(ManagementBaseObject)], null)
            ?? throw new InvalidOperationException("ManagementException status constructor was not found.");
        return (ManagementException)constructor.Invoke([status, "private", null]);
    }

    private static void AssertUnavailable(HardwareFact fact, FactAvailability expected)
    {
        Assert.Equal(expected, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
    }

    private sealed class ThrowingRows(Exception? primary, Exception? cleanup, int reportedCount = 1)
        : IReadOnlyList<AdvancedSupplementFactsService.DiskIoSource>
    {
        public bool Disposed { get; private set; }
        public int Count => reportedCount;
        public AdvancedSupplementFactsService.DiskIoSource this[int index] => new("p", 0, 0);
        public IEnumerator<AdvancedSupplementFactsService.DiskIoSource> GetEnumerator() => new Cursor(this, primary, cleanup);
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        private sealed class Cursor(ThrowingRows owner, Exception? primary, Exception? cleanup) : IEnumerator<AdvancedSupplementFactsService.DiskIoSource>
        {
            private int position;
            public AdvancedSupplementFactsService.DiskIoSource Current => new("p", 0, 0);
            object IEnumerator.Current => Current;
            public bool MoveNext()
            {
                if (position++ == 0) return true;
                if (primary is not null) throw primary;
                return false;
            }
            public void Reset() => throw new NotSupportedException();
            public void Dispose()
            {
                owner.Disposed = true;
                if (cleanup is not null) throw cleanup;
            }
        }
    }
}

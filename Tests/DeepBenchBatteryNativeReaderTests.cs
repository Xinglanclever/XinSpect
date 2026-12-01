using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace XinSpect.Tests;

// Candidate-only internal-boundary tests. No WMI objects or native operations are created.
public class DeepBenchBatteryNativeReaderTests
{
    private static readonly DateTimeOffset At = DateTimeOffset.UnixEpoch;

    [Theory]
    [InlineData(0)]
    [InlineData(50)]
    [InlineData(100)]
    public void SingleVisibleCharge_IsRetainedAsUnknownIntervalWithoutNumericMinutes(int percent)
    {
        var reader = new FakeReader(read: () => (ushort)percent);
        var fact = Read(reader);
        Assert.Equal(FactAvailability.Unknown, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Contains($"電量 {percent}%", fact.Value);
        Assert.Contains("可見首筆", fact.Value);
        Assert.Contains("不是放電區間", fact.Value);
        Assert.Contains("來源更新時間未知", fact.Source);
        Assert.Equal((1, 1, 1), (reader.Moves, reader.Reads, reader.Disposals));
    }

    [Fact]
    public void ConfirmedEmptyVisibleEnumeration_IsNotApplicableWithinItsScopeOnly()
    {
        var reader = new FakeReader(move: () => false);
        var fact = Read(reader);
        Assert.Equal(FactAvailability.NotApplicable, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("本次權限可見", fact.UnavailableReason);
        Assert.Contains("不證明所有電池硬體皆不存在", fact.UnavailableReason);
        Assert.Equal((1, 0, 1), (reader.Moves, reader.Reads, reader.Disposals));
    }

    [Fact]
    public void VisibleRowWithMissingCharge_IsUnknownAndNeverReplacedByZero()
    {
        var reader = new FakeReader(read: () => null);
        var fact = Read(reader);
        Assert.Equal(FactAvailability.Unknown, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("尚未回報", fact.Value);
        Assert.Contains("未回報", fact.UnavailableReason);
        Assert.Equal(1, reader.Disposals);
    }

    public static IEnumerable<object[]> MalformedCharges()
    {
        yield return [101];
        yield return [-1];
        yield return [ushort.MaxValue];
        yield return [uint.MaxValue];
        yield return [double.NaN];
        yield return [double.PositiveInfinity];
        yield return ["50"];
        yield return [true];
        yield return [50d];
        yield return [50f];
        yield return [50m];
        yield return [50L];
        yield return [50UL];
        yield return [DBNull.Value];
    }

    [Theory]
    [MemberData(nameof(MalformedCharges))]
    public void MalformedNativeCharge_IsReadErrorAndOwnedReaderIsDisposed(object raw)
    {
        var reader = new FakeReader(read: () => raw);
        AssertFailure(Read(reader), FactAvailability.ReadError);
        Assert.Equal(1, reader.Disposals);
    }

    [Fact]
    public void NativeScalarIntegerRepresentationsKeepRealZero()
    {
        foreach (object raw in new object[] { (byte)0, (ushort)0, 0u, 0 })
        {
            var fact = Read(new FakeReader(read: () => raw));
            Assert.Equal(FactAvailability.Unknown, fact.Availability);
            Assert.Equal(FactTrustLevel.Reported, fact.Trust);
            Assert.Contains("電量 0%", fact.Value);
            Assert.Null(fact.NumericValue);
        }
    }

    [Fact]
    public void OpeningFailure_DoesNotBecomeEmptyEnumeration()
    {
        var denied = DeepBenchSecondWaveFactsService.BatteryChargeFact(At, _ => throw new UnauthorizedAccessException(), () => TimeSpan.Zero);
        AssertFailure(denied, FactAvailability.InsufficientPrivilege);
        var failed = DeepBenchSecondWaveFactsService.BatteryChargeFact(At, _ => throw new IOException(), () => TimeSpan.Zero);
        AssertFailure(failed, FactAvailability.ReadError);
    }

    [Fact]
    public void PrimaryAccessDenialSurvivesCleanupFailure()
    {
        var reader = new FakeReader(move: () => throw new UnauthorizedAccessException(), dispose: () => throw new IOException());
        var fact = Read(reader);
        AssertFailure(fact, FactAvailability.InsufficientPrivilege);
        Assert.Contains("清理亦失敗", fact.UnavailableReason);
        Assert.Equal((1, 0, 1), (reader.Moves, reader.Reads, reader.Disposals));
    }

    [Fact]
    public void PrimaryReadFailureSurvivesCleanupAccessDenial()
    {
        var reader = new FakeReader(read: () => throw new IOException(), dispose: () => throw new UnauthorizedAccessException());
        var fact = Read(reader);
        AssertFailure(fact, FactAvailability.ReadError);
        Assert.Contains("清理亦失敗", fact.UnavailableReason);
        Assert.Equal(1, reader.Disposals);
    }

    [Fact]
    public void CleanupOnlyFailureRejectsEvenAValidReadAndEmptyEnumeration()
    {
        foreach (bool hasRow in new[] { false, true })
        {
            var reader = new FakeReader(move: () => hasRow, dispose: () => throw new UnauthorizedAccessException());
            var fact = Read(reader);
            AssertFailure(fact, FactAvailability.ReadError);
            Assert.Contains("資源清理失敗", fact.UnavailableReason);
        }
    }

    [Fact]
    public void AllOwnedResourcesAreAttemptedInOrderEvenWhenDisposalThrows()
    {
        var attempts = new List<int>();
        var error = Assert.Throws<AggregateException>(() => DeepBenchSecondWaveFactsService.DisposeBatteryChargeResources(
            new Resource(() => { attempts.Add(1); throw new IOException(); }),
            new Resource(() => { attempts.Add(2); throw new UnauthorizedAccessException(); }),
            new Resource(() => attempts.Add(3)),
            new Resource(() => attempts.Add(4))));
        Assert.Equal(new[] { 1, 2, 3, 4 }, attempts);
        Assert.Equal(2, error.InnerExceptions.Count);
    }

    [Fact]
    public void ExpiredBudgetBeforeOpenSkipsAllAcquisition()
    {
        bool opened = false;
        var fact = DeepBenchSecondWaveFactsService.BatteryChargeFact(At, _ => { opened = true; return new FakeReader(); },
            () => DeepBenchSecondWaveFactsService.BatteryChargeBudget);
        AssertFailure(fact, FactAvailability.ReadError);
        Assert.False(opened);
        Assert.Contains("協作式兩秒", fact.UnavailableReason);
    }

    [Theory]
    [InlineData("factory")]
    [InlineData("move")]
    [InlineData("read")]
    [InlineData("dispose")]
    public void BudgetChecksAfterReturningOperationsRejectLateValuesAndDisposeReader(string stage)
    {
        TimeSpan elapsed = TimeSpan.Zero;
        void Advance(string current) { if (current == stage) elapsed = DeepBenchSecondWaveFactsService.BatteryChargeBudget; }
        var reader = new FakeReader(
            move: () => { Advance("move"); return true; },
            read: () => { Advance("read"); return (ushort)50; },
            dispose: () => Advance("dispose"));
        var fact = DeepBenchSecondWaveFactsService.BatteryChargeFact(At, _ => { Advance("factory"); return reader; }, () => elapsed);
        AssertFailure(fact, FactAvailability.ReadError);
        Assert.Contains("協作式兩秒", fact.UnavailableReason);
        Assert.Equal(1, reader.Disposals);
        if (stage == "factory") Assert.Equal(0, reader.Moves);
        if (stage is "factory" or "move") Assert.Equal(0, reader.Reads);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(50)]
    [InlineData(100)]
    public void NativeMissingAndKnownCharge_UnknownEvidenceSurvivesPublicSnapshotJson(int? percent)
    {
        var fact = Read(new FakeReader(read: () => percent.HasValue ? (object)(ushort)percent.Value : null));
        BatteryObservationSnapshotAssertions.AssertUnknownRetained(fact);
    }

    [Fact]
    public void LateCleanupRejectsEmptyResultButDoesNotOverwritePrimaryAccessDenial()
    {
        TimeSpan elapsed = TimeSpan.Zero;
        var empty = new FakeReader(move: () => false, dispose: () => elapsed = DeepBenchSecondWaveFactsService.BatteryChargeBudget);
        var lateEmpty = DeepBenchSecondWaveFactsService.BatteryChargeFact(At, _ => empty, () => elapsed);
        AssertFailure(lateEmpty, FactAvailability.ReadError);
        Assert.Contains("協作式兩秒", lateEmpty.UnavailableReason);
        elapsed = TimeSpan.Zero;
        var denied = new FakeReader(move: () => throw new UnauthorizedAccessException(),
            dispose: () => elapsed = DeepBenchSecondWaveFactsService.BatteryChargeBudget);
        var lateDenied = DeepBenchSecondWaveFactsService.BatteryChargeFact(At, _ => denied, () => elapsed);
        AssertFailure(lateDenied, FactAvailability.InsufficientPrivilege);
        Assert.DoesNotContain("預算", lateDenied.UnavailableReason);
        Assert.Equal(1, denied.Disposals);
    }

    private static HardwareFact Read(FakeReader reader)
        => DeepBenchSecondWaveFactsService.BatteryChargeFact(At, _ => reader, () => TimeSpan.Zero);

    private static void AssertFailure(HardwareFact fact, FactAvailability availability)
    {
        Assert.Equal(availability, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Empty(fact.Value);
    }

    private sealed class FakeReader(Func<bool>? move = null, Func<object?>? read = null, Action? dispose = null)
        : DeepBenchSecondWaveFactsService.IBatteryChargeReader
    {
        public int Moves, Reads, Disposals;
        public bool MoveNext() { Moves++; return move?.Invoke() ?? true; }
        public object? ReadCharge() { Reads++; return read is null ? (ushort)50 : read(); }
        public void Dispose() { Disposals++; dispose?.Invoke(); }
    }

    private sealed class Resource(Action dispose) : IDisposable { public void Dispose() => dispose(); }
}

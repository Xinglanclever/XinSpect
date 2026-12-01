using System;
using System.IO;
using System.Security;
using System.Management;
using System.Reflection;
using System.Text.Json;
using Xunit;

namespace XinSpect.Tests;

// All tests use the original public BatteryFact/BatteryProbe API; no new helper is required.
public class DeepBenchBatteryObservationTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void SuppliedNull_IsUnknown_NotProofOfNoBattery()
    {
        var fact = DeepBenchSecondWaveFactsService.BatteryFact(At, () => null);
        AssertUnavailable(fact, FactAvailability.Unknown);
        Assert.Contains("缺樣本不能證明", fact.UnavailableReason);
    }

    [Theory]
    [InlineData(0d, 0d)]
    [InlineData(50d, 50d)]
    [InlineData(100d, 100d)]
    [InlineData(100d, 99d)]
    public void ZeroMinutes_IsInsufficientInterval_NotASuccessfulZero(double start, double end)
        => AssertUnavailable(DeepBenchSecondWaveFactsService.BatteryFact(At, () => (0, start, end)), FactAvailability.Unknown);

    [Theory]
    [InlineData(-1, 50d, 50d)]
    [InlineData(int.MinValue, 50d, 50d)]
    [InlineData(30, -0.01d, 0d)]
    [InlineData(30, 100.01d, 50d)]
    [InlineData(30, 50d, -0.01d)]
    [InlineData(30, 100d, 100.01d)]
    [InlineData(30, 50d, 51d)]
    [InlineData(0, 50d, 51d)]
    [InlineData(30, double.NaN, 0d)]
    [InlineData(30, 50d, double.NaN)]
    [InlineData(30, double.PositiveInfinity, 50d)]
    [InlineData(30, 50d, double.PositiveInfinity)]
    [InlineData(30, double.NegativeInfinity, 0d)]
    [InlineData(30, 50d, double.NegativeInfinity)]
    public void MalformedDurationPercentagesOrIncreasingCharge_AreReadErrors(int minutes, double start, double end)
        => AssertUnavailable(DeepBenchSecondWaveFactsService.BatteryFact(At, () => (minutes, start, end)), FactAvailability.ReadError);

    [Theory]
    [InlineData(1, 0d, 0d)]
    [InlineData(1, 100d, 100d)]
    [InlineData(30, 50d, 50d)]
    [InlineData(90, 100d, 80d)]
    [InlineData(120, 100d, 0d)]
    [InlineData(3, 50.75d, 50.25d)]
    public void PositiveIntervalWithValidEndpoints_PreservesReportedMinutesIncludingZeroDrop(int minutes, double start, double end)
    {
        int calls = 0;
        var fact = DeepBenchSecondWaveFactsService.BatteryFact(At, () =>
        {
            calls++;
            return (minutes, start, end);
        });
        Assert.Equal(1, calls);
        Assert.Equal(DeepBenchSecondWaveFactsService.BatteryKey, fact.Key);
        Assert.Equal("tu.battery", fact.Key);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal((double)minutes, fact.NumericValue);
        Assert.Equal("分鐘", fact.Unit);
        Assert.Contains("不是電池設計容量", fact.Value);
    }

    [Fact]
    public void ReadFailureAndDeniedAccess_AreNotCollapsedToNoBattery()
    {
        AssertUnavailable(DeepBenchSecondWaveFactsService.BatteryFact(At, () => throw new IOException("synthetic")), FactAvailability.ReadError);
        AssertUnavailable(DeepBenchSecondWaveFactsService.BatteryFact(At, () => throw new UnauthorizedAccessException()), FactAvailability.InsufficientPrivilege);
        AssertUnavailable(DeepBenchSecondWaveFactsService.BatteryFact(At, () => throw new SecurityException()), FactAvailability.InsufficientPrivilege);
        AssertUnavailable(DeepBenchSecondWaveFactsService.BatteryFact(At, () => throw new System.ComponentModel.Win32Exception(5)), FactAvailability.InsufficientPrivilege);
        AssertUnavailable(DeepBenchSecondWaveFactsService.BatteryFact(At, () => throw new System.Runtime.InteropServices.COMException("denied", unchecked((int)0x80070005))), FactAvailability.InsufficientPrivilege);
    }

    [Fact]
    public void TwoEndpoints_DoNotClaimACompleteCurveOrKnownSourceUpdateTime()
    {
        var fact = DeepBenchSecondWaveFactsService.BatteryFact(At, () => (30, 50, 50));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Contains("不是完整放電曲線", fact.Value);
        Assert.Contains("不代表沒有耗電", fact.Value);
        Assert.Contains("來源更新時間未知", fact.Source);
        Assert.Contains("本程式採集時刻不是端點樣本時間", fact.Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOrZeroInterval_UnknownStateAndTextSurvivePublicSnapshotJson(bool zeroInterval)
    {
        var fact = zeroInterval
            ? DeepBenchSecondWaveFactsService.BatteryFact(At, () => (0, 80, 80))
            : DeepBenchSecondWaveFactsService.BatteryFact(At, () => null);
        BatteryObservationSnapshotAssertions.AssertUnknownRetained(fact);
        if (zeroInterval) Assert.Contains("80%→80%", fact.Value);
    }

    [Fact]
    public void ManagedWmiStatusAndNonComAccessDeniedHresult_AreClassifiedWithoutWmi()
    {
        var constructor = typeof(ManagementException).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null, [typeof(ManagementStatus), typeof(string), typeof(ManagementBaseObject)], modifiers: null);
        Assert.NotNull(constructor);
        var managementError = (ManagementException)constructor.Invoke([ManagementStatus.AccessDenied, "synthetic", null]);
        Assert.Equal(ManagementStatus.AccessDenied, managementError.ErrorCode);
        AssertUnavailable(DeepBenchSecondWaveFactsService.BatteryFact(At, () => throw managementError), FactAvailability.InsufficientPrivilege);
        AssertUnavailable(DeepBenchSecondWaveFactsService.BatteryFact(At, () => throw new HresultDenied()), FactAvailability.InsufficientPrivilege);
    }

    private sealed class HresultDenied : Exception
    {
        public HresultDenied() => HResult = unchecked((int)0x80070005);
    }

    private static void AssertUnavailable(HardwareFact fact, FactAvailability expected)
    {
        Assert.Equal("tu.battery", fact.Key);
        Assert.Equal(expected, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
        if (expected == FactAvailability.Unknown) Assert.False(string.IsNullOrWhiteSpace(fact.Value));
    }
}

// Uses only existing public snapshot APIs. Shared by native-free interval and boundary suites.
internal static class BatteryObservationSnapshotAssertions
{
    internal static void AssertUnknownRetained(HardwareFact fact)
    {
        Assert.Equal(FactAvailability.Unknown, fact.Availability);
        var snapshot = HardwareSnapshotService.Create("battery-observation-candidate", new[] { fact }, includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        var saved = Assert.Single(snapshot.Facts);
        Assert.Equal(fact.Key, saved.Key);
        Assert.Equal(FactAvailability.Unknown, saved.Availability);
        Assert.Equal(fact.Value, saved.Value);
        Assert.Equal(fact.UnavailableReason, saved.UnavailableReason);
        Assert.Equal(fact.Trust, saved.Trust);
        Assert.Null(saved.NumericValue);
        using var document = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        var row = Assert.Single(document.RootElement.GetProperty("facts").EnumerateArray());
        Assert.Equal("tu.battery", row.GetProperty("key").GetString());
        Assert.Equal("Unknown", row.GetProperty("availability").GetString());
        Assert.Equal(fact.Value, row.GetProperty("value").GetString());
        Assert.Equal(fact.UnavailableReason, row.GetProperty("unavailableReason").GetString());
        Assert.Equal(fact.Trust.ToString(), row.GetProperty("trust").GetString());
        Assert.Equal(fact.Source, row.GetProperty("source").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
    }
}

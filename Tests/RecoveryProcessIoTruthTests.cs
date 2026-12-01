using System.ComponentModel;
using System.IO;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.Json;
using Xunit;

namespace XinSpect.Tests;

// Same original public APIs only. Run this exact file against source-base.cs.txt for negative controls.
// Offline delegates/publication do not execute WMI or prove correctness of a native result.
public sealed class RecoveryProcessIoTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 1, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(-1, 1, 10L)]
    [InlineData(1, -1, 10L)]
    [InlineData(1, 1, -1L)]
    public void InvalidAggregateFieldsCannotBecomePresent(int samples, int processes, long bytes)
    {
        int calls = 0;
        var fact = RecoveryInventoryFactsService.ProcessIoFact(At, () =>
        { calls++; return new(samples, processes, bytes); });
        Assert.Equal(1, calls);
        AssertUnavailable(fact, FactAvailability.ReadError);
        AssertSnapshotPreserves(fact);
    }

    [Theory]
    [InlineData(0, 0L)]
    [InlineData(3, 123L)]
    public void NoSamplesDoNotProveKnownZeroOrCompleteIo(int processes, long bytes)
    {
        var fact = RecoveryInventoryFactsService.ProcessIoFact(At, () => new(0, processes, bytes));
        AssertUnavailable(fact, FactAvailability.Unknown);
        Assert.False(string.IsNullOrWhiteSpace(fact.Value));
        AssertSnapshotPreserves(fact);
    }

    [Fact]
    public void ExplicitMeasuredZeroRetainsReportedPresentBytes()
    {
        var fact = RecoveryInventoryFactsService.ProcessIoFact(At, () => new(1, 1, 0));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal(0d, fact.NumericValue);
        Assert.Equal("bytes", fact.Unit);
        AssertSnapshotPreserves(fact);
    }

    [Fact]
    public void ValidAggregateKeepsNumbersAndStatesScopeWithoutClaimingMachineBootTotalOrRate()
    {
        int calls = 0;
        var fact = RecoveryInventoryFactsService.ProcessIoFact(At, () =>
        { calls++; return new(5, 3, 12345); });
        Assert.Equal(1, calls);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(12345d, fact.NumericValue);
        Assert.Contains("樣本 5、程序 3", fact.Value);
        Assert.Contains("不列程序名稱", fact.Value);
        Assert.Contains("不是全機 since-boot 總量", fact.Value);
        Assert.Contains("也不是 bytes/s", fact.Value);
        Assert.Contains("不產生排行", fact.Value);
        Assert.Contains("Win32_Process.ReadTransferCount", fact.Source);
        Assert.Contains("來源更新時間未知", fact.Source);
        AssertSnapshotPreserves(fact);
    }

    [Fact]
    public void SuppliedNullKeepsOriginalReadErrorContract()
    {
        var fact = RecoveryInventoryFactsService.ProcessIoFact(At, () => null);
        AssertUnavailable(fact, FactAvailability.ReadError);
        AssertSnapshotPreserves(fact);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void ProviderExceptionNeverPublishesZeroAndExplicitDenialIsNotGenericReadError(int kind)
    {
        const string privateMessage = "PRIVATE-IO-PROVIDER-DETAIL";
        Exception error = kind switch
        {
            0 => new UnauthorizedAccessException(privateMessage),
            1 => new SecurityException(privateMessage),
            2 => new Win32Exception(5, privateMessage),
            3 => new COMException(privateMessage, unchecked((int)0x80070005)),
            4 => ManagementAccessDenied(privateMessage),
            5 => new IOException(privateMessage),
            6 => new OperationCanceledException(privateMessage),
            7 => new Win32Exception(50, privateMessage),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        int calls = 0;
        var fact = RecoveryInventoryFactsService.ProcessIoFact(At, () => { calls++; throw error; });
        Assert.Equal(1, calls);
        AssertUnavailable(fact, kind < 5 ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError);
        Assert.DoesNotContain(privateMessage, fact.UnavailableReason);
        AssertSnapshotPreserves(fact);
    }

    [Fact]
    public void ExistingPublicationAndSnapshotKeepUnknownIoReasonAndNoNumericValue()
    {
        var fact = RecoveryInventoryFactsService.ProcessIoFact(At, () => new(0, 0, 0));
        var lab = new EvidenceLabService();
        var property = typeof(EvidenceLabService).GetProperty(nameof(EvidenceLabService.RecoveryInventoryFacts))
            ?? throw new InvalidOperationException("Recovery publication property was not found.");
        property.SetValue(lab, new[] { fact });
        var published = Assert.Single(lab.AllFacts, f => f.Key == RecoveryInventoryFactsService.ProcessIoKey);
        AssertUnavailable(published, FactAvailability.Unknown);
        Assert.Equal(fact.Value, published.Value);
        Assert.Equal(fact.UnavailableReason, published.UnavailableReason);
        AssertSnapshotPreserves(published);
    }

    private static void AssertUnavailable(HardwareFact fact, FactAvailability expected)
    {
        Assert.Equal(RecoveryInventoryFactsService.ProcessIoKey, fact.Key);
        Assert.Equal(expected, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
    }

    private static void AssertSnapshotPreserves(HardwareFact fact)
    {
        var snapshot = HardwareSnapshotService.Create("recovery-process-io-candidate", new[] { fact }, includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        using var document = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        var row = Assert.Single(document.RootElement.GetProperty("facts").EnumerateArray());
        Assert.Equal(fact.Key, row.GetProperty("key").GetString());
        Assert.Equal(fact.Value, row.GetProperty("value").GetString());
        // The established JSON contract omits default Present and null reason.
        if (fact.Availability == FactAvailability.Present)
        {
            Assert.Equal(fact.Availability.ToString(), row.TryGetProperty("availability", out var state)
                ? state.GetString() : nameof(FactAvailability.Present));
            Assert.Equal(fact.UnavailableReason, row.TryGetProperty("unavailableReason", out var reason)
                ? reason.GetString() : null);
        }
        else
        {
            Assert.Equal(fact.Availability.ToString(), row.GetProperty("availability").GetString());
            Assert.Equal(fact.UnavailableReason, row.GetProperty("unavailableReason").GetString());
        }
        Assert.Equal(fact.Trust.ToString(), row.GetProperty("trust").GetString());
        Assert.Equal(fact.Unit, row.GetProperty("unit").GetString());
        Assert.Equal(fact.Source, row.GetProperty("source").GetString());
        Assert.Equal(fact.MeasuredAtUtc.ToUniversalTime(), row.GetProperty("measuredAtUtc").GetDateTimeOffset());
        if (fact.Availability == FactAvailability.Present)
            Assert.Equal(fact.NumericValue!.Value, row.GetProperty("numericValue").GetDouble());
        else
            Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
    }

    private static ManagementException ManagementAccessDenied(string message)
    {
        var constructor = typeof(ManagementException).GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic, null,
            [typeof(ManagementStatus), typeof(string), typeof(ManagementBaseObject)], null)
            ?? throw new InvalidOperationException("ManagementException status constructor was not found.");
        var error = (ManagementException)constructor.Invoke([ManagementStatus.AccessDenied, message, null]);
        Assert.Equal(ManagementStatus.AccessDenied, error.ErrorCode);
        return error;
    }
}

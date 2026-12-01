using System.ComponentModel;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.Json;
using Xunit;

namespace XinSpect.Tests;

// Original public APIs only. Every producer call supplies a delegate: no Collect, real loader or EventLog call.
// Seal this exact file before authoring the source repair. Static predictions are not execution results.
public sealed class RecoveryExhaustTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 19, 0, 0, TimeSpan.Zero);
    private const string PrivateMarker = "synthetic-private-marker-C:/synthetic/exhaust-11111111-2222-3333-4444-555555555555";

    [Fact]
    public void ExistingLegacyCountsKeepReportedNumbersAndNotRootCauseWarning()
    {
        var fact = RecoveryInventoryFactsService.ExhaustFact(At, () => new(4, 3, 1));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal(4d, fact.NumericValue);
        Assert.Equal("筆", fact.Unit);
        Assert.Contains("事件 4", fact.Value);
        Assert.Contains("記憶體 3", fact.Value);
        Assert.Contains("控制代碼 1", fact.Value);
        Assert.Contains("痕跡不是根因", fact.Value);
        AssertSnapshotPreserves(fact);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(4, 3, 1)]
    [InlineData(0, 17, 4)]
    [InlineData(1, 1, 1)]
    [InlineData(int.MaxValue, int.MaxValue, int.MaxValue)]
    [InlineData(1, 0, int.MaxValue)]
    public void NonnegativeSuppliedSummaryIsAcceptedWithoutInventedCategorySumConstraint(int total, int memory, int handles)
    {
        int calls = 0;
        var fact = RecoveryInventoryFactsService.ExhaustFact(At, () => { calls++; return new(total, memory, handles); });
        Assert.Equal(1, calls);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal((double)total, fact.NumericValue);
        Assert.Equal("筆", fact.Unit);
        Assert.Contains("供應摘要", fact.Value);
        Assert.Contains($"事件 {total}", fact.Value);
        Assert.Contains($"記憶體 {memory}", fact.Value);
        Assert.Contains($"控制代碼 {handles}", fact.Value);
        Assert.Contains("未驗證", fact.Source);
        Assert.Contains("來源更新時間", fact.Value);
        Assert.Contains("痕跡不是根因", fact.Value);
        AssertSnapshotPreserves(fact);
    }

    [Theory]
    [InlineData(-1, 0, 0)]
    [InlineData(0, -1, 0)]
    [InlineData(0, 0, -1)]
    [InlineData(int.MinValue, 1, 1)]
    [InlineData(1, int.MinValue, 1)]
    [InlineData(1, 1, int.MinValue)]
    [InlineData(-1, -1, -1)]
    public void EachClearlyNegativeNamedCountIsRejectedBeforePresentPublication(int total, int memory, int handles)
    {
        int calls = 0;
        var fact = RecoveryInventoryFactsService.ExhaustFact(At, () => { calls++; return new(total, memory, handles); });
        Assert.Equal(1, calls);
        AssertUnavailable(fact, FactAvailability.ReadError);
        AssertSnapshotPreserves(fact);
    }

    [Fact]
    public void SuppliedNullKeepsReadErrorWithoutDefaultReaderFallback()
    {
        int calls = 0;
        var fact = RecoveryInventoryFactsService.ExhaustFact(At, () => { calls++; return null; });
        Assert.Equal(1, calls);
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
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(13)]
    [InlineData(14)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(17)]
    public void OnlyVerifiedDirectDenialIsPrivilegeAndExceptionPayloadNeverLeaks(int kind)
    {
        Exception error = ErrorFor(kind);
        int calls = 0;
        var fact = RecoveryInventoryFactsService.ExhaustFact(At, () => { calls++; throw error; });
        Assert.Equal(1, calls);
        AssertUnavailable(fact, kind < 6 ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError);
        Assert.Contains(error.GetType().Name, fact.UnavailableReason);
        Assert.DoesNotContain(PrivateMarker, fact.Value + fact.Source + fact.UnavailableReason);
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
    public void InjectedMeasuredPublicationPreservesSummaryAvailabilityAndMetadata(int scenario)
    {
        HardwareFact fact = FactFor(scenario);
        var lab = new EvidenceLabService();
        var property = typeof(EvidenceLabService).GetProperty(nameof(EvidenceLabService.RecoveryInventoryFacts))
            ?? throw new InvalidOperationException("Recovery inventory publication property not found.");
        // Injection through the actual lease; LoadRecoveryInventory and its native producers are not called.
        EvidenceCollection.Measure(lab, "LoadRecoveryInventory", () => property.SetValue(lab, new[] { fact }), budgetOverride: 0);
        var published = Assert.Single(lab.AllFacts, f => f.Key == RecoveryInventoryFactsService.ExhaustKey);
        AssertScenario(published, scenario);
        Assert.Equal(fact, published);
        var row = Assert.Single(lab.FirmwareSecurityRows, r => r.Name == fact.Name && r.Category == fact.Category);
        Assert.Equal(fact.Availability, row.Availability);
        Assert.Equal(fact.UnavailableReason, row.UnavailableReason);
        Assert.Equal(fact.Source, row.Source);
        Assert.Equal(fact.Value, row.Value);
        AssertSnapshotPreserves(published);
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
    public void OfflinePublicCliPreservesTruthAndDoesNotPretendToRunTheCollector(int scenario)
    {
        HardwareFact fact = FactFor(scenario);
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int calls = 0;
        int exit = CliService.Run(["--json", "evidence", "--only", RecoveryInventoryFactsService.ExhaustKey],
            () => { calls++; return new[] { fact }; }, stdout, stderr);
        Assert.Equal(scenario < 2 ? CliService.ExitOk : CliService.ExitPartial, exit);
        Assert.Equal(1, calls);
        Assert.Equal("", stderr.ToString());
        AssertScenario(fact, scenario);
        using var document = JsonDocument.Parse(stdout.ToString());
        var root = document.RootElement;
        Assert.Equal(1, root.GetProperty("count").GetInt32());
        Assert.Equal(1, root.GetProperty("totalCollected").GetInt32());
        Assert.Equal(scenario < 2, root.GetProperty("allPresent").GetBoolean());
        var row = Assert.Single(root.GetProperty("facts").EnumerateArray());
        Assert.Equal(fact.Key, row.GetProperty("key").GetString());
        Assert.Equal(fact.Availability.ToString(), row.GetProperty("availability").GetString());
        Assert.Equal(fact.Value, row.GetProperty("value").GetString());
        Assert.Equal(fact.Source, row.GetProperty("source").GetString());
        Assert.Equal(fact.Unit, row.GetProperty("unit").GetString());
        Assert.Equal(fact.Trust.ToString(), row.GetProperty("trust").GetString());
        Assert.Equal(fact.UnavailableReason, row.GetProperty("unavailableReason").ValueKind == JsonValueKind.Null
            ? null : row.GetProperty("unavailableReason").GetString());
        if (scenario < 2) Assert.Equal(fact.NumericValue!.Value, row.GetProperty("numericValue").GetDouble());
        else Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
        Assert.DoesNotContain(PrivateMarker, stdout.ToString());
    }

    private static HardwareFact FactFor(int scenario) => scenario switch
    {
        0 => RecoveryInventoryFactsService.ExhaustFact(At, () => new(0, 0, 0)),
        1 => RecoveryInventoryFactsService.ExhaustFact(At, () => new(4, 3, 1)),
        2 => RecoveryInventoryFactsService.ExhaustFact(At, () => null),
        3 => RecoveryInventoryFactsService.ExhaustFact(At, () => new(1, -1, 0)),
        4 => RecoveryInventoryFactsService.ExhaustFact(At, () => new(-1, 0, 0)),
        5 => RecoveryInventoryFactsService.ExhaustFact(At, () => throw new UnauthorizedAccessException(PrivateMarker)),
        6 => RecoveryInventoryFactsService.ExhaustFact(At, () => throw new IOException(PrivateMarker)),
        7 => RecoveryInventoryFactsService.ExhaustFact(At, () => throw new InvalidOperationException(PrivateMarker, new UnauthorizedAccessException(PrivateMarker))),
        _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
    };

    private static void AssertScenario(HardwareFact fact, int scenario)
    {
        if (scenario < 2)
        {
            Assert.Equal(FactAvailability.Present, fact.Availability);
            Assert.Equal(FactTrustLevel.Reported, fact.Trust);
            Assert.Contains("供應摘要", fact.Value);
            Assert.Contains("未驗證", fact.Source);
            Assert.Equal(scenario == 0 ? 0d : 4d, fact.NumericValue);
            Assert.Contains("痕跡不是根因", fact.Value);
        }
        else AssertUnavailable(fact, scenario == 5 ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError);
        Assert.DoesNotContain(PrivateMarker, fact.Value + fact.Source + fact.UnavailableReason);
    }

    private static void AssertUnavailable(HardwareFact fact, FactAvailability availability)
    {
        Assert.Equal(availability, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Equal("筆", fact.Unit);
        Assert.Equal(RecoveryInventoryFactsService.ExhaustKey, fact.Key);
        Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.False(string.IsNullOrWhiteSpace(fact.Source));
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
        Assert.InRange(fact.UnavailableReason!.Length, 1, 512);
    }

    private static void AssertSnapshotPreserves(HardwareFact fact)
    {
        var snapshot = HardwareSnapshotService.Create("synthetic-recovery-exhaust", new[] { fact }, includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        using var document = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        var row = Assert.Single(document.RootElement.GetProperty("facts").EnumerateArray());
        Assert.Equal(fact.Key, row.GetProperty("key").GetString());
        Assert.Equal(fact.Value, row.GetProperty("value").GetString());
        if (fact.Availability == FactAvailability.Present)
        {
            Assert.Equal(nameof(FactAvailability.Present), row.TryGetProperty("availability", out var state)
                ? state.GetString() : nameof(FactAvailability.Present));
            Assert.Equal(fact.UnavailableReason, row.TryGetProperty("unavailableReason", out var reason) ? reason.GetString() : null);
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
        else Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
    }

    private static Exception ErrorFor(int kind) => kind switch
    {
        0 => new UnauthorizedAccessException(PrivateMarker),
        1 => new SecurityException(PrivateMarker),
        2 => new Win32Exception(5, PrivateMarker),
        3 => new COMException(PrivateMarker, unchecked((int)0x80070005)),
        4 => new SyntheticHresultException(unchecked((int)0x80070005)),
        5 => new SyntheticEventLogException(5),
        6 => new Exception(PrivateMarker),
        7 => new IOException(PrivateMarker),
        8 => new TimeoutException(PrivateMarker),
        9 => new OperationCanceledException(PrivateMarker),
        10 => new Win32Exception(13, PrivateMarker),
        11 => new COMException(PrivateMarker, unchecked((int)0x80004005)),
        12 => new InvalidOperationException(PrivateMarker, new UnauthorizedAccessException(PrivateMarker)),
        13 => new AggregateException(PrivateMarker, new UnauthorizedAccessException(PrivateMarker)),
        14 => new SyntheticEventLogException(1460),
        15 => new SyntheticEventLogException(259),
        16 => new EventLogException(PrivateMarker, new UnauthorizedAccessException(PrivateMarker)),
        17 => new SyntheticHresultException(unchecked((int)0x80040005)),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    // Synthetic managed error fixtures; their construction does not open EventLog or call a provider.
    private sealed class SyntheticEventLogException(int code) : EventLogException(code);
    private sealed class SyntheticHresultException : Exception
    {
        public SyntheticHresultException(int code) : base(PrivateMarker) => HResult = code;
    }
}

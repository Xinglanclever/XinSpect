using System.ComponentModel;
using System.IO;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.Json;
using Xunit;

namespace XinSpect.Tests;

// Original public APIs only; every fact call supplies a delegate. No Collect, WMI, real loader or executable CLI.
// Seal this file against literal original source before repair. Predictions are static, not executed results.
public sealed class RecoveryDirectXTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);
    private const string PrivateMarker = "fixture-private-C:/private/directx-11111111-2222-3333-4444-555555555555";

    [Fact]
    public void ExistingValidControlKeepsPublicRecordCountsAndNoRenderingWording()
    {
        var fact = RecoveryDisplayFactsService.DirectXFact(At, () => new(2, 2, 1));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal(2d, fact.NumericValue);
        Assert.Equal("張", fact.Unit);
        Assert.Contains("顯示卡 2", fact.Value);
        Assert.Contains("不跑渲染測試", fact.Value);
        AssertSnapshotPreserves(fact);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 0, 0)]
    [InlineData(2, 2, 1)]
    [InlineData(0, 17, 4)]
    [InlineData(int.MaxValue, int.MaxValue, int.MaxValue)]
    [InlineData(1, -1, 1)]
    [InlineData(1, int.MinValue, 0)]
    [InlineData(0, int.MaxValue, int.MaxValue)]
    public void SuppliedCountsRemainReportedWhileOpaqueLegacyFieldIsNotReinterpreted(int adapters, int hardware, int wddm)
    {
        int calls = 0;
        var fact = RecoveryDisplayFactsService.DirectXFact(At, () => { calls++; return new(adapters, hardware, wddm); });
        Assert.Equal(1, calls);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal((double)adapters, fact.NumericValue);
        Assert.Equal("張", fact.Unit);
        Assert.Contains("提供者回報", fact.Value);
        Assert.Contains($"顯示卡 {adapters}", fact.Value);
        Assert.Contains($"HardwareFeatureLevel 摘要欄位 {hardware}", fact.Value);
        Assert.Contains($"WDDM 3.0 卡數 {wddm}", fact.Value);
        Assert.Contains("未定義", fact.Value);
        Assert.Contains("未驗證", fact.Source);
        Assert.Contains("提供者", fact.Source);
        Assert.Contains("不跑渲染測試", fact.Value);
        AssertSnapshotPreserves(fact);
    }

    [Theory]
    [InlineData(-1, 0, 0)]
    [InlineData(0, 0, -1)]
    [InlineData(-1, 0, -1)]
    [InlineData(int.MinValue, int.MaxValue, 0)]
    [InlineData(0, int.MinValue, int.MinValue)]
    [InlineData(int.MaxValue, 0, int.MinValue)]
    public void ClearlyNegativeExplicitCountsCannotBePresent(int adapters, int hardware, int wddm)
    {
        var fact = RecoveryDisplayFactsService.DirectXFact(At, () => new(adapters, hardware, wddm));
        AssertUnavailable(fact, FactAvailability.ReadError);
        AssertSnapshotPreserves(fact);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SuppliedNullKeepsOriginalReadErrorRatherThanFallingBackToWmi(bool explicitDefault)
    {
        int calls = 0;
        var fact = RecoveryDisplayFactsService.DirectXFact(At, () =>
        { calls++; return explicitDefault ? default(RecoveryDisplayFactsService.DirectXState) : null; });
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
    public void ExactDirectDenialIsClassifiedAndOnlyExceptionTypeIsPublished(int kind)
    {
        Exception error = ExceptionFor(kind);
        int calls = 0;
        var fact = RecoveryDisplayFactsService.DirectXFact(At, () => { calls++; throw error; });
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
    public void InjectedMeasuredPublicationKeepsAvailabilityScopeAndSnapshotMetadata(int scenario)
    {
        HardwareFact fact = FactFor(scenario);
        var lab = new EvidenceLabService();
        var property = typeof(EvidenceLabService).GetProperty(nameof(EvidenceLabService.RecoveryDisplayFacts))
            ?? throw new InvalidOperationException("Recovery publication property was not found.");
        // This action injects a fact through the publication lease; it does not call LoadRecoveryDisplay.
        EvidenceCollection.Measure(lab, "LoadRecoveryDisplay", () => property.SetValue(lab, new[] { fact }), budgetOverride: 0);
        var published = Assert.Single(lab.AllFacts, f => f.Key == RecoveryDisplayFactsService.DirectXKey);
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
    public void OfflinePublicCliPreservesSummaryTruthAndPartialExitCode(int scenario)
    {
        HardwareFact fact = FactFor(scenario);
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int calls = 0;
        int exit = CliService.Run(["--json", "evidence", "--only", RecoveryDisplayFactsService.DirectXKey],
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
        0 => RecoveryDisplayFactsService.DirectXFact(At, () => new(0, 0, 0)),
        1 => RecoveryDisplayFactsService.DirectXFact(At, () => new(2, 17, 1)),
        2 => RecoveryDisplayFactsService.DirectXFact(At, () => null),
        3 => RecoveryDisplayFactsService.DirectXFact(At, () => new(-1, 0, 0)),
        4 => RecoveryDisplayFactsService.DirectXFact(At, () => new(1, 0, -1)),
        5 => RecoveryDisplayFactsService.DirectXFact(At, () => throw new UnauthorizedAccessException(PrivateMarker)),
        6 => RecoveryDisplayFactsService.DirectXFact(At, () => throw new IOException(PrivateMarker)),
        _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
    };

    private static void AssertScenario(HardwareFact fact, int scenario)
    {
        if (scenario < 2)
        {
            Assert.Equal(FactAvailability.Present, fact.Availability);
            Assert.Equal(FactTrustLevel.Reported, fact.Trust);
            Assert.Contains("提供者回報", fact.Value);
            Assert.Contains("未驗證", fact.Source);
            Assert.Equal(scenario == 0 ? 0d : 2d, fact.NumericValue);
            Assert.Contains("不跑渲染測試", fact.Value);
        }
        else AssertUnavailable(fact, scenario == 5 ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError);
        Assert.DoesNotContain(PrivateMarker, fact.Value + fact.Source + fact.UnavailableReason);
    }

    private static void AssertUnavailable(HardwareFact fact, FactAvailability expected)
    {
        Assert.Equal(expected, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Equal("張", fact.Unit);
        Assert.Equal(RecoveryDisplayFactsService.DirectXKey, fact.Key);
        Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.False(string.IsNullOrWhiteSpace(fact.Source));
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
    }

    private static void AssertSnapshotPreserves(HardwareFact fact)
    {
        var snapshot = HardwareSnapshotService.Create("recovery-directx-candidate", new[] { fact }, includeSensitive: false);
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

    private static Exception ExceptionFor(int kind) => kind switch
    {
        0 => new UnauthorizedAccessException(PrivateMarker),
        1 => new SecurityException(PrivateMarker),
        2 => ManagementError(ManagementStatus.AccessDenied),
        3 => new Win32Exception(5, PrivateMarker),
        4 => new COMException(PrivateMarker, unchecked((int)0x80070005)),
        5 => new DirectHresultException(),
        6 => new Exception(PrivateMarker),
        7 => new IOException(PrivateMarker),
        8 => new TimeoutException(PrivateMarker),
        9 => new OperationCanceledException(PrivateMarker),
        10 => new NotSupportedException(PrivateMarker),
        11 => new Win32Exception(13, PrivateMarker),
        12 => new COMException(PrivateMarker, unchecked((int)0x80004005)),
        13 => ManagementError(ManagementStatus.InvalidClass),
        14 => new InvalidOperationException(PrivateMarker, new UnauthorizedAccessException(PrivateMarker)),
        15 => new AggregateException(PrivateMarker, new UnauthorizedAccessException(PrivateMarker)),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private sealed class DirectHresultException : Exception
    {
        public DirectHresultException() : base(PrivateMarker) => HResult = unchecked((int)0x80070005);
    }

    private static ManagementException ManagementError(ManagementStatus status)
    {
        var constructor = typeof(ManagementException).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null, [typeof(ManagementStatus), typeof(string), typeof(ManagementBaseObject)], modifiers: null)
            ?? throw new InvalidOperationException("Managed exception fixture constructor unavailable");
        return (ManagementException)constructor.Invoke([status, PrivateMarker, null]);
    }
}

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.Json;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Original public API fixtures; no real bundle/schema validation or native collection.</summary>
public sealed class ExportVerifyTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 14, 0, 0, TimeSpan.Zero);
    private const string PrivateMarker = "fixture-private-message-C:/private/ev012-11111111-2222-3333-4444-555555555555";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingProvider_IsNotAnExecutedFailedSchemaCheck(bool explicitNull)
    {
        var fact = explicitNull ? ExportUxFactsService.VerifyFact(At, probe: null) : ExportUxFactsService.VerifyFact(At);
        AssertUnavailable(fact, FactAvailability.NotSupported);
        Assert.Contains("未接入", fact.Source);
        Assert.Contains("本次未執行", fact.UnavailableReason);
        Assert.DoesNotContain("schema 檢查未通過", fact.Value);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(true, "提供者額外診斷")]
    [InlineData(false, null)]
    [InlineData(false, "")]
    [InlineData(false, " ")]
    [InlineData(false, "缺少 manifest")]
    public void SuppliedVerdict_PreservesBothOutcomesAndUsesReportedNotIndependentMeasurement(bool valid, string? diagnostic)
    {
        int calls = 0;
        var fact = ExportUxFactsService.VerifyFact(At, () => { calls++; return (valid, diagnostic); });
        Assert.Equal(1, calls);
        AssertCommon(fact);
        Assert.Equal(valid ? FactAvailability.Present : FactAvailability.Unknown, fact.Availability);
        Assert.Equal(valid ? FactTrustLevel.Reported : FactTrustLevel.Unknown, fact.Trust);
        Assert.Equal(valid ? (double?)1 : null, fact.NumericValue);
        Assert.Contains("提供者回報", fact.Value);
        Assert.Contains(valid ? "schema 檢查通過" : "schema 檢查未通過", fact.Value);
        Assert.Contains("唯讀檢查", fact.Value);
        Assert.Contains("不代表內容正確", fact.Value);
        AssertSuppliedSource(fact);
        if (valid) Assert.Null(fact.UnavailableReason);
        else
        {
            Assert.False(string.IsNullOrWhiteSpace(fact.Value));
            Assert.Equal("schema 檢查未通過（提供者回報）", fact.UnavailableReason);
            Assert.Contains(string.IsNullOrWhiteSpace(diagnostic) ? "未提供診斷" : diagnostic, fact.Value);
            // Original HardwareFact already normalizes numeric to null. The new signal is no repair warning.
            Assert.DoesNotContain("原本帶了數字", fact.UnavailableReason);
        }
        AssertSnapshotRetained(fact);
    }

    [Fact]
    public void SuppliedDefaultTuple_IsARealFalseVerdictNotAMissingOrNullReturningProvider()
    {
        int calls = 0;
        var fact = ExportUxFactsService.VerifyFact(At, () => { calls++; return default; });
        Assert.Equal(1, calls);
        AssertUnavailable(fact, FactAvailability.Unknown);
        Assert.Equal("schema 檢查未通過（提供者回報）", fact.UnavailableReason);
        Assert.Contains("schema 檢查未通過", fact.Value);
        Assert.Contains("未提供診斷", fact.Value);
        Assert.DoesNotContain("原本帶了數字", fact.UnavailableReason);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData("unauthorized", FactAvailability.InsufficientPrivilege)]
    [InlineData("security", FactAvailability.InsufficientPrivilege)]
    [InlineData("wmi-denied", FactAvailability.InsufficientPrivilege)]
    [InlineData("win32-denied", FactAvailability.InsufficientPrivilege)]
    [InlineData("com-denied", FactAvailability.InsufficientPrivilege)]
    [InlineData("hresult-denied", FactAvailability.InsufficientPrivilege)]
    [InlineData("ordinary", FactAvailability.ReadError)]
    [InlineData("io", FactAvailability.ReadError)]
    [InlineData("timeout", FactAvailability.ReadError)]
    [InlineData("cancel", FactAvailability.ReadError)]
    [InlineData("not-supported", FactAvailability.ReadError)]
    [InlineData("win32-other", FactAvailability.ReadError)]
    [InlineData("com-other", FactAvailability.ReadError)]
    [InlineData("wmi-other", FactAvailability.ReadError)]
    [InlineData("wrapped-denial", FactAvailability.ReadError)]
    [InlineData("aggregate-denial", FactAvailability.ReadError)]
    public void Exceptions_AreClassifiedFromTheDirectFailureWithoutPublishingPrivateMessages(string kind, FactAvailability expected)
    {
        Exception error = FixtureException(kind);
        int calls = 0;
        var fact = ExportUxFactsService.VerifyFact(At, () => { calls++; throw error; });
        Assert.Equal(1, calls);
        AssertUnavailable(fact, expected);
        Assert.Contains(error.GetType().Name, fact.UnavailableReason);
        Assert.Contains(expected == FactAvailability.InsufficientPrivilege ? "拒絕存取" : "讀取失敗", fact.UnavailableReason);
        AssertSuppliedSource(fact);
        AssertSnapshotRetained(fact);
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        Assert.Equal(CliService.ExitPartial, CliService.Run(["--json", "evidence", "--only", "ev.verify"],
            () => new[] { fact }, stdout, stderr));
        Assert.DoesNotContain(PrivateMarker, stdout.ToString());
        Assert.Equal("", stderr.ToString());
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("pass")]
    [InlineData("fail")]
    [InlineData("empty-error")]
    [InlineData("default-false")]
    [InlineData("denied")]
    [InlineData("error")]
    public void Collect_PreservesVerdictAndEverySiblingIncludingAgeAndCrashReport(string scenario)
    {
        var provider = ScenarioProvider(scenario);
        int calls = 0;
        ExportUxFactsService.VerifyProbe? counted = provider is null ? null : () => { calls++; return provider(); };
        var facts = ExportUxFactsService.Collect(At, verify: counted, auditTimeline: () => (3, true),
            migrate: () => (1, 2, false), namedQuery: () => (2, true), watermark: () => (true, "fixture"),
            i18n: () => (3, 90), xinSig: () => (true, true), import: () => (2, 40),
            age: () => (12.5, false), crash: () => (0, true));
        string[] keys = ["ev.verify", "ev.audit.timeline", "ev.migrate", "ev.namedquery", "ev.watermark",
            "ev.i18n", "ev.xinsig", "ev.import", "ux.age", "ux.crashreport"];
        Assert.Equal(keys, facts.Select(f => f.Key).ToArray());
        Assert.Equal(10, facts.Select(f => f.Key).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(provider is null ? 0 : 1, calls);
        Assert.Equal(ExportUxFactsService.VerifyFact(At, ScenarioProvider(scenario)), facts[0]);
        HardwareFact[] siblings =
        [
            ExportUxFactsService.AuditTimelineFact(At, () => (3, true)),
            ExportUxFactsService.MigrateFact(At, () => (1, 2, false)),
            ExportUxFactsService.NamedQueryFact(At, () => (2, true)),
            ExportUxFactsService.WatermarkFact(At, () => (true, "fixture")),
            ExportUxFactsService.I18nReportFact(At, () => (3, 90)),
            ExportUxFactsService.XinSigFact(At, () => (true, true)),
            ExportUxFactsService.ImportFact(At, () => (2, 40)),
            ExportUxFactsService.AgeFact(At, () => (12.5, false)),
            ExportUxFactsService.CrashReportFact(At, () => (0, true)),
        ];
        Assert.Equal(siblings, facts.Skip(1).ToArray());
        AssertSnapshotRetained(facts[0]);
    }

    [Fact]
    public void SpecificManagedLoader_PublishesNotRunStatusThroughExistingConsumers()
    {
        var lab = new EvidenceLabService();
        lab.LoadExportUx();
        var fact = Assert.Single(lab.ExportUxFacts.Where(f => f.Key == ExportUxFactsService.VerifyKey));
        AssertUnavailable(fact, FactAvailability.NotSupported, checkTime: false);
        Assert.Equal(10, lab.ExportUxFacts.Count);
        Assert.Equal(fact, Assert.Single(lab.AllFacts.Where(f => f.Key == ExportUxFactsService.VerifyKey)));
        var row = Assert.Single(lab.FirmwareSecurityRows.Where(r => r.Name == fact.Name && r.Category == fact.Category));
        Assert.Equal(fact.Availability, row.Availability);
        Assert.Equal(fact.UnavailableReason, row.UnavailableReason);
        Assert.Equal(fact.Source, row.Source);
        Assert.Equal(HardwareSnapshotService.TrustText(fact.Trust), row.Trust);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("pass")]
    [InlineData("fail")]
    [InlineData("empty-error")]
    [InlineData("default-false")]
    [InlineData("denied")]
    [InlineData("error")]
    public void OfflineCli_PreservesMetadataAndExistingOutcomeExitMeaning(string scenario)
    {
        var fact = ExportUxFactsService.VerifyFact(At, ScenarioProvider(scenario));
        bool present = scenario == "pass";
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int code = CliService.Run(["--json", "evidence", "--only", "ev.verify"], () => new[] { fact }, stdout, stderr);
        Assert.Equal(present ? CliService.ExitOk : CliService.ExitPartial, code);
        Assert.Equal("", stderr.ToString());
        using var document = JsonDocument.Parse(stdout.ToString());
        Assert.Equal(present, document.RootElement.GetProperty("allPresent").GetBoolean());
        var row = Assert.Single(document.RootElement.GetProperty("facts").EnumerateArray());
        Assert.Equal(fact.Key, row.GetProperty("key").GetString());
        Assert.Equal(fact.Value, row.GetProperty("value").GetString());
        Assert.Equal(fact.Source, row.GetProperty("source").GetString());
        Assert.Equal(fact.Trust.ToString(), row.GetProperty("trust").GetString());
        Assert.Equal(fact.Unit, row.GetProperty("unit").GetString());
        Assert.Equal(fact.Availability.ToString(), row.GetProperty("availability").GetString());
        Assert.Equal(fact.UnavailableReason, row.GetProperty("unavailableReason").GetString());
        Assert.Equal(fact.MeasuredAtUtc, row.GetProperty("measuredAtUtc").GetDateTimeOffset());
        if (present) Assert.Equal(1d, row.GetProperty("numericValue").GetDouble());
        else Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
        Assert.DoesNotContain("原本帶了數字", fact.UnavailableReason ?? "");
        Assert.DoesNotContain(PrivateMarker, stdout.ToString());
        AssertSnapshotRetained(fact);
    }

    private static void AssertCommon(HardwareFact fact, bool checkTime = true)
    {
        Assert.Equal(ExportUxFactsService.VerifyKey, fact.Key);
        Assert.Equal("證據匯出", fact.Category);
        Assert.Equal("匯出驗證 CLI", fact.Name);
        Assert.Equal("", fact.Unit);
        Assert.False(fact.Sensitive);
        if (checkTime) Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.DoesNotContain(PrivateMarker, fact.Value + fact.Source + fact.UnavailableReason);
    }

    private static void AssertUnavailable(HardwareFact fact, FactAvailability expected, bool checkTime = true)
    {
        AssertCommon(fact, checkTime);
        Assert.Equal(expected, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
        Assert.Contains("提供者", fact.Source);
        if (expected == FactAvailability.Unknown) Assert.False(string.IsNullOrWhiteSpace(fact.Value));
    }

    private static void AssertSuppliedSource(HardwareFact fact)
    {
        Assert.Contains("呼叫端", fact.Source);
        Assert.Contains("提供者", fact.Source);
        Assert.Contains("未驗證", fact.Source);
    }

    private static void AssertSnapshotRetained(HardwareFact fact)
    {
        var snapshot = HardwareSnapshotService.Create("ev012-candidate", new[] { fact }, includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        var saved = Assert.Single(snapshot.Facts);
        Assert.Equal(fact.Key, saved.Key);
        Assert.Equal(fact.Category, saved.Category);
        Assert.Equal(fact.Name, saved.Name);
        Assert.Equal(fact.Value, saved.Value);
        Assert.Equal(fact.Source, saved.Source);
        Assert.Equal(fact.Trust, saved.Trust);
        Assert.Equal(fact.Unit, saved.Unit);
        Assert.Equal(fact.Availability, saved.Availability);
        Assert.Equal(fact.UnavailableReason, saved.UnavailableReason);
        Assert.Equal(fact.NumericValue, saved.NumericValue);
        Assert.Equal(fact.MeasuredAtUtc, saved.MeasuredAtUtc);
        Assert.Equal(fact.Sensitive, saved.Sensitive);
        using var document = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        var row = Assert.Single(document.RootElement.GetProperty("facts").EnumerateArray());
        Assert.Equal(fact.Key, row.GetProperty("key").GetString());
        Assert.Equal(fact.Value, row.GetProperty("value").GetString());
        Assert.Equal(fact.Source, row.GetProperty("source").GetString());
        Assert.Equal(fact.Trust.ToString(), row.GetProperty("trust").GetString());
        Assert.Equal(fact.Unit, row.GetProperty("unit").GetString());
        Assert.Equal(fact.MeasuredAtUtc, row.GetProperty("measuredAtUtc").GetDateTimeOffset());
        if (fact.Availability == FactAvailability.Present)
        {
            Assert.False(row.TryGetProperty("availability", out _));
            Assert.False(row.TryGetProperty("unavailableReason", out _));
            Assert.Equal(1d, row.GetProperty("numericValue").GetDouble());
        }
        else
        {
            Assert.Equal(fact.Availability.ToString(), row.GetProperty("availability").GetString());
            Assert.Equal(fact.UnavailableReason, row.GetProperty("unavailableReason").GetString());
            Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
        }
        Assert.DoesNotContain(PrivateMarker, document.RootElement.GetRawText());
    }

    private static ExportUxFactsService.VerifyProbe? ScenarioProvider(string scenario) => scenario switch
    {
        "missing" => null,
        "pass" => () => (true, null),
        "fail" => () => (false, "缺少 manifest"),
        "empty-error" => () => (false, ""),
        "default-false" => () => default,
        "denied" => () => throw new UnauthorizedAccessException(PrivateMarker),
        "error" => () => throw new InvalidOperationException(PrivateMarker),
        _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
    };

    private static Exception FixtureException(string kind) => kind switch
    {
        "unauthorized" => new UnauthorizedAccessException(PrivateMarker),
        "security" => new SecurityException(PrivateMarker),
        "wmi-denied" => ManagedWmiException(ManagementStatus.AccessDenied),
        "win32-denied" => new Win32Exception(5, PrivateMarker),
        "com-denied" => new COMException(PrivateMarker, unchecked((int)0x80070005)),
        "hresult-denied" => new HresultDenied(),
        "ordinary" => new InvalidOperationException(PrivateMarker),
        "io" => new IOException(PrivateMarker),
        "timeout" => new TimeoutException(PrivateMarker),
        "cancel" => new OperationCanceledException(PrivateMarker),
        "not-supported" => new NotSupportedException(PrivateMarker),
        "win32-other" => new Win32Exception(13, PrivateMarker),
        "com-other" => new COMException(PrivateMarker, unchecked((int)0x80004005)),
        "wmi-other" => ManagedWmiException(ManagementStatus.InvalidClass),
        "wrapped-denial" => new InvalidOperationException(PrivateMarker, new UnauthorizedAccessException(PrivateMarker)),
        "aggregate-denial" => new AggregateException(PrivateMarker, new UnauthorizedAccessException(PrivateMarker)),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static ManagementException ManagedWmiException(ManagementStatus status)
    {
        var constructor = typeof(ManagementException).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null, [typeof(ManagementStatus), typeof(string), typeof(ManagementBaseObject)], modifiers: null)
            ?? throw new InvalidOperationException("Managed exception fixture constructor unavailable");
        var error = (ManagementException)constructor.Invoke([status, PrivateMarker, null]);
        Assert.Equal(status, error.ErrorCode);
        return error;
    }

    private sealed class HresultDenied : Exception
    {
        public HresultDenied() : base(PrivateMarker) => HResult = unchecked((int)0x80070005);
    }
}


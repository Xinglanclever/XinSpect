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

/// <summary>Original public APIs; managed fixtures, specific loader and offline CLI only.</summary>
public sealed class AgeFactTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private const string PrivateMarker = "fixture-private-message-C:/private/ux002-11111111-2222-3333-4444-555555555555";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingProvider_DoesNotInventZeroMinutesOrReadSourceTimestamps(bool explicitNull)
    {
        var fact = explicitNull ? ExportUxFactsService.AgeFact(At, probe: null) : ExportUxFactsService.AgeFact(At);
        AssertUnavailable(fact, FactAvailability.NotSupported);
        Assert.Contains("未接入", fact.Source);
        Assert.Contains("未讀取來源時戳", fact.UnavailableReason);
        Assert.DoesNotContain("剛取得", fact.Value);
        Assert.DoesNotContain("資料年齡 0", fact.Value);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData(0d, true)]
    [InlineData(0d, false)]
    [InlineData(12.5d, true)]
    [InlineData(12.5d, false)]
    [InlineData(double.Epsilon, true)]
    [InlineData(double.Epsilon, false)]
    [InlineData(double.MaxValue, true)]
    [InlineData(double.MaxValue, false)]
    public void ValidCallerAge_PreservesFiniteMinutesAndBothLiveFlagsAsReported(double age, bool live)
    {
        int calls = 0;
        var fact = ExportUxFactsService.AgeFact(At, () => { calls++; return (age, live); });
        Assert.Equal(1, calls);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal(age, fact.NumericValue);
        Assert.Null(fact.UnavailableReason);
        AssertCommon(fact);
        Assert.Contains("提供者回報", fact.Value);
        Assert.Contains(live ? "即時旗標=是" : "即時旗標=否", fact.Value);
        Assert.Contains("如實不美化", fact.Value);
        Assert.Contains("0 分鐘是值", fact.Value);
        Assert.Contains("來源更新時間", fact.Value);
        Assert.Contains("投影時間", fact.Value);
        Assert.DoesNotContain("來自快照或快取", fact.Value);
        Assert.DoesNotContain("剛取得", fact.Value);
        Assert.Contains("呼叫端", fact.Source);
        Assert.Contains("年齡摘要提供者", fact.Source);
        Assert.Contains("未驗證", fact.Source);
        AssertSnapshotRetained(fact);
    }

    [Fact]
    public void NegativeZero_IsValidForBothLiveFlagsWithoutAnotherAgePolicy()
    {
        double negativeZero = BitConverter.Int64BitsToDouble(long.MinValue);
        foreach (bool live in new[] { false, true })
        {
            var fact = ExportUxFactsService.AgeFact(At, () => (negativeZero, live));
            Assert.Equal(FactAvailability.Present, fact.Availability);
            Assert.Equal(FactTrustLevel.Reported, fact.Trust);
            Assert.Equal(0d, fact.NumericValue);
            AssertCommon(fact);
            AssertSnapshotRetained(fact);
        }
    }

    [Theory]
    [InlineData(-1d, true)]
    [InlineData(-1d, false)]
    [InlineData(double.MinValue, true)]
    [InlineData(double.MinValue, false)]
    [InlineData(double.NaN, true)]
    [InlineData(double.NaN, false)]
    [InlineData(double.PositiveInfinity, true)]
    [InlineData(double.PositiveInfinity, false)]
    [InlineData(double.NegativeInfinity, true)]
    [InlineData(double.NegativeInfinity, false)]
    public void InvalidMinutes_AreRejectedByProducerBeforeSnapshot(double age, bool live)
    {
        int calls = 0;
        var fact = ExportUxFactsService.AgeFact(At, () => { calls++; return (age, live); });
        Assert.Equal(1, calls);
        AssertUnavailable(fact, FactAvailability.ReadError);
        Assert.Contains("無效分鐘數", fact.UnavailableReason);
        AssertSnapshotRetained(fact);
    }

    [Fact]
    public void SuppliedNull_RetainsReadErrorAndSingleInvocation()
    {
        int calls = 0;
        var fact = ExportUxFactsService.AgeFact(At, () => { calls++; return null; });
        Assert.Equal(1, calls);
        AssertUnavailable(fact, FactAvailability.ReadError);
        Assert.Contains("未回傳結果", fact.UnavailableReason);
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
    public void PrimaryDenial_IsLocalAndOtherFailuresRemainReadError(string kind, FactAvailability expected)
    {
        Exception error = FixtureException(kind);
        int calls = 0;
        var fact = ExportUxFactsService.AgeFact(At, () => { calls++; throw error; });
        Assert.Equal(1, calls);
        AssertUnavailable(fact, expected);
        Assert.Contains(error.GetType().Name, fact.UnavailableReason);
        Assert.Contains(expected == FactAvailability.InsufficientPrivilege ? "拒絕存取" : "讀取失敗", fact.UnavailableReason);
        AssertSnapshotRetained(fact);
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        Assert.Equal(CliService.ExitPartial, CliService.Run(["--json", "evidence", "--only", "ux.age"],
            () => new[] { fact }, stdout, stderr));
        Assert.DoesNotContain(PrivateMarker, stdout.ToString());
        Assert.Equal("", stderr.ToString());
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("zero-live")]
    [InlineData("zero-nonlive")]
    [InlineData("positive-live")]
    [InlineData("positive-nonlive")]
    [InlineData("null")]
    [InlineData("invalid")]
    [InlineData("denied")]
    [InlineData("cancel")]
    public void Collect_PreservesAgeContractAndNineSiblingProducers(string scenario)
    {
        var provider = ScenarioProvider(scenario);
        int calls = 0;
        ExportUxFactsService.AgeProbe? counted = provider is null ? null : () => { calls++; return provider(); };
        var facts = CollectWithSiblings(counted);
        string[] keys = ["ev.verify", "ev.audit.timeline", "ev.migrate", "ev.namedquery", "ev.watermark",
            "ev.i18n", "ev.xinsig", "ev.import", "ux.age", "ux.crashreport"];
        Assert.Equal(keys, facts.Select(f => f.Key).ToArray());
        Assert.Equal(10, facts.Select(f => f.Key).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(provider is null ? 0 : 1, calls);
        Assert.Equal(ExportUxFactsService.AgeFact(At, ScenarioProvider(scenario)), facts[8]);
        HardwareFact[] siblings =
        [
            ExportUxFactsService.VerifyFact(At, () => (true, null)),
            ExportUxFactsService.AuditTimelineFact(At, () => (3, true)),
            ExportUxFactsService.MigrateFact(At, () => (1, 2, false)),
            ExportUxFactsService.NamedQueryFact(At, () => (2, true)),
            ExportUxFactsService.WatermarkFact(At, () => (true, "fixture")),
            ExportUxFactsService.I18nReportFact(At, () => (3, 90)),
            ExportUxFactsService.XinSigFact(At, () => (true, true)),
            ExportUxFactsService.ImportFact(At, () => (2, 40)),
            ExportUxFactsService.CrashReportFact(At, () => (0, true)),
        ];
        Assert.Equal(siblings, facts.Where(f => f.Key != ExportUxFactsService.AgeKey).ToArray());
        AssertSnapshotRetained(facts[8]);
    }

    [Fact]
    public void SpecificManagedLoader_PublishesUnsupportedAgeThroughExistingConsumers()
    {
        var lab = new EvidenceLabService();
        lab.LoadExportUx();
        var fact = Assert.Single(lab.ExportUxFacts.Where(f => f.Key == ExportUxFactsService.AgeKey));
        AssertUnavailable(fact, FactAvailability.NotSupported, checkTime: false);
        Assert.Equal(10, lab.ExportUxFacts.Count);
        Assert.Equal(fact, Assert.Single(lab.AllFacts.Where(f => f.Key == ExportUxFactsService.AgeKey)));
        var row = Assert.Single(lab.FirmwareSecurityRows.Where(r => r.Name == fact.Name && r.Category == fact.Category));
        Assert.Equal(fact.Availability, row.Availability);
        Assert.Equal(fact.UnavailableReason, row.UnavailableReason);
        Assert.Equal(fact.Source, row.Source);
        Assert.Equal(HardwareSnapshotService.TrustText(fact.Trust), row.Trust);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("zero-live")]
    [InlineData("zero-nonlive")]
    [InlineData("positive-live")]
    [InlineData("positive-nonlive")]
    [InlineData("null")]
    [InlineData("invalid")]
    [InlineData("denied")]
    [InlineData("cancel")]
    public void OfflineCli_PreservesAgeMetadataAndAllPresentForValidNonliveValues(string scenario)
    {
        var fact = ExportUxFactsService.AgeFact(At, ScenarioProvider(scenario));
        bool present = scenario is "zero-live" or "zero-nonlive" or "positive-live" or "positive-nonlive";
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int code = CliService.Run(["--json", "evidence", "--only", "ux.age"], () => new[] { fact }, stdout, stderr);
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
        if (present) Assert.Equal(fact.NumericValue!.Value, row.GetProperty("numericValue").GetDouble());
        else Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
        Assert.DoesNotContain(PrivateMarker, stdout.ToString());
    }

    private static IReadOnlyList<HardwareFact> CollectWithSiblings(ExportUxFactsService.AgeProbe? age)
        => ExportUxFactsService.Collect(At, verify: () => (true, null), auditTimeline: () => (3, true),
            migrate: () => (1, 2, false), namedQuery: () => (2, true), watermark: () => (true, "fixture"),
            i18n: () => (3, 90), xinSig: () => (true, true), import: () => (2, 40), age: age, crash: () => (0, true));

    private static void AssertCommon(HardwareFact fact, bool checkTime = true)
    {
        Assert.Equal(ExportUxFactsService.AgeKey, fact.Key);
        Assert.Equal("使用體驗", fact.Category);
        Assert.Equal("資料年齡", fact.Name);
        Assert.Equal("分鐘", fact.Unit);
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
    }

    private static void AssertSnapshotRetained(HardwareFact fact)
    {
        var snapshot = HardwareSnapshotService.Create("ux002-candidate", new[] { fact }, includeSensitive: false);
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
        string json = HardwareSnapshotService.ToJson(snapshot);
        using var document = JsonDocument.Parse(json);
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
            Assert.Equal(fact.NumericValue!.Value, row.GetProperty("numericValue").GetDouble());
        }
        else
        {
            Assert.Equal(fact.Availability.ToString(), row.GetProperty("availability").GetString());
            Assert.Equal(fact.UnavailableReason, row.GetProperty("unavailableReason").GetString());
            Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
        }
        Assert.DoesNotContain(PrivateMarker, json);
    }

    private static ExportUxFactsService.AgeProbe? ScenarioProvider(string scenario) => scenario switch
    {
        "missing" => null,
        "zero-live" => () => (0, true),
        "zero-nonlive" => () => (0, false),
        "positive-live" => () => (12.5, true),
        "positive-nonlive" => () => (12.5, false),
        "null" => () => null,
        "invalid" => () => (-1, false),
        "denied" => () => throw new UnauthorizedAccessException(PrivateMarker),
        "cancel" => () => throw new OperationCanceledException(PrivateMarker),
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

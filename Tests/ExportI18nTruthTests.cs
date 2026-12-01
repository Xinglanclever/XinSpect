using System;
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

/// <summary>Original public API fixtures; publication is injected, with no real loader, report rendering or native collection.</summary>
public sealed class ExportI18nTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 14, 0, 0, TimeSpan.Zero);
    private const string PrivateMarker = "fixture-private-message-C:/private/ev017-11111111-2222-3333-4444-555555555555";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingProvider_DoesNotClaimOneLanguageOrCalculatedScopeCoverage(bool explicitNull)
    {
        var fact = explicitNull ? ExportUxFactsService.I18nReportFact(At, probe: null) : ExportUxFactsService.I18nReportFact(At);
        Assert.Equal(FactAvailability.NotSupported, fact.Availability);
        AssertUnavailable(fact, FactAvailability.NotSupported);
        Assert.Contains("未接入", fact.Source);
        Assert.Contains("未計算", fact.UnavailableReason);
        Assert.Contains("報告／語言範圍", fact.UnavailableReason);
        Assert.DoesNotContain("語言 1 種", fact.Value);
        AssertSnapshotRetained(fact);
    }

    [Fact]
    public void NumericCoverage_IsPercentPointsWithPercentUnitRatherThanLanguageCount()
    {
        var fact = ExportUxFactsService.I18nReportFact(At, () => (3, 82.5));
        Assert.Equal(82.5, fact.NumericValue);
        Assert.Equal("%", fact.Unit);
        Assert.NotEqual(3d, fact.NumericValue);
        Assert.NotEqual(0.825, fact.NumericValue);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData(0, 0d)]
    [InlineData(0, 50d)]
    [InlineData(1, 0d)]
    [InlineData(1, double.Epsilon)]
    [InlineData(3, 82.5)]
    [InlineData(3, 100d)]
    [InlineData(int.MaxValue, 100d)]
    [InlineData(4, 99.99999999999999)]
    public void ValidIndependentDomains_PreserveZeroBoundariesAndProviderSummary(int languages, double coverage)
    {
        int calls = 0;
        var fact = ExportUxFactsService.I18nReportFact(At, () => { calls++; return (languages, coverage); });
        Assert.Equal(1, calls);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal(coverage, fact.NumericValue);
        Assert.Null(fact.UnavailableReason);
        AssertCommon(fact);
        AssertSuppliedSummary(fact);
        Assert.Contains($"語言 {languages} 種", fact.Value);
        Assert.Contains("回退原文", fact.Value);
        Assert.Contains("覆蓋率低不代表報告不可用", fact.Value);
        Assert.Contains("不假裝全翻譯", fact.Value);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData(-1, 0d)]
    [InlineData(int.MinValue, 82.5)]
    [InlineData(3, -double.Epsilon)]
    [InlineData(3, -1d)]
    [InlineData(3, 100.00000000000001)]
    [InlineData(3, 101d)]
    [InlineData(3, double.MinValue)]
    [InlineData(3, double.MaxValue)]
    [InlineData(3, double.NaN)]
    [InlineData(3, double.PositiveInfinity)]
    [InlineData(3, double.NegativeInfinity)]
    public void InvalidCountOrCoverage_IsReadErrorWithoutClampingOrPublishingANumber(int languages, double coverage)
    {
        int calls = 0;
        var fact = ExportUxFactsService.I18nReportFact(At, () => { calls++; return (languages, coverage); });
        Assert.Equal(1, calls);
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        AssertUnavailable(fact, FactAvailability.ReadError);
        Assert.Contains("無效", fact.UnavailableReason);
        Assert.Contains("提供者", fact.Source);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SuppliedNullOrNullableDefault_PreservesExistingReadErrorInsteadOfInventingAZeroTuple(bool useDefault)
    {
        int calls = 0;
        ExportUxFactsService.I18nProbe provider = useDefault
            ? () => { calls++; return default; }
            : () => { calls++; return null; };
        var fact = ExportUxFactsService.I18nReportFact(At, provider);
        Assert.Equal(1, calls);
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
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
    public void Exceptions_ClassifyOnlyDirectFailureAndDoNotPublishPrivateMessages(string kind, FactAvailability expected)
    {
        Exception error = FixtureException(kind);
        int calls = 0;
        var fact = ExportUxFactsService.I18nReportFact(At, () => { calls++; throw error; });
        Assert.Equal(1, calls);
        Assert.Equal(expected, fact.Availability);
        AssertUnavailable(fact, expected);
        Assert.Contains(error.GetType().Name, fact.UnavailableReason);
        Assert.Contains(expected == FactAvailability.InsufficientPrivilege ? "拒絕存取" : "讀取失敗", fact.UnavailableReason);
        AssertSnapshotRetained(fact);
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        Assert.Equal(CliService.ExitPartial, CliService.Run(["--json", "evidence", "--only", "ev.i18n"],
            () => new[] { fact }, stdout, stderr));
        Assert.DoesNotContain(PrivateMarker, stdout.ToString());
        Assert.Equal("", stderr.ToString());
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("zero")]
    [InlineData("positive")]
    [InlineData("null")]
    [InlineData("invalid-finite")]
    [InlineData("invalid-nonfinite")]
    [InlineData("denied")]
    [InlineData("error")]
    public void Collect_PreservesTenOrderedKeysAndAllNineSiblingProducers(string scenario)
    {
        var provider = ScenarioProvider(scenario);
        int calls = 0;
        ExportUxFactsService.I18nProbe? counted = provider is null ? null : () => { calls++; return provider(); };
        var facts = CollectWith(counted);
        string[] keys = ["ev.verify", "ev.audit.timeline", "ev.migrate", "ev.namedquery", "ev.watermark",
            "ev.i18n", "ev.xinsig", "ev.import", "ux.age", "ux.crashreport"];
        Assert.Equal(keys, facts.Select(f => f.Key).ToArray());
        Assert.Equal(10, facts.Select(f => f.Key).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(provider is null ? 0 : 1, calls);
        Assert.Equal(ExportUxFactsService.I18nReportFact(At, ScenarioProvider(scenario)), facts[5]);
        HardwareFact[] siblings =
        [
            ExportUxFactsService.VerifyFact(At, () => (true, null)),
            ExportUxFactsService.AuditTimelineFact(At, () => (3, true)),
            ExportUxFactsService.MigrateFact(At, () => (1, 2, false)),
            ExportUxFactsService.NamedQueryFact(At, () => (2, true)),
            ExportUxFactsService.WatermarkFact(At, () => (true, "fixture")),
            ExportUxFactsService.XinSigFact(At, () => (true, true)),
            ExportUxFactsService.ImportFact(At, () => (2, 40)),
            ExportUxFactsService.AgeFact(At, () => (12.5, false)),
            ExportUxFactsService.CrashReportFact(At, () => (0, true)),
        ];
        Assert.Equal(siblings, facts.Where((_, index) => index != 5).ToArray());
        AssertScenarioContract(facts[5], scenario);
        AssertSnapshotRetained(facts[5]);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("zero")]
    [InlineData("positive")]
    [InlineData("null")]
    [InlineData("invalid-finite")]
    [InlineData("invalid-nonfinite")]
    [InlineData("denied")]
    [InlineData("error")]
    public void InjectedPublication_PreservesFactThroughExportUxAllFactsAndRowsWithoutCallingLoader(string scenario)
    {
        var facts = CollectWith(ScenarioProvider(scenario));
        var lab = new EvidenceLabService();
        var setter = typeof(EvidenceLabService).GetProperty(nameof(EvidenceLabService.ExportUxFacts))!
            .GetSetMethod(nonPublic: true)!;
        setter.Invoke(lab, [facts]);
        Assert.Equal(10, lab.ExportUxFacts.Count);
        var fact = Assert.Single(lab.ExportUxFacts.Where(f => f.Key == ExportUxFactsService.I18nReportKey));
        AssertScenarioContract(fact, scenario);
        Assert.Equal(facts[5], fact);
        Assert.Equal(fact, Assert.Single(lab.AllFacts.Where(f => f.Key == ExportUxFactsService.I18nReportKey)));
        var row = Assert.Single(lab.FirmwareSecurityRows.Where(r => r.Name == fact.Name && r.Category == fact.Category));
        Assert.Equal(fact.Value, row.Value);
        Assert.Equal(fact.Source, row.Source);
        Assert.Equal(fact.Availability, row.Availability);
        Assert.Equal(fact.UnavailableReason, row.UnavailableReason);
        Assert.Equal(HardwareSnapshotService.TrustText(fact.Trust), row.Trust);
        Assert.Equal(fact.Sensitive, row.Sensitive);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("zero")]
    [InlineData("positive")]
    [InlineData("null")]
    [InlineData("invalid-finite")]
    [InlineData("invalid-nonfinite")]
    [InlineData("denied")]
    [InlineData("error")]
    public void OfflineCli_PreservesMetadataAndExistingOutcomeExitMeaning(string scenario)
    {
        var fact = ExportUxFactsService.I18nReportFact(At, ScenarioProvider(scenario));
        bool present = scenario is "zero" or "positive";
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int code = CliService.Run(["--json", "evidence", "--only", "ev.i18n"], () => new[] { fact }, stdout, stderr);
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
        if (present) Assert.Equal(scenario == "zero" ? 0d : 82.5, row.GetProperty("numericValue").GetDouble());
        else Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
        AssertScenarioContract(fact, scenario);
        Assert.DoesNotContain(PrivateMarker, stdout.ToString());
        AssertSnapshotRetained(fact);
    }

    private static System.Collections.Generic.IReadOnlyList<HardwareFact> CollectWith(ExportUxFactsService.I18nProbe? provider)
        => ExportUxFactsService.Collect(At, verify: () => (true, null), auditTimeline: () => (3, true),
            migrate: () => (1, 2, false), namedQuery: () => (2, true), watermark: () => (true, "fixture"),
            i18n: provider, xinSig: () => (true, true), import: () => (2, 40),
            age: () => (12.5, false), crash: () => (0, true));

    private static void AssertScenarioContract(HardwareFact fact, string scenario)
    {
        bool present = scenario is "zero" or "positive";
        var expected = present ? FactAvailability.Present : scenario switch
        {
            "missing" => FactAvailability.NotSupported,
            "denied" => FactAvailability.InsufficientPrivilege,
            _ => FactAvailability.ReadError,
        };
        Assert.Equal(expected, fact.Availability);
        Assert.Equal(present ? FactTrustLevel.Reported : FactTrustLevel.Unknown, fact.Trust);
        Assert.Equal(present ? scenario == "zero" ? (double?)0 : 82.5 : null, fact.NumericValue);
        AssertCommon(fact);
        if (present)
        {
            Assert.Null(fact.UnavailableReason);
            AssertSuppliedSummary(fact);
        }
        else AssertUnavailable(fact, expected);
    }

    private static void AssertCommon(HardwareFact fact)
    {
        Assert.Equal(ExportUxFactsService.I18nReportKey, fact.Key);
        Assert.Equal("證據匯出", fact.Category);
        Assert.Equal("多語系報告", fact.Name);
        Assert.Equal("%", fact.Unit);
        Assert.False(fact.Sensitive);
        Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.DoesNotContain(PrivateMarker, fact.Value + fact.Source + fact.UnavailableReason);
    }

    private static void AssertUnavailable(HardwareFact fact, FactAvailability expected)
    {
        AssertCommon(fact);
        Assert.Equal(expected, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
        Assert.Contains("提供者", fact.Source);
        Assert.DoesNotContain("原本帶了數字", fact.UnavailableReason);
    }

    private static void AssertSuppliedSummary(HardwareFact fact)
    {
        Assert.Contains("呼叫端", fact.Source);
        Assert.Contains("提供者", fact.Source);
        Assert.Contains("提供者回報", fact.Value);
        foreach (string boundary in new[] { "可用語言", "報告", "語言範圍", "字串分母", "方法", "來源更新時間", "未驗證" })
            Assert.Contains(boundary, fact.Source);
        foreach (string boundary in new[] { "可用語言", "報告／語言範圍", "字串分母", "方法", "來源更新時間", "未獨立驗證", "MeasuredAtUtc", "投影時間" })
            Assert.Contains(boundary, fact.Value);
    }

    private static void AssertSnapshotRetained(HardwareFact fact)
    {
        var snapshot = HardwareSnapshotService.Create("ev017-candidate", new[] { fact }, includeSensitive: false);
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
            Assert.Equal(fact.NumericValue, row.GetProperty("numericValue").GetDouble());
        }
        else
        {
            Assert.Equal(fact.Availability.ToString(), row.GetProperty("availability").GetString());
            Assert.Equal(fact.UnavailableReason, row.GetProperty("unavailableReason").GetString());
            Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
        }
        Assert.DoesNotContain(PrivateMarker, document.RootElement.GetRawText());
    }

    private static ExportUxFactsService.I18nProbe? ScenarioProvider(string scenario) => scenario switch
    {
        "missing" => null,
        "zero" => () => (0, 0d),
        "positive" => () => (3, 82.5),
        "null" => () => null,
        "invalid-finite" => () => (3, 101d),
        "invalid-nonfinite" => () => (3, double.NaN),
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

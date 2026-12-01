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

/// <summary>
/// Original-public-API regressions only. All provider results and exceptions are managed
/// fixtures; no WMI query, UEFI access, full usermode collection or file-output CLI runs.
/// </summary>
public sealed class CrashReportTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private const string AnomalyReason = "提供者標示崩潰報告可能未如實；次數僅保留於文字，需人工核對";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingProvider_DoesNotInventACleanCrashCheck(bool explicitNull)
    {
        var fact = explicitNull
            ? ExportUxFactsService.CrashReportFact(At, probe: null)
            : ExportUxFactsService.CrashReportFact(At);

        AssertUnavailable(fact, FactAvailability.NotSupported);
        Assert.Contains("未接入", fact.Source);
        Assert.Contains("未接入", fact.UnavailableReason);
        Assert.Contains("未執行異常結束檢查", fact.UnavailableReason);
        Assert.DoesNotContain("沒有偵測到本工具的異常結束", fact.Value);
        Assert.DoesNotContain("偵測到 0 次異常結束", fact.Value);
        AssertSnapshotRetained(fact);
    }

    [Fact]
    public void DefaultCollect_RetainsAllTenKeysWithCrashReportUnsupported()
    {
        var facts = ExportUxFactsService.Collect(At);
        AssertBatchKeys(facts);
        var fact = Assert.Single(facts.Where(x => x.Key == ExportUxFactsService.CrashReportKey));
        Assert.Equal(ExportUxFactsService.CrashReportFact(At), fact);
        AssertUnavailable(fact, FactAvailability.NotSupported);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(int.MaxValue)]
    public void SuppliedValidCount_IncludingZero_IsReportedNotIndependentlyVerified(int count)
    {
        int calls = 0;
        var fact = ExportUxFactsService.CrashReportFact(At, () => { calls++; return (count, true); });
        Assert.Equal(1, calls);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal((double)count, fact.NumericValue);
        Assert.Null(fact.UnavailableReason);
        Assert.Contains($"異常結束 {count} 次", fact.Value);
        Assert.Contains("提供者聲明如實", fact.Value);
        Assert.Contains("如實不粉飾", fact.Value);
        Assert.Contains("不美化為「已修復」", fact.Value);
        Assert.DoesNotContain("次異常結束，下次啟動呈現。", fact.Value);
        Assert.Contains("未驗證跨啟動完整性或下次啟動呈現", fact.Value);
        Assert.DoesNotContain("報告含發生時間與版本", fact.Value);
        if (count == 0) Assert.Contains("0 是值", fact.Value);
        AssertSuppliedProvenance(fact);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(int.MaxValue)]
    public void SuppliedDishonestReport_RetainsCautionAsUnknownThroughSnapshot(int count)
    {
        var fact = ExportUxFactsService.CrashReportFact(At, () => (count, false));
        AssertUnavailable(fact, FactAvailability.Unknown);
        Assert.Contains($"異常結束 {count} 次", fact.Value);
        Assert.Contains("可能未如實", fact.Value);
        Assert.Contains("不美化為「已修復」", fact.Value);
        Assert.Equal(AnomalyReason, fact.UnavailableReason);
        Assert.DoesNotContain("本筆原本帶了數字", fact.UnavailableReason);
        AssertSuppliedProvenance(fact);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(-1, false)]
    [InlineData(int.MinValue, true)]
    [InlineData(int.MinValue, false)]
    public void NegativeCount_IsReadErrorEvenWhenReportWasMarkedHonest(int count, bool ok)
    {
        var fact = ExportUxFactsService.CrashReportFact(At, () => (count, ok));
        AssertUnavailable(fact, FactAvailability.ReadError);
        Assert.Contains("負的異常結束次數", fact.UnavailableReason);
        Assert.DoesNotContain("沒有偵測到本工具的異常結束", fact.Value);
        AssertSnapshotRetained(fact);
    }

    [Fact]
    public void SuppliedNull_RetainsReadErrorAndIsInvokedOnce()
    {
        int calls = 0;
        var fact = ExportUxFactsService.CrashReportFact(At, () => { calls++; return null; });
        Assert.Equal(1, calls);
        AssertUnavailable(fact, FactAvailability.ReadError);
        Assert.Contains("提供者未回傳結果", fact.UnavailableReason);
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
    [InlineData("timeout", FactAvailability.ReadError)]
    [InlineData("not-supported", FactAvailability.ReadError)]
    [InlineData("win32-other", FactAvailability.ReadError)]
    [InlineData("com-other", FactAvailability.ReadError)]
    [InlineData("wmi-other", FactAvailability.ReadError)]
    public void ExplicitDenialAndOrdinaryProviderFailure_RemainDistinct(string kind, FactAvailability expected)
    {
        var error = FixtureException(kind);
        int calls = 0;
        var fact = ExportUxFactsService.CrashReportFact(At, () => { calls++; throw error; });
        Assert.Equal(1, calls);
        AssertUnavailable(fact, expected);
        Assert.Contains(error.GetType().Name, fact.UnavailableReason);
        Assert.DoesNotContain("fixture-private-message", fact.UnavailableReason);
        Assert.Contains(expected == FactAvailability.InsufficientPrivilege ? "拒絕存取" : "讀取失敗", fact.UnavailableReason);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("zero")]
    [InlineData("positive")]
    [InlineData("anomaly")]
    [InlineData("zero-anomaly")]
    [InlineData("null")]
    [InlineData("negative")]
    [InlineData("denied")]
    [InlineData("error")]
    public void Collect_PreservesTheDirectCrashReportContract(string scenario)
    {
        var expected = ExportUxFactsService.CrashReportFact(At, ScenarioProvider(scenario));
        int calls = 0;
        var provider = ScenarioProvider(scenario);
        ExportUxFactsService.CrashReportProbe? counted = provider is null ? null : () => { calls++; return provider(); };
        var facts = ExportUxFactsService.Collect(At, crash: counted);
        AssertBatchKeys(facts);
        Assert.Equal(provider is null ? 0 : 1, calls);
        var actual = Assert.Single(facts.Where(x => x.Key == ExportUxFactsService.CrashReportKey));
        Assert.Equal(expected, actual);
        Assert.Equal(ScenarioAvailability(scenario), actual.Availability);
        AssertSnapshotRetained(actual);
    }

    [Fact]
    public void SpecificExportUxLoader_PublishesMissingProviderWithoutNativeCollection()
    {
        var service = new EvidenceLabService();
        service.LoadExportUx();
        AssertBatchKeys(service.ExportUxFacts);
        var fact = Assert.Single(service.ExportUxFacts.Where(x => x.Key == ExportUxFactsService.CrashReportKey));
        AssertUnavailable(fact, FactAvailability.NotSupported);
        var published = Assert.Single(service.AllFacts.Where(x => x.Key == ExportUxFactsService.CrashReportKey));
        Assert.Equal(fact, published);
        AssertSnapshotRetained(published);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("zero")]
    [InlineData("positive")]
    [InlineData("anomaly")]
    [InlineData("zero-anomaly")]
    [InlineData("null")]
    [InlineData("negative")]
    [InlineData("denied")]
    [InlineData("error")]
    public void OfflinePublicCli_PreservesAvailabilityAndDoesNotClaimAllPresentForMissingOrAnomalousEvidence(string scenario)
    {
        var fact = ExportUxFactsService.CrashReportFact(At, ScenarioProvider(scenario));
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int code = CliService.Run(["--json", "evidence"], () => new[] { fact }, stdout, stderr);
        bool present = ScenarioAvailability(scenario) == FactAvailability.Present;
        Assert.Equal(present ? CliService.ExitOk : CliService.ExitPartial, code);
        Assert.Equal("", stderr.ToString());
        using var document = JsonDocument.Parse(stdout.ToString());
        Assert.Equal(present, document.RootElement.GetProperty("allPresent").GetBoolean());
        var row = Assert.Single(document.RootElement.GetProperty("facts").EnumerateArray());
        Assert.Equal(ExportUxFactsService.CrashReportKey, row.GetProperty("key").GetString());
        Assert.Equal(ScenarioAvailability(scenario).ToString(), row.GetProperty("availability").GetString());
        Assert.Equal(fact.Source, row.GetProperty("source").GetString());
        Assert.Equal(fact.Value, row.GetProperty("value").GetString());
        Assert.Equal(fact.Trust.ToString(), row.GetProperty("trust").GetString());
        Assert.Equal(fact.UnavailableReason, row.GetProperty("unavailableReason").GetString());
        if (present) Assert.Equal(fact.NumericValue!.Value, row.GetProperty("numericValue").GetDouble());
        else Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
    }

    private static void AssertUnavailable(HardwareFact fact, FactAvailability expected)
    {
        Assert.Equal(ExportUxFactsService.CrashReportKey, fact.Key);
        Assert.Equal(expected, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
        Assert.Contains("提供者", fact.Source);
        Assert.False(fact.Sensitive);
        if (expected == FactAvailability.Unknown) Assert.False(string.IsNullOrWhiteSpace(fact.Value));
    }

    private static void AssertSuppliedProvenance(HardwareFact fact)
    {
        Assert.Contains("呼叫端", fact.Source);
        Assert.Contains("提供者", fact.Source);
        Assert.Contains("來源／期間／收集方法未驗證", fact.Source);
        Assert.Contains("只呈現提供者回報", fact.Value);
        Assert.Contains("未獨立核對紀錄、發生時間或版本", fact.Value);
        Assert.Contains("來源、統計期間與收集方法未驗證", fact.Value);
    }

    private static void AssertSnapshotRetained(HardwareFact fact)
    {
        var snapshot = HardwareSnapshotService.Create("ux009-candidate", new[] { fact }, includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        var saved = Assert.Single(snapshot.Facts);
        Assert.Equal(fact.Key, saved.Key);
        Assert.Equal(fact.Availability, saved.Availability);
        Assert.Equal(fact.Trust, saved.Trust);
        Assert.Equal(fact.Value, saved.Value);
        Assert.Equal(fact.Source, saved.Source);
        Assert.Equal(fact.Unit, saved.Unit);
        Assert.Equal(fact.UnavailableReason, saved.UnavailableReason);
        Assert.Equal(fact.NumericValue, saved.NumericValue);
        Assert.Equal(fact.MeasuredAtUtc, saved.MeasuredAtUtc);
        using var document = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        var row = Assert.Single(document.RootElement.GetProperty("facts").EnumerateArray());
        Assert.Equal(fact.Key, row.GetProperty("key").GetString());
        Assert.Equal(fact.Value, row.GetProperty("value").GetString());
        Assert.Equal(fact.Source, row.GetProperty("source").GetString());
        Assert.Equal(fact.Trust.ToString(), row.GetProperty("trust").GetString());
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
    }

    private static void AssertBatchKeys(System.Collections.Generic.IReadOnlyList<HardwareFact> facts)
    {
        string[] expected =
        [
            "ev.verify", "ev.audit.timeline", "ev.migrate", "ev.namedquery", "ev.watermark",
            "ev.i18n", "ev.xinsig", "ev.import", "ux.age", "ux.crashreport",
        ];
        Assert.Equal(expected, facts.Select(x => x.Key).ToArray());
        Assert.Equal(10, facts.Select(x => x.Key).Distinct(StringComparer.Ordinal).Count());
    }

    private static ExportUxFactsService.CrashReportProbe? ScenarioProvider(string scenario) => scenario switch
    {
        "missing" => null,
        "zero" => () => (0, true),
        "positive" => () => (2, true),
        "anomaly" => () => (2, false),
        "zero-anomaly" => () => (0, false),
        "null" => () => null,
        "negative" => () => (-1, true),
        "denied" => () => throw new UnauthorizedAccessException("fixture-private-message"),
        "error" => () => throw new InvalidOperationException("fixture-private-message"),
        _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
    };

    private static FactAvailability ScenarioAvailability(string scenario) => scenario switch
    {
        "missing" => FactAvailability.NotSupported,
        "zero" or "positive" => FactAvailability.Present,
        "anomaly" or "zero-anomaly" => FactAvailability.Unknown,
        "denied" => FactAvailability.InsufficientPrivilege,
        _ => FactAvailability.ReadError,
    };

    private static Exception FixtureException(string kind) => kind switch
    {
        "unauthorized" => new UnauthorizedAccessException("fixture-private-message"),
        "security" => new SecurityException("fixture-private-message"),
        "wmi-denied" => ManagedWmiException(ManagementStatus.AccessDenied),
        "win32-denied" => new Win32Exception(5, "fixture-private-message"),
        "com-denied" => new COMException("fixture-private-message", unchecked((int)0x80070005)),
        "hresult-denied" => new HresultDenied(),
        "ordinary" => new InvalidOperationException("fixture-private-message"),
        "timeout" => new TimeoutException("fixture-private-message"),
        "not-supported" => new NotSupportedException("fixture-private-message"),
        "win32-other" => new Win32Exception(13, "fixture-private-message"),
        "com-other" => new COMException("fixture-private-message", unchecked((int)0x80004005)),
        "wmi-other" => ManagedWmiException(ManagementStatus.InvalidClass),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static ManagementException ManagedWmiException(ManagementStatus status)
    {
        var constructor = typeof(ManagementException).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null, [typeof(ManagementStatus), typeof(string), typeof(ManagementBaseObject)], modifiers: null)
            ?? throw new InvalidOperationException("Managed exception fixture constructor unavailable");
        var error = (ManagementException)constructor.Invoke([status, "fixture-private-message", null]);
        Assert.Equal(status, error.ErrorCode);
        return error;
    }

    private sealed class HresultDenied : Exception
    {
        public HresultDenied() : base("fixture-private-message") => HResult = unchecked((int)0x80070005);
    }
}

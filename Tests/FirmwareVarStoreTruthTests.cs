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
public sealed class FirmwareVarStoreTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private const string AnomalyReason = "提供者回報 varstore 完整性異常，需人工核對，不自動修復";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingProvider_DoesNotInventAnIntegrityPass(bool explicitNull)
    {
        var fact = explicitNull
            ? FirmwareDeepFactsService.VarStoreFact(At, probe: null)
            : FirmwareDeepFactsService.VarStoreFact(At);

        AssertUnavailable(fact, FactAvailability.NotSupported);
        Assert.Contains("未接入", fact.Source);
        Assert.Contains("未接入", fact.UnavailableReason);
        Assert.Contains("未執行完整性檢查", fact.UnavailableReason);
        Assert.DoesNotContain("完整性=通過", fact.Value);
        Assert.DoesNotContain("只讀取變數空間結構", fact.Value);
        AssertSnapshotRetained(fact);
    }

    [Fact]
    public void DefaultCollect_RetainsAllSixteenKeysWithVarStoreUnsupported()
    {
        var facts = FirmwareDeepFactsService.Collect(At);
        AssertBatchKeys(facts);
        var fact = Assert.Single(facts.Where(x => x.Key == FirmwareDeepFactsService.VarStoreKey));
        Assert.Equal(FirmwareDeepFactsService.VarStoreFact(At), fact);
        AssertUnavailable(fact, FactAvailability.NotSupported);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(50)]
    [InlineData(int.MaxValue)]
    public void SuppliedValidCount_IncludingZero_IsReportedNotIndependentlyVerified(int count)
    {
        int calls = 0;
        var fact = FirmwareDeepFactsService.VarStoreFact(At, () => { calls++; return (count, true); });
        Assert.Equal(1, calls);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal((double)count, fact.NumericValue);
        Assert.Null(fact.UnavailableReason);
        Assert.Contains($"變數 {count} 個", fact.Value);
        Assert.Contains("完整性=通過", fact.Value);
        Assert.Contains("不刪不改", fact.Value);
        Assert.Contains("不修復", fact.Value);
        Assert.Contains("不是安全判決", fact.Value);
        AssertSuppliedProvenance(fact);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(50)]
    [InlineData(int.MaxValue)]
    public void SuppliedFalseIntegrity_RetainsAnomalyAsUnknownThroughSnapshot(int count)
    {
        var fact = FirmwareDeepFactsService.VarStoreFact(At, () => (count, false));
        AssertUnavailable(fact, FactAvailability.Unknown);
        Assert.Contains($"變數 {count} 個", fact.Value);
        Assert.Contains("完整性=有異常", fact.Value);
        Assert.Contains("不修復", fact.Value);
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
    public void NegativeCount_IsReadErrorEvenWhenIntegrityWasReportedGood(int count, bool ok)
    {
        var fact = FirmwareDeepFactsService.VarStoreFact(At, () => (count, ok));
        AssertUnavailable(fact, FactAvailability.ReadError);
        Assert.Contains("負的變數計數", fact.UnavailableReason);
        Assert.DoesNotContain("完整性=通過", fact.Value);
        AssertSnapshotRetained(fact);
    }

    [Fact]
    public void SuppliedNull_RetainsReadErrorAndIsInvokedOnce()
    {
        int calls = 0;
        var fact = FirmwareDeepFactsService.VarStoreFact(At, () => { calls++; return null; });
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
        var fact = FirmwareDeepFactsService.VarStoreFact(At, () => { calls++; throw error; });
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
    [InlineData("null")]
    [InlineData("negative")]
    [InlineData("denied")]
    [InlineData("error")]
    public void Collect_PreservesTheDirectVarStoreContract(string scenario)
    {
        var expected = FirmwareDeepFactsService.VarStoreFact(At, ScenarioProvider(scenario));
        int calls = 0;
        var provider = ScenarioProvider(scenario);
        FirmwareDeepFactsService.VarStoreProbe? counted = provider is null ? null : () => { calls++; return provider(); };
        var facts = FirmwareDeepFactsService.Collect(At, varStore: counted);
        AssertBatchKeys(facts);
        Assert.Equal(provider is null ? 0 : 1, calls);
        var actual = Assert.Single(facts.Where(x => x.Key == FirmwareDeepFactsService.VarStoreKey));
        Assert.Equal(expected, actual);
        Assert.Equal(ScenarioAvailability(scenario), actual.Availability);
        AssertSnapshotRetained(actual);
    }

    [Fact]
    public void SpecificFirmwareLoader_PublishesMissingProviderWithoutNativeCollection()
    {
        var service = new EvidenceLabService();
        service.LoadFirmwareDeep();
        AssertBatchKeys(service.FirmwareDeepFacts);
        var fact = Assert.Single(service.FirmwareDeepFacts.Where(x => x.Key == FirmwareDeepFactsService.VarStoreKey));
        AssertUnavailable(fact, FactAvailability.NotSupported);
        var published = Assert.Single(service.AllFacts.Where(x => x.Key == FirmwareDeepFactsService.VarStoreKey));
        Assert.Equal(fact, published);
        AssertSnapshotRetained(published);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("zero")]
    [InlineData("positive")]
    [InlineData("anomaly")]
    [InlineData("null")]
    [InlineData("negative")]
    [InlineData("denied")]
    [InlineData("error")]
    public void OfflinePublicCli_PreservesAvailabilityAndDoesNotClaimAllPresentForMissingOrAnomalousEvidence(string scenario)
    {
        var fact = FirmwareDeepFactsService.VarStoreFact(At, ScenarioProvider(scenario));
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int code = CliService.Run(["--json", "evidence"], () => new[] { fact }, stdout, stderr);
        bool present = ScenarioAvailability(scenario) == FactAvailability.Present;
        Assert.Equal(present ? CliService.ExitOk : CliService.ExitPartial, code);
        Assert.Equal("", stderr.ToString());
        using var document = JsonDocument.Parse(stdout.ToString());
        Assert.Equal(present, document.RootElement.GetProperty("allPresent").GetBoolean());
        var row = Assert.Single(document.RootElement.GetProperty("facts").EnumerateArray());
        Assert.Equal(FirmwareDeepFactsService.VarStoreKey, row.GetProperty("key").GetString());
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
        Assert.Equal(FirmwareDeepFactsService.VarStoreKey, fact.Key);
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
        Assert.Contains("來源更新時間未驗證", fact.Source);
        Assert.Contains("只呈現提供者回報", fact.Value);
        Assert.Contains("未獨立讀取或核對變數空間", fact.Value);
        Assert.Contains("採集範圍、檢查方法與來源更新時間未驗證", fact.Value);
    }

    private static void AssertSnapshotRetained(HardwareFact fact)
    {
        var snapshot = HardwareSnapshotService.Create("fw017-candidate", new[] { fact }, includeSensitive: false);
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
            "fw.ucode.cve", "fw.me", "fw.psp", "fw.me.manifest", "fw.psp.dir", "fw.varstore",
            "fw.rt", "fw.tcgl.phase", "fw.fv", "fw.ucode.winner", "fw.bg.acm", "fw.acpi.missing",
            "fw.fpdt", "fw.var.attr", "fw.dbx.sbat", "fw.wdac.layer",
        ];
        Assert.Equal(expected, facts.Select(x => x.Key).ToArray());
        Assert.Equal(16, facts.Select(x => x.Key).Distinct(StringComparer.Ordinal).Count());
    }

    private static FirmwareDeepFactsService.VarStoreProbe? ScenarioProvider(string scenario) => scenario switch
    {
        "missing" => null,
        "zero" => () => (0, true),
        "positive" => () => (50, true),
        "anomaly" => () => (50, false),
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
        "anomaly" => FactAvailability.Unknown,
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

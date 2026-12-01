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

/// <summary>
/// Existing producer/Collect/CLI APIs and the existing publication setter seam only.
/// All counts, gates and failures are fixtures: no Git process, filesystem inventory,
/// telemetry/default sibling probe, WMI query or actual release gate is invoked.
/// </summary>
public sealed class EngineeringGovernanceHygieneTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private const string PrivateMarker = "fixture-private-message";
    private const string PrivatePath = @"C:\fixture-private-repository\fixture-private-file.cs";
    private const string PrivateGuid = "1439606c-0586-42ee-b17d-11d250a4db5d";
    private const string PrivateMessage = PrivateMarker + ": " + PrivatePath + " " + PrivateGuid;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingProvider_DoesNotInventACleanRepositoryOrInstalledGate(bool explicitNull)
    {
        var fact = explicitNull
            ? EngineeringGovernanceFactsService.HygieneFact(At, probe: null)
            : EngineeringGovernanceFactsService.HygieneFact(At);
        AssertUnavailable(fact, FactAvailability.NotSupported);
        Assert.Contains("未接入", fact.Source);
        Assert.Contains("未接入", fact.UnavailableReason);
        Assert.Contains("未執行倉庫盤點或守門驗證", fact.UnavailableReason);
        Assert.DoesNotContain("未追蹤檔 0 個", fact.Value);
        Assert.DoesNotContain("提交前盤點守門已就位", fact.Value);
        AssertSnapshotRetained(fact);
    }

    [Fact]
    public void CollectWithOnlyHygieneMissing_RetainsTenKeysAndAllNineInjectedSiblingFacts()
    {
        var facts = CollectFixed(hygiene: null);
        var control = CollectFixed(() => (5, true));
        AssertBatchKeys(facts);
        Assert.Equal(control.Where(x => x.Key != EngineeringGovernanceFactsService.HygieneKey).ToArray(),
            facts.Where(x => x.Key != EngineeringGovernanceFactsService.HygieneKey).ToArray());
        var fact = Assert.Single(facts.Where(x => x.Key == EngineeringGovernanceFactsService.HygieneKey));
        Assert.Equal(EngineeringGovernanceFactsService.HygieneFact(At), fact);
        AssertUnavailable(fact, FactAvailability.NotSupported);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(1, false)]
    [InlineData(5, true)]
    [InlineData(5, false)]
    [InlineData(int.MaxValue, true)]
    [InlineData(int.MaxValue, false)]
    public void ValidCountAndEitherGateState_AreRetainedAsReportedIncludingGenuineZero(int count, bool gated)
    {
        int calls = 0;
        var fact = EngineeringGovernanceFactsService.HygieneFact(At, () => { calls++; return (count, gated); });
        Assert.Equal(1, calls);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal((double)count, fact.NumericValue);
        Assert.Null(fact.UnavailableReason);
        Assert.Contains($"未追蹤檔 {count} 個", fact.Value);
        Assert.Contains(gated ? "提交前盤點守門已就位" : "提交前盤點守門未就位", fact.Value);
        Assert.DoesNotContain(gated ? "提交前盤點守門未就位" : "提交前盤點守門已就位", fact.Value);
        Assert.Contains("提供者回報", fact.Value);
        Assert.Contains("倉庫身份、檔案範圍、忽略規則、守門涵義與來源更新時間未驗證", fact.Value);
        Assert.Contains("本次時間標記不代表來源更新時間", fact.Value);
        Assert.Contains("會被 publish 一起編進 exe", fact.Value);
        Assert.Contains("不自動清理", fact.Value);
        Assert.Contains("呼叫端", fact.Source);
        Assert.Contains("提供者", fact.Source);
        Assert.Contains("倉庫／範圍／來源更新時間未驗證", fact.Source);
        AssertCommon(fact);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(-1, false)]
    [InlineData(int.MinValue, true)]
    [InlineData(int.MinValue, false)]
    public void NegativeCount_IsReadErrorForEitherGateState(int count, bool gated)
    {
        int calls = 0;
        var fact = EngineeringGovernanceFactsService.HygieneFact(At, () => { calls++; return (count, gated); });
        Assert.Equal(1, calls);
        AssertUnavailable(fact, FactAvailability.ReadError);
        Assert.Contains("負的未追蹤檔計數", fact.UnavailableReason);
        Assert.DoesNotContain("提交前盤點守門已就位", fact.Value);
        AssertSnapshotRetained(fact);
    }

    [Fact]
    public void SuppliedNull_PreservesReadErrorAndInvokesProviderOnce()
    {
        int calls = 0;
        var fact = EngineeringGovernanceFactsService.HygieneFact(At, () => { calls++; return null; });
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
    [InlineData("io", FactAvailability.ReadError)]
    [InlineData("canceled", FactAvailability.ReadError)]
    [InlineData("timeout", FactAvailability.ReadError)]
    [InlineData("not-supported", FactAvailability.ReadError)]
    [InlineData("win32-other", FactAvailability.ReadError)]
    [InlineData("com-other", FactAvailability.ReadError)]
    [InlineData("wmi-other", FactAvailability.ReadError)]
    [InlineData("nested-denied", FactAvailability.ReadError)]
    public void ExplicitPrimaryDenialAndOtherProviderFailures_RemainDistinctWithoutPrivateMessages(
        string kind, FactAvailability expected)
    {
        var error = FixtureException(kind);
        int calls = 0;
        var fact = EngineeringGovernanceFactsService.HygieneFact(At, () => { calls++; throw error; });
        Assert.Equal(1, calls);
        AssertUnavailable(fact, expected);
        Assert.Contains(error.GetType().Name, fact.UnavailableReason);
        Assert.Contains(expected == FactAvailability.InsufficientPrivilege ? "拒絕存取" : "讀取失敗",
            fact.UnavailableReason);
        AssertPrivateDataAbsent(fact.Value + fact.Source + fact.UnavailableReason);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("null")]
    [InlineData("zero-gated")]
    [InlineData("zero-ungated")]
    [InlineData("positive-gated")]
    [InlineData("positive-ungated")]
    [InlineData("negative-gated")]
    [InlineData("negative-ungated")]
    [InlineData("denied")]
    [InlineData("error")]
    public void CollectWithNineInjectedSiblings_PreservesTheDirectHygieneContract(string scenario)
    {
        var expected = EngineeringGovernanceFactsService.HygieneFact(At, ScenarioProvider(scenario));
        var provider = ScenarioProvider(scenario);
        int calls = 0;
        EngineeringGovernanceFactsService.HygieneProbe? counted = provider is null
            ? null : () => { calls++; return provider(); };
        var facts = CollectFixed(counted);
        AssertBatchKeys(facts);
        Assert.Equal(provider is null ? 0 : 1, calls);
        var actual = Assert.Single(facts.Where(x => x.Key == EngineeringGovernanceFactsService.HygieneKey));
        Assert.Equal(expected, actual);
        Assert.Equal(ScenarioAvailability(scenario), actual.Availability);
        AssertSnapshotRetained(actual);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("zero-ungated")]
    [InlineData("denied")]
    public void ExistingMeasuredPublicationSeam_RetainsInjectedHygieneInAllFactsAndUiRows(string scenario)
    {
        var facts = CollectFixed(ScenarioProvider(scenario));
        var fact = Assert.Single(facts.Where(x => x.Key == EngineeringGovernanceFactsService.HygieneKey));
        var lab = new EvidenceLabService();
        EvidenceCollection.Measure(lab, "LoadEngineeringGovernance", () =>
            typeof(EvidenceLabService).GetProperty(nameof(EvidenceLabService.EngineeringGovernanceFacts))!
                .SetValue(lab, facts), budgetOverride: 0);
        AssertBatchKeys(lab.EngineeringGovernanceFacts);
        var published = Assert.Single(lab.AllFacts.Where(x => x.Key == EngineeringGovernanceFactsService.HygieneKey));
        Assert.Equal(fact, published);
        Assert.Equal(ScenarioAvailability(scenario), published.Availability);
        var row = Assert.Single(lab.FirmwareSecurityRows.Where(x => x.Name == fact.Name && x.Source == fact.Source));
        Assert.Equal(EvidenceFactRow.From(fact), row);
        if (fact.Availability == FactAvailability.Present) Assert.Equal(fact.Value, row.ValueText);
        else Assert.Contains(fact.UnavailableReason!, row.ValueText);
        AssertSnapshotRetained(published);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("null")]
    [InlineData("zero-gated")]
    [InlineData("zero-ungated")]
    [InlineData("positive-gated")]
    [InlineData("positive-ungated")]
    [InlineData("negative-gated")]
    [InlineData("negative-ungated")]
    [InlineData("denied")]
    [InlineData("error")]
    public void OfflinePublicCli_ProjectsSelectedHygieneAndPreservesGenuineUngatedZero(string scenario)
    {
        var fact = EngineeringGovernanceFactsService.HygieneFact(At, ScenarioProvider(scenario));
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int calls = 0;
        int code = CliService.Run(["--json", "evidence", "--only", EngineeringGovernanceFactsService.HygieneKey],
            () => { calls++; return new[] { fact }; }, stdout, stderr);
        Assert.Equal(1, calls);
        bool present = ScenarioAvailability(scenario) == FactAvailability.Present;
        Assert.Equal(present ? CliService.ExitOk : CliService.ExitPartial, code);
        Assert.Equal("", stderr.ToString());
        AssertPrivateDataAbsent(stdout.ToString());
        using var document = JsonDocument.Parse(stdout.ToString());
        Assert.Equal(present, document.RootElement.GetProperty("allPresent").GetBoolean());
        Assert.Equal(1, document.RootElement.GetProperty("totalCollected").GetInt32());
        Assert.Equal(1, document.RootElement.GetProperty("count").GetInt32());
        var row = Assert.Single(document.RootElement.GetProperty("facts").EnumerateArray());
        Assert.Equal(EngineeringGovernanceFactsService.HygieneKey, row.GetProperty("key").GetString());
        Assert.Equal(ScenarioAvailability(scenario).ToString(), row.GetProperty("availability").GetString());
        Assert.Equal(fact.Source, row.GetProperty("source").GetString());
        Assert.Equal(fact.Value, row.GetProperty("value").GetString());
        Assert.Equal(fact.Trust.ToString(), row.GetProperty("trust").GetString());
        Assert.Equal(fact.Unit, row.GetProperty("unit").GetString());
        Assert.Equal(fact.MeasuredAtUtc, row.GetProperty("measuredAtUtc").GetDateTimeOffset());
        Assert.False(row.GetProperty("sensitive").GetBoolean());
        Assert.Equal(fact.UnavailableReason, row.GetProperty("unavailableReason").GetString());
        if (present) Assert.Equal(fact.NumericValue!.Value, row.GetProperty("numericValue").GetDouble());
        else Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
    }

    private static void AssertCommon(HardwareFact fact)
    {
        Assert.Equal(EngineeringGovernanceFactsService.HygieneKey, fact.Key);
        Assert.Equal("工程治理", fact.Category);
        Assert.Equal("倉庫衛生", fact.Name);
        Assert.Equal("個", fact.Unit);
        Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.False(fact.Sensitive);
    }

    private static void AssertUnavailable(HardwareFact fact, FactAvailability expected)
    {
        AssertCommon(fact);
        Assert.Equal(expected, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
        Assert.Contains("提供者", fact.Source);
        if (expected == FactAvailability.Unknown) Assert.False(string.IsNullOrWhiteSpace(fact.Value));
    }

    private static void AssertSnapshotRetained(HardwareFact fact)
    {
        var snapshot = HardwareSnapshotService.Create("eg007-candidate", new[] { fact }, includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        var saved = Assert.Single(snapshot.Facts);
        Assert.Equal(fact.Key, saved.Key);
        Assert.Equal(fact.Category, saved.Category);
        Assert.Equal(fact.Name, saved.Name);
        Assert.Equal(fact.Availability, saved.Availability);
        Assert.Equal(fact.Trust, saved.Trust);
        Assert.Equal(fact.Value, saved.Value);
        Assert.Equal(fact.Source, saved.Source);
        Assert.Equal(fact.Unit, saved.Unit);
        Assert.Equal(fact.UnavailableReason, saved.UnavailableReason);
        Assert.Equal(fact.NumericValue, saved.NumericValue);
        Assert.Equal(fact.MeasuredAtUtc, saved.MeasuredAtUtc);
        Assert.Equal(fact.Sensitive, saved.Sensitive);
        string json = HardwareSnapshotService.ToJson(snapshot);
        AssertPrivateDataAbsent(json);
        using var document = JsonDocument.Parse(json);
        var row = Assert.Single(document.RootElement.GetProperty("facts").EnumerateArray());
        Assert.Equal(fact.Key, row.GetProperty("key").GetString());
        Assert.Equal(fact.Category, row.GetProperty("category").GetString());
        Assert.Equal(fact.Name, row.GetProperty("name").GetString());
        Assert.Equal(fact.Value, row.GetProperty("value").GetString());
        Assert.Equal(fact.Source, row.GetProperty("source").GetString());
        Assert.Equal(fact.Trust.ToString(), row.GetProperty("trust").GetString());
        Assert.Equal(fact.Unit, row.GetProperty("unit").GetString());
        Assert.Equal(fact.MeasuredAtUtc, row.GetProperty("measuredAtUtc").GetDateTimeOffset());
        Assert.False(row.GetProperty("sensitive").GetBoolean());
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

    private static void AssertPrivateDataAbsent(string text)
    {
        Assert.DoesNotContain(PrivateMarker, text);
        Assert.DoesNotContain("fixture-private-repository", text);
        Assert.DoesNotContain(PrivateGuid, text);
    }

    private static IReadOnlyList<HardwareFact> CollectFixed(EngineeringGovernanceFactsService.HygieneProbe? hygiene)
        => EngineeringGovernanceFactsService.Collect(At,
            latency: () => (10, 20, 4), semver: () => ("fixture-major", "fixture-minor", "fixture-policy"),
            notImpl: () => new[] { "fixture-notimpl" }, keyApi: () => (12, 1), mixArch: () => (2, 1, false),
            untested: () => new[] { "fixture-untested" }, knowledge: () => ("fixture-pack", true),
            hygiene: hygiene, docSingle: () => (3, 0), corpus: () => (1, true));

    private static void AssertBatchKeys(IReadOnlyList<HardwareFact> facts)
    {
        string[] expected =
        [
            "eg.p95", "eg.semver", "eg.notimpl", "eg.keyapi", "eg.mixarch", "eg.untested",
            "eg.knowledge", "eg.hygiene", "eg.docsingle", "eg.corpus",
        ];
        Assert.Equal(expected, facts.Select(x => x.Key).ToArray());
        Assert.Equal(10, facts.Select(x => x.Key).Distinct(StringComparer.Ordinal).Count());
    }

    private static EngineeringGovernanceFactsService.HygieneProbe? ScenarioProvider(string scenario) => scenario switch
    {
        "missing" => null,
        "null" => () => null,
        "zero-gated" => () => (0, true),
        "zero-ungated" => () => (0, false),
        "positive-gated" => () => (5, true),
        "positive-ungated" => () => (5, false),
        "negative-gated" => () => (-1, true),
        "negative-ungated" => () => (int.MinValue, false),
        "denied" => () => throw new UnauthorizedAccessException(PrivateMessage),
        "error" => () => throw new InvalidOperationException(PrivateMessage),
        _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
    };

    private static FactAvailability ScenarioAvailability(string scenario) => scenario switch
    {
        "missing" => FactAvailability.NotSupported,
        "zero-gated" or "zero-ungated" or "positive-gated" or "positive-ungated" => FactAvailability.Present,
        "denied" => FactAvailability.InsufficientPrivilege,
        _ => FactAvailability.ReadError,
    };

    private static Exception FixtureException(string kind) => kind switch
    {
        "unauthorized" => new UnauthorizedAccessException(PrivateMessage),
        "security" => new SecurityException(PrivateMessage),
        "wmi-denied" => ManagedWmiException(ManagementStatus.AccessDenied),
        "win32-denied" => new Win32Exception(5, PrivateMessage),
        "com-denied" => new COMException(PrivateMessage, unchecked((int)0x80070005)),
        "hresult-denied" => new HresultDenied(),
        "ordinary" => new InvalidOperationException(PrivateMessage),
        "io" => new IOException(PrivateMessage),
        "canceled" => new OperationCanceledException(PrivateMessage),
        "timeout" => new TimeoutException(PrivateMessage),
        "not-supported" => new NotSupportedException(PrivateMessage),
        "win32-other" => new Win32Exception(13, PrivateMessage),
        "com-other" => new COMException(PrivateMessage, unchecked((int)0x80004005)),
        "wmi-other" => ManagedWmiException(ManagementStatus.InvalidClass),
        "nested-denied" => new InvalidOperationException(PrivateMessage, new UnauthorizedAccessException(PrivateMessage)),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static ManagementException ManagedWmiException(ManagementStatus status)
    {
        var constructor = typeof(ManagementException).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null, [typeof(ManagementStatus), typeof(string), typeof(ManagementBaseObject)], modifiers: null)
            ?? throw new InvalidOperationException("Managed exception fixture constructor unavailable");
        var error = (ManagementException)constructor.Invoke([status, PrivateMessage, null]);
        Assert.Equal(status, error.ErrorCode);
        return error;
    }

    private sealed class HresultDenied : Exception
    {
        public HresultDenied() : base(PrivateMessage) => HResult = unchecked((int)0x80070005);
    }
}

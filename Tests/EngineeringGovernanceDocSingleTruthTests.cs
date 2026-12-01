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

/// <summary>Original APIs and injected measured publication only; no real loader, filesystem inventory, generator or native collection.</summary>
public sealed class EngineeringGovernanceDocSingleTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);
    private const string PrivateMarker = "fixture-private-message-C:/private/eg008-11111111-2222-3333-4444-555555555555";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingProvider_DoesNotInventAnEmptyInventoryOrNoLeftoverHandoffs(bool explicitNull)
    {
        var fact = explicitNull ? EngineeringGovernanceFactsService.DocSingleFact(At, probe: null)
            : EngineeringGovernanceFactsService.DocSingleFact(At);
        Assert.Equal(FactAvailability.NotSupported, fact.Availability);
        AssertUnavailable(fact, FactAvailability.NotSupported);
        Assert.Contains("未接入", fact.Source);
        Assert.Contains("未盤點指定範圍", fact.UnavailableReason);
        Assert.Contains("HANDOFF 過期", fact.UnavailableReason);
        Assert.DoesNotContain("docs 文件 0 份", fact.Value);
        Assert.DoesNotContain("殘留 HANDOFF 0 份", fact.Value);
        AssertSnapshotRetained(fact);
    }

    [Fact]
    public void ExistingNumericAndUnit_AlreadyMeanDocFilesRatherThanHandoffCountOrSum()
    {
        var fact = EngineeringGovernanceFactsService.DocSingleFact(At, () => (40, 2));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal(40d, fact.NumericValue);
        Assert.Equal("份", fact.Unit);
        Assert.NotEqual(2d, fact.NumericValue);
        Assert.NotEqual(42d, fact.NumericValue);
        Assert.Contains("docs 文件 40 份、殘留 HANDOFF 2 份", fact.Value);
        Assert.Contains("只陳述計數", fact.Value);
        Assert.Contains("不自動合併文件", fact.Value);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 2)]
    [InlineData(1, 0)]
    [InlineData(40, 2)]
    [InlineData(int.MaxValue, 0)]
    [InlineData(0, int.MaxValue)]
    [InlineData(int.MaxValue, int.MaxValue)]
    [InlineData(40, int.MaxValue)]
    public void NonnegativeIndependentCounts_PreserveZeroAndReportedProviderScope(int docs, int handoffs)
    {
        int calls = 0;
        var fact = EngineeringGovernanceFactsService.DocSingleFact(At, () => { calls++; return (docs, handoffs); });
        Assert.Equal(1, calls);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal((double)docs, fact.NumericValue);
        Assert.Null(fact.UnavailableReason);
        AssertCommon(fact);
        AssertSuppliedSummary(fact);
        Assert.Contains($"docs 文件 {docs} 份、殘留 HANDOFF {handoffs} 份", fact.Value);
        Assert.Contains("只陳述計數", fact.Value);
        Assert.Contains("不自動合併文件", fact.Value);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    [InlineData(-1, -1)]
    [InlineData(int.MinValue, 0)]
    [InlineData(0, int.MinValue)]
    [InlineData(int.MinValue, int.MaxValue)]
    [InlineData(int.MaxValue, int.MinValue)]
    public void EitherNegativeCount_IsReadErrorRatherThanAPresentInventory(int docs, int handoffs)
    {
        int calls = 0;
        var fact = EngineeringGovernanceFactsService.DocSingleFact(At, () => { calls++; return (docs, handoffs); });
        Assert.Equal(1, calls);
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        AssertUnavailable(fact, FactAvailability.ReadError);
        Assert.Contains("負", fact.UnavailableReason);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SuppliedNullOrNullableDefault_PreservesExistingReadErrorAndNullNumeric(bool useDefault)
    {
        int calls = 0;
        EngineeringGovernanceFactsService.DocSingleProbe provider = useDefault
            ? () => { calls++; return default; }
            : () => { calls++; return null; };
        var fact = EngineeringGovernanceFactsService.DocSingleFact(At, provider);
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
    public void Exceptions_ClassifyTheDirectFailureAndRetainPrivateMessageRedaction(string kind, FactAvailability expected)
    {
        Exception error = FixtureException(kind);
        int calls = 0;
        var fact = EngineeringGovernanceFactsService.DocSingleFact(At, () => { calls++; throw error; });
        Assert.Equal(1, calls);
        Assert.Equal(expected, fact.Availability);
        AssertUnavailable(fact, expected);
        Assert.Contains(error.GetType().Name, fact.UnavailableReason);
        Assert.Contains(expected == FactAvailability.InsufficientPrivilege ? "拒絕存取" : "讀取失敗", fact.UnavailableReason);
        AssertSnapshotRetained(fact);
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        Assert.Equal(CliService.ExitPartial, CliService.Run(["--json", "evidence", "--only", "eg.docsingle"],
            () => new[] { fact }, stdout, stderr));
        Assert.DoesNotContain(PrivateMarker, stdout.ToString());
        Assert.Equal("", stderr.ToString());
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("zero")]
    [InlineData("positive")]
    [InlineData("null")]
    [InlineData("negative-docs")]
    [InlineData("negative-handoffs")]
    [InlineData("denied")]
    [InlineData("error")]
    public void Collect_PreservesTenOrderedKeysAndAllNineInjectedSiblingProducers(string scenario)
    {
        var provider = ScenarioProvider(scenario);
        int calls = 0;
        EngineeringGovernanceFactsService.DocSingleProbe? counted = provider is null ? null : () => { calls++; return provider(); };
        var facts = CollectWith(counted);
        AssertBatchKeys(facts);
        Assert.Equal(provider is null ? 0 : 1, calls);
        Assert.Equal(EngineeringGovernanceFactsService.DocSingleFact(At, ScenarioProvider(scenario)), facts[8]);
        HardwareFact[] siblings =
        [
            EngineeringGovernanceFactsService.P95Fact(At, () => (1d, 2d, 3)),
            EngineeringGovernanceFactsService.SemverFact(At, () => ("03", "036", "fixture policy")),
            EngineeringGovernanceFactsService.NotImplFact(At, () => new[] { "fixture not implemented" }),
            EngineeringGovernanceFactsService.KeyApiFact(At, () => (20, 1)),
            EngineeringGovernanceFactsService.MixArchFact(At, () => (4, 2, false)),
            EngineeringGovernanceFactsService.UntestedFact(At, () => new[] { "fixture untested" }),
            EngineeringGovernanceFactsService.KnowledgeFact(At, () => ("fixture", true)),
            EngineeringGovernanceFactsService.HygieneFact(At, () => (3, false)),
            EngineeringGovernanceFactsService.CorpusFact(At, () => (2, true)),
        ];
        Assert.Equal(siblings, facts.Where((_, index) => index != 8).ToArray());
        AssertScenarioContract(facts[8], scenario);
        AssertSnapshotRetained(facts[8]);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("zero")]
    [InlineData("positive")]
    [InlineData("null")]
    [InlineData("negative-docs")]
    [InlineData("negative-handoffs")]
    [InlineData("denied")]
    [InlineData("error")]
    public void InjectedMeasuredPublication_PreservesDocSingleInAllFactsAndRowsWithoutCallingLoader(string scenario)
    {
        var facts = CollectWith(ScenarioProvider(scenario));
        var lab = new EvidenceLabService();
        EvidenceCollection.Measure(lab, "LoadEngineeringGovernance", () =>
            typeof(EvidenceLabService).GetProperty(nameof(EvidenceLabService.EngineeringGovernanceFacts))!
                .SetValue(lab, facts), budgetOverride: 0);
        AssertBatchKeys(lab.EngineeringGovernanceFacts);
        var fact = Assert.Single(lab.EngineeringGovernanceFacts.Where(f => f.Key == EngineeringGovernanceFactsService.DocSingleKey));
        AssertScenarioContract(fact, scenario);
        Assert.Equal(facts[8], fact);
        Assert.Equal(fact, Assert.Single(lab.AllFacts.Where(f => f.Key == EngineeringGovernanceFactsService.DocSingleKey)));
        var row = Assert.Single(lab.FirmwareSecurityRows.Where(r => r.Name == fact.Name && r.Category == fact.Category));
        Assert.Equal(EvidenceFactRow.From(fact), row);
        if (fact.Availability == FactAvailability.Present) Assert.Equal(fact.Value, row.ValueText);
        else Assert.Contains(fact.UnavailableReason!, row.ValueText);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("zero")]
    [InlineData("positive")]
    [InlineData("null")]
    [InlineData("negative-docs")]
    [InlineData("negative-handoffs")]
    [InlineData("denied")]
    [InlineData("error")]
    public void OfflineCli_PreservesMetadataAndExistingOutcomeExitMeaning(string scenario)
    {
        var fact = EngineeringGovernanceFactsService.DocSingleFact(At, ScenarioProvider(scenario));
        bool present = scenario is "zero" or "positive";
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int calls = 0;
        int code = CliService.Run(["--json", "evidence", "--only", "eg.docsingle"],
            () => { calls++; return new[] { fact }; }, stdout, stderr);
        Assert.Equal(1, calls);
        Assert.Equal(present ? CliService.ExitOk : CliService.ExitPartial, code);
        Assert.Equal("", stderr.ToString());
        using var document = JsonDocument.Parse(stdout.ToString());
        Assert.Equal(present, document.RootElement.GetProperty("allPresent").GetBoolean());
        Assert.Equal(1, document.RootElement.GetProperty("totalCollected").GetInt32());
        Assert.Equal(1, document.RootElement.GetProperty("count").GetInt32());
        var row = Assert.Single(document.RootElement.GetProperty("facts").EnumerateArray());
        Assert.Equal(fact.Key, row.GetProperty("key").GetString());
        Assert.Equal(fact.Value, row.GetProperty("value").GetString());
        Assert.Equal(fact.Source, row.GetProperty("source").GetString());
        Assert.Equal(fact.Trust.ToString(), row.GetProperty("trust").GetString());
        Assert.Equal(fact.Unit, row.GetProperty("unit").GetString());
        Assert.Equal(fact.Availability.ToString(), row.GetProperty("availability").GetString());
        Assert.Equal(fact.UnavailableReason, row.GetProperty("unavailableReason").GetString());
        Assert.Equal(fact.MeasuredAtUtc, row.GetProperty("measuredAtUtc").GetDateTimeOffset());
        Assert.False(row.GetProperty("sensitive").GetBoolean());
        if (present) Assert.Equal(scenario == "zero" ? 0d : 40d, row.GetProperty("numericValue").GetDouble());
        else Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
        AssertScenarioContract(fact, scenario);
        Assert.DoesNotContain(PrivateMarker, stdout.ToString());
        AssertSnapshotRetained(fact);
    }

    private static IReadOnlyList<HardwareFact> CollectWith(EngineeringGovernanceFactsService.DocSingleProbe? provider)
        => EngineeringGovernanceFactsService.Collect(At, latency: () => (1d, 2d, 3),
            semver: () => ("03", "036", "fixture policy"), notImpl: () => new[] { "fixture not implemented" },
            keyApi: () => (20, 1), mixArch: () => (4, 2, false), untested: () => new[] { "fixture untested" },
            knowledge: () => ("fixture", true), hygiene: () => (3, false), docSingle: provider, corpus: () => (2, true));

    private static void AssertBatchKeys(IReadOnlyList<HardwareFact> facts)
    {
        string[] keys = ["eg.p95", "eg.semver", "eg.notimpl", "eg.keyapi", "eg.mixarch",
            "eg.untested", "eg.knowledge", "eg.hygiene", "eg.docsingle", "eg.corpus"];
        Assert.Equal(keys, facts.Select(f => f.Key).ToArray());
        Assert.Equal(10, facts.Select(f => f.Key).Distinct(StringComparer.Ordinal).Count());
    }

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
        Assert.Equal(present ? scenario == "zero" ? (double?)0 : 40 : null, fact.NumericValue);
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
        Assert.Equal(EngineeringGovernanceFactsService.DocSingleKey, fact.Key);
        Assert.Equal("工程治理", fact.Category);
        Assert.Equal("文件單一來源", fact.Name);
        Assert.Equal("份", fact.Unit);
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
        Assert.Contains("提供者回報", fact.Value);
        Assert.Contains("呼叫端", fact.Source);
        Assert.Contains("提供者", fact.Source);
        foreach (string boundary in new[] { "範圍", "檔案類型", "去重", "來源更新時間", "未驗證" })
            Assert.Contains(boundary, fact.Source);
        foreach (string boundary in new[] { "範圍", "檔案類型", "去重", "殘留／過期", "來源更新時間", "未獨立驗證", "MeasuredAtUtc", "投影時間" })
            Assert.Contains(boundary, fact.Value);
    }

    private static void AssertSnapshotRetained(HardwareFact fact)
    {
        var snapshot = HardwareSnapshotService.Create("eg008-candidate", new[] { fact }, includeSensitive: false);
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
            Assert.Equal(fact.NumericValue!.Value, row.GetProperty("numericValue").GetDouble());
        }
        else
        {
            Assert.Equal(fact.Availability.ToString(), row.GetProperty("availability").GetString());
            Assert.Equal(fact.UnavailableReason, row.GetProperty("unavailableReason").GetString());
            Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
        }
        Assert.DoesNotContain(PrivateMarker, document.RootElement.GetRawText());
    }

    private static EngineeringGovernanceFactsService.DocSingleProbe? ScenarioProvider(string scenario) => scenario switch
    {
        "missing" => null,
        "zero" => () => (0, 0),
        "positive" => () => (40, 2),
        "null" => () => null,
        "negative-docs" => () => (-1, 2),
        "negative-handoffs" => () => (40, -1),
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

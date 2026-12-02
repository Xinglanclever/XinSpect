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
using Governance = XinSpect.EngineeringGovernanceFactsService;
using static XinSpect.Tests.GovernanceTruthFixtures;

namespace XinSpect.Tests;

/// <summary>Managed caller summaries only; no knowledge pack inventory, hashing, redaction or upload.</summary>
public sealed class GovernanceProviderTruthTests
{
    private static HardwareFact Read(bool knowledge, Func<(string Version, int Count, bool Flag)?> provider)
        => knowledge ? Governance.KnowledgeFact(At, () =>
        {
            var s = provider();
            return s is null ? null : (s.Value.Version, s.Value.Flag);
        }) : Governance.CorpusFact(At, () =>
        {
            var s = provider();
            return s is null ? null : (s.Value.Count, s.Value.Flag);
        });

    private static void Common(HardwareFact fact, bool knowledge)
    {
        Metadata(fact, knowledge ? Governance.KnowledgeKey : Governance.CorpusKey,
            knowledge ? "知識表離線包" : "corpus 貢獻包 v2", knowledge ? "" : "筆");
    }

    private static void Missing(HardwareFact fact, bool knowledge)
    {
        Common(fact, knowledge);
        Unavailable(fact, FactAvailability.NotSupported);
        Assert.Contains("未接入", fact.Source);
        Assert.Contains("本次未執行", fact.UnavailableReason);
        Assert.DoesNotContain("v1", fact.Value);
        Assert.DoesNotContain("沒有可抽樣的樣本", fact.UnavailableReason);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void MissingAndExplicitNullProviders_DoNotInventPackageOrEmptyCorpus(bool knowledge, bool explicitNull)
    {
        var fact = knowledge
            ? (explicitNull ? Governance.KnowledgeFact(At, probe: null) : Governance.KnowledgeFact(At))
            : (explicitNull ? Governance.CorpusFact(At, probe: null) : Governance.CorpusFact(At));
        Missing(fact, knowledge);
        SnapshotRetained(fact);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SuppliedNullableNull_RemainsReadErrorAndIsCalledOnce(bool knowledge)
    {
        int calls = 0;
        var fact = Read(knowledge, () => { calls++; return default; });
        Common(fact, knowledge);
        Unavailable(fact, FactAvailability.ReadError);
        Assert.Contains("呼叫端", fact.Source);
        Assert.Contains("未回傳結果", fact.UnavailableReason);
        SnapshotRetained(fact);
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData("v1", false)]
    [InlineData("v1", true)]
    [InlineData("03.preview+scope", false)]
    [InlineData("03.preview+scope", true)]
    [InlineData("", false)]
    [InlineData("", true)]
    public void Knowledge_PreservesSuppliedVersionRepresentationAndBothHashFlags(string version, bool hasHash)
    {
        int calls = 0;
        var fact = Governance.KnowledgeFact(At, () => { calls++; return (version, hasHash); });
        Common(fact, true);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Null(fact.UnavailableReason);
        Assert.Contains($"離線包 {version}、內容雜湊{(hasHash ? "有" : "無")}", fact.Value);
        Assert.Contains("無更新通道", fact.Value);
        Assert.Contains("快照日期必印", fact.Value);
        Assert.Contains("呼叫端", fact.Source);
        Assert.Contains("未獨立驗證", fact.Value);
        Assert.Contains("雜湊", fact.Source);
        Assert.Contains("本次投影時間", fact.Value);
        SnapshotRetained(fact);
        Assert.Equal(1, calls);
    }

    [Fact]
    public void ActualDefaultValueTuples_AreDistinctFromNullableNull()
    {
        int knowledgeCalls = 0, corpusCalls = 0;
        var knowledge = Governance.KnowledgeFact(At, () =>
        {
            knowledgeCalls++;
            return default((string PackVersion, bool HasHash));
        });
        var corpus = Governance.CorpusFact(At, () =>
        {
            corpusCalls++;
            return default((int Samples, bool Redacted));
        });
        Common(knowledge, true);
        Assert.Equal(FactAvailability.Present, knowledge.Availability);
        Assert.Equal(FactTrustLevel.Reported, knowledge.Trust);
        Assert.Contains("離線包 、內容雜湊無", knowledge.Value);
        Common(corpus, false);
        Unavailable(corpus, FactAvailability.NotApplicable);
        Assert.Contains("不建構空包", corpus.UnavailableReason);
        SnapshotRetained(knowledge, corpus);
        Assert.Equal(1, knowledgeCalls);
        Assert.Equal(1, corpusCalls);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(int.MaxValue, false)]
    [InlineData(int.MaxValue, true)]
    public void Corpus_PositiveCountsAndEitherRedactionFlagRemainReported(int count, bool redacted)
    {
        int calls = 0;
        var fact = Governance.CorpusFact(At, () => { calls++; return (count, redacted); });
        Common(fact, false);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal((double)count, fact.NumericValue);
        Assert.Null(fact.UnavailableReason);
        Assert.Contains($"可抽樣 {count} 筆", fact.Value);
        Assert.Contains(redacted ? "身份鍵已遮蔽" : "身份鍵未遮蔽", fact.Value);
        Assert.Contains("只出遮蔽版", fact.Value);
        Assert.Contains("上傳通路刻意不實作", fact.Value);
        Assert.Contains("呼叫端", fact.Source);
        Assert.Contains("未獨立驗證", fact.Value);
        Assert.Contains("本次投影時間", fact.Value);
        SnapshotRetained(fact);
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Corpus_RealZeroWithEitherFlagIsNotApplicableRatherThanMissing(bool redacted)
    {
        int calls = 0;
        var fact = Governance.CorpusFact(At, () => { calls++; return (0, redacted); });
        Common(fact, false);
        Unavailable(fact, FactAvailability.NotApplicable);
        Assert.Contains("呼叫端", fact.Source);
        Assert.Contains("提供者回報", fact.UnavailableReason);
        Assert.Contains("不建構空包", fact.UnavailableReason);
        SnapshotRetained(fact);
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(-1, true)]
    [InlineData(int.MinValue, false)]
    [InlineData(int.MinValue, true)]
    public void Corpus_NegativeCountIsRejectedByProducerBeforeJson(int count, bool redacted)
    {
        int calls = 0;
        var fact = Governance.CorpusFact(At, () => { calls++; return (count, redacted); });
        Common(fact, false);
        Unavailable(fact, FactAvailability.ReadError);
        Assert.Contains("負樣本數", fact.UnavailableReason);
        SnapshotRetained(fact);
        Assert.Equal(1, calls);
    }

    [Theory]
    [MemberData(nameof(ErrorCases), MemberType = typeof(GovernanceTruthFixtures))]
    public void DirectDenialOnly_IsClassifiedWithoutPublishingExceptionMessages(string kind, FactAvailability expected)
    {
        foreach (bool knowledge in new[] { true, false })
        {
            var error = FixtureException(kind);
            int calls = 0;
            var fact = Read(knowledge, () => { calls++; throw error; });
            Common(fact, knowledge);
            Unavailable(fact, expected);
            Assert.Contains(error.GetType().Name, fact.UnavailableReason);
            Assert.Contains(expected == FactAvailability.InsufficientPrivilege ? "拒絕存取" : "讀取失敗", fact.UnavailableReason);
            SnapshotRetained(fact);
            Assert.Equal(1, calls);
        }
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("null")]
    [InlineData("zero")]
    [InlineData("positive")]
    [InlineData("negative")]
    [InlineData("denied")]
    [InlineData("wrapper")]
    public void Collect_PreservesAllTenKeysAndSevenSiblingRecordsWithControlledProbes(string scenario)
    {
        var provider = Scenario(scenario);
        Governance.KnowledgeProbe? knowledge = provider is null ? null : () =>
        {
            var s = provider();
            return s is null ? null : (s.Value.Version, s.Value.Flag);
        };
        Governance.CorpusProbe? corpus = provider is null ? null : () =>
        {
            var s = provider();
            return s is null ? null : (s.Value.Count, s.Value.Flag);
        };
        var calls = new int[10];
        var facts = CollectManaged(() => (25, 89.5, 4), knowledge, corpus, calls);
        Assert.Equal(Keys, facts.Select(f => f.Key));
        Assert.Equal(10, facts.Select(f => f.Key).Distinct(StringComparer.Ordinal).Count());
        AssertSiblings(facts);
        Assert.Equal(Governance.P95Fact(At, () => (25, 89.5, 4)), facts[0]);
        if (provider is null)
        {
            Missing(facts[6], true);
            Missing(facts[9], false);
        }
        else
        {
            Assert.Equal(Read(true, Scenario(scenario)!), facts[6]);
            Assert.Equal(Read(false, Scenario(scenario)!), facts[9]);
        }
        SnapshotRetained(facts.ToArray());
        for (int i = 0; i < calls.Length; i++)
            Assert.Equal(provider is null && (i == 6 || i == 9) ? 0 : 1, calls[i]);
    }

    [Fact]
    public void Collect_OmittedProvidersUseTheSameMissingPolicyWithoutReadingGlobalTelemetry()
    {
        var facts = Governance.Collect(At, latency: () => (0, 0, 1),
            semver: () => ("3", "36", "fixture"), notImpl: () => ["fixture"], keyApi: () => (3, 1),
            mixArch: () => (2, 1, false), untested: () => ["fixture"],
            hygiene: () => (3, false), docSingle: () => (4, 1));
        Assert.Equal(Keys, facts.Select(f => f.Key));
        AssertSiblings(facts);
        Missing(facts[6], true);
        Missing(facts[9], false);
        SnapshotRetained(facts.ToArray());
    }

    private static Func<(string Version, int Count, bool Flag)?>? Scenario(string scenario) => scenario switch
    {
        "missing" => null,
        "null" => () => null,
        "zero" => () => ("", 0, false),
        "positive" => () => ("03.preview+scope", 3, true),
        "negative" => () => ("v-supplied", -1, false),
        "denied" => () => throw new UnauthorizedAccessException(Private),
        "wrapper" => () => throw new InvalidOperationException(Private, new UnauthorizedAccessException(Private)),
        _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
    };
}

internal static class GovernanceTruthFixtures
{
    internal static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
    internal const string Private = "PRIVATE-GOVERNANCE-DO-NOT-PUBLISH";
    internal static readonly string[] Keys =
        ["eg.p95", "eg.semver", "eg.notimpl", "eg.keyapi", "eg.mixarch", "eg.untested", "eg.knowledge", "eg.hygiene", "eg.docsingle", "eg.corpus"];

    internal static void Metadata(HardwareFact fact, string key, string name, string unit)
    {
        Assert.Equal(key, fact.Key);
        Assert.Equal("工程治理", fact.Category);
        Assert.Equal(name, fact.Name);
        Assert.Equal(unit, fact.Unit);
        Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.False(fact.Sensitive);
        Assert.False(string.IsNullOrWhiteSpace(fact.Source));
        Assert.DoesNotContain(Private, fact.Value + fact.Source + fact.UnavailableReason);
        Assert.DoesNotContain("原本帶了數字", fact.UnavailableReason ?? "");
    }

    internal static void Unavailable(HardwareFact fact, FactAvailability availability)
    {
        Assert.Equal(availability, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Empty(fact.Value);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
    }

    internal static void SnapshotRetained(params HardwareFact[] facts)
    {
        var snapshot = HardwareSnapshotService.Create("fixture-governance", facts, includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        Assert.Equal(facts.Length, snapshot.Facts.Count);
        using var document = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        var rows = document.RootElement.GetProperty("facts").EnumerateArray().ToArray();
        Assert.Equal(facts.Length, rows.Length);
        foreach (var fact in facts)
        {
            var saved = Assert.Single(snapshot.Facts, f => f.Key == fact.Key);
            Assert.Equal(fact.Category, saved.Category);
            Assert.Equal(fact.Name, saved.Name);
            Assert.Equal(fact.Value, saved.Value);
            Assert.Equal(fact.Unit, saved.Unit);
            Assert.Equal(fact.Source, saved.Source);
            Assert.Equal(fact.Trust, saved.Trust);
            Assert.Equal(fact.Sensitive, saved.Sensitive);
            Assert.Equal(fact.MeasuredAtUtc, saved.MeasuredAtUtc);
            Assert.Equal(fact.Availability, saved.Availability);
            Assert.Equal(fact.NumericValue, saved.NumericValue);
            Assert.Equal(fact.UnavailableReason, saved.UnavailableReason);
            var row = Assert.Single(rows, r => r.GetProperty("key").GetString() == fact.Key);
            Assert.Equal(fact.Category, row.GetProperty("category").GetString());
            Assert.Equal(fact.Name, row.GetProperty("name").GetString());
            Assert.Equal(fact.Value, row.GetProperty("value").GetString());
            Assert.Equal(fact.Unit, row.GetProperty("unit").GetString());
            Assert.Equal(fact.Source, row.GetProperty("source").GetString());
            Assert.Equal(fact.Trust.ToString(), row.GetProperty("trust").GetString());
            Assert.Equal(fact.Sensitive, row.GetProperty("sensitive").GetBoolean());
            Assert.Equal(fact.MeasuredAtUtc, row.GetProperty("measuredAtUtc").GetDateTimeOffset());
            if (fact.NumericValue is double numeric)
                Assert.Equal(numeric, row.GetProperty("numericValue").GetDouble());
            else
                Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
            if (fact.Availability == FactAvailability.Present)
            {
                Assert.False(row.TryGetProperty("availability", out _));
                Assert.False(row.TryGetProperty("unavailableReason", out _));
            }
            else
            {
                Assert.Equal(fact.Availability.ToString(), row.GetProperty("availability").GetString());
                Assert.Equal(fact.UnavailableReason, row.GetProperty("unavailableReason").GetString());
                Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
            }
        }
        Assert.DoesNotContain(Private, document.RootElement.GetRawText());
    }

    internal static IReadOnlyList<HardwareFact> CollectManaged(Governance.LatencyProbe latency,
        Governance.KnowledgeProbe? knowledge, Governance.CorpusProbe? corpus, int[] calls)
        => Governance.Collect(At,
            latency: () => { calls[0]++; return latency(); },
            semver: () => { calls[1]++; return ("3", "36", "fixture"); },
            notImpl: () => { calls[2]++; return ["fixture"]; },
            keyApi: () => { calls[3]++; return (3, 1); },
            mixArch: () => { calls[4]++; return (2, 1, false); },
            untested: () => { calls[5]++; return ["fixture"]; },
            knowledge: knowledge is null ? null : () => { calls[6]++; return knowledge(); },
            hygiene: () => { calls[7]++; return (3, false); },
            docSingle: () => { calls[8]++; return (4, 1); },
            corpus: corpus is null ? null : () => { calls[9]++; return corpus(); });

    internal static void AssertSiblings(IReadOnlyList<HardwareFact> facts)
    {
        Assert.Equal(Governance.SemverFact(At, () => ("3", "36", "fixture")), facts[1]);
        Assert.Equal(Governance.NotImplFact(At, () => ["fixture"]), facts[2]);
        Assert.Equal(Governance.KeyApiFact(At, () => (3, 1)), facts[3]);
        Assert.Equal(Governance.MixArchFact(At, () => (2, 1, false)), facts[4]);
        Assert.Equal(Governance.UntestedFact(At, () => ["fixture"]), facts[5]);
        Assert.Equal(Governance.HygieneFact(At, () => (3, false)), facts[7]);
        Assert.Equal(Governance.DocSingleFact(At, () => (4, 1)), facts[8]);
    }

    public static IEnumerable<object[]> ErrorCases()
    {
        foreach (string kind in new[] { "unauthorized", "security", "wmi-denied", "win32-denied", "com-denied", "hresult-denied" })
            yield return [kind, FactAvailability.InsufficientPrivilege];
        foreach (string kind in new[] { "ordinary", "io", "timeout", "cancel", "not-supported", "win32-other", "com-other",
            "wmi-other", "com-wmi-hresult", "denial-text", "wrapped-denial", "aggregate-denial" })
            yield return [kind, FactAvailability.ReadError];
    }

    internal static Exception FixtureException(string kind) => kind switch
    {
        "unauthorized" => new UnauthorizedAccessException(Private),
        "security" => new SecurityException(Private),
        "wmi-denied" => WmiException(ManagementStatus.AccessDenied),
        "win32-denied" => new Win32Exception(5, Private),
        "com-denied" => new COMException(Private, unchecked((int)0x80070005)),
        "hresult-denied" => new HresultDenied(),
        "ordinary" => new InvalidOperationException(Private),
        "io" => new IOException(Private),
        "timeout" => new TimeoutException(Private),
        "cancel" => new OperationCanceledException(Private),
        "not-supported" => new NotSupportedException(Private),
        "win32-other" => new Win32Exception(13, Private),
        "com-other" => new COMException(Private, unchecked((int)0x80004005)),
        "wmi-other" => WmiException(ManagementStatus.InvalidClass),
        "com-wmi-hresult" => new COMException(Private, unchecked((int)0x80041003)),
        "denial-text" => new InvalidOperationException("Access denied " + Private),
        "wrapped-denial" => new InvalidOperationException(Private, new UnauthorizedAccessException(Private)),
        "aggregate-denial" => new AggregateException(Private, new UnauthorizedAccessException(Private)),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static ManagementException WmiException(ManagementStatus status)
    {
        var constructor = typeof(ManagementException).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null, [typeof(ManagementStatus), typeof(string), typeof(ManagementBaseObject)], modifiers: null)
            ?? throw new InvalidOperationException("Managed exception fixture constructor unavailable");
        var error = (ManagementException)constructor.Invoke([status, Private, null]);
        Assert.Equal(status, error.ErrorCode);
        return error;
    }

    private sealed class HresultDenied : Exception
    {
        public HresultDenied() : base(Private) => HResult = unchecked((int)0x80070005);
    }
}

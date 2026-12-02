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

/// <summary>Managed caller-result fixtures only; no installer, roundtrip, package inventory or registry access.</summary>
public sealed class LifecycleResultTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
    private const string Private = "PRIVATE-LIFECYCLE-DO-NOT-PUBLISH";
    private static readonly string[] Keys =
        ["pl.upgrade", "pl.cfgmigrate", "pl.i18ninstaller", "se.credroam", "se.espbaseline"];

    // The common fixture shape is mapped to each unchanged public nullable tuple delegate.
    private static HardwareFact Read(bool cfg, Func<(bool Flag, int Count)?> provider)
        => cfg
            ? LifecycleSecurityFactsService.CfgMigrateFact(At, () => provider())
            : LifecycleSecurityFactsService.I18nFact(At, () =>
            {
                var result = provider();
                return result is null ? null : (result.Value.Count, result.Value.Flag);
            });

    private static void Common(HardwareFact fact, bool cfg)
    {
        Assert.Equal(cfg ? "pl.cfgmigrate" : "pl.i18ninstaller", fact.Key);
        Assert.Equal("產品平台", fact.Category);
        Assert.Equal(cfg ? "設定遷移測試" : "多語安裝器", fact.Name);
        Assert.Equal(cfg ? "" : "種", fact.Unit);
        Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.False(fact.Sensitive);
        Assert.Contains("呼叫端", fact.Source);
        Assert.Contains("結果提供者", fact.Source);
        Assert.DoesNotContain(Private, fact.Value + fact.Source + fact.UnavailableReason);
        Assert.DoesNotContain("原本帶了數字", fact.UnavailableReason ?? "");
    }

    private static void Unavailable(HardwareFact fact, bool cfg, FactAvailability availability)
    {
        Common(fact, cfg);
        Assert.Equal(availability, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Empty(fact.Value);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
    }

    private static void SnapshotRetained(params HardwareFact[] facts)
    {
        var snapshot = HardwareSnapshotService.Create("fixture-lifecycle", facts, includeSensitive: false);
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
        Assert.DoesNotContain(Private, document.RootElement.GetRawText());
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void MissingProvider_IsNotAnExecutedFailureOrInventedLanguageCount(bool cfg, bool explicitNull)
    {
        var fact = cfg
            ? (explicitNull ? LifecycleSecurityFactsService.CfgMigrateFact(At, probe: null)
                : LifecycleSecurityFactsService.CfgMigrateFact(At))
            : (explicitNull ? LifecycleSecurityFactsService.I18nFact(At, probe: null)
                : LifecycleSecurityFactsService.I18nFact(At));
        Unavailable(fact, cfg, FactAvailability.NotSupported);
        Assert.Contains("未接入", fact.Source);
        Assert.Contains("本次未執行", fact.UnavailableReason);
        Assert.DoesNotContain("schema v0", fact.Value);
        Assert.DoesNotContain("語言 1 種", fact.Value);
        SnapshotRetained(fact);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SuppliedNull_IsReadErrorAndIsInvokedOnlyOnce(bool cfg)
    {
        int calls = 0;
        var fact = Read(cfg, () => { calls++; return null; });
        Unavailable(fact, cfg, FactAvailability.ReadError);
        Assert.Contains("未回傳結果", fact.UnavailableReason);
        SnapshotRetained(fact);
        Assert.Equal(1, calls);
    }

    [Fact]
    public void NullableDelegateDefault_IsNullRatherThanARealZeroTuple()
    {
        int cfgCalls = 0, i18nCalls = 0;
        var cfg = LifecycleSecurityFactsService.CfgMigrateFact(At, () => { cfgCalls++; return default; });
        var i18n = LifecycleSecurityFactsService.I18nFact(At, () => { i18nCalls++; return default; });
        Unavailable(cfg, true, FactAvailability.ReadError);
        Unavailable(i18n, false, FactAvailability.ReadError);
        SnapshotRetained(cfg, i18n);
        Assert.Equal(1, cfgCalls);
        Assert.Equal(1, i18nCalls);
    }

    [Fact]
    public void ExplicitValueTupleDefault_PreservesBothFalseFlagsAndRealZero()
    {
        int cfgCalls = 0, i18nCalls = 0;
        var cfg = LifecycleSecurityFactsService.CfgMigrateFact(At,
            () => { cfgCalls++; return default((bool RoundTripOk, int SchemaVersion)); });
        var i18n = LifecycleSecurityFactsService.I18nFact(At,
            () => { i18nCalls++; return default((int Languages, bool InstallerReady)); });
        AssertValid(cfg, true, false, 0);
        AssertValid(i18n, false, false, 0);
        SnapshotRetained(cfg, i18n);
        Assert.Equal(1, cfgCalls);
        Assert.Equal(1, i18nCalls);
    }

    [Theory]
    [InlineData(true, false, 0)]
    [InlineData(true, true, 0)]
    [InlineData(true, false, 3)]
    [InlineData(true, true, 3)]
    [InlineData(true, false, int.MaxValue)]
    [InlineData(true, true, int.MaxValue)]
    [InlineData(false, false, 0)]
    [InlineData(false, true, 0)]
    [InlineData(false, false, 3)]
    [InlineData(false, true, 3)]
    [InlineData(false, false, int.MaxValue)]
    [InlineData(false, true, int.MaxValue)]
    public void ValidCallerResults_KeepZeroBothFlagsAndNonnegativeRange(bool cfg, bool flag, int count)
    {
        int calls = 0;
        var fact = Read(cfg, () => { calls++; return (flag, count); });
        AssertValid(fact, cfg, flag, count);
        SnapshotRetained(fact);
        Assert.Equal(1, calls);
    }

    private static void AssertValid(HardwareFact fact, bool cfg, bool flag, int count)
    {
        Common(fact, cfg);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal((double?)count, fact.NumericValue);
        Assert.Null(fact.UnavailableReason);
        Assert.Contains("提供者回報", fact.Value);
        Assert.Contains("未獨立", fact.Value);
        Assert.Contains("來源更新時間未驗證", fact.Value);
        Assert.Contains("本次投影時間", fact.Value);
        Assert.Contains("未驗證", fact.Source);
        if (cfg)
        {
            Assert.Contains($"schema v{count}", fact.Value);
            Assert.Contains(flag ? "往返=通過" : "往返=未通過", fact.Value);
            Assert.Contains("不修改任何設定檔", fact.Value);
        }
        else
        {
            Assert.Contains($"語言 {count} 種", fact.Value);
            Assert.Contains(flag ? "就緒=是" : "就緒=否", fact.Value);
            Assert.Contains("PL-001", fact.Value);
        }
    }

    [Theory]
    [InlineData(true, false, -1)]
    [InlineData(true, true, -1)]
    [InlineData(true, false, int.MinValue)]
    [InlineData(true, true, int.MinValue)]
    [InlineData(false, false, -1)]
    [InlineData(false, true, -1)]
    [InlineData(false, false, int.MinValue)]
    [InlineData(false, true, int.MinValue)]
    public void NegativeNumbers_AreRejectedByTheProducerBeforeSnapshot(bool cfg, bool flag, int count)
    {
        int calls = 0;
        var fact = Read(cfg, () => { calls++; return (flag, count); });
        Unavailable(fact, cfg, FactAvailability.ReadError);
        Assert.Contains(cfg ? "負 schema 版本" : "負語言數", fact.UnavailableReason);
        SnapshotRetained(fact);
        Assert.Equal(1, calls);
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
    public void DirectDenialOnly_IsClassifiedWithoutPublishingPrivateMessages(string kind, FactAvailability expected)
    {
        foreach (bool cfg in new[] { true, false })
        {
            Exception error = FixtureException(kind);
            int calls = 0;
            var fact = Read(cfg, () => { calls++; throw error; });
            Unavailable(fact, cfg, expected);
            Assert.Contains(error.GetType().Name, fact.UnavailableReason);
            Assert.Contains(expected == FactAvailability.InsufficientPrivilege ? "拒絕存取" : "讀取失敗", fact.UnavailableReason);
            SnapshotRetained(fact);
            Assert.Equal(1, calls);
        }
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("null")]
    [InlineData("false-zero")]
    [InlineData("true-positive")]
    [InlineData("negative")]
    [InlineData("denied")]
    [InlineData("wrapper")]
    public void Collect_UsesEachSuppliedResultOnceAndPreservesSiblingFactsAndOrder(string scenario)
    {
        var provider = Scenario(scenario);
        int cfgCalls = 0, i18nCalls = 0, upgradeCalls = 0, roamCalls = 0, espCalls = 0;
        LifecycleSecurityFactsService.CfgMigrateProbe? cfg = provider is null ? null
            : () => { cfgCalls++; return provider(); };
        LifecycleSecurityFactsService.I18nProbe? i18n = provider is null ? null : () =>
        {
            i18nCalls++;
            var result = provider();
            return result is null ? null : (result.Value.Count, result.Value.Flag);
        };
        var facts = LifecycleSecurityFactsService.Collect(At,
            upgrade: () => { upgradeCalls++; return (true, 2, 3); }, cfgMigrate: cfg, i18n: i18n,
            credRoam: () => { roamCalls++; return (true, false); },
            espBaseline: () => { espCalls++; return (10, 2); });
        Assert.Equal(Keys, facts.Select(f => f.Key));
        Assert.Equal(5, facts.Select(f => f.Key).Distinct(StringComparer.Ordinal).Count());
        Assert.All(facts, f => Assert.Equal(At, f.MeasuredAtUtc));
        Assert.Equal(provider is null ? 0 : 1, cfgCalls);
        Assert.Equal(provider is null ? 0 : 1, i18nCalls);
        Assert.Equal(1, upgradeCalls);
        Assert.Equal(1, roamCalls);
        Assert.Equal(1, espCalls);
        Assert.Equal(LifecycleSecurityFactsService.UpgradeFact(At, () => (true, 2, 3)), facts[0]);
        Assert.Equal(LifecycleSecurityFactsService.CredRoamFact(At, () => (true, false)), facts[3]);
        Assert.Equal(LifecycleSecurityFactsService.EspBaselineFact(At, () => (10, 2)), facts[4]);
        Assert.Equal(provider is null ? LifecycleSecurityFactsService.CfgMigrateFact(At)
            : Read(true, Scenario(scenario)!), facts[1]);
        Assert.Equal(provider is null ? LifecycleSecurityFactsService.I18nFact(At)
            : Read(false, Scenario(scenario)!), facts[2]);
        SnapshotRetained(facts.ToArray());
        Assert.Equal(provider is null ? 0 : 1, cfgCalls);
        Assert.Equal(provider is null ? 0 : 1, i18nCalls);
    }

    [Fact]
    public void Collect_OmittedResultProvidersAreNotSupportedWithManagedSiblingProbes()
    {
        var facts = LifecycleSecurityFactsService.Collect(At,
            upgrade: () => (false, 0, 0), credRoam: () => (false, false), espBaseline: () => (0, 0));
        Assert.Equal(Keys, facts.Select(f => f.Key));
        Unavailable(facts[1], true, FactAvailability.NotSupported);
        Unavailable(facts[2], false, FactAvailability.NotSupported);
        Assert.Equal(LifecycleSecurityFactsService.UpgradeFact(At, () => (false, 0, 0)), facts[0]);
        Assert.Equal(LifecycleSecurityFactsService.CredRoamFact(At, () => (false, false)), facts[3]);
        Assert.Equal(LifecycleSecurityFactsService.EspBaselineFact(At, () => (0, 0)), facts[4]);
        // The two assigned projections are strict-snapshot checked; sibling policy is unchanged.
        SnapshotRetained(facts[1], facts[2]);
    }

    private static Func<(bool Flag, int Count)?>? Scenario(string name) => name switch
    {
        "missing" => null,
        "null" => () => null,
        "false-zero" => () => (false, 0),
        "true-positive" => () => (true, 3),
        "negative" => () => (false, -1),
        "denied" => () => throw new UnauthorizedAccessException(Private),
        "wrapper" => () => throw new InvalidOperationException(Private, new UnauthorizedAccessException(Private)),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    private static Exception FixtureException(string kind) => kind switch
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

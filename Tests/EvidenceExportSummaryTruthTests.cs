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

/// <summary>Public summary fixtures; no PDF rendering, export, native collection, hash or signature verification.</summary>
public sealed class EvidenceExportSummaryTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 5, 0, 0, TimeSpan.Zero);
    private const string PrivateMarker = "private-evidence-summary-C:/fixture/11111111-2222-3333-4444-555555555555";
    private static readonly string[] Keys = ["ev.pdf", "ev.pack", "ev.diff", "ev.query.agg", "ev.watch",
        "ev.schedule", "ev.fleet", "ev.rulever", "ev.csv", "ev.dash"];
    private static readonly string[] Units = ["頁", "檔", "項", "子句", "秒", "", "台", "條", "列", "鍵"];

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
    public void MissingDelegateAndSuppliedNullableDefaultRemainDifferent(int kind)
    {
        foreach (bool explicitNull in new[] { false, true })
        {
            var missing = Missing(kind, explicitNull);
            AssertUnavailable(missing, FactAvailability.NotSupported);
            Assert.Equal(Keys[kind], missing.Key);
            Assert.Equal(Units[kind], missing.Unit);
            Assert.Contains("未接入", missing.UnavailableReason);
            Assert.Contains("本次未執行", missing.UnavailableReason);
        }
        int calls = 0;
        var suppliedNull = NullOrError(kind, () => calls++);
        Assert.Equal(1, calls);
        AssertUnavailable(suppliedNull, FactAvailability.ReadError);
        Assert.Equal(Units[kind], suppliedNull.Unit);
        Assert.Contains("未回傳結果", suppliedNull.UnavailableReason);
    }

    [Fact]
    public void EachNegativeScalarIsRejectedBeforeAnyEmptyOrSmallCollectionBranch()
    {
        HardwareFact[] invalid =
        [
            EvidenceExportFactsService.PdfFact(At, () => (false, -1)),
            EvidenceExportFactsService.PackFact(At, () => (-1, "")),
            EvidenceExportFactsService.DiffFact(At, () => (-1, 0, 0)),
            EvidenceExportFactsService.DiffFact(At, () => (0, -1, 0)),
            EvidenceExportFactsService.DiffFact(At, () => (0, 0, int.MinValue)),
            EvidenceExportFactsService.QueryAggFact(At, () => (-1, [])),
            EvidenceExportFactsService.WatchFact(At, () => (-1, 0)),
            EvidenceExportFactsService.WatchFact(At, () => (0, -1)),
            EvidenceExportFactsService.FleetFact(At, () => (-1, 0)),
            EvidenceExportFactsService.FleetFact(At, () => (1, -1)),
            EvidenceExportFactsService.RuleVerFact(At, () => ("1", -1)),
            EvidenceExportFactsService.CsvFact(At, () => (-1, 0)),
            EvidenceExportFactsService.CsvFact(At, () => (0, -1)),
            EvidenceExportFactsService.DashFact(At, () => (-1, false)),
        ];
        foreach (var fact in invalid)
        {
            AssertUnavailable(fact, FactAvailability.ReadError);
            Assert.Contains("負數", fact.UnavailableReason);
        }
    }

    [Fact]
    public void SuppliedZeroAndFalseKeepTheirScalarMeaning()
    {
        AssertPresent(EvidenceExportFactsService.PdfFact(At, () => (false, 0)), 0);
        var zeroDiff = EvidenceExportFactsService.DiffFact(At, () => (0, 0, 0));
        AssertPresent(zeroDiff, 0, FactTrustLevel.Derived);
        Assert.Contains("0 是值", zeroDiff.Value);
        AssertPresent(EvidenceExportFactsService.QueryAggFact(At, () => (0, [])), 0);
        AssertPresent(EvidenceExportFactsService.WatchFact(At, () => (1, 0)), 1);
        var schedule = EvidenceExportFactsService.ScheduleFact(At, () => (false, null!));
        AssertPresent(schedule, 0);
        Assert.Contains("經寫入閘門=否", schedule.Value);
        AssertPresent(EvidenceExportFactsService.FleetFact(At, () => (2, 0)), 2);
        AssertPresent(EvidenceExportFactsService.RuleVerFact(At, () => (null!, 0)), 0);
        AssertPresent(EvidenceExportFactsService.CsvFact(At, () => (0, 0)), 0);
        var dash = EvidenceExportFactsService.DashFact(At, () => (1, false));
        AssertPresent(dash, 1);
        Assert.Contains("全部可解析=否", dash.Value);
    }

    [Fact]
    public void ExistingReportedEmptyBoundariesStayNotApplicable()
    {
        HardwareFact[] empty =
        [
            EvidenceExportFactsService.PackFact(At, () => (0, null!)),
            EvidenceExportFactsService.WatchFact(At, () => (0, int.MaxValue)),
            EvidenceExportFactsService.FleetFact(At, () => (0, int.MaxValue)),
            EvidenceExportFactsService.FleetFact(At, () => (1, 0)),
            EvidenceExportFactsService.DashFact(At, () => (0, true)),
        ];
        foreach (var fact in empty) AssertUnavailable(fact, FactAvailability.NotApplicable);
        Assert.Contains("不建構空包", empty[0].UnavailableReason);
        Assert.Contains("預設不跑", empty[1].UnavailableReason);
        Assert.Contains("單機不假裝有機隊", empty[3].UnavailableReason);
        Assert.Contains("空儀表板不建構", empty[4].UnavailableReason);
    }

    [Theory]
    [InlineData(int.MaxValue, int.MaxValue, 2, 4294967296L)]
    [InlineData(int.MaxValue, int.MaxValue, int.MaxValue, 6442450941L)]
    public void DiffAddsNonnegativeIntCountsAsLongWithoutWrapping(int added, int removed, int changed, long expected)
    {
        var fact = EvidenceExportFactsService.DiffFact(At, () => (added, removed, changed));
        AssertPresent(fact, expected, FactTrustLevel.Derived);
        Assert.Contains("三個回報計數的加總", fact.Value);
        Assert.Contains("本次未載入或比較快照", fact.Value);
        Assert.DoesNotContain("0 是值", fact.Value);
        Assert.DoesNotContain("無差異", fact.Value);
    }

    [Fact]
    public void NullOpsIsAReadErrorAndDoesNotAbortCollect()
    {
        var facts = EvidenceExportFactsService.Collect(At, queryAgg: () => (0, null!));
        Assert.Equal(Keys, facts.Select(f => f.Key).ToArray());
        AssertUnavailable(facts[3], FactAvailability.ReadError);
        Assert.Contains("陣列不得為 null", facts[3].UnavailableReason);
        Assert.All(facts.Where(f => f.Key != Keys[3]), f => AssertUnavailable(f, FactAvailability.NotSupported));
        AssertPresent(EvidenceExportFactsService.QueryAggFact(At, () => (0, ["custom-op", "", null!])), 0);
    }

    [Fact]
    public void RepresentativeDirectDenialsAndWrappedOrOrdinaryErrorsRemainDistinctAndPrivate()
    {
        Exception[] denied =
        [
            new UnauthorizedAccessException(PrivateMarker), new SecurityException(PrivateMarker),
            ManagedWmi(ManagementStatus.AccessDenied), new Win32Exception(5, PrivateMarker),
            new COMException(PrivateMarker, unchecked((int)0x80070005)),
            new HresultFailure(unchecked((int)0x80070005)),
        ];
        Exception[] other =
        [
            new InvalidOperationException("Access is denied: " + PrivateMarker, denied[0]),
            new AggregateException(PrivateMarker, denied[1]), new OperationCanceledException(PrivateMarker),
            new NotSupportedException(PrivateMarker), new Win32Exception(13, PrivateMarker),
            new HresultFailure(unchecked((int)0x80004005)),
        ];
        for (int kind = 0; kind < Keys.Length; kind++)
        {
            foreach (var (error, expected) in new[]
            {
                (denied[kind % denied.Length], FactAvailability.InsufficientPrivilege),
                (other[kind % other.Length], FactAvailability.ReadError),
            })
            {
                int calls = 0;
                var fact = NullOrError(kind, () => calls++, error);
                Assert.Equal(1, calls);
                AssertUnavailable(fact, expected);
                Assert.Equal(Units[kind], fact.Unit);
                Assert.Contains(error.GetType().Name, fact.UnavailableReason);
                Assert.Contains(expected == FactAvailability.InsufficientPrivilege ? "拒絕存取" : "讀取失敗", fact.UnavailableReason);
            }
        }
    }

    [Fact]
    public void UpperValuesFreeTextAndIndependentCountsDoNotAcquireNewPolicies()
    {
        AssertPresent(EvidenceExportFactsService.PdfFact(At, () => (false, int.MaxValue)), int.MaxValue);
        AssertPresent(EvidenceExportFactsService.PackFact(At, () => (int.MaxValue, "arbitrary-hash")), int.MaxValue);
        AssertPresent(EvidenceExportFactsService.PackFact(At, () => (1, null!)), 1);
        AssertPresent(EvidenceExportFactsService.QueryAggFact(At, () => (int.MaxValue, ["unlisted-op"])), int.MaxValue);
        AssertPresent(EvidenceExportFactsService.WatchFact(At, () => (int.MaxValue, 0)), int.MaxValue);
        AssertPresent(EvidenceExportFactsService.ScheduleFact(At, () => (true, "")), 1);
        AssertPresent(EvidenceExportFactsService.FleetFact(At, () => (int.MaxValue, 0)), int.MaxValue);
        var rules = EvidenceExportFactsService.RuleVerFact(At, () => ("not-semver", int.MaxValue));
        AssertPresent(rules, int.MaxValue);
        Assert.Contains("not-semver", rules.Value);
        AssertPresent(EvidenceExportFactsService.CsvFact(At, () => (0, int.MaxValue)), 0);
        AssertPresent(EvidenceExportFactsService.DashFact(At, () => (int.MaxValue, false)), int.MaxValue);
    }

    [Fact]
    public void CollectPreservesTenOrderedKeysSingleCallsAndTheActualManagedLoader()
    {
        int[] calls = new int[10];
        var facts = EvidenceExportFactsService.Collect(At,
            pdf: () => { calls[0]++; return (false, 0); },
            pack: () => { calls[1]++; return (1, "abc"); },
            diff: () => { calls[2]++; return (1, 2, 3); },
            queryAgg: () => { calls[3]++; return (0, []); },
            watch: () => { calls[4]++; return (1, 0); },
            schedule: () => { calls[5]++; return (false, "daily"); },
            fleet: () => { calls[6]++; return (2, 0); },
            ruleVer: () => { calls[7]++; return ("", 0); },
            csv: () => { calls[8]++; return (0, 1); },
            dash: () => { calls[9]++; return (1, false); });
        Assert.Equal(Keys, facts.Select(f => f.Key).ToArray());
        Assert.Equal(Units, facts.Select(f => f.Unit).ToArray());
        Assert.All(calls, count => Assert.Equal(1, count));
        double[] expected = [0, 1, 6, 0, 1, 0, 2, 0, 0, 1];
        for (int i = 0; i < facts.Count; i++)
            AssertPresent(facts[i], expected[i], i == 2 ? FactTrustLevel.Derived : FactTrustLevel.Reported);

        var lab = new EvidenceLabService();
        lab.LoadEvidenceExport(); // The real managed loader supplies no probes; no exporter is invoked here.
        Assert.Equal(Keys, lab.EvidenceExportFacts.Select(f => f.Key).ToArray());
        foreach (var fact in lab.EvidenceExportFacts)
        {
            AssertUnavailable(fact, FactAvailability.NotSupported, checkTime: false);
            Assert.Equal(fact, Assert.Single(lab.AllFacts.Where(f => f.Key == fact.Key)));
        }
    }

    [Fact]
    public void RowsSnapshotAndInjectedOfflineCliKeepReportedDerivedAndUnavailableMetadata()
    {
        HardwareFact[] facts =
        [
            EvidenceExportFactsService.DiffFact(At, () => (int.MaxValue, int.MaxValue, 2)),
            EvidenceExportFactsService.PackFact(At),
            EvidenceExportFactsService.QueryAggFact(At, () => (0, null!)),
            EvidenceExportFactsService.WatchFact(At, () => (0, 0)),
            EvidenceExportFactsService.ScheduleFact(At, () => (false, "")),
        ];
        var snapshot = HardwareSnapshotService.Create("evidence-summary-candidate", facts, includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        using var json = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        foreach (var fact in facts)
        {
            var row = EvidenceFactRow.From(fact);
            Assert.Equal(fact.Value, row.Value);
            Assert.Equal(fact.Source, row.Source);
            Assert.Equal(fact.Availability, row.Availability);
            Assert.Equal(fact.UnavailableReason, row.UnavailableReason);
            var saved = Assert.Single(snapshot.Facts.Where(f => f.Key == fact.Key));
            Assert.Equal(fact.Value, saved.Value);
            Assert.Equal(fact.Source, saved.Source);
            Assert.Equal(fact.Trust, saved.Trust);
            Assert.Equal(fact.NumericValue, saved.NumericValue);
            Assert.Equal(fact.Unit, saved.Unit);
            Assert.Equal(fact.MeasuredAtUtc, saved.MeasuredAtUtc);
            Assert.Equal(fact.Availability, saved.Availability);
            Assert.Equal(fact.UnavailableReason, saved.UnavailableReason);
            var serialized = json.RootElement.GetProperty("facts").EnumerateArray().Single(f => f.GetProperty("key").GetString() == fact.Key);
            Assert.Equal(fact.Availability != FactAvailability.Present, serialized.TryGetProperty("availability", out _));

            bool present = fact.Availability == FactAvailability.Present;
            using var stdout = new StringWriter();
            using var stderr = new StringWriter();
            Assert.Equal(present ? CliService.ExitOk : CliService.ExitPartial,
                CliService.Run(["--json", "evidence", "--only", fact.Key], () => new[] { fact }, stdout, stderr));
            Assert.Equal("", stderr.ToString());
            using var output = JsonDocument.Parse(stdout.ToString());
            Assert.Equal(present, output.RootElement.GetProperty("allPresent").GetBoolean());
            var published = Assert.Single(output.RootElement.GetProperty("facts").EnumerateArray());
            Assert.Equal(fact.Source, published.GetProperty("source").GetString());
            Assert.Equal(fact.Availability.ToString(), published.GetProperty("availability").GetString());
            var numeric = published.GetProperty("numericValue");
            Assert.Equal(fact.NumericValue.HasValue ? JsonValueKind.Number : JsonValueKind.Null, numeric.ValueKind);
            if (fact.NumericValue.HasValue) Assert.Equal(fact.NumericValue.Value, numeric.GetDouble());
        }
    }

    private static void AssertPresent(HardwareFact fact, double numeric, FactTrustLevel trust = FactTrustLevel.Reported)
    {
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(trust, fact.Trust);
        Assert.Equal(numeric, fact.NumericValue);
        Assert.Null(fact.UnavailableReason);
        Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.Contains("提供者回報", fact.Value);
        if (trust == FactTrustLevel.Derived) Assert.Contains("本次未載入或比較快照", fact.Value);
        else Assert.Contains("本摘要", fact.Value);
        Assert.Contains("呼叫端", fact.Source);
        Assert.Contains("來源更新時間未驗證", fact.Source);
        Assert.Contains("MeasuredAtUtc", fact.Source);
        Assert.False(fact.Sensitive);
    }

    private static void AssertUnavailable(HardwareFact fact, FactAvailability expected, bool checkTime = true)
    {
        Assert.Equal(expected, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
        Assert.Contains("提供者", fact.Source);
        Assert.Contains("來源更新時間未驗證", fact.Source);
        Assert.DoesNotContain("本筆原本帶了數字", fact.UnavailableReason);
        Assert.DoesNotContain(PrivateMarker, fact.Value + fact.Source + fact.UnavailableReason);
        Assert.False(fact.Sensitive);
        if (checkTime) Assert.Equal(At, fact.MeasuredAtUtc);
    }

    private static HardwareFact Missing(int kind, bool explicitNull) => kind switch
    {
        0 => explicitNull ? EvidenceExportFactsService.PdfFact(At, probe: null) : EvidenceExportFactsService.PdfFact(At),
        1 => explicitNull ? EvidenceExportFactsService.PackFact(At, probe: null) : EvidenceExportFactsService.PackFact(At),
        2 => explicitNull ? EvidenceExportFactsService.DiffFact(At, probe: null) : EvidenceExportFactsService.DiffFact(At),
        3 => explicitNull ? EvidenceExportFactsService.QueryAggFact(At, probe: null) : EvidenceExportFactsService.QueryAggFact(At),
        4 => explicitNull ? EvidenceExportFactsService.WatchFact(At, probe: null) : EvidenceExportFactsService.WatchFact(At),
        5 => explicitNull ? EvidenceExportFactsService.ScheduleFact(At, probe: null) : EvidenceExportFactsService.ScheduleFact(At),
        6 => explicitNull ? EvidenceExportFactsService.FleetFact(At, probe: null) : EvidenceExportFactsService.FleetFact(At),
        7 => explicitNull ? EvidenceExportFactsService.RuleVerFact(At, probe: null) : EvidenceExportFactsService.RuleVerFact(At),
        8 => explicitNull ? EvidenceExportFactsService.CsvFact(At, probe: null) : EvidenceExportFactsService.CsvFact(At),
        9 => explicitNull ? EvidenceExportFactsService.DashFact(At, probe: null) : EvidenceExportFactsService.DashFact(At),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static HardwareFact NullOrError(int kind, Action called, Exception? error = null)
    {
        T? Read<T>() where T : struct
        {
            called();
            if (error is not null) throw error;
            return default; // Nullable default is absence, not an actual tuple containing zero/false fields.
        }
        return kind switch
        {
            0 => EvidenceExportFactsService.PdfFact(At, () => Read<(bool, int)>()),
            1 => EvidenceExportFactsService.PackFact(At, () => Read<(int, string)>()),
            2 => EvidenceExportFactsService.DiffFact(At, () => Read<(int, int, int)>()),
            3 => EvidenceExportFactsService.QueryAggFact(At, () => Read<(int, string[])>()),
            4 => EvidenceExportFactsService.WatchFact(At, () => Read<(int, int)>()),
            5 => EvidenceExportFactsService.ScheduleFact(At, () => Read<(bool, string)>()),
            6 => EvidenceExportFactsService.FleetFact(At, () => Read<(int, int)>()),
            7 => EvidenceExportFactsService.RuleVerFact(At, () => Read<(string, int)>()),
            8 => EvidenceExportFactsService.CsvFact(At, () => Read<(int, int)>()),
            9 => EvidenceExportFactsService.DashFact(At, () => Read<(int, bool)>()),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    private static ManagementException ManagedWmi(ManagementStatus status)
    {
        var constructor = typeof(ManagementException).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null, [typeof(ManagementStatus), typeof(string), typeof(ManagementBaseObject)], modifiers: null)
            ?? throw new InvalidOperationException("Managed exception fixture constructor unavailable");
        var error = (ManagementException)constructor.Invoke([status, PrivateMarker, null]);
        Assert.Equal(status, error.ErrorCode);
        return error;
    }

    private sealed class HresultFailure : Exception
    {
        public HresultFailure(int code) : base(PrivateMarker) => HResult = code;
    }
}

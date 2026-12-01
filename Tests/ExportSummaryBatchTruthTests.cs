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

/// <summary>Combined public-API summary fixtures; no native collection, file import or signature verification.</summary>
public sealed class ExportSummaryBatchTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 4, 0, 0, TimeSpan.Zero);
    private const string PrivateMarker = "private-export-summary-C:/fixture/11111111-2222-3333-4444-555555555555";
    private static readonly string[] Keys = ["ev.audit.timeline", "ev.migrate", "ev.namedquery", "ev.watermark", "ev.xinsig", "ev.import"];
    private static readonly string[] Units = ["筆", "", "個", "", "", "筆"];

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void MissingDelegateAndSuppliedNullableDefaultRemainDifferent(int kind)
    {
        foreach (bool explicitNull in new[] { false, true })
        {
            var missing = Missing(kind, explicitNull);
            AssertUnavailable(missing, FactAvailability.NotSupported);
            Assert.Equal(Keys[kind], missing.Key);
            Assert.Equal(Units[kind], missing.Unit);
            Assert.Contains("未接入", missing.UnavailableReason);
            Assert.Contains("本次未", missing.UnavailableReason);
        }

        int calls = 0;
        var suppliedNull = NullOrError(kind, () => calls++);
        Assert.Equal(1, calls);
        AssertUnavailable(suppliedNull, FactAvailability.ReadError);
        Assert.Equal(Units[kind], suppliedNull.Unit);
        Assert.Contains("未回傳結果", suppliedNull.UnavailableReason);
    }

    [Fact]
    public void DirectDenialsUseTypeOrCodeWhileWrappersAndOtherFailuresStayReadError()
    {
        Exception[] denied =
        [
            new UnauthorizedAccessException(PrivateMarker), new SecurityException(PrivateMarker),
            ManagedWmi(ManagementStatus.AccessDenied), new Win32Exception(5, PrivateMarker),
            new COMException(PrivateMarker, unchecked((int)0x80070005)), new HresultFailure(unchecked((int)0x80070005)),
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
                (denied[kind], FactAvailability.InsufficientPrivilege), (other[kind], FactAvailability.ReadError),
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
    public void SuppliedZeroAndFalseRetainExistingPoliciesWithoutCrossFieldGuesses()
    {
        HardwareFact[] notApplicable =
        [
            ExportUxFactsService.AuditTimelineFact(At, () => (0, false)),
            ExportUxFactsService.MigrateFact(At, () => (0, 0, false)),
            ExportUxFactsService.ImportFact(At, () => (0, 7)),
        ];
        foreach (var fact in notApplicable) AssertUnavailable(fact, FactAvailability.NotApplicable);
        Assert.Contains("不從缺來源推論", notApplicable[2].UnavailableReason);

        AssertPresent(ExportUxFactsService.NamedQueryFact(At, () => (0, false)), 0);
        AssertPresent(ExportUxFactsService.WatermarkFact(At, () => (false, "ignored setting")), 0);
        AssertPresent(ExportUxFactsService.XinSigFact(At, () => (false, true)), 0);
        AssertPresent(ExportUxFactsService.ImportFact(At, () => (1, 0)), 0);
    }

    [Fact]
    public void IndependentScalarBoundsRejectNegativesBeforeZeroBranchesAndKeepUpperValues()
    {
        HardwareFact[] invalid =
        [
            ExportUxFactsService.AuditTimelineFact(At, () => (-1, true)),
            ExportUxFactsService.MigrateFact(At, () => (-1, 0, false)),
            ExportUxFactsService.MigrateFact(At, () => (0, -1, false)),
            ExportUxFactsService.NamedQueryFact(At, () => (-1, false)),
            ExportUxFactsService.ImportFact(At, () => (-1, 0)),
            ExportUxFactsService.ImportFact(At, () => (0, -1)),
            ExportUxFactsService.ImportFact(At, () => (1, int.MinValue)),
        ];
        foreach (var fact in invalid)
        {
            AssertUnavailable(fact, FactAvailability.ReadError);
            Assert.Contains("負", fact.UnavailableReason);
        }

        AssertPresent(ExportUxFactsService.AuditTimelineFact(At, () => (int.MaxValue, false)), int.MaxValue);
        AssertPresent(ExportUxFactsService.MigrateFact(At, () => (0, 1, false)), 1);
        AssertPresent(ExportUxFactsService.MigrateFact(At, () => (8, 2, true)), 2);
        AssertPresent(ExportUxFactsService.MigrateFact(At, () => (2, 2, false)), 2);
        AssertPresent(ExportUxFactsService.NamedQueryFact(At, () => (int.MaxValue, false)), int.MaxValue);
        AssertPresent(ExportUxFactsService.WatermarkFact(At, () => (true, "")), 1);
        AssertPresent(ExportUxFactsService.WatermarkFact(At, () => (true, null!)), 1);
        AssertPresent(ExportUxFactsService.XinSigFact(At, () => (true, false)), 1);
        AssertPresent(ExportUxFactsService.ImportFact(At, () => (int.MaxValue, int.MaxValue)), int.MaxValue);
    }

    [Fact]
    public void CollectKeepsTenOrderedKeysAndDefaultManagedLoaderPublishesMissingSummaries()
    {
        int[] calls = new int[6];
        var facts = ExportUxFactsService.Collect(At, verify: () => (true, null),
            auditTimeline: () => { calls[0]++; return (3, false); },
            migrate: () => { calls[1]++; return (1, 2, false); },
            namedQuery: () => { calls[2]++; return (0, false); },
            watermark: () => { calls[3]++; return (false, ""); },
            i18n: () => (3, 82.5), xinSig: () => { calls[4]++; return (true, false); },
            import: () => { calls[5]++; return (1, 0); }, age: () => (12.5, false), crash: () => (0, true));
        string[] ordered = ["ev.verify", "ev.audit.timeline", "ev.migrate", "ev.namedquery", "ev.watermark",
            "ev.i18n", "ev.xinsig", "ev.import", "ux.age", "ux.crashreport"];
        Assert.Equal(ordered, facts.Select(f => f.Key).ToArray());
        Assert.All(calls, count => Assert.Equal(1, count));
        Assert.Equal(ExportUxFactsService.VerifyFact(At, () => (true, null)), facts[0]);
        Assert.Equal(ExportUxFactsService.I18nReportFact(At, () => (3, 82.5)), facts[5]);
        Assert.Equal(ExportUxFactsService.AgeFact(At, () => (12.5, false)), facts[8]);
        Assert.Equal(ExportUxFactsService.CrashReportFact(At, () => (0, true)), facts[9]);

        var lab = new EvidenceLabService();
        lab.LoadExportUx(); // The real managed method calls Collect without providers; it does not acquire these summaries.
        Assert.Equal(10, lab.ExportUxFacts.Count);
        foreach (string key in Keys)
        {
            var published = Assert.Single(lab.ExportUxFacts.Where(f => f.Key == key));
            AssertUnavailable(published, FactAvailability.NotSupported, checkTime: false);
            Assert.Equal(published, Assert.Single(lab.AllFacts.Where(f => f.Key == key)));
        }
    }

    [Fact]
    public void RowsSnapshotsAndOfflineCliPreserveReportedAndUnavailableMetadata()
    {
        HardwareFact[] facts =
        [
            ExportUxFactsService.AuditTimelineFact(At, () => (3, false)), ExportUxFactsService.MigrateFact(At),
            ExportUxFactsService.NamedQueryFact(At, () => (0, false)),
            ExportUxFactsService.WatermarkFact(At, () => null),
            ExportUxFactsService.XinSigFact(At, () => (true, false)), ExportUxFactsService.ImportFact(At, () => (0, 0)),
        ];
        var snapshot = HardwareSnapshotService.Create("export-summary-candidate", facts, includeSensitive: false);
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
            Assert.Equal(fact.Unit, saved.Unit);
            Assert.Equal(fact.NumericValue, saved.NumericValue);
            Assert.Equal(fact.MeasuredAtUtc, saved.MeasuredAtUtc);
            Assert.Equal(fact.Availability, saved.Availability);
            Assert.Equal(fact.UnavailableReason, saved.UnavailableReason);
            var serialized = json.RootElement.GetProperty("facts").EnumerateArray().Single(f => f.GetProperty("key").GetString() == fact.Key);
            Assert.Equal(fact.Availability != FactAvailability.Present, serialized.TryGetProperty("availability", out _));
        }
        foreach (var fact in facts.Take(2))
        {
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
            Assert.Equal(fact.NumericValue.HasValue ? JsonValueKind.Number : JsonValueKind.Null, published.GetProperty("numericValue").ValueKind);
        }
    }

    private static void AssertPresent(HardwareFact fact, double numeric)
    {
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal(numeric, fact.NumericValue);
        Assert.Null(fact.UnavailableReason);
        Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.Contains("提供者回報", fact.Value);
        Assert.Contains("未獨立驗證", fact.Value);
        Assert.Contains("MeasuredAtUtc", fact.Value);
        Assert.Contains("呼叫端", fact.Source);
        Assert.Contains("來源更新時間未驗證", fact.Source);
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
        0 => explicitNull ? ExportUxFactsService.AuditTimelineFact(At, probe: null) : ExportUxFactsService.AuditTimelineFact(At),
        1 => explicitNull ? ExportUxFactsService.MigrateFact(At, probe: null) : ExportUxFactsService.MigrateFact(At),
        2 => explicitNull ? ExportUxFactsService.NamedQueryFact(At, probe: null) : ExportUxFactsService.NamedQueryFact(At),
        3 => explicitNull ? ExportUxFactsService.WatermarkFact(At, probe: null) : ExportUxFactsService.WatermarkFact(At),
        4 => explicitNull ? ExportUxFactsService.XinSigFact(At, probe: null) : ExportUxFactsService.XinSigFact(At),
        5 => explicitNull ? ExportUxFactsService.ImportFact(At, probe: null) : ExportUxFactsService.ImportFact(At),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static HardwareFact NullOrError(int kind, Action called, Exception? error = null)
    {
        T? Read<T>() where T : struct
        {
            called();
            if (error is not null) throw error;
            return default; // Nullable default is no result, not a supplied tuple of zero/false values.
        }
        return kind switch
        {
            0 => ExportUxFactsService.AuditTimelineFact(At, () => Read<(int, bool)>()),
            1 => ExportUxFactsService.MigrateFact(At, () => Read<(int, int, bool)>()),
            2 => ExportUxFactsService.NamedQueryFact(At, () => Read<(int, bool)>()),
            3 => ExportUxFactsService.WatermarkFact(At, () => Read<(bool, string)>()),
            4 => ExportUxFactsService.XinSigFact(At, () => Read<(bool, bool)>()),
            5 => ExportUxFactsService.ImportFact(At, () => Read<(int, int)>()),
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

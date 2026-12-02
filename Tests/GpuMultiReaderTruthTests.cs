using System.Collections;
using System.ComponentModel;
using System.IO;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.Json;
using Xunit;

namespace XinSpect.Tests;

// Managed row fixtures use the same loop as the WMI iterator. Every Collect dependency is injected.
public sealed class GpuMultiReaderTruthTests
{
    private static readonly DateTimeOffset At = DateTimeOffset.UnixEpoch;
    private const string Private = "private-gx010-reader-marker";

    public static IEnumerable<object[]> CompleteInventories()
    {
        yield return [Array.Empty<string?>(), 0, false];
        yield return [new string?[] { @"PCI\VEN_10DE&DEV_0001" }, 1, false];
        yield return [new string?[] { @"PCI\VEN_10DE", @"pci\ven_10de" }, 2, false];
        yield return [new string?[] { @"PCI\VEN_10DE", @"PCI\VEN_1002" }, 2, true];
        yield return [new string?[] { null, "", @"ROOT\DISPLAY", "VEN_123" }, 4, false];
        yield return [new string?[] { null, @"PCI\VEN_10DE", @"ROOT\DISPLAY" }, 3, false];
        // Preserve the existing four-character heuristic, including non-hex text and first occurrence.
        yield return [new string?[] { "VEN_ZZZZ", "ven_zzzz" }, 2, false];
        yield return [new string?[] { "VEN_10DE&VEN_1002", "VEN_10DE" }, 2, false];
    }

    [Theory]
    [MemberData(nameof(CompleteInventories))]
    public void CompleteRows_保留真空集合_計數與原廠商啟發式(string?[] rows, int adapters, bool mixed)
    {
        int calls = 0;
        var fact = GpuDeepFactsService.MultiFact(At, () => GpuDeepFactsService.ReadMulti(() =>
        {
            calls++;
            return rows;
        }));
        Assert.Equal(1, calls);
        AssertPresent(fact, adapters, mixed);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(4, false)]
    [InlineData(4, true)]
    [InlineData(int.MaxValue, false)]
    public void PublicTuple_非負計數與MixedVendor照約保留且只呼叫一次(int adapters, bool mixed)
    {
        int calls = 0;
        var fact = GpuDeepFactsService.MultiFact(At, () => { calls++; return (adapters, mixed); });
        Assert.Equal(1, calls);
        AssertPresent(fact, adapters, mixed);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(-1, true)]
    [InlineData(int.MinValue, false)]
    public void PublicTuple_負計數在Fact與Collect均拒絕(int adapters, bool mixed)
    {
        foreach (bool throughCollect in new[] { false, true })
        {
            int calls = 0;
            var fact = OnPath(() => { calls++; return (adapters, mixed); }, throughCollect);
            Assert.Equal(1, calls);
            AssertUnavailable(fact, FactAvailability.ReadError);
            Assert.Contains("計數無效", fact.UnavailableReason);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NullableTuple_供應Null不是零且只呼叫一次(bool throughCollect)
    {
        int calls = 0;
        GpuDeepFactsService.MultiProbe probe = () =>
        {
            calls++;
            return default((int Adapters, bool MixedVendor)?);
        };
        var fact = OnPath(probe, throughCollect);
        Assert.Equal(1, calls);
        AssertUnavailable(fact, FactAvailability.ReadError);
        Assert.Contains("未取得結果", fact.UnavailableReason);
    }

    [Fact]
    public void NonNullableDefaultTuple_仍是真正零而非缺結果()
        => AssertPresent(GpuDeepFactsService.MultiFact(At, () => default((int, bool))), 0, false);

    public static IEnumerable<object[]> FailureCases()
    {
        foreach (string kind in new[]
        {
            "unauthorized", "security", "wmi-denied", "win32-denied",
            "com-denied", "com-wmi-denied", "hresult-denied", "hresult-wmi-denied",
        }) yield return [kind, FactAvailability.InsufficientPrivilege];
        foreach (string kind in new[]
        {
            "ordinary", "io", "cancel", "timeout", "not-supported", "win32-other",
            "com-other", "wmi-other", "wrapped-denial", "aggregate-denial", "message-only", "near-hresult",
        }) yield return [kind, FactAvailability.ReadError];
    }

    [Theory]
    [MemberData(nameof(FailureCases))]
    public void RowFactoryFailure_同一迴圈在Fact與有界Worker內保留直接分類且不洩漏(string kind, FactAvailability expected)
    {
        foreach (bool throughCollect in new[] { false, true })
        {
            int factoryCalls = 0, probeCalls = 0;
            var fact = OnPath(() =>
            {
                probeCalls++;
                return GpuDeepFactsService.ReadMulti(() =>
                {
                    factoryCalls++;
                    throw FixtureError(kind);
                });
            }, throughCollect);
            Assert.Equal(1, probeCalls);
            Assert.Equal(1, factoryCalls);
            AssertUnavailable(fact, expected);
            Assert.DoesNotContain("沒有回來", fact.UnavailableReason);
            Assert.Equal(expected == FactAvailability.InsufficientPrivilege
                ? "顯示轉接器列舉遭拒絕存取；未取得完整讀值"
                : "顯示轉接器列舉失敗；未取得完整讀值", fact.UnavailableReason);
        }
    }

    [Theory]
    [InlineData("get-enumerator", false)]
    [InlineData("get-enumerator", true)]
    [InlineData("move-first", false)]
    [InlineData("move-first", true)]
    [InlineData("move-middle", false)]
    [InlineData("move-middle", true)]
    [InlineData("current", false)]
    [InlineData("current", true)]
    [InlineData("dispose", false)]
    [InlineData("dispose", true)]
    public void EnumerationFailure_開始途中Current與Dispose均不發布部分盤點(string stage, bool throughCollect)
    {
        int calls = 0;
        var rows = new InstrumentedRows(stage);
        var fact = OnPath(() => GpuDeepFactsService.ReadMulti(() => { calls++; return rows; }), throughCollect);
        Assert.Equal(1, calls);
        Assert.Equal(1, rows.EnumerationCount);
        Assert.Equal(stage == "get-enumerator" ? 0 : 1, rows.DisposalCount);
        AssertUnavailable(fact, FactAvailability.ReadError);
        if (stage is "move-middle" or "current" or "dispose") Assert.True(rows.CurrentCount > 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PropertyLikeFailure_已Yield首列後的屬性讀取失敗傳到Fact並清理(bool throughCollect)
    {
        bool disposed = false;
        int reads = 0;
        IEnumerable<string?> Rows()
        {
            try
            {
                yield return @"PCI\VEN_10DE";
                var row = new PropertyFixture(() => { reads++; throw new IOException(Private); });
                yield return row.PnpDeviceId;
            }
            finally { disposed = true; }
        }
        var fact = OnPath(() => GpuDeepFactsService.ReadMulti(Rows), throughCollect);
        Assert.Equal(1, reads);
        Assert.True(disposed);
        AssertUnavailable(fact, FactAvailability.ReadError);
    }

    [Fact]
    public void SuccessfulEnumeration_正式共用迴圈只開一次列舉並清理一次()
    {
        int calls = 0;
        var rows = new InstrumentedRows("success");
        var fact = GpuDeepFactsService.MultiFact(At, () =>
            GpuDeepFactsService.ReadMulti(() => { calls++; return rows; }));
        Assert.Equal(1, calls);
        Assert.Equal(1, rows.EnumerationCount);
        Assert.Equal(3, rows.MoveCount);
        Assert.Equal(2, rows.CurrentCount);
        Assert.Equal(1, rows.DisposalCount);
        AssertPresent(fact, 2, false);
    }

    [Fact]
    public void Collect_十四鍵順序與其他十三Producer結果保留()
    {
        var facts = CollectWith(() => GpuDeepFactsService.ReadMulti(() => throw new IOException(Private)));
        string[] keys =
        [
            GpuDeepFactsService.NvStateKey, GpuDeepFactsService.NvFanKey, GpuDeepFactsService.NvPlKey,
            GpuDeepFactsService.NvEccKey, GpuDeepFactsService.AmdKey, GpuDeepFactsService.IntelKey,
            GpuDeepFactsService.VbiosKey, GpuDeepFactsService.VramHistKey, GpuDeepFactsService.DrvChainKey,
            GpuDeepFactsService.MultiKey, GpuDeepFactsService.VdispKey, GpuDeepFactsService.DepthKey,
            GpuDeepFactsService.RtKey, GpuDeepFactsService.GpuDrvHistKey,
        ];
        Assert.Equal(keys, facts.Select(f => f.Key).ToArray());
        Assert.Equal(14, facts.Select(f => f.Key).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(SiblingFacts(), facts.Where(f => f.Key != GpuDeepFactsService.MultiKey).ToArray());
        AssertUnavailable(facts[9], FactAvailability.ReadError);
    }

    [Fact]
    public void Collect_既有逾時回傳不採稍後讀值且只呼叫一次()
    {
        using var release = new ManualResetEventSlim(false);
        using var completed = new ManualResetEventSlim(false);
        IReadOnlyList<HardwareFact>? facts = null;
        int calls = 0;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            facts = CollectWith(() =>
            {
                Interlocked.Increment(ref calls);
                try { release.Wait(TimeSpan.FromSeconds(10)); return (99, true); }
                finally { completed.Set(); }
            }, budgetMs: 50);
            watch.Stop();
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), "Injected Collect exceeded its outer budget.");
            var fact = facts.Single(f => f.Key == GpuDeepFactsService.MultiKey);
            AssertUnavailable(fact, FactAvailability.ReadError);
            Assert.Contains("沒有回來", fact.UnavailableReason);
            Assert.Equal(SiblingFacts(), facts.Where(f => f.Key != GpuDeepFactsService.MultiKey).ToArray());
        }
        finally
        {
            release.Set();
            Assert.True(completed.Wait(TimeSpan.FromSeconds(5)), "Injected worker did not finish after release.");
        }
        Assert.Equal(1, calls);
        Assert.NotNull(facts);
        AssertUnavailable(facts.Single(f => f.Key == GpuDeepFactsService.MultiKey), FactAvailability.ReadError);
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("mixed")]
    [InlineData("factory")]
    [InlineData("partial")]
    [InlineData("null")]
    [InlineData("negative")]
    [InlineData("denied")]
    public void Collect到SnapshotJson_真零與失敗狀態數字照實保留(string scenario)
    {
        GpuDeepFactsService.MultiProbe probe = scenario switch
        {
            "empty" => () => GpuDeepFactsService.ReadMulti(() => Array.Empty<string?>()),
            "mixed" => () => GpuDeepFactsService.ReadMulti(() => new[] { "VEN_10DE", "VEN_1002" }),
            "factory" => () => GpuDeepFactsService.ReadMulti(() => throw new IOException(Private)),
            "partial" => () => GpuDeepFactsService.ReadMulti(() => new InstrumentedRows("move-middle")),
            "null" => () => null,
            "negative" => () => (-1, false),
            "denied" => () => GpuDeepFactsService.ReadMulti(() => throw new UnauthorizedAccessException(Private)),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };
        var fact = CollectWith(probe).Single(f => f.Key == GpuDeepFactsService.MultiKey);
        if (scenario == "empty") AssertPresent(fact, 0, false);
        else if (scenario == "mixed") AssertPresent(fact, 2, true);
        else AssertUnavailable(fact, scenario == "denied" ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError);
        var snapshot = HardwareSnapshotService.Create("gx010-candidate", new[] { fact }, includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        var saved = Assert.Single(snapshot.Facts);
        Assert.Equal(fact.Key, saved.Key);
        Assert.Equal(fact.Category, saved.Category);
        Assert.Equal(fact.Name, saved.Name);
        Assert.Equal(fact.Value, saved.Value);
        Assert.Equal(fact.Unit, saved.Unit);
        Assert.Equal(fact.Source, saved.Source);
        Assert.Equal(fact.Trust, saved.Trust);
        Assert.Equal(fact.Availability, saved.Availability);
        Assert.Equal(fact.NumericValue, saved.NumericValue);
        Assert.Equal(fact.UnavailableReason, saved.UnavailableReason);
        Assert.Equal(fact.MeasuredAtUtc, saved.MeasuredAtUtc);
        Assert.Equal(fact.Sensitive, saved.Sensitive);
        using var json = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        var row = Assert.Single(json.RootElement.GetProperty("facts").EnumerateArray());
        Assert.Equal(fact.Key, row.GetProperty("key").GetString());
        Assert.Equal(fact.Value, row.GetProperty("value").GetString());
        Assert.Equal(fact.Source, row.GetProperty("source").GetString());
        Assert.Equal(fact.Unit, row.GetProperty("unit").GetString());
        Assert.Equal(fact.Trust.ToString(), row.GetProperty("trust").GetString());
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
        Assert.DoesNotContain(Private, json.RootElement.GetRawText());
    }

    private static HardwareFact OnPath(GpuDeepFactsService.MultiProbe probe, bool throughCollect)
        => throughCollect ? CollectWith(probe).Single(f => f.Key == GpuDeepFactsService.MultiKey)
            : GpuDeepFactsService.MultiFact(At, probe);

    private static IReadOnlyList<HardwareFact> CollectWith(GpuDeepFactsService.MultiProbe probe, int budgetMs = 2000)
        => GpuDeepFactsService.Collect(At,
            nvState: () => (2, 3), nvFan: () => (40, 1800), nvPl: () => (250, 180), nvEcc: () => (false, 0),
            amd: () => (2, true), intel: () => (1, true), vbios: () => "injected-vbios", vramHist: () => [1, 2],
            drvChain: () => ("injected-driver", "injected-wddm", "injected-dx"), multi: probe, vdisp: () => (2, 0),
            depth: () => 8, rt: () => (true, false), gpuDrvHist: () => ["injected-history"], budgetMs: budgetMs);

    private static HardwareFact[] SiblingFacts() =>
    [
        GpuDeepFactsService.NvStateFact(At, () => (2, 3)), GpuDeepFactsService.NvFanFact(At, () => (40, 1800)),
        GpuDeepFactsService.NvPlFact(At, () => (250, 180)), GpuDeepFactsService.NvEccFact(At, () => (false, 0)),
        GpuDeepFactsService.AmdFact(At, () => (2, true)), GpuDeepFactsService.IntelFact(At, () => (1, true)),
        GpuDeepFactsService.VbiosFact(At, () => "injected-vbios"), GpuDeepFactsService.VramHistFact(At, () => [1, 2]),
        GpuDeepFactsService.DrvChainFact(At, () => ("injected-driver", "injected-wddm", "injected-dx")),
        GpuDeepFactsService.VdispFact(At, () => (2, 0)), GpuDeepFactsService.DepthFact(At, () => 8),
        GpuDeepFactsService.RtFact(At, () => (true, false)), GpuDeepFactsService.GpuDrvHistFact(At, () => ["injected-history"]),
    ];

    private static void AssertPresent(HardwareFact fact, int adapters, bool mixed)
    {
        AssertCommon(fact);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal((double)adapters, fact.NumericValue);
        Assert.Equal("個", fact.Unit);
        Assert.Equal("WMI（唯讀）", fact.Source);
        Assert.Null(fact.UnavailableReason);
        Assert.Contains($"顯示轉接器 {adapters} 個、混合廠商={(mixed ? "是" : "否")}。", fact.Value);
        Assert.Contains("只陳述轉接器數量", fact.Value);
        Assert.Contains("不推論目前是哪種模式", fact.Value);
    }

    private static void AssertUnavailable(HardwareFact fact, FactAvailability availability)
    {
        AssertCommon(fact);
        Assert.Equal(availability, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Empty(fact.Value);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
        Assert.DoesNotContain(Private, fact.UnavailableReason);
        Assert.DoesNotContain("本筆原本帶了數字", fact.UnavailableReason);
    }

    private static void AssertCommon(HardwareFact fact)
    {
        Assert.Equal(GpuDeepFactsService.MultiKey, fact.Key);
        Assert.Equal("GPU", fact.Category);
        Assert.Equal("多 GPU 模式", fact.Name);
        Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.False(fact.Sensitive);
        Assert.DoesNotContain(Private, fact.Source);
        Assert.DoesNotContain(Private, fact.Value);
    }

    private static Exception FixtureError(string kind) => kind switch
    {
        "unauthorized" => new UnauthorizedAccessException(Private),
        "security" => new SecurityException(Private),
        "wmi-denied" => ManagedWmiException(ManagementStatus.AccessDenied),
        "win32-denied" => new Win32Exception(5, Private),
        "com-denied" => new COMException(Private, unchecked((int)0x80070005)),
        "com-wmi-denied" => new COMException(Private, unchecked((int)0x80041003)),
        "hresult-denied" => new HresultFailure(0x80070005u),
        "hresult-wmi-denied" => new HresultFailure(0x80041003u),
        "io" => new IOException(Private),
        "cancel" => new OperationCanceledException(Private),
        "timeout" => new TimeoutException(Private),
        "not-supported" => new NotSupportedException(Private),
        "win32-other" => new Win32Exception(13, Private),
        "com-other" => new COMException(Private, unchecked((int)0x80004005)),
        "wmi-other" => ManagedWmiException(ManagementStatus.InvalidClass),
        "wrapped-denial" => new InvalidOperationException(Private, new UnauthorizedAccessException(Private)),
        "aggregate-denial" => new AggregateException(Private, new UnauthorizedAccessException(Private)),
        "message-only" => new IOException(Private + " Access denied 0x80070005 0x80041003"),
        "near-hresult" => new HresultFailure(0x80041004u),
        _ => new InvalidOperationException(Private),
    };

    private static ManagementException ManagedWmiException(ManagementStatus status)
    {
        var constructor = typeof(ManagementException).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null, [typeof(ManagementStatus), typeof(string), typeof(ManagementBaseObject)], modifiers: null)
            ?? throw new InvalidOperationException("Managed exception fixture constructor unavailable");
        var error = (ManagementException)constructor.Invoke([status, Private, null]);
        Assert.Equal(status, error.ErrorCode);
        return error;
    }

    private sealed class HresultFailure : Exception
    {
        public HresultFailure(uint hresult) : base(Private) => HResult = unchecked((int)hresult);
    }

    private sealed class PropertyFixture(Func<string?> read)
    {
        public string? PnpDeviceId => read();
    }

    private sealed class InstrumentedRows(string stage) : IEnumerable<string?>
    {
        public int EnumerationCount { get; private set; }
        public int MoveCount { get; private set; }
        public int CurrentCount { get; private set; }
        public int DisposalCount { get; private set; }

        public IEnumerator<string?> GetEnumerator()
        {
            EnumerationCount++;
            if (stage == "get-enumerator") throw new IOException(Private);
            return new Cursor(this, stage);
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        private sealed class Cursor(InstrumentedRows owner, string stage) : IEnumerator<string?>
        {
            private int _position = -1;
            public string? Current
            {
                get
                {
                    owner.CurrentCount++;
                    if (stage == "current" && _position == 1) throw new IOException(Private);
                    return _position == 0 ? @"PCI\VEN_10DE" : @"pci\ven_10de";
                }
            }
            object? IEnumerator.Current => Current;
            public bool MoveNext()
            {
                owner.MoveCount++;
                if ((stage == "move-first" && _position == -1) || (stage == "move-middle" && _position == 0))
                    throw new IOException(Private);
                return ++_position < 2;
            }
            public void Reset() => throw new NotSupportedException();
            public void Dispose()
            {
                owner.DisposalCount++;
                if (stage == "dispose") throw new IOException(Private);
            }
        }
    }
}

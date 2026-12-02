using System.ComponentModel;
using System.IO;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.Json;
using Xunit;

namespace XinSpect.Tests;

// Provider-only fixtures: do not change WPF, ThemeService, HistoryStore, or global settings.
public sealed class VisualizationProviderTruthTests
{
    private static readonly DateTimeOffset At = DateTimeOffset.UnixEpoch;
    private const string Private = "private-visualization-provider-marker";

    [Theory]
    [InlineData("radar")]
    [InlineData("zoom")]
    [InlineData("theme")]
    public void MissingDelegate_省略與明確Null均不造呈現狀態(string producer)
    {
        var omitted = Missing(producer, explicitNull: false);
        var explicitNull = Missing(producer, explicitNull: true);
        Assert.Equal(omitted, explicitNull);
        AssertUnavailable(omitted, producer, FactAvailability.NotSupported);
        Assert.Contains("未接入", omitted.Source);
        Assert.Contains("未接入", omitted.UnavailableReason);
        Assert.DoesNotContain("目前主題", omitted.Value);
        Assert.DoesNotContain("可縮放樣本 0", omitted.Value);
        Assert.DoesNotContain("能力軸", omitted.Value);
    }

    [Theory]
    [InlineData("radar")]
    [InlineData("zoom")]
    [InlineData("theme")]
    public void SuppliedNull_保留各自既約且不當缺Delegate(string producer)
    {
        int calls = 0;
        var fact = OneFact(producer, "null", () => calls++);
        Assert.Equal(1, calls);
        AssertUnavailable(fact, producer, producer == "radar" ? FactAvailability.NotApplicable : FactAvailability.ReadError);
        Assert.DoesNotContain("未接入", fact.Source);
        Assert.DoesNotContain("未接入", fact.UnavailableReason);
        Assert.Contains("未回傳", fact.UnavailableReason);
        if (producer == "radar") Assert.Contains("不畫空雷達圖", fact.UnavailableReason);
    }

    [Theory]
    [InlineData(9, 0)]
    [InlineData(9, 6)]
    [InlineData(1, 2)]
    [InlineData(int.MaxValue, int.MaxValue)]
    public void Radar_提供者有來源的零與獨立非負欄位保持(int axes, int withValues)
    {
        int calls = 0;
        var fact = VisualizationFactsService.RadarFact(At, () => { calls++; return (axes, withValues); });
        Assert.Equal(1, calls);
        AssertPresent(fact, "radar", withValues, "軸");
        Assert.Contains($"能力軸 {axes} 條、有值 {withValues} 條。", fact.Value);
        Assert.Contains("缺席不讀成不支援", fact.Value);
        Assert.Contains("不是評分", fact.Value);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 5)]
    public void Radar_零軸仍N_A且不新增跨欄政策(int axes, int withValues)
    {
        int calls = 0;
        var fact = VisualizationFactsService.RadarFact(At, () => { calls++; return (axes, withValues); });
        Assert.Equal(1, calls);
        AssertUnavailable(fact, "radar", FactAvailability.NotApplicable);
        Assert.Contains("不畫空雷達圖", fact.UnavailableReason);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(1, -1)]
    [InlineData(0, -1)]
    [InlineData(int.MinValue, int.MaxValue)]
    public void Radar_各計數為負即拒絕且不靠Snapshot修復(int axes, int withValues)
    {
        int calls = 0;
        var fact = VisualizationFactsService.RadarFact(At, () => { calls++; return (axes, withValues); });
        Assert.Equal(1, calls);
        AssertUnavailable(fact, "radar", FactAvailability.ReadError);
        Assert.Contains("負", fact.UnavailableReason);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(0, 0)]
    [InlineData(100, 2)]
    [InlineData(1, 5)]
    [InlineData(int.MaxValue, int.MaxValue)]
    public void Zoom_有來源的零樣本與視窗獨立非負保持(int samples, int minWindow)
    {
        int calls = 0;
        var fact = VisualizationFactsService.ZoomFact(At, () => { calls++; return (samples, minWindow); });
        Assert.Equal(1, calls);
        AssertPresent(fact, "zoom", samples, "點");
        Assert.Contains($"可縮放樣本 {samples} 點、最小視窗 {minWindow} 點。", fact.Value);
        Assert.Contains("檢視", fact.Value);
        Assert.Contains("放大不會增加樣本數", fact.Value);
    }

    [Theory]
    [InlineData(-1, 2)]
    [InlineData(0, -1)]
    [InlineData(-1, -1)]
    public void Zoom_只拒各自負計數(int samples, int minWindow)
    {
        int calls = 0;
        var fact = VisualizationFactsService.ZoomFact(At, () => { calls++; return (samples, minWindow); });
        Assert.Equal(1, calls);
        AssertUnavailable(fact, "zoom", FactAvailability.ReadError);
        Assert.Contains("負", fact.UnavailableReason);
    }

    [Theory]
    [InlineData("Dark", true)]
    [InlineData("Dark", false)]
    [InlineData("Default", false)]
    [InlineData("", true)]
    [InlineData("unknown", false)]
    public void Theme_呼叫端名稱及TrueFalse照約保留(string name, bool dark)
    {
        int calls = 0;
        var fact = VisualizationFactsService.ThemeFact(At, () => { calls++; return (name, dark); });
        Assert.Equal(1, calls);
        AssertPresent(fact, "theme", dark ? 1 : 0, "");
        Assert.Contains($"圖表主題「{name}」（{(dark ? "深色" : "淺色")}）。", fact.Value);
        Assert.Contains("描述字串", fact.Value);
        Assert.Contains("不落檔", fact.Value);
        Assert.Contains("不會改變任何事實值", fact.Value);
        Assert.DoesNotContain("目前主題", fact.Value);
    }

    public static IEnumerable<object[]> ErrorCases()
    {
        foreach (string kind in new[] { "unauthorized", "security", "wmi-denied", "win32-denied", "com-denied", "hresult-denied" })
            yield return [kind, FactAvailability.InsufficientPrivilege];
        foreach (string kind in new[]
        {
            "ordinary", "cancel", "not-supported", "wmi-other", "win32-other", "com-other",
            "com-wmi-code-only", "wrapped-denial", "aggregate-denial", "message-only", "near-hresult",
        }) yield return [kind, FactAvailability.ReadError];
    }

    [Theory]
    [MemberData(nameof(ErrorCases))]
    public void ProviderError_三方法只分直接拒權且理由固定不解析私密診斷(string kind, FactAvailability expected)
    {
        foreach (string producer in new[] { "radar", "zoom", "theme" })
        {
            int calls = 0;
            var fact = producer switch
            {
                "radar" => VisualizationFactsService.RadarFact(At, () => { calls++; throw FixtureError(kind); }),
                "zoom" => VisualizationFactsService.ZoomFact(At, () => { calls++; throw FixtureError(kind); }),
                _ => VisualizationFactsService.ThemeFact(At, () => { calls++; throw FixtureError(kind); }),
            };
            Assert.Equal(1, calls);
            AssertUnavailable(fact, producer, expected);
            Assert.Equal(ProviderLabel(producer) + (expected == FactAvailability.InsufficientPrivilege
                ? "拒絕存取；未取得可用結果" : "讀取失敗；未取得可用結果"), fact.UnavailableReason);
        }
    }

    [Fact]
    public void Collect_八鍵順序與其餘五Producer結果不變()
    {
        var facts = BoundCollect("all", "missing");
        string[] keys =
        [
            VisualizationFactsService.GanttKey, VisualizationFactsService.RadarKey, VisualizationFactsService.ZoomKey,
            VisualizationFactsService.MultiAxisKey, VisualizationFactsService.ThemeKey, VisualizationFactsService.SankeyKey,
            VisualizationFactsService.HeatmapKey, VisualizationFactsService.TreeKey,
        ];
        Assert.Equal(keys, facts.Select(f => f.Key).ToArray());
        Assert.Equal(8, facts.Select(f => f.Key).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(SiblingFacts(), facts.Where(f => f.Key is not (VisualizationFactsService.RadarKey
            or VisualizationFactsService.ZoomKey or VisualizationFactsService.ThemeKey)).ToArray());
        foreach (string producer in new[] { "radar", "zoom", "theme" })
            AssertUnavailable(facts.Single(f => f.Key == Key(producer)), producer, FactAvailability.NotSupported);
    }

    [Theory]
    [InlineData("radar")]
    [InlineData("zoom")]
    [InlineData("theme")]
    public void ControlledCollect到SnapshotJson_缺結果與有來源真零分帳(string producer)
    {
        foreach (string scenario in new[] { "missing", "null", "zero", "error", "denied" })
        {
            int calls = 0;
            var facts = BoundCollect(producer, scenario, () => calls++);
            Assert.Equal(scenario == "missing" ? 0 : 1, calls);
            Assert.Equal(8, facts.Count);
            Assert.Equal(SiblingFacts(), facts.Where(f => f.Key is not (VisualizationFactsService.RadarKey
                or VisualizationFactsService.ZoomKey or VisualizationFactsService.ThemeKey)).ToArray());
            var fact = facts.Single(f => f.Key == Key(producer));
            if (scenario == "zero") AssertPresent(fact, producer, 0, producer == "radar" ? "軸" : producer == "zoom" ? "點" : "");
            else AssertUnavailable(fact, producer, scenario switch
            {
                "missing" => FactAvailability.NotSupported,
                "null" when producer == "radar" => FactAvailability.NotApplicable,
                "denied" => FactAvailability.InsufficientPrivilege,
                _ => FactAvailability.ReadError,
            });
            AssertSnapshotRetained(fact);
        }
    }

    private static HardwareFact Missing(string producer, bool explicitNull) => producer switch
    {
        "radar" => explicitNull ? VisualizationFactsService.RadarFact(At, null) : VisualizationFactsService.RadarFact(At),
        "zoom" => explicitNull ? VisualizationFactsService.ZoomFact(At, null) : VisualizationFactsService.ZoomFact(At),
        _ => explicitNull ? VisualizationFactsService.ThemeFact(At, null) : VisualizationFactsService.ThemeFact(At),
    };

    private static HardwareFact OneFact(string producer, string scenario, Action called) => producer switch
    {
        "radar" => VisualizationFactsService.RadarFact(At, () => Reply(scenario, (9, 0), called)),
        "zoom" => VisualizationFactsService.ZoomFact(At, () => Reply(scenario, (0, 2), called)),
        _ => VisualizationFactsService.ThemeFact(At, () => Reply(scenario, ("X", false), called)),
    };

    private static T? Reply<T>(string scenario, T result, Action? called) where T : struct
    {
        called?.Invoke();
        return scenario switch
        {
            "null" => null,
            "error" => throw new IOException(Private),
            "denied" => throw new UnauthorizedAccessException(Private),
            _ => result,
        };
    }

    private static IReadOnlyList<HardwareFact> BoundCollect(string producer, string scenario, Action? called = null)
    {
        bool all = producer == "all";
        VisualizationFactsService.RadarProbe? radar = producer == "radar" || all
            ? scenario == "missing" ? null : () => Reply(scenario, (9, 0), called) : () => (9, 6);
        VisualizationFactsService.ZoomProbe? zoom = producer == "zoom" || all
            ? scenario == "missing" ? null : () => Reply(scenario, (0, 2), called) : () => (100, 2);
        VisualizationFactsService.ThemeProbe? theme = producer == "theme" || all
            ? scenario == "missing" ? null : () => Reply(scenario, ("X", false), called) : () => ("sentinel", true);
        return VisualizationFactsService.Collect(At, gantt: () => (5, 12000), radar: radar, zoom: zoom,
            multiAxis: () => (3, 4), theme: theme, sankey: () => (2, 1, 10),
            heatmap: () => (1, 2, 2), tree: () => (3, 2, 1));
    }

    private static HardwareFact[] SiblingFacts() =>
    [
        VisualizationFactsService.GanttFact(At, () => (5, 12000)),
        VisualizationFactsService.MultiAxisFact(At, () => (3, 4)),
        VisualizationFactsService.SankeyFact(At, () => (2, 1, 10)),
        VisualizationFactsService.HeatmapFact(At, () => (1, 2, 2)),
        VisualizationFactsService.TreeFact(At, () => (3, 2, 1)),
    ];

    private static void AssertPresent(HardwareFact fact, string producer, double numeric, string unit)
    {
        AssertCommon(fact, producer);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal(numeric, fact.NumericValue);
        Assert.Equal(unit, fact.Unit);
        Assert.Null(fact.UnavailableReason);
        Assert.Contains("提供者回報", fact.Value);
        Assert.Contains("未獨立", fact.Value);
        Assert.Contains("來源更新時間未驗證", fact.Value);
        Assert.Contains("本次投影時間", fact.Value);
    }

    private static void AssertUnavailable(HardwareFact fact, string producer, FactAvailability expected)
    {
        AssertCommon(fact, producer);
        Assert.Equal(expected, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Empty(fact.Value);
        Assert.Empty(fact.Unit);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
        Assert.DoesNotContain(Private, fact.UnavailableReason);
        Assert.DoesNotContain("本筆原本帶了數字", fact.UnavailableReason);
    }

    private static void AssertCommon(HardwareFact fact, string producer)
    {
        Assert.Equal(Key(producer), fact.Key);
        Assert.Equal("視覺化", fact.Category);
        Assert.Equal(producer == "radar" ? "能力雷達圖" : producer == "zoom" ? "歷史圖縮放" : "圖表主題匯出", fact.Name);
        Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.False(fact.Sensitive);
        Assert.Contains("呼叫端", fact.Source);
        Assert.Contains("提供者", fact.Source);
        Assert.DoesNotContain("CapabilityMatrixService", fact.Source);
        Assert.DoesNotContain(Private, fact.Source);
        Assert.DoesNotContain(Private, fact.Value);
    }

    private static string Key(string producer) => producer == "radar" ? VisualizationFactsService.RadarKey
        : producer == "zoom" ? VisualizationFactsService.ZoomKey : VisualizationFactsService.ThemeKey;
    private static string ProviderLabel(string producer) => producer == "radar" ? "雷達圖摘要提供者"
        : producer == "zoom" ? "歷史圖縮放摘要提供者" : "圖表主題摘要提供者";

    private static void AssertSnapshotRetained(HardwareFact fact)
    {
        var snapshot = HardwareSnapshotService.Create("visualization-provider-candidate", new[] { fact }, includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        var saved = Assert.Single(snapshot.Facts);
        Assert.Equal(fact.Key, saved.Key);
        Assert.Equal(fact.Category, saved.Category);
        Assert.Equal(fact.Name, saved.Name);
        Assert.Equal(fact.Value, saved.Value);
        Assert.Equal(fact.Unit, saved.Unit);
        Assert.Equal(fact.Source, saved.Source);
        Assert.Equal(fact.Trust, saved.Trust);
        Assert.Equal(fact.NumericValue, saved.NumericValue);
        Assert.Equal(fact.Availability, saved.Availability);
        Assert.Equal(fact.UnavailableReason, saved.UnavailableReason);
        Assert.Equal(fact.MeasuredAtUtc, saved.MeasuredAtUtc);
        Assert.Equal(fact.Sensitive, saved.Sensitive);
        using var json = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        var row = Assert.Single(json.RootElement.GetProperty("facts").EnumerateArray());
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
        Assert.DoesNotContain(Private, json.RootElement.GetRawText());
    }

    private static Exception FixtureError(string kind) => kind switch
    {
        "unauthorized" => new UnauthorizedAccessException(Private),
        "security" => new SecurityException(Private),
        "wmi-denied" => ManagedWmiException(ManagementStatus.AccessDenied),
        "win32-denied" => new Win32Exception(5, Private),
        "com-denied" => new COMException(Private, unchecked((int)0x80070005)),
        "hresult-denied" => new HresultFailure(0x80070005u),
        "cancel" => new OperationCanceledException(Private),
        "not-supported" => new NotSupportedException(Private),
        "wmi-other" => ManagedWmiException(ManagementStatus.InvalidClass),
        "win32-other" => new Win32Exception(13, Private),
        "com-other" => new COMException(Private, unchecked((int)0x80004005)),
        "com-wmi-code-only" => new COMException(Private, unchecked((int)0x80041003)),
        "wrapped-denial" => new InvalidOperationException(Private, new UnauthorizedAccessException(Private)),
        "aggregate-denial" => new AggregateException(Private, new UnauthorizedAccessException(Private)),
        "message-only" => new IOException(Private + " Access denied 0x80070005"),
        "near-hresult" => new HresultFailure(0x80070004u),
        _ => new IOException(Private),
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
}

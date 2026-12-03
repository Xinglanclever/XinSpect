using XinSpect;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Xunit;

namespace XinSpect.Tests;

/// <summary>
/// 即時走勢緩衝的誠實性測試：「沒讀到」不得被當成「量到 0」。
/// 這是沒有溫度感測器或無獨立顯示卡的機器最容易看到假數字的地方（畫面上一條貼底的 0 °C 曲線）。
/// </summary>
public class MetricHistoryTests
{
    private static MetricHistory New(int cap = 5) => new(cap, "°C", null, "0.#");

    // ── 沒讀到 ──────────────────────────────────────────────────────────────

    [Fact]
    public void FreshBuffer_HasNoData()
    {
        var h = New();
        Assert.False(h.HasData);
        Assert.Equal("—", h.CurrentText);
        Assert.Equal("—", h.MinText);
        Assert.Equal("—", h.AvgText);
        Assert.Equal("—", h.MaxText);
        Assert.All(h.SnapshotObservations(), Assert.Null);
    }

    [Fact]
    public void AllNullPushes_StillHaveNoData()
    {
        var h = New();
        for (int i = 0; i < 5; i++) h.Push(null);
        Assert.False(h.HasData);
        Assert.Equal("—", h.CurrentText);
        Assert.Equal("—", h.MaxText);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void NonNumericPushes_CountAsNotRead(double bad)
    {
        var h = New();
        h.Push(bad);
        Assert.False(h.HasData);
        Assert.Equal("—", h.CurrentText);
        Assert.Null(Assert.Single(h.SnapshotObservations()));
    }

    // ── 量到 0 ──────────────────────────────────────────────────────────────

    [Fact]
    public void RealZero_IsAMeasurement()
    {
        var h = New();
        h.Push(0);
        Assert.True(h.HasData);
        Assert.Equal("0 °C", h.CurrentText);
        Assert.Equal(0, h.Max);
        Assert.Equal(0, Assert.Single(h.SnapshotObservations()));
    }

    // ── 統計只算真實讀值 ────────────────────────────────────────────────────

    [Fact]
    public void Statistics_IgnoreMissingSamples()
    {
        var h = New();
        h.Push(60);
        h.Push(null);      // 這一拍讀取失敗
        h.Push(70);
        Assert.True(h.HasData);
        Assert.Equal(60, h.Min);    // 沒讀到的點不應把最小值拉到 0
        Assert.Equal(70, h.Max);
        Assert.Equal(65, h.Avg);    // 也不應稀釋平均
    }

    [Fact]
    public void CurrentText_ReportsTheLatestSampleOnly()
    {
        var h = New();
        h.Push(55);
        Assert.Equal("55 °C", h.CurrentText);
        h.Push(null);
        // 最新一拍沒讀到就說沒讀到；但先前量到的統計仍在
        Assert.Equal("—", h.CurrentText);
        Assert.Equal("55 °C", h.MaxText);
    }

    [Fact]
    public void Statistics_FollowTheRingBufferWindow()
    {
        var h = New(3);
        h.Push(10); h.Push(20); h.Push(30);
        Assert.Equal(10, h.Min);
        h.Push(40);                 // 10 被擠出視窗
        Assert.Equal(20, h.Min);
        Assert.Equal(40, h.Max);
        Assert.Equal(30, h.Avg);
    }

    [Fact]
    public void HasData_TurnsFalseAgainOnceRealSamplesLeaveTheWindow()
    {
        var h = New(2);
        h.Push(42);
        Assert.True(h.HasData);
        h.Push(null); h.Push(null);      // 真實讀值已被擠出
        Assert.False(h.HasData);
        Assert.Equal("—", h.MaxText);
    }

    // ── 快照 ────────────────────────────────────────────────────────────────

    [Fact]
    public void Snapshot_IsChronologicalAndFinite()
    {
        var h = New(4);
        h.Push(1); h.Push(null); h.Push(3);
        var s = h.Snapshot();
        Assert.Equal(3, s.Length);
        // 沒讀到的格子存 0（走勢圖的時間軸須等距，NaN 會讓幾何運算失效）
        Assert.Equal(new double[] { 1, 0, 3 }, s);
        Assert.Equal(new double?[] { 1, null, 3 }, h.SnapshotObservations());
        Assert.All(s, v => Assert.True(double.IsFinite(v)));
    }

    [Fact]
    public void Push_RaisesUpdated()
    {
        var h = New();
        int n = 0;
        h.Updated += () => n++;
        h.Push(1);
        h.Push(null);
        Assert.Equal(2, n);
    }

    [Fact]
    public void ObservationSnapshotKeepsWrappedValidityAndDoesNotExposeTheRing()
    {
        var h = New(4);
        Assert.Empty(h.SnapshotObservations());
        h.Push(1); h.Push(null); h.Push(3); h.Push(0); h.Push(5);
        var snapshot = h.SnapshotObservations();
        Assert.Equal(new double?[] { null, 3, 0, 5 }, snapshot);
        snapshot[0] = 100; snapshot[1] = null;
        Assert.Equal(new double?[] { null, 3, 0, 5 }, h.SnapshotObservations());
        h.Push(null);
        Assert.Equal(new double?[] { 3, 0, 5, null }, h.SnapshotObservations());
        Assert.Equal(new double[] { 3, 0, 5, 0 }, h.Snapshot());
    }

    [Fact]
    public void UpdatedSubscribersCanReadTheCompletedObservationWindow()
    {
        var h = New(2);
        var seen = new List<double?[]>();
        h.Updated += () => seen.Add(h.SnapshotObservations());
        h.Push(0); h.Push(null); h.Push(12);
        Assert.Equal(new double?[] { 0 }, seen[0]);
        Assert.Equal(new double?[] { 0, null }, seen[1]);
        Assert.Equal(new double?[] { null, 12 }, seen[2]);
        Assert.Equal(12, h.Avg); Assert.Equal("12 °C", h.CurrentText);
    }

    [Theory]
    [InlineData(double.MaxValue, double.MaxValue, double.MaxValue)]
    [InlineData(-double.MaxValue, -double.MaxValue, -double.MaxValue)]
    [InlineData(double.MaxValue, -double.MaxValue, 0)]
    [InlineData(-double.MaxValue, double.MaxValue, 0)]
    [InlineData(double.MaxValue, 0, double.MaxValue / 2)]
    [InlineData(0, -double.MaxValue, -double.MaxValue / 2)]
    [InlineData(1e308, 1e308, 1e308)]
    [InlineData(-1e308, -1e308, -1e308)]
    public void FiniteHistoryValuesCannotOverflowTheMean(double first, double second, double expected)
    {
        var history = New(3);
        history.Push(first); history.Push(null); history.Push(second);
        Assert.True(double.IsFinite(history.Avg));
        if (expected == 0) Assert.Equal(0, history.Avg);
        else Assert.InRange(Math.Abs(history.Avg / expected - 1), 0, 2e-15);
        Assert.Equal(Math.Min(first, second), history.Min); Assert.Equal(Math.Max(first, second), history.Max);
        Assert.DoesNotContain("Infinity", history.AvgText);
        Assert.DoesNotContain("NaN", history.AvgText);
    }

    [Fact]
    public void MeanRetainsASmallResidualBetweenOppositeExtremeValuesAndAcrossWrap()
    {
        var history = New(3);
        history.Push(double.MaxValue); history.Push(3); history.Push(-double.MaxValue);
        Assert.Equal(1, history.Avg, 10);
        history.Push(null); // the positive extreme is no longer in the window
        Assert.True(double.IsFinite(history.Avg));
        Assert.InRange(Math.Abs(history.Avg / (-double.MaxValue / 2) - 1), 0, 2e-15);
        history.Push(null); history.Push(null);
        Assert.False(history.HasData); Assert.Equal("—", history.AvgText);
        history.Push(0); Assert.Equal(0, history.Avg); Assert.Equal("0 °C", history.AvgText);
    }

    [Fact]
    public void PlotSnapshotTextAndObservationsRemainFrozenAcrossLaterPushes()
    {
        var history = New(2);
        var empty = history.CapturePlotSnapshot();
        Assert.Empty(empty.Values); Assert.Equal("—", empty.CurrentText);
        history.Push(0);
        var zero = history.CapturePlotSnapshot();
        history.Push(null);
        var missing = history.CapturePlotSnapshot();
        history.Push(12);
        var current = history.CapturePlotSnapshot();
        Assert.Equal(new double?[] { 0 }, zero.Values); Assert.Equal("0 °C", zero.CurrentText);
        Assert.Equal(new double?[] { 0, null }, missing.Values); Assert.Equal("—", missing.CurrentText);
        Assert.Equal(new double?[] { null, 12 }, current.Values); Assert.Equal("12 °C", current.CurrentText);
        current.Values[^1] = 99;
        Assert.Equal("12 °C", history.CapturePlotSnapshot().CurrentText);
        Assert.Equal(new double?[] { null, 12 }, history.CapturePlotSnapshot().Values);
    }

    [Fact]
    public async Task PlotSnapshotDoesNotMixTextAndSamplesDuringConcurrentPushes()
    {
        var history = new MetricHistory(8, "%");
        var writer = Task.Run(() =>
        {
            for (int i = 0; i < 5000; i++) history.Push(i % 2 == 0 ? null : i);
        });
        var reader = Task.Run(() =>
        {
            for (int i = 0; i < 5000; i++)
            {
                var snapshot = history.CapturePlotSnapshot();
                string expected = snapshot.Values.LastOrDefault() is double value
                    ? value.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " %" : "—";
                Assert.Equal(expected, snapshot.CurrentText);
                Assert.InRange(snapshot.Values.Length, 0, 8);
            }
        });
        await Task.WhenAll(writer, reader);
    }
}

/// <summary>Geometry/state checks on real graph controls, without pixels or a presentation desktop.</summary>
[Collection(WpfCollection.Name)]
public sealed class HistoryObservationUiTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingSlotsSplitLinesAndAreasWithoutMovingKnownSamples(bool scope) => OnSta(() =>
    {
        var graph = Create(scope, History(10, 20, null, 0, null, 60, 70, null));
        var parts = Parts(graph);
        var trace = Assert.IsType<PathGeometry>(parts.Trace.Data);
        Assert.Equal(2, trace.Figures.Count);
        double step = graph.ActualWidth / 7;
        for (int run = 0; run < 2; run++)
        {
            var figure = trace.Figures[run];
            Assert.False(figure.IsClosed); Assert.False(figure.IsFilled);
            Assert.Equal((run == 0 ? 0 : 5) * step, figure.StartPoint.X, 8);
            var end = Assert.Single(Assert.IsType<PolyLineSegment>(Assert.Single(figure.Segments)).Points);
            Assert.Equal((run == 0 ? 1 : 6) * step, end.X, 8);
        }
        var point = Assert.IsType<EllipseGeometry>(Assert.Single(Assert.IsType<GeometryGroup>(parts.Isolated.Data).Children));
        Assert.Equal(3 * step, point.Center.X, 8); // an isolated, real zero retains its own time slot
        Assert.Equal(Visibility.Visible, parts.Isolated.Visibility);
        Assert.Equal(Visibility.Collapsed, parts.Marker.Visibility); // latest slot is missing
        Assert.Equal("—", ((TextBlock)graph.FindName("ValueText")).Text);
        if (parts.Area is not null)
        {
            var area = Assert.IsType<PathGeometry>(parts.Area.Data);
            Assert.Equal(2, area.Figures.Count);
            for (int run = 0; run < 2; run++)
            {
                var figure = area.Figures[run]; Assert.True(figure.IsClosed);
                Assert.Equal((run == 0 ? 0 : 5) * step, figure.StartPoint.X, 8);
                Assert.Equal((run == 0 ? 1 : 6) * step, Assert.IsType<LineSegment>(figure.Segments[^1]).Point.X, 8);
            }
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GraphsRetainVisualObjectsWhileZeroMissingAndFirstObservationsChange(bool scope) => OnSta(() =>
    {
        var graph = Create(scope, History(0));
        var canvas = (Canvas)graph.FindName("Plot");
        var retained = canvas.Children.Cast<UIElement>().ToArray();
        void Check(double?[] values, string text, int points, bool latest)
        {
            SetHistory(graph, History(values));
            var parts = Parts(graph);
            Assert.Empty(Assert.IsType<PathGeometry>(parts.Trace.Data).Figures);
            Assert.Equal(points, Assert.IsType<GeometryGroup>(parts.Isolated.Data).Children.Count);
            Assert.Equal(latest ? Visibility.Visible : Visibility.Collapsed, parts.Marker.Visibility);
            Assert.Equal(text, ((TextBlock)graph.FindName("ValueText")).Text);
            Assert.Equal(retained, canvas.Children.Cast<UIElement>().ToArray());
            if (parts.Area is not null) Assert.Empty(Assert.IsType<PathGeometry>(parts.Area.Data).Figures);
        }
        Check([0], "0 %", 1, true);
        Check([null, null], "—", 0, false);
        Check([], "—", 0, false);
        Check([null, 70], "70 %", 1, true);
        var marker = Parts(graph).Marker;
        Assert.Equal(graph.ActualWidth - 3, Assert.IsType<TranslateTransform>(marker.RenderTransform).X, 8);
        SetHistory(graph, null);
        Assert.Equal(Visibility.Collapsed, Parts(graph).Marker.Visibility);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WrappedRingKeepsMissingSlotsAndEarlierZeroPointsDistinct(bool scope) => OnSta(() =>
    {
        var history = new MetricHistory(4);
        foreach (double? value in new double?[] { 1, 2, 3, 4, null, 0, null }) history.Push(value);
        var graph = Create(scope, history); var parts = Parts(graph);
        Assert.Equal(new double?[] { 4, null, 0, null }, history.SnapshotObservations());
        Assert.Empty(Assert.IsType<PathGeometry>(parts.Trace.Data).Figures);
        var points = Assert.IsType<GeometryGroup>(parts.Isolated.Data).Children.Cast<EllipseGeometry>().ToArray();
        Assert.Equal(2, points.Length);
        Assert.Equal(0, points[0].Center.X);
        Assert.Equal(graph.ActualWidth * 2 / 3, points[1].Center.X, 8);
        Assert.Equal(Visibility.Collapsed, parts.Marker.Visibility);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NonFiniteSamplesRemainGapsInActualGraphGeometry(bool scope) => OnSta(() =>
    {
        var graph = Create(scope, History(25, double.NaN, 50, double.PositiveInfinity, 0, double.NegativeInfinity));
        var parts = Parts(graph);
        Assert.Empty(Assert.IsType<PathGeometry>(parts.Trace.Data).Figures);
        var points = Assert.IsType<GeometryGroup>(parts.Isolated.Data).Children.Cast<EllipseGeometry>().ToArray();
        Assert.Equal(3, points.Length);
        Assert.Equal(new double[] { 0, graph.ActualWidth * 2 / 5, graph.ActualWidth * 4 / 5 }, points.Select(p => p.Center.X));
        Assert.All(points, p => Assert.True(double.IsFinite(p.Center.Y)));
        Assert.Equal(Visibility.Collapsed, parts.Marker.Visibility);
    });

    [Theory]
    [InlineData(false, double.NaN)]
    [InlineData(false, double.PositiveInfinity)]
    [InlineData(false, double.NegativeInfinity)]
    [InlineData(false, 0)]
    [InlineData(true, double.NaN)]
    [InlineData(true, double.PositiveInfinity)]
    [InlineData(true, double.NegativeInfinity)]
    [InlineData(true, 0)]
    public void AutoScalingKeepsFiniteGeometryAtExtremeFiniteValues(bool scope, double fixedMax) => OnSta(() =>
    {
        var history = new MetricHistory(4, "%", fixedMax);
        foreach (double? value in new double?[] { -double.MaxValue, null, double.MaxValue, 0 }) history.Push(value);
        var graph = Create(scope, history); var parts = Parts(graph);
        var trace = Assert.IsType<PathGeometry>(parts.Trace.Data);
        var figure = Assert.Single(trace.Figures);
        var points = Assert.IsType<PolyLineSegment>(Assert.Single(figure.Segments)).Points.Prepend(figure.StartPoint);
        Assert.All(points, p => Assert.True(double.IsFinite(p.X) && double.IsFinite(p.Y)));
        Assert.Single(Assert.IsType<GeometryGroup>(parts.Isolated.Data).Children);
        Assert.Equal(Visibility.Visible, parts.Marker.Visibility);
    });

    private static MetricHistory History(params double?[] samples)
    {
        var history = new MetricHistory(Math.Max(2, samples.Length));
        foreach (var sample in samples) history.Push(sample);
        return history;
    }

    private static UserControl Create(bool scope, MetricHistory history)
    {
        UserControl graph = scope ? new Oscilloscope { History = history } : new HistoryGraph { History = history };
        graph.Measure(new Size(300, 120)); graph.Arrange(new Rect(0, 0, 300, 120)); graph.UpdateLayout();
        Pump();
        return graph;
    }

    private static void SetHistory(UserControl graph, MetricHistory? history)
    {
        if (graph is HistoryGraph plot) plot.History = history;
        else ((Oscilloscope)graph).History = history;
        Pump();
    }

    private static (System.Windows.Shapes.Path Trace, System.Windows.Shapes.Path? Area, System.Windows.Shapes.Path Isolated, Ellipse Marker)
        Parts(UserControl graph)
    {
        var canvas = (Canvas)graph.FindName("Plot");
        var paths = canvas.Children.OfType<System.Windows.Shapes.Path>().ToArray();
        return (Assert.Single(paths, p => p.Stroke is not null),
            paths.SingleOrDefault(p => p.Fill is LinearGradientBrush),
            Assert.Single(paths, p => p.Data is GeometryGroup), Assert.Single(canvas.Children.OfType<Ellipse>()));
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    private static void OnSta(Action test)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { WpfEnv.Ensure(); test(); }
            catch (Exception ex) { error = ex; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "History geometry test exceeded 20 seconds.");
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }
}

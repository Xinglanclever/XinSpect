using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using Xunit;

namespace XinSpect.Tests;

[Collection(WpfCollection.Name)]
public class ThreadScaleChartEvidenceTests
{
    private static MemBandwidthMath.ThreadScalePoint Point(int threads, double gbps) => new(threads, gbps);

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(-1)]
    [InlineData(0)]
    public void InvalidMeasuredPointBreaksTheLineWithoutDiscardingItsValidNeighbours(double gbps) => OnSta(() =>
    {
        var drawing = Draw([Point(1, 10), Point(2, gbps), Point(4, 20)]);
        AssertFinite(drawing);
        var curve = Assert.Single(Flatten(drawing).OfType<GeometryDrawing>().Where(g => g.Geometry is StreamGeometry));
        var path = PathGeometry.CreateFromGeometry(curve.Geometry);
        Assert.Equal(2, path.Figures.Count);
        Assert.All(path.Figures, f => Assert.Empty(f.Segments));
        Assert.Equal(2, Flatten(drawing).OfType<GeometryDrawing>().Count(g => g.Geometry is EllipseGeometry));
    });

    [Theory]
    [InlineData(double.Epsilon)]
    [InlineData(double.MaxValue)]
    public void ExtremeFiniteValuesHaveFiniteGeometryAndRepresentableAxisLabels(double gbps) => OnSta(() =>
    {
        var drawing = Draw([Point(1, gbps), Point(2, gbps)]);
        AssertFinite(drawing);
        string text = Text(drawing);
        Assert.True(text.Contains("E+") || text.Contains("E-"), text);
        Assert.DoesNotContain("∞", text);
        Assert.DoesNotContain("NaN", text);
        Assert.DoesNotContain("非數值", text);
    });

    [Fact]
    public void ObservedPlateauLabelUsesThreadsRatherThanPhysicalCores() => OnSta(() =>
    {
        string text = Text(Draw([Point(1, 10), Point(2, 10.1)], saturation: 1));
        Assert.True(text.Contains("執行緒") || text.Contains("threads"), text);
        Assert.True(text.Contains("平台") || text.Contains("Plateau"), text);
        Assert.DoesNotContain("核飽和", text);
        Assert.DoesNotContain("cores", text);
    });

    [Fact]
    public void AnUnobservedReadLevelDoesNotReceiveAPlateauMarker() => OnSta(() =>
    {
        string text = Text(Draw([Point(1, 10), Point(2, 20)], saturation: 999));
        Assert.DoesNotContain("999", text);
    });

    [Fact]
    public void InsufficientValidPointsGiveAVisibleReason() => OnSta(() =>
    {
        var drawing = Draw([Point(1, 10), Point(2, double.NaN)]);
        string text = Text(drawing);
        Assert.True(text.Contains("有效量測點不足") || text.Contains("Insufficient valid measurement points"), text);
        Assert.DoesNotContain(Flatten(drawing).OfType<GeometryDrawing>(), g => g.Geometry is StreamGeometry);
    });

    [Fact]
    public void IsolatedValidPointsRemainVisibleWhenOtherSeriesSupplyTheAxis() => OnSta(() =>
    {
        var drawing = Draw([Point(1, 10)], copy: [Point(2, 20)]);
        AssertFinite(drawing);
        Assert.Equal(2, Flatten(drawing).OfType<GeometryDrawing>().Count(g => g.Geometry is EllipseGeometry));
    });

    [Fact]
    public void OrdinaryFinitePointsKeepTheirLineAndDots() => OnSta(() =>
    {
        var drawing = Draw([Point(1, 10), Point(2, 20)]);
        AssertFinite(drawing);
        var curve = Assert.Single(Flatten(drawing).OfType<GeometryDrawing>().Where(g => g.Geometry is StreamGeometry));
        var figure = Assert.Single(PathGeometry.CreateFromGeometry(curve.Geometry).Figures);
        Assert.Single(figure.Segments);
        Assert.Equal(2, Flatten(drawing).OfType<GeometryDrawing>().Count(g => g.Geometry is EllipseGeometry));
    });

    private static DrawingGroup Draw(MemBandwidthMath.ThreadScalePoint[] read, int saturation = 0, MemBandwidthMath.ThreadScalePoint[]? copy = null)
    {
        var chart = new ThreadScaleChart { ReadData = read, CopyData = copy ?? [], SaturationThread = saturation };
        chart.Measure(new Size(640, 260));
        chart.Arrange(new Rect(0, 0, 640, 260));
        var drawing = new DrawingGroup();
        using (var context = drawing.Open())
            typeof(ThreadScaleChart).GetMethod("OnRender", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(chart, [context]);
        return drawing;
    }

    private static IEnumerable<Drawing> Flatten(Drawing drawing)
    {
        if (drawing is DrawingGroup group)
            foreach (var child in group.Children)
                foreach (var descendant in Flatten(child)) yield return descendant;
        else yield return drawing;
    }

    private static string Text(Drawing drawing) => string.Concat(Flatten(drawing).OfType<GlyphRunDrawing>()
        .Select(g => g.GlyphRun.Characters is { } chars ? new string(chars.ToArray()) : ""));

    private static void AssertFinite(Drawing drawing)
    {
        foreach (var item in Flatten(drawing))
        {
            if (item.Bounds.IsEmpty) continue;
            Assert.True(double.IsFinite(item.Bounds.X) && double.IsFinite(item.Bounds.Y)
                && double.IsFinite(item.Bounds.Width) && double.IsFinite(item.Bounds.Height), item.Bounds.ToString());
        }
    }

    private static void OnSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { action(); } catch (Exception ex) { error = ex; } }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Retained drawing command check timed out.");
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }
}

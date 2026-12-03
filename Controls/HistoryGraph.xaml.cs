using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace XinSpect;

/// <summary>
/// 即時走勢圖（面積 + 折線），資料來源為 <see cref="MetricHistory"/>。
/// 視覺物件（格線 / 面積 / 折線 / 端點）僅建立一次，之後每次來源 Push 只更新幾何與座標，
/// 避免每秒重建整棵視覺樹造成的配置/佈局風暴（於多核心分頁尤為明顯）。
/// 未顯示（切到其他分頁）時完全略過重繪，重新顯示時再補畫最新快照。
/// </summary>
public partial class HistoryGraph : UserControl
{
    private MetricHistory? _hooked;

    // ── 保留的視覺物件（建立一次，之後就地更新）──
    private bool _built;
    private readonly Line[] _hGrid = new Line[3];
    private readonly Line[] _vGrid = new Line[5];
    private System.Windows.Shapes.Path _area = null!; // 全名限定：新 SDK 環境下 System.IO 也會進入此檔的可視範圍，裸 Path 會歧義
    private LinearGradientBrush _areaFill = null!;
    private System.Windows.Shapes.Path _line = null!;
    private System.Windows.Shapes.Path _isolated = null!;
    private SolidColorBrush _lineBrush = null!;
    private Ellipse _dot = null!;
    private SolidColorBrush _dotBrush = null!;
    private TranslateTransform _dotXf = null!;

    private double _lastW, _lastH;
    private Color _lastCol = Colors.Transparent;

    public HistoryGraph()
    {
        InitializeComponent();
        SizeChanged += (_, _) => Redraw();
        Loaded += (_, _) =>
        {
            ThemeService.Changed -= OnThemeChanged;   // 重複 Loaded（換分頁重掛）不重覆訂閱
            ThemeService.Changed += OnThemeChanged;
            Redraw();
        };
        Unloaded += (_, _) => ThemeService.Changed -= OnThemeChanged;
        // 切回本分頁（重新可見）時補畫最新快照；切走時 OnData 會自動略過
        IsVisibleChanged += (_, _) => { if (IsVisible) Redraw(); };
    }

    /// <summary>
    /// 換主題／換強調色時重畫。格線用的是資源筆刷會自己變色，但折線、端點與面積漸層是本地物件，
    /// 且藏在 <c>_lastCol</c> 這個「顏色沒變就不重算」的守衛後面，所以得先把守衛清掉再重畫。
    /// </summary>
    private void OnThemeChanged()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(OnThemeChanged); return; }
        _lastCol = Colors.Transparent;
        Redraw();
    }

    public static readonly DependencyProperty HistoryProperty =
        DependencyProperty.Register(nameof(History), typeof(MetricHistory), typeof(HistoryGraph),
            new PropertyMetadata(null, OnHistoryChanged));

    public static readonly DependencyProperty StrokeProperty =
        DependencyProperty.Register(nameof(Stroke), typeof(Brush), typeof(HistoryGraph),
            new PropertyMetadata(null, (d, _) => ((HistoryGraph)d).Redraw()));

    public static readonly DependencyProperty CaptionProperty =
        DependencyProperty.Register(nameof(Caption), typeof(string), typeof(HistoryGraph),
            new PropertyMetadata("", (d, e) => ((HistoryGraph)d).CaptionText.Text = (string)e.NewValue));

    public static readonly DependencyProperty ShowValueProperty =
        DependencyProperty.Register(nameof(ShowValue), typeof(bool), typeof(HistoryGraph),
            new PropertyMetadata(true, (d, _) => ((HistoryGraph)d).Redraw()));

    public MetricHistory? History { get => (MetricHistory?)GetValue(HistoryProperty); set => SetValue(HistoryProperty, value); }
    public Brush? Stroke { get => (Brush?)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public string Caption { get => (string)GetValue(CaptionProperty); set => SetValue(CaptionProperty, value); }
    public bool ShowValue { get => (bool)GetValue(ShowValueProperty); set => SetValue(ShowValueProperty, value); }

    private static void OnHistoryChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var g = (HistoryGraph)d;
        if (g._hooked is not null) g._hooked.Updated -= g.OnData;
        g._hooked = e.NewValue as MetricHistory;
        if (g._hooked is not null) g._hooked.Updated += g.OnData;
        g.Redraw();
    }

    private void OnData()
    {
        // 未顯示時完全略過（切到其他分頁的圖不需重畫）
        if (!IsVisible) return;
        // Updated 可能來自背景執行緒（實際多在 UI 執行緒），保險起見排入 Dispatcher
        if (Dispatcher.CheckAccess()) Redraw();
        else Dispatcher.BeginInvoke(OnData);
    }

    /// <summary>折線色：未指定 <see cref="Stroke"/> 時跟著目前強調色走。</summary>
    private Color StrokeColor()
    {
        if (Stroke is SolidColorBrush b) return b.Color;
        return VizPalette.AccentColor;
    }

    /// <summary>建立一次性的視覺物件並依 z 序加入畫布（格線 → 面積 → 折線 → 端點）。</summary>
    private void EnsureBuilt()
    {
        if (_built) return;

        // 共用資源筆刷（換主題時就地變色），淡化一律設在線本身而不是筆刷上——筆刷是全域共用的
        var gridBrush = VizPalette.Grid;
        for (int i = 0; i < _hGrid.Length; i++)
        {
            _hGrid[i] = new Line { Stroke = gridBrush, StrokeThickness = 1, Opacity = 0.5 };
            GridLines.Children.Add(_hGrid[i]);
        }
        for (int i = 0; i < _vGrid.Length; i++)
        {
            _vGrid[i] = new Line { Stroke = gridBrush, StrokeThickness = 1, Opacity = 0.5 };
            GridLines.Children.Add(_vGrid[i]);
        }

        _areaFill = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        _areaFill.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
        _areaFill.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
        _area = new System.Windows.Shapes.Path { Data = new PathGeometry(), Fill = _areaFill };
        Plot.Children.Add(_area);

        _lineBrush = new SolidColorBrush();
        _line = new System.Windows.Shapes.Path
        {
            Stroke = _lineBrush,
            StrokeThickness = 2,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeEndLineCap = PenLineCap.Round,
        };
        Plot.Children.Add(_line);
        _isolated = new System.Windows.Shapes.Path { Fill = _lineBrush };
        Plot.Children.Add(_isolated);

        _dotBrush = new SolidColorBrush();
        _dotXf = new TranslateTransform();
        _dot = new Ellipse { Width = 6, Height = 6, Fill = _dotBrush, RenderTransform = _dotXf };
        Plot.Children.Add(_dot);

        _built = true;
        _lastW = _lastH = 0;                  // 迫使下次重新定位格線
        _lastCol = Colors.Transparent;        // 迫使下次重新上色
    }

    private void Redraw()
    {
        if (Plot is null) return;
        EnsureBuilt();

        double w = ActualWidth, h = ActualHeight;
        bool tooSmall = w < 8 || h < 8;
        // 太小或未顯示：把資料層藏起來（避免殘影），但保留物件
        _area.Visibility = _line.Visibility = _isolated.Visibility = _dot.Visibility =
            tooSmall ? Visibility.Collapsed : Visibility.Visible;
        if (tooSmall) return;

        // 尺寸變動時才重新定位格線
        if (w != _lastW || h != _lastH)
        {
            for (int i = 0; i < _hGrid.Length; i++)
            {
                double y = h * (i + 1) / 4.0;
                var ln = _hGrid[i]; ln.X1 = 0; ln.X2 = w; ln.Y1 = y; ln.Y2 = y;
            }
            for (int i = 0; i < _vGrid.Length; i++)
            {
                double x = w * (i + 1) / 6.0;
                var ln = _vGrid[i]; ln.X1 = x; ln.X2 = x; ln.Y1 = 0; ln.Y2 = h;
            }
            _lastW = w; _lastH = h;
        }

        // 顏色變動時才重建筆刷/漸層色
        var col = StrokeColor();
        if (col != _lastCol)
        {
            _lineBrush.Color = col;
            _dotBrush.Color = col;
            _areaFill.GradientStops[0].Color = Color.FromArgb(0x66, col.R, col.G, col.B);
            _areaFill.GradientStops[1].Color = Color.FromArgb(0x08, col.R, col.G, col.B);
            _lastCol = col;
        }

        var snapshot = History?.CapturePlotSnapshot();
        ValueText.Text = ShowValue ? (snapshot?.CurrentText ?? "") : "";

        var data = snapshot?.Values;
        // 沒有任何真實讀值時（本機沒有這顆感測器）不畫線：否則會出現一條貼底的 0 值曲線，看起來像量測結果
        if (data is null || data.Length == 0 || !data.Any(v => v.HasValue))
        {
            _area.Data = new PathGeometry();
            _line.Data = new PathGeometry();
            _isolated.Data = new GeometryGroup();
            _area.Visibility = _line.Visibility = _isolated.Visibility = _dot.Visibility = Visibility.Collapsed;
            return;
        }

        double max = History!.FixedMax is double fixedMax && double.IsFinite(fixedMax) && fixedMax > 0 ? fixedMax : 0;
        if (max <= 0)
        {
            foreach (var value in data) if (value is double v && v > max) max = v;
            if (max <= double.MaxValue / 1.18) max *= 1.18;
        }
        if (max <= 0) max = 1;

        const double padTop = 22, padBottom = 4;
        double plotH = Math.Max(1, h - padTop - padBottom);
        double n = data.Length;

        double X(int i) => n == 1 ? w : w * i / (n - 1);
        double Y(double v) => padTop + plotH - Math.Clamp(v / max, 0, 1) * plotH;

        var paths = HistoryPlotGeometry.Build(data, X, Y, h);
        _line.Data = paths.Trace;
        _area.Data = paths.Area;
        _isolated.Data = paths.Isolated;
        _line.Visibility = paths.Trace.Figures.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _area.Visibility = paths.Area.Figures.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _isolated.Visibility = paths.Isolated.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _dot.Visibility = paths.Latest.HasValue ? Visibility.Visible : Visibility.Collapsed;
        if (paths.Latest is Point lastPt)
        {
            _dotXf.X = lastPt.X - 3;
            _dotXf.Y = lastPt.Y - 3;
        }
    }
}

/// <summary>Build bounded, separate figures for contiguous observations without interpolating missing slots.</summary>
internal static class HistoryPlotGeometry
{
    internal static (PathGeometry Trace, PathGeometry Area, GeometryGroup Isolated, Point? Latest) Build(
        IReadOnlyList<double?> data, Func<int, double> x, Func<double, double> y, double baseline)
    {
        var trace = new PathGeometry();
        var area = new PathGeometry();
        var isolated = new GeometryGroup();
        var run = new List<Point>();
        Point? latest = null;
        void FinishRun()
        {
            if (run.Count == 1) isolated.Children.Add(new EllipseGeometry(run[0], 1.5, 1.5));
            else if (run.Count > 1)
            {
                var line = new PathFigure { StartPoint = run[0], IsClosed = false, IsFilled = false };
                line.Segments.Add(new PolyLineSegment(run.Skip(1), true));
                trace.Figures.Add(line);
                var fill = new PathFigure { StartPoint = new Point(run[0].X, baseline), IsClosed = true };
                fill.Segments.Add(new PolyLineSegment(run, false));
                fill.Segments.Add(new LineSegment(new Point(run[^1].X, baseline), false));
                area.Figures.Add(fill);
            }
            run.Clear();
        }
        for (int i = 0; i < data.Count; i++)
        {
            if (data[i] is not double value || !double.IsFinite(value)) { FinishRun(); continue; }
            var point = new Point(x(i), y(value));
            if (!double.IsFinite(point.X) || !double.IsFinite(point.Y)) { FinishRun(); continue; }
            run.Add(point);
            if (i == data.Count - 1) latest = point;
        }
        FinishRun();
        return (trace, area, isolated, latest);
    }
}

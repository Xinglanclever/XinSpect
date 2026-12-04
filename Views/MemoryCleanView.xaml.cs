using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace XinSpect;

/// <summary>記憶體清單操作與具有效性、觀察時間限制的原生快照。</summary>
public partial class MemoryCleanView : UserControl
{
    private readonly MemoryService _svc;
    private readonly DispatcherTimer _timer;
    private MemStats _stats = new(0, 0, 0, 0, 0, 0, 0, 0, 0);
    private bool _busy;

    public MemoryCleanView() : this(new MemoryService()) { }

    internal MemoryCleanView(MemoryService service)
    {
        _svc = service;
        InitializeComponent();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += (_, _) => { if (!_busy) Refresh(); };
        Loaded += (_, _) => { Refresh(); _timer.Start(); };
        Unloaded += (_, _) => _timer.Stop();
        BarHost.SizeChanged += (_, _) => UpdateBar();
    }

    internal void Refresh()
    {
        _stats = _svc.ReadStats();
        UsedText.Text = _stats.PhysicalOk ? $"{_stats.TotalGB - _stats.AvailGB:0.00} GB" : "—";
        StandbyText.Text = _stats.MemoryListsOk ? $"{_stats.StandbyGB:0.00} GB" : "—";
        bool partition = MemoryDistribution.TryCreate(_stats, out var parts, out string reason);
        AvailText.Text = partition ? $"{parts.OtherAvailableGB:0.00} GB" : "—";
        TotalText.Text = _stats.PhysicalOk ? $"{_stats.TotalGB:0.00} GB" : "—";
        LoadText.Text = LanguageService.T(_stats.PhysicalOk
            ? $"負載 {_stats.LoadPercent}% ・ 總可用（含待命）{_stats.AvailGB:0.00} GB" : "實體記憶體不可讀");
        CommitText.Text = LanguageService.T(_stats.CommitOk
            ? $"認可 {_stats.CommitUsedGB:0.0} / {_stats.CommitLimitGB:0.0} GB" : "認可不可讀：" + _stats.CommitReason);
        DistributionReasonText.Text = LanguageService.T(partition
            ? "待命已包含在總可用內；不同 API 的瞬時快照僅供比例估算。"
            : "未繪製完整比例：" + reason);
        UpdateBar();
    }

    // Available already includes standby: Total-Available | Standby | Available-Standby.
    private void UpdateBar()
    {
        double w = BarHost.ActualWidth;
        UsedSeg.Width = StandbySeg.Width = FreeSeg.Width = 0;
        if (!double.IsFinite(w) || w <= 0 || !MemoryDistribution.TryCreate(_stats, out var parts, out _)) return;
        UsedSeg.Width = w * parts.UnavailableGB / _stats.TotalGB;
        StandbySeg.Width = w * parts.StandbyGB / _stats.TotalGB;
        FreeSeg.Width = Math.Max(0, w - UsedSeg.Width - StandbySeg.Width);
    }

    private async void RunOp(MemOp op)
    {
        if (_busy) return;
        _busy = true;
        ResultText.Text = LanguageService.T("整理中…");
        try
        {
            var report = await Task.Run(() => _svc.RunDetailed(op));
            ResultText.Text = LanguageService.T(report.Message);
        }
        catch (Exception ex)
        {
            ResultText.Text = LanguageService.T("整理結果讀取失敗：" + ex.Message);
        }
        finally
        {
            _busy = false;
            Refresh();
        }
    }

    private void Deep_Click(object sender, RoutedEventArgs e) => RunOp(MemOp.DeepClean);
    private void PurgeStandby_Click(object sender, RoutedEventArgs e) => RunOp(MemOp.PurgeStandby);
    private void EmptyWs_Click(object sender, RoutedEventArgs e) => RunOp(MemOp.EmptyWorkingSets);
    private void PurgeLow_Click(object sender, RoutedEventArgs e) => RunOp(MemOp.PurgeLowPriorityStandby);
    private void Flush_Click(object sender, RoutedEventArgs e) => RunOp(MemOp.FlushModified);
    private void Refresh_Click(object sender, RoutedEventArgs e) => Refresh();
}

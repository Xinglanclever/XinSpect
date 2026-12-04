using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Xunit;
using XinSpect;

namespace XinSpect.Tests;

/// <summary>記憶體真實面貌（認可）的換算與判定（純函式，不呼叫 GetPerformanceInfo）。</summary>
public class MemoryTruthMathTests
{
    [Fact]
    public void 頁數依實測頁面大小換算成GB()
    {
        // 4 KB 頁 × 262,144 頁 = 1 GiB
        var r = MemoryTruthMath.ToGigabytes(262_144, 262_144, 262_144, 262_144, 4096);
        Assert.Equal(1.0, r.CommitGb, 3);
        Assert.Equal(1.0, r.PhysicalGb, 3);
    }

    [Fact]
    public void 大頁面大小不寫死4KB()
    {
        // 同樣頁數、64 KB 頁 → 16 倍，證明沒有把 4 KB 寫死
        var r = MemoryTruthMath.ToGigabytes(262_144, 0, 0, 0, 65_536);
        Assert.Equal(16.0, r.CommitGb, 3);
    }

    [Fact]
    public void 頁面大小為零時拒絕而非成功全零()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MemoryTruthMath.ToGigabytes(262_144, 262_144, 262_144, 262_144, 0));
    }

    [Fact]
    public void 尖峰僅與目前實體相比不推定歷史分頁檔使用()
    {
        var (exceeded, verdict) = MemoryTruthMath.Judge(40.0, 32.0);
        Assert.True(exceeded);
        Assert.Equal("尖峰超過目前實體", verdict);
    }

    [Fact]
    public void 尖峰未超過實體判定為未超過()
    {
        var (exceeded, verdict) = MemoryTruthMath.Judge(20.0, 32.0);
        Assert.False(exceeded);
        Assert.Equal("未超過目前實體", verdict);
    }

    [Fact]
    public void 尖峰恰等於實體不算超過()
    {
        // 邊界：相等不構成「超過」，不得因浮點或 >= 誤判
        var (exceeded, _) = MemoryTruthMath.Judge(32.0, 32.0);
        Assert.False(exceeded);
    }
}

[Collection(WpfCollection.Name)]
public sealed class MemoryCleanPresentationTests
{
    [Fact]
    public void PageClearsStaleNumbersAndSegmentsOnNativeFailuresAndResize()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            Window? host = null;
            try
            {
                WpfEnv.Ensure();
                ThemeService.Initialize();
                using var motion = Motion.Suspend();
                var api = new MemoryNativeFake();
                var view = new MemoryCleanView(new MemoryService(new MemoryNativeReader(api)));
                view.SetResourceReference(Control.BackgroundProperty, "PagePlaneBrush");
                host = new Window
                {
                    Content = view, Width = 1152, Height = 780, Left = -4000, Top = -4000,
                    WindowStartupLocation = WindowStartupLocation.Manual, WindowStyle = WindowStyle.None,
                    ShowActivated = false, ShowInTaskbar = false,
                };
                host.Show();
                view.Refresh();
                Layout(view, 1152);
                var used = (Border)view.FindName("UsedSeg");
                var standby = (Border)view.FindName("StandbySeg");
                var free = (Border)view.FindName("FreeSeg");
                double width = ((Border)view.FindName("BarHost")).ActualWidth;
                Assert.True(width > 0);
                Assert.Equal(width * 20 / 32, used.Width, 5);
                Assert.Equal(width * 8 / 32, standby.Width, 5);
                Assert.Equal(width * 4 / 32, free.Width, 5);
                Assert.Equal("20.00 GB", Text(view, "UsedText"));
                Assert.Equal("4.00 GB", Text(view, "AvailText"));
                Assert.Contains("12.00 GB", Text(view, "LoadText"));
                Render(view, "valid");

                api.ListReturned = 0;
                view.Refresh();
                Layout(view, 960);
                Assert.Equal(0, used.Width + standby.Width + free.Width);
                Assert.Equal("—", Text(view, "StandbyText"));
                Assert.Equal("—", Text(view, "AvailText"));
                Assert.Contains("長度", Text(view, "DistributionReasonText"));
                Assert.Equal("20.00 GB", Text(view, "UsedText"));
                Render(view, "missing-list");

                api.PerformanceOk = false;
                view.Refresh();
                Layout(view, 800);
                Assert.Equal(0, used.Width + standby.Width + free.Width);
                Assert.Equal("—", Text(view, "UsedText"));
                Assert.Equal("—", Text(view, "TotalText"));
                Assert.Contains("不可讀", Text(view, "LoadText"));
                Assert.Contains("Win32", Text(view, "CommitText"));
                Render(view, "missing-performance");

                api.PerformanceOk = true;
                api.ListReturned = null;
                var list = api.Lists; list.PageCountByPriority[0] = 13 * 262_144; api.Lists = list;
                view.Refresh();
                Layout(view, 1152);
                Assert.Equal(0, used.Width + standby.Width + free.Width);
                Assert.Contains("不一致", Text(view, "DistributionReasonText"));
                Assert.DoesNotContain("NaN", Text(view, "DistributionReasonText"));
                Assert.Empty(api.Commands);
                Assert.Equal(0, api.PrivilegeCalls);
            }
            catch (Exception ex) { failure = ex; }
            finally { host?.Close(); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Memory page STA test timed out.");
        Assert.Null(failure);
    }

    private static string Text(FrameworkElement view, string name) => ((TextBlock)view.FindName(name)).Text;
    private static void Layout(FrameworkElement view, double width)
    {
        view.Measure(new Size(width, 780));
        view.Arrange(new Rect(0, 0, width, 780));
        view.UpdateLayout();
        view.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
    }
    private static void Render(FrameworkElement view, string name)
    {
        // Optional artifact output uses an explicit batch path; not an application state directory.
        string? folder = Environment.GetEnvironmentVariable("XINSPECT_MEMORY_UI_EVIDENCE");
        var image = new RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        image.Render(view);
        var pixels = new int[(int)view.ActualWidth * (int)view.ActualHeight];
        image.CopyPixels(pixels, (int)view.ActualWidth * 4, 0);
        Assert.True(pixels.Distinct().Take(16).Count() >= 16, "Rendered page is blank or lacks content.");
        if (string.IsNullOrWhiteSpace(folder)) return;
        Directory.CreateDirectory(folder);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image));
        using var output = File.Create(Path.Combine(folder, name + ".png"));
        png.Save(output);
    }
}

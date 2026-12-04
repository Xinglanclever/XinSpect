using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Numerics;

namespace XinSpect;

/// <summary>
/// 記憶體頻寬與負載延遲：STREAM 式的四種存取型態（讀取／複製／相加／三元運算）逐級加執行緒量到飽和，
/// 再做一次 MLC 式的<b>負載延遲</b>——一邊用其他核心把記憶體塞滿，一邊量單一存取要等多久。
/// </summary>
/// <remarks>
/// <para>
/// 為什麼要有這一頁：延遲曲線（<see cref="LatencyCurveService"/>）回答「一次存取多久」，
/// 這一頁回答「同時能搬多少」與「被搶的時候會慢多少」。前者看得出快取層級，
/// 後者描述本程式在所施負載下的結果，仍需其他證據才能定位實際工作的瓶頸。
/// </para>
/// <para>
/// 誠實界線：①這是用一般記憶體存取寫出來的測試，不是硬體效能計數器，量到的是<b>本程式達成的</b>頻寬，
/// 不是控制器的絕對上限；②WMI 模組清單沒有核實單位、有效通道數或資料寬度，不用它推算整機上限或診斷插槽；
/// ③全程只讀寫本程式自己配置的記憶體，不碰任何硬體暫存器。
/// </para>
/// </remarks>
public class MemBandwidthService : ObservableObject
{
    private readonly Func<MemStats> _readMemory;
    public MemBandwidthService() : this(() => new MemoryService().ReadStats()) { }
    internal MemBandwidthService(Func<MemStats> readMemory) => _readMemory = readMemory;
    private const long Mib = 1024 * 1024;
    private static double _sink;      // 防止 JIT 消除累加迴圈
    private static int _chaseSink;
    private CancellationTokenSource? _cts;

    private bool _running;
    public bool IsRunning { get => _running; private set { if (SetProperty(ref _running, value)) OnPropertyChanged(nameof(CanStart)); } }
    public bool CanStart => !_running;

    private double _progress;
    public double ProgressPercent { get => _progress; private set => SetProperty(ref _progress, value); }

    private string _status = "按「開始量測」逐級加執行緒量出頻寬飽和點，並在重壓下量一次延遲（時間隨核心數而異，進度見上方進度列）。";
    public string StatusLine { get => _status; private set => SetProperty(ref _status, value); }

    private string _peakNote = BuildPeakNote(0, 0);
    public string PeakNote { get => _peakNote; private set => SetProperty(ref _peakNote, value); }

    private string _verdict = "—";
    public string Verdict { get => _verdict; private set => SetProperty(ref _verdict, value); }

    private string _loadedVerdict = "—";
    public string LoadedVerdict { get => _loadedVerdict; private set => SetProperty(ref _loadedVerdict, value); }

    private string _saturationText = "—";
    /// <summary>飽和點判讀文字：以讀取頻寬為代表，說明幾核飽和。</summary>
    public string SaturationText { get => _saturationText; private set => SetProperty(ref _saturationText, value); }

    /// <summary>各存取型態在各執行緒數下的頻寬。</summary>
    public ObservableCollection<MemBandwidthRow> Rows { get; } = [];

    /// <summary>飽和曲線的原始數據，供圖表使用。</summary>
    public MemBandwidthMath.ThreadScaleAnalysis? ThreadScale { get; private set; }

    /// <summary>讀取型態的飽和曲線（供圖表綁定）。</summary>
    public ObservableCollection<MemBandwidthMath.ThreadScalePoint> ReadScale { get; } = [];
    /// <summary>複製型態的飽和曲線（供圖表綁定）。</summary>
    public ObservableCollection<MemBandwidthMath.ThreadScalePoint> CopyScale { get; } = [];
    /// <summary>相加型態的飽和曲線（供圖表綁定）。</summary>
    public ObservableCollection<MemBandwidthMath.ThreadScalePoint> AddScale { get; } = [];
    /// <summary>三元運算型態的飽和曲線（供圖表綁定）。</summary>
    public ObservableCollection<MemBandwidthMath.ThreadScalePoint> TriadScale { get; } = [];

    private int _saturationPoint;
    /// <summary>飽和點執行緒數（讀取頻寬曲線飽和時的執行緒數）。0 表示無法判定。</summary>
    public int SaturationPoint { get => _saturationPoint; private set => SetProperty(ref _saturationPoint, value); }

    /// <summary>負載延遲：施壓執行緒數 → 當時達成的頻寬與量到的延遲。</summary>
    public ObservableCollection<LoadedLatencyRow> LoadedRows { get; } = [];

    public void Start()
    {
        if (IsRunning) return;
        _ = RunAsync();
    }

    public virtual void Cancel() => _cts?.Cancel();

    public virtual async Task RunAsync()
    {
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        IsRunning = true;
        ProgressPercent = 0;
        Rows.Clear();
        LoadedRows.Clear();
        ReadScale.Clear(); CopyScale.Clear(); AddScale.Clear(); TriadScale.Clear();
        ThreadScale = null;
        SaturationPoint = 0;
        Verdict = "—";
        LoadedVerdict = "—";
        SaturationText = "—";

        try
        {
            _ = PlanBuffers(_readMemory()); // Reject missing data before unrelated WMI work.
            var (mtps, modules) = ReadModuleFacts();
            PeakNote = BuildPeakNote(mtps, modules);

            var progress = new Progress<(double Frac, string Text)>(t =>
            {
                ProgressPercent = t.Frac * 100;
                StatusLine = t.Text;
            });

            var result = await Task.Run(() => Measure((IProgress<(double, string)>)progress, ct), ct);

            foreach (var r in result.Bandwidth) Rows.Add(r);
            foreach (var r in result.Loaded) LoadedRows.Add(r);

            // 飽和曲線：從原始數據分組
            ReadScale.Clear(); CopyScale.Clear(); AddScale.Clear(); TriadScale.Clear();
            var readPoints = result.Raw.Where(r => r.Kernel == "讀取").Select(r => (r.Threads, r.Gbps)).ToList();
            var copyPoints = result.Raw.Where(r => r.Kernel == "複製").Select(r => (r.Threads, r.Gbps)).ToList();
            var addPoints = result.Raw.Where(r => r.Kernel == "相加").Select(r => (r.Threads, r.Gbps)).ToList();
            var triadPoints = result.Raw.Where(r => r.Kernel == "三元運算").Select(r => (r.Threads, r.Gbps)).ToList();
            var scale = MemBandwidthMath.BuildThreadScaleAnalysis(readPoints, copyPoints, addPoints, triadPoints);
            ThreadScale = scale;
            foreach (var p in scale.Read) ReadScale.Add(p);
            foreach (var p in scale.Copy) CopyScale.Add(p);
            foreach (var p in scale.Add) AddScale.Add(p);
            foreach (var p in scale.Triad) TriadScale.Add(p);
            SaturationText = scale.SaturationText;
            SaturationPoint = MemBandwidthMath.SaturationThreads(readPoints);

            var (text, _) = MemBandwidthMath.Judge(result.BestGbps, mtps, modules);
            Verdict = text;
            LoadedVerdict = MemBandwidthMath.SummarizeLoaded(result.Loaded);
            ProgressPercent = 100;
            StatusLine = $"完成 ・ 頻寬 {result.Bandwidth.Count} 組量測、負載延遲 {result.Loaded.Count} 個施壓等級"
                       + $"（工作集每組 {result.ArrayMib} MiB、追逐區 {result.ChaseMib} MiB）。";
        }
        catch (OperationCanceledException)
        {
            StatusLine = "量測已停止。";
        }
        catch (Exception ex)
        {
            StatusLine = "量測失敗：" + ex.Message;
        }
        finally
        {
            IsRunning = false;
            _cts?.Dispose();
            _cts = null;
        }
    }
    /// <summary>讀取同一份 WMI 模組清單的共同原始設定；不供理論上限或通道判斷。</summary>
    private static (int MtPerSecond, int Modules) ReadModuleFacts()
    {
        try
        {
            return SelectConfiguredModuleFacts(SystemInfoService.GetMemoryModules());
        }
        catch (Exception ex)
        {
            Diag.Swallow("記憶體模組速度查詢", ex, "不做理論上限對照，只給實測值");
            return (0, 0);
        }
    }

    /// <summary>清單一致的 WMI 原始設定欄位；不建立單位或通道證據，不以額定能力補值。</summary>
    internal static (int MtPerSecond, int Modules) SelectConfiguredModuleFacts(IReadOnlyList<MemoryModuleInfo> modules)
    {
        if (modules.Count == 0) return (0, 0);
        if (modules.Any(m => !double.IsFinite(m.CapacityGB) || m.CapacityGB <= 0)) return (0, modules.Count);
        var rates = modules.Select(m => m.ConfiguredSpeedMHz).Distinct().ToArray();
        return rates is [> 0] ? (rates[0], modules.Count) : (0, modules.Count);
    }

    /// <summary>與正式量測入口共用的原始設定回報及未核實比較基礎，不執行量測或查詢。</summary>
    internal static string BuildPeakNote(int mtPerSecond, int modules)
    {
        string inventory = mtPerSecond > 0 && modules > 0
            ? $"WMI ConfiguredClockSpeed 原始回報（Reported）：清單 {modules} 支模組、共同原始值 {mtPerSecond}。"
            : $"清單 {Math.Max(0, modules)} 支模組，未取得完整一致的 WMI 設定速率原始回報（ConfiguredClockSpeed／Reported）。";
        return inventory + "欄位單位、有效通道數與資料寬度尚未核實，不做理論上限與達成率對照；設定速率不是即時量測，來源更新時間未確認。";
    }

    private sealed record MeasureResult(List<MemBandwidthRow> Bandwidth, List<LoadedLatencyRow> Loaded,
                                        double BestGbps, long ArrayMib, long ChaseMib,
                                        IReadOnlyList<(string Kernel, int Threads, double Gbps)> Raw);


    /// <summary>四種存取型態 × 執行緒階梯，再加負載延遲；全程可取消。</summary>
    private MeasureResult Measure(IProgress<(double, string)> report, CancellationToken ct)
    {
        // 工作集要遠大於 L3，否則量到的是快取頻寬不是記憶體頻寬；同時不能吃乾可用記憶體
        var (arrayBytes, chaseBytes) = PlanBuffers(_readMemory()); // Re-sample immediately before allocation.

        int n = (int)(arrayBytes / sizeof(double));
        var a = new double[n];
        var b = new double[n];
        var c = new double[n];
        for (int i = 0; i < n; i++) { a[i] = 1.0; b[i] = 2.0; c[i] = 0.5; }

        int lp = Math.Max(1, Environment.ProcessorCount);
        var ladder = MemBandwidthMath.ThreadLadder(lp);
        var kernels = new (string Name, int Streams, Action<double[], double[], double[], int, int> Body)[]
        {
            ("讀取", 1, static (x, y, z, lo, hi) => Read(x, lo, hi)),
            ("複製", 2, static (x, y, z, lo, hi) => Copy(x, z, lo, hi)),
            ("相加", 3, static (x, y, z, lo, hi) => Add(x, y, z, lo, hi)),
            ("三元運算", 3, static (x, y, z, lo, hi) => Triad(x, y, z, lo, hi)),
        };

        int totalSteps = kernels.Length * ladder.Length + MemBandwidthMath.LoadLadder(lp).Length;
        int step = 0;
        var raw = new List<(string Kernel, int Threads, double Gbps)>();

        foreach (var k in kernels)
        {
            foreach (int t in ladder)
            {
                ct.ThrowIfCancellationRequested();
                double best = 0;
                for (int pass = 0; pass < 3; pass++)
                {
                    double sec = RunParallel(a, b, c, n, t, k.Body, ct);
                    best = Math.Max(best, MemBandwidthMath.Gbps((double)n * sizeof(double) * k.Streams, sec));
                }
                raw.Add((k.Name, t, best));
                report.Report((++step / (double)totalSteps,
                               $"{k.Name} ・ {t} 執行緒 … {MemBandwidthMath.FormatGbps(best)}"));
            }
        }

        double top = raw.Count > 0 ? raw.Max(r => r.Gbps) : 0;
        var rows = BuildMeasuredRows(raw);

        var loaded = MeasureLoadedLatency(a, chaseBytes, lp, report, step, totalSteps, ct);
        return new MeasureResult(rows, loaded, top, arrayBytes / Mib, chaseBytes / Mib, raw);
    }

    /// <summary>Present measured throughput and relative bars; this path has no verified theoretical denominator.</summary>
    internal static List<MemBandwidthRow> BuildMeasuredRows(IReadOnlyList<(string Kernel, int Threads, double Gbps)> raw)
    {
        double top = raw.Where(r => double.IsFinite(r.Gbps) && r.Gbps > 0).Select(r => r.Gbps).DefaultIfEmpty().Max();
        return raw.Select(r => new MemBandwidthRow(r.Kernel, r.Threads,
            double.IsFinite(r.Gbps) && r.Gbps > 0 ? r.Gbps : 0,
            top > 0 && double.IsFinite(r.Gbps) && r.Gbps > 0 ? Math.Clamp(r.Gbps / top, 0.02, 1) : 0,
            "—")).ToList();
    }
    internal static (long ArrayBytes, long ChaseBytes) PlanBuffers(MemStats stats)
    {
        if (!stats.TryAvailableBytes(out long avail, out string reason))
            throw new InvalidOperationException("無法讀取可用記憶體，未配置量測區：" + reason);
        long room = avail <= 1024 * Mib ? 0 : avail - 1024 * Mib;
        long budget = Math.Min(Math.Min((long)(avail * 0.35), room), 768 * Mib);
        if (budget < 256 * Mib) throw new InvalidOperationException("保留 1 GB 後的可用記憶體不足以配置頻寬量測區。");
        long chaseBytes = Math.Min(budget / 4, 128 * Mib) / 64 * 64;
        // Three stream arrays coexist with the chase array and its shuffle-order array.
        long arrayBytes = Math.Min(Math.Min(budget / 4, 192 * Mib), (budget - chaseBytes - chaseBytes / 16) / 3) / 64 * 64;
        return (arrayBytes, chaseBytes);
    }

    /// <summary>把 [0, n) 切成 threads 段（對齊向量寬度）同時跑一遍，回傳耗時（秒）。</summary>
    private static double RunParallel(double[] a, double[] b, double[] c, int n, int threads,
                                      Action<double[], double[], double[], int, int> body, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        int w = Vector<double>.Count;
        var tasks = new Task[threads];
        var sw = Stopwatch.StartNew();
        for (int t = 0; t < threads; t++)
        {
            var (lo, hi) = MemBandwidthMath.Slice(n, threads, t, w);
            tasks[t] = lo >= hi ? Task.CompletedTask : Task.Run(() => body(a, b, c, lo, hi), CancellationToken.None);
        }
        Task.WaitAll(tasks);
        sw.Stop();
        return sw.Elapsed.TotalSeconds;
    }

    // 四種存取型態。全部以 Vector<double> 走，單執行緒才有機會逼近通道上限；
    // 結果寫進 _sink 只為了讓 JIT 不能把整個迴圈當成無用程式碼刪掉。
    private static void Read(double[] x, int lo, int hi)
    {
        int w = Vector<double>.Count;
        var acc = Vector<double>.Zero;
        int i = lo;
        for (; i <= hi - w; i += w) acc += new Vector<double>(x, i);
        double s = Vector.Dot(acc, Vector<double>.One);
        for (; i < hi; i++) s += x[i];
        _sink = s;
    }

    private static void Copy(double[] x, double[] z, int lo, int hi)
    {
        int w = Vector<double>.Count;
        int i = lo;
        for (; i <= hi - w; i += w) new Vector<double>(x, i).CopyTo(z, i);
        for (; i < hi; i++) z[i] = x[i];
    }

    private static void Add(double[] x, double[] y, double[] z, int lo, int hi)
    {
        int w = Vector<double>.Count;
        int i = lo;
        for (; i <= hi - w; i += w) (new Vector<double>(x, i) + new Vector<double>(y, i)).CopyTo(z, i);
        for (; i < hi; i++) z[i] = x[i] + y[i];
    }

    private static void Triad(double[] x, double[] y, double[] z, int lo, int hi)
    {
        const double k = 3.0;
        var kv = new Vector<double>(k);
        int w = Vector<double>.Count;
        int i = lo;
        for (; i <= hi - w; i += w) (new Vector<double>(y, i) + new Vector<double>(z, i) * kv).CopyTo(x, i);
        for (; i < hi; i++) x[i] = y[i] + k * z[i];
    }
    /// <summary>
    /// 負載延遲：施壓執行緒在背景不斷讀取大陣列，同時在另一條執行緒上做指標追逐量延遲，
    /// 並記下同一個時間窗內施壓執行緒實際搬了多少位元組——延遲與達成頻寬是<b>同時</b>量的，才能配成一對。
    /// </summary>
    /// <remarks>
    /// 每條施壓執行緒只讀<b>自己那一段</b>（<see cref="MemBandwidthMath.Slice"/>），記帳也只記自己那一段。
    /// 早期版本讓每條都讀整個陣列卻各記一整份，於是第一條把快取行拉進 L3 之後其他都變成快取命中，
    /// 「達成頻寬」被算成 156 GB/s——比同一頁上方印出的理論上限 115 GB/s 還高，也是實測峰值的 2.6 倍。
    /// 那是記帳錯誤，不是這台機器真的搬得動那麼多。
    /// </remarks>
    private static List<LoadedLatencyRow> MeasureLoadedLatency(double[] load, long chaseBytes, int lp,
                                                              IProgress<(double, string)> report,
                                                              int stepBase, int totalSteps, CancellationToken ct)
    {
        var chase = BuildChase(chaseBytes);
        var ladder = MemBandwidthMath.LoadLadder(lp);
        var points = new List<(int Loaders, double Gbps, double Ns)>();
        int vw = Vector<double>.Count;

        for (int i = 0; i < ladder.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            int loaders = ladder[i];
            var moved = new long[1];
            using var stop = new CancellationTokenSource();
            var tasks = new Task[loaders];
            for (int t = 0; t < loaders; t++)
            {
                var token = stop.Token;
                var (lo, hi) = MemBandwidthMath.Slice(load.Length, loaders, t, vw);
                long myBytes = (long)(hi - lo) * sizeof(double);
                tasks[t] = lo >= hi ? Task.CompletedTask : Task.Run(() =>
                {
                    while (!token.IsCancellationRequested)
                    {
                        Read(load, lo, hi);
                        Interlocked.Add(ref moved[0], myBytes);
                    }
                }, CancellationToken.None);
            }

            try
            {
                // 讓施壓執行緒先跑起來再開始計時，否則前幾十毫秒的空窗會把達成頻寬算低
                if (loaders > 0) Thread.Sleep(120);
                Interlocked.Exchange(ref moved[0], 0);
                var sw = Stopwatch.StartNew();
                double ns = ChaseLatencyNs(chase);
                sw.Stop();
                long bytes = Interlocked.Read(ref moved[0]);
                points.Add((loaders, MemBandwidthMath.Gbps(bytes, sw.Elapsed.TotalSeconds), ns));
            }
            finally
            {
                stop.Cancel();
                try { Task.WaitAll(tasks); } catch { /* 施壓執行緒只會因為取消而結束 */ }
            }

            report.Report(((stepBase + i + 1) / (double)totalSteps,
                           $"負載延遲 ・ {(loaders == 0 ? "無負載" : loaders + " 執行緒施壓")} … {points[^1].Ns:0.0} ns"));
        }

        double worst = points.Count > 0 ? points.Max(p => p.Ns) : 0;
        return points.Select(p => new LoadedLatencyRow(p.Loaders, p.Gbps, p.Ns,
                                                       worst > 0 ? Math.Clamp(p.Ns / worst, 0.02, 1) : 0))
                     .ToList();
    }
    /// <summary>
    /// 建一條涵蓋整個工作集的亂序指標環（每 64 位元組一站，洗牌後串成單一循環），
    /// 硬體預取器猜不到下一站，量到的才是真正的存取延遲。
    /// </summary>
    private static int[] BuildChase(long bytes)
    {
        const int stride = 16;                    // 64 位元組快取行 ÷ 4 位元組 int
        // 上限 128 MiB（呼叫端已夾好），所以 slots × stride 不會溢位
        int slots = (int)Math.Clamp(bytes / (stride * sizeof(int)), 2, 8 * 1024 * 1024);
        var arr = new int[slots * stride];

        var order = new int[slots];
        for (int i = 0; i < slots; i++) order[i] = i;
        var rng = new Random(0x5EED_1234);
        for (int i = slots - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (order[i], order[j]) = (order[j], order[i]);
        }
        for (int i = 0; i < slots; i++)
            arr[order[i] * stride] = order[(i + 1) % slots] * stride;
        return arr;
    }

    /// <summary>在指標環上追逐固定站數，回傳平均每站延遲（ns）。先暖機把分頁表與 TLB 帶起來。</summary>
    private static double ChaseLatencyNs(int[] chase)
    {
        int index = 0;
        Chase(chase, 200_000, ref index);          // 暖機
        const long hops = 600_000;
        var sw = Stopwatch.StartNew();
        Chase(chase, hops, ref index);
        sw.Stop();
        return sw.Elapsed.TotalMilliseconds * 1e6 / hops;
    }

    private static void Chase(int[] arr, long hops, ref int index)
    {
        for (long i = 0; i < hops; i++) index = arr[index];
        _chaseSink = index;
    }
}

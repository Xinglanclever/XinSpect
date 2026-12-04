using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Collections.Specialized;
using System.IO;
using System.Text.Json;

namespace XinSpect;

/// <summary>風扇曲線上的一個控制點（溫度 → 輸出百分比）。</summary>
public sealed class FanCurvePoint : ObservableObject
{
    private double _temp = FanCurve.TempMin;
    /// <summary>觸發溫度（°C），夾在 <see cref="FanCurve.TempMin"/>–<see cref="FanCurve.TempMax"/>。</summary>
    public double TempC
    {
        get => _temp;
        set
        {
            if (!double.IsFinite(value)) return;
            if (SetProperty(ref _temp, Math.Clamp(Math.Round(value), FanCurve.TempMin, FanCurve.TempMax)))
                OnPropertyChanged(nameof(Label));
        }
    }

    private double _pct;
    /// <summary>該溫度下的風扇輸出（%）。</summary>
    public double Percent
    {
        get => _pct;
        set
        {
            if (!double.IsFinite(value)) return;
            if (SetProperty(ref _pct, Math.Clamp(Math.Round(value), 0, 100)))
                OnPropertyChanged(nameof(Label));
        }
    }

    public string Label => $"{_temp:0} °C → {_pct:0} %";

    public FanCurvePoint() { }
    public FanCurvePoint(double tempC, double percent)
    {
        if (!double.IsFinite(tempC)) throw new ArgumentOutOfRangeException(nameof(tempC));
        if (!double.IsFinite(percent)) throw new ArgumentOutOfRangeException(nameof(percent));
        TempC = tempC; Percent = percent;
    }
}

/// <summary>曲線的溫度來源。</summary>
public enum FanCurveSource
{
    /// <summary>處理器封裝溫度。</summary>
    Cpu,
    /// <summary>主要顯示卡溫度。</summary>
    Gpu,
    /// <summary>兩者取較高（機殼風扇最實用）。</summary>
    Hotter,
}

/// <summary>
/// 一顆風扇的轉速曲線：溫度來源、控制點與遲滯。點與點之間線性內插，
/// 兩端則維持端點值（低於首點取首點、高於末點取末點）。
/// </summary>
public sealed class FanCurve : ObservableObject
{
    /// <summary>曲線橫軸下限（°C）。</summary>
    public const double TempMin = 20;
    /// <summary>曲線橫軸上限（°C）。</summary>
    public const double TempMax = 100;

    /// <summary>對應風扇的穩定識別（位置 + 名稱），落地時作為鍵。</summary>
    public string Key { get; init; } = "";
    /// <summary>顯示名稱（取自感測器）。</summary>
    public string Name { get; init; } = "";

    private bool _on;
    /// <summary>啟用後由曲線接管此風扇；停用則交還主機板自動控制。</summary>
    public bool Enabled
    {
        get => _on;
        set { if (SetProperty(ref _on, value)) OnPropertyChanged(nameof(StateText)); }
    }

    private FanCurveSource _src = FanCurveSource.Hotter;
    /// <summary>溫度來源。</summary>
    public FanCurveSource Source
    {
        get => _src;
        set
        {
            if (value is not (FanCurveSource.Cpu or FanCurveSource.Gpu or FanCurveSource.Hotter)) return;
            if (SetProperty(ref _src, value))
            {
                OnPropertyChanged(nameof(SourceIndex));
                OnPropertyChanged(nameof(SourceText));
            }
        }
    }

    /// <summary>供下拉選單繫結的來源索引。</summary>
    public int SourceIndex
    {
        get => (int)_src;
        set { if (value >= 0 && value <= 2) Source = (FanCurveSource)value; }
    }

    /// <summary>下拉選單的來源名稱（靜態，需以 x:Static 繫結）。</summary>
    public static string[] SourceNames { get; } = ["處理器溫度", "顯示卡溫度", "兩者取較高"];

    public string SourceText => SourceNames[(int)_src];
    public string StateText => _on ? "曲線控制中" : "未啟用";

    /// <summary>對應的實體風扇（由服務指派；供 UI 直接顯示轉速與手動滑桿）。</summary>
    public FanControlRow? Fan { get; internal set; }

    private double _liveTemp = double.NaN;
    /// <summary>目前來源溫度（每拍由服務寫入）；<c>NaN</c> 表示暫無讀值。</summary>
    public double LiveTempC
    {
        get => _liveTemp;
        internal set { if (SetProperty(ref _liveTemp, value)) OnPropertyChanged(nameof(TargetText)); }
    }

    /// <summary>「來源溫度 → 曲線輸出」的一行摘要。</summary>
    public string TargetText =>
        double.IsNaN(_liveTemp) ? "等待溫度讀值…" : $"{_liveTemp:0} °C → {Evaluate(_liveTemp):0} %";

    private double _hys = 3;
    /// <summary>
    /// 遲滯（°C）：溫度回落幅度未達此值前不降速，避免在門檻附近來回抽風。
    /// </summary>
    public double Hysteresis
    {
        get => _hys;
        set { if (double.IsFinite(value)) SetProperty(ref _hys, Math.Clamp(Math.Round(value), 0, 15)); }
    }

    /// <summary>控制點；以溫度遞增排列，至少兩點。</summary>
    public ObservableCollection<FanCurvePoint> Points { get; } = [];

    /// <summary>任一點被拖動、新增或移除時觸發（曲線服務據此存檔）。</summary>
    public event Action? Changed;

    public FanCurve()
    {
        Points.CollectionChanged += (_, e) =>
        {
            if (e.OldItems is not null)
                foreach (FanCurvePoint p in e.OldItems) p.PropertyChanged -= Point_Changed;
            if (e.NewItems is not null)
                foreach (FanCurvePoint p in e.NewItems) p.PropertyChanged += Point_Changed;
            Raise();
        };
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(Enabled) or nameof(Source) or nameof(Hysteresis)) Raise();
        };
    }

    // Label 是 TempC／Percent 的衍生屬性，若一併轉發會讓每次拖動觸發兩次存檔。
    private void Point_Changed(object? s, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FanCurvePoint.Label)) return;
        Raise();
    }
    private void Raise() => Changed?.Invoke();

    /// <summary>把控制點依溫度遞增重排（拖動越過鄰點後呼叫）。</summary>
    public void Sort()
    {
        var ordered = Points.OrderBy(p => p.TempC).ToList();
        for (int i = 0; i < ordered.Count; i++)
        {
            int at = Points.IndexOf(ordered[i]);
            if (at != i) Points.Move(at, i);
        }
    }

    /// <summary>
    /// 以線性內插求出該溫度對應的輸出（%）。點數不足時回傳 0；
    /// 溫度低於首點或高於末點時分別取端點值；同溫度的重複點取較高輸出（寧可多轉一點）。
    /// </summary>
    public double Evaluate(double tempC)
    {
        if (!double.IsFinite(tempC)) return double.NaN;
        if (Points.Count == 0) return 0;
        if (Points.Count == 1) return Points[0].Percent;

        // 同溫合併為單點（取較高輸出），如此相鄰兩點的溫差必為正，內插不會除以零
        var pts = Points.GroupBy(p => p.TempC)
                        .Select(g => (T: g.Key, P: g.Max(x => x.Percent)))
                        .OrderBy(x => x.T)
                        .ToList();
        if (pts.Count == 1) return pts[0].P;
        if (tempC <= pts[0].T) return pts[0].P;
        if (tempC >= pts[^1].T) return pts[^1].P;

        for (int i = 1; i < pts.Count; i++)
        {
            if (tempC > pts[i].T) continue;
            var (t0, p0) = pts[i - 1];
            var (t1, p1) = pts[i];
            return p0 + (p1 - p0) * (tempC - t0) / (t1 - t0);
        }
        return pts[^1].P;
    }

    /// <summary>以一組 (溫度, 輸出) 取代全部控制點。</summary>
    public void SetPoints(IEnumerable<(double T, double P)> pts)
    {
        var values = pts.ToArray();
        if (values.Length == 0 || values.Any(x => !double.IsFinite(x.T) || !double.IsFinite(x.P)))
            throw new ArgumentException("曲線控制點必須非空且包含有限數值。", nameof(pts));
        Points.Clear();
        foreach (var (t, p) in values.OrderBy(x => x.T)) Points.Add(new FanCurvePoint(t, p));
        if (Points.Count < 2) Points.Add(new FanCurvePoint(TempMax, 100));
    }

    /// <summary>套用內建曲線樣板（0 靜音、1 均衡、2 效能）。</summary>
    public void LoadPreset(int preset) => SetPoints(FanCurveService.Preset(preset));
}

/// <summary>
/// 風扇曲線的持有者與控制迴圈。每拍讀取感測溫度、算出各風扇目標輸出，
/// 僅在目標明顯變動時才真正寫入硬體（<see cref="FanControlRow.ApplyManual"/>），
/// 並在停用時交還主機板自動控制。曲線落地於 %APPDATA%\XinSpect\fancurves.json。
/// </summary>
public sealed class FanCurveService : ObservableObject
{
    /// <summary>內建樣板名稱。</summary>
    public static string[] PresetNames { get; } = ["靜音", "均衡", "效能"];

    /// <summary>取內建樣板的控制點。</summary>
    public static (double T, double P)[] Preset(int i) => i switch
    {
        0 => [(30, 0), (45, 25), (60, 40), (75, 65), (90, 100)],
        2 => [(30, 40), (45, 60), (60, 80), (75, 95), (90, 100)],
        _ => [(30, 20), (45, 35), (60, 55), (75, 80), (90, 100)],
    };

    private readonly string _file;
    private readonly List<FanControlRow> _fans = [];
    private readonly Dictionary<string, double> _applied = [];   // 上次寫入的輸出
    private readonly Dictionary<string, double> _atTemp = [];    // 寫入當時的溫度（遲滯基準）
    // Ownership outlives numeric-cache resets and failed restorative writes.
    private readonly HashSet<FanControlRow> _owned = [];
    private readonly Dictionary<FanControlRow, string> _restoreFailures = [];
    private bool _ticking;
    private int _actionDepth;
    private bool _loading;

    /// <summary>事件時間軸；設定後每次接管／交還都會留下一筆調校紀錄。</summary>
    public EventsService? Events { get; set; }

    /// <summary>所有已知風扇的曲線，順序與感測器回報一致。</summary>
    public ObservableCollection<FanCurve> Curves { get; } = [];

    public FanCurveService(string? folder = null)
    {
        string dir = folder ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XinSpect");
        try { Directory.CreateDirectory(dir); } catch { /* 無法建目錄則僅記憶體運作 */ }
        _file = Path.Combine(dir, "fancurves.json");
    }

    /// <summary>是否有可繪製的曲線。</summary>
    public bool HasCurves => Curves.Count > 0;

    /// <summary>是否有任一風扇正由曲線接管。</summary>
    public bool AnyEnabled => Curves.Any(c => c.Enabled);

    private string _status = "尚未啟用曲線控制";
    /// <summary>頁面上的一行狀態摘要。</summary>
    public string StatusText
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    private string _actionStatus = "";
    /// <summary>最近一次明確控制操作的命令結果；失敗保留原因與還原提示。</summary>
    public string ActionStatusText
    {
        get => _actionStatus;
        private set => SetProperty(ref _actionStatus, value);
    }

    /// <summary>
    /// 把感測器回報的可控風扇對進曲線清單：既有的沿用（含落地設定），
    /// 新出現的建立均衡樣板。可重複呼叫（一鍵初始化會重建感測器）。
    /// </summary>
    public void Attach(IReadOnlyList<FanControlRow> fans)
    {
        foreach (var old in _owned.ToArray()) TryRestoreAuto(old, "重新綁定風扇");
        _fans.Clear();
        _fans.AddRange(fans);
        _applied.Clear();
        _atTemp.Clear();

        var saved = Load();
        var keep = new List<FanCurve>();
        foreach (var f in fans)
        {
            string key = KeyOf(f);
            var curve = Curves.FirstOrDefault(c => c.Key == key);
            if (curve is null)
            {
                curve = new FanCurve { Key = key, Name = f.Name };
                _loading = true;
                if (saved.TryGetValue(key, out var row)) Restore(curve, row);
                else curve.LoadPreset(1);
                _loading = false;
                curve.Changed += OnCurveChanged;
            }
            curve.Fan = f;
            keep.Add(curve);
        }

        Curves.Clear();
        foreach (var c in keep) Curves.Add(c);
        OnPropertyChanged(nameof(HasCurves));
        OnPropertyChanged(nameof(AnyEnabled));
        Describe();
    }

    /// <summary>風扇的穩定識別：位置 + 名稱（同名風扇以位置區分）。</summary>
    private static string KeyOf(FanControlRow f) => $"{f.Location}|{f.Name}";

    private bool _allowStop;
    /// <summary>
    /// 允許曲線把輸出壓到 20 % 以下（含停轉）。預設關閉：多數塔散與機殼風扇
    /// 低於兩成即失速，寧可吵一點也不要在無風下升溫。
    /// </summary>
    public bool AllowStop
    {
        get => _allowStop;
        set { if (SetProperty(ref _allowStop, value)) _applied.Clear(); }
    }

    /// <summary>
    /// 控制迴圈；由 <c>MetricsPump</c> 每拍呼叫。停用的曲線會自動把風扇交還主機板。
    /// </summary>
    public void Tick(SensorService? live)
    {
        // A notification during a control write may request another tick. Finish this one first.
        if (_ticking || _actionDepth > 0) return;
        _ticking = true;
        try { TickCore(live); }
        finally { _ticking = false; }
    }

    private void TickCore(SensorService? live)
    {
        var attempted = new HashSet<FanControlRow>();
        bool RestoreOnce(FanControlRow fan, string reason) => attempted.Add(fan)
            ? TryRestoreAuto(fan, reason) : !_owned.Contains(fan);
        // Detached/disabled controls can still need recovery after a failed SetDefault.
        foreach (var fan in _owned.ToArray())
            if (!Curves.Any(c => ReferenceEquals(c.Fan, fan) && c.Enabled))
                RestoreOnce(fan, "曲線停用或風扇重新綁定");
        if (Curves.Count == 0) { Describe(0); return; }

        if (!HardwareOperationGate.CanWriteHardware)
        {
            foreach (var fan in _owned.ToArray()) RestoreOnce(fan, "高風險硬體寫入已關閉");
            Describe(0);
            if (Curves.Any(c => c.Enabled))
                StatusText = "高風險硬體寫入未啟用；風扇曲線暫停。"
                    + (_owned.Count == 0 ? "本服務未持有曲線控制權。" : "仍有風扇尚未確認交還自動。")
                    + RestoreFailureText();
            return;
        }

        var temperatures = live?.CaptureTemperatureSnapshot();
        double? cpu = temperatures?.CpuC;
        double? gpu = temperatures?.GpuC;
        int active = 0, writeFailures = 0;

        foreach (var c in Curves.ToArray())
        {
            var fan = c.Fan;
            if (fan is null) continue;

            double? src = c.Source switch
            {
                FanCurveSource.Cpu => cpu,
                FanCurveSource.Gpu => gpu,
                _ => cpu is null ? gpu : gpu is null ? cpu : Math.Max(cpu.Value, gpu.Value),
            };
            c.LiveTempC = src ?? double.NaN;

            // 剛被停用（或風扇消失）：交還自動控制，狀態歸零
            if (!c.Enabled || !Curves.Contains(c) || !ReferenceEquals(c.Fan, fan))
            {
                continue;
            }

            // A previous failed restore must be acknowledged before another manual write.
            if (_restoreFailures.ContainsKey(fan) && !RestoreOnce(fan, "重試尚未確認的自動還原")) continue;
            if (src is not double temp || !double.IsFinite(temp))
            {
                RestoreOnce(fan, "溫度讀值不可用");
                continue;
            }
            active++;

            double target = c.Evaluate(temp);
            if (!double.IsFinite(target))
            {
                RestoreOnce(fan, "曲線輸出無效");
                writeFailures++;
                continue;
            }
            if (!_allowStop) target = Math.Max(target, 20);
            // Check metadata even when hysteresis would suppress the next write.
            if (!fan.TryGetManualRange(_allowStop ? 0 : 20, out double min, out double max))
            {
                RestoreOnce(fan, "控制器輸出範圍或最低限制無效");
                writeFailures++;
                continue;
            }
            target = Math.Clamp(target, min, max);

            bool first = !_applied.TryGetValue(c.Key, out double prev);
            if (!first)
            {
                // 遲滯：溫度回落不足時不降速
                if (target < prev && _atTemp.TryGetValue(c.Key, out double t0) && t0 - temp < c.Hysteresis)
                    continue;
                if (Math.Abs(target - prev) < 2) continue;   // 變動太小不打擾硬體
            }

            bool alreadyOwned = !_owned.Add(fan);
            try
            {
                if (!fan.ApplyManual(target, _allowStop ? 0 : 20))
                {
                    if (!alreadyOwned) _owned.Remove(fan);
                    else RestoreOnce(fan, "手動輸出已拒絕");
                    writeFailures++;
                    continue;
                }
            }
            catch
            {
                writeFailures++;
                // A throwing native control may already have changed state. Keep recovery debt.
                TryRestoreAuto(fan, "手動輸出失敗，狀態未確認");
                continue;
            }

            // DisableAll/Attach/ReleaseFor can run inside IsManual notifications. Do not reacquire.
            if (!_owned.Contains(fan)) continue;
            if (!c.Enabled || !Curves.Contains(c) || !ReferenceEquals(c.Fan, fan) || !HardwareOperationGate.CanWriteHardware)
            {
                TryRestoreAuto(fan, "手動輸出期間曲線或寫入授權已撤回");
                continue;
            }
            _applied[c.Key] = target;
            _atTemp[c.Key] = temp;
            if (first) Events?.Add(EventKind.Tune, "風扇曲線已接管", $"{c.Name}（{temp:0} °C → {target:0} %）");
        }

        Describe(active);
        if (writeFailures > 0) StatusText += $"；{writeFailures} 顆手動輸出失敗，未確認套用成功";
    }

    private bool TryRestoreAuto(FanControlRow fan, string reason)
    {
        if (!_owned.Contains(fan)) return true;
        try
        {
            using var recovery = HardwareOperationGate.BeginRecoveryOperation();
            fan.RestoreAuto();
        }
        catch (Exception ex)
        {
            _restoreFailures[fan] = $"{fan.Name}：{ex.GetType().Name}";
            return false;
        }
        _owned.Remove(fan);
        _restoreFailures.Remove(fan);
        _applied.Remove(KeyOf(fan));
        _atTemp.Remove(KeyOf(fan));
        Events?.Add(EventKind.Tune, "風扇曲線已交還自動", $"{fan.Name}（{reason}）");
        return true;
    }

    private string RestoreFailureText() => _restoreFailures.Count == 0 ? ""
        : "；自動還原失敗，硬體狀態未確認（" + string.Join("；", _restoreFailures.Values) + "）";

    private bool _lastAny;

    /// <summary>啟用、可用溫度及本服務的控制權分開列示，還原失敗另行揭露。</summary>
    private void Describe(int active = -1)
    {
        bool any = AnyEnabled;
        if (any != _lastAny)
        {
            _lastAny = any;
            OnPropertyChanged(nameof(AnyEnabled));
        }

        if (_fans.Count == 0)
        {
            StatusText = (_owned.Count == 0 ? "未偵測到可控風扇" : "風扇已解除綁定；自動還原尚未確認") + RestoreFailureText();
            return;
        }
        int on = Curves.Count(c => c.Enabled);
        StatusText = on == 0
            ? (_owned.Count == 0 ? $"已載入 {Curves.Count} 條曲線，目前未由本服務接管"
                : "曲線已停用；自動還原尚未確認")
            : $"已啟用 {on} 條風扇曲線；本服務持有 {_owned.Count} 顆風扇控制權"
                + (active < 0 ? "" : active == 0 ? "；暫時取不到可用溫度讀值" : $"；本拍 {active} 顆取得可用溫度")
                + (_allowStop ? "（允許低速／停轉）" : "（最低 20 %）");
        StatusText += RestoreFailureText();
    }

    /// <summary>把同一組樣板套用到全部曲線（不改變啟用狀態）。</summary>
    public void ApplyPresetToAll(int preset)
    {
        _loading = true;
        foreach (var c in Curves) c.LoadPreset(preset);
        _loading = false;
        _applied.Clear();
        _atTemp.Clear();
        Save();
        Events?.Add(EventKind.Tune, "風扇曲線樣板已套用",
            $"{PresetNames[Math.Clamp(preset, 0, PresetNames.Length - 1)]}・{Curves.Count} 顆風扇");
        Describe();
    }

    /// <summary>
    /// 使用者改為手動接管某顆風扇：停用其曲線並忘掉接管狀態，但不交還自動控制
    /// （呼叫端緊接著就會寫入手動值，若在此還原會被 BIOS 立刻蓋掉）。
    /// </summary>
    public void ReleaseFor(FanControlRow fan)
    {
        var c = Curves.FirstOrDefault(x => ReferenceEquals(x.Fan, fan));
        if (c is null) return;
        c.Enabled = false;              // 觸發存檔（Changed）
        _applied.Remove(c.Key);
        _atTemp.Remove(c.Key);
        _owned.Remove(fan);
        _restoreFailures.Remove(fan);
        Describe();
    }

    /// <summary>頁面手動接管：操作失敗時保留必要的自動還原追蹤。</summary>
    public bool TryApplyManualFor(FanControlRow fan, double value, bool allowLow)
    {
        if (_actionDepth > 0 || _ticking) return false;
        _actionDepth++;
        try { return ApplyManualForCore(fan, value, allowLow); }
        finally { _actionDepth--; }
    }

    private bool ApplyManualForCore(FanControlRow fan, double value, bool allowLow)
    {
        var curves = Curves.Where(c => ReferenceEquals(c.Fan, fan)).ToArray();
        if (!_fans.Contains(fan) || curves.Length == 0)
        {
            ActionStatusText = "風扇綁定已變更，未執行；請重新選取目前風扇。";
            return false;
        }
        foreach (var curve in curves) curve.Enabled = false;
        if (_restoreFailures.ContainsKey(fan) && !TryRestoreAuto(fan, "手動接管前重試還原"))
        {
            Describe();
            ActionStatusText = "先前自動還原仍未確認，未執行新的手動輸出。請重試「還原自動」。" + RestoreFailureText();
            return false;
        }
        bool alreadyOwned = !_owned.Add(fan);
        bool success;
        string error;
        try
        {
            if (!double.IsFinite(value)) success = fan.ApplyManual(value, allowLow ? 0 : 20);
            else if (fan.TryGetManualRange(allowLow ? 0 : 20, out double min, out double max))
            {
                value = Math.Clamp(value, min, max);
                success = fan.ApplyManual(value, allowLow ? 0 : 20);
                if (success) fan.SetPoint = value;
            }
            else success = false;
            error = fan.ControlError;
            if (!success && !alreadyOwned) _owned.Remove(fan);
        }
        catch (Exception ex)
        {
            success = false;
            error = $"手動輸出例外（{ex.GetType().Name}），可能已部分生效";
        }
        if (!success)
        {
            TryRestoreAuto(fan, "頁面手動接管失敗");
            Describe();
            ActionStatusText = error + (_owned.Contains(fan)
                ? "；自動還原未確認，請重試「還原自動」。" + RestoreFailureText()
                : "；未保留曲線接管。可檢查設定後重試或按「還原自動」。");
            return false;
        }
        if (_restoreFailures.ContainsKey(fan) || !_fans.Contains(fan) || !HardwareOperationGate.CanWriteHardware
            || !fan.IsControlModeKnown || !fan.IsManual)
        {
            TryRestoreAuto(fan, "手動輸出期間狀態或授權已變更");
            Describe();
            ActionStatusText = "手動輸出期間狀態或授權已變更，未確認保留手動模式。" + RestoreFailureText();
            return false;
        }
        ReleaseFor(fan);
        ActionStatusText = "手動輸出命令已送出，曲線已停用；風扇實際輸出請查看目前讀值。";
        return true;
    }

    /// <summary>明確要求單顆還原，包括尚未由曲線接管的手動控制。</summary>
    public bool TryRestoreAutoFor(FanControlRow fan)
    {
        if (_actionDepth > 0 || _ticking) return false;
        _actionDepth++;
        try { return RestoreAutoForCore(fan); }
        finally { _actionDepth--; }
    }

    private bool RestoreAutoForCore(FanControlRow fan)
    {
        if (!_fans.Contains(fan) && !_owned.Contains(fan))
        {
            ActionStatusText = "風扇綁定已變更，未執行；請重新選取目前風扇。";
            return false;
        }
        foreach (var curve in Curves.Where(c => ReferenceEquals(c.Fan, fan)).ToArray()) curve.Enabled = false;
        _owned.Add(fan);
        bool success = TryRestoreAuto(fan, "使用者要求單顆還原");
        Describe();
        ActionStatusText = success ? "自動還原命令已送出；BIOS實際控制狀態未獨立回讀。"
            : "自動還原失敗，硬體狀態未確認；可重試「還原自動」。" + RestoreFailureText();
        return success;
    }

    /// <summary>使用者明確要求全部還原：每顆只嘗試一次，失敗保留待後續恢復。</summary>
    public bool RestoreAllToAuto()
    {
        if (_actionDepth > 0 || _ticking) return false;
        _actionDepth++;
        try { return RestoreAllToAutoCore(); }
        finally { _actionDepth--; }
    }

    private bool RestoreAllToAutoCore()
    {
        foreach (var curve in Curves.ToArray()) curve.Enabled = false;
        var fans = _fans.Concat(_owned).Distinct().ToArray();
        int failed = 0;
        foreach (var fan in fans)
        {
            _owned.Add(fan);
            if (!TryRestoreAuto(fan, "使用者要求全部還原")) failed++;
        }
        Describe();
        ActionStatusText = fans.Length == 0 ? "目前沒有可還原的風扇控制器。"
            : failed == 0 ? $"已送出 {fans.Length} 顆風扇的自動還原命令；實際模式未獨立回讀。"
            : $"已嘗試 {fans.Length} 顆風扇；{failed} 顆自動還原失敗，狀態未確認。可重試「全部還原自動」。" + RestoreFailureText();
        return failed == 0;
    }

    /// <summary>全部停用並立刻交還主機板自動控制（離開程式與一鍵還原都走這裡）。</summary>
    public void DisableAll()
    {
        foreach (var c in Curves) c.Enabled = false;
        foreach (var fan in _owned.ToArray()) TryRestoreAuto(fan, "全部停用");
        Describe();
    }

    // ── 落地 ────────────────────────────────────────────────────────────────

    private void OnCurveChanged()
    {
        Save();
        Describe();
    }

    private sealed class Row
    {
        public string Key { get; set; } = "";
        public bool On { get; set; }
        public int Src { get; set; }
        public double Hys { get; set; } = 3;
        public double[]? T { get; set; }
        public double[]? P { get; set; }
    }

    private sealed class Persist
    {
        public bool AllowStop { get; set; }
        public List<Row> Curves { get; set; } = [];
    }

    private void Save()
    {
        if (_loading) return;
        try
        {
            var p = new Persist { AllowStop = _allowStop };
            foreach (var c in Curves)
                p.Curves.Add(new Row
                {
                    Key = c.Key, On = c.Enabled, Src = (int)c.Source, Hys = c.Hysteresis,
                    T = c.Points.Select(x => x.TempC).ToArray(),
                    P = c.Points.Select(x => x.Percent).ToArray(),
                });
            AtomicWrite.AllText(_file, JsonSerializer.Serialize(p, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* 存檔失敗僅影響下次啟動的預設值 */ }
    }

    private Dictionary<string, Row> Load()
    {
        var map = new Dictionary<string, Row>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!File.Exists(_file)) return map;
            var p = JsonSerializer.Deserialize<Persist>(File.ReadAllText(_file));
            if (p is null) return map;
            if (p.AllowStop != _allowStop) { _allowStop = p.AllowStop; OnPropertyChanged(nameof(AllowStop)); }
            foreach (var r in p.Curves)
                if (!string.IsNullOrEmpty(r.Key)) map[r.Key] = r;
        }
        catch { /* 壞檔視為沒有設定 */ }
        return map;
    }

    private static void Restore(FanCurve c, Row r)
    {
        bool valid = r.Src is >= 0 and <= 2 && double.IsFinite(r.Hys)
            && r.T is { Length: >= 2 } && r.P is { Length: >= 2 }
            && r.T.Length == r.P.Length && r.T.All(double.IsFinite) && r.P.All(double.IsFinite);
        c.Enabled = valid && r.On;
        c.SourceIndex = Math.Clamp(r.Src, 0, 2);
        c.Hysteresis = r.Hys;
        if (valid && r.T is { } t && r.P is { } p)
            c.SetPoints(t.Zip(p).Select(z => (z.First, z.Second)));
        else
            c.LoadPreset(1);
    }
}


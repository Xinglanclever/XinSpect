using LibreHardwareMonitor.Hardware;

namespace XinSpect;

/// <summary>
/// 單一可控風扇：包住 LHM 的 <see cref="IControl"/>，提供目前輸出%、轉速（RPM）與手動／自動切換。
/// 所有寫入（SetSoftware / SetDefault）皆為對硬體的真實操作，數值一律如實回報，不模擬。
/// </summary>
public sealed class FanControlRow : ObservableObject
{
    private readonly IControl _control;
    private readonly ISensor _pct;     // SensorType.Control：目前輸出百分比
    private readonly ISensor? _rpm;    // 對應的 SensorType.Fan：轉速（可能不存在）
    private readonly Func<(double? Percent, double? Rpm)>? _published;

    internal FanControlRow(string location, IControl control, ISensor pct, ISensor? rpm, int index,
        Func<(double? Percent, double? Rpm)>? published = null)
    {
        Location = location;
        _control = control;
        _pct = pct;
        _rpm = rpm;
        _published = published;
        Name = index >= 0 ? $"風扇 #{index}" : pct.Name;
        // 讀不到目前輸出時滑桿停在 50%（中間值），但畫面上的「目前」欄仍會顯示「—」，不假裝讀到了
        _setPoint = published is null ? SensorSanity.Plausible(pct.SensorType, pct.Value) ?? 50 : 50;
    }

    /// <summary>風扇顯示名（如「風扇 #2」）。</summary>
    public string Name { get; }
    /// <summary>來源硬體位置（如「主機板 / Nuvoton NCT6796D」）。</summary>
    public string Location { get; }

    /// <summary>IControl 允許的最小／最大手動值（多為 0 / 100）。</summary>
    public double MinValue => _control.MinSoftwareValue;
    public double MaxValue => _control.MaxSoftwareValue;

    private double _current = double.NaN;
    public double CurrentPercent
    {
        get => _published is null ? _current : _published().Percent ?? double.NaN;
        private set { if (SetProperty(ref _current, value)) OnPropertyChanged(nameof(CurrentText)); }
    }
    public string CurrentText => CurrentPercent is double value && double.IsFinite(value) ? $"{value:0} %" : "—";

    private double? _rpmVal;
    /// <summary>轉速（RPM）數值；<c>null</c> ＝這顆風扇沒有轉速感測或讀值不合理。</summary>
    /// <remarks>葉片動畫（<see cref="FanBlade"/>）要的是數字而不是「1200 RPM」這串字。</remarks>
    public double? Rpm => _published is null ? _rpmVal : _published().Rpm;
    public string RpmText => Rpm is double r ? $"{r:0} RPM" : "—";

    private double _setPoint;
    /// <summary>滑桿目標值（%）。改變滑桿不會立即寫入硬體，須按「套用」。</summary>
    public double SetPoint
    {
        get => _setPoint;
        set { if (double.IsFinite(value)) SetProperty(ref _setPoint, System.Math.Clamp(value, 0, 100)); }
    }

    private bool _manual;
    public bool IsManual => _manual;
    private bool _controlModeKnown;
    /// <summary>是否有成功送出的模式指令；不是風扇或 BIOS 的獨立回讀確認。</summary>
    public bool IsControlModeKnown
    {
        get => _controlModeKnown;
        private set { if (SetProperty(ref _controlModeKnown, value)) OnPropertyChanged(nameof(ModeText)); }
    }
    public string ModeText => !_controlModeKnown ? "控制模式未確認" : _manual ? "手動" : "自動（BIOS）";

    private string _controlError = "";
    public string ControlError
    {
        get => _controlError;
        private set => SetProperty(ref _controlError, value);
    }

    /// <summary>每秒由 SensorService.Publish 呼叫，更新目前輸出%與轉速。</summary>
    internal void Tick()
    {
        if (_published is not null) { NotifyPublishedObservation(); return; }
        // 與其他讀值走同一道合理性閘門：擋掉哨兵值（如 6553.5%），讀不到就顯示「—」
        CurrentPercent = SensorSanity.Plausible(_pct.SensorType, _pct.Value) ?? double.NaN;
        _rpmVal = _rpm is null ? null : SensorSanity.Plausible(_rpm.SensorType, _rpm.Value);
        OnPropertyChanged(nameof(Rpm));
        OnPropertyChanged(nameof(RpmText));
    }

    internal void NotifyPublishedObservation()
    {
        OnPropertyChanged(nameof(CurrentPercent));
        OnPropertyChanged(nameof(CurrentText));
        OnPropertyChanged(nameof(Rpm));
        OnPropertyChanged(nameof(RpmText));
    }

    /// <summary>套用有限的手動百分比，另驗證控制器範圍；拒絕時不寫硬體。</summary>
    public bool ApplyManual(double value) => ApplyManual(value, minimumOutput: 0);

    internal bool ApplyManual(double value, double minimumOutput)
    {
        if (!WriteGate.TryAuthorizeHardwareWrite($"風扇 {Location}/{Name}", nameof(FanControlRow), $"手動輸出 {value:0}%"))
        {
            ControlError = "高風險硬體寫入未啟用，手動輸出未執行";
            return false;
        }
        if (!double.IsFinite(value))
            return RejectControl("手動輸出必須是有限的百分比，未執行");
        if (!TryGetManualRange(minimumOutput, out double min, out double max)) return false;
        if (!WriteGate.TryAuthorizeHardwareWrite($"風扇 {Location}/{Name}", nameof(FanControlRow), $"手動輸出 {value:0}%"))
        {
            ControlError = "高風險硬體寫入已撤回，手動輸出未執行";
            return false;
        }
        try { _control.SetSoftware((float)System.Math.Clamp(value, min, max)); }
        catch (Exception ex)
        {
            IsControlModeKnown = false;
            ControlError = $"手動輸出失敗（{ex.GetType().Name}），硬體狀態未確認";
            throw;
        }
        SetControlMode(manual: true);
        return true;
    }

    private void SetControlMode(bool manual)
    {
        bool knownChanged = !_controlModeKnown, modeChanged = _manual != manual;
        // Publish all fields before callbacks; a restorative callback must not be overwritten.
        _controlModeKnown = true;
        _manual = manual;
        ControlError = "";
        if (knownChanged) OnPropertyChanged(nameof(IsControlModeKnown));
        if (modeChanged) OnPropertyChanged(nameof(IsManual));
        if (knownChanged || modeChanged) OnPropertyChanged(nameof(ModeText));
    }

    internal bool TryGetManualRange(double minimumOutput, out double min, out double max)
    {
        min = max = 0;
        if (!double.IsFinite(minimumOutput) || minimumOutput < 0 || minimumOutput > 100)
            return RejectControl("最低輸出限制必須是有限的百分比，未執行");
        try { min = MinValue; max = MaxValue; }
        catch (Exception ex) { return RejectControl($"控制器輸出範圍讀取失敗（{ex.GetType().Name}），未執行"); }
        if (!double.IsFinite(min) || !double.IsFinite(max) || min < 0 || max > 100 || min > max)
            return RejectControl("控制器輸出範圍無效，未執行");
        min = System.Math.Max(min, minimumOutput);
        return min <= max || RejectControl("控制器無法滿足最低輸出限制，未執行");
    }

    private bool RejectControl(string reason)
    {
        ControlError = reason;
        WriteGate.Record($"風扇 {Location}/{Name}", nameof(FanControlRow), reason, succeeded: false);
        return false;
    }

    /// <summary>還原為 BIOS／自動控制。</summary>
    public void RestoreAuto()
    {
        try { _control.SetDefault(); }
        catch (Exception ex)
        {
            IsControlModeKnown = false;
            ControlError = $"自動還原失敗（{ex.GetType().Name}），硬體狀態未確認";
            throw;
        }
        SetControlMode(manual: false);
    }
}

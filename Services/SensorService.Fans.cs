using LibreHardwareMonitor.Hardware;

namespace XinSpect;

/// <summary>
/// SensorService 的「系統風扇控制」擴充：沿用同一顆 LHM Computer（已啟用 IsControllerEnabled），
/// 列舉主機板／Super I/O／嵌入式控制器上可由軟體寫入的風扇，並與對應轉速（RPM）配對。
/// 顯示卡風扇不在此列——那由「顯示卡超頻」分頁以 NVML 控制，兩套介面分工避免互搶。
/// 一律真實寫入硬體；程式關閉時（Dispose）自動把全部風扇還原為 BIOS／自動控制。
/// </summary>
public sealed partial class SensorService
{
    private readonly List<FanControlRow> _fanControls = new();

    /// <summary>本機可由軟體控制的系統風扇（可能為空——多數筆電／品牌機由 EC 全權管理）。</summary>
    public IReadOnlyList<FanControlRow> FanControls => _fanControls;

    /// <summary>是否至少有一顆可控風扇。</summary>
    public bool HasFanControls => _fanControls.Count > 0;

    /// <summary>分頁可見狀態；讀值仍依同一已發布frame供應，隱藏不保留舊成功值。</summary>
    public bool FanControlsVisible { get; set; }

    // 初始化時由 BuildCache 呼叫一次，列舉全部可控風扇。
    private void CollectFanControls()
    {
        foreach (var hw in _computer.Hardware)
        {
            // 顯示卡風扇交由顯示卡超頻頁（NVML）控制，這裡略過以免兩套 UI 互相打架
            if (hw.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel)
                continue;
            CollectFansIn(hw, FanGroupName(hw));
        }
    }

    // 遞迴收集某硬體（含子硬體，如主機板底下的 Super I/O 晶片）上的風扇控制。
    private void CollectFansIn(IHardware hw, string group)
    {
        var fans = hw.Sensors.Where(s => s.SensorType == SensorType.Fan).ToList();
        var controls = hw.Sensors.Where(s => s.SensorType == SensorType.Control && s.Control is not null).ToList();
        foreach (var ctl in controls)
        {
            int idx = FanChannelIndex(ctl.Name);
            // Pair only one-to-one channels within this exact hardware node. Never take the first fan.
            ISensor[] candidates = idx >= 0
                ? fans.Where(f => FanChannelIndex(f.Name) == idx).ToArray()
                : ctl.Name.Contains('#') ? [] : fans.Where(f => f.Name.Equals(ctl.Name, StringComparison.Ordinal)).ToArray();
            bool uniqueControl = idx >= 0 ? controls.Count(c => FanChannelIndex(c.Name) == idx) == 1
                : controls.Count(c => c.Name.Equals(ctl.Name, StringComparison.Ordinal)) == 1;
            ISensor? rpm = uniqueControl && candidates.Length == 1 ? candidates[0] : null;
            _fanControls.Add(new FanControlRow(group, ctl.Control!, ctl, rpm, idx, () => CaptureFanObservation(ctl, rpm)));
        }
        foreach (var sub in hw.SubHardware)
            CollectFansIn(sub, $"{group} / {sub.Name}");
    }

    private static int FanChannelIndex(string name)
    {
        var matches = CoreRegex().Matches(name);
        return matches.Count == 1 && int.TryParse(matches[0].Groups[1].Value, out int index) ? index : -1;
    }

    private (double? Percent, double? Rpm) CaptureFanObservation(ISensor percent, ISensor? rpm)
    {
        var frame = CurrentSensorFrame;
        if (_disposed || !frame.IsFresh(_timestamp(), TimeSpan.FromSeconds(30))) return (null, null);
        var outputReading = PublishedBoundReading(frame, percent, "%");
        var speedReading = PublishedBoundReading(frame, rpm, "RPM");
        double? output = outputReading is { IsUsable: true } ? outputReading.Value : null;
        double? speed = speedReading is { IsUsable: true } && speedReading.DeviceId == outputReading?.DeviceId ? speedReading.Value : null;
        return (output is >= 0 and <= 100 ? output : null, speed is >= 0 and <= SensorSanity.MaxFanRpm ? speed : null);
    }

    /// <summary>把所有被手動接管的風扇還原為 BIOS／自動控制。程式關閉前務必呼叫。</summary>
    public void RestoreAllFansToAuto()
    {
        foreach (var f in _fanControls)
            try { f.RestoreAuto(); } catch { /* 個別風扇還原失敗不影響其餘 */ }
    }

    // 頂層硬體的顯示分組名（繁中）。子硬體名稱直接附在後面。
    private static string FanGroupName(IHardware hw) => hw.HardwareType switch
    {
        HardwareType.Motherboard => "主機板",
        HardwareType.Cpu => "處理器",
        _ => hw.Name,
    };
}

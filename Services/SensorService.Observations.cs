using System.Diagnostics;
using LibreHardwareMonitor.Hardware;

namespace XinSpect;

public sealed partial class SensorService
{
    private readonly Dictionary<ISensor, IHardware> _sensorHardware = new();
    private readonly SensorStatisticsService _sensorStatistics = new();
    private SensorFrame _pendingSensorFrame = SensorFrame.Empty;
    private SensorFrame _currentSensorFrame = SensorFrame.Empty;
    private long _sensorSequence;
    private bool _sensorPollSucceeded;
    private string _sensorPollReason = "尚未輪詢";
    private DateTimeOffset _statisticsStartedAt = DateTimeOffset.UtcNow;
    private int _memoryDeviceCount;
    private int _cpuDeviceCount;
    private int _motherboardDeviceCount;
    private sealed record GpuPresentationFrame(SensorFrame Source, GpuRowObservation[] Rows);
    private GpuPresentationFrame _gpuPresentationFrame = new(SensorFrame.Empty, []);

    private GpuRowObservation CapturePublishedGpuRow(int index)
    {
        var published = Volatile.Read(ref _gpuPresentationFrame);
        if (_disposed || !ReferenceEquals(published.Source, CurrentSensorFrame)
            || !published.Source.IsFresh(_timestamp(), TimeSpan.FromSeconds(30))
            || index < 0 || index >= published.Rows.Length) return default;
        return published.Rows[index];
    }

    private GpuRowObservation CaptureGpuRow(SensorFrame frame, GpuBind gpu)
    {
        if (_disposed || !frame.IsFresh(_timestamp(), TimeSpan.FromSeconds(30))) return default;
        double? Value(ISensor? sensor, string unit) => PublishedDiagnosticReading(frame, sensor, unit)?.Value;
        double? load = Value(gpu.Load, "%"), fan = Value(gpu.Fan, "%");
        double? core = Value(gpu.CoreClk, "MHz"), memory = Value(gpu.MemClk, "MHz");
        double? power = Value(gpu.Power, "W"), used = Value(gpu.VramUsed, "MB"), total = Value(gpu.VramTotal, "MB");
        if (used is not >= 0) used = null;
        if (total is not > 0) total = null;
        if (used.HasValue && total.HasValue && used.Value > total.Value) used = null;
        return new(load is >= 0 and <= 100 ? load : null, PublishedTemperature(frame, gpu.Temp),
            PublishedTemperature(frame, gpu.HotSpot), PublishedTemperature(frame, gpu.VramTemp),
            core is > 0 and <= SensorSanity.MaxClockMHz ? core : null,
            memory is > 0 and <= SensorSanity.MaxClockMHz ? memory : null,
            fan is >= 0 and <= 100 ? fan : null, power is > 0 and <= SensorSanity.MaxPowerW ? power : null, used, total);
    }

    public SensorFrame CurrentSensorFrame => Volatile.Read(ref _currentSensorFrame);

    // Engine readiness is evidence of some usable observations, not coverage of all hardware.
    // Count one immutable published poll; never re-read mutable provider/scalar caches.
    internal (int UsableCount, int ObservedCount, bool IsFresh) CaptureReadinessSnapshot()
    {
        var frame = CurrentSensorFrame;
        bool fresh = !_disposed && frame.IsFresh(_timestamp(), TimeSpan.FromSeconds(30));
        return (fresh ? frame.Readings.Count(r => r.IsUsable) : 0, frame.Readings.Count, fresh);
    }

    // Numeric consumers use one published poll, never the mutable provider cache. Use the same
    // 30-second freshness window as sensor statistics; provider update time remains unknown.
    internal (double? LoadPercent, double? TotalGb, double? UsedGb, double? AvailableGb)
        CaptureMemorySnapshot(SensorFrame? snapshot = null)
    {
        var frame = snapshot ?? CurrentSensorFrame;
        if (_disposed || _memoryDeviceCount != 1
            || !frame.IsFresh(_timestamp(), TimeSpan.FromSeconds(30))) return (null, null, null, null);

        var load = PublishedDiagnosticReading(frame, _memLoad, "%");
        var used = PublishedDiagnosticReading(frame, _memUsed, "GB");
        var available = PublishedDiagnosticReading(frame, _memAvail, "GB");
        double? percent = load?.Value is double p && p >= 0 && p <= 100 ? p : null;
        double? usedGb = used?.Value is double usedValue && usedValue >= 0 ? usedValue : null;
        double? availableGb = available?.Value is double availableValue && availableValue >= 0 ? availableValue : null;
        double? total = usedGb is double u && availableGb is double a
            && used!.DeviceId == available!.DeviceId
            && double.IsFinite(u + a) && u + a > 0 ? u + a : null;
        return (percent, total, usedGb, availableGb);
    }

    // Preserve the selected CPU/package and primary GPU, but consume their published evidence.
    internal (double? CpuC, double? GpuC) CaptureTemperatureSnapshot(SensorFrame? snapshot = null)
    {
        var frame = snapshot ?? CurrentSensorFrame;
        if (_disposed || !frame.IsFresh(_timestamp(), TimeSpan.FromSeconds(30))) return (null, null);
        return (PublishedCpuTemperature(frame), _gpuBinds.Count > 0 ? PublishedTemperature(frame, _gpuBinds[0].Temp) : null);
    }

    internal (double? LoadPercent, double? TemperatureC, double? ClockMhz) CaptureCpuDiagnosticSnapshot(SensorFrame? snapshot = null)
    {
        var frame = snapshot ?? CurrentSensorFrame;
        if (_disposed || _cpuDeviceCount != 1 || !frame.IsFresh(_timestamp(), TimeSpan.FromSeconds(30)))
            return (null, null, null);
        double? load = PublishedDiagnosticReading(frame, _cpuLoad, "%")?.Value;
        double? clock = _cores.Select(c => PublishedDiagnosticReading(frame, c.Clk, "MHz")?.Value)
            .Where(v => v is > 0 && v <= SensorSanity.MaxClockMHz).DefaultIfEmpty(null).Max();
        return (load is >= 0 and <= 100 ? load : null, PublishedCpuTemperature(frame), clock);
    }

    internal (int Count, double? Maximum, double? Median) CaptureCoreLoadDistribution(SensorFrame? snapshot = null)
    {
        var frame = snapshot ?? CurrentSensorFrame;
        if (_disposed || _cpuDeviceCount != 1 || _cores.Count == 0
            || !frame.IsFresh(_timestamp(), TimeSpan.FromSeconds(30))) return (0, null, null);

        var loads = new double[_cores.Count];
        for (int i = 0; i < _cores.Count; i++)
        {
            var core = _cores[i];
            // A numeric label can alias SMT threads or hybrid core groups. Do not
            // choose one silently, or turn a missing member into an idle core.
            if (core.LoadCandidates != 1) return (0, null, null);
            var value = PublishedDiagnosticReading(frame, core.Load, "%")?.Value;
            if (value is not (>= 0 and <= 100)) return (0, null, null);
            loads[i] = value.Value;
        }
        Array.Sort(loads);
        int middle = loads.Length / 2;
        double median = loads.Length % 2 == 1 ? loads[middle] : (loads[middle - 1] + loads[middle]) / 2;
        // Coverage is the complete cached binding set, not verified physical topology.
        return (loads.Length, loads[^1], median);
    }

    internal (double? PowerW, double? VoltageV) CaptureCpuElectricalSnapshot(SensorFrame? snapshot = null)
    {
        var frame = snapshot ?? CurrentSensorFrame;
        if (_disposed || _cpuDeviceCount != 1 || !frame.IsFresh(_timestamp(), TimeSpan.FromSeconds(30)))
            return (null, null);
        // Published CPU power currently remains Unknown: a global RAPL response test
        // does not identify this LHM sensor/socket or prove it updated this poll.
        double? power = PublishedDiagnosticReading(frame, _cpuPower, "W")?.Value;
        double? voltage = PublishedDiagnosticReading(frame, _cpuVolt, "V")?.Value;
        return (power is > 0 and <= SensorSanity.MaxPowerW ? power : null,
            voltage is > 0 and <= SensorSanity.MaxVoltageV ? voltage : null);
    }

    // Report-only evidence: Unknown CPU power may be shown with an explicit unverified
    // label, but never promoted to confirmed power by an unrelated global RAPL verdict.
    internal (double? Watts, string SensorName) CaptureCpuPackagePowerReport(SensorFrame? snapshot = null)
    {
        var frame = snapshot ?? CurrentSensorFrame;
        if (_disposed || _cpuDeviceCount != 1 || !frame.IsFresh(_timestamp(), TimeSpan.FromSeconds(30)))
            return (null, "");
        var reading = PublishedBoundReading(frame, _cpuPower, "W");
        if (reading is null) return (null, "");
        return (reading.Availability == FactAvailability.Unknown && reading.Trust == FactTrustLevel.Reported
            && reading.Value is > 0 and <= SensorSanity.MaxPowerW ? reading.Value : null, reading.Name);
    }

    internal double? CaptureCpuBusClock(SensorFrame? snapshot = null)
    {
        var frame = snapshot ?? CurrentSensorFrame;
        if (_disposed || _cpuDeviceCount != 1 || !frame.IsFresh(_timestamp(), TimeSpan.FromSeconds(30))) return null;
        double? clock = PublishedDiagnosticReading(frame, _cpuBus, "MHz")?.Value;
        return clock is > 0 and <= SensorSanity.MaxClockMHz ? clock : null;
    }

    // Inventory names belong to cached bindings, not the mutable public presentation list.
    // These are provider inventory labels, not proof of current readings or discrete hardware.
    internal string[] CaptureGpuInventoryNames()
        => _disposed ? [] : _gpuBinds.Select(b => b.Row.Name).ToArray();

    internal (double? LoadPercent, double? TemperatureC, double? UsedMb, double? TotalMb, double? PowerW)
        CaptureGpuDiagnosticSnapshot(SensorFrame? snapshot = null)
    {
        var frame = snapshot ?? CurrentSensorFrame;
        if (_disposed || _gpuBinds.Count == 0 || !frame.IsFresh(_timestamp(), TimeSpan.FromSeconds(30)))
            return (null, null, null, null, null);
        var gpu = _gpuBinds[0];
        double? load = PublishedDiagnosticReading(frame, gpu.Load, "%")?.Value;
        double? used = PublishedDiagnosticReading(frame, gpu.VramUsed, "MB")?.Value;
        double? total = PublishedDiagnosticReading(frame, gpu.VramTotal, "MB")?.Value;
        double? power = PublishedDiagnosticReading(frame, gpu.Power, "W")?.Value;
        if (used is not >= 0) used = null;
        if (total is not > 0) total = null;
        // A contradictory pair cannot establish the current used capacity.
        if (used.HasValue && total.HasValue && used.Value > total.Value) used = null;
        return (load is >= 0 and <= 100 ? load : null, PublishedTemperature(frame, gpu.Temp), used, total,
            power is > 0 and <= SensorSanity.MaxPowerW ? power : null);
    }

    internal (double? VrmC, double? DriveC, string DriveName) CaptureAuxiliaryTemperatureSnapshot(SensorFrame? snapshot = null)
    {
        var frame = snapshot ?? CurrentSensorFrame;
        if (_disposed || !frame.IsFresh(_timestamp(), TimeSpan.FromSeconds(30))) return (null, null, "");
        double? vrm = _motherboardDeviceCount == 1 ? PublishedTemperature(frame, _vrmTemp) : null;
        double? hottest = null;
        string driveName = "";
        foreach (var disk in _diskBinds)
        {
            var temperature = PublishedTemperature(frame, disk.Temp);
            if (temperature is double value && (hottest is null || value > hottest))
            {
                hottest = value;
                driveName = disk.Row.Name;
            }
        }
        // This is the maximum available published sample, not complete drive coverage.
        return (vrm, hottest, driveName);
    }

    internal (double? RemainingPercent, string DriveName) CaptureStorageLifeSnapshot(SensorFrame? snapshot = null)
    {
        var frame = snapshot ?? CurrentSensorFrame;
        if (_disposed || !frame.IsFresh(_timestamp(), TimeSpan.FromSeconds(30))) return (null, "");
        double? lowest = null;
        string driveName = "";
        foreach (var disk in _diskBinds)
        {
            var level = PublishedDiagnosticReading(frame, disk.Life, "%")?.Value;
            if (level is not (>= 0 and <= 100)) continue;
            double remaining = disk.LifeConsumed ? 100 - level.Value : level.Value;
            if (lowest is null || remaining < lowest)
            {
                lowest = remaining;
                driveName = disk.Row.Name;
            }
        }
        // Reported wear estimate among available samples, not a remaining lifetime guarantee.
        return (lowest, driveName);
    }

    private double? PublishedCpuTemperature(SensorFrame frame)
        => _cpuDeviceCount == 1 ? PublishedTemperature(frame, _cpuPkgTemp)
            ?? _cores.Select(c => c.Temp).Concat(_coreTempFallback).Select(s => PublishedTemperature(frame, s))
                .Where(v => v.HasValue).DefaultIfEmpty(null).Max() : null;

    private double? PublishedTemperature(SensorFrame frame, ISensor? sensor)
    {
        var reading = PublishedDiagnosticReading(frame, sensor, "°C");
        // Distance/limit sensors are not an absolute current core temperature.
        if (reading is null || reading.Name.Contains("TjMax", StringComparison.OrdinalIgnoreCase)) return null;
        return reading.Value is double value && value > 0 && value <= SensorSanity.MaxTemperatureC ? value : null;
    }

    private SensorReading? PublishedDiagnosticReading(SensorFrame frame, ISensor? sensor, string unit)
        => PublishedBoundReading(frame, sensor, unit) is { IsUsable: true } reading ? reading : null;

    private SensorReading? PublishedBoundReading(SensorFrame frame, ISensor? sensor, string unit)
    {
        if (sensor is null) return null;
        for (int i = 0; i < frame.Readings.Count && i < _sensorRows.Count; i++)
        {
            if (!ReferenceEquals(_sensorRows[i].s, sensor)) continue;
            var reading = frame.Readings[i];
            var row = _sensorRows[i].row;
            // The cached binding must still identify this exact published observation.
            if (reading.Id != row.Id || reading.DeviceId != row.DeviceId || reading.Unit != unit
                || reading.Id.Contains("session/", StringComparison.Ordinal)
                || reading.DeviceId.StartsWith("session/", StringComparison.Ordinal)
                || frame.Readings.Count(r => r.Id == reading.Id) != 1) return null;
            // Equal labels with distinct IDs are also ambiguous; do not silently choose first.
            return frame.Readings.Count(r => r.DeviceId == reading.DeviceId
                && r.Name == reading.Name && r.Unit == unit) == 1 ? reading : null;
        }
        return null;
    }

    public string StatisticsStatusText => $"統計自 {_statisticsStartedAt.ToLocalTime():yyyy-MM-dd HH:mm:ss} 起；"
        + "平均為有效輪詢樣本的算術平均，非時間加權；未知／失敗／重複樣本不納入。";
    public string SensorPollStatusText => _sensorPollSucceeded
        ? $"已取得 {CurrentSensorFrame.Readings.Count} / {_sensorRows.Count} 個來源觀測"
            + (_sensorRows.Count > SensorStatisticsService.MaxSensors ? "（超過 16,384 項上限者未發布）" : "")
            + "；來源內部更新時間未知，未驗證功率不進統計。"
        : "本拍讀取失敗；保留已累積統計，但不把舊讀值當成新樣本。";

    private SensorRow CreateSensorRow(IHardware hardware, ISensor sensor, string group)
    {
        _sensorHardware[sensor] = hardware;
        string deviceId = ProviderIdentifier(() => hardware.Identifier?.ToString());
        string sensorId = ProviderIdentifier(() => sensor.Identifier?.ToString());
        return new SensorRow(group, sensor.Name, TypeZh(sensor.SensorType), UnitOf(sensor.SensorType),
            "lhm:" + sensorId, deviceId, hardware.Name);
    }

    private static string ProviderIdentifier(Func<string?> get)
    {
        try
        {
            string? id = get();
            if (!string.IsNullOrWhiteSpace(id)) return id;
        }
        catch { /* Metadata failure is not a fabricated stable identity. */ }
        return "session/" + Guid.NewGuid().ToString("N");
    }

    // Called under _pollLock, after the provider completes or fails. It never invokes hardware.
    private void CaptureSensorPoll(bool succeeded, string? reason = null, long? startedTimestamp = null)
    {
        _sensorPollSucceeded = succeeded;
        _sensorPollReason = reason ?? "來源內部更新時間未知；本時間是本程式取得觀測的時間。";
        // Freshness conservatively starts before traversing any provider. A slow later device
        // must not renew an earlier device's cached observation. ReadAtUtc is capture completion,
        // not a fabricated provider update timestamp; SourceUpdatedAtUtc remains unknown.
        _pendingSensorFrame = new(++_sensorSequence, startedTimestamp ?? _timestamp(),
            DateTimeOffset.UtcNow, Array.Empty<SensorReading>());
        RebuildSensorObservations();
    }

    // The first Poll precedes BuildCache; retain the original capture time when binding its values.
    private void RebuildSensorObservations()
    {
        var frame = _pendingSensorFrame;
        var readings = new List<SensorReading>(Math.Min(_sensorRows.Count, SensorStatisticsService.MaxSensors));
        foreach (var (sensor, row) in _sensorRows.Take(SensorStatisticsService.MaxSensors))
        {
            double? value = null;
            var state = _sensorPollSucceeded ? FactAvailability.Present : FactAvailability.ReadError;
            string reason = _sensorPollReason;
            try
            {
                if (_sensorPollSucceeded) value = SensorSanity.Plausible(sensor.SensorType, sensor.Value);
                if (_sensorPollSucceeded && value is null)
                { state = FactAvailability.ReadError; reason = "來源未提供有效有限讀值；不以舊值或 0 補值。"; }
                if (_sensorHardware.TryGetValue(sensor, out var hw) && hw.HardwareType == HardwareType.Cpu)
                {
                    if (sensor.SensorType == SensorType.Power && value.HasValue)
                    {
                        // Global RAPL response validation has no source/socket binding and
                        // cannot establish that this LHM sensor actually updated this poll.
                        if (state == FactAvailability.Present) state = FactAvailability.Unknown;
                        reason += " LHM CPU 功率缺少當拍讀取成功與來源更新時間證據；全域 RAPL 響應驗證未綁定此感測器。"
                            + "保留上報值供診斷，不納入統計／CSV 數值／告警。";
                    }
                    if (sensor.SensorType == SensorType.Clock && row.DeviceId.StartsWith("/amdcpu/", StringComparison.Ordinal)
                        && sensor.Name is "Memory" or "Uncore" or "Fabric" && value.HasValue)
                    {
                        if (state == FactAvailability.Present) state = FactAvailability.Unknown;
                        reason += " LHM PM table 可能保留前值；來源未提供成功更新時間，不能確認是目前控制器時脈。";
                    }
                }
            }
            catch (Exception ex)
            { value = null; state = FactAvailability.ReadError; reason = "來源讀取失敗：" + ex.GetType().Name; }
            // Metadata diagnostics also survive an individual sensor.Value getter failure.
            if (row.Id.Contains("session/", StringComparison.Ordinal) || row.DeviceId.StartsWith("session/", StringComparison.Ordinal))
            {
                if (state == FactAvailability.Present) state = FactAvailability.Unknown;
                reason += " 來源識別碼不可讀；識別僅限本次工作階段。";
            }
            readings.Add(new(row.Id, row.DeviceId, row.DeviceName, row.Name, row.TypeText, row.Unit,
                value, state, FactTrustLevel.Reported,
                "LibreHardwareMonitor " + (typeof(Computer).Assembly.GetName().Version?.ToString() ?? "版本未知"),
                frame.ReadAtUtc, null, reason));
        }
        var duplicates = readings.GroupBy(r => r.Id, StringComparer.Ordinal).Where(g => g.Count() > 1)
            .Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        _pendingSensorFrame = frame with { Readings = Array.AsReadOnly(readings.Select(r => duplicates.Contains(r.Id)
            ? r with { Availability = r.Availability == FactAvailability.Present ? FactAvailability.Unknown : r.Availability,
                Reason = r.Reason + " 來源識別碼重複；不能確定裝置，不供數值消費。" } : r).ToArray()) };
    }

    internal void PublishSensorObservations()
    {
        SensorFrame frame;
        lock (_pollLock) frame = _pendingSensorFrame;
        bool changed = frame.Sequence != CurrentSensorFrame.Sequence;
        _sensorStatistics.Add(frame, _timestamp(), TimeSpan.FromSeconds(30));
        // Freeze every GPU before any property callback can poll or publish again.
        var gpuRows = _gpuBinds.Select(gpu => CaptureGpuRow(frame, gpu)).ToArray();
        Volatile.Write(ref _currentSensorFrame, frame);
        Volatile.Write(ref _gpuPresentationFrame, new GpuPresentationFrame(frame, gpuRows));
        if (changed || DetailedSensorsVisible)
        {
            // Rebuild keeps the same bounded row order. An ambiguous Id is never a
            // mapping key here: each row retains its own device identity and raw evidence.
            for (int i = 0; i < frame.Readings.Count && i < _sensorRows.Count; i++)
            {
                var row = _sensorRows[i].row;
                var reading = frame.Readings[i];
                _sensorStatistics.Values.TryGetValue(row.Id, out var statistics);
                row.ApplyObservation(reading, statistics);
            }
            OnPropertyChanged(nameof(CurrentSensorFrame));
            OnPropertyChanged(nameof(SensorPollStatusText));
        }
        // The failed-poll path publishes observations without the broader Publish().
        // Notify even for the same sequence: elapsed monotonic time can invalidate its values.
        foreach (var gpu in _gpuBinds) gpu.Row.NotifyPublishedObservation();
        foreach (var fan in _fanControls) fan.NotifyPublishedObservation();
        OnPropertyChanged(nameof(CpuLoad));
        OnPropertyChanged(nameof(CpuLoadValue));
        OnPropertyChanged(nameof(HasCpuLoad));
        OnPropertyChanged(nameof(CpuLoadText));
        OnPropertyChanged(nameof(CpuLoadSeverity));
        OnPropertyChanged(nameof(CpuTemp));
        OnPropertyChanged(nameof(HasCpuTemp));
        OnPropertyChanged(nameof(CpuTempText));
        OnPropertyChanged(nameof(CpuTempPercent));
        OnPropertyChanged(nameof(CpuTempSeverity));
        OnPropertyChanged(nameof(CpuClock));
        OnPropertyChanged(nameof(CpuClockValue));
        OnPropertyChanged(nameof(CpuClockText));
        OnPropertyChanged(nameof(CpuPackagePowerSensorW));
        OnPropertyChanged(nameof(CpuPackagePowerSensorText));
        OnPropertyChanged(nameof(CpuPowerText));
        OnPropertyChanged(nameof(CpuPowerStateText));
        OnPropertyChanged(nameof(CpuVoltText));
        OnPropertyChanged(nameof(CpuBusText));
        OnPropertyChanged(nameof(CpuVoltage));
        OnPropertyChanged(nameof(CpuPowerW));
        OnPropertyChanged(nameof(VrmTempC));
        OnPropertyChanged(nameof(HasGpu));
        OnPropertyChanged(nameof(PrimaryGpu));
        OnPropertyChanged(nameof(GpuLoadValue));
        OnPropertyChanged(nameof(HasGpuLoad));
        OnPropertyChanged(nameof(GpuLoadText));
        OnPropertyChanged(nameof(GpuTempValue));
        OnPropertyChanged(nameof(HasGpuTemp));
        OnPropertyChanged(nameof(GpuTempText));
        OnPropertyChanged(nameof(GpuTempPercent));
        OnPropertyChanged(nameof(MemLoad));
        OnPropertyChanged(nameof(MemLoadValue));
        OnPropertyChanged(nameof(HasMemLoad));
        OnPropertyChanged(nameof(MemLoadText));
        OnPropertyChanged(nameof(MemLoadSeverity));
        OnPropertyChanged(nameof(MemUsedGB));
        OnPropertyChanged(nameof(MemUsedGBValue));
        OnPropertyChanged(nameof(MemAvailGB));
        OnPropertyChanged(nameof(MemAvailGBValue));
        OnPropertyChanged(nameof(MemTotalGB));
        OnPropertyChanged(nameof(MemTotalGBValue));
        OnPropertyChanged(nameof(MemUsageText));
    }

    public void ResetSensorStatistics()
    {
        _sensorStatistics.Reset(CurrentSensorFrame.Sequence);
        _statisticsStartedAt = DateTimeOffset.UtcNow;
        foreach (var (_, row) in _sensorRows)
            if (row.Reading is { } reading) row.ApplyObservation(reading, null);
        OnPropertyChanged(nameof(StatisticsStatusText));
    }
}

using System.IO;
using System.Diagnostics;
using System.Reflection;
using LibreHardwareMonitor.Hardware;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Production SensorService poll failures with an injected provider; no hardware or user-settings access.</summary>
public sealed class SensorAlertFailedPollTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "XinSpect-failed-alert-tests-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }

    [Fact]
    public void FailedPollCannotTriggerLegacyFromHighCacheOrCallAutomaticDiagnosis()
    {
        using var provider = new MemoryProvider(0);
        var custom = CreateRules(provider.Live); var alerts = new AlertService(custom);
        var settings = new SettingsService(false) { AlertsEnabled = true, MemLoadThreshold = 80 };
        int balloon = 0, diagnose = 0; alerts.Balloon = (_, _) => balloon++; alerts.Diagnose = (_, _) => diagnose++;
        alerts.Check(provider.Live, settings); Assert.Empty(alerts.Events);

        provider.Value = 90; // provider cache changed even though this whole poll will fail
        provider.FailAndPublish();
        int before = provider.ValueReads;
        alerts.CheckFailedFrame(provider.Live.CurrentSensorFrame, settings.AlertsEnabled);

        Assert.Equal(before, provider.ValueReads);
        Assert.Empty(alerts.Events); Assert.Equal(0, balloon); Assert.Equal(0, diagnose);
        var failed = Assert.Single(custom.Statuses);
        Assert.Equal(SensorAlertPhase.Unknown, failed.Phase); Assert.False(failed.IsActive); Assert.Null(failed.Value);
        Assert.DoesNotContain(custom.History, e => e.Kind is SensorAlertTransitionKind.Triggered or SensorAlertTransitionKind.Recovered);

        provider.RecoverAndPublish(90); alerts.Check(provider.Live, settings);
        Assert.Equal(2, alerts.Events.Count); // one legacy + one explicit custom rule, only after successful poll
        Assert.Equal(1, diagnose); Assert.Equal(2, balloon);
    }

    [Fact]
    public void FailedPollCannotRecoverLegacyFromLowCacheAndCustomActiveBecomesUnknown()
    {
        using var provider = new MemoryProvider(90);
        var custom = CreateRules(provider.Live); var alerts = new AlertService(custom);
        var settings = new SettingsService(false) { AlertsEnabled = true, MemLoadThreshold = 80 };
        int balloon = 0, diagnose = 0; alerts.Balloon = (_, _) => balloon++; alerts.Diagnose = (_, _) => diagnose++;
        alerts.Check(provider.Live, settings); Assert.Equal(2, alerts.Events.Count); Assert.Equal(1, diagnose);

        provider.Value = 0;
        provider.FailAndPublish();
        int before = provider.ValueReads;
        alerts.CheckFailedFrame(provider.Live.CurrentSensorFrame, settings.AlertsEnabled);

        Assert.Equal(before, provider.ValueReads); Assert.Equal(2, alerts.Events.Count);
        Assert.Equal(2, balloon); Assert.Equal(1, diagnose); Assert.True(alerts.AnyActive);
        Assert.Contains("記憶體負載（本拍失敗；尚未確認恢復）", alerts.BannerText);
        var unknown = Assert.Single(custom.Statuses);
        Assert.Equal(SensorAlertPhase.Unknown, unknown.Phase); Assert.True(unknown.IsActive); Assert.Null(unknown.Value);
        Assert.Equal(SensorAlertTransitionKind.Unknown, custom.History[0].Kind);
        Assert.DoesNotContain(custom.History, h => h.Kind == SensorAlertTransitionKind.Recovered);

        provider.RecoverAndPublish(90); alerts.Check(provider.Live, settings);
        Assert.Equal(2, alerts.Events.Count); // no false legacy recovery/retrigger during failed low cache
        Assert.Equal(2, balloon); Assert.Equal(1, diagnose);
        provider.RecoverAndPublish(0); alerts.Check(provider.Live, settings);
        Assert.False(alerts.AnyActive); Assert.Equal(SensorAlertTransitionKind.Recovered, custom.History[0].Kind);
        provider.RecoverAndPublish(90); alerts.Check(provider.Live, settings);
        Assert.Equal(4, alerts.Events.Count); // valid recovery made a later legacy/custom trigger possible
    }

    [Fact]
    public void FailedPollStillHonorsMasterDisableWithoutCallingLegacyOrDiagnosis()
    {
        using var provider = new MemoryProvider(90);
        var custom = CreateRules(provider.Live); var alerts = new AlertService(custom);
        var settings = new SettingsService(false) { AlertsEnabled = true, MemLoadThreshold = 80 };
        alerts.Check(provider.Live, settings);
        provider.FailAndPublish();
        int balloons = 0, diagnoses = 0;
        alerts.Balloon = (_, _) => balloons++; alerts.Diagnose = (_, _) => diagnoses++;
        int before = provider.ValueReads;
        alerts.CheckFailedFrame(provider.Live.CurrentSensorFrame, alertsEnabled: false);
        Assert.Equal(before, provider.ValueReads); Assert.Equal(0, diagnoses); Assert.Equal(0, balloons);
        Assert.False(alerts.AnyActive); Assert.Empty(alerts.BannerText);
        Assert.Equal(SensorAlertPhase.Disabled, Assert.Single(custom.Statuses).Phase);
        Assert.Equal(2, alerts.Events.Count);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(-1f)]
    [InlineData(101f)]
    public void MissingOrInvalidSuccessfulPollCannotRecoverAnActiveLegacyMemoryAlert(float? value)
    {
        using var provider = new MemoryProvider(90);
        var alerts = CreateLegacyOnly();
        var settings = new SettingsService(false) { AlertsEnabled = true, MemLoadThreshold = 80 };
        int diagnoses = 0, balloons = 0;
        alerts.Diagnose = (_, _) => diagnoses++; alerts.Balloon = (_, _) => balloons++;
        alerts.Check(provider.Live, settings); Assert.Single(alerts.Events);
        provider.RecoverAndPublish(value);
        int reads = provider.ValueReads;
        alerts.Check(provider.Live, settings);
        Assert.Equal(reads, provider.ValueReads);
        Assert.True(alerts.AnyActive); Assert.Single(alerts.Events);
        Assert.Contains("本拍無可用讀值；尚未確認恢復", alerts.BannerText);
        Assert.Equal(1, diagnoses); Assert.Equal(1, balloons);
        provider.RecoverAndPublish(90); alerts.Check(provider.Live, settings);
        Assert.Single(alerts.Events);
        provider.RecoverAndPublish(0); alerts.Check(provider.Live, settings);
        Assert.False(alerts.AnyActive); Assert.Empty(alerts.BannerText);
        provider.RecoverAndPublish(90); alerts.Check(provider.Live, settings);
        Assert.Equal(2, alerts.Events.Count); Assert.Equal(2, balloons);
        Assert.Equal(1, diagnoses); // unchanged ten-minute diagnosis cooldown
    }

    [Theory]
    [InlineData(null)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(-1f)]
    [InlineData(101f)]
    public void MissingOrInvalidSuccessfulPollCannotTriggerAnInactiveLegacyMemoryAlert(float? value)
    {
        using var provider = new MemoryProvider(0);
        var alerts = CreateLegacyOnly();
        var settings = new SettingsService(false) { AlertsEnabled = true, MemLoadThreshold = 80 };
        int diagnoses = 0; alerts.Diagnose = (_, _) => diagnoses++;
        provider.RecoverAndPublish(value);
        int reads = provider.ValueReads;
        alerts.Check(provider.Live, settings);
        Assert.Equal(reads, provider.ValueReads);
        Assert.False(alerts.AnyActive); Assert.Empty(alerts.Events); Assert.Equal(0, diagnoses);
    }

    [Fact]
    public void MissingMemorySensorCannotSupplyZeroToLegacyAlertEvaluation()
    {
        using var provider = new MemoryProvider(99, includeMemory: false);
        var alerts = CreateLegacyOnly();
        alerts.Check(provider.Live, new SettingsService(false) { AlertsEnabled = true, MemLoadThreshold = 80 });
        Assert.Equal(0, provider.ValueReads);
        Assert.Empty(alerts.Events); Assert.False(alerts.AnyActive);
    }

    [Fact]
    public void LegacyMemoryAlertConsumesPublishedFrameRatherThanMutableOrPendingProviderValues()
    {
        using var provider = new MemoryProvider(0);
        var alerts = CreateLegacyOnly();
        var settings = new SettingsService(false) { AlertsEnabled = true, MemLoadThreshold = 80 };
        provider.Value = 99;
        int reads = provider.ValueReads;
        alerts.Check(provider.Live, settings); Assert.Empty(alerts.Events);
        Assert.Equal(reads, provider.ValueReads);
        provider.Live.Poll();
        reads = provider.ValueReads;
        alerts.Check(provider.Live, settings); Assert.Empty(alerts.Events);
        Assert.Equal(reads, provider.ValueReads);
        provider.Live.PublishSensorObservations();
        alerts.Check(provider.Live, settings); Assert.Single(alerts.Events);
        Assert.Equal(reads, provider.ValueReads);
        provider.Value = 0; alerts.Check(provider.Live, settings);
        Assert.True(alerts.AnyActive); Assert.Equal(reads, provider.ValueReads);
    }

    [Fact]
    public void StaleMemoryFramePreservesActiveLegacyAlertUntilValidRecovery()
    {
        using var provider = new MemoryProvider(90);
        var alerts = CreateLegacyOnly();
        var settings = new SettingsService(false) { AlertsEnabled = true, MemLoadThreshold = 80 };
        alerts.Check(provider.Live, settings); Assert.Single(alerts.Events);
        provider.ClockOffset = Stopwatch.Frequency * 31;
        int reads = provider.ValueReads;
        alerts.Check(provider.Live, settings);
        Assert.True(alerts.AnyActive); Assert.Single(alerts.Events);
        Assert.Contains("尚未確認恢復", alerts.BannerText); Assert.Equal(reads, provider.ValueReads);
        provider.ClockOffset = 0; provider.RecoverAndPublish(0); alerts.Check(provider.Live, settings);
        Assert.False(alerts.AnyActive);
    }

    [Fact]
    public void FutureMemoryFrameCannotTriggerLegacyAlert()
    {
        using var provider = new MemoryProvider(0);
        var alerts = CreateLegacyOnly();
        provider.ClockOffset = Stopwatch.Frequency * 31; provider.RecoverAndPublish(99);
        provider.ClockOffset = 0;
        alerts.Check(provider.Live, new SettingsService(false) { AlertsEnabled = true, MemLoadThreshold = 80 });
        Assert.Empty(alerts.Events); Assert.False(alerts.AnyActive);
    }

    [Fact]
    public void DisposedMemoryFrameCannotReportLegacyRecoveryOrReadOldCache()
    {
        using var provider = new MemoryProvider(90);
        var alerts = CreateLegacyOnly();
        var settings = new SettingsService(false) { AlertsEnabled = true, MemLoadThreshold = 80 };
        alerts.Check(provider.Live, settings);
        provider.Value = 0; provider.Live.Dispose();
        int reads = provider.ValueReads;
        alerts.Check(provider.Live, settings);
        Assert.True(alerts.AnyActive); Assert.Single(alerts.Events);
        Assert.Contains("尚未確認恢復", alerts.BannerText); Assert.Equal(reads, provider.ValueReads);
    }

    [Fact]
    public void FailedFrameIsStillUnavailableWhenDeliveredThroughOrdinaryCheck()
    {
        using var provider = new MemoryProvider(90);
        var alerts = CreateLegacyOnly();
        var settings = new SettingsService(false) { AlertsEnabled = true, MemLoadThreshold = 80 };
        alerts.Check(provider.Live, settings);
        provider.Value = 0; provider.FailAndPublish();
        int reads = provider.ValueReads;
        alerts.Check(provider.Live, settings);
        Assert.True(alerts.AnyActive); Assert.Single(alerts.Events);
        Assert.Contains("尚未確認恢復", alerts.BannerText); Assert.Equal(reads, provider.ValueReads);
    }

    [Fact]
    public void MasterDisableClearsUnresolvedLegacyMemoryLatchWithoutInventingRecovery()
    {
        using var provider = new MemoryProvider(90);
        var alerts = CreateLegacyOnly();
        var settings = new SettingsService(false) { AlertsEnabled = true, MemLoadThreshold = 80 };
        alerts.Check(provider.Live, settings);
        provider.RecoverAndPublish(null); alerts.Check(provider.Live, settings);
        Assert.True(alerts.AnyActive);
        settings.AlertsEnabled = false; alerts.Check(provider.Live, settings);
        Assert.False(alerts.AnyActive); Assert.Empty(alerts.BannerText); Assert.Single(alerts.Events);
        settings.AlertsEnabled = true; alerts.Check(provider.Live, settings);
        Assert.False(alerts.AnyActive); Assert.Single(alerts.Events);
        provider.RecoverAndPublish(90); alerts.Check(provider.Live, settings);
        Assert.Equal(2, alerts.Events.Count);
    }

    [Fact]
    public void ArbitraryAndLegacyMemoryRulesKeepTheSameFrameAcrossNotificationPublication()
    {
        using var provider = new MemoryProvider(0);
        var custom = CreateRules(provider.Live); var alerts = new AlertService(custom);
        var settings = new SettingsService(false) { AlertsEnabled = true, MemLoadThreshold = 80 };
        custom.Transition += change =>
        {
            if (change.Kind == SensorAlertTransitionKind.Triggered) provider.RecoverAndPublish(0);
        };
        provider.RecoverAndPublish(90); alerts.Check(provider.Live, settings);
        Assert.Equal(0, Assert.Single(provider.Live.CurrentSensorFrame.Readings).Value);
        Assert.Equal(2, alerts.Events.Count);
        Assert.Contains("記憶體負載 90%", alerts.BannerText);
        alerts.Check(provider.Live, settings);
        Assert.False(alerts.AnyActive); Assert.Equal(2, alerts.Events.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LegacyTemperatureUsesThePublishedPollWithoutReadingMutableProviderOrGpuRows(bool gpu)
    {
        using var provider = new TemperatureProvider(gpu, 40);
        var alerts = CreateLegacyOnly(); var settings = TemperatureSettings();
        provider.Value = 90;
        if (gpu) provider.Live.PrimaryGpu!.TempC = 90;
        int reads = provider.ValueReads; alerts.Check(provider.Live, settings);
        Assert.Empty(alerts.Events); Assert.Equal(reads, provider.ValueReads);
        provider.Live.Poll(); reads = provider.ValueReads; alerts.Check(provider.Live, settings);
        Assert.Empty(alerts.Events); Assert.Equal(reads, provider.ValueReads);
        provider.Live.PublishSensorObservations(); alerts.Check(provider.Live, settings);
        Assert.Single(alerts.Events); Assert.True(alerts.AnyActive); Assert.Equal(reads, provider.ValueReads);
        provider.Value = 40;
        if (gpu) provider.Live.PrimaryGpu!.TempC = 40;
        alerts.Check(provider.Live, settings);
        Assert.True(alerts.AnyActive); Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(false, float.NaN)]
    [InlineData(false, float.PositiveInfinity)]
    [InlineData(false, float.NegativeInfinity)]
    [InlineData(false, 0f)]
    [InlineData(false, -1f)]
    [InlineData(false, 131f)]
    [InlineData(false, 255f)]
    [InlineData(true, null)]
    [InlineData(true, float.NaN)]
    [InlineData(true, float.PositiveInfinity)]
    [InlineData(true, float.NegativeInfinity)]
    [InlineData(true, 0f)]
    [InlineData(true, -1f)]
    [InlineData(true, 131f)]
    [InlineData(true, 255f)]
    public void MissingTemperatureKeepsAnActiveAlertVisibleUntilValidHysteresisRecovery(bool gpu, float? value)
    {
        using var provider = new TemperatureProvider(gpu, 90);
        var alerts = CreateLegacyOnly(); var settings = TemperatureSettings();
        int diagnoses = 0; alerts.Diagnose = (_, _) => diagnoses++;
        alerts.Check(provider.Live, settings); Assert.Single(alerts.Events);
        provider.Publish(value); int reads = provider.ValueReads;
        alerts.Check(provider.Live, settings);
        Assert.True(alerts.AnyActive); Assert.Single(alerts.Events); Assert.Equal(reads, provider.ValueReads);
        Assert.Contains((gpu ? "GPU" : "CPU") + " 溫度（本拍無可用讀值；尚未確認恢復）", alerts.BannerText);
        provider.Publish(80); alerts.Check(provider.Live, settings); Assert.True(alerts.AnyActive);
        provider.Publish(77); alerts.Check(provider.Live, settings); Assert.True(alerts.AnyActive); // exact recovery boundary stays active
        provider.Publish(76); alerts.Check(provider.Live, settings); Assert.False(alerts.AnyActive);
        provider.Publish(90); alerts.Check(provider.Live, settings);
        Assert.Equal(2, alerts.Events.Count); Assert.Equal(1, diagnoses); // ten-minute diagnosis cooldown remains
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OrdinaryCheckCannotTriggerTemperatureFromAnUnsuccessfulPoll(bool gpu)
    {
        using var provider = new TemperatureProvider(gpu, 40);
        var alerts = CreateLegacyOnly(); var settings = TemperatureSettings();
        provider.Value = 90; provider.FailAndPublish();
        int reads = provider.ValueReads; alerts.Check(provider.Live, settings);
        Assert.Empty(alerts.Events); Assert.False(alerts.AnyActive); Assert.Equal(reads, provider.ValueReads);
        provider.Publish(90); alerts.Check(provider.Live, settings);
        Assert.Single(alerts.Events); Assert.True(alerts.AnyActive);
    }

    [Theory]
    [InlineData(false, "stale")]
    [InlineData(false, "future")]
    [InlineData(false, "disposed")]
    [InlineData(true, "stale")]
    [InlineData(true, "future")]
    [InlineData(true, "disposed")]
    public void UnavailableTemperatureFramesCannotDismissOrRetriggerAnActiveAlert(bool gpu, string state)
    {
        using var provider = new TemperatureProvider(gpu, 90);
        var alerts = CreateLegacyOnly(); var settings = TemperatureSettings();
        alerts.Check(provider.Live, settings); Assert.Single(alerts.Events);
        if (state == "stale") provider.ClockOffset = Stopwatch.Frequency * 31;
        if (state == "future")
        {
            provider.ClockOffset = Stopwatch.Frequency * 31; provider.Publish(40); provider.ClockOffset = 0;
        }
        provider.Value = 40;
        if (state == "disposed") provider.Live.Dispose();
        int reads = provider.ValueReads; alerts.Check(provider.Live, settings);
        Assert.Single(alerts.Events); Assert.True(alerts.AnyActive); Assert.Equal(reads, provider.ValueReads);
        Assert.Contains("尚未確認恢復", alerts.BannerText);
        if (state != "disposed")
        {
            provider.ClockOffset = 0; provider.Publish(40); alerts.Check(provider.Live, settings);
            Assert.False(alerts.AnyActive);
        }
    }

    [Theory]
    [InlineData(false, "missing-id")]
    [InlineData(false, "duplicate-id")]
    [InlineData(false, "ambiguous-role")]
    [InlineData(true, "missing-id")]
    [InlineData(true, "duplicate-id")]
    [InlineData(true, "ambiguous-role")]
    public void TemperatureAlertDoesNotGuessAnUnidentifiedOrAmbiguousSensor(bool gpu, string variant)
    {
        using var provider = new TemperatureProvider(gpu, 90, variant);
        var alerts = CreateLegacyOnly(); int reads = provider.ValueReads;
        alerts.Check(provider.Live, TemperatureSettings());
        Assert.Empty(alerts.Events); Assert.False(alerts.AnyActive); Assert.Equal(reads, provider.ValueReads);
    }

    [Fact]
    public void TemperatureAlertDoesNotAssignTheLastSocketToTheWholeCpu()
    {
        using var provider = new TemperatureProvider(false, 90, "two-devices");
        var alerts = CreateLegacyOnly(); alerts.Check(provider.Live, TemperatureSettings());
        Assert.Null(provider.Live.CaptureTemperatureSnapshot().CpuC); Assert.Empty(alerts.Events);
    }

    [Fact]
    public void CpuTemperatureFallbackUsesAvailableAbsoluteCoresAndExcludesDistanceToTjMax()
    {
        using var provider = new TemperatureProvider(false, 90, "core-fallback");
        var alerts = CreateLegacyOnly(); var settings = TemperatureSettings();
        Assert.Equal(90, provider.Live.CaptureTemperatureSnapshot().CpuC);
        alerts.Check(provider.Live, settings); Assert.Single(alerts.Events);
        provider.Publish(40); alerts.Check(provider.Live, settings);
        Assert.Equal(40, provider.Live.CaptureTemperatureSnapshot().CpuC); Assert.False(alerts.AnyActive);
    }

    [Fact]
    public void PrimaryGpuTemperatureDoesNotSilentlySwitchToASecondGpuOrItsMutableRow()
    {
        using var provider = new TemperatureProvider(true, null, "two-devices");
        var alerts = CreateLegacyOnly(); Assert.Equal(2, provider.Live.Gpus.Count);
        provider.Live.PrimaryGpu!.TempC = 99;
        int reads = provider.ValueReads; alerts.Check(provider.Live, TemperatureSettings());
        Assert.Null(provider.Live.CaptureTemperatureSnapshot().GpuC); Assert.Empty(alerts.Events);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CustomAndLegacyTemperatureAlertsKeepOneFrameAcrossNotificationPublication(bool gpu)
    {
        using var provider = new TemperatureProvider(gpu, 40);
        var reading = Assert.Single(provider.Live.CurrentSensorFrame.Readings);
        var custom = new SensorAlertService(new SensorAlertStore(Path.Combine(_directory, Guid.NewGuid().ToString("N") + ".json")));
        Assert.True(custom.SaveRule(new SensorAlertRule
        {
            Id = Guid.NewGuid(), Name = "Explicit temperature", SensorId = reading.Id, Unit = "°C",
            Direction = SensorAlertDirection.Above, Threshold = 80, RecoveryThreshold = 70,
            DurationSeconds = 0, CooldownSeconds = 60
        }, out var error), error);
        var alerts = new AlertService(custom); var settings = TemperatureSettings();
        custom.Transition += change => { if (change.Kind == SensorAlertTransitionKind.Triggered) provider.Publish(40); };
        provider.Publish(90); alerts.Check(provider.Live, settings);
        Assert.Equal(40, Assert.Single(provider.Live.CurrentSensorFrame.Readings).Value);
        Assert.Equal(2, alerts.Events.Count); Assert.Contains((gpu ? "GPU" : "CPU") + " 溫度 90°C", alerts.BannerText);
        alerts.Check(provider.Live, settings); Assert.False(alerts.AnyActive); Assert.Equal(2, alerts.Events.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MasterDisableClearsAnUnresolvedTemperatureLatchWithoutClaimingRecovery(bool gpu)
    {
        using var provider = new TemperatureProvider(gpu, 90);
        var alerts = CreateLegacyOnly(); var settings = TemperatureSettings();
        alerts.Check(provider.Live, settings); provider.Publish(null); alerts.Check(provider.Live, settings);
        Assert.True(alerts.AnyActive);
        settings.AlertsEnabled = false; alerts.Check(provider.Live, settings);
        Assert.False(alerts.AnyActive); Assert.Empty(alerts.BannerText); Assert.Single(alerts.Events);
        settings.AlertsEnabled = true; alerts.Check(provider.Live, settings);
        Assert.False(alerts.AnyActive); Assert.Single(alerts.Events);
        provider.Publish(90); alerts.Check(provider.Live, settings); Assert.Equal(2, alerts.Events.Count);
    }

    private static SettingsService TemperatureSettings()
        => new(false) { AlertsEnabled = true, CpuTempThreshold = 80, GpuTempThreshold = 80, MemLoadThreshold = 80 };

    private sealed class TemperatureProvider : IDisposable
    {
        public float? Value;
        public int ValueReads;
        public long ClockOffset;
        private bool _fail;
        public SensorService Live { get; }

        public TemperatureProvider(bool gpu, float? value, string variant = "")
        {
            Value = value;
            string prefix = gpu ? "gpu" : "intelcpu";
            string name = gpu ? "GPU Core" : "CPU Package";
            ISensor Sensor(string label, int index, Func<float?> get, bool missing = false, int device = 0)
                => Fake<ISensor>((method, _) => method.Name switch
                {
                    "get_Name" => label, "get_SensorType" => SensorType.Temperature,
                    "get_Identifier" => missing ? null : new Identifier(prefix, device.ToString(), "temperature", index.ToString()),
                    "get_Value" => Read(get), _ => null
                });
            float? Read(Func<float?> get) { ValueReads++; return get(); }
            IHardware Hardware(int index, ISensor[] sensors) => Fake<IHardware>((method, _) => method.Name switch
            {
                "get_Name" => prefix + index, "get_HardwareType" => gpu ? HardwareType.GpuNvidia : HardwareType.Cpu,
                "get_Identifier" => new Identifier(prefix, index.ToString()), "get_Sensors" => sensors,
                "get_SubHardware" => Array.Empty<IHardware>(),
                "Update" => Invoke(() => { if (_fail) throw new InvalidOperationException("Injected temperature poll failure"); }), _ => null
            });
            var sensors = variant == "core-fallback"
                ? new List<ISensor> { Sensor("CPU Core #1", 0, () => Value - 20), Sensor("CPU Core #2", 1, () => Value),
                    Sensor("Distance to TjMax", 2, () => 125) }
                : new List<ISensor> { Sensor(name, 0, () => Value, variant == "missing-id") };
            if (variant is "duplicate-id" or "ambiguous-role")
                sensors.Add(Sensor(name, variant == "duplicate-id" ? 0 : 1, () => Value));
            var devices = new List<IHardware> { Hardware(0, sensors.ToArray()) };
            if (variant == "two-devices") devices.Add(Hardware(1, [Sensor(name, 0, () => 99, device: 1)]));
            IComputer computer = null!;
            computer = Fake<IComputer>((method, args) => method.Name switch
            {
                "get_Hardware" => devices.ToArray(),
                "Accept" => Invoke(() => ((IVisitor)args![0]!).VisitComputer(computer)),
                "Traverse" => Invoke(() => { foreach (var hardware in devices) ((IVisitor)args![0]!).VisitHardware(hardware); }), _ => null
            });
            Live = new SensorService(computer, () => { }, () => { }, () => Stopwatch.GetTimestamp() + ClockOffset);
        }
        public void Publish(float? value) { _fail = false; Value = value; Live.Refresh(); }
        public void FailAndPublish()
        {
            _fail = true; Assert.Throws<InvalidOperationException>(Live.Poll); Live.PublishSensorObservations();
        }
        public void Dispose() => Live.Dispose();
    }

    private AlertService CreateLegacyOnly()
        => new(new SensorAlertService(new SensorAlertStore(
            Path.Combine(_directory, Guid.NewGuid().ToString("N") + ".json"))));

    private SensorAlertService CreateRules(SensorService live)
    {
        var reading = Assert.Single(live.CurrentSensorFrame.Readings);
        var custom = new SensorAlertService(new SensorAlertStore(Path.Combine(_directory, Guid.NewGuid().ToString("N") + ".json")));
        Assert.True(custom.SaveRule(new SensorAlertRule
        {
            Id = Guid.NewGuid(), Name = "Explicit memory rule", SensorId = reading.Id, Unit = reading.Unit,
            Direction = SensorAlertDirection.Above, Threshold = 80, RecoveryThreshold = 70, DurationSeconds = 0, CooldownSeconds = 60
        }, out var error), error);
        return custom;
    }

    private sealed class MemoryProvider : IDisposable
    {
        public float? Value;
        public int ValueReads;
        public long ClockOffset;
        private bool _fail;
        public SensorService Live { get; }
        public MemoryProvider(float value, bool includeMemory = true)
        {
            Value = value;
            var sensor = Fake<ISensor>((method, _) => method.Name switch
            {
                "get_Name" => "Memory", "get_SensorType" => SensorType.Load,
                "get_Identifier" => new Identifier("ram", "load", "0"), "get_Value" => ReadValue(), _ => null
            });
            var hardware = Fake<IHardware>((method, _) => method.Name switch
            {
                "get_Name" => "Memory", "get_HardwareType" => HardwareType.Memory,
                "get_Identifier" => new Identifier("ram"), "get_Sensors" => includeMemory ? new[] { sensor } : Array.Empty<ISensor>(),
                "get_SubHardware" => Array.Empty<IHardware>(),
                "Update" => Invoke(() => { if (_fail) throw new InvalidOperationException("Injected whole-poll failure"); }), _ => null
            });
            IComputer computer = null!;
            computer = Fake<IComputer>((method, args) => method.Name switch
            {
                "get_Hardware" => new[] { hardware },
                "Accept" => Invoke(() => ((IVisitor)args![0]!).VisitComputer(computer)),
                "Traverse" => Invoke(() => ((IVisitor)args![0]!).VisitHardware(hardware)), _ => null
            });
            Live = new SensorService(computer, () => { }, () => { }, () => Stopwatch.GetTimestamp() + ClockOffset);
        }
        private float? ReadValue() { ValueReads++; return Value; }
        public void FailAndPublish()
        {
            _fail = true; Assert.Throws<InvalidOperationException>(Live.Poll); Live.PublishSensorObservations();
            Assert.All(Live.CurrentSensorFrame.Readings, r => Assert.False(r.IsUsable));
        }
        public void RecoverAndPublish(float? value) { _fail = false; Value = value; Live.Refresh(); }
        public void Dispose() => Live.Dispose();
    }
    private static object? Invoke(Action action) { action(); return null; }
    private static T Fake<T>(Func<MethodInfo, object?[]?, object?> invoke) where T : class
    {
        var proxy = DispatchProxy.Create<T, FailedAlertProxy>();
        ((FailedAlertProxy)(object)proxy).Handler = invoke; return proxy;
    }
    public class FailedAlertProxy : DispatchProxy
    {
        public Func<MethodInfo, object?[]?, object?> Handler = null!;
        protected override object? Invoke(MethodInfo? method, object?[]? args) => Handler(method!, args);
    }
}

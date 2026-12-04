using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using LibreHardwareMonitor.Hardware;
using Xunit;

namespace XinSpect.Tests;

public sealed class SensorObservationTests
{
    private static SensorReading Reading(string id, double? value, FactAvailability state = FactAvailability.Present)
        => new(id, "gpu/0", "GPU", "Temperature", "溫度", "°C", value, state, FactTrustLevel.Reported,
            "Injected", DateTimeOffset.UtcNow, null, "來源更新時間未知");
    private static SensorFrame Frame(long sequence, params SensorReading[] readings)
        => new(sequence, Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow, readings);
    private static void Add(SensorStatisticsService stats, SensorFrame frame)
        => stats.Add(frame, Stopwatch.GetTimestamp(), TimeSpan.FromSeconds(5));

    [Fact]
    public void StatisticsUseEachDistinctFrameOnceAndSeparateIdenticalLabelsByIdentity()
    {
        var stats = new SensorStatisticsService();
        var first = Frame(1, Reading("gpu0/temp", 40), Reading("gpu1/temp", 80) with { DeviceId = "gpu/1" });
        Add(stats, first); Add(stats, first);
        Add(stats, Frame(2, Reading("gpu0/temp", 60), Reading("gpu1/temp", 100) with { DeviceId = "gpu/1" }));
        Assert.Equal(new SensorStatistics(2, 40, 60, 50, "°C", "gpu/0"), stats.Values["gpu0/temp"]);
        Assert.Equal(90, stats.Values["gpu1/temp"].Average);
    }

    [Fact]
    public void UnknownNonfiniteMissingStaleAndAmbiguousValuesNeverEnterStatistics()
    {
        var stats = new SensorStatisticsService();
        Add(stats, Frame(1, Reading("unknown", 1.3, FactAvailability.Unknown), Reading("nan", double.NaN),
            Reading("infinity", double.PositiveInfinity), Reading("missing", null),
            Reading("speculative", 70) with { Trust = FactTrustLevel.Speculative },
            Reading("duplicate", 10), Reading("duplicate", 50)));
        var stale = Frame(2, Reading("stale", 90));
        stats.Add(stale, stale.CapturedTimestamp + Stopwatch.Frequency * 6, TimeSpan.FromSeconds(5));
        Assert.Empty(stats.Values);
        Add(stats, Frame(3, Reading("real-zero", 0) with { Unit = "%" }));
        Assert.Equal(0, stats.Values["real-zero"].Average);
    }

    [Fact]
    public void ResetDoesNotReuseCurrentFrameAndChangedUnitsResetIncompatibleSeries()
    {
        var stats = new SensorStatisticsService();
        var first = Frame(1, Reading("s", 50));
        Add(stats, first); stats.Reset(1); Add(stats, first);
        Assert.Empty(stats.Values);
        Add(stats, Frame(2, Reading("s", 70)));
        Add(stats, Frame(3, Reading("s", 1.2) with { Unit = "V" }));
        Assert.Equal(new SensorStatistics(1, 1.2, 1.2, 1.2, "V", "gpu/0"), stats.Values["s"]);
        Add(stats, Frame(4, Reading("s", 100) with { Unit = "V", DeviceId = "gpu/1" }));
        Assert.Equal(1, stats.Values["s"].Count);
    }

    [Fact]
    public void FreshnessUsesMonotonicTimeAndRejectsFutureOrEmptyFrames()
    {
        var frame = Frame(1, Reading("s", 0));
        Assert.True(frame.IsFresh(frame.CapturedTimestamp, TimeSpan.FromSeconds(1)));
        Assert.False(frame.IsFresh(frame.CapturedTimestamp - 1, TimeSpan.FromSeconds(1)));
        Assert.False(frame.IsFresh(frame.CapturedTimestamp + Stopwatch.Frequency * 2, TimeSpan.FromSeconds(1)));
        Assert.False(SensorFrame.Empty.IsFresh(Stopwatch.GetTimestamp(), TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void ProductionPollPublishesNumericIdentityAndFailureDoesNotAverageOldProviderCache()
    {
        float value = 40;
        bool fail = false;
        var sensor = Fake<ISensor>((method, _) => method.Name switch
        {
            "get_Name" => "GPU Core", "get_SensorType" => SensorType.Temperature,
            "get_Identifier" => new Identifier("gpu", "0", "temperature", "0"), "get_Value" => value,
            _ => null,
        });
        var hardware = Fake<IHardware>((method, _) => method.Name switch
        {
            "get_Name" => "GPU", "get_HardwareType" => HardwareType.GpuNvidia,
            "get_Identifier" => new Identifier("gpu", "0"), "get_Sensors" => new[] { sensor },
            "get_SubHardware" => Array.Empty<IHardware>(),
            "Update" => Run(() => { if (fail) throw new InvalidOperationException("Injected read failure"); }),
            _ => null,
        });
        IComputer computer = null!;
        computer = Fake<IComputer>((method, args) => method.Name switch
        {
            "get_Hardware" => new[] { hardware },
            "Accept" => Run(() => ((IVisitor)args![0]!).VisitComputer(computer)),
            "Traverse" => Run(() => ((IVisitor)args![0]!).VisitHardware(hardware)),
            _ => null,
        });
        using var service = new SensorService(computer, () => { }, () => { });
        var row = Assert.Single(service.AllSensors);
        Assert.Equal("lhm:/gpu/0/temperature/0", row.Id);
        Assert.Equal(1, row.SampleCount);
        value = 60; service.Refresh();
        var successfulFrame = service.CurrentSensorFrame;
        Assert.Equal(2, row.SampleCount);
        Assert.Equal("50 °C", row.AverageText);
        service.Publish(); Assert.Equal(2, row.SampleCount);
        fail = true;
        Assert.Throws<InvalidOperationException>(service.Poll);
        service.PublishSensorObservations();
        Assert.Null(row.NumericValue);
        Assert.Equal("—", row.ValueText);
        Assert.Equal(2, row.SampleCount);
        Assert.Equal(60, Assert.Single(successfulFrame.Readings).Value);
        Assert.Equal(FactAvailability.ReadError, Assert.Single(service.CurrentSensorFrame.Readings).Availability);
        fail = false; service.ResetSensorStatistics(); service.Publish();
        Assert.Equal(0, row.SampleCount);
        value = 80; service.Refresh();
        Assert.Equal(1, row.SampleCount);
        Assert.Equal("80 °C", row.AverageText);
        service.Dispose();
        Assert.All(service.CurrentSensorFrame.Readings, r => Assert.False(r.IsUsable));
    }

    [Fact]
    public void GlobalTrustedRaplCannotApproveAnyLhmCpuPowerOrItsUnchangedCache()
    {
        // This sets only a cached test verdict, never invokes the diagnostic or any load.
        var field = typeof(RaplEnergyGate).GetField("_result", BindingFlags.Static | BindingFlags.NonPublic)!;
        object? original = field.GetValue(null);
        try
        {
            field.SetValue(null, new RaplProbeResult(RaplGateVerdict.Trusted, "Injected unrelated counter success", 42));
            var sensors = new[]
            {
                TestSensor("CPU Package", SensorType.Power, new Identifier("intelcpu", "0", "power", "0"), () => 90),
                TestSensor("CPU Cores", SensorType.Power, new Identifier("intelcpu", "0", "power", "1"), () => 45),
                TestSensor("DRAM", SensorType.Power, new Identifier("intelcpu", "0", "power", "2"), () => 10),
            };
            var hardware = TestHardware(new Identifier("intelcpu", "0"), "CPU", sensors, () => { }, HardwareType.Cpu);
            using var service = new SensorService(TestComputer(hardware), () => { }, () => { });
            service.Refresh(); // Update returns normally but the provider retains all three prior values.
            Assert.Equal(3, service.AllSensors.Count);
            Assert.All(service.AllSensors, row =>
            {
                Assert.Equal(FactAvailability.Unknown, row.Reading!.Availability);
                Assert.NotNull(row.Reading.Value);
                Assert.Null(row.NumericValue);
                Assert.Equal(0, row.SampleCount);
                Assert.Contains("未綁定此感測器", row.Reading.Reason);
            });
            var facts = new BottleneckFacts(); BottleneckFactsCollector.CollectLiveCpu(service, facts);
            Assert.Null(facts.CpuPowerW); Assert.Null(service.CaptureCpuElectricalSnapshot().PowerW);
            var history = new float[HistoryMetrics.Count]; HistoryMetrics.Read(service, history);
            Assert.Equal(0, history[HistoryMetrics.CpuPower]);
        }
        finally { field.SetValue(null, original); }
    }

    [Fact]
    public void DuplicateSensorIdsRetainEachRowsOwnRawValueAndDeviceEvidence()
    {
        var duplicate = new Identifier("duplicate", "temperature", "0");
        var one = TestHardware(new Identifier("gpu", "0"), "GPU one",
            [TestSensor("GPU Core", SensorType.Temperature, duplicate, () => 40)], () => { });
        var two = TestHardware(new Identifier("gpu", "1"), "GPU two",
            [TestSensor("GPU Core", SensorType.Temperature, duplicate, () => 80)], () => { });
        using var service = new SensorService(TestComputer(one, two), () => { }, () => { });
        Assert.Equal(2, service.AllSensors.Count);
        var first = service.AllSensors[0]; var second = service.AllSensors[1];
        Assert.Equal(40, first.Reading!.Value); Assert.Equal(80, second.Reading!.Value);
        Assert.Equal("40 °C（未確認）", first.ValueText);
        Assert.Equal("80 °C（未確認）", second.ValueText);
        Assert.All(service.AllSensors, row =>
        {
            Assert.Equal(row.DeviceId, row.Reading!.DeviceId);
            Assert.Equal(row.DeviceName, row.Reading.DeviceName);
            Assert.Equal(FactAvailability.Unknown, row.Reading.Availability);
            Assert.Null(row.NumericValue); Assert.Equal(0, row.SampleCount);
            Assert.Contains("識別碼重複", row.Reading.Reason);
        });
    }

    [Fact]
    public void SlowTailProviderCannotRenewEarlierSensorFreshnessOrBackdateReadAtUtc()
    {
        long now = Stopwatch.GetTimestamp();
        bool slow = false;
        var one = TestHardware(new Identifier("gpu", "0"), "GPU one",
            [TestSensor("GPU Core", SensorType.Temperature, new Identifier("gpu", "0", "temperature", "0"), () => 40)], () => { });
        var two = TestHardware(new Identifier("gpu", "1"), "GPU two",
            [TestSensor("GPU Core", SensorType.Temperature, new Identifier("gpu", "1", "temperature", "0"), () => 80)],
            () => { if (slow) now += 35 * Stopwatch.Frequency; });
        using var service = new SensorService(TestComputer(one, two), () => { }, () => { }, () => now);
        Assert.All(service.AllSensors, row => Assert.Equal(1, row.SampleCount));
        now += Stopwatch.Frequency;
        long started = now;
        var beforeRead = DateTimeOffset.UtcNow;
        slow = true; service.Refresh();
        var afterRead = DateTimeOffset.UtcNow;
        var frame = service.CurrentSensorFrame;
        Assert.Equal(started, frame.CapturedTimestamp);
        Assert.False(frame.IsFresh(now, TimeSpan.FromSeconds(30)));
        Assert.InRange(frame.ReadAtUtc, beforeRead, afterRead);
        Assert.All(service.AllSensors, row => Assert.Equal(1, row.SampleCount));
        Assert.All(frame.Readings, reading =>
        {
            Assert.Equal(frame.ReadAtUtc, reading.ReadAtUtc);
            Assert.Null(reading.SourceUpdatedAtUtc);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOrDuplicateIdentityNeverOverwritesProviderReadError(bool missingIdentity)
    {
        bool fail = false;
        Identifier? id = missingIdentity ? null : new Identifier("duplicate", "temperature", "0");
        var hardware = TestHardware(new Identifier("gpu", "0"), "GPU",
            [TestSensor("GPU Core", SensorType.Temperature, id, () => 40),
                TestSensor("GPU Hot Spot", SensorType.Temperature, id, () => 80)],
            () => { if (fail) throw new InvalidOperationException("Injected poll failure"); });
        using var service = new SensorService(TestComputer(hardware), () => { }, () => { });
        fail = true;
        Assert.Throws<InvalidOperationException>(service.Poll);
        service.PublishSensorObservations();
        Assert.All(service.AllSensors, row =>
        {
            Assert.Equal(FactAvailability.ReadError, row.Reading!.Availability);
            Assert.Null(row.Reading.Value); Assert.Null(row.NumericValue);
            Assert.Contains("provider 輪詢失敗", row.Reading.Reason);
            Assert.Contains(missingIdentity ? "識別碼不可讀" : "識別碼重複", row.Reading.Reason);
        });
    }

    [Fact]
    public void MissingIdentityDiagnosticAlsoSurvivesAnIndividualValueGetterFailure()
    {
        bool fail = false;
        var hardware = TestHardware(new Identifier("gpu", "0"), "GPU",
            [TestSensor("GPU Core", SensorType.Temperature, null,
                () => fail ? throw new InvalidOperationException("Injected Value getter failure") : 40)], () => { });
        using var service = new SensorService(TestComputer(hardware), () => { }, () => { });
        fail = true; service.Poll(); service.PublishSensorObservations();
        var reading = Assert.Single(service.CurrentSensorFrame.Readings);
        Assert.Equal(FactAvailability.ReadError, reading.Availability);
        Assert.Null(reading.Value);
        Assert.Contains("來源讀取失敗：InvalidOperationException", reading.Reason);
        Assert.Contains("識別碼不可讀", reading.Reason);
    }

    [Fact]
    public void SelectionsPersistOnlyStableBoundedDistinctIdsWithoutWritingTestUserSettings()
    {
        var settings = new SettingsService(false);
        settings.SetSensorLogSelection(["lhm:/gpu/0/temp/0", "lhm:/gpu/0/temp/0", "session/temporary", "", new string('x', 513)]);
        Assert.Equal(new[] { "lhm:/gpu/0/temp/0" }, settings.SensorLogSelection);
    }

    [Fact]
    public void MemoryDiagnosisPreservesRealZeroAndCompletePhysicalCapacity()
    {
        using var provider = new DiagnosticMemoryProvider();
        int reads = provider.ValueReads;
        var facts = provider.Collect();
        Assert.Equal(0, facts.MemLoad);
        Assert.Equal(32, facts.MemTotalGb);
        Assert.Equal(reads, provider.ValueReads);
        var report = BottleneckAnalyzer.Analyze(facts);
        Assert.Contains("用了 1 類", report.Confidence);
        Assert.DoesNotContain(report.Unknowns, x => x.Contains("缺少有效的記憶體使用率"));
    }

    [Theory]
    [InlineData("load")]
    [InlineData("used")]
    [InlineData("available")]
    public void MemoryDiagnosisDoesNotSubstituteZeroOrPartialTotalForMissingSensor(string missing)
    {
        using var provider = new DiagnosticMemoryProvider(omit: missing);
        var facts = provider.Collect();
        Assert.Equal(missing == "load" ? null : (double?)0, facts.MemLoad);
        Assert.Equal(missing == "load" ? (double?)32 : null, facts.MemTotalGb);
        if (missing == "load")
            Assert.Contains(BottleneckAnalyzer.Analyze(facts).Unknowns, x => x.Contains("缺少有效的記憶體使用率"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(-1f)]
    [InlineData(101f)]
    public void MemoryDiagnosisRejectsInvalidPublishedLoadWithoutLosingValidCapacity(float? load)
    {
        using var provider = new DiagnosticMemoryProvider();
        provider.Load = load; provider.Live.Refresh();
        int reads = provider.ValueReads;
        var facts = provider.Collect();
        Assert.Null(facts.MemLoad); Assert.Equal(32, facts.MemTotalGb);
        Assert.Equal(reads, provider.ValueReads);
        Assert.Contains("用了 0 類", BottleneckAnalyzer.Analyze(facts).Confidence);
    }

    [Theory]
    [InlineData(-1f, 24f, null)]
    [InlineData(float.NaN, 24f, null)]
    [InlineData(8f, float.PositiveInfinity, null)]
    [InlineData(null, 24f, null)]
    [InlineData(8f, null, null)]
    [InlineData(0f, 0f, null)]
    [InlineData(0f, 32f, 32.0)]
    [InlineData(32f, 0f, 32.0)]
    public void MemoryDiagnosisNeedsTwoValidCapacityPartsAndPreservesKnownZeroPart(
        float? used, float? available, double? total)
    {
        using var provider = new DiagnosticMemoryProvider();
        provider.Used = used; provider.Available = available; provider.Live.Refresh();
        var facts = provider.Collect();
        Assert.Equal(total, facts.MemTotalGb);
        Assert.Equal(0, facts.MemLoad);
    }

    [Fact]
    public void MemoryDiagnosisRejectsFailedPollCacheAndAcceptsActualRecovery()
    {
        using var provider = new DiagnosticMemoryProvider();
        provider.Load = 99; provider.Live.Refresh();
        Assert.Equal(99, provider.Collect().MemLoad);
        provider.Load = 0; provider.Fail = true;
        Assert.Throws<InvalidOperationException>(provider.Live.Poll);
        provider.Live.PublishSensorObservations();
        int reads = provider.ValueReads;
        var facts = provider.Collect();
        Assert.Null(facts.MemLoad); Assert.Null(facts.MemTotalGb);
        Assert.Equal(reads, provider.ValueReads);
        Assert.All(provider.Live.CurrentSensorFrame.Readings, r => Assert.Equal(FactAvailability.ReadError, r.Availability));
        provider.Fail = false; provider.Live.Refresh();
        Assert.Equal(0, provider.Collect().MemLoad); Assert.Equal(32, provider.Collect().MemTotalGb);
    }

    [Fact]
    public void MemoryDiagnosisClearsDisposedOrMissingServiceFacts()
    {
        using var provider = new DiagnosticMemoryProvider();
        provider.Live.Dispose();
        var facts = provider.Collect();
        Assert.Null(facts.MemLoad); Assert.Null(facts.MemTotalGb);
        facts.MemLoad = 99; facts.MemTotalGb = 64;
        BottleneckFactsCollector.CollectLiveMemory(null, facts);
        Assert.Null(facts.MemLoad); Assert.Null(facts.MemTotalGb);
    }

    [Fact]
    public void MemoryDiagnosisRejectsStaleAndFutureFramesUsingTheInjectedMonotonicClock()
    {
        using var provider = new DiagnosticMemoryProvider();
        long captured = provider.Live.CurrentSensorFrame.CapturedTimestamp;
        provider.Now = captured + Stopwatch.Frequency * 31;
        Assert.Null(provider.Collect().MemLoad); Assert.Null(provider.Collect().MemTotalGb);
        provider.Now = captured - 1;
        Assert.Null(provider.Collect().MemLoad); Assert.Null(provider.Collect().MemTotalGb);
        provider.Now = captured + Stopwatch.Frequency * 30;
        Assert.Equal(0, provider.Collect().MemLoad); Assert.Equal(32, provider.Collect().MemTotalGb);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MemoryDiagnosisRejectsDuplicateIdentityAndAmbiguousRoleWithDistinctIds(bool sameId)
    {
        using var provider = new DiagnosticMemoryProvider(duplicateLoad: sameId);
        var facts = provider.Collect();
        Assert.Null(facts.MemLoad); Assert.Equal(32, facts.MemTotalGb);
    }

    [Fact]
    public void MemoryDiagnosisCannotPromoteSessionOnlyIdentityToNumericEvidence()
    {
        using var provider = new DiagnosticMemoryProvider(unknownLoadIdentity: true);
        var facts = provider.Collect();
        Assert.Null(facts.MemLoad); Assert.Equal(32, facts.MemTotalGb);
        Assert.Contains(provider.Live.CurrentSensorFrame.Readings, r => r.Name == "Memory"
            && r.Availability == FactAvailability.Unknown && r.Reason.Contains("識別碼不可讀"));
    }

    [Fact]
    public void MemoryDiagnosisDoesNotSilentlyPickLastOfMultipleMemoryProviders()
    {
        using var provider = new DiagnosticMemoryProvider(secondDevice: true);
        Assert.Null(provider.Collect().MemLoad); Assert.Null(provider.Collect().MemTotalGb);
    }

    [Fact]
    public void MemoryDiagnosisDoesNotUseVirtualMemorySensorsAsPhysicalMemory()
    {
        using var provider = new DiagnosticMemoryProvider(virtualOnly: true);
        Assert.Null(provider.Collect().MemLoad); Assert.Null(provider.Collect().MemTotalGb);
    }

    [Fact]
    public void MemoryDiagnosisUsesOnlyOnePublishedFrameWithoutReadingMutableProviderValues()
    {
        using var provider = new DiagnosticMemoryProvider();
        provider.Load = 90; provider.Used = 16; provider.Available = 48;
        int reads = provider.ValueReads;
        Assert.Equal(0, provider.Collect().MemLoad); Assert.Equal(32, provider.Collect().MemTotalGb);
        Assert.Equal(reads, provider.ValueReads);
        provider.Live.Poll();
        reads = provider.ValueReads;
        Assert.Equal(0, provider.Collect().MemLoad); Assert.Equal(32, provider.Collect().MemTotalGb);
        provider.Live.PublishSensorObservations();
        Assert.Equal(90, provider.Collect().MemLoad); Assert.Equal(64, provider.Collect().MemTotalGb);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Fact]
    public void MemoryHistoriesUsePublishedFrameWithoutReadingMutableOrPendingProviderCache()
    {
        using var provider = new DiagnosticMemoryProvider();
        var history = new MetricHistory(5);
        var values = new float[HistoryMetrics.Count];
        void Check(float load, float used)
        {
            int reads = provider.ValueReads;
            HistoryMetrics.Read(provider.Live, values);
            MetricsPump.PushMemoryHistory(provider.Live, history);
            Assert.Equal(load, values[HistoryMetrics.MemLoad]);
            Assert.Equal(used, values[HistoryMetrics.MemUsedGB]);
            Assert.True(history.HasData); Assert.Equal(load, history.Current);
            Assert.Equal(reads, provider.ValueReads);
        }
        provider.Load = 90; provider.Used = 16; provider.Available = 48;
        Check(0, 8);
        provider.Live.Poll();
        Check(0, 8);
        provider.Live.PublishSensorObservations();
        Check(90, 16);
        Assert.Equal(new double[] { 0, 0, 90 }, history.Snapshot());
    }

    [Theory]
    [InlineData("load", 0f, 8f, false)]
    [InlineData("used", 25f, 0f, true)]
    [InlineData("available", 25f, 8f, true)]
    public void MemoryHistoriesKeepValidPartsWhenAnotherPhysicalMemorySensorIsMissing(
        string missing, float expectedLoad, float expectedUsed, bool hasLoad)
    {
        using var provider = new DiagnosticMemoryProvider(omit: missing);
        provider.Load = 25; provider.Live.Refresh();
        int reads = provider.ValueReads;
        var values = new float[HistoryMetrics.Count]; var history = new MetricHistory(5);
        HistoryMetrics.Read(provider.Live, values);
        MetricsPump.PushMemoryHistory(provider.Live, history);
        var memory = provider.Live.CaptureMemorySnapshot();
        Assert.Equal(expectedLoad, values[HistoryMetrics.MemLoad]);
        Assert.Equal(expectedUsed, values[HistoryMetrics.MemUsedGB]);
        Assert.Equal(hasLoad, history.HasData);
        Assert.Equal(missing == "used" ? null : (double?)8, memory.UsedGb);
        Assert.Equal(missing == "available" ? null : (double?)24, memory.AvailableGb);
        Assert.Equal(missing == "load" ? (double?)32 : null, memory.TotalGb);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(null, 8f, 24f, 0f, 8f, false)]
    [InlineData(float.NaN, 8f, 24f, 0f, 8f, false)]
    [InlineData(101f, 8f, 24f, 0f, 8f, false)]
    [InlineData(25f, null, 24f, 25f, 0f, true)]
    [InlineData(25f, -1f, 24f, 25f, 0f, true)]
    [InlineData(25f, float.PositiveInfinity, 24f, 25f, 0f, true)]
    [InlineData(25f, 8f, null, 25f, 8f, true)]
    [InlineData(25f, 8f, -1f, 25f, 8f, true)]
    [InlineData(0f, 0f, 32f, 0f, 0f, true)]
    public void MemoryHistoriesApplyObservationValidityAndPreserveActualZero(
        float? load, float? used, float? available, float expectedLoad, float expectedUsed, bool hasLoad)
    {
        using var provider = new DiagnosticMemoryProvider();
        provider.Load = load; provider.Used = used; provider.Available = available; provider.Live.Refresh();
        int reads = provider.ValueReads;
        var values = new float[HistoryMetrics.Count]; var history = new MetricHistory(5);
        HistoryMetrics.Read(provider.Live, values);
        MetricsPump.PushMemoryHistory(provider.Live, history);
        Assert.Equal(expectedLoad, values[HistoryMetrics.MemLoad]);
        Assert.Equal(expectedUsed, values[HistoryMetrics.MemUsedGB]);
        Assert.Equal(hasLoad, history.HasData);
        Assert.Equal(hasLoad ? $"{expectedLoad:0} %" : "—", history.CurrentText);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData("stale")]
    [InlineData("future")]
    [InlineData("disposed")]
    public void MemoryHistoriesRejectUnusableFrameEvenWhenScalarCacheRetainsHighValues(string state)
    {
        using var provider = new DiagnosticMemoryProvider();
        provider.Load = 90; provider.Used = 16; provider.Live.Refresh();
        long captured = provider.Live.CurrentSensorFrame.CapturedTimestamp;
        if (state == "stale") provider.Now = captured + Stopwatch.Frequency * 31;
        else if (state == "future") provider.Now = captured - 1;
        else provider.Live.Dispose();
        int reads = provider.ValueReads;
        var values = new float[HistoryMetrics.Count]; var history = new MetricHistory(5);
        HistoryMetrics.Read(provider.Live, values);
        MetricsPump.PushMemoryHistory(provider.Live, history);
        Assert.Equal(0, values[HistoryMetrics.MemLoad]); Assert.Equal(0, values[HistoryMetrics.MemUsedGB]);
        Assert.False(history.HasData); Assert.Equal("—", history.CurrentText);
        var memory = provider.Live.CaptureMemorySnapshot();
        Assert.Null(memory.UsedGb); Assert.Null(memory.AvailableGb);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Fact]
    public void FailedPollPublicationAdvancesMissingMemorySlotWithoutDilutingStatistics()
    {
        using var provider = new DiagnosticMemoryProvider();
        provider.Load = 90; provider.Live.Refresh();
        var history = new MetricHistory(5);
        MetricsPump.PushMemoryHistory(provider.Live, history);
        provider.Load = 0; provider.Used = 0; provider.Available = 32; provider.Fail = true;
        Assert.Throws<InvalidOperationException>(provider.Live.Poll);
        int reads = provider.ValueReads;
        MetricsPump.PublishFailedMemoryHistory(provider.Live, history);
        Assert.Equal(reads, provider.ValueReads);
        Assert.Equal(new double[] { 90, 0 }, history.Snapshot());
        Assert.Equal("—", history.CurrentText);
        Assert.Equal(90, history.Min); Assert.Equal(90, history.Avg); Assert.Equal(90, history.Max);
        var values = new float[HistoryMetrics.Count];
        HistoryMetrics.Read(provider.Live, values);
        Assert.Equal(0, values[HistoryMetrics.MemLoad]); Assert.Equal(0, values[HistoryMetrics.MemUsedGB]);
        provider.Fail = false; provider.Live.Refresh();
        MetricsPump.PushMemoryHistory(provider.Live, history);
        Assert.Equal("0 %", history.CurrentText); Assert.Equal(45, history.Avg); Assert.Equal(0, history.Min);
    }

    [Theory]
    [InlineData("missing-id", 8f)]
    [InlineData("duplicate-id", 8f)]
    [InlineData("ambiguous-role", 8f)]
    [InlineData("multiple-devices", 0f)]
    [InlineData("virtual-only", 0f)]
    public void MemoryHistoriesRejectUnidentifiedOrAmbiguousPhysicalSource(string kind, float expectedUsed)
    {
        using var provider = new DiagnosticMemoryProvider(
            duplicateLoad: kind == "duplicate-id" ? true : kind == "ambiguous-role" ? false : null,
            unknownLoadIdentity: kind == "missing-id", secondDevice: kind == "multiple-devices",
            virtualOnly: kind == "virtual-only");
        provider.Load = 90; provider.Live.Refresh();
        int reads = provider.ValueReads;
        var values = new float[HistoryMetrics.Count]; var history = new MetricHistory(5);
        HistoryMetrics.Read(provider.Live, values);
        MetricsPump.PushMemoryHistory(provider.Live, history);
        Assert.Equal(0, values[HistoryMetrics.MemLoad]);
        Assert.Equal(expectedUsed, values[HistoryMetrics.MemUsedGB]);
        Assert.False(history.HasData); Assert.Equal("—", history.CurrentText);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Fact]
    public void MemoryHistoryStoreSamplesPublishedValuesAndRetainsV2DiskLayout()
    {
        using var provider = new DiagnosticMemoryProvider();
        provider.Load = 75; provider.Used = 12; provider.Live.Refresh();
        string directory = Path.Combine(Path.GetTempPath(), "XinSpect-memory-history-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var store = new HistoryStore(directory))
            {
                provider.Load = 99; provider.Used = 16; // no published poll, not a new observation
                int reads = provider.ValueReads;
                store.Sample(provider.Live);
                Assert.Equal(reads, provider.ValueReads);
            }
            using var loaded = new HistoryStore(directory);
            Assert.Equal(1, loaded.MinuteCount);
            var series = loaded.Query(DateTime.UtcNow.AddMinutes(-2), DateTime.UtcNow.AddMinutes(1));
            Assert.Single(series.Times);
            Assert.Equal(75, series.A(0, HistoryMetrics.MemLoad));
            Assert.Equal(12, series.A(0, HistoryMetrics.MemUsedGB));
            var bytes = File.ReadAllBytes(loaded.FilePath);
            Assert.Equal(2, BitConverter.ToInt32(bytes, 4));
            Assert.Equal(16 + 8 + 13 * 12, bytes.Length);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void LegacyMemoryPropertiesAndLabelsUsePublishedValuesWithoutReadingMutableCache()
    {
        using var provider = new DiagnosticMemoryProvider();
        void Check(double load, double used, double available, double total)
        {
            int reads = provider.ValueReads;
            Assert.Equal(load, provider.Live.MemLoad);
            Assert.Equal(load, provider.Live.MemLoadValue); Assert.True(provider.Live.HasMemLoad);
            Assert.Equal(used, provider.Live.MemUsedGB); Assert.Equal(available, provider.Live.MemAvailGB);
            Assert.Equal(used, provider.Live.MemUsedGBValue); Assert.Equal(available, provider.Live.MemAvailGBValue);
            Assert.Equal(total, provider.Live.MemTotalGB);
            Assert.Equal(total, provider.Live.MemTotalGBValue);
            Assert.Equal($"{load:0} %", provider.Live.MemLoadText);
            Assert.Equal($"{used:0.0} / {total:0.0} GB", provider.Live.MemUsageText);
            Assert.Equal(Health.Load(load), provider.Live.MemLoadSeverity);
            Assert.Equal(reads, provider.ValueReads);
        }
        provider.Load = 98; provider.Used = 16; provider.Available = 48;
        Check(0, 8, 24, 32);
        provider.Live.Poll(); Check(0, 8, 24, 32);
        provider.Live.PublishSensorObservations(); Check(98, 16, 48, 64);
    }

    [Theory]
    [InlineData("load")]
    [InlineData("used")]
    [InlineData("available")]
    public void MemoryPresentationDoesNotTurnMissingLoadIntoGoodOrPartialCapacityIntoTotal(string missing)
    {
        using var provider = new DiagnosticMemoryProvider(omit: missing);
        provider.Load = 25; provider.Live.Refresh();
        int reads = provider.ValueReads;
        bool hasLoad = missing != "load", hasTotal = missing == "load";
        Assert.Equal(hasLoad ? "25 %" : "—", provider.Live.MemLoadText);
        Assert.Equal(hasLoad ? (double?)25 : null, provider.Live.MemLoadValue);
        Assert.Equal(hasLoad, provider.Live.HasMemLoad);
        Assert.Equal(hasTotal ? (double?)32 : null, provider.Live.MemTotalGBValue);
        Assert.Equal(hasLoad ? Severity.Good : Severity.Neutral, provider.Live.MemLoadSeverity);
        Assert.Equal(hasTotal ? 32 : 0, provider.Live.MemTotalGB);
        Assert.Equal(hasTotal ? "8.0 / 32.0 GB" : "—", provider.Live.MemUsageText);
        var report = new HealthReport(); report.Update(provider.Live, Array.Empty<VolumeInfo>());
        var memory = Assert.Single(report.Items, i => i.Label == "記憶體負載");
        Assert.Equal(provider.Live.MemLoadText, memory.ValueText);
        Assert.Equal(provider.Live.MemLoadSeverity, memory.Severity);
        if (!hasLoad) Assert.Contains("記憶體負載尚未確認", report.Summary);
        if (!hasTotal) Assert.Contains("總量未確認", memory.Detail);
        string summary = SpecSummary.Build(new SpecFacts { RamGB = provider.Live.MemTotalGB });
        Assert.Contains(hasTotal ? "32 GB" : "記憶體：—", summary);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(-1f)]
    [InlineData(101f)]
    public void InvalidPublishedMemoryLoadIsUnknownInLabelsAndHealthReport(float? load)
    {
        using var provider = new DiagnosticMemoryProvider();
        provider.Load = load; provider.Live.Refresh();
        int reads = provider.ValueReads;
        Assert.Equal(0, provider.Live.MemLoad); // numeric compatibility API is not an availability flag
        Assert.Null(provider.Live.MemLoadValue); Assert.False(provider.Live.HasMemLoad);
        Assert.Equal("—", provider.Live.MemLoadText); Assert.Equal(Severity.Neutral, provider.Live.MemLoadSeverity);
        Assert.Equal("8.0 / 32.0 GB", provider.Live.MemUsageText);
        var report = new HealthReport(); report.Update(provider.Live, Array.Empty<VolumeInfo>());
        var memory = Assert.Single(report.Items, i => i.Label == "記憶體負載");
        Assert.Equal("—", memory.ValueText); Assert.Equal(Severity.Neutral, memory.Severity);
        Assert.Contains("本拍未取得有效", memory.Detail);
        Assert.Contains("記憶體負載尚未確認", report.Summary);
        Assert.DoesNotContain("各項指標正常", report.Summary);
        Assert.Contains("尚未確認", report.Advice); Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData("stale")]
    [InlineData("future")]
    [InlineData("disposed")]
    public void MemoryPresentationRejectsExpiredFutureOrDisposedObservations(string state)
    {
        using var provider = new DiagnosticMemoryProvider();
        provider.Load = 98; provider.Live.Refresh();
        long captured = provider.Live.CurrentSensorFrame.CapturedTimestamp;
        if (state == "stale") provider.Now = captured + Stopwatch.Frequency * 31;
        else if (state == "future") provider.Now = captured - 1;
        else provider.Live.Dispose();
        int reads = provider.ValueReads;
        Assert.Equal("—", provider.Live.MemLoadText); Assert.Equal("—", provider.Live.MemUsageText);
        Assert.Equal(0, provider.Live.MemUsedGB); Assert.Equal(0, provider.Live.MemAvailGB);
        Assert.Equal(0, provider.Live.MemTotalGB); Assert.Equal(Severity.Neutral, provider.Live.MemLoadSeverity);
        Assert.False(provider.Live.HasMemLoad); Assert.Null(provider.Live.MemLoadValue);
        Assert.Null(provider.Live.MemUsedGBValue); Assert.Null(provider.Live.MemAvailGBValue);
        Assert.Null(provider.Live.MemTotalGBValue);
        var report = new HealthReport(); report.Update(provider.Live, Array.Empty<VolumeInfo>());
        var memory = Assert.Single(report.Items, i => i.Label == "記憶體負載");
        Assert.Equal("—", memory.ValueText); Assert.Equal(Severity.Neutral, memory.Severity);
        Assert.Contains("尚未確認", report.Summary); Assert.Equal(reads, provider.ValueReads);
    }

    [Fact]
    public void FailedAndSameSequencePublicationNotifiesLegacyMemoryBindings()
    {
        using var provider = new DiagnosticMemoryProvider();
        provider.Load = 98; provider.Live.Refresh();
        provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll);
        var names = new List<string?>();
        provider.Live.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        int reads = provider.ValueReads;
        provider.Live.PublishSensorObservations();
        foreach (string name in new[] { nameof(SensorService.MemLoad), nameof(SensorService.MemLoadText),
            nameof(SensorService.MemLoadSeverity), nameof(SensorService.MemUsedGB), nameof(SensorService.MemAvailGB),
            nameof(SensorService.MemTotalGB), nameof(SensorService.MemUsageText), nameof(SensorService.MemLoadValue),
            nameof(SensorService.HasMemLoad), nameof(SensorService.MemUsedGBValue),
            nameof(SensorService.MemAvailGBValue), nameof(SensorService.MemTotalGBValue) })
            Assert.Equal(1, names.Count(n => n == name));
        Assert.Equal("—", provider.Live.MemLoadText); Assert.Equal(reads, provider.ValueReads);
        provider.Fail = false; provider.Live.Refresh(); names.Clear();
        provider.Now += Stopwatch.Frequency * 31;
        provider.Live.PublishSensorObservations();
        Assert.Contains(nameof(SensorService.MemLoadText), names);
        Assert.Contains(nameof(SensorService.HasMemLoad), names);
        Assert.Contains(nameof(SensorService.MemLoadValue), names);
        Assert.Contains(nameof(SensorService.MemTotalGBValue), names);
        Assert.Equal("—", provider.Live.MemLoadText);
    }

    [Fact]
    public void HealthReportUsesPublishedMemoryAndRetainsActualZeroAfterMissingRecovery()
    {
        using var provider = new DiagnosticMemoryProvider();
        var report = new HealthReport();
        provider.Load = 99; provider.Live.Poll();
        int reads = provider.ValueReads;
        report.Update(provider.Live, Array.Empty<VolumeInfo>());
        var memory = Assert.Single(report.Items, i => i.Label == "記憶體負載");
        Assert.Equal("0 %", memory.ValueText); Assert.Equal(Severity.Good, memory.Severity);
        Assert.Equal(100, report.Score); Assert.Equal(reads, provider.ValueReads);
        provider.Live.PublishSensorObservations(); report.Update(provider.Live, Array.Empty<VolumeInfo>());
        Assert.Equal("99 %", memory.ValueText); Assert.Equal(Severity.Critical, memory.Severity);
        Assert.Equal(68, report.Score);
        provider.Load = null; provider.Live.Refresh(); report.Update(provider.Live, Array.Empty<VolumeInfo>());
        Assert.Equal("—", memory.ValueText); Assert.Equal(Severity.Neutral, memory.Severity);
        Assert.Contains("尚未確認", report.Summary);
        provider.Load = 0; provider.Live.Refresh(); report.Update(provider.Live, Array.Empty<VolumeInfo>());
        Assert.Equal("0 %", memory.ValueText); Assert.Equal(Severity.Good, memory.Severity);
        Assert.DoesNotContain("記憶體負載尚未確認", report.Summary);
        Assert.Contains("CPU 負載尚未確認", report.Summary);
        Assert.Contains("GPU 溫度尚未確認", report.Summary);
    }

    [Fact]
    public void HealthReportWithoutSensorServiceDoesNotDeclareMemoryHealthy()
    {
        var report = new HealthReport(); report.Update(null, Array.Empty<VolumeInfo>());
        var memory = Assert.Single(report.Items, i => i.Label == "記憶體負載");
        Assert.Equal("—", memory.ValueText); Assert.Equal(Severity.Neutral, memory.Severity);
        Assert.Contains("尚未確認", report.Summary); Assert.Contains("尚未確認", report.Advice);
    }

    [Fact]
    public void FailedMemoryHistorySlotRemainsMissingWhenPublicationCallbackPublishesRecovery()
    {
        using var provider = new DiagnosticMemoryProvider();
        provider.Load = 90; provider.Live.Refresh();
        var history = new MetricHistory(5); MetricsPump.PushMemoryHistory(provider.Live, history);
        provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll);
        bool reentered = false;
        provider.Live.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(SensorService.CurrentSensorFrame) || reentered) return;
            reentered = true; provider.Fail = false; provider.Load = 99; provider.Live.Refresh();
        };
        MetricsPump.PublishFailedMemoryHistory(provider.Live, history);
        Assert.True(reentered); Assert.Equal(99, provider.Live.CaptureMemorySnapshot().LoadPercent);
        Assert.Equal("—", history.CurrentText); Assert.Equal(90, history.Avg);
        MetricsPump.PushMemoryHistory(provider.Live, history);
        Assert.Equal("99 %", history.CurrentText); Assert.Equal(94.5, history.Avg);
    }

    [Theory]
    [InlineData(0f, 32f, 32.0)]
    [InlineData(32f, 0f, 32.0)]
    [InlineData(0f, 0f, 0.0)]
    public void MemoryCapacityPresentationPreservesZeroPartsWithoutInventingZeroTotal(float used, float available, double total)
    {
        using var provider = new DiagnosticMemoryProvider();
        provider.Used = used; provider.Available = available; provider.Live.Refresh();
        Assert.Equal(used, provider.Live.MemUsedGB); Assert.Equal(available, provider.Live.MemAvailGB);
        Assert.Equal(total, provider.Live.MemTotalGB);
        Assert.Equal(total > 0 ? $"{used:0.0} / {total:0.0} GB" : "—", provider.Live.MemUsageText);
        Assert.Equal("0 %", provider.Live.MemLoadText); Assert.Equal(Severity.Good, provider.Live.MemLoadSeverity);
    }

    internal sealed class DiagnosticMemoryProvider : IDisposable
    {
        public float? Load = 0, Used = 8, Available = 24;
        public long Now = Stopwatch.Frequency * 10;
        public int ValueReads;
        public bool Fail;
        public SensorService Live { get; }

        public DiagnosticMemoryProvider(string? omit = null, bool? duplicateLoad = null,
            bool unknownLoadIdentity = false, bool secondDevice = false, bool virtualOnly = false)
        {
            string prefix = virtualOnly ? "Virtual " : "";
            var sensors = new List<ISensor>();
            ISensor Sensor(string name, SensorType type, Identifier? id, Func<float?> get)
                => TestSensor(prefix + name, type, id, () => { ValueReads++; return get(); });
            if (omit != "load") sensors.Add(Sensor("Memory", SensorType.Load,
                unknownLoadIdentity ? null : new Identifier("ram", "load", "0"), () => Load));
            if (omit != "used") sensors.Add(Sensor("Memory Used", SensorType.Data,
                new Identifier("ram", "data", "0"), () => Used));
            if (omit != "available") sensors.Add(Sensor("Memory Available", SensorType.Data,
                new Identifier("ram", "data", "1"), () => Available));
            if (duplicateLoad is bool sameId) sensors.Add(Sensor("Memory", SensorType.Load,
                new Identifier("ram", "load", sameId ? "0" : "other"), () => 99));
            var memory = TestHardware(new Identifier("ram"), "Memory", sensors.ToArray(),
                () => { if (Fail) throw new InvalidOperationException("Injected memory poll failure"); }, HardwareType.Memory);
            var devices = new List<IHardware> { memory };
            if (secondDevice) devices.Add(TestHardware(new Identifier("ram", "other"), "Other memory",
                new[] { TestSensor("Memory", SensorType.Load, new Identifier("ram", "other", "load"), () => 75) },
                () => { }, HardwareType.Memory));
            Live = new SensorService(TestComputer(devices.ToArray()), () => { }, () => { }, () => Now);
        }

        public BottleneckFacts Collect()
        {
            var facts = new BottleneckFacts();
            BottleneckFactsCollector.CollectLiveMemory(Live, facts);
            return facts;
        }
        public void Dispose() => Live.Dispose();
    }

    [Theory]
    [InlineData(HardwareType.Cpu, SensorType.Load, "CPU Total")]
    [InlineData(HardwareType.Memory, SensorType.Load, "Memory")]
    [InlineData(HardwareType.GpuNvidia, SensorType.Fan, "GPU Fan")]
    public void EngineReadinessAcceptsPublishedRealZeroWithoutReadingProviderAgain(
        HardwareType deviceType, SensorType sensorType, string name)
    {
        int reads = 0;
        var sensor = TestSensor(name, sensorType, new Identifier("device", "0", "sensor", "0"), () => { reads++; return 0; });
        var hardware = TestHardware(new Identifier("device", "0"), "Injected", [sensor], () => { }, deviceType);
        using var live = new SensorService(TestComputer(hardware), () => { }, () => { });
        var ready = new DriverReadyService();
        int before = reads;
        ready.UpdateLhmReadiness(live);
        Assert.Equal((1, 1, true), live.CaptureReadinessSnapshot());
        Assert.Equal(Severity.Good, ready.LhmSeverity);
        Assert.Equal(LanguageService.T("已取得有效觀測"), ready.LhmStatus);
        Assert.Contains("1 / 1", ready.LhmDetail);
        Assert.Equal(before, reads);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(-1f)]
    [InlineData(101f)]
    public void EngineReadinessRejectsMissingOrInvalidPublishedValues(float? value)
    {
        var hardware = TestHardware(new Identifier("intelcpu", "0"), "CPU",
            [TestSensor("CPU Total", SensorType.Load, new Identifier("cpu", "load", "0"), () => value)],
            () => { }, HardwareType.Cpu);
        using var live = new SensorService(TestComputer(hardware), () => { }, () => { });
        var ready = new DriverReadyService();
        ready.UpdateLhmReadiness(live);
        Assert.Equal(Severity.Warning, ready.LhmSeverity);
        Assert.Equal(LanguageService.T("未取得有效觀測"), ready.LhmStatus);
        Assert.Equal((0, 1, true), live.CaptureReadinessSnapshot());
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(30, 0, true)]
    [InlineData(30, 1, false)]
    [InlineData(31, 0, false)]
    [InlineData(0, -1, false)]
    public void EngineReadinessUsesMonotonicFreshnessIncludingTheExactBoundary(int seconds, int extraTicks, bool fresh)
    {
        long now = Stopwatch.GetTimestamp();
        var hardware = TestHardware(new Identifier("device", "0"), "GPU",
            [TestSensor("GPU Core", SensorType.Load, new Identifier("device", "load", "0"), () => 0)], () => { });
        using var live = new SensorService(TestComputer(hardware), () => { }, () => { }, () => now);
        now = live.CurrentSensorFrame.CapturedTimestamp + seconds * Stopwatch.Frequency + extraTicks;
        var ready = new DriverReadyService();
        ready.UpdateLhmReadiness(live);
        Assert.Equal((fresh ? 1 : 0, 1, fresh), live.CaptureReadinessSnapshot());
        Assert.Equal(fresh ? Severity.Good : Severity.Warning, ready.LhmSeverity);
        if (!fresh) Assert.Contains(LanguageService.T("沒有時間有效的觀測"), ready.LhmDetail);
    }

    [Fact]
    public void EngineReadinessHandlesAnAbsentServiceWithoutProbingDrivers()
    {
        var ready = new DriverReadyService();
        ready.UpdateLhmReadiness(null);
        Assert.Equal(Severity.Warning, ready.LhmSeverity);
        Assert.Contains("0 / 0", ready.LhmDetail);
        Assert.Contains(LanguageService.T("感測器服務尚未建立"), ready.LhmDetail);
    }

    [Fact]
    public void EngineReadinessDoesNotClaimCoverageForAnEmptyPublishedPoll()
    {
        using var live = new SensorService(TestComputer(), () => { }, () => { });
        var ready = new DriverReadyService();
        ready.UpdateLhmReadiness(live);
        Assert.Equal((0, 0, true), live.CaptureReadinessSnapshot());
        Assert.Equal(Severity.Warning, ready.LhmSeverity);
    }

    [Fact]
    public void EngineReadinessWaitsForPublicationAndNeverUsesTheLiveScalarCache()
    {
        float? value = null; int reads = 0;
        var hardware = TestHardware(new Identifier("intelcpu", "0"), "CPU",
            [TestSensor("CPU Total", SensorType.Load, new Identifier("cpu", "load", "0"),
                () => { reads++; return value; })], () => { }, HardwareType.Cpu);
        using var live = new SensorService(TestComputer(hardware), () => { }, () => { });
        var ready = new DriverReadyService();
        ready.UpdateLhmReadiness(live); Assert.Equal(Severity.Warning, ready.LhmSeverity);
        var published = live.CurrentSensorFrame;
        value = 40; live.Poll();
        Assert.Null(live.CpuLoadValue); // presentation also waits for publication
        Assert.Equal("—", live.CpuLoadText);
        int before = reads; ready.UpdateLhmReadiness(live);
        Assert.Same(published, live.CurrentSensorFrame);
        Assert.Equal(Severity.Warning, ready.LhmSeverity); Assert.Equal(before, reads);
        live.PublishSensorObservations(); ready.UpdateLhmReadiness(live);
        Assert.Equal(Severity.Good, ready.LhmSeverity);
        value = null; live.Poll(); before = reads;
        ready.UpdateLhmReadiness(live); Assert.Equal(Severity.Good, ready.LhmSeverity); Assert.Equal(before, reads);
        live.PublishSensorObservations(); ready.UpdateLhmReadiness(live);
        Assert.Equal(Severity.Warning, ready.LhmSeverity);
    }

    [Fact]
    public void EngineReadinessRejectsFailureWithCachedPositiveCpuValuesAndRecoversAtZero()
    {
        bool fail = false; float value = 40; int reads = 0;
        var hardware = TestHardware(new Identifier("intelcpu", "0"), "CPU",
            [TestSensor("CPU Total", SensorType.Load, new Identifier("cpu", "load", "0"), () => { reads++; return value; })],
            () => { if (fail) throw new InvalidOperationException("Injected poll failure"); }, HardwareType.Cpu);
        using var live = new SensorService(TestComputer(hardware), () => { }, () => { });
        var ready = new DriverReadyService(); ready.UpdateLhmReadiness(live);
        Assert.Equal(Severity.Good, ready.LhmSeverity);
        fail = true; Assert.Throws<InvalidOperationException>(live.Poll); live.PublishSensorObservations();
        Assert.Null(live.CpuLoadValue);
        Assert.Equal("—", live.CpuLoadText);
        int before = reads; ready.UpdateLhmReadiness(live);
        Assert.Equal(Severity.Warning, ready.LhmSeverity); Assert.Equal(before, reads);
        Assert.Equal((0, 1, true), live.CaptureReadinessSnapshot());
        fail = false; value = 0; live.Refresh(); ready.UpdateLhmReadiness(live);
        Assert.Equal(Severity.Good, ready.LhmSeverity);
    }

    [Theory]
    [InlineData("missing-id")]
    [InlineData("duplicate-id")]
    [InlineData("cpu-power")]
    [InlineData("cached-memory-clock")]
    public void EngineReadinessRejectsAmbiguousOrUnconfirmedObservations(string state)
    {
        SensorType type = state == "cpu-power" ? SensorType.Power
            : state == "cached-memory-clock" ? SensorType.Clock : SensorType.Load;
        string name = state == "cached-memory-clock" ? "Memory" : "CPU Total";
        var sensor = TestSensor(name, type, state == "missing-id" ? null : new Identifier("device", "sensor", "0"), () => 50);
        var hardware = TestHardware(new Identifier("amdcpu", "0"), "CPU",
            state == "duplicate-id" ? [sensor, sensor] : [sensor], () => { }, HardwareType.Cpu);
        using var live = new SensorService(TestComputer(hardware), () => { }, () => { });
        var ready = new DriverReadyService(); ready.UpdateLhmReadiness(live);
        Assert.All(live.CurrentSensorFrame.Readings, r => Assert.Equal(FactAvailability.Unknown, r.Availability));
        Assert.Equal(Severity.Warning, ready.LhmSeverity);
        Assert.Equal(0, live.CaptureReadinessSnapshot().UsableCount);
    }

    [Fact]
    public void EngineReadinessReportsPartialCoverageAndNotifiesTheActualStatusProperties()
    {
        var hardware = TestHardware(new Identifier("device", "0"), "GPU",
            [TestSensor("GPU Core", SensorType.Load, new Identifier("device", "load", "0"), () => 0),
             TestSensor("GPU Temperature", SensorType.Temperature, new Identifier("device", "temperature", "0"), () => null)], () => { });
        using var live = new SensorService(TestComputer(hardware), () => { }, () => { });
        var ready = new DriverReadyService(); var properties = new List<string?>();
        ready.PropertyChanged += (_, e) => properties.Add(e.PropertyName);
        ready.UpdateLhmReadiness(live);
        Assert.Equal(Severity.Good, ready.LhmSeverity);
        Assert.True(ready.HasLhmDetail); Assert.Contains("1 / 2", ready.LhmDetail);
        Assert.Contains(LanguageService.T("來源內部更新時間未知"), ready.LhmDetail);
        Assert.Contains(LanguageService.T("不代表全部硬體、驅動或感測器已就緒"), ready.LhmDetail);
        foreach (string property in new[] { "LhmSeverity", "LhmStatus", "LhmDetail", "HasLhmDetail" })
            Assert.Contains(property, properties);
    }

    [Fact]
    public void EngineReadinessCannotKeepAClosedServiceGreen()
    {
        int reads = 0;
        var hardware = TestHardware(new Identifier("device", "0"), "GPU",
            [TestSensor("GPU Core", SensorType.Load, new Identifier("device", "load", "0"), () => { reads++; return 0; })], () => { });
        using var live = new SensorService(TestComputer(hardware), () => { }, () => { });
        var ready = new DriverReadyService(); ready.UpdateLhmReadiness(live);
        Assert.Equal(Severity.Good, ready.LhmSeverity);
        live.Dispose(); int before = reads; ready.UpdateLhmReadiness(live);
        Assert.Equal(Severity.Warning, ready.LhmSeverity); Assert.False(live.CaptureReadinessSnapshot().IsFresh);
        Assert.Equal(before, reads);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(50f)]
    [InlineData(100f)]
    public void CpuDiagnosisKeepsRealZeroAndValidPublishedLoadWithoutProviderReads(float load)
    {
        using var provider = new DiagnosticCpuProvider();
        provider.Load = load; provider.Live.Refresh(); int reads = provider.ValueReads;
        var facts = provider.Collect();
        Assert.Equal(load, facts.CpuLoad); Assert.Equal(40, facts.CpuTempC); Assert.Equal(3000, facts.CpuClockMhz);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(-1f)]
    [InlineData(101f)]
    public void CpuDiagnosisRejectsInvalidLoadWithoutDiscardingValidTemperatureOrClock(float? load)
    {
        using var provider = new DiagnosticCpuProvider();
        provider.Load = load; provider.Live.Refresh(); int reads = provider.ValueReads;
        var facts = provider.Collect();
        Assert.Null(facts.CpuLoad); Assert.Equal(40, facts.CpuTempC); Assert.Equal(3000, facts.CpuClockMhz);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(float.NaN)]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(131f)]
    [InlineData(255f)]
    public void CpuDiagnosisDoesNotTurnAnUnavailableTemperatureIntoAZero(float? temperature)
    {
        using var provider = new DiagnosticCpuProvider();
        provider.Temperature = temperature; provider.Live.Refresh();
        var facts = provider.Collect();
        Assert.Equal(0, facts.CpuLoad); Assert.Null(facts.CpuTempC); Assert.Equal(3000, facts.CpuClockMhz);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(12001f)]
    [InlineData(float.PositiveInfinity)]
    public void CpuDiagnosisDoesNotInventAClockWhenThePublishedCoreClockIsMissing(float? clock)
    {
        using var provider = new DiagnosticCpuProvider();
        provider.Clock = clock; provider.Live.Refresh();
        var facts = provider.Collect();
        Assert.Equal(0, facts.CpuLoad); Assert.Equal(40, facts.CpuTempC); Assert.Null(facts.CpuClockMhz);
    }

    [Theory]
    [InlineData("failed")]
    [InlineData("stale")]
    [InlineData("future")]
    [InlineData("disposed")]
    [InlineData("multiple-devices")]
    [InlineData("missing-id")]
    [InlineData("duplicate-id")]
    [InlineData("ambiguous-role")]
    public void CpuDiagnosisRejectsUnavailableOrAmbiguousCpuEvidence(string state)
    {
        using var provider = new DiagnosticCpuProvider(state);
        if (state == "failed")
        {
            provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations();
        }
        if (state == "stale") provider.Now = provider.Live.CurrentSensorFrame.CapturedTimestamp + Stopwatch.Frequency * 31;
        if (state == "future") provider.Now = provider.Live.CurrentSensorFrame.CapturedTimestamp - 1;
        if (state == "disposed") provider.Live.Dispose();
        int reads = provider.ValueReads; var facts = provider.Collect();
        Assert.Null(facts.CpuLoad); Assert.Null(facts.CpuTempC); Assert.Null(facts.CpuClockMhz);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Fact]
    public void CpuDiagnosisCannotConsumeMutableOrUnpublishedProviderCache()
    {
        using var provider = new DiagnosticCpuProvider();
        provider.Load = 99; provider.Temperature = 90; provider.Clock = 5000;
        int reads = provider.ValueReads; var facts = provider.Collect();
        Assert.Equal(0, facts.CpuLoad); Assert.Equal(40, facts.CpuTempC); Assert.Equal(3000, facts.CpuClockMhz);
        Assert.Equal(reads, provider.ValueReads);
        provider.Live.Poll(); reads = provider.ValueReads; facts = provider.Collect();
        Assert.Equal(0, facts.CpuLoad); Assert.Equal(40, facts.CpuTempC); Assert.Equal(3000, facts.CpuClockMhz);
        Assert.Equal(reads, provider.ValueReads);
        provider.Live.PublishSensorObservations(); facts = provider.Collect();
        Assert.Equal(99, facts.CpuLoad); Assert.Equal(90, facts.CpuTempC); Assert.Equal(5000, facts.CpuClockMhz);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Fact]
    public void CpuDiagnosisClearsPreviousFactsWhenTheSensorServiceIsAbsent()
    {
        var facts = new BottleneckFacts { CpuLoad = 90, CpuTempC = 90, CpuClockMhz = 5000, CpuPowerW = 90 };
        BottleneckFactsCollector.CollectLiveCpu(null, facts);
        Assert.Null(facts.CpuLoad); Assert.Null(facts.CpuTempC); Assert.Null(facts.CpuClockMhz);
        Assert.Null(facts.CpuPowerW);
    }

    [Fact]
    public void CpuDiagnosisCanConsumeTheCallersCapturedFrameAfterANewerPublication()
    {
        using var provider = new DiagnosticCpuProvider();
        var frame = provider.Live.CurrentSensorFrame;
        provider.Load = 99; provider.Temperature = 90; provider.Clock = 5000; provider.Live.Refresh();
        var facts = new BottleneckFacts(); int reads = provider.ValueReads;
        BottleneckFactsCollector.CollectLiveCpu(provider.Live, facts, frame);
        Assert.Equal(0, facts.CpuLoad); Assert.Equal(40, facts.CpuTempC); Assert.Equal(3000, facts.CpuClockMhz);
        Assert.Equal(reads, provider.ValueReads);
        BottleneckFactsCollector.CollectLiveCpu(provider.Live, facts);
        Assert.Equal(99, facts.CpuLoad); Assert.Equal(90, facts.CpuTempC); Assert.Equal(5000, facts.CpuClockMhz);
    }

    [Fact]
    public void CpuDiagnosisTakesTheMaximumOfAvailableCoreClocksWithoutFillingMissingCores()
    {
        using var provider = new DiagnosticCpuProvider("two-clocks");
        Assert.Equal(4000, provider.Collect().CpuClockMhz);
        provider.Clock = null; provider.Live.Refresh(); Assert.Equal(4000, provider.Collect().CpuClockMhz);
        provider.SecondClock = null; provider.Live.Refresh(); Assert.Null(provider.Collect().CpuClockMhz);
    }

    public sealed class DiagnosticCpuProvider : IDisposable
    {
        public float? Load = 0, Temperature = 40, Clock = 3000, SecondClock = 4000;
        public long Now = Stopwatch.Frequency * 10;
        public bool Fail;
        public int ValueReads;
        public SensorService Live { get; }

        public DiagnosticCpuProvider(string variant = "")
        {
            ISensor Sensor(string name, SensorType type, int index, Func<float?> get, int device = 0)
                => TestSensor(name, type, variant == "missing-id" ? null
                    : new Identifier("intelcpu", device.ToString(), type.ToString(), index.ToString()),
                    () => { ValueReads++; return get(); });
            var sensors = new List<ISensor>
            {
                Sensor("CPU Total", SensorType.Load, 0, () => Load),
                Sensor("CPU Package", SensorType.Temperature, 0, () => Temperature),
                Sensor("CPU Core #1", SensorType.Clock, 0, () => Clock)
            };
            if (variant == "duplicate-id") sensors.AddRange(sensors.ToArray());
            if (variant == "ambiguous-role") sensors.AddRange(new[]
            {
                Sensor("CPU Total", SensorType.Load, 1, () => Load),
                Sensor("CPU Package", SensorType.Temperature, 1, () => Temperature),
                Sensor("CPU Core #1", SensorType.Clock, 1, () => Clock)
            });
            if (variant == "two-clocks") sensors.Add(Sensor("CPU Core #2", SensorType.Clock, 1, () => SecondClock));
            void Update() { if (Fail) throw new InvalidOperationException("Injected CPU poll failure"); }
            var devices = new List<IHardware>
            {
                TestHardware(new Identifier("intelcpu", "0"), "CPU", sensors.ToArray(), Update, HardwareType.Cpu)
            };
            if (variant == "multiple-devices") devices.Add(TestHardware(new Identifier("intelcpu", "1"), "CPU two",
                [Sensor("CPU Total", SensorType.Load, 0, () => Load, 1),
                 Sensor("CPU Package", SensorType.Temperature, 0, () => Temperature, 1),
                 Sensor("CPU Core #1", SensorType.Clock, 0, () => Clock, 1)], Update, HardwareType.Cpu));
            Live = new SensorService(TestComputer(devices.ToArray()), () => { }, () => { }, () => Now);
        }
        public BottleneckFacts Collect()
        {
            var facts = new BottleneckFacts(); BottleneckFactsCollector.CollectLiveCpu(Live, facts); return facts;
        }
        public void Dispose() => Live.Dispose();
    }

    [Fact]
    public void PublishedCpuHistoriesPreserveZeroLoadAndDoNotDiluteStatisticsWithMissingSlots()
    {
        using var provider = new DiagnosticCpuProvider();
        MetricHistory[] h = Enumerable.Range(0, 5).Select(_ => new MetricHistory(5)).ToArray();
        int reads = provider.ValueReads;
        MetricsPump.PushPublishedHistories(provider.Live, h[0], h[1], h[2], h[3], h[4]);
        Assert.Equal(reads, provider.ValueReads);
        Assert.Equal(new double?[] { 0 }, h[0].SnapshotObservations()); Assert.True(h[0].HasData);
        Assert.Equal(new double?[] { 40 }, h[1].SnapshotObservations());
        Assert.Equal(new double?[] { 3000 }, h[2].SnapshotObservations());
        Assert.False(h[3].HasData); Assert.False(h[4].HasData);
        provider.Load = null; provider.Temperature = null; provider.Clock = null; provider.Live.Refresh();
        MetricsPump.PushPublishedHistories(provider.Live, h[0], h[1], h[2], h[3], h[4]);
        Assert.Equal(new double?[] { 0, null }, h[0].SnapshotObservations());
        Assert.Equal(0, h[0].Avg); Assert.Equal(40, h[1].Avg); Assert.Equal(3000, h[2].Avg);
        Assert.Equal("—", h[0].CurrentText); Assert.Equal("—", h[1].CurrentText); Assert.Equal("—", h[2].CurrentText);
    }

    [Theory]
    [InlineData("failed")]
    [InlineData("stale")]
    [InlineData("future")]
    [InlineData("disposed")]
    [InlineData("multiple-devices")]
    [InlineData("missing-id")]
    [InlineData("duplicate-id")]
    [InlineData("ambiguous-role")]
    public void CpuHistoriesRejectUnavailableEvidenceBeforeRealtimeOrV2Encoding(string state)
    {
        using var provider = new DiagnosticCpuProvider(state);
        if (state == "failed")
        {
            provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations();
        }
        if (state == "stale") provider.Now = provider.Live.CurrentSensorFrame.CapturedTimestamp + Stopwatch.Frequency * 31;
        if (state == "future") provider.Now = provider.Live.CurrentSensorFrame.CapturedTimestamp - 1;
        if (state == "disposed") provider.Live.Dispose();
        MetricHistory[] h = Enumerable.Range(0, 5).Select(_ => new MetricHistory(5)).ToArray();
        var values = new float[HistoryMetrics.Count]; int reads = provider.ValueReads;
        MetricsPump.PushPublishedHistories(provider.Live, h[0], h[1], h[2], h[3], h[4]);
        HistoryMetrics.Read(provider.Live, values);
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(new double?[] { null }, h[i].SnapshotObservations()); Assert.False(h[i].HasData);
            Assert.Equal(0, values[i]); // v2 remains unable to distinguish zero and missing
        }
        Assert.Equal(reads, provider.ValueReads);
    }

    [Fact]
    public void CpuHistoriesNeverReadMutableOrUnpublishedCpuValues()
    {
        using var provider = new DiagnosticCpuProvider();
        MetricHistory[] h = Enumerable.Range(0, 5).Select(_ => new MetricHistory(5)).ToArray();
        provider.Load = 99; provider.Temperature = 90; provider.Clock = 5000; provider.Live.Poll();
        int reads = provider.ValueReads; var values = new float[HistoryMetrics.Count];
        MetricsPump.PushPublishedHistories(provider.Live, h[0], h[1], h[2], h[3], h[4]); HistoryMetrics.Read(provider.Live, values);
        Assert.Equal(0, h[0].Current); Assert.Equal(40, h[1].Current); Assert.Equal(3000, h[2].Current);
        Assert.Equal(0, values[HistoryMetrics.CpuLoad]); Assert.Equal(40, values[HistoryMetrics.CpuTemp]);
        Assert.Equal(3000, values[HistoryMetrics.CpuClock]); Assert.Equal(reads, provider.ValueReads);
        provider.Live.PublishSensorObservations();
        MetricsPump.PushPublishedHistories(provider.Live, h[0], h[1], h[2], h[3], h[4]);
        Assert.Equal(99, h[0].Current); Assert.Equal(90, h[1].Current); Assert.Equal(5000, h[2].Current);
    }

    [Theory]
    [InlineData("load")]
    [InlineData("temperature")]
    [InlineData("clock")]
    public void CpuHistoriesKeepMissingFieldsIndependent(string missing)
    {
        using var provider = new DiagnosticCpuProvider();
        if (missing == "load") provider.Load = null;
        if (missing == "temperature") provider.Temperature = null;
        if (missing == "clock") provider.Clock = null;
        provider.Live.Refresh();
        MetricHistory[] h = Enumerable.Range(0, 5).Select(_ => new MetricHistory(5)).ToArray();
        MetricsPump.PushPublishedHistories(provider.Live, h[0], h[1], h[2], h[3], h[4]);
        Assert.Equal(missing == "load" ? new double?[] { null } : [0], h[0].SnapshotObservations());
        Assert.Equal(missing == "temperature" ? new double?[] { null } : [40], h[1].SnapshotObservations());
        Assert.Equal(missing == "clock" ? new double?[] { null } : [3000], h[2].SnapshotObservations());
    }

    [Fact]
    public void FailedPollAdvancesAllSevenLiveHistoriesWithoutReusingCachedNumbers()
    {
        using var provider = new DiagnosticCpuProvider();
        MetricHistory[] h = Enumerable.Range(0, 7).Select(_ => new MetricHistory(5)).ToArray();
        foreach (var history in h) history.Push(50);
        provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll);
        int reads = provider.ValueReads; MetricsPump.PublishFailedHistories(provider.Live, h);
        foreach (var history in h)
        {
            Assert.Equal(new double?[] { 50, null }, history.SnapshotObservations());
            Assert.Equal(50, history.Avg); Assert.Equal("—", history.CurrentText);
        }
        Assert.Equal(reads, provider.ValueReads);
    }

    [Fact]
    public void FailedHistorySlotsStayMissingWhenPublicationCallbacksAlreadyRecoverTheProvider()
    {
        using var provider = new DiagnosticCpuProvider();
        MetricHistory[] h = Enumerable.Range(0, 7).Select(_ => new MetricHistory(5)).ToArray();
        bool reentered = false;
        provider.Live.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(SensorService.CurrentSensorFrame) || reentered) return;
            reentered = true; provider.Fail = false; provider.Load = 99; provider.Live.Refresh();
        };
        provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll);
        MetricsPump.PublishFailedHistories(provider.Live, h);
        Assert.True(reentered); Assert.Equal(99, provider.Collect().CpuLoad);
        foreach (var history in h) Assert.Equal(new double?[] { null }, history.SnapshotObservations());
        MetricsPump.PushPublishedHistories(provider.Live, h[0], h[1], h[2], h[3], h[4]);
        Assert.Equal(new double?[] { null, 99 }, h[0].SnapshotObservations());
    }

    [Fact]
    public void HistoryObserversCannotMoveLaterCpuSeriesIntoANewerPublishedFrame()
    {
        using var provider = new DiagnosticCpuProvider();
        MetricHistory[] h = Enumerable.Range(0, 5).Select(_ => new MetricHistory(5)).ToArray();
        h[0].Updated += () =>
        {
            provider.Load = 99; provider.Temperature = 90; provider.Clock = 5000; provider.Live.Refresh();
        };
        MetricsPump.PushPublishedHistories(provider.Live, h[0], h[1], h[2], h[3], h[4]);
        Assert.Equal(99, provider.Collect().CpuLoad);
        Assert.Equal(0, h[0].Current); Assert.Equal(40, h[1].Current); Assert.Equal(3000, h[2].Current);
    }

    [Theory]
    [InlineData("normal", 40.0)]
    [InlineData("missing", null)]
    [InlineData("zero", null)]
    [InlineData("failed", null)]
    [InlineData("stale", null)]
    [InlineData("future", null)]
    [InlineData("mutable-row", 40.0)]
    public void PrimaryGpuTemperatureHistoriesUseThePublishedNullableTemperature(string state, double? expected)
    {
        long now = Stopwatch.Frequency * 10; bool fail = false;
        var hardware = TestHardware(new Identifier("gpu", "0"), "GPU",
            [TestSensor("GPU Core", SensorType.Temperature, new Identifier("gpu", "0", "temp", "0"),
                () => state == "missing" ? null : state == "zero" ? 0 : 40)],
            () => { if (fail) throw new InvalidOperationException("Injected GPU failure"); });
        using var live = new SensorService(TestComputer(hardware), () => { }, () => { }, () => now);
        if (state == "failed") { fail = true; Assert.Throws<InvalidOperationException>(live.Poll); live.PublishSensorObservations(); }
        if (state == "stale") now += Stopwatch.Frequency * 31;
        if (state == "future") now--;
        live.PrimaryGpu!.TempC = 99;
        MetricHistory[] h = Enumerable.Range(0, 5).Select(_ => new MetricHistory(5)).ToArray();
        MetricsPump.PushPublishedHistories(live, h[0], h[1], h[2], h[3], h[4]);
        Assert.Equal(new double?[] { expected }, h[4].SnapshotObservations());
        var values = new float[HistoryMetrics.Count]; HistoryMetrics.Read(live, values);
        Assert.Equal(expected ?? 0, values[HistoryMetrics.GpuTemp]);
    }

    [Fact]
    public void CpuHistoryStoreRoundTripsPublishedSamplesWithTheExistingV2Layout()
    {
        using var provider = new DiagnosticCpuProvider();
        provider.Load = 99; provider.Temperature = 90; provider.Clock = 5000;
        string directory = Path.Combine(Path.GetTempPath(), "XinSpect-cpu-history-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var store = new HistoryStore(directory)) store.Sample(provider.Live);
            using var loaded = new HistoryStore(directory);
            var series = loaded.Query(DateTime.UtcNow.AddMinutes(-2), DateTime.UtcNow.AddMinutes(1));
            Assert.Equal(1, series.Count); Assert.Equal(0, series.A(0, HistoryMetrics.CpuLoad));
            Assert.Equal(40, series.A(0, HistoryMetrics.CpuTemp)); Assert.Equal(3000, series.A(0, HistoryMetrics.CpuClock));
            Assert.Equal(13, HistoryMetrics.Count);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Theory]
    [InlineData(30, 0, true)]
    [InlineData(30, 1, false)]
    [InlineData(0, -1, false)]
    public void CpuHistoryFreshnessRetainsTheExactThirtySecondBoundary(int seconds, int extraTicks, bool usable)
    {
        using var provider = new DiagnosticCpuProvider();
        provider.Now = provider.Live.CurrentSensorFrame.CapturedTimestamp + seconds * Stopwatch.Frequency + extraTicks;
        MetricHistory[] h = Enumerable.Range(0, 5).Select(_ => new MetricHistory(5)).ToArray();
        MetricsPump.PushPublishedHistories(provider.Live, h[0], h[1], h[2], h[3], h[4]);
        for (int i = 0; i < 3; i++) Assert.Equal(usable, h[i].HasData);
    }

    [Theory]
    [InlineData(0f, 0f, 0.0)]
    [InlineData(50f, 4096f, 4.0)]
    [InlineData(100f, 8192f, 8.0)]
    public void GpuDiagnosisAndHistoriesKeepValidZeroAndPublishedCapacity(float load, float used, double usedGb)
    {
        using var provider = new DiagnosticGpuProvider();
        provider.Load = load; provider.Used = used; provider.Live.Refresh(); int reads = provider.ValueReads;
        var facts = provider.Collect();
        Assert.Equal(load, facts.GpuLoad); Assert.Equal(40, facts.GpuTempC);
        Assert.Equal(usedGb, facts.GpuVramUsedGb); Assert.Equal(8, facts.GpuVramTotalGb);
        var h = GpuHistories(provider.Live); var values = new float[HistoryMetrics.Count]; HistoryMetrics.Read(provider.Live, values);
        Assert.Equal(new double?[] { load }, h[5].SnapshotObservations());
        Assert.Equal(new double?[] { used }, h[6].SnapshotObservations());
        Assert.Equal(load, values[HistoryMetrics.GpuLoad]); Assert.Equal(used, values[HistoryMetrics.GpuVram]);
        Assert.Equal(75, values[HistoryMetrics.GpuPower]); Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(-1f)]
    [InlineData(101f)]
    public void GpuDiagnosisAndHistoryKeepMissingLoadIndependentFromValidCapacity(float? load)
    {
        using var provider = new DiagnosticGpuProvider();
        provider.Load = load; provider.Live.Refresh();
        var facts = provider.Collect(); var h = GpuHistories(provider.Live);
        Assert.Null(facts.GpuLoad); Assert.Equal(4, facts.GpuVramUsedGb); Assert.Equal(8, facts.GpuVramTotalGb);
        Assert.Equal(new double?[] { null }, h[5].SnapshotObservations()); Assert.False(h[5].HasData);
        Assert.Equal(4096, h[6].Current);
    }

    [Theory]
    [InlineData("missing-used", null, null)]
    [InlineData("missing-total", null, 4096.0)]
    [InlineData("zero-total", null, 4096.0)]
    [InlineData("negative-used", null, null)]
    [InlineData("negative-total", null, 4096.0)]
    [InlineData("over-used", null, null)]
    [InlineData("nan-used", null, null)]
    [InlineData("infinite-total", null, 4096.0)]
    [InlineData("zero-used", 0.0, 0.0)]
    [InlineData("full-used", 8.0, 8192.0)]
    public void GpuCapacityDiagnosisRequiresACompleteConsistentPair(string state, double? expectedGb, double? expectedUsedMb)
    {
        using var provider = new DiagnosticGpuProvider();
        switch (state)
        {
            case "missing-used": provider.Used = null; break;
            case "missing-total": provider.Total = null; break;
            case "zero-total": provider.Total = 0; break;
            case "negative-used": provider.Used = -1; break;
            case "negative-total": provider.Total = -1; break;
            case "over-used": provider.Used = 8193; break;
            case "nan-used": provider.Used = float.NaN; break;
            case "infinite-total": provider.Total = float.PositiveInfinity; break;
            case "zero-used": provider.Used = 0; break;
            case "full-used": provider.Used = 8192; break;
        }
        provider.Live.Refresh(); var facts = provider.Collect(); var h = GpuHistories(provider.Live);
        Assert.Equal(expectedGb, facts.GpuVramUsedGb); Assert.Equal(expectedGb.HasValue ? (double?)8 : null, facts.GpuVramTotalGb);
        Assert.Equal(new double?[] { expectedUsedMb }, h[6].SnapshotObservations());
        Assert.Equal(0, facts.GpuLoad); Assert.Equal(40, facts.GpuTempC);
    }

    [Theory]
    [InlineData("failed")]
    [InlineData("stale")]
    [InlineData("future")]
    [InlineData("disposed")]
    [InlineData("missing-id")]
    [InlineData("duplicate-id")]
    [InlineData("ambiguous-role")]
    [InlineData("no-gpu")]
    public void GpuDiagnosisAndHistoryRejectUnavailableOrAmbiguousPrimaryEvidence(string state)
    {
        using var provider = new DiagnosticGpuProvider(state);
        if (state == "failed")
        {
            provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations();
        }
        if (state == "stale") provider.Now = provider.Live.CurrentSensorFrame.CapturedTimestamp + Stopwatch.Frequency * 31;
        if (state == "future") provider.Now = provider.Live.CurrentSensorFrame.CapturedTimestamp - 1;
        if (state == "disposed") provider.Live.Dispose();
        int reads = provider.ValueReads; var facts = provider.Collect(); var h = GpuHistories(provider.Live);
        Assert.Null(facts.GpuLoad); Assert.Null(facts.GpuTempC); Assert.Null(facts.GpuVramUsedGb); Assert.Null(facts.GpuVramTotalGb);
        for (int i = 4; i < 7; i++) Assert.Equal(new double?[] { null }, h[i].SnapshotObservations());
        var values = new float[HistoryMetrics.Count]; HistoryMetrics.Read(provider.Live, values);
        Assert.Equal(0, values[HistoryMetrics.GpuLoad]); Assert.Equal(0, values[HistoryMetrics.GpuTemp]);
        Assert.Equal(0, values[HistoryMetrics.GpuVram]); Assert.Equal(0, values[HistoryMetrics.GpuPower]);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(2001f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(75f)]
    public void GpuPowerHistoryOnlyUsesAValidPublishedReportedValue(float? power)
    {
        using var provider = new DiagnosticGpuProvider(); provider.Power = power; provider.Live.Refresh();
        var values = new float[HistoryMetrics.Count]; int reads = provider.ValueReads; HistoryMetrics.Read(provider.Live, values);
        Assert.Equal(power == 75 ? 75 : 0, values[HistoryMetrics.GpuPower]); Assert.Equal(reads, provider.ValueReads);
        Assert.Equal(0, provider.Collect().GpuLoad);
    }

    [Fact]
    public void GpuDiagnosisAndHistoryDoNotConsumeMutableRowsOrPendingProviderValues()
    {
        using var provider = new DiagnosticGpuProvider();
        provider.Load = 99; provider.Temperature = 90; provider.Used = 7000; provider.Total = 16000; provider.Power = 150;
        provider.Live.Poll();
        var row = provider.Live.PrimaryGpu!; row.LoadPercent = 99; row.TempC = 90; row.VramUsedMB = 7000; row.VramTotalMB = 16000;
        int reads = provider.ValueReads; var facts = provider.Collect(); var h = GpuHistories(provider.Live);
        var values = new float[HistoryMetrics.Count]; HistoryMetrics.Read(provider.Live, values);
        Assert.Equal(0, facts.GpuLoad); Assert.Equal(40, facts.GpuTempC); Assert.Equal(4, facts.GpuVramUsedGb); Assert.Equal(8, facts.GpuVramTotalGb);
        Assert.Equal(0, h[5].Current); Assert.Equal(4096, h[6].Current);
        Assert.Equal(75, values[HistoryMetrics.GpuPower]); Assert.Equal(reads, provider.ValueReads);
        provider.Live.PublishSensorObservations(); facts = provider.Collect();
        Assert.Equal(99, facts.GpuLoad); Assert.Equal(90, facts.GpuTempC); Assert.Equal(7000 / 1024.0, facts.GpuVramUsedGb);
    }

    [Fact]
    public void GpuDiagnosisDoesNotSwitchToASecondDeviceWhenThePrimaryHasMissingValues()
    {
        using var provider = new DiagnosticGpuProvider("two-devices");
        provider.Load = null; provider.Temperature = null; provider.Used = null; provider.Total = null; provider.Power = null;
        provider.Live.Refresh(); var facts = provider.Collect(); var h = GpuHistories(provider.Live);
        Assert.Equal(2, provider.Live.Gpus.Count); Assert.Null(facts.GpuLoad); Assert.Null(facts.GpuTempC);
        Assert.Null(facts.GpuVramUsedGb); Assert.Null(facts.GpuVramTotalGb);
        for (int i = 4; i < 7; i++) Assert.False(h[i].HasData);
    }

    [Fact]
    public void GpuHistoriesKeepOneFrameWhenAnEarlierCpuHistoryCallbackPublishesNewGpuData()
    {
        using var provider = new DiagnosticGpuProvider();
        MetricHistory[] h = Enumerable.Range(0, 7).Select(_ => new MetricHistory(5)).ToArray();
        h[0].Updated += () => { provider.Load = 99; provider.Temperature = 90; provider.Used = 7000; provider.Live.Refresh(); };
        MetricsPump.PushPublishedHistories(provider.Live, h[0], h[1], h[2], h[3], h[4], h[5], h[6]);
        Assert.Equal(99, provider.Collect().GpuLoad);
        Assert.Equal(40, h[4].Current); Assert.Equal(0, h[5].Current); Assert.Equal(4096, h[6].Current);
    }

    [Fact]
    public void GpuDiagnosisCanUseTheCallersEarlierFrameAfterNewPublication()
    {
        using var provider = new DiagnosticGpuProvider(); var frame = provider.Live.CurrentSensorFrame;
        provider.Load = 99; provider.Used = 7000; provider.Live.Refresh();
        var facts = new BottleneckFacts(); int reads = provider.ValueReads;
        BottleneckFactsCollector.CollectLiveGpu(provider.Live, facts, frame);
        Assert.Equal(0, facts.GpuLoad); Assert.Equal(4, facts.GpuVramUsedGb); Assert.Equal(reads, provider.ValueReads);
        BottleneckFactsCollector.CollectLiveGpu(provider.Live, facts);
        Assert.Equal(99, facts.GpuLoad); Assert.Equal(7000 / 1024.0, facts.GpuVramUsedGb);
    }

    [Fact]
    public void AbsentGpuServiceClearsPriorDiagnosticFacts()
    {
        var facts = new BottleneckFacts { GpuLoad = 99, GpuTempC = 90, GpuVramUsedGb = 4, GpuVramTotalGb = 8 };
        BottleneckFactsCollector.CollectLiveGpu(null, facts);
        Assert.Null(facts.GpuLoad); Assert.Null(facts.GpuTempC); Assert.Null(facts.GpuVramUsedGb); Assert.Null(facts.GpuVramTotalGb);
    }

    private static MetricHistory[] GpuHistories(SensorService live)
    {
        MetricHistory[] h = Enumerable.Range(0, 7).Select(_ => new MetricHistory(5)).ToArray();
        MetricsPump.PushPublishedHistories(live, h[0], h[1], h[2], h[3], h[4], h[5], h[6]); return h;
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0f)]
    [InlineData(8192f)]
    [InlineData(16384f)]
    [InlineData(float.NaN)]
    [InlineData(-1f)]
    public void UpgradeCapacityUsesTheIndependentPublishedTotalWithoutInventingUsedCapacity(float? used)
    {
        using var provider = new DiagnosticGpuProvider(); provider.Used = used; provider.Live.Refresh();
        provider.Live.PrimaryGpu!.VramTotalMB = 1024; int reads = provider.ValueReads;
        var facts = new UpgradeFacts(); UpgradeFactsCollector.CollectLiveGpu(provider.Live, facts);
        Assert.Equal(8, facts.GpuVramGb); Assert.True(facts.HasGpu); Assert.Equal("GPU", facts.GpuName);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void UpgradeCannotReuseMutableOrPreviousVramWhenThePublishedTotalIsUnavailable(float? total)
    {
        using var provider = new DiagnosticGpuProvider();
        var facts = new UpgradeFacts(); UpgradeFactsCollector.CollectLiveGpu(provider.Live, facts);
        Assert.Equal(8, facts.GpuVramGb);
        provider.Total = total; provider.Live.Refresh(); provider.Live.PrimaryGpu!.VramTotalMB = 4096;
        UpgradeFactsCollector.CollectLiveGpu(provider.Live, facts); Assert.Equal(0, facts.GpuVramGb);
        facts.HistoryMinutes = 60; facts.GpuLoadP95 = 99;
        Assert.DoesNotContain(UpgradeAdvisor.Analyze(facts).Items, i => i.Title.Contains("顯示記憶體偏小"));
    }

    [Theory]
    [InlineData("failed")]
    [InlineData("stale")]
    [InlineData("future")]
    [InlineData("disposed")]
    [InlineData("missing-id")]
    [InlineData("duplicate-id")]
    [InlineData("ambiguous-role")]
    [InlineData("no-gpu")]
    public void UpgradeCapacityRejectsUnusableEvidenceButKeepsInventorySeparate(string state)
    {
        using var provider = new DiagnosticGpuProvider(state);
        if (state == "failed") { provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations(); }
        if (state == "stale") provider.Now += Stopwatch.Frequency * 31;
        if (state == "future") provider.Now--;
        if (state == "disposed") provider.Live.Dispose();
        var facts = new UpgradeFacts { GpuVramGb = 4 }; UpgradeFactsCollector.CollectLiveGpu(provider.Live, facts);
        Assert.Equal(0, facts.GpuVramGb); Assert.Equal(state is not ("disposed" or "no-gpu"), facts.HasGpu);
        Assert.True(facts.HasDiscreteGpu);
        UpgradeFactsCollector.CollectLiveGpu(null, facts);
        Assert.Equal(0, facts.GpuVramGb); Assert.False(facts.HasGpu); Assert.Empty(facts.GpuName); Assert.True(facts.HasDiscreteGpu);
    }

    [Fact]
    public void UpgradeKeepsTheCachedPrimaryDeviceWhenPublicGpuRowsMoveOrDisappear()
    {
        using var provider = new DiagnosticGpuProvider("two-devices");
        provider.Total = null; provider.Live.Refresh(); var facts = new UpgradeFacts();
        provider.Live.Gpus.Move(1, 0);
        UpgradeFactsCollector.CollectLiveGpu(provider.Live, facts);
        Assert.True(facts.HasGpu); Assert.Equal("GPU", facts.GpuName); Assert.Equal(0, facts.GpuVramGb);
        provider.Live.Gpus.Clear(); provider.Live.Gpus.Add(new GpuRow("Intel UHD Graphics") { VramTotalMB = 4096 });
        UpgradeFactsCollector.CollectLiveGpu(provider.Live, facts);
        Assert.True(facts.HasGpu); Assert.Equal("GPU", facts.GpuName); Assert.True(facts.HasDiscreteGpu); Assert.Equal(0, facts.GpuVramGb);
        string[] inventory = provider.Live.CaptureGpuInventoryNames(); inventory[0] = "Changed";
        Assert.Equal(new[] { "GPU", "GPU two" }, provider.Live.CaptureGpuInventoryNames());
    }

    [Fact]
    public void UpgradeVramUsesPublishedAndCallerFramesWithoutReReadingTheProvider()
    {
        using var provider = new DiagnosticGpuProvider(); var original = provider.Live.CurrentSensorFrame;
        provider.Total = 4096; provider.Live.PrimaryGpu!.VramTotalMB = 1024; provider.Live.Poll();
        int reads = provider.ValueReads; var facts = new UpgradeFacts();
        UpgradeFactsCollector.CollectLiveGpu(provider.Live, facts); Assert.Equal(8, facts.GpuVramGb);
        provider.Live.PublishSensorObservations();
        UpgradeFactsCollector.CollectLiveGpu(provider.Live, facts); Assert.Equal(4, facts.GpuVramGb);
        UpgradeFactsCollector.CollectLiveGpu(provider.Live, facts, original); Assert.Equal(8, facts.GpuVramGb);
        provider.Now = original.CapturedTimestamp + Stopwatch.Frequency * 30;
        UpgradeFactsCollector.CollectLiveGpu(provider.Live, facts, original); Assert.Equal(8, facts.GpuVramGb);
        provider.Now++; UpgradeFactsCollector.CollectLiveGpu(provider.Live, facts, original); Assert.Equal(0, facts.GpuVramGb);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData("Intel UHD Graphics", false)]
    [InlineData("Intel Iris Xe", false)]
    [InlineData("AMD Radeon Graphics", false)]
    [InlineData("NVIDIA GeForce RTX 4090", true)]
    [InlineData("AMD Radeon RX 7900", true)]
    [InlineData("Intel Arc B580", true)]
    [InlineData("Unknown adapter", true)]
    [InlineData("—", true)]
    public void UpgradePreservesTheConservativeInventoryNameHeuristicWithoutTrustingRowCapacity(string name, bool discrete)
    {
        var hardware = TestHardware(new Identifier("gpu", "0"), name, [], () => { });
        using var live = new SensorService(TestComputer(hardware), () => { }, () => { });
        live.Gpus.Clear(); live.Gpus.Add(new GpuRow("Opposite presentation label") { VramTotalMB = 32768 });
        var facts = new UpgradeFacts(); UpgradeFactsCollector.CollectLiveGpu(live, facts);
        Assert.True(facts.HasGpu); Assert.Equal(discrete, facts.HasDiscreteGpu); Assert.Equal(0, facts.GpuVramGb);
        Assert.Equal(name == "—" ? "" : name, facts.GpuName);
    }

    [Theory]
    [InlineData("load", 32.0)]
    [InlineData("used", 0.0)]
    [InlineData("available", 0.0)]
    [InlineData("failed", 0.0)]
    [InlineData("stale", 0.0)]
    [InlineData("future", 0.0)]
    [InlineData("disposed", 0.0)]
    [InlineData("two-devices", 0.0)]
    [InlineData("virtual-only", 0.0)]
    public void UpgradePhysicalCapacityFallbackRequiresOneUsablePublishedPair(string state, double expected)
    {
        using var provider = new DiagnosticMemoryProvider(omit: state, secondDevice: state == "two-devices", virtualOnly: state == "virtual-only");
        if (state == "failed") { provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations(); }
        if (state == "stale") provider.Now += Stopwatch.Frequency * 31;
        if (state == "future") provider.Now--;
        if (state == "disposed") provider.Live.Dispose();
        int reads = provider.ValueReads;
        Assert.Equal(expected, UpgradeFactsCollector.MemoryCapacity(0, provider.Live));
        Assert.Equal(64, UpgradeFactsCollector.MemoryCapacity(64, provider.Live));
        Assert.Equal(0, UpgradeFactsCollector.MemoryCapacity(0, null)); Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(0f, 32f, 32.0)]
    [InlineData(32f, 0f, 32.0)]
    [InlineData(0f, 0f, 0.0)]
    [InlineData(null, 32f, 0.0)]
    [InlineData(float.NaN, 32f, 0.0)]
    [InlineData(8f, float.PositiveInfinity, 0.0)]
    public void UpgradeMemoryFallbackPreservesRealZeroComponentsAndRejectsInvalidOnes(float? used, float? available, double total)
    {
        using var provider = new DiagnosticMemoryProvider(); provider.Used = used; provider.Available = available; provider.Live.Refresh();
        Assert.Equal(total, UpgradeFactsCollector.MemoryCapacity(0, provider.Live));
    }

    [Fact]
    public void UpgradeMemoryFallbackUsesTheSameCallerFrameAsOtherLiveCollectors()
    {
        using var provider = new DiagnosticMemoryProvider(); var frame = provider.Live.CurrentSensorFrame;
        provider.Used = 16; provider.Available = 48; provider.Live.Poll(); int reads = provider.ValueReads;
        Assert.Equal(32, UpgradeFactsCollector.MemoryCapacity(0, provider.Live));
        provider.Live.PublishSensorObservations();
        Assert.Equal(64, UpgradeFactsCollector.MemoryCapacity(0, provider.Live));
        Assert.Equal(32, UpgradeFactsCollector.MemoryCapacity(0, provider.Live, frame));
        Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-1)]
    [InlineData(0)]
    public void InvalidModuleCapacityUsesTheValidatedPublishedFallbackOrRemainsUnknown(double moduleTotal)
    {
        using var provider = new DiagnosticMemoryProvider();
        int reads = provider.ValueReads;
        Assert.Equal(32, UpgradeFactsCollector.MemoryCapacity(moduleTotal, provider.Live));
        Assert.Equal(0, UpgradeFactsCollector.MemoryCapacity(moduleTotal, null));
        provider.Now += Stopwatch.Frequency * 31;
        Assert.Equal(0, UpgradeFactsCollector.MemoryCapacity(moduleTotal, provider.Live));
        Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData("failed")]
    [InlineData("stale")]
    [InlineData("future")]
    [InlineData("disposed")]
    [InlineData("missing-id")]
    [InlineData("duplicate-id")]
    [InlineData("ambiguous-role")]
    [InlineData("two-cpus")]
    public async Task OverclockTelemetryRejectsUnusablePublishedScalarsWithoutReadingRawProviderCaches(string state)
    {
        using var provider = new OverclockTelemetryProvider(state); using var oc = PassiveOverclock();
        if (state == "failed") { provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations(); }
        if (state == "stale") provider.Now += Stopwatch.Frequency * 31;
        if (state == "future") provider.Now--;
        if (state == "disposed") provider.Live.Dispose();
        int reads = provider.ValueReads; await oc.TickAsync(provider.Live).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("—", oc.CoreTempText); Assert.Equal(Severity.Neutral, oc.CoreTempSeverity);
        Assert.Equal("—", oc.EffectiveClockText); Assert.Equal("—", oc.VoltageValueText); Assert.Equal("—", oc.CurrentText);
        Assert.Equal(state == "two-cpus" ? "50 °C" : "—", oc.VrmTempText);
        Assert.Equal(new double?[] { null }, oc.OscilloVolt.SnapshotObservations());
        Assert.Equal(new double?[] { null }, oc.OscilloCurrent.SnapshotObservations()); Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(25f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public async Task OverclockMissingPublishedVoltageCanUseTheExistingSerializedEngineFallback(float? voltage)
    {
        using var provider = new OverclockTelemetryProvider(); provider.Voltage = voltage; provider.Live.Refresh();
        var calls = new List<string>(); using var oc = PassiveOverclock(() => 1.1, () => 70, calls.Add);
        int reads = provider.ValueReads; await oc.TickAsync(provider.Live).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(1.1, oc.VoltmeterValue); Assert.Equal(new[] { "voltage" }, calls);
        Assert.Equal("40 °C", oc.CoreTempText); Assert.Equal("50 °C", oc.VrmTempText);
        Assert.Equal(new double?[] { 1.1 }, oc.OscilloVolt.SnapshotObservations());
        Assert.Equal("—", oc.CurrentText); Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(0.0, 0.0)]
    [InlineData(-1.0, -1.0)]
    [InlineData(25.0, 131.0)]
    [InlineData(double.NaN, double.NaN)]
    [InlineData(double.PositiveInfinity, double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity, double.NegativeInfinity)]
    [InlineData(100.0, 255.0)]
    public async Task OverclockEngineFallbackRejectsNonFiniteAndOutOfGenericDomainValues(double? voltage, double? vrm)
    {
        using var oc = PassiveOverclock(() => voltage, () => vrm);
        await oc.TickAsync(null).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("—", oc.VoltageValueText); Assert.Equal(0, oc.VoltmeterValue); Assert.Equal("—", oc.VrmTempText);
        Assert.Equal(Severity.Neutral, oc.VrmTempSeverity); Assert.Equal("—", oc.CurrentText);
        Assert.False(oc.OscilloVolt.HasData); Assert.False(oc.OscilloCurrent.HasData);
    }

    [Theory]
    [InlineData(1.1, 50.0)]
    [InlineData(24.0, 130.0)]
    [InlineData(0.5, 1.0)]
    public async Task OverclockEngineFallbackRetainsExistingPositiveGenericBoundaryValues(double voltage, double vrm)
    {
        using var oc = PassiveOverclock(() => voltage, () => vrm);
        await oc.TickAsync(null).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(voltage, oc.VoltmeterValue); Assert.Equal(new double?[] { voltage }, oc.OscilloVolt.SnapshotObservations());
        Assert.Equal($"{vrm:0} °C", oc.VrmTempText); Assert.Equal("—", oc.CurrentText);
    }

    [Fact]
    public async Task OverclockFreezesAllLhmValuesBeforeCoreAndHistoryCallbacksPublishANewerPoll()
    {
        using var provider = new OverclockTelemetryProvider(); using var oc = PassiveOverclock();
        bool changed = false; oc.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(OverclockService.Cores) || changed) return; changed = true;
            provider.Voltage = 1.5f; provider.Temperature = 90; provider.Clock = 5000; provider.Vrm = 80; provider.Live.Refresh();
        };
        await oc.TickAsync(provider.Live).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(changed); Assert.Equal(1.5, provider.Live.CaptureCpuElectricalSnapshot().VoltageV);
        Assert.Equal(1.25, oc.VoltmeterValue); Assert.Equal("40 °C", oc.CoreTempText); Assert.Contains("3000 MHz", oc.EffectiveClockText);
        Assert.Equal("50 °C", oc.VrmTempText); Assert.Equal("—", oc.CurrentText);
        oc.OscilloVolt.Updated += () => { provider.Temperature = 100; provider.Vrm = 120; provider.Live.Refresh(); };
        await oc.TickAsync(provider.Live).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("90 °C", oc.CoreTempText); Assert.Equal("80 °C", oc.VrmTempText);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OverclockRechecksThePublishedFrameAfterAwaitingAnEngineMonitor(bool publishNewPoll)
    {
        using var provider = new OverclockTelemetryProvider(); provider.Voltage = null; provider.Vrm = null; provider.Live.Refresh();
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var released = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var oc = PassiveOverclock(() => { entered.TrySetResult(true); released.Task.GetAwaiter().GetResult(); return 1.1; }, () => 60);
        var tick = oc.TickAsync(provider.Live);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            provider.Now += Stopwatch.Frequency * 31;
            if (publishNewPoll) { provider.Voltage = 1.5f; provider.Temperature = 90; provider.Clock = 5000; provider.Vrm = 80; provider.Live.Refresh(); }
        }
        finally { released.TrySetResult(true); }
        await tick.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(publishNewPoll ? 1.5 : 1.1, oc.VoltmeterValue);
        Assert.Equal(publishNewPoll ? "90 °C" : "—", oc.CoreTempText); Assert.Equal(publishNewPoll ? "80 °C" : "60 °C", oc.VrmTempText);
        if (publishNewPoll) Assert.Contains("5000 MHz", oc.EffectiveClockText); else Assert.Equal("—", oc.EffectiveClockText);
    }

    [Fact]
    public async Task OverclockMissingReadingsBreakOscilloscopesWithoutAddingObservedZero()
    {
        using var provider = new OverclockTelemetryProvider(); using var oc = PassiveOverclock();
        int reads = provider.ValueReads; await oc.TickAsync(provider.Live).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(reads, provider.ValueReads);
        provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations();
        await oc.TickAsync(provider.Live).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(new double?[] { 1.25, null }, oc.OscilloVolt.SnapshotObservations());
        Assert.Equal(new double?[] { null, null }, oc.OscilloCurrent.SnapshotObservations());
        Assert.Equal(1.25, oc.OscilloVolt.Min); Assert.Equal(1.25, oc.OscilloVolt.Avg); Assert.Equal("—", oc.VoltageValueText);
    }

    [Theory]
    [InlineData("normal", true)]
    [InlineData("pending", true)]
    [InlineData("failed", false)]
    [InlineData("stale", false)]
    [InlineData("future", false)]
    [InlineData("disposed", false)]
    [InlineData("two-cpus", false)]
    [InlineData("missing-id", false)]
    [InlineData("no-live", false)]
    public async Task SiliconFallbackDelegatesUsePublishedAvailabilityInsteadOfMutableLhmScalars(string state, bool usable)
    {
        using var provider = new OverclockTelemetryProvider(state); using var oc = PassiveOverclock();
        await oc.TickAsync(state == "no-live" ? null : provider.Live).WaitAsync(TimeSpan.FromSeconds(10));
        var fallback = (SiliconProbeService.SensorFallback)typeof(OverclockService)
            .GetMethod("BuildSensorFallback", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(oc, null)!;
        provider.Voltage = 1.5f; provider.Clock = 5000; provider.Temperature = 90;
        if (state == "pending") provider.Live.Poll();
        if (state == "failed") { provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations(); }
        if (state == "stale") provider.Now += Stopwatch.Frequency * 31;
        if (state == "future") provider.Now--;
        if (state == "disposed") provider.Live.Dispose();
        int reads = provider.ValueReads;
        Assert.Equal(usable ? (double?)1.25 : null, fallback.Volt());
        Assert.Equal(usable ? 3000 : 0, fallback.ClockMhz()); Assert.Equal(usable ? (double?)40 : null, fallback.TempC());
        Assert.Null(fallback.PowerW()); Assert.Equal(reads, provider.ValueReads);
    }

    private static OverclockService PassiveOverclock(Func<double?>? voltage = null, Func<double?>? vrm = null, Action<string>? read = null)
    {
        var engine = Fake<IOcEngine>((method, _) => method.Name switch
        {
            "get_Status" => OcEngineStatus.Ready, "get_Name" or "get_StatusMessage" => "Injected passive telemetry",
            "get_Knobs" => Array.Empty<OcKnob>(),
            "ReadCoreVoltage" => Read("voltage", voltage), "ReadMonitor" => Read("vrm", vrm),
            "Dispose" or "RefreshActives" => null,
            "Initialize" or "Apply" or "Discard" or "RestoreDefaults" or "SetBootRestore" or "SetSpeedOptimizer"
                => throw new InvalidOperationException("Passive telemetry must not initialize or mutate an engine."),
            _ => method.ReturnType.IsValueType ? Activator.CreateInstance(method.ReturnType) : null
        });
        return new OverclockService(new OcSettings { WatchdogEnabled = false }, engine);
        double? Read(string name, Func<double?>? source) { read?.Invoke(name); return source?.Invoke(); }
    }

    private sealed class OverclockTelemetryProvider : IDisposable
    {
        public float? Voltage = 1.25f, Temperature = 40, Clock = 3000, Vrm = 50;
        public long Now = Stopwatch.Frequency * 10;
        public bool Fail;
        public int ValueReads;
        public SensorService Live { get; }
        public OverclockTelemetryProvider(string variant = "")
        {
            ISensor Sensor(string device, string name, SensorType type, int index, Func<float?> value)
                => TestSensor(name, type, variant == "missing-id" ? null : new Identifier(device, type.ToString(), index.ToString()),
                    () => { ValueReads++; return value(); });
            ISensor[] Sensors(string device, params (string Name, SensorType Type, Func<float?> Get)[] fields)
            {
                var sensors = fields.Select((f, i) => Sensor(device, f.Name, f.Type, i, f.Get)).ToList();
                if (variant == "duplicate-id") sensors.AddRange(sensors.ToArray());
                if (variant == "ambiguous-role") sensors.AddRange(fields.Select((f, i) => Sensor(device, f.Name, f.Type, i + 100, f.Get)));
                return sensors.ToArray();
            }
            void Update() { if (Fail) throw new InvalidOperationException("Injected passive telemetry failure"); }
            IHardware Cpu(int device) => TestHardware(new Identifier("intelcpu", device.ToString()), "CPU", Sensors("cpu" + device,
                ("CPU Total", SensorType.Load, () => 0), ("CPU Package", SensorType.Temperature, () => Temperature),
                ("CPU Core #1", SensorType.Clock, () => Clock), ("CPU Core", SensorType.Voltage, () => Voltage),
                ("CPU Package", SensorType.Power, () => 90)), Update, HardwareType.Cpu);
            var devices = new List<IHardware> { Cpu(0), TestHardware(new Identifier("board", "0"), "Board",
                Sensors("board", ("VRM", SensorType.Temperature, () => Vrm)), Update, HardwareType.Motherboard) };
            if (variant == "two-cpus") devices.Add(Cpu(1));
            Live = new SensorService(TestComputer(devices.ToArray()), () => { }, () => { }, () => Now);
        }
        public void Dispose() => Live.Dispose();
    }

    public sealed class DiagnosticGpuProvider : IDisposable
    {
        public float? Load = 0, Temperature = 40, Used = 4096, Total = 8192, Power = 75;
        public float? CoreClock = 1800, MemoryClock = 7000, Fan = 0, HotSpot = 60, VramTemperature = 65;
        public long Now = Stopwatch.Frequency * 10;
        public bool Fail;
        public int ValueReads;
        public SensorService Live { get; }

        public DiagnosticGpuProvider(string variant = "")
        {
            ISensor Sensor(string name, SensorType type, int index, Func<float?> get, int device = 0)
                => TestSensor(name, type, variant == "missing-id" ? null
                    : new Identifier("gpu", device.ToString(), type.ToString(), index.ToString()),
                    () => { ValueReads++; return get(); });
            ISensor[] Sensors(int device) =>
            [Sensor("GPU Core", SensorType.Load, 0, () => device == 0 ? Load : 99, device),
             Sensor("GPU Core", SensorType.Temperature, 0, () => device == 0 ? Temperature : 90, device),
             Sensor("GPU Memory Used", SensorType.SmallData, 0, () => device == 0 ? Used : 7000, device),
             Sensor("GPU Memory Total", SensorType.SmallData, 1, () => device == 0 ? Total : 8192, device),
             Sensor("GPU Package", SensorType.Power, 0, () => device == 0 ? Power : 150, device),
             Sensor("GPU Core", SensorType.Clock, 0, () => device == 0 ? CoreClock : 2000, device),
             Sensor("GPU Memory", SensorType.Clock, 1, () => device == 0 ? MemoryClock : 8000, device),
             Sensor("GPU Fan", SensorType.Control, 0, () => device == 0 ? Fan : 80, device),
             Sensor("GPU Hot Spot", SensorType.Temperature, 1, () => device == 0 ? HotSpot : 100, device),
             Sensor("GPU Memory", SensorType.Temperature, 2, () => device == 0 ? VramTemperature : 95, device)];
            void Update() { if (Fail) throw new InvalidOperationException("Injected GPU poll failure"); }
            var sensors = Sensors(0).ToList();
            if (variant == "duplicate-id") sensors.AddRange(sensors.ToArray());
            if (variant == "ambiguous-role") sensors.AddRange(new[]
            {
                Sensor("GPU Core", SensorType.Load, 5, () => Load), Sensor("GPU Core", SensorType.Temperature, 5, () => Temperature),
                Sensor("GPU Memory Used", SensorType.SmallData, 5, () => Used), Sensor("GPU Memory Total", SensorType.SmallData, 6, () => Total),
                Sensor("GPU Package", SensorType.Power, 5, () => Power),
                Sensor("GPU Core", SensorType.Clock, 5, () => CoreClock), Sensor("GPU Memory", SensorType.Clock, 6, () => MemoryClock),
                Sensor("GPU Fan", SensorType.Control, 5, () => Fan), Sensor("GPU Hot Spot", SensorType.Temperature, 6, () => HotSpot),
                Sensor("GPU Memory", SensorType.Temperature, 7, () => VramTemperature)
            });
            var devices = new List<IHardware>();
            if (variant != "no-gpu") devices.Add(TestHardware(new Identifier("gpu", "0"), "GPU", sensors.ToArray(), Update));
            if (variant == "two-devices") devices.Add(TestHardware(new Identifier("gpu", "1"), "GPU two", Sensors(1), Update));
            Live = new SensorService(TestComputer(devices.ToArray()), () => { }, () => { }, () => Now);
        }
        public BottleneckFacts Collect()
        {
            var facts = new BottleneckFacts(); BottleneckFactsCollector.CollectLiveGpu(Live, facts); return facts;
        }
        public void Dispose() => Live.Dispose();
    }

    [Theory]
    [InlineData(0f, Severity.Good, 100)]
    [InlineData(50f, Severity.Warning, 92)]
    [InlineData(80f, Severity.Serious, 82)]
    [InlineData(100f, Severity.Critical, 68)]
    public void HealthCpuLoadUsesPublishedZeroAndExistingPenaltyThresholds(float load, Severity severity, int score)
    {
        using var provider = new HealthProvider(); provider.CpuLoad = load; provider.Live.Refresh();
        var report = new HealthReport(); int reads = provider.ValueReads; report.Update(provider.Live, Array.Empty<VolumeInfo>());
        var item = Assert.Single(report.Items, i => i.Label == "CPU 負載");
        Assert.Equal($"{load:0} %", item.ValueText); Assert.Equal(severity, item.Severity);
        Assert.Equal(score, report.Score); Assert.DoesNotContain("尚未確認", report.Summary);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(-1f)]
    [InlineData(101f)]
    public void HealthMissingCpuLoadIsNeutralAndCannotDeclareAllIndicatorsNormal(float? load)
    {
        using var provider = new HealthProvider(); provider.CpuLoad = load; provider.Live.Refresh();
        var report = new HealthReport(); int reads = provider.ValueReads; report.Update(provider.Live, Array.Empty<VolumeInfo>());
        var item = Assert.Single(report.Items, i => i.Label == "CPU 負載");
        Assert.Equal("—", item.ValueText); Assert.Equal(Severity.Neutral, item.Severity);
        Assert.Contains("尚未確認", item.Detail); Assert.Contains("CPU 負載尚未確認", report.Summary);
        Assert.Contains("CPU 負載尚未確認", report.Advice); Assert.DoesNotContain("各項指標正常", report.Summary);
        Assert.Equal("40 °C", Assert.Single(report.Items, i => i.Label == "CPU 溫度").ValueText);
        Assert.Equal(100, report.Score); Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData("cpu", 90f, Severity.Serious, 82)]
    [InlineData("gpu", 90f, Severity.Critical, 68)]
    [InlineData("cpu", null, Severity.Neutral, 100)]
    [InlineData("gpu", null, Severity.Neutral, 100)]
    [InlineData("cpu", 0f, Severity.Neutral, 100)]
    [InlineData("gpu", 0f, Severity.Neutral, 100)]
    [InlineData("cpu", 131f, Severity.Neutral, 100)]
    [InlineData("gpu", 131f, Severity.Neutral, 100)]
    [InlineData("cpu", float.NaN, Severity.Neutral, 100)]
    [InlineData("gpu", float.PositiveInfinity, Severity.Neutral, 100)]
    public void HealthTemperaturesUseOnlyValidPublishedAbsoluteValues(string role, float? temperature, Severity severity, int score)
    {
        using var provider = new HealthProvider();
        if (role == "cpu") provider.CpuTemperature = temperature; else provider.GpuTemperature = temperature;
        provider.Live.Refresh(); var report = new HealthReport(); report.Update(provider.Live, Array.Empty<VolumeInfo>());
        string label = role == "cpu" ? "CPU 溫度" : "GPU 溫度";
        var item = Assert.Single(report.Items, i => i.Label == label);
        Assert.Equal(severity == Severity.Neutral ? "—" : "90 °C", item.ValueText);
        Assert.Equal(severity, item.Severity); Assert.Equal(score, report.Score);
        if (severity == Severity.Neutral)
        {
            Assert.Contains(label + "尚未確認", report.Summary); Assert.Contains(label + "尚未確認", report.Advice);
        }
    }

    [Theory]
    [InlineData("failed")]
    [InlineData("stale")]
    [InlineData("future")]
    [InlineData("disposed")]
    [InlineData("missing-id")]
    [InlineData("duplicate-id")]
    [InlineData("ambiguous-role")]
    public void HealthCannotUseStaleFailedOrAmbiguousCpuAndGpuEvidence(string state)
    {
        using var provider = new HealthProvider(state); var report = new HealthReport();
        provider.CpuLoad = 100; provider.CpuTemperature = 100; provider.GpuTemperature = 90; provider.Live.Refresh();
        if (state == "failed")
        {
            provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations();
        }
        if (state == "stale") provider.Now = provider.Live.CurrentSensorFrame.CapturedTimestamp + Stopwatch.Frequency * 31;
        if (state == "future") provider.Now = provider.Live.CurrentSensorFrame.CapturedTimestamp - 1;
        if (state == "disposed") provider.Live.Dispose();
        int reads = provider.ValueReads; report.Update(provider.Live, Array.Empty<VolumeInfo>());
        foreach (string label in new[] { "CPU 溫度", "CPU 負載", "GPU 溫度", "記憶體負載" })
        {
            var item = Assert.Single(report.Items, i => i.Label == label);
            Assert.Equal("—", item.ValueText); Assert.Equal(Severity.Neutral, item.Severity);
            Assert.Contains(label + "尚未確認", report.Summary); Assert.Contains(label + "尚未確認", report.Advice);
        }
        Assert.Equal(100, report.Score); Assert.Equal(reads, provider.ValueReads);
    }

    [Fact]
    public void HealthRejectsAnUnpublishedPollAndMutableGpuRowThenUpdatesOnPublication()
    {
        using var provider = new HealthProvider(); var report = new HealthReport();
        provider.CpuLoad = 100; provider.CpuTemperature = 100; provider.GpuTemperature = 90; provider.MemLoad = 100;
        provider.Live.Poll(); provider.Live.PrimaryGpu!.TempC = 90;
        int reads = provider.ValueReads; report.Update(provider.Live, Array.Empty<VolumeInfo>());
        Assert.Equal("0 %", Assert.Single(report.Items, i => i.Label == "CPU 負載").ValueText);
        Assert.Equal("40 °C", Assert.Single(report.Items, i => i.Label == "CPU 溫度").ValueText);
        Assert.Equal("40 °C", Assert.Single(report.Items, i => i.Label == "GPU 溫度").ValueText);
        Assert.Equal("0 %", Assert.Single(report.Items, i => i.Label == "記憶體負載").ValueText);
        Assert.Equal(100, report.Score); Assert.Equal(reads, provider.ValueReads);
        provider.Live.PublishSensorObservations(); report.Update(provider.Live, Array.Empty<VolumeInfo>());
        Assert.Equal("100 %", Assert.Single(report.Items, i => i.Label == "CPU 負載").ValueText);
        Assert.Equal("100 °C", Assert.Single(report.Items, i => i.Label == "CPU 溫度").ValueText);
        Assert.Equal("90 °C", Assert.Single(report.Items, i => i.Label == "GPU 溫度").ValueText);
        Assert.Equal("100 %", Assert.Single(report.Items, i => i.Label == "記憶體負載").ValueText);
        Assert.Equal(0, report.Score);
    }

    [Fact]
    public void HealthCapturesCpuGpuAndMemoryBeforeAnItemCallbackPublishesANewerFrame()
    {
        using var provider = new HealthProvider(); var report = new HealthReport(); bool reentered = false;
        Assert.Single(report.Items, i => i.Label == "CPU 溫度").PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(HealthItem.ValueText) || reentered) return;
            reentered = true; provider.CpuLoad = 100; provider.CpuTemperature = 100;
            provider.GpuTemperature = 90; provider.MemLoad = 100; provider.Live.Refresh();
        };
        report.Update(provider.Live, Array.Empty<VolumeInfo>());
        Assert.True(reentered); Assert.Equal(100, provider.Live.CaptureCpuDiagnosticSnapshot().LoadPercent);
        Assert.Equal("0 %", Assert.Single(report.Items, i => i.Label == "CPU 負載").ValueText);
        Assert.Equal("40 °C", Assert.Single(report.Items, i => i.Label == "GPU 溫度").ValueText);
        Assert.Equal("0 %", Assert.Single(report.Items, i => i.Label == "記憶體負載").ValueText);
        Assert.Equal(100, report.Score); Assert.DoesNotContain("尚未確認", report.Summary);
        report.Update(provider.Live, Array.Empty<VolumeInfo>()); Assert.Equal(0, report.Score);
    }

    [Fact]
    public void HealthMissingPrimaryGpuDoesNotUseAHealthySecondGpuOrClaimNoHardware()
    {
        using var provider = new DiagnosticGpuProvider("two-devices"); provider.Temperature = null; provider.Live.Refresh();
        var report = new HealthReport(); report.Update(provider.Live, Array.Empty<VolumeInfo>());
        var item = Assert.Single(report.Items, i => i.Label == "GPU 溫度");
        Assert.Equal("—", item.ValueText); Assert.Equal(Severity.Neutral, item.Severity);
        Assert.Contains("GPU 溫度尚未確認", report.Summary); Assert.DoesNotContain("無獨立顯示卡", item.ValueText);
    }

    [Fact]
    public void HealthWithoutAnEnumeratedGpuOrServiceDoesNotCertifyHardwareAbsence()
    {
        using var provider = new HealthProvider("no-gpu"); var report = new HealthReport();
        foreach (var live in new SensorService?[] { provider.Live, null })
        {
            report.Update(live, Array.Empty<VolumeInfo>()); var item = Assert.Single(report.Items, i => i.Label == "GPU 溫度");
            Assert.Equal("—", item.ValueText); Assert.Equal(Severity.Neutral, item.Severity);
            Assert.Contains("不能據此確認硬體不存在", item.Detail); Assert.Contains("GPU 溫度尚未確認", report.Summary);
            Assert.Contains("GPU 溫度尚未確認", report.Advice);
        }
    }

    [Fact]
    public void HealthRecoveryKeepsMissingInputsNeutralWhileRetainingKnownCriticalAdvice()
    {
        using var provider = new HealthProvider(); var report = new HealthReport();
        provider.CpuTemperature = null; provider.CpuLoad = 100; provider.GpuTemperature = 90; provider.Live.Refresh();
        report.Update(provider.Live, Array.Empty<VolumeInfo>());
        Assert.Equal(36, report.Score); Assert.Contains("需留意：CPU 負載、GPU 溫度", report.Advice);
        Assert.Contains("CPU 溫度尚未確認", report.Advice); Assert.Contains("CPU 溫度尚未確認", report.Summary);
        Assert.DoesNotContain("各項指標正常", report.Summary);
        provider.CpuTemperature = 40; provider.CpuLoad = 0; provider.GpuTemperature = 40; provider.Live.Refresh();
        report.Update(provider.Live, Array.Empty<VolumeInfo>());
        Assert.Equal(100, report.Score); Assert.DoesNotContain("尚未確認", report.Summary); Assert.DoesNotContain("尚未確認", report.Advice);
        Assert.Equal("0 %", Assert.Single(report.Items, i => i.Label == "CPU 負載").ValueText);
    }

    [Fact]
    public void HealthRejectsMultipleCpuSelectionWhileKeepingPublishedGpuAndMemory()
    {
        using var provider = new HealthProvider("two-cpus"); var report = new HealthReport(); report.Update(provider.Live, Array.Empty<VolumeInfo>());
        foreach (string label in new[] { "CPU 溫度", "CPU 負載" })
        {
            var item = Assert.Single(report.Items, i => i.Label == label);
            Assert.Equal("—", item.ValueText); Assert.Equal(Severity.Neutral, item.Severity);
        }
        Assert.Equal("40 °C", Assert.Single(report.Items, i => i.Label == "GPU 溫度").ValueText);
        Assert.Equal("0 %", Assert.Single(report.Items, i => i.Label == "記憶體負載").ValueText);
        Assert.Contains("CPU 負載尚未確認", report.Summary);
    }

    private sealed class HealthProvider : IDisposable
    {
        public float? CpuLoad = 0, CpuTemperature = 40, GpuTemperature = 40, MemLoad = 0;
        public long Now = Stopwatch.Frequency * 10;
        public bool Fail;
        public int ValueReads;
        public SensorService Live { get; }

        public HealthProvider(string variant = "")
        {
            ISensor Sensor(string device, string name, SensorType type, int index, Func<float?> get)
                => TestSensor(name, type, variant == "missing-id" ? null : new Identifier(device, type.ToString(), index.ToString()),
                    () => { ValueReads++; return get(); });
            ISensor[] Sensors(string device, (string Name, SensorType Type, Func<float?> Get)[] values)
            {
                var sensors = values.Select((v, i) => Sensor(device, v.Name, v.Type, i, v.Get)).ToList();
                if (variant == "duplicate-id") sensors.AddRange(sensors.ToArray());
                if (variant == "ambiguous-role") sensors.AddRange(values.Select((v, i) => Sensor(device, v.Name, v.Type, 100 + i, v.Get)));
                return sensors.ToArray();
            }
            void Update() { if (Fail) throw new InvalidOperationException("Injected health poll failure"); }
            var cpu = Sensors("intelcpu", [("CPU Total", SensorType.Load, () => CpuLoad),
                ("CPU Package", SensorType.Temperature, () => CpuTemperature)]);
            var devices = new List<IHardware>
            {
                TestHardware(new Identifier("intelcpu", "0"), "CPU", cpu, Update, HardwareType.Cpu),
                TestHardware(new Identifier("memory", "0"), "Memory", Sensors("memory",
                    [("Memory", SensorType.Load, () => MemLoad), ("Memory Used", SensorType.Data, () => 8),
                     ("Memory Available", SensorType.Data, () => 24)]), Update, HardwareType.Memory)
            };
            if (variant != "no-gpu") devices.Add(TestHardware(new Identifier("gpu", "0"), "GPU",
                Sensors("gpu", [("GPU Core", SensorType.Temperature, () => GpuTemperature)]), Update));
            if (variant == "two-cpus") devices.Add(TestHardware(new Identifier("intelcpu", "1"), "CPU two",
                Sensors("intelcpu-two", [("CPU Total", SensorType.Load, () => CpuLoad),
                    ("CPU Package", SensorType.Temperature, () => CpuTemperature)]), Update, HardwareType.Cpu));
            Live = new SensorService(TestComputer(devices.ToArray()), () => { }, () => { }, () => Now);
        }
        public void Dispose() => Live.Dispose();
    }

    [Theory]
    [InlineData(0.75f)]
    [InlineData(1.25f)]
    [InlineData(24f)]
    public void CpuElectricalHistoryUsesPublishedVoltageWithinExistingGenericSanityBounds(float voltage)
    {
        using var provider = new ElectricalCpuProvider(); provider.Voltage = voltage; provider.Live.Refresh();
        int reads = provider.ValueReads; var value = provider.Live.CaptureCpuElectricalSnapshot();
        var history = new float[HistoryMetrics.Count]; HistoryMetrics.Read(provider.Live, history);
        Assert.Equal((double)voltage, value.VoltageV); Assert.Equal(voltage, history[HistoryMetrics.CpuVolt]);
        Assert.Null(value.PowerW); Assert.Equal(0, history[HistoryMetrics.CpuPower]); Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(24.1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void CpuElectricalHistoryRejectsInvalidVoltageWithoutInventingAReading(float? voltage)
    {
        using var provider = new ElectricalCpuProvider(); provider.Voltage = voltage; provider.Live.Refresh();
        var history = new float[HistoryMetrics.Count]; int reads = provider.ValueReads; HistoryMetrics.Read(provider.Live, history);
        Assert.Null(provider.Live.CaptureCpuElectricalSnapshot().VoltageV); Assert.Equal(0, history[HistoryMetrics.CpuVolt]);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData("failed")]
    [InlineData("stale")]
    [InlineData("future")]
    [InlineData("disposed")]
    [InlineData("missing-id")]
    [InlineData("duplicate-id")]
    [InlineData("ambiguous-role")]
    [InlineData("multiple-devices")]
    public void CpuElectricalConsumersRejectUnavailableOrUnidentifiedEvidence(string state)
    {
        using var provider = new ElectricalCpuProvider(state);
        if (state == "failed")
        {
            provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations();
        }
        if (state == "stale") provider.Now = provider.Live.CurrentSensorFrame.CapturedTimestamp + Stopwatch.Frequency * 31;
        if (state == "future") provider.Now = provider.Live.CurrentSensorFrame.CapturedTimestamp - 1;
        if (state == "disposed") provider.Live.Dispose();
        int reads = provider.ValueReads; var value = provider.Live.CaptureCpuElectricalSnapshot();
        var history = new float[HistoryMetrics.Count]; HistoryMetrics.Read(provider.Live, history);
        var facts = new BottleneckFacts { CpuPowerW = 90 }; BottleneckFactsCollector.CollectLiveCpu(provider.Live, facts);
        Assert.Null(value.PowerW); Assert.Null(value.VoltageV); Assert.Null(facts.CpuPowerW);
        Assert.Equal(0, history[HistoryMetrics.CpuPower]); Assert.Equal(0, history[HistoryMetrics.CpuVolt]);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(90f)]
    [InlineData(0f)]
    [InlineData(null)]
    [InlineData(float.NaN)]
    [InlineData(2001f)]
    public void UnconfirmedCpuPowerCannotEnterDiagnosisOrHistoryWhileVoltageRemainsIndependent(float? power)
    {
        using var provider = new ElectricalCpuProvider(); provider.Power = power; provider.Live.Refresh();
        int reads = provider.ValueReads; var facts = new BottleneckFacts { CpuPowerW = 90 };
        BottleneckFactsCollector.CollectLiveCpu(provider.Live, facts);
        var value = provider.Live.CaptureCpuElectricalSnapshot(); var history = new float[HistoryMetrics.Count];
        HistoryMetrics.Read(provider.Live, history);
        Assert.Null(facts.CpuPowerW); Assert.Null(value.PowerW); Assert.Equal(1.25, value.VoltageV);
        Assert.Equal(0, history[HistoryMetrics.CpuPower]); Assert.Equal(1.25f, history[HistoryMetrics.CpuVolt]);
        var row = Assert.Single(provider.Live.AllSensors, s => s.Unit == "W"); Assert.False(row.Reading!.IsUsable);
        Assert.Equal(power == 90 ? FactAvailability.Unknown : FactAvailability.ReadError, row.Reading.Availability);
        if (power == 90) Assert.Equal(90, row.Reading.Value);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(30, 0, true)]
    [InlineData(30, 1, false)]
    [InlineData(0, -1, false)]
    public void CpuElectricalFreshnessUsesTheExistingExactThirtySecondBoundary(int seconds, int extraTicks, bool usable)
    {
        using var provider = new ElectricalCpuProvider();
        provider.Now = provider.Live.CurrentSensorFrame.CapturedTimestamp + seconds * Stopwatch.Frequency + extraTicks;
        var value = provider.Live.CaptureCpuElectricalSnapshot(); var history = new float[HistoryMetrics.Count];
        HistoryMetrics.Read(provider.Live, history);
        Assert.Equal(usable ? (double?)1.25 : null, value.VoltageV);
        Assert.Equal(usable ? 1.25f : 0, history[HistoryMetrics.CpuVolt]); Assert.Null(value.PowerW);
    }

    [Fact]
    public void CpuElectricalConsumersIgnorePendingProviderValuesUntilPublication()
    {
        using var provider = new ElectricalCpuProvider(); provider.Voltage = 1.5f; provider.Power = 100; provider.Live.Poll();
        int reads = provider.ValueReads; var history = new float[HistoryMetrics.Count]; HistoryMetrics.Read(provider.Live, history);
        Assert.Equal(1.25f, history[HistoryMetrics.CpuVolt]); Assert.Equal(1.25, provider.Live.CaptureCpuElectricalSnapshot().VoltageV);
        Assert.Null(provider.Live.CaptureCpuElectricalSnapshot().PowerW); Assert.Equal(reads, provider.ValueReads);
        provider.Live.PublishSensorObservations(); HistoryMetrics.Read(provider.Live, history);
        Assert.Equal(1.5f, history[HistoryMetrics.CpuVolt]); Assert.Null(provider.Live.CaptureCpuElectricalSnapshot().PowerW);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Fact]
    public void CpuElectricalSnapshotUsesTheCallersEarlierPublishedFrame()
    {
        using var provider = new ElectricalCpuProvider(); var frame = provider.Live.CurrentSensorFrame;
        provider.Voltage = 1.5f; provider.Live.Refresh(); int reads = provider.ValueReads;
        Assert.Equal(1.25, provider.Live.CaptureCpuElectricalSnapshot(frame).VoltageV);
        Assert.Equal(1.5, provider.Live.CaptureCpuElectricalSnapshot().VoltageV);
        var facts = new BottleneckFacts { CpuPowerW = 90 }; BottleneckFactsCollector.CollectLiveCpu(provider.Live, facts, frame);
        Assert.Null(facts.CpuPowerW); Assert.Equal(reads, provider.ValueReads);
    }

    [Fact]
    public void CpuElectricalHistoryStoreKeepsPublishedVoltageAndExistingV2MissingPowerEncoding()
    {
        using var provider = new ElectricalCpuProvider(); provider.Voltage = 1.5f; provider.Live.Poll();
        string directory = Path.Combine(Path.GetTempPath(), "XinSpect-electrical-history-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var store = new HistoryStore(directory)) store.Sample(provider.Live);
            using var loaded = new HistoryStore(directory);
            var series = loaded.Query(DateTime.UtcNow.AddMinutes(-2), DateTime.UtcNow.AddMinutes(1));
            Assert.Equal(1, series.Count); Assert.Equal(1.25f, series.A(0, HistoryMetrics.CpuVolt));
            Assert.Equal(0, series.A(0, HistoryMetrics.CpuPower)); Assert.Equal(13, HistoryMetrics.Count);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    private sealed class ElectricalCpuProvider : IDisposable
    {
        public float? Power = 90, Voltage = 1.25f;
        public long Now = Stopwatch.Frequency * 10;
        public bool Fail;
        public int ValueReads;
        public SensorService Live { get; }

        public ElectricalCpuProvider(string variant = "")
        {
            ISensor Sensor(string name, SensorType type, int index, Func<float?> get, int device = 0)
                => TestSensor(name, type, variant == "missing-id" ? null
                    : new Identifier("intelcpu", device.ToString(), type.ToString(), index.ToString()),
                    () => { ValueReads++; return get(); });
            var sensors = new List<ISensor>
            {
                Sensor("CPU Package", SensorType.Power, 0, () => Power),
                Sensor("CPU Core", SensorType.Voltage, 0, () => Voltage)
            };
            if (variant == "duplicate-id") sensors.AddRange(sensors.ToArray());
            if (variant == "ambiguous-role") sensors.AddRange(new[]
            {
                Sensor("CPU Package", SensorType.Power, 1, () => Power),
                Sensor("CPU Core", SensorType.Voltage, 1, () => Voltage)
            });
            void Update() { if (Fail) throw new InvalidOperationException("Injected CPU electrical poll failure"); }
            var devices = new List<IHardware>
            {
                TestHardware(new Identifier("intelcpu", "0"), "CPU", sensors.ToArray(), Update, HardwareType.Cpu)
            };
            if (variant == "multiple-devices") devices.Add(TestHardware(new Identifier("intelcpu", "1"), "CPU two",
                [Sensor("CPU Package", SensorType.Power, 0, () => Power, 1),
                 Sensor("CPU Core", SensorType.Voltage, 0, () => Voltage, 1)], Update, HardwareType.Cpu));
            Live = new SensorService(TestComputer(devices.ToArray()), () => { }, () => { }, () => Now);
        }
        public void Dispose() => Live.Dispose();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(131f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void AuxiliaryTemperatureHistoryRejectsInvalidVrmWithoutDiscardingValidDrives(float? temperature)
    {
        using var provider = new AuxiliaryTemperatureProvider(); provider.Vrm = temperature; provider.Live.Refresh();
        int reads = provider.ValueReads; var value = provider.Live.CaptureAuxiliaryTemperatureSnapshot();
        var history = new float[HistoryMetrics.Count]; HistoryMetrics.Read(provider.Live, history);
        Assert.Null(value.VrmC); Assert.Equal(0, history[HistoryMetrics.VrmTemp]);
        Assert.Equal(55, value.DriveC); Assert.Equal(55, history[HistoryMetrics.DriveTemp]); Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(131f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void AuxiliaryTemperatureConsumersRejectInvalidDriveTemperatureWithoutDiscardingVrm(float? temperature)
    {
        using var provider = new AuxiliaryTemperatureProvider(); provider.FirstDrive = temperature; provider.SecondDrive = null;
        provider.Live.Refresh(); var history = new float[HistoryMetrics.Count]; int reads = provider.ValueReads;
        HistoryMetrics.Read(provider.Live, history); var facts = new BottleneckFacts();
        BottleneckFactsCollector.CollectLiveStorageTemperature(provider.Live, facts);
        var report = new HealthReport(); report.Update(provider.Live, Array.Empty<VolumeInfo>());
        var item = Assert.Single(report.Items, i => i.Label == "磁碟溫度");
        Assert.Null(facts.MaxDiskTempC); Assert.Equal(0, history[HistoryMetrics.DriveTemp]);
        Assert.Equal("—", item.ValueText); Assert.Equal(Severity.Neutral, item.Severity); Assert.Contains("尚未確認", item.Detail);
        Assert.Equal(70, history[HistoryMetrics.VrmTemp]); Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData("failed")]
    [InlineData("stale")]
    [InlineData("future")]
    [InlineData("disposed")]
    [InlineData("missing-id")]
    [InlineData("duplicate-id")]
    [InlineData("ambiguous-role")]
    [InlineData("no-devices")]
    public void AuxiliaryTemperatureConsumersRejectUnavailableOrAmbiguousEvidence(string state)
    {
        using var provider = new AuxiliaryTemperatureProvider(state);
        if (state == "failed")
        {
            provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations();
        }
        if (state == "stale") provider.Now = provider.Live.CurrentSensorFrame.CapturedTimestamp + Stopwatch.Frequency * 31;
        if (state == "future") provider.Now = provider.Live.CurrentSensorFrame.CapturedTimestamp - 1;
        if (state == "disposed") provider.Live.Dispose();
        int reads = provider.ValueReads; var value = provider.Live.CaptureAuxiliaryTemperatureSnapshot();
        var history = new float[HistoryMetrics.Count]; HistoryMetrics.Read(provider.Live, history);
        var facts = new BottleneckFacts { MaxDiskTempC = 90 }; BottleneckFactsCollector.CollectLiveStorageTemperature(provider.Live, facts);
        var report = new HealthReport(); report.Update(provider.Live, Array.Empty<VolumeInfo>());
        Assert.Null(value.VrmC); Assert.Null(value.DriveC); Assert.Equal("", value.DriveName); Assert.Null(facts.MaxDiskTempC);
        Assert.Equal(0, history[HistoryMetrics.VrmTemp]); Assert.Equal(0, history[HistoryMetrics.DriveTemp]);
        Assert.Equal(0, HistoryMetrics.HottestDriveTemp(provider.Live));
        var item = Assert.Single(report.Items, i => i.Label == "磁碟溫度");
        Assert.Equal("—", item.ValueText); Assert.Equal(Severity.Neutral, item.Severity); Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(40f, 55f, 55.0, "SSD B")]
    [InlineData(60f, 55f, 60.0, "SSD A")]
    [InlineData(null, 55f, 55.0, "SSD B")]
    [InlineData(40f, null, 40.0, "SSD A")]
    [InlineData(null, null, null, "")]
    public void StorageTemperatureMaximumUsesOnlyAvailablePublishedSamples(float? first, float? second, double? expected, string name)
    {
        using var provider = new AuxiliaryTemperatureProvider(); provider.FirstDrive = first; provider.SecondDrive = second;
        provider.Live.Refresh(); var value = provider.Live.CaptureAuxiliaryTemperatureSnapshot();
        var facts = new BottleneckFacts(); BottleneckFactsCollector.CollectLiveStorageTemperature(provider.Live, facts);
        var report = new HealthReport(); report.Update(provider.Live, Array.Empty<VolumeInfo>());
        Assert.Equal(expected, value.DriveC); Assert.Equal(name, value.DriveName); Assert.Equal(expected, facts.MaxDiskTempC);
        Assert.Equal(expected ?? 0, HistoryMetrics.HottestDriveTemp(provider.Live));
        var item = Assert.Single(report.Items, i => i.Label == "磁碟溫度");
        Assert.Equal(expected is double temperature ? $"{temperature:0} °C" : "—", item.ValueText);
        if (expected.HasValue) { Assert.Contains(name, item.Detail); Assert.Contains("非完整裝置覆蓋", item.Detail); }
    }

    [Theory]
    [InlineData(30, 0, true)]
    [InlineData(30, 1, false)]
    [InlineData(0, -1, false)]
    public void AuxiliaryTemperatureFreshnessKeepsTheExistingExactThirtySecondBoundary(int seconds, int extraTicks, bool usable)
    {
        using var provider = new AuxiliaryTemperatureProvider();
        provider.Now = provider.Live.CurrentSensorFrame.CapturedTimestamp + seconds * Stopwatch.Frequency + extraTicks;
        var value = provider.Live.CaptureAuxiliaryTemperatureSnapshot();
        Assert.Equal(usable ? (double?)70 : null, value.VrmC); Assert.Equal(usable ? (double?)55 : null, value.DriveC);
        Assert.Equal(usable ? 55 : 0, HistoryMetrics.HottestDriveTemp(provider.Live));
    }

    [Fact]
    public void AuxiliaryTemperatureConsumersIgnoreMutableRowsAndPendingProviderValues()
    {
        using var provider = new AuxiliaryTemperatureProvider(); provider.Vrm = 100; provider.FirstDrive = 90; provider.SecondDrive = 100;
        provider.Live.Poll(); foreach (var row in provider.Live.Drives) row.TempC = 120;
        int reads = provider.ValueReads; var history = new float[HistoryMetrics.Count]; HistoryMetrics.Read(provider.Live, history);
        var facts = new BottleneckFacts(); BottleneckFactsCollector.CollectLiveStorageTemperature(provider.Live, facts);
        var report = new HealthReport(); report.Update(provider.Live, Array.Empty<VolumeInfo>());
        Assert.Equal(70, history[HistoryMetrics.VrmTemp]); Assert.Equal(55, history[HistoryMetrics.DriveTemp]); Assert.Equal(55, facts.MaxDiskTempC);
        Assert.Equal("55 °C", Assert.Single(report.Items, i => i.Label == "磁碟溫度").ValueText); Assert.Equal(reads, provider.ValueReads);
        provider.Live.PublishSensorObservations(); HistoryMetrics.Read(provider.Live, history);
        Assert.Equal(100, history[HistoryMetrics.VrmTemp]); Assert.Equal(100, history[HistoryMetrics.DriveTemp]); Assert.Equal(reads, provider.ValueReads);
    }

    [Fact]
    public void AuxiliaryTemperatureSnapshotUsesCallerFrameAndMissingServiceClearsPreviousDiskFacts()
    {
        using var provider = new AuxiliaryTemperatureProvider(); var frame = provider.Live.CurrentSensorFrame;
        provider.Vrm = 100; provider.FirstDrive = 90; provider.SecondDrive = 100; provider.Live.Refresh();
        int reads = provider.ValueReads; var old = provider.Live.CaptureAuxiliaryTemperatureSnapshot(frame);
        Assert.Equal(70, old.VrmC); Assert.Equal(55, old.DriveC);
        var facts = new BottleneckFacts { MaxDiskTempC = 120 };
        BottleneckFactsCollector.CollectLiveStorageTemperature(provider.Live, facts, frame); Assert.Equal(55, facts.MaxDiskTempC);
        BottleneckFactsCollector.CollectLiveStorageTemperature(null, facts); Assert.Null(facts.MaxDiskTempC);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Fact]
    public void MultipleOrAbsentMotherboardsDoNotGuessVrmWhileDriveSamplesRemainUsable()
    {
        foreach (string variant in new[] { "two-boards", "no-board" })
        {
            using var provider = new AuxiliaryTemperatureProvider(variant); var value = provider.Live.CaptureAuxiliaryTemperatureSnapshot();
            var history = new float[HistoryMetrics.Count]; HistoryMetrics.Read(provider.Live, history);
            Assert.Null(value.VrmC); Assert.Equal(0, history[HistoryMetrics.VrmTemp]);
            Assert.Equal(55, value.DriveC); Assert.Equal(55, history[HistoryMetrics.DriveTemp]);
        }
    }

    [Fact]
    public void HealthDiskTemperatureUsesItsInitialFrameWhenAnEarlierItemCallbackPublishesNewData()
    {
        using var provider = new AuxiliaryTemperatureProvider(); var report = new HealthReport(); bool reentered = false;
        Assert.Single(report.Items, i => i.Label == "CPU 溫度").PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(HealthItem.Detail) || reentered) return;
            reentered = true; provider.FirstDrive = 90; provider.SecondDrive = 100; provider.Live.Refresh();
        };
        report.Update(provider.Live, Array.Empty<VolumeInfo>()); Assert.True(reentered);
        var item = Assert.Single(report.Items, i => i.Label == "磁碟溫度");
        Assert.Equal("55 °C", item.ValueText); Assert.Equal(Severity.Serious, item.Severity); Assert.Equal(82, report.Score);
        report.Update(provider.Live, Array.Empty<VolumeInfo>());
        Assert.Equal("100 °C", item.ValueText); Assert.Equal(Severity.Critical, item.Severity); Assert.Equal(68, report.Score);
    }

    [Fact]
    public void AuxiliaryTemperatureHistoryStoreRoundTripsPublishedValuesWithTheExistingV2Layout()
    {
        using var provider = new AuxiliaryTemperatureProvider(); provider.Vrm = 100; provider.FirstDrive = 90; provider.SecondDrive = 100;
        provider.Live.Poll(); string directory = Path.Combine(Path.GetTempPath(), "XinSpect-aux-history-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var store = new HistoryStore(directory)) store.Sample(provider.Live);
            using var loaded = new HistoryStore(directory); var series = loaded.Query(DateTime.UtcNow.AddMinutes(-2), DateTime.UtcNow.AddMinutes(1));
            Assert.Equal(1, series.Count); Assert.Equal(70, series.A(0, HistoryMetrics.VrmTemp));
            Assert.Equal(55, series.A(0, HistoryMetrics.DriveTemp)); Assert.Equal(13, HistoryMetrics.Count);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Theory]
    [InlineData(0f, 0f, 0f, 0f, 0.0, 0.0)]
    [InlineData(0f, 10f, 20f, 100f, 100.0, 15.0)]
    [InlineData(95f, 95f, 0f, 95f, 95.0, 95.0)]
    [InlineData(10f, 10f, 10f, 99f, 99.0, 10.0)]
    [InlineData(100f, 100f, 100f, 100f, 100.0, 100.0)]
    public void CoreLoadDistributionUsesCompletePublishedSamplesAndRetainsRealZero(
        float a, float b, float c, float d, double maximum, double median)
    {
        using var provider = new CoreLoadProvider(); provider.Loads = [a, b, c, d]; provider.Live.Refresh();
        int reads = provider.ValueReads; var value = provider.Live.CaptureCoreLoadDistribution(); var facts = provider.Collect();
        Assert.Equal(4, value.Count); Assert.Equal(maximum, value.Maximum); Assert.Equal(median, value.Median);
        Assert.Equal(4, facts.CoreCount); Assert.Equal(maximum, facts.MaxCoreLoad); Assert.Equal(median, facts.MedianCoreLoad);
        Assert.Equal(reads, provider.ValueReads);
        Assert.DoesNotContain(BottleneckAnalyzer.Analyze(facts).Unknowns, x => x.Contains("已列舉逐核負載樣本"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1f)]
    [InlineData(101f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void MissingOrInvalidMemberCannotBecomeAnIdleCoreOrAPartialDistribution(float? load)
    {
        using var provider = new CoreLoadProvider(); provider.Loads[0] = load; provider.Live.Refresh();
        int reads = provider.ValueReads; var value = provider.Live.CaptureCoreLoadDistribution(); var facts = provider.Collect();
        Assert.Equal(0, value.Count); Assert.Null(value.Maximum); Assert.Null(value.Median);
        Assert.Equal(0, facts.CoreCount); Assert.Null(facts.MaxCoreLoad); Assert.Null(facts.MedianCoreLoad);
        var report = BottleneckAnalyzer.Analyze(facts);
        Assert.DoesNotContain(report.Findings, x => x.Title.Contains("逐核負載"));
        Assert.Contains(report.Unknowns, x => x.Contains("已列舉逐核負載樣本")); Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData("failed")]
    [InlineData("stale")]
    [InlineData("future")]
    [InlineData("disposed")]
    [InlineData("missing-id")]
    [InlineData("duplicate-id")]
    [InlineData("ambiguous-role")]
    [InlineData("alias-role")]
    [InlineData("hybrid-role")]
    [InlineData("multiple-devices")]
    [InlineData("no-devices")]
    [InlineData("clock-only-core")]
    public void CoreLoadDistributionRejectsUnavailableEvidenceAndNumericCoreAliases(string state)
    {
        using var provider = new CoreLoadProvider(state);
        if (state == "failed")
        {
            provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations();
        }
        if (state == "stale") provider.Now = provider.Live.CurrentSensorFrame.CapturedTimestamp + Stopwatch.Frequency * 31;
        if (state == "future") provider.Now = provider.Live.CurrentSensorFrame.CapturedTimestamp - 1;
        if (state == "disposed") provider.Live.Dispose();
        var facts = new BottleneckFacts { CoreCount = 4, MaxCoreLoad = 99, MedianCoreLoad = 10 }; int reads = provider.ValueReads;
        BottleneckFactsCollector.CollectLiveCores(provider.Live, facts);
        Assert.Equal(0, facts.CoreCount); Assert.Null(facts.MaxCoreLoad); Assert.Null(facts.MedianCoreLoad);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(30, 0, true)]
    [InlineData(30, 1, false)]
    [InlineData(0, -1, false)]
    public void CoreLoadDistributionUsesTheExistingExactFreshnessBoundary(int seconds, int extraTicks, bool usable)
    {
        using var provider = new CoreLoadProvider();
        provider.Now = provider.Live.CurrentSensorFrame.CapturedTimestamp + seconds * Stopwatch.Frequency + extraTicks;
        var value = provider.Live.CaptureCoreLoadDistribution();
        Assert.Equal(usable ? 4 : 0, value.Count); Assert.Equal(usable ? (double?)99 : null, value.Maximum);
        Assert.Equal(usable ? (double?)10 : null, value.Median);
    }

    [Fact]
    public void OddCoreLoadDistributionUsesTheMiddlePublishedSample()
    {
        using var provider = new CoreLoadProvider("three-cores"); provider.Loads = [0, 50, 100]; provider.Live.Refresh();
        var value = provider.Live.CaptureCoreLoadDistribution();
        Assert.Equal(3, value.Count); Assert.Equal(100, value.Maximum); Assert.Equal(50, value.Median);
    }

    [Fact]
    public void CoreLoadDistributionIgnoresMutableRowsAndUnpublishedProviderValues()
    {
        using var provider = new CoreLoadProvider(); provider.Loads = [100, 100, 100, 100]; provider.Live.Poll();
        foreach (var core in provider.Live.CpuCores) core.LoadPercent = 0;
        int reads = provider.ValueReads; var facts = provider.Collect();
        Assert.Equal(4, facts.CoreCount); Assert.Equal(99, facts.MaxCoreLoad); Assert.Equal(10, facts.MedianCoreLoad);
        provider.Live.PublishSensorObservations(); facts = provider.Collect();
        Assert.Equal(100, facts.MaxCoreLoad); Assert.Equal(100, facts.MedianCoreLoad); Assert.Equal(reads, provider.ValueReads);
    }

    [Fact]
    public void CoreLoadDistributionHonorsTheCallerFrameAndClearsFactsWhenTheServiceIsAbsent()
    {
        using var provider = new CoreLoadProvider(); var frame = provider.Live.CurrentSensorFrame;
        provider.Loads = [100, 100, 100, 100]; provider.Live.Refresh(); int reads = provider.ValueReads;
        var facts = new BottleneckFacts(); BottleneckFactsCollector.CollectLiveCores(provider.Live, facts, frame);
        Assert.Equal(4, facts.CoreCount); Assert.Equal(99, facts.MaxCoreLoad); Assert.Equal(10, facts.MedianCoreLoad);
        BottleneckFactsCollector.CollectLiveCores(null, facts);
        Assert.Equal(0, facts.CoreCount); Assert.Null(facts.MaxCoreLoad); Assert.Null(facts.MedianCoreLoad);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(false, 0f, 0.0)]
    [InlineData(false, 100f, 100.0)]
    [InlineData(false, 25f, 25.0)]
    [InlineData(true, 0f, 100.0)]
    [InlineData(true, 100f, 0.0)]
    [InlineData(true, 25f, 75.0)]
    public void StorageLifeSnapshotKeepsReportedDirectionAndTrueZero(bool consumed, float raw, double expected)
    {
        using var provider = new StorageLifeProvider(consumed ? "first-consumed" : "");
        provider.FirstLife = raw; provider.SecondLife = null; provider.Live.Refresh(); int reads = provider.ValueReads;
        var value = provider.Live.CaptureStorageLifeSnapshot(); var facts = new BottleneckFacts();
        BottleneckFactsCollector.CollectLiveStorageLife(provider.Live, facts); var upgrade = new UpgradeFacts();
        UpgradeFactsCollector.CollectLiveStorage(provider.Live, upgrade);
        var report = new HealthReport(); report.Update(provider.Live, Array.Empty<VolumeInfo>());
        Assert.Equal(expected, value.RemainingPercent); Assert.Equal("SSD A", value.DriveName);
        Assert.Equal(expected, facts.WorstDiskLifePercent); Assert.Equal(expected, upgrade.WorstDiskLife);
        var item = Assert.Single(report.Items, x => x.Label == "磁碟壽命／健康");
        Assert.Equal($"{expected:0} %", item.ValueText); Assert.Contains("SSD A", item.Detail);
        Assert.Contains("非完整裝置覆蓋", item.Detail); Assert.Contains("非剩餘時間保證", item.Detail);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1f)]
    [InlineData(101f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void StorageLifeConsumersRejectInvalidLevelsUnderTheExistingPercentageContract(float? raw)
    {
        using var provider = new StorageLifeProvider(); provider.FirstLife = raw; provider.SecondLife = null; provider.Live.Refresh();
        int reads = provider.ValueReads; var facts = new BottleneckFacts { WorstDiskLifePercent = 1 };
        BottleneckFactsCollector.CollectLiveStorageLife(provider.Live, facts); var upgrade = new UpgradeFacts { WorstDiskLife = 1 };
        UpgradeFactsCollector.CollectLiveStorage(provider.Live, upgrade); var report = new HealthReport();
        report.Update(provider.Live, Array.Empty<VolumeInfo>()); var item = Assert.Single(report.Items, x => x.Label == "磁碟壽命／健康");
        Assert.Null(facts.WorstDiskLifePercent); Assert.Null(upgrade.WorstDiskLife);
        Assert.Null(provider.Live.CaptureStorageLifeSnapshot().RemainingPercent); Assert.Equal(55, upgrade.MaxDiskTempC);
        Assert.Equal("—", item.ValueText); Assert.Equal(Severity.Neutral, item.Severity);
        Assert.Contains("尚未確認", item.Detail); Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData("failed")]
    [InlineData("stale")]
    [InlineData("future")]
    [InlineData("disposed")]
    [InlineData("missing-id")]
    [InlineData("duplicate-id")]
    [InlineData("ambiguous-role")]
    [InlineData("no-devices")]
    public void StorageLifeConsumersRejectUnavailableEvidenceInsteadOfReusingRows(string state)
    {
        using var provider = new StorageLifeProvider(state);
        if (state == "failed")
        {
            provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations();
        }
        if (state == "stale") provider.Now = provider.Live.CurrentSensorFrame.CapturedTimestamp + Stopwatch.Frequency * 31;
        if (state == "future") provider.Now = provider.Live.CurrentSensorFrame.CapturedTimestamp - 1;
        if (state == "disposed") provider.Live.Dispose();
        foreach (var row in provider.Live.Drives) { row.RemainingLife = 100; row.TempC = 30; }
        int reads = provider.ValueReads; var value = provider.Live.CaptureStorageLifeSnapshot();
        var facts = new BottleneckFacts { WorstDiskLifePercent = 1 }; BottleneckFactsCollector.CollectLiveStorageLife(provider.Live, facts);
        var upgrade = new UpgradeFacts { WorstDiskLife = 1, MaxDiskTempC = 90 }; UpgradeFactsCollector.CollectLiveStorage(provider.Live, upgrade);
        var report = new HealthReport(); report.Update(provider.Live, Array.Empty<VolumeInfo>());
        Assert.Null(value.RemainingPercent); Assert.Equal("", value.DriveName); Assert.Null(facts.WorstDiskLifePercent);
        Assert.Null(upgrade.WorstDiskLife); Assert.Null(upgrade.MaxDiskTempC);
        var item = Assert.Single(report.Items, x => x.Label == "磁碟壽命／健康");
        Assert.Equal("—", item.ValueText); Assert.Equal(Severity.Neutral, item.Severity); Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(50f, 20f, 50.0, "SSD A")]
    [InlineData(null, 20f, 80.0, "SSD B")]
    [InlineData(50f, null, 50.0, "SSD A")]
    [InlineData(null, null, null, "")]
    [InlineData(90f, 25f, 75.0, "SSD B")]
    public void StorageLifeMinimumKeepsTheNameOfTheLowestAvailableReportedSample(float? first, float? second, double? expected, string name)
    {
        using var provider = new StorageLifeProvider(); provider.FirstLife = first; provider.SecondLife = second; provider.Live.Refresh();
        var value = provider.Live.CaptureStorageLifeSnapshot(); var facts = new BottleneckFacts();
        BottleneckFactsCollector.CollectLiveStorageLife(provider.Live, facts); var upgrade = new UpgradeFacts();
        UpgradeFactsCollector.CollectLiveStorage(provider.Live, upgrade);
        Assert.Equal(expected, value.RemainingPercent); Assert.Equal(name, value.DriveName);
        Assert.Equal(expected, facts.WorstDiskLifePercent); Assert.Equal(expected, upgrade.WorstDiskLife);
    }

    [Theory]
    [InlineData(30, 0, true)]
    [InlineData(30, 1, false)]
    [InlineData(0, -1, false)]
    public void StorageLifeSnapshotUsesTheExistingExactFreshnessBoundary(int seconds, int extraTicks, bool usable)
    {
        using var provider = new StorageLifeProvider();
        provider.Now = provider.Live.CurrentSensorFrame.CapturedTimestamp + seconds * Stopwatch.Frequency + extraTicks;
        var value = provider.Live.CaptureStorageLifeSnapshot();
        Assert.Equal(usable ? (double?)60 : null, value.RemainingPercent); Assert.Equal(usable ? "SSD A" : "", value.DriveName);
    }

    [Fact]
    public void StorageLifeConsumersIgnoreMutableRowsAndPendingProviderValues()
    {
        using var provider = new StorageLifeProvider(); provider.FirstLife = 2; provider.SecondLife = 99;
        provider.FirstTemperature = 90; provider.SecondTemperature = 100; provider.Live.Poll();
        foreach (var row in provider.Live.Drives) { row.RemainingLife = 100; row.TempC = 20; }
        int reads = provider.ValueReads; var facts = new BottleneckFacts(); BottleneckFactsCollector.CollectLiveStorageLife(provider.Live, facts);
        var upgrade = new UpgradeFacts(); UpgradeFactsCollector.CollectLiveStorage(provider.Live, upgrade);
        var report = new HealthReport(); report.Update(provider.Live, Array.Empty<VolumeInfo>());
        Assert.Equal(60, facts.WorstDiskLifePercent); Assert.Equal(60, upgrade.WorstDiskLife); Assert.Equal(55, upgrade.MaxDiskTempC);
        Assert.Equal("60 %", Assert.Single(report.Items, x => x.Label == "磁碟壽命／健康").ValueText);
        provider.Live.PublishSensorObservations(); UpgradeFactsCollector.CollectLiveStorage(provider.Live, upgrade);
        Assert.Equal(1, upgrade.WorstDiskLife); Assert.Equal(100, upgrade.MaxDiskTempC); Assert.Equal(reads, provider.ValueReads);
    }

    [Fact]
    public void StorageConsumersHonorCallerFramesAndClearFactsWhenTheServiceIsAbsent()
    {
        using var provider = new StorageLifeProvider(); var frame = provider.Live.CurrentSensorFrame;
        provider.FirstLife = 2; provider.SecondLife = 99; provider.FirstTemperature = 90; provider.SecondTemperature = 100;
        provider.Live.Refresh(); int reads = provider.ValueReads; var facts = new BottleneckFacts();
        BottleneckFactsCollector.CollectLiveStorageLife(provider.Live, facts, frame); var upgrade = new UpgradeFacts();
        UpgradeFactsCollector.CollectLiveStorage(provider.Live, upgrade, frame);
        Assert.Equal(60, facts.WorstDiskLifePercent); Assert.Equal(60, upgrade.WorstDiskLife); Assert.Equal(55, upgrade.MaxDiskTempC);
        BottleneckFactsCollector.CollectLiveStorageLife(null, facts); UpgradeFactsCollector.CollectLiveStorage(null, upgrade);
        Assert.Null(facts.WorstDiskLifePercent); Assert.Null(upgrade.WorstDiskLife); Assert.Null(upgrade.MaxDiskTempC);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Fact]
    public void HealthCapturesLifeAndSeparateSmartInventoryBeforeEarlierItemCallbacks()
    {
        using var provider = new StorageLifeProvider(); provider.Live.Drives[1].HealthSeverity = Severity.Good;
        provider.Live.Drives[1].HealthDetail = "old inventory"; var report = new HealthReport(); bool reentered = false;
        Assert.Single(report.Items, x => x.Label == "CPU 溫度").PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(HealthItem.Detail) || reentered) return;
            reentered = true; provider.FirstLife = 2; provider.SecondLife = null; provider.Live.Refresh();
            provider.Live.Drives[1].HealthSeverity = Severity.Critical; provider.Live.Drives[1].HealthDetail = "new inventory";
        };
        report.Update(provider.Live, Array.Empty<VolumeInfo>()); Assert.True(reentered);
        var item = Assert.Single(report.Items, x => x.Label == "磁碟壽命／健康");
        Assert.Equal("60 %", item.ValueText); Assert.Equal(Severity.Good, item.Severity);
        Assert.Contains("old inventory", item.Detail); Assert.DoesNotContain("new inventory", item.Detail);
        Assert.Contains("來源更新時間未知", item.Detail); report.Update(provider.Live, Array.Empty<VolumeInfo>());
        Assert.Equal("2 %", item.ValueText); Assert.Equal(Severity.Critical, item.Severity); Assert.Contains("new inventory", item.Detail);
    }

    [Theory]
    [InlineData(Severity.Neutral, "—")]
    [InlineData(Severity.Good, "既有 S.M.A.R.T. 未見警示")]
    [InlineData(Severity.Warning, "既有 S.M.A.R.T. 警示")]
    public void HealthDoesNotLabelGoodCachedSmartAsAbnormalWhenLifeIsMissing(Severity severity, string expected)
    {
        using var provider = new StorageLifeProvider(); provider.FirstLife = provider.SecondLife = null; provider.Live.Refresh();
        provider.Live.Drives[0].HealthSeverity = severity; var report = new HealthReport();
        report.Update(provider.Live, Array.Empty<VolumeInfo>()); var item = Assert.Single(report.Items, x => x.Label == "磁碟壽命／健康");
        Assert.Equal(expected, item.ValueText); Assert.Equal(severity, item.Severity); Assert.Contains("尚未確認", item.Detail);
        if (severity == Severity.Good) { Assert.DoesNotContain("異常", item.ValueText); Assert.DoesNotContain("異常", item.Detail); }
        if (severity != Severity.Neutral) Assert.Contains("來源更新時間未知", item.Detail);
    }

    [Fact]
    public void FailedLifeSampleDoesNotEraseASeparatelyReportedCachedSmartWarning()
    {
        using var provider = new StorageLifeProvider(); provider.Live.Drives[1].HealthSeverity = Severity.Serious;
        provider.Live.Drives[1].HealthDetail = "cached sector warning"; provider.Fail = true;
        Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations();
        var report = new HealthReport(); report.Update(provider.Live, Array.Empty<VolumeInfo>());
        var item = Assert.Single(report.Items, x => x.Label == "磁碟壽命／健康");
        Assert.Equal("既有 S.M.A.R.T. 警示", item.ValueText); Assert.Equal(Severity.Serious, item.Severity);
        Assert.Contains("cached sector warning", item.Detail); Assert.Contains("尚未確認", item.Detail);
        Assert.Contains("來源更新時間未知", item.Detail);
    }

    private sealed class StorageLifeProvider : IDisposable
    {
        public float? FirstLife = 60, SecondLife = 20, FirstTemperature = 40, SecondTemperature = 55;
        public long Now = Stopwatch.Frequency * 10;
        public bool Fail;
        public int ValueReads;
        public SensorService Live { get; }
        public StorageLifeProvider(string variant = "")
        {
            ISensor Sensor(int device, SensorType type, int index, string name, Func<float?> get)
                => TestSensor(name, type, variant == "missing-id" ? null
                    : new Identifier("storage", device.ToString(), type.ToString(), index.ToString()),
                    () => { ValueReads++; return get(); });
            ISensor[] Sensors(int device, string name, Func<float?> life, Func<float?> temperature)
            {
                var level = Sensor(device, SensorType.Level, 0, name, life);
                var temp = Sensor(device, SensorType.Temperature, 0, "Temperature", temperature);
                return variant == "duplicate-id" ? [level, level, temp, temp]
                    : variant == "ambiguous-role" ? [level, temp, Sensor(device, SensorType.Level, 1, name, life),
                        Sensor(device, SensorType.Temperature, 1, "Temperature", temperature)] : [level, temp];
            }
            void Update() { if (Fail) throw new InvalidOperationException("Injected storage life poll failure"); }
            IHardware[] devices = variant == "no-devices" ? [] :
                [TestHardware(new Identifier("storage", "0"), "SSD A", Sensors(0, variant == "first-consumed"
                    ? "Percentage Used" : "Remaining Life", () => FirstLife, () => FirstTemperature), Update, HardwareType.Storage),
                 TestHardware(new Identifier("storage", "1"), "SSD B", Sensors(1, "Percentage Used",
                     () => SecondLife, () => SecondTemperature), Update, HardwareType.Storage)];
            Live = new SensorService(TestComputer(devices), () => { }, () => { }, () => Now);
        }
        public void Dispose() => Live.Dispose();
    }

    private sealed class CoreLoadProvider : IDisposable
    {
        public float?[] Loads = [10, 10, 10, 99];
        public long Now = Stopwatch.Frequency * 10;
        public bool Fail;
        public int ValueReads;
        public SensorService Live { get; }

        public CoreLoadProvider(string variant = "")
        {
            ISensor Sensor(string name, SensorType type, int index, Func<float?> get, int device)
                => TestSensor(name, type, variant == "missing-id" ? null
                    : new Identifier("intelcpu", device.ToString(), type.ToString(), index.ToString()),
                    () => { ValueReads++; return get(); });
            ISensor[] Sensors(int device)
            {
                var sensors = new List<ISensor>(); int count = variant == "three-cores" ? 3 : 4;
                for (int i = 0; i < count; i++)
                {
                    int index = i; string name = variant == "hybrid-role" && i == 0 ? "P-Core #1" : $"CPU Core #{i + 1}";
                    if (variant == "clock-only-core" && i == 0) sensors.Add(Sensor(name, SensorType.Clock, i, () => 3000, device));
                    else sensors.Add(Sensor(name, SensorType.Load, i, () => Loads[index], device));
                }
                if (variant == "duplicate-id") sensors.Add(sensors[0]);
                if (variant is "ambiguous-role" or "alias-role" or "hybrid-role")
                    sensors.Add(Sensor(variant == "hybrid-role" ? "E-Core #1"
                        : variant == "alias-role" ? "CPU Core #1 Thread #2" : "CPU Core #1", SensorType.Load, 10, () => 100, device));
                return sensors.ToArray();
            }
            void Update() { if (Fail) throw new InvalidOperationException("Injected core load poll failure"); }
            var devices = new List<IHardware>();
            if (variant != "no-devices") devices.Add(TestHardware(new Identifier("intelcpu", "0"), "CPU", Sensors(0), Update, HardwareType.Cpu));
            if (variant == "multiple-devices") devices.Add(TestHardware(new Identifier("intelcpu", "1"), "CPU two", Sensors(1), Update, HardwareType.Cpu));
            Live = new SensorService(TestComputer(devices.ToArray()), () => { }, () => { }, () => Now);
        }
        public BottleneckFacts Collect()
        {
            var facts = new BottleneckFacts(); BottleneckFactsCollector.CollectLiveCores(Live, facts); return facts;
        }
        public void Dispose() => Live.Dispose();
    }

    private sealed class AuxiliaryTemperatureProvider : IDisposable
    {
        public float? Vrm = 70, FirstDrive = 40, SecondDrive = 55;
        public long Now = Stopwatch.Frequency * 10;
        public bool Fail;
        public int ValueReads;
        public SensorService Live { get; }

        public AuxiliaryTemperatureProvider(string variant = "")
        {
            ISensor Sensor(string device, int index, string name, Func<float?> get)
                => TestSensor(name, SensorType.Temperature, variant == "missing-id" ? null : new Identifier(device, "temperature", index.ToString()),
                    () => { ValueReads++; return get(); });
            ISensor[] Sensors(string device, string name, Func<float?> get)
            {
                var sensor = Sensor(device, 0, name, get);
                return variant == "duplicate-id" ? [sensor, sensor]
                    : variant == "ambiguous-role" ? [sensor, Sensor(device, 1, name, get)] : [sensor];
            }
            void Update() { if (Fail) throw new InvalidOperationException("Injected auxiliary poll failure"); }
            var devices = new List<IHardware>();
            if (variant != "no-devices")
            {
                if (variant != "no-board") devices.Add(TestHardware(new Identifier("board", "0"), "Board",
                    Sensors("board0", "VRM", () => Vrm), Update, HardwareType.Motherboard));
                if (variant == "two-boards") devices.Add(TestHardware(new Identifier("board", "1"), "Board two",
                    Sensors("board1", "VRM", () => 80), Update, HardwareType.Motherboard));
                devices.Add(TestHardware(new Identifier("storage", "0"), "SSD A", Sensors("storage0", "Temperature", () => FirstDrive), Update, HardwareType.Storage));
                devices.Add(TestHardware(new Identifier("storage", "1"), "SSD B", Sensors("storage1", "Temperature", () => SecondDrive), Update, HardwareType.Storage));
            }
            Live = new SensorService(TestComputer(devices.ToArray()), () => { }, () => { }, () => Now);
        }
        public void Dispose() => Live.Dispose();
    }

    [Fact]
    public void CpuPresentationUsesPublishedFrameInsteadOfLiveProviderCache()
    {
        using var provider = new DiagnosticCpuProvider();
        provider.Load = 99; provider.Temperature = 90; provider.Clock = 5000; provider.Live.Poll();
        int reads = provider.ValueReads;
        Assert.Equal(0, provider.Live.CpuLoadValue); Assert.Equal("0 %", provider.Live.CpuLoadText);
        Assert.Equal(40, provider.Live.CpuTemp); Assert.Equal("40 °C", provider.Live.CpuTempText);
        Assert.Equal(3000, provider.Live.CpuClockValue); Assert.Equal("3000 MHz", provider.Live.CpuClockText);
        Assert.Equal(reads, provider.ValueReads);
        provider.Live.PublishSensorObservations();
        Assert.Equal(99, provider.Live.CpuLoadValue); Assert.Equal(90, provider.Live.CpuTemp); Assert.Equal(5000, provider.Live.CpuClockValue);
        provider.Load = 0; provider.Temperature = null; provider.Clock = null; provider.Live.Refresh();
        reads = provider.ValueReads;
        Assert.True(provider.Live.HasCpuLoad); Assert.Equal("0 %", provider.Live.CpuLoadText);
        Assert.False(provider.Live.HasCpuTemp); Assert.Null(provider.Live.CpuTemp); Assert.Equal("—", provider.Live.CpuTempText);
        Assert.Null(provider.Live.CpuClockValue); Assert.Equal("—", provider.Live.CpuClockText);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData("failed")]
    [InlineData("stale")]
    [InlineData("future")]
    [InlineData("disposed")]
    [InlineData("multiple-devices")]
    [InlineData("missing-id")]
    [InlineData("duplicate-id")]
    [InlineData("ambiguous-role")]
    public void CpuPresentationRejectsUnavailablePublishedEvidence(string state)
    {
        using var provider = new DiagnosticCpuProvider(state);
        if (state == "failed") { provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations(); }
        if (state == "stale") provider.Now += Stopwatch.Frequency * 31;
        if (state == "future") provider.Now--;
        if (state == "disposed") provider.Live.Dispose();
        int reads = provider.ValueReads;
        Assert.Null(provider.Live.CpuLoadValue); Assert.False(provider.Live.HasCpuLoad); Assert.Equal("—", provider.Live.CpuLoadText);
        Assert.Equal(Severity.Neutral, provider.Live.CpuLoadSeverity); Assert.Equal(0, provider.Live.CpuLoad);
        Assert.Null(provider.Live.CpuTemp); Assert.False(provider.Live.HasCpuTemp); Assert.Equal("—", provider.Live.CpuTempText);
        Assert.Equal(Severity.Neutral, provider.Live.CpuTempSeverity); Assert.Equal(0, provider.Live.CpuTempPercent);
        Assert.Null(provider.Live.CpuClockValue); Assert.Equal("—", provider.Live.CpuClockText); Assert.Equal(0, provider.Live.CpuClock);
        Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(50f)]
    [InlineData(100f)]
    public void CpuPresentationPreservesRealZeroAndValidLoad(float load)
    {
        using var provider = new DiagnosticCpuProvider(); provider.Load = load; provider.Live.Refresh();
        Assert.True(provider.Live.HasCpuLoad); Assert.Equal((double)load, provider.Live.CpuLoadValue);
        Assert.Equal($"{load:0} %", provider.Live.CpuLoadText); Assert.Equal(Health.Load(load), provider.Live.CpuLoadSeverity);
        Assert.True(provider.Live.HasCpuTemp); Assert.Equal(40, provider.Live.CpuTempPercent);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(101f)]
    public void CpuPresentationKeepsIndependentFieldsWhenLoadIsInvalid(float? load)
    {
        using var provider = new DiagnosticCpuProvider(); provider.Load = load; provider.Live.Refresh();
        Assert.Null(provider.Live.CpuLoadValue); Assert.False(provider.Live.HasCpuLoad); Assert.Equal("—", provider.Live.CpuLoadText);
        Assert.Equal(Severity.Neutral, provider.Live.CpuLoadSeverity); Assert.Equal(40, provider.Live.CpuTemp);
        Assert.Equal(3000, provider.Live.CpuClockValue);
    }

    [Fact]
    public void CpuPresentationTemperatureFallbackUsesAbsoluteCoreReadings()
    {
        var cpu = TestHardware(new Identifier("intelcpu", "0"), "CPU",
            [TestSensor("CPU Package", SensorType.Temperature, new Identifier("cpu", "temp", "0"), () => null),
             TestSensor("CPU Core #1", SensorType.Temperature, new Identifier("cpu", "temp", "1"), () => 50),
             TestSensor("CPU Core #2 TjMax", SensorType.Temperature, new Identifier("cpu", "temp", "2"), () => 99)],
            () => { }, HardwareType.Cpu);
        using var live = new SensorService(TestComputer(cpu), () => { }, () => { });
        Assert.Equal(50, live.CpuTemp); Assert.Equal("50 °C", live.CpuTempText); Assert.True(live.HasCpuTemp);
    }

    [Fact]
    public void CpuPresentationFailureAndElapsedTimeNotifyEveryBoundCpuProperty()
    {
        using var provider = new DiagnosticCpuProvider();
        var notified = new HashSet<string>();
        provider.Live.PropertyChanged += (_, e) => { if (e.PropertyName is not null) notified.Add(e.PropertyName); };
        string[] required = ["CpuLoad", "CpuLoadValue", "HasCpuLoad", "CpuLoadText", "CpuLoadSeverity",
            "CpuTemp", "HasCpuTemp", "CpuTempText", "CpuTempPercent", "CpuTempSeverity", "CpuClock", "CpuClockValue", "CpuClockText"];
        provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations();
        Assert.All(required, name => Assert.Contains(name, notified)); Assert.Equal("—", provider.Live.CpuLoadText);
        notified.Clear(); provider.Fail = false; provider.Live.Refresh();
        Assert.All(required, name => Assert.Contains(name, notified)); Assert.Equal("0 %", provider.Live.CpuLoadText);
        notified.Clear(); provider.Now += Stopwatch.Frequency * 31; provider.Live.PublishSensorObservations();
        Assert.All(required, name => Assert.Contains(name, notified)); Assert.Equal("—", provider.Live.CpuLoadText);
    }

    [Fact]
    public void CpuElectricalPresentationWaitsForPublicationAndKeepsReportedPowerUnconfirmed()
    {
        using var provider = new ElectricalPresentationProvider();
        provider.Power = 200; provider.Voltage = 1.5f; provider.Bus = 110; provider.Vrm = 80; provider.Live.Poll();
        int reads = provider.ValueReads;
        Assert.Equal(90, provider.Live.CpuPackagePowerSensorW); Assert.Equal("90 W（未驗證）", provider.Live.CpuPackagePowerSensorText);
        Assert.Equal(1.25, provider.Live.CpuVoltage); Assert.Equal("1.25 V", provider.Live.CpuVoltText);
        Assert.Equal("100 MHz", provider.Live.CpuBusText); Assert.Equal(50, provider.Live.VrmTempC);
        Assert.Null(provider.Live.CpuPowerW); Assert.Equal("—", provider.Live.CpuPowerText);
        Assert.Contains("來源內部更新時間未知", provider.Live.CpuPowerStateText); Assert.Contains("未綁定此感測器／插槽", provider.Live.CpuPowerStateText);
        Assert.Equal(reads, provider.ValueReads); Assert.False(RaplEnergyGate.IsProbing);
        provider.Live.PublishSensorObservations();
        Assert.Equal(200, provider.Live.CpuPackagePowerSensorW); Assert.Equal("200 W（未驗證）", provider.Live.CpuPackagePowerSensorText);
        Assert.Equal(1.5, provider.Live.CpuVoltage); Assert.Equal("110 MHz", provider.Live.CpuBusText); Assert.Equal(80, provider.Live.VrmTempC);
        var power = Assert.Single(provider.Live.CurrentSensorFrame.Readings, r => r.Name == "CPU Package");
        Assert.Equal(FactAvailability.Unknown, power.Availability); Assert.Equal(200, power.Value); Assert.False(power.IsUsable);
        Assert.Null(provider.Live.CpuPowerW); Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData("failed")]
    [InlineData("stale")]
    [InlineData("future")]
    [InlineData("disposed")]
    [InlineData("multiple-devices")]
    [InlineData("missing-id")]
    [InlineData("duplicate-id")]
    [InlineData("ambiguous-role")]
    public void CpuElectricalPresentationRejectsStaleFailedOrAmbiguousReports(string state)
    {
        using var provider = new ElectricalPresentationProvider(state);
        if (state == "failed") { provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations(); }
        if (state == "stale") provider.Now += Stopwatch.Frequency * 31;
        if (state == "future") provider.Now--;
        if (state == "disposed") provider.Live.Dispose();
        int reads = provider.ValueReads;
        Assert.Null(provider.Live.CpuPackagePowerSensorW); Assert.Equal("—", provider.Live.CpuPackagePowerSensorText);
        Assert.Null(provider.Live.CpuVoltage); Assert.Equal("—", provider.Live.CpuVoltText); Assert.Equal("—", provider.Live.CpuBusText);
        Assert.Null(provider.Live.CpuPowerW); Assert.Equal("—", provider.Live.CpuPowerText);
        Assert.Equal(state == "multiple-devices" ? (double?)50 : null, provider.Live.VrmTempC);
        Assert.Contains("不採用舊快取", provider.Live.CpuPowerStateText); Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData("power", null)]
    [InlineData("power", 0f)]
    [InlineData("power", -1f)]
    [InlineData("power", float.NaN)]
    [InlineData("power", float.PositiveInfinity)]
    [InlineData("power", 2001f)]
    [InlineData("voltage", null)]
    [InlineData("voltage", float.NaN)]
    [InlineData("voltage", 25f)]
    [InlineData("bus", 0f)]
    [InlineData("bus", float.NaN)]
    [InlineData("bus", 12001f)]
    [InlineData("vrm", 0f)]
    [InlineData("vrm", float.NaN)]
    [InlineData("vrm", 131f)]
    public void CpuElectricalPresentationInvalidFieldsDoNotEraseIndependentObservations(string role, float? value)
    {
        using var provider = new ElectricalPresentationProvider();
        if (role == "power") provider.Power = value; else if (role == "voltage") provider.Voltage = value;
        else if (role == "bus") provider.Bus = value; else provider.Vrm = value;
        provider.Live.Refresh(); int reads = provider.ValueReads;
        Assert.Equal(role == "power" ? null : (double?)90, provider.Live.CpuPackagePowerSensorW);
        Assert.Equal(role == "power" ? "—" : "90 W（未驗證）", provider.Live.CpuPackagePowerSensorText);
        Assert.Equal(role == "voltage" ? null : (double?)1.25, provider.Live.CpuVoltage);
        Assert.Equal(role == "voltage" ? "—" : "1.25 V", provider.Live.CpuVoltText);
        Assert.Equal(role == "bus" ? "—" : "100 MHz", provider.Live.CpuBusText);
        Assert.Equal(role == "vrm" ? null : (double?)50, provider.Live.VrmTempC);
        Assert.Null(provider.Live.CpuPowerW); Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData(RaplGateVerdict.Unknown)]
    [InlineData(RaplGateVerdict.Trusted)]
    [InlineData(RaplGateVerdict.NotResponding)]
    [InlineData(RaplGateVerdict.NoCounter)]
    public void UnboundGlobalRaplVerdictCannotApproveOrRejectASpecificSensorReport(RaplGateVerdict verdict)
    {
        Assert.Equal("90 W（未驗證）", SensorService.FormatCpuPackagePowerSensorText(90, verdict));
        Assert.Equal("—", SensorService.FormatCpuPackagePowerSensorText(double.NaN, verdict));
        Assert.Equal("—", SensorService.FormatCpuPackagePowerSensorText(double.PositiveInfinity, verdict));
        Assert.Equal("—", SensorService.FormatCpuPackagePowerSensorText(null, verdict));
        Assert.False(RaplEnergyGate.IsProbing);
    }

    [Fact]
    public void CpuElectricalPresentationNotifiesFailuresExpiryAndConfirmedRecovery()
    {
        using var provider = new ElectricalPresentationProvider(); var notified = new HashSet<string>();
        provider.Live.PropertyChanged += (_, e) => { if (e.PropertyName is not null) notified.Add(e.PropertyName); };
        string[] required = ["CpuPackagePowerSensorW", "CpuPackagePowerSensorText", "CpuPowerText", "CpuPowerStateText",
            "CpuVoltage", "CpuVoltText", "CpuBusText", "CpuPowerW", "VrmTempC"];
        provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations();
        Assert.All(required, name => Assert.Contains(name, notified)); Assert.Equal("—", provider.Live.CpuPackagePowerSensorText);
        notified.Clear(); provider.Fail = false; provider.Live.Refresh();
        Assert.All(required, name => Assert.Contains(name, notified)); Assert.Equal("90 W（未驗證）", provider.Live.CpuPackagePowerSensorText);
        notified.Clear(); provider.Now += Stopwatch.Frequency * 31; provider.Live.PublishSensorObservations();
        Assert.All(required, name => Assert.Contains(name, notified)); Assert.Equal("—", provider.Live.CpuBusText);
    }

    public sealed class ElectricalPresentationProvider : IDisposable
    {
        public float? Power = 90, Voltage = 1.25f, Bus = 100, Vrm = 50;
        public long Now = Stopwatch.Frequency * 10;
        public bool Fail;
        public int ValueReads;
        public SensorService Live { get; }
        public ElectricalPresentationProvider(string variant = "")
        {
            ISensor Sensor(string device, string name, SensorType type, int index, Func<float?> get)
                => TestSensor(name, type, variant == "missing-id" ? null : new Identifier(device, type.ToString(), index.ToString()),
                    () => { ValueReads++; return get(); });
            ISensor[] Sensors(string device, params (string Name, SensorType Type, Func<float?> Get)[] fields)
            {
                var sensors = fields.Select((f, i) => Sensor(device, f.Name, f.Type, i, f.Get)).ToList();
                if (variant == "duplicate-id") sensors.AddRange(sensors.ToArray());
                if (variant == "ambiguous-role") sensors.AddRange(fields.Select((f, i) => Sensor(device, f.Name, f.Type, i + 100, f.Get)));
                return sensors.ToArray();
            }
            void Update() { if (Fail) throw new InvalidOperationException("Injected electrical presentation poll failure"); }
            IHardware Cpu(int index) => TestHardware(new Identifier("intelcpu", index.ToString()), "CPU",
                Sensors("cpu" + index, ("CPU Package", SensorType.Power, () => Power),
                    ("CPU Core", SensorType.Voltage, () => Voltage), ("Bus Speed", SensorType.Clock, () => Bus)), Update, HardwareType.Cpu);
            var devices = new List<IHardware> { Cpu(0), TestHardware(new Identifier("board", "0"), "Board",
                Sensors("board0", ("VRM", SensorType.Temperature, () => Vrm)), Update, HardwareType.Motherboard) };
            if (variant == "multiple-devices") devices.Add(Cpu(1));
            Live = new SensorService(TestComputer(devices.ToArray()), () => { }, () => { }, () => Now);
        }
        public void Dispose() => Live.Dispose();
    }

    [Fact]
    public void GpuSummaryUsesPublishedValuesInsteadOfMutableRowsOrPendingCaches()
    {
        using var provider = new DiagnosticGpuProvider();
        provider.Live.PrimaryGpu!.LoadPercent = 99; provider.Live.PrimaryGpu.TempC = 90;
        provider.Load = 50; provider.Temperature = 80; provider.Live.Poll(); int reads = provider.ValueReads;
        Assert.Equal(0, provider.Live.GpuLoadValue); Assert.True(provider.Live.HasGpuLoad); Assert.Equal("0 %", provider.Live.GpuLoadText);
        Assert.Equal(40, provider.Live.GpuTempValue); Assert.True(provider.Live.HasGpuTemp); Assert.Equal("40 °C", provider.Live.GpuTempText);
        Assert.Equal(40, provider.Live.GpuTempPercent); Assert.Equal(reads, provider.ValueReads);
        provider.Live.PublishSensorObservations();
        Assert.Equal(50, provider.Live.GpuLoadValue); Assert.Equal(80, provider.Live.GpuTempValue); Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData("failed")]
    [InlineData("stale")]
    [InlineData("future")]
    [InlineData("disposed")]
    [InlineData("missing-id")]
    [InlineData("duplicate-id")]
    [InlineData("ambiguous-role")]
    [InlineData("no-gpu")]
    public void GpuSummaryRejectsUnavailablePublishedReadingsWithoutInventingIdle(string state)
    {
        using var provider = new DiagnosticGpuProvider(state);
        if (state == "failed") { provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations(); }
        if (state == "stale") provider.Now += Stopwatch.Frequency * 31;
        if (state == "future") provider.Now--;
        if (state == "disposed") provider.Live.Dispose();
        int reads = provider.ValueReads;
        Assert.Null(provider.Live.GpuLoadValue); Assert.False(provider.Live.HasGpuLoad); Assert.Equal("—", provider.Live.GpuLoadText);
        Assert.Null(provider.Live.GpuTempValue); Assert.False(provider.Live.HasGpuTemp); Assert.Equal("—", provider.Live.GpuTempText);
        Assert.Equal(0, provider.Live.GpuTempPercent); Assert.Equal(reads, provider.ValueReads);
        Assert.Equal(state is not ("disposed" or "no-gpu"), provider.Live.HasGpu);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(50f)]
    [InlineData(100f)]
    public void GpuSummaryRetainsRealZeroAndValidLoad(float load)
    {
        using var provider = new DiagnosticGpuProvider(); provider.Load = load; provider.Live.Refresh();
        Assert.True(provider.Live.HasGpuLoad); Assert.Equal((double)load, provider.Live.GpuLoadValue);
        Assert.Equal($"{load:0} %", provider.Live.GpuLoadText); Assert.Equal(40, provider.Live.GpuTempValue);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(101f)]
    public void GpuSummaryInvalidLoadDoesNotDiscardIndependentTemperature(float? load)
    {
        using var provider = new DiagnosticGpuProvider(); provider.Load = load; provider.Live.Refresh();
        Assert.Null(provider.Live.GpuLoadValue); Assert.Equal("—", provider.Live.GpuLoadText);
        Assert.Equal(40, provider.Live.GpuTempValue); Assert.True(provider.Live.HasGpuTemp);
        provider.Temperature = null; provider.Load = 0; provider.Live.Refresh();
        Assert.Equal(0, provider.Live.GpuLoadValue); Assert.True(provider.Live.HasGpuLoad);
        Assert.Null(provider.Live.GpuTempValue); Assert.False(provider.Live.HasGpuTemp);
    }

    [Fact]
    public void GpuSummaryPrimaryIdentitySurvivesPresentationReorderAndCannotUseASecondGpu()
    {
        using var provider = new DiagnosticGpuProvider("two-devices"); var primary = provider.Live.PrimaryGpu;
        provider.Live.Gpus.Move(1, 0);
        Assert.Same(primary, provider.Live.PrimaryGpu); Assert.Equal("GPU", provider.Live.PrimaryGpu!.Name);
        Assert.Equal(0, provider.Live.GpuLoadValue); Assert.Equal(40, provider.Live.GpuTempValue);
        provider.Live.Gpus.Clear(); provider.Live.Gpus.Add(new GpuRow("Unrelated public row") { LoadPercent = 99, TempC = 99 });
        Assert.Same(primary, provider.Live.PrimaryGpu); Assert.True(provider.Live.HasGpu);
        provider.Load = null; provider.Temperature = null; provider.Live.Refresh();
        Assert.Null(provider.Live.GpuLoadValue); Assert.Null(provider.Live.GpuTempValue);
        Assert.Equal("—", provider.Live.GpuLoadText); Assert.Equal("—", provider.Live.GpuTempText);
    }

    [Fact]
    public void GpuSummaryFailureExpiryAndRecoveryNotifyAllBoundProperties()
    {
        using var provider = new DiagnosticGpuProvider(); var notified = new HashSet<string>();
        provider.Live.PropertyChanged += (_, e) => { if (e.PropertyName is not null) notified.Add(e.PropertyName); };
        string[] required = ["HasGpu", "PrimaryGpu", "GpuLoadValue", "HasGpuLoad", "GpuLoadText",
            "GpuTempValue", "HasGpuTemp", "GpuTempText", "GpuTempPercent"];
        provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations();
        Assert.All(required, name => Assert.Contains(name, notified)); Assert.Equal("—", provider.Live.GpuTempText);
        notified.Clear(); provider.Fail = false; provider.Live.Refresh();
        Assert.All(required, name => Assert.Contains(name, notified)); Assert.Equal("0 %", provider.Live.GpuLoadText);
        notified.Clear(); provider.Now += Stopwatch.Frequency * 31; provider.Live.PublishSensorObservations();
        Assert.All(required, name => Assert.Contains(name, notified)); Assert.Equal("—", provider.Live.GpuLoadText);
    }

    [Fact]
    public void GpuRowsAndAiUsePublishedEvidenceWithoutReadingPendingProviderCaches()
    {
        using var provider = new DiagnosticGpuProvider(); var row = provider.Live.PrimaryGpu!;
        row.LoadPercent = 99; row.TempC = 99; row.CoreClockMHz = 9999; row.VramUsedMB = 9999;
        provider.Load = 75; provider.Temperature = 80; provider.CoreClock = 2400; provider.Used = 6000; provider.Live.Poll();
        int reads = provider.ValueReads;
        Assert.Equal(0, row.LoadValue); Assert.Equal(40, row.TempC); Assert.Equal(1800, row.CoreClockMHz);
        Assert.Equal(4096, row.VramUsedMB); Assert.Equal(0, row.FanPercent); Assert.Equal("0 %", row.FanText);
        Assert.Equal("60 °C", row.HotSpotText); Assert.Equal("65 °C", row.VramTempText);
        Assert.Contains("核心 1800 MHz", AiSnapshotBuilder.BuildGpuSummary(provider.Live));
        Assert.Contains("4096 / 8192 MB", AiSnapshotBuilder.BuildGpuSummary(provider.Live));
        Assert.Equal(reads, provider.ValueReads);
        provider.Live.PublishSensorObservations();
        Assert.Equal(75, row.LoadValue); Assert.Equal(80, row.TempC); Assert.Equal(2400, row.CoreClockMHz);
        Assert.Contains("6000 / 8192 MB", AiSnapshotBuilder.BuildGpuSummary(provider.Live)); Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData("missing")] [InlineData("failed")] [InlineData("stale")] [InlineData("future")]
    [InlineData("disposed")] [InlineData("missing-id")] [InlineData("duplicate-id")] [InlineData("ambiguous-role")]
    public void GpuRowsRejectUnavailableEvidenceAcrossAllDisplayFields(string state)
    {
        using var provider = new DiagnosticGpuProvider(state); var row = provider.Live.PrimaryGpu!;
        if (state == "missing")
        {
            provider.Load = provider.Temperature = provider.CoreClock = provider.MemoryClock = provider.Fan = provider.Power
                = provider.Used = provider.Total = provider.HotSpot = provider.VramTemperature = null; provider.Live.Refresh();
        }
        if (state == "failed") { provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations(); }
        if (state is "stale" or "future") provider.Now += state == "stale" ? Stopwatch.Frequency * 31 : -1;
        if (state == "disposed") provider.Live.Dispose();
        int reads = provider.ValueReads;
        Assert.Null(row.LoadValue); Assert.False(row.HasLoad); Assert.Null(row.TempC); Assert.Null(row.HotSpotC); Assert.Null(row.VramTempC);
        Assert.All(new[] { row.LoadText, row.TempText, row.HotSpotText, row.VramTempText, row.CoreClockText,
            row.MemClockText, row.FanText, row.PowerText, row.VramText }, text => Assert.Equal("—", text));
        if (state == "disposed") Assert.Empty(AiSnapshotBuilder.BuildGpuSummary(provider.Live));
        else Assert.Equal("顯示卡：GPU　負載 —　溫度 —　核心 —　顯示記憶體 —", AiSnapshotBuilder.BuildGpuSummary(provider.Live));
        Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData("load")] [InlineData("core")] [InlineData("memory")] [InlineData("fan")]
    [InlineData("power")] [InlineData("hotspot")] [InlineData("vramtemp")]
    public void GpuRowsRejectInvalidFieldsWithoutDiscardingIndependentTemperature(string field)
    {
        using var provider = new DiagnosticGpuProvider();
        switch (field)
        {
            case "load": provider.Load = 101; break; case "core": provider.CoreClock = float.NaN; break;
            case "memory": provider.MemoryClock = float.PositiveInfinity; break; case "fan": provider.Fan = -1; break;
            case "power": provider.Power = 0; break; case "hotspot": provider.HotSpot = 255; break;
            case "vramtemp": provider.VramTemperature = -273; break;
        }
        provider.Live.Refresh(); var row = provider.Live.PrimaryGpu!;
        string actual = field switch { "load" => row.LoadText, "core" => row.CoreClockText, "memory" => row.MemClockText,
            "fan" => row.FanText, "power" => row.PowerText, "hotspot" => row.HotSpotText, _ => row.VramTempText };
        Assert.Equal("—", actual); Assert.Equal("40 °C", row.TempText); Assert.Equal("4096 / 8192 MB", row.VramText);
    }

    [Theory]
    [InlineData(0f)] [InlineData(100f)]
    public void GpuRowsKeepRealZeroLoadAndFanAndEmptyVram(float load)
    {
        using var provider = new DiagnosticGpuProvider(); provider.Load = load; provider.Fan = 0; provider.Used = 0; provider.Live.Refresh();
        var row = provider.Live.PrimaryGpu!; Assert.True(row.HasLoad); Assert.Equal((double)load, row.LoadValue);
        Assert.Equal($"{load:0} %", row.LoadText); Assert.Equal("0 %", row.FanText); Assert.Equal("0 / 8192 MB", row.VramText);
        Assert.Contains("0 / 8192 MB", AiSnapshotBuilder.BuildGpuSummary(provider.Live));
    }

    [Theory]
    [InlineData(null, 8192f, "— / 8192 MB（已用未知）")]
    [InlineData(0f, null, "0 MB（總量未知）")]
    [InlineData(4096f, null, "4096 MB（總量未知）")]
    [InlineData(4096f, 0f, "4096 MB（總量未知）")]
    [InlineData(9000f, 8192f, "— / 8192 MB（已用未知）")]
    [InlineData(null, null, "—")]
    public void GpuRowsDoNotInventTheMissingSideOfVram(float? used, float? total, string expected)
    {
        using var provider = new DiagnosticGpuProvider(); provider.Used = used; provider.Total = total; provider.Live.Refresh();
        Assert.Equal(expected, provider.Live.PrimaryGpu!.VramText);
        Assert.Contains("顯示記憶體 " + expected, AiSnapshotBuilder.BuildGpuSummary(provider.Live));
    }

    [Fact]
    public void GpuRowsNotifyFailedAndExpiredObservationsThenRecoverWithoutRebuilding()
    {
        using var provider = new DiagnosticGpuProvider(); var row = provider.Live.PrimaryGpu!; var names = new HashSet<string>();
        row.PropertyChanged += (_, e) => { if (e.PropertyName is not null) names.Add(e.PropertyName); };
        string[] required = ["HasLoad", "LoadValue", "LoadText", "TempText", "HotSpotText", "VramTempText",
            "CoreClockText", "MemClockText", "FanText", "PowerText", "VramText", "TempSeverity"];
        provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations();
        Assert.All(required, name => Assert.Contains(name, names)); Assert.False(row.HasLoad);
        names.Clear(); provider.Fail = false; provider.Live.Refresh();
        Assert.All(required, name => Assert.Contains(name, names)); Assert.Equal("0 %", row.LoadText);
        names.Clear(); provider.Now += Stopwatch.Frequency * 31; provider.Live.PublishSensorObservations();
        Assert.All(required, name => Assert.Contains(name, names)); Assert.Equal("—", row.LoadText);
    }

    [Fact]
    public void GpuRowsKeepPerDeviceIdentityWhenPublicRowsMoveAndMissingPrimaryCannotUseSecondCard()
    {
        using var provider = new DiagnosticGpuProvider("two-devices"); var primary = provider.Live.Gpus[0]; var second = provider.Live.Gpus[1];
        provider.Live.Gpus.Move(1, 0); provider.Live.Refresh();
        Assert.Equal("0 %", primary.LoadText); Assert.Equal("99 %", second.LoadText); Assert.Equal("2000 MHz", second.CoreClockText);
        provider.Live.Gpus.Clear(); provider.Live.Gpus.Add(new GpuRow("Replacement") { LoadPercent = 50 });
        provider.Load = null; provider.Temperature = null; provider.Live.Refresh();
        Assert.Equal("—", primary.LoadText); Assert.Equal("99 %", second.LoadText);
        Assert.Contains("顯示卡：GPU　負載 —　溫度 —", AiSnapshotBuilder.BuildGpuSummary(provider.Live));
        Assert.DoesNotContain("Replacement", AiSnapshotBuilder.BuildGpuSummary(provider.Live));
    }

    [Fact]
    public void ReentrantGpuRowPublicationCannotOverwriteNewerRowsWithOlderCachedValues()
    {
        using var provider = new DiagnosticGpuProvider("two-devices"); var row = provider.Live.Gpus[0]; bool reentered = false;
        row.PropertyChanged += (_, _) =>
        {
            if (reentered) return; reentered = true; provider.Load = 75; provider.Temperature = 80; provider.Live.Refresh();
        };
        provider.Load = 25; provider.Live.Refresh();
        Assert.True(reentered); Assert.Equal("75 %", row.LoadText); Assert.Equal("80 °C", row.TempText);
        Assert.Equal("99 %", provider.Live.Gpus[1].LoadText);
        Assert.Contains("負載 75 %　溫度 80 °C", AiSnapshotBuilder.BuildGpuSummary(provider.Live));
    }

    [Fact]
    public void AiGpuSummaryDoesNotInventAGpuWhenServiceOrInventoryIsAbsent()
    {
        Assert.Empty(AiSnapshotBuilder.BuildGpuSummary(null));
        using var provider = new DiagnosticGpuProvider("no-gpu"); Assert.Empty(AiSnapshotBuilder.BuildGpuSummary(provider.Live));
    }

    private static ISensor TestSensor(string name, SensorType type, Identifier? id, Func<float?> value)
        => Fake<ISensor>((method, _) => method.Name switch
        {
            "get_Name" => name, "get_SensorType" => type, "get_Identifier" => id, "get_Value" => value(), _ => null,
        });

    private static IHardware TestHardware(Identifier id, string name, ISensor[] sensors, Action update,
        HardwareType type = HardwareType.GpuNvidia)
        => Fake<IHardware>((method, _) => method.Name switch
        {
            "get_Name" => name, "get_HardwareType" => type, "get_Identifier" => id,
            "get_Sensors" => sensors, "get_SubHardware" => Array.Empty<IHardware>(), "Update" => Run(update), _ => null,
        });

    private static IComputer TestComputer(params IHardware[] hardware)
    {
        IComputer computer = null!;
        computer = Fake<IComputer>((method, args) => method.Name switch
        {
            "get_Hardware" => hardware,
            "Accept" => Run(() => ((IVisitor)args![0]!).VisitComputer(computer)),
            "Traverse" => Run(() => { foreach (var device in hardware) ((IVisitor)args![0]!).VisitHardware(device); }),
            _ => null,
        });
        return computer;
    }

    private static T Fake<T>(Func<MethodInfo, object?[]?, object?> invoke) where T : class
    {
        var proxy = DispatchProxy.Create<T, ObservationProxy>();
        ((ObservationProxy)(object)proxy).Handler = invoke;
        return proxy;
    }
    private static object? Run(Action action) { action(); return null; }
    public class ObservationProxy : DispatchProxy
    {
        public Func<MethodInfo, object?[]?, object?> Handler = null!;
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Handler(targetMethod!, args);
    }
}

/// <summary>Actual page/template bindings with an injected provider; no MainViewModel, hardware or pixels.</summary>
[Collection(WpfCollection.Name)]
public sealed class MemoryObservationUiTests
{
    [Theory]
    [InlineData("missing")] [InlineData("failed")] [InlineData("stale")] [InlineData("future")] [InlineData("ambiguous-role")]
    public void ActualGpuItemTemplateHidesMissingLoadAndRestoresRealIdle(string state) => OnSta(() =>
    {
        using var provider = new SensorObservationTests.DiagnosticGpuProvider(state);
        var page = new GpuView { Language = XmlLanguage.GetLanguage("en-US"), DataContext = new MemoryContext(provider.Live) };
        Arrange([page]);
        var items = Bound<ItemsControl>(page, ItemsControl.ItemsSourceProperty, "Live.Gpus");
        var root = (FrameworkElement)items.ItemTemplate.LoadContent(); root.Language = XmlLanguage.GetLanguage("en-US");
        root.DataContext = provider.Live.Gpus[0];
        if (state == "missing") { provider.Load = null; provider.Temperature = null; provider.Live.Refresh(); }
        if (state == "failed") { provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations(); }
        if (state is "stale" or "future") { provider.Now += state == "stale" ? Stopwatch.Frequency * 31 : -1; provider.Live.PublishSensorObservations(); }
        Arrange([root]);
        var bar = Bound<ProgressBar>(root, RangeBase.ValueProperty, "LoadValue");
        Assert.Equal(Visibility.Hidden, bar.Visibility);
        Assert.Equal("—", Bound<FieldRow>(root, FieldRow.ValueProperty, "LoadText").Value);
        Assert.Equal("—", Bound<FieldRow>(root, FieldRow.ValueProperty, "TempText").Value);
        using var recovered = new SensorObservationTests.DiagnosticGpuProvider(); root.DataContext = recovered.Live.Gpus[0]; Arrange([root]);
        Assert.Equal(Visibility.Visible, bar.Visibility); Assert.Equal(0, bar.Value);
        Assert.Equal("0 %", Bound<FieldRow>(root, FieldRow.ValueProperty, "LoadText").Value);
        Assert.Equal("0 %", Bound<FieldRow>(root, FieldRow.ValueProperty, "FanText").Value);
        Assert.Equal("1800 MHz", Bound<FieldRow>(root, FieldRow.ValueProperty, "CoreClockText").Value);
        Assert.Equal("4096 / 8192 MB", Bound<FieldRow>(root, FieldRow.ValueProperty, "VramText").Value);
    });

    [Theory]
    [InlineData("missing")]
    [InlineData("failed")]
    [InlineData("stale")]
    [InlineData("future")]
    [InlineData("missing-id")]
    [InlineData("duplicate-id")]
    [InlineData("ambiguous-role")]
    [InlineData("no-gpu")]
    public void PageGpuSummaryBindingsKeepUnavailableStateAndRecoverAtRealZero(string state) => OnSta(() =>
    {
        using var provider = new SensorObservationTests.DiagnosticGpuProvider(state); var surface = CreateSurface(provider.Live);
        if (state == "missing") { provider.Load = null; provider.Temperature = null; provider.Live.Refresh(); }
        if (state == "failed") { provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations(); }
        if (state is "stale" or "future") { provider.Now += state == "stale" ? Stopwatch.Frequency * 31 : -1; provider.Live.PublishSensorObservations(); }
        Arrange(surface); AssertGpuSummary(surface, null, null);
        using var recovered = new SensorObservationTests.DiagnosticGpuProvider(); SetContext(surface, recovered.Live); Arrange(surface);
        AssertGpuSummary(surface, 0, 40);
    });

    [Fact]
    public void PageGpuSummaryDoesNotRelabelItsReadingsWhenPublicRowsChange() => OnSta(() =>
    {
        using var provider = new SensorObservationTests.DiagnosticGpuProvider("two-devices"); var surface = CreateSurface(provider.Live);
        provider.Live.Gpus.Move(1, 0); provider.Live.Gpus[0].TempC = 99; provider.Live.PublishSensorObservations();
        Arrange(surface); AssertGpuSummary(surface, 0, 40);
        Assert.Equal("GPU", Bound<TextBlock>(surface[2], TextBlock.TextProperty, "Live.PrimaryGpu.Name").Text);
        provider.Load = 75; provider.Temperature = 80; provider.Live.Poll(); Arrange(surface); AssertGpuSummary(surface, 0, 40);
        provider.Live.PublishSensorObservations(); Arrange(surface); AssertGpuSummary(surface, 75, 80);
        foreach (var root in surface) root.DataContext = new { Live = (SensorService?)null };
        Arrange(surface); AssertGpuSummary(surface, null, null);
    });

    private static void AssertGpuSummary(FrameworkElement[] surface, double? load, double? temperature)
    {
        AssertCpuGauge(Bound<RadialGauge>(surface[0], RadialGauge.ValueProperty, "Live.GpuLoadValue"), load);
        Assert.Equal(temperature is double t ? $"{t:0} °C" : "—", Bound<TextBlock>(surface[2], TextBlock.TextProperty, "Live.GpuTempText").Text);
        var bar = Bound<Border>(surface[2], FrameworkElement.WidthProperty, "Live.GpuTempPercent");
        Assert.Equal(temperature.HasValue ? Visibility.Visible : Visibility.Hidden, ((Border)bar.Parent).Visibility);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("failed")]
    [InlineData("stale")]
    public void PageCpuElectricalBindingsKeepUnknownPowerSeparateFromAvailableVoltage(string state) => OnSta(() =>
    {
        using var provider = new SensorObservationTests.ElectricalPresentationProvider(); var surface = CreateCpuSurface(provider.Live);
        Assert.Equal("90 W（未驗證）", Bound<FieldRow>(surface[5], FieldRow.ValueProperty, "Live.CpuPackagePowerSensorText").Value);
        Assert.Equal("1.25 V", Bound<FieldRow>(surface[5], FieldRow.ValueProperty, "Live.CpuVoltText").Value);
        foreach (int i in new[] { 1, 3 }) Assert.Equal("--", Bound<OutlineDigits>(surface[i], OutlineDigits.TextProperty, "Live.CpuPowerW").Text);
        if (state == "missing") { provider.Power = null; provider.Voltage = null; provider.Bus = null; provider.Live.Refresh(); }
        if (state == "failed") { provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations(); }
        if (state == "stale") { provider.Now += Stopwatch.Frequency * 31; provider.Live.PublishSensorObservations(); }
        Arrange(surface);
        foreach (string path in new[] { "Live.CpuPackagePowerSensorText", "Live.CpuVoltText", "Live.CpuBusText" })
            Assert.Equal("—", Bound<FieldRow>(surface[5], FieldRow.ValueProperty, path).Value);
        using var recovered = new SensorObservationTests.ElectricalPresentationProvider(); SetContext(surface, recovered.Live); Arrange(surface);
        Assert.Equal("90 W（未驗證）", Bound<FieldRow>(surface[5], FieldRow.ValueProperty, "Live.CpuPackagePowerSensorText").Value);
        Assert.Equal("100 MHz", Bound<FieldRow>(surface[5], FieldRow.ValueProperty, "Live.CpuBusText").Value);
    });

    [Theory]
    [InlineData("missing")]
    [InlineData("failed")]
    [InlineData("stale")]
    [InlineData("future")]
    [InlineData("missing-id")]
    [InlineData("duplicate-id")]
    [InlineData("multiple-devices")]
    [InlineData("ambiguous-role")]
    public void PageCpuBindingsKeepUnavailableStateAndRecoverAtRealZero(string state) => OnSta(() =>
    {
        using var provider = new SensorObservationTests.DiagnosticCpuProvider(state);
        provider.Load = 80; provider.Live.Refresh();
        var surface = CreateCpuSurface(provider.Live);
        if (state == "missing") { provider.Load = null; provider.Temperature = null; provider.Clock = null; provider.Live.Refresh(); }
        if (state == "failed") { provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations(); }
        if (state is "stale" or "future") { provider.Now += state == "stale" ? Stopwatch.Frequency * 31 : -1; provider.Live.PublishSensorObservations(); }
        Arrange(surface); AssertCpu(surface, null, null, null);
        using var recovered = new SensorObservationTests.DiagnosticCpuProvider();
        SetContext(surface, recovered.Live); Arrange(surface); AssertCpu(surface, 0, 40, 3000);
    });

    [Fact]
    public void PageCpuBindingsWaitForPublicationAndShowMissingWhenServiceAbsent() => OnSta(() =>
    {
        using var provider = new SensorObservationTests.DiagnosticCpuProvider(); var surface = CreateCpuSurface(provider.Live);
        provider.Load = 85; provider.Temperature = 90; provider.Clock = 5000; provider.Live.Poll();
        Arrange(surface); AssertCpu(surface, 0, 40, 3000);
        provider.Live.PublishSensorObservations(); Arrange(surface); AssertCpu(surface, 85, 90, 5000);
        foreach (var root in surface) root.DataContext = new { Live = (SensorService?)null };
        Arrange(surface); AssertCpu(surface, null, null, null);
    });

    private static FrameworkElement[] CreateCpuSurface(SensorService live)
    {
        var surface = CreateSurface(live).Concat(new FrameworkElement[] { new CpuView(), new BeginnerDashboardView() }).ToArray();
        SetContext(surface, live); Arrange(surface); return surface;
    }

    private static void AssertCpu(FrameworkElement[] surface, double? load, double? temperature, double? clock)
    {
        AssertCpuGauge(Bound<RadialGauge>(surface[0], RadialGauge.ValueProperty, "Live.CpuLoad"), load);
        AssertCpuGauge(Bound<RadialGauge>(surface[0], RadialGauge.ValueProperty, "Live.CpuTemp"), temperature);
        foreach (int i in new[] { 1, 3 })
        {
            Assert.Equal(load is double p ? p.ToString("0") : "--", Bound<OutlineDigits>(surface[i], OutlineDigits.TextProperty, "Live.CpuLoadValue").Text);
            Assert.Equal(temperature is double t ? t.ToString("0") : "--", Bound<OutlineDigits>(surface[i], OutlineDigits.TextProperty, "Live.CpuTemp").Text);
        }
        foreach (int i in new[] { 5, 6 })
        {
            Assert.Equal(load is double p ? $"{p:0} %" : "—", Bound<FieldRow>(surface[i], FieldRow.ValueProperty, "Live.CpuLoadText").Value);
            Assert.Equal(temperature is double t ? $"{t:0} °C" : "—", Bound<FieldRow>(surface[i], FieldRow.ValueProperty, "Live.CpuTempText").Value);
        }
        Assert.Equal(clock is double mhz ? $"{mhz:0} MHz" : "—", Bound<FieldRow>(surface[5], FieldRow.ValueProperty, "Live.CpuClockText").Value);
        Assert.Equal(load is double percent ? $"{percent:0} %" : "—", Bound<TextBlock>(surface[2], TextBlock.TextProperty, "Live.CpuLoadText").Text);
        Assert.Equal(temperature is double degrees ? $"{degrees:0} °C" : "—", Bound<TextBlock>(surface[2], TextBlock.TextProperty, "Live.CpuTempText").Text);
        var loadBar = Bound<Border>(surface[2], FrameworkElement.WidthProperty, "Live.CpuLoad");
        var tempBar = Bound<Border>(surface[2], FrameworkElement.WidthProperty, "Live.CpuTempPercent");
        Assert.Equal(load.HasValue ? Visibility.Visible : Visibility.Hidden, ((Border)loadBar.Parent).Visibility);
        Assert.Equal(temperature.HasValue ? Visibility.Visible : Visibility.Hidden, ((Border)tempBar.Parent).Visibility);
    }

    private static void AssertCpuGauge(RadialGauge gauge, double? expected)
    {
        Assert.Equal(expected.HasValue, gauge.IsValueAvailable);
        if (expected is double value)
        {
            // Known values animate for620ms. Verify their actual binding target without
            // treating a particular animation instant as the final displayed number.
            Assert.Equal(value, gauge.Value);
            Assert.Equal(Visibility.Visible, ((TextBlock)gauge.FindName("UnitText")).Visibility);
        }
        else { AssertGauge(gauge, null); Assert.False(gauge.HasAnimatedProperties); }
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("failed")]
    [InlineData("stale")]
    [InlineData("identity")]
    [InlineData("duplicate")]
    [InlineData("devices")]
    public void PageMemoryBindingsKeepUnavailableStateUntilConfirmedRecovery(string state) => OnSta(() =>
    {
        using var provider = new SensorObservationTests.DiagnosticMemoryProvider(
            unknownLoadIdentity: state == "identity", duplicateLoad: state == "duplicate" ? false : null,
            secondDevice: state == "devices");
        provider.Load = 86; provider.Live.Refresh();
        var surface = CreateSurface(provider.Live);
        if (state == "missing") { provider.Load = null; provider.Live.Refresh(); }
        else if (state == "failed")
        {
            provider.Fail = true;
            Assert.Throws<InvalidOperationException>(provider.Live.Poll);
            provider.Live.PublishSensorObservations();
        }
        else if (state == "stale")
        {
            provider.Now += Stopwatch.Frequency * 31;
            provider.Live.PublishSensorObservations();
        }
        else provider.Live.PublishSensorObservations();
        Arrange(surface);
        AssertLoad(surface, null);

        // Replacing an ambiguous/disconnected source must also restore actual zero, without a rebuild.
        using var recovered = new SensorObservationTests.DiagnosticMemoryProvider();
        SetContext(surface, recovered.Live); Arrange(surface);
        AssertLoad(surface, 0);
        recovered.Load = null; recovered.Live.Refresh(); Arrange(surface);
        AssertLoad(surface, null);
        recovered.Load = 75; recovered.Live.Refresh(); Arrange(surface);
        AssertLoad(surface, 75);
    });

    [Theory]
    [InlineData("used")]
    [InlineData("available")]
    [InlineData("zero-used")]
    [InlineData("zero-available")]
    [InlineData("zero-both")]
    public void MemoryCapacityBindingsPreserveKnownPartsWithoutInventingATotal(string state) => OnSta(() =>
    {
        using var provider = new SensorObservationTests.DiagnosticMemoryProvider(
            omit: state is "used" or "available" ? state : null);
        if (state is "zero-used" or "zero-both") provider.Used = 0;
        if (state is "zero-available" or "zero-both") provider.Available = 0;
        provider.Live.Refresh();
        var page = new MemoryView { Language = XmlLanguage.GetLanguage("en-US"),
            DataContext = new MemoryContext(provider.Live) };
        Arrange([page]);
        string used = state == "used" ? "—" : state is "zero-used" or "zero-both" ? "0.0 GB" : "8.0 GB";
        string available = state == "available" ? "—" : state is "zero-available" or "zero-both" ? "0.0 GB" : "24.0 GB";
        string total = state is "used" or "available" or "zero-both" ? "—"
            : state == "zero-used" ? "24.0 GB" : "8.0 GB";
        Assert.Equal(used, Bound<FieldRow>(page, FieldRow.ValueProperty, "Live.MemUsedGBValue").Value);
        Assert.Equal(available, Bound<FieldRow>(page, FieldRow.ValueProperty, "Live.MemAvailGBValue").Value);
        Assert.Equal(total, Bound<FieldRow>(page, FieldRow.ValueProperty, "Live.MemTotalGBValue").Value);
    });

    [Fact]
    public void GaugeAvailabilityStopsPendingAnimationAndRestoresKnownValues() => OnSta(() =>
    {
        var gauge = new RadialGauge { Unit = "%", Value = 87 };
        Assert.True(gauge.IsValueAvailable); // older callers retain their default availability
        Assert.True(gauge.HasAnimatedProperties);
        gauge.IsValueAvailable = false;
        AssertGauge(gauge, null); Assert.False(gauge.HasAnimatedProperties);
        gauge.Value = 64;
        AssertGauge(gauge, null); Assert.False(gauge.HasAnimatedProperties);
        gauge.IsValueAvailable = true;
        AssertGauge(gauge, 64); Assert.False(gauge.HasAnimatedProperties);
        gauge.Value = 0; gauge.IsValueAvailable = false; gauge.IsValueAvailable = true;
        AssertGauge(gauge, 0);
    });

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void GaugeRejectsNonFiniteInputWithoutDrawingANormalZero(double value) => OnSta(() =>
    {
        var gauge = new RadialGauge { Unit = "%", Value = 25 };
        gauge.Value = value;
        AssertGauge(gauge, null); Assert.False(gauge.HasAnimatedProperties);
        gauge.Value = 42;
        AssertGauge(gauge, 42); Assert.False(gauge.HasAnimatedProperties);
        gauge.Max = double.NaN;
        Assert.False(((System.Windows.Shapes.Path)gauge.FindName("ValueArc")).Data.Bounds.IsEmpty);
    });

    private static FrameworkElement[] CreateSurface(SensorService live)
    {
        var overview = new OverviewView();
        Grid Tile(string key)
        {
            var host = new Grid();
            host.Children.Add((FrameworkElement)((DataTemplate)overview.Resources[key]).LoadContent());
            return host;
        }
        FrameworkElement[] surface = [Tile("Tile.gauges"), Tile("Tile.digits"), Tile("Tile.kpihero"),
            new BottleneckView(), new MemoryView()];
        SetContext(surface, live); Arrange(surface);
        return surface;
    }

    private static void SetContext(IEnumerable<FrameworkElement> surface, SensorService live)
    {
        var context = new MemoryContext(live);
        foreach (var root in surface)
        {
            root.Language = XmlLanguage.GetLanguage("en-US");
            root.DataContext = context;
        }
    }

    private static void AssertLoad(FrameworkElement[] surface, double? expected)
    {
        AssertGauge(Bound<RadialGauge>(surface[0], RadialGauge.ValueProperty, "Live.MemLoad"), expected);
        string digits = expected is double p ? p.ToString("0") : "--";
        foreach (int i in new[] { 1, 3 })
            Assert.Equal(digits, Bound<OutlineDigits>(surface[i], OutlineDigits.TextProperty, "Live.MemLoadValue").Text);
        Assert.Equal(expected is double value ? $"{value:0} %" : "—",
            Bound<TextBlock>(surface[2], TextBlock.TextProperty, "Live.MemLoadText").Text);
        var bar = Bound<Border>(surface[2], FrameworkElement.WidthProperty, "Live.MemLoad");
        Assert.Equal(expected.HasValue ? Visibility.Visible : Visibility.Hidden, ((Border)bar.Parent).Visibility);
        Assert.Equal(expected.HasValue ? Visibility.Visible : Visibility.Hidden,
            Bound<ProgressBar>(surface[4], RangeBase.ValueProperty, "Live.MemLoad").Visibility);
    }

    private static void AssertGauge(RadialGauge gauge, double? expected)
    {
        Assert.Equal(expected is double value ? value.ToString("0") : "—", ((TextBlock)gauge.FindName("NumberText")).Text);
        Assert.Equal(expected.HasValue ? Visibility.Visible : Visibility.Hidden, ((TextBlock)gauge.FindName("UnitText")).Visibility);
        var arc = ((System.Windows.Shapes.Path)gauge.FindName("ValueArc")).Data;
        if (expected is > 0) Assert.NotNull(arc); else Assert.Null(arc);
    }

    private static T Bound<T>(DependencyObject root, DependencyProperty property, string path) where T : DependencyObject
        => Assert.Single(Descendants(root).OfType<T>(), element => BindingOperations.GetBinding(element, property)?.Path?.Path == path);

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Descendants(VisualTreeHelper.GetChild(root, i))) yield return child;
    }

    private static void Arrange(IEnumerable<FrameworkElement> surface)
    {
        foreach (var root in surface)
        {
            root.Measure(new Size(1600, 12000));
            root.Arrange(new Rect(0, 0, 1600, 12000));
            root.UpdateLayout();
        }
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    private static void OnSta(Action test)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { WpfEnv.Ensure(); test(); }
            catch (Exception ex) { error = ex; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Injected memory binding test exceeded 30 seconds.");
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }

    public sealed class MemoryContext(SensorService live)
    {
        public SensorService Live { get; } = live;
        public MemoryContext Vm => this;
    }
}

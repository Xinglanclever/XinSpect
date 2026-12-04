using Xunit;

namespace XinSpect.Tests;

public class HardwareReadingPriorityTests
{
    [Fact]
    public void CpuDirectReadWinsConflictingWmiAndReport()
    {
        var result = HardwareReadingPriority.ResolveCpu(
            new CpuDetail { Specification = "CPUID identity", CoreVoltage = "1.1 V", L2 = "2 MB" },
            new CpuStatic { Name = "firmware identity", CurrentVoltage = 1.2, L2Cache = "1 MB" },
            new CpuDetail { Specification = "report identity", CoreVoltage = "1.3 V", L2 = "4 MB" });
        Assert.Equal("CPUID identity", result.Specification);
        Assert.Equal("1.1 V", result.CoreVoltage);
        Assert.Equal("2 MB", result.L2);
    }

    [Fact]
    public void CpuWmiWinsReportOnlyForEquivalentFields()
    {
        var result = HardwareReadingPriority.ResolveCpu(new(),
            new CpuStatic { Name = "WMI name", L3Cache = "30 MB", CurrentVoltage = 1.2,
                Socket = "CPU0", MaxClockMHz = 5000 },
            new CpuDetail { Specification = "report name", L3 = "16 MB", CoreVoltage = "1.4 V",
                Package = "LGA1700", StockFreq = "3400 MHz" });
        Assert.Equal("WMI name", result.Specification);
        Assert.Equal("30 MB", result.L3);
        Assert.Contains("WMI", result.CoreVoltage);
        Assert.Equal("LGA1700", result.Package);
        Assert.Equal("3400 MHz", result.StockFreq);
    }

    [Fact]
    public void CpuReportFillsMissingFieldsWithoutErasingDirectReads()
    {
        var result = HardwareReadingPriority.ResolveCpu(
            new CpuDetail { CoreSpeed = "4100 MHz" }, new(),
            new CpuDetail { Specification = "CPU", Microcode = "0x123", CoreSpeed = "4000 MHz" });
        Assert.True(result.Loaded);
        Assert.Equal("4100 MHz", result.CoreSpeed);
        Assert.Equal("0x123", result.Microcode);
    }

    [Fact]
    public void EmptyCpuReportDoesNotRemoveNativeIdentity()
    {
        var result = HardwareReadingPriority.ResolveCpu(new CpuDetail { Specification = "CPU" }, new(), null);
        Assert.True(result.Loaded);
        Assert.Equal("CPU", result.Specification);
        Assert.Equal("—", result.CoreVoltage);
    }

    [Fact]
    public void CurrentKernelMemoryReadsWinWmiAndReport()
    {
        var direct = Current("kernel", 1800, "18");
        var report = Current("CPU-Z", 1700, "20");
        report.TRCD = "22";
        var result = HardwareReadingPriority.ResolveMemory(direct, Current("WMI", 1600, "—"), report);
        Assert.Equal(1800, result.DramFrequencyMHz);
        Assert.Equal("18", result.CL);
        Assert.Equal("22", result.TRCD);
        Assert.False(result.IsJedecReference);
        Assert.Contains("kernel", result.SourceText);
    }

    [Fact]
    public void WmiConfiguredRateWinsCpuZButCpuZFillsCurrentTimings()
    {
        var result = HardwareReadingPriority.ResolveMemory(null,
            new MemoryTimings { SourceText = "WMI", DramFrequencyMHz = 1600, DataRateText = "DDR4-3200" },
            Current("CPU-Z", 1799, "18"));
        Assert.Equal(1600, result.DramFrequencyMHz);
        Assert.Equal("DDR4-3200", result.DataRateText);
        Assert.Equal("18", result.CL);
        Assert.Contains("WMI", result.SourceText);
        Assert.Contains("CPU-Z", result.SourceText);
    }

    [Fact]
    public void JedecProfileDoesNotOverrideCurrentFrequencyOrTimings()
    {
        var reference = Current("SPD JEDEC", 1066, "15");
        reference.IsJedecReference = true;
        var result = HardwareReadingPriority.ResolveMemory(reference,
            new MemoryTimings { SourceText = "WMI", DramFrequencyMHz = 1600 }, Current("CPU-Z", 1800, "18"));
        Assert.Equal(1600, result.DramFrequencyMHz);
        Assert.Equal("18", result.CL);
        Assert.False(result.IsJedecReference);
        Assert.Equal(1066, reference.DramFrequencyMHz);
    }

    [Fact]
    public void JedecFallbackNeverBecomesCurrentTimingEvidence()
    {
        var reference = Current("SPD JEDEC", 1600, "22");
        reference.IsJedecReference = true;
        var result = HardwareReadingPriority.ResolveMemory(reference, null, null);
        Assert.True(result.IsJedecReference);
        Assert.Contains("JEDEC", result.PrimaryTimingsText);
        var retained = Assert.IsType<CurrentMemoryTimingEvidence>(SpdConsistencyAuditService.FromCurrentTimings(result));
        Assert.True(retained.TimingIsJedecReference);
        Assert.True(retained.RateIsJedecReference);
        Assert.Equal(FactAvailability.Unknown, retained.TimingFactAvailability);
        Assert.Equal(FactAvailability.Unknown, retained.RateFactAvailability);
        Assert.Equal(3600, retained.DataRateMTs);
        Assert.Contains("JEDEC 基準", retained.PrimaryTimings);

        var native = new SpdAuditSourceInput(SpdAuditSourceKind.NativeSpd, "native fixture", SpeedMTs: 3200);
        var audit = Assert.Single(SpdConsistencyAuditService.Audit(new SpdAuditInput([native], [], [], retained)));
        var finding = Assert.Single(audit.Findings, x => x.Field == SpdAuditField.CurrentTimings);
        Assert.Equal(SpdAuditVerdict.MissingData, finding.Verdict);
        Assert.DoesNotContain("目前全機資料速率高於", finding.Summary);
        var current = Assert.Single(audit.Sources, x => x.Kind == SpdAuditSourceKind.CurrentTimings);
        Assert.Null(current.SpeedMTs);
        Assert.Null(current.PartNumber);
        Assert.Contains(finding.Evidence, x => x.Value.Contains("DDR4-3600")
            && x.Value.Contains("JEDEC 標稱") && x.Value.Contains("Unknown"));
    }

    [Fact]
    public void InvalidNativeFrequencyFallsBackWithoutLosingItsTimings()
    {
        var result = HardwareReadingPriority.ResolveMemory(Current("kernel", double.NaN, "16"),
            new MemoryTimings { SourceText = "WMI", DramFrequencyMHz = 1600 }, Current("CPU-Z", 1800, "18"));
        Assert.Equal(1600, result.DramFrequencyMHz);
        Assert.Equal("16", result.CL);
    }

    [Fact]
    public void MissingMemorySourcesDoNotInventNumbers()
    {
        var result = HardwareReadingPriority.ResolveMemory(null, null, null);
        Assert.False(result.Loaded);
        Assert.Equal(0, result.DramFrequencyMHz);
        Assert.Equal("—", result.CL);
        Assert.Null(SpdConsistencyAuditService.FromCurrentTimings(result));
    }

    [Fact]
    public void CurrentTimingAuditPreservesItsActualSource()
    {
        var evidence = SpdConsistencyAuditService.FromCurrentTimings(Current("native controller", 1800, "18"));
        Assert.NotNull(evidence);
        Assert.Equal("native controller", evidence.Source);
    }

    [Fact]
    public void CpuZParserLabelsItsTimings()
    {
        var report = new CpuzReport();
        CpuzReportService.Parse(["Chipset", "\tCAS# latency (CL)\t18.0"], report);
        Assert.Equal("CPU-Z 報告", report.Timings.SourceText);
        Assert.False(report.Timings.IsJedecReference);
    }

    [Fact]
    public void DifferentWmiRatesDoNotBecomeOneMachineWideRate()
    {
        var result = StartupSequence.BuildWmiTimings([
            new MemoryModuleInfo { ConfiguredSpeedMHz = 3200, CapacityGB = 8 },
            new MemoryModuleInfo { ConfiguredSpeedMHz = 2666, CapacityGB = 8 }]);
        Assert.NotNull(result);
        Assert.Equal(0, result.DramFrequencyMHz);
        Assert.Equal("—", result.DataRateText);
        Assert.Equal("清單合計 16 GB（2 條）", result.MemorySizeText);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(3200, 0)]
    [InlineData(3200, 2666)]
    [InlineData(-1, 3200)]
    public void WmiAggregateMissingRateStaysUnknownWithAReason(int speedA, int speedB)
    {
        var result = StartupSequence.BuildWmiTimings([
            new MemoryModuleInfo { MemoryType = "DDR4", ConfiguredSpeedMHz = speedA, CapacityGB = 8 },
            new MemoryModuleInfo { MemoryType = "DDR4", ConfiguredSpeedMHz = speedB, CapacityGB = 8 },
        ]);
        Assert.NotNull(result);
        Assert.Equal(FactAvailability.Unknown, result.RateFactAvailability);
        Assert.False(string.IsNullOrWhiteSpace(result.RateFactReason));
        Assert.Equal("—", result.DataRateText);
        Assert.Equal(0, result.DramFrequencyMHz);
        Assert.DoesNotContain("取得目前設定的資料速率", result.Status);
        Assert.Contains("未取得", result.Status);
        Assert.False(result.Loaded);
    }

    [Theory]
    [InlineData("DDR4", "DDR5", false)]
    [InlineData("", "DDR4", false)]
    [InlineData("-", "DDR4", false)]
    [InlineData("DDR4", "DDR4", true)]
    public void WmiAggregateTypeRequiresCommonEvidenceBeforeClockProjection(string typeA, string typeB, bool common)
    {
        var result = StartupSequence.BuildWmiTimings([
            new MemoryModuleInfo { MemoryType = typeA, ConfiguredSpeedMHz = 3200, CapacityGB = 8 },
            new MemoryModuleInfo { MemoryType = typeB, ConfiguredSpeedMHz = 3200, CapacityGB = 8 },
        ]);
        Assert.NotNull(result);
        Assert.Equal(common ? "DDR4" : "—", result.MemoryTypeText);
        Assert.Equal(common ? 1600 : 0, result.DramFrequencyMHz);
        Assert.StartsWith(common ? "DDR4-3200" : "記憶體-3200", result.DataRateText);
        Assert.Equal(FactAvailability.Present, result.RateFactAvailability);
    }

    [Theory]
    [InlineData(8, 8, 16)]
    [InlineData(0.01, 0.02, 0.03)]
    [InlineData(8, 0, 0)]
    [InlineData(-1, 8, 0)]
    [InlineData(double.NaN, 8, 0)]
    [InlineData(double.PositiveInfinity, 8, 0)]
    [InlineData(double.MaxValue, double.MaxValue, 0)]
    public void WmiAggregateCapacityNeedsEveryListedValueAndAFiniteSum(double capacityA, double capacityB,
        double expected)
    {
        var result = StartupSequence.BuildWmiTimings([
            new MemoryModuleInfo { CapacityGB = capacityA }, new MemoryModuleInfo { CapacityGB = capacityB },
        ]);
        Assert.NotNull(result);
        if (expected > 0)
            Assert.Equal($"清單合計 {expected:G6} GB（2 條）", result.MemorySizeText);
        else
        {
            Assert.Contains("清單 2 條", result.MemorySizeText);
            Assert.Contains("容量未取得完整回報", result.MemorySizeText);
            Assert.DoesNotContain(" GB", result.MemorySizeText);
        }
    }

    [Fact]
    public void MissingWmiTypeDoesNotBecomeDashSpeedLabel()
    {
        var result = StartupSequence.BuildWmiTimings([new MemoryModuleInfo { ConfiguredSpeedMHz = 3200 }]);
        Assert.NotNull(result);
        Assert.StartsWith("記憶體-3200", result.DataRateText);
        Assert.Equal(0, result.DramFrequencyMHz);
    }

    [Fact]
    public void InitialMemoryPageShowsWmiFallbackWithoutWaitingForSpd()
    {
        var available = StartupSequence.BuildInitialMemoryTimings([
            new MemoryModuleInfo { MemoryType = "DDR4", ConfiguredSpeedMHz = 3200, CapacityGB = 8 }
        ], advancedDiagnosticsEnabled: false);

        Assert.Equal("Windows 設定速率（WMI）", available.SourceText);
        Assert.Equal("DDR4-3200（WMI 設定值）", available.DataRateText);
        Assert.Contains("已由 Windows（WMI）取得目前設定速率", available.Status);
        Assert.Contains("進階診斷關閉", available.Status);
        Assert.DoesNotContain("讀取中", available.Status);

        var unavailable = StartupSequence.BuildInitialMemoryTimings([], advancedDiagnosticsEnabled: false);
        Assert.Equal("無", unavailable.SourceText);
        Assert.Contains("Windows 未回報記憶體模組", unavailable.Status);
        Assert.DoesNotContain("讀取中", unavailable.Status);
    }

    private static MemoryTimings Current(string source, double frequency, string cl) => new()
    {
        Loaded = true, SourceText = source, DramFrequencyMHz = frequency,
        MemoryTypeText = "DDR4", DataRateText = "DDR4-3600", CL = cl,
    };
}

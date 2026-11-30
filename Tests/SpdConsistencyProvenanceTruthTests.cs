using Xunit;

namespace XinSpect.Tests;

// All regressions use original public/model members so the file compiles against the original
// service for a negative run. No WMI, native I/O, VM, CPU-Z process or external operations.
public sealed class SpdConsistencyProvenanceTruthTests
{
    private static MemoryTimings Current(int rate = 4000) => new()
    {
        Loaded = true, SourceText = "mixed selected source", MemoryTypeText = "DDR4",
        CL = "18", TRCD = "20", TRP = "20", TRAS = "40",
        DataRateText = "DDR4-" + rate, DramFrequencyMHz = rate / 2.0,
        TimingFactSource = "timing provider", RateFactSource = "rate provider",
        TimingFactAvailability = FactAvailability.Present, RateFactAvailability = FactAvailability.Present,
        TimingFactTrust = FactTrustLevel.Reported, RateFactTrust = FactTrustLevel.Reported,
    };

    private static SpdSlotAudit Audit(MemoryTimings timings)
    {
        var native = new SpdAuditSourceInput(SpdAuditSourceKind.NativeSpd, "native fixture",
            SerialNumber: "ABCD0001", SpeedMTs: 3200, BaseCrcValid: true, ModuleCrcValid: true);
        return Assert.Single(SpdConsistencyAuditService.Audit(new SpdAuditInput([native], [], [],
            SpdConsistencyAuditService.FromCurrentTimings(timings))));
    }

    private static SpdAuditFinding Finding(SpdSlotAudit audit)
        => Assert.Single(audit.Findings, x => x.Field == SpdAuditField.CurrentTimings);

    private static SpdAuditSourceInput CurrentSource(SpdSlotAudit audit)
        => Assert.Single(audit.Sources, x => x.Kind == SpdAuditSourceKind.CurrentTimings);

    [Theory]
    [InlineData(FactAvailability.Present)]
    [InlineData(FactAvailability.Unknown)]
    [InlineData(FactAvailability.NotApplicable)]
    [InlineData(FactAvailability.NotSupported)]
    [InlineData(FactAvailability.InsufficientPrivilege)]
    [InlineData(FactAvailability.ReadError)]
    public void EverySourceStateSurvivesAndOnlyPresentCurrentRateCanExceedJedec(FactAvailability state)
    {
        var selected = Current();
        selected.TimingFactAvailability = selected.RateFactAvailability = state;
        selected.TimingFactReason = "timing fixture reason";
        selected.RateFactReason = "rate fixture reason";
        var audit = Audit(selected);
        var finding = Finding(audit);
        Assert.Equal(state == FactAvailability.Present ? SpdAuditVerdict.Suspicious : SpdAuditVerdict.MissingData,
            finding.Verdict);
        foreach (string provider in new[] { "timing provider", "rate provider" })
        {
            var evidence = Assert.Single(finding.Evidence, x => x.Source == provider);
            Assert.Contains($"可用性：{state}（", evidence.Value);
            Assert.Contains("信任：Reported", evidence.Value);
            if (state != FactAvailability.Present) Assert.Contains("不得當成已確認目前值", evidence.Value);
        }
        if (state == FactAvailability.Present)
        {
            Assert.Equal(4000, CurrentSource(audit).SpeedMTs);
            Assert.Contains("目前全機資料速率高於", finding.Summary);
        }
        else
        {
            Assert.Null(CurrentSource(audit).SpeedMTs);
            Assert.Null(CurrentSource(audit).PartNumber);
            Assert.Contains(finding.Evidence, x => x.Value.Contains("timing fixture reason"));
            Assert.Contains(finding.Evidence, x => x.Value.Contains("rate fixture reason"));
            Assert.DoesNotContain("目前全機資料速率高於", finding.Summary);
        }
    }

    [Fact]
    public void ResolverConfiguredWmiRateRemainsReportedBackgroundBesideCurrentCpuZTiming()
    {
        var wmi = StartupSequence.BuildWmiTimings([new MemoryModuleInfo
            { MemoryType = "DDR4", ConfiguredSpeedMHz = 4400, CapacityGB = 8 }]);
        var selected = HardwareReadingPriority.ResolveMemory(null, wmi, Current(3600));
        var audit = Audit(selected);
        var finding = Finding(audit);
        Assert.Equal(SpdAuditVerdict.MissingData, finding.Verdict);
        var rate = Assert.Single(finding.Evidence, x => x.Source == "Windows 設定速率（WMI）");
        Assert.Contains("設定資料速率（WMI 回報）", rate.Value);
        Assert.Contains("DDR4-4400（WMI 設定值）", rate.Value);
        Assert.Contains("可用性：Present", rate.Value);
        Assert.Contains("信任：Reported", rate.Value);
        Assert.Contains(finding.Evidence, x => x.Source == "timing provider" && x.Value.Contains("18-20-20-40"));
        Assert.Null(CurrentSource(audit).SpeedMTs);
        Assert.Equal("18-20-20-40", CurrentSource(audit).PartNumber);
        Assert.DoesNotContain("目前全機資料速率高於", finding.Summary);
    }

    [Fact]
    public void WmiOnlyConfiguredRateRemainsVisibleWithoutFabricatingCurrentTiming()
    {
        var wmi = StartupSequence.BuildWmiTimings([new MemoryModuleInfo
            { MemoryType = "DDR4", ConfiguredSpeedMHz = 4400, CapacityGB = 8 }])!;
        Assert.False(wmi.Loaded);
        var audit = Audit(wmi);
        var finding = Finding(audit);
        Assert.Equal(SpdAuditVerdict.MissingData, finding.Verdict);
        Assert.Contains(finding.Evidence, x => x.Value.Contains("設定資料速率（WMI 回報）")
            && x.Value.Contains("DDR4-4400（WMI 設定值）") && x.Value.Contains("Present"));
        Assert.Contains(finding.Evidence, x => x.Value.Contains("目前時序：未取得值") && x.Value.Contains("Unknown"));
        Assert.Null(CurrentSource(audit).SpeedMTs);
        Assert.Null(CurrentSource(audit).PartNumber);
    }

    [Fact]
    public void UnknownDdrTypeDoesNotDowngradeAValidReportedConfiguredRate()
    {
        var wmi = StartupSequence.BuildWmiTimings([new MemoryModuleInfo
            { MemoryType = "—", ConfiguredSpeedMHz = 4400, CapacityGB = 8 }])!;
        var finding = Finding(Audit(wmi));
        Assert.Contains(finding.Evidence, x => x.Value.Contains("設定資料速率（WMI 回報）")
            && x.Value.Contains("記憶體-4400（WMI 設定值）") && x.Value.Contains("可用性：Present")
            && x.Value.Contains("信任：Reported"));
    }

    [Fact]
    public void ConfirmedMeasuredCurrentRateAndTimingKeepTheirTrustAndExceedance()
    {
        var selected = Current();
        selected.TimingFactTrust = selected.RateFactTrust = FactTrustLevel.Measured;
        var finding = Finding(Audit(selected));
        Assert.Equal(SpdAuditVerdict.Suspicious, finding.Verdict);
        Assert.Contains(finding.Evidence, x => x.Source == "rate provider" && x.Value.Contains("信任：Measured"));
        Assert.Contains(finding.Evidence, x => x.Source == "timing provider" && x.Value.Contains("信任：Measured"));
    }

    [Fact]
    public void JedecOnlyRawValuesRemainUnknownDerivedAndNeverTriggerCurrentRateComparison()
    {
        var selected = Current();
        selected.IsJedecReference = selected.RateIsJedecReference = true;
        selected.TimingFactTrust = selected.RateFactTrust = FactTrustLevel.Derived;
        var audit = Audit(selected);
        var finding = Finding(audit);
        Assert.Equal(SpdAuditVerdict.MissingData, finding.Verdict);
        Assert.Contains(finding.Evidence, x => x.Value.Contains("目前時序（僅有 JEDEC 基準）")
            && x.Value.Contains("18-20-20-40") && x.Value.Contains("Unknown") && x.Value.Contains("Derived"));
        Assert.Contains(finding.Evidence, x => x.Value.Contains("目前資料速率（僅有 JEDEC 標稱）")
            && x.Value.Contains("DDR4-4000") && x.Value.Contains("Unknown"));
        Assert.Null(CurrentSource(audit).SpeedMTs);
        Assert.Null(CurrentSource(audit).PartNumber);
    }

    [Fact]
    public void UnknownTimingDoesNotEraseAConfirmedCurrentRateOrItsJedecExceedance()
    {
        var selected = Current();
        selected.TimingFactAvailability = FactAvailability.Unknown;
        selected.TimingFactReason = "timing not confirmed";
        var audit = Audit(selected);
        Assert.Equal(SpdAuditVerdict.Suspicious, Finding(audit).Verdict);
        Assert.Equal(4000, CurrentSource(audit).SpeedMTs);
        Assert.Null(CurrentSource(audit).PartNumber);
        Assert.Contains(Finding(audit).Evidence, x => x.Source == "timing provider"
            && x.Value.Contains("Unknown") && x.Value.Contains("timing not confirmed"));
    }

    [Fact]
    public void FailedRateDoesNotEraseConfirmedTimingOrBecomeAnExceededJedecClaim()
    {
        var selected = Current();
        selected.RateFactAvailability = FactAvailability.ReadError;
        selected.RateFactReason = "rate read failed";
        var audit = Audit(selected);
        Assert.Equal(SpdAuditVerdict.MissingData, Finding(audit).Verdict);
        Assert.Null(CurrentSource(audit).SpeedMTs);
        Assert.Equal("18-20-20-40", CurrentSource(audit).PartNumber);
        Assert.Contains(Finding(audit).Evidence, x => x.Source == "rate provider"
            && x.Value.Contains("DDR4-4000") && x.Value.Contains("ReadError") && x.Value.Contains("rate read failed"));
    }

    [Fact]
    public void PartialPrimaryTimingCannotBecomeConfirmedThroughLoadedFlag()
    {
        var selected = Current(3200);
        selected.TRCD = "—";
        var audit = Audit(selected);
        Assert.Equal(SpdAuditVerdict.MissingData, Finding(audit).Verdict);
        Assert.Null(CurrentSource(audit).PartNumber);
        Assert.Equal(3200, CurrentSource(audit).SpeedMTs);
        Assert.Contains(Finding(audit).Evidence, x => x.Source == "timing provider"
            && x.Value.Contains("Unknown") && x.Value.Contains("不完整") && x.Value.Contains("18-—-20-40"));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.MaxValue)]
    [InlineData(2000)]
    public void UnparseableRateCannotBeCertifiedByClockFallback(double clock)
    {
        var selected = Current();
        selected.DataRateText = "raw unparsed rate";
        selected.DramFrequencyMHz = clock;
        var audit = Audit(selected);
        Assert.Null(CurrentSource(audit).SpeedMTs);
        Assert.Equal(SpdAuditVerdict.MissingData, Finding(audit).Verdict);
        Assert.Contains(Finding(audit).Evidence, x => x.Source == "rate provider"
            && x.Value.Contains("raw unparsed rate") && x.Value.Contains("Unknown"));
    }

    [Fact]
    public void LegacyDirectEvidenceDefaultsToUnknownWhileKeepingItsRawContent()
    {
        var raw = new CurrentMemoryTimingEvidence("legacy current fixture", "DDR4", 4000, "18-20-20-40");
        var native = new SpdAuditSourceInput(SpdAuditSourceKind.NativeSpd, "native fixture", SpeedMTs: 3200);
        var audit = Assert.Single(SpdConsistencyAuditService.Audit(new SpdAuditInput([native], [], [], raw)));
        Assert.Equal(SpdAuditVerdict.MissingData, Finding(audit).Verdict);
        Assert.Null(CurrentSource(audit).SpeedMTs);
        Assert.Null(CurrentSource(audit).PartNumber);
        Assert.Contains(Finding(audit).Evidence, x => x.Value.Contains("4000 MT/s") && x.Value.Contains("Unknown"));
        Assert.Contains(Finding(audit).Evidence, x => x.Value.Contains("18-20-20-40") && x.Value.Contains("Unknown"));
    }

    [Fact]
    public void MissingInputProducesNoBackgroundRecord()
    {
        Assert.Null(SpdConsistencyAuditService.FromCurrentTimings(null));
        Assert.Null(SpdConsistencyAuditService.FromCurrentTimings(new MemoryTimings()));
    }
}

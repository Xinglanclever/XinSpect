using System.Buffers.Binary;
using System.IO;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Pure projections only: no ViewModel construction, native read, timeline store or global reader change.</summary>
public sealed class NvmeStateFollowthroughTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
    private const string DeviceKey = "disk-id-synthetic";
    private const string Model = "synthetic NVMe";
    private const string WrittenMetric = "nvme.data_units_written";

    private static NvmeHealthSnapshot Snapshot(ulong units = 17) => new(
        0, 300, 90, 10, 40, 0, units, 0, 0, 11, 1200, 5, 3, 4);

    private static StorageAndScenarioReconciliationFactsService.WearSample Wear(
        byte used, double gib, long hours, byte spare, NvmeDataUnitState state) =>
        new(used, gib, hours, spare) { DataUnitsWrittenState = state };

    private static byte[] Raw(ulong low, ulong high)
    {
        // NVMe Health log layout: Data Units Written occupies bytes 0x30..0x3F.
        var raw = new byte[512];
        raw[0x03] = 7;
        raw[0x05] = 91;
        BinaryPrimitives.WriteUInt64LittleEndian(raw.AsSpan(0x30, 8), low);
        BinaryPrimitives.WriteUInt64LittleEndian(raw.AsSpan(0x38, 8), high);
        BinaryPrimitives.WriteUInt64LittleEndian(raw.AsSpan(0x80, 8), 1800);
        BinaryPrimitives.WriteUInt64LittleEndian(raw.AsSpan(0x90, 8), 5);
        BinaryPrimitives.WriteUInt64LittleEndian(raw.AsSpan(0xA0, 8), 3);
        BinaryPrimitives.WriteUInt64LittleEndian(raw.AsSpan(0xB0, 8), 4);
        return raw;
    }

    [Fact]
    public void LegacyWearConstructorAndDeconstructKeepFourValuesAndKnownZero()
    {
        var sample = new StorageAndScenarioReconciliationFactsService.WearSample(40, 0, 1200, 90);
        var (used, gib, hours, spare) = sample;
        Assert.Equal((byte)40, used);
        Assert.Equal(0d, gib);
        Assert.Equal(1200L, hours);
        Assert.Equal((byte?)90, spare);
        Assert.Equal(NvmeDataUnitState.LegacyUnspecified, sample.DataUnitsWrittenState);
        Assert.True(sample.WrittenGiBUsable);
        var fact = StorageAndScenarioReconciliationFactsService.WearFact(At, () => [sample]);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(40d, fact.NumericValue);
        Assert.Contains("累計寫入 0 GiB", fact.Value);
    }

    [Theory]
    [InlineData(0UL, 0UL, NvmeDataUnitState.NotReported, false)]
    [InlineData(2097152UL, 0UL, NvmeDataUnitState.Reported, true)]
    [InlineData(0UL, 1UL, NvmeDataUnitState.UnsupportedHighBits, false)]
    [InlineData(17UL, 1UL, NvmeDataUnitState.UnsupportedHighBits, false)]
    [InlineData(0UL, 0x8000000000000000UL, NvmeDataUnitState.UnsupportedHighBits, false)]
    [InlineData(ulong.MaxValue, 0UL, NvmeDataUnitState.Reported, true)]
    public void RawStateFlowsIntoWearAndTimelineWithoutLosingOtherFields(
        ulong low, ulong high, NvmeDataUnitState state, bool usable)
    {
        var snapshot = NvmeHealth.Decode(Raw(low, high))!.Value;
        var wear = StorageAndScenarioReconciliationFactsService.FromNvmeHealth(snapshot);
        Assert.Equal(state, wear.DataUnitsWrittenState);
        Assert.Equal(usable, wear.WrittenGiBUsable);
        Assert.Equal((byte)91, wear.PercentageUsed);
        Assert.Equal((byte?)7, wear.AvailableSparePercent);
        Assert.Equal(1800L, wear.PowerOnHours);
        if (low == 2097152UL && high == 0) Assert.Equal(1000d, wear.WrittenGiB);

        var samples = HardwareEvidenceViewModel.BuildStorageSamples(snapshot, DeviceKey, Model, At);
        Assert.Equal(usable ? 5 : 4, samples.Count);
        Assert.Equal(usable, samples.Any(x => x.Metric == WrittenMetric));
        AssertOtherMetrics(samples, 91);
        if (usable) Assert.Equal((decimal)low, Assert.Single(samples, x => x.Metric == WrittenMetric).Value);
    }

    [Theory]
    [InlineData(NvmeDataUnitState.LegacyUnspecified, true)]
    [InlineData(NvmeDataUnitState.Reported, true)]
    [InlineData(NvmeDataUnitState.NotReported, false)]
    [InlineData(NvmeDataUnitState.UnsupportedHighBits, false)]
    [InlineData((NvmeDataUnitState)255, false)]
    public void MetadataWhitelistControlsBothConsumersIncludingUnknownEnum(
        NvmeDataUnitState state, bool usable)
    {
        var snapshot = Snapshot(0) with { DataUnitsWrittenState = state };
        var wear = StorageAndScenarioReconciliationFactsService.FromNvmeHealth(snapshot);
        Assert.Equal(state, wear.DataUnitsWrittenState);
        Assert.Equal(usable, wear.WrittenGiBUsable);
        Assert.Equal(1200L, wear.PowerOnHours);
        var samples = HardwareEvidenceViewModel.BuildStorageSamples(snapshot, DeviceKey, Model, At);
        Assert.Equal(usable ? 5 : 4, samples.Count);
        Assert.Equal(usable, samples.Any(x => x.Metric == WrittenMetric));
        AssertOtherMetrics(samples, 40);
        if (usable) Assert.Equal(0m, Assert.Single(samples, x => x.Metric == WrittenMetric).Value);
    }

    [Fact]
    public void MixedWriteAvailabilityLabelsKnownSubtotalAndRetainsMaximumWear()
    {
        var rows = new[]
        {
            Wear(10, 200, 100, 90, NvmeDataUnitState.LegacyUnspecified),
            Wear(99, 20000, 200, 7, NvmeDataUnitState.NotReported),
            Wear(20, 10000, 300, 80, NvmeDataUnitState.UnsupportedHighBits),
            Wear(30, 300, 400, 95, NvmeDataUnitState.Reported),
        };
        var fact = StorageAndScenarioReconciliationFactsService.WearFact(At, () => rows);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal(99d, fact.NumericValue);
        Assert.Contains("磁碟 4 顆", fact.Value);
        Assert.Contains("最高磨損 99%", fact.Value);
        Assert.Contains("寫入量可用 2/4 顆的小計 500 GiB", fact.Value);
        Assert.Contains("另 2 顆不可用、未計入", fact.Value);
        Assert.Contains("最低可用備用 7%", fact.Value);
        Assert.DoesNotContain("30500", fact.Value);
        Assert.DoesNotContain("累計寫入 500 GiB", fact.Value);
    }

    [Fact]
    public void NoUsableWritesDoNotBecomeZeroAndDoNotRemoveSpareOrHours()
    {
        var rows = new[]
        {
            Wear(88, 999, 100, 7, NvmeDataUnitState.NotReported),
            Wear(30, 888, 300, 90, NvmeDataUnitState.UnsupportedHighBits),
        };
        var fact = StorageAndScenarioReconciliationFactsService.WearFact(At, () => rows);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(88d, fact.NumericValue);
        Assert.Contains("寫入量不可用（0/2 顆可用）", fact.Value);
        Assert.DoesNotContain("GiB", fact.Value);
        Assert.Contains("最低可用備用 7%", fact.Value);
        Assert.Contains("估計", fact.Value);
        Assert.Equal(1d, StorageAndScenarioReconciliationFactsService.NvmeErrorFact(At, () => rows).NumericValue);
        Assert.Equal(200d, StorageAndScenarioReconciliationFactsService.NvmeExtraFact(At, () => rows).NumericValue);
    }

    [Fact]
    public void CompleteUsableWritesKeepTotalAndAllowRealZero()
    {
        var rows = new[]
        {
            Wear(10, 0, 100, 90, NvmeDataUnitState.LegacyUnspecified),
            Wear(30, 0, 300, 80, NvmeDataUnitState.Reported),
        };
        var fact = StorageAndScenarioReconciliationFactsService.WearFact(At, () => rows);
        Assert.Contains("累計寫入 0 GiB", fact.Value);
        Assert.DoesNotContain("小計", fact.Value);
        Assert.DoesNotContain("未計入", fact.Value);
        Assert.Equal(30d, fact.NumericValue);
    }

    [Theory]
    [InlineData(double.NaN, NvmeDataUnitState.LegacyUnspecified)]
    [InlineData(double.PositiveInfinity, NvmeDataUnitState.LegacyUnspecified)]
    [InlineData(double.NegativeInfinity, NvmeDataUnitState.LegacyUnspecified)]
    [InlineData(-1d, NvmeDataUnitState.LegacyUnspecified)]
    [InlineData(double.NaN, NvmeDataUnitState.Reported)]
    [InlineData(double.PositiveInfinity, NvmeDataUnitState.Reported)]
    [InlineData(double.NegativeInfinity, NvmeDataUnitState.Reported)]
    [InlineData(-1d, NvmeDataUnitState.Reported)]
    public void InvalidInjectedWriteAmountIsUnavailableWithoutHidingWear(
        double gib, NvmeDataUnitState state)
    {
        var sample = Wear(50, gib, 700, 80, state);
        Assert.False(sample.WrittenGiBUsable);
        var fact = StorageAndScenarioReconciliationFactsService.WearFact(At, () => [sample]);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(50d, fact.NumericValue);
        Assert.Contains("寫入量不可用（0/1 顆可用）", fact.Value);
        Assert.DoesNotContain("GiB", fact.Value);
    }

    [Fact]
    public void NonfiniteAggregateIsNotPublishedAsCumulativeWrites()
    {
        var rows = new[]
        {
            Wear(10, double.MaxValue, 100, 90, NvmeDataUnitState.LegacyUnspecified),
            Wear(30, double.MaxValue, 300, 80, NvmeDataUnitState.Reported),
        };
        var fact = StorageAndScenarioReconciliationFactsService.WearFact(At, () => rows);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(30d, fact.NumericValue);
        Assert.Contains("合計超出可表示範圍", fact.Value);
        Assert.DoesNotContain("GiB", fact.Value);
    }

    [Fact]
    public void TimelineProjectionRetainsEvidenceFieldsForEveryOtherMetric()
    {
        var samples = HardwareEvidenceViewModel.BuildStorageSamples(Snapshot(), DeviceKey, Model, At);
        Assert.Equal(new[] { "nvme.percentage_used", "nvme.media_errors",
            "nvme.error_log_entries", WrittenMetric, "nvme.unsafe_shutdowns" }, samples.Select(x => x.Metric));
        Assert.All(samples, sample =>
        {
            Assert.Equal("storage", sample.Category);
            Assert.Equal(DeviceKey, sample.DeviceKey);
            Assert.Equal("NVMe log page 0x02", sample.Source);
            Assert.Equal(EvidenceTrustLevel.DeviceReported, sample.Trust);
            Assert.Equal(EvidenceValueRole.Observed, sample.Role);
            Assert.Equal(At, sample.TimeUtc);
            Assert.Equal(Model, sample.Context["model"]);
        });
        var written = Assert.Single(samples, x => x.Metric == WrittenMetric);
        Assert.Equal(17m, written.Value);
        Assert.Equal("1000×512 B", written.Unit);
        AssertOtherMetrics(samples, 40);
    }

    [Fact]
    public void ReadCounterStateDoesNotSuppressAUsableWriteCounter()
    {
        var snapshot = Snapshot() with
        {
            DataUnitsReadState = NvmeDataUnitState.UnsupportedHighBits,
            DataUnitsWrittenState = NvmeDataUnitState.Reported,
        };
        Assert.Equal(5, HardwareEvidenceViewModel.BuildStorageSamples(snapshot, DeviceKey, Model, At).Count);
        snapshot = snapshot with
        {
            DataUnitsReadState = NvmeDataUnitState.Reported,
            DataUnitsWrittenState = NvmeDataUnitState.NotReported,
        };
        Assert.Equal(4, HardwareEvidenceViewModel.BuildStorageSamples(snapshot, DeviceKey, Model, At).Count);
    }

    [Fact]
    public void ProductionReadersCallThePureProjections()
    {
        string root = FindRepoRoot();
        string wear = File.ReadAllText(Path.Combine(root, "Services", "StorageAndScenarioReconciliationFactsService.cs"));
        string vm = File.ReadAllText(Path.Combine(root, "ViewModels", "HardwareEvidenceViewModel.cs"));
        Assert.Contains("list.Add(FromNvmeHealth(s));", wear);
        Assert.Contains("samples.AddRange(BuildStorageSamples(h, key, d.Model, now));", vm);
        int start = vm.IndexOf("private async Task CaptureStorageAsync()", StringComparison.Ordinal);
        int end = vm.IndexOf("internal static IReadOnlyList<EvidenceSample> BuildStorageSamples(", start, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start);
        Assert.DoesNotContain("h.DataUnitsWritten", vm[start..end]);
    }

    private static void AssertOtherMetrics(IReadOnlyList<EvidenceSample> samples, decimal used)
    {
        string[] metrics = ["nvme.percentage_used", "nvme.media_errors",
            "nvme.error_log_entries", "nvme.unsafe_shutdowns"];
        decimal[] values = [used, 3, 4, 5];
        for (int i = 0; i < metrics.Length; i++)
        {
            var sample = Assert.Single(samples, x => x.Metric == metrics[i]);
            Assert.Equal(values[i], sample.Value);
            Assert.Equal(i == 0 ? "%" : "count", sample.Unit);
            Assert.Equal(i == 0 ? EvidenceMetricSemantics.Gauge : EvidenceMetricSemantics.MonotonicCounter, sample.Semantics);
            Assert.Equal(i == 0 ? (int?)null : 64, sample.CounterBits);
        }
    }

    private static string FindRepoRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "XinSpect.csproj"))) return directory.FullName;
        throw new InvalidOperationException("Repository root not found for source wiring guard.");
    }
}

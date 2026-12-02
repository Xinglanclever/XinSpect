using System.Buffers.Binary;
using Xunit;
using S = XinSpect.StorageAndScenarioReconciliationFactsService;

namespace XinSpect.Tests;

/// <summary>
/// Synthetic raw/typed/fact projections plus the specific storage loader. UseReaders replaces only its three
/// storage readers; the existing loader also invokes the ambient Boot EventLog branch. No assertion uses boot values.
/// </summary>
[Collection("RealHardwareReconcile")]
public sealed class NvmeSpareProjectionTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
    private static readonly string[] Keys = [S.WearKey, S.PowerLossKey, S.SanitizeKey, S.NvmeErrorKey,
        S.NvmeExtraKey, S.FanBearingKey, S.ThermalBaselineKey, S.BootPhasesKey, S.SwapKey, S.LifeKey];

    [Theory]
    [InlineData(0, 0, 0, 0, 0)]
    [InlineData(100, 100, 100, 100, 100)]
    [InlineData(101, 10, null, 10, 7)]
    [InlineData(255, 10, null, 10, 7)]
    [InlineData(100, 101, 100, null, 7)]
    [InlineData(100, 255, 100, null, 7)]
    [InlineData(255, 255, null, null, 7)]
    [InlineData(100, 10, 100, 10, 101)]
    [InlineData(100, 10, 100, 10, 255)]
    [InlineData(10, 0, 10, 0, 255)]
    public void RawDomainFlowsThroughDisplayTypedProjectionAndFacts(
        int spare, int threshold, int? validSpare, int? validThreshold, int used)
    {
        var raw = Raw((byte)spare, (byte)threshold, (byte)used);
        var health = NvmeHealth.Decode(raw)!.Value;
        Assert.Equal((byte)spare, health.AvailableSparePercent);
        Assert.Equal((byte)threshold, health.SpareThresholdPercent);
        Assert.Equal(NullableByte(validSpare), health.ValidAvailableSparePercent);
        Assert.Equal(NullableByte(validThreshold), health.ValidSpareThresholdPercent);
        Assert.Equal((byte)used, health.PercentageUsed);
        var rows = StorageSmartService.DecodeNvmeHealth(raw);
        string display = Assert.Single(rows, r => r.Name == "可用備用空間").ValueText;
        Assert.Contains(validSpare.HasValue ? $"{spare}%" : $"未知（raw={spare}；超出 0–100%）", display);
        Assert.Contains(validThreshold.HasValue ? $"門檻 {threshold}%" : $"門檻 未知（raw={threshold}；超出 0–100%）", display);
        if (spare > 100) Assert.DoesNotContain($"{spare}%", display);
        if (threshold > 100) Assert.DoesNotContain($"{threshold}%", display);
        Assert.Equal($"{used}%", Assert.Single(rows, r => r.Name == "已使用壽命（Percentage Used）").ValueText);
        var baseline = StorageSmartService.DecodeNvmeHealth(Raw(100, 10, (byte)used));
        Assert.Equal(baseline.Select(r => (r.Name, r.WorstText, r.RawText, r.Id, r.RawValue)),
            rows.Select(r => (r.Name, r.WorstText, r.RawText, r.Id, r.RawValue)));
        Assert.Equal(baseline.Where(r => r.Name != "可用備用空間").Select(r => r.ValueText),
            rows.Where(r => r.Name != "可用備用空間").Select(r => r.ValueText));
        var sample = S.FromNvmeHealth(health);
        Assert.Equal((byte?)spare, sample.AvailableSparePercent);
        Assert.Equal(NullableByte(validSpare), sample.ValidAvailableSparePercent);
        Assert.Equal(health.DataUnitsWrittenState, sample.DataUnitsWrittenState);
        Assert.Equal(health.DataWrittenGiB, sample.WrittenGiB);
        Assert.Equal(1424L, sample.PowerOnHours);
        var wear = S.WearFact(At, () => [sample]);
        Assert.Equal(FactAvailability.Present, wear.Availability);
        Assert.Equal((double)used, wear.NumericValue);
        Assert.Contains($"最高磨損 {used}%", wear.Value);
        AssertSpareFacts([sample], validSpare, validSpare.HasValue ? 1 : 0,
            validSpare is <= 10 ? 1 : 0);
    }

    [Theory]
    [InlineData(0, null, 0, 0)]
    [InlineData(1, null, 0, 0)]
    [InlineData(2, 80, 1, 0)]
    [InlineData(3, 0, 1, 1)]
    [InlineData(4, null, 0, 0)]
    [InlineData(5, 100, 1, 0)]
    [InlineData(6, 0, 3, 2)]
    public void NullableAndInvalidManualSamplesUseOnlyKnownSubset(int scenario, int? minimum, int known, int low)
    {
        byte?[] values = scenario switch
        {
            0 => [null], 1 => [null, null], 2 => [null, 80], 3 => [0],
            4 => [255], 5 => [255, 100], 6 => [null, 0, 10, 11, 255],
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };
        var rows = values.Select(v => new S.WearSample(7, 512.5, 1424, v)).ToArray();
        Assert.Equal(values, rows.Select(r => r.AvailableSparePercent));
        AssertSpareFacts(rows, minimum, known, low);
        var wear = S.WearFact(At, () => rows);
        Assert.Equal(FactAvailability.Present, wear.Availability);
        Assert.Equal(FactTrustLevel.Reported, wear.Trust);
        Assert.Equal(7d, wear.NumericValue);
        Assert.Contains("最高磨損 7%", wear.Value);
        Assert.Contains("GiB", wear.Value);
        Assert.Equal(1424d, S.NvmeExtraFact(At, () => rows).NumericValue);
    }

    [Theory]
    [InlineData(0, FactAvailability.ReadError)]
    [InlineData(1, FactAvailability.NotApplicable)]
    [InlineData(2, FactAvailability.ReadError)]
    public void NullEmptyAndThrowAreDistinctFromKnownZero(int mode, FactAvailability expected)
    {
        S.WearProbe probe = mode switch
        {
            0 => () => null, 1 => () => Array.Empty<S.WearSample>(),
            _ => () => throw new InvalidOperationException("synthetic read failure"),
        };
        var wear = S.WearFact(At, probe);
        var error = S.NvmeErrorFact(At, probe);
        Assert.Equal(expected, wear.Availability);
        Assert.Equal(expected, error.Availability);
        Assert.Null(wear.NumericValue);
        Assert.Null(error.NumericValue);
        if (mode == 1)
        {
            Assert.Contains("本次沒有可用備用樣本", error.UnavailableReason);
            Assert.Contains("不代表沒有 NVMe 硬體", error.UnavailableReason);
        }
    }

    [Theory]
    [InlineData(0, 0UL, 0UL, false, 0)]
    [InlineData(255, 1UL, 0UL, true, null)]
    [InlineData(0, 0UL, 1UL, false, 0)]
    [InlineData(255, 5UL, 1UL, false, null)]
    public void SpareValidityIsIndependentOfFullDataUnitsWrittenState(
        int spare, ulong low, ulong high, bool usable, int? validSpare)
    {
        var health = NvmeHealth.Decode(Raw((byte)spare, 10, 101, low, high))!.Value;
        var sample = S.FromNvmeHealth(health);
        var expectedState = high != 0 ? NvmeDataUnitState.UnsupportedHighBits
            : low == 0 ? NvmeDataUnitState.NotReported : NvmeDataUnitState.Reported;
        Assert.Equal(expectedState, health.DataUnitsWrittenState);
        Assert.Equal(expectedState, sample.DataUnitsWrittenState);
        Assert.Equal(usable, sample.WrittenGiBUsable);
        Assert.Equal(NullableByte(validSpare), sample.ValidAvailableSparePercent);
        Assert.Equal((byte?)spare, sample.AvailableSparePercent);
        Assert.Equal((byte)101, sample.PercentageUsed);
        Assert.Equal(1424L, sample.PowerOnHours);
        var wear = S.WearFact(At, () => [sample]);
        Assert.Equal(101d, wear.NumericValue);
        Assert.Contains("最高磨損 101%", wear.Value);
        Assert.Contains(usable ? "累計寫入" : "寫入量不可用（0/1 顆可用）", wear.Value);
        if (!usable) Assert.DoesNotContain("GiB", wear.Value);
        AssertSpareFacts([sample], validSpare, validSpare.HasValue ? 1 : 0, validSpare is <= 10 ? 1 : 0);
        var extra = S.NvmeExtraFact(At, () => [sample]);
        Assert.Equal(FactAvailability.Present, extra.Availability);
        Assert.Equal(1424d, extra.NumericValue);
    }

    [Fact]
    public void CollectRetainsTenKeysOrderAndUnrelatedProducersWithExplicitBootFixture()
    {
        var invalid = Collect(new S.WearSample(7, 512.5, 1424, 255));
        var valid = Collect(new S.WearSample(7, 512.5, 1424, 100));
        Assert.Equal(Keys, invalid.Select(f => f.Key));
        Assert.Equal(Keys, valid.Select(f => f.Key));
        foreach (string key in Keys.Where(k => k != S.WearKey && k != S.NvmeErrorKey))
            Assert.Equal(Assert.Single(valid, f => f.Key == key), Assert.Single(invalid, f => f.Key == key));
        Assert.Equal(FactAvailability.Unknown, Assert.Single(invalid, f => f.Key == S.NvmeErrorKey).Availability);
        Assert.Equal(7d, Assert.Single(invalid, f => f.Key == S.WearKey).NumericValue);
    }

    [Theory]
    [InlineData(0, null, 0, 0)]
    [InlineData(1, 10, 1, 1)]
    [InlineData(2, 0, 1, 1)]
    public void SpecificStorageLoaderPreservesUnknownMixedAndKnownZero(
        int scenario, int? minimum, int known, int low)
    {
        S.WearSample[] rows = scenario switch
        {
            0 => [new(7, 512.5, 1424, null)],
            1 => [new(7, 512.5, 1424, null), new(7, 512.5, 1424, 10), new(7, 512.5, 1424, 255)],
            _ => [new(7, 512.5, 1424, 0)],
        };
        using var lease = S.UseReaders(new FakeReaders(rows));
        var service = new EvidenceLabService();
        // Existing BootPhasesFact may read Windows EventLog here; no full usermode collection is invoked.
        service.LoadStorageScenarioReconciliation();
        var facts = service.StorageScenarioReconciliationFacts;
        Assert.Equal(Keys, facts.Select(f => f.Key));
        Assert.Equal(7d, Assert.Single(facts, f => f.Key == S.WearKey).NumericValue);
        Assert.Equal(1424d, Assert.Single(facts, f => f.Key == S.NvmeExtraKey).NumericValue);
        AssertSpareFactPair(Assert.Single(facts, f => f.Key == S.WearKey),
            Assert.Single(facts, f => f.Key == S.NvmeErrorKey), rows.Length, minimum, known, low);
    }

    [Fact]
    public void LegacyConstructorsRetainRawBytesUsed255AndExplicitZeroSemantics()
    {
        var health = new NvmeHealthSnapshot(0, 300, 255, 255, 255, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        Assert.Equal((byte)255, health.AvailableSparePercent);
        Assert.Equal((byte)255, health.SpareThresholdPercent);
        Assert.Equal((byte)255, health.PercentageUsed);
        Assert.Null(health.ValidAvailableSparePercent);
        Assert.Null(health.ValidSpareThresholdPercent);
        Assert.Equal(NvmeDataUnitState.LegacyUnspecified, health.DataUnitsWrittenState);
        Assert.True(health.DataUnitsWrittenUsable);
        Assert.Equal(0d, health.DataWrittenGiB);
        var sample = new S.WearSample(255, 0, 0, 0);
        var (used, gib, hours, spare) = sample;
        Assert.Equal((byte)255, used);
        Assert.Equal(0d, gib);
        Assert.Equal(0L, hours);
        Assert.Equal((byte?)0, spare);
        Assert.Equal((byte?)0, sample.ValidAvailableSparePercent);
        Assert.True(sample.WrittenGiBUsable);
        Assert.Equal(NvmeDataUnitState.LegacyUnspecified, sample.DataUnitsWrittenState);
        Assert.Equal(255d, S.WearFact(At, () => [sample]).NumericValue);
        Assert.Contains("累計寫入 0 GiB", S.WearFact(At, () => [sample]).Value);
        Assert.Equal(1d, S.NvmeErrorFact(At, () => [sample]).NumericValue);
    }

    private static IReadOnlyList<HardwareFact> Collect(S.WearSample row) => S.Collect(At,
        wear: () => [row], powerLoss: () => (5UL, 200UL), sanitize: () => false,
        fan: () => null, temps: () => null, boot: () => [("fixture", 20d)], swap: () => null);

    private static void AssertSpareFacts(IReadOnlyList<S.WearSample> rows, int? minimum, int known, int low) =>
        AssertSpareFactPair(S.WearFact(At, () => rows), S.NvmeErrorFact(At, () => rows), rows.Count, minimum, known, low);

    private static void AssertSpareFactPair(HardwareFact wear, HardwareFact error, int total, int? minimum, int known, int low)
    {
        if (minimum is { } value)
        {
            Assert.Contains($"最低可用備用 {value}%（有效 {known}/{total} 顆，未知 {total - known} 顆）", wear.Value);
            Assert.Equal(FactAvailability.Present, error.Availability);
            Assert.Equal(FactTrustLevel.Reported, error.Trust);
            Assert.Equal((double)low, error.NumericValue);
            Assert.Contains("已知樣本中", error.Value);
            Assert.Contains($"有效 {known}/{total} 顆，未知 {total - known} 顆未計入", error.Value);
            Assert.Contains("≤ 10%", error.Value);
        }
        else
        {
            Assert.Contains($"可用備用未知（有效 0/{total} 顆）", wear.Value);
            Assert.DoesNotContain("最低可用備用", wear.Value);
            Assert.Equal(FactAvailability.Unknown, error.Availability);
            Assert.Equal(FactTrustLevel.Unknown, error.Trust);
            Assert.Null(error.NumericValue);
            Assert.Contains($"有效 0/{total} 顆", error.UnavailableReason);
        }
        Assert.DoesNotContain("最低可用備用 255%", wear.Value);
        Assert.DoesNotContain("最低可用備用 101%", wear.Value);
    }

    private static byte? NullableByte(int? value) => value is { } number ? (byte)number : null;

    private static byte[] Raw(byte spare, byte threshold, byte used, ulong writtenLow = 1, ulong writtenHigh = 0)
    {
        var raw = new byte[512];
        BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(1, 2), 300);
        raw[3] = spare;
        raw[4] = threshold;
        raw[5] = used;
        BinaryPrimitives.WriteUInt64LittleEndian(raw.AsSpan(0x20, 8), 1);
        BinaryPrimitives.WriteUInt64LittleEndian(raw.AsSpan(0x30, 8), writtenLow);
        BinaryPrimitives.WriteUInt64LittleEndian(raw.AsSpan(0x38, 8), writtenHigh);
        BinaryPrimitives.WriteUInt64LittleEndian(raw.AsSpan(0x70, 8), 5);
        BinaryPrimitives.WriteUInt64LittleEndian(raw.AsSpan(0x80, 8), 1424);
        return raw;
    }

    private sealed class FakeReaders(IReadOnlyList<S.WearSample> rows) : S.IReaders
    {
        public IReadOnlyList<S.WearSample>? Wear() => rows;
        public (ulong UnsafeShutdowns, ulong PowerCycles)? PowerLoss() => (5UL, 200UL);
        public bool? Sanitize() => false;
    }
}

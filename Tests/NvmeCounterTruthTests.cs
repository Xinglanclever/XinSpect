using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;
using S = XinSpect.StorageAndScenarioReconciliationFactsService;
using WearSample = XinSpect.StorageAndScenarioReconciliationFactsService.WearSample;

namespace XinSpect.Tests;

/// <summary>Managed raw-to-consumer counter boundaries. No native read, VM construction or timeline store.</summary>
public sealed class NvmeCounterTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
    private const ulong ExactLimit = 9_007_199_254_740_992UL;
    private const string DeviceKey = "synthetic-counter-device";
    private const string Model = "synthetic NVMe";

    private static void Put(byte[] raw, int offset, ulong low, ulong high = 0)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(raw.AsSpan(offset, 8), low);
        BinaryPrimitives.WriteUInt64LittleEndian(raw.AsSpan(offset + 8, 8), high);
    }

    private static byte[] Raw()
    {
        // Independent literal byte positions from nvme_smart_log, not decoder constants.
        var raw = new byte[512];
        raw[1] = 0x2C; raw[2] = 1; raw[3] = 7; raw[4] = 10; raw[5] = 91;
        Put(raw, 0x20, 17); Put(raw, 0x30, 2_097_152);
        Put(raw, 0x70, 20); Put(raw, 0x80, 100); Put(raw, 0x90, 5);
        Put(raw, 0xA0, 3); Put(raw, 0xB0, 4);
        return raw;
    }

    private static NvmeHealthSnapshot Decode(byte[] raw) => NvmeHealth.Decode(raw)!.Value;
    private static VerifyFacts Facts(NvmeHealthSnapshot h) => new(VerifyFactsCollector.Nvme(h, At.UtcDateTime));
    private static VerifyFinding Rule(VerifyFacts facts, string id) =>
        VerifyEngine.Run(facts, VerifyScope.Disk).Single(f => f.Id == id);
    private static IReadOnlyList<EvidenceSample> Timeline(NvmeHealthSnapshot h) =>
        HardwareEvidenceViewModel.BuildStorageSamples(h, DeviceKey, Model, At);
    private static WearSample Hours(ulong hours, ulong high = 0)
    {
        var raw = Raw(); Put(raw, 0x80, hours, high);
        return S.FromNvmeHealth(Decode(raw));
    }

    private static (ulong Value, NvmeCounterState State, bool Usable) Counter(NvmeHealthSnapshot h, int offset) => offset switch
    {
        0x70 => (h.PowerCycles, h.PowerCyclesState, h.PowerCyclesUsable),
        0x80 => (h.PowerOnHours, h.PowerOnHoursState, h.PowerOnHoursUsable),
        0x90 => (h.UnsafeShutdowns, h.UnsafeShutdownsState, h.UnsafeShutdownsUsable),
        0xA0 => (h.MediaErrors, h.MediaErrorsState, h.MediaErrorsUsable),
        0xB0 => (h.ErrorLogEntries, h.ErrorLogEntriesState, h.ErrorLogEntriesUsable),
        _ => throw new ArgumentOutOfRangeException(nameof(offset)),
    };

    private static NvmeHealthSnapshot WithState(NvmeHealthSnapshot h, int offset, NvmeCounterState state) => offset switch
    {
        0x70 => h with { PowerCyclesState = state },
        0x80 => h with { PowerOnHoursState = state },
        0x90 => h with { UnsafeShutdownsState = state },
        0xA0 => h with { MediaErrorsState = state },
        0xB0 => h with { ErrorLogEntriesState = state },
        _ => throw new ArgumentOutOfRangeException(nameof(offset)),
    };

    private static FactId? FactFor(int offset) => offset switch
    {
        0x70 => FactId.NvmePowerCycles, 0x80 => FactId.NvmePowerOnHours,
        0x90 => FactId.NvmeUnsafeShutdowns, _ => null,
    };
    private static string? MetricFor(int offset) => offset switch
    {
        0x90 => "nvme.unsafe_shutdowns", 0xA0 => "nvme.media_errors",
        0xB0 => "nvme.error_log_entries", _ => null,
    };

    [Theory]
    [InlineData(0x70, "電源循環")]
    [InlineData(0x80, "通電時間")]
    [InlineData(0x90, "不安全關機")]
    [InlineData(0xA0, "媒體與資料完整性錯誤")]
    [InlineData(0xB0, "錯誤資訊紀錄項目")]
    public void EachFullFieldQualifiesOnlyItsOwnConsumers(int offset, string rowName)
    {
        foreach (var (low, high) in new (ulong, ulong)[] { (0, 0), (7, 0), (0, 1), (7, 1), (7, 0x8000_0000_0000_0000UL) })
        {
            var raw = Raw(); Put(raw, offset, low, high);
            var h = Decode(raw);
            var counter = Counter(h, offset);
            Assert.Equal(low, counter.Value); // Retained pure low64 API is intentionally unchanged.
            Assert.Equal(high == 0 ? NvmeCounterState.Reported : NvmeCounterState.UnsupportedHighBits, counter.State);
            Assert.Equal(high == 0, counter.Usable);
            var rows = StorageSmartService.DecodeNvmeHealth(raw).ToDictionary(r => r.Name, r => r.ValueText);
            if (high == 0) Assert.StartsWith($"{low:N0}", rows[rowName]);
            else
            {
                Assert.Contains("不可用", rows[rowName]); Assert.Contains("高半部非零", rows[rowName]);
                Assert.DoesNotContain($"{low:N0} 次", rows[rowName]);
            }
            Assert.Equal("91%", rows["已使用壽命（Percentage Used）"]);
            Assert.Equal("7%（門檻 10%）", rows["可用備用空間"]);
            Assert.True(h.DataUnitsWrittenUsable);
            var facts = Facts(h);
            if (FactFor(offset) is { } fact) Assert.Equal(high == 0, facts.Has(fact));
            Assert.True(facts.Has(FactId.NvmeDataUnitsWritten));
            Assert.True(facts.Has(FactId.NvmePercentageUsed));
            Assert.True(facts.Has(FactId.NvmeCriticalWarning));
            var wear = S.FromNvmeHealth(h);
            Assert.Equal(offset != 0x80 || high == 0, wear.PowerOnHoursUsable);
            Assert.Equal((byte)91, wear.PercentageUsed); Assert.Equal((byte?)7, wear.ValidAvailableSparePercent);
            Assert.True(wear.WrittenGiBUsable); Assert.Equal(1000d, wear.WrittenGiB);
            var samples = Timeline(h);
            string? metric = MetricFor(offset);
            Assert.Equal(metric is not null && high != 0 ? 4 : 5, samples.Count);
            if (metric is not null)
            {
                Assert.Equal(high == 0, samples.Any(s => s.Metric == metric));
                if (high == 0) Assert.Equal((decimal)low, Assert.Single(samples, s => s.Metric == metric).Value);
            }
            Assert.All(samples, s =>
            {
                Assert.Equal("storage", s.Category); Assert.Equal(DeviceKey, s.DeviceKey);
                Assert.Equal("NVMe log page 0x02", s.Source); Assert.Equal(Model, s.Context["model"]);
                Assert.Equal(EvidenceTrustLevel.DeviceReported, s.Trust);
                Assert.Equal(EvidenceValueRole.Observed, s.Role); Assert.Equal(At, s.TimeUtc);
                Assert.Equal(s.Metric == "nvme.percentage_used" ? (int?)null : 64, s.CounterBits);
            });
            foreach (int other in new[] { 0x70, 0x80, 0x90, 0xA0, 0xB0 }.Where(o => o != offset))
                Assert.True(Counter(h, other).Usable);
        }
    }

    [Theory]
    [InlineData(0x70)] [InlineData(0x80)] [InlineData(0x90)] [InlineData(0xA0)] [InlineData(0xB0)]
    public void MetadataWhitelistRejectsUnknownAndRangeWithoutDiscardingOtherFields(int offset)
    {
        foreach (var state in new[] { NvmeCounterState.LegacyUnspecified, NvmeCounterState.Reported,
                     NvmeCounterState.UnsupportedHighBits, NvmeCounterState.UnsupportedRange, (NvmeCounterState)255 })
        {
            var h = WithState(Decode(Raw()), offset, state);
            bool usable = state is NvmeCounterState.LegacyUnspecified or NvmeCounterState.Reported;
            Assert.Equal(usable, Counter(h, offset).Usable);
            if (FactFor(offset) is { } fact) Assert.Equal(usable, Facts(h).Has(fact));
            if (MetricFor(offset) is { } metric) Assert.Equal(usable, Timeline(h).Any(s => s.Metric == metric));
            var wear = S.FromNvmeHealth(h);
            Assert.Equal(offset != 0x80 || usable, wear.PowerOnHoursUsable);
            Assert.True(wear.WrittenGiBUsable); Assert.Equal((byte?)7, wear.ValidAvailableSparePercent);
            foreach (int other in new[] { 0x70, 0x80, 0x90, 0xA0, 0xB0 }.Where(o => o != offset))
                Assert.True(Counter(h, other).Usable);
        }
    }

    [Fact]
    public void LegacyConstructorsDeconstructAndRealZeroKeepTheirContracts()
    {
        var legacy = new NvmeHealthSnapshot(0, 300, 90, 10, 40, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        var (warning, temp, spare, threshold, used, read, written, hostRead, hostWrite, cycles, hours, unsafeCount, media, errors) = legacy;
        Assert.Equal((byte)0, warning); Assert.Equal((ushort)300, temp);
        Assert.Equal((byte)90, spare); Assert.Equal((byte)10, threshold); Assert.Equal((byte)40, used);
        Assert.Equal(0UL, read | written | hostRead | hostWrite | cycles | hours | unsafeCount | media | errors);
        Assert.True(legacy.PowerOnHoursUsable); Assert.True(legacy.PowerCyclesUsable);
        Assert.True(legacy.UnsafeShutdownsUsable); Assert.True(legacy.MediaErrorsUsable); Assert.True(legacy.ErrorLogEntriesUsable);
        Assert.Equal(0d, legacy.DataWrittenGiB); Assert.Equal(0d, NvmeHealth.DataUnitsToGiB(0));
        var oldWear = new WearSample(40, 0, 0, null);
        var (wearUsed, gib, wearHours, wearSpare) = oldWear;
        Assert.Equal((byte)40, wearUsed); Assert.Equal(0d, gib); Assert.Equal(0L, wearHours); Assert.Null(wearSpare);
        Assert.True(oldWear.PowerOnHoursUsable); Assert.True(oldWear.WrittenGiBUsable);
        Assert.False((oldWear with { PowerOnHours = -1 }).PowerOnHoursUsable);

        var raw = Raw();
        foreach (int offset in new[] { 0x70, 0x80, 0x90, 0xA0, 0xB0 }) Put(raw, offset, 0);
        var h = Decode(raw);
        foreach (int offset in new[] { 0x70, 0x80, 0x90, 0xA0, 0xB0 })
            Assert.Equal((0UL, NvmeCounterState.Reported, true), Counter(h, offset));
        Assert.Equal(VerifyVerdict.Match, Rule(Facts(h), "R-SSD-03").Verdict);
        var writeRate = Rule(Facts(h), "R-SSD-01");
        Assert.Equal(VerifyVerdict.Unread, writeRate.Verdict); Assert.Contains("不足一小時", writeRate.Explanation);
        Assert.Equal(5, Timeline(h).Count);
        var sample = S.FromNvmeHealth(h);
        Assert.True(sample.PowerOnHoursUsable);
        Assert.Equal(0d, S.NvmeExtraFact(At, () => [sample]).NumericValue);
        var pair = S.AggregatePowerLoss([h]);
        Assert.True(pair.HasValue); Assert.Equal((0UL, 0UL), pair.Value);
        var fact = S.PowerLossFact(At, () => pair);
        Assert.Equal(FactAvailability.Present, fact.Availability); Assert.Equal(0d, fact.NumericValue);
        Assert.Contains("比例不可算", fact.Value);
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void HighHalfRelationReversalsBecomeUnread(bool highCycles)
    {
        var raw = Raw(); Put(raw, 0x70, highCycles ? 0UL : 1UL, highCycles ? 1UL : 0UL);
        Put(raw, 0x90, highCycles ? 1UL : 0UL, highCycles ? 0UL : 1UL);
        var h = Decode(raw); var facts = Facts(h);
        Assert.Equal(!highCycles, facts.Has(FactId.NvmePowerCycles));
        Assert.Equal(highCycles, facts.Has(FactId.NvmeUnsafeShutdowns));
        Assert.Equal(VerifyVerdict.Unread, Rule(facts, "R-SSD-03").Verdict);
        Assert.Null(S.AggregatePowerLoss([h]));
    }

    [Theory]
    [InlineData(9_007_199_254_740_991UL, 9_007_199_254_740_991UL, VerifyVerdict.Match)]
    [InlineData(9_007_199_254_740_991UL, 9_007_199_254_740_992UL, VerifyVerdict.Conflict)]
    [InlineData(9_007_199_254_740_992UL, 9_007_199_254_740_991UL, VerifyVerdict.Match)]
    [InlineData(9_007_199_254_740_992UL, 9_007_199_254_740_992UL, VerifyVerdict.Match)]
    [InlineData(9_007_199_254_740_992UL, 9_007_199_254_740_993UL, VerifyVerdict.Unread)]
    [InlineData(9_007_199_254_740_993UL, 9_007_199_254_740_992UL, VerifyVerdict.Unread)]
    [InlineData(9_007_199_254_740_993UL, 9_007_199_254_740_993UL, VerifyVerdict.Unread)]
    [InlineData(9_007_199_254_740_994UL, 9_007_199_254_740_994UL, VerifyVerdict.Unread)]
    public void OriginalUlongPrecisionDomainControlsCollectorBeforeDouble(ulong cycles, ulong unsafeCount, VerifyVerdict expected)
    {
        var raw = Raw(); Put(raw, 0x70, cycles); Put(raw, 0x90, unsafeCount);
        var h = Decode(raw); var facts = Facts(h);
        Assert.Equal(cycles <= ExactLimit, facts.Has(FactId.NvmePowerCycles));
        Assert.Equal(unsafeCount <= ExactLimit, facts.Has(FactId.NvmeUnsafeShutdowns));
        Assert.Equal(expected, Rule(facts, "R-SSD-03").Verdict);
        Assert.Equal((decimal)unsafeCount, Assert.Single(Timeline(h), s => s.Metric == "nvme.unsafe_shutdowns").Value);
        var rows = StorageSmartService.DecodeNvmeHealth(raw);
        Assert.Equal($"{cycles:N0} 次", Assert.Single(rows, r => r.Name == "電源循環").ValueText);
        Assert.Equal($"{unsafeCount:N0} 次", Assert.Single(rows, r => r.Name == "不安全關機").ValueText);
        var pair = S.AggregatePowerLoss([h]);
        Assert.True(pair.HasValue); Assert.Equal((unsafeCount, cycles), pair.Value);
        var fact = S.PowerLossFact(At, () => pair);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(unsafeCount <= ExactLimit ? (double?)unsafeCount : null, fact.NumericValue);
        Assert.Contains($"非預期斷電 {unsafeCount} 次", fact.Value);
        Assert.Contains("約", fact.Value); Assert.DoesNotContain("自開機", fact.Value);
    }

    [Theory]
    [InlineData(null)] [InlineData(-1d)] [InlineData(0.5d)] [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)] [InlineData(double.NegativeInfinity)] [InlineData(9_007_199_254_740_994d)]
    public void DirectDoubleFactsOutsideComparisonDomainAreUnread(double? invalid)
    {
        VerifyFact Fact(FactId id, double? n) => new(id, FactCatalog.Name(id), "supplied", n, "次",
            FactSource.NvmeLog, "synthetic supplied double", true, FactTrust.FirmwareReported, At.UtcDateTime);
        foreach (bool unsafeInvalid in new[] { true, false })
        {
            var facts = new VerifyFacts([Fact(FactId.NvmeUnsafeShutdowns, unsafeInvalid ? invalid : 5d),
                Fact(FactId.NvmePowerCycles, unsafeInvalid ? 20d : invalid)]);
            Assert.Equal(VerifyVerdict.Unread, Rule(facts, "R-SSD-03").Verdict);
        }
    }

    [Theory]
    [InlineData(9_007_199_254_740_991UL, true)] [InlineData(9_007_199_254_740_992UL, true)]
    [InlineData(9_007_199_254_740_993UL, true)] [InlineData(9_223_372_036_854_775_807UL, true)]
    [InlineData(9_223_372_036_854_775_808UL, false)] [InlineData(ulong.MaxValue, false)]
    public void HoursRawDoubleAndLegacyLongHaveSeparateDomains(ulong hours, bool longUsable)
    {
        var raw = Raw(); Put(raw, 0x80, hours);
        var h = Decode(raw); Assert.True(h.PowerOnHoursUsable);
        Assert.Equal(hours <= ExactLimit, Facts(h).Has(FactId.NvmePowerOnHours));
        var sample = S.FromNvmeHealth(h);
        Assert.Equal(longUsable, sample.PowerOnHoursUsable);
        Assert.Equal(longUsable ? NvmeCounterState.Reported : NvmeCounterState.UnsupportedRange, sample.PowerOnHoursState);
        if (longUsable) Assert.Equal(checked((long)hours), sample.PowerOnHours);
        else Assert.Equal(0L, sample.PowerOnHours); // Rejected carrier, not an observed zero.
        Assert.True(sample.WrittenGiBUsable); Assert.Equal((byte?)7, sample.ValidAvailableSparePercent);
        Assert.Equal(91d, S.WearFact(At, () => [sample]).NumericValue);
        var extra = S.NvmeExtraFact(At, () => [sample]);
        Assert.Equal(longUsable ? FactAvailability.Present : FactAvailability.Unknown, extra.Availability);
        if (longUsable) Assert.Equal((double)hours, extra.NumericValue);
        else { Assert.Null(extra.NumericValue); Assert.Contains("0/1", extra.UnavailableReason); }
        Assert.StartsWith($"{hours:N0} 小時", Assert.Single(StorageSmartService.DecodeNvmeHealth(raw), r => r.Name == "通電時間").ValueText);
        Assert.NotNull(S.AggregatePowerLoss([h]));
    }

    [Fact]
    public void ActualHoursAverageUsesDecimalAndDisclosesSubsetOrNone()
    {
        var large = new[] { Hours((ulong)long.MaxValue), Hours((ulong)long.MaxValue) };
        var largeFact = S.NvmeExtraFact(At, () => large);
        Assert.Equal(FactAvailability.Present, largeFact.Availability);
        Assert.Equal((double)long.MaxValue, largeFact.NumericValue); Assert.Contains("2/2", largeFact.Value);
        var mixed = new[] { Hours(100), Hours(1UL << 63), Hours(300) };
        var mixedFact = S.NvmeExtraFact(At, () => mixed);
        Assert.Equal(200d, mixedFact.NumericValue); Assert.Contains("約 200 小時", mixedFact.Value);
        Assert.Contains("2/3", mixedFact.Value); Assert.Contains("另 1 顆不可用、未計入", mixedFact.Value);
        Assert.Contains("磁碟 3 顆", S.WearFact(At, () => mixed).Value);
        Assert.Equal(91d, S.WearFact(At, () => mixed).NumericValue);
        var none = new[] { Hours(0, 1), Hours(1UL << 63) };
        var noHours = S.NvmeExtraFact(At, () => none);
        Assert.Equal(FactAvailability.Unknown, noHours.Availability); Assert.Null(noHours.NumericValue);
        Assert.Contains("0/2", noHours.UnavailableReason); Assert.DoesNotContain("平均通電約 0", noHours.Value);
        Assert.Equal(91d, S.WearFact(At, () => none).NumericValue);
        Assert.Equal(FactAvailability.NotApplicable, S.NvmeExtraFact(At, () => []).Availability);
        Assert.Equal(FactAvailability.ReadError, S.NvmeExtraFact(At, () => null).Availability);
        Assert.Equal(FactAvailability.ReadError, S.NvmeExtraFact(At, () => throw new InvalidOperationException()).Availability);
    }

    [Fact]
    public void PowerLossAggregateKeepsExactMaxAndRejectsEitherOverflowOrIncompletePair()
    {
        var a = Raw(); var b = Raw(); Put(a, 0x70, ulong.MaxValue - 1); Put(a, 0x90, ulong.MaxValue - 1);
        Put(b, 0x70, 1); Put(b, 0x90, 1);
        var pair = S.AggregatePowerLoss([Decode(a), Decode(b)]);
        Assert.True(pair.HasValue); Assert.Equal((ulong.MaxValue, ulong.MaxValue), pair.Value);
        var fact = S.PowerLossFact(At, () => pair);
        Assert.Equal(FactAvailability.Present, fact.Availability); Assert.Null(fact.NumericValue);
        Assert.Contains($"非預期斷電 {ulong.MaxValue} 次", fact.Value);
        Assert.Contains($"通電循環 {ulong.MaxValue} 次", fact.Value); Assert.Contains("約100%", fact.Value);
        foreach (int offset in new[] { 0x70, 0x90 })
        {
            var first = Raw(); var next = Raw();
            Put(first, 0x70, 0); Put(first, 0x90, 0); Put(next, 0x70, 0); Put(next, 0x90, 0);
            Put(first, offset, ulong.MaxValue); Put(next, offset, 1);
            Assert.Null(S.AggregatePowerLoss([Decode(first), Decode(next)]));
            var invalid = Raw(); Put(invalid, offset, 7, 1);
            Assert.Null(S.AggregatePowerLoss([Decode(Raw()), Decode(invalid)]));
            Assert.Null(S.AggregatePowerLoss([Decode(invalid), Decode(Raw())]));
            Assert.Null(S.AggregatePowerLoss([WithState(Decode(Raw()), offset, (NvmeCounterState)255)]));
        }
        Assert.Null(S.AggregatePowerLoss(Array.Empty<NvmeHealthSnapshot>()));
        var unavailable = S.PowerLossFact(At, () => S.AggregatePowerLoss(Array.Empty<NvmeHealthSnapshot>()));
        Assert.Equal(FactAvailability.ReadError, unavailable.Availability); Assert.Null(unavailable.NumericValue);
        Assert.Contains("不畫成 0 次", unavailable.UnavailableReason);
    }

    [Fact]
    public void TimelineRetainsFullUlongAndDuSpareRemainIndependent()
    {
        var raw = Raw(); Put(raw, 0x90, ulong.MaxValue); Put(raw, 0xA0, ulong.MaxValue); Put(raw, 0xB0, ulong.MaxValue);
        var samples = Timeline(Decode(raw));
        foreach (string metric in new[] { "nvme.media_errors", "nvme.error_log_entries", "nvme.unsafe_shutdowns" })
            Assert.Equal((decimal)ulong.MaxValue, Assert.Single(samples, s => s.Metric == metric).Value);
        Assert.Equal(new[] { "nvme.percentage_used", "nvme.media_errors", "nvme.error_log_entries",
            "nvme.data_units_written", "nvme.unsafe_shutdowns" }, samples.Select(s => s.Metric));
        raw = Raw(); Put(raw, 0x30, 7, 1); raw[3] = 255;
        var h = Decode(raw); var wear = S.FromNvmeHealth(h);
        Assert.False(wear.WrittenGiBUsable); Assert.True(wear.PowerOnHoursUsable); Assert.Null(wear.ValidAvailableSparePercent);
        Assert.Equal(100d, S.NvmeExtraFact(At, () => [wear]).NumericValue);
        Assert.Equal(4, Timeline(h).Count); Assert.True(Facts(h).Has(FactId.NvmePowerCycles));
        raw = Raw();
        foreach (int offset in new[] { 0x70, 0x80, 0x90, 0xA0, 0xB0 }) Put(raw, offset, 7, 1);
        h = Decode(raw); wear = S.FromNvmeHealth(h);
        Assert.True(wear.WrittenGiBUsable); Assert.Equal((byte?)7, wear.ValidAvailableSparePercent);
        Assert.Equal(new[] { "nvme.percentage_used", "nvme.data_units_written" }, Timeline(h).Select(s => s.Metric));
    }

    [Fact]
    public void NativeReaderUsesTheSameManagedAggregate()
    {
        string? root = null;
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "XinSpect.csproj"))) { root = d.FullName; break; }
        Assert.NotNull(root);
        string source = File.ReadAllText(Path.Combine(root!, "Services", "StorageAndScenarioReconciliationFactsService.cs"));
        int start = source.IndexOf("private static (ulong, ulong)? ReadPowerLoss()", StringComparison.Ordinal);
        Assert.True(start >= 0);
        int end = source.IndexOf("internal static (ulong UnsafeShutdowns, ulong PowerCycles)? AggregatePowerLoss", start, StringComparison.Ordinal);
        Assert.True(end > start);
        string reader = source[start..end];
        Assert.Contains("StorageSmartService.TryReadNvmeHealth(i)", reader);
        Assert.Contains("return AggregatePowerLoss(rows);", reader);
        Assert.DoesNotContain("unsafeSum", reader);
    }
}

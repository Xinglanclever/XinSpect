using System;
using System.Linq;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Full sixteen-byte DU state through real raw/row/collector/engine stages; no native read or wear probe.</summary>
public sealed class NvmeDataUnitStateTruthTests
{
    private static readonly DateTime At = new(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc);
    private const string ReadRow = "累計讀取（Data Units Read）";
    private const string WrittenRow = "累計寫入（Data Units Written）";

    private static void U64(byte[] d, int offset, ulong value)
    {
        for (int i = 0; i < 8; i++) d[offset + i] = (byte)(value >> (8 * i));
    }

    private static byte[] Log(ulong read = 0, ulong written = 0, ulong hours = 100, byte used = 3)
    {
        var d = new byte[512];
        d[1] = 0x2C; d[2] = 0x01; //300K at primary offset1; the log has data even when both DUs are zero.
        d[3] = 100; d[4] = 10; d[5] = used;
        U64(d, 0x20, read); U64(d, 0x30, written); U64(d, 0x80, hours);
        return d;
    }

    private static VerifyFinding Rule(VerifyFacts facts, string id)
        => VerifyEngine.Run(facts, VerifyScope.Disk).Single(f => f.Id == id);

    private static void RowState(SmartRow row, NvmeDataUnitState state)
    {
        if (state == NvmeDataUnitState.NotReported)
        {
            Assert.Contains("未回報", row.ValueText);
            Assert.Contains("128-bit", row.ValueText);
        }
        else if (state == NvmeDataUnitState.UnsupportedHighBits)
        {
            Assert.Contains("已回報", row.ValueText);
            Assert.Contains("超出", row.ValueText);
            Assert.DoesNotContain("未回報", row.ValueText);
            Assert.DoesNotContain("≈0 MB", row.ValueText);
        }
        else
        {
            Assert.StartsWith("≈", row.ValueText);
            Assert.Contains("向上取整", row.ValueText);
        }
    }

    [Theory]
    [InlineData(0UL, 0UL, 0UL, 0UL, NvmeDataUnitState.NotReported, NvmeDataUnitState.NotReported)]
    [InlineData(0UL, 0UL, 1UL, 0UL, NvmeDataUnitState.NotReported, NvmeDataUnitState.Reported)]
    [InlineData(1UL, 0UL, 0UL, 0UL, NvmeDataUnitState.Reported, NvmeDataUnitState.NotReported)]
    [InlineData(1UL, 0UL, 2UL, 0UL, NvmeDataUnitState.Reported, NvmeDataUnitState.Reported)]
    [InlineData(0UL, 1UL, 3UL, 0UL, NvmeDataUnitState.UnsupportedHighBits, NvmeDataUnitState.Reported)]
    [InlineData(1UL, 0UL, 0UL, 1UL, NvmeDataUnitState.Reported, NvmeDataUnitState.UnsupportedHighBits)]
    [InlineData(1UL, 0UL, 5UL, 1UL, NvmeDataUnitState.Reported, NvmeDataUnitState.UnsupportedHighBits)]
    [InlineData(0UL, 0UL, 0UL, 0x8000_0000_0000_0000UL, NvmeDataUnitState.NotReported, NvmeDataUnitState.UnsupportedHighBits)]
    public void RawFullCounterStates_AreIndependentAndTravelToRowsCollectorAndRules(
        ulong readLow, ulong readHigh, ulong writtenLow, ulong writtenHigh,
        NvmeDataUnitState readState, NvmeDataUnitState writtenState)
    {
        var log = Log(readLow, writtenLow);
        U64(log, 0x28, readHigh); U64(log, 0x38, writtenHigh);
        var h = NvmeHealth.Decode(log)!.Value;
        Assert.Equal(readLow, h.DataUnitsRead); // legacy low64 fields remain low64, not an exact128 total.
        Assert.Equal(writtenLow, h.DataUnitsWritten);
        Assert.Equal(readState, h.DataUnitsReadState);
        Assert.Equal(writtenState, h.DataUnitsWrittenState);
        Assert.Equal(writtenState == NvmeDataUnitState.Reported, h.DataUnitsWrittenUsable);
        var rows = StorageSmartService.DecodeNvmeHealth(log);
        RowState(Assert.Single(rows, r => r.Name == ReadRow), readState);
        RowState(Assert.Single(rows, r => r.Name == WrittenRow), writtenState);
        // Changing the two DU fields does not change unrelated rows, metadata or ordering.
        var baseline = StorageSmartService.DecodeNvmeHealth(Log(1, 1));
        Assert.Equal(baseline.Select(r => r.Name), rows.Select(r => r.Name));
        Assert.Equal(baseline.Where(r => r.Name != ReadRow && r.Name != WrittenRow)
            .Select(r => (r.Name, r.ValueText, r.WorstText, r.RawText, r.Id, r.RawValue)),
            rows.Where(r => r.Name != ReadRow && r.Name != WrittenRow)
            .Select(r => (r.Name, r.ValueText, r.WorstText, r.RawText, r.Id, r.RawValue)));
        var facts = new VerifyFacts(VerifyFactsCollector.Nvme(h, At));
        bool usable = writtenState == NvmeDataUnitState.Reported;
        Assert.Equal(usable, facts.Has(FactId.NvmeDataUnitsWritten));
        Assert.Equal(usable ? 6 : 5, facts.All.Count);
        foreach (string id in new[] { "R-SSD-01", "R-SSD-02" })
        {
            var finding = Rule(facts, id);
            Assert.Equal(usable ? VerifyVerdict.Match : VerifyVerdict.Unread, finding.Verdict);
            if (!usable) Assert.Contains(FactCatalog.Name(FactId.NvmeDataUnitsWritten), finding.Explanation);
        }
        Assert.Equal(VerifyVerdict.Match, Rule(facts, "R-SSD-03").Verdict);
        Assert.Equal(VerifyVerdict.Match, Rule(facts, "R-SSD-04").Verdict);
        Assert.Equal(100d, facts.Num(FactId.NvmePowerOnHours));
        Assert.Equal(0d, facts.Num(FactId.NvmePowerCycles));
        Assert.Equal(0d, facts.Num(FactId.NvmeUnsafeShutdowns));
        Assert.Equal(0d, facts.Num(FactId.NvmeCriticalWarning));
    }

    [Theory]
    [InlineData(1UL, 0.000476837158203125d, VerifyVerdict.Match)]
    [InlineData(2_097_152_000UL, 1_000_000d, VerifyVerdict.Conflict)]
    public void PositiveUnits_RetainApproximateConversionAndPositiveOrConflictControls(
        ulong written, double expectedGiB, VerifyVerdict expected)
    {
        var h = NvmeHealth.Decode(Log(1, written, used: 0))!.Value;
        var facts = new VerifyFacts(VerifyFactsCollector.Nvme(h, At));
        var fact = facts.Get(FactId.NvmeDataUnitsWritten)!;
        Assert.Equal(NvmeDataUnitState.Reported, h.DataUnitsWrittenState);
        Assert.Equal(expectedGiB, fact.Numeric!.Value, 10);
        Assert.Equal("GiB", fact.Unit);
        Assert.Equal(FactSource.NvmeLog, fact.Source);
        Assert.Equal(FactTrust.FirmwareReported, fact.Trust);
        Assert.True(fact.NeedsAdmin);
        Assert.Equal(At, fact.ReadAt);
        Assert.Contains("+0x30", fact.Method);
        Assert.Contains("近似", fact.Method);
        Assert.Equal(expected, Rule(facts, "R-SSD-01").Verdict);
        Assert.Equal(expected, Rule(facts, "R-SSD-02").Verdict);
    }

    [Fact]
    public void EveryByteOfWrittenCounter_IsExaminedBeforeCallingItNotReported()
    {
        for (int index = 0; index < 16; index++)
        {
            var log = Log();
            log[0x30 + index] = 1;
            var h = NvmeHealth.Decode(log)!.Value;
            Assert.Equal(index < 8 ? NvmeDataUnitState.Reported : NvmeDataUnitState.UnsupportedHighBits,
                h.DataUnitsWrittenState);
            Assert.Equal(NvmeDataUnitState.NotReported, h.DataUnitsReadState);
            Assert.Equal(index < 8, h.DataUnitsWrittenUsable);
            Assert.DoesNotContain("未回報", StorageSmartService.DecodeNvmeHealth(log).Single(r => r.Name == WrittenRow).ValueText);
        }
    }

    [Fact]
    public void OtherRealZeroCountersAndZeroHourPolicy_AreNotReclassified()
    {
        var log = Log(1, 1, hours: 0);
        var h = NvmeHealth.Decode(log)!.Value;
        Assert.Equal(0UL, h.PowerOnHours); Assert.Equal(0UL, h.PowerCycles);
        Assert.Equal(0UL, h.UnsafeShutdowns); Assert.Equal(0UL, h.MediaErrors);
        Assert.Equal(0UL, h.ErrorLogEntries); Assert.Equal(0UL, h.HostReadCommands);
        Assert.Equal(0UL, h.HostWriteCommands); Assert.Equal((byte)0, h.CriticalWarning);
        var facts = new VerifyFacts(VerifyFactsCollector.Nvme(h, At));
        Assert.True(facts.Has(FactId.NvmeDataUnitsWritten));
        Assert.Equal(VerifyVerdict.Unread, Rule(facts, "R-SSD-01").Verdict);
        Assert.Contains("不足一小時", Rule(facts, "R-SSD-01").Explanation);
        Assert.Equal(VerifyVerdict.Match, Rule(facts, "R-SSD-02").Verdict);
        Assert.Equal(VerifyVerdict.Match, Rule(facts, "R-SSD-03").Verdict);
        Assert.Equal(VerifyVerdict.Match, Rule(facts, "R-SSD-04").Verdict);
        var rows = StorageSmartService.DecodeNvmeHealth(log);
        Assert.Equal("0", rows.Single(r => r.Name == "媒體與資料完整性錯誤").ValueText);
        Assert.Equal("0 次", rows.Single(r => r.Name == "不安全關機").ValueText);
    }

    [Fact]
    public void AllZeroHealthLog_StillDecodesButOnlyItsDataUnitsAreNotReported()
    {
        var decoded = NvmeHealth.Decode(new byte[512]);
        Assert.True(decoded.HasValue);
        var h = decoded.Value;
        Assert.Equal(NvmeDataUnitState.NotReported, h.DataUnitsReadState);
        Assert.Equal(NvmeDataUnitState.NotReported, h.DataUnitsWrittenState);
        Assert.Equal(0UL, h.PowerOnHours); Assert.Null(h.CompositeTempCelsius);
        var facts = new VerifyFacts(VerifyFactsCollector.Nvme(h, At));
        Assert.Equal(5, facts.All.Count);
        Assert.False(facts.Has(FactId.NvmeDataUnitsWritten));
        Assert.Equal(VerifyVerdict.Unread, Rule(facts, "R-SSD-01").Verdict);
        Assert.Equal(VerifyVerdict.Unread, Rule(facts, "R-SSD-02").Verdict);
        Assert.Equal(VerifyVerdict.Match, Rule(facts, "R-SSD-03").Verdict);
        Assert.Equal(VerifyVerdict.Match, Rule(facts, "R-SSD-04").Verdict);
    }

    [Theory]
    [InlineData(0UL)]
    [InlineData(1UL)]
    public void LegacyManualPositionalSnapshot_PreservesExplicitNumericMeaningIncludingZero(ulong written)
    {
        var h = new NvmeHealthSnapshot(0, 300, 100, 10, 3, 0, written, 0, 0, 0, 100, 0, 0, 0);
        Assert.Equal(NvmeDataUnitState.LegacyUnspecified, h.DataUnitsReadState);
        Assert.Equal(NvmeDataUnitState.LegacyUnspecified, h.DataUnitsWrittenState);
        Assert.True(h.DataUnitsWrittenUsable);
        var facts = new VerifyFacts(VerifyFactsCollector.Nvme(h, At));
        Assert.Equal(NvmeHealth.DataUnitsToGiB(written), facts.Num(FactId.NvmeDataUnitsWritten));
        Assert.Equal(VerifyVerdict.Match, Rule(facts, "R-SSD-01").Verdict);
        Assert.Equal(VerifyVerdict.Match, Rule(facts, "R-SSD-02").Verdict);
        Assert.Equal(0d, NvmeHealth.DataUnitsToGiB(0));
    }

    [Fact]
    public void UnknownPublicEnumValue_IsConservativelyNotUsable()
    {
        var h = NvmeHealth.Decode(Log(1, 1))!.Value with { DataUnitsWrittenState = (NvmeDataUnitState)999 };
        Assert.False(h.DataUnitsWrittenUsable);
        var facts = new VerifyFacts(VerifyFactsCollector.Nvme(h, At));
        Assert.False(facts.Has(FactId.NvmeDataUnitsWritten));
        Assert.Equal(VerifyVerdict.Unread, Rule(facts, "R-SSD-01").Verdict);
        Assert.Equal(VerifyVerdict.Unread, Rule(facts, "R-SSD-02").Verdict);
    }
}

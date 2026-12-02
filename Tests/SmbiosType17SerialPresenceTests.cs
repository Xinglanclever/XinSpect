using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Xunit;
using XinSpect;

namespace XinSpect.Tests;

/// <summary>Managed raw SMBIOS table → real parser → actual deep-facts Collect; synthetic serials only.</summary>
public class SmbiosType17SerialPresenceTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
    private const string SerialCountKey = "sb.dim.serial.count";

    private static byte[] Record(byte serialIndex, string[] strings, int length = 0x22, bool locators = false)
    {
        var d = new byte[0x22];
        d[0] = 17; d[1] = (byte)length;
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(2), 0x1234);
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(0x0C), 0x4000);
        d[0x10] = locators ? (byte)1 : (byte)0;
        d[0x11] = locators ? (byte)2 : (byte)0;
        d[0x12] = 0x1A;
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(0x15), 3600);
        d[0x18] = serialIndex;
        d[0x1B] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(0x20), 3200);
        var raw = d[..length].ToList();
        foreach (string value in strings)
        {
            raw.AddRange(Encoding.UTF8.GetBytes(value));
            raw.Add(0);
        }
        raw.Add(0);
        if (strings.Length == 0) raw.Add(0);
        return raw.ToArray();
    }

    private static IReadOnlyList<SmbiosStruct> Parse(params byte[][] records)
        => SmbiosParser.Parse(records.SelectMany(r => r).ToArray());

    private static HardwareFact Get(IReadOnlyList<HardwareFact> facts, string key)
        => facts.Single(f => f.Key == key);

    private static void AssertCount(HardwareFact fact, int expected)
    {
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(expected.ToString(System.Globalization.CultureInfo.InvariantCulture), fact.Value);
        Assert.Equal((double)expected, fact.NumericValue!.Value);
        Assert.Equal("條", fact.Unit);
        Assert.False(fact.Sensitive);
        Assert.Null(fact.UnavailableReason);
        Assert.Contains("只計有無，序號內容不入事實值", fact.Source);
    }

    [Theory]
    [InlineData(0x15)]
    [InlineData(0x18)]
    public void MissingSerialFieldRetainsZeroWithoutReadingPastFormattedBytes(int length)
    {
        var rows = Parse(Record(1, ["SYNTHETIC_UNREFERENCED_SERIAL"], length));
        Assert.Single(rows);
        Assert.Equal(length, rows[0].Length);
        var facts = SmbiosDeepFactsService.Collect(At, () => rows);
        AssertCount(Get(facts, SerialCountKey), 0);
        Assert.Equal(1d, Get(facts, "sb.dim.count").NumericValue!.Value);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(255, true)]
    public void ZeroOrUnresolvedStringNumberDoesNotCountThePresentationFallback(int serialIndex, bool oneString)
    {
        var rows = Parse(Record((byte)serialIndex, oneString ? ["SYNTHETIC_OTHER_FIELD"] : []));
        Assert.Single(rows);
        Assert.Null(rows[0].GetString(serialIndex));
        var facts = SmbiosDeepFactsService.Collect(At, () => rows);
        AssertCount(Get(facts, SerialCountKey), 0);
        Assert.Equal(1d, Get(facts, "sb.dim.count").NumericValue!.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    [InlineData("Default string")]
    [InlineData(" unknown ")]
    [InlineData("To be filled by O.E.M.")]
    [InlineData("None")]
    public void EmptyBlankOrExistingPlaceholderIsCheckedBeforeAnyDisplayNote(string serial)
    {
        var rows = Parse(Record(1, [serial]));
        var facts = SmbiosDeepFactsService.Collect(At, () => rows);
        AssertCount(Get(facts, SerialCountKey), 0);
        Assert.Equal(1d, Get(facts, "sb.dim.count").NumericValue!.Value);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("00000000")]
    [InlineData("SYNTHETIC_SERIAL_A1")]
    [InlineData("Unknown-42")]
    public void ResolvedNonPlaceholderStringIncludingLiteralZeroCountsOnce(string serial)
    {
        var rows = Parse(Record(1, [serial]));
        Assert.Equal(serial, rows.Single().GetString(1));
        var facts = SmbiosDeepFactsService.Collect(At, () => rows);
        AssertCount(Get(facts, SerialCountKey), 1);
        Assert.Equal(1d, Get(facts, "sb.dim.count").NumericValue!.Value);
    }

    [Fact]
    public void MixedRowsCountOnlyResolvedNonPlaceholderSerialsAndNeverPublishTheirContents()
    {
        var rows = Parse(
            Record(1, ["SYNTHETIC_UNREFERENCED_SERIAL"], length: 0x18),
            Record(2, ["SYNTHETIC_OTHER_FIELD"]),
            Record(1, [" "]),
            Record(1, ["Default string"]),
            Record(1, ["0"]),
            Record(1, ["SYNTHETIC_SECRET_SERIAL_X7"]));
        int reads = 0;
        var facts = SmbiosDeepFactsService.Collect(At, () => { reads++; return rows; });
        Assert.Equal(1, reads);
        Assert.Equal(6, rows.Count);
        Assert.Equal(13, facts.Count);
        Assert.Equal(6d, Get(facts, "sb.dim.count").NumericValue!.Value);
        AssertCount(Get(facts, SerialCountKey), 2);
        foreach (string marker in new[] { "SYNTHETIC_UNREFERENCED_SERIAL", "SYNTHETIC_OTHER_FIELD", "SYNTHETIC_SECRET_SERIAL_X7", "Default string" })
            Assert.All(facts, fact =>
            {
                Assert.DoesNotContain(marker, fact.Value);
                Assert.DoesNotContain(marker, fact.Source);
                Assert.DoesNotContain(marker, fact.UnavailableReason ?? "");
            });
    }

    [Fact]
    public void SerialPresenceChangesOnlyItsCountAndPreservesOtherDimmOutputsAndFactKeys()
    {
        var placeholder = Parse(Record(3, ["DIMM_SYNTH_A1", "BANK_SYNTH_0", "Default string"], locators: true));
        var reported = Parse(Record(3, ["DIMM_SYNTH_A1", "BANK_SYNTH_0", "SYNTHETIC_SECRET_SERIAL_Z9"], locators: true));
        var absentFacts = SmbiosDeepFactsService.Collect(At, () => placeholder);
        var reportedFacts = SmbiosDeepFactsService.Collect(At, () => reported);
        AssertCount(Get(absentFacts, SerialCountKey), 0);
        AssertCount(Get(reportedFacts, SerialCountKey), 1);
        Assert.Equal(absentFacts.Select(f => f.Key).ToArray(), reportedFacts.Select(f => f.Key).ToArray());
        Assert.Equal(absentFacts.Where(f => f.Key != SerialCountKey).ToArray(), reportedFacts.Where(f => f.Key != SerialCountKey).ToArray());
        string summary = Get(reportedFacts, "sb.dim.summary").Value;
        foreach (string expected in new[] { "DIMM_SYNTH_A1", "BANK_SYNTH_0", "16384 MB", "DDR4", "3600 MT/s", "設定 3200 MT/s", "1 rank" })
            Assert.Contains(expected, summary);
        Assert.All(reportedFacts, f => Assert.DoesNotContain("SYNTHETIC_SECRET_SERIAL_Z9", f.Value));
    }
}

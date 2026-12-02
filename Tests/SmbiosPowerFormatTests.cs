using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Xunit;
using XinSpect;

namespace XinSpect.Tests;

/// <summary>Synthetic raw SMBIOS table → real parser → actual power facts Collect; managed declarations only.</summary>
public class SmbiosPowerFormatTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
    private static readonly string[] Keys =
    [
        SmbiosPowerFactsService.PsuCountKey, SmbiosPowerFactsService.PsuDetailKey,
        SmbiosPowerFactsService.PsuPowerKey, SmbiosPowerFactsService.OnboardCountKey,
        SmbiosPowerFactsService.OnboardKey,
    ];

    private static byte[] Record(byte type, int length, string name = "SYNTHETIC_DEVICE",
        ushort power = 500, ushort characteristics = 2)
    {
        var d = new byte[Math.Max(length, 0x16)];
        d[0] = type; d[1] = (byte)length;
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(2), (ushort)(0x100 + type));
        if (type == 39)
        {
            d[0x06] = 1;
            BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(0x0C), power);
            BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(0x0E), characteristics);
        }
        else if (type == 41)
        {
            d[0x04] = 1; d[0x05] = 0x85; d[0x06] = 1;
            d[0x09] = 2; d[0x0A] = 0x10;
        }
        return d[..length].Concat(Encoding.ASCII.GetBytes(name)).Concat(new byte[] { 0, 0 }).ToArray();
    }

    private static IReadOnlyList<HardwareFact> Collect(params byte[][] records)
    {
        var rows = SmbiosParser.Parse(records.SelectMany(r => r).ToArray());
        Assert.Equal(records.Length, rows.Count);
        Assert.Equal(records.Select(r => (int)r[1]).ToArray(), rows.Select(r => r.Length).ToArray());
        int reads = 0;
        var facts = SmbiosPowerFactsService.Collect(At, () => { reads++; return rows; });
        Assert.Equal(1, reads);
        Assert.Equal(Keys, facts.Select(f => f.Key).ToArray());
        return facts;
    }

    private static HardwareFact Get(IReadOnlyList<HardwareFact> facts, string key)
        => facts.Single(f => f.Key == key);

    private static HardwareFact[] Family(IReadOnlyList<HardwareFact> facts, int type)
        => facts.Where(f => type == 39 ? f.Key.StartsWith("sb.psu.", StringComparison.Ordinal)
            : f.Key == SmbiosPowerFactsService.OnboardKey || f.Key == SmbiosPowerFactsService.OnboardCountKey).ToArray();

    private static void AssertMalformed(IReadOnlyList<HardwareFact> facts, int type)
        => Assert.All(Family(facts, type), f =>
        {
            Assert.Equal(FactAvailability.ReadError, f.Availability);
            Assert.Equal(FactTrustLevel.Unknown, f.Trust);
            Assert.Null(f.NumericValue);
            Assert.Contains($"Type {type}", f.UnavailableReason);
            Assert.Contains("長度不足", f.UnavailableReason);
            Assert.DoesNotContain("未列 Type", f.UnavailableReason);
        });

    [Theory]
    [InlineData(39, 4)]
    [InlineData(39, 0x0C)]
    [InlineData(39, 0x0E)]
    [InlineData(39, 0x0F)]
    [InlineData(41, 4)]
    [InlineData(41, 6)]
    [InlineData(41, 7)]
    [InlineData(41, 0x0A)]
    public void PresentShortRecordsAreFormatErrorsRatherThanAbsentInventory(int type, int length)
    {
        var facts = Collect(Record((byte)type, length, "TRUNCATED_MARKER"));
        AssertMalformed(facts, type);
        Assert.All(Family(facts, type), f => Assert.Equal("", f.Value));
        Assert.All(Family(facts, type == 39 ? 41 : 39), f =>
            Assert.Equal(FactAvailability.NotApplicable, f.Availability));
        Assert.All(facts, f => Assert.DoesNotContain("TRUNCATED_MARKER", f.Value));
    }

    [Theory]
    [InlineData(39, false)]
    [InlineData(39, true)]
    [InlineData(41, false)]
    [InlineData(41, true)]
    public void ShortNeighborInvalidatesCompleteTotalsButRetainsLabeledValidDetailsAndOtherFamily(int type, bool reverse)
    {
        int length = type == 39 ? 0x10 : 0x0B;
        byte otherType = type == 39 ? (byte)41 : (byte)39;
        var good = Record((byte)type, length, "VALID_NEIGHBOR");
        var bad = Record((byte)type, length - 1, "TRUNCATED_MARKER");
        var other = Record(otherType, otherType == 39 ? 0x10 : 0x0B, "OTHER_VALID_FAMILY");
        var clean = Collect(good, other);
        var partial = reverse ? Collect(bad, good, other) : Collect(good, bad, other);
        AssertMalformed(partial, type);
        Assert.Equal(Family(clean, otherType), Family(partial, otherType));
        string countKey = type == 39 ? SmbiosPowerFactsService.PsuCountKey : SmbiosPowerFactsService.OnboardCountKey;
        string detailKey = type == 39 ? SmbiosPowerFactsService.PsuDetailKey : SmbiosPowerFactsService.OnboardKey;
        Assert.Equal("", Get(partial, countKey).Value);
        if (type == 39) Assert.Equal("", Get(partial, SmbiosPowerFactsService.PsuPowerKey).Value);
        var detail = Get(partial, detailKey);
        Assert.StartsWith("僅列可解讀的部分資料：", detail.Value);
        Assert.Contains("VALID_NEIGHBOR", detail.Value);
        Assert.DoesNotContain("TRUNCATED_MARKER", detail.Value);
    }

    [Theory]
    [InlineData(39, 0x10)]
    [InlineData(39, 0x16)]
    [InlineData(39, 0x20)]
    [InlineData(41, 0x0B)]
    [InlineData(41, 0x0C)]
    public void ExactMinimumAndExistingExtensionAcceptanceRemainPresent(int type, int length)
    {
        var facts = Collect(Record((byte)type, length, "VALID_MINIMUM"));
        Assert.All(Family(facts, type), f => Assert.Equal(FactAvailability.Present, f.Availability));
        string countKey = type == 39 ? SmbiosPowerFactsService.PsuCountKey : SmbiosPowerFactsService.OnboardCountKey;
        string detailKey = type == 39 ? SmbiosPowerFactsService.PsuDetailKey : SmbiosPowerFactsService.OnboardKey;
        Assert.Equal(1d, Get(facts, countKey).NumericValue!.Value);
        Assert.Contains("VALID_MINIMUM", Get(facts, detailKey).Value);
        Assert.DoesNotContain("部分資料", Get(facts, detailKey).Value);
        if (type == 39) Assert.Equal(500d, Get(facts, SmbiosPowerFactsService.PsuPowerKey).NumericValue!.Value);
    }

    [Fact]
    public void GenuineZeroUnknownPowerSentinelAndUnoccupiedSupplyKeepTheirExistingMeaning()
    {
        var zero = Collect(Record(39, 0x10, power: 0));
        Assert.Equal(FactAvailability.Present, Get(zero, SmbiosPowerFactsService.PsuPowerKey).Availability);
        Assert.Equal(0d, Get(zero, SmbiosPowerFactsService.PsuPowerKey).NumericValue!.Value);
        var unknown = Collect(Record(39, 0x10, power: 0x8000));
        Assert.Equal(FactAvailability.Unknown, Get(unknown, SmbiosPowerFactsService.PsuPowerKey).Availability);
        Assert.Null(Get(unknown, SmbiosPowerFactsService.PsuPowerKey).NumericValue);
        Assert.Contains("功率未回報", Get(unknown, SmbiosPowerFactsService.PsuDetailKey).Value);
        Assert.Equal(1d, Get(unknown, SmbiosPowerFactsService.PsuCountKey).NumericValue!.Value);
        var unoccupied = Collect(Record(39, 0x10, characteristics: 0));
        Assert.Equal(FactAvailability.NotApplicable, Get(unoccupied, SmbiosPowerFactsService.PsuPowerKey).Availability);
        Assert.Null(Get(unoccupied, SmbiosPowerFactsService.PsuPowerKey).NumericValue);
        var sum = Collect(Record(39, 0x10, power: 500), Record(39, 0x10, power: 0));
        Assert.Equal(500d, Get(sum, SmbiosPowerFactsService.PsuPowerKey).NumericValue!.Value);
    }

    [Fact]
    public void NoRelevantRecordsAndNoTableRetainTheirDistinctExistingStates()
    {
        Assert.All(Collect(Record(0, 4, "OTHER_TYPE")), f => Assert.Equal(FactAvailability.NotApplicable, f.Availability));
        Assert.All(Collect(), f =>
        {
            Assert.Equal(FactAvailability.NotSupported, f.Availability);
            Assert.Null(f.NumericValue);
        });
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Synthetic raw table bytes -> real SMBIOS parser -> public Deep Collect seam; no native access.</summary>
public sealed class SmbiosDeepFormatTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
    private static readonly string[] Keys =
    [
        "sb.type03.count", "sb.type03", "sb.slot.count", "sb.slot.summary",
        "sb.dim.count", "sb.dim.serial.count", "sb.dim.summary",
        "sb.mctl", "sb.oem.count", "sb.oem.list", "sb.psu",
        "sb.m2slot.count", "sb.m2slot.summary",
    ];
    private static readonly string[] SlotKeys =
    [
        "sb.slot.count", "sb.slot.summary", "sb.m2slot.count", "sb.m2slot.summary",
    ];
    private static readonly string[] OemKeys = ["sb.oem.count", "sb.oem.list"];

    private static byte[] Record(byte type, byte[] formatted, params string[] strings)
    {
        Assert.InRange(formatted.Length, 4, 255);
        var data = (byte[])formatted.Clone();
        data[0] = type; data[1] = (byte)data.Length; data[2] = type; data[3] = 1;
        var wire = new List<byte>(data);
        foreach (string value in strings)
        {
            wire.AddRange(Encoding.Latin1.GetBytes(value));
            wire.Add(0);
        }
        if (strings.Length == 0) wire.Add(0);
        wire.Add(0);
        return wire.ToArray();
    }

    private static List<SmbiosStruct> Parse(params byte[][] records)
        => SmbiosParser.Parse(records.SelectMany(r => r).ToArray());

    private static IReadOnlyList<HardwareFact> Collect(params byte[][] records)
    {
        int calls = 0;
        var facts = SmbiosDeepFactsService.Collect(At, () => { calls++; return Parse(records); });
        Assert.Equal(1, calls);
        Assert.Equal(Keys, facts.Select(f => f.Key));
        Assert.All(facts, f => Assert.Equal(At, f.MeasuredAtUtc));
        return facts;
    }

    private static HardwareFact Fact(IReadOnlyList<HardwareFact> facts, string key)
        => facts.Single(f => f.Key == key);

    private static void UnchangedExcept(IReadOnlyList<HardwareFact> expected,
        IReadOnlyList<HardwareFact> actual, params string[] affected)
        => Assert.Equal(expected.Where(f => !affected.Contains(f.Key)), actual.Where(f => !affected.Contains(f.Key)));

    private static void Errors(IReadOnlyList<HardwareFact> facts, string[] affected, string reason)
    {
        foreach (string key in affected)
        {
            var fact = Fact(facts, key);
            Assert.Equal(FactAvailability.ReadError, fact.Availability);
            Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
            Assert.Null(fact.NumericValue);
            Assert.Empty(fact.Value);
            Assert.Equal(key == "sb.oem.list", fact.Sensitive);
            Assert.Contains(reason, fact.UnavailableReason);
            Assert.Contains("不完整", fact.UnavailableReason);
            Assert.DoesNotContain("PRIVATE-", fact.UnavailableReason);
            Assert.DoesNotContain("fixture-valid-", fact.UnavailableReason);
        }
    }

    private static byte[] Slot(int length = 0x0C, byte type = 0x17, string name = "fixture-valid-slot")
    {
        var data = new byte[length];
        if (length > 4) data[4] = 1;
        if (length > 5) data[5] = type;
        if (length > 6) data[6] = 0x0A;
        if (length > 7) data[7] = 4;
        if (length > 8) data[8] = 3;
        return Record(9, data, name);
    }

    private static byte[] Oem(int length, byte count, params string[] strings)
    {
        var data = new byte[length];
        if (length > 4) data[4] = count;
        if (length > 5) data[5] = 0xA5;
        return Record(11, data, strings);
    }

    private static byte[] Mctl(int length = 9, byte type = 2)
    {
        var data = new byte[length];
        data[4] = type;
        if (length >= 0x0B) data[5] = 4;
        return Record(42, data);
    }

    private static byte[] Ipmi()
    {
        var data = new byte[0x10];
        data[4] = 1; data[5] = 0x20; data[6] = 0x20; data[7] = 0xFF;
        data[8] = 0xA3; data[9] = 0x0C;
        return Record(38, data);
    }

    private static byte[][] Background()
    {
        var bios = new byte[0x1A];
        bios[4] = 1; bios[5] = 2; bios[8] = 3;
        var dimm = new byte[0x22];
        dimm[0x0D] = 0x40;
        dimm[0x10] = 1; dimm[0x11] = 2; dimm[0x12] = 0x1A;
        dimm[0x15] = 0x10; dimm[0x16] = 0x0E;
        dimm[0x18] = 4; dimm[0x1A] = 5; dimm[0x1B] = 1;
        dimm[0x20] = 0x80; dimm[0x21] = 0x0C;
        var psu = new byte[0x10];
        psu[5] = 1; psu[6] = 2; psu[0x0C] = 0xEE; psu[0x0D] = 2; psu[0x0E] = 2;
        return
        [
            Record(0, bios, "fixture-bios-vendor", "fixture-bios-version", "01/01/2026"),
            Record(17, dimm, "fixture-dimm-locator", "fixture-dimm-bank", "fixture-dimm-maker", "PRIVATE-DIMM-SERIAL", "fixture-dimm-part"),
            Record(39, psu, "fixture-psu-location", "fixture-psu-name"),
            Mctl(),
        ];
    }

    [Theory]
    [InlineData(4)]
    [InlineData(0x0B)]
    public void ShortType9DoesNotBecomeACompleteZeroInventory(int length)
    {
        byte[] wire = Slot(length, name: "PRIVATE-SHORT-SLOT");
        Assert.Equal(length, Assert.Single(Parse(wire)).Length);
        var background = Background();
        var facts = Collect(background.Append(wire).ToArray());
        Errors(facts, SlotKeys, "0x0C");
        Assert.Equal("個", Fact(facts, "sb.slot.count").Unit);
        Assert.Equal("個", Fact(facts, "sb.m2slot.count").Unit);
        UnchangedExcept(Collect(background), facts, SlotKeys);
    }

    [Theory]
    [InlineData(0x14)]
    [InlineData(0x15)]
    [InlineData(0x16)]
    [InlineData(0x17)]
    [InlineData(0x1F)]
    [InlineData(0x20)]
    [InlineData(0x24)]
    [InlineData(0x25)]
    public void EarliestCompleteType9KeepsAllExistingM2AndU2Codes(int type)
    {
        byte[] wire = Slot(type: (byte)type);
        Assert.Equal(0x0C, Assert.Single(Parse(wire)).Length);
        var facts = Collect(wire);
        foreach (string key in SlotKeys)
        {
            Assert.Equal(FactAvailability.Present, Fact(facts, key).Availability);
            Assert.Equal(FactTrustLevel.Measured, Fact(facts, key).Trust);
            Assert.Null(Fact(facts, key).UnavailableReason);
        }
        Assert.Equal((double?)1, Fact(facts, "sb.slot.count").NumericValue);
        Assert.Equal((double?)1, Fact(facts, "sb.m2slot.count").NumericValue);
        Assert.Contains("fixture-valid-slot", Fact(facts, "sb.slot.summary").Value);
        Assert.Contains("fixture-valid-slot", Fact(facts, "sb.m2slot.summary").Value);
    }

    [Fact]
    public void CompleteNonM2AndUnknownEnumsKeepRealM2Zero()
    {
        var facts = Collect(Slot(type: 0x0A, name: "fixture-valid-pci"), Slot(0x11, 0x7F, "fixture-valid-unknown"));
        Assert.Equal(FactAvailability.Present, Fact(facts, "sb.slot.count").Availability);
        Assert.Equal((double?)2, Fact(facts, "sb.slot.count").NumericValue);
        Assert.Equal(FactAvailability.Present, Fact(facts, "sb.m2slot.count").Availability);
        Assert.Equal("0", Fact(facts, "sb.m2slot.count").Value);
        Assert.Equal((double?)0, Fact(facts, "sb.m2slot.count").NumericValue);
        Assert.Contains("fixture-valid-unknown", Fact(facts, "sb.slot.summary").Value);
        Assert.Contains("缺列不代表沒有", Fact(facts, "sb.m2slot.summary").Value);
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(4, true)]
    [InlineData(0x0B, false)]
    [InlineData(0x0B, true)]
    public void MixedType9RowsCannotTurnTheValidSubsetIntoACompleteCount(int length, bool malformedFirst)
    {
        byte[] good = Slot();
        byte[] bad = Slot(length, name: "PRIVATE-SHORT-SLOT");
        var background = Background();
        var rows = malformedFirst ? new[] { bad, good } : new[] { good, bad };
        var facts = Collect(background.Concat(rows).ToArray());
        Assert.Equal(2, Parse(rows).Count);
        Errors(facts, SlotKeys, "Type 9");
        UnchangedExcept(Collect(background), facts, SlotKeys);
    }

    [Fact]
    public void NoType9OrType11KeepsExistingEmptyInventoryPolicy()
    {
        var facts = Collect(Background());
        foreach (string key in new[] { "sb.slot.count", "sb.m2slot.count", "sb.oem.count" })
        {
            Assert.Equal(FactAvailability.Present, Fact(facts, key).Availability);
            Assert.Equal("0", Fact(facts, key).Value);
            Assert.Equal((double?)0, Fact(facts, key).NumericValue);
        }
        Assert.Contains("SMBIOS 未列任何插槽", Fact(facts, "sb.slot.summary").Value);
        Assert.Equal("（無）", Fact(facts, "sb.oem.list").Value);
        Assert.True(Fact(facts, "sb.oem.list").Sensitive);
    }

    [Theory]
    [InlineData(4, 0, 1)]
    [InlineData(5, 2, 1)]
    [InlineData(5, 1, 2)]
    [InlineData(5, 0, 1)]
    [InlineData(5, 1, 0)]
    [InlineData(6, 2, 1)]
    public void Type11MissingCountOrMismatchIsLocalSensitiveReadError(int length, int count, int actual)
    {
        string[] strings = Enumerable.Range(0, actual).Select(i => $"PRIVATE-OEM-{i}").ToArray();
        byte[] wire = Oem(length, (byte)count, strings);
        var parsed = Assert.Single(Parse(wire));
        Assert.Equal(length, parsed.Length);
        Assert.Equal(actual, parsed.Strings.Length);
        var background = Background();
        var facts = Collect(background.Append(wire).ToArray());
        Errors(facts, OemKeys, "Count");
        Assert.Equal("條", Fact(facts, "sb.oem.count").Unit);
        UnchangedExcept(Collect(background), facts, OemKeys);
    }

    [Theory]
    [InlineData(5, 0)]
    [InlineData(5, 1)]
    [InlineData(5, 2)]
    [InlineData(6, 2)]
    public void Type11ConsistentCountIncludingZeroAndFutureTailStaysPresent(int length, int count)
    {
        string[] strings = Enumerable.Range(0, count).Select(i => $"fixture-oem-{i}").ToArray();
        byte[] wire = Oem(length, (byte)count, strings);
        Assert.Equal(count, Assert.Single(Parse(wire)).Strings.Length);
        var facts = Collect(wire);
        var number = Fact(facts, "sb.oem.count");
        var list = Fact(facts, "sb.oem.list");
        Assert.Equal(FactAvailability.Present, number.Availability);
        Assert.Equal(FactAvailability.Present, list.Availability);
        Assert.Equal(FactTrustLevel.Measured, number.Trust);
        Assert.Equal(FactTrustLevel.Measured, list.Trust);
        Assert.Equal((double?)count, number.NumericValue);
        Assert.Equal(count == 0 ? "（無）" : string.Join(" | ", strings), list.Value);
        Assert.False(number.Sensitive);
        Assert.True(list.Sensitive);
        Assert.Null(list.NumericValue);
        Assert.Null(number.UnavailableReason);
        Assert.Null(list.UnavailableReason);
    }

    [Fact]
    public void MultipleValidType11RowsKeepCompleteOrderedTotal()
    {
        var facts = Collect(Oem(5, 2, "OEM-A", "OEM-B"), Oem(5, 1, "OEM-C"));
        Assert.Equal(FactAvailability.Present, Fact(facts, "sb.oem.count").Availability);
        Assert.Equal((double?)3, Fact(facts, "sb.oem.count").NumericValue);
        Assert.Equal("OEM-A | OEM-B | OEM-C", Fact(facts, "sb.oem.list").Value);
        Assert.True(Fact(facts, "sb.oem.list").Sensitive);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MixedType11RowsNeverPublishTheValidSubsetAsComplete(bool malformedFirst)
    {
        byte[] good = Oem(5, 2, "fixture-valid-oem-a", "fixture-valid-oem-b");
        byte[] bad = Oem(5, 2, "PRIVATE-OEM-TRUNCATED");
        var background = Background();
        var rows = malformedFirst ? new[] { bad, good } : new[] { good, bad };
        Assert.Equal(2, Parse(rows).Count);
        var facts = Collect(background.Concat(rows).ToArray());
        Errors(facts, OemKeys, "Count");
        UnchangedExcept(Collect(background), facts, OemKeys);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoType42DoesNotAssertNoBmcWithOrWithoutType38(bool type38Only)
    {
        byte[] wire = type38Only ? Ipmi() : Record(126, new byte[4]);
        Assert.Equal(type38Only ? (byte)38 : (byte)126, Assert.Single(Parse(wire)).Type);
        var fact = Fact(Collect(wire), "sb.mctl");
        Assert.Equal(FactAvailability.Unknown, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Equal("未提供可用 Type 42，無法確認管理控制器主機介面", fact.Value);
        Assert.False(fact.Sensitive);
        Assert.Equal("SMBIOS Type 42", fact.Source);
        Assert.Contains("未提供可用 Type 42", fact.UnavailableReason);
        Assert.Contains("不代表沒有 BMC", fact.UnavailableReason);
        Assert.DoesNotContain("（無 BMC", fact.UnavailableReason);

        // Validate the final snapshot projection: Unknown requires a nonempty status Value.
        var snapshot = HardwareSnapshotService.Create("fixture-deep", [fact], includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        var saved = Assert.Single(snapshot.Facts);
        Assert.Equal(fact.Key, saved.Key);
        Assert.Equal(FactAvailability.Unknown, saved.Availability);
        Assert.Equal(fact.Value, saved.Value);
        Assert.Equal(fact.UnavailableReason, saved.UnavailableReason);
        Assert.Null(saved.NumericValue);
        using var json = System.Text.Json.JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        var persisted = Assert.Single(json.RootElement.GetProperty("facts").EnumerateArray());
        Assert.Equal("Unknown", persisted.GetProperty("availability").GetString());
        Assert.Equal(fact.Value, persisted.GetProperty("value").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, persisted.GetProperty("numericValue").ValueKind);
    }

    [Theory]
    [InlineData(9, 0x02, "KCS")]
    [InlineData(9, 0x40, "Network")]
    [InlineData(9, 0xF0, "OEM")]
    [InlineData(0x0B, 0x40, "Network")]
    public void ExistingType42PrefixesKeepTheirInterfaceLabels(int length, int type, string label)
    {
        var fact = Fact(Collect(Mctl(length, (byte)type)), "sb.mctl");
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Measured, fact.Trust);
        Assert.Equal((double?)1, fact.NumericValue);
        Assert.Contains(label, fact.Value);
        Assert.Null(fact.UnavailableReason);
    }

    [Fact]
    public void Type42AbsenceOnlyChangesItsOwnFact()
    {
        var background = Background();
        var absent = Collect(background.Where(r => r[0] != 42).ToArray());
        UnchangedExcept(Collect(background), absent, "sb.mctl");
        Assert.Equal(FactAvailability.Unknown, Fact(absent, "sb.mctl").Availability);
    }

    [Fact]
    public void EmptyAndFailedProbesKeepExistingGlobalAvailability()
    {
        Assert.All(Collect(), f =>
        {
            Assert.Equal(FactAvailability.NotSupported, f.Availability);
            Assert.Equal(FactTrustLevel.Unknown, f.Trust);
            Assert.Null(f.NumericValue);
        });
        int calls = 0;
        var failed = SmbiosDeepFactsService.Collect(At, () => { calls++; throw new InvalidOperationException("fixture-failure"); });
        Assert.Equal(1, calls);
        Assert.Equal(Keys, failed.Select(f => f.Key));
        Assert.All(failed, f =>
        {
            Assert.Equal(FactAvailability.ReadError, f.Availability);
            Assert.Equal(FactTrustLevel.Unknown, f.Trust);
            Assert.Null(f.NumericValue);
            Assert.Contains("fixture-failure", f.UnavailableReason);
        });
    }
}

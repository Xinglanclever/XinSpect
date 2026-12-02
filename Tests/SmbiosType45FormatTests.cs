using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;
using XinSpect;

namespace XinSpect.Tests;

/// <summary>
/// Managed raw-table -> SmbiosParser.Parse -> Type45 Collect regressions.
/// DMTF DSP0134 3.8.0 section 7.46 Table 133: UINT64_MAX is unknown;
/// the formatted area must contain all advertised WORD handles; future tail is allowed.
/// No default probe, WMI, native firmware call, or hardware access is used here.
/// </summary>
public class SmbiosType45FormatTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);

    // Allocate the exact advertised formatted length. Never enlarge it to fit n.
    // Strings follow that area and must not be borrowed to complete a missing handle.
    private static byte[] Wire(int length = 0x18, byte n = 0, ulong imageSize = 0x200000,
        string version = "FW-1", ushort handle = 0x4500)
    {
        if (length < 4 || length > byte.MaxValue) throw new ArgumentOutOfRangeException(nameof(length));
        var formatted = new byte[length];
        formatted[0] = 45;
        formatted[1] = (byte)length;
        formatted[2] = (byte)handle;
        formatted[3] = (byte)(handle >> 8);
        if (length >= 0x18)
        {
            formatted[0x04] = 1;
            formatted[0x05] = 2;
            formatted[0x06] = 0x01;
            formatted[0x07] = 3;
            formatted[0x08] = 0x01;
            formatted[0x09] = 4;
            formatted[0x0A] = 5;
            formatted[0x0B] = 6;
            for (int i = 0; i < 8; i++) formatted[0x0C + i] = (byte)(imageSize >> (8 * i));
            formatted[0x14] = 0x03;
            formatted[0x16] = 0x06;
            formatted[0x17] = n;
            for (int i = 0; i < n && 0x18 + 2 * i + 1 < length; i++)
            {
                ushort associated = (ushort)(0x1000 + i);
                formatted[0x18 + 2 * i] = (byte)associated;
                formatted[0x19 + 2 * i] = (byte)(associated >> 8);
            }
        }
        var wire = new List<byte>(formatted);
        foreach (string value in new[] { "Firmware A", version, "ID-1", "2026-01-01", "ACME", "FW-0" })
        {
            wire.AddRange(Encoding.Latin1.GetBytes(value));
            wire.Add(0);
        }
        wire.Add(0);
        return wire.ToArray();
    }

    private static SmbiosType45FactsService.SmbiosTable Table(byte[] wire, byte major = 3, byte minor = 8)
        => new(SmbiosParser.Parse(wire), major, minor);

    private static PeripheralFirmwareFactsService.PeripheralInventory Inventory(string[] versions, int? nics = 0)
        => new(versions.Select((v, i) => new PeripheralFirmwareFactsService.DeviceFirmware("SSD", "Disk " + i, v)).ToArray(), nics);

    private static IReadOnlyList<HardwareFact> Collect(byte[] wire,
        SmbiosType45FactsService.InventoryProbe inventory)
        => SmbiosType45FactsService.Collect(At, () => Table(wire), inventory);

    private static HardwareFact Item(IReadOnlyList<HardwareFact> facts, int i = 0)
        => facts.Single(f => f.Key == "sb.type45.item." + i);

    private static HardwareFact Cross(IReadOnlyList<HardwareFact> facts)
        => facts.Single(f => f.Key == SmbiosType45FactsService.CrossKey);

    [Theory]
    [InlineData(0UL, "映像大小 0 bytes")]
    [InlineData(1UL, "映像大小 1 bytes")]
    [InlineData(0x0000000100000000UL, "映像大小 4,294,967,296 bytes")]
    [InlineData(0x1122334455667788UL, "映像大小 1,234,605,616,436,508,552 bytes")]
    [InlineData(0xFFFFFFFFFFFFFFFEUL, "映像大小 18,446,744,073,709,551,614 bytes")]
    public void KnownImageSizesIncludingZeroSurviveParserAndCollect(ulong size, string expected)
    {
        byte[] wire = Wire(imageSize: size);
        var decoded = SmbiosType45FactsService.Decode(Assert.Single(SmbiosParser.Parse(wire)));
        Assert.False(decoded.Unusable);
        Assert.Equal((ulong?)size, decoded.ImageSizeBytes);
        var item = Item(Collect(wire, () => Inventory([])));
        Assert.Equal(FactAvailability.Present, item.Availability);
        Assert.Equal(FactTrustLevel.Reported, item.Trust);
        Assert.Null(item.NumericValue);
        Assert.Null(item.UnavailableReason);
        Assert.Contains(expected, item.Value);
        Assert.DoesNotContain("映像大小未回報", item.Value);
    }

    [Fact]
    public void UnknownImageSizeDoesNotHideOtherFieldsOrVersionMatch()
    {
        byte[] wire = Wire(0x1A, 1, ulong.MaxValue);
        var decoded = SmbiosType45FactsService.Decode(Assert.Single(SmbiosParser.Parse(wire)));
        Assert.False(decoded.Unusable);
        Assert.Null(decoded.ImageSizeBytes);
        Assert.Equal("Firmware A", decoded.ComponentName);
        Assert.Equal("FW-1", decoded.FirmwareVersion);
        Assert.Equal((byte?)1, decoded.VersionFormatRaw);
        Assert.Equal("ID-1", decoded.FirmwareId);
        Assert.Equal("2026-01-01", decoded.ReleaseDate);
        Assert.Equal("ACME", decoded.Manufacturer);
        Assert.Equal("FW-0", decoded.LowestSupportedVersion);
        Assert.Equal((SmbiosType45FactsService.FwCharacteristics)3, decoded.Characteristics);
        Assert.Equal((byte)6, decoded.StateRaw);
        Assert.Equal(new ushort[] { 0x1000 }, decoded.AssociatedHandles);
        var facts = Collect(wire, () => Inventory(["FW-1"]));
        var item = Item(facts);
        Assert.Equal(FactAvailability.Present, item.Availability);
        Assert.Null(item.NumericValue);
        Assert.Contains("映像大小未回報", item.Value);
        Assert.DoesNotContain("18,446,744,073,709,551,615", item.Value);
        Assert.Contains("Updatable 是、Write-Protect 是", item.Value);
        Assert.Contains("狀態 待機離線", item.Value);
        Assert.Equal(1, Cross(facts).NumericValue);
        Assert.Equal(FactAvailability.Present, Cross(facts).Availability);
    }

    [Theory]
    [InlineData(0x18, 1)]
    [InlineData(0x1A, 2)]
    [InlineData(0x19, 1)]
    [InlineData(0x1B, 2)]
    [InlineData(0x18, 255)]
    [InlineData(0xFF, 116)]
    [InlineData(0xFF, 255)]
    public void AdvertisedAssociationArrayMustFitFormattedBytes(int length, int count)
    {
        byte[] wire = Wire(length, (byte)count);
        var raw = Assert.Single(SmbiosParser.Parse(wire));
        Assert.Equal(length, raw.Length);
        Assert.Equal((byte)count, raw.ByteAt(0x17));
        var decoded = SmbiosType45FactsService.Decode(raw);
        Assert.True(decoded.Unusable);
        Assert.Equal(length, decoded.RawLength);
        Assert.Empty(decoded.AssociatedHandles);
        var facts = Collect(wire, () => Inventory([]));
        var item = Item(facts);
        Assert.Equal(FactAvailability.ReadError, item.Availability);
        Assert.Equal(FactTrustLevel.Unknown, item.Trust);
        Assert.Null(item.NumericValue);
        Assert.Contains("宣告關聯組件", item.UnavailableReason);
        Assert.Contains("如實拒解", item.UnavailableReason);
        var existence = facts.Single(f => f.Key == SmbiosType45FactsService.ExistenceKey);
        Assert.Equal(FactAvailability.Present, existence.Availability);
        Assert.Equal(1, existence.NumericValue);
    }

    [Theory]
    [InlineData(0x18, 0)]
    [InlineData(0x19, 0)]
    [InlineData(0x1A, 1)]
    [InlineData(0x1B, 1)]
    [InlineData(0x1C, 2)]
    [InlineData(0xFE, 115)]
    [InlineData(0xFF, 115)]
    public void ExactArraysAndFutureTailRemainUsable(int length, int count)
    {
        byte[] wire = Wire(length, (byte)count);
        var decoded = SmbiosType45FactsService.Decode(Assert.Single(SmbiosParser.Parse(wire)));
        Assert.False(decoded.Unusable);
        Assert.Equal(count, decoded.AssociatedHandles.Count);
        Assert.Equal(Enumerable.Range(0, count).Select(i => (ushort)(0x1000 + i)), decoded.AssociatedHandles);
        var item = Item(Collect(wire, () => Inventory([])));
        Assert.Equal(FactAvailability.Present, item.Availability);
        Assert.Null(item.UnavailableReason);
        if (count > 0) Assert.Contains($"關聯組件 {count} 個", item.Value);
        else Assert.DoesNotContain("關聯組件", item.Value);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(0x17)]
    public void ShortFixedAreaStillProducesAnUnavailableItem(int length)
    {
        byte[] wire = Wire(length);
        Assert.True(SmbiosType45FactsService.Decode(Assert.Single(SmbiosParser.Parse(wire))).Unusable);
        var facts = Collect(wire, () => Inventory([]));
        Assert.Equal(FactAvailability.ReadError, Item(facts).Availability);
        Assert.Contains("如實拒解", Item(facts).UnavailableReason);
        Assert.Equal(FactAvailability.Present, facts[0].Availability);
    }

    [Fact]
    public void MalformedArrayKeepsExistenceAndValidSiblingItems()
    {
        byte[] wire = Wire(imageSize: 0, version: "FW-A", handle: 0x4500)
            .Concat(Wire(0x1A, 2, version: "FW-B", handle: 0x4501))
            .Concat(Wire(0x1C, 2, version: "FW-C", handle: 0x4502)).ToArray();
        var table = Table(wire);
        Assert.Equal(3, table.Structs.Count);
        var facts = SmbiosType45FactsService.Collect(At, () => table, () => Inventory(["FW-A", "FW-C"]));
        Assert.Equal(5, facts.Count);
        Assert.Equal(3, facts[0].NumericValue);
        Assert.Equal(FactAvailability.Present, Item(facts, 0).Availability);
        Assert.Contains("映像大小 0 bytes", Item(facts, 0).Value);
        Assert.Equal(FactAvailability.ReadError, Item(facts, 1).Availability);
        Assert.Equal(FactAvailability.Present, Item(facts, 2).Availability);
        Assert.Contains("關聯組件 2 個（0x1000、0x1001）", Item(facts, 2).Value);
        Assert.Equal(2, Cross(facts).NumericValue);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOrFaultedInventoryCannotPublishSuccessfulZero(bool throws)
    {
        int calls = 0;
        var facts = Collect(Wire(), () =>
        {
            calls++;
            if (throws) throw new IOException("synthetic disk enumeration failure");
            return null;
        });
        Assert.Equal(1, calls);
        Assert.Equal(3, facts.Count);
        var cross = Cross(facts);
        Assert.Equal(FactAvailability.ReadError, cross.Availability);
        Assert.Equal(FactTrustLevel.Unknown, cross.Trust);
        Assert.Null(cross.NumericValue);
        Assert.Contains("對照面缺一半", cross.Value);
        Assert.Contains("交集無從計起", cross.Value);
        Assert.False(string.IsNullOrWhiteSpace(cross.UnavailableReason));
        Assert.DoesNotContain("原本帶了數字", cross.UnavailableReason);
        Assert.DoesNotContain("者 0 筆", cross.Value);
        Assert.DoesNotContain("Type 45 端無對應", cross.Value);
        Assert.DoesNotContain("周邊端未出現在", cross.Value);
        Assert.Equal("筆", cross.Unit);
        Assert.Equal(At, cross.MeasuredAtUtc);
        Assert.Equal(FactAvailability.Present, facts[0].Availability);
        Assert.Equal(1, facts[0].NumericValue);
        Assert.Equal(FactAvailability.Present, Item(facts).Availability);
        Assert.Contains("版本 FW-1", Item(facts).Value);
    }

    [Fact]
    public void CompletedEmptyDiskInventoryIsAKnownZero()
    {
        var cross = Cross(Collect(Wire(), () => Inventory([])));
        Assert.Equal(FactAvailability.Present, cross.Availability);
        Assert.Equal(FactTrustLevel.Derived, cross.Trust);
        Assert.Equal(0, cross.NumericValue);
        Assert.Null(cross.UnavailableReason);
        Assert.Contains("硬碟 0 顆", cross.Value);
        Assert.Contains("Type 45 端無對應 1 筆、周邊端未出現在 Type 45 0 筆", cross.Value);
    }

    [Fact]
    public void MissingNicCountDoesNotInvalidateSuccessfulDiskInventory()
    {
        var facts = Collect(Wire(), () => Inventory(["FW-1"], nics: null));
        var cross = Cross(facts);
        Assert.Equal(FactAvailability.Present, cross.Availability);
        Assert.Equal(FactTrustLevel.Derived, cross.Trust);
        Assert.Equal(1, cross.NumericValue);
        Assert.Null(cross.UnavailableReason);
        Assert.Equal(FactAvailability.Present, Item(facts).Availability);
    }

    [Fact]
    public void CompletedCrossStillUsesOrdinalEqualityAndPreservesPublicFields()
    {
        var cross = Cross(Collect(Wire(), () => Inventory(["fw-1", "FW-2", ""])));
        Assert.Equal(FactAvailability.Present, cross.Availability);
        Assert.Equal(0, cross.NumericValue);
        Assert.Equal(FactTrustLevel.Derived, cross.Trust);
        Assert.Equal("SMBIOS", cross.Category);
        Assert.Equal("Type 45 × 周邊韌體版本對照", cross.Name);
        Assert.Equal("筆", cross.Unit);
        Assert.Contains("GetSystemFirmwareTable('RSMB')", cross.Source);
        Assert.Equal(At, cross.MeasuredAtUtc);
        Assert.False(cross.Sensitive);
        Assert.Contains("Type 45 端無對應 1 筆、周邊端未出現在 Type 45 2 筆", cross.Value);
        Assert.Contains("Ordinal，不做模糊比對", cross.Value);
        Assert.Contains("不陳述「同一個組件」", cross.Value);
        Assert.Null(cross.UnavailableReason);
    }

    [Theory]
    [InlineData(2, 8)]
    [InlineData(3, 0)]
    [InlineData(3, 4)]
    public void ExistingVersionGateDoesNotCallPeripheralInventory(int major, int minor)
    {
        int calls = 0;
        var facts = SmbiosType45FactsService.Collect(At, () => Table(Wire(), (byte)major, (byte)minor), () =>
        {
            calls++;
            return Inventory([]);
        });
        Assert.Equal(0, calls);
        Assert.Equal(2, facts.Count);
        Assert.All(facts, f => Assert.Equal(FactAvailability.NotApplicable, f.Availability));
    }

    [Fact]
    public void AbsentType45DoesNotCallPeripheralInventory()
    {
        int calls = 0;
        var facts = Collect(new byte[] { 127, 4, 0, 0, 0, 0 }, () =>
        {
            calls++;
            return Inventory([]);
        });
        Assert.Equal(0, calls);
        Assert.Equal(2, facts.Count);
        Assert.All(facts, f => Assert.Equal(FactAvailability.NotApplicable, f.Availability));
    }
}

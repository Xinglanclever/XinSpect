using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Xunit;
using XinSpect;

namespace XinSpect.Tests;

/// <summary>Raw SMBIOS records through the real parser and public Collect probe seams; no native access.</summary>
public class SmbiosIdentityTpmFormatTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
    private static readonly string[] IdentityKeys =
    [
        "sb.type0", "sb.type1", "sb.type1.uuid", "sb.type2", "sb.type3", "sb.boot", "sb.boot.status",
    ];
    private static readonly string[] TpmKeys =
    [
        "sb.tpmdev", "sb.tpmdev.vendor", "sb.tpmdev.spec", "sb.tpmdev.state",
    ];

    private static byte[] Record(byte type, byte[] formatted, params string[] strings)
    {
        Assert.InRange(formatted.Length, 4, 255);
        var data = (byte[])formatted.Clone();
        data[0] = type;
        data[1] = (byte)data.Length;
        data[2] = type;
        data[3] = 1;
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

    private static IReadOnlyList<HardwareFact> Identity(params byte[][] records)
    {
        int calls = 0;
        var facts = SmbiosIdentityFactsService.Collect(At, () => { calls++; return Parse(records); });
        Assert.Equal(1, calls);
        Assert.Equal(IdentityKeys, facts.Select(f => f.Key));
        Assert.All(facts, f => Assert.Equal(At, f.MeasuredAtUtc));
        return facts;
    }

    private static IReadOnlyList<HardwareFact> Tpm(params byte[][] records)
    {
        int calls = 0;
        var facts = SmbiosTpmFactsService.Collect(At, () => { calls++; return Parse(records); });
        Assert.Equal(1, calls);
        Assert.Equal(TpmKeys, facts.Select(f => f.Key));
        Assert.All(facts, f => Assert.Equal(At, f.MeasuredAtUtc));
        return facts;
    }

    private static byte[] TpmRecord(int length, string vendor = "INTC", byte major = 2, byte minor = 0,
        ulong characteristics = 0x38)
    {
        var data = new byte[length];
        byte[] complete = new byte[0x1F];
        Encoding.ASCII.GetBytes(vendor).CopyTo(complete, 4);
        complete[8] = major;
        complete[9] = minor;
        new byte[] { 0x44, 0x33, 0x22, 0x11 }.CopyTo(complete, 0x0A);
        if (major != 1) new byte[] { 0x88, 0x77, 0x66, 0x55 }.CopyTo(complete, 0x0E);
        complete[0x12] = 1;
        BitConverter.GetBytes(characteristics).CopyTo(complete, 0x13);
        new byte[] { 0xEF, 0xBE, 0xAD, 0xDE }.CopyTo(complete, 0x1B);
        Array.Copy(complete, data, Math.Min(complete.Length, length));
        if (length > complete.Length) Array.Fill(data, (byte)0xA5, complete.Length, length - complete.Length);
        return Record(43, data, "fixture-tpm-description");
    }

    private static byte[] ChassisRecord(int length, byte versionIndex = 2, byte serialIndex = 3,
        string version = "fixture-chassis-version", string serial = "fixture-chassis-serial")
    {
        var data = new byte[length];
        if (length > 4) data[4] = 1;
        if (length > 5) data[5] = 0x83;
        if (length > 6) data[6] = versionIndex;
        if (length > 7) data[7] = serialIndex;
        if (length > 8) data[8] = 4;
        return Record(3, data, "fixture-chassis-vendor", version, serial, "fixture-asset-ignored");
    }

    private static byte[][] IdentityBackground()
    {
        var bios = new byte[0x1A];
        bios[4] = 1; bios[5] = 2; bios[8] = 3; bios[9] = 15;
        var system = new byte[0x1B];
        system[4] = 1; system[5] = 2; system[6] = 3; system[7] = 4;
        for (int i = 0; i < 16; i++) system[8 + i] = (byte)(i + 1);
        var board = new byte[0x08];
        board[4] = 1; board[5] = 2; board[6] = 3; board[7] = 4;
        var boot = new byte[0x0B];
        boot[6] = 0xAA;
        boot[0x0A] = 0;
        return
        [
            Record(0, bios, "fixture-bios-vendor", "fixture-bios-version", "01/01/2026"),
            Record(1, system, "fixture-system-vendor", "fixture-system-product", "fixture-system-version", "fixture-system-serial"),
            Record(2, board, "fixture-board-vendor", "fixture-board-product", "fixture-board-version", "fixture-board-serial"),
            Record(32, boot),
        ];
    }

    [Theory]
    [InlineData(4)]
    [InlineData(0x10)]
    [InlineData(0x1A)]
    [InlineData(0x1B)]
    [InlineData(0x1C)]
    [InlineData(0x1D)]
    [InlineData(0x1E)]
    public void Type43MandatoryTailTruncationIsReadErrorForAllFourKeys(int length)
    {
        byte[] wire = TpmRecord(length);
        Assert.Equal(length, Assert.Single(Parse(wire)).Length);
        Assert.All(Tpm(wire), f =>
        {
            Assert.Equal(FactAvailability.ReadError, f.Availability);
            Assert.Equal(FactTrustLevel.Unknown, f.Trust);
            Assert.False(f.Sensitive);
            Assert.Null(f.NumericValue);
            Assert.Empty(f.Value);
            Assert.Contains($"Type 43 長度 {length} bytes", f.UnavailableReason);
            Assert.Contains("0x1F", f.UnavailableReason);
            Assert.DoesNotContain("fixture-tpm-description", f.UnavailableReason);
        });
    }

    [Theory]
    [InlineData(0x1F, "INTC", 2, 0, "INTC")]
    [InlineData(0x23, "AMD ", 1, 2, "AMD")]
    public void Type43CompleteFixedAreaAndFutureTailPreserveReportedFields(
        int length, string vendor, int major, int minor, string expectedVendor)
    {
        byte[] wire = TpmRecord(length, vendor, (byte)major, (byte)minor);
        Assert.Equal(length, Assert.Single(Parse(wire)).Length);
        var facts = Tpm(wire);
        Assert.All(facts, f =>
        {
            Assert.Equal(FactAvailability.Present, f.Availability);
            Assert.Equal(FactTrustLevel.Reported, f.Trust);
            Assert.False(f.Sensitive);
            Assert.Null(f.UnavailableReason);
        });
        Assert.Equal(expectedVendor, facts[1].Value);
        Assert.Equal($"{major}.{minor}", facts[2].Value);
        Assert.Equal((double?)major, facts[2].NumericValue);
        Assert.Contains("0x11223344", facts[0].Value);
        Assert.Contains(major == 1 ? "0x00000000" : "0x55667788", facts[0].Value);
        Assert.Contains("fixture-tpm-description", facts[0].Value);
        Assert.Contains("是韌體宣告，不是 TPM 的回應", facts[0].Value);
        Assert.Contains("韌體更新配置", facts[3].Value);
        Assert.Contains("平台軟體配置", facts[3].Value);
        Assert.Contains("OEM 專有機制配置", facts[3].Value);
        Assert.Null(facts[0].NumericValue);
        Assert.Null(facts[1].NumericValue);
        Assert.Null(facts[3].NumericValue);
        Assert.DoesNotContain("DEADBEEF", facts[0].Value);
    }

    [Fact]
    public void Type43UnknownVersionAndUnsupportedCharacteristicsKeepExistingPolicy()
    {
        var facts = Tpm(TpmRecord(0x1F, major: 3, minor: 1, characteristics: 0x800000000000003CUL));
        Assert.Equal(FactAvailability.Present, facts[0].Availability);
        Assert.Equal(FactAvailability.Unknown, facts[2].Availability);
        Assert.Equal("3.1", facts[2].Value);
        Assert.Null(facts[2].NumericValue);
        Assert.Equal(FactTrustLevel.Reported, facts[2].Trust);
        Assert.Equal(FactAvailability.Present, facts[3].Availability);
        Assert.Contains("TPM 裝置特性未提供", facts[3].Value);
        Assert.Contains("800000000000003C", facts[3].Value);
        Assert.DoesNotContain("韌體更新配置", facts[3].Value);
    }

    [Fact]
    public void Type43AbsentAndEmptyTableRemainDistinct()
    {
        var absent = Tpm(Record(126, new byte[4]));
        Assert.All(absent, f =>
        {
            Assert.Equal(FactAvailability.NotApplicable, f.Availability);
            Assert.Equal(FactTrustLevel.Unknown, f.Trust);
            Assert.Null(f.NumericValue);
            Assert.Contains("不代表沒有 TPM", f.UnavailableReason);
        });
        Assert.All(Tpm(), f => Assert.Equal(FactAvailability.NotSupported, f.Availability));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void Type3BelowLegacyMinimumIsLocalReadError(int length)
    {
        byte[] wire = ChassisRecord(length);
        Assert.Equal(length, Assert.Single(Parse(wire)).Length);
        var background = IdentityBackground();
        var expected = Identity(background).Where(f => f.Key != "sb.type3");
        var actual = Identity(background.Append(wire).ToArray());
        Assert.Equal(expected, actual.Where(f => f.Key != "sb.type3"));
        var chassis = actual.Single(f => f.Key == "sb.type3");
        Assert.Equal(FactAvailability.ReadError, chassis.Availability);
        Assert.Equal(FactTrustLevel.Unknown, chassis.Trust);
        Assert.True(chassis.Sensitive);
        Assert.Null(chassis.NumericValue);
        Assert.Empty(chassis.Value);
        Assert.Contains($"Type 3 長度 {length} bytes", chassis.UnavailableReason);
        Assert.Contains("0x09", chassis.UnavailableReason);
        Assert.DoesNotContain("fixture-chassis", chassis.UnavailableReason);
    }

    [Theory]
    [InlineData(0x09)]
    [InlineData(0x0D)]
    [InlineData(0x16)]
    public void Type3LegacyAndModernRecordsRetainVersionSerialAndLockMask(int length)
    {
        byte[] wire = ChassisRecord(length);
        Assert.Equal(length, Assert.Single(Parse(wire)).Length);
        var chassis = Identity(wire).Single(f => f.Key == "sb.type3");
        Assert.Equal(FactAvailability.Present, chassis.Availability);
        Assert.Equal(FactTrustLevel.Measured, chassis.Trust);
        Assert.True(chassis.Sensitive);
        Assert.Null(chassis.NumericValue);
        Assert.Null(chassis.UnavailableReason);
        Assert.Contains("廠商 fixture-chassis-vendor", chassis.Value);
        Assert.Contains("版本 fixture-chassis-version", chassis.Value);
        Assert.Contains("序號 fixture-chassis-serial", chassis.Value);
        Assert.Contains("型別 桌上型（Desktop）", chassis.Value);
        Assert.Contains("機箱鎖存在", chassis.Value);
        Assert.Contains("不是「現在鎖著」", chassis.Value);
        Assert.DoesNotContain("131", chassis.Value);
        Assert.DoesNotContain("fixture-asset-ignored", chassis.Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void Type3MissingAndOutOfRangeStringIndicesDoNotInventValues(int index)
    {
        var chassis = Identity(ChassisRecord(0x09, (byte)index, (byte)index))
            .Single(f => f.Key == "sb.type3");
        Assert.Equal(FactAvailability.Present, chassis.Availability);
        Assert.DoesNotContain("版本 ", chassis.Value);
        Assert.DoesNotContain("序號 ", chassis.Value);
        Assert.DoesNotContain("fixture-chassis-version", chassis.Value);
        Assert.DoesNotContain("fixture-chassis-serial", chassis.Value);
    }

    [Fact]
    public void Type3PlaceholderFilteringStillAppliesAtLegacyMinimum()
    {
        var chassis = Identity(ChassisRecord(0x09, version: "To Be Filled By O.E.M.", serial: "Default string"))
            .Single(f => f.Key == "sb.type3");
        Assert.Equal(FactAvailability.Present, chassis.Availability);
        Assert.DoesNotContain("版本 ", chassis.Value);
        Assert.DoesNotContain("序號 ", chassis.Value);
        Assert.DoesNotContain("To Be Filled", chassis.Value);
        Assert.DoesNotContain("Default string", chassis.Value);
    }

    [Fact]
    public void Type3AbsentRemainsNotApplicableAndEmptyTableRemainsNotSupported()
    {
        var absent = Identity(IdentityBackground()).Single(f => f.Key == "sb.type3");
        Assert.Equal(FactAvailability.NotApplicable, absent.Availability);
        Assert.Equal(FactTrustLevel.Unknown, absent.Trust);
        Assert.False(absent.Sensitive);
        Assert.Null(absent.NumericValue);
        Assert.Contains("SMBIOS 未提供 Type 3", absent.UnavailableReason);
        Assert.All(Identity(), f => Assert.Equal(FactAvailability.NotSupported, f.Availability));
    }

    [Fact]
    public void MalformedOtherTypeDoesNotChangeSiblingServiceOutputs()
    {
        var background = IdentityBackground();
        Assert.Equal(Identity(background), Identity(background.Append(TpmRecord(0x1B)).ToArray()));
        byte[] validTpm = TpmRecord(0x1F);
        Assert.Equal(Tpm(validTpm), Tpm(validTpm, ChassisRecord(8)));
    }
}

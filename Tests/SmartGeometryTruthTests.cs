using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Pinned ATA byte definitions through typed/row decoders, collector and real disk rules; no I/O.</summary>
public sealed class SmartGeometryTruthTests
{
    private static readonly DateTime At = new(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc);
    private static readonly string[] RowNames = ["型號（Model）", "序號（Serial）", "韌體（Firmware）", "裝置類型",
        "最大 LBA（48-bit）", "邏輯磁區大小", "實體磁區大小", "支援 TRIM", "支援 DevSleep",
        "媒體旋轉率（Word 217）", "安全狀態（Word 128）", "ATA 版本（Word 80）"];

    private static void Word(byte[] d, int word, ushort value)
    {
        d[word * 2] = (byte)value;
        d[word * 2 + 1] = (byte)(value >> 8);
    }

    private static void U64(byte[] d, int offset, ulong value)
    {
        for (int i = 0; i < 8; i++) d[offset + i] = (byte)(value >> (8 * i));
    }

    private static byte[] Identify(ulong lba = 1_000_000_000, ushort sectorWord = 0x4000, uint logicalWords = 0)
    {
        var d = new byte[512];
        d[55] = (byte)'D'; d[54] = (byte)'X'; // ATA word-swapped model "DX"; enough for typed decoder identity.
        d[21] = (byte)'S'; d[20] = (byte)'N';
        Word(d, 80, 0x0100); Word(d, 83, 0x4400); Word(d, 217, 1);
        Word(d, 106, sectorWord);
        Word(d, 117, (ushort)logicalWords); Word(d, 118, (ushort)(logicalWords >> 16));
        U64(d, 200, lba);
        return d;
    }

    private static VerifyFinding Capacity(IEnumerable<VerifyFact> facts)
        => VerifyEngine.Run(new VerifyFacts(facts), VerifyScope.Disk).Single(f => f.Id == "R-SSD-05");

    private static VerifyFact Num(FactId id, double? number) => new(id, FactCatalog.Name(id), "fixture",
        number, "", FactSource.AtaIdentify, "managed fixture", true, FactTrust.FirmwareReported, At);

    [Theory]
    [InlineData(2_147_483_647UL, 2_147_483_647UL)]
    [InlineData(2_147_483_648UL, 2_147_483_648UL)]
    [InlineData(3_000_000_000UL, 3_000_000_000UL)]
    [InlineData(0x0000_0001_8000_0000UL, 0x0000_0001_8000_0000UL)]
    [InlineData(0xDEAD_0001_8000_0000UL, 0x0000_0001_8000_0000UL)]
    [InlineData(0x0000_FFFF_FFFF_FFFFUL, 0x0000_FFFF_FFFF_FFFFUL)]
    public void UnsignedLbaRows_AgreeWithTyped48BitCountAcrossSignedDwordBoundary(ulong raw, ulong expected)
    {
        var data = Identify(raw);
        var info = AtaIdentify.Decode(data)!;
        var rows = StorageSmartService.DecodeAtaIdentify(data);
        Assert.Equal(expected, info.TotalLba);
        Assert.Equal(RowNames, rows.Select(r => r.Name));
        Assert.StartsWith($"{expected:N0} 磁區（≈", rows[4].ValueText);
        Assert.Contains($"≈{expected * 512d / 1e12:0.00} TB", rows[4].ValueText);
        Assert.Equal("DX", rows[0].ValueText);
        Assert.Equal("SN", StorageSmartService.SerialFromRows(rows));
        Assert.All(rows, r => { Assert.Equal((byte)0, r.Id); Assert.Null(r.RawValue); });
        var facts = VerifyFactsCollector.Ata(info, null, null, At).ToArray();
        Assert.Equal((double)expected, Assert.Single(facts, f => f.Id == FactId.AtaTotalLba).Numeric);
    }

    [Theory]
    [InlineData(0x5000, 2048u, 4096L, 4096L, "4 KiB", "4 KiB")]
    [InlineData(0x5000, 4096u, 8192L, 8192L, "8 KiB", "8 KiB")]
    [InlineData(0x6004, 0u, 512L, 8192L, "512 B", "8 KiB")]
    [InlineData(0x7003, 2048u, 4096L, 32768L, "4 KiB", "32 KiB")]
    [InlineData(0x1000, 2048u, 512L, 512L, "512 B", "512 B")]
    [InlineData(0xFFFF, 2048u, 512L, 512L, "512 B", "512 B")]
    [InlineData(0x4000, 2048u, 512L, 512L, "512 B", "512 B")]
    [InlineData(0x5000, 256u, 512L, 512L, "512 B", "512 B")]
    [InlineData(0x5000, 257u, 514L, 514L, "514 B", "514 B")]
    public void SharedGeometry_PreservesActualLogicalBytesPhysicalExponentAndEstablishedFallback(
        int word106, uint words, long logical, long physical, string logicalText, string physicalText)
    {
        var data = Identify(sectorWord: (ushort)word106, logicalWords: words);
        var info = AtaIdentify.Decode(data)!;
        var rows = StorageSmartService.DecodeAtaIdentify(data);
        Assert.Equal(logical, info.LogicalSectorBytes);
        Assert.Equal(physical, info.PhysicalSectorBytes);
        Assert.Equal(logicalText, rows.Single(r => r.Name == "邏輯磁區大小").ValueText);
        Assert.Equal(physicalText, rows.Single(r => r.Name == "實體磁區大小").ValueText);
        Assert.Contains($"≈{logical / 1000d:0.00} TB", rows[4].ValueText);
        Assert.Equal(RowNames, rows.Select(r => r.Name));
    }

    [Fact]
    public void LargeLogicalSizeCapacity_IsConvertedBeforeIntegerMultiplicationCanOverflow()
    {
        var data = Identify(0x0000_FFFF_FFFF_FFFFUL, 0x5000, uint.MaxValue);
        var info = AtaIdentify.Decode(data)!;
        var rows = StorageSmartService.DecodeAtaIdentify(data);
        Assert.Equal(8_589_934_590L, info.LogicalSectorBytes);
        Assert.Contains($"≈{info.CapacityGB / 1000:0.00} TB", rows[4].ValueText);
        Assert.True(info.CapacityGB > ulong.MaxValue / 1_000_000_000d);
    }

    [Theory]
    [InlineData(512, 512d, VerifyVerdict.Match)]
    [InlineData(512, 1024d, VerifyVerdict.Conflict)]
    [InlineData(4096, 4096d, VerifyVerdict.Match)]
    [InlineData(4096, 512d, VerifyVerdict.Conflict)]
    [InlineData(8192, 8192d, VerifyVerdict.Match)]
    public void RawGeometry_TravelsThroughCollectorToCapacityRule(int logical, double claimed, VerifyVerdict expected)
    {
        var data = Identify(sectorWord: logical == 512 ? (ushort)0x4000 : (ushort)0x5000,
            logicalWords: (uint)(logical / 2));
        var info = AtaIdentify.Decode(data)!;
        var facts = VerifyFactsCollector.Ata(info, claimed, Array.Empty<SmartRow>(), At).ToArray();
        var count = Assert.Single(facts, f => f.Id == FactId.AtaTotalLba);
        var geometry = Assert.Single(facts, f => f.Id == FactId.AtaLogicalSectorBytes);
        Assert.Equal(1_000_000_000d, count.Numeric); // still a sector count, never bytes/512-equivalents.
        Assert.Equal((double)logical, geometry.Numeric);
        Assert.Equal("B/sector", geometry.Unit);
        Assert.Equal(FactSource.AtaIdentify, geometry.Source);
        Assert.Equal(FactTrust.FirmwareReported, geometry.Trust);
        Assert.Equal(At, geometry.ReadAt);
        Assert.True(geometry.NeedsAdmin);
        Assert.Contains("106", geometry.Method);
        var finding = Capacity(facts);
        Assert.Equal(expected, finding.Verdict);
        Assert.Equal(expected == VerifyVerdict.Conflict ? Severity.Critical : Severity.Good, finding.Severity);
        Assert.Contains(geometry, finding.Evidence);
        Assert.Equal(3, finding.Evidence.Length);
        Assert.Contains("事實附帶邏輯磁區大小", finding.Explanation);
        Assert.DoesNotContain("假設", finding.Explanation);
        if (expected == VerifyVerdict.Conflict) Assert.False(string.IsNullOrWhiteSpace(finding.BenignCause));
        var rotation = VerifyEngine.Run(new VerifyFacts(facts), VerifyScope.Disk).Single(f => f.Id == "R-SSD-06");
        Assert.Equal(VerifyVerdict.Match, rotation.Verdict);
    }

    public static IEnumerable<object[]> InvalidGeometry()
    {
        yield return [double.NaN]; yield return [double.PositiveInfinity]; yield return [double.NegativeInfinity];
        yield return [0d]; yield return [-1d]; yield return [null!];
    }

    [Theory]
    [MemberData(nameof(InvalidGeometry))]
    public void PresentInvalidCompanion_IsUnreadRatherThanQuietLegacyFallback(double? sectorBytes)
    {
        var geometry = Num(FactId.AtaLogicalSectorBytes, sectorBytes);
        var finding = Capacity([Num(FactId.DiskClaimedCapacityGB, 512), Num(FactId.AtaTotalLba, 1_000_000_000), geometry]);
        Assert.Equal(VerifyVerdict.Unread, finding.Verdict);
        Assert.Equal(Severity.Neutral, finding.Severity);
        Assert.Contains(geometry, finding.Evidence);
        Assert.Contains("有限正值", finding.Explanation);
        Assert.DoesNotContain("假設換算", finding.Explanation);
    }

    [Theory]
    [InlineData(512d, VerifyVerdict.Match)]
    [InlineData(4096d, VerifyVerdict.Conflict)]
    public void LegacyBareLbaFixtures_RetainExplicit512ByteAssumption(double claimed, VerifyVerdict expected)
    {
        var finding = Capacity([Num(FactId.DiskClaimedCapacityGB, claimed), Num(FactId.AtaTotalLba, 1_000_000_000)]);
        Assert.Equal(expected, finding.Verdict);
        Assert.Contains("512 B/sector 假設", finding.Explanation);
        Assert.Equal(2, finding.Evidence.Length);
    }

    [Fact]
    public void ExistingConstructorsAndFactIdentities_ArePreservedWithOneAppendedCompanion()
    {
        var legacy = new AtaIdentifyInfo("manual", "FW", "SN", 1_000_000_000, 1, 8);
        Assert.Equal(512, legacy.LogicalSectorBytes);
        Assert.Equal(VerifyVerdict.Match, Capacity(VerifyFactsCollector.Ata(legacy, 512, null, At)).Verdict);
        Assert.Equal(21, (int)FactId.AtaTotalLba);
        Assert.Equal(40, (int)FactId.PcieMaxSpeed);
        Assert.Equal(41, (int)FactId.AtaLogicalSectorBytes);
        Assert.All(Enum.GetValues<FactId>(), id => Assert.True(FactCatalog.Covers(id)));
        var rule = Assert.Single(VerifyRules.All, r => r.Id == "R-SSD-05");
        Assert.Equal(new[] { FactId.DiskClaimedCapacityGB, FactId.AtaTotalLba }, rule.RequiredFacts);
    }

    [Theory]
    [InlineData(0x0100, 0x0100, 1, 0, 0x0100, "是", "是")]
    [InlineData(0x0100, 0x0100, 0, 0x4000, 0x0020, "否", "否")]
    [InlineData(0x0100, 0x0100, 1, 0x4000, 0x0120, "是", "是")]
    [InlineData(0x0100, 0x0100, 1, 0, 0, "是", "否")]
    [InlineData(0x0100, 0x0100, 0, 0, 0x0100, "否", "是")]
    [InlineData(0x0000, 0x0100, 1, 0, 0x0100, "未回報", "是")]
    [InlineData(0xFFFF, 0x0100, 1, 0, 0x0100, "未回報", "是")]
    [InlineData(0x8000, 0x0100, 1, 0, 0x0100, "未回報", "是")]
    [InlineData(0x0040, 0x0100, 1, 0, 0, "否", "否")]
    [InlineData(0x0080, 0x0100, 1, 0, 0, "是", "否")]
    [InlineData(0x8080, 0x0100, 1, 0, 0, "是", "否")]
    [InlineData(0x0100, 0x0000, 1, 0, 0x0100, "是", "未回報")]
    [InlineData(0x0100, 0xFFFF, 1, 0, 0x0100, "是", "未回報")]
    public void FeatureRows_UseDsm169Bit0AndDevSleep78Bit8WithIndependentValidity(
        int version, int sata, int dsm, int word69, int features, string trim, string devSleep)
    {
        var data = Identify();
        Word(data, 80, (ushort)version); Word(data, 76, (ushort)sata); Word(data, 169, (ushort)dsm);
        Word(data, 69, (ushort)word69); Word(data, 78, (ushort)features);
        var rows = StorageSmartService.DecodeAtaIdentify(data);
        Assert.Equal(RowNames, rows.Select(r => r.Name));
        Assert.StartsWith(trim, rows[7].ValueText);
        Assert.StartsWith(devSleep, rows[8].ValueText);
        Assert.Equal("DX", rows[0].ValueText);
        Assert.Equal("SN", StorageSmartService.SerialFromRows(rows));
        Assert.Equal("512 B", rows[5].ValueText);
        Assert.Equal("512 B", rows[6].ValueText);
    }
}

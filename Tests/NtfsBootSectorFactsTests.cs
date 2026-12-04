using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
using Xunit;

namespace XinSpect.Tests;

/// <summary>
/// NTFS 開機磁區金標（U10 第三圈 FS-0001／FS-0002）：合成 512 位元組磁區＋已知答案逐欄比對，
/// 外加「驅動端與磁碟端不一致時要看得出來」的四種對帳情形。
/// </summary>
public class NtfsBootSectorFactsTests
{
    // ── 合成磁區 ────────────────────────────────────────────────────────

    private static byte[] Sector(
        string oem = "NTFS    ",
        ushort bytesPerSector = 512,
        byte sectorsPerCluster = 8,
        ulong totalSectors = 8_000_000,
        ulong mftLcn = 786_432,
        ulong mftMirrLcn = 125_000,
        sbyte clustersPerMftRecord = -10,
        sbyte clustersPerIndexBuffer = 0,
        ulong serial = 0x1122334455667788,
        bool endMarker = true)
    {
        var b = new byte[NtfsBootSectorDecoder.SectorBytes];
        b[0] = 0xEB; b[1] = 0x52; b[2] = 0x90; // x86 跳躍指令（不解）
        for (int i = 0; i < 8; i++) b[0x03 + i] = (byte)oem[i];
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(0x0B, 2), bytesPerSector);
        b[0x0D] = sectorsPerCluster;
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(0x0E, 2), 0);
        b[0x15] = 0xF8;
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(0x18, 2), 63);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(0x1A, 2), 255);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x1C, 4), 63);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x24, 4), 0x00800080);
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(0x28, 8), totalSectors);
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(0x30, 8), mftLcn);
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(0x38, 8), mftMirrLcn);
        b[0x40] = unchecked((byte)clustersPerMftRecord);
        b[0x44] = unchecked((byte)clustersPerIndexBuffer);
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(0x48, 8), serial);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(0x1FE, 2), endMarker ? (ushort)0xAA55 : (ushort)0);
        return b;
    }

    private static NtfsVolumeData Driver(
        ulong serial = 0x1122334455667788,
        long mftStart = 786_432,
        long mft2Start = 125_000,
        uint bytesPerSector = 512,
        uint bytesPerCluster = 4096,
        long numberSectors = 8_000_000)
        => new(serial, numberSectors, 1_000_000, 250_000, bytesPerSector, bytesPerCluster, 1024, 0,
            1024 * 50, mftStart, mft2Start, 0x100, 0x200);

    private static BootSectorReadResult Read(byte[]? data, uint error = 0, int bytesRead = 512, int? requestedBytes = null)
        => new(data, error, bytesRead, requestedBytes ?? data?.Length ?? 512);

    private static HardwareFact Bpb(IReadOnlyList<HardwareFact> facts) =>
        facts.Single(f => f.Key == NtfsBootSectorFactsService.BpbKey);

    private static HardwareFact Layout(IReadOnlyList<HardwareFact> facts) =>
        facts.Single(f => f.Key == NtfsBootSectorFactsService.MftLayoutKey);

    // ── 解碼器：逐欄 ────────────────────────────────────────────────────

    [Fact]
    public void 開機磁區_逐欄比對()
    {
        var b = NtfsBootSectorDecoder.Parse(Sector());
        Assert.NotNull(b);
        Assert.Equal("NTFS    ", b.OemId);
        Assert.True(b.OemIdValid);
        Assert.Equal(512, b.BytesPerSector);
        Assert.Equal(8, b.SectorsPerCluster);
        Assert.Equal(0xF8, b.MediaDescriptor);
        Assert.Equal(63, b.SectorsPerTrack);
        Assert.Equal(255, b.Heads);
        Assert.Equal(63u, b.HiddenSectors);
        Assert.Equal(8_000_000UL, b.TotalSectors);
        Assert.Equal(786_432UL, b.MftLcn);
        Assert.Equal(125_000UL, b.MftMirrLcn);
        Assert.Equal(0x1122334455667788UL, b.VolumeSerialNumber);
        Assert.True(b.EndMarkerValid);
    }

    [Fact]
    public void 開機磁區_不足512位元組回null不猜()
    {
        Assert.Null(NtfsBootSectorDecoder.Parse(new byte[511]));
    }

    [Fact]
    public void 結尾標記不對_要看得出來()
    {
        var b = NtfsBootSectorDecoder.Parse(Sector(endMarker: false))!;
        Assert.False(b.EndMarkerValid);
    }

    [Fact]
    public void OEM不是NTFS_辨識為非NTFS()
    {
        var b = NtfsBootSectorDecoder.Parse(Sector(oem: "EXFAT   "))!;
        Assert.False(b.OemIdValid);
    }

    [Fact]
    public void 每叢位元組_合法幾何才相乘()
    {
        Assert.Equal(4096u, NtfsBootSectorDecoder.Parse(Sector())!.BytesPerCluster);
        // 每叢 3 扇區不是 2 的冪 → 不乘
        Assert.Null(NtfsBootSectorDecoder.Parse(Sector(sectorsPerCluster: 3))!.BytesPerCluster);
        // 每扇區 1000 不是 2 的冪 → 不乘
        Assert.Null(NtfsBootSectorDecoder.Parse(Sector(bytesPerSector: 1000))!.BytesPerCluster);
    }

    [Fact]
    public void MFT記錄大小_負值是二位冪_正值是叢數()
    {
        // NTFS 號誌約定：-10 → 2^10 = 1024 B（本機實測值）
        Assert.Equal(1024L, NtfsBootSectorDecoder.Parse(Sector(clustersPerMftRecord: -10))!.BytesPerMftRecord);
        // 正值 → 叢數 × 每叢位元組（2 × 4096）
        Assert.Equal(8192L, NtfsBootSectorDecoder.Parse(Sector(clustersPerMftRecord: 2))!.BytesPerMftRecord);
        // 0 不宣告
        Assert.Null(NtfsBootSectorDecoder.Parse(Sector(clustersPerMftRecord: 0))!.BytesPerMftRecord);
        // 指數超出 9–16 → 不硬算
        Assert.Null(NtfsBootSectorDecoder.Parse(Sector(clustersPerMftRecord: -3))!.BytesPerMftRecord);
        Assert.Null(NtfsBootSectorDecoder.Parse(Sector(clustersPerMftRecord: -20))!.BytesPerMftRecord);
    }

    [Fact]
    public void 索引緩衝區_未宣告就是未宣告()
    {
        Assert.Null(NtfsBootSectorDecoder.Parse(Sector(clustersPerIndexBuffer: 0))!.BytesPerIndexBuffer);
        Assert.Equal(4096L, NtfsBootSectorDecoder.Parse(Sector(clustersPerIndexBuffer: 1))!.BytesPerIndexBuffer);
    }

    [Theory]
    [InlineData((sbyte)1, 4096L)]
    [InlineData((sbyte)-12, 4096L)]
    [InlineData((sbyte)0, null)]
    public void 索引緩衝區_從0x44取號誌_相鄰保留位元組不影響大小(sbyte indexSize, long? expectedBytes)
    {
        byte[] sector = Sector(clustersPerIndexBuffer: indexSize);
        // NTFS_BOOT: record_size@0x40 + unused6[3] + index_size@0x44 + unused7[3] + serial@0x48.
        sector[0x41] = 2; sector[0x42] = 0x7F; sector[0x43] = 0xF6;
        sector[0x45] = 0x55; sector[0x46] = 0xAA; sector[0x47] = 0x33;

        var b = NtfsBootSectorDecoder.Parse(sector)!;
        Assert.Equal(indexSize, b.ClustersPerIndexBuffer);
        Assert.Equal(expectedBytes, b.BytesPerIndexBuffer);
        Assert.Equal((sbyte)-10, b.ClustersPerMftRecord);
        Assert.Equal(1024L, b.BytesPerMftRecord);
        Assert.Equal(0x1122334455667788UL, b.VolumeSerialNumber);
    }

    // ── 服務：正常路徑 ──────────────────────────────────────────────────

    [Fact]
    public void BPB事實_值裡要有逐欄與界線_數字是總扇區()
    {
        var f = Bpb(NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, Read(Sector()), Driver()));
        Assert.Equal(FactAvailability.Present, f.Availability);
        Assert.Null(f.UnavailableReason);
        Assert.Equal(8_000_000d, f.NumericValue!.Value);
        Assert.Contains("OEM `NTFS    `", f.Value);
        Assert.Contains("每叢 8 扇區＝4096 B", f.Value);
        Assert.Contains("每 MFT 記錄 1024 B（號誌欄 -10）", f.Value);
        Assert.Contains("結尾標記 0xAA55（在）", f.Value);
        // 界線：備份開機磁區未讀、卷序號不列、不宣稱校驗規則
        Assert.Contains("備份開機磁區在卷尾，本版未讀", f.Value);
        Assert.Contains("卷序號刻意不列", f.Value);
        Assert.Contains("不宣稱", f.Value);
    }

    [Fact]
    public void BPB事實_索引緩衝區投影使用0x44而不是保留位元組()
    {
        byte[] sector = Sector(clustersPerIndexBuffer: 1);
        sector[0x41] = 2; sector[0x42] = 0x7F; sector[0x43] = 0xF6;
        sector[0x45] = 0x55; sector[0x46] = 0xAA; sector[0x47] = 0x33;
        var f = Bpb(NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, Read(sector), Driver()));

        Assert.Equal(FactAvailability.Present, f.Availability);
        Assert.Equal(8_000_000d, f.NumericValue);
        Assert.Contains("每索引緩衝區 4096 B（號誌欄 1）", f.Value);
        Assert.DoesNotContain("每索引緩衝區 8192 B", f.Value);
        Assert.Contains("每 MFT 記錄 1024 B（號誌欄 -10）", f.Value);
    }

    [Fact]
    public void BPB事實_幾何不合法時不乘只說算不出來()
    {
        var f = Bpb(NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch,
            Read(Sector(sectorsPerCluster: 3)), null));
        Assert.Contains("不是合法幾何", f.Value);
        Assert.DoesNotContain("＝12 B", f.Value);
    }

    [Fact]
    public void MFT位置_兩來源一致時說一致()
    {
        var f = Layout(NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, Read(Sector()), Driver()));
        Assert.Equal(FactAvailability.Present, f.Availability);
        Assert.Contains("786,432／驅動 786,432（一致）", f.Value);
        Assert.Contains("125,000／驅動 125,000（一致）", f.Value);
        Assert.Contains("卷序號兩來源：一致（值不列）", f.Value);
    }

    [Fact]
    public void MFT位置_不一致要指名哪一邊差在哪()
    {
        var f = Layout(NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch,
            Read(Sector()), Driver(mftStart: 800_000, mft2Start: 125_001)));
        Assert.Contains("**不一致**", f.Value);
        Assert.Contains("786,432／驅動 800,000", f.Value);
        Assert.Contains("125,000／驅動 125,001", f.Value);
    }

    [Fact]
    public void MFT位置_卷序號不同要說不一致但不印值()
    {
        var f = Layout(NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch,
            Read(Sector(serial: 1)), Driver(serial: 2)));
        Assert.Contains("卷序號兩來源：**不一致**（值不列）", f.Value);
        Assert.DoesNotContain("0x0000000000000001", f.Value);
        Assert.DoesNotContain("1122334455667788", f.Value);
    }

    [Fact]
    public void MFT位置_起點在卷外要看得出來()
    {
        // 總扇區 100 × 512 B ÷ 4096 B/叢 = 12 叢；兩個起點都遠超
        var f = Layout(NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch,
            Read(Sector(totalSectors: 100)), null));
        Assert.Contains("**在卷外**", f.Value);
        Assert.Equal(FactAvailability.Unknown, f.Availability);
        Assert.Null(f.NumericValue);
    }

    [Fact]
    public void MFT位置_驅動端讀不到時不編一致也不編不一致()
    {
        var f = Layout(NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, Read(Sector()), null));
        Assert.Equal(FactAvailability.Unknown, f.Availability);
        Assert.Null(f.NumericValue);
        Assert.Contains("單邊不叫對帳", f.UnavailableReason);
        Assert.DoesNotContain("（一致）", f.Value);
    }

    // ── 服務：非 Present ────────────────────────────────────────────────

    [Fact]
    public void 開機磁區打不開_兩把鍵都要有理由且不帶數字()
    {
        var facts = NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, Read(null, 5), Driver());
        Assert.Equal(2, facts.Count);
        Assert.All(facts, f =>
        {
            Assert.NotEqual(FactAvailability.Present, f.Availability);
            Assert.Null(f.NumericValue);
            Assert.False(string.IsNullOrWhiteSpace(f.UnavailableReason));
        });
        Assert.All(facts, f => Assert.Equal(FactAvailability.InsufficientPrivilege, f.Availability));
    }

    [Fact]
    public void 短讀與打不開要分開講()
    {
        var facts = NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, Read(null, 0, bytesRead: 200), null);
        Assert.All(facts, f => Assert.Equal(FactAvailability.ReadError, f.Availability));
        Assert.All(facts, f => Assert.Contains("短讀", f.UnavailableReason));
        Assert.All(facts, f => Assert.Contains("200", f.UnavailableReason));
    }

    [Fact]
    public void OEM不是NTFS_未確認格式不能證明本機不適用()
    {
        var facts = NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch,
            Read(Sector(oem: "EXFAT   ")), Driver());
        Assert.All(facts, f =>
        {
            Assert.Equal(FactAvailability.Unknown, f.Availability); Assert.Null(f.NumericValue);
            Assert.Equal(FactTrustLevel.Unknown, f.Trust); Assert.Contains("尚未確認", f.Value);
            Assert.Contains("無法區分非 NTFS 與開機欄位損壞", f.UnavailableReason);
        });
        Assert.All(facts, f => Assert.Contains("EXFAT", f.UnavailableReason));
        Assert.All(facts, f => Assert.Contains("不是 `NTFS    `", f.UnavailableReason));
    }

    [Theory]
    [InlineData(0x00)] [InlineData(0x09)] [InlineData(0x0A)] [InlineData(0x0D)]
    [InlineData(0x1F)] [InlineData(0x7F)] [InlineData(0x80)] [InlineData(0xFF)]
    [InlineData(0x60)] [InlineData(0x3C)] [InlineData(0x3E)] [InlineData(0x26)]
    public void UntrustedOemBytesStayUnknownAndRenderExactBoundedEscapes(int firstByte)
    {
        byte[] data = Sector(); data[NtfsBootSectorDecoder.OemIdOffset] = (byte)firstByte;
        // Bytes outside the OEM field must not be included in its diagnostic evidence.
        data[0x54] = 0x01; data[0x55] = 0x02;
        var facts = NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, Read(data), Driver());
        Assert.Equal(2, facts.Count);
        Assert.All(facts, f =>
        {
            Assert.Equal(FactAvailability.Unknown, f.Availability); Assert.Null(f.NumericValue);
            Assert.Contains($"\\x{firstByte:X2}TFS    ", f.Value);
            Assert.Contains($"\\x{firstByte:X2}TFS    ", f.UnavailableReason);
            Assert.DoesNotContain(f.Value, char.IsControl); Assert.DoesNotContain(f.UnavailableReason!, char.IsControl);
            Assert.DoesNotContain("\\x01\\x02", f.Value); Assert.DoesNotContain("（一致）", f.Value);
        });
    }

    [Theory]
    [InlineData("EXFAT   ")] [InlineData("        ")] [InlineData("XNTFS   ")]
    public void UnconfirmedOemFactsSurviveTheRealSnapshotJsonPath(string oem)
    {
        var facts = NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, Read(Sector(oem: oem)), Driver());
        var snapshot = HardwareSnapshotService.Create("fixture", facts, includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        using var json = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        var rows = json.RootElement.GetProperty("facts").EnumerateArray().ToArray(); Assert.Equal(2, rows.Length);
        Assert.Equal(facts.Select(f => f.Key).Order().ToArray(), rows.Select(r => r.GetProperty("key").GetString()).Order().ToArray());
        Assert.All(rows, row =>
        {
            Assert.Equal("Unknown", row.GetProperty("availability").GetString());
            Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
            Assert.Contains("尚未確認", row.GetProperty("value").GetString());
            Assert.Contains("開機欄位損壞", row.GetProperty("unavailableReason").GetString());
        });
    }

    [Fact]
    public void 結尾標記不對_原始值保留但不當作正常量測()
    {
        var f = Bpb(NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch,
            Read(Sector(endMarker: false)), Driver()));
        Assert.Equal(FactAvailability.Unknown, f.Availability);
        Assert.Null(f.NumericValue);
        Assert.Contains("**不是 0xAA55**", f.Value);
        Assert.Contains("0xAA55", f.UnavailableReason);
    }

    [Theory]
    [InlineData(5u, FactAvailability.InsufficientPrivilege)]
    [InlineData(87u, FactAvailability.ReadError)]
    public void NativeErrorWinsOverACompleteLookingBootBuffer(uint error, FactAvailability expected)
    {
        var facts = NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, Read(Sector(), error), Driver());
        Assert.All(facts, f => { Assert.Equal(expected, f.Availability); Assert.Null(f.NumericValue); Assert.Equal("", f.Value); });
    }

    [Theory]
    [InlineData(-1)] [InlineData(0)] [InlineData(200)] [InlineData(511)] [InlineData(513)] [InlineData(int.MaxValue)]
    public void ReturnedBootByteCountCannotBeReplacedByArrayCapacity(int returned)
    {
        var facts = NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, Read(Sector(), bytesRead: returned), Driver());
        Assert.All(facts, f =>
        {
            Assert.Equal(FactAvailability.ReadError, f.Availability); Assert.Null(f.NumericValue);
            Assert.Equal("", f.Value); Assert.Contains(returned.ToString(), f.UnavailableReason);
        });
    }

    [Fact]
    public void AFullLargerSectorMaySupplyTheKnown512ByteBootPrefix()
    {
        byte[] data = new byte[4096]; Sector().CopyTo(data, 0);
        var facts = NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, Read(data, bytesRead: 4096), Driver());
        Assert.All(facts, f => Assert.Equal(FactAvailability.Present, f.Availability));
        Assert.Equal(8_000_000d, Bpb(facts).NumericValue);
    }

    [Theory]
    [InlineData("signature")] [InlineData("sector")] [InlineData("cluster")]
    [InlineData("zero-size")] [InlineData("mft-record")] [InlineData("index-buffer")]
    public void MalformedBootFieldsStayUnknownWithRawEvidenceAndNoAgreement(string shape)
    {
        byte[] data = shape switch
        {
            "signature" => Sector(endMarker: false), "sector" => Sector(bytesPerSector: 1000),
            "cluster" => Sector(sectorsPerCluster: 3), "zero-size" => Sector(totalSectors: 0),
            "mft-record" => Sector(clustersPerMftRecord: 0), _ => Sector(clustersPerIndexBuffer: -3),
        };
        var facts = NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, Read(data), Driver());
        Assert.All(facts, f =>
        {
            Assert.Equal(FactAvailability.Unknown, f.Availability); Assert.Null(f.NumericValue);
            Assert.False(string.IsNullOrWhiteSpace(f.Value)); Assert.False(string.IsNullOrWhiteSpace(f.UnavailableReason));
        });
        Assert.DoesNotContain("（一致）", Layout(facts).Value);
    }

    [Fact]
    public void ClusterBoundsDivideSectorsWithoutOverflowingAByteMultiplication()
    {
        ulong sectors = 1UL << 63;
        var fact = Layout(NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, Read(Sector(totalSectors: sectors)), null));
        Assert.Contains("叢數 " + (sectors / 8).ToString("N0"), fact.Value);
        Assert.Contains("MFT 起始 在卷內", fact.Value); Assert.DoesNotContain("**在卷外**", fact.Value);
        Assert.Equal(FactAvailability.Unknown, fact.Availability); Assert.Null(fact.NumericValue);
    }

    [Theory]
    [InlineData("serial")] [InlineData("sector-size")] [InlineData("cluster-size")]
    [InlineData("sector-count")] [InlineData("cluster-count")] [InlineData("negative-sector-count")]
    [InlineData("negative-mft")] [InlineData("negative-mirror")] [InlineData("outside-driver")]
    public void LayoutComparisonRequiresMatchingIdentityGeometryAndValidDriverPositions(string shape)
    {
        var driver = shape switch
        {
            "serial" => Driver(serial: 2), "sector-size" => Driver(bytesPerSector: 4096),
            "cluster-size" => Driver(bytesPerCluster: 8192), "sector-count" => Driver(numberSectors: 9_000_000),
            "cluster-count" => Driver() with { TotalClusters = 999_999 },
            "negative-sector-count" => Driver(numberSectors: -1), "negative-mft" => Driver(mftStart: -1),
            "negative-mirror" => Driver(mft2Start: -1), _ => Driver(mftStart: 1_000_000),
        };
        var fact = Layout(NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, Read(Sector()), driver));
        Assert.Equal(FactAvailability.Unknown, fact.Availability); Assert.Null(fact.NumericValue);
        Assert.DoesNotContain("（一致）", fact.Value); Assert.Contains("無法核對", fact.Value);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
        Assert.DoesNotContain("1122334455667788", fact.Value + fact.UnavailableReason);
    }

    [Fact]
    public void UnsignedBootLcnCannotWrapIntoAgreementWithANegativeDriverLcn()
    {
        var fact = Layout(NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch,
            Read(Sector(mftLcn: ulong.MaxValue)), Driver(mftStart: -1)));
        Assert.Equal(FactAvailability.Unknown, fact.Availability); Assert.Null(fact.NumericValue);
        Assert.DoesNotContain("（一致）", fact.Value); Assert.Contains("**在卷外**", fact.Value);
    }

    [Theory]
    [InlineData(512, 128, 65536u)] [InlineData(4096, 128, 524288u)]
    [InlineData(512, 0xF4, 2097152u)] [InlineData(4096, 0xF7, 2097152u)]
    [InlineData(512, 0xF8, 131072u)] [InlineData(4096, 0xFC, 65536u)]
    [InlineData(512, 0xFF, 1024u)] [InlineData(4096, 0xF4, null)]
    [InlineData(512, 0xF3, null)] [InlineData(512, 0x81, null)]
    [InlineData(512, 3, null)] [InlineData(512, 0, null)]
    public void LargeClusterCodesAreDecodedBeforeApplyingTheTwoMiBLimit(int sectorBytes, int code, uint? expectedBytes)
    {
        var boot = NtfsBootSectorDecoder.Parse(Sector(bytesPerSector: (ushort)sectorBytes, sectorsPerCluster: (byte)code))!;
        Assert.Equal(expectedBytes, boot.BytesPerCluster); Assert.Equal(expectedBytes.HasValue, boot.GeometryValid);
        if (expectedBytes is { } bytes) Assert.Equal(bytes / (uint)sectorBytes, boot.SectorsPerClusterCount);
    }

    [Theory]
    [InlineData((sbyte)3, null)] [InlineData((sbyte)7, null)] [InlineData((sbyte)127, null)]
    [InlineData((sbyte)16, 65536L)] [InlineData((sbyte)32, null)] [InlineData((sbyte)-16, 65536L)]
    public void RecordAndIndexSizesRequireSupportedPowersOfTwo(sbyte code, long? expected)
    {
        var boot = NtfsBootSectorDecoder.Parse(Sector(clustersPerMftRecord: code, clustersPerIndexBuffer: code))!;
        Assert.Equal(expected, boot.BytesPerMftRecord); Assert.Equal(expected, boot.BytesPerIndexBuffer);
        var facts = NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, Read(Sector(clustersPerMftRecord: code)), null);
        Assert.Equal(expected.HasValue ? FactAvailability.Present : FactAvailability.Unknown, Bpb(facts).Availability);
        if (!expected.HasValue) Assert.Null(Bpb(facts).NumericValue);
    }

    [Theory]
    [InlineData(512, 0xF4, 4096u)] [InlineData(4096, 0xF7, 512u)] [InlineData(512, 0xF8, 256u)]
    public void EncodedLargeClusterGeometryReachesBpbAndLayoutUsingDecodedCounts(int sectorBytes, int code, uint sectorsPerCluster)
    {
        uint clusterBytes = (uint)sectorBytes * sectorsPerCluster; long clusters = 8_000_000 / sectorsPerCluster;
        var driver = Driver(bytesPerSector: (uint)sectorBytes, bytesPerCluster: clusterBytes, mftStart: 100, mft2Start: 200)
            with { TotalClusters = clusters, FreeClusters = 10 };
        var data = Sector(bytesPerSector: (ushort)sectorBytes, sectorsPerCluster: (byte)code,
            mftLcn: 100, mftMirrLcn: 200, clustersPerIndexBuffer: -12);
        var facts = NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, Read(data), driver);
        Assert.All(facts, f => Assert.Equal(FactAvailability.Present, f.Availability));
        Assert.Contains($"每叢 {sectorsPerCluster} 扇區（號誌 0x{code:X2}）＝{clusterBytes} B", Bpb(facts).Value);
        Assert.Contains("叢數 " + clusters.ToString("N0"), Layout(facts).Value);
        Assert.Contains("100／驅動 100（一致）", Layout(facts).Value);
    }

    [Fact]
    public void AValidatedNativeMftResultFeedsTheExistingBootComparisonWithoutASecondQuery()
    {
        var probe = new FakeVolumeProbe((NtfsVolumeFactsTests.BuildVolumeData(), 0u), (NtfsVolumeDecoderTests.BuildUsn(0), 0u));
        var native = NtfsVolumeFactsService.Collect(DateTimeOffset.UnixEpoch, probe, out var driver);
        Assert.Equal(FactAvailability.Present, native.Single(f => f.Key == NtfsVolumeFactsService.MftKey).Availability);
        Assert.NotNull(driver);
        var fact = Layout(NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch,
            Read(Sector(totalSectors: 8000, mftLcn: 100, mftMirrLcn: 200)), driver));
        Assert.Equal(FactAvailability.Present, fact.Availability); Assert.Contains("100／驅動 100（一致）", fact.Value);
    }

    [Fact]
    public void InvalidNativeMftCountsCannotLeakIntoTheBootSideAsAUsableDriver()
    {
        var data = NtfsVolumeFactsTests.BuildVolumeData(); BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(24), 1001);
        var probe = new FakeVolumeProbe((data, 0u), (NtfsVolumeDecoderTests.BuildUsn(0), 0u));
        var native = NtfsVolumeFactsService.Collect(DateTimeOffset.UnixEpoch, probe, out var driver);
        Assert.Null(driver); Assert.Equal(FactAvailability.ReadError, native.Single(f => f.Key == NtfsVolumeFactsService.MftKey).Availability);
        var fact = Layout(NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch,
            Read(Sector(totalSectors: 8000, mftLcn: 100, mftMirrLcn: 200)), driver));
        Assert.Equal(FactAvailability.Unknown, fact.Availability); Assert.Null(fact.NumericValue);
        Assert.Contains("單邊不叫對帳", fact.UnavailableReason); Assert.DoesNotContain("（一致）", fact.Value);
    }

    [Theory]
    [InlineData(512)] [InlineData(1024)] [InlineData(2048)] [InlineData(4096)]
    public void NativeBootReadUsesAnAlignedFourKiBPrefixAndPreservesHandleBits(int logicalSectorBytes)
    {
        using var rig = new BootProbeRig((ushort)logicalSectorBytes); var result = rig.Probe.Read();
        Assert.Equal(0u, result.Error); Assert.Equal(4096, result.RequestedBytes); Assert.Equal(4096, result.BytesRead);
        Assert.Equal(4096, result.Data!.Length); Assert.Equal(rig.Bytes, result.Data);
        Assert.Equal((nuint)0, (nuint)rig.ReadPointer % 65536); Assert.Equal((nuint)0, (nuint)rig.ReadPointer % (uint)logicalSectorBytes);
        nuint padding = (nuint)rig.ReadPointer - (nuint)rig.Allocation;
        Assert.InRange(padding, (nuint)0, (nuint)65535); Assert.True(padding + 4096 <= (nuint)rig.AllocatedBytes);
        Assert.Equal(69631, rig.AllocatedBytes); Assert.Equal(1, rig.ReadCalls); Assert.Equal(1, rig.FreeCalls);
        Assert.True(rig.Handle.IsClosed); Assert.Equal(SystemBootSectorProbe.SystemVolume, rig.OpenPath);
        Assert.Equal(logicalSectorBytes, NtfsBootSectorDecoder.Parse(result.Data)!.BytesPerSector);
    }

    [Theory]
    [InlineData(0u)] [InlineData(200u)] [InlineData(512u)] [InlineData(4095u)]
    public void ShortNativeBootReadNeverTurnsACompleteLookingHeaderIntoSuccess(uint returned)
    {
        using var rig = new BootProbeRig { Returned = returned }; var result = rig.Probe.Read();
        Assert.Null(result.Data); Assert.Equal(0u, result.Error); Assert.Equal((int)returned, result.BytesRead);
        var facts = NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, result, Driver());
        Assert.All(facts, f =>
        {
            Assert.Equal(FactAvailability.ReadError, f.Availability); Assert.Null(f.NumericValue);
            Assert.Contains("要求 4096", f.UnavailableReason); Assert.Contains("實際拿到 " + returned, f.UnavailableReason);
        });
        Assert.Equal(1, rig.FreeCalls); Assert.True(rig.Handle.IsClosed);
    }

    [Theory]
    [InlineData(5)] [InlineData(87)] [InlineData(1117)]
    public void NativeBootFailureKeepsItsErrorBeforeBufferReleaseChangesLastError(int error)
    {
        using var rig = new BootProbeRig { Succeed = false, Error = error, ResetErrorOnFree = true };
        var result = rig.Probe.Read(); Assert.Null(result.Data); Assert.Equal((uint)error, result.Error); Assert.Equal(0, rig.Error);
        var facts = NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, result, Driver());
        Assert.All(facts, f => Assert.Equal(error == 5 ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError, f.Availability));
        Assert.Equal(1, rig.FreeCalls); Assert.True(rig.Handle.IsClosed);
    }

    [Theory]
    [InlineData(4097u)] [InlineData(uint.MaxValue)]
    public void NativeBootOversizedReturnedCountIsRejectedBeforeCopying(uint returned)
    {
        using var rig = new BootProbeRig { Returned = returned }; var result = rig.Probe.Read();
        Assert.Null(result.Data); Assert.Equal(13u, result.Error); Assert.Equal(1, rig.FreeCalls); Assert.True(rig.Handle.IsClosed);
    }

    [Fact]
    public void InvalidNativeBootHandleDoesNotAllocateOrRead()
    {
        using var rig = new BootProbeRig(invalidHandle: true) { Error = 5 }; var result = rig.Probe.Read();
        Assert.Null(result.Data); Assert.Equal(5u, result.Error); Assert.Equal(0, rig.AllocateCalls);
        Assert.Equal(0, rig.ReadCalls); Assert.Equal(0, rig.FreeCalls); Assert.True(rig.Handle.IsClosed);
    }

    [Fact]
    public void NativeBootReadExceptionReleasesBufferAndHandleAfterTheReadReturns()
    {
        using var rig = new BootProbeRig { ThrowRead = true };
        Assert.Throws<InvalidOperationException>(() => rig.Probe.Read()); Assert.Equal(1, rig.FreeCalls); Assert.True(rig.Handle.IsClosed);
    }

    [Fact]
    public void NativeBootAllocationExceptionStillClosesTheHandle()
    {
        using var rig = new BootProbeRig { ThrowAllocate = true };
        Assert.Throws<OutOfMemoryException>(() => rig.Probe.Read()); Assert.Equal(1, rig.AllocateCalls);
        Assert.Equal(0, rig.ReadCalls); Assert.Equal(0, rig.FreeCalls); Assert.True(rig.Handle.IsClosed);
    }

    [Theory]
    [InlineData(-1)] [InlineData(0)] [InlineData(511)] [InlineData(513)] [InlineData(65537)] [InlineData(int.MaxValue)]
    public void BootRequestedByteMetadataCannotContradictTheReturnedPrefix(int requested)
    {
        var facts = NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, Read(Sector(), requestedBytes: requested), Driver());
        Assert.All(facts, f => { Assert.Equal(FactAvailability.ReadError, f.Availability); Assert.Null(f.NumericValue); Assert.Contains("要求 " + requested, f.UnavailableReason); });
    }

    [Fact]
    public void NativeBootFactsDiscloseTheirReadAndParseScopesWithoutClaimingOneSectorOnly()
    {
        using var rig = new BootProbeRig(); var fact = Bpb(NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, rig.Probe.Read(), Driver()));
        Assert.Equal(FactAvailability.Present, fact.Availability); Assert.Contains("要求 4096 B／實得 4096 B", fact.Value);
        Assert.Contains("只解析前512", fact.Value); Assert.Contains("可跨數個邏輯扇區", fact.Value);
        Assert.DoesNotContain("只讀磁區 0", fact.Value); Assert.Contains("備份開機磁區在卷尾，本版未讀", fact.Value);
    }

    [Fact]
    public void InjectedFourKnNativePrefixReachesTheExistingBpbAndDriverLayoutFacts()
    {
        using var rig = new BootProbeRig(4096); var driver = Driver(bytesPerSector: 4096, bytesPerCluster: 32768);
        var facts = NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, rig.Probe.Read(), driver);
        Assert.All(facts, f => Assert.Equal(FactAvailability.Present, f.Availability));
        Assert.Contains("每扇區 4096 B", Bpb(facts).Value); Assert.Contains("每叢 8 扇區＝32768 B", Bpb(facts).Value);
        Assert.Contains("786,432／驅動 786,432（一致）", Layout(facts).Value); Assert.Contains("非獨立硬體驗證", Layout(facts).Value);
    }

    [Fact]
    public void AnUnresolvedBootTargetStaysUnknownWithoutOpeningOrAllocating()
    {
        using var rig = new BootProbeRig(resolvePath: () => null); var result = rig.Probe.Read();
        Assert.True(result.TargetUnknown); Assert.Null(result.Data); Assert.Equal(0u, result.Error); Assert.Null(rig.OpenPath);
        Assert.Equal(0, rig.AllocateCalls); Assert.Equal(0, rig.ReadCalls); Assert.Equal(0, rig.FreeCalls);
        var facts = NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, result, Driver());
        Assert.All(facts, f =>
        {
            Assert.Equal(FactAvailability.Unknown, f.Availability); Assert.Null(f.NumericValue); Assert.Contains("尚未確認", f.Value);
            Assert.Contains("未呼叫CreateFileW", f.UnavailableReason); Assert.DoesNotContain("Win32 錯誤 0", f.UnavailableReason);
        });
    }

    [Fact]
    public void AResolvedNonCVolumePathIsPassedUnchangedToTheBootOpenBoundary()
    {
        using var rig = new BootProbeRig(resolvePath: () => @"\\.\D:"); var result = rig.Probe.Read();
        Assert.Equal(@"\\.\D:", rig.OpenPath); Assert.False(result.TargetUnknown); Assert.Null(result.FailureReason); Assert.NotNull(result.Data);
    }

    [Fact]
    public void FailedNativeBootReadWithoutAWin32CodeIsStillFailureRatherThanShortRead()
    {
        using var rig = new BootProbeRig { Succeed = false, Error = 0 }; var result = rig.Probe.Read();
        Assert.Equal(0u, result.Error); Assert.False(result.TargetUnknown); Assert.Contains("ReadFile", result.FailureReason);
        var facts = NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, result, Driver());
        Assert.All(facts, f =>
        {
            Assert.Equal(FactAvailability.ReadError, f.Availability); Assert.Null(f.NumericValue);
            Assert.Contains("ReadFile", f.UnavailableReason); Assert.DoesNotContain("短讀", f.UnavailableReason); Assert.DoesNotContain("Win32 錯誤 0", f.UnavailableReason);
        });
        Assert.Equal(1, rig.FreeCalls); Assert.True(rig.Handle.IsClosed);
    }

    [Fact]
    public void FailedBootOpenWithoutAnErrorCodeRetainsTheOpeningFailure()
    {
        using var rig = new BootProbeRig(invalidHandle: true) { Error = 0 }; var result = rig.Probe.Read();
        Assert.Contains("CreateFileW", result.FailureReason); Assert.False(result.TargetUnknown); Assert.Equal(0u, result.Error);
        Assert.All(NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, result, null), f =>
        { Assert.Equal(FactAvailability.ReadError, f.Availability); Assert.Contains("CreateFileW", f.UnavailableReason); Assert.DoesNotContain("短讀", f.UnavailableReason); });
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void DeclaredBootFailureCannotBeOverriddenByACompleteHeader(bool targetUnknown)
    {
        var read = Read(Sector()) with { FailureReason = "declared failure", TargetUnknown = targetUnknown };
        Assert.All(NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch, read, Driver()), f =>
        { Assert.Equal(targetUnknown ? FactAvailability.Unknown : FactAvailability.ReadError, f.Availability); Assert.Null(f.NumericValue); Assert.Contains("declared failure", f.UnavailableReason); });
    }

    private sealed class BootProbeRig : IDisposable
    {
        public readonly SafeFileHandle Handle;
        public readonly byte[] Bytes = new byte[4096];
        public readonly SystemBootSectorProbe Probe;
        public string? OpenPath;
        public IntPtr Allocation, ReadPointer;
        public int AllocateCalls, AllocatedBytes, ReadCalls, FreeCalls, Error = 87;
        public uint Returned = 4096;
        public bool Succeed = true, ThrowRead, ThrowAllocate, ResetErrorOnFree;
        private bool _readFinished;
        public BootProbeRig(ushort logicalSectorBytes = 512, bool invalidHandle = false, Func<string?>? resolvePath = null)
        {
            IntPtr bits = invalidHandle ? new IntPtr(-1) : IntPtr.Size == 8 ? new IntPtr(0x1234_5678_8765) : new IntPtr(123);
            Handle = new SafeFileHandle(bits, ownsHandle: false); Sector(bytesPerSector: logicalSectorBytes).CopyTo(Bytes, 0);
            Probe = new SystemBootSectorProbe(path => { OpenPath = path; return Handle; },
                (SafeFileHandle handle, IntPtr buffer, uint requested, out uint returned) =>
                {
                    ReadCalls++; ReadPointer = buffer; Assert.False(handle.IsClosed); Assert.Equal(bits, handle.DangerousGetHandle());
                    Assert.Equal(4096u, requested);
                    try
                    {
                        if (ThrowRead) throw new InvalidOperationException("Injected read failure");
                        Marshal.Copy(Bytes, 0, buffer, Bytes.Length); returned = Returned; return Succeed;
                    }
                    finally { _readFinished = true; }
                }, () => Error,
                bytes =>
                {
                    AllocateCalls++; AllocatedBytes = bytes;
                    if (ThrowAllocate) throw new OutOfMemoryException("Injected allocation failure");
                    return Allocation = Marshal.AllocHGlobal(bytes);
                }, allocation =>
                {
                    Assert.True(_readFinished); Assert.Equal(Allocation, allocation); Assert.Equal(0, FreeCalls);
                    Marshal.FreeHGlobal(allocation); FreeCalls++; if (ResetErrorOnFree) Error = 0;
                }, resolvePath: resolvePath);
        }
        public void Dispose()
        {
            if (Allocation != IntPtr.Zero && FreeCalls == 0) Marshal.FreeHGlobal(Allocation);
            Handle.Dispose();
        }
    }
}

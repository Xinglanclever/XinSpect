using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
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

    private static BootSectorReadResult Read(byte[]? data, uint error = 0, int bytesRead = 512)
        => new(data, error, bytesRead);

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
    public void OEM不是NTFS_標不適用而不是讀取錯誤()
    {
        var facts = NtfsBootSectorFactsService.Collect(DateTimeOffset.UnixEpoch,
            Read(Sector(oem: "EXFAT   ")), Driver());
        Assert.All(facts, f => Assert.Equal(FactAvailability.NotApplicable, f.Availability));
        Assert.All(facts, f => Assert.Contains("EXFAT", f.UnavailableReason));
        Assert.All(facts, f => Assert.Contains("不是 `NTFS    `", f.UnavailableReason));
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
}

using System.Buffers.Binary;
using Microsoft.Win32.SafeHandles;
using Xunit;

namespace XinSpect.Tests;

/// <summary>
/// NTFS 卷冊解碼器金標（FS-006／FS-014）：合成 FSCTL 輸出＋已知答案逐欄比對，
/// 版面對準 winioctl.h 的 NTFS_VOLUME_DATA_BUFFER（96B）與 USN_JOURNAL_DATA_V0/V1。
/// </summary>
public class NtfsVolumeDecoderTests
{
    private static byte[] BuildVolumeData(long totalClusters = 1000, long freeClusters = 250,
        uint bytesPerFr = 1024, long mftLen = 1024 * 50)
    {
        byte[] b = new byte[96];
        int i = 0;
        void I64(long v) { BinaryPrimitives.WriteInt64LittleEndian(b.AsSpan(i, 8), v); i += 8; }
        void U32(uint v) { BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(i, 4), v); i += 4; }
        I64(0x1122334455667788);  // VolumeSerialNumber
        I64(500_000_000);         // NumberSectors
        I64(totalClusters);
        I64(freeClusters);
        I64(0);                   // TotalReserved
        U32(512);                 // BytesPerSector
        U32(4096);                // BytesPerCluster
        U32(bytesPerFr);          // BytesPerFileRecordSegment
        U32(4);                   // ClustersPerFileRecordSegment
        I64(mftLen);              // MftValidDataLength
        I64(0x300000);            // MftStartLcn
        I64(0x400000);            // Mft2StartLcn
        I64(0x500000);            // MftZoneStart
        I64(0x600000);            // MftZoneEnd
        return b;
    }

    [Fact]
    public void 卷冊資料_96位元組逐欄比對()
    {
        var v = NtfsVolumeDecoder.ParseVolumeData(BuildVolumeData());
        Assert.NotNull(v);
        Assert.Equal(0x1122334455667788UL, v.VolumeSerialNumber);
        Assert.Equal(1000, v.TotalClusters);
        Assert.Equal(250, v.FreeClusters);
        Assert.Equal(512u, v.BytesPerSector);
        Assert.Equal(4096u, v.BytesPerCluster);
        Assert.Equal(1024u, v.BytesPerFileRecordSegment);
        Assert.Equal(1024 * 50, v.MftValidDataLength);
        Assert.Equal(0x600000, v.MftZoneEnd);
    }

    [Fact]
    public void 卷冊資料_不足96位元組_回null不猜()
    {
        Assert.Null(NtfsVolumeDecoder.ParseVolumeData(new byte[95]));
    }

    [Fact]
    public void 記錄數估算_長除以記錄大小()
    {
        var v = NtfsVolumeDecoder.ParseVolumeData(BuildVolumeData())!;
        Assert.Equal(50, NtfsVolumeDecoder.EstimateRecords(v));
        Assert.Null(NtfsVolumeDecoder.EstimateRecords(v with { BytesPerFileRecordSegment = 0 }));
    }

    // Independent SDK fixtures: literal lengths/offsets, not decoder constants.
    // winioctl.h 10.0.28000.0:12233-12274. V0 already includes MaxUsn.
    internal static byte[] BuildUsn(int version)
    {
        int len = version switch { 0 => 56, 1 => 64, 2 => 80, _ => throw new ArgumentOutOfRangeException(nameof(version)) };
        byte[] b = new byte[len];
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(0, 8), 0xAABBCCDD11223344UL);
        BinaryPrimitives.WriteInt64LittleEndian(b.AsSpan(8, 8), 0x10000);
        BinaryPrimitives.WriteInt64LittleEndian(b.AsSpan(16, 8), 0x90000);
        BinaryPrimitives.WriteInt64LittleEndian(b.AsSpan(24, 8), 0x08000);
        BinaryPrimitives.WriteInt64LittleEndian(b.AsSpan(32, 8), 0x95000); // MaxUsn in every version
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(40, 8), 0x2000000); // MaximumSize
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(48, 8), 0x100000); // AllocationDelta
        if (version >= 1)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(56, 2), 2);
            BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(58, 2), 3);
        }
        if (version >= 2)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(60, 4), 1);
            BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(64, 8), 4096);
            BinaryPrimitives.WriteInt64LittleEndian(b.AsSpan(72, 8), 1_048_576);
        }
        return b;
    }

    [Theory]
    [InlineData(0, "V0")]
    [InlineData(1, "V1")]
    [InlineData(2, "V2")]
    public void Usn_SdkLayoutsPreserveCommonFieldsAndVersion(int version, string expectedVersion)
    {
        var u = NtfsVolumeDecoder.ParseUsnJournal(BuildUsn(version));
        Assert.NotNull(u);
        Assert.Equal(expectedVersion, u.Version);
        Assert.Equal(0xAABBCCDD11223344UL, u.UsnJournalId);
        Assert.Equal(0x10000L, u.FirstUsn);
        Assert.Equal(0x90000L, u.NextUsn);
        Assert.Equal(0x08000L, u.LowestValidUsn);
        Assert.Equal(0x95000L, u.MaxUsn);
        Assert.Equal(0x2000000L, u.MaximumSize);
        Assert.Equal(0x100000L, u.AllocationDelta);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(47)]
    [InlineData(48)]
    [InlineData(55)]
    [InlineData(57)]
    [InlineData(59)]
    [InlineData(60)]
    [InlineData(63)]
    [InlineData(65)]
    [InlineData(79)]
    [InlineData(81)]
    [InlineData(256)]
    public void Usn_TruncatedOrUnknownLayoutsAreRejected(int returnedBytes)
    {
        var data = new byte[returnedBytes];
        var source = BuildUsn(2);
        source.AsSpan(0, Math.Min(data.Length, source.Length)).CopyTo(data);
        Assert.Null(NtfsVolumeDecoder.ParseUsnJournal(data));
    }

}

/// <summary>假卷冊查詢接縫：固定回傳佇列或錯誤碼。</summary>
internal sealed class FakeVolumeProbe(params (byte[]? Data, uint Error)[] replies) : IVolumeProbe
{
    private int _i;
    public VolumeProbeResult Query(uint fsctl, uint minOutputBytes)
    {
        var (data, error) = replies[_i++];
        return new VolumeProbeResult(data, error);
    }
}

/// <summary>
/// NTFS 卷冊事實服務（FS-006／FS-014）三態契約：開檔失敗＝權限、日誌未啟用＝NotApplicable（如實）、
/// 刪除進行中＝ReadError、短緩衝＝不猜——「估算非解析」「存在性非內容」「卷序號不列」界線要寫進值裡。
/// </summary>
public class NtfsVolumeFactsTests
{
    private static readonly DateTimeOffset At = new(2026, 10, 11, 0, 0, 0, TimeSpan.Zero);

    internal static byte[] BuildVolumeData()
    {
        byte[] b = new byte[96];
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(0), 0x1122334455667788);
        BinaryPrimitives.WriteInt64LittleEndian(b.AsSpan(8), 8000);
        BinaryPrimitives.WriteInt64LittleEndian(b.AsSpan(16, 8), 1000);
        BinaryPrimitives.WriteInt64LittleEndian(b.AsSpan(24, 8), 250);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(40), 512);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(44), 4096);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(48, 4), 1024); // BytesPerFileRecordSegment 在位移 48
        BinaryPrimitives.WriteInt64LittleEndian(b.AsSpan(56, 8), 1024 * 50); // MftValidDataLength
        BinaryPrimitives.WriteInt64LittleEndian(b.AsSpan(64), 100);
        BinaryPrimitives.WriteInt64LittleEndian(b.AsSpan(72), 200);
        return b;
    }

    private static byte[] BuildUsn() => NtfsVolumeDecoderTests.BuildUsn(1);

    [Fact]
    public void 正常_兩件事實_界線與估算標註()
    {
        var probe = new FakeVolumeProbe((BuildVolumeData(), 0u), (BuildUsn(), 0u));
        var facts = NtfsVolumeFactsService.Collect(At, probe);

        var mft = facts.Single(f => f.Key == "fs.mft.stat");
        Assert.Equal(50, mft.NumericValue);
        Assert.Contains("估算未逐條解析", mft.Value);
        Assert.Contains("卷序號刻意不列", mft.Value);
        Assert.Contains("系統碟", mft.Value);

        var usn = facts.Single(f => f.Key == "fs.usn.state");
        Assert.Contains("啟用（V1）", usn.Value);
        Assert.Contains("不是內容", usn.Value);
        Assert.Contains("FS-005", usn.Value);
    }

    [Theory]
    [InlineData(0, "V0")]
    [InlineData(1, "V1")]
    [InlineData(2, "V2")]
    public void Usn_SdkVersionsReachPublicFactWithCorrectSizeAndMaxUsn(int version, string expectedVersion)
    {
        var probe = new FakeVolumeProbe((BuildVolumeData(), 0u), (NtfsVolumeDecoderTests.BuildUsn(version), 0u));
        var fact = Assert.Single(NtfsVolumeFactsService.Collect(At, probe), f => f.Key == "fs.usn.state");
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Contains("啟用（" + expectedVersion + "）", fact.Value);
        Assert.Contains("上限 32 MiB", fact.Value);
        Assert.Contains("配置增量 1 MiB", fact.Value);
        Assert.Contains("MaxUsn 610304", fact.Value);
    }

    [Theory]
    [InlineData(48)]
    [InlineData(55)]
    [InlineData(60)]
    [InlineData(79)]
    [InlineData(81)]
    public void Usn_TruncatedOrUnknownSuccessNeverBecomesPresent(int returnedBytes)
    {
        var data = new byte[returnedBytes];
        var source = NtfsVolumeDecoderTests.BuildUsn(2);
        source.AsSpan(0, Math.Min(data.Length, source.Length)).CopyTo(data);
        var probe = new FakeVolumeProbe((BuildVolumeData(), 0u), (data, 0u));
        var fact = Assert.Single(NtfsVolumeFactsService.Collect(At, probe), f => f.Key == "fs.usn.state");
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Equal("", fact.Value);
        Assert.Null(fact.NumericValue);
        Assert.Contains("截斷或未知版型", fact.UnavailableReason!);
    }

    [Fact]
    public void Mft開檔被拒_標權限不足()
    {
        var probe = new FakeVolumeProbe((null, 5u), (BuildUsn(), 0u));
        var facts = NtfsVolumeFactsService.Collect(At, probe);
        var mft = facts.Single(f => f.Key == "fs.mft.stat");
        Assert.Equal(FactAvailability.InsufficientPrivilege, mft.Availability);
        Assert.Contains("讀不到不等於沒有", mft.UnavailableReason);
    }

    [Fact]
    public void Mft短緩衝_如實不猜()
    {
        var probe = new FakeVolumeProbe((new byte[64], 0u), (BuildUsn(), 0u));
        var facts = NtfsVolumeFactsService.Collect(At, probe);
        var mft = facts.Single(f => f.Key == "fs.mft.stat");
        Assert.Equal(FactAvailability.ReadError, mft.Availability);
        Assert.Contains("不猜", mft.UnavailableReason);
    }

    [Fact]
    public void Usn未啟用_如實標不適用不是沒有變更()
    {
        var probe = new FakeVolumeProbe((BuildVolumeData(), 0u), (null, 1179u));
        var facts = NtfsVolumeFactsService.Collect(At, probe);
        var usn = facts.Single(f => f.Key == "fs.usn.state");
        Assert.Equal(FactAvailability.NotApplicable, usn.Availability);
        Assert.Contains("未啟用", usn.UnavailableReason);
        Assert.Contains("不是「沒有檔案變更」", usn.UnavailableReason);
    }

    [Fact]
    public void Usn刪除進行中_標過渡狀態()
    {
        var probe = new FakeVolumeProbe((BuildVolumeData(), 0u), (null, 1178u));
        var facts = NtfsVolumeFactsService.Collect(At, probe);
        var usn = facts.Single(f => f.Key == "fs.usn.state");
        Assert.Equal(FactAvailability.ReadError, usn.Availability);
        Assert.Contains("過渡狀態", usn.UnavailableReason);
    }

    [Fact]
    public void Usn被拒_標權限不足()
    {
        var probe = new FakeVolumeProbe((BuildVolumeData(), 0u), (null, 5u));
        var facts = NtfsVolumeFactsService.Collect(At, probe);
        var usn = facts.Single(f => f.Key == "fs.usn.state");
        Assert.Equal(FactAvailability.InsufficientPrivilege, usn.Availability);
    }

    [Theory]
    [InlineData(-1L, 1024u, null)] [InlineData(0L, 1024u, 0L)]
    [InlineData(1024L, 0u, null)] [InlineData(1024L, 1000u, null)] [InlineData(131072L, 131072u, null)]
    [InlineData(65536L, 65536u, 1L)] [InlineData(1025L, 1024u, 1L)]
    public void MftEstimateRejectsNegativeAndUnsupportedInputsButKeepsRealZeroAndFloor(long length, uint recordBytes, long? expected)
    {
        var data = NtfsVolumeDecoder.ParseVolumeData(BuildVolumeData())! with { MftValidDataLength = length, BytesPerFileRecordSegment = recordBytes };
        Assert.Equal(expected, NtfsVolumeDecoder.EstimateRecords(data));
    }

    [Theory]
    [InlineData("zero-total")] [InlineData("negative-total")] [InlineData("negative-free")] [InlineData("over-free")]
    [InlineData("zero-sectors")] [InlineData("negative-sectors")] [InlineData("sector-size")] [InlineData("cluster-size")]
    [InlineData("zero-cluster")] [InlineData("large-cluster")] [InlineData("zero-record")] [InlineData("record-power")]
    [InlineData("negative-length")] [InlineData("negative-mft")] [InlineData("negative-mirror")]
    [InlineData("outside-mft")] [InlineData("outside-mirror")] [InlineData("cluster-count")]
    public void NativeMftContradictionsAreReadErrorsAndDoNotPublishDriverData(string shape)
    {
        byte[] data = BuildVolumeData();
        void I64(int offset, long value) => BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(offset), value);
        void U32(int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), value);
        switch (shape)
        {
            case "zero-total": I64(16, 0); break; case "negative-total": I64(16, -1); break;
            case "negative-free": I64(24, -1); break; case "over-free": I64(24, 1001); break;
            case "zero-sectors": I64(8, 0); break; case "negative-sectors": I64(8, -1); break;
            case "sector-size": U32(40, 1000); break; case "cluster-size": U32(44, 12288); break;
            case "zero-cluster": U32(44, 0); break; case "large-cluster": U32(44, 4194304); break;
            case "zero-record": U32(48, 0); break; case "record-power": U32(48, 1000); break;
            case "negative-length": I64(56, -1); break; case "negative-mft": I64(64, -1); break;
            case "negative-mirror": I64(72, -1); break; case "outside-mft": I64(64, 1000); break;
            case "outside-mirror": I64(72, 1000); break; case "cluster-count": I64(16, 1001); break;
        }
        var probe = new FakeVolumeProbe((data, 0u), (BuildUsn(), 0u));
        var fact = NtfsVolumeFactsService.Collect(At, probe, out var driver).Single(f => f.Key == NtfsVolumeFactsService.MftKey);
        Assert.Null(driver); Assert.Equal(FactAvailability.ReadError, fact.Availability); Assert.Null(fact.NumericValue);
        Assert.Equal("", fact.Value); Assert.Contains("有效性檢查", fact.UnavailableReason);
    }

    [Theory]
    [InlineData(5u, FactAvailability.InsufficientPrivilege)] [InlineData(87u, FactAvailability.ReadError)]
    public void NativeMftErrorTakesPrecedenceOverAFullBuffer(uint error, FactAvailability expected)
    {
        var probe = new FakeVolumeProbe((BuildVolumeData(), error), (BuildUsn(), 0u));
        var fact = NtfsVolumeFactsService.Collect(At, probe, out var driver).Single(f => f.Key == NtfsVolumeFactsService.MftKey);
        Assert.Null(driver); Assert.Equal(expected, fact.Availability); Assert.Null(fact.NumericValue); Assert.Equal("", fact.Value);
    }

    [Fact]
    public void ZeroMftLengthAndAFullyFreeVolumeRemainKnownZeros()
    {
        byte[] data = BuildVolumeData(); BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(56), 0);
        BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(24), 1000);
        var probe = new FakeVolumeProbe((data, 0u), (BuildUsn(), 0u));
        var fact = NtfsVolumeFactsService.Collect(At, probe, out var driver).Single(f => f.Key == NtfsVolumeFactsService.MftKey);
        Assert.NotNull(driver); Assert.Equal(FactAvailability.Present, fact.Availability); Assert.Equal(0d, fact.NumericValue);
        Assert.Contains("已用 0.0%", fact.Value); Assert.Contains("記錄數≈0", fact.Value);
    }

    [Theory]
    [InlineData(4096000L, true)] [InlineData(4096001L, false)]
    public void NativeMftLengthCannotExceedTheVolumeCapacity(long length, bool accepted)
    {
        byte[] data = BuildVolumeData(); BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(56), length);
        var probe = new FakeVolumeProbe((data, 0u), (BuildUsn(), 0u));
        var fact = NtfsVolumeFactsService.Collect(At, probe, out var driver).Single(f => f.Key == NtfsVolumeFactsService.MftKey);
        Assert.Equal(accepted ? FactAvailability.Present : FactAvailability.ReadError, fact.Availability);
        Assert.Equal(accepted, driver is not null);
        if (!accepted) { Assert.Null(fact.NumericValue); Assert.Contains("超過卷冊容量", fact.UnavailableReason); }
    }

    [Fact]
    public void NativeMftValidationAvoidsOverflowForLargeSignedLengthsAndCapacities()
    {
        var data = NtfsVolumeDecoder.ParseVolumeData(BuildVolumeData())! with
        { NumberSectors = long.MaxValue, TotalClusters = long.MaxValue / 8, FreeClusters = 0, MftValidDataLength = long.MaxValue, BytesPerFileRecordSegment = 512 };
        Assert.Null(NtfsVolumeDecoder.VolumeDataIssue(data)); Assert.Equal(long.MaxValue / 512, NtfsVolumeDecoder.EstimateRecords(data));
    }
}

public class NtfsVolumeProbeTests
{
    [Theory]
    [InlineData(@"D:\Windows\System32", "D:")] [InlineData(@"x:\Windows", "X:")] [InlineData("c:/Windows/System32", "C:")]
    [InlineData(@"C:\", "C:")] [InlineData(@"C:Windows", null)] [InlineData(@"Windows\System32", null)]
    [InlineData(null, null)] [InlineData("", null)] [InlineData(" ", null)]
    [InlineData(@"\\server\share\Windows", null)] [InlineData("/Windows/System32", null)]
    [InlineData(@"1:\Windows", null)] [InlineData(@"\\?\D:\Windows", null)] [InlineData("C:\\Win\0dows", null)]
    public void SystemDriveParsingRequiresAnAbsoluteLocalDriveInsteadOfGuessingC(string? directory, string? expected)
    {
        Assert.Equal(expected, SystemVolumeProbe.SystemDriveLetter(directory));
    }

    [Fact]
    public void AnUnresolvedVolumePathNeverOpensOrQueriesAndPublishesUnknown()
    {
        var probe = new SystemVolumeProbe(_ => throw new InvalidOperationException("Must not open"),
            (SafeFileHandle _, uint _, byte[] _, out uint returned) => throw new InvalidOperationException("Must not query"),
            () => throw new InvalidOperationException("No Win32 call occurred"), resolvePath: () => null);
        var result = probe.Query(0x90064, 96); Assert.True(result.TargetUnknown); Assert.Equal(0u, result.Error); Assert.Null(result.Data);
        var facts = NtfsVolumeFactsService.Collect(DateTimeOffset.UnixEpoch, probe, out var driver); Assert.Null(driver);
        Assert.All(facts, f =>
        { Assert.Equal(FactAvailability.Unknown, f.Availability); Assert.Null(f.NumericValue); Assert.Contains("尚未確認", f.Value); Assert.Contains("未呼叫CreateFileW", f.UnavailableReason); Assert.DoesNotContain("Win32 錯誤 0", f.UnavailableReason); });
    }

    [Fact]
    public void AResolvedNonCVolumePathReachesTheFsctlOpenBoundaryUnchanged()
    {
        using var handle = new SafeFileHandle(new IntPtr(123), ownsHandle: false); string? opened = null;
        var probe = new SystemVolumeProbe(path => { opened = path; return handle; },
            (SafeFileHandle _, uint _, byte[] _, out uint returned) => { returned = 96; return true; }, () => 0, resolvePath: () => @"\\.\D:");
        var result = probe.Query(0x90064, 96); Assert.Equal(@"\\.\D:", opened); Assert.NotNull(result.Data); Assert.Null(result.FailureReason); Assert.True(handle.IsClosed);
    }

    [Fact]
    public void AFailedFsctlWithoutAnErrorCodeRetainsItsFailureStage()
    {
        using var handle = new SafeFileHandle(new IntPtr(123), ownsHandle: false);
        var probe = new SystemVolumeProbe(_ => handle,
            (SafeFileHandle _, uint _, byte[] _, out uint returned) => { returned = 0; return false; }, () => 0);
        var result = probe.Query(0x90064, 96); Assert.False(result.TargetUnknown); Assert.Contains("DeviceIoControl", result.FailureReason);
        var facts = NtfsVolumeFactsService.Collect(DateTimeOffset.UnixEpoch, new ResultProbe(_ => result), out var driver); Assert.Null(driver);
        Assert.All(facts, f =>
        { Assert.Equal(FactAvailability.ReadError, f.Availability); Assert.Null(f.NumericValue); Assert.Contains("DeviceIoControl", f.UnavailableReason); Assert.DoesNotContain("Win32 錯誤 0", f.UnavailableReason); });
    }

    [Fact]
    public void AFailedVolumeOpenWithoutAnErrorCodeKeepsTheOpeningFailure()
    {
        using var handle = new SafeFileHandle(new IntPtr(-1), ownsHandle: false);
        var probe = new SystemVolumeProbe(_ => handle,
            (SafeFileHandle _, uint _, byte[] _, out uint returned) => throw new InvalidOperationException("Must not query"), () => 0);
        var result = probe.Query(0x90064, 96); Assert.False(result.TargetUnknown); Assert.Equal(0u, result.Error);
        Assert.Contains("CreateFileW", result.FailureReason); Assert.True(handle.IsClosed);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void DeclaredVolumeFailureCannotBeOverriddenByFullMftOrUsnData(bool targetUnknown)
    {
        var probe = new ResultProbe(code => new VolumeProbeResult(code == SystemVolumeProbe.FsctlGetNtfsVolumeData
            ? NtfsVolumeFactsTests.BuildVolumeData() : NtfsVolumeDecoderTests.BuildUsn(1), 0, "declared failure", targetUnknown));
        var facts = NtfsVolumeFactsService.Collect(DateTimeOffset.UnixEpoch, probe, out var driver); Assert.Null(driver);
        Assert.All(facts, f =>
        { Assert.Equal(targetUnknown ? FactAvailability.Unknown : FactAvailability.ReadError, f.Availability); Assert.Null(f.NumericValue); Assert.Contains("declared failure", f.UnavailableReason); });
    }

    [Theory]
    [InlineData(5u, FactAvailability.InsufficientPrivilege)] [InlineData(87u, FactAvailability.ReadError)]
    [InlineData(1178u, FactAvailability.ReadError)] [InlineData(1179u, FactAvailability.NotApplicable)]
    public void ACompleteUsnBufferCannotOverrideItsNativeError(uint error, FactAvailability expected)
    {
        var probe = new FakeVolumeProbe((NtfsVolumeFactsTests.BuildVolumeData(), 0u), (NtfsVolumeDecoderTests.BuildUsn(1), error));
        var fact = NtfsVolumeFactsService.Collect(DateTimeOffset.UnixEpoch, probe).Single(f => f.Key == NtfsVolumeFactsService.UsnKey);
        Assert.Equal(expected, fact.Availability); Assert.Null(fact.NumericValue); Assert.DoesNotContain("啟用（V1）", fact.Value);
    }

    private sealed class ResultProbe(Func<uint, VolumeProbeResult> read) : IVolumeProbe
    {
        public VolumeProbeResult Query(uint fsctl, uint minOutputBytes) => read(fsctl);
    }

    [Fact]
    public void VolumeQueryPreservesAllNativeHandleBitsAndClosesAfterSuccess()
    {
        IntPtr value = IntPtr.Size == 8 ? new IntPtr(0x1234_5678_8765) : new IntPtr(0x1234);
        using var handle = new SafeFileHandle(value, ownsHandle: false); string? path = null;
        var probe = new SystemVolumeProbe(p => { path = p; return handle; },
            (SafeFileHandle actual, uint code, byte[] data, out uint returned) =>
            {
                Assert.Equal(value, actual.DangerousGetHandle()); Assert.False(actual.IsClosed);
                Assert.Equal(0x90064u, code); Assert.Equal(256, data.Length); data[0] = 42; returned = 96; return true;
            }, () => throw new InvalidOperationException("Success must not inspect last error"));
        var result = probe.Query(SystemVolumeProbe.FsctlGetNtfsVolumeData, 96);
        Assert.Equal(SystemVolumeProbe.SystemVolume, path); Assert.Equal(0u, result.Error);
        Assert.Equal(96, result.Data!.Length); Assert.Equal(42, result.Data[0]); Assert.True(handle.IsClosed);
    }

    [Theory]
    [InlineData(5)] [InlineData(87)]
    public void VolumeQueryFailurePreservesErrorAndDiscardsPartialBuffer(int error)
    {
        using var handle = new SafeFileHandle(new IntPtr(123), ownsHandle: false);
        var probe = new SystemVolumeProbe(_ => handle,
            (SafeFileHandle _, uint _, byte[] data, out uint returned) => { data[0] = 42; returned = 96; return false; }, () => error);
        var result = probe.Query(0x90064, 96);
        Assert.Null(result.Data); Assert.Equal((uint)error, result.Error); Assert.True(handle.IsClosed);
    }

    [Fact]
    public void InvalidVolumeHandleDoesNotReachDeviceIoControl()
    {
        using var handle = new SafeFileHandle(new IntPtr(-1), ownsHandle: false);
        var probe = new SystemVolumeProbe(_ => handle,
            (SafeFileHandle _, uint _, byte[] _, out uint returned) => throw new InvalidOperationException("Must not query invalid handle"), () => 5);
        var result = probe.Query(0x90064, 96); Assert.Null(result.Data); Assert.Equal(5u, result.Error); Assert.True(handle.IsClosed);
    }

    [Theory]
    [InlineData(0u)] [InlineData(55u)] [InlineData(95u)] [InlineData(96u)] [InlineData(256u)]
    public void ShortVolumeSuccessReturnsOnlyTheReportedBytes(uint count)
    {
        using var handle = new SafeFileHandle(new IntPtr(123), ownsHandle: false);
        var probe = new SystemVolumeProbe(_ => handle,
            (SafeFileHandle _, uint _, byte[] _, out uint returned) => { returned = count; return true; }, () => 5);
        var result = probe.Query(0x90064, 96);
        Assert.Equal((int)count, result.Data!.Length); Assert.Equal(0u, result.Error); Assert.True(handle.IsClosed);
    }

    [Theory]
    [InlineData(257u)] [InlineData(uint.MaxValue)]
    public void VolumeSuccessWithImpossibleByteCountIsReadError(uint count)
    {
        using var handle = new SafeFileHandle(new IntPtr(123), ownsHandle: false);
        var probe = new SystemVolumeProbe(_ => handle,
            (SafeFileHandle _, uint _, byte[] _, out uint returned) => { returned = count; return true; }, () => 5);
        var result = probe.Query(0x90064, 96);
        Assert.Null(result.Data); Assert.Equal(13u, result.Error); Assert.True(handle.IsClosed);
    }

    [Fact]
    public void NativeQueryExceptionStillClosesTheVolumeHandle()
    {
        using var handle = new SafeFileHandle(new IntPtr(123), ownsHandle: false);
        var probe = new SystemVolumeProbe(_ => handle,
            (SafeFileHandle _, uint _, byte[] _, out uint returned) => throw new InvalidOperationException("Injected"), () => 5);
        Assert.Throws<InvalidOperationException>(() => probe.Query(0x90064, 96)); Assert.True(handle.IsClosed);
    }

    [Theory]
    [InlineData(65537u)] [InlineData(uint.MaxValue)]
    public void ExcessiveOutputBudgetIsRejectedBeforeOpeningAVolume(uint budget)
    {
        var probe = new SystemVolumeProbe(_ => throw new InvalidOperationException("Must not open"),
            (SafeFileHandle _, uint _, byte[] _, out uint returned) => throw new InvalidOperationException("Must not query"), () => 5);
        Assert.Throws<ArgumentOutOfRangeException>(() => probe.Query(0x90064, budget));
    }
}

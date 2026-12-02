using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using XinSpect;

namespace XinSpect.Tests;

/// <summary>標準 FPDT pointer wire 格式與 payload 可見性；不從主表或實體位址捏造 POST 秒數。</summary>
public class AcpiFpdtFactsTests
{
    private static readonly DateTimeOffset At = new(2026, 10, 14, 12, 0, 0, TimeSpan.Zero);

    private static void FixChecksum(byte[] table)
    {
        table[9] = 0;
        uint declared = BinaryPrimitives.ReadUInt32LittleEndian(table.AsSpan(4, 4));
        int length = declared <= table.Length ? (int)declared : table.Length;
        int sum = 0;
        for (int i = 0; i < length; i++) sum += table[i];
        table[9] = unchecked((byte)-sum);
    }

    private static byte[] Header(string signature, int length)
    {
        byte[] table = new byte[length];
        System.Text.Encoding.ASCII.GetBytes(signature).CopyTo(table, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(4, 4), (uint)length);
        table[8] = 1;
        FixChecksum(table);
        return table;
    }

    // Independent standard wire record: type u16=0, length u8=16, revision=1,
    // reserved4, physical FBPT address u64=0x12345000. It contains no timestamps.
    private static byte[] BootPointer() =>
        [0x00, 0x00, 0x10, 0x01, 0x00, 0x00, 0x00, 0x00,
         0x00, 0x50, 0x34, 0x12, 0x00, 0x00, 0x00, 0x00];

    private static byte[] S3Pointer() =>
        [0x01, 0x00, 0x10, 0x01, 0x00, 0x00, 0x00, 0x00,
         0x00, 0x80, 0x67, 0x45, 0x00, 0x00, 0x00, 0x00];

    private static byte[] FpdtWire(params byte[][] records)
    {
        byte[] table = Header("FPDT", 36 + records.Sum(r => r.Length));
        int offset = 36;
        foreach (byte[] record in records)
        {
            record.CopyTo(table, offset);
            offset += record.Length;
        }
        FixChecksum(table);
        return table;
    }

    // The old nonstandard inline fixture is retained only as a negative control.
    private static byte[] LegacyInlineFpdt()
    {
        byte[] table = Header("FPDT", 100);
        System.Text.Encoding.ASCII.GetBytes("FBPT").CopyTo(table, 36);
        BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(40, 4), 64);
        table[44] = 1;
        BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(52, 4), 1);
        BinaryPrimitives.WriteInt64LittleEndian(table.AsSpan(60, 8), 10_000_000);
        BinaryPrimitives.WriteInt64LittleEndian(table.AsSpan(68, 8), 35_000_000);
        BinaryPrimitives.WriteInt64LittleEndian(table.AsSpan(84, 8), 38_000_000);
        BinaryPrimitives.WriteInt64LittleEndian(table.AsSpan(92, 8), 40_000_000);
        FixChecksum(table);
        return table;
    }

    private sealed class FakeAcpi : IAcpiTableSource
    {
        private readonly byte[]? _table;
        private readonly string? _reason;
        private readonly bool _unavailableAfterRead;
        private bool _available;

        public FakeAcpi(byte[]? table, bool available = true, string? reason = null,
            bool unavailableAfterRead = false)
        {
            _table = table;
            _available = available;
            _reason = reason;
            _unavailableAfterRead = unavailableAfterRead;
        }

        public bool Available => _available;
        public string? UnavailableReason => _reason;
        public IReadOnlyList<byte[]> ReadAll()
        {
            IReadOnlyList<byte[]> tables = _table is null ? [] : [_table];
            if (_unavailableAfterRead) _available = false;
            return tables;
        }
    }

    [Fact]
    public void 解碼_真實BootPointer只辨識階段不捏造秒數()
    {
        byte[] table = FpdtWire(BootPointer());
        Assert.Equal(52, table.Length);
        Assert.True(AcpiTable.TryParseHeader(table, out var header));
        Assert.True(header.ChecksumValid);
        var phase = Assert.Single(AcpiFpdtFactsService.Decode(table));
        Assert.Equal("Firmware Basic Boot", phase.Phase);
        Assert.Null(phase.FirmwareSeconds);
    }

    [Fact]
    public void 事實_BootPointer目標Payload不可見不能說不存在()
    {
        var f = AcpiFpdtFactsService.Collect(new FakeAcpi(FpdtWire(BootPointer())), At);
        Assert.Equal(AcpiFpdtFactsService.PostKey, f.Key);
        Assert.Equal(FactAvailability.NotSupported, f.Availability);
        Assert.Equal(FactTrustLevel.Unknown, f.Trust);
        Assert.Null(f.NumericValue);
        Assert.Equal("", f.Value);
        Assert.Contains("已提供 Firmware Basic Boot pointer", f.UnavailableReason);
        Assert.Contains("IAcpiTableSource", f.UnavailableReason);
        Assert.Contains("FBPT payload", f.UnavailableReason);
        Assert.Contains("未解參照", f.UnavailableReason);
        Assert.Contains("不以 0 秒代替", f.UnavailableReason);
        Assert.DoesNotContain("沒有可解讀的 Basic Boot", f.UnavailableReason);
        Assert.DoesNotContain("可能只有 S3", f.UnavailableReason);
        Assert.Contains("是不同的量測點", f.UnavailableReason);
        Assert.Contains("不定義「幾秒才算慢」", f.UnavailableReason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void 事實_多筆Pointer與未知Record依長度走訪不漏Boot(bool bootFirst)
    {
        byte[] unknown = [0xFF, 0x7F, 0x04, 0x01];
        byte[] table = bootFirst
            ? FpdtWire(BootPointer(), unknown, S3Pointer())
            : FpdtWire(S3Pointer(), unknown, BootPointer());
        Assert.Single(AcpiFpdtFactsService.Decode(table));
        var f = AcpiFpdtFactsService.Collect(new FakeAcpi(table), At);
        Assert.Equal(FactAvailability.NotSupported, f.Availability);
        Assert.Null(f.NumericValue);
        Assert.Contains("已提供 Firmware Basic Boot pointer", f.UnavailableReason);
    }

    [Fact]
    public void 事實_只有S3Pointer明列種類而不冒充BootPayload()
    {
        byte[] table = FpdtWire(S3Pointer());
        Assert.Empty(AcpiFpdtFactsService.Decode(table));
        var f = AcpiFpdtFactsService.Collect(new FakeAcpi(table), At);
        Assert.Equal(FactAvailability.NotApplicable, f.Availability);
        Assert.Null(f.NumericValue);
        Assert.Contains("只有 S3 Performance Table pointer", f.UnavailableReason);
        Assert.Contains("未列 Basic Boot pointer", f.UnavailableReason);
    }

    [Fact]
    public void 事實_未知Record不猜成缺Boot紀錄()
    {
        byte[] table = FpdtWire(new byte[] { 0xFF, 0x7F, 0x04, 0x01 });
        var f = AcpiFpdtFactsService.Collect(new FakeAcpi(table), At);
        Assert.Equal(FactAvailability.NotSupported, f.Availability);
        Assert.Null(f.NumericValue);
        Assert.Contains("未識別", f.UnavailableReason);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(35)]
    public void 事實_FPDT簽章在但主表截斷不是缺席(int actualLength)
    {
        byte[] table = FpdtWire(BootPointer());
        Array.Resize(ref table, actualLength);
        Assert.Empty(AcpiFpdtFactsService.Decode(table));
        var f = AcpiFpdtFactsService.Collect(new FakeAcpi(table), At);
        Assert.Equal(FactAvailability.ReadError, f.Availability);
        Assert.Null(f.NumericValue);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(35u)]
    [InlineData(37u)]
    [InlineData(51u)]
    [InlineData(53u)]
    [InlineData(uint.MaxValue)]
    public void 事實_宣告表界限不足或超出時不從Array尾巴補紀錄(uint declaredLength)
    {
        byte[] table = FpdtWire(BootPointer());
        BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(4, 4), declaredLength);
        FixChecksum(table);
        var f = AcpiFpdtFactsService.Collect(new FakeAcpi(table), At);
        Assert.Equal(FactAvailability.ReadError, f.Availability);
        Assert.Null(f.NumericValue);
        Assert.Empty(AcpiFpdtFactsService.Decode(table));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 3)]
    [InlineData(0, 15)]
    [InlineData(0, 17)]
    [InlineData(1, 15)]
    public void 事實_Record長度無法容納固定Pointer時如實拒解(int type, int recordLength)
    {
        byte[] table = FpdtWire(BootPointer());
        BinaryPrimitives.WriteUInt16LittleEndian(table.AsSpan(36, 2), (ushort)type);
        table[38] = (byte)recordLength;
        FixChecksum(table);
        Assert.True(AcpiTable.TryParseHeader(table, out var header));
        Assert.True(header.ChecksumValid);
        var f = AcpiFpdtFactsService.Collect(new FakeAcpi(table), At);
        Assert.Equal(FactAvailability.ReadError, f.Availability);
        Assert.Null(f.NumericValue);
        Assert.Empty(AcpiFpdtFactsService.Decode(table));
    }

    [Fact]
    public void 事實_完整BootPointer不能掩蓋尾端殘段()
    {
        byte[] table = FpdtWire(BootPointer(), [0x00, 0x00, 0x10]);
        var f = AcpiFpdtFactsService.Collect(new FakeAcpi(table), At);
        Assert.Equal(FactAvailability.ReadError, f.Availability);
        Assert.Contains("尾端不足 4B", f.UnavailableReason);
        Assert.Null(f.NumericValue);
        Assert.Empty(AcpiFpdtFactsService.Decode(table));
    }

    [Fact]
    public void 事實_宣告主表尾端以外的Pointer不算可見()
    {
        byte[] table = FpdtWire(BootPointer());
        BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(4, 4), 36);
        FixChecksum(table);
        Assert.Empty(AcpiFpdtFactsService.Decode(table));
        var f = AcpiFpdtFactsService.Collect(new FakeAcpi(table), At);
        Assert.Equal(FactAvailability.NotApplicable, f.Availability);
        Assert.Contains("宣告範圍沒有 pointer records", f.UnavailableReason);
        Assert.Null(f.NumericValue);
    }

    [Fact]
    public void 事實_舊版假的InlineFBPT不能再產出成功時長()
    {
        byte[] table = LegacyInlineFpdt();
        Assert.Empty(AcpiFpdtFactsService.Decode(table));
        var f = AcpiFpdtFactsService.Collect(new FakeAcpi(table), At);
        Assert.Equal(FactAvailability.ReadError, f.Availability);
        Assert.Null(f.NumericValue);
        Assert.Equal("", f.Value);
    }

    [Fact]
    public void 解碼_不是FPDT簽章回空()
        => Assert.Empty(AcpiFpdtFactsService.Decode(Header("DSDT", 36)));

    [Fact]
    public void 解碼_null或過短回空()
    {
        Assert.Empty(AcpiFpdtFactsService.Decode(null));
        Assert.Empty(AcpiFpdtFactsService.Decode(new byte[4]));
    }

    [Fact]
    public void 事實_校驗和錯誤不能用合法Pointer前綴掩蓋()
    {
        byte[] table = FpdtWire(BootPointer());
        table[9] ^= 1;
        var f = AcpiFpdtFactsService.Collect(new FakeAcpi(table), At);
        Assert.Equal(FactAvailability.ReadError, f.Availability);
        Assert.Contains("校驗和", f.UnavailableReason);
        Assert.Null(f.NumericValue);
    }

    [Fact]
    public void 事實_沒有FPDT表是不適用不是零秒()
    {
        var acpi = new FakeAcpi(Header("DSDT", 36));
        var f = AcpiFpdtFactsService.Collect(acpi, At);
        Assert.Equal(FactAvailability.NotApplicable, f.Availability);
        Assert.Contains("不是 0 秒", f.UnavailableReason);
        Assert.Contains("天差地別", f.UnavailableReason);
        Assert.Equal("", f.Value);
    }

    [Fact]
    public void 事實_表在但沒有BasicBoot紀錄也是不適用()
    {
        var acpi = new FakeAcpi(Header("FPDT", 36));
        var f = AcpiFpdtFactsService.Collect(acpi, At);
        Assert.Equal(FactAvailability.NotApplicable, f.Availability);
        Assert.Contains("缺席就不出值", f.UnavailableReason);
    }

    [Fact]
    public void 事實_來源不可用是權限態並帶原因()
    {
        var acpi = new FakeAcpi(null, available: false, reason: "需要管理員權限");
        var f = AcpiFpdtFactsService.Collect(acpi, At);
        Assert.Equal(FactAvailability.InsufficientPrivilege, f.Availability);
        Assert.Contains("需要管理員權限", f.UnavailableReason);
    }

    [Fact]
    public void 事實_ACPI列舉後失敗_標ReadError而不是缺FPDT並保留原因()
    {
        const string reason = "FPDT 列舉完成後來源讀取失敗";
        var acpi = new FakeAcpi(null, reason: reason, unavailableAfterRead: true);
        Assert.True(acpi.Available);

        var f = AcpiFpdtFactsService.Collect(acpi, At);

        Assert.Equal(FactAvailability.ReadError, f.Availability);
        Assert.Contains(reason, f.UnavailableReason);
        Assert.Equal("", f.Value);
        Assert.False(acpi.Available);
    }
}

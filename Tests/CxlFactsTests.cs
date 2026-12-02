using System.Buffers.Binary;
using Xunit;

namespace XinSpect.Tests;

/// <summary>依 ACPICA acpi_cedt_cfmws 與 Linux eiw_to_ways 建立 managed fixtures，不讀韌體或原生記憶體。</summary>
public class CxlFactsTests
{
    private static readonly DateTimeOffset At = new(2026, 10, 3, 0, 0, 0, TimeSpan.Zero);
    private const ulong BaseHpa = 0x1000_0000_0000;
    private const ulong WindowSize = 0x40_0000_0000;

    private static byte[] Cedt(ulong baseHpa, ulong windowSize, byte encodedWays, int targetCount = 1) =>
        Table(Cfmws(baseHpa, windowSize, encodedWays, targetCount));

    // 固定部分 36 bytes；路數預期由測試明列，不在 fixture 重複 decoder 的映射。
    private static byte[] Cfmws(ulong baseHpa, ulong windowSize, byte encodedWays, int targetCount)
    {
        var record = new byte[36 + targetCount * 4];
        record[0] = 1; // CFMWS，非 Type 0 CHBS
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(2, 2), (ushort)record.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(8, 8), baseHpa);
        BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(16, 8), windowSize);
        record[24] = encodedWays;
        record[25] = 0; // modulo arithmetic
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(28, 4), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(32, 2), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(34, 2), 0x1234);
        for (int i = 0; i < targetCount; i++)
            BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(36 + i * 4, 4), (uint)(0x12340000 + i));
        return record;
    }

    private static byte[] Chbs()
    {
        var record = new byte[32];
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(2, 2), 32);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(4, 4), 0x12340000);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(8, 4), 1); // CHBS 才有 cxl_version
        BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(16, 8), 0x8000_0000);
        BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(24, 8), 0x10000);
        return record;
    }

    private static byte[] Table(params byte[][] records)
    {
        var cedt = new byte[36 + records.Sum(r => r.Length)];
        "CEDT"u8.CopyTo(cedt);
        BinaryPrimitives.WriteUInt32LittleEndian(cedt.AsSpan(4, 4), (uint)cedt.Length);
        cedt[8] = 1;
        int offset = 36;
        foreach (byte[] record in records)
        {
            record.CopyTo(cedt, offset);
            offset += record.Length;
        }
        cedt[9] = (byte)((256 - cedt.Aggregate(0, (sum, b) => sum + b) % 256) % 256);
        return cedt;
    }

    private sealed class FakeAcpi(params byte[][] tables) : IAcpiTableSource
    {
        public int ReadCount { get; private set; }
        public bool Available => true;
        public string? UnavailableReason => null;
        public IReadOnlyList<byte[]> ReadAll() { ReadCount++; return tables; }
    }

    [Fact]
    public void CEDT解碼_CFMWS逐欄位釘值()
    {
        byte[] table = Cedt(BaseHpa, WindowSize, 0);
        Assert.True(AcpiTable.TryParseHeader(table, out var header));
        Assert.True(header.ChecksumValid);
        var w = Assert.Single(CedtDecoder.DecodeCfmws(table, out string? reason));
        Assert.Null(reason);
        Assert.Equal(BaseHpa, w.BaseHpa);
        Assert.Equal(WindowSize, w.WindowSize);
        Assert.Equal(1u, w.InterleaveWays);
    }

    [Fact]
    public void CEDT解碼_過短與壞記錄長度不越界()
    {
        Assert.Empty(CedtDecoder.DecodeCfmws(new byte[38]));
        byte[] record = new byte[8];
        record[0] = 1;
        record[2] = 3;
        Assert.Empty(CedtDecoder.DecodeCfmws(Table(record), out string? reason));
        Assert.Contains("子表長度", reason);
    }

    [Fact]
    public void CXL事實_有CEDT解窗口_無CEDT標不適用()
    {
        var source = new FakeAcpi(Cedt(BaseHpa, WindowSize, 0));
        var present = CxlFactsService.Collect(At, source);
        Assert.Equal(1, source.ReadCount);
        var count = Assert.Single(present, f => f.Key == "cxl.cfmws.count");
        Assert.Equal(1d, count.NumericValue);
        Assert.Equal(FactTrustLevel.Reported, count.Trust);
        var w = Assert.Single(present, f => f.Key == "cxl.cfmws.0");
        Assert.Equal(FactAvailability.Present, w.Availability);
        Assert.Equal(FactTrustLevel.Reported, w.Trust);
        Assert.Equal((double)WindowSize, w.NumericValue);
        Assert.Equal(At, w.MeasuredAtUtc);
        Assert.Contains("0x100000000000", w.Value);
        Assert.Contains("256 GiB", w.Value);
        Assert.Contains("交叉 1 路", w.Value);
        Assert.Contains("韌體宣告", w.Source);
        Assert.Contains("不代表裝置在線或實測容量", w.Source);
        Assert.DoesNotContain("HwSuppVer", w.Value);

        var na = Assert.Single(CxlFactsService.Collect(At, new FakeAcpi()));
        Assert.Equal(FactAvailability.NotApplicable, na.Availability);
        Assert.Null(na.NumericValue);
        Assert.Contains("沒有 CEDT", na.UnavailableReason);
    }

    [Fact]
    public void CXL事實_ACPI列舉後來源失效標ReadError()
    {
        const string reason = "CEDT 列舉完成後來源失效";
        var facts = CxlFactsService.Collect(At,
            new ChangingAcpiTableSource(reason, true, Cedt(BaseHpa, WindowSize, 0)));

        var fact = Assert.Single(facts);
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Contains(reason, fact.UnavailableReason);
    }

    [Theory]
    [InlineData((byte)0, 1u)]
    [InlineData((byte)1, 2u)]
    [InlineData((byte)2, 4u)]
    [InlineData((byte)3, 8u)]
    [InlineData((byte)4, 16u)]
    [InlineData((byte)8, 3u)]
    [InlineData((byte)9, 6u)]
    [InlineData((byte)10, 12u)]
    public void Encoded_interleave_ways_are_decoded_with_the_required_targets(byte encoded, uint expectedWays)
    {
        var w = Assert.Single(CedtDecoder.DecodeCfmws(Cedt(BaseHpa, WindowSize, encoded, (int)expectedWays), out string? reason));
        Assert.Null(reason);
        Assert.Equal(expectedWays, w.InterleaveWays);
        Assert.Equal(BaseHpa, w.BaseHpa);
        Assert.Equal(WindowSize, w.WindowSize);
    }

    [Theory]
    [InlineData((byte)5)]
    [InlineData((byte)7)]
    [InlineData((byte)11)]
    [InlineData(byte.MaxValue)]
    public void Unknown_interleave_encoding_is_unavailable_instead_of_a_successful_zero_count(byte encoded)
    {
        byte[] table = Cedt(BaseHpa, WindowSize, encoded);
        Assert.Empty(CedtDecoder.DecodeCfmws(table, out string? reason));
        Assert.Contains($"0x{encoded:X2}", reason);
        Assert.Contains("未支援", reason);
        AssertUnavailableTable(table, "Interleave Ways");
    }

    [Theory]
    [InlineData((byte)0, 0)]
    [InlineData((byte)1, 1)]
    [InlineData((byte)4, 15)]
    [InlineData((byte)8, 2)]
    [InlineData((byte)10, 11)]
    public void A_CFMWS_requires_one_complete_target_UID_per_decoded_way(byte encoded, int presentTargets)
    {
        byte[] table = Cedt(BaseHpa, WindowSize, encoded, presentTargets);
        Assert.Empty(CedtDecoder.DecodeCfmws(table, out string? reason));
        Assert.Contains("目標 UID 陣列截斷", reason);
        AssertUnavailableTable(table, "目標 UID");
    }

    [Theory]
    [InlineData(4)]
    [InlineData(35)]
    public void A_CFMWS_requires_its_complete_fixed_layout(int length)
    {
        var record = new byte[length];
        record[0] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(2, 2), (ushort)length);
        AssertUnavailableTable(Table(record), "固定欄位截斷");
    }

    [Fact]
    public void Genuine_type_zero_CHBS_is_not_decoded_as_a_window()
    {
        byte[] table = Table(Chbs());
        Assert.Empty(CedtDecoder.DecodeCfmws(table, out string? reason));
        Assert.Null(reason);
        var count = Assert.Single(CxlFactsService.Collect(At, new FakeAcpi(table)));
        Assert.Equal(FactAvailability.Present, count.Availability);
        Assert.Equal(FactTrustLevel.Reported, count.Trust);
        Assert.Equal(0d, count.NumericValue);
        Assert.Null(count.UnavailableReason);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CHBS_and_CFMWS_can_be_mixed_in_either_order(bool bridgeFirst)
    {
        byte[] window = Cfmws(BaseHpa, WindowSize, 0, 1);
        byte[] table = bridgeFirst ? Table(Chbs(), window) : Table(window, Chbs());
        var w = Assert.Single(CedtDecoder.DecodeCfmws(table, out string? reason));
        Assert.Null(reason);
        Assert.Equal(BaseHpa, w.BaseHpa);
        Assert.Equal(WindowSize, w.WindowSize);
        Assert.Single(CxlFactsService.Collect(At, new FakeAcpi(table)), f => f.Key == "cxl.cfmws.0");
    }

    [Fact]
    public void Longer_CFMWS_records_are_accepted_after_the_required_target_array()
    {
        var w = Assert.Single(CedtDecoder.DecodeCfmws(Cedt(BaseHpa, WindowSize, 0, targetCount: 2), out string? reason));
        Assert.Null(reason);
        Assert.Equal(1u, w.InterleaveWays);
    }

    [Fact]
    public void A_rejected_later_record_does_not_publish_a_complete_prefix_count()
    {
        byte[] table = Table(Cfmws(BaseHpa, WindowSize, 0, 1), Cfmws(0, 0, 1, 1));
        Assert.Single(CedtDecoder.DecodeCfmws(table, out string? reason));
        Assert.NotNull(reason);
        AssertUnavailableTable(table, "目標 UID");
    }

    [Theory]
    [InlineData(35u)]
    [InlineData(77u)]
    [InlineData(uint.MaxValue)]
    public void Declared_table_length_must_fit_the_managed_buffer(uint length)
    {
        byte[] table = Cedt(BaseHpa, WindowSize, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(4, 4), length);
        AssertUnavailableTable(table, "宣告長度");
    }

    [Fact]
    public void Bytes_after_the_declared_table_are_not_parsed_as_additional_windows()
    {
        byte[] table = Cedt(BaseHpa, WindowSize, 0).Concat(Cfmws(0, 0, 0, 1)).ToArray();
        Assert.Single(CedtDecoder.DecodeCfmws(table, out string? reason));
        Assert.Null(reason);
        Assert.Equal(1d, Assert.Single(CxlFactsService.Collect(At, new FakeAcpi(table)), f => f.Key == "cxl.cfmws.count").NumericValue);
    }

    [Fact]
    public void A_bad_checksum_is_not_a_confirmed_window_declaration()
    {
        byte[] table = Cedt(BaseHpa, WindowSize, 0);
        table[9] ^= 1;
        AssertUnavailableTable(table, "校驗和");
    }

    [Fact]
    public void A_truncated_CEDT_header_is_not_misreported_as_an_absent_table()
    {
        AssertUnavailableTable(Table().Take(35).ToArray(), "通用表頭不足");
    }

    [Fact]
    public void The_legacy_version_member_is_explicitly_obsolete_and_unavailable()
    {
        var member = typeof(CedtCfmws).GetProperty("HwSuppVer");
        Assert.NotNull(member);
        var obsolete = Assert.IsType<ObsoleteAttribute>(Attribute.GetCustomAttribute(member, typeof(ObsoleteAttribute)));
        Assert.Contains("CFMWS 沒有", obsolete.Message);
        Assert.Contains("不可用", obsolete.Message);
        Assert.Contains("不能作版本證據", obsolete.Message);
    }

    private static void AssertUnavailableTable(byte[] table, string reasonPart)
    {
        var source = new FakeAcpi(table);
        var fact = Assert.Single(CxlFactsService.Collect(At, source));
        Assert.Equal(1, source.ReadCount);
        Assert.Equal("cxl.cfmws.count", fact.Key);
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Contains(reasonPart, fact.UnavailableReason);
        Assert.DoesNotContain("本筆原本帶了數字", fact.UnavailableReason ?? "");
    }
}

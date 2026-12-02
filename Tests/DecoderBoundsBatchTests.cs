using System;
using System.Buffers.Binary;
using System.Linq;
using System.Text;
using Xunit;
using XinSpect;

namespace XinSpect.Tests;

/// <summary>合成 binary fixtures：巨大欄位不能繞過界線，正常值與已驗證前綴維持原契約。</summary>
public sealed class DecoderBoundsBatchTests
{
    private static readonly DateTimeOffset Stamp = new(2020, 3, 1, 0, 0, 0, TimeSpan.Zero);
    private const string EncodedPath = @"\??\C:\bounds.exe";
    private const string NormalizedPath = @"C:\bounds.exe";

    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(int.MaxValue - 1)]
    [InlineData(9)]
    [InlineData(3)]
    public void Win10_invalid_data_length_is_truncated_without_wrapping(int declaredDataBytes)
    {
        byte[] raw = Win10(out int lengthOffset);
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(lengthOffset, 4), declaredDataBytes);
        var result = AppCompatCacheDecoder.Parse(raw);
        Assert.NotNull(result);
        Assert.Equal("Win10/Server2016+", result.Format);
        Assert.Equal(1, result.DeclaredCount);
        Assert.Empty(result.Entries);
        Assert.Equal(8, result.UnparsedTailBytes);
        Assert.Equal("條目在資料區截斷", result.TruncatedReason);
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(8, false)]
    public void Win10_exact_end_payload_preserves_path_time_and_execution_flag(int dataBytes, bool executed)
    {
        var result = AppCompatCacheDecoder.Parse(Win10(out _, dataBytes, executed));
        Assert.NotNull(result);
        var entry = Assert.Single(result.Entries);
        Assert.Equal(NormalizedPath, entry.Path);
        Assert.Equal(Stamp, entry.LastModifiedUtc);
        Assert.Equal(executed, entry.Executed);
        Assert.Equal(0, entry.Position);
        Assert.Equal(1, result.DeclaredCount);
        Assert.Equal(0, result.UnparsedTailBytes);
        Assert.Null(result.TruncatedReason);
    }

    [Fact]
    public void Win10_malformed_second_record_retains_only_the_verified_first_record()
    {
        byte[] first = Win10(out _);
        byte[] second = Win10(out int lengthOffset);
        BinaryPrimitives.WriteInt32LittleEndian(second.AsSpan(lengthOffset, 4), int.MaxValue);
        byte[] raw = first.Concat(second.Skip(AppCompatCacheDecoder.Win10RecordsOffset)).ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(0x28, 4), 2);
        var result = AppCompatCacheDecoder.Parse(raw);
        Assert.NotNull(result);
        Assert.Equal(2, result.DeclaredCount);
        Assert.Equal(NormalizedPath, Assert.Single(result.Entries).Path);
        Assert.Equal(8, result.UnparsedTailBytes);
        Assert.Equal("條目在資料區截斷", result.TruncatedReason);
    }

    [Theory]
    [InlineData(long.MaxValue)]
    [InlineData(long.MaxValue - 1)]
    [InlineData(177L)]
    [InlineData(-1L)]
    public void Win7_absolute_path_offset_is_validated_before_narrowing(long pathOffset)
    {
        byte[] raw = Win7();
        BinaryPrimitives.WriteInt64LittleEndian(raw.AsSpan(128 + 8, 8), pathOffset);
        var result = AppCompatCacheDecoder.Parse(raw);
        Assert.NotNull(result);
        Assert.Equal("Win7x64/2008R2", result.Format);
        Assert.Equal(1, result.DeclaredCount);
        Assert.Empty(result.Entries);
        Assert.Equal(raw.Length - 176, result.UnparsedTailBytes);
        Assert.Contains("超出值邊界", result.TruncatedReason);
        Assert.Contains("前面已驗證的 0 條", result.TruncatedReason);
    }

    [Fact]
    public void Win7_path_ending_exactly_at_buffer_end_preserves_existing_fields_and_tail_semantics()
    {
        byte[] raw = Win7();
        var result = AppCompatCacheDecoder.Parse(raw);
        Assert.NotNull(result);
        var entry = Assert.Single(result.Entries);
        Assert.Equal(NormalizedPath, entry.Path);
        Assert.Equal(Stamp, entry.LastModifiedUtc);
        Assert.True(entry.Executed);
        Assert.Equal(0, entry.Position);
        Assert.Equal(1, result.DeclaredCount);
        // Win7 路徑區在固定長度記錄區之外；沿用既有 remaining-tail 呈現，不趁此更動格式契約。
        Assert.Equal(raw.Length - 176, result.UnparsedTailBytes);
        Assert.Contains("未解析", result.TruncatedReason);
    }

    [Theory]
    [InlineData(1u, 0u)]
    [InlineData(27u, 0u)]
    [InlineData(1u, 2147483647u)]
    [InlineData(27u, 2147483647u)]
    [InlineData(76u, 49u)]
    [InlineData(76u, uint.MaxValue)]
    [InlineData(uint.MaxValue, 0u)]
    [InlineData(28u, 1u)]
    public void EFI_rejects_short_lists_and_out_of_list_headers_before_subtraction_or_indexing(uint listSize, uint headerSize)
    {
        byte[] data = SigList(0, 1);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(16, 4), listSize);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(20, 4), headerSize);
        Assert.Empty(EfiSigListDecoder.Decode(data));
        Assert.Empty(EfiSigListDecoder.DecodeSha256Hashes(data));
    }

    [Fact]
    public void EFI_malformed_list_stops_at_the_verified_prefix_without_resynchronizing_into_later_data()
    {
        byte[] malformed = SigList(0, 1, 0x40);
        BinaryPrimitives.WriteUInt32LittleEndian(malformed.AsSpan(16, 4), 27u);
        BinaryPrimitives.WriteUInt32LittleEndian(malformed.AsSpan(20, 4), int.MaxValue);
        byte[] data = SigList(0, 1).Concat(malformed).Concat(SigList(0, 1, 0x70)).ToArray();
        var info = Assert.Single(EfiSigListDecoder.Decode(data));
        Assert.Equal(EfiSigListDecoder.Sha256TypeGuid, info.TypeGuid);
        Assert.Equal(1, info.SignatureCount);
        Assert.Equal(76, info.TotalBytes);
        Assert.Equal(HashText(0x10), Assert.Single(EfiSigListDecoder.DecodeSha256Hashes(data)));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 2)]
    [InlineData(8, 2)]
    public void EFI_valid_header_and_exact_end_signatures_keep_counts_and_lowercase_hashes(int headerBytes, int count)
    {
        byte[] data = SigList(headerBytes, count);
        var info = Assert.Single(EfiSigListDecoder.Decode(data));
        Assert.Equal(EfiSigListDecoder.Sha256TypeGuid, info.TypeGuid);
        Assert.Equal(count, info.SignatureCount);
        Assert.Equal(28 + headerBytes + 48 * count, info.TotalBytes);
        Assert.Equal(Enumerable.Range(0, count).Select(i => HashText(0x10 + i)),
            EfiSigListDecoder.DecodeSha256Hashes(data));
    }

    [Fact]
    public void EFI_non_SHA256_list_keeps_its_summary_but_does_not_add_hashes()
    {
        const string otherType = "99999999-8888-7777-6666-555555555555";
        byte[] data = SigList(0, 1, type: otherType).Concat(SigList(0, 1, 0x30)).ToArray();
        var lists = EfiSigListDecoder.Decode(data);
        Assert.Equal(new[] { otherType, EfiSigListDecoder.Sha256TypeGuid }, lists.Select(x => x.TypeGuid));
        Assert.All(lists, x => Assert.Equal(1, x.SignatureCount));
        Assert.Equal(HashText(0x30), Assert.Single(EfiSigListDecoder.DecodeSha256Hashes(data)));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    [InlineData(53)]
    [InlineData(int.MaxValue)]
    public void Win10_direct_entry_rejects_out_of_buffer_record_offsets(int recordsOffset)
    {
        byte[] raw = new byte[52];
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(0x28, 4), 7);
        var result = AppCompatCacheDecoder.ParseWin10(raw, recordsOffset);
        Assert.Equal("Win10/Server2016+", result.Format);
        Assert.Equal(7, result.DeclaredCount);
        Assert.Empty(result.Entries);
        Assert.Equal(raw.Length, result.UnparsedTailBytes);
        Assert.Equal("記錄區位移超出值邊界——未解析條目", result.TruncatedReason);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(52)]
    public void Win10_direct_entry_allows_record_offset_at_buffer_end(int length)
    {
        byte[] raw = new byte[length];
        var result = AppCompatCacheDecoder.ParseWin10(raw, length);
        Assert.Equal("Win10/Server2016+", result.Format);
        Assert.Equal(0, result.DeclaredCount);
        Assert.Empty(result.Entries);
        Assert.Equal(0, result.UnparsedTailBytes);
        Assert.Null(result.TruncatedReason);
    }

    [Fact]
    public void Win10_direct_entry_preserves_a_valid_record()
    {
        var result = AppCompatCacheDecoder.ParseWin10(Win10(out _), AppCompatCacheDecoder.Win10RecordsOffset);
        var entry = Assert.Single(result.Entries);
        Assert.Equal(NormalizedPath, entry.Path);
        Assert.Equal(Stamp, entry.LastModifiedUtc);
        Assert.True(entry.Executed);
        Assert.Equal(0, entry.Position);
        Assert.Equal(1, result.DeclaredCount);
        Assert.Equal(0, result.UnparsedTailBytes);
        Assert.Null(result.TruncatedReason);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(127)]
    [InlineData(128)]
    [InlineData(175)]
    public void Win7_direct_entry_reports_short_header_or_first_record_without_negative_tails(int length)
    {
        byte[] raw = new byte[length];
        if (length >= 8) BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(4, 4), 1);
        var result = AppCompatCacheDecoder.ParseWin7X64(raw);
        Assert.Equal("Win7x64/2008R2", result.Format);
        Assert.Equal(length >= 8 ? 1 : 0, result.DeclaredCount);
        Assert.Empty(result.Entries);
        Assert.Equal(length < 128 ? length : length - 128, result.UnparsedTailBytes);
        Assert.Equal(length < 8 ? "值在申報條目數處截斷"
            : length < 128 ? "值在 Win7 x64 表頭處截斷" : "條目在固定記錄區截斷", result.TruncatedReason);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void Win7_direct_entry_preserves_zero_declared_count_and_existing_tail_reason(int tailBytes)
    {
        var result = AppCompatCacheDecoder.ParseWin7X64(new byte[128 + tailBytes]);
        Assert.Equal("Win7x64/2008R2", result.Format);
        Assert.Equal(0, result.DeclaredCount);
        Assert.Empty(result.Entries);
        Assert.Equal(tailBytes, result.UnparsedTailBytes);
        Assert.Equal("申報 0 條；記錄區尚有位元組——如實列出不猜", result.TruncatedReason);
    }

    [Fact]
    public void Win7_direct_entry_preserves_a_valid_record_and_external_path_tail()
    {
        byte[] raw = Win7();
        var result = AppCompatCacheDecoder.ParseWin7X64(raw);
        var entry = Assert.Single(result.Entries);
        Assert.Equal(NormalizedPath, entry.Path);
        Assert.Equal(Stamp, entry.LastModifiedUtc);
        Assert.True(entry.Executed);
        Assert.Equal(0, entry.Position);
        Assert.Equal(1, result.DeclaredCount);
        Assert.Equal(raw.Length - 176, result.UnparsedTailBytes);
        Assert.Contains("未解析", result.TruncatedReason);
    }

    private static byte[] Win10(out int dataSizeOffset, int dataBytes = 8, bool executed = true)
    {
        byte[] path = Encoding.Unicode.GetBytes(EncodedPath);
        int start = AppCompatCacheDecoder.Win10RecordsOffset;
        byte[] raw = new byte[start + 26 + path.Length + dataBytes];
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(0, 4), start);
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(0x28, 4), 1);
        Encoding.ASCII.GetBytes("10ts").CopyTo(raw, start);
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(start + 8, 4), dataBytes);
        BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(start + 12, 2), (ushort)path.Length);
        path.CopyTo(raw, start + 14);
        BinaryPrimitives.WriteInt64LittleEndian(raw.AsSpan(start + 14 + path.Length, 8), Stamp.ToFileTime());
        dataSizeOffset = start + 22 + path.Length;
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(dataSizeOffset, 4), dataBytes);
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(raw.Length - 4, 4), executed ? 1 : 0);
        return raw;
    }

    private static byte[] Win7()
    {
        byte[] path = Encoding.Unicode.GetBytes(EncodedPath);
        byte[] raw = new byte[176 + path.Length];
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(4, 4), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(128, 2), (ushort)path.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(130, 2), (ushort)path.Length);
        BinaryPrimitives.WriteInt64LittleEndian(raw.AsSpan(136, 8), 176);
        BinaryPrimitives.WriteInt64LittleEndian(raw.AsSpan(144, 8), Stamp.ToFileTime());
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(152, 4), 2);
        path.CopyTo(raw, 176);
        return raw;
    }

    private static byte[] SigList(int headerBytes, int count, int seed = 0x10, string? type = null)
    {
        byte[] data = new byte[28 + headerBytes + 48 * count];
        new Guid(type ?? EfiSigListDecoder.Sha256TypeGuid).ToByteArray().CopyTo(data, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(16, 4), (uint)data.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(20, 4), (uint)headerBytes);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(24, 4), 48);
        for (int p = 28; p < 28 + headerBytes; p++) data[p] = 0xA5;
        for (int i = 0; i < count; i++)
            for (int j = 0; j < 32; j++) data[28 + headerBytes + i * 48 + 16 + j] = (byte)(seed + i + j);
        return data;
    }

    private static string HashText(int seed)
        => Convert.ToHexString(Enumerable.Range(0, 32).Select(i => (byte)(seed + i)).ToArray()).ToLowerInvariant();
}

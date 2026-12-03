using Xunit;

namespace XinSpect.Tests;

/// <summary>公開解碼API的整數域及UEFI映像長度；合成資料，沒有硬體I/O。</summary>
public sealed class DecoderOffsetBoundsTruthTests
{
    public static IEnumerable<object[]> PciEntries()
    {
        yield return ["DVSEC", 0x100, 10];
        yield return ["Link", 0x40, 16];
        yield return ["MSIX", 0x40, 4];
        yield return ["ACS", 0x100, 6];
        yield return ["SRIOV", 0x100, 24];
        yield return ["L1", 0x100, 16];
        yield return ["DPC", 0x100, 6];
        yield return ["VC", 0x100, 16];
        yield return ["AER", 0x100, 28];
    }

    [Theory]
    [MemberData(nameof(PciEntries))]
    public void Pci_extreme_and_short_ranges_return_the_existing_unavailable_shape(string name, int minimum, int needed)
    {
        var data = new byte[4096];
        int[] offsets = [int.MinValue, -1, minimum - 1, data.Length - needed + 1,
            int.MaxValue - needed + 1, int.MaxValue];
        foreach (int offset in offsets) AssertAbsent(name, Decode(name, data, offset));
        AssertAbsent(name, Decode(name, new byte[needed - 1], minimum));
        AssertAbsent(name, Decode(name, [], minimum));
    }

    [Theory]
    [MemberData(nameof(PciEntries))]
    public void Pci_exact_end_preserves_real_zero_fields_and_one_byte_short_is_unavailable(string name, int minimum, int needed)
    {
        int offset = minimum + 4;
        var data = new byte[offset + needed];
        object? value = Decode(name, data, offset);
        Assert.NotNull(value);
        switch (name)
        {
            case "DVSEC": Assert.Equal(new DvsecInfo(0, 0, 0, 0), value); break;
            case "Link": Assert.Equal(new PcieLinkCap(0, 0, 0), value); break;
            case "MSIX": Assert.Equal(1, value); break;
            case "ACS": Assert.Equal("（未設任何位元）", value); break;
            case "SRIOV": Assert.Equal(new SriovInfo(0, 0, 0, 0, 0), value); break;
            case "L1": Assert.Equal(new L1PmSubstates(0, 0, 0), value); break;
            case "DPC": Assert.Equal(new DpcCapability(0), value); break;
            case "VC": Assert.Equal(new VcInfo(0, 0, 0), value); break;
            case "AER": Assert.Equal(new AerFull(0, 0, 0, 0, 0, 0), value); break;
        }
        AssertAbsent(name, Decode(name, data[..^1], offset));
        // A large supplied span remains accepted by body helpers; this patch adds no 4KB policy.
        Assert.NotNull(Decode(name, new byte[8192], minimum));
    }

    [Theory]
    [InlineData(-1, 24)]
    [InlineData(int.MinValue, 24)]
    [InlineData(int.MaxValue, 24)]
    [InlineData(int.MaxValue - 23, 24)]
    [InlineData(0, int.MinValue)]
    [InlineData(0, -1)]
    [InlineData(0, 0)]
    [InlineData(0, 23)]
    [InlineData(0, int.MaxValue)]
    [InlineData(41, 24)]
    public void Ffs_checksum_invalid_or_incomplete_ranges_are_false(int offset, int length)
        => Assert.False(UefiFv.VerifyHeaderChecksum(new byte[64], offset, length));

    [Theory]
    [InlineData(24)]
    [InlineData(32)]
    public void Ffs_checksum_uses_the_requested_full_header_and_ignores_only_file_and_state(int length)
    {
        const int offset = 7;
        var header = Enumerable.Range(0, length).Select(i => (byte)(i * 3)).ToArray();
        header[0x10] = 0; header[0x11] = 0xAA; header[0x17] = 7;
        FixFfsChecksum(header, 0, length);
        var data = Enumerable.Repeat((byte)0xEF, offset + length).ToArray();
        header.CopyTo(data, offset); var original = data.ToArray();
        Assert.True(UefiFv.VerifyHeaderChecksum(data, offset, length));
        Assert.Equal(original, data); // no mutation of excluded fields or caller buffer
        data[offset + 0x11] ^= 0xFF; data[offset + 0x17] ^= 0xFF;
        Assert.True(UefiFv.VerifyHeaderChecksum(data, offset, length));
        data[offset + length - 2] ^= 1;
        Assert.False(UefiFv.VerifyHeaderChecksum(data, offset, length));
        Assert.False(UefiFv.VerifyHeaderChecksum(data[..^1], offset, length));
    }

    [Theory]
    [InlineData(8, 0)]
    [InlineData(8, 7)]
    [InlineData(64, 0)]
    [InlineData(64, 63)]
    public void Fv_length_wraparound_is_rejected_without_revisiting_the_same_volume(int position, int subtract)
    {
        var data = new byte[position + 128];
        if (position == 64) Fv(64).CopyTo(data, 0);
        var bad = Fv(128); bad.CopyTo(data, position);
        Write64(data, position + 0x20, ulong.MaxValue - (ulong)subtract);
        var volumes = UefiFv.DecodeFvs(data);
        Assert.Equal(position == 64 ? 1 : 0, volumes.Count);
        if (position == 64) Assert.Equal(64ul, volumes[0].Length);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(63)]
    public void Ffs_large_file_wraparound_is_skipped_without_revisiting_the_same_file(int subtract)
    {
        var data = Fv(128);
        LargeFileHeader(data, 64, ulong.MaxValue - (ulong)subtract);
        var volume = Assert.Single(UefiFv.DecodeFvs(data));
        Assert.Empty(volume.Files); Assert.Equal(0, volume.FileCount);
        Assert.Equal(1, volume.SkippedCount); Assert.Equal(0, volume.ChecksumMismatchCount);
    }

    [Fact]
    public void Fv_and_large_ffs_exact_end_still_decode_with_valid_checksum()
    {
        var data = Fv(96); LargeFileHeader(data, 64, 32); FixFfsChecksum(data, 64, 32);
        var volume = Assert.Single(UefiFv.DecodeFvs(data));
        var file = Assert.Single(volume.Files);
        Assert.True(volume.HeaderChecksumOk); Assert.True(file.HeaderChecksumOk);
        Assert.Equal(0, volume.SkippedCount); Assert.Equal(32ul, file.Size);
        Assert.Equal("DRIVER", file.TypeName); Assert.Empty(file.Sections);
        Assert.False(UefiFv.VerifyHeaderChecksum([], 0, 24));
    }

    private static object? Decode(string name, byte[] data, int offset) => name switch
    {
        "DVSEC" => PciCapabilities.Dvsec(data, offset),
        "Link" => PciCapabilities.LinkCapabilities(data, offset),
        "MSIX" => PciCapabilities.MsixTableSize(data, offset),
        "ACS" => PciCapabilities.AcsFlags(data, offset),
        "SRIOV" => PciCapabilities.Sriov(data, offset),
        "L1" => PciCapabilities.L1Pm(data, offset),
        "DPC" => PciCapabilities.Dpc(data, offset),
        "VC" => PciCapabilities.VirtualChannel(data, offset),
        "AER" => PciCapabilities.AerFullDecode(data, offset),
        _ => throw new ArgumentException("Unknown test decoder", nameof(name)),
    };
    private static void AssertAbsent(string name, object? value)
    {
        if (name == "ACS") Assert.Equal("", value); else Assert.Null(value);
    }
    private static byte[] Fv(int length)
    {
        var data = new byte[length]; Write64(data, 0x20, (ulong)length);
        BitConverter.GetBytes(UefiFv.FvhSignature).CopyTo(data, 0x28);
        data[0x30] = 64; data[0x37] = 2;
        uint sum = 0; for (int i = 0; i < 64; i += 2) sum += BitConverter.ToUInt16(data, i);
        BitConverter.GetBytes(unchecked((ushort)-sum)).CopyTo(data, 0x32);
        return data;
    }
    private static void LargeFileHeader(byte[] data, int offset, ulong size)
    {
        data[offset + 0x12] = 7; data[offset + 0x13] = UefiFv.FileAttribLargeFile;
        data[offset + 0x14] = 0xFF; data[offset + 0x15] = 0xFF; data[offset + 0x16] = 0xFF;
        data[offset + 0x17] = UefiFv.StateDataValid; Write64(data, offset + 24, size);
    }
    private static void FixFfsChecksum(byte[] data, int offset, int length)
    {
        data[offset + 0x10] = 0;
        int sum = 0; for (int i = 0; i < length; i++) if (i != 0x11 && i != 0x17) sum += data[offset + i];
        data[offset + 0x10] = unchecked((byte)-sum);
    }
    private static void Write64(byte[] data, int offset, ulong value) => BitConverter.GetBytes(value).CopyTo(data, offset);
}

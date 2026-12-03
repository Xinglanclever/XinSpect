using System.Text;
using Xunit;

namespace XinSpect.Tests;

/// <summary>固定PI格式合成映像；直接經DecodeFvs及正式PE32消費端，不碰SPI或解壓引擎。</summary>
public sealed class UefiSectionShapeTruthTests
{
    private const string FileGuid = "11223344-5566-7788-99AA-BBCCDDEEFF00";
    private static readonly DateTimeOffset At = new(2026, 12, 3, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Common_headers_preserve_UI_unknown_types_order_and_payload_offsets(bool extended)
    {
        var ui = Encoding.Unicode.GetBytes("ExactName" + (char)0);
        var image = Image(Section(0x99, [], extended), Section(0x15, ui, extended));
        var before = image.ToArray(); var file = File(image);
        Assert.Equal("ExactName", file.UiName);
        Assert.Equal(new[] { "未收錄 (0x99)", "USER_INTERFACE" }, file.Sections.Select(s => s.TypeName));
        int header = extended ? 8 : 4;
        Assert.All(file.Sections, s => Assert.Equal(header, s.CommonHeaderSize));
        Assert.Equal((ulong)(0x48 + 24 + header), file.Sections[0].DataOffset);
        Assert.Equal((ulong)(header + ui.Length), file.Sections[1].Size);
        Assert.Equal(before, image);
    }

    [Fact]
    public void Eight_byte_extended_section_at_image_end_does_not_read_a_UInt64()
    {
        var image = Image(Section(0x19, [], true));
        var section = Assert.Single(File(image).Sections);
        Assert.Equal(8ul, section.Size); Assert.Equal(8, section.CommonHeaderSize);
        Assert.Equal((ulong)image.Length, section.DataOffset); Assert.Null(section.Extra);
    }

    [Fact]
    public void Large_section_in_a_large_FFS_file_preserves_real_UInt32_size()
    {
        // 真正跨過24-bit門檻的section與FFS3檔；不是只用小型HEADER2結構控制。
        const int sectionSize = 0x0100_0000;
        var ffs = new byte[32 + sectionSize]; new Guid(FileGuid).ToByteArray().CopyTo(ffs, 0);
        ffs[0x12] = 7; ffs[0x13] = 1; ffs[0x14] = 0xFF; ffs[0x15] = 0xFF; ffs[0x16] = 0xFF; ffs[0x17] = 7;
        BitConverter.GetBytes((ulong)ffs.Length).CopyTo(ffs, 24);
        int sum = 0; for (int i = 0; i < 32; i++) if (i != 0x10 && i != 0x11 && i != 0x17) sum += ffs[i];
        ffs[0x10] = unchecked((byte)-sum); ffs[0x11] = 0xAA;
        ffs[32] = 0xFF; ffs[33] = 0xFF; ffs[34] = 0xFF; ffs[35] = 0x19;
        BitConverter.GetBytes((uint)sectionSize).CopyTo(ffs, 36); ffs[40] = 0xA5;
        var image = UefiFvTestData.BuildFv([ffs]); var file = File(image); var s = Assert.Single(file.Sections);
        Assert.True(file.HeaderChecksumOk); Assert.Equal((ulong)sectionSize, s.Size); Assert.Equal(8, s.CommonHeaderSize);
        Assert.Equal((ulong)(0x48 + 32 + 8), s.DataOffset); Assert.Equal(0xA5, image[(int)s.DataOffset]);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(7u)]
    [InlineData(uint.MaxValue)]
    public void Extended_size_outside_its_own_container_keeps_only_valid_prefix(uint size)
    {
        var malformed = Section(0x19, [], true);
        BitConverter.GetBytes(size).CopyTo(malformed, 4);
        var file = File(Image(Section(0x19, [0xA1], false), malformed, Section(0x19, [0xB2], false)));
        Assert.Single(file.Sections); Assert.Equal(5ul, file.Sections[0].Size);
    }

    public static IEnumerable<object[]> ShortSubheaders()
    {
        foreach (bool extended in new[] { false, true })
        {
            foreach (int length in new[] { 0, 1, 15, 16, 17, 18, 19 }) yield return [extended, (byte)0x02, length];
            for (int length = 0; length < 5; length++) yield return [extended, (byte)0x01, length];
        }
    }

    [Theory]
    [MemberData(nameof(ShortSubheaders))]
    public void Subheaders_never_borrow_fields_from_the_next_section(bool extended, byte type, int length)
    {
        var first = Section(0x19, [0xA1], false);
        var shortSection = Section(type, new byte[length], extended);
        var following = Section(0x19, Enumerable.Repeat((byte)0xCC, 32).ToArray(), false);
        var file = File(Image(first, shortSection, following));
        var prefix = Assert.Single(file.Sections);
        Assert.Equal("RAW", prefix.TypeName); Assert.Equal(5ul, prefix.Size);
    }

    public static IEnumerable<object[]> GuidedCases()
    {
        foreach (bool extended in new[] { false, true })
            foreach (int padding in new[] { 0, 3, 8 })
                foreach (int engine in new[] { 0, 1, 2 }) yield return [extended, padding, engine];
    }

    [Theory]
    [MemberData(nameof(GuidedCases))]
    public void Guided_fields_follow_common_header_and_payload_uses_declared_offset(bool extended, int padding, int engine)
    {
        Guid guid = engine switch { 0 => UefiFv.GuidLzmaCustomDecompress, 1 => UefiFv.GuidCrc32GuidedSection, _ => new Guid(FileGuid) };
        var image = Image(Guided(extended, guid, padding, [0xA5, 0xB6, 0xC7]), Section(0x19, [9], false));
        var file = File(image); Assert.Equal(2, file.Sections.Count);
        var s = file.Sections[0]; int offset = (extended ? 8 : 4) + 20 + padding;
        Assert.Equal("GUID_DEFINED", s.TypeName);
        Assert.Equal((ulong)(0x48 + 24 + offset), s.DataOffset);
        Assert.Equal(0xA5, image[(int)s.DataOffset]);
        Assert.Contains($"0x{offset:X}", s.Extra); Assert.Contains("不解壓", s.Extra);
        Assert.Contains(engine switch { 0 => "LZMA", 1 => "CRC32", _ => guid.ToString().ToUpperInvariant() }, s.Extra);
        Assert.Equal((ulong)(offset + 3), s.Size);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Guided_zero_payload_at_declared_end_is_valid_but_header_or_outside_offsets_are_not(bool extended)
    {
        var valid = Guided(extended, UefiFv.GuidLzmaCustomDecompress, 0, []);
        var image = Image(valid); var good = Assert.Single(File(image).Sections);
        Assert.Equal((ulong)(0x48 + 24 + valid.Length), good.DataOffset);
        int minimum = (extended ? 8 : 4) + 20;
        foreach (ushort offset in new ushort[] { 0, 3, 4, 8, (ushort)(minimum - 1), (ushort)(valid.Length + 1), ushort.MaxValue })
        {
            var bad = valid.ToArray(); BitConverter.GetBytes(offset).CopyTo(bad, (extended ? 8 : 4) + 16);
            Assert.Empty(File(Image(bad, Section(0x19, new byte[64], false))).Sections);
        }
    }

    public static IEnumerable<object[]> CompressionCases()
    {
        foreach (bool extended in new[] { false, true })
            foreach (uint declared in new uint[] { 0, uint.MaxValue })
                foreach (byte type in new byte[] { 0, 1, 0xFE }) yield return [extended, declared, type];
    }

    [Theory]
    [MemberData(nameof(CompressionCases))]
    public void Compression_fields_and_payload_are_relative_to_normal_or_extended_common_header(bool extended, uint declared, byte type)
    {
        var body = new byte[8]; BitConverter.GetBytes(declared).CopyTo(body, 0);
        body[4] = type; body[5] = 0xD1; body[6] = 0xD2; body[7] = 0xD3;
        var image = Image(Section(0x01, body, extended)); var s = Assert.Single(File(image).Sections);
        Assert.Equal("COMPRESSION", s.TypeName); Assert.Equal((ulong)(0x48 + 24 + (extended ? 8 : 4) + 5), s.DataOffset);
        Assert.Equal(0xD1, image[(int)s.DataOffset]); Assert.Contains($"{declared} bytes", s.Extra);
        Assert.Contains($"0x{type:X2}", s.Extra); Assert.Contains("不解壓", s.Extra);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Complete_compression_header_can_have_no_encoded_payload(bool extended)
    {
        var section = Section(0x01, new byte[5], extended);
        var s = Assert.Single(File(Image(section)).Sections);
        Assert.Equal((ulong)(0x48 + 24 + section.Length), s.DataOffset); Assert.Contains("0 bytes", s.Extra);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Pe_consumer_uses_actual_header_and_accepts_payload_exactly_at_image_end(bool extended)
    {
        var pe = Pe(); var image = Image(Section(0x10, pe, extended)); var fvs = UefiFv.DecodeFvs(image);
        var section = Assert.Single(Assert.Single(fvs).Files[0].Sections);
        if (extended) Assert.Equal((ulong)image.Length, section.DataOffset + (ulong)pe.Length);
        var facts = UefiPeModuleFactsService.Collect(At, fvs, image);
        var count = facts.Single(f => f.Key == UefiPeModuleFactsService.CountKey);
        Assert.Equal(FactAvailability.Present, count.Availability); Assert.Equal(1d, count.NumericValue);
        Assert.Contains("NATIVE", count.Value); Assert.DoesNotContain("解析失敗", count.Value);
        var integrated = UefiFvFactsService.CollectFromBytes(image, false, At);
        Assert.Equal(FactAvailability.Present, integrated.Single(f => f.Key == UefiPeModuleFactsService.CountKey).Availability);
    }

    public static IEnumerable<object[]> InvalidModels()
    {
        yield return [4, ulong.MaxValue, 32ul];
        yield return [4, 0x7FFF_FFFF_FFFF_FFF0ul, 64ul];
        yield return [4, 32ul, 0x8000_0000_0000_0000ul];
        yield return [4, 0ul, ulong.MaxValue];
        yield return [4, 64ul, 5ul];
        yield return [4, 0ul, 4ul];
        yield return [8, 0ul, 7ul];
        yield return [0, 0ul, 12ul];
        yield return [-1, 0ul, 12ul];
        yield return [int.MaxValue, 0ul, 12ul];
    }

    [Theory]
    [MemberData(nameof(InvalidModels))]
    public void Supplied_model_ranges_cannot_overflow_or_allocate_outside_the_image(int header, ulong offset, ulong size)
    {
        var s = new UefiFvSection("PE32", size, null, offset) { CommonHeaderSize = header };
        var file = new UefiFvFile(FileGuid, "DRIVER", 32, true, false, null, [s]);
        var fv = new UefiFvInfo(0, 0, FileGuid, 64, 2, 1, 0, 0, true, false, [file]);
        var facts = UefiPeModuleFactsService.Collect(At, [fv], new byte[64]);
        Assert.Equal(FactAvailability.Unknown, facts.Single(f => f.Key == UefiPeModuleFactsService.CountKey).Availability);
        Assert.Contains("區段範圍超出映像", facts.Single(f => f.Key == UefiPeModuleFactsService.ListKey).Value);
    }

    [Fact]
    public void Legacy_section_constructor_keeps_four_byte_header_with_explicit_file_walk_coverage()
    {
        var s = new UefiFvSection("PE32", 516, null, 0); Assert.Equal(4, s.CommonHeaderSize);
        var file = new UefiFvFile(FileGuid, "DRIVER", 540, true, false, null, [s])
            { SectionWalkStatus = UefiSectionWalkStatus.Complete };
        var fv = new UefiFvInfo(0, 0, FileGuid, 540, 2, 1, 0, 0, true, false, [file]);
        fv = fv with { FileWalkComplete = true };
        var facts = UefiPeModuleFactsService.Collect(At, [fv], Pe());
        Assert.Equal(FactAvailability.Present, facts.Single(f => f.Key == UefiPeModuleFactsService.CountKey).Availability);
    }

    private static byte[] Image(params byte[][] sections) => UefiFvTestData.BuildFv([UefiFvTestData.FfsFile(FileGuid, 7, sections)]);
    private static UefiFvFile File(byte[] image) => Assert.Single(Assert.Single(UefiFv.DecodeFvs(image)).Files);
    private static byte[] Section(byte type, byte[] payload, bool extended)
    {
        int header = extended ? 8 : 4; int size = header + payload.Length; var s = new byte[size];
        s[0] = extended ? (byte)0xFF : (byte)size; s[1] = extended ? (byte)0xFF : (byte)(size >> 8);
        s[2] = extended ? (byte)0xFF : (byte)(size >> 16); s[3] = type;
        if (extended) BitConverter.GetBytes((uint)size).CopyTo(s, 4);
        payload.CopyTo(s, header); return s;
    }
    private static byte[] Guided(bool extended, Guid guid, int padding, byte[] payload)
    {
        int header = extended ? 8 : 4; var body = new byte[20 + padding + payload.Length];
        guid.ToByteArray().CopyTo(body, 0); BitConverter.GetBytes((ushort)(header + 20 + padding)).CopyTo(body, 16);
        body[18] = 3; payload.CopyTo(body, 20 + padding); return Section(0x02, body, extended);
    }
    private static byte[] Pe()
    {
        var b = new byte[512]; b[0] = (byte)'M'; b[1] = (byte)'Z'; BitConverter.GetBytes(0x80).CopyTo(b, 0x3C);
        b[0x80] = (byte)'P'; b[0x81] = (byte)'E'; BitConverter.GetBytes((ushort)0x8664).CopyTo(b, 0x84);
        BitConverter.GetBytes((ushort)0xF0).CopyTo(b, 0x94); BitConverter.GetBytes((ushort)0x20B).CopyTo(b, 0x98);
        BitConverter.GetBytes((ushort)1).CopyTo(b, 0x98 + 68); return b;
    }
}

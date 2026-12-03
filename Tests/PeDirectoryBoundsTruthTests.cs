using System.Text;
using Xunit;

namespace XinSpect.Tests;

public sealed class PeDirectoryBoundsTruthTests
{
    private const int Pe = 0x80, Opt = Pe + 24, Raw = 0x200;
    private const uint Va = 0x1000;

    [Theory]
    [InlineData(0u, 0u, 0u, 0u, false)]
    [InlineData(100u, 10u, 0u, 99u, false)]
    [InlineData(100u, 10u, 0u, 100u, true)]
    [InlineData(100u, 10u, 0u, 109u, true)]
    [InlineData(100u, 10u, 0u, 110u, false)]
    [InlineData(100u, 0u, 12u, 111u, true)]
    [InlineData(100u, 0u, 12u, 112u, false)]
    [InlineData(0xFFFF_FFF0u, 32u, 0u, 0xFFFF_FFF0u, true)]
    [InlineData(0xFFFF_FFF0u, 32u, 0u, uint.MaxValue, true)]
    [InlineData(0xFFFF_FFF0u, 32u, 0u, 0u, false)]
    [InlineData(0xFFFF_FFF0u, 0u, 16u, uint.MaxValue, true)]
    public void Rva_membership_does_not_wrap_the_uint_endpoint(uint start, uint virtualSize, uint rawSize, uint rva, bool expected)
        => Assert.Equal(expected, new PeSectionInfo(".rdata", virtualSize, start, rawSize, 1).ContainsRva(rva));

    [Theory]
    [InlineData(false, 0u)]
    [InlineData(false, 1u)]
    [InlineData(true, 0u)]
    [InlineData(true, 1u)]
    public void Minimal_optional_headers_can_declare_zero_or_one_directory(bool wide, uint count)
    {
        int fixedSize = wide ? 112 : 96;
        var image = Image(wide, count, fixedSize + 8 * (int)count);
        var r = PeInspect.Inspect(image);
        Assert.True(r.Parsed, r.ParseError); Assert.Empty(r.ImportedDlls); Assert.Single(r.Sections);
        Assert.Equal("NATIVE（核心驅動）", r.SubsystemText);
    }

    [Theory]
    [InlineData(false, 0u)]
    [InlineData(false, 1u)]
    [InlineData(true, 0u)]
    [InlineData(true, 1u)]
    public void Undeclared_import_directory_bytes_are_not_probed(bool wide, uint count)
    {
        var image = Image(wide, count); int fixedSize = wide ? 112 : 96;
        W32(image, Opt + fixedSize + 8, uint.MaxValue); W32(image, Opt + fixedSize + 12, uint.MaxValue);
        var r = PeInspect.Inspect(image); Assert.True(r.Parsed, r.ParseError); Assert.Empty(r.ImportedDlls);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    [InlineData(false, 2)]
    [InlineData(false, 68)]
    [InlineData(false, 95)]
    [InlineData(true, 2)]
    [InlineData(true, 96)]
    [InlineData(true, 111)]
    public void Fixed_fields_cannot_be_borrowed_from_bytes_after_the_declared_optional_header(bool wide, int size)
        => Rejected(Image(wide, 0, size), "選擇性標頭");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Present_import_index_must_fit_inside_optional_header_even_if_file_has_more_bytes(bool wide)
        => Rejected(Image(wide, 2, (wide ? 112 : 96) + 8), "選擇性標頭宣告範圍");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Ordinary_imports_preserve_DLL_and_validated_driver_service_path(bool wide)
    {
        var image = Image(wide); var before = image.ToArray(); var r = PeInspect.Inspect(image);
        Assert.True(r.Parsed, r.ParseError); Assert.Equal(new[] { "driver.dll" }, r.ImportedDlls); Assert.Equal(before, image);
        var facts = DriverInspectionFactsService.Collect(DateTimeOffset.UnixEpoch,
            [new KernelModuleEntry("D:/Fixture/driver.sys", null, "fixture")], _ => image);
        Assert.Equal(FactAvailability.Present, facts.Single(f => f.Key == "drvinsp.0.summary").Availability);
    }

    [Theory]
    [InlineData(0u, 20u)]
    [InlineData(Va + 32, 0u)]
    [InlineData(Va + 32, 1u)]
    [InlineData(Va + 32, 19u)]
    public void Import_address_and_minimum_length_are_required(uint address, uint size)
    {
        var image = Image(true); Directory(image, true, address, size); Rejected(image, "位址或宣告長度不完整");
    }

    [Fact]
    public void Real_zero_import_entry_is_absent_without_reading_raw_descriptor_bait()
    {
        var image = Image(true); Directory(image, true, 0, 0);
        var r = PeInspect.Inspect(image); Assert.True(r.Parsed, r.ParseError); Assert.Empty(r.ImportedDlls);
    }

    [Theory]
    [InlineData(20u)]
    [InlineData(39u)]
    public void Terminator_outside_declared_directory_is_not_borrowed(uint size)
    {
        var image = Image(true); Directory(image, true, Va + 32, size); Rejected(image, "宣告範圍內缺少完整終止項");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(16)]
    public void A_nonzero_descriptor_field_is_not_a_null_terminator(int field)
    {
        var image = Image(true); Array.Clear(image, Raw + 32, 20); W32(image, Raw + 32 + field, 1);
        Rejected(image, "非空匯入描述符缺少DLL名稱RVA");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(19)]
    public void Full_descriptor_must_be_backed_by_one_raw_section_not_only_the_file(int available)
    {
        var image = Image(true); Directory(image, true, Va + 256 - (uint)available, 20);
        Rejected(image, "未完整位於檔案區段內");
    }

    [Fact]
    public void Zero_terminator_exactly_at_raw_section_end_is_valid()
    {
        var image = Image(true); Directory(image, true, Va + 256 - 20, 20);
        var r = PeInspect.Inspect(image); Assert.True(r.Parsed, r.ParseError); Assert.Empty(r.ImportedDlls);
    }

    [Fact]
    public void High_RVA_imports_can_map_to_real_file_bytes_without_endpoint_wrap()
    {
        var r = PeInspect.Inspect(Image(true, va: 0xFFFF_FF00));
        Assert.True(r.Parsed, r.ParseError); Assert.Equal(new[] { "driver.dll" }, r.ImportedDlls);
    }

    [Fact]
    public void Descriptor_progression_cannot_wrap_to_a_low_RVA()
    {
        const uint va = 0xFFFF_FF00; var image = Image(true, va: va, rawSize: 512);
        int descriptor = Raw + 248; Array.Clear(image, descriptor, 20); W32(image, descriptor + 12, va + 128);
        Directory(image, true, uint.MaxValue - 7, 40); Rejected(image, "描述符RVA越界");
    }

    [Fact]
    public void Unmapped_import_name_is_a_parse_failure_not_a_silently_empty_list()
    {
        var image = Image(true); W32(image, Raw + 32 + 12, 0x1234_0000); Rejected(image, "名稱RVA未對映");
    }

    [Fact]
    public void Existing_sixty_four_import_cap_preserves_order_and_duplicates()
    {
        var image = Image(true, rawSize: 2048); Array.Clear(image, Raw, 2048);
        Encoding.ASCII.GetBytes("cap.dll" + (char)0).CopyTo(image, Raw + 1800);
        for (int n = 0; n < 64; n++) W32(image, Raw + 32 + 20 * n + 12, Va + 1800);
        Directory(image, true, Va + 32, 65 * 20);
        var r = PeInspect.Inspect(image); Assert.True(r.Parsed, r.ParseError);
        Assert.Equal(64, r.ImportedDlls.Count); Assert.All(r.ImportedDlls, dll => Assert.Equal("cap.dll", dll));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Invalid_import_scope_reaches_driver_read_error_and_UEFI_unknown(bool wide)
    {
        var pe = Image(wide); Directory(pe, wide, Va + 32, 19);
        var driver = DriverInspectionFactsService.Collect(DateTimeOffset.UnixEpoch,
            [new KernelModuleEntry("D:/Fixture/driver.sys", null, "fixture")], _ => pe);
        var summary = driver.Single(f => f.Key == "drvinsp.0.summary");
        Assert.Equal(FactAvailability.ReadError, summary.Availability); Assert.Null(summary.NumericValue);
        Assert.Equal(FactTrustLevel.Unknown, summary.Trust); Assert.False(string.IsNullOrWhiteSpace(summary.UnavailableReason));
        var fv = UefiFvTestData.BuildFv([UefiFvTestData.FfsFile("11223344-5566-7788-99AA-BBCCDDEEFF00", 7, [UefiFvTestData.Section(0x10, pe)])]);
        var facts = UefiFvFactsService.CollectFromBytes(fv, false, DateTimeOffset.UnixEpoch);
        Assert.Equal(FactAvailability.Unknown, facts.Single(f => f.Key == UefiPeModuleFactsService.CountKey).Availability);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void DLL_name_needs_its_own_NUL_inside_the_mapped_raw_window(bool wide, bool overlay)
    {
        var image = Image(wide); W32(image, Raw + 44, Va + 255); image[Raw + 255] = (byte)'A';
        if (overlay) Encoding.ASCII.GetBytes(".dll\0").CopyTo(image, Raw + 256);
        else Array.Resize(ref image, Raw + 256);
        Rejected(image, "raw視窗內缺少NUL");
        var driver = DriverInspectionFactsService.Collect(DateTimeOffset.UnixEpoch,
            [new KernelModuleEntry("D:/Fixture/driver.sys", null, "fixture")], _ => image);
        var fact = driver.Single(f => f.Key == "drvinsp.0.summary");
        Assert.Equal(FactAvailability.ReadError, fact.Availability); Assert.Null(fact.NumericValue);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(false, 63)]
    [InlineData(false, 64)]
    [InlineData(false, 65)]
    [InlineData(false, 127)]
    [InlineData(false, 4095)]
    [InlineData(true, 1)]
    [InlineData(true, 63)]
    [InlineData(true, 64)]
    [InlineData(true, 65)]
    [InlineData(true, 127)]
    [InlineData(true, 4095)]
    public void NUL_search_and_display_caps_are_separate_and_section_names_can_use_all_eight_bytes(bool wide, int length)
    {
        var image = Image(wide, rawSize: length + 129);
        Encoding.ASCII.GetBytes(new string('A', length) + '\0').CopyTo(image, Raw + 128);
        Encoding.ASCII.GetBytes("ABCDEFGH").CopyTo(image, Opt + (wide ? 128 : 112));
        var original = image.ToArray(); var r = PeInspect.Inspect(image);
        Assert.True(r.Parsed, r.ParseError); Assert.Equal("ABCDEFGH", Assert.Single(r.Sections).Name);
        Assert.Equal(new string('A', Math.Min(64, length)), Assert.Single(r.ImportedDlls));
        Assert.Equal(length > 64 ? 1 : 0, r.TruncatedImportNames); Assert.Equal(original, image);
        var driver = DriverInspectionFactsService.Collect(DateTimeOffset.UnixEpoch,
            [new KernelModuleEntry("D:/Fixture/driver.sys", null, "fixture")], _ => image);
        Assert.Equal(length > 64, driver.Single(f => f.Key == "drvinsp.0.summary").Value.Contains("僅顯示前 64 字元"));
    }

    [Fact]
    public void Name_scan_budget_does_not_mislabel_a_long_unvisited_name_as_a_format_limit()
    {
        var image = Image(true, rawSize: 8192);
        Encoding.ASCII.GetBytes(new string('A', 4096) + '\0').CopyTo(image, Raw + 128);
        Rejected(image, "本版4096-byte預算");
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    [InlineData(5, false)]
    [InlineData(6, true)]
    [InlineData(7, true)]
    [InlineData(8, true)]
    public void Used_RVA_ambiguity_is_rejected_in_both_section_orders_including_virtual_only_conflicts(int shape, bool valid)
    {
        var image = Image(true); Array.Resize(ref image, 0x500); W16(image, Pe + 6, 2);
        int first = Opt + 128, second = first + 40;
        Array.Copy(image, first, image, second, 40); Array.Copy(image, Raw, image, 0x400, 256);
        Encoding.ASCII.GetBytes("other.dll\0").CopyTo(image, 0x480); W32(image, second + 20, 0x400);
        if (shape == 1) { W32(image, second + 16, 0); W32(image, second + 20, 0); }
        if (shape == 2) W32(image, second + 12, Va + 40); // descriptor 的後半，不只首 byte
        if (shape == 3) W32(image, second + 12, Va + 52); // 第二個全零 descriptor
        if (shape == 4) W32(image, second + 12, Va + 128);
        if (shape == 5) W32(image, second + 12, Va + 130); // 名稱中途才開始歧義
        if (shape == 6) { W32(image, second + 12, Va + 0x1000); W32(image, second + 20, Raw); } // raw alias，RVA 唯一
        if (shape == 7) W32(image, second + 12, Va + 192); // 未使用的重疊不影響本次讀取
        if (shape == 8) { W32(image, second + 8, 0); W32(image, second + 16, 0); }
        for (int order = 0; order < 2; order++)
        {
            var r = PeInspect.Inspect(image); Assert.Equal(valid, r.Parsed);
            if (valid) Assert.Equal("driver.dll", Assert.Single(r.ImportedDlls));
            else { Assert.NotEmpty(r.ParseError!); Assert.Empty(r.ImportedDlls); }
            var header = image[first..(first + 40)]; Array.Copy(image, second, image, first, 40); header.CopyTo(image, second);
        }
    }

    private static void Rejected(byte[] image, string reason)
    {
        var r = PeInspect.Inspect(image); Assert.False(r.Parsed); Assert.Contains(reason, r.ParseError);
        Assert.Empty(r.ImportedDlls); Assert.Empty(r.Sections); Assert.Empty(r.IoctlCandidates);
    }
    private static byte[] Image(bool wide, uint count = 2, int? optional = null, uint va = Va, int rawSize = 256)
    {
        int fixedSize = wide ? 112 : 96, size = optional ?? fixedSize + 16;
        var b = new byte[Raw + rawSize + 32]; b[0] = (byte)'M'; b[1] = (byte)'Z'; W32(b, 0x3C, Pe);
        b[Pe] = (byte)'P'; b[Pe + 1] = (byte)'E'; W16(b, Pe + 4, wide ? (ushort)0x8664 : (ushort)0x14C);
        W16(b, Pe + 6, 1); W16(b, Pe + 20, (ushort)size); W16(b, Opt, wide ? (ushort)0x20B : (ushort)0x10B);
        W16(b, Opt + 68, 1); W32(b, Opt + fixedSize - 4, count);
        if (size >= fixedSize + 16) Directory(b, wide, va + 32, 40);
        int s = Opt + size; Encoding.ASCII.GetBytes(".rdata").CopyTo(b, s);
        W32(b, s + 8, (uint)rawSize); W32(b, s + 12, va); W32(b, s + 16, (uint)rawSize); W32(b, s + 20, Raw);
        W32(b, Raw + 32 + 12, va + 128); Encoding.ASCII.GetBytes("driver.dll" + (char)0).CopyTo(b, Raw + 128);
        return b;
    }
    private static void Directory(byte[] b, bool wide, uint rva, uint size)
    {
        int offset = Opt + (wide ? 112 : 96) + 8; W32(b, offset, rva); W32(b, offset + 4, size);
    }
    private static void W32(byte[] b, int offset, uint value) => BitConverter.GetBytes(value).CopyTo(b, offset);
    private static void W16(byte[] b, int offset, ushort value) => BitConverter.GetBytes(value).CopyTo(b, offset);
}

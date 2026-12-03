using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace XinSpect.Tests;

public class UefiTraversalCoverageTruthTests
{
    private const string FileGuid = "9B680FCE-AD6B-4F3A-B60B-F59899003443";
    private static readonly DateTimeOffset At = new(2026, 12, 4, 0, 0, 0, TimeSpan.FromHours(8));

    public static IEnumerable<object[]> Stops()
    {
        for (int n = 1; n <= 3; n++) yield return [new byte[n], "共通區段表頭截斷"];
        for (int n = 4; n <= 7; n++)
        {
            var b = new byte[n]; b[0] = b[1] = b[2] = 0xFF; b[3] = 0x19;
            yield return [b, "延伸區段表頭截斷"];
        }
        yield return [new byte[] { 0, 0, 0, 0x19 }, "區段長度小於表頭"];
        yield return [new byte[] { 3, 0, 0, 0x19 }, "區段長度小於表頭"];
        yield return [new byte[] { 8, 0, 0, 0x19 }, "區段長度超出檔案"];
        yield return [new byte[] { 0xFF, 0xFF, 0xFF, 0x19, 7, 0, 0, 0 }, "區段長度小於表頭"];
        yield return [new byte[] { 0xFF, 0xFF, 0xFF, 0x19, 0xFF, 0xFF, 0xFF, 0xFF }, "區段長度超出檔案"];
        yield return [UefiFvTestData.Section(2, []), "GUID_DEFINED 子表頭截斷"];
        yield return [UefiFvTestData.Section(2, new byte[19]), "GUID_DEFINED 子表頭截斷"];
        foreach (ushort offset in new ushort[] { 0, 23, 25, ushort.MaxValue })
        {
            var body = new byte[20]; BitConverter.GetBytes(offset).CopyTo(body, 16);
            yield return [UefiFvTestData.Section(2, body), "GUID_DEFINED 資料位移超界"];
        }
        for (int n = 0; n < 5; n++)
            yield return [UefiFvTestData.Section(1, new byte[n]), "COMPRESSION 子表頭截斷"];
    }

    [Theory]
    [MemberData(nameof(Stops))]
    public void Section_stops_keep_prefix_and_reach_all_formal_consumers(byte[] malformed, string reason)
    {
        var good = UefiFvTestData.Section(0x19, [1, 2, 3, 4]);
        var image = UefiFvTestData.BuildFv([Ffs([.. good, .. malformed])]);
        var fvs = UefiFv.DecodeFvs(image); var fv = Assert.Single(fvs); var file = Assert.Single(fv.Files);
        Assert.True(file.HeaderChecksumOk); Assert.Equal(0, fv.SkippedCount);
        Assert.Equal(UefiSectionWalkStatus.Stopped, file.SectionWalkStatus);
        Assert.Equal(reason, file.SectionStopReason); Assert.Single(file.Sections);

        var facts = UefiFvFactsService.CollectFromBytes(image, false, At);
        var cross = Fact(facts, FirmwareFvCrossFactsService.CrossKey);
        Assert.Equal(FactAvailability.Present, cross.Availability); Assert.Equal(1d, cross.NumericValue);
        Assert.DoesNotContain("頂層區段全數分解過", cross.Value);
        Assert.Contains("早停 1 個", cross.Value); Assert.Contains(reason, cross.Value);
        foreach (string key in new[] { UefiPeModuleFactsService.CountKey, UefiPeModuleFactsService.ListKey })
        {
            var pe = Fact(facts, key); Assert.Equal(FactAvailability.Unknown, pe.Availability);
            Assert.Null(pe.NumericValue); Assert.Contains("早停 1 個", pe.UnavailableReason);
        }
        var gaps = Fact(facts, UefiParseGapsFactsService.GapsKey);
        Assert.Equal(FactAvailability.Present, gaps.Availability); Assert.Equal(1d, gaps.NumericValue);
        Assert.Contains("共 1 處", gaps.Value); Assert.Contains(reason, gaps.Value);
        Assert.DoesNotContain("沒有任何截斷或損壞", gaps.Value);
        var tree = Fact(facts, UefiSectionTreeFactsService.TreeKey);
        Assert.Equal(FactAvailability.Present, tree.Availability); Assert.Equal(1d, tree.NumericValue);
        Assert.Contains("早停 1 個", tree.Value);
        Assert.Contains("早停 1 個", Fact(facts, UefiSectionTreeFactsService.DepthKey).Value);
        Assert.Contains("早停 1 個", Fact(facts, "ufv.fv.0.summary").Value);
        AssertExportedUnknownPe(facts);
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)]
    [InlineData(4)] [InlineData(5)] [InlineData(6)] [InlineData(7)]
    public void Exact_section_end_and_its_alignment_padding_are_complete(int length)
    {
        var s = UefiFvTestData.Section(0x19, new byte[length]);
        foreach (bool includePadding in new[] { false, true })
        {
            var stream = new byte[includePadding ? (s.Length + 3) & ~3 : s.Length]; s.CopyTo(stream, 0);
            var image = UefiFvTestData.BuildFv([Ffs(stream)]);
            var file = Assert.Single(Assert.Single(UefiFv.DecodeFvs(image)).Files);
            Assert.Equal(UefiSectionWalkStatus.Complete, file.SectionWalkStatus);
            Assert.Null(file.SectionStopReason); Assert.Single(file.Sections);
            var facts = UefiFvFactsService.CollectFromBytes(image, false, At);
            Assert.Equal(0d, Fact(facts, UefiParseGapsFactsService.GapsKey).NumericValue);
            Assert.Equal(FactAvailability.NotApplicable, Fact(facts, UefiPeModuleFactsService.CountKey).Availability);
        }
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(0x17)]
    public void Opaque_containers_do_not_count_as_a_syntax_stop(byte type)
    {
        var payload = type == 1 ? new byte[5] : type == 2 ? new byte[20] : new byte[4];
        if (type == 2) BitConverter.GetBytes((ushort)24).CopyTo(payload, 16);
        var image = UefiFvTestData.BuildFv([Ffs(UefiFvTestData.Section(type, payload))]);
        var file = Assert.Single(Assert.Single(UefiFv.DecodeFvs(image)).Files);
        Assert.Equal(UefiSectionWalkStatus.Complete, file.SectionWalkStatus); Assert.Single(file.Sections);
        var tree = Fact(UefiFvFactsService.CollectFromBytes(image, false, At), UefiSectionTreeFactsService.TreeKey);
        Assert.Contains("早停 0 個", tree.Value); Assert.Contains("它們的內容沒有被攤開", tree.Value);
    }

    [Fact]
    public void Raw_FFS_is_not_a_section_stream_even_when_its_bytes_resemble_a_PE_section()
    {
        var image = UefiFvTestData.BuildFv([Ffs(UefiFvTestData.Section(0x10, Pe()), 1)]);
        var file = Assert.Single(Assert.Single(UefiFv.DecodeFvs(image)).Files);
        Assert.Equal("RAW", file.TypeName); Assert.Equal(UefiSectionWalkStatus.NotApplicable, file.SectionWalkStatus);
        Assert.Empty(file.Sections); Assert.Null(file.SectionStopReason);
        var facts = UefiFvFactsService.CollectFromBytes(image, false, At);
        Assert.Contains("RAW 無區段 1 個", Fact(facts, FirmwareFvCrossFactsService.CrossKey).Value);
        Assert.Equal(FactAvailability.NotApplicable, Fact(facts, UefiPeModuleFactsService.CountKey).Availability);
        Assert.Equal(0d, Fact(facts, UefiParseGapsFactsService.GapsKey).NumericValue);
    }

    [Fact]
    public void Empty_section_stream_has_an_explicit_complete_status()
    {
        var image = UefiFvTestData.BuildFv([Ffs([])]);
        var file = Assert.Single(Assert.Single(UefiFv.DecodeFvs(image)).Files);
        Assert.Equal(UefiSectionWalkStatus.Complete, file.SectionWalkStatus); Assert.Empty(file.Sections);
        Assert.Equal(0d, Fact(UefiFvFactsService.CollectFromBytes(image, false, At), UefiParseGapsFactsService.GapsKey).NumericValue);
    }

    [Fact]
    public void A_good_PE_before_a_stop_remains_visible_but_does_not_establish_the_total()
    {
        var pe = UefiFvTestData.Section(0x10, Pe());
        var image = UefiFvTestData.BuildFv([Ffs([.. pe, 0, 0, 0, 0x19])]);
        var facts = UefiFvFactsService.CollectFromBytes(image, false, At);
        var count = Fact(facts, UefiPeModuleFactsService.CountKey);
        Assert.Equal(FactAvailability.Unknown, count.Availability); Assert.Null(count.NumericValue);
        Assert.Contains("已觀察 1 個 PE32", count.Value);
        var list = Fact(facts, UefiPeModuleFactsService.ListKey);
        Assert.Equal(FactAvailability.Present, list.Availability); Assert.Equal(1d, list.NumericValue);
        Assert.Contains("NATIVE", list.Value); Assert.Contains("早停 1 個", list.Value);
    }

    [Theory]
    [InlineData(0)] [InlineData(3)] [InlineData(1)] [InlineData(999)]
    public void Legacy_or_invalid_status_is_unknown_instead_of_a_completed_walk(int status)
    {
        var section = new UefiFvSection("PE32", 516, null, 0);
        var file = new UefiFvFile(FileGuid, "DRIVER", 540, true, false, null, [section])
            { SectionWalkStatus = (UefiSectionWalkStatus)status };
        // Status Complete is the positive control; RAW-only NotApplicable on DRIVER is not accepted.
        var fvs = new[] { Fv(file) }; var pe = UefiPeModuleFactsService.Collect(At, fvs, Pe());
        var count = Fact(pe, UefiPeModuleFactsService.CountKey);
        Assert.Equal(status == 1 ? FactAvailability.Present : FactAvailability.Unknown, count.Availability);
        if (status != 1) Assert.Null(count.NumericValue);
        var gaps = Fact(UefiParseGapsFactsService.Collect(At, fvs), UefiParseGapsFactsService.GapsKey);
        Assert.Equal(status == 1 ? FactAvailability.Present : FactAvailability.Unknown, gaps.Availability);
        var list = Fact(pe, UefiPeModuleFactsService.ListKey);
        Assert.Equal(FactAvailability.Present, list.Availability); Assert.Contains("NATIVE", list.Value);
    }

    [Fact]
    public void Positional_file_constructor_preserves_unknown_coverage_by_default()
    {
        var file = new UefiFvFile(FileGuid, "DRIVER", 24, true, false, null, []);
        Assert.Equal(UefiSectionWalkStatus.Unknown, file.SectionWalkStatus); Assert.Null(file.SectionStopReason);
        var pe = UefiPeModuleFactsService.Collect(At, [Fv(file)], []);
        Assert.Equal(FactAvailability.Unknown, Fact(pe, UefiPeModuleFactsService.CountKey).Availability);
        Assert.Equal(FactAvailability.Unknown, Fact(pe, UefiPeModuleFactsService.ListKey).Availability);
        Assert.Contains("完整度未知 1 個", Fact(pe, UefiPeModuleFactsService.CountKey).UnavailableReason);
        AssertExportedUnknownPe(pe);
        var legacyFv = new UefiFvInfo(0, 0, FileGuid, 1024, 2, 1, 0, 0, true, false,
            [file with { SectionWalkStatus = UefiSectionWalkStatus.Complete }]);
        Assert.Null(legacyFv.FileWalkComplete);
        var legacyPe = UefiPeModuleFactsService.Collect(At, [legacyFv], []);
        Assert.Equal(FactAvailability.Unknown, Fact(legacyPe, UefiPeModuleFactsService.CountKey).Availability);
        Assert.Contains("FFS 覆蓋未知", Fact(legacyPe, UefiPeModuleFactsService.CountKey).UnavailableReason);
    }

    [Fact]
    public void Missing_file_rows_do_not_manufacture_a_complete_count_or_absence()
    {
        var fv = Fv(new UefiFvFile(FileGuid, "DRIVER", 24, true, false, null, [])
            { SectionWalkStatus = UefiSectionWalkStatus.Complete }) with { FileCount = 3 };
        var pe = UefiPeModuleFactsService.Collect(At, [fv], []);
        Assert.Equal(FactAvailability.Unknown, Fact(pe, UefiPeModuleFactsService.CountKey).Availability);
        var gaps = Fact(UefiParseGapsFactsService.Collect(At, [fv]), UefiParseGapsFactsService.GapsKey);
        Assert.Equal(FactAvailability.Unknown, gaps.Availability); Assert.Null(gaps.NumericValue);
        Assert.Contains("缺少 2 筆檔案明細", gaps.UnavailableReason);
        var cross = FirmwareFvCrossFactsService.Collect(At, [fv]);
        Assert.Null(cross.NumericValue); Assert.Equal(FactAvailability.Unknown, cross.Availability);
        Assert.Contains("缺少 2 筆檔案明細", cross.Value);
    }

    [Fact]
    public void FFS_stops_and_section_stops_are_counted_separately_without_hiding_known_PE()
    {
        var good = Ffs(UefiFvTestData.Section(0x10, Pe()));
        var bad = Ffs([]); bad[0x14] = 1; // valid FV container, invalid FFS size
        var image = UefiFvTestData.BuildFv([good, bad]);
        var fv = Assert.Single(UefiFv.DecodeFvs(image)); Assert.Equal(1, fv.SkippedCount);
        Assert.Equal(UefiSectionWalkStatus.Complete, Assert.Single(fv.Files).SectionWalkStatus);
        var facts = UefiFvFactsService.CollectFromBytes(image, false, At);
        Assert.Equal(FactAvailability.Unknown, Fact(facts, UefiPeModuleFactsService.CountKey).Availability);
        var cross = Fact(facts, FirmwareFvCrossFactsService.CrossKey);
        Assert.Equal(FactAvailability.Unknown, cross.Availability); Assert.Null(cross.NumericValue);
        Assert.Contains("完整檔案總數未確認", cross.Value);
        Assert.Contains("NATIVE", Fact(facts, UefiPeModuleFactsService.ListKey).Value);
        var gaps = Fact(facts, UefiParseGapsFactsService.GapsKey);
        Assert.Equal(1d, gaps.NumericValue); Assert.Contains("FFS 容器走訪早停 1 處", gaps.Value);
        Assert.Contains("早停 0 個", gaps.Value);
        Assert.DoesNotContain("未過資料有效位元", Fact(facts, "ufv.fv.0.summary").Value);
    }

    [Theory]
    [InlineData(false, false)] [InlineData(false, true)]
    [InlineData(true, false)] [InlineData(true, true)]
    public void FV_and_FFS_header_checksums_are_projected_as_distinct_layers(bool badFv, bool badFfs)
    {
        var image = UefiFvTestData.BuildFv([Ffs(UefiFvTestData.Section(0x19, []))]);
        if (badFv) image[0] ^= 1;
        if (badFfs) image[0x48 + 0x10] ^= 1;
        var fv = Assert.Single(UefiFv.DecodeFvs(image)); Assert.Equal(!badFv, fv.HeaderChecksumOk);
        Assert.Equal(badFfs ? 1 : 0, fv.ChecksumMismatchCount);
        var facts = UefiFvFactsService.CollectFromBytes(image, false, At);
        foreach (var key in new[] { UefiFvFactsService.CountKey, FirmwareFvCrossFactsService.CrossKey })
        {
            string value = Fact(facts, key).Value;
            Assert.Contains(badFv ? "FV 表頭校驗和不符 1 個" : "FV 表頭校驗和全過", value);
            Assert.Contains(badFfs ? "FFS 表頭校驗和不符 1 個" : "已列 FFS 表頭校驗和全過", value);
            if (badFv) Assert.DoesNotContain("FV 表頭校驗和全過", value);
        }
    }

    [Fact]
    public void Tolerance_probe_does_not_claim_to_mutate_the_supplied_image_or_FV_count()
    {
        var fv = Assert.Single(UefiFv.DecodeFvs(UefiFvTestData.FvWithOneFile()));
        var one = Fact(UefiParseGapsFactsService.Collect(At, [fv]), UefiParseGapsFactsService.TolerantKey);
        var two = Fact(UefiParseGapsFactsService.Collect(At, [fv, fv]), UefiParseGapsFactsService.TolerantKey);
        Assert.Equal(one.Value, two.Value); Assert.Contains("三個固定合成 probe", one.Value);
        Assert.Contains("未對傳入映像做截斷或突變", one.Value); Assert.DoesNotContain("已就", one.Value);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void Invalid_or_partly_erased_FFS_header_does_not_prove_the_remaining_suffix_is_free(bool erasedHeader)
    {
        var good = Ffs(UefiFvTestData.Section(0x19, [1, 2, 3, 4]));
        var stop = erasedHeader ? new byte[24] : Ffs([]);
        if (!erasedHeader) stop[0x17] = 0x20;
        var image = UefiFvTestData.BuildFv([good, stop, Ffs(UefiFvTestData.Section(0x10, Pe()))]);
        var fv = Assert.Single(UefiFv.DecodeFvs(image)); Assert.Equal(0, fv.SkippedCount);
        Assert.False(fv.FileWalkComplete); Assert.Single(fv.Files);
        Assert.Contains(erasedHeader ? "非抹除資料" : "表頭狀態無效", fv.FileStopReason);
        var facts = UefiFvFactsService.CollectFromBytes(image, false, At);
        Assert.Equal(FactAvailability.Unknown, Fact(facts, UefiPeModuleFactsService.CountKey).Availability);
        Assert.Equal(1d, Fact(facts, UefiParseGapsFactsService.GapsKey).NumericValue);
        Assert.Contains("FFS 容器走訪早停 1 處", Fact(facts, FirmwareFvCrossFactsService.CrossKey).Value);
        AssertExportedUnknownPe(facts);
    }

    [Theory]
    [InlineData(1)] [InlineData(7)] [InlineData(23)]
    public void Non_erased_short_FFS_tail_is_a_recorded_stop(int tailLength)
    {
        var first = UefiFvTestData.BuildFv([Ffs(UefiFvTestData.Section(0x19, [1, 2, 3, 4]))]);
        var image = AppendFvTail(first, Enumerable.Repeat((byte)0xA5, tailLength).ToArray());
        var fv = Assert.Single(UefiFv.DecodeFvs(image)); Assert.False(fv.FileWalkComplete);
        Assert.Equal("FFS 尾端不足基本表頭且並非抹除資料", fv.FileStopReason); Assert.Equal(0, fv.SkippedCount);
        var facts = UefiFvFactsService.CollectFromBytes(image, false, At);
        Assert.Equal(1d, Fact(facts, UefiParseGapsFactsService.GapsKey).NumericValue); AssertExportedUnknownPe(facts);
    }

    [Theory]
    [InlineData(false, 7)] [InlineData(false, 23)] [InlineData(false, 32)]
    [InlineData(true, 7)] [InlineData(true, 23)] [InlineData(true, 32)]
    public void Entirely_erased_FFS_tail_uses_the_declared_polarity(bool polarity, int tailLength)
    {
        var ffs = Ffs(UefiFvTestData.Section(0x19, [1, 2, 3, 4]));
        if (polarity) ffs[0x17] = unchecked((byte)~7);
        var first = UefiFvTestData.BuildFv([ffs], extraAttributes: polarity ? 0x800u : 0);
        var image = AppendFvTail(first, Enumerable.Repeat(polarity ? (byte)0xFF : (byte)0, tailLength).ToArray());
        var fv = Assert.Single(UefiFv.DecodeFvs(image)); Assert.True(fv.FileWalkComplete);
        Assert.Null(fv.FileStopReason); Assert.Equal(0, fv.SkippedCount); Assert.Single(fv.Files);
        var facts = UefiFvFactsService.CollectFromBytes(image, false, At);
        Assert.Equal(0d, Fact(facts, UefiParseGapsFactsService.GapsKey).NumericValue);
        Assert.Equal(FactAvailability.NotApplicable, Fact(facts, UefiPeModuleFactsService.CountKey).Availability);
    }

    [Fact]
    public void Caller_supplied_long_stop_reasons_remain_exportable_with_unknown_coverage()
    {
        var files = Enumerable.Range(0, 3).Select(i => new UefiFvFile(FileGuid, "DRIVER", 24, true, false, null, [])
        {
            SectionWalkStatus = UefiSectionWalkStatus.Stopped,
            SectionStopReason = new string((char)('a' + i), 1000),
        }).Append(new UefiFvFile(FileGuid, "DRIVER", 24, true, false, null, [])).ToArray();
        var fv = new UefiFvInfo(0, 0, FileGuid, 1024, 2, 4, 0, 0, true, false, files)
            { FileWalkComplete = false, FileStopReason = new string('x', 1000) };
        var facts = UefiPeModuleFactsService.Collect(At, [fv], [])
            .Concat(UefiParseGapsFactsService.Collect(At, [fv]))
            .Concat(UefiSectionTreeFactsService.Collect(At, [fv]))
            .Append(FirmwareFvCrossFactsService.Collect(At, [fv])).ToArray();
        Assert.All(facts.Where(f => f.Availability == FactAvailability.Unknown),
            f => Assert.InRange(f.UnavailableReason!.Length, 1, 512));
        AssertExportedUnknownPe(facts);
    }

    private static byte[] AppendFvTail(byte[] source, byte[] tail)
    {
        byte[] image = [.. source, .. tail]; BitConverter.GetBytes((ulong)image.Length).CopyTo(image, 0x20);
        image[0x32] = image[0x33] = 0; int sum = 0;
        for (int i = 0; i < 0x48; i += 2) sum += BitConverter.ToUInt16(image, i);
        BitConverter.GetBytes(unchecked((ushort)-sum)).CopyTo(image, 0x32); return image;
    }

    private static HardwareFact Fact(IReadOnlyList<HardwareFact> facts, string key) => Assert.Single(facts, f => f.Key == key);
    private static void AssertExportedUnknownPe(IReadOnlyList<HardwareFact> facts)
    {
        var snapshot = HardwareSnapshotService.Create("3.36", facts, false);
        using var json = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        foreach (string key in new[] { UefiPeModuleFactsService.CountKey, UefiPeModuleFactsService.ListKey })
        {
            var item = Assert.Single(json.RootElement.GetProperty("facts").EnumerateArray(),
                f => f.GetProperty("key").GetString() == key);
            Assert.Equal("Unknown", item.GetProperty("availability").GetString());
            Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("value").GetString()));
            Assert.Equal(JsonValueKind.Null, item.GetProperty("numericValue").ValueKind);
            Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("unavailableReason").GetString()));
        }
    }
    private static UefiFvInfo Fv(UefiFvFile file) => new(0, 0, FileGuid, 1024, 2, 1, 0, 0, true, false, [file])
        { FileWalkComplete = true };
    private static byte[] Ffs(byte[] stream, byte type = 7)
    {
        var f = new byte[24 + stream.Length]; new Guid(FileGuid).ToByteArray().CopyTo(f, 0);
        f[0x12] = type; f[0x14] = (byte)f.Length; f[0x15] = (byte)(f.Length >> 8); f[0x16] = (byte)(f.Length >> 16);
        f[0x17] = 7; f[0x11] = 0xAA;
        f[0x10] = UefiFvTestData.ComputeFileHeaderChecksum(f[..24]); stream.CopyTo(f, 24); return f;
    }
    private static byte[] Pe()
    {
        var b = new byte[512]; b[0] = (byte)'M'; b[1] = (byte)'Z'; BitConverter.GetBytes(0x80).CopyTo(b, 0x3C);
        b[0x80] = (byte)'P'; b[0x81] = (byte)'E'; BitConverter.GetBytes((ushort)0x8664).CopyTo(b, 0x84);
        BitConverter.GetBytes((ushort)0xF0).CopyTo(b, 0x94); BitConverter.GetBytes((ushort)0x20B).CopyTo(b, 0x98);
        BitConverter.GetBytes((ushort)1).CopyTo(b, 0x98 + 68); return b;
    }
}

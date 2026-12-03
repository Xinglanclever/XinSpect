using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using Xunit;

namespace XinSpect.Tests;

/// <summary>
/// UEFI FV／FFS 解碼器的金標與契約：結構解析逐欄對得上規格、校驗和機制正確（FV 表頭 u16 總和為 0、
/// FFS 表頭扣 File/State 兩欄總和為 0）、抹除極性的狀態位元反相、損壞如實計數而非假裝沒看見、
/// 找不到 _FVH 時如實回空。服務層另測三態與 BIOS 區選取。
/// </summary>
public class UefiFvTests
{
    private static readonly DateTimeOffset At = new(2026, 10, 9, 0, 0, 0, TimeSpan.Zero);

    private static byte[] UiSection(string n) => UefiFvTestData.UiSection(n);
    private static byte[] Section(byte t, byte[] p) => UefiFvTestData.Section(t, p);
    private static byte[] FfsFile(string g, byte t, byte[][] s, byte? state = null, byte? attributes = null)
        => UefiFvTestData.FfsFile(g, t, s, state, attributes);
    private static byte[] BuildFv(System.Collections.Generic.IReadOnlyList<byte[]> files,
        int revision = 2, uint extraAttributes = 0, bool padFile = false)
        => UefiFvTestData.BuildFv(files, revision, extraAttributes, padFile);

    private const string Fs2Guid = "8C8CE578-8A3D-4F1C-9935-896185C32DD3"; // EFI_FIRMWARE_FILE_SYSTEM2_GUID

    // ── 金標建構器：按 UEFI PI Spec 逐欄編碼 ────────────────────────────────

    // 建構器已抽到 UefiFvTestData（單一來源）：
    //   UiSection／Section／FfsFile／ComputeFileHeaderChecksum／BuildFv
    // 抽出來的理由是 UefiParseGapsTests 也需要造合法 FV，
    // 而兩份 FV 合成器就是兩處漂移的來源。

    // ── 解碼器契約 ──────────────────────────────────────────────────────────

    [Fact]
    public void 金標FV_逐欄解出_檔案與UI名()
    {
        var f1 = FfsFile("9B680FCE-AD6B-4F3A-B60B-F59899003443", 0x05, [UiSection("DxeCore")]); // DXE_CORE
        var f2 = FfsFile("3C1FE63E-8EED-41A8-9D93-9D7E4B1B1A10", 0x07, [UiSection("TestDriver"), Section(0x19, [1, 2, 3, 4])]);
        var fv = BuildFv([f1, f2]);

        var fvs = UefiFv.DecodeFvs(fv);

        var info = Assert.Single(fvs);
        Assert.Equal(Fs2Guid, info.FileSystemGuid);
        Assert.Equal((ulong)fv.Length, info.Length);
        Assert.Equal(2, info.Revision);
        Assert.Equal(2, info.FileCount);
        Assert.Equal(0, info.SkippedCount);
        Assert.True(info.HeaderChecksumOk);

        Assert.Equal("9B680FCE-AD6B-4F3A-B60B-F59899003443", info.Files[0].Guid);
        Assert.Equal("DXE_CORE", info.Files[0].TypeName);
        Assert.Equal("DxeCore", info.Files[0].UiName);
        Assert.True(info.Files[0].HeaderChecksumOk);
        Assert.Equal("DRIVER", info.Files[1].TypeName);
        Assert.Equal("TestDriver", info.Files[1].UiName);
        Assert.Equal(2, info.Files[1].Sections.Count);
        Assert.Equal("RAW", info.Files[1].Sections[1].TypeName);
    }

    [Fact]
    public void FV表頭校驗和弄壞_如實標示且結構照常解析()
    {
        var fv = BuildFv([FfsFile("9B680FCE-AD6B-4F3A-B60B-F59899003443", 0x05, [UiSection("A")])]);
        fv[0x15] ^= 0xFF; // FileSystemGuid 內一位元組：不影響任何結構欄位，但 u16 總和不再為 0
        var info = Assert.Single(UefiFv.DecodeFvs(fv));
        Assert.False(info.HeaderChecksumOk);
        Assert.Equal(1, info.FileCount); // 結構照常解析——校驗和不符如實標示，不拒收
    }

    [Fact]
    public void FFS表頭校驗和弄壞_逐檔如實計數()
    {
        var f1 = FfsFile("9B680FCE-AD6B-4F3A-B60B-F59899003443", 0x05, [UiSection("A")]);
        f1[4] ^= 0xFF; // 弄壞 Name GUID 內一位元組——表頭總和不為 0
        var fv = BuildFv([f1]);

        var info = Assert.Single(UefiFv.DecodeFvs(fv));
        Assert.Equal(1, info.FileCount);
        Assert.Equal(1, info.ChecksumMismatchCount);
    }

    [Fact]
    public void FFS3大檔_ExtendedSize要讀對()
    {
        // FFS3：Attributes bit0 = 1、Size=0xFFFFFF、ExtendedSize u64 在 0x18、表頭 0x20
        var sections = UiSection("BigDriver");
        int size = 0x20 + sections.Length;
        var f = new byte[size];
        new Guid("11111111-2222-3333-4444-555555555555").ToByteArray().CopyTo(f, 0);
        f[0x12] = 0x07;
        f[0x13] = 0x01; // FFS_ATTRIB_LARGE_FILE
        f[0x14] = 0xFF; f[0x15] = 0xFF; f[0x16] = 0xFF;
        f[0x17] = 0x07;
        BitConverter.GetBytes((ulong)size).CopyTo(f, 0x18);
        int sum = 0;
        for (int i = 0; i < 0x20; i++) if (i != 0x11 && i != 0x17) sum += f[i];
        f[0x10] = (byte)(-(byte)sum & 0xFF);
        f[0x11] = 0xAA;
        Array.Copy(sections, 0, f, 0x20, sections.Length);

        var info = Assert.Single(UefiFv.DecodeFvs(BuildFv([f])));
        var file = Assert.Single(info.Files);
        Assert.Equal((ulong)size, file.Size);
        Assert.Equal("BigDriver", file.UiName);
    }

    [Fact]
    public void 抹除極性1_狀態位元反相後仍要判出有效()
    {
        // NOR 快閃的常態：erased = 全 1，狀態位元以「清除」表示成立 → 有效檔的 State 是 ~0x07
        var f1 = FfsFile("9B680FCE-AD6B-4F3A-B60B-F59899003443", 0x05, [UiSection("A")], state: unchecked((byte)~0x07));
        var fv = BuildFv([f1], extraAttributes: 0x0000_0800); // EFI_FVB2_ERASE_POLARITY

        var info = Assert.Single(UefiFv.DecodeFvs(fv));
        Assert.Equal(1, info.FileCount);
        Assert.Equal(0, info.SkippedCount);
    }

    [Fact]
    public void Pad檔_不計為檔案()
    {
        var f1 = FfsFile("9B680FCE-AD6B-4F3A-B60B-F59899003443", 0x05, [UiSection("A")]);
        var info = Assert.Single(UefiFv.DecodeFvs(BuildFv([f1], padFile: true)));
        Assert.Equal(1, info.FileCount);
    }

    [Fact]
    public void 檔案大小越界_如實計數略過並停止()
    {
        var f1 = FfsFile("9B680FCE-AD6B-4F3A-B60B-F59899003443", 0x05, [UiSection("A")]);
        f1[0x14] = 0xFF; f1[0x15] = 0xFF; f1[0x16] = 0xFF; // Size 超出 FV（且無 LARGE_FILE 屬性）
        var fv = BuildFv([f1]);

        var info = Assert.Single(UefiFv.DecodeFvs(fv));
        Assert.Equal(0, info.FileCount);
        Assert.Equal(1, info.SkippedCount);
    }

    [Fact]
    public void 找不到FVH_回空清單_不是錯誤()
    {
        Assert.Empty(UefiFv.DecodeFvs(new byte[0x1000]));
    }

    [Fact]
    public void 兩個FV_依序解出索引正確()
    {
        var f1 = FfsFile("9B680FCE-AD6B-4F3A-B60B-F59899003443", 0x05, [UiSection("A")]);
        var fvA = BuildFv([f1]);
        var fvB = BuildFv([f1]);
        // FV 之後補 8 位元組對齊再放第二個 FV
        var gap = (8 - fvA.Length % 8) % 8;
        var both = new byte[fvA.Length + gap + fvB.Length];
        Array.Copy(fvA, 0, both, 0, fvA.Length);
        Array.Copy(fvB, 0, both, fvA.Length + gap, fvB.Length);

        var fvs = UefiFv.DecodeFvs(both);
        Assert.Equal(2, fvs.Count);
        Assert.Equal(0, fvs[0].Index);
        Assert.Equal((ulong)0, fvs[0].Offset);
        Assert.Equal(1, fvs[1].Index);
        Assert.Equal((ulong)(fvA.Length + gap), fvs[1].Offset);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    [InlineData(3, true)]
    [InlineData(4, false)]
    [InlineData(4, true)]
    public void 外層候選早停保留前段但不能發布完整總數或沒有標記(int shape, bool withPrefix)
    {
        var valid = BuildFv([FfsFile("9B680FCE-AD6B-4F3A-B60B-F59899003443", 7, [UiSection("Preserved")])]);
        byte[] prefix = withPrefix ? valid : [];
        var bad = new byte[shape == 4 ? 0x2C : 0x40];
        BitConverter.GetBytes(UefiFv.FvhSignature).CopyTo(bad, 0x28);
        BitConverter.GetBytes(shape == 2 ? ulong.MaxValue : shape == 1 ? 0x3Ful : 0x40ul).CopyTo(bad, 0x20);
        if (shape != 4) BitConverter.GetBytes((ushort)(shape == 0 ? 0x20 : shape == 3 ? 0xFFFF : 0x40)).CopyTo(bad, 0x30);
        byte[] image = shape == 4 ? [.. prefix, .. bad] : [.. prefix, .. bad, .. valid];
        var original = image.ToArray(); var scan = UefiFv.DecodeFvsDetailed(image);
        Assert.False(scan.ScanComplete); Assert.Equal((ulong)prefix.Length, scan.StopOffset);
        Assert.Equal(withPrefix ? 2 : 1, scan.CandidatesSeen);
        Assert.Equal(withPrefix ? 1 : 0, scan.Volumes.Count);
        Assert.Equal(scan.Volumes.Count, UefiFv.DecodeFvs(image).Count); Assert.Equal(original, image);
        if (withPrefix) Assert.Equal("Preserved", Assert.Single(Assert.Single(scan.Volumes).Files).UiName);
        Assert.Contains("後續未掃描", scan.Description); Assert.NotEmpty(scan.StopReason!);
        var facts = UefiFvFactsService.CollectFromBytes(image, true, At);
        foreach (var key in new[] { UefiFvFactsService.CountKey, FirmwareFvCrossFactsService.CrossKey })
        {
            var fact = Assert.Single(facts, f => f.Key == key);
            Assert.Equal(FactAvailability.Unknown, fact.Availability); Assert.Null(fact.NumericValue);
            Assert.Equal(FactTrustLevel.Unknown, fact.Trust); Assert.NotEmpty(fact.Value);
            Assert.InRange(fact.UnavailableReason!.Length, 1, 512);
            Assert.DoesNotContain("未找到可辨識", fact.Value);
        }
        Assert.Equal(withPrefix, facts.Any(f => f.Key == "ufv.fv.0.summary" && f.Value.Contains("Preserved")));
        using var json = JsonDocument.Parse(HardwareSnapshotService.ToJson(HardwareSnapshotService.Create("3.36", facts, false)));
        foreach (var key in new[] { UefiFvFactsService.CountKey, FirmwareFvCrossFactsService.CrossKey })
        {
            var item = Assert.Single(json.RootElement.GetProperty("facts").EnumerateArray(), f => f.GetProperty("key").GetString() == key);
            Assert.Equal("Unknown", item.GetProperty("availability").GetString());
            Assert.Equal(JsonValueKind.Null, item.GetProperty("numericValue").ValueKind);
            Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("value").GetString()));
        }
    }

    [Fact]
    public void 詳細掃描區分無候選與已解析空FV並保留舊API結果()
    {
        foreach (int length in new[] { 0, 43, 44, 63, 64, 4096 })
        {
            var scan = UefiFv.DecodeFvsDetailed(new byte[length]);
            Assert.True(scan.ScanComplete); Assert.Equal(0, scan.CandidatesSeen); Assert.Empty(scan.Volumes);
            Assert.Null(scan.StopOffset); Assert.Null(scan.StopReason);
            var facts = UefiFvFactsService.CollectFromBytes(new byte[length], false, At);
            var count = Assert.Single(facts, f => f.Key == UefiFvFactsService.CountKey);
            Assert.Equal(FactAvailability.Present, count.Availability); Assert.Equal(0, count.NumericValue);
            Assert.Equal(FactAvailability.NotApplicable, Assert.Single(facts, f => f.Key == FirmwareFvCrossFactsService.CrossKey).Availability);
        }
        byte[] image = [.. BuildFv([]), .. new byte[16], .. BuildFv([])];
        var complete = UefiFv.DecodeFvsDetailed(image);
        Assert.True(complete.ScanComplete); Assert.Equal(2, complete.CandidatesSeen); Assert.Equal(2, complete.Volumes.Count);
        var all = UefiFvFactsService.CollectFromBytes(image, false, At);
        Assert.Equal(2, all.Single(f => f.Key == UefiFvFactsService.CountKey).NumericValue);
        var cross = all.Single(f => f.Key == FirmwareFvCrossFactsService.CrossKey);
        Assert.Equal(FactAvailability.Present, cross.Availability); Assert.Equal(0, cross.NumericValue);
        Assert.Null(cross.UnavailableReason);
    }
    [Fact]
    public void GUID_DEFINED區段_標出引擎名與資料位移_不解壓()
    {
        // GUID_DEFINED 區段：4 位元組頭 + GUID(16) + DataOffset(u16) + Attributes(u16) + 資料
        var guid = UefiFv.GuidLzmaCustomDecompress.ToByteArray();
        var payload = new byte[0x18 + 3];
        Array.Copy(guid, payload, 16);
        BitConverter.GetBytes((ushort)0x18).CopyTo(payload, 16); // DataOffset
        BitConverter.GetBytes((ushort)0).CopyTo(payload, 18);
        payload[0x18] = 0x5D; payload[0x19] = 0x00; payload[0x1A] = 0x00; // LZMA 屬性前幾位（不解壓，僅示意）
        var sect = Section(0x02, payload);
        var f1 = FfsFile("9B680FCE-AD6B-4F3A-B60B-F59899003443", 0x07, [sect]);

        var info = Assert.Single(UefiFv.DecodeFvs(BuildFv([f1])));
        var guidSect = Assert.Single(info.Files[0].Sections);
        Assert.Equal("GUID_DEFINED", guidSect.TypeName);
        Assert.NotNull(guidSect.Extra);
        Assert.Contains("LZMA", guidSect.Extra);
        Assert.Contains("不解壓", guidSect.Extra);
    }

    [Fact]
    public void 未收錄的型別代碼_回原始代碼不猜名()
    {
        Assert.Equal("未收錄 (0x77)", UefiFv.FileTypeName(0x77));
        Assert.Equal("未收錄 (0x99)", UefiFv.SectionTypeName(0x99));
        Assert.Equal("DRIVER", UefiFv.FileTypeName(0x07));
    }

    public static IEnumerable<object[]> InvalidExtensionSizes()
    {
        for (uint size = 0; size < 20; size++) yield return [size, "小於固定結構"];
        foreach (uint size in new uint[] { 65, 0x7FFF_FFFF, 0x8000_0000, uint.MaxValue })
            yield return [size, "超出磁碟區"];
    }

    [Theory]
    [MemberData(nameof(InvalidExtensionSizes))]
    public void 無效延伸長度不能退回普通起點或發布完整零(uint size, string reason)
    {
        var image = ExtendedFv(0xC0, size, bait: true);
        AssertInvalidExtension(image, reason);
    }

    [Theory]
    [InlineData(0xF0)] [InlineData(0x100)] [InlineData(0x104)] [InlineData(0xFFFC)]
    public void 非零延伸位移的固定結構須完全位於自己FV內(int offset)
    {
        AssertInvalidExtension(ExtendedFv((ushort)offset, 20, bait: true), "固定結構超出");
    }

    [Theory]
    [InlineData(0x49)] [InlineData(0xC1)] [InlineData(0xFF)]
    public void 延伸位移須依規格四位元組對齊(int offset)
    {
        AssertInvalidExtension(ExtendedFv((ushort)offset, 20, bait: true), "未對齊");
    }

    [Theory]
    [InlineData(4)] [InlineData(0x20)] [InlineData(0x34)]
    public void 延伸固定結構不得與FV固定欄位交疊(int offset)
    {
        AssertInvalidExtension(ExtendedFv((ushort)offset, 20, bait: true), "固定表頭重疊");
    }

    [Fact]
    public void 延伸結尾不得讓FFS重新從宣告FV表頭內開始()
    {
        AssertInvalidExtension(ExtendedFv(0x60, 20, headerLength: 0xA0, bait: true), "起點落在 FV 表頭內");
    }

    [Theory]
    [InlineData(20, false)] [InlineData(20, true)]
    [InlineData(24, false)] [InlineData(24, true)]
    [InlineData(28, false)] [InlineData(28, true)]
    public void 合法延伸結構按結尾對齊且容許HeaderLength涵蓋延伸結構(int size, bool includedInHeader)
    {
        int firstFile = (0x60 + size + 7) & ~7;
        var image = ExtendedFv(0x60, (uint)size, headerLength: includedInHeader ? firstFile : 0x48);
        WriteExtensionPad(image, 0x60, size);
        for (int i = 0x60 + size; i < firstFile; i++) image[i] = 0xA5; // 只略過對齊，不能把padding當FFS。
        var file = FfsFile("9B680FCE-AD6B-4F3A-B60B-F59899003443", 7, [UiSection("AfterExtension")]);
        file.CopyTo(image, firstFile);
        FixFvChecksum(image);
        var original = image.ToArray();
        var scan = UefiFv.DecodeFvsDetailed(image); var fv = Assert.Single(scan.Volumes);
        Assert.True(scan.ScanComplete); Assert.True(fv.ExtHeader); Assert.True(fv.HeaderChecksumOk);
        Assert.True(fv.FileWalkComplete); Assert.Null(fv.FileStopReason);
        Assert.Equal("AfterExtension", Assert.Single(fv.Files).UiName); Assert.Equal(0, fv.SkippedCount);
        var facts = UefiFvFactsService.CollectFromBytes(image, false, At);
        var cross = Assert.Single(facts, x => x.Key == FirmwareFvCrossFactsService.CrossKey);
        Assert.Equal(FactAvailability.Present, cross.Availability); Assert.Equal(1d, cross.NumericValue);
        Assert.Equal(0d, Assert.Single(facts, x => x.Key == UefiParseGapsFactsService.GapsKey).NumericValue);
        Assert.Equal(original, image);
    }

    [Theory]
    [InlineData(20)] [InlineData(24)]
    public void 延伸結構恰好到FV結尾是可確認的空FFS集合(int size)
    {
        var image = ExtendedFv(0x60, (uint)size, length: 0x60 + size);
        WriteExtensionPad(image, 0x60, size); FixFvChecksum(image);
        var fv = Assert.Single(UefiFv.DecodeFvs(image));
        Assert.True(fv.HeaderChecksumOk); Assert.True(fv.FileWalkComplete); Assert.Empty(fv.Files);
        Assert.Null(fv.FileStopReason); Assert.Equal(0, fv.SkippedCount);
        var facts = UefiFvFactsService.CollectFromBytes(image, false, At);
        Assert.Equal(0d, Assert.Single(facts, x => x.Key == FirmwareFvCrossFactsService.CrossKey).NumericValue);
        Assert.Equal(FactAvailability.NotApplicable, Assert.Single(facts, x => x.Key == UefiPeModuleFactsService.CountKey).Availability);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void 內層延伸失敗不阻斷外層FV掃描並傳到正式快照與明細列(bool withPrefix)
    {
        var good = UefiFvTestData.FvWithOneFile("FollowingVolume");
        var bad = ExtendedFv(0xF4, 20, bait: true); // 只有12 bytes留在自己的FV，不能借下一個FV。
        byte[] image = withPrefix ? [.. good, .. bad, .. good] : [.. bad, .. good];
        var original = image.ToArray(); var scan = UefiFv.DecodeFvsDetailed(image);
        Assert.True(scan.ScanComplete); Assert.Equal(withPrefix ? 3 : 2, scan.CandidatesSeen);
        var broken = scan.Volumes[withPrefix ? 1 : 0];
        Assert.False(broken.FileWalkComplete); Assert.Empty(broken.Files); Assert.True(broken.ExtHeader);
        Assert.Equal("FollowingVolume", Assert.Single(scan.Volumes[^1].Files).UiName);
        var facts = UefiFvFactsService.CollectFromBytes(image, false, At);
        var count = Assert.Single(facts, x => x.Key == UefiFvFactsService.CountKey);
        Assert.Equal(FactAvailability.Present, count.Availability); Assert.Equal((double)scan.Volumes.Count, count.NumericValue);
        var gaps = Assert.Single(facts, x => x.Key == UefiParseGapsFactsService.GapsKey);
        Assert.Equal(FactAvailability.Present, gaps.Availability); Assert.Equal(1d, gaps.NumericValue);
        using var json = JsonDocument.Parse(HardwareSnapshotService.ToJson(HardwareSnapshotService.Create("3.36", facts, false)));
        foreach (var key in new[] { UefiPeModuleFactsService.CountKey, UefiPeModuleFactsService.ListKey, FirmwareFvCrossFactsService.CrossKey })
        {
            var fact = Assert.Single(facts, x => x.Key == key);
            Assert.Equal(FactAvailability.Unknown, fact.Availability); Assert.Null(fact.NumericValue);
            Assert.InRange(fact.UnavailableReason!.Length, 1, 512);
            var item = Assert.Single(json.RootElement.GetProperty("facts").EnumerateArray(), x => x.GetProperty("key").GetString() == key);
            Assert.Equal("Unknown", item.GetProperty("availability").GetString());
            Assert.Equal(JsonValueKind.Null, item.GetProperty("numericValue").ValueKind);
            Assert.False(string.IsNullOrWhiteSpace(item.GetProperty("value").GetString()));
        }
        var rows = UefiFvFactsService.DescribeRows(new FakeSpiPci(), new FakeSpiFlashMmio(Fregs, MakeFlash(image)));
        var row = rows[withPrefix ? 1 : 0];
        Assert.Contains(broken.FileStopReason!, row.Detail); Assert.Contains("FFS 走訪未完成", row.Files);
        Assert.DoesNotContain("無已生效檔案", row.Files); Assert.Equal(original, image);
    }

    [Fact]
    public void 零延伸位移仍依普通HeaderLength解析且保留舊API()
    {
        var image = ExtendedFv(0, 0, bait: true); var scan = UefiFv.DecodeFvsDetailed(image);
        var fv = Assert.Single(scan.Volumes); Assert.False(fv.ExtHeader); Assert.True(fv.FileWalkComplete);
        Assert.Equal("FallbackBait", Assert.Single(fv.Files).UiName);
        var legacy = Assert.Single(UefiFv.DecodeFvs(image));
        Assert.Equal(fv.Offset, legacy.Offset); Assert.Equal(fv.FileWalkComplete, legacy.FileWalkComplete);
        Assert.Equal(Assert.Single(fv.Files).UiName, Assert.Single(legacy.Files).UiName);
    }

    private static void AssertInvalidExtension(byte[] image, string reason)
    {
        var original = image.ToArray(); var scan = UefiFv.DecodeFvsDetailed(image);
        var fv = Assert.Single(scan.Volumes); Assert.True(scan.ScanComplete); Assert.Equal(1, scan.CandidatesSeen);
        Assert.True(fv.ExtHeader); Assert.True(fv.HeaderChecksumOk); Assert.False(fv.FileWalkComplete);
        Assert.Contains(reason, fv.FileStopReason); Assert.InRange(fv.FileStopReason!.Length, 1, 100);
        Assert.Empty(fv.Files); Assert.Equal(0, fv.FileCount); Assert.Equal(0, fv.SkippedCount);
        var facts = UefiFvFactsService.CollectFromBytes(image, false, At);
        foreach (string key in new[] { UefiPeModuleFactsService.CountKey, UefiPeModuleFactsService.ListKey, FirmwareFvCrossFactsService.CrossKey })
        {
            var fact = Assert.Single(facts, x => x.Key == key);
            Assert.Equal(FactAvailability.Unknown, fact.Availability); Assert.Null(fact.NumericValue);
            Assert.NotEmpty(fact.Value); Assert.Contains(reason, fact.UnavailableReason);
            Assert.InRange(fact.UnavailableReason!.Length, 1, 512);
        }
        Assert.Equal(1d, Assert.Single(facts, x => x.Key == UefiParseGapsFactsService.GapsKey).NumericValue);
        var summary = Assert.Single(facts, x => x.Key == "ufv.fv.0.summary");
        Assert.Contains("宣告延伸標頭", summary.Value); Assert.Contains(reason, summary.Value);
        Assert.DoesNotContain("FallbackBait", summary.Value); Assert.Equal(original, image);
    }

    private static byte[] ExtendedFv(ushort offset, uint size, int length = 0x100, int headerLength = 0x48, bool bait = false)
    {
        var image = new byte[length]; BuildFv([]).CopyTo(image, 0);
        BitConverter.GetBytes((ulong)length).CopyTo(image, 0x20);
        BitConverter.GetBytes((ushort)headerLength).CopyTo(image, 0x30);
        if (bait) FfsFile("9B680FCE-AD6B-4F3A-B60B-F59899003443", 7, [UiSection("FallbackBait")]).CopyTo(image, headerLength);
        if (offset >= 0x38 && offset + 20 <= image.Length)
        {
            new Guid("11111111-2222-3333-4444-555555555555").ToByteArray().CopyTo(image, offset);
            BitConverter.GetBytes(size).CopyTo(image, offset + 16);
            if (size is >= 24 and <= 64 && offset + size <= (uint)image.Length)
            {
                BitConverter.GetBytes((ushort)(size - 20)).CopyTo(image, offset + 20);
                BitConverter.GetBytes((ushort)0x7FFF).CopyTo(image, offset + 22); // 未解碼的延伸entry型別。
            }
        }
        BitConverter.GetBytes(offset).CopyTo(image, 0x34); FixFvChecksum(image); return image;
    }

    private static void WriteExtensionPad(byte[] image, int offset, int size)
    {
        int padSize = offset + size - 0x48;
        image[0x48 + 0x12] = UefiFv.FileTypePad; image[0x48 + 0x14] = (byte)padSize; image[0x48 + 0x17] = 7;
        image[0x48 + 0x10] = UefiFvTestData.ComputeFileHeaderChecksum(image[0x48..0x60]);
        image[0x48 + 0x11] = 0xAA;
    }

    private static void FixFvChecksum(byte[] image)
    {
        image[0x32] = image[0x33] = 0; ushort sum = 0;
        for (int i = 0; i < BitConverter.ToUInt16(image, 0x30); i += 2) sum += BitConverter.ToUInt16(image, i);
        BitConverter.GetBytes((ushort)(0 - sum)).CopyTo(image, 0x32);
    }

    // ── 服務層：BIOS 區選取與三態 ──────────────────────────────────────────

    private const ulong FlashBase = 0xFFF00000;
    private const ulong SpiBar = 0xFED10000;

    // 描述符 0x000-0x00F、BIOS 0x010-0x02F（128 KiB）→ 快閃 192 KiB
    private static readonly uint[] Fregs =
    [
        SyntheticFixtures.EncodeFreg(0x000, 0x00F),
        SyntheticFixtures.EncodeFreg(0x010, 0x02F),
        0, 0, 0, 0,
    ];

    private static byte[] MakeFlash(byte[] biosFv)
    {
        var flash = new byte[0x30000]; // (0x02F + 1) × 4096
        Array.Copy(biosFv, 0, flash, 0x10000, biosFv.Length);
        return flash;
    }

    [Fact]
    public void BIOS區有FV_給出總數與逐FV摘要()
    {
        var fv = BuildFv([FfsFile("9B680FCE-AD6B-4F3A-B60B-F59899003443", 0x05, [UiSection("DxeCore")])]);
        var facts = UefiFvFactsService.Collect(new FakeSpiPci(), new FakeSpiFlashMmio(Fregs, MakeFlash(fv)), At);

        var count = facts.Single(x => x.Key == UefiFvFactsService.CountKey);
        Assert.Equal(FactAvailability.Present, count.Availability);
        Assert.Equal(1, count.NumericValue);
        Assert.Contains("1 個韌體磁碟區", count.Value);
        Assert.Contains("不構成對韌體真偽的判決", count.Value);

        var summary = Assert.Single(facts, x => x.Key == "ufv.fv.0.summary");
        Assert.Contains("DxeCore", summary.Value);
        Assert.Contains("DXE_CORE", summary.Value);
        Assert.Contains("GUID " + Fs2Guid, summary.Value);
    }

    [Fact]
    public void BIOS區沒有FV_如實回0並說明不猜()
    {
        var facts = UefiFvFactsService.Collect(new FakeSpiPci(), new FakeSpiFlashMmio(Fregs, new byte[0x30000]), At);
        var count = facts.Single(x => x.Key == UefiFvFactsService.CountKey);
        Assert.Equal(FactAvailability.Present, count.Availability);
        Assert.Equal(0, count.NumericValue);
        Assert.Contains("未找到", count.Value);
        Assert.Contains("不猜", count.Value);
    }

    [Fact]
    public void 全空FREG_如實標不適用()
    {
        uint[] empty = [0, 0, 0, 0, 0, 0];
        var fact = Assert.Single(UefiFvFactsService.Collect(new FakeSpiPci(), new FakeSpiFlashMmio(empty, new byte[0x1000]), At));
        Assert.Equal(FactAvailability.NotApplicable, fact.Availability);
    }

    [Fact]
    public void 讀取中斷_如實標讀取失敗()
    {
        var fv = BuildFv([FfsFile("9B680FCE-AD6B-4F3A-B60B-F59899003443", 0x05, [UiSection("A")])]);
        var fact = Assert.Single(UefiFvFactsService.Collect(
            new FakeSpiPci(),
            new FakeSpiFlashMmio(Fregs, MakeFlash(fv), failAt: FlashBase + 0x18000), At));
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Contains("讀取失敗", fact.UnavailableReason);
    }

    // 以下假件與 SpiEntropyServiceTests 同形（每檔私有、不共用）——IPciConfigReader／IMmioReader 的假後端。
    private sealed class FakeSpiPci : IPciConfigReader
    {
        public bool Available => true;
        public string? UnavailableReason => null;

        public uint? ReadDword(byte bus, byte device, byte function, uint register) =>
            (device, function, register) switch
            {
                (0x1F, 5, 0x00) => 0x06C0_8086,
                (0x1F, 5, 0x10) => (uint)SpiBar,
                _ => 0xFFFF_FFFF,
            };
    }

    private sealed class FakeSpiFlashMmio(uint[] fregs, byte[] flash, ulong? failAt = null) : IMmioReader
    {
        public bool Available => true;
        public string? UnavailableReason => null;
        public string? LastFailReason => "測試假件：讀取被拒";

        public byte[]? ReadBlock(ulong address, int length)
        {
            if (failAt is { } at && address >= at) return null;

            if (address == SpiBar)
            {
                var block = new byte[0x88];
                for (int i = 0; i < fregs.Length; i++)
                    BitConverter.GetBytes(fregs[i]).CopyTo(block, 0x54 + i * 4);
                return block;
            }
            ulong mappedBase = 0x1_0000_0000UL - (ulong)flash.Length;
            if (address >= mappedBase && address - mappedBase < (ulong)flash.Length)
            {
                ulong off = address - mappedBase;
                if (off + (ulong)length > (ulong)flash.Length) return null;
                return flash[(int)off..(int)(off + (ulong)length)];
            }
            return null;
        }
    }
}

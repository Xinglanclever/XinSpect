using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;
using XinSpect;

namespace XinSpect.Tests;

/// <summary>
/// Synthetic raw EDID → CTA parser → injected facts → real snapshot/JSON consumers.
/// Author handoff is UNCOMPILED / UNRUN. HDMI minimum-prefix and short-block
/// diagnostics require the paired edid-cta-wire-batch decoder candidate.
/// No registry, WMI, native collector, or HdrCapabilityService is invoked.
/// </summary>
public class EdidCtaRenderingTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
    private const string Unconfirmed = "尚未確認（EDID／CTA 資料不完整）";

    [Theory]
    [InlineData(0x00, "RGB 未宣告可選、YCbCr 未宣告可選")]
    [InlineData(0x40, "RGB 可選、YCbCr 未宣告可選")]
    [InlineData(0x80, "RGB 未宣告可選、YCbCr 可選")]
    [InlineData(0xC0, "RGB 可選、YCbCr 可選")]
    public void VcdbQuantization_UsesDistinctQsRgbAndQyYcbcrBits(int flags, string expected)
    {
        byte[] edid = Edid(Block(7, 0, (byte)flags));
        var parsed = Cta861.ParseExtensionsWithDiagnostics(edid);
        var vcdb = Cta861.VideoCapability(Assert.Single(parsed.Extensions));
        Assert.NotNull(vcdb);
        Assert.Equal((byte)flags, vcdb.Value.Flags);
        var fact = Get(CollectValid(edid), EdidCtaFactsService.VcdbKey);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Contains(expected, fact.Value);
    }

    [Theory]
    [InlineData(4, 0, "PT 掃描：未提供資料")]
    [InlineData(4, 1, "PT 掃描：只過掃描")]
    [InlineData(4, 2, "PT 掃描：只欠掃描")]
    [InlineData(4, 3, "PT 掃描：過掃描與欠掃描皆可")]
    [InlineData(2, 0, "IT 掃描：不支援該類視訊格式")]
    [InlineData(2, 1, "IT 掃描：只過掃描")]
    [InlineData(2, 2, "IT 掃描：只欠掃描")]
    [InlineData(2, 3, "IT 掃描：過掃描與欠掃描皆可")]
    [InlineData(0, 0, "CE 掃描：不支援該類視訊格式")]
    [InlineData(0, 1, "CE 掃描：只過掃描")]
    [InlineData(0, 2, "CE 掃描：只欠掃描")]
    [InlineData(0, 3, "CE 掃描：過掃描與欠掃描皆可")]
    public void VcdbScanFields_HaveIndependentFourCodeSemantics(int shift, int code, string expected)
    {
        var fact = Get(CollectValid(Edid(Block(7, 0, (byte)(0xC0 | (code << shift))))),
            EdidCtaFactsService.VcdbKey);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Contains(expected, fact.Value);
        Assert.DoesNotContain("4:3", fact.Value);
        Assert.DoesNotContain("16:9", fact.Value);
        Assert.DoesNotContain("IT 內容", fact.Value);
        Assert.DoesNotContain("保留值", fact.Value);
    }

    [Fact]
    public void Vcdb5dWitness_RetainsAllThreeScanFieldsAndCorrectQuantization()
    {
        var fact = Get(CollectValid(Edid(Block(7, 0, 0x5D))), EdidCtaFactsService.VcdbKey);
        Assert.Contains("RGB 可選、YCbCr 未宣告可選", fact.Value);
        Assert.Contains("PT 掃描：只過掃描；IT 掃描：過掃描與欠掃描皆可；CE 掃描：只過掃描", fact.Value);
    }

    [Fact]
    public void MissingVcdb_DescribesScanBehaviorWithoutAspectRatioOrItContentClaims()
    {
        var fact = Get(CollectValid(Edid()), EdidCtaFactsService.VcdbKey);
        Assert.Equal(FactAvailability.NotApplicable, fact.Availability);
        Assert.Contains("量化選擇與 PT／IT／CE 掃描行為", fact.UnavailableReason);
        Assert.DoesNotContain("畫面比例", fact.UnavailableReason!);
        Assert.DoesNotContain("IT 內容", fact.UnavailableReason!);
    }

    [Theory]
    [InlineData(0x00, 0x80, true, false, false)]
    [InlineData(0x00, 0x40, false, true, false)]
    [InlineData(0x00, 0xC0, true, true, false)]
    [InlineData(0x80, 0xC0, true, true, true)]
    [InlineData(0xD8, 0x00, false, false, true)]
    public void Colorimetry_RendersBothBytesWithoutSwappingDciP3AndIctcp(
        int first, int second, bool dciP3, bool ictcp, bool bt2020Rgb)
    {
        byte[] edid = Edid(Block(7, 5, (byte)first, (byte)second));
        var parsed = Cta861.ParseExtensionsWithDiagnostics(edid);
        var decoded = Cta861.Colorimetry(Assert.Single(parsed.Extensions));
        Assert.NotNull(decoded);
        Assert.Equal((byte)first, decoded.Value.Colorimetry);
        Assert.Equal((byte)second, decoded.Value.MetadataDescriptor);
        var fact = Get(CollectValid(edid), EdidCtaFactsService.ColorimetryKey);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(dciP3, fact.Value.Contains("DCI-P3", StringComparison.Ordinal));
        Assert.Equal(ictcp, fact.Value.Contains("ICtCp", StringComparison.Ordinal));
        Assert.Equal(bt2020Rgb, fact.Value.Contains("BT2020RGB", StringComparison.Ordinal));
        Assert.Contains($"位元 {first:X2} {second:X2}", fact.Value);
        Assert.DoesNotContain("一位都沒設", fact.Value);
    }

    [Theory]
    [InlineData(0x00)]
    [InlineData(0x01)]
    [InlineData(0x3F)]
    public void Colorimetry_NoKnownDeclaration_PreservesUninterpretedLowBits(int second)
    {
        var fact = Get(CollectValid(Edid(Block(7, 5, 0, (byte)second))), EdidCtaFactsService.ColorimetryKey);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Contains("未宣告本版可解讀的色度學能力", fact.Value);
        Assert.Contains($"位元 00 {second:X2}", fact.Value);
        Assert.DoesNotContain("一位都沒設", fact.Value);
        Assert.DoesNotContain("DCI-P3", fact.Value);
        Assert.DoesNotContain("ICtCp", fact.Value);
    }

    [Fact]
    public void Colorimetry_ExistingFirstByteDeclarationsAreAllRetained()
    {
        var fact = Get(CollectValid(Edid(Block(7, 5, 0xFF, 0))), EdidCtaFactsService.ColorimetryKey);
        string[] names = ["xvYCC601", "xvYCC709", "sYCC601", "opYCC601／AdobeYCC601",
            "opRGB／AdobeRGB", "BT2020cYCC", "BT2020YCC", "BT2020RGB"];
        foreach (string name in names) Assert.Contains(name, fact.Value);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void HdmiVsdb_OptionalClockPresenceFollowsRawPayloadLength(int length)
    {
        byte[] payload = new byte[] { 0x03, 0x0C, 0x00, 0x10, 0x00, 0xB9, 0x3C, 0xA0 }.Take(length).ToArray();
        byte[] edid = Edid(Block(3, payload));
        var parsed = Cta861.ParseExtensionsWithDiagnostics(edid);
        var decoded = Cta861.HdmiVsdb(Assert.Single(parsed.Extensions));
        Assert.NotNull(decoded);
        Assert.Equal(length, decoded!.RawPayloadLength);
        Assert.Equal("1.0.0.0", decoded.PhysicalAddress);
        Assert.Equal(length >= 7 ? 300 : 0, decoded.MaxTmdsClockMhz);
        var fact = Get(CollectValid(edid), EdidCtaFactsService.HdmiVsdbKey);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Contains("實體位址 1.0.0.0", fact.Value);
        if (length < 7)
        {
            Assert.Contains("最大 TMDS 時脈未宣告", fact.Value);
            Assert.DoesNotContain("MHz", fact.Value);
        }
        else Assert.Contains("最大 TMDS 時脈 300 MHz", fact.Value);
        Assert.DoesNotContain("最大 TMDS 時脈 0 MHz", fact.Value);
        if (length == 5) Assert.Contains("深色 未宣告", fact.Value);
        else
        {
            Assert.Contains("30 位元", fact.Value);
            Assert.Contains("36 位元", fact.Value);
            Assert.Contains("YCbCr 4:4:4 深色", fact.Value);
            Assert.Contains("支援 ACP／ISRC 內容", fact.Value);
            Assert.Contains("DVI 雙鏈", fact.Value);
        }
    }

    [Fact]
    public void HdmiVsdb_PresentClockByteZero_KeepsExistingCodeZeroRendering()
    {
        var fact = Get(CollectValid(Edid(Block(3, 3, 0x0C, 0, 0x10, 0, 0, 0))), EdidCtaFactsService.HdmiVsdbKey);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Contains("最大 TMDS 時脈 0 MHz", fact.Value);
        Assert.DoesNotContain("最大 TMDS 時脈未宣告", fact.Value);
    }

    [Fact]
    public void HdmiVsdb_CompletePrefix_RetainsExistingDeepColorAndTailFlagText()
    {
        var fact = Get(CollectValid(Edid(Block(3, 3, 0x0C, 0, 0x10, 0, 0xF9, 0x3C, 0xA0))),
            EdidCtaFactsService.HdmiVsdbKey);
        foreach (string text in new[] { "30 位元", "36 位元", "48 位元", "YCbCr 4:4:4 深色",
            "支援 ACP／ISRC 內容", "DVI 雙鏈", "有延遲欄位", "有 HDMI 視訊欄位" })
            Assert.Contains(text, fact.Value);
    }

    [Fact]
    public void CleanMissingBlocks_RemainNotApplicableWithEmptyValues()
    {
        var facts = CollectValid(Edid(Block(7, 0, 0x5D)));
        foreach (string key in new[] { EdidCtaFactsService.HdmiVsdbKey, EdidCtaFactsService.HdmiForumKey,
            EdidCtaFactsService.ColorimetryKey, EdidCtaFactsService.HdrKey, EdidCtaFactsService.SpeakerKey })
        {
            var fact = Get(facts, key);
            Assert.Equal(FactAvailability.NotApplicable, fact.Availability);
            Assert.Equal("", fact.Value);
            Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
            Assert.Null(fact.NumericValue);
        }
        var snapshot = HardwareSnapshotService.Create("edid-render-test", facts, includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        using var json = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        Assert.Equal(facts.Count, json.RootElement.GetProperty("facts").GetArrayLength());
    }

    [Theory]
    [InlineData("HDMI", 3)]
    [InlineData("HDMI", 4)]
    [InlineData("Colorimetry", 1)]
    [InlineData("Colorimetry", 2)]
    [InlineData("HF", 3)]
    [InlineData("HF", 4)]
    [InlineData("HF", 5)]
    [InlineData("HF", 6)]
    public void IdentifiedShortBlocks_PublishUnknownThroughSnapshotWithoutRejectedFacts(string kind, int length)
    {
        byte[] payload = kind switch
        {
            "HDMI" => new byte[] { 3, 0x0C, 0, 0x10 }.Take(length).ToArray(),
            "Colorimetry" => new byte[] { 5, 0x80 }.Take(length).ToArray(),
            _ => new byte[] { 0xD8, 0x5D, 0xC4, 1, 0x6E, 0xC0 }.Take(length).ToArray(),
        };
        string expectedIssue = kind switch
        {
            "HDMI" => "HDMI 資料塊不足 5 位元組",
            "Colorimetry" => "色度學資料塊不足 3 位元組",
            _ => "HDMI Forum 資料塊不足 7 位元組",
        };
        string missingKey = kind switch
        {
            "HDMI" => EdidCtaFactsService.HdmiVsdbKey,
            "Colorimetry" => EdidCtaFactsService.ColorimetryKey,
            _ => EdidCtaFactsService.HdmiForumKey,
        };
        byte[] edid = Edid(Block(2, 0x90), Block(7, 0, 0x5D), Block(kind == "Colorimetry" ? 7 : 3, payload));
        var parsed = Cta861.ParseExtensionsWithDiagnostics(edid);
        Assert.Single(parsed.Extensions);
        Assert.Contains(parsed.Issues, issue => issue.Contains(expectedIssue, StringComparison.Ordinal));
        var facts = EdidCtaFactsService.Collect(At, () => [("synthetic", edid)]);
        Assert.Contains("RGB 可選", Get(facts, EdidCtaFactsService.VcdbKey).Value);
        Assert.Contains("VIC 16", Get(facts, "edid.cta.vic.16").Name);
        Assert.Equal(Unconfirmed, Get(facts, missingKey).Value);
        Assert.Contains(expectedIssue, Get(facts, missingKey).UnavailableReason!);
        AssertUnknownPublication(facts);
    }

    [Fact]
    public void ExistingDataBlockBoundaryIssue_KeepsDecodedTextAndFillsOnlyEmptyValues()
    {
        byte[] edid = Edid(Block(7, 0, 0x5D), new byte[] { 0xE3, 5, 0x80 });
        var parsed = Cta861.ParseExtensionsWithDiagnostics(edid);
        Assert.Single(Assert.Single(parsed.Extensions).Blocks);
        Assert.Contains(parsed.Issues, issue => issue.Contains("超出 DTD 起點", StringComparison.Ordinal));
        var facts = EdidCtaFactsService.Collect(At, () => [("synthetic", edid)]);
        var clean = CollectValid(Edid(Block(7, 0, 0x5D)));
        Assert.Equal(Get(clean, EdidCtaFactsService.VcdbKey).Value, Get(facts, EdidCtaFactsService.VcdbKey).Value);
        Assert.Equal(Unconfirmed, Get(facts, EdidCtaFactsService.ColorimetryKey).Value);
        AssertUnknownPublication(facts);
    }

    [Fact]
    public void ReadErrorAlongsideValidCta_PreservesPartialTextMetadataAndSpecificReason()
    {
        byte[] edid = Edid(Block(7, 0, 0x5D), Block(7, 5, 0x80, 0xC0));
        var clean = CollectValid(edid);
        var partial = EdidCtaFactsService.Collect(At, () => [("synthetic", edid)], ["synthetic reader incomplete"]);
        Assert.Equal(clean.Count, partial.Count);
        foreach (var before in clean)
        {
            var after = Get(partial, before.Key);
            Assert.Equal(string.IsNullOrWhiteSpace(before.Value) ? Unconfirmed : before.Value, after.Value);
            Assert.Equal(before.Source, after.Source);
            Assert.Equal(before.Trust, after.Trust);
            Assert.Equal(before.Sensitive, after.Sensitive);
            Assert.Equal(before.Unit, after.Unit);
            Assert.Equal(before.MeasuredAtUtc, after.MeasuredAtUtc);
            Assert.Contains("synthetic reader incomplete", after.UnavailableReason!);
        }
        AssertUnknownPublication(partial);
    }

    [Fact]
    public void MultipleDisplays_KeepPerDisplayAttributionAndMissingBlockText()
    {
        byte[] first = Edid(Block(7, 0, 0x5D), Block(7, 5, 0, 0xC0));
        byte[] second = Edid();
        Assert.Empty(Cta861.ParseExtensionsWithDiagnostics(first).Issues);
        Assert.Empty(Cta861.ParseExtensionsWithDiagnostics(second).Issues);
        var facts = EdidCtaFactsService.Collect(At, () => [("first", first), ("second", second)]);
        foreach (string key in new[] { EdidCtaFactsService.VcdbKey, EdidCtaFactsService.ColorimetryKey })
        {
            var fact = Get(facts, key);
            Assert.Equal(FactAvailability.Present, fact.Availability);
            Assert.Contains("① first：", fact.Value);
            Assert.Contains("② second：（這台沒有這個塊）", fact.Value);
        }
        Assert.Contains("DCI-P3、ICtCp", Get(facts, EdidCtaFactsService.ColorimetryKey).Value);
    }

    [Fact]
    public void SnapshotValidator_StillRejectsAnUnrelatedEmptyUnknownValue()
    {
        var invalid = new HardwareFact("edid.test.unknown", "顯示", "synthetic", "", "", "synthetic source",
            FactTrustLevel.Reported, false, At, null, FactAvailability.Unknown, "synthetic missing sample");
        var snapshot = HardwareSnapshotService.Create("edid-render-test", [invalid], includeSensitive: false);
        Assert.Equal(1, HardwareSnapshotService.CountRejectedFacts(snapshot));
        Assert.Equal(FactAvailability.ReadError, Assert.Single(snapshot.Facts).Availability);
        using var json = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        Assert.Equal("ReadError", Assert.Single(json.RootElement.GetProperty("facts").EnumerateArray()).GetProperty("availability").GetString());
    }

    private static HardwareFact Get(IReadOnlyList<HardwareFact> facts, string key)
        => Assert.Single(facts, fact => fact.Key == key);

    private static IReadOnlyList<HardwareFact> CollectValid(byte[] edid)
    {
        var parsed = Cta861.ParseExtensionsWithDiagnostics(edid);
        Assert.Single(parsed.Extensions);
        Assert.Empty(parsed.Issues);
        return EdidCtaFactsService.Collect(At, () => [("synthetic", edid)]);
    }

    private static void AssertUnknownPublication(IReadOnlyList<HardwareFact> facts)
    {
        Assert.NotEmpty(facts);
        Assert.All(facts, fact =>
        {
            Assert.Equal(FactAvailability.Unknown, fact.Availability);
            Assert.False(string.IsNullOrWhiteSpace(fact.Value));
            Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
            Assert.Contains("部分 EDID／CTA 資料未通過完整性檢查", fact.UnavailableReason!);
            Assert.Null(fact.NumericValue);
            Assert.Equal(FactTrustLevel.Reported, fact.Trust);
            Assert.False(fact.Sensitive);
            Assert.Equal(At, fact.MeasuredAtUtc);
            Assert.StartsWith("EDID CTA-861 擴充塊", fact.Source);
        });
        var snapshot = HardwareSnapshotService.Create("edid-render-test", facts, includeSensitive: false);
        Assert.Equal(facts.Count, snapshot.Facts.Count);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        foreach (var fact in facts)
        {
            var stored = Assert.Single(snapshot.Facts, item => item.Key == fact.Key);
            Assert.Equal(FactAvailability.Unknown, stored.Availability);
            Assert.Equal(fact.Value, stored.Value);
            Assert.Equal(fact.UnavailableReason, stored.UnavailableReason);
            Assert.Equal(fact.Source, stored.Source);
            Assert.Equal(fact.Trust, stored.Trust);
            Assert.Equal(fact.Sensitive, stored.Sensitive);
            Assert.Null(stored.NumericValue);
        }
        using var json = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        var exported = json.RootElement.GetProperty("facts").EnumerateArray().ToArray();
        Assert.Equal(facts.Count, exported.Length);
        foreach (var fact in facts)
        {
            var stored = Assert.Single(exported, item => item.GetProperty("key").GetString() == fact.Key);
            Assert.Equal("Unknown", stored.GetProperty("availability").GetString());
            Assert.Equal(fact.Value, stored.GetProperty("value").GetString());
            Assert.Equal(fact.UnavailableReason, stored.GetProperty("unavailableReason").GetString());
            Assert.Equal(fact.Source, stored.GetProperty("source").GetString());
            Assert.Equal("Reported", stored.GetProperty("trust").GetString());
            Assert.False(stored.GetProperty("sensitive").GetBoolean());
            Assert.Equal(JsonValueKind.Null, stored.GetProperty("numericValue").ValueKind);
        }
    }

    private static byte[] Block(int tag, params byte[] payload)
    {
        Assert.InRange(payload.Length, 1, 31);
        return new[] { (byte)((tag << 5) | payload.Length) }.Concat(payload).ToArray();
    }

    private static byte[] Edid(params byte[][] blocks)
    {
        int end = 4 + blocks.Sum(block => block.Length);
        Assert.InRange(end, 4, 127);
        var edid = new byte[256];
        byte[] header = [0, 255, 255, 255, 255, 255, 255, 0];
        header.CopyTo(edid, 0);
        edid[0x12] = 1;
        edid[0x13] = 3;
        edid[0x7E] = 1;
        edid[128] = 2;
        edid[129] = 3;
        edid[130] = (byte)end;
        int pos = 132;
        foreach (byte[] block in blocks)
        {
            block.CopyTo(edid, pos);
            pos += block.Length;
        }
        SetChecksum(edid, 0);
        SetChecksum(edid, 128);
        Assert.Equal(0, edid.Take(128).Sum(value => (int)value) & 0xFF);
        Assert.Equal(0, edid.Skip(128).Sum(value => (int)value) & 0xFF);
        Assert.Equal(128 + end, pos);
        return edid;
    }

    private static void SetChecksum(byte[] bytes, int start)
    {
        int sum = 0;
        for (int i = 0; i < 127; i++) sum += bytes[start + i];
        bytes[start + 127] = unchecked((byte)-sum);
    }
}

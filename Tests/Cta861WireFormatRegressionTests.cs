using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace XinSpect.Tests;

/// <summary>
/// CTA wire-format regression fixtures, grounded in the pinned upstream sources in the batch REPORT.
/// Each input is a checksum-correct 256-byte EDID unless a test explicitly damages its envelope.
/// Exercises the public parser, actual decoder and injected EdidCtaFactsService consumer without native acquisition.
/// Consumer assertions additionally require the paired EdidCtaFactsService renderer/Unknown-value candidate.
/// These source declarations are UNCOMPILED / UNDISCOVERED / UNRUN until root validation.
/// </summary>
public class Cta861WireFormatRegressionTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
    private const string ShortForumIssue = "HDMI Forum 資料塊不足 7 位元組";

    [Theory]
    [InlineData(2, null, null, null)]
    [InlineData(3, null, null, null)]
    [InlineData(4, 32, null, null)]
    [InlineData(5, 32, 48, null)]
    [InlineData(6, 32, 48, 16)]
    public void HdrOptionalLuminanceFieldsAreIndividuallyBounded(
        int payloadLength, int? expectedMax, int? expectedFall, int? expectedMin)
    {
        byte[] payload = new byte[] { 6, 0x0D, 1, 32, 48, 16 }.Take(payloadLength).ToArray();
        CtaHdrStatic? hdr = Cta861.HdrStatic(ParseClean(Edid(Block(Cta861.TagExtended, payload))));
        if (payloadLength == 2)
        {
            Assert.Null(hdr);
            return;
        }

        Assert.NotNull(hdr);
        Assert.Equal(0x0D, hdr!.EotfBits);
        Assert.Equal(1, hdr.StaticMetadataDescriptor);
        Assert.True(hdr.SmpteSt2084);
        Assert.True(hdr.Hlg);
        Assert.True(hdr.StaticMetadataType1);
        Assert.Equal(expectedMax, hdr.MaxCll);
        Assert.Equal(expectedFall, hdr.MaxFall);
        Assert.Equal(expectedMin, hdr.MinCll);
    }

    [Theory]
    [InlineData(3, false, false, false)]
    [InlineData(4, true, false, false)]
    [InlineData(5, true, true, false)]
    [InlineData(6, true, true, true)]
    public void OptionalHdrLuminanceDoesNotEraseConsumerDeclaration(
        int payloadLength, bool hasMax, bool hasFall, bool hasMin)
    {
        byte[] payload = new byte[] { 6, 0x0D, 1, 32, 48, 16 }.Take(payloadLength).ToArray();
        byte[] edid = Edid(Block(Cta861.TagExtended, payload));
        ParseClean(edid);
        HardwareFact fact = Fact(edid, EdidCtaFactsService.HdrKey);

        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Contains("SMPTE ST 2084（PQ）", fact.Value);
        Assert.Contains("BT.2100 HLG", fact.Value);
        Assert.Contains("靜態中繼資料類型 1", fact.Value);
        Assert.Equal(hasMax, fact.Value.Contains("期望最大亮度 ", StringComparison.Ordinal));
        Assert.Equal(hasFall, fact.Value.Contains("期望最大畫面平均亮度碼值 48", StringComparison.Ordinal));
        Assert.Equal(hasMin, fact.Value.Contains("期望最小亮度 ", StringComparison.Ordinal));
        Assert.DoesNotContain("沒有宣告", fact.Value);
    }

    [Fact]
    public void PresentZeroHdrCodesRemainRawZerosRatherThanAbsentFields()
    {
        var hdr = Cta861.HdrStatic(ParseClean(Edid(Block(Cta861.TagExtended, 6, 0x0D, 1, 0, 0, 0))));
        Assert.NotNull(hdr);
        Assert.Equal(0, hdr!.MaxCll);
        Assert.Equal(0, hdr.MaxFall);
        Assert.Equal(0, hdr.MinCll);
        // No new interpretation of code 0 or change to the existing luminance conversion policy.
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(1, 1, false)]
    [InlineData(16, 16, false)]
    [InlineData(64, 64, false)]
    [InlineData(65, 65, false)]
    [InlineData(127, 127, false)]
    [InlineData(128, 0, false)]
    [InlineData(129, 1, true)]
    [InlineData(144, 16, true)]
    [InlineData(192, 64, true)]
    [InlineData(193, 193, false)]
    [InlineData(219, 219, false)]
    [InlineData(220, 220, false)]
    [InlineData(255, 255, false)]
    public void SvdIdentityAndNativeFlagRespectEncodingSegments(int raw, int expectedVic, bool expectedNative)
    {
        CtaExtension ext = ParseClean(Edid(Block(Cta861.TagVideo, (byte)raw)));
        CtaShortVideo svd = Assert.Single(Cta861.ShortVideos(ext));
        Assert.Equal(expectedVic, svd.Vic);
        Assert.Equal(expectedNative, svd.Native);
    }

    [Theory]
    [InlineData(193, "5120x2160@120Hz 64:27")]
    [InlineData(219, "4096x2160@120Hz 256:135")]
    [InlineData(220, "VIC 220（知識表未收錄——不猜時序）")]
    [InlineData(255, "VIC 255（知識表未收錄——不猜時序）")]
    public void HighAndReservedSvdsReachConsumerWithoutLowVicAliasOrInventedNative(int raw, string description)
    {
        byte[] edid = Edid(Block(Cta861.TagVideo, (byte)raw));
        ParseClean(edid);
        IReadOnlyList<HardwareFact> facts = Collect(edid);
        HardwareFact fact = facts.Single(f => f.Key == "edid.cta.vic." + raw);

        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Contains(description, fact.Value);
        Assert.Contains("未標原生模式", fact.Value);
        Assert.DoesNotContain("；原生模式：", fact.Value);
        Assert.DoesNotContain(facts, f => f.Key == "edid.cta.vic." + (raw & 0x7F));
    }

    [Theory]
    [InlineData(16, 16)]
    [InlineData(144, 16)]
    [InlineData(65, 65)]
    [InlineData(127, 127)]
    [InlineData(193, 193)]
    [InlineData(219, 219)]
    [InlineData(220, 220)]
    [InlineData(255, 255)]
    public void Y420VideoBlockSharesSegmentedVicIdentity(int raw, int expectedVic)
    {
        byte[] edid = Edid(Block(Cta861.TagExtended, 14, (byte)raw));
        CtaExtension ext = ParseClean(edid);
        var (only, capable) = Cta861.Ycbcr420(ext);

        Assert.Equal(new[] { expectedVic }, only.ToArray());
        Assert.Empty(capable);
        HardwareFact fact = Fact(edid, EdidCtaFactsService.Ycbcr420Key);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Contains("僅 4:2:0：VIC " + expectedVic, fact.Value);
        Assert.DoesNotContain("也可 4:2:0", fact.Value);
    }

    [Fact]
    public void Y420VideoBlockContinuesToOmitZeroEncodingsWithoutAliasingHighVics()
    {
        var (only, capable) = Cta861.Ycbcr420(ParseClean(Edid(
            Block(Cta861.TagExtended, 14, 0, 128, 193))));
        Assert.Equal(new[] { 193 }, only.ToArray());
        Assert.Empty(capable);
    }

    [Fact]
    public void Y420CapabilityBitmapKeepsRawSvdPositionsAcrossVideoBlocks()
    {
        byte[] edid = Edid(
            Block(Cta861.TagVideo, 0, 193, 144),
            Block(Cta861.TagVideo, 128, 219, 65),
            Block(Cta861.TagExtended, 15, 0x12)); // source SVD indexes 1 and 4
        CtaExtension ext = ParseClean(edid);
        var svds = Cta861.ShortVideos(ext);
        Assert.Equal(new[] { 0, 193, 16, 0, 219, 65 }, svds.Select(s => s.Vic).ToArray());
        Assert.Equal(new[] { 16 }, svds.Where(s => s.Native).Select(s => s.Vic).ToArray());
        var (only, capable) = Cta861.Ycbcr420(ext);
        Assert.Empty(only);
        Assert.Equal(new[] { 193, 219 }, capable.ToArray());
        HardwareFact fact = Fact(edid, EdidCtaFactsService.Ycbcr420Key);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Contains("也可 4:2:0：VIC 193、VIC 219", fact.Value);
    }

    [Fact]
    public void EmptyY420CapabilityBitmapKeepsAllSvdOrderIncludingUnknownPlaceholders()
    {
        var (_, capable) = Cta861.Ycbcr420(ParseClean(Edid(
            Block(Cta861.TagVideo, 0, 219),
            Block(Cta861.TagVideo, 128, 193, 144),
            Block(Cta861.TagExtended, 15))));
        // Existing all-SVD policy is retained; placeholders are not evidence of a valid timing.
        Assert.Equal(new[] { 0, 219, 0, 193, 16 }, capable.ToArray());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void ForumFrlRateUsesFollowingByteHighNibble(int rate)
    {
        byte[] edid = Edid(HdmiPrefix(), Block(Cta861.TagVendor, ForumPayload(7, 0x80, rate << 4)));
        CtaHdmiForumVsdb? forum = Cta861.HdmiForumVsdb(ParseClean(edid));
        Assert.NotNull(forum);
        Assert.Equal(1, forum!.Version);
        Assert.Equal(600, forum.MaxTmdsCharacterRateMhz);
        Assert.True(forum.ScdcPresent);
        Assert.False(forum.ReadRequestCapable);
        Assert.Equal(rate, forum.MaxFrlRateCode);
        HardwareFact fact = Fact(edid, EdidCtaFactsService.HdmiForumKey);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Contains("FRL 速率代碼 " + rate + "（", fact.Value);
    }

    [Theory]
    [InlineData(0x81, 0x0F, 0, true, false)]
    [InlineData(0xC1, 0x65, 6, true, true)]
    [InlineData(0x01, 0x60, 6, false, false)]
    [InlineData(0xC0, 0x6F, 6, true, true)]
    [InlineData(0x80, 0x00, 0, true, false)]
    public void ForumFeatureBitsAndFrlLowNibbleDoNotBecomeRate(
        int flags, int frlByte, int rate, bool scdc, bool readRequest)
    {
        byte[] edid = Edid(HdmiPrefix(), Block(Cta861.TagVendor, ForumPayload(7, flags, frlByte)));
        var forum = Cta861.HdmiForumVsdb(ParseClean(edid));
        Assert.NotNull(forum);
        Assert.Equal(rate, forum!.MaxFrlRateCode);
        Assert.Equal(scdc, forum.ScdcPresent);
        Assert.Equal(readRequest, forum.ReadRequestCapable);
        Assert.Equal(600, forum.MaxTmdsCharacterRateMhz);
        HardwareFact fact = Fact(edid, EdidCtaFactsService.HdmiForumKey);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Contains("FRL 速率代碼 " + rate + "（", fact.Value);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void IdentifiableShortForumBlockKeepsRawDataAndMakesConsumerUnknown(int payloadLength)
    {
        byte[] payload = ForumPayload(payloadLength, 0x81, 0x60);
        byte[] edid = Edid(
            HdmiPrefix(), Block(Cta861.TagVendor, payload),
            Block(Cta861.TagVideo, 193), Block(Cta861.TagExtended, 6, 0x0D, 1));
        var parsed = Cta861.ParseExtensionsWithDiagnostics(edid);
        string issue = Assert.Single(parsed.Issues);
        Assert.Contains(ShortForumIssue, issue);
        CtaExtension ext = Assert.Single(parsed.Extensions);
        Assert.Equal(4, ext.Blocks.Count);
        Assert.Equal(payload, ext.Blocks[1].Payload);
        Assert.Null(Cta861.HdmiForumVsdb(ext));
        Assert.NotNull(Cta861.HdrStatic(ext));
        Assert.Equal(193, Assert.Single(Cta861.ShortVideos(ext)).Vic);

        IReadOnlyList<HardwareFact> facts = Collect(edid);
        Assert.All(facts, fact =>
        {
            Assert.Equal(FactAvailability.Unknown, fact.Availability);
            Assert.Null(fact.NumericValue);
            Assert.False(string.IsNullOrWhiteSpace(fact.Value));
            Assert.Contains(ShortForumIssue, fact.UnavailableReason!);
        });
        Assert.Contains("5120x2160@120Hz 64:27", facts.Single(f => f.Key == "edid.cta.vic.193").Value);
        Assert.Contains("SMPTE ST 2084（PQ）", facts.Single(f => f.Key == EdidCtaFactsService.HdrKey).Value);
        Assert.DoesNotContain("FRL 速率代碼", facts.Single(f => f.Key == EdidCtaFactsService.HdmiForumKey).Value);
    }

    [Fact]
    public void NoForumOuiKeepsExistingNotApplicablePolicyWithoutNewFormatIssue()
    {
        byte[] edid = Edid(
            HdmiPrefix(), Block(Cta861.TagVendor, 0xD9, 0x5D, 0xC4, 1, 120, 0x81),
            Block(Cta861.TagExtended, 6, 0x0D, 1));
        CtaExtension ext = ParseClean(edid);
        Assert.Null(Cta861.HdmiForumVsdb(ext));
        HardwareFact fact = Fact(edid, EdidCtaFactsService.HdmiForumKey);
        Assert.Equal(FactAvailability.NotApplicable, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("沒有", fact.UnavailableReason!);
        Assert.Equal(FactAvailability.Present, Fact(edid, EdidCtaFactsService.HdrKey).Availability);
    }

    [Theory]
    [InlineData("base-checksum")]
    [InlineData("extension-checksum")]
    [InlineData("truncation")]
    public void EnvelopeFailuresStillMakeConsumerUnknown(string damage)
    {
        byte[] edid = Edid(HdmiPrefix(), Block(Cta861.TagVendor, ForumPayload(7, 0x80, 0x60)));
        if (damage == "base-checksum") edid[20] ^= 1;
        else if (damage == "extension-checksum") edid[255] ^= 1;
        else edid = edid.Take(255).ToArray();

        Assert.NotEmpty(Cta861.ParseExtensionsWithDiagnostics(edid).Issues);
        Assert.All(Collect(edid), fact =>
        {
            Assert.Equal(FactAvailability.Unknown, fact.Availability);
            Assert.Null(fact.NumericValue);
        });
    }

    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void HdmiPhysicalAddressPrefixAndOptionalTailAreIndividuallyBounded(int payloadLength)
    {
        byte[] payload = new byte[] { 0x03, 0x0C, 0x00, 0x10, 0x00, 0xF9, 60, 0xE0 }
            .Take(payloadLength).ToArray();
        byte[] edid = Edid(Block(Cta861.TagVendor, payload));
        var hdmi = Cta861.HdmiVsdb(ParseClean(edid));
        Assert.NotNull(hdmi);
        Assert.Equal(0x1000, hdmi!.PhysicalAddressRaw);
        Assert.Equal("1.0.0.0", hdmi.PhysicalAddress);
        Assert.Equal(payloadLength, hdmi.RawPayloadLength);
        Assert.Equal(payloadLength >= 6, hdmi.SupportsAi);
        Assert.Equal(payloadLength >= 6, hdmi.DeepColor30);
        Assert.Equal(payloadLength >= 6, hdmi.DeepColor36);
        Assert.Equal(payloadLength >= 6, hdmi.DeepColor48);
        Assert.Equal(payloadLength >= 6, hdmi.DeepColorY444);
        Assert.Equal(payloadLength >= 6, hdmi.DviDual);
        Assert.Equal(payloadLength >= 7 ? 300 : 0, hdmi.MaxTmdsClockMhz);
        Assert.Equal(payloadLength >= 8, hdmi.LatencyPresent);
        Assert.Equal(payloadLength >= 8, hdmi.InterlacedLatencyPresent);
        Assert.Equal(payloadLength >= 8, hdmi.HdmiVideoPresent);

        // Requires the paired renderer candidate: RawPayloadLength distinguishes absent TMDS from raw code 0.
        HardwareFact fact = Fact(edid, EdidCtaFactsService.HdmiVsdbKey);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Contains("實體位址 1.0.0.0", fact.Value);
        if (payloadLength < 7)
        {
            Assert.DoesNotContain("最大 TMDS 時脈 0 MHz", fact.Value);
            Assert.Contains("未宣告", fact.Value);
        }
        else Assert.Contains("最大 TMDS 時脈 300 MHz", fact.Value);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void IdentifiableShortHdmiAddressIsUnknownRatherThanAbsent(int payloadLength)
    {
        byte[] payload = new byte[] { 0x03, 0x0C, 0x00, 0x10 }.Take(payloadLength).ToArray();
        byte[] edid = Edid(Block(Cta861.TagVendor, payload), Block(Cta861.TagVideo, 193));
        var parsed = Cta861.ParseExtensionsWithDiagnostics(edid);
        Assert.Contains("HDMI 資料塊不足 5 位元組", Assert.Single(parsed.Issues));
        CtaExtension ext = Assert.Single(parsed.Extensions);
        Assert.Equal(payload, ext.Blocks[0].Payload);
        Assert.Null(Cta861.HdmiVsdb(ext));
        Assert.Equal(193, Assert.Single(Cta861.ShortVideos(ext)).Vic);
        Assert.All(Collect(edid), fact =>
        {
            Assert.Equal(FactAvailability.Unknown, fact.Availability);
            Assert.Null(fact.NumericValue);
            Assert.False(string.IsNullOrWhiteSpace(fact.Value));
            Assert.Contains("HDMI 資料塊不足 5 位元組", fact.UnavailableReason!);
        });
    }

    [Theory]
    [InlineData(0x00, 0x00, false, false)]
    [InlineData(0x00, 0x40, false, true)]
    [InlineData(0x00, 0x80, true, false)]
    [InlineData(0x00, 0xC0, true, true)]
    [InlineData(0x80, 0xC0, true, true)]
    public void ColorimetryKeepsSecondByteForPairedConsumerDeclarations(
        int first, int second, bool dciP3, bool ictcp)
    {
        byte[] edid = Edid(Block(Cta861.TagExtended, 5, (byte)first, (byte)second));
        var colorimetry = Cta861.Colorimetry(ParseClean(edid));
        Assert.NotNull(colorimetry);
        Assert.Equal((byte)first, colorimetry!.Value.Colorimetry);
        Assert.Equal((byte)second, colorimetry.Value.MetadataDescriptor);

        HardwareFact fact = Fact(edid, EdidCtaFactsService.ColorimetryKey);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(dciP3, fact.Value.Contains("DCI-P3", StringComparison.Ordinal));
        Assert.Equal(ictcp, fact.Value.Contains("ICtCp", StringComparison.Ordinal));
        Assert.Equal(first == 0x80, fact.Value.Contains("BT2020RGB", StringComparison.Ordinal));
        if (dciP3 || ictcp) Assert.DoesNotContain("一位都沒設", fact.Value);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ShortColorimetryDoesNotFabricateMissingSecondByte(int payloadLength)
    {
        byte[] payload = new byte[] { 5, 0x80 }.Take(payloadLength).ToArray();
        byte[] edid = Edid(Block(Cta861.TagExtended, payload), Block(Cta861.TagVideo, 193));
        var parsed = Cta861.ParseExtensionsWithDiagnostics(edid);
        Assert.Contains("色度學資料塊不足 3 位元組", Assert.Single(parsed.Issues));
        CtaExtension ext = Assert.Single(parsed.Extensions);
        Assert.Equal(payload, ext.Blocks[0].Payload);
        Assert.Null(Cta861.Colorimetry(ext));
        Assert.Equal(193, Assert.Single(Cta861.ShortVideos(ext)).Vic);
        Assert.All(Collect(edid), fact =>
        {
            Assert.Equal(FactAvailability.Unknown, fact.Availability);
            Assert.Null(fact.NumericValue);
            Assert.False(string.IsNullOrWhiteSpace(fact.Value));
            Assert.Contains("色度學資料塊不足 3 位元組", fact.UnavailableReason!);
        });
    }

    [Theory]
    [InlineData(0x40)]
    [InlineData(0x80)]
    [InlineData(0x5D)]
    public void VcdbMinimumFlagsPayloadRemainsRawForPairedScanRenderer(int flags)
    {
        var vcdb = Cta861.VideoCapability(ParseClean(Edid(Block(Cta861.TagExtended, 0, (byte)flags))));
        Assert.NotNull(vcdb);
        Assert.Equal((byte)flags, vcdb!.Value.Flags);
        Assert.Equal(0, vcdb.Value.Second);
    }

    private static byte[] ForumPayload(int length, int flags, int frlByte)
        => new byte[] { 0xD8, 0x5D, 0xC4, 1, 120, (byte)flags, (byte)frlByte }.Take(length).ToArray();

    private static byte[] HdmiPrefix() => Block(Cta861.TagVendor, 0x03, 0x0C, 0x00, 0x10, 0x00, 0x00);

    private static byte[] Block(int tag, params byte[] payload)
    {
        Assert.InRange(payload.Length, 1, 31);
        return new[] { (byte)((tag << 5) | payload.Length) }.Concat(payload).ToArray();
    }

    private static byte[] Edid(params byte[][] blocks)
    {
        var edid = new byte[256];
        new byte[] { 0, 255, 255, 255, 255, 255, 255, 0 }.CopyTo(edid, 0);
        edid[18] = 1; edid[19] = 3; edid[126] = 1;
        edid[128] = 2; edid[129] = 3;
        int offset = 4;
        foreach (byte[] block in blocks)
        {
            Assert.InRange(offset + block.Length, 4, 127);
            block.CopyTo(edid, 128 + offset);
            offset += block.Length;
        }
        edid[130] = (byte)offset;
        SetChecksum(edid, 0);
        SetChecksum(edid, 128);
        return edid;
    }

    private static void SetChecksum(byte[] edid, int start)
    {
        int sum = 0;
        for (int i = 0; i < 127; i++) sum += edid[start + i];
        edid[start + 127] = unchecked((byte)-sum);
    }

    private static CtaExtension ParseClean(byte[] edid)
    {
        CtaExtensionParseResult parsed = Cta861.ParseExtensionsWithDiagnostics(edid);
        Assert.Empty(parsed.Issues);
        return Assert.Single(parsed.Extensions);
    }

    private static IReadOnlyList<HardwareFact> Collect(byte[] edid)
        => EdidCtaFactsService.Collect(At, () => new[] { (Label: "wire-fixture", Edid: edid) });

    private static HardwareFact Fact(byte[] edid, string key) => Collect(edid).Single(f => f.Key == key);
}

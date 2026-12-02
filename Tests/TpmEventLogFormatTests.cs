using System.Buffers.Binary;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Unrun spec-derived literal and malformed-boundary cases; no hardware.</summary>
public class TpmEventLogFormatTests
{
    private static void Malformed(Tpm2.TcgLogWalk walk, int completeEvents = 0)
    {
        Assert.True(walk.Truncated);
        Assert.Equal(Tpm2.TcgLogFailureKind.Malformed, walk.FailureKind);
        Assert.False(string.IsNullOrWhiteSpace(walk.FailureReason));
        Assert.Equal(completeEvents, walk.Events.Count);
    }

    [Fact]
    public void LiteralSpecHeaderAndTwoEventsUseLeAndEitherDigestOrder()
    {
        var walk = Tpm2.WalkTcgLog(TpmEventLogFixture.CompleteBoth());
        Assert.False(walk.Truncated);
        Assert.Equal(Tpm2.TcgLogFailureKind.None, walk.FailureKind);
        Assert.Null(walk.FailureReason);
        Assert.Equal(new uint[] { 0, 2, 7 }, walk.Events.Select(x => x.PcrIndex));
        Assert.Equal(new uint[] { 3, 4, 0x80000007 }, walk.Events.Select(x => x.EventType));
        Assert.Empty(walk.Events[0].Digests); // The legacy zero digest is metadata, not a SHA1 measurement.
        Assert.Equal(new ushort[] { 4, 11 }, walk.Events[1].Digests.Select(x => x.Alg));
        Assert.Equal(new ushort[] { 11, 4 }, walk.Events[2].Digests.Select(x => x.Alg));
        Assert.Equal(Convert.FromHexString("9069CA78E7450A285173431B3E52C5C25299E473"), walk.Events[1].Digests[0].Digest);
        Assert.Equal(Convert.FromHexString("DF3F619804A92FDB4057192DC43DD748EA778ADC52BC498CE80524C014B81119"), walk.Events[1].Digests[1].Digest);
        Assert.Equal(0x1F, walk.Events[2].Digests[0].Digest[^1]);
        Assert.Equal(0x18, walk.Events[2].Digests[1].Digest[^1]);
        Assert.Equal("Spec ID Event03\0"u8.ToArray(), Assert.IsType<byte[]>(walk.Events[0].EventData)[..16]);
        Assert.Equal(new byte[4], walk.Events[1].EventData);
        Assert.Equal(new byte[] { 9 }, walk.Events[2].EventData);
    }

    [Fact]
    public void HeaderAloneIsOneCompleteMetadataEventAndPositionalApiSurvives()
    {
        var walk = Tpm2.WalkTcgLog(TpmEventLogFixture.SpecIdBoth());
        var (events, truncated) = walk;
        Assert.False(truncated);
        Assert.Empty(Assert.Single(events).Digests);
        var oldConstructor = new Tpm2.TcgLogWalk(events, false);
        Assert.Equal(Tpm2.TcgLogFailureKind.None, oldConstructor.FailureKind);
    }

    [Fact]
    public void RetainedEventDataIsAnOwnedCopyAndThreeFieldEventConstructorStillWorks()
    {
        var log = TpmEventLogFixture.CompleteSha256();
        var walk = Tpm2.WalkTcgLog(log);
        log[32] = 0x58; log[^1] = 0xFF;
        Assert.Equal((byte)'S', Assert.IsType<byte[]>(walk.Events[0].EventData)[0]);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, walk.Events[1].EventData);
        var (pcr, type, digests) = walk.Events[1];
        var oldConstructor = new Tpm2.TcgEvent(pcr, type, digests);
        Assert.Null(oldConstructor.EventData);
    }

    [Fact]
    public void UnknownAdvertisedAlgorithmUsesItsDeclaredThreeByteLengthAndZeroPayload()
    {
        var header = TpmEventLogFixture.SpecIdSha256();
        header[60] = 0x0D; header[61] = 0xF0; header[62] = 3;
        var body = Convert.FromHexString("0100000001000000010000000DF0AABBCC00000000");
        var walk = Tpm2.WalkTcgLog(header.Concat(body).ToArray());
        Assert.False(walk.Truncated);
        var digest = Assert.Single(walk.Events[1].Digests);
        Assert.Equal((ushort)0xF00D, digest.Alg);
        Assert.Equal(new byte[] { 0xAA, 0xBB, 0xCC }, digest.Digest);
        Assert.Equal(0, Tpm2.DigestSize(digest.Alg)); // Framing is supported, hashing is not claimed.
        Assert.Empty(Assert.IsType<byte[]>(walk.Events[1].EventData));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(19)]
    [InlineData(21)]
    public void KnownSha1DigestLengthCannotBeOverridden(byte size)
    {
        var header = TpmEventLogFixture.SpecIdBoth(); header[62] = size;
        Malformed(Tpm2.WalkTcgLog(header));
    }

    [Fact]
    public void DuplicateHeaderAlgorithmsAreRejected()
    {
        var h = TpmEventLogFixture.SpecIdBoth(); h[64] = 4; h[66] = 20;
        Malformed(Tpm2.WalkTcgLog(h));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(4, 1)]
    [InlineData(8, 1)]
    [InlineData(55, 0)]
    [InlineData(55, 3)]
    [InlineData(56, 0)]
    [InlineData(68, 1)]
    public void MalformedSpecHeaderFieldsDoNotProduceMetadataEvents(int offset, byte value)
    {
        var h = TpmEventLogFixture.SpecIdBoth(); h[offset] = value;
        Malformed(Tpm2.WalkTcgLog(h));
    }

    [Theory]
    [InlineData(28)]
    [InlineData(56)]
    public void HeaderUintMaxLengthsAreRejectedWithoutNarrowingOrOverflow(int offset)
    {
        var h = TpmEventLogFixture.SpecIdBoth();
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(offset, 4), uint.MaxValue);
        Malformed(Tpm2.WalkTcgLog(h));
    }

    [Fact]
    public void EveryTruncatedHeaderPrefixIsMalformedAndEmpty()
    {
        var h = TpmEventLogFixture.SpecIdBoth();
        for (int length = 0; length < h.Length; length++)
            Malformed(Tpm2.WalkTcgLog(h[..length]));
    }

    [Fact]
    public void EveryPartialEvent2PrefixRetainsOnlyTheCompleteSpecHeader()
    {
        var log = TpmEventLogFixture.CompleteSha256();
        for (int length = 66; length < log.Length; length++)
            Malformed(Tpm2.WalkTcgLog(log[..length]), 1);
    }

    [Fact]
    public void BadSecondEventDoesNotLeakItsDigestsOrEraseCompletePrefix()
    {
        var walk = Tpm2.WalkTcgLog(TpmEventLogFixture.CompleteBoth()[..^1]);
        Malformed(walk, 2);
        Assert.Equal(2u, walk.Events[^1].PcrIndex);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(11)]
    public void TrailingBytesAreNeverSilentlyAccepted(int trailingBytes)
    {
        var log = TpmEventLogFixture.CompleteSha256().Concat(new byte[trailingBytes]).ToArray();
        Malformed(Tpm2.WalkTcgLog(log), 2);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(3u)]
    [InlineData(uint.MaxValue)]
    public void EventDigestCountMustMatchHeaderSet(uint count)
    {
        var log = TpmEventLogFixture.SpecIdBoth().Concat(TpmEventLogFixture.SeparatorBoth()).ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(log.AsSpan(77, 4), count);
        Malformed(Tpm2.WalkTcgLog(log), 1);
    }

    [Theory]
    [InlineData(81, 0x99)]
    [InlineData(103, 4)]
    public void UndeclaredOrDuplicateEventAlgorithmIsRejected(int offset, byte algLow)
    {
        var log = TpmEventLogFixture.SpecIdBoth().Concat(TpmEventLogFixture.SeparatorBoth()).ToArray();
        log[offset] = algLow;
        Malformed(Tpm2.WalkTcgLog(log), 1);
    }

    [Fact]
    public void EventPayloadUintMaxIsRejectedWithoutOverflow()
    {
        var log = TpmEventLogFixture.CompleteSha256();
        BinaryPrimitives.WriteUInt32LittleEndian(log.AsSpan(111, 4), uint.MaxValue);
        Malformed(Tpm2.WalkTcgLog(log), 1);
    }

    [Theory]
    [InlineData(32, 0x58)]
    [InlineData(52, 1)]
    [InlineData(53, 3)]
    public void OtherSignaturesAndFamiliesAreExplicitlyUnsupported(int offset, byte value)
    {
        var h = TpmEventLogFixture.SpecIdBoth(); h[offset] = value;
        var walk = Tpm2.WalkTcgLog(h);
        Assert.True(walk.Truncated);
        Assert.Empty(walk.Events);
        Assert.Equal(Tpm2.TcgLogFailureKind.Unsupported, walk.FailureKind);
        Assert.False(string.IsNullOrWhiteSpace(walk.FailureReason));
    }

    [Fact]
    public void LegacySha1OnlyAndOldBigEndianEvent2FixturesAreNotAutodetectedAsComplete()
    {
        byte[] legacy = Convert.FromHexString("0000000001000000000000000000000000000000000000000000000000000000");
        byte[] oldBeEvent2 = Convert.FromHexString("000000010000000100000001000B000000000000000000000000000000000000000000000000000000000000000000000000");
        foreach (var input in new[] { legacy, oldBeEvent2 })
        {
            var walk = Tpm2.WalkTcgLog(input);
            Assert.True(walk.Truncated);
            Assert.Empty(walk.Events);
            Assert.NotEqual(Tpm2.TcgLogFailureKind.None, walk.FailureKind);
        }
    }

    [Theory]
    [InlineData(1, 2, 0)]
    [InlineData(2, 105, 1)]
    [InlineData(2, 106, 2)]
    public void UintnAndHistoricalPfpRevisionsDoNotChangeEvent2Framing(byte uintn, byte revision, int vendorBytes)
    {
        var h = TpmEventLogFixture.SpecIdBoth();
        Array.Resize(ref h, 69 + vendorBytes);
        h[55] = uintn; h[54] = revision; h[68] = (byte)vendorBytes;
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(28, 4), (uint)(37 + vendorBytes));
        var walk = Tpm2.WalkTcgLog(h.Concat(TpmEventLogFixture.SeparatorBoth()).ToArray());
        Assert.False(walk.Truncated);
        Assert.Equal(2, walk.Events.Count);
    }

    [Fact]
    public void ExtraSpecHeaderBytesOutsideDeclaredVendorAreaAreMalformed()
    {
        var h = TpmEventLogFixture.SpecIdBoth().Concat(new byte[] { 0x42 }).ToArray();
        h[28] = 38;
        Malformed(Tpm2.WalkTcgLog(h));
    }

    [Fact]
    public void MoreThanFourMiBIsAnOperationalUnsupportedLimit()
    {
        var log = new byte[4 * 1024 * 1024 + 1];
        var walk = Tpm2.WalkTcgLog(log);
        Assert.True(walk.Truncated);
        Assert.Empty(walk.Events);
        Assert.Equal(Tpm2.TcgLogFailureKind.Unsupported, walk.FailureKind);
        Assert.Contains("4MiB", walk.FailureReason);
    }

    [Fact]
    public void AlgorithmLimitIsUnsupportedOnlyAfterDeclaredTableFitsHeader()
    {
        var h = TpmEventLogFixture.SpecIdSha256(); Array.Resize(ref h, 61 + 65 * 4);
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(28, 4), (uint)(h.Length - 32));
        BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(56, 4), 65);
        for (int i = 0; i < 65; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(h.AsSpan(60 + i * 4, 2), (ushort)(0xF000 + i));
            BinaryPrimitives.WriteUInt16LittleEndian(h.AsSpan(62 + i * 4, 2), 1);
        }
        var walk = Tpm2.WalkTcgLog(h);
        Assert.True(walk.Truncated);
        Assert.Empty(walk.Events);
        Assert.Equal(Tpm2.TcgLogFailureKind.Unsupported, walk.FailureKind);
        Assert.Contains("64 algorithms", walk.FailureReason);
    }
}

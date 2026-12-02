using System.IO;
using Xunit;

namespace XinSpect.Tests;

/// <summary>未執行的 S-RTM seed／StartupLocality 邊界回歸；不用 Run 產生已知答案。</summary>
public class TpmReplayStartupTests
{
    private const string Expected0 = "8878b15a7d6a3a4f464e8f9f42591dbc0cf4bedea0ec309003d2b2ee53655ef8";
    private const string Expected3 = "b8e8cc97156c2b3142cb8e876236fd4729748153743b480af0949565f227d2eb";
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);

    private static Tpm2.TcgEvent Extend(uint pcr = 0, ushort alg = Tpm2.AlgSha256) =>
        new(pcr, 0x80000001, [(alg, Enumerable.Repeat((byte)0x11, Tpm2.DigestSize(alg)).ToArray())]);

    private static Tpm2.TcgEvent Marker(byte locality, ushort alg = Tpm2.AlgSha256) =>
        new(0, 3, [(alg, new byte[Tpm2.DigestSize(alg)])])
        { EventData = "StartupLocality\0"u8.ToArray().Concat(new[] { locality }).ToArray() };

    [Theory]
    [InlineData(Tpm2.AlgSha1, "b3e26c6ca6785f04dd7187293d802d5b16dad8c1")]
    [InlineData(Tpm2.AlgSha256, Expected0)]
    [InlineData(Tpm2.AlgSha384, "c7304e0aec48bbbc703c099b425485b7a60e19b6a83630b0fb558ce2f02ec41e4cdf205335b4b613b3537ad83eb62262")]
    [InlineData(Tpm2.AlgSha512, "9e79d4ba0dbf4caabcd559e34d620f90d3a13411edfd801996e66819260fdc0a29182e7ffef267464c52933528f52172aefc5c4bede5a02ba383f85b2dbebe82")]
    public void OrdinaryLocality0_IndependentKnownAnswer(ushort alg, string expected)
    {
        var r = TpmReplay.Run([Extend(0, alg)], alg)[0];
        Assert.True(r.Covered);
        Assert.Equal(1, r.EventCount);
        Assert.Equal(PcrReplayFailureKind.None, r.FailureKind);
        Assert.Equal(Convert.FromHexString(expected), r.Expected);
    }

    [Theory]
    [InlineData(Tpm2.AlgSha1, "8d52f93935b28a7d42517b2ac78ed7d9ab5c0bf5")]
    [InlineData(Tpm2.AlgSha256, Expected3)]
    [InlineData(Tpm2.AlgSha384, "6caee31013742fe9346035adfceb32e85e6830d833bd1fd4cc43e11fc2c6cced68b6b918286370c4bf91ffc172c2b4e5")]
    [InlineData(Tpm2.AlgSha512, "e08a69375b5ad47f940fffad37013d22912de60f22d259e37a6431e02c2bfbf2ea27d03b37b58ccb02bde3a4dc380045e6760a75950051d11110cad6e89e174b")]
    public void StartupLocality3_IndependentKnownAnswer(ushort alg, string expected)
    {
        var r = TpmReplay.Run([Marker(3, alg), Extend(0, alg)], alg)[0];
        Assert.True(r.Covered);
        Assert.Equal(1, r.EventCount); // metadata 不計 extend
        Assert.Equal(Convert.FromHexString(expected), r.Expected);
    }

    [Fact]
    public void OptionalLocality0Marker_IsNotExtended()
    {
        var r = TpmReplay.Run([Marker(0), Extend()], Tpm2.AlgSha256)[0];
        Assert.Equal(1, r.EventCount);
        Assert.Equal(Convert.FromHexString(Expected0), r.Expected);
    }

    [Fact]
    public void MarkerMayFollowOtherPcrEvents_BeforeFirstPcr0Extend()
    {
        var r = TpmReplay.Run([Extend(1), Marker(3), Extend()], Tpm2.AlgSha256);
        Assert.True(r[0].Covered);
        Assert.True(r[1].Covered);
        Assert.Equal(Convert.FromHexString(Expected3), r[0].Expected);
        Assert.Equal(Convert.FromHexString(Expected0), r[1].Expected);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(3, 3)]
    [InlineData(0, 3)]
    [InlineData(3, 0)]
    public void DuplicateOrConflictingMarker_InvalidatesPcr0(int first, int second)
    {
        AssertFailed(TpmReplay.Run([Marker((byte)first), Marker((byte)second), Extend()], Tpm2.AlgSha256)[0],
            PcrReplayFailureKind.Malformed);
    }

    [Fact]
    public void LateMarker_InvalidatesWholePcr0Chain()
    {
        AssertFailed(TpmReplay.Run([Extend(), Marker(3), Extend()], Tpm2.AlgSha256)[0],
            PcrReplayFailureKind.Malformed);
    }

    [Theory]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(18)]
    [InlineData(-1)]
    public void MalformedStartupPayload_DoesNotSilentlySelectZero(int size)
    {
        var marker = Marker(3);
        byte[] data = size < 0 ? marker.EventData!.ToArray() : marker.EventData!.Concat(new byte[2]).Take(size).ToArray();
        if (size < 0) data[15] = 0x7F;
        AssertFailed(TpmReplay.Run([marker with { EventData = data }, Extend()], Tpm2.AlgSha256)[0],
            PcrReplayFailureKind.Malformed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MarkerNeedsPcr0AndNoAction(bool wrongPcr)
    {
        var marker = wrongPcr ? Marker(3) with { PcrIndex = 1 } : Marker(3) with { EventType = 0x80000001 };
        AssertFailed(TpmReplay.Run([marker, Extend()], Tpm2.AlgSha256)[0], PcrReplayFailureKind.Malformed);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(255)]
    public void ReservedLocality_IsMalformed(int locality)
    {
        AssertFailed(TpmReplay.Run([Marker((byte)locality), Extend()], Tpm2.AlgSha256)[0], PcrReplayFailureKind.Malformed);
    }

    [Fact]
    public void StartupMarkerRequiresZeroDigests()
    {
        var marker = Marker(3) with { Digests = [(Tpm2.AlgSha256, Enumerable.Repeat((byte)1, 32).ToArray())] };
        AssertFailed(TpmReplay.Run([marker, Extend()], Tpm2.AlgSha256)[0], PcrReplayFailureKind.Malformed);
    }

    [Fact]
    public void UnretainedPcr0NoActionPayload_IsUnknownStartupModel()
    {
        var metadata = new Tpm2.TcgEvent(0, 3, []); // 三欄 constructor：null 不等於已知 empty
        Assert.Null(metadata.EventData);
        AssertFailed(TpmReplay.Run([metadata, Extend()], Tpm2.AlgSha256)[0], PcrReplayFailureKind.Unsupported);
    }

    [Fact]
    public void KnownEmptyNoAction_IsNotMissingMetadata()
    {
        var metadata = new Tpm2.TcgEvent(0, 3, []) { EventData = [] };
        var r = TpmReplay.Run([metadata, Extend()], Tpm2.AlgSha256)[0];
        Assert.True(r.Covered);
        Assert.Equal(Convert.FromHexString(Expected0), r.Expected);
    }

    [Fact]
    public void OtherRetainedNoActionPayload_IsNotExtended()
    {
        var metadata = new Tpm2.TcgEvent(0, 3, []) { EventData = "Spec ID Event03\0"u8.ToArray() };
        var r = TpmReplay.Run([metadata, Extend()], Tpm2.AlgSha256)[0];
        Assert.Equal(1, r.EventCount);
        Assert.Equal(Convert.FromHexString(Expected0), r.Expected);
    }

    [Fact]
    public void AmbiguousShortStartupPrefix_ConservativelyDeclinesPcr0()
    {
        var metadata = new Tpm2.TcgEvent(0, 3, []) { EventData = "Start"u8.ToArray() };
        AssertFailed(TpmReplay.Run([metadata, Extend()], Tpm2.AlgSha256)[0], PcrReplayFailureKind.Unsupported);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void PublicRunNeverComparesAPartialOrMalformedBankChain(int kind)
    {
        var valid = Extend(1);
        var missing = Extend(1, Tpm2.AlgSha1);
        var bad = valid with { Digests = [(Tpm2.AlgSha256, new byte[31])] };
        var duplicate = valid with { Digests = valid.Digests.Concat(valid.Digests).ToArray() };
        Tpm2.TcgEvent[] events = kind switch
        {
            0 => [missing, valid],
            1 => [valid, missing],
            2 => [valid, bad],
            _ => [valid, duplicate],
        };
        AssertFailed(TpmReplay.Run(events, Tpm2.AlgSha256)[1], PcrReplayFailureKind.Malformed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HcrtmByLocalityOrEvent_IsUnsupported(bool eventOnly)
    {
        var metadata = eventOnly ? Extend() with { EventType = 0x80000010 } : Marker(4);
        AssertFailed(TpmReplay.Run([metadata, Extend()], Tpm2.AlgSha256)[0], PcrReplayFailureKind.Unsupported);
    }

    [Theory]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(22)]
    [InlineData(23)]
    public void ResettableOrDrtmPcr_DeclinesComparison(int index)
    {
        var r = TpmReplay.Run([Extend((uint)index)], Tpm2.AlgSha256)[index];
        Assert.Equal(1, r.EventCount);
        AssertFailed(r, PcrReplayFailureKind.Unsupported);
    }

    [Fact]
    public void BadPcr0Metadata_DoesNotEraseIndependentStaticPcr()
    {
        var r = TpmReplay.Run([Marker(4), Extend(), Extend(1)], Tpm2.AlgSha256);
        AssertFailed(r[0], PcrReplayFailureKind.Unsupported);
        Assert.True(r[1].Covered);
        Assert.Equal(Convert.FromHexString(Expected0), r[1].Expected);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(16)]
    [InlineData(24)]
    public void InitialValueDeclinesUnsupportedIndexes(int index) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => TpmReplay.InitialValue(index, 32));

    [Theory]
    [InlineData(0)]
    [InlineData(25)]
    public void RunBoundsItsPcrCount(int count) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => TpmReplay.Run([], Tpm2.AlgSha256, count));

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void ServiceReadsPcr0OnlyForSupportedStartup(int locality)
    {
        byte[] expected = Convert.FromHexString(locality == 0 ? Expected0 : Expected3);
        var events = locality == 0 ? new[] { Extend() } : new[] { Marker(3), Extend() };
        int calls = 0;
        var facts = TpmReplayFactsService.Collect(At, () => (nint)1,
            (ctx, cmd) => { calls++; Assert.Equal(1, cmd[17]); var response = TpmWireFixture.Pcr(expected, 0); return (0u, response, (uint)response.Length); },
            ctx => RawLog(events));
        Assert.Equal(1, calls);
        Assert.Equal(25, facts.Count);
        Assert.Equal(FactAvailability.Present, facts[0].Availability);
        Assert.Equal(1, facts[0].NumericValue);
        Assert.Contains("不一致 0", facts[0].Value);
        Assert.Contains("一致", facts.Single(f => f.Key == "tpm.replay.pcr.sha256.0").Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ServiceRejectsMalformedStartupBeforeAnyPcrRead(int kind)
    {
        Tpm2.TcgEvent[] events = kind switch
        {
            0 => [Extend(), Marker(3)],
            1 => [Marker(0), Marker(3), Extend()],
            _ => [Marker(1), Extend()],
        };
        AssertServiceUnavailable(events, FactAvailability.ReadError);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ServiceDeclinesHcrtmWithoutManufacturedMismatch(bool eventOnly) =>
        AssertServiceUnavailable([eventOnly ? Extend() with { EventType = 0x80000010 } : Marker(4), Extend()], FactAvailability.NotSupported);

    [Theory]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(23)]
    public void ServiceDeclinesDynamicPcrWithoutSubmit(int index) =>
        AssertServiceUnavailable([Extend((uint)index)], FactAvailability.NotSupported);

    [Fact]
    public void ServiceKeepsSupportedSubsetAndExplainsUnavailablePcr0()
    {
        int calls = 0;
        var facts = TpmReplayFactsService.Collect(At, () => (nint)1,
            (ctx, cmd) => { calls++; Assert.Equal(2, cmd[17]); var b = TpmWireFixture.Pcr(Convert.FromHexString(Expected0), 1); return (0u, b, (uint)b.Length); },
            ctx => RawLog([Marker(4), Extend(), Extend(1)]));
        Assert.Equal(1, calls);
        Assert.Equal(FactAvailability.Present, facts[0].Availability);
        Assert.Contains("模型不支援 1", facts[0].Value);
        var pcr0 = facts.Single(f => f.Key == "tpm.replay.pcr.sha256.0");
        Assert.Equal(FactAvailability.NotSupported, pcr0.Availability);
        Assert.Null(pcr0.NumericValue);
        Assert.DoesNotContain("不一致", pcr0.Value);
        Assert.Equal(FactAvailability.Present, facts.Single(f => f.Key == "tpm.replay.pcr.sha256.1").Availability);
    }

    [Fact]
    public void HeaderOnlyLog_DoesNotPublishPresentZeroComparison() =>
        AssertServiceUnavailable([], FactAvailability.NotApplicable);

    [Fact]
    public void NoComparisonsRetainsDistinctMetadataAndPcrReadFailures()
    {
        int calls = 0;
        var facts = TpmReplayFactsService.Collect(At, () => (nint)1,
            (ctx, cmd) => { calls++; Assert.Equal(2, cmd[17]); return (1u, Array.Empty<byte>(), 0u); },
            ctx => RawLog([Marker(1), Extend(), Extend(1)]));
        Assert.Equal(1, calls); // PCR0 metadata 錯誤不讀，PCR1 嘗試後失敗。
        Assert.Equal(25, facts.Count);
        Assert.Equal(FactAvailability.ReadError, facts[0].Availability);
        Assert.Null(facts[0].NumericValue);
        var pcr0 = facts.Single(f => f.Key == "tpm.replay.pcr.sha256.0");
        var pcr1 = facts.Single(f => f.Key == "tpm.replay.pcr.sha256.1");
        Assert.Equal(FactAvailability.ReadError, pcr0.Availability);
        Assert.Contains("StartupLocality", pcr0.UnavailableReason);
        Assert.Equal(FactAvailability.ReadError, pcr1.Availability);
        Assert.Contains("PCR 實讀失敗", pcr1.UnavailableReason);
    }

    private static void AssertFailed(PcrReplayResult r, PcrReplayFailureKind kind)
    {
        Assert.False(r.Covered);
        Assert.Empty(r.Expected);
        Assert.Equal(kind, r.FailureKind);
        Assert.False(string.IsNullOrWhiteSpace(r.FailureReason));
    }

    private static void AssertServiceUnavailable(Tpm2.TcgEvent[] events, FactAvailability expected)
    {
        int calls = 0;
        var facts = TpmReplayFactsService.Collect(At, () => (nint)1,
            (ctx, cmd) => { calls++; return (0u, Array.Empty<byte>(), 0u); }, ctx => RawLog(events));
        Assert.Equal(25, facts.Count); // 完整解析後保留 summary＋24 顆 PCR 的逐項原因。
        var fact = Assert.Single(facts, f => f.Key == TpmReplayFactsService.SummaryKey);
        Assert.Equal(0, calls);
        Assert.Equal(expected, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
        Assert.DoesNotContain("不一致", fact.Value);
        Assert.DoesNotContain(facts, f => f.Key.StartsWith("tpm.replay.pcr.") && f.Availability == FactAvailability.Present);
        if (expected != FactAvailability.NotApplicable)
            Assert.Contains(facts, f => f.Key.StartsWith("tpm.replay.pcr.") && f.Availability == expected &&
                !string.IsNullOrWhiteSpace(f.UnavailableReason));
    }

    // 完整 legacy SpecID03 + little-endian Event2；與 TPM command 的 big-endian 分開。
    private static byte[] RawLog(Tpm2.TcgEvent[] events)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        byte[] specId = "Spec ID Event03\0"u8.ToArray().Concat(new byte[]
        { 0, 0, 0, 0, 0, 2, 0, 2, 1, 0, 0, 0, 0x0B, 0, 32, 0, 0 }).ToArray();
        writer.Write(0u); writer.Write(3u); writer.Write(new byte[20]);
        writer.Write((uint)specId.Length); writer.Write(specId);
        foreach (var e in events)
        {
            writer.Write(e.PcrIndex); writer.Write(e.EventType); writer.Write((uint)e.Digests.Count);
            foreach (var (alg, digest) in e.Digests) { writer.Write(alg); writer.Write(digest); }
            byte[] payload = e.EventData ?? [];
            writer.Write((uint)payload.Length); writer.Write(payload);
        }
        return stream.ToArray();
    }
}

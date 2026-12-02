using System.Buffers.Binary;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Literal register layouts and finite synthetic Collect readers; no native or hardware access.</summary>
public sealed class PcieAerSourceFormatTests
{
    private const int Aer = 0x100;
    private const ulong EcamBase = 0xE0000000;

    [Fact]
    public void PackedSources_UseTwoHalvesAt34_IndependentOfLocalStatusAndPrefixLog()
    {
        var page = Page();
        var status = Decode(page);

        Assert.Equal(0u, status.UncorrectableStatus);
        Assert.Equal(0u, status.CorrectableStatus);
        Assert.False(status.HasUncorrectable);
        Assert.False(status.HasCorrectable);
        Assert.Equal((uint?)0x0200u, status.FirstUncorrectableSourceId);
        Assert.Equal((uint?)0x0308u, status.FirstCorrectableSourceId);
        // +0x38 contains DEADBEEF: it is a TLP Prefix Log, not a second Source ID.
        Assert.NotEqual((uint?)0xBEEFu, status.FirstCorrectableSourceId);
    }

    [Fact]
    public void ZeroSourceId_IsValidWhenReceivedBitsAreSet()
    {
        var page = Page();
        page.AsSpan(Aer + 0x34, 4).Clear();
        var status = Decode(page);

        Assert.Equal((uint?)0u, status.FirstUncorrectableSourceId);
        Assert.Equal((uint?)0u, status.FirstCorrectableSourceId);
    }

    [Theory]
    [InlineData(0u, false, false)]
    [InlineData(1u, false, true)]
    [InlineData(4u, true, false)]
    [InlineData(5u, true, true)]
    [InlineData(0x7Au, false, false)]
    public void SourceValidity_FollowsRootReceivedBits_NotLocalErrorOrOtherRootFlags(
        uint rootStatus, bool uncorrectable, bool correctable)
    {
        var page = Page();
        Write32(page, Aer + 0x04, 0x4000);
        Write32(page, Aer + 0x10, 1);
        Write32(page, Aer + 0x30, rootStatus);
        var status = Decode(page);

        Assert.True(status.HasUncorrectable);
        Assert.True(status.HasCorrectable);
        Assert.Equal(uncorrectable ? (uint?)0x0200u : null, status.FirstUncorrectableSourceId);
        Assert.Equal(correctable ? (uint?)0x0308u : null, status.FirstCorrectableSourceId);
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(0xA, true)]
    [InlineData(0, false)]
    [InlineData(5, false)]
    [InlineData(9, false)]
    public void Sources_AreOnlyClaimedForRootPortAndRcec(int type, bool rootRole)
    {
        var page = Page(type);
        Write32(page, Aer + 0x04, 0x4000);
        var status = Decode(page);

        Assert.Equal(0x4000u, status.UncorrectableStatus);
        Assert.True(status.HasUncorrectable);
        Assert.Equal(rootRole ? (uint?)0x0200u : null, status.FirstUncorrectableSourceId);
        Assert.Equal(rootRole ? (uint?)0x0308u : null, status.FirstCorrectableSourceId);
    }

    [Theory]
    [InlineData("no-list-status")]
    [InlineData("no-pcie-cap")]
    [InlineData("cardbus-header")]
    [InlineData("reserved-header")]
    [InlineData("capability-loop")]
    [InlineData("low-cap-pointer")]
    [InlineData("wrong-aer-id")]
    [InlineData("zero-aer-version")]
    [InlineData("unknown-aer-version")]
    [InlineData("zero-pcie-version")]
    [InlineData("unknown-pcie-version")]
    public void UnprovenRootLayout_SuppressesOnlySourceClaims(string defect)
    {
        var page = Page();
        Write32(page, Aer + 0x04, 0x4000);
        Write32(page, Aer + 0x10, 1);
        switch (defect)
        {
            case "no-list-status": page[0x06] = 0; break;
            case "no-pcie-cap": page[0x40] = 1; break;
            case "cardbus-header": page[0x0E] = 2; break;
            case "reserved-header": page[0x0E] = 0x7F; break;
            case "capability-loop": page[0x40] = 1; page[0x41] = 0x40; break;
            case "low-cap-pointer": page[0x34] = 0x20; break;
            case "wrong-aer-id": page[Aer] = 2; break;
            case "zero-aer-version": page[Aer + 2] = 0; break;
            case "unknown-aer-version": page[Aer + 2] = 3; break;
            case "zero-pcie-version": page[0x42] = 0x40; break;
            case "unknown-pcie-version": page[0x42] = 0x43; break;
            default: throw new ArgumentOutOfRangeException(nameof(defect));
        }
        var status = Decode(page);

        Assert.Equal(0x4000u, status.UncorrectableStatus);
        Assert.Equal(1u, status.CorrectableStatus);
        Assert.True(status.HasUncorrectable);
        Assert.True(status.HasCorrectable);
        Assert.Null(status.FirstUncorrectableSourceId);
        Assert.Null(status.FirstCorrectableSourceId);
    }

    [Theory]
    [InlineData(0x134)]
    [InlineData(0x137)]
    public void TruncatedSourceRegister_PreservesLocalStatusAndMakesNoSourceClaim(int length)
    {
        var page = Page();
        Write32(page, Aer + 0x04, 0x4000);
        var status = Decode(page[..length]);

        Assert.Equal(0x4000u, status.UncorrectableStatus);
        Assert.Null(status.FirstUncorrectableSourceId);
        Assert.Null(status.FirstCorrectableSourceId);
    }

    [Fact]
    public void ExactEndOfSourceRegister_DoesNotRequirePrefixLogBytes()
    {
        var status = Decode(Page()[..0x138]);

        Assert.Equal((uint?)0x0200u, status.FirstUncorrectableSourceId);
        Assert.Equal((uint?)0x0308u, status.FirstCorrectableSourceId);
    }

    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(int.MaxValue - 18)]
    public void HugePublicOffset_ReturnsNullWithoutIntegerWrap(int offset)
        => Assert.Null(PcieAer.DecodeAer(Page(), offset));

    [Fact]
    public void LegacyLocalStatusContract_StillAcceptsZeroFilledPageWithoutHeader()
    {
        var status = PcieAer.DecodeAer(new byte[4096], 0x140);

        Assert.NotNull(status);
        Assert.Equal(0u, status.Value.UncorrectableStatus);
        Assert.Equal(0u, status.Value.CorrectableStatus);
        Assert.Null(status.Value.FirstUncorrectableSourceId);
        Assert.Null(status.Value.FirstCorrectableSourceId);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    public void KnownVersionsAndLastLegacyCapabilityOffset_AreAccepted(int pcieVersion, int aerVersion)
    {
        var page = Page();
        page[0x34] = 0xFC;
        page[0x40] = 0;
        page[0xFC] = 0x10;
        page[0xFE] = (byte)(0x40 | pcieVersion);
        page[Aer + 2] = (byte)aerVersion;
        var status = Decode(page);

        Assert.Equal((uint?)0x0200u, status.FirstUncorrectableSourceId);
        Assert.Equal((uint?)0x0308u, status.FirstCorrectableSourceId);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(0xA)]
    public void Collect_FormatsPackedBdfAndSeparatesLocalStatusFromReceivedMessages(int type)
    {
        var aer = Collect(Page(type));

        Assert.Equal(FactAvailability.Present, aer.Availability);
        Assert.Equal(FactTrustLevel.Measured, aer.Trust);
        Assert.Contains("本地狀態：無未修正、無可修正錯誤", aer.Value);
        Assert.Contains("第一未修正來源：02:00.0（Root Port／RCEC 接收訊息）", aer.Value);
        Assert.Contains("第一可修正來源：03:01.0（Root Port／RCEC 接收訊息）", aer.Value);
        Assert.DoesNotContain("BE:1D.7", aer.Value);
        Assert.Contains("本工具未清除 RW1CS 旗標", aer.Value);
    }

    [Fact]
    public void Collect_ZeroSourceId_IsDisplayedAsBdfZero()
    {
        var page = Page();
        page.AsSpan(Aer + 0x34, 4).Clear();
        var aer = Collect(page);

        Assert.Contains("第一未修正來源：00:00.0", aer.Value);
        Assert.Contains("第一可修正來源：00:00.0", aer.Value);
    }

    [Fact]
    public void Collect_EndpointWithLocalErrors_DoesNotMisattributeRootSources()
    {
        var page = Page(0);
        Write32(page, Aer + 0x04, 0x4000);
        Write32(page, Aer + 0x10, 1);
        var aer = Collect(page);

        Assert.Contains("完成逾時", aer.Value);
        Assert.Contains("接收器錯誤", aer.Value);
        Assert.DoesNotContain("第一未修正來源", aer.Value);
        Assert.DoesNotContain("第一可修正來源", aer.Value);
    }

    [Fact]
    public void Collect_RootWithoutReceivedBits_DoesNotDisplayStaleSourceRegister()
    {
        var page = Page();
        Write32(page, Aer + 0x30, 0);
        var aer = Collect(page);

        Assert.Contains("本地狀態：無未修正、無可修正錯誤", aer.Value);
        Assert.DoesNotContain("第一未修正來源", aer.Value);
        Assert.DoesNotContain("第一可修正來源", aer.Value);
    }

    private static AerStatus Decode(byte[] page)
        => PcieAer.DecodeAer(page, Aer) ?? throw new InvalidOperationException("Local status must be present.");

    private static byte[] Page(int pcieType = 4)
    {
        var page = new byte[4096];
        Write32(page, 0, 0x1234_8086);
        page[0x06] = 0x10;
        page[0x0E] = pcieType == 4 ? (byte)1 : (byte)0;
        page[0x34] = 0x40;
        page[0x40] = 0x10;
        page[0x42] = (byte)((pcieType << 4) | 2);
        // AER v1, Root Status COR_RCV|UNCOR_RCV, one packed Source ID register.
        page[Aer] = 1; page[Aer + 2] = 1;
        page[Aer + 0x30] = 5;
        page[Aer + 0x34] = 0x08; page[Aer + 0x35] = 0x03;
        page[Aer + 0x36] = 0x00; page[Aer + 0x37] = 0x02;
        page[Aer + 0x38] = 0xEF; page[Aer + 0x39] = 0xBE;
        page[Aer + 0x3A] = 0xAD; page[Aer + 0x3B] = 0xDE;
        return page;
    }

    private static void Write32(byte[] page, int offset, uint value)
        => BinaryPrimitives.WriteUInt32LittleEndian(page.AsSpan(offset, 4), value);

    private static HardwareFact Collect(byte[] page)
    {
        var mmio = new FiniteMmio(page);
        var facts = EcamAerService.Collect(mmio, new Tables(), DateTimeOffset.UnixEpoch);
        var aer = Assert.Single(facts, f => f.Key == "pcieaer.aer.0.0.0");
        var scan = Assert.Single(facts, f => f.Key == "pcieaer.scan");
        Assert.Equal(FactAvailability.Present, scan.Availability);
        Assert.Contains("1 個裝置、1 個帶 AER 能力", scan.Value);
        Assert.Equal(257, mmio.ReadCount);
        return aer;
    }

    private sealed class Tables : IAcpiTableSource
    {
        public bool Available => true;
        public string? UnavailableReason => null;
        public IReadOnlyList<byte[]> ReadAll()
        {
            var bytes = new byte[60];
            "MCFG"u8.CopyTo(bytes);
            Write32(bytes, 4, 60);
            bytes[8] = 1;
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(44, 8), EcamBase);
            bytes[9] = unchecked((byte)-bytes.Sum(b => (int)b));
            return [bytes];
        }
    }

    private sealed class FiniteMmio(byte[] page) : IMmioReader
    {
        public bool Available => true;
        public string? UnavailableReason => null;
        public int ReadCount { get; private set; }
        public byte[]? ReadBlock(ulong address, int length)
        {
            if (++ReadCount > 257)
                throw new InvalidOperationException("Synthetic single-bus read budget exceeded.");
            Assert.True(address >= EcamBase && address <= EcamBase + (31UL << 15 | 7UL << 12));
            Assert.True(length == 16 || (address == EcamBase && length == 4096));
            return address == EcamBase ? page[..length] : Enumerable.Repeat((byte)0xFF, length).ToArray();
        }
    }
}

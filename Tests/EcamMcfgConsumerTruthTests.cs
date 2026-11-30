using System.Buffers.Binary;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Uses only original Collect APIs with synthetic ACPI/MMIO/page readers. No native reader is created.</summary>
public sealed class EcamMcfgConsumerTruthTests
{
    private const ulong Base = 0xE000_0000;
    private static readonly DateTimeOffset At = DateTimeOffset.UnixEpoch;

    [Theory]
    [InlineData("checksum", false)]
    [InlineData("checksum", true)]
    [InlineData("declared-truncated", false)]
    [InlineData("declared-truncated", true)]
    [InlineData("partial-allocation", false)]
    [InlineData("partial-allocation", true)]
    [InlineData("reversed-buses", false)]
    [InlineData("reversed-buses", true)]
    [InlineData("address-overflow", false)]
    [InlineData("address-overflow", true)]
    [InlineData("short-prefix", false)]
    [InlineData("short-prefix", true)]
    public void Aer_AnyMalformedMcfgInvalidatesEarlierCandidateBeforeMmio(string defect, bool malformedLast)
    {
        var reader = new RecordingMmio();

        var facts = EcamAerService.Collect(reader, WithMalformed(defect, malformedLast), At);

        Assert.Empty(reader.Calls);
        var ecam = Assert.Single(facts, f => f.Key == "pcieaer.ecam");
        Assert.Equal(FactAvailability.ReadError, ecam.Availability);
        Assert.Contains("MCFG", ecam.UnavailableReason);
        Assert.DoesNotContain(facts, f => f.Availability == FactAvailability.Present);
    }

    [Theory]
    [InlineData("checksum", false)]
    [InlineData("checksum", true)]
    [InlineData("declared-truncated", false)]
    [InlineData("declared-truncated", true)]
    [InlineData("partial-allocation", false)]
    [InlineData("partial-allocation", true)]
    [InlineData("reversed-buses", false)]
    [InlineData("reversed-buses", true)]
    [InlineData("address-overflow", false)]
    [InlineData("address-overflow", true)]
    [InlineData("short-prefix", false)]
    [InlineData("short-prefix", true)]
    public void Capability_AnyMalformedMcfgBlocksNativeAndInjectedPageReaders(string defect, bool malformedLast)
    {
        var nativeReader = new RecordingMmio();
        var nativeFacts = PciCapabilityFactsService.Collect(nativeReader, WithMalformed(defect, malformedLast), At);
        Assert.Empty(nativeReader.Calls);
        AssertReadError(nativeFacts);

        int injectedReads = 0;
        var injectedFacts = PciCapabilityFactsService.Collect(null!, WithMalformed(defect, malformedLast), At,
            (_, _, _) => { injectedReads++; return Enumerable.Repeat((byte)0xFF, 4096).ToArray(); });
        Assert.Equal(0, injectedReads);
        AssertReadError(injectedFacts);
    }

    [Fact]
    public void Aer_MalformedTableReadErrorPrecedesUnavailableMmio()
    {
        var reader = new RecordingMmio(available: false);
        var facts = EcamAerService.Collect(reader, WithMalformed("checksum", malformedLast: true), At);

        Assert.Empty(reader.Calls);
        Assert.Equal(FactAvailability.ReadError, Assert.Single(facts, f => f.Key == "pcieaer.ecam").Availability);
    }

    [Fact]
    public void Capability_ValidSegmentZeroWithoutBusZeroReportsUnsupportedAndNeverReadsOutsideRange()
    {
        byte[] table = Table(Base, 0, 32, 63);
        var reader = new RecordingMmio();
        var facts = PciCapabilityFactsService.Collect(reader, new Tables(table), At);

        Assert.Empty(reader.Calls);
        Assert.Equal(9, facts.Count);
        Assert.All(facts, f =>
        {
            Assert.Equal(FactAvailability.NotSupported, f.Availability);
            Assert.Contains("未涵蓋 bus 0", f.UnavailableReason);
            Assert.Null(f.NumericValue);
        });
        int pageReads = 0;
        var injected = PciCapabilityFactsService.Collect(null!, new Tables(table), At,
            (_, _, _) => { pageReads++; return new byte[4096]; });
        Assert.Equal(0, pageReads);
        Assert.All(injected, f => Assert.Equal(FactAvailability.NotSupported, f.Availability));
    }

    [Fact]
    public void Capability_EarlierNonzeroBusRangeDoesNotHideLaterAuthorizedBusZeroRange()
    {
        const ulong authorizedBase = 0xC000_0000;
        var reader = new RecordingMmio();
        var facts = PciCapabilityFactsService.Collect(reader,
            new Tables(Table(Base, 0, 32, 63), Table(authorizedBase, 0, 0, 31)), At);

        Assert.Equal(32, reader.Calls.Count);
        Assert.Equal(authorizedBase, reader.Calls[0].Address);
        Assert.Equal(authorizedBase + (31UL << 15), reader.Calls[^1].Address);
        Assert.All(reader.Calls, call => Assert.Equal(4096, call.Length));
        Assert.All(facts, f => Assert.Equal(FactAvailability.Unknown, f.Availability));
    }

    [Fact]
    public void BothConsumers_NoMcfgKeepsNotApplicableWithoutReads()
    {
        var reader = new RecordingMmio();
        var aer = EcamAerService.Collect(reader, new Tables(), At);
        var capability = PciCapabilityFactsService.Collect(reader, new Tables(), At);

        Assert.Empty(reader.Calls);
        Assert.Equal(FactAvailability.NotApplicable, Assert.Single(aer).Availability);
        Assert.All(capability, f => Assert.Equal(FactAvailability.NotApplicable, f.Availability));
    }

    private static void AssertReadError(IReadOnlyList<HardwareFact> facts)
    {
        Assert.Equal(9, facts.Count);
        Assert.All(facts, f =>
        {
            Assert.Equal(FactAvailability.ReadError, f.Availability);
            Assert.Contains("MCFG", f.UnavailableReason);
            Assert.Null(f.NumericValue);
        });
    }

    private static Tables WithMalformed(string defect, bool malformedLast)
    {
        byte[] valid = Table(Base, 0, 0, 0);
        byte[] malformed = Table(0xC000_0000, 1, 0, 0);
        switch (defect)
        {
            case "checksum": malformed[10] ^= 1; break;
            case "declared-truncated": BinaryPrimitives.WriteUInt32LittleEndian(malformed.AsSpan(4), 76); break;
            case "partial-allocation": Array.Resize(ref malformed, 61); BinaryPrimitives.WriteUInt32LittleEndian(malformed.AsSpan(4), 61); Seal(malformed); break;
            case "reversed-buses": malformed[54] = 255; malformed[55] = 0; Seal(malformed); break;
            case "address-overflow": BinaryPrimitives.WriteUInt64LittleEndian(malformed.AsSpan(44), ulong.MaxValue - 0xFFF); Seal(malformed); break;
            case "short-prefix": Array.Resize(ref malformed, 4); break;
            default: throw new ArgumentOutOfRangeException(nameof(defect));
        }
        return malformedLast ? new Tables(valid, malformed) : new Tables(malformed, valid);
    }

    private static byte[] Table(ulong baseAddress, ushort segment, byte start, byte end)
    {
        var table = new byte[60];
        "MCFG"u8.CopyTo(table);
        BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(4), 60);
        table[8] = 1;
        BinaryPrimitives.WriteUInt64LittleEndian(table.AsSpan(44), baseAddress);
        BinaryPrimitives.WriteUInt16LittleEndian(table.AsSpan(52), segment);
        table[54] = start; table[55] = end;
        Seal(table);
        return table;
    }

    private static void Seal(byte[] table)
    {
        table[9] = 0;
        table[9] = unchecked((byte)-table.Sum(value => (int)value));
    }

    private sealed class Tables(params byte[][] tables) : IAcpiTableSource
    {
        public bool Available => true;
        public string? UnavailableReason => null;
        public IReadOnlyList<byte[]> ReadAll() => tables;
    }

    private sealed class RecordingMmio(bool available = true) : IMmioReader
    {
        public bool Available => available;
        public string? UnavailableReason => available ? null : "Synthetic unavailable MMIO";
        public List<(ulong Address, int Length)> Calls { get; } = [];
        public byte[] ReadBlock(ulong physicalAddress, int length)
        {
            if (Calls.Count >= 8192) throw new InvalidOperationException("Synthetic ECAM read budget exceeded.");
            Calls.Add((physicalAddress, length));
            return Enumerable.Repeat((byte)0xFF, length).ToArray();
        }
    }
}

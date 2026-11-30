using System.Buffers.Binary;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Original Probe/Collect APIs; fake readers only. Compatible with the literal pre-fix public API.</summary>
public sealed class PcieMcfgConsumerTruthTests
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
    public void MalformedMcfg_PreservesIndependentLegacyAndBlocksMmioWithReadError(string defect, bool malformedLast)
    {
        var pci = new FakePci();
        var mmio = new FakeMmio();
        var source = WithMalformed(defect, malformedLast);

        var probe = PcieConfigAccessFactsService.Probe(pci, mmio, source);
        var facts = PcieConfigAccessFactsService.Collect(pci, mmio, source, probe, At);

        Assert.Equal(1, pci.Reads);
        Assert.Empty(mmio.Calls);
        Assert.Equal(0x1234_8086u, probe.Legacy);
        Assert.Null(probe.Ecam);
        AssertValidationError(facts);
        Assert.All(facts.Where(f => f.Key != PcieConfigAccessFactsService.BoundaryKey),
            fact => Assert.Contains("0x12348086", fact.Value));
    }

    [Fact]
    public void MalformedProbeErrorCannotBeErasedByLaterValidAcpiEnumeration()
    {
        var pci = new FakePci();
        var mmio = new FakeMmio();
        var probe = PcieConfigAccessFactsService.Probe(pci, mmio, WithMalformed("checksum", true));

        var facts = PcieConfigAccessFactsService.Collect(pci, mmio, new Tables(Table(Base, 0, 0, 255)), probe, At);

        Assert.Equal(1, pci.Reads);
        Assert.Empty(mmio.Calls);
        Assert.Equal(0x1234_8086u, probe.Legacy);
        AssertValidationError(facts);
    }

    [Fact]
    public void CollectRejectsMalformedCurrentTablesEvenWhenGivenEarlierSuccessfulProbe()
    {
        var pci = new FakePci();
        var mmio = new FakeMmio();
        var previousProbe = new ConfigAccessProbe(0, 0, 0, 0x1234_8086, 0x1234_8086);

        var facts = PcieConfigAccessFactsService.Collect(pci, mmio, WithMalformed("checksum", true), previousProbe, At);

        Assert.Equal(0, pci.Reads);
        Assert.Empty(mmio.Calls);
        AssertValidationError(facts);
    }

    [Fact]
    public void ValidLaterRangeCoveringRequestedBusIsSelectedAfterCompleteValidation()
    {
        const ulong authorizedBase = 0xC000_0000;
        var pci = new FakePci();
        var mmio = new FakeMmio();
        var source = new Tables(Table(Base, 0, 32, 63), Table(authorizedBase, 0, 0, 31));

        var probe = PcieConfigAccessFactsService.Probe(pci, mmio, source);
        var facts = PcieConfigAccessFactsService.Collect(pci, mmio, source, probe, At);

        Assert.Equal(1, pci.Reads);
        var call = Assert.Single(mmio.Calls);
        Assert.Equal(authorizedBase, call.Address);
        Assert.Equal(16, call.Length);
        Assert.True(probe.BothReadAndAgree);
        Assert.Equal(FactAvailability.Present, Assert.Single(facts, f => f.Key == PcieConfigAccessFactsService.AgreementKey).Availability);
    }

    [Fact]
    public void ValidRangeExcludingRequestedBusCannotAuthorizeEcamAndSummaryNamesCoverageGap()
    {
        var pci = new FakePci();
        var mmio = new FakeMmio();
        var source = new Tables(Table(Base, 0, 32, 63));

        var probe = PcieConfigAccessFactsService.Probe(pci, mmio, source);
        var facts = PcieConfigAccessFactsService.Collect(pci, mmio, source, probe, At);

        Assert.Equal(1, pci.Reads);
        Assert.Empty(mmio.Calls);
        Assert.Null(probe.Ecam);
        Assert.Equal(FactAvailability.Unknown, Assert.Single(facts, f => f.Key == PcieConfigAccessFactsService.AgreementKey).Availability);
        Assert.Contains("未涵蓋 bus 0", Assert.Single(facts, f => f.Key == PcieConfigAccessFactsService.SummaryKey).Value);
    }

    [Fact]
    public void AcpiSourceFailureAfterEnumerationPreservesLegacyBlocksMmioAndRemainsReadError()
    {
        var pci = new FakePci();
        var mmio = new FakeMmio();
        var acpi = new FailsAfterRead();

        var probe = PcieConfigAccessFactsService.Probe(pci, mmio, acpi);
        var facts = PcieConfigAccessFactsService.Collect(pci, mmio, acpi, probe, At);

        Assert.Equal(1, pci.Reads);
        Assert.Empty(mmio.Calls);
        Assert.Equal(0x1234_8086u, probe.Legacy);
        AssertValidationError(facts);
    }

    [Fact]
    public void MissingMcfgPreservesIndependentLegacyPathAndUnknownAgreement()
    {
        var pci = new FakePci();
        var mmio = new FakeMmio();
        var acpi = new Tables();

        var probe = PcieConfigAccessFactsService.Probe(pci, mmio, acpi);
        var facts = PcieConfigAccessFactsService.Collect(pci, mmio, acpi, probe, At);

        Assert.Equal(1, pci.Reads);
        Assert.Equal(0x1234_8086u, probe.Legacy);
        Assert.Empty(mmio.Calls);
        Assert.Equal(FactAvailability.Unknown, Assert.Single(facts, f => f.Key == PcieConfigAccessFactsService.AgreementKey).Availability);
    }

    private static void AssertValidationError(IReadOnlyList<HardwareFact> facts)
    {
        Assert.Equal(3, facts.Count);
        foreach (string key in new[] { PcieConfigAccessFactsService.SummaryKey, PcieConfigAccessFactsService.AgreementKey })
        {
            var fact = Assert.Single(facts, f => f.Key == key);
            Assert.Equal(FactAvailability.ReadError, fact.Availability);
            Assert.Null(fact.NumericValue);
            Assert.Contains("MCFG", fact.UnavailableReason);
        }
        Assert.Equal(FactAvailability.Present, Assert.Single(facts, f => f.Key == PcieConfigAccessFactsService.BoundaryKey).Availability);
    }

    private static Tables WithMalformed(string defect, bool malformedLast)
    {
        byte[] valid = Table(Base, 0, 0, 255);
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

    private sealed class FailsAfterRead : IAcpiTableSource
    {
        public bool Available { get; private set; } = true;
        public string? UnavailableReason => Available ? null : "Synthetic ACPI source failure";
        public IReadOnlyList<byte[]> ReadAll()
        {
            Available = false;
            return [Table(Base, 0, 0, 255)];
        }
    }

    private sealed class FakePci : IPciConfigReader
    {
        public bool Available => true;
        public string? UnavailableReason => null;
        public int Reads { get; private set; }
        public uint? ReadDword(byte bus, byte device, byte function, uint register)
        {
            if (++Reads > 1) throw new InvalidOperationException("Synthetic PCI read budget exceeded.");
            return 0x1234_8086;
        }
    }

    private sealed class FakeMmio : IMmioReader
    {
        public bool Available => true;
        public string? UnavailableReason => null;
        public List<(ulong Address, int Length)> Calls { get; } = [];
        public byte[] ReadBlock(ulong physicalAddress, int length)
        {
            if (Calls.Count >= 1) throw new InvalidOperationException("Synthetic MMIO read budget exceeded.");
            Calls.Add((physicalAddress, length));
            var bytes = new byte[length];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, 0x1234_8086);
            return bytes;
        }
    }
}

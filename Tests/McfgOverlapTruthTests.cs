using System.Buffers.Binary;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Original public parser and consumer APIs; synthetic inputs only. Candidate-only test source.</summary>
public sealed class McfgOverlapTruthTests
{
    private static readonly DateTimeOffset At = DateTimeOffset.UnixEpoch;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConflictingSameSegmentBusMappingInOneTableIsRejectedByParser(bool reverse)
    {
        var allocations = new (ulong, ushort, byte, byte)[] { (0xE000_0000, 0, 0, 7), (0xD000_0000, 0, 4, 9) };
        if (reverse) Array.Reverse(allocations);
        var table = Table(allocations);
        Assert.Empty(AcpiTable.McfgEntries(table, out string issue));
        Assert.Equal("ConflictingEcamAllocation", issue);
        Assert.Null(AcpiTable.McfgPrimaryEcam(table));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AerIndependentlyRejectsLogicalConflictsBeforeMmio(bool separateTables, bool reverse)
    {
        var mmio = new RecordingMmio();
        var facts = EcamAerService.Collect(mmio, ConflictingSource(separateTables, reverse), At);

        Assert.Equal(0, mmio.Calls.Count);
        var fact = Assert.Single(facts);
        Assert.Equal("pcieaer.ecam", fact.Key);
        AssertRejectedFact(fact);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void CapabilityIndependentlyRejectsLogicalConflictsBeforeMmio(bool separateTables, bool reverse)
    {
        var mmio = new RecordingMmio();
        var facts = PciCapabilityFactsService.Collect(mmio, ConflictingSource(separateTables, reverse), At);

        Assert.Equal(0, mmio.Calls.Count);
        string[] expectedKeys =
        [
            "sb.pci.cap.count", "sb.pci.cap.summary", "sb.pci.vf.summary", "sb.pci.acs.summary",
            "sb.pci.l1sub.summary", "sb.pci.dpc.summary", "sb.pci.vc.summary",
            "sb.pcieaer.full.summary", "sb.pci.rev.known",
        ];
        Assert.Equal(expectedKeys.Length, facts.Count);
        foreach (string key in expectedKeys) AssertRejectedFact(Assert.Single(facts, f => f.Key == key));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ConfigAccessIndependentlyRejectsLogicalConflictsBeforeMmioAndPreservesLegacy(bool separateTables, bool reverse)
    {
        var source = ConflictingSource(separateTables, reverse);
        var pci = new FakePci();
        var mmio = new RecordingMmio();
        var probe = PcieConfigAccessFactsService.Probe(pci, mmio, source);
        var facts = PcieConfigAccessFactsService.Collect(pci, mmio, source, probe, At);

        Assert.Equal(0, mmio.Calls.Count);
        Assert.Equal(1, pci.Reads);
        Assert.Equal(0x1234_8086u, probe.Legacy);
        Assert.Null(probe.Ecam);
        Assert.Equal("ConflictingEcamAllocation", probe.EcamValidationIssue);
        Assert.Equal(3, facts.Count);
        foreach (string key in new[] { PcieConfigAccessFactsService.SummaryKey, PcieConfigAccessFactsService.AgreementKey })
        {
            var fact = Assert.Single(facts, f => f.Key == key);
            Assert.Equal(FactAvailability.ReadError, fact.Availability);
            Assert.Null(fact.NumericValue);
            Assert.Contains("ConflictingEcamAllocation", fact.UnavailableReason);
            Assert.Contains("0x12348086", fact.Value);
        }
        var boundary = Assert.Single(facts, f => f.Key == PcieConfigAccessFactsService.BoundaryKey);
        Assert.Equal(FactAvailability.Present, boundary.Availability);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SameBaseOverlapAndExactDuplicateRemainValid(bool separateTables)
    {
        var table = Table((0xE000_0000, 0, 0, 31), (0xE000_0000, 0, 16, 63), (0xE000_0000, 0, 0, 31));
        var parsed = AcpiTable.McfgEntries(table, out string issue);

        Assert.Equal(string.Empty, issue);
        Assert.Equal(3, parsed.Count);
        var source = separateTables
            ? new Tables(Table(0xE000_0000, 0, 0, 31), Table(0xE000_0000, 0, 16, 63), Table(0xE000_0000, 0, 0, 31))
            : new Tables(table);
        var facts = AcpiService.Collect(source, At);
        var count = Assert.Single(facts, f => f.Key == "ac.mcfg.full.count");
        Assert.Equal(FactAvailability.Present, count.Availability);
        Assert.Equal(3d, count.NumericValue);
    }

    [Fact]
    public void DisjointRangesMayUseDifferentBasesWithinOneSegment()
    {
        var entries = AcpiTable.McfgEntries(Table(
            (0xE000_0000, 0, 0, 31), (0xD000_0000, 0, 32, 63)), out string issue);

        Assert.Equal(string.Empty, issue);
        Assert.Equal(2, entries.Count);
        Assert.Equal(0, entries[0].StartBus);
        Assert.Equal(32, entries[1].StartBus);
    }

    [Fact]
    public void DifferentSegmentsMayReuseTheSameBusRangeWithDifferentBases()
    {
        var entries = AcpiTable.McfgEntries(Table(
            (0xE000_0000, 0, 0, 31), (0xD000_0000, 1, 0, 31)), out string issue);

        Assert.Equal(string.Empty, issue);
        Assert.Equal(2, entries.Count);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(8)]
    public void InclusiveBoundaryAndSameBaseOverlapChainCannotHideAConflict(byte conflictingStart)
    {
        var table = Table((0xE000_0000, 0, 0, 7), (0xE000_0000, 0, 4, 9),
            (0xD000_0000, 0, conflictingStart, 10));
        Assert.Empty(AcpiTable.McfgEntries(table, out string issue));
        Assert.Equal("ConflictingEcamAllocation", issue);
    }

    [Fact]
    public void ZeroBaseDescriptorDoesNotConflictWithAUsableMapping()
    {
        var entries = AcpiTable.McfgEntries(Table((0, 0, 0, 31), (0xE000_0000, 0, 0, 31)), out string issue);
        Assert.Equal(string.Empty, issue);
        Assert.Equal(2, entries.Count);
    }

    [Theory]
    [InlineData("singleConflict")]
    [InlineData("crossConflict")]
    [InlineData("checksum")]
    [InlineData("short")]
    [InlineData("reversed")]
    public void AcpiPublicationDoesNotTurnInvalidMcfgIntoPresentZero(string defect)
    {
        var good = Table(0xE000_0000, 0, 0, 31);
        byte[][] tables;
        if (defect == "singleConflict")
            tables = [Table((0xE000_0000, 0, 0, 31), (0xD000_0000, 0, 16, 63))];
        else if (defect == "crossConflict")
            tables = [good, Table(0xD000_0000, 0, 16, 63)];
        else if (defect == "checksum")
        {
            good[9] ^= 1;
            tables = [good];
        }
        else if (defect == "short") tables = ["MCFG"u8.ToArray()];
        else tables = [Table(0xE000_0000, 0, 31, 0)];

        var facts = AcpiService.Collect(new Tables(tables), At);
        foreach (string key in new[] { "ac.mcfg.full.count", "ac.mcfg.full.list" })
        {
            var fact = Assert.Single(facts, f => f.Key == key);
            Assert.Equal(FactAvailability.ReadError, fact.Availability);
            Assert.Equal(string.Empty, fact.Value);
            Assert.Null(fact.NumericValue);
            Assert.Contains("MCFG", fact.UnavailableReason);
        }
    }

    [Fact]
    public void AcpiPublicationPreservesActualEmptyTableAndMissingTableDistinction()
    {
        var empty = AcpiService.Collect(new Tables(Table([])), At);
        var count = Assert.Single(empty, f => f.Key == "ac.mcfg.full.count");
        Assert.Equal(FactAvailability.Present, count.Availability);
        Assert.Equal(0d, count.NumericValue);
        Assert.Equal("0", count.Value);

        var absent = AcpiService.Collect(new Tables(), At);
        var absentMcfg = absent.Where(f => f.Key.StartsWith("ac.mcfg.full.", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, absentMcfg.Length);
        Assert.All(absentMcfg,
            f => Assert.Equal(FactAvailability.NotApplicable, f.Availability));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AcpiPublicationIncludesValidMappingsFromAllTables(bool reverse)
    {
        byte[][] tables = [Table(0xE000_0000, 0, 0, 31), Table(0xD000_0000, 0, 32, 63)];
        if (reverse) Array.Reverse(tables);
        var facts = AcpiService.Collect(new Tables(tables), At);
        var count = Assert.Single(facts, f => f.Key == "ac.mcfg.full.count");
        Assert.Equal(FactAvailability.Present, count.Availability);
        Assert.Equal(2d, count.NumericValue);
        string list = Assert.Single(facts, f => f.Key == "ac.mcfg.full.list").Value;
        Assert.Contains("bus 0-31", list);
        Assert.Contains("bus 32-63", list);
    }

    private static void AssertRejectedFact(HardwareFact fact)
    {
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Equal(string.Empty, fact.Value);
        Assert.Null(fact.NumericValue);
        Assert.Contains("ConflictingEcamAllocation", fact.UnavailableReason);
    }

    private static Tables ConflictingSource(bool separateTables, bool reverse)
    {
        var allocations = new (ulong Base, ushort Segment, byte Start, byte End)[]
        {
            (0xE000_0000, 0, 0, 31), (0xD000_0000, 0, 16, 63),
        };
        if (reverse) Array.Reverse(allocations);
        return separateTables
            ? new Tables(allocations.Select(e => Table(e.Base, e.Segment, e.Start, e.End)).ToArray())
            : new Tables(Table(allocations));
    }

    private static byte[] Table(ulong baseAddress, ushort segment, byte start, byte end)
        => Table((baseAddress, segment, start, end));

    private static byte[] Table(params (ulong Base, ushort Segment, byte Start, byte End)[] allocations)
    {
        var bytes = new byte[44 + allocations.Length * 16];
        "MCFG"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)bytes.Length);
        bytes[8] = 1;
        for (int i = 0; i < allocations.Length; i++)
        {
            int offset = 44 + i * 16;
            var entry = allocations[i];
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(offset), entry.Base);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(offset + 8), entry.Segment);
            bytes[offset + 10] = entry.Start;
            bytes[offset + 11] = entry.End;
        }
        bytes[9] = unchecked((byte)-bytes.Sum(b => (int)b));
        return bytes;
    }

    private sealed class Tables(params byte[][] tables) : IAcpiTableSource
    {
        public bool Available => true;
        public string? UnavailableReason => null;
        public IReadOnlyList<byte[]> ReadAll() => tables;
    }

    private sealed class RecordingMmio : IMmioReader
    {
        public bool Available => true;
        public string? UnavailableReason => null;
        public List<(ulong Address, int Length)> Calls { get; } = [];
        public byte[] ReadBlock(ulong physicalAddress, int length)
        {
            Calls.Add((physicalAddress, length));
            return Enumerable.Repeat((byte)0xFF, length).ToArray();
        }
    }

    private sealed class FakePci : IPciConfigReader
    {
        public bool Available => true;
        public string? UnavailableReason => null;
        public int Reads { get; private set; }
        public uint? ReadDword(byte bus, byte device, byte function, uint register)
        {
            Reads++;
            return 0x1234_8086;
        }
    }
}

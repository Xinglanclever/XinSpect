using System.Buffers.Binary;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Original span/consumer APIs; synthetic tables/readers only. No new API is needed for negative control.</summary>
public sealed class McfgPhysicalAliasTruthTests
{
    private static readonly DateTimeOffset At = DateTimeOffset.UnixEpoch;
    private static readonly string[] ConsumerShapes = ["exact", "partial", "shifted", "high-bus", "max-endpoint"];
    private static readonly string[] ParserShapes = [.. ConsumerShapes, "byte-boundary", "chain"];
    private static readonly string[] PositiveShapes =
        ["duplicates", "nested-chain", "same-map-adjacent", "physical-adjacent",
         "same-base-disjoint-segments", "shifted-disjoint", "max-endpoint", "zero-base"];

    public static IEnumerable<object[]> ParserAliasCases()
    {
        foreach (string shape in ParserShapes)
            foreach (bool reverse in new[] { false, true }) yield return [shape, reverse];
    }

    public static IEnumerable<object[]> ConsumerAliasCases()
    {
        foreach (string shape in ConsumerShapes)
            foreach (bool separateTables in new[] { false, true })
                foreach (bool reverse in new[] { false, true }) yield return [shape, separateTables, reverse];
    }

    public static IEnumerable<object[]> ParserPositiveCases()
    {
        foreach (string shape in PositiveShapes)
            foreach (bool reverse in new[] { false, true }) yield return [shape, reverse];
    }

    public static IEnumerable<object[]> PublicationPositiveCases()
    {
        foreach (string shape in PositiveShapes)
            foreach (bool separateTables in new[] { false, true })
                foreach (bool reverse in new[] { false, true }) yield return [shape, separateTables, reverse];
    }

    [Theory]
    [MemberData(nameof(ParserAliasCases))]
    public void PureParserRejectsAliasedPhysicalWindows(string shape, bool reverse)
    {
        var table = Table(Ordered(Alias(shape), reverse));
        var entries = AcpiTable.McfgEntries(table, out string issue);

        Assert.Empty(entries);
        Assert.Equal("AliasedEcamAllocation", issue);
        Assert.Null(AcpiTable.McfgPrimaryEcam(table));
    }

    [Theory]
    [MemberData(nameof(ConsumerAliasCases))]
    public void AerIndependentlyRejectsPhysicalAliasBeforeMmio(string shape, bool separateTables, bool reverse)
    {
        var mmio = new RecordingMmio();
        var facts = EcamAerService.Collect(mmio, Source(Alias(shape), separateTables, reverse), At);

        Assert.Equal(0, mmio.Calls);
        var fact = Assert.Single(facts);
        Assert.Equal("pcieaer.ecam", fact.Key);
        AssertRejected(fact);
    }

    [Theory]
    [MemberData(nameof(ConsumerAliasCases))]
    public void CapabilityIndependentlyRejectsPhysicalAliasBeforeMmio(string shape, bool separateTables, bool reverse)
    {
        var mmio = new RecordingMmio();
        var facts = PciCapabilityFactsService.Collect(mmio, Source(Alias(shape), separateTables, reverse), At);

        Assert.Equal(0, mmio.Calls);
        AssertCapabilityFailure(facts);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void CapabilityRejectsPhysicalAliasBeforeInjectedPageReader(bool separateTables, bool reverse)
    {
        var mmio = new RecordingMmio();
        int pageCalls = 0;
        byte[]? ReadPage(byte bus, byte device, byte function)
        {
            pageCalls++;
            return Enumerable.Repeat((byte)0xFF, 4096).ToArray();
        }
        var facts = PciCapabilityFactsService.Collect(mmio, Source(Alias("exact"), separateTables, reverse), At, ReadPage);

        Assert.Equal(0, pageCalls);
        Assert.Equal(0, mmio.Calls);
        AssertCapabilityFailure(facts);
    }

    [Theory]
    [MemberData(nameof(ConsumerAliasCases))]
    public void ConfigAccessIndependentlyRejectsPhysicalAliasAndRetainsLegacy(string shape, bool separateTables, bool reverse)
    {
        var source = Source(Alias(shape), separateTables, reverse);
        var mmio = new RecordingMmio();
        var legacy = new FakePci();
        var probe = PcieConfigAccessFactsService.Probe(legacy, mmio, source);
        var facts = PcieConfigAccessFactsService.Collect(legacy, mmio, source, probe, At);

        Assert.Equal(0, mmio.Calls);
        Assert.Equal(1, legacy.Reads);
        Assert.Equal(0x1234_8086u, probe.Legacy);
        Assert.Null(probe.Ecam);
        Assert.Equal("AliasedEcamAllocation", probe.EcamValidationIssue);
        Assert.Equal(3, facts.Count);
        foreach (string key in new[] { PcieConfigAccessFactsService.SummaryKey, PcieConfigAccessFactsService.AgreementKey })
        {
            var fact = Assert.Single(facts, f => f.Key == key);
            Assert.Equal(FactAvailability.ReadError, fact.Availability);
            Assert.Null(fact.NumericValue);
            Assert.Contains("AliasedEcamAllocation", fact.UnavailableReason);
            Assert.Contains("0x12348086", fact.Value);
        }
        Assert.Equal(FactAvailability.Present, Assert.Single(facts, f => f.Key == PcieConfigAccessFactsService.BoundaryKey).Availability);
    }

    [Theory]
    [MemberData(nameof(ConsumerAliasCases))]
    public void AcpiPublicationRejectsAliasWithoutPresentZero(string shape, bool separateTables, bool reverse)
    {
        var facts = AcpiService.Collect(Source(Alias(shape), separateTables, reverse), At);
        foreach (string key in new[] { "ac.mcfg.full.count", "ac.mcfg.full.list" })
            AssertRejected(Assert.Single(facts, f => f.Key == key));
    }

    [Theory]
    [MemberData(nameof(ParserPositiveCases))]
    public void PureParserPreservesDuplicatesAdjacentAndNonAliasedWindows(string shape, bool reverse)
    {
        var expected = Ordered(Positive(shape), reverse);
        var entries = AcpiTable.McfgEntries(Table(expected), out string issue);

        Assert.Equal(string.Empty, issue);
        Assert.Equal(expected.Length, entries.Count);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i].Base, entries[i].Base);
            Assert.Equal(expected[i].Segment, entries[i].SegmentGroup);
            Assert.Equal(expected[i].Start, entries[i].StartBus);
            Assert.Equal(expected[i].End, entries[i].EndBus);
        }
    }

    [Theory]
    [MemberData(nameof(PublicationPositiveCases))]
    public void AcpiPublicationRetainsOriginalDescriptorCountAfterNormalization(string shape, bool separateTables, bool reverse)
    {
        var expected = Positive(shape);
        var facts = AcpiService.Collect(Source(expected, separateTables, reverse), At);
        var count = Assert.Single(facts, f => f.Key == "ac.mcfg.full.count");

        Assert.Equal(FactAvailability.Present, count.Availability);
        Assert.Equal((double)expected.Length, count.NumericValue);
        Assert.Equal(FactAvailability.Present, Assert.Single(facts, f => f.Key == "ac.mcfg.full.list").Availability);
    }

    [Fact]
    public void NormalizationDoesNotMutateSuppliedTableBytes()
    {
        var table = Table(Positive("nested-chain"));
        var before = table.ToArray();
        var entries = AcpiTable.McfgEntries(table, out string issue);

        Assert.Equal(string.Empty, issue);
        Assert.Equal(4, entries.Count);
        Assert.Equal(before, table);
    }

    private static void AssertCapabilityFailure(IReadOnlyList<HardwareFact> facts)
    {
        string[] keys =
        [
            "sb.pci.cap.count", "sb.pci.cap.summary", "sb.pci.vf.summary", "sb.pci.acs.summary",
            "sb.pci.l1sub.summary", "sb.pci.dpc.summary", "sb.pci.vc.summary",
            "sb.pcieaer.full.summary", "sb.pci.rev.known",
        ];
        Assert.Equal(keys.Length, facts.Count);
        foreach (string key in keys) AssertRejected(Assert.Single(facts, f => f.Key == key));
    }

    private static void AssertRejected(HardwareFact fact)
    {
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Equal(string.Empty, fact.Value);
        Assert.Null(fact.NumericValue);
        Assert.Contains("AliasedEcamAllocation", fact.UnavailableReason);
    }

    private static (ulong Base, ushort Segment, byte Start, byte End)[] Alias(string shape) => shape switch
    {
        "exact" => [(0xE000_0000, 0, 0, 31), (0xE000_0000, 1, 0, 31)],
        "partial" => [(0xE000_0000, 0, 0, 31), (0xE100_0000, 1, 0, 31)],
        "shifted" => [(0xE000_0000, 0, 0, 0), (0xDFF0_0000, 0, 1, 1)],
        "byte-boundary" => [(0xE000_0000, 0, 0, 0), (0xE00F_FFFF, 1, 0, 0)],
        "high-bus" => [(0xC000_0000, 0, 0, 0), (0xD010_0000, 0, 255, 255), (0xE000_0000, 1, 0, 0)],
        "max-endpoint" => [(0xE000_0000, 0, 0, 0), (0xFFFF_FFFF_F000_0000, 0, 255, 255), (0xFFFF_FFFF_FFF0_0000, 1, 0, 0)],
        "chain" => [(0xE000_0000, 0, 0, 7), (0xE000_0000, 0, 4, 9), (0xE090_0000, 1, 0, 0)],
        _ => throw new ArgumentOutOfRangeException(nameof(shape)),
    };

    private static (ulong Base, ushort Segment, byte Start, byte End)[] Positive(string shape) => shape switch
    {
        "duplicates" => [(0xE000_0000, 0, 0, 31), (0xE000_0000, 0, 0, 31), (0xE000_0000, 0, 0, 31)],
        "nested-chain" => [(0xE000_0000, 0, 0, 7), (0xE000_0000, 0, 4, 9), (0xE000_0000, 0, 5, 6), (0xE000_0000, 0, 0, 7)],
        "same-map-adjacent" => [(0xE000_0000, 0, 0, 0), (0xE000_0000, 0, 1, 1)],
        "physical-adjacent" => [(0xE000_0000, 0, 0, 0), (0xE010_0000, 1, 0, 0)],
        "same-base-disjoint-segments" => [(0xE000_0000, 0, 0, 0), (0xE000_0000, 1, 1, 1)],
        "shifted-disjoint" => [(0xE000_0000, 0, 0, 0), (0xDFF0_0000, 0, 2, 2)],
        "max-endpoint" => [(0xE000_0000, 0, 0, 0), (0xFFFF_FFFF_F000_0000, 1, 255, 255)],
        "zero-base" => [(0, 0, 0, 255), (0xE000_0000, 0, 0, 31), (0, 1, 0, 255)],
        _ => throw new ArgumentOutOfRangeException(nameof(shape)),
    };

    private static (ulong Base, ushort Segment, byte Start, byte End)[] Ordered(
        (ulong Base, ushort Segment, byte Start, byte End)[] entries, bool reverse)
    {
        if (reverse) Array.Reverse(entries);
        return entries;
    }

    private static Tables Source((ulong Base, ushort Segment, byte Start, byte End)[] entries, bool separateTables, bool reverse)
    {
        entries = Ordered(entries, reverse);
        return separateTables ? new Tables(entries.Select(e => Table(e)).ToArray()) : new Tables(Table(entries));
    }

    private static byte[] Table(params (ulong Base, ushort Segment, byte Start, byte End)[] entries)
    {
        var bytes = new byte[44 + 16 * entries.Length];
        "MCFG"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)bytes.Length);
        bytes[8] = 1;
        for (int i = 0; i < entries.Length; i++)
        {
            int offset = 44 + 16 * i;
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(offset), entries[i].Base);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(offset + 8), entries[i].Segment);
            bytes[offset + 10] = entries[i].Start;
            bytes[offset + 11] = entries[i].End;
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
        public int Calls { get; private set; }
        public byte[] ReadBlock(ulong address, int length)
        {
            if (++Calls > 8192) throw new InvalidOperationException("Synthetic MMIO call budget exceeded");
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

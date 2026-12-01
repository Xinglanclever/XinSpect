using System.Collections;
using System.Buffers.Binary;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Separate budget-policy regressions, all through original span/consumer APIs.</summary>
public sealed class McfgAuthorizationBudgetTruthTests
{
    private static readonly DateTimeOffset At = DateTimeOffset.UnixEpoch;
    private const int AllocationLimit = 4096; // Deliberate documented product policy, not a PCI maximum.

    [Theory]
    [InlineData(4096, true)]
    [InlineData(4097, false)]
    public void SingleTableAllocationBoundary(int count, bool valid)
    {
        var entries = AcpiTable.McfgEntries(Table(count), out string issue);
        Assert.Equal(valid ? count : 0, entries.Count);
        Assert.Equal(valid ? string.Empty : "McfgAllocationLimitExceeded", issue);
    }

    [Fact]
    public void AllocationBudgetIsCheckedBeforeChecksumWork()
    {
        var bytes = Table(AllocationLimit + 1);
        bytes[9] ^= 1;
        Assert.Empty(AcpiTable.McfgEntries(bytes, out string issue));
        Assert.Equal("McfgAllocationLimitExceeded", issue);
    }

    [Fact]
    public void BytesOutsideDeclaredMcfgDoNotConsumeAllocationBudget()
    {
        var declared = Table(1);
        var bytes = new byte[44 + 16 * (AllocationLimit + 1)];
        declared.CopyTo(bytes, 0);
        Array.Fill(bytes, (byte)0xFF, declared.Length, bytes.Length - declared.Length);
        Assert.Single(AcpiTable.McfgEntries(bytes, out string issue));
        Assert.Equal(string.Empty, issue);
    }

    [Fact]
    public void AcpiAggregateAcceptsExactly4096OriginalDescriptors()
    {
        var facts = AcpiService.Collect(new Tables(Table(2048), Table(2048)), At);
        var count = Assert.Single(facts, f => f.Key == "ac.mcfg.full.count");
        Assert.Equal(FactAvailability.Present, count.Availability);
        Assert.Equal(4096d, count.NumericValue);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AerIndependentlyRejectsAllocationBudgetBeforeMmio(bool separateTables)
    {
        var mmio = new RecordingMmio();
        var facts = EcamAerService.Collect(mmio, OverAllocationBudget(separateTables), At);
        Assert.Equal(0, mmio.Calls);
        var fact = Assert.Single(facts);
        Assert.Equal("pcieaer.ecam", fact.Key);
        AssertFailure(fact, "McfgAllocationLimitExceeded");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CapabilityIndependentlyRejectsAllocationBudgetBeforeMmio(bool separateTables)
    {
        var mmio = new RecordingMmio();
        var facts = PciCapabilityFactsService.Collect(mmio, OverAllocationBudget(separateTables), At);
        Assert.Equal(0, mmio.Calls);
        string[] keys =
        [
            "sb.pci.cap.count", "sb.pci.cap.summary", "sb.pci.vf.summary", "sb.pci.acs.summary",
            "sb.pci.l1sub.summary", "sb.pci.dpc.summary", "sb.pci.vc.summary",
            "sb.pcieaer.full.summary", "sb.pci.rev.known",
        ];
        Assert.Equal(keys.Length, facts.Count);
        foreach (string key in keys) AssertFailure(Assert.Single(facts, f => f.Key == key), "McfgAllocationLimitExceeded");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConfigAccessIndependentlyRejectsAllocationBudgetAndRetainsLegacy(bool separateTables)
    {
        var source = OverAllocationBudget(separateTables);
        var legacy = new FakePci();
        var mmio = new RecordingMmio();
        var probe = PcieConfigAccessFactsService.Probe(legacy, mmio, source);
        var facts = PcieConfigAccessFactsService.Collect(legacy, mmio, source, probe, At);
        Assert.Equal(0, mmio.Calls);
        Assert.Equal(1, legacy.Reads);
        Assert.Equal(0x1234_8086u, probe.Legacy);
        Assert.Null(probe.Ecam);
        Assert.Equal("McfgAllocationLimitExceeded", probe.EcamValidationIssue);
        Assert.Equal(3, facts.Count);
        foreach (string key in new[] { PcieConfigAccessFactsService.SummaryKey, PcieConfigAccessFactsService.AgreementKey })
        {
            var fact = Assert.Single(facts, f => f.Key == key);
            Assert.Equal(FactAvailability.ReadError, fact.Availability);
            Assert.Null(fact.NumericValue);
            Assert.Contains("McfgAllocationLimitExceeded", fact.UnavailableReason);
            Assert.Contains("0x12348086", fact.Value);
        }
        Assert.Equal(FactAvailability.Present, Assert.Single(facts, f => f.Key == PcieConfigAccessFactsService.BoundaryKey).Availability);
    }

    [Fact]
    public void AggregateAcceptsExactly4096TablesWithoutPerformingMmio()
    {
        var source = new CountingTables(4096);
        var mmio = new RecordingMmio { Available = false };
        var facts = EcamAerService.Collect(mmio, source, At);
        Assert.Equal(4096, source.Visits);
        Assert.Equal(0, mmio.Calls);
        Assert.Equal(FactAvailability.Present, Assert.Single(facts, f => f.Key == "pcieaer.ecam").Availability);
        Assert.Equal(FactAvailability.InsufficientPrivilege, Assert.Single(facts, f => f.Key == "pcieaer.scan").Availability);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AggregateStopsAt4097thTableIncludingNonMcfg(bool unrelatedTables)
    {
        var source = new CountingTables(4098, unrelatedTables);
        var mmio = new RecordingMmio();
        var facts = EcamAerService.Collect(mmio, source, At);
        Assert.Equal(4097, source.Visits);
        Assert.Equal(0, mmio.Calls);
        AssertFailure(Assert.Single(facts), "McfgTableLimitExceeded");
    }

    private static Tables OverAllocationBudget(bool separateTables) => separateTables
        ? new Tables(Table(2048), Table(2049)) : new Tables(Table(AllocationLimit + 1));

    private static void AssertFailure(HardwareFact fact, string issue)
    {
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Equal(string.Empty, fact.Value);
        Assert.Null(fact.NumericValue);
        Assert.Contains(issue, fact.UnavailableReason);
    }

    private static byte[] Table(int count)
    {
        var bytes = new byte[44 + 16 * count];
        "MCFG"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)bytes.Length);
        bytes[8] = 1;
        for (int i = 0; i < count; i++)
        {
            // Exact duplicates intentionally exercise the descriptor budget, not aliases.
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(44 + 16 * i), 0xE000_0000);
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

    private sealed class CountingTables(int count, bool unrelatedTables = false) : IAcpiTableSource, IReadOnlyList<byte[]>
    {
        private readonly byte[] _first = Table(1);
        private readonly byte[] _remaining = unrelatedTables ? "TEST"u8.ToArray() : Table(0);
        public bool Available => true;
        public string? UnavailableReason => null;
        public int Visits { get; private set; }
        public int Count => count;
        public byte[] this[int index] => index >= 0 && index < count
            ? index == 0 ? _first : _remaining : throw new ArgumentOutOfRangeException(nameof(index));
        public IReadOnlyList<byte[]> ReadAll() => this;
        public IEnumerator<byte[]> GetEnumerator()
        {
            for (int i = 0; i < count; i++)
            {
                if (++Visits > 4097) throw new InvalidOperationException("Synthetic table-visit budget exceeded");
                yield return this[i];
            }
        }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class RecordingMmio : IMmioReader
    {
        public bool Available { get; init; } = true;
        public string? UnavailableReason => Available ? null : "Synthetic backend unavailable";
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

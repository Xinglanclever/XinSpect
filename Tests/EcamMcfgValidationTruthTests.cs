using System.Buffers.Binary;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Original public APIs and synthetic readers only, so the same tests compile against the literal pre-fix parser.</summary>
public sealed class EcamMcfgValidationTruthTests
{
    private const ulong Base = 0xE000_0000;
    private static readonly DateTimeOffset At = DateTimeOffset.UnixEpoch;

    [Theory]
    [InlineData("checksum")]
    [InlineData("declared-zero")]
    [InlineData("declared-header-only")]
    [InlineData("declared-short-prefix")]
    [InlineData("declared-partial-entry")]
    [InlineData("declared-extra-byte")]
    [InlineData("declared-truncated-entry")]
    [InlineData("declared-uint-max")]
    [InlineData("reversed-buses")]
    [InlineData("address-start-overflow")]
    [InlineData("address-end-overflow")]
    [InlineData("later-invalid-entry")]
    public void MalformedMcfg_RejectsEntireTableAndPrimary(string defect)
    {
        byte[] table = Malformed(defect);

        Assert.Empty(AcpiTable.McfgEntries(table));
        Assert.Null(AcpiTable.McfgPrimaryEcam(table));
    }

    [Theory]
    [InlineData("checksum")]
    [InlineData("declared-zero")]
    [InlineData("declared-truncated-entry")]
    [InlineData("reversed-buses")]
    [InlineData("address-end-overflow")]
    [InlineData("later-invalid-entry")]
    public void MalformedMcfg_ProductionAerNeverBindsOrReadsAndNeverPublishesPresentBase(string defect)
    {
        var reader = new RecordingMmio();
        var facts = EcamAerService.Collect(reader, new Tables(Malformed(defect)), At);

        Assert.Empty(reader.Calls);
        Assert.DoesNotContain(facts, f => f.Key == "pcieaer.ecam" && f.Availability == FactAvailability.Present);
        Assert.DoesNotContain(facts, f => f.Key.StartsWith("pcieaer.aer.", StringComparison.Ordinal));
        Assert.DoesNotContain(facts, f => f.Key == "pcieaer.scan" && f.Availability == FactAvailability.Present);
    }

    [Fact]
    public void BytesBeyondDeclaredTable_AreNotAdditionalEntriesOrChecksumInput()
    {
        byte[] declared = Table((Base, (ushort)0, (byte)0, (byte)255));
        byte[] supplied = new byte[declared.Length + 16];
        declared.CopyTo(supplied, 0);
        // These are outside the ACPI table and deliberately corrupt as an allocation/checksum.
        Array.Fill(supplied, (byte)0xFF, declared.Length, 16);

        var only = Assert.Single(AcpiTable.McfgEntries(supplied));
        Assert.Equal(Base, only.Base);
        Assert.Equal((byte)255, only.EndBus);
    }

    [Fact]
    public void DeclaredEmptyTable_IgnoresPlausibleEntryOutsideItsLength()
    {
        byte[] table = Table((Base, (ushort)0, (byte)0, (byte)255));
        BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(4), 44);
        Seal(table, 44);

        Assert.Empty(AcpiTable.McfgEntries(table));
        Assert.Null(AcpiTable.McfgPrimaryEcam(table));
    }

    [Fact]
    public void ValidHighBusRange_UsesBusZeroBasedAddressAndFiniteBudget()
    {
        byte[] table = Table((Base, (ushort)0, (byte)255, (byte)255));
        var reader = new RecordingMmio();

        var facts = EcamAerService.Collect(reader, new Tables(table), At);

        Assert.Equal(256, reader.Calls.Count);
        Assert.Equal(Base + 0x0FF0_0000UL, reader.Calls[0].Address);
        Assert.Equal(Base + 0x0FFF_F000UL, reader.Calls[^1].Address);
        Assert.All(reader.Calls, c => Assert.Equal(16, c.Length));
        Assert.Equal(FactAvailability.Present, Assert.Single(facts, f => f.Key == "pcieaer.scan").Availability);
    }

    [Fact]
    public void ValidWindowEndingExactlyAtUlongMax_IsNotRejectedAsOverflow()
    {
        byte[] table = Table((0xFFFF_FFFF_F000_0000UL, (ushort)0, (byte)255, (byte)255));

        var entry = Assert.Single(AcpiTable.McfgEntries(table));
        Assert.Equal(0xFFFF_FFFF_F000_0000UL, entry.Base);
        Assert.Equal((byte)255, entry.StartBus);
    }

    [Fact]
    public void DistinctBusRangesInSameSegment_AreRetainedWithoutInventingBusZeroCoverage()
    {
        byte[] table = Table((Base, (ushort)7, (byte)32, (byte)63),
            (0xC000_0000UL, (ushort)7, (byte)128, (byte)159));

        var entries = AcpiTable.McfgEntries(table);

        Assert.Equal(2, entries.Count);
        Assert.All(entries, e => Assert.Equal((ushort)7, e.SegmentGroup));
        Assert.Equal((byte)32, entries[0].StartBus);
        Assert.Equal((byte)63, entries[0].EndBus);
        Assert.Equal((byte)128, entries[1].StartBus);
        Assert.Equal((byte)159, entries[1].EndBus);
    }

    [Fact]
    public void ReservedFieldsAndLaterCompatibleRevision_AreIgnoredAfterChecksumValidation()
    {
        byte[] table = Table((Base, (ushort)0, (byte)0, (byte)255));
        table[8] = 2;
        table[36] = 0xA5;
        table[56] = 0x5A;
        Seal(table, table.Length);

        Assert.Equal(Base, Assert.Single(AcpiTable.McfgEntries(table)).Base);
    }

    private static byte[] Malformed(string defect)
    {
        byte[] table = defect == "later-invalid-entry"
            ? Table((Base, (ushort)0, (byte)0, (byte)0), (0xC000_0000UL, (ushort)1, (byte)9, (byte)8))
            : Table((Base, (ushort)0, (byte)0, (byte)0));
        switch (defect)
        {
            case "checksum": table[10] ^= 1; return table;
            case "declared-zero": BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(4), 0); break;
            case "declared-header-only": BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(4), 36); break;
            case "declared-short-prefix": BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(4), 43); break;
            case "declared-partial-entry": BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(4), 59); break;
            case "declared-extra-byte": Array.Resize(ref table, 61); BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(4), 61); break;
            case "declared-truncated-entry": BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(4), 76); break;
            case "declared-uint-max": BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(4), uint.MaxValue); break;
            case "reversed-buses": table[54] = 255; table[55] = 0; break;
            case "address-start-overflow": BinaryPrimitives.WriteUInt64LittleEndian(table.AsSpan(44), ulong.MaxValue - 0xFFF); table[54] = table[55] = 1; break;
            // The initial page fits, but later functions on this declared bus cannot fit.
            case "address-end-overflow": BinaryPrimitives.WriteUInt64LittleEndian(table.AsSpan(44), ulong.MaxValue - 0xFFF); break;
            case "later-invalid-entry": break;
            default: throw new ArgumentOutOfRangeException(nameof(defect));
        }
        // Keep every non-checksum defect checksum-valid wherever its declared bytes exist.
        uint declared = BinaryPrimitives.ReadUInt32LittleEndian(table.AsSpan(4));
        Seal(table, declared >= 10 && declared <= table.Length ? (int)declared : table.Length);
        return table;
    }

    private static byte[] Table(params (ulong Base, ushort Segment, byte Start, byte End)[] entries)
    {
        var table = new byte[44 + 16 * entries.Length];
        "MCFG"u8.CopyTo(table);
        BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(4), (uint)table.Length);
        table[8] = 1;
        for (int i = 0; i < entries.Length; i++)
        {
            int offset = 44 + i * 16;
            BinaryPrimitives.WriteUInt64LittleEndian(table.AsSpan(offset), entries[i].Base);
            BinaryPrimitives.WriteUInt16LittleEndian(table.AsSpan(offset + 8), entries[i].Segment);
            table[offset + 10] = entries[i].Start;
            table[offset + 11] = entries[i].End;
        }
        Seal(table, table.Length);
        return table;
    }

    private static void Seal(byte[] table, int length)
    {
        table[9] = 0;
        int sum = 0;
        for (int i = 0; i < length; i++) sum += table[i];
        table[9] = unchecked((byte)-sum);
    }

    private sealed class Tables(byte[] table) : IAcpiTableSource
    {
        public bool Available => true;
        public string? UnavailableReason => null;
        public IReadOnlyList<byte[]> ReadAll() => [table];
    }

    private sealed class RecordingMmio : IMmioReader
    {
        public bool Available => true;
        public string? UnavailableReason => null;
        public List<(ulong Address, int Length)> Calls { get; } = [];
        public byte[] ReadBlock(ulong physicalAddress, int length)
        {
            if (Calls.Count >= 8192) throw new InvalidOperationException("Synthetic ECAM read budget exceeded.");
            Calls.Add((physicalAddress, length));
            return Enumerable.Repeat((byte)0xFF, length).ToArray();
        }
    }
}

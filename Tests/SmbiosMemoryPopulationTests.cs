using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Xunit;

namespace XinSpect.Tests;

// Synthetic raw SMBIOS -> actual parser -> From -> MachineVerdict Build/VerifyEngine.
// Never calls FromLive, firmware, WMI, a native provider or an external process.
public class SmbiosMemoryPopulationTests
{
    private static readonly DateTime At = DateTime.UnixEpoch;

    [Theory]
    [InlineData(0x15)]
    [InlineData(0x1B)]
    public void LegalEarlyAndLaterPrefixesRetainCapacityAndEccEvidence(int length)
    {
        var facts = Facts(Array16(), Dimm(length));
        Assert.Equal(1d, facts.Num(FactId.DimmCount));
        Assert.Equal(8192d, facts.Num(FactId.DimmSizeTotalMiB));
        Assert.Equal(1d, facts.Num(FactId.MemEccBitsPresent));
        Assert.False(facts.Has(FactId.DimmSpeedMts));
        Assert.False(facts.Has(FactId.DimmConfiguredMts));
        Assert.False(facts.Has(FactId.DimmManufacturers));
        Assert.False(facts.Has(FactId.DimmSerials));
        Assert.False(facts.Has(FactId.DimmPartNumbers));
        Assert.Equal(VerifyVerdict.Unread, Rule(facts, "R-MEM-01").Verdict);
        Assert.Equal(VerifyVerdict.Unread, Rule(facts, "R-MEM-02").Verdict);
        Assert.Equal(VerifyVerdict.Match, Rule(facts, "R-MEM-04").Verdict);
        Assert.Equal(VerifyVerdict.Match, Rule(facts, "R-MEM-05").Verdict);
        Assert.All(facts.All, f =>
        {
            Assert.Equal(FactSource.Smbios, f.Source);
            Assert.Equal(FactTrust.FirmwareReported, f.Trust);
            Assert.Equal(At, f.ReadAt);
            Assert.False(f.NeedsAdmin);
            Assert.True(FactCatalog.Covers(f.Id));
        });
    }

    [Fact]
    public void EarlyModuleDoesNotTurnMissingIdentityIntoMixedModuleEvidence()
    {
        var facts = Facts(Array16(), Dimm(0x15),
            Dimm(0x1B, size: 4096, handle: 0x1701, identity: true, speed: 3200));
        Assert.Equal(2d, facts.Num(FactId.DimmCount));
        Assert.Equal(12288d, facts.Num(FactId.DimmSizeTotalMiB));
        Assert.False(facts.Has(FactId.DimmManufacturers));
        Assert.False(facts.Has(FactId.DimmSerials));
        Assert.False(facts.Has(FactId.DimmPartNumbers));
        Assert.Equal(VerifyVerdict.Unread, Rule(facts, "R-MEM-01").Verdict);
        Assert.Equal(VerifyVerdict.Unread, Rule(facts, "R-MEM-02").Verdict);
        Assert.Equal(3200d, facts.Num(FactId.DimmSpeedMts));
        Assert.False(facts.Has(FactId.DimmConfiguredMts));
        Assert.Equal(VerifyVerdict.Match, Rule(facts, "R-MEM-04").Verdict);
    }

    [Theory]
    [InlineData(0x15, false, false, false, false, false)]
    [InlineData(0x16, false, false, false, false, false)]
    [InlineData(0x17, true, false, false, false, false)]
    [InlineData(0x18, true, true, false, false, false)]
    [InlineData(0x19, true, true, true, false, false)]
    [InlineData(0x1A, true, true, true, false, false)]
    [InlineData(0x1B, true, true, true, true, false)]
    [InlineData(0x21, true, true, true, true, false)]
    [InlineData(0x22, true, true, true, true, true)]
    public void OptionalFieldsCheckTheirOwnCompleteWidths(int length, bool rated,
        bool maker, bool serial, bool part, bool configured)
    {
        var facts = Facts(Array16(), Dimm(length, identity: true, speed: 3200, configured: 3000));
        Assert.Equal(1d, facts.Num(FactId.DimmCount));
        Assert.Equal(8192d, facts.Num(FactId.DimmSizeTotalMiB));
        Assert.Equal(rated, facts.Has(FactId.DimmSpeedMts));
        if (rated) Assert.Equal(3200d, facts.Num(FactId.DimmSpeedMts));
        Assert.Equal(configured, facts.Has(FactId.DimmConfiguredMts));
        if (configured) Assert.Equal(3000d, facts.Num(FactId.DimmConfiguredMts));
        Assert.Equal(maker, facts.Has(FactId.DimmManufacturers));
        Assert.Equal(serial, facts.Has(FactId.DimmSerials));
        Assert.Equal(part, facts.Has(FactId.DimmPartNumbers));
        Assert.Equal(maker ? "Maker" : null, facts.Text(FactId.DimmManufacturers));
        Assert.Equal(serial ? "SYNTHETIC-SERIAL" : null, facts.Text(FactId.DimmSerials));
        Assert.Equal(part ? "PN" : null, facts.Text(FactId.DimmPartNumbers));
        Assert.Equal(VerifyVerdict.Match, Rule(facts, "R-MEM-04").Verdict);
    }

    [Theory]
    [InlineData(0x1B, 0xFFFF, 0u)]
    [InlineData(0x1B, 0x7FFF, 0u)]
    [InlineData(0x1F, 0x7FFF, 0u)]
    [InlineData(0x20, 0x7FFF, 0u)]
    [InlineData(0x20, 0x7FFF, 0x80000000u)]
    [InlineData(0x15, 0x8000, 0u)]
    public void UnresolvedCapacityCannotPublishKnownSubsetAsComplete(int length, int size, uint extended)
    {
        var facts = Facts(Array16(),
            Dimm(0x22, totalWidth: 64, identity: true, speed: 3600, configured: 3200),
            Dimm(length, size: (ushort)size, handle: 0x1701, totalWidth: 0xFFFF,
                dataWidth: 0xFFFF, extended: extended));
        AssertNoPopulation(facts);
        Assert.Equal(32768d, facts.Num(FactId.ArrayMaxCapacityMiB));
        Assert.Equal(2d, facts.Num(FactId.ArraySlotCount));
        Assert.Equal("Maker", facts.Text(FactId.DimmManufacturers));
        Assert.Contains("容量母集合未完整", facts.Get(FactId.DimmManufacturers)!.Method);
        Assert.Equal(3600d, facts.Num(FactId.DimmSpeedMts));
        Assert.Equal(3200d, facts.Num(FactId.DimmConfiguredMts));
        Assert.False(facts.Has(FactId.MemEccBitsPresent));
        var array = Rule(facts, "R-MEM-04");
        Assert.Equal(VerifyVerdict.Unread, array.Verdict);
        Assert.Contains(FactCatalog.Name(FactId.DimmCount), array.Explanation);
        Assert.Contains(FactCatalog.Name(FactId.DimmSizeTotalMiB), array.Explanation);
        Assert.Equal(VerifyVerdict.Unread, Rule(facts, "R-MEM-05").Verdict);
    }

    [Theory]
    [InlineData(0xFFFF)]
    [InlineData(0x7FFF)]
    public void AllUnknownDevicesDoNotInventZeroPopulation(int size)
    {
        var facts = Facts(Array16(), Dimm(0x1B, size: (ushort)size));
        AssertNoPopulation(facts);
        Assert.False(facts.Has(FactId.DimmManufacturers));
        Assert.False(facts.Has(FactId.MemEccBitsPresent));
        Assert.Equal(VerifyVerdict.Unread, Rule(facts, "R-MEM-04").Verdict);
    }

    [Fact]
    public void KnownEmptySlotDoesNotPoisonCompleteInstalledPopulation()
    {
        var facts = Facts(Array16(), Dimm(0x15), Dimm(0x22, size: 0, handle: 0x1701,
            speed: 6400, configured: 6200, identity: true));
        Assert.Equal(1d, facts.Num(FactId.DimmCount));
        Assert.Equal(8192d, facts.Num(FactId.DimmSizeTotalMiB));
        Assert.False(facts.Has(FactId.DimmPartNumbers));
        Assert.False(facts.Has(FactId.DimmSpeedMts));
        Assert.False(facts.Has(FactId.DimmConfiguredMts));
        Assert.Equal(VerifyVerdict.Match, Rule(facts, "R-MEM-04").Verdict);
    }

    [Fact]
    public void AllKnownEmptySlotsRetainExistingFactOmission()
    {
        var facts = Facts(Array16(), Dimm(0x15, size: 0), Dimm(0x1B, size: 0, handle: 0x1701));
        AssertNoPopulation(facts);
        Assert.False(facts.Has(FactId.DimmPartNumbers));
        Assert.False(facts.Has(FactId.MemEccBitsPresent));
        Assert.Equal(VerifyVerdict.Unread, Rule(facts, "R-MEM-04").Verdict);
    }

    [Theory]
    [InlineData(0x04)]
    [InlineData(0x0D)]
    [InlineData(0x14)]
    public void MalformedShortPrefixCannotCertifyCompletePopulation(int length)
    {
        var facts = Facts(Array16(), Dimm(0x15), Dimm(length, handle: 0x1701));
        AssertNoPopulation(facts);
        Assert.Equal(VerifyVerdict.Unread, Rule(facts, "R-MEM-04").Verdict);
    }

    [Theory]
    [InlineData(0x15, 8192, 0u, 8192d)]
    [InlineData(0x15, 0x8400, 0u, 1d)]
    [InlineData(0x20, 0x7FFF, 65536u, 65536d)]
    [InlineData(0x20, 0x7FFF, 0x80010000u, 65536d)]
    public void KnownMbKbAndExtendedSizesKeepTheirUnitsAndReservedBitMask(
        int length, int size, uint extended, double expectedMiB)
    {
        var facts = Facts(Array16(maximumMiB: 1048576),
            Dimm(length, size: (ushort)size, extended: extended));
        Assert.Equal(1d, facts.Num(FactId.DimmCount));
        Assert.Equal(expectedMiB, facts.Num(FactId.DimmSizeTotalMiB));
        Assert.Equal(VerifyVerdict.Match, Rule(facts, "R-MEM-04").Verdict);
    }

    [Theory]
    [InlineData(8192u, 2)]
    [InlineData(32768u, 1)]
    public void FullyKnownPopulationStillReachesCapacityAndSlotConflicts(uint maximumMiB, int slots)
    {
        var facts = Facts(Array16(maximumMiB, (ushort)slots), Dimm(0x15), Dimm(0x1B, handle: 0x1701));
        Assert.Equal(2d, facts.Num(FactId.DimmCount));
        Assert.Equal(16384d, facts.Num(FactId.DimmSizeTotalMiB));
        Assert.Equal(VerifyVerdict.Conflict, Rule(facts, "R-MEM-04").Verdict);
    }

    [Fact]
    public void KnownPositiveEccEvidenceSurvivesUnresolvedPopulation()
    {
        var facts = Facts(Array16(), Dimm(0x15), Dimm(0x1B, size: 0xFFFF, handle: 0x1701));
        AssertNoPopulation(facts);
        Assert.Equal(1d, facts.Num(FactId.MemEccBitsPresent));
        Assert.Equal(VerifyVerdict.Unread, Rule(facts, "R-MEM-04").Verdict);
        Assert.Equal(VerifyVerdict.Match, Rule(facts, "R-MEM-05").Verdict);
    }

    [Theory]
    [InlineData(72, 0xFFFF, 1)]
    [InlineData(64, 0xFFFF, -1)]
    [InlineData(64, 64, 0)]
    public void ExistingKnownPopulationEccPartialCoveragePolicyIsPreserved(int firstWidth, int secondWidth, int bits)
    {
        var facts = Facts(Array16(), Dimm(0x15, totalWidth: (ushort)firstWidth),
            Dimm(0x1B, handle: 0x1701, totalWidth: (ushort)secondWidth,
                dataWidth: secondWidth == 0xFFFF ? (ushort)0xFFFF : (ushort)64));
        if (bits < 0) Assert.False(facts.Has(FactId.MemEccBitsPresent));
        else Assert.Equal((double)bits, facts.Num(FactId.MemEccBitsPresent));
        Assert.Equal(VerifyVerdict.Match, Rule(facts, "R-MEM-04").Verdict);
        Assert.Equal(bits < 0 ? VerifyVerdict.Unread : bits == 0 ? VerifyVerdict.Conflict : VerifyVerdict.Match,
            Rule(facts, "R-MEM-05").Verdict);
    }

    [Fact]
    public void SpeedPolicyStillTakesMaximumAmongSuppliedKnownModules()
    {
        var facts = Facts(Array16(slots: 4), Dimm(0x15),
            Dimm(0x22, handle: 0x1701, speed: 3200, configured: 3000),
            Dimm(0x22, handle: 0x1702, speed: 3600, configured: 2800));
        Assert.Equal(3d, facts.Num(FactId.DimmCount));
        Assert.Equal(24576d, facts.Num(FactId.DimmSizeTotalMiB));
        Assert.Equal(3600d, facts.Num(FactId.DimmSpeedMts));
        Assert.Equal(3000d, facts.Num(FactId.DimmConfiguredMts));
        Assert.Equal(VerifyVerdict.Match, Rule(facts, "R-MEM-04").Verdict);
    }

    [Fact]
    public void TwoLegacyModulesWithoutSerialsRemainUnreadInsteadOfDuplicateConflict()
    {
        var facts = Facts(Array16(), Dimm(0x15), Dimm(0x15, handle: 0x1701));
        Assert.Equal(2d, facts.Num(FactId.DimmCount));
        Assert.Equal(16384d, facts.Num(FactId.DimmSizeTotalMiB));
        Assert.False(facts.Has(FactId.DimmSerials));
        Assert.Equal(VerifyVerdict.Unread, Rule(facts, "R-MEM-01").Verdict);
        Assert.Equal(VerifyVerdict.Unread, Rule(facts, "R-MEM-02").Verdict);
        Assert.Equal(VerifyVerdict.Match, Rule(facts, "R-MEM-04").Verdict);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingStringValuesAndInvalidIndicesDoNotBecomeIdentity(bool invalidIndex)
    {
        var device = Dimm(0x1B, identity: true, blankIdentity: !invalidIndex);
        if (invalidIndex)
        {
            device[0x17] = 0x7F; device[0x18] = 0x7F; device[0x1A] = 0x7F;
        }
        var facts = Facts(Array16(), device);
        Assert.Equal(1d, facts.Num(FactId.DimmCount));
        Assert.False(facts.Has(FactId.DimmManufacturers));
        Assert.False(facts.Has(FactId.DimmPartNumbers));
        Assert.False(facts.Has(FactId.DimmSerials));
        Assert.Equal(VerifyVerdict.Unread, Rule(facts, "R-MEM-01").Verdict);
        Assert.Equal(VerifyVerdict.Unread, Rule(facts, "R-MEM-02").Verdict);
    }

    [Theory]
    [InlineData("SYNTHETIC-SERIAL", false)]
    [InlineData("00000000", true)]
    [InlineData("FFFFFFFF", true)]
    public void FullySuppliedIdentityKeepsLiteralSerialSemantics(string serial, bool bogus)
    {
        var facts = Facts(Array16(), Dimm(0x1B, identity: true, serial: serial));
        Assert.Equal("Maker", facts.Text(FactId.DimmManufacturers));
        Assert.Equal("PN", facts.Text(FactId.DimmPartNumbers));
        Assert.Equal(serial, facts.Text(FactId.DimmSerials));
        Assert.Equal(VerifyVerdict.Match, Rule(facts, "R-MEM-01").Verdict);
        Assert.Equal(bogus ? VerifyVerdict.Conflict : VerifyVerdict.Match,
            Rule(facts, "R-MEM-02").Verdict);
    }

    private static void AssertNoPopulation(VerifyFacts facts)
    {
        Assert.False(facts.Has(FactId.DimmCount));
        Assert.False(facts.Has(FactId.DimmSizeTotalMiB));
        Assert.Null(facts.Num(FactId.DimmCount));
        Assert.Null(facts.Num(FactId.DimmSizeTotalMiB));
    }

    private static VerifyFinding Rule(VerifyFacts facts, string id)
    {
        var verdict = MachineVerdictService.Build(At, facts, Array.Empty<(string Scope, VerifyFacts Facts)>());
        var line = Assert.Single(verdict.Lines, l => l.Finding.Id == id);
        Assert.Equal(MachineVerdictService.MachineScope, line.Scope);
        var direct = Assert.Single(VerifyEngine.Run(facts), f => f.Id == id);
        Assert.Equal(direct.Verdict, line.Finding.Verdict);
        Assert.Equal(direct.Explanation, line.Finding.Explanation);
        return line.Finding;
    }

    private static VerifyFacts Facts(params byte[][] records)
    {
        var structures = SmbiosParser.Parse(records.SelectMany(x => x).ToArray());
        Assert.Equal(records.Length, structures.Count);
        return new VerifyFacts(SmbiosFacts.From(structures, At));
    }

    private static byte[] Array16(uint maximumMiB = 32768, ushort slots = 2)
    {
        var data = new byte[0x0F];
        data[0] = 16; data[1] = (byte)data.Length;
        Word(data, 2, 0x1600);
        data[4] = 3; data[5] = 3; data[6] = 6;
        Dword(data, 7, maximumMiB * 1024u);
        Word(data, 0x0B, 0xFFFE); Word(data, 0x0D, slots);
        return Pack(data, Array.Empty<string>());
    }

    private static byte[] Dimm(int length, ushort size = 8192, ushort handle = 0x1700,
        ushort totalWidth = 72, ushort dataWidth = 64, uint extended = 0,
        ushort speed = 0, ushort configured = 0, bool identity = false,
        string serial = "SYNTHETIC-SERIAL", bool blankIdentity = false)
    {
        var data = new byte[length];
        data[0] = 17; data[1] = (byte)length; Word(data, 2, handle);
        if (length >= 6) Word(data, 4, 0x1600);
        if (length >= 8) Word(data, 6, 0xFFFE);
        if (length >= 0x0A) Word(data, 8, totalWidth);
        if (length >= 0x0C) Word(data, 0x0A, dataWidth);
        if (length >= 0x0E) Word(data, 0x0C, size);
        else if (length > 0x0C) data[0x0C] = (byte)size;
        if (length > 0x0E) data[0x0E] = 9;
        if (length > 0x12) data[0x12] = 0x18;
        if (length >= 0x15) Word(data, 0x13, 0x0080);
        if (length > 0x15) data[0x15] = 0x80; // A lone low byte must not become speed.
        if (length >= 0x17) Word(data, 0x15, speed);
        if (length > 0x1C) data[0x1C] = 0xFF;
        if (length >= 0x20) Dword(data, 0x1C, extended);
        if (length > 0x20) data[0x20] = 0x80;
        if (length >= 0x22) Word(data, 0x20, configured);
        var strings = new List<string>();
        if (identity)
        {
            Add(0x17, blankIdentity ? "   " : "Maker");
            Add(0x18, blankIdentity ? "   " : serial);
            Add(0x1A, blankIdentity ? "   " : "PN");
        }
        return Pack(data, strings);

        void Add(int offset, string value)
        {
            if (length <= offset) return;
            strings.Add(value); data[offset] = (byte)strings.Count;
        }
    }

    private static void Word(byte[] data, int offset, ushort value)
    {
        data[offset] = (byte)value; data[offset + 1] = (byte)(value >> 8);
    }

    private static void Dword(byte[] data, int offset, uint value)
    {
        for (int i = 0; i < 4; i++) data[offset + i] = (byte)(value >> (8 * i));
    }

    private static byte[] Pack(byte[] data, IReadOnlyList<string> strings)
    {
        var raw = new List<byte>(data);
        foreach (string value in strings)
        {
            raw.AddRange(Encoding.Latin1.GetBytes(value)); raw.Add(0);
        }
        if (strings.Count == 0) raw.Add(0);
        raw.Add(0);
        return raw.ToArray();
    }
}

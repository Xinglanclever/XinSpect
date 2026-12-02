using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using XinSpect;

namespace XinSpect.Tests;

/// <summary>Spec-derived raw table → parser → actual Collect; no native or firmware calls.</summary>
public sealed class SmbiosProcessorFormatTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);

    private static byte[] Record(byte type, int length, ushort handle)
    {
        var d = new byte[length];
        d[0] = type; d[1] = (byte)length;
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(2), handle);
        return d;
    }

    private static byte[] Processor(int length, byte family)
    {
        var d = Record(4, length, 0x0400);
        d[0x06] = family; d[0x18] = 0x41;
        return d;
    }

    private static byte[] Cache(int length, ushort installed)
    {
        var d = Record(7, length, 0x0700);
        d[0x04] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(0x05), 2); // L3
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(0x09), installed);
        return d;
    }

    private static IReadOnlyList<HardwareFact> Collect(byte[] formatted)
    {
        // A real adjacent string section exercises the parser's formatted-area boundary.
        var raw = formatted.Concat(new byte[] { (byte)'L', (byte)'3', 0, 0 }).ToArray();
        var rows = SmbiosParser.Parse(raw);
        Assert.Equal(formatted.Length, Assert.Single(rows).Length);
        return SmbiosProcessorFactsService.Collect(At, () => rows);
    }

    private static HardwareFact Get(IReadOnlyList<HardwareFact> facts, string key)
        => facts.Single(f => f.Key == key);

    [Fact]
    public void EscapedProcessorFamilyReadsTheCompleteLittleEndianWord()
    {
        var d = Processor(0x2A, 0xFE);
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(0x28), 0x0101);
        var facts = Collect(d);
        var fact = Get(facts, SmbiosProcessorFactsService.ProcKey);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(1d, Get(facts, SmbiosProcessorFactsService.ProcCountKey).NumericValue);
        Assert.Contains("家族 0x0101", fact.Value);
        Assert.DoesNotContain("家族 0xFE", fact.Value);
        Assert.Contains("Family 2@0x28", fact.Source);
    }

    [Theory]
    [InlineData(0x28)]
    [InlineData(0x29)]
    public void EscapedFamilyWithoutACompleteWordStaysExplicitlyUnavailable(int length)
    {
        var d = Processor(length, 0xFE);
        if (length > 0x28) d[0x28] = 1; // One byte is not a complete Family 2 WORD.
        var fact = Get(Collect(d), SmbiosProcessorFactsService.ProcKey);
        Assert.Equal(FactAvailability.Present, fact.Availability); // Other row fields remain usable.
        Assert.Contains("家族未提供（FEh 指示 Family 2，但欄位不足）", fact.Value);
        Assert.DoesNotContain("家族 0xFE", fact.Value);
        Assert.DoesNotContain("家族 0x0001", fact.Value);
    }

    [Fact]
    public void NonEscapedFamilyRetainsItsLegacyRawCode()
    {
        var d = Processor(0x2A, 0xB3);
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(0x28), 0x0101);
        var fact = Get(Collect(d), SmbiosProcessorFactsService.ProcKey);
        Assert.Contains("家族 0xB3", fact.Value);
        Assert.DoesNotContain("家族 0x0101", fact.Value);
    }

    [Theory]
    [InlineData(0x0F)]
    [InlineData(0x12)]
    public void ParsedCachePrefixesPublishExistingFieldsWithoutReadingAbsentAssociativity(int length)
    {
        // 0Fh is the complete SMBIOS 2.0 format; 12h is a synthetic optional-field boundary.
        var facts = Collect(Cache(length, 0x0200));
        Assert.Equal(new[] { "sb.type4.count", "sb.type4", "sb.type7.count", "sb.type7.summary" },
            facts.Select(f => f.Key).ToArray());
        var count = Get(facts, SmbiosProcessorFactsService.CacheCountKey);
        var detail = Get(facts, SmbiosProcessorFactsService.CacheKey);
        Assert.Equal(FactAvailability.Present, count.Availability);
        Assert.Equal(1d, count.NumericValue);
        Assert.Equal(FactAvailability.Present, detail.Availability);
        Assert.Contains("L3", detail.Value);
        Assert.Contains("512 KiB", detail.Value);
        Assert.DoesNotContain("關聯", detail.Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LiteralInstalledZeroReportsNoInstalledCache(bool extended)
    {
        var d = Cache(extended ? 0x1B : 0x0F, extended ? (ushort)0xFFFF : (ushort)0);
        var facts = Collect(d); // The complete extended DWORD is literal zero when selected.
        var detail = Get(facts, SmbiosProcessorFactsService.CacheKey);
        Assert.Equal(1d, Get(facts, SmbiosProcessorFactsService.CacheCountKey).NumericValue);
        Assert.Equal(FactAvailability.Present, detail.Availability);
        Assert.Contains("未安裝快取", detail.Value);
        Assert.DoesNotContain("大小未提供", detail.Value);
        Assert.DoesNotContain("0 KiB", detail.Value);
    }

    [Theory]
    [InlineData(0x0F)]
    [InlineData(0x1A)]
    public void MissingOrPartialExtendedSizeNeverBecomesAReportedZeroInstallation(int length)
    {
        var detail = Get(Collect(Cache(length, 0xFFFF)), SmbiosProcessorFactsService.CacheKey);
        Assert.Equal(FactAvailability.Present, detail.Availability);
        Assert.Contains("大小未提供", detail.Value);
        Assert.DoesNotContain("未安裝快取", detail.Value);
        Assert.DoesNotContain("0 KiB", detail.Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GranularityFlagAloneIsNotMistakenForLiteralZero(bool extended)
    {
        var d = Cache(extended ? 0x1B : 0x0F, extended ? (ushort)0xFFFF : (ushort)0x8000);
        if (extended) BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(0x17), 0x80000000);
        var detail = Get(Collect(d), SmbiosProcessorFactsService.CacheKey);
        Assert.Contains("大小未提供", detail.Value);
        Assert.DoesNotContain("未安裝快取", detail.Value);
        Assert.DoesNotContain("0 KiB", detail.Value);
    }
}

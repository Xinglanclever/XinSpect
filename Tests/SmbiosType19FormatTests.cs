using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using XinSpect;

namespace XinSpect.Tests;

/// <summary>Spec-derived managed raw-table → parser → actual Collect regressions; no firmware/native calls.</summary>
public class SmbiosType19FormatTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);

    private static byte[] Legacy(uint start, uint end, ushort arrayHandle = 0xBEEF, byte width = 1)
    {
        var d = new byte[0x0F];
        d[0] = 19; d[1] = 0x0F;
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(2), 0x1234);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(4), start);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(8), end);
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(0x0C), arrayHandle);
        d[0x0E] = width;
        return d;
    }

    private static byte[] Extended(ulong start, ulong end, ushort arrayHandle = 0xBEEF, byte width = 1)
    {
        var d = new byte[0x1F];
        Legacy(uint.MaxValue, uint.MaxValue, arrayHandle, width).CopyTo(d, 0);
        d[1] = 0x1F;
        BinaryPrimitives.WriteUInt64LittleEndian(d.AsSpan(0x0F), start);
        BinaryPrimitives.WriteUInt64LittleEndian(d.AsSpan(0x17), end);
        return d;
    }

    private static byte[] Truncate(byte[] complete, int length)
    {
        var d = complete[..length];
        d[1] = (byte)length;
        return d;
    }

    private static IReadOnlyList<SmbiosStruct> Parse(params byte[][] records)
        => SmbiosParser.Parse(records.SelectMany(d => d.Concat(new byte[] { 0, 0 })).ToArray());

    private static HardwareFact Get(IReadOnlyList<HardwareFact> facts, string key)
        => facts.Single(f => f.Key == key);

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(13)]
    [InlineData(14)]
    public void EveryShortBasicFormatIsIsolatedAndNeverPublishesAFabricatedHandle(int length)
    {
        var rows = Parse(Truncate(Legacy(0x2000, 0x23FF), length), Legacy(0, 0));
        Assert.Equal(2, rows.Count); // Generic parser can legitimately retain this short Type 19 row.
        int reads = 0;
        var facts = SmbiosMemoryMapFactsService.Collect(At, () => { reads++; return rows; });
        Assert.Equal(1, reads);
        Assert.Equal(4, facts.Count);
        var bad = Get(facts, "sb.memmap.0");
        Assert.Equal(FactAvailability.ReadError, bad.Availability);
        Assert.Equal(FactTrustLevel.Unknown, bad.Trust);
        Assert.Null(bad.NumericValue);
        Assert.Contains("基本格式不足 0Fh", bad.UnavailableReason);
        Assert.DoesNotContain("0x0000", bad.Value);
        var good = Get(facts, "sb.memmap.1");
        Assert.Equal(FactAvailability.Present, good.Availability);
        Assert.Contains("所屬記憶體陣列 0xBEEF", good.Value);
        var count = Get(facts, SmbiosMemoryMapFactsService.CountKey);
        Assert.Equal(2d, count.NumericValue!.Value);
        Assert.Contains("其中 1 段解不開", count.Value);
        var total = Get(facts, SmbiosMemoryMapFactsService.TotalKey);
        Assert.Equal(FactAvailability.Present, total.Availability);
        Assert.Contains("1,024 bytes", total.Value);
        Assert.Contains("不以 0 計入", total.Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EitherSingleLegacySentinelIsMalformedEvenWithCompletePlausibleExtendedFields(bool sentinelAtStart)
    {
        var d = Extended(0, 0x1_FFFF_FFFF);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(4), sentinelAtStart ? uint.MaxValue : 0x0040_0000u);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(8), sentinelAtStart ? 0x0040_0000u : uint.MaxValue);
        var facts = SmbiosMemoryMapFactsService.Collect(At, () => Parse(d));
        var bad = Get(facts, "sb.memmap.0");
        Assert.Equal(FactAvailability.ReadError, bad.Availability);
        Assert.Null(bad.NumericValue);
        Assert.Contains("sentinel 未成對", bad.UnavailableReason);
        Assert.Equal(FactAvailability.ReadError, Get(facts, SmbiosMemoryMapFactsService.TotalKey).Availability);
        Assert.Null(Get(facts, SmbiosMemoryMapFactsService.TotalKey).NumericValue);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReversedLegacyOrExtendedRangeCannotBecomePresentZero(bool extended)
    {
        var d = extended ? Extended(0x2_0000_0000, 0xFFFF_FFFF) : Legacy(0x2000, 0x1000);
        var rows = Parse(d);
        var decoded = SmbiosMemoryMapFactsService.Decode(rows.Single());
        Assert.True(decoded.Unusable);
        Assert.Equal(SmbiosMemoryMapFactsService.MappedRangeFailureKind.Malformed, decoded.FailureKind);
        var facts = SmbiosMemoryMapFactsService.Collect(At, () => rows);
        Assert.Equal(1d, Get(facts, SmbiosMemoryMapFactsService.CountKey).NumericValue!.Value);
        foreach (string key in new[] { "sb.memmap.0", SmbiosMemoryMapFactsService.TotalKey })
        {
            Assert.Equal(FactAvailability.ReadError, Get(facts, key).Availability);
            Assert.Null(Get(facts, key).NumericValue);
        }
        Assert.Contains("終點小於起點", Get(facts, "sb.memmap.0").UnavailableReason);
    }

    [Theory]
    [InlineData(0x0F)]
    [InlineData(0x1E)]
    public void PairedSentinelsRequireTheWholeExtendedEndingAddress(int length)
    {
        var rows = Parse(Truncate(Extended(0, 1023), length));
        var facts = SmbiosMemoryMapFactsService.Collect(At, () => rows);
        var bad = Get(facts, "sb.memmap.0");
        Assert.Equal(FactAvailability.NotSupported, bad.Availability);
        Assert.Null(bad.NumericValue);
        Assert.Contains("不足 1Fh", bad.UnavailableReason);
        Assert.Contains("不是 4 GiB 邊界", bad.UnavailableReason);
        Assert.Equal(FactAvailability.NotSupported, Get(facts, SmbiosMemoryMapFactsService.TotalKey).Availability);
        Assert.Null(Get(facts, SmbiosMemoryMapFactsService.TotalKey).NumericValue);
    }

    [Fact]
    public void ZeroAddressesAndARealZeroHandleStayValidAndInclusiveInTheirOwnUnits()
    {
        var rows = Parse(Legacy(0, 0, arrayHandle: 0, width: 0), Extended(0, 0, arrayHandle: 0, width: 0));
        var legacy = SmbiosMemoryMapFactsService.Decode(rows[0]);
        var extended = SmbiosMemoryMapFactsService.Decode(rows[1]);
        Assert.False(legacy.Unusable);
        Assert.Equal(0, legacy.StartBytes);
        Assert.Equal(1023, legacy.EndBytes); // One legacy address unit is an inclusive 1024-byte block.
        Assert.False(extended.Unusable);
        Assert.Equal(0, extended.StartBytes);
        Assert.Equal(0, extended.EndBytes); // One inclusive byte, not an empty or missing mapping.
        var facts = SmbiosMemoryMapFactsService.Collect(At, () => rows);
        foreach (string key in new[] { "sb.memmap.0", "sb.memmap.1" })
        {
            var fact = Get(facts, key);
            Assert.Equal(FactAvailability.Present, fact.Availability);
            Assert.Equal(0d, fact.NumericValue!.Value); // Existing 3-decimal GB display rounds these small valid ranges.
            Assert.Contains("所屬記憶體陣列 0x0000", fact.Value);
            Assert.Contains("分割寬度未回報", fact.Value);
            Assert.Null(fact.UnavailableReason);
        }
        Assert.Contains("1,025 bytes", Get(facts, SmbiosMemoryMapFactsService.TotalKey).Value);
    }

    [Fact]
    public void LastNonSentinelLegacyUnitRemainsAValidKiBRangeNearFourTiB()
    {
        var rows = Parse(Legacy(0xFFFF_FFFE, 0xFFFF_FFFE));
        var decoded = SmbiosMemoryMapFactsService.Decode(rows.Single());
        Assert.False(decoded.Unusable);
        Assert.Equal(0x3FF_FFFF_F800L, decoded.StartBytes);
        Assert.Equal(0x3FF_FFFF_FBFFL, decoded.EndBytes);
        var facts = SmbiosMemoryMapFactsService.Collect(At, () => rows);
        Assert.Equal(FactAvailability.Present, Get(facts, "sb.memmap.0").Availability);
        Assert.Contains("1,024 bytes", Get(facts, SmbiosMemoryMapFactsService.TotalKey).Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnsignedAddressesOutsideTheExistingSignedPublicApiAreUnsupportedWithoutWrapping(bool highStart)
    {
        var d = highStart ? Extended(0x8000_0000_0000_0000, 0x8000_0000_0000_0000) : Extended(0, ulong.MaxValue);
        var rows = Parse(d);
        var decoded = SmbiosMemoryMapFactsService.Decode(rows.Single());
        Assert.True(decoded.Unusable);
        Assert.Equal(SmbiosMemoryMapFactsService.MappedRangeFailureKind.Unsupported, decoded.FailureKind);
        var facts = SmbiosMemoryMapFactsService.Collect(At, () => rows);
        Assert.Equal(FactAvailability.NotSupported, Get(facts, "sb.memmap.0").Availability);
        Assert.Null(Get(facts, "sb.memmap.0").NumericValue);
        Assert.Contains("signed-long", Get(facts, "sb.memmap.0").UnavailableReason);
        Assert.Equal(FactAvailability.NotSupported, Get(facts, SmbiosMemoryMapFactsService.TotalKey).Availability);
        Assert.Null(Get(facts, SmbiosMemoryMapFactsService.TotalKey).NumericValue);
    }

    [Fact]
    public void InclusiveSizeAtSignedMaximumDoesNotOverflowOrClampToZero()
    {
        var facts = SmbiosMemoryMapFactsService.Collect(At, () => Parse(Extended(0, 0x7FFF_FFFF_FFFF_FFFF)));
        foreach (string key in new[] { "sb.memmap.0", SmbiosMemoryMapFactsService.TotalKey })
        {
            Assert.Equal(FactAvailability.Present, Get(facts, key).Availability);
            Assert.Equal(8_589_934_592d, Get(facts, key).NumericValue!.Value);
        }
        Assert.Contains("9,223,372,036,854,775,808 bytes", Get(facts, SmbiosMemoryMapFactsService.TotalKey).Value);
    }

    [Fact]
    public void AggregateBeyondSignedLongRetainsExactByteCount()
    {
        var rows = Parse(Extended(0, 0x7FFF_FFFF_FFFF_FFFF), Extended(0, 0x7FFF_FFFF_FFFF_FFFF));
        var facts = SmbiosMemoryMapFactsService.Collect(At, () => rows);
        var total = Get(facts, SmbiosMemoryMapFactsService.TotalKey);
        Assert.Equal(FactAvailability.Present, total.Availability);
        Assert.Equal(17_179_869_184d, total.NumericValue!.Value);
        Assert.Contains("18,446,744,073,709,551,616 bytes", total.Value);
        // Existing contract sums declared ranges, including overlaps; this is not a union or OS capacity test.
    }

    [Fact]
    public void AllUnusableRowsKeepIndividualCausesAndMalformedTotalIsReadError()
    {
        var rows = Parse(Legacy(2, 1), Truncate(Extended(0, 1), 0x1E), Extended(0, ulong.MaxValue));
        var facts = SmbiosMemoryMapFactsService.Collect(At, () => rows);
        Assert.Equal(5, facts.Count);
        Assert.Equal(3d, Get(facts, SmbiosMemoryMapFactsService.CountKey).NumericValue!.Value);
        Assert.Equal(FactAvailability.ReadError, Get(facts, "sb.memmap.0").Availability);
        Assert.Equal(FactAvailability.NotSupported, Get(facts, "sb.memmap.1").Availability);
        Assert.Equal(FactAvailability.NotSupported, Get(facts, "sb.memmap.2").Availability);
        var total = Get(facts, SmbiosMemoryMapFactsService.TotalKey);
        Assert.Equal(FactAvailability.ReadError, total.Availability);
        Assert.Null(total.NumericValue);
        Assert.Contains("沒有可加總的數字，就不出合計", total.UnavailableReason);
        Assert.All(facts.Where(f => f.Key != SmbiosMemoryMapFactsService.CountKey), f => Assert.Null(f.NumericValue));
    }

    [Fact]
    public void PublicSixFieldConstructionAndDeconstructionRemainAvailable()
    {
        var old = new SmbiosMemoryMapFactsService.MappedRange(0, 1023, 0, 0, false, false);
        var (start, end, handle, width, usedExtended, unusable) = old;
        Assert.Equal(0, start);
        Assert.Equal(1023, end);
        Assert.Equal((ushort)0, handle);
        Assert.Equal((byte)0, width);
        Assert.False(usedExtended);
        Assert.False(unusable);
        Assert.Equal(SmbiosMemoryMapFactsService.MappedRangeFailureKind.None, old.FailureKind);
        Assert.Null(old.FailureReason);
    }
}

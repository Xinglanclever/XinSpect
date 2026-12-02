using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using XinSpect;

namespace XinSpect.Tests;

/// <summary>Compact synthetic raw table → parser → real Collect policy regressions; no native reads.</summary>
public sealed class SmbiosStructurePolicyFormatTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);

    private static byte[] Record(byte type, int length, ushort handle)
    {
        var d = new byte[length];
        d[0] = type; d[1] = (byte)length;
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(2), handle);
        return d;
    }

    private static byte[][] Boards(ushort parentHandle, ushort childHandle)
    {
        // A multi-board fixture retains count@0E and the parent's contained handle@0F.
        var parent = Record(2, 0x11, parentHandle);
        parent[0x0E] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(parent.AsSpan(0x0F), childHandle);
        return [parent, Record(2, 0x0F, childHandle)];
    }

    private static IReadOnlyList<SmbiosStruct> Parse(params byte[][] records)
        => SmbiosParser.Parse(records.SelectMany(d => d.Concat(new byte[] { 0, 0 })).ToArray());

    private static HardwareFact Get(IReadOnlyList<SmbiosStruct> rows, string key)
        => SmbiosStructureFactsService.Collect(At, () => rows).Single(f => f.Key == key);

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void MultipleBoardsOrEnclosuresAreNotSingletonViolations(int type)
    {
        var rows = type == 2 ? Parse(Boards(0x0200, 0x0201))
            : Parse(Record(3, 0x09, 0x0300), Record(3, 0x09, 0x0301));
        Assert.Equal(2, rows.Count);
        Assert.Equal(new ushort[] { (ushort)(type << 8), (ushort)((type << 8) + 1) },
            rows.Select(s => s.Handle).ToArray());
        if (type == 2) Assert.Equal((ushort)0x0201, rows[0].WordAt(0x0F));
        var fact = Get(rows, SmbiosStructureFactsService.BoundsKey);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(0d, fact.NumericValue);
        Assert.Null(fact.UnavailableReason);
    }

    [Theory]
    [InlineData(0, 0x12)]
    [InlineData(1, 0x08)]
    [InlineData(32, 0x0B)]
    public void RealSingletonTypesStillRejectDistinctHandleDuplicates(int type, int length)
    {
        var rows = Parse(Record((byte)type, length, 0x0100), Record((byte)type, length, 0x0101));
        Assert.Equal(2, rows.Count);
        var fact = Get(rows, SmbiosStructureFactsService.BoundsKey);
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("單一實例型別出現多次", fact.Value);
        Assert.Contains($"Type {type}", fact.Value);
        Assert.DoesNotContain("控制代碼重複", fact.Value);
    }

    [Fact]
    public void AllowedMultiplicityStillRejectsDuplicateHandlesAcrossBothTypes()
    {
        var rows = Parse(Boards(0x0200, 0x0200)
            .Concat(new[] { Record(3, 0x09, 0x0300), Record(3, 0x09, 0x0300) }).ToArray());
        Assert.Equal(4, rows.Count);
        var fact = Get(rows, SmbiosStructureFactsService.BoundsKey);
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("2 個控制代碼重複", fact.Value);
        Assert.Contains("0x0200", fact.Value);
        Assert.Contains("0x0300", fact.Value);
        Assert.DoesNotContain("單一實例型別出現多次", fact.Value);
    }

    [Fact]
    public void LegacyCache0FPrefixWithAdjacentStringsIsNotReportedShort()
    {
        var raw = Record(7, 0x0F, 0x0700).Concat(new byte[] { (byte)'L', (byte)'1', 0, 0 }).ToArray();
        var rows = SmbiosParser.Parse(raw);
        var row = Assert.Single(rows);
        Assert.Equal(0x0F, row.Length);
        Assert.Equal("L1", row.GetString(1));
        var facts = SmbiosStructureFactsService.Collect(At, () => rows);
        Assert.Equal(new[] { "sb.trailing.count", "sb.bounds.ok" }, facts.Select(f => f.Key).ToArray());
        var fact = facts[0];
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Derived, fact.Trust);
        Assert.Equal(0d, fact.NumericValue);
        Assert.Contains("最小前綴參考", fact.Source);
        Assert.Contains("不是版本相依的完整格式或解碼覆蓋率驗證", fact.Source);
    }

    [Fact]
    public void LaterCacheFormatsRemainUnknownExtensionsOfTheReferencePrefix()
    {
        var rows = Parse(Record(7, 0x13, 0x0700), Record(7, 0x1B, 0x0701));
        Assert.Equal(new[] { 0x13, 0x1B }, rows.Select(s => s.Length).ToArray());
        var fact = Get(rows, SmbiosStructureFactsService.TrailingKey);
        Assert.Equal(FactAvailability.Unknown, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("Type 7（2 個，最多多 12 bytes）", fact.Value);
        Assert.Contains("此計數是結構數，不是未解碼欄位數", fact.UnavailableReason);
        Assert.DoesNotContain("韌體用了較新的規格欄位", fact.UnavailableReason);
    }

    [Fact]
    public void ShortCachePrefixRemainsAnErrorWithoutInventingAnOverread()
    {
        var rows = Parse(Record(7, 0x0E, 0x0700));
        Assert.Equal(0x0E, Assert.Single(rows).Length);
        var fact = Get(rows, SmbiosStructureFactsService.TrailingKey);
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("1 個結構短於本服務的最小前綴參考", fact.UnavailableReason);
        Assert.Contains("不代表已證實解碼器越界或讀入字串表", fact.UnavailableReason);
    }
}

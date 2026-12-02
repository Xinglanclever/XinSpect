using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Xunit;

namespace XinSpect.Tests;

/// <summary>ACPI 6.5 Table 5.128／5.9 的 wire-format 反例與既有 managed consumer 投影；不碰韌體。</summary>
public sealed class AcpiSpaDsdtProjectionTests
{
    private static readonly DateTimeOffset At = DateTimeOffset.UnixEpoch;

    [Theory]
    [InlineData(56, 0)]
    [InlineData(56, 2)]
    [InlineData(64, 4)]
    [InlineData(64, 6)]
    [InlineData(64, 7)]
    [InlineData(60, 2)] // 非標準長度，只釘住既有 prefix parser 的尾端容忍。
    [InlineData(72, 4)] // 同上；不宣稱是完整格式驗證。
    public void CompleteSpaPrefixDecodesAndPublishesActualCount(int length, ushort flags)
    {
        byte[] table = Nfit(Spa(length, flags));
        var entry = Assert.Single(AcpiDeep.NfitSpaRanges(table));
        Assert.Equal((ushort)1, entry.RangeIndex);
        Assert.Equal(flags, entry.Flags);
        Assert.Equal(3u, entry.ProximityDomain);
        Assert.Equal(0x1_0000_0000UL, entry.Address);
        Assert.Equal(0x4000_0000UL, entry.Length);

        var facts = AcpiService.Collect(new Source(table), At);
        var count = facts.Single(f => f.Key == "ac.nfit.spa.count");
        Assert.Equal(FactAvailability.Present, count.Availability);
        Assert.Equal(FactTrustLevel.Measured, count.Trust);
        Assert.Equal(1d, count.NumericValue);
        Assert.Equal("1", count.Value);
        Assert.Equal(At, count.MeasuredAtUtc);
        Assert.Null(count.UnavailableReason);
        Assert.Contains("SPA 範圍 1", facts.Single(f => f.Key == "ac.nfit.summary").Value);
    }

    [Theory]
    [InlineData(4, 0)]
    [InlineData(7, 0)]
    [InlineData(48, 0)]
    [InlineData(55, 0)]
    [InlineData(56, 4)]
    [InlineData(60, 4)]
    [InlineData(63, 4)]
    public void IncompleteBaseOrDeclaredCookieDoesNotBecomeASpa(int length, ushort flags)
    {
        byte[] table = Nfit(Spa(length, flags));
        Assert.Single(AcpiDeep.NfitStructures(table));
        Assert.Empty(AcpiDeep.NfitSpaRanges(table));
    }

    [Theory]
    [InlineData(56, 2)]
    [InlineData(64, 6)]
    public void StandardSpaLengthKeepsFollowingMemoryDeviceOffsetsAndPublication(int spaLength, ushort flags)
    {
        byte[] map = new byte[48];
        BinaryPrimitives.WriteUInt16LittleEndian(map, 1);
        BinaryPrimitives.WriteUInt16LittleEndian(map.AsSpan(2), 48);
        BinaryPrimitives.WriteUInt32LittleEndian(map.AsSpan(4), 0x1234);
        BinaryPrimitives.WriteUInt16LittleEndian(map.AsSpan(10), 5);
        BinaryPrimitives.WriteUInt64LittleEndian(map.AsSpan(16), 0x8000);
        BinaryPrimitives.WriteUInt16LittleEndian(map.AsSpan(42), 4);
        byte[] table = Nfit(Spa(spaLength, flags), map);

        Assert.Equal(new ushort[] { (ushort)spaLength, 48 }, AcpiDeep.NfitStructures(table).Select(s => s.Length));
        Assert.Single(AcpiDeep.NfitSpaRanges(table));
        var device = Assert.Single(AcpiDeep.NfitMemoryDevices(table));
        Assert.Equal(new NfitMemoryDevice(0x1234, 5, 4, 0x8000), device);
        var facts = AcpiService.Collect(new Source(table), At);
        Assert.Equal(1d, facts.Single(f => f.Key == "ac.nfit.spa.count").NumericValue);
        Assert.Equal(1d, facts.Single(f => f.Key == "ac.nfit.devices").NumericValue);
        Assert.Contains("SPA 範圍 1、記憶體裝置 1", facts.Single(f => f.Key == "ac.nfit.summary").Value);
    }

    [Fact]
    public void DeclaredSpaPastReceivedTableStillStopsWithoutReadingPartialFields()
    {
        byte[] table = Nfit(Spa(56, 2))[..^1];
        Seal(table);
        Assert.Empty(AcpiDeep.NfitStructures(table));
        Assert.Empty(AcpiDeep.NfitSpaRanges(table));
    }

    [Theory]
    [InlineData(0x12345000u, 0UL, "X_DSDT 為 0", "0x12345000 在 4 GiB 以下")]
    [InlineData(0xFFFFFFFFu, 0UL, "X_DSDT 為 0", "0xFFFFFFFF 在 4 GiB 以下")]
    [InlineData(0u, 0UL, "X_DSDT 為 0", "DSDT 欄未提供非零位址")]
    [InlineData(0x10000000u, 0x20000000UL, "**32 位與 64 位欄不同**", "0x20000000 在 4 GiB 以下")]
    [InlineData(0u, 0x20000000UL, "**32 位與 64 位欄不同**", "0x20000000 在 4 GiB 以下")]
    [InlineData(0x20000000u, 0x20000000UL, "32 位與 64 位欄**相同**", "0x20000000 在 4 GiB 以下")]
    [InlineData(0x10000000u, 0x100000000UL, "**32 位與 64 位欄不同**", "**位址在 4 GiB 以上**")]
    public void DsdtFieldsPreserveRawValuesAndDescribeSelectionWithoutReachability(
        uint dsdt, ulong xDsdt, string agreement, string candidate)
    {
        var facts = AcpiRootFactsService.Collect([Facp(dsdt, xDsdt)], At);
        var fact = facts.Single(f => f.Key == AcpiRootFactsService.DsdtKey);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Measured, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Null(fact.UnavailableReason);
        Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.Contains($"FADT 指到：FACS 0x4000、DSDT 0x{dsdt:X}", fact.Value);
        Assert.Contains($"64 位欄：FACS 0x4000、DSDT 0x{xDsdt:X}", fact.Value);
        Assert.Contains(agreement, fact.Value);
        Assert.Contains(candidate, fact.Value);
        Assert.Contains("非零且 OSPM 可用的 X_DSDT 優先", fact.Value);
        Assert.Contains("未驗證 OS 實際選用哪欄", fact.Value);
        Assert.Contains("本版不去讀那些記憶體", fact.Value);
        Assert.DoesNotContain("只有 64 位欄指得到", fact.Value);
        Assert.DoesNotContain("只有 XSDT 指得到", fact.Value);
        Assert.DoesNotContain("只走 RSDT 的舊 OS 看不到", fact.Value);
        Assert.DoesNotContain("舊 OS 也看得到", fact.Value);
        Assert.Contains("延伸欄位在", facts.Single(f => f.Key == AcpiRootFactsService.SummaryKey).Value);
    }

    [Fact]
    public void ShortFadtKeeps32BitFallbackWithoutInventingAnExtendedField()
    {
        var facts = AcpiRootFactsService.Collect([Facp(0x12345000, 0, length: 120)], At);
        var fact = facts.Single(f => f.Key == AcpiRootFactsService.DsdtKey);
        Assert.Contains("沒有 64 位欄可比", fact.Value);
        Assert.Contains("0x12345000 在 4 GiB 以下", fact.Value);
        Assert.DoesNotContain("64 位欄：", fact.Value);
        Assert.Contains("延伸欄位不在", facts.Single(f => f.Key == AcpiRootFactsService.SummaryKey).Value);
    }

    [Theory]
    [InlineData("RSDT")]
    [InlineData("XSDT")]
    public void EnumeratedRootDoesNotChangeHighDsdtProjection(string rootSignature)
    {
        byte[] fadt = Facp(0x10000000, 0x100000000);
        var baseline = AcpiRootFactsService.Collect([fadt], At).Single(f => f.Key == AcpiRootFactsService.DsdtKey);
        byte[] root = Table(rootSignature, rootSignature == "RSDT" ? 40 : 44);
        if (rootSignature == "RSDT")
            BinaryPrimitives.WriteUInt32LittleEndian(root.AsSpan(36), 0x100000);
        else
            BinaryPrimitives.WriteUInt64LittleEndian(root.AsSpan(36), 0x100000);
        Seal(root); // 根表指標可表示低位 FADT；consumer 不解參照此位址。
        var withRoot = AcpiRootFactsService.Collect([fadt, root], At)
            .Single(f => f.Key == AcpiRootFactsService.DsdtKey);
        Assert.Equal(baseline.Value, withRoot.Value);
        Assert.Contains("不能由欄位相同或不同推論 RSDT／XSDT 可達性", withRoot.Value);
    }

    [Fact]
    public void HighFacsDoesNotTurnLowDsdtIntoAClaimAboutBothAddresses()
    {
        byte[] fadt = Facp(0x20000000, 0x20000000);
        BinaryPrimitives.WriteUInt64LittleEndian(fadt.AsSpan(132), 0x100000000);
        Seal(fadt);
        var fact = AcpiRootFactsService.Collect([fadt], At).Single(f => f.Key == AcpiRootFactsService.DsdtKey);
        Assert.Contains("64 位欄：FACS 0x100000000", fact.Value);
        Assert.Contains("DSDT 0x20000000 在 4 GiB 以下", fact.Value);
        Assert.DoesNotContain("兩者都在", fact.Value);
    }

    [Fact]
    public void MissingAndUnparseableFadtKeepExistingUnavailableStates()
    {
        var missing = AcpiRootFactsService.Collect([Table("APIC", 40)], At)
            .Single(f => f.Key == AcpiRootFactsService.DsdtKey);
        Assert.Equal(FactAvailability.NotApplicable, missing.Availability);
        Assert.Null(missing.NumericValue);
        Assert.Contains("不是「沒有 DSDT」", missing.UnavailableReason);
        var malformed = AcpiRootFactsService.Collect([Table("FACP", 40)], At)
            .Single(f => f.Key == AcpiRootFactsService.DsdtKey);
        Assert.Equal(FactAvailability.ReadError, malformed.Availability);
        Assert.Null(malformed.NumericValue);
        Assert.Contains("解析不出指標欄", malformed.UnavailableReason);
    }

    [Fact]
    public void CorrectedFactsRetainCountFallbackAndLimitsThroughSnapshotJson()
    {
        var spa = AcpiService.Collect(new Source(Nfit(Spa(56, 2))), At)
            .Single(f => f.Key == "ac.nfit.spa.count");
        var dsdt = AcpiRootFactsService.Collect([Facp(0x12345000, 0)], At)
            .Single(f => f.Key == AcpiRootFactsService.DsdtKey);
        var snapshot = HardwareSnapshotService.Create("3.36", [spa, dsdt], includeSensitive: false);
        Assert.Equal(2, snapshot.Facts.Count);
        var snapshotSpa = snapshot.Facts.Single(f => f.Key == spa.Key);
        Assert.Equal(FactAvailability.Present, snapshotSpa.Availability);
        Assert.Equal(FactTrustLevel.Measured, snapshotSpa.Trust);
        Assert.Equal(1d, snapshotSpa.NumericValue);
        var snapshotDsdt = snapshot.Facts.Single(f => f.Key == dsdt.Key);
        Assert.Equal(FactAvailability.Present, snapshotDsdt.Availability);
        Assert.Null(snapshotDsdt.NumericValue);
        Assert.Equal(dsdt.Value, snapshotDsdt.Value);

        using var json = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        var facts = json.RootElement.GetProperty("facts").EnumerateArray().ToArray();
        var storedSpa = facts.Single(f => f.GetProperty("key").GetString() == spa.Key);
        Assert.Equal(1d, storedSpa.GetProperty("numericValue").GetDouble());
        // HardwareSnapshotFact 省略預設 Present；typed state 仍須是 Present。
        Assert.False(storedSpa.TryGetProperty("availability", out _));
        Assert.Equal("Measured", storedSpa.GetProperty("trust").GetString());
        var storedDsdt = facts.Single(f => f.GetProperty("key").GetString() == dsdt.Key);
        Assert.False(storedDsdt.TryGetProperty("availability", out _));
        Assert.Equal(JsonValueKind.Null, storedDsdt.GetProperty("numericValue").ValueKind);
        Assert.Equal(dsdt.Value, storedDsdt.GetProperty("value").GetString());
        Assert.Contains("不是位址衝突", storedDsdt.GetProperty("value").GetString());
    }

    private sealed class Source(params byte[][] tables) : IAcpiTableSource
    {
        public bool Available => true;
        public string? UnavailableReason => null;
        public IReadOnlyList<byte[]> ReadAll() => tables;
    }

    private static byte[] Spa(int length, ushort flags)
    {
        var bytes = new byte[length];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), (ushort)length);
        if (length < 8) return bytes;
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(6), flags);
        if (length < 56) return bytes;
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), 3);
        new Guid("66f0d379-b4f3-4074-ac43-0d3318b78cdb").ToByteArray().CopyTo(bytes, 16);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(32), 0x100000000);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(40), 0x40000000);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(48), 8);
        if (length >= 64)
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(56), 0x123456789ABCDEF0);
        return bytes;
    }

    private static byte[] Nfit(params byte[][] records)
    {
        byte[] table = Table("NFIT", 40 + records.Sum(r => r.Length));
        int offset = 40;
        foreach (byte[] record in records)
        {
            record.CopyTo(table, offset);
            offset += record.Length;
        }
        Seal(table);
        return table;
    }

    private static byte[] Facp(uint dsdt, ulong xDsdt, int length = 276)
    {
        byte[] bytes = Table("FACP", length);
        bytes[8] = 6;
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(36), 0x4000);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(40), dsdt);
        if (length >= 148)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(132), 0x4000);
            BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(140), xDsdt);
        }
        Seal(bytes);
        return bytes;
    }

    private static byte[] Table(string signature, int length)
    {
        byte[] bytes = new byte[length];
        Encoding.ASCII.GetBytes(signature).CopyTo(bytes, 0);
        bytes[8] = 1;
        Encoding.ASCII.GetBytes("TEST  ").CopyTo(bytes, 10);
        Encoding.ASCII.GetBytes("WIRETEST").CopyTo(bytes, 16);
        Seal(bytes);
        return bytes;
    }

    private static void Seal(byte[] bytes)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)bytes.Length);
        bytes[9] = 0;
        int sum = 0;
        foreach (byte value in bytes) sum += value;
        bytes[9] = unchecked((byte)-sum);
    }
}

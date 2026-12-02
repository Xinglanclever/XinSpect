using System;
using System.Buffers.Binary;
using System.Linq;
using System.Text;
using Xunit;
using XinSpect;

namespace XinSpect.Tests;

/// <summary>Raw table -> public parser -> supplied-row service -> actual UI collection.</summary>
public sealed class SmbiosUiProcessorFormatTests
{
    private static byte[] Processor(int length, ushort maximum = 6000, ushort boot = 3000,
        ushort external = 100, byte serialIndex = 4, byte partIndex = 5)
    {
        var d = new byte[length];
        d[0] = 4; d[1] = (byte)length;
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(2), 0x0400);
        d[0x04] = 1; d[0x05] = 3; d[0x06] = 0xB3; d[0x07] = 2;
        d[0x10] = 3; d[0x18] = 0x41;
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(0x12), external);
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(0x14), maximum);
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(0x16), boot);
        if (length >= 0x23)
        {
            Array.Fill(d, (byte)0xFF, 0x1A, 6); // Cache structures not provided in 2.3+.
            d[0x20] = serialIndex; d[0x22] = partIndex;
        }
        return d;
    }

    private static SmbiosRow[] Rows(byte[] formatted)
    {
        // Real adjacent strings ensure later fields cannot be read out of the formatted area.
        byte[] strings = Encoding.Latin1.GetBytes(
            "CPU0\0FixtureVendor\0FixtureCPU\0fixture-serial\0fixture-part\0\0");
        var records = SmbiosParser.Parse(formatted.Concat(strings).ToArray());
        Assert.Equal(formatted.Length, Assert.Single(records).Length);
        var service = new SmbiosService(records); // Internal supplied-row constructor; no native I/O.
        Assert.True(service.Available);
        return service.Processor.ToArray();
    }

    private static string Value(SmbiosRow[] rows, string key)
        => Assert.Single(rows, r => r.Key == key).Value;

    [Fact]
    public void Complete23hFormatRetainsSerialAndPartBeforeTheLaterCountBoundary()
    {
        var rows = Rows(Processor(0x23));
        Assert.Equal("CPU0", Value(rows, "插槽"));
        Assert.Equal("FixtureVendor", Value(rows, "製造商"));
        Assert.Equal("FixtureCPU", Value(rows, "版本"));
        Assert.Equal("fixture-serial", Value(rows, "序號"));
        Assert.Equal("fixture-part", Value(rows, "型號"));
        Assert.DoesNotContain(rows, r => r.Key is "核心數" or "啟用核心數" or "執行緒數");
    }

    [Theory]
    [InlineData(0, 0, false, false)]
    [InlineData(6, 6, false, false)]
    [InlineData(4, 0, true, false)]
    [InlineData(0, 5, false, true)]
    public void MissingOrOutOfRangeStringIndexesDoNotCreateIdentityRows(
        int serialIndex, int partIndex, bool hasSerial, bool hasPart)
    {
        var rows = Rows(Processor(0x23, serialIndex: (byte)serialIndex, partIndex: (byte)partIndex));
        Assert.Equal(hasSerial, rows.Any(r => r.Key == "序號"));
        Assert.Equal(hasPart, rows.Any(r => r.Key == "型號"));
        if (hasSerial) Assert.Equal("fixture-serial", Value(rows, "序號"));
        if (hasPart) Assert.Equal("fixture-part", Value(rows, "型號"));
    }

    [Fact]
    public void Historical1AhFormatKeepsBasicRowsWithoutReadingLaterIdentityOrCounts()
    {
        var rows = Rows(Processor(0x1A));
        Assert.Equal(new[] { "插槽", "製造商", "版本", "插槽支援最高時脈", "開機時處理器時脈" },
            rows.Select(r => r.Key).ToArray());
        Assert.Equal("CPU0", Value(rows, "插槽"));
        Assert.Equal("FixtureVendor", Value(rows, "製造商"));
        Assert.Equal("FixtureCPU", Value(rows, "版本"));
    }

    [Fact]
    public void Complete28hFormatPreservesTheThreeByteCountsAndIdentityValues()
    {
        var d = Processor(0x28);
        d[0x23] = 8; d[0x24] = 6; d[0x25] = 16;
        var rows = Rows(d);
        Assert.Equal("8", Value(rows, "核心數"));
        Assert.Equal("6", Value(rows, "啟用核心數"));
        Assert.Equal("16", Value(rows, "執行緒數"));
        Assert.Equal("fixture-serial", Value(rows, "序號"));
        Assert.Equal("fixture-part", Value(rows, "型號"));
    }

    [Fact]
    public void ClockLabelsStateSocketCapabilityAndBootTimeWhileKeepingTheirMhzValues()
    {
        var rows = Rows(Processor(0x1A));
        Assert.Equal("6000 MHz", Value(rows, "插槽支援最高時脈"));
        Assert.Equal("3000 MHz", Value(rows, "開機時處理器時脈"));
        Assert.DoesNotContain(rows, r => r.Key is "標稱最大時脈" or "目前時脈" or "外部時脈");
    }

    [Theory]
    [InlineData(0, 0, 0, false, false, false)]
    [InlineData(6000, 0, 100, true, false, true)]
    [InlineData(0, 3000, 100, false, true, false)]
    [InlineData(0, 0, 100, false, false, true)]
    public void ZeroClockFieldsAndTheExistingExternalFallbackKeepTheirOriginalPolicy(
        int maximum, int boot, int external, bool hasMaximum, bool hasBoot, bool hasExternal)
    {
        var rows = Rows(Processor(0x1A, (ushort)maximum, (ushort)boot, (ushort)external));
        Assert.Equal(hasMaximum, rows.Any(r => r.Key == "插槽支援最高時脈"));
        Assert.Equal(hasBoot, rows.Any(r => r.Key == "開機時處理器時脈"));
        Assert.Equal(hasExternal, rows.Any(r => r.Key == "外部時脈"));
        if (hasMaximum) Assert.Equal($"{maximum} MHz", Value(rows, "插槽支援最高時脈"));
        if (hasBoot) Assert.Equal($"{boot} MHz", Value(rows, "開機時處理器時脈"));
        if (hasExternal) Assert.Equal($"{external} MHz", Value(rows, "外部時脈"));
        Assert.DoesNotContain(rows, r => r.Value == "0 MHz");
    }
}

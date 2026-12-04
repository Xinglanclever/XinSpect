using System.Runtime.InteropServices;
using Xunit;

namespace XinSpect.Tests;

public sealed class PlatformTrustFieldCollectionTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void InvalidWmiArraysCannotBecomeAnEmptyOrPartiallyKnownServiceList(int scenario)
    {
        object? input = scenario switch
        {
            0 => null,
            1 => "1,2",
            2 => new[] { -1 },
            3 => new object?[] { 1u, null },
            4 => new[] { 1.2 },
            5 => new object[] { 1u, "2" },
            6 => new uint[1, 1],
            _ => new object[] { 1u, ulong.MaxValue }
        };
        var codes = PlatformTrustService.ToUIntArray(input);
        Assert.Null(codes);
        Assert.Equal("—（讀不到）", PlatformTrustDecoder.DescribeServices(codes));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void IntegralWmiCodesPreserveGenuineEmptyZeroAndUnknownValues(int scenario)
    {
        object input = scenario switch
        {
            0 => Array.Empty<uint>(),
            1 => new[] { 0 },
            2 => new uint[] { 1, 2, 99 },
            _ => new object[] { (byte)1, (short)2, (long)99 }
        };
        var codes = PlatformTrustService.ToUIntArray(input);
        Assert.NotNull(codes);
        if (scenario < 2) Assert.Equal("無（空清單或僅含 0）", PlatformTrustDecoder.DescribeServices(codes));
        else
        {
            Assert.Equal(new uint[] { 1, 2, 99 }, codes);
            Assert.Contains("未知代碼 99", PlatformTrustDecoder.DescribeServices(codes));
        }
    }

    [Fact]
    public void IntegralWmiCodesAreCopiedBeforeTheProviderCanReuseTheBuffer()
    {
        uint[] values = [1, 2];
        var result = PlatformTrustService.ToUIntArray(values);
        values[0] = 99;
        Assert.Equal(new uint[] { 1, 2 }, result);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(5u)]
    [InlineData(0x80000005u)]
    public void NativeRowDecodesOnlyAValidSingleEightByteResponse(uint options)
    {
        int calls = 0;
        var row = PlatformTrustService.ReadCodeIntegrity((cls, buffer, length) =>
        {
            calls++;
            Assert.Equal(103, cls);
            Assert.Equal(8, length);
            Assert.Equal(8, Marshal.ReadInt32(buffer, 0));
            Assert.Equal(0, Marshal.ReadInt32(buffer, 4));
            Marshal.WriteInt32(buffer, 4, unchecked((int)options));
            return (0, 8);
        });
        Assert.Equal(1, calls);
        Assert.Contains($"Options＝0x{options:X8}", row.Note);
        if (options == 0) Assert.Equal("未啟用（Options 為 0）", row.Value);
        else Assert.Contains("已啟用", row.Value);
        if ((options & 0x80000000) != 0) Assert.Contains("未識別位元 0x80000000", row.Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(9)]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public void SuccessfulNativeStatusWithInvalidReturnedSizeDoesNotPublishOptions(int returned)
    {
        var row = PlatformTrustService.ReadCodeIntegrity((_, buffer, _) =>
        {
            Marshal.WriteInt32(buffer, 4, 0x401);
            return (0, returned);
        });
        Assert.Contains("回傳長度不符", row.Value);
        Assert.DoesNotContain("HVCI 核心模式已啟用", row.Value);
        Assert.DoesNotContain("Options 為 0", row.Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(9)]
    public void WrongStructureLengthIsNotAcceptedEvenWithAFullReturnedBuffer(int header)
    {
        var row = PlatformTrustService.ReadCodeIntegrity((_, buffer, _) =>
        {
            Marshal.WriteInt32(buffer, 0, header);
            Marshal.WriteInt32(buffer, 4, 0x401);
            return (0, 8);
        });
        Assert.Contains("結構長度不符", row.Value);
        Assert.DoesNotContain("HVCI 核心模式已啟用", row.Value);
    }

    [Fact]
    public void FailedNtStatusCannotLeakUnqualifiedBufferOptions()
    {
        var row = PlatformTrustService.ReadCodeIntegrity((_, buffer, _) =>
        {
            Marshal.WriteInt32(buffer, 4, 0x401);
            return (unchecked((int)0xC0000004u), 8);
        });
        Assert.Contains("NTSTATUS 0xC0000004", row.Value);
        Assert.DoesNotContain("HVCI", row.Value);
    }

    [Fact]
    public void QueryExceptionBecomesAnUnknownRowWithoutItsPrivateMessage()
    {
        var row = PlatformTrustService.ReadCodeIntegrity((_, _, _) => throw new DllNotFoundException("private-path-marker"));
        Assert.Contains("DllNotFoundException", row.Value);
        Assert.DoesNotContain("private-path-marker", row.Value);
        Assert.DoesNotContain("Options 為 0", row.Value);
    }

    [Fact]
    public void EnglishUnknownIntegrityBitsRetainTheirRawMask()
    {
        string text = EnglishStrings.TranslateProductText(PlatformTrustDecoder.DescribeCodeIntegrity(0x80000000));
        Assert.Contains("Unrecognized bits 0x80000000", text);
        Assert.DoesNotMatch("[\u3400-\u9fff]", text);
    }
}

using System.Text;
using Xunit;

namespace XinSpect.Tests;

// Original public decoder fixtures. Expectations are literal text, not another decoder's output.
public sealed class CpuIdBrandEvidenceTests
{
    [Fact]
    public void FirstNulEndsTheBrandBeforeAnEngineeringSampleSuffix()
        => Assert.Equal("Intel(R) CPU", CpuIdService.Decoder.DecodeBrand(Pad("Intel(R) CPU\0 QS")));

    [Fact]
    public void InitialNulDoesNotExposeANameFromUnusedTailBytes()
        => Assert.Equal("—", CpuIdService.Decoder.DecodeBrand(Pad("\0Intel(R) CPU ES")));

    [Fact]
    public void SurroundingAsciiPaddingIsRemovedWithoutChangingInternalSpaces()
        => Assert.Equal("Intel(R)  CPU", CpuIdService.Decoder.DecodeBrand(Pad("     Intel(R)  CPU    ")));

    [Theory]
    [InlineData(1)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(13)]
    [InlineData(27)]
    [InlineData(31)]
    [InlineData(127)]
    [InlineData(128)]
    [InlineData(255)]
    public void ControlOrNonAsciiBeforeNulIsUnavailableInsteadOfAReplacementBrand(int code)
    {
        var raw = Pad("Intel CPU");
        raw[5] = (byte)code;
        Assert.Equal("—", CpuIdService.Decoder.DecodeBrand(raw));
    }

    [Fact]
    public void BytesAfterTheTerminatorDoNotCorruptTheVisibleName()
    {
        var raw = Pad("Intel(R) CPU");
        raw[13] = 255;
        raw[14] = 10;
        Assert.Equal("Intel(R) CPU", CpuIdService.Decoder.DecodeBrand(raw));
    }

    [Theory]
    [InlineData(49)]
    [InlineData(96)]
    public void BufferBeyondTheThreeLeafPayloadIsRejected(int length)
        => Assert.Equal("—", CpuIdService.Decoder.DecodeBrand(Enumerable.Repeat((byte)'A', length).ToArray()));

    [Fact]
    public void MissingBufferIsUnavailableRatherThanAnEscapingException()
        => Assert.Equal("—", CpuIdService.Decoder.DecodeBrand(null!));

    [Theory]
    [InlineData("")]
    [InlineData("        ")]
    public void EmptyOrPaddingOnlyDoesNotBecomeAUsableName(string text)
        => Assert.Equal("—", CpuIdService.Decoder.DecodeBrand(Pad(text)));

    [Theory]
    [InlineData("Genuine Intel(R) CPU")]
    [InlineData("AMD Ryzen 9 7950X 16-Core Processor")]
    [InlineData("CPU @ 3.20GHz")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void PrintableNamesArePreservedWithoutFrequencyInference(string text)
        => Assert.Equal(text, CpuIdService.Decoder.DecodeBrand(Pad(text)));

    private static byte[] Pad(string text)
    {
        var raw = new byte[48];
        Encoding.ASCII.GetBytes(text).CopyTo(raw, 0);
        return raw;
    }
}

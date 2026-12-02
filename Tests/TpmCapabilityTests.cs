using Xunit;

namespace XinSpect.Tests;

// Specification-shaped synthetic wire bytes; not a hardware capture.
internal static class TpmCapabilityWire
{
    internal static byte[] Algorithms => Convert.FromHexString(
        "80010000001900000000000000000000000001000B00000004");
    internal static byte[] AlgorithmsMixed => Convert.FromHexString(
        "80010000002500000000000000000000000003000400000004000B00000004000100000001");
    internal static byte[] Fixed => Convert.FromHexString(
        "80010000002B0000000000000000060000000300000100322E3000000001020000007400000105494E5443");
    internal static byte[] Variable => Convert.FromHexString(
        "8001000000230000000000000000060000000200000200000000030000020180000007");
    internal static byte[] VariableZero => Convert.FromHexString(
        "8001000000230000000000000000060000000200000200000000000000020100000000");
    internal static byte[] Empty(uint capability) => capability == Tpm2.CapAlgorithms
        ? Convert.FromHexString("80010000001300000000000000000000000000")
        : Convert.FromHexString("80010000001300000000000000000600000000");
    internal static byte[] Error => Convert.FromHexString("80010000000A0000014C");

    internal static void PutU32(byte[] bytes, int offset, uint value)
    {
        bytes[offset] = (byte)(value >> 24); bytes[offset + 1] = (byte)(value >> 16);
        bytes[offset + 2] = (byte)(value >> 8); bytes[offset + 3] = (byte)value;
    }
}

public class TpmCapabilityTests
{
    [Fact]
    public void AlgorithmWireRetainsCountForTheRealDecoder()
    {
        var data = Tpm2.GetCapabilityData(TpmCapabilityWire.Algorithms, out var rc, out var cap, out var count);
        Assert.Equal(0u, rc); Assert.Equal(Tpm2.CapAlgorithms, cap); Assert.Equal(1u, count);
        Assert.Equal(Convert.FromHexString("00000001000B00000004"), data);
        var algorithm = Assert.Single(Tpm2.DecodeAlgProperties(data!));
        Assert.Equal(Tpm2.AlgSha256, algorithm.Alg); Assert.Equal(4u, algorithm.Flags);
    }

    [Fact]
    public void MultipleAlgorithmsKeepTheirIdsAndFlags()
    {
        var data = Tpm2.GetCapabilityData(TpmCapabilityWire.AlgorithmsMixed, out _, out _, out var count);
        Assert.Equal(3u, count); Assert.NotNull(data);
        var algorithms = Tpm2.DecodeAlgProperties(data!);
        Assert.Equal(new ushort[] { 0x0004, 0x000B, 0x0001 }, algorithms.Select(x => x.Alg).ToArray());
        Assert.Equal(new uint[] { 4, 4, 1 }, algorithms.Select(x => x.Flags).ToArray());
    }

    [Fact]
    public void FixedAndVariableWireRetainPropertyIdsAndValues()
    {
        var data = Tpm2.GetCapabilityData(TpmCapabilityWire.Fixed, out _, out var cap, out var count);
        Assert.Equal(Tpm2.CapTpmProperties, cap); Assert.Equal(3u, count); Assert.NotNull(data);
        Assert.Equal(new[] { new Tpm2.TpmProperty(0x100, 0x322E3000), new Tpm2.TpmProperty(0x102, 116),
            new Tpm2.TpmProperty(0x105, 0x494E5443) }, Tpm2.DecodeTpmProperties(data!).ToArray());
        var variable = Tpm2.GetCapabilityData(TpmCapabilityWire.Variable, out _, out _, out var variableCount);
        Assert.Equal(2u, variableCount); Assert.NotNull(variable);
        Assert.Equal(new[] { new Tpm2.TpmProperty(0x200, 3), new Tpm2.TpmProperty(0x201, 0x80000007) },
            Tpm2.DecodeTpmProperties(variable!).ToArray());
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(6u)]
    public void ExactNineteenByteZeroCountReplyIsValid(uint selector)
    {
        var response = TpmCapabilityWire.Empty(selector);
        Assert.Equal(19, response.Length);
        var data = Tpm2.GetCapabilityData(response, out var rc, out var cap, out var count);
        Assert.Equal(0u, rc); Assert.Equal(selector, cap); Assert.Equal(0u, count);
        Assert.Equal(new byte[4], data);
        Assert.Empty(Tpm2.DecodeAlgProperties(data!)); Assert.Empty(Tpm2.DecodeTpmProperties(data!));
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    [InlineData(5)] [InlineData(6)] [InlineData(7)] [InlineData(8)] [InlineData(9)]
    [InlineData(10)] [InlineData(11)] [InlineData(12)] [InlineData(13)] [InlineData(14)]
    [InlineData(15)] [InlineData(16)] [InlineData(17)] [InlineData(18)]
    public void EveryShortPhysicalSuccessPrefixReturnsNull(int length)
    {
        var shortReply = TpmCapabilityWire.Empty(0)[..length];
        Assert.Null(Tpm2.GetCapabilityData(shortReply, out _, out _, out _));
    }

    [Theory]
    [InlineData(0u)] [InlineData(1u)] [InlineData(2u)] [InlineData(3u)] [InlineData(4u)]
    [InlineData(5u)] [InlineData(6u)] [InlineData(7u)] [InlineData(8u)] [InlineData(9u)]
    [InlineData(10u)] [InlineData(11u)] [InlineData(12u)] [InlineData(13u)] [InlineData(14u)]
    [InlineData(15u)] [InlineData(16u)] [InlineData(17u)] [InlineData(18u)]
    public void EveryShortDeclaredSuccessExtentReturnsNull(uint declared)
    {
        var response = TpmCapabilityWire.Algorithms;
        TpmCapabilityWire.PutU32(response, 2, declared);
        Assert.Null(Tpm2.GetCapabilityData(response, out _, out _, out _));
    }

    [Theory]
    [InlineData(26u)]
    [InlineData(uint.MaxValue)]
    public void DeclaredExtentBeyondThePhysicalBufferReturnsNull(uint declared)
    {
        var response = TpmCapabilityWire.Algorithms;
        TpmCapabilityWire.PutU32(response, 2, declared);
        Assert.Null(Tpm2.GetCapabilityData(response, out _, out _, out _));
    }

    [Fact]
    public void BytesOutsideDeclaredExtentAreNotPartOfTheList()
    {
        var response = TpmCapabilityWire.Algorithms.Concat(new byte[] { 0xA5, 0x5A }).ToArray();
        var data = Tpm2.GetCapabilityData(response, out _, out _, out var count);
        Assert.Equal(1u, count); Assert.Equal(10, data!.Length);
        Assert.Equal(Tpm2.AlgSha256, Assert.Single(Tpm2.DecodeAlgProperties(data)).Alg);
        TpmCapabilityWire.PutU32(response, 2, (uint)response.Length);
        Assert.Null(Tpm2.GetCapabilityData(response, out _, out _, out _));
    }

    [Fact]
    public void TenByteTpmErrorPreservesTheRealReturnCode()
    {
        Assert.Null(Tpm2.GetCapabilityData(TpmCapabilityWire.Error, out var rc, out var cap, out var count));
        Assert.Equal(0x14Cu, rc); Assert.Equal(0u, cap); Assert.Equal(0u, count);
    }

    [Fact]
    public void NullResponseIsUnavailable()
        => Assert.Null(Tpm2.GetCapabilityData(null!, out _, out _, out _));

    [Theory]
    [InlineData(0, 0x81)]
    [InlineData(1, 0x02)]
    [InlineData(10, 0x02)]
    public void InvalidSuccessTagOrYesNoMarkerIsRejected(int offset, int value)
    {
        var response = TpmCapabilityWire.Algorithms;
        response[offset] = (byte)value;
        Assert.Null(Tpm2.GetCapabilityData(response, out _, out _, out _));
    }

    [Fact]
    public void MoreDataYesKeepsTheCurrentPageDecodable()
    {
        var response = TpmCapabilityWire.Algorithms; response[10] = 1;
        var data = Tpm2.GetCapabilityData(response, out _, out _, out _);
        Assert.NotNull(data); Assert.Single(Tpm2.DecodeAlgProperties(data!));
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(6u)]
    public void KnownListCountMustMatchItsCompleteDeclaredEntries(uint selector)
    {
        var response = selector == 0 ? TpmCapabilityWire.Algorithms : TpmCapabilityWire.Fixed;
        TpmCapabilityWire.PutU32(response, 15, 2); // one algorithm or three properties physically present
        Assert.Null(Tpm2.GetCapabilityData(response, out _, out _, out _));
        var truncated = response[..^1]; TpmCapabilityWire.PutU32(truncated, 2, (uint)truncated.Length);
        Assert.Null(Tpm2.GetCapabilityData(truncated, out _, out _, out _));
    }

    [Theory]
    [InlineData(4097u)]
    [InlineData(uint.MaxValue)]
    public void ExcessiveCountReturnsNullBeforeAnyListArithmetic(uint count)
    {
        var response = TpmCapabilityWire.Empty(0); TpmCapabilityWire.PutU32(response, 15, count);
        Assert.Null(Tpm2.GetCapabilityData(response, out _, out _, out _));
    }

    [Theory]
    [InlineData(0u, 6)]
    [InlineData(6u, 8)]
    public void ExistingDecoderBudgetBoundaryIsInclusive(uint selector, int entrySize)
    {
        var response = new byte[19 + 4096 * entrySize];
        TpmCapabilityWire.Empty(selector).CopyTo(response, 0);
        TpmCapabilityWire.PutU32(response, 2, (uint)response.Length);
        TpmCapabilityWire.PutU32(response, 15, 4096);
        var data = Tpm2.GetCapabilityData(response, out _, out _, out var count);
        Assert.Equal(4096u, count); Assert.Equal(4 + 4096 * entrySize, data!.Length);
    }

    [Fact]
    public void UnknownCountBasedSelectorRemainsVisibleForCallerRejection()
    {
        var response = TpmCapabilityWire.Empty(0); TpmCapabilityWire.PutU32(response, 11, 0x12345678);
        Assert.Equal(new byte[4], Tpm2.GetCapabilityData(response, out _, out var cap, out var count));
        Assert.Equal(0x12345678u, cap); Assert.Equal(0u, count);
    }
}

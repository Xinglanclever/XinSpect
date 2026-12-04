using Xunit;

namespace XinSpect.Tests;

// Tests the public product mapping against literal words from Intel319433-063 Table1-3.
// This table projection is not evidence that the old native constructor was exercised.
public sealed class CpuIdFeatureEvidenceTests
{
    [Theory]
    [InlineData(7, 0, 3, 0x00400000u, "AMX-BF16")]
    [InlineData(7, 0, 3, 0x00800000u, "AVX-512FP16")]
    [InlineData(7, 0, 3, 0x01000000u, "AMX-TILE")]
    [InlineData(7, 0, 3, 0x02000000u, "AMX-INT8")]
    [InlineData(7, 1, 0, 0x00000020u, "AVX-512BF16")]
    [InlineData(7, 0, 2, 0x08000000u, "MOVDIRI")]
    [InlineData(7, 0, 2, 0x10000000u, "MOVDIR64B")]
    [InlineData(-1, 0, 2, 0x00000020u, "LZCNT")]
    [InlineData(7, 0, 2, 0x04000000u, "")]
    [InlineData(7, 1, 0, 0x00800000u, "")]
    [InlineData(7, 1, 0, 0x01000000u, "")]
    [InlineData(7, 1, 0, 0x02000000u, "")]
    [InlineData(-1, 0, 2, 0x00000010u, "")]
    [InlineData(-1, 0, 2, 0x00000100u, "PREFETCHW")]
    [InlineData(7, 0, 3, 0x00004000u, "SERIALIZE")]
    [InlineData(7, 0, 3, 0u, "")]
    public void ReportedRegisterBitsMapToTheDefinedCapabilities(int leaf, int subleaf, int register, uint word, string expected)
    {
        string names = string.Join(",", CpuIdService.Decoder.FeatureTable
            .Where(f => f.Leaf == leaf && f.SubLeaf == subleaf && f.Reg == register && (word & (1u << f.Bit)) != 0)
            .Select(f => f.Name));
        Assert.Equal(expected, names);
    }
}

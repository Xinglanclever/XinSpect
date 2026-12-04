using Xunit;

namespace XinSpect.Tests;

public sealed class CpuIdFeatureCollectionTests
{
    [Fact]
    public void MissingBasicAndExtendedLeavesDoNotInvokeReader()
    {
        var chips = CpuIdService.ReadFeatureChips(0, 0x80000000, (_, _) =>
            throw new InvalidOperationException("Unsupported leaf was read."));
        Assert.Empty(chips);
    }

    [Fact]
    public void BasicLeafOneDoesNotReadStructuredOrExtendedFeatures()
    {
        var reads = new List<(uint, int)>();
        var chips = CpuIdService.ReadFeatureChips(1, 0x80000000, (leaf, sub) =>
        {
            reads.Add((leaf, sub));
            return new CpuIdResult(0, 0, 0, 0x04000000);
        });
        Assert.Equal(new[] { (1u, 0) }, reads);
        var chip = Assert.Single(chips);
        Assert.Equal("SSE2", chip.Name);
        Assert.Equal("0x1/0 EDX.26", chip.Source);
    }

    [Fact]
    public void SubleafZeroMaximumPreventsUnsupportedSubleafRead()
    {
        var reads = new List<(uint, int)>();
        var chips = CpuIdService.ReadFeatureChips(7, 0x80000000, (leaf, sub) =>
        {
            reads.Add((leaf, sub));
            Assert.Equal(0, sub);
            return leaf == 7 ? new CpuIdResult(0, 0, 0, 0x01000000) : default;
        });
        Assert.Equal(new[] { (1u, 0), (7u, 0) }, reads);
        Assert.Equal("AMX-TILE", Assert.Single(chips).Name);
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(uint.MaxValue)]
    public void SupportedSubleafReportsAvx512Bf16SeparatelyFromAmx(uint maximumSubleaf)
    {
        var reads = new List<(uint, int)>();
        var chips = CpuIdService.ReadFeatureChips(7, 0x80000000, (leaf, sub) =>
        {
            reads.Add((leaf, sub));
            if (leaf != 7) return default;
            return sub == 0 ? new CpuIdResult(maximumSubleaf, 0, 0, 0x00400000)
                            : new CpuIdResult(0x00000020, 0, 0, 0);
        });
        Assert.Equal(new[] { (1u, 0), (7u, 0), (7u, 1) }, reads);
        Assert.Collection(chips,
            chip => { Assert.Equal("AMX-BF16", chip.Name); Assert.Equal("0x7/0 EDX.22", chip.Source); },
            chip => { Assert.Equal("AVX-512BF16", chip.Name); Assert.Equal("0x7/1 EAX.5", chip.Source); });
    }

    [Theory]
    [InlineData(7u, 0, 0u, 0x08000000u, 0u, "MOVDIRI", "0x7/0 ECX.27")]
    [InlineData(7u, 0, 0u, 0x10000000u, 0u, "MOVDIR64B", "0x7/0 ECX.28")]
    [InlineData(7u, 0, 0u, 0u, 0x00800000u, "AVX-512FP16", "0x7/0 EDX.23")]
    [InlineData(7u, 0, 0u, 0u, 0x02000000u, "AMX-INT8", "0x7/0 EDX.25")]
    [InlineData(0x80000001u, 0, 0u, 0x00000020u, 0u, "LZCNT", "0x80000001/0 ECX.5")]
    [InlineData(0x80000001u, 0, 0u, 0u, 0x80000000u, "", "")]
    [InlineData(7u, 0, 0u, 0u, 0x80000000u, "SSBD", "0x7/0 EDX.31")]
    public void PublishedChipRetainsActualLeafRegisterAndBit(uint fixtureLeaf, int fixtureSubleaf,
        uint eax, uint ecx, uint edx, string name, string source)
    {
        var chips = CpuIdService.ReadFeatureChips(7, 0x80000001, (leaf, sub) =>
            leaf == fixtureLeaf && sub == fixtureSubleaf ? new CpuIdResult(eax, 0, ecx, edx) : default);
        if (name.Length == 0) Assert.Empty(chips);
        else
        {
            var chip = Assert.Single(chips);
            Assert.Equal(name, chip.Name);
            Assert.Equal(source, chip.Source);
        }
    }

    [Fact]
    public void PreviouslyMisidentifiedBitsCannotPublishOldNames()
    {
        var chips = CpuIdService.ReadFeatureChips(7, 0x80000001, (leaf, sub) => (leaf, sub) switch
        {
            (7, 0) => new CpuIdResult(1, 0, 0x04000000, 0),
            (7, 1) => new CpuIdResult(0x03800000, 0, 0, 0),
            (0x80000001, 0) => new CpuIdResult(0, 0, 0x10, 0),
            _ => default
        });
        Assert.Empty(chips);
    }

    [Fact]
    public void EachLeafAndSubleafIsReadOnceForAllOfItsFlags()
    {
        var reads = new List<(uint, int)>();
        var chips = CpuIdService.ReadFeatureChips(7, 0x80000001, (leaf, sub) =>
        {
            reads.Add((leaf, sub));
            return new CpuIdResult(1, uint.MaxValue, uint.MaxValue, uint.MaxValue);
        });
        Assert.Equal(new[] { (1u, 0), (7u, 0), (7u, 1), (0x80000001u, 0) }, reads);
        Assert.Equal(chips.Count, chips.Select(chip => chip.Name).Distinct().Count());
        Assert.Contains(chips, chip => chip.Name == "FPU");
        Assert.Contains(chips, chip => chip.Name == "SSBD");
        Assert.Contains(chips, chip => chip.Name == "LM（64 位元）");
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(0x80000000u)]
    public void ExtendedMaximumIsCheckedAgainstActualUnsignedLeaf(uint maximumExtendedLeaf)
    {
        var chips = CpuIdService.ReadFeatureChips(0, maximumExtendedLeaf, (_, _) =>
            throw new InvalidOperationException("Extended maximum was bypassed."));
        Assert.Empty(chips);
    }

    [Fact]
    public void ReaderFailureIsNotConvertedToSuccessfulPartialCollection()
    {
        var error = new InvalidOperationException("fixture");
        var thrown = Assert.Throws<InvalidOperationException>(() =>
            CpuIdService.ReadFeatureChips(7, 0x80000000, (leaf, _) =>
                leaf == 1 ? new CpuIdResult(0, 0, 0, 1) : throw error));
        Assert.Same(error, thrown);
    }
}

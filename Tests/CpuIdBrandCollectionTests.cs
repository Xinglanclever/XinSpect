using Xunit;

namespace XinSpect.Tests;

public sealed class CpuIdBrandCollectionTests
{
    [Theory]
    [InlineData(0u)]
    [InlineData(0x80000000u)]
    [InlineData(0x80000003u)]
    public void UnsupportedBrandLeavesAreNeverQueried(uint maxExtendedLeaf)
        => Assert.Equal("—", CpuIdService.ReadBrandText(maxExtendedLeaf,
            _ => throw new InvalidOperationException("Unsupported leaf read")));

    [Theory]
    [InlineData(0x80000004u)]
    [InlineData(0x80000008u)]
    public void TheThreeLeavesAreReadOnceInOrderAndPackedLittleEndian(uint maxExtendedLeaf)
    {
        var reads = new List<uint>();
        string brand = CpuIdService.ReadBrandText(maxExtendedLeaf, leaf =>
        {
            reads.Add(leaf);
            return leaf switch
            {
                // Intel319433-063 Table1-8: the literal Pentium4 brand register fixture.
                0x80000002 => new(0x20202020, 0x20202020, 0x20202020, 0x6E492020),
                0x80000003 => new(0x286C6574, 0x50202952, 0x69746E65, 0x52286D75),
                0x80000004 => new(0x20342029, 0x20555043, 0x30303531, 0x007A484D),
                _ => throw new InvalidOperationException("Wrong leaf")
            };
        });
        Assert.Equal(new uint[] { 0x80000002, 0x80000003, 0x80000004 }, reads);
        Assert.Equal("Intel(R) Pentium(R) 4 CPU 1500MHz", brand);
    }

    [Fact]
    public void AnyMissingReadFailsTheCompositeInsteadOfReturningAPartialBrand()
        => Assert.Throws<InvalidOperationException>(() => CpuIdService.ReadBrandText(0x80000004,
            leaf => leaf == 0x80000003 ? throw new InvalidOperationException("read failed") : new(0x20202020, 0, 0, 0)));

    [Fact]
    public void MalformedRegisterByteDoesNotTurnIntoAQuestionMarkBrand()
        => Assert.Equal("—", CpuIdService.ReadBrandText(0x80000004,
            leaf => leaf == 0x80000002 ? new(0x80808080, 0, 0, 0) : new(0, 0, 0, 0)));

    [Fact]
    public void UnavailableBrandDoesNotBecomeAPresentVerificationFact()
    {
        var facts = CpuIdVerifyFacts.ReadBrandFacts(0x80000003,
            _ => throw new InvalidOperationException("Unsupported read"), new DateTime(2026,12,4));
        Assert.Empty(facts);
        var finding = VerifyEngine.Run(new VerifyFacts(facts)).Single(f => f.Id == "R-CPU-02");
        Assert.Equal(VerifyVerdict.Unread, finding.Verdict);
    }

    [Fact]
    public void VerificationUsesTheSameTerminatorAndDoesNotSeeTheUnusedEsTail()
    {
        var facts = CpuIdVerifyFacts.ReadBrandFacts(0x80000004, leaf => leaf switch
        {
            0x80000002 => new(0x555043, 0x534520, 0, 0), // CPU NUL, then an unused ES suffix.
            _ => new(0, 0, 0, 0)
        }, new DateTime(2026,12,4));
        var fact = Assert.Single(facts);
        Assert.Equal(FactId.CpuBrandString, fact.Id);
        Assert.Equal("CPU", fact.Value);
        var finding = VerifyEngine.Run(new VerifyFacts(facts)).Single(f => f.Id == "R-CPU-02");
        Assert.Equal(VerifyVerdict.Match, finding.Verdict);
    }
}

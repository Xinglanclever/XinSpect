using Xunit;

namespace XinSpect.Tests;

public sealed class CpuIdCacheVerificationFactsTests
{
    private static readonly DateTime At = new(2026, 12, 4, 15, 30, 0, DateTimeKind.Utc);
    private static CpuTopology Topology(int cores = 18) => new()
        { Loaded = true, PhysicalCores = cores, LogicalProcessors = cores * 2, PhysicalPackages = 2 };
    private static VerifyFact Get(IReadOnlyList<VerifyFact> facts, FactId id) => facts.Single(f => f.Id == id);

    [Fact]
    public void EveryLocalDescriptorIsRetainedWithoutInventingMachineTotals()
    {
        var reads = new List<(uint Leaf, uint Subleaf)>();
        var facts = CpuIdVerifyFacts.ReadCacheVerificationFacts(7, (leaf, subleaf) =>
        {
            reads.Add((leaf, subleaf));
            return (leaf, subleaf) switch
            {
                (4, 0) => new(0x00004043, 0x01C0003F, 511, 0),   // L2: 256 KiB, sharing-ID bound 2.
                (4, 1) => new(0x000FC063, 0x03C0003F, 8191, 0),  // L3: 8 MiB, bound 64.
                (4, 2) => new(0x0000C043, 0x03C0003F, 1023, 0),  // L2: 1 MiB, bound 4.
                (4, 3) => new(0x0007C063, 0x01C0003F, 8191, 0),  // L3: 4 MiB, bound 32.
                (4, 4) => default,
                (7, 0) => new(0, 0, 0, 0x8000),
                _ => throw new InvalidOperationException("Unexpected CPUID request")
            };
        }, Topology(), At);

        Assert.Equal(new (uint, uint)[] { (4, 0), (4, 1), (4, 2), (4, 3), (4, 4), (7, 0) }, reads);
        var l3 = Get(facts, FactId.CpuL3Bytes);
        var l2 = Get(facts, FactId.CpuL2TotalBytes);
        foreach (var fact in new[] { l3, l2 })
        {
            Assert.Null(fact.Numeric);
            Assert.Equal("B", fact.Unit);
            Assert.Equal(FactSource.Cpuid, fact.Source);
            Assert.Equal(FactTrust.Derived, fact.Trust);
            Assert.Contains("整機總量未核實", fact.Value);
            Assert.Contains("親和性", fact.Method);
        }
        Assert.Contains("8388608 B", l3.Value);
        Assert.Contains("4194304 B", l3.Value);
        Assert.Contains("EAX=0x000FC063, EBX=0x03C0003F, ECX=0x00001FFF, EDX=0x00000000", l3.Value);
        Assert.Contains("共享 ID 上界 64", l3.Value);
        Assert.Contains("262144 B", l2.Value);
        Assert.Contains("1048576 B", l2.Value);
        var cores = Get(facts, FactId.CpuPhysicalCores);
        Assert.Equal(18d, cores.Numeric);
        Assert.Equal(FactSource.Derived, cores.Source);
        Assert.Equal(FactTrust.Derived, cores.Trust);
        Assert.Contains("GetLogicalProcessorInformationEx", cores.Method);
        Assert.Equal(1d, Get(facts, FactId.CpuIsHybrid).Numeric);
        Assert.All(facts, f => Assert.Equal(At, f.ReadAt));
        var finding = VerifyEngine.Run(new VerifyFacts(facts)).Single(f => f.Id == "R-CPU-03");
        Assert.Equal(VerifyVerdict.Unread, finding.Verdict);
        Assert.Equal(facts, finding.Evidence);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(3u)]
    public void MissingLeavesAreNeverReadAndDoNotHideWindowsCoreCount(uint maxLeaf)
    {
        var facts = CpuIdVerifyFacts.ReadCacheVerificationFacts(maxLeaf,
            (_, _) => throw new InvalidOperationException("Unsupported request"), Topology(), At);
        Assert.Equal(18d, Get(facts, FactId.CpuPhysicalCores).Numeric);
        Assert.Null(Get(facts, FactId.CpuL3Bytes).Numeric);
        Assert.Null(Get(facts, FactId.CpuL2TotalBytes).Numeric);
        Assert.Null(Get(facts, FactId.CpuIsHybrid).Numeric);
        Assert.Contains("小於 4", Get(facts, FactId.CpuL3Bytes).Value);
        Assert.Contains("小於 7", Get(facts, FactId.CpuIsHybrid).Value);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(2u)]
    public void ReadFailurePreservesPriorObservationsAndIndependentFacts(uint failAt)
    {
        var reads = new List<(uint, uint)>();
        var facts = CpuIdVerifyFacts.ReadCacheVerificationFacts(7, (leaf, subleaf) =>
        {
            reads.Add((leaf, subleaf));
            if (leaf == 7) return default;
            if (subleaf == failAt) throw new InvalidOperationException("Synthetic read failure");
            return subleaf == 0 ? new(0x43, 0x01C0003F, 511, 0) : new(0x63, 0x03C0003F, 8191, 0);
        }, Topology(), At);
        Assert.Equal((int)failAt + 1, reads.Count(r => r.Item1 == 4));
        Assert.Equal(18d, Get(facts, FactId.CpuPhysicalCores).Numeric);
        Assert.Equal(0d, Get(facts, FactId.CpuIsHybrid).Numeric);
        foreach (var id in new[] { FactId.CpuL3Bytes, FactId.CpuL2TotalBytes })
        {
            Assert.Null(Get(facts, id).Numeric);
            Assert.Contains("讀取／解碼失敗", Get(facts, id).Value);
        }
        if (failAt > 0) Assert.Contains("262144 B", Get(facts, FactId.CpuL2TotalBytes).Value);
        if (failAt > 1) Assert.Contains("8388608 B", Get(facts, FactId.CpuL3Bytes).Value);
    }

    [Fact]
    public void SixteenUnterminatedSubleavesAreExplicitlyPartial()
    {
        int reads = 0;
        var facts = CpuIdVerifyFacts.ReadCacheVerificationFacts(4, (leaf, _) =>
        {
            Assert.Equal(4u, leaf);
            reads++;
            return new(0x63, 0, 0, 0);
        }, Topology(), At);
        Assert.Equal(16, reads);
        var l3 = Get(facts, FactId.CpuL3Bytes);
        Assert.Null(l3.Numeric);
        Assert.Contains("16 個子葉預算", l3.Value);
        Assert.Contains("尚未觀察到 type 0", l3.Value);
    }

    [Fact]
    public void TerminatorDoesNotTurnUnobservedCacheLevelsIntoZeroTotals()
    {
        int reads = 0;
        var facts = CpuIdVerifyFacts.ReadCacheVerificationFacts(4, (_, subleaf) =>
        {
            Assert.Equal(0u, subleaf);
            reads++;
            return new(0, uint.MaxValue, uint.MaxValue, uint.MaxValue);
        }, null, At);
        Assert.Equal(1, reads);
        foreach (var id in new[] { FactId.CpuL3Bytes, FactId.CpuL2TotalBytes })
        {
            Assert.Null(Get(facts, id).Numeric);
            Assert.Contains("不代表全機沒有該層快取", Get(facts, id).Value);
            Assert.Contains("type 0 終止", Get(facts, id).Value);
        }
    }

    [Theory]
    [InlineData(0x7FFFFFFFu, "9223372036854775808 B", "2147483648 sets")]
    [InlineData(0xFFFFFFFFu, "18446744073709551616 B", "4294967296 sets")]
    public void WideGeometryIsPreservedAsLocalEvidenceWithoutNarrowing(uint ecx, string capacity, string sets)
    {
        var facts = CpuIdVerifyFacts.ReadCacheVerificationFacts(4, (_, subleaf) =>
            subleaf == 0 ? new(0x63, uint.MaxValue, ecx, 0) : default, Topology(), At);
        var l3 = Get(facts, FactId.CpuL3Bytes);
        Assert.Null(l3.Numeric);
        Assert.Contains(capacity, l3.Value);
        Assert.Contains(sets, l3.Value);
    }

    [Theory]
    [InlineData(0x64u)] // Reserved type 4 at level 3.
    [InlineData(0x03u)] // Unified cache with reserved level 0.
    public void UnrecognizedGeometryKeepsRawEvidenceAndStopsInterpretation(uint eax)
    {
        int reads = 0;
        var facts = CpuIdVerifyFacts.ReadCacheVerificationFacts(4, (_, _) =>
        {
            reads++;
            return new(eax, 0x12345678, 0x9ABCDEF0, 0);
        }, Topology(), At);
        Assert.Equal(1, reads);
        Assert.Contains("未識別", Get(facts, FactId.CpuL3Bytes).Value);
        Assert.Contains("EBX=0x12345678, ECX=0x9ABCDEF0", Get(facts, FactId.CpuL3Bytes).Value);
        Assert.Null(Get(facts, FactId.CpuL3Bytes).Numeric);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void UnavailableTopologyNeverBecomesANativeCoreCount(int scenario)
    {
        CpuTopology? topology = scenario switch
        {
            0 => null,
            1 => new() { Loaded = false, PhysicalCores = 18 },
            _ => new() { Loaded = true, PhysicalCores = 0 }
        };
        var facts = CpuIdVerifyFacts.ReadCacheVerificationFacts(4, (_, _) => default, topology, At);
        var core = Get(facts, FactId.CpuPhysicalCores);
        Assert.Null(core.Numeric);
        Assert.Equal(FactSource.Derived, core.Source);
        Assert.Equal(FactTrust.Derived, core.Trust);
        Assert.Contains("未取得", core.Value);
        Assert.Equal(VerifyVerdict.Unread, VerifyEngine.Run(new VerifyFacts(facts)).Single(f => f.Id == "R-CPU-03").Verdict);
    }

    [Fact]
    public void HybridReadFailureDoesNotBecomeFalseOrDiscardCoreCount()
    {
        var facts = CpuIdVerifyFacts.ReadCacheVerificationFacts(7, (leaf, _) =>
            leaf == 7 ? throw new InvalidOperationException("Synthetic hybrid read failure") : default, Topology(), At);
        Assert.Null(Get(facts, FactId.CpuIsHybrid).Numeric);
        Assert.Contains("讀取失敗", Get(facts, FactId.CpuIsHybrid).Value);
        Assert.Equal(18d, Get(facts, FactId.CpuPhysicalCores).Numeric);
    }
}

using Xunit;

namespace XinSpect.Tests;

public sealed class CpuCacheCardCollectionTests
{
    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(63u)]
    public void ObservedTerminatorQualifiesOnlyTheRowsWithinThisReadSequence(uint terminator)
    {
        var calls = new List<uint>();
        var result = CpuIdService.ReadCacheRows(4, sub =>
        {
            calls.Add(sub);
            return sub == terminator ? new(0, uint.MaxValue, uint.MaxValue, uint.MaxValue) : new(0x63, 63, 1023, 0);
        });
        Assert.Equal(Enumerable.Range(0, (int)terminator + 1).Select(n => (uint)n), calls);
        Assert.Equal((int)terminator, result.Rows.Count);
        Assert.All(result.Rows, row => Assert.Equal("64 KB", row.Capacity));
        Assert.Contains("已觀察到 type 0 終止", result.Status);
        Assert.Contains("未固定執行緒親和性", result.Status);
        Assert.DoesNotContain("部分讀取", result.Status);
    }

    [Fact]
    public void ExhaustingTheExisting64CallBudgetKeepsOnlyExplicitPartialEvidence()
    {
        int calls = 0;
        var result = CpuIdService.ReadCacheRows(4, sub =>
        {
            Assert.True(sub < 64);
            calls++;
            return new(0x63, 63, 1023, 0);
        });
        Assert.Equal(64, calls);
        Assert.Equal(64, result.Rows.Count);
        Assert.Contains("部分讀取", result.Status);
        Assert.Contains("64 次查詢預算內尚未觀察到 type 0", result.Status);
        Assert.DoesNotContain("已觀察到 type 0 終止", result.Status);
    }

    [Theory]
    [InlineData(0x64u)]
    [InlineData(0x03u)]
    public void InvalidDescriptorStopsWithRawEvidenceAndNoInventedGeometry(uint eax)
    {
        int calls = 0;
        var result = CpuIdService.ReadCacheRows(4, sub =>
        {
            calls++;
            return sub == 0 ? new(0x63, 63, 1023, 0) : new(eax, 0x12345678, 0x9ABCDEF0, 2);
        });
        Assert.Equal(2, calls);
        Assert.Single(result.Rows);
        Assert.Contains("部分讀取", result.Status);
        Assert.Contains("型別／層級", result.Status);
        Assert.Contains("EBX=0x12345678, ECX=0x9ABCDEF0", result.Status);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(63u)]
    public void ReaderFailurePreservesPriorRowsWithoutClaimingCompletionOrLeakingPayload(uint failingSubleaf)
    {
        int calls = 0;
        var result = CpuIdService.ReadCacheRows(4, sub =>
        {
            calls++;
            return sub == failingSubleaf ? throw new InvalidOperationException("private-machine-marker") : new(0x63, 63, 1023, 0);
        });
        Assert.Equal((int)failingSubleaf + 1, calls);
        Assert.Equal((int)failingSubleaf, result.Rows.Count);
        Assert.Contains("部分讀取", result.Status);
        Assert.Contains("InvalidOperationException", result.Status);
        Assert.DoesNotContain("private-machine-marker", result.Status);
        Assert.DoesNotContain("已觀察到 type 0 終止", result.Status);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(3u)]
    public void MissingLeafNeverCallsTheReaderOrClaimsNoCachesExist(uint maximumBasicLeaf)
    {
        int calls = 0;
        var result = CpuIdService.ReadCacheRows(maximumBasicLeaf, _ => { calls++; return default; });
        Assert.Equal(0, calls);
        Assert.Empty(result.Rows);
        Assert.Contains("最大基本葉小於 4", result.Status);
        Assert.Contains("不代表整機快取總量", result.Status);
    }

    [Fact]
    public void CanonicalWideGeometrySurvivesCardCollectionWithoutLegacyNarrowing()
    {
        var result = CpuIdService.ReadCacheRows(4, sub => sub == 0 ? new(0x63, uint.MaxValue, uint.MaxValue, 2) : default);
        Assert.Equal("17592186044416 MB", Assert.Single(result.Rows).Capacity);
        Assert.Contains("已觀察到 type 0 終止", result.Status);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void EnglishStatusPreservesScopeAndFailureKind(int scenario)
    {
        var result = CpuIdService.ReadCacheRows(scenario == 0 ? 0u : 4u, sub => scenario switch
        {
            1 => default,
            2 => new(0x63, 63, 1023, 0),
            _ => throw new InvalidOperationException("private-machine-marker")
        });
        string english = EnglishStrings.TranslateProductText(result.Status);
        Assert.Contains("affinity", english);
        Assert.Contains("measured capacity", english);
        if (scenario >= 2) Assert.Contains("Partial", english);
        Assert.DoesNotMatch("[\u3400-\u9fff]", english);
        Assert.DoesNotContain("private-machine-marker", english);
    }
}

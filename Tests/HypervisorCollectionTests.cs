using Xunit;

namespace XinSpect.Tests;

public sealed class HypervisorCollectionTests
{
    [Fact]
    public void UnsupportedArchitectureDoesNotTurnMissingCpuidIntoAClearBit()
    {
        int calls = 0;
        var evidence = PlatformTrustService.ReadHypervisorEvidence(false, (_, _) =>
        {
            calls++;
            throw new Exception("must not query");
        });
        Assert.Equal(0, calls);
        Assert.Null(evidence.Declaration);
        var rows = PlatformTrustService.BuildHypervisorRows(evidence);
        Assert.Contains("未取得", rows[0].Value);
        Assert.Contains("不支援", rows[0].Note);
        Assert.DoesNotContain(rows, row => row.Key.Contains("簽章"));
    }

    [Fact]
    public void MissingBasicLeafDoesNotQueryLeafOneOrPublishAbsentHypervisor()
    {
        var calls = new List<int>();
        var evidence = PlatformTrustService.ReadHypervisorEvidence(true, (leaf, subleaf) =>
        {
            calls.Add(leaf);
            Assert.Equal(0, subleaf);
            return (0, 0, 0, 0);
        });
        Assert.Equal(new[] { 0 }, calls);
        Assert.Null(evidence.Declaration);
        Assert.Contains("0x00000000", evidence.Detail);
        Assert.Contains("未涵蓋", evidence.Detail);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0x7FFFFFFF)]
    public void ClearBitNeverQueriesTheHypervisorSignatureLeaf(int ecx)
    {
        var calls = new List<int>();
        var evidence = PlatformTrustService.ReadHypervisorEvidence(true, (leaf, _) =>
        {
            calls.Add(leaf);
            Assert.True(leaf is 0 or 1);
            return leaf == 0 ? (1, 0, 0, 0) : (0, 0, ecx, 0);
        });
        Assert.Equal(new[] { 0, 1 }, calls);
        Assert.False(evidence.Declaration);
        Assert.Null(evidence.Signature);
        var row = PlatformTrustService.BuildHypervisorRows(evidence)[0];
        Assert.Contains("未宣告", row.Value);
        Assert.DoesNotContain("硬體直接回應", row.Note);
    }

    [Fact]
    public void PositiveDeclarationUsesThreeBoundedQueriesAndRetainsRawEvidence()
    {
        var calls = new List<int>();
        var evidence = PlatformTrustService.ReadHypervisorEvidence(true, (leaf, subleaf) =>
        {
            Assert.Equal(0, subleaf);
            calls.Add(leaf);
            return NormalRead(leaf, subleaf);
        });
        Assert.Equal(new[] { 0, 1, 0x40000000 }, calls);
        Assert.True(evidence.Declaration);
        Assert.Equal("Microsoft Hv", evidence.Signature);
        Assert.Contains("80000000", evidence.Detail);
        var row = Assert.Single(PlatformTrustService.BuildHypervisorRows(evidence), row => row.Key.Contains("簽章"));
        Assert.Contains("Microsoft Hyper-V", row.Value);
        Assert.Contains("7263694D", row.Note);
        Assert.Contains("診斷", row.Note);
        Assert.Contains("未核實", row.Note);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void DeclarationReadFailureStaysUnknownWithoutLeakingExceptionPayload(int failingLeaf)
    {
        var evidence = PlatformTrustService.ReadHypervisorEvidence(true, (leaf, subleaf) =>
            leaf == failingLeaf ? throw new InvalidOperationException("private-device-marker") : NormalRead(leaf, subleaf));
        Assert.Null(evidence.Declaration);
        var row = PlatformTrustService.BuildHypervisorRows(evidence)[0];
        Assert.Contains("未取得", row.Value);
        Assert.Contains("InvalidOperationException", row.Note);
        Assert.DoesNotContain("private-device-marker", row.Note);
    }

    [Fact]
    public void SignatureReadFailurePreservesTheAlreadyReadPositiveDeclaration()
    {
        var calls = new List<int>();
        var evidence = PlatformTrustService.ReadHypervisorEvidence(true, (leaf, subleaf) =>
        {
            calls.Add(leaf);
            return leaf == 0x40000000 ? throw new InvalidOperationException("private-device-marker") : NormalRead(leaf, subleaf);
        });
        Assert.Equal(new[] { 0, 1, 0x40000000 }, calls);
        Assert.True(evidence.Declaration);
        Assert.Null(evidence.Signature);
        var rows = PlatformTrustService.BuildHypervisorRows(evidence);
        Assert.Contains("CPUID 自述", rows[0].Value);
        var signature = Assert.Single(rows, row => row.Key.Contains("簽章"));
        Assert.Contains("未取得", signature.Value);
        Assert.Contains("InvalidOperationException", signature.Note);
        Assert.DoesNotContain("private-device-marker", signature.Note);
    }

    [Theory]
    [InlineData(0x01434241)]
    [InlineData(unchecked((int)0xFF434241u))]
    [InlineData(0x00434241)]
    public void InvalidSignatureRetainsRawRegistersWithoutPublishingAVendor(int ebx)
    {
        var evidence = PlatformTrustService.ReadHypervisorEvidence(true, (leaf, subleaf) =>
            leaf == 0x40000000 ? (0x40000005, ebx, 0x34333231, 0x7A797877) : NormalRead(leaf, subleaf));
        Assert.True(evidence.Declaration);
        Assert.Null(evidence.Signature);
        var row = Assert.Single(PlatformTrustService.BuildHypervisorRows(evidence), row => row.Key.Contains("簽章"));
        Assert.Contains("格式", row.Note);
        Assert.Contains("EBX=0x", row.Note);
        Assert.DoesNotContain("ABC?", row.Value);
        Assert.DoesNotContain('\0', row.Value);
    }

    [Theory]
    [InlineData(0u, "未啟用")]
    [InlineData(2u, "已啟用並正在執行")]
    [InlineData(null, "—（讀不到）")]
    public void MissingDeclarationRemainsDistinctFromBothVbsAndTscStates(uint? vbs, string expectedVbs)
    {
        string verdict = PlatformTrustDecoder.Verdict((bool?)null, vbs, (bool?)null);
        Assert.Contains("未取得可用的 hypervisor 宣告", verdict);
        Assert.Contains("VBS 狀態：" + expectedVbs, verdict);
        Assert.Contains("未取得可用的 Invariant TSC 宣告", verdict);
        Assert.DoesNotContain("未宣告存在 hypervisor（leaf", verdict);
    }

    [Fact]
    public void ClearDeclarationAndRunningVbsExposeTheDisagreementWithoutInventingACause()
    {
        string verdict = PlatformTrustDecoder.Verdict(false, 2u, true);
        Assert.Contains("兩項來源不一致", verdict);
        Assert.Contains("未判定原因", verdict);
        Assert.DoesNotContain("VBS 未執行", verdict);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    [InlineData(true)]
    public void FirmwareProjectionKeepsDeclarationLimitsAndDiagnosticDetails(bool? declaration)
    {
        var evidence = declaration is null
            ? PlatformTrustService.ReadHypervisorEvidence(false, NormalRead)
            : PlatformTrustService.ReadHypervisorEvidence(true, (leaf, subleaf) =>
                leaf == 1 && declaration == false ? (0, 0, 0, 0) : NormalRead(leaf, subleaf));
        var rows = FirmwareService.BuildHypervisorRows(evidence);
        string text = string.Join("\n", rows.Select(row => row.Value));
        Assert.Contains("逐項核對", text);
        Assert.DoesNotContain("裸機執行", text);
        Assert.DoesNotContain("皆由硬體直接回應", text);
        if (declaration == true) Assert.Contains("7263694D", text);
        else Assert.DoesNotContain(rows, row => row.Key.Contains("簽章"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    [InlineData(true)]
    public void EnglishVerdictPreservesUnknownCodesAndTheIndependentMissingTscState(bool? declaration)
    {
        string english = EnglishStrings.TranslateProductText(PlatformTrustDecoder.Verdict(declaration, 42, (bool?)null));
        Assert.Contains("Unknown code 42", english);
        Assert.Contains("not obtained", english);
        Assert.Contains("individually", english);
        Assert.DoesNotMatch("[\u3400-\u9fff]", english);
    }

    private static (int Eax, int Ebx, int Ecx, int Edx) NormalRead(int leaf, int subleaf) => leaf switch
    {
        0 => (1, 0, 0, 0),
        1 => (0, 0, unchecked((int)0x80000000u), 0),
        0x40000000 => (0x40000005, 0x7263694D, 0x666F736F, 0x76482074),
        _ => throw new InvalidOperationException("Unexpected CPUID query")
    };
}

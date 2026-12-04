using Xunit;

namespace XinSpect.Tests;

public sealed class HypervisorEvidenceTests
{
    [Theory]
    [InlineData(0u, "未啟用")]
    [InlineData(1u, "已啟用但未執行")]
    [InlineData(2u, "已啟用並正在執行")]
    [InlineData(42u, "未知代碼 42")]
    [InlineData(null, "—（讀不到）")]
    public void ClearDeclarationCannotCertifyNativeReadsOrReplaceVbsEvidence(uint? vbs, string expectedVbs)
    {
        string text = PlatformTrustDecoder.Verdict(false, vbs, true);
        Assert.DoesNotContain("裸機執行", text);
        Assert.DoesNotContain("皆由硬體直接回應", text);
        Assert.DoesNotContain("卡片為原生讀值", text);
        Assert.Contains("未宣告存在 hypervisor", text);
        Assert.Contains("VBS 狀態：" + expectedVbs, text);
        Assert.Contains("逐項核對", text);
    }

    [Theory]
    [InlineData(0u, "未啟用")]
    [InlineData(1u, "已啟用但未執行")]
    [InlineData(2u, "已啟用並正在執行")]
    [InlineData(42u, "未知代碼 42")]
    [InlineData(null, "—（讀不到）")]
    public void SetDeclarationDoesNotIdentifyVendorRoleOrLaunchCause(uint? vbs, string expectedVbs)
    {
        string text = PlatformTrustDecoder.Verdict(true, vbs, true);
        Assert.DoesNotContain("hypervisor 來自別處", text);
        Assert.DoesNotContain("Windows 本身是 Hyper-V 上的一個分割區", text);
        Assert.Contains("CPUID 宣告存在 hypervisor", text);
        Assert.Contains("VBS 狀態：" + expectedVbs, text);
        Assert.Contains("逐項核對", text);
    }

    [Theory]
    [InlineData(0x7263694Du, 0x666F736Fu, 0x76482074u, "Microsoft Hv")]
    [InlineData(0x44434241u, 0x34333231u, 0x7A797877u, "ABCD1234wxyz")]
    [InlineData(0x4B4D564Bu, 0x564B4D56u, 0x0000004Du, "KVMKVMKVM")]
    public void PrintableDiagnosticSignatureRetainsTheFullPayload(uint ebx, uint ecx, uint edx, string expected)
        => Assert.Equal(expected, PlatformTrustDecoder.HypervisorSignature(ebx, ecx, edx));

    [Theory]
    [InlineData(0x01434241u)]
    [InlineData(0xFF434241u)]
    [InlineData(0x00434241u)]
    public void InvalidSignatureDoesNotBecomeReplacementAsciiOrEmbeddedControls(uint ebx)
        => Assert.Empty(PlatformTrustDecoder.HypervisorSignature(ebx, 0x34333231u, 0x7A797877u));
}

using Xunit;

namespace XinSpect.Tests;

public sealed class TpmPcrWireBoundaryTests
{
    [Fact]
    public void 真實回應各層都需完整且必須對應請求的銀行與PCR()
    {
        var response = TpmWireFixture.Pcr(new byte[32], 7);
        Assert.NotNull(Tpm2.DecodePcrResponse(response, out _, 0x000B, 7));
        Assert.Null(Tpm2.DecodePcrResponse(response, out _, 0x000B, 0));
        Assert.Null(Tpm2.DecodePcrResponse(response, out _, 0x0004, 7));
        for (int size = 0; size < response.Length; size++)
            Assert.Null(Tpm2.DecodePcrResponse(response[..size], out _));
        foreach (int offset in new[] { 5, 17, 20, 27, 29 })
        {
            var broken = response.ToArray(); broken[offset] ^= 1;
            Assert.Null(Tpm2.DecodePcrResponse(broken, out _));
        }
        response[21] |= 1; // Two PCRs but one digest: cannot assign it to either PCR.
        Assert.Null(Tpm2.DecodePcrResponse(response, out _));
    }

    [Fact]
    public void 十位元組錯誤回應仍保留TPM錯誤碼()
    {
        var error = Convert.FromHexString("80010000000A0000014C");
        Assert.Null(Tpm2.DecodePcrResponse(error, out var rc));
        Assert.Equal(0x14Cu, rc);
    }
}

using System.Buffers.Binary;
using Xunit;

namespace XinSpect.Tests;

public class TpmCapabilityFactsTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);

    private static IReadOnlyList<HardwareFact> Collect(byte[] algorithms, byte[] fixedProperties,
        byte[] variableProperties, uint? capabilityOutputLength = null)
        => TpmFactsService.Collect(At, createContext: () => (nint)0x1234,
            submit: (_, command) =>
            {
                if (command.Length == 20) return (0u, TpmCapabilityWire.Error, 10u);
                uint selector = BinaryPrimitives.ReadUInt32BigEndian(command.AsSpan(10, 4));
                uint first = BinaryPrimitives.ReadUInt32BigEndian(command.AsSpan(14, 4));
                byte[] output = selector == Tpm2.CapAlgorithms ? algorithms
                    : first == Tpm2.PtPermanent ? variableProperties : fixedProperties;
                return (0u, output, capabilityOutputLength ?? (uint)output.Length);
            }, readLog: _ => null, windowsView: () => null);

    [Fact]
    public void StandardWireProjectsAlgorithmsVersionOwnedAndAttestationThroughCollect()
    {
        var facts = Collect(TpmCapabilityWire.AlgorithmsMixed, TpmCapabilityWire.Fixed, TpmCapabilityWire.Variable);
        var banks = Assert.Single(facts, x => x.Key == "tpm.pcr.banks");
        Assert.Equal(FactAvailability.Present, banks.Availability); Assert.Equal(2.0, banks.NumericValue);
        Assert.Contains("TPM 申報 3 種演算法，其中雜湊 2 種：SHA-1、SHA-256", banks.Value);
        var version = Assert.Single(facts, x => x.Key == "tpm.version");
        Assert.Equal(FactAvailability.Present, version.Availability);
        Assert.Contains("family 2.0", version.Value); Assert.Contains("revision 1.16", version.Value);
        Assert.Contains("廠商代號 INTC", version.Value);
        var owned = Assert.Single(facts, x => x.Key == "tpm.owned");
        Assert.Equal(FactAvailability.Present, owned.Availability);
        Assert.Contains("ownerAuthSet（已取得擁有權）＝是", owned.Value);
        Assert.Contains("ehEnable＝是", owned.Value);
        var attest = Assert.Single(facts, x => x.Key == "tpm.attest.capable");
        Assert.Equal(FactAvailability.Present, attest.Availability); Assert.Equal(FactTrustLevel.Derived, attest.Trust);
        Assert.Contains("family 2.0", attest.Value); Assert.Contains("ehEnable）＝是", attest.Value);
    }

    [Fact]
    public void RealZeroPropertyValuesRemainPresentFalseFlags()
    {
        var facts = Collect(TpmCapabilityWire.Algorithms, TpmCapabilityWire.Fixed, TpmCapabilityWire.VariableZero);
        var owned = Assert.Single(facts, x => x.Key == "tpm.owned");
        Assert.Equal(FactAvailability.Present, owned.Availability); Assert.Null(owned.UnavailableReason);
        Assert.Contains("ownerAuthSet（已取得擁有權）＝否", owned.Value); Assert.Contains("ehEnable＝否", owned.Value);
        var attest = Assert.Single(facts, x => x.Key == "tpm.attest.capable");
        Assert.Equal(FactAvailability.Present, attest.Availability); Assert.Contains("ehEnable）＝否", attest.Value);
    }

    [Fact]
    public void EmptyPropertyListsStayUnavailableWhileEmptyAlgorithmListIsARealZero()
    {
        var facts = Collect(TpmCapabilityWire.Empty(0), TpmCapabilityWire.Empty(6), TpmCapabilityWire.Empty(6));
        var banks = Assert.Single(facts, x => x.Key == "tpm.pcr.banks");
        Assert.Equal(FactAvailability.Present, banks.Availability); Assert.Equal(0.0, banks.NumericValue);
        Assert.Contains("TPM 未申報任何雜湊演算法", banks.Value);
        foreach (string key in new[] { "tpm.version", "tpm.owned", "tpm.attest.capable" })
        {
            var fact = Assert.Single(facts, x => x.Key == key);
            Assert.Equal(FactAvailability.NotSupported, fact.Availability); Assert.Null(fact.NumericValue);
            Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
        }
    }

    [Theory]
    [InlineData(17)]
    [InlineData(18)]
    public void PhysicallyShortSuccessRepliesBecomeUnavailableFacts(int length)
    {
        var response = TpmCapabilityWire.Empty(6)[..length];
        AssertAllCapabilityFactsUnavailable(Collect(response, response, response));
    }

    [Theory]
    [InlineData(17u)]
    [InlineData(18u)]
    public void ReportedTransportExtentIsAppliedBeforeDecoding(uint length)
        => AssertAllCapabilityFactsUnavailable(Collect(TpmCapabilityWire.Algorithms,
            TpmCapabilityWire.Fixed, TpmCapabilityWire.Variable, length));

    [Theory]
    [InlineData(17u)]
    [InlineData(18u)]
    public void ShortDeclaredExtentInLongBufferBecomesUnavailable(uint length)
    {
        var response = TpmCapabilityWire.Fixed; TpmCapabilityWire.PutU32(response, 2, length);
        AssertAllCapabilityFactsUnavailable(Collect(response, response, response));
    }

    [Fact]
    public void TruncatedKnownListsDoNotPublishPartialPresentFacts()
    {
        byte[] BreakCount(byte[] response)
        {
            TpmCapabilityWire.PutU32(response, 15, 8); return response;
        }
        AssertAllCapabilityFactsUnavailable(Collect(BreakCount(TpmCapabilityWire.Algorithms),
            BreakCount(TpmCapabilityWire.Fixed), BreakCount(TpmCapabilityWire.Variable)));
    }

    [Fact]
    public void MismatchedSelectorsRemainUnavailable()
    {
        var facts = Collect(TpmCapabilityWire.Fixed, TpmCapabilityWire.Algorithms, TpmCapabilityWire.Algorithms);
        foreach (string key in new[] { "tpm.pcr.banks", "tpm.version", "tpm.owned", "tpm.attest.capable" })
        {
            var fact = Assert.Single(facts, x => x.Key == key);
            Assert.Equal(FactAvailability.NotSupported, fact.Availability); Assert.Null(fact.NumericValue);
            Assert.Contains("不是查詢的", fact.UnavailableReason);
        }
    }

    [Fact]
    public void TenByteTpmErrorsKeepTheirDiagnosticCodeInAllConsumers()
    {
        var response = TpmCapabilityWire.Error;
        var facts = Collect(response, response, response);
        foreach (string key in new[] { "tpm.pcr.banks", "tpm.version", "tpm.owned", "tpm.attest.capable" })
        {
            var fact = Assert.Single(facts, x => x.Key == key);
            Assert.Equal(FactAvailability.NotSupported, fact.Availability); Assert.Null(fact.NumericValue);
            Assert.Contains("TPM_RC 0x0000014C", fact.UnavailableReason);
        }
    }

    private static void AssertAllCapabilityFactsUnavailable(IReadOnlyList<HardwareFact> facts)
    {
        foreach (string key in new[] { "tpm.pcr.banks", "tpm.version", "tpm.owned", "tpm.attest.capable" })
        {
            var fact = Assert.Single(facts, x => x.Key == key);
            Assert.Equal(FactAvailability.NotSupported, fact.Availability); Assert.Null(fact.NumericValue);
            Assert.Equal("", fact.Value); Assert.Contains("格式不符", fact.UnavailableReason);
        }
    }
}

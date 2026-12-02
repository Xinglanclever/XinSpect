using Xunit;

namespace XinSpect.Tests;

public class TpmCapabilityCrossFactsTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
    private static TpmFactsService.TpmWindowsView Wmi(string family = "2.0")
        => new($"{family}, 0, 1.16", "INTC", "unrelated firmware text", true, true, false);
    private static HardwareFact Cross(byte[] response, string family = "2.0")
        => Assert.Single(TpmViewCrossFactsService.Collect(At,
            () => TpmViewCrossFactsService.DecodeTbsViewResponse(response), () => Wmi(family)));

    [Fact]
    public void RealWireProjectionFeedsThePublicCrossComparison()
    {
        var response = TpmCapabilityWire.Fixed;
        var view = TpmViewCrossFactsService.DecodeTbsViewResponse(response);
        Assert.NotNull(view); Assert.Equal("2.0", view!.Family); Assert.Equal("1.16", view.RevisionText);
        Assert.Equal("INTC", view.Manufacturer);
        var fact = Cross(response);
        Assert.Equal(FactAvailability.Present, fact.Availability); Assert.Equal(1.0, fact.NumericValue);
        Assert.Contains("family 2.0、revision 1.16、廠商 INTC", fact.Value);
    }

    [Fact]
    public void ValidWireContradictionRemainsPresentAndNamesBothSides()
    {
        var fact = Cross(TpmCapabilityWire.Fixed, "1.2");
        Assert.Equal(FactAvailability.Present, fact.Availability); Assert.Equal(0.0, fact.NumericValue);
        Assert.Contains("TBS 說「2.0」、WMI 說「1.2」", fact.Value);
    }

    [Theory]
    [InlineData(17)]
    [InlineData(18)]
    public void ShortPhysicalWireIsMissingTbsSideNotAContradiction(int length)
        => AssertMissingTbs(Cross(TpmCapabilityWire.Fixed[..length]));

    [Theory]
    [InlineData(17u)]
    [InlineData(18u)]
    public void ShortDeclaredWireIsMissingTbsSide(uint length)
    {
        var response = TpmCapabilityWire.Fixed; TpmCapabilityWire.PutU32(response, 2, length);
        AssertMissingTbs(Cross(response));
    }

    [Fact]
    public void EmptyPropertiesDoNotFabricateAParsedView()
        => AssertMissingTbs(Cross(TpmCapabilityWire.Empty(6)));

    [Fact]
    public void AlgorithmSelectorCannotStandInForTpmProperties()
        => AssertMissingTbs(Cross(TpmCapabilityWire.Algorithms));

    [Fact]
    public void IncompletePropertyListIsMissingTbsSide()
    {
        var response = TpmCapabilityWire.Fixed; TpmCapabilityWire.PutU32(response, 15, 4);
        AssertMissingTbs(Cross(response));
    }

    [Fact]
    public void TenByteTpmErrorIsMissingTbsSide()
        => AssertMissingTbs(Cross(TpmCapabilityWire.Error));

    private static void AssertMissingTbs(HardwareFact fact)
    {
        Assert.Equal(FactAvailability.NotApplicable, fact.Availability); Assert.Null(fact.NumericValue);
        Assert.Contains("TBS 那一側讀不到", fact.UnavailableReason);
        Assert.Contains("SpecVersion「2.0, 0, 1.16」", fact.UnavailableReason);
    }
}

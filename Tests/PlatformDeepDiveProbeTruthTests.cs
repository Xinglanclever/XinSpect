using System;
using Xunit;

namespace XinSpect.Tests;

// This entire file uses only the pre-R389 public API and can run against literal original source.
public class PlatformDeepDiveProbeTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("thermal")]
    [InlineData("whea")]
    [InlineData("uncore")]
    [InlineData("firmware")]
    [InlineData("dwpd")]
    [InlineData("kb")]
    public void MissingCompatibleCollectorDoesNotPublishSuccessfulDefaults(string kind)
    {
        HardwareFact fact = kind switch
        {
            "thermal" => PlatformDeepDiveFactsService.ThermalFact(At),
            "whea" => PlatformDeepDiveFactsService.WheaFact(At),
            "uncore" => PlatformDeepDiveFactsService.UncoreFact(At),
            "firmware" => PlatformDeepDiveFactsService.SsdFirmwareFact(At),
            "dwpd" => PlatformDeepDiveFactsService.DwpdFact(At),
            "kb" => PlatformDeepDiveFactsService.KbKnownFact(At),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        AssertUnavailable(fact, FactAvailability.NotSupported);
    }

    [Fact]
    public void DefaultQpcRetainsActualBoundedSamplingWithoutInventedPercentage()
    {
        var fact = PlatformDeepDiveFactsService.QpcFact(At);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal("calls/s", fact.Unit);
        Assert.True(fact.NumericValue is > 0 && double.IsFinite(fact.NumericValue.Value));
        Assert.Contains("標稱 tick", fact.Value);
        Assert.Contains("未校準", fact.Value);
        Assert.DoesNotContain("%", fact.Value);
    }

    [Fact]
    public void DefaultDvrDoesNotInventACaptureCountWhenOnlySettingsAreRead()
    {
        var fact = PlatformDeepDiveFactsService.DvrFact(At);
        Assert.Null(fact.NumericValue);
        Assert.DoesNotContain("擷取檔 0", fact.Value);
        string detail = fact.Value + fact.UnavailableReason;
        Assert.Contains("未列舉", detail);
        if (fact.Availability == FactAvailability.Present)
        {
            Assert.Contains("設定", fact.Value);
            Assert.Contains("擷取檔數未知", fact.Value);
        }
    }

    [Theory]
    [InlineData("thermal")]
    [InlineData("whea")]
    [InlineData("uncore")]
    [InlineData("firmware")]
    [InlineData("alignment")]
    [InlineData("dwpd")]
    [InlineData("kb")]
    [InlineData("qpc")]
    [InlineData("hags")]
    [InlineData("dvr")]
    public void MalformedProviderSamplesDoNotBecomeFacts(string kind)
    {
        HardwareFact fact = kind switch
        {
            "thermal" => PlatformDeepDiveFactsService.ThermalFact(At, () => new(0, 0, null)),
            "whea" => PlatformDeepDiveFactsService.WheaFact(At, () => new(-1, 1, 1, At)),
            "uncore" => PlatformDeepDiveFactsService.UncoreFact(At, () => new(2, 1500, 1000, 1250)),
            "firmware" => PlatformDeepDiveFactsService.SsdFirmwareFact(At, () => new(1, -1, 0)),
            "alignment" => PlatformDeepDiveFactsService.AlignFact(At, () => new(2, 1, 0, 0)),
            "dwpd" => PlatformDeepDiveFactsService.DwpdFact(At, () => new(1, -1, 1, 5)),
            "kb" => PlatformDeepDiveFactsService.KbKnownFact(At, () => new(-1, 0, true)),
            "qpc" => PlatformDeepDiveFactsService.QpcFact(At, () => new(0, 100, 0)),
            "hags" => PlatformDeepDiveFactsService.HagsFact(At, () => new(99, 0, 0)),
            "dvr" => PlatformDeepDiveFactsService.DvrFact(At, () => new(1, 1, -1)),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        AssertUnavailable(fact, FactAvailability.ReadError);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-1d)]
    public void NonFiniteOrNegativeDwpdIsRejected(double rate)
        => AssertUnavailable(PlatformDeepDiveFactsService.DwpdFact(At, () => new(1, 100, rate, 5)), FactAvailability.ReadError);

    [Fact]
    public void EmptySamplesAndMissingKnowledgeTablesAreUnknown()
    {
        AssertUnavailable(PlatformDeepDiveFactsService.UncoreFact(At, () => new(0, 0, 0, 0)), FactAvailability.Unknown);
        AssertUnavailable(PlatformDeepDiveFactsService.DwpdFact(At, () => new(0, 0, 0, null)), FactAvailability.Unknown);
        AssertUnavailable(PlatformDeepDiveFactsService.SsdFirmwareFact(At, () => new(2, 0, 0)), FactAvailability.Unknown);
        AssertUnavailable(PlatformDeepDiveFactsService.KbKnownFact(At, () => new(10, 0, false)), FactAvailability.Unknown);
        AssertUnavailable(PlatformDeepDiveFactsService.HagsFact(At, () => new(null, null, null)), FactAvailability.Unknown);
    }

    [Fact]
    public void RealZeroIsAcceptedWhenAProviderSuppliesAnActualSample()
    {
        HardwareFact[] facts =
        [
            PlatformDeepDiveFactsService.ThermalFact(At, () => new(0, 30, 0)),
            PlatformDeepDiveFactsService.WheaFact(At, () => new(0, 0, 0, null)),
            PlatformDeepDiveFactsService.UncoreFact(At, () => new(1, 0, 0, 0)),
            PlatformDeepDiveFactsService.DwpdFact(At, () => new(1, 0, 0, null)),
            PlatformDeepDiveFactsService.AlignFact(At, () => new(0, 0, 0, 0)),
            PlatformDeepDiveFactsService.KbKnownFact(At, () => new(0, 0, true)),
        ];
        foreach (var fact in facts)
        {
            Assert.Equal(FactAvailability.Present, fact.Availability);
            Assert.Equal(0d, fact.NumericValue);
        }
        Assert.Equal(FactAvailability.Present, PlatformDeepDiveFactsService.DvrFact(At, () => new(0, 0, 0)).Availability);
        Assert.Equal(FactAvailability.Present, PlatformDeepDiveFactsService.SsdFirmwareFact(At, () => new(1, 1, 0)).Availability);
    }

    [Fact]
    public void WheaTotalsDoNotOverflowInt32AndCannotClaimAZeroSource()
    {
        var fact = PlatformDeepDiveFactsService.WheaFact(At, () => new(int.MaxValue, int.MaxValue, 1, At));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(2d * int.MaxValue, fact.NumericValue);
        AssertUnavailable(PlatformDeepDiveFactsService.WheaFact(At, () => new(1, 0, 0, At)), FactAvailability.ReadError);
        AssertUnavailable(PlatformDeepDiveFactsService.WheaFact(At, () => new(1, 0, 1, At.AddSeconds(1))), FactAvailability.ReadError);
    }

    [Fact]
    public void QpcScalarUnitMatchesItsRateAndRejectsNonFiniteOtherFields()
    {
        var fact = PlatformDeepDiveFactsService.QpcFact(At, () => new(1e6, 100, 0));
        Assert.Equal("calls/s", fact.Unit);
        Assert.Equal(1e6, fact.NumericValue);
        AssertUnavailable(PlatformDeepDiveFactsService.QpcFact(At, () => new(1e6, double.NaN, 0)), FactAvailability.ReadError);
        AssertUnavailable(PlatformDeepDiveFactsService.QpcFact(At, () => new(1e6, 100, double.PositiveInfinity)), FactAvailability.ReadError);
    }

    [Fact]
    public void DwpdMakesProviderBasisLimitationVisible()
    {
        var fact = PlatformDeepDiveFactsService.DwpdFact(At, () => new(1, 1000, 0.5, 5));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Derived, fact.Trust);
        Assert.Contains("提供者", fact.Source);
        Assert.Contains("分母", fact.Value);
        Assert.Contains("未獨立", fact.Value);
    }

    [Theory]
    [InlineData("thermal")]
    [InlineData("whea")]
    [InlineData("uncore")]
    [InlineData("firmware")]
    [InlineData("alignment")]
    [InlineData("dwpd")]
    [InlineData("kb")]
    [InlineData("qpc")]
    [InlineData("hags")]
    [InlineData("dvr")]
    public void ExplicitAccessDenialIsPreservedWithoutLeakingExceptionDetails(string kind)
    {
        const string privateDetail = "private-access-detail";
        Exception[] errors =
        [
            new UnauthorizedAccessException(privateDetail),
            new System.Security.SecurityException(privateDetail),
            new System.Runtime.InteropServices.COMException(privateDetail, unchecked((int)0x80070005)),
            new InvalidOperationException(privateDetail),
        ];
        foreach (var error in errors)
        {
            HardwareFact fact = kind switch
            {
                "thermal" => PlatformDeepDiveFactsService.ThermalFact(At, () => throw error),
                "whea" => PlatformDeepDiveFactsService.WheaFact(At, () => throw error),
                "uncore" => PlatformDeepDiveFactsService.UncoreFact(At, () => throw error),
                "firmware" => PlatformDeepDiveFactsService.SsdFirmwareFact(At, () => throw error),
                "alignment" => PlatformDeepDiveFactsService.AlignFact(At, () => throw error),
                "dwpd" => PlatformDeepDiveFactsService.DwpdFact(At, () => throw error),
                "kb" => PlatformDeepDiveFactsService.KbKnownFact(At, () => throw error),
                "qpc" => PlatformDeepDiveFactsService.QpcFact(At, () => throw error),
                "hags" => PlatformDeepDiveFactsService.HagsFact(At, () => throw error),
                "dvr" => PlatformDeepDiveFactsService.DvrFact(At, () => throw error),
                _ => throw new ArgumentOutOfRangeException(nameof(kind)),
            };
            AssertUnavailable(fact, error is InvalidOperationException
                ? FactAvailability.ReadError : FactAvailability.InsufficientPrivilege);
            Assert.DoesNotContain(privateDetail, fact.Value + fact.UnavailableReason + fact.Source);
        }
    }

    private static void AssertUnavailable(HardwareFact fact, FactAvailability expected)
    {
        Assert.Equal(expected, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
    }
}

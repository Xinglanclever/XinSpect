using System.Buffers.Binary;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Managed request bytes, raw descriptor projection and existing consumers; never queries a USB device.</summary>
public sealed class UsbLinkFormatRegressionTests
{
    [Fact]
    public void V2Request_ContainsPortLengthAndRequiredUsb300InputBit()
    {
        byte[] expected = [3, 0, 0, 0, 16, 0, 0, 0, 4, 0, 0, 0, 0, 0, 0, 0];
        Assert.Equal(expected, UsbLinkService.CreateV2Request(3));
    }

    [Fact]
    public void V2Request_DoesNotReplayFlagsFromAPreviousOutputBuffer()
    {
        var prior = UsbLinkService.CreateV2Request(1);
        prior[8] = 7;
        prior[12] = 15;
        var next = UsbLinkService.CreateV2Request(255);

        Assert.Equal(255u, BinaryPrimitives.ReadUInt32LittleEndian(next));
        Assert.Equal(16u, BinaryPrimitives.ReadUInt32LittleEndian(next.AsSpan(4)));
        Assert.Equal(4u, BinaryPrimitives.ReadUInt32LittleEndian(next.AsSpan(8)));
        Assert.Equal(0u, BinaryPrimitives.ReadUInt32LittleEndian(next.AsSpan(12)));
    }

    [Fact]
    public void RawExHighSpeed_WithV2OperatingSs_ReachesRealRowProjectionWithEightMilliampUnits()
    {
        var row = Row(3);

        Assert.Equal("5 Gb/s 以上（SuperSpeed）", row.OperatingText);
        Assert.Equal("5 Gb/s 以上（SuperSpeed）", row.CapableText);
        Assert.Contains("896 mA", row.PowerText);
        Assert.DoesNotContain("224 mA", row.PowerText);
        Assert.Contains("896 mA", row.DetailText);
        Assert.True(row.HasCapabilityComparison);
        Assert.Equal(0, row.Severity);
        Assert.Contains("未見已回報", row.Verdict);
        Assert.DoesNotContain("已達裝置能力", row.Verdict);
    }

    [Theory]
    [InlineData(1u, "5 Gb/s 以上（SuperSpeed）")]
    [InlineData(4u, "10 Gb/s 以上（SuperSpeedPlus）")]
    [InlineData(5u, "10 Gb/s 以上（SuperSpeedPlus）")]
    public void OperatingFlags_OverrideCappedExSpeedAndRemainThresholds(uint operatingFlags, string expected)
    {
        var row = Row(operatingFlags);

        Assert.Equal(expected, row.OperatingText);
        Assert.Contains("896 mA", row.PowerText);
        Assert.DoesNotContain("480 Mb/s", row.OperatingText);
    }

    [Theory]
    [InlineData(2u, "5 Gb/s 以上（SuperSpeed）")]
    [InlineData(8u, "10 Gb/s 以上（SuperSpeedPlus）")]
    [InlineData(10u, "10 Gb/s 以上（SuperSpeedPlus）")]
    public void CapabilityFlags_DoNotImpersonateCurrentSpeedOrSelectSsPowerUnits(uint flags, string expected)
    {
        var row = Row(flags);

        Assert.Equal(expected, row.CapableText);
        Assert.Contains("480 Mb/s", row.OperatingText);
        Assert.Contains("224 mA", row.PowerText);
        Assert.Equal(2, row.Severity);
    }

    [Fact]
    public void PlusOperatingAndCapableBitsAlone_ImplySsWithoutAFalseTwoPointZeroWarning()
    {
        var row = Row(12);

        Assert.Equal("10 Gb/s 以上（SuperSpeedPlus）", row.OperatingText);
        Assert.Equal("10 Gb/s 以上（SuperSpeedPlus）", row.CapableText);
        Assert.Contains("896 mA", row.PowerText);
        Assert.Equal(0, row.Severity);
        Assert.DoesNotContain("⚠", row.Verdict);
    }

    [Fact]
    public void PlusCapabilityWithOnlySsOperating_IsATierGapWithoutAnExactRateOrCauseClaim()
    {
        var row = Row(11);

        Assert.Equal(1, row.Severity);
        Assert.Contains("10 Gb/s 以上", row.CapableText);
        Assert.Contains("不能單憑", row.Verdict);
        Assert.DoesNotContain("目前跑在 5 Gb/s", row.Verdict);
        Assert.DoesNotContain("只到 5 Gb/s", row.Verdict);
        Assert.DoesNotContain("不是故障", row.Verdict);
        var state = ScenarioSecondWaveFactsService.SummarizeUsb([row]);
        var fact = ScenarioSecondWaveFactsService.UsbSlowFact(DateTimeOffset.UnixEpoch, () => state);
        Assert.Equal(0d, fact.NumericValue); // Preserve the existing OneStep-only gap numeric contract.
    }

    [Fact]
    public void MissingV2_IgnoresStaleFlagsAndPreservesUnknownComparison()
    {
        var row = Row(15, hasV2: false, protocols: 0);

        Assert.False(row.HasCapabilityComparison);
        Assert.Contains("480 Mb/s", row.OperatingText);
        Assert.Contains("沒有回報", row.CapableText);
        Assert.Contains("224 mA", row.PowerText);
        Assert.Equal("—", row.PortText);
        Assert.Equal(0, row.Severity);
        Assert.Contains("無從比對", row.Verdict);
    }

    [Theory]
    [InlineData(0, "1.5 Mb/s")]
    [InlineData(1, "12 Mb/s")]
    public void BelowHighSpeed_UsesActualReportedLegacySpeedInsteadOfHardCoded480(byte speed, string expected)
    {
        var row = Row(2, speed: speed);

        Assert.Contains(expected, row.OperatingText);
        Assert.Contains(expected, row.Verdict);
        Assert.DoesNotContain("480 Mb/s", row.Verdict);
        Assert.Contains("224 mA", row.PowerText);
    }

    [Fact]
    public void LegacySuperSpeedCodeWithoutV2_RetainsDisplayAndPowerCompatibilityButNotKnownCapability()
    {
        var row = Row(0, hasV2: false, speed: 3, protocols: 0);

        Assert.Contains("超高速", row.OperatingText);
        Assert.Contains("896 mA", row.PowerText);
        Assert.False(row.HasCapabilityComparison);
        Assert.DoesNotContain("10 Gb/s", row.OperatingText);
    }

    [Fact]
    public void MissingConfiguration_DoesNotFabricateZeroCurrent()
        => Assert.Equal("—", Row(3, configPresent: false).PowerText);

    [Fact]
    public void PageSummary_UnknownSeverityZeroRowDoesNotBecomeAllAtCapability()
    {
        var row = Row(0, hasV2: false, protocols: 0);
        string summary = UsbLinkDecoder.Summarize([row]);

        Assert.Equal(0, row.Severity);
        Assert.Contains("1 個裝置未回報能力，無從比對", summary);
        Assert.Contains("0 個未見已回報速度等級落差", summary);
        Assert.DoesNotContain("全部已達", summary);
    }

    [Fact]
    public void PageSummary_MixedKnownAndUnknownRowsKeepsTheirCountsSeparate()
    {
        string summary = UsbLinkDecoder.Summarize([Row(15), Row(0, hasV2: false, protocols: 0)]);

        Assert.Contains("共 2 個裝置", summary);
        Assert.Contains("1 個未見已回報速度等級落差", summary);
        Assert.Contains("另有 1 個裝置未回報能力", summary);
        Assert.DoesNotContain("其餘已達", summary);
    }

    [Fact]
    public void PageSummary_KnownMatchingTiersRemainPositiveWithoutAnExactMaximumClaim()
    {
        string summary = UsbLinkDecoder.Summarize([Row(15), Row(0)]);

        Assert.Contains("2 個未見已回報速度等級落差", summary);
        Assert.DoesNotContain("無從比對", summary);
        Assert.Contains("不能證明已達精確最高速率", summary);
        Assert.DoesNotContain("全部已達裝置能力", summary);
    }

    [Fact]
    public void PageSummary_TierGapsAndUnknownRowsDoNotClaimTheRemainingRowsAreAtMaximum()
    {
        string summary = UsbLinkDecoder.Summarize([Row(2, speed: 1), Row(11), Row(0, hasV2: false)]);

        Assert.Contains("1 個低於回報的 SuperSpeed 能力等級", summary);
        Assert.Contains("1 個未達回報的 SuperSpeedPlus 能力等級", summary);
        Assert.Contains("另有 1 個裝置未回報能力", summary);
        Assert.DoesNotContain("只跑在 480 Mb/s", summary);
        Assert.DoesNotContain("其餘已達", summary);
    }

    [Fact]
    public void ManagedScenarioProjection_PropagatesUnknownAndTierOnlyEvidence()
    {
        var state = ScenarioSecondWaveFactsService.SummarizeUsb([Row(15), Row(0, hasV2: false)]);
        var fact = ScenarioSecondWaveFactsService.UsbSlowFact(DateTimeOffset.UnixEpoch, () => state);

        Assert.Equal(2, state.Devices);
        Assert.Equal(1, state.UnknownComparisons);
        Assert.True(state.UsesReportedSpeedTiers);
        Assert.Contains("未回報能力而無從比對的 1 個", fact.Value);
        Assert.Contains("不能排除 USB 路徑", fact.Value);
        Assert.DoesNotContain("USB 這一段不是慢的原因", fact.Value);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal(2d, fact.NumericValue);
    }

    [Fact]
    public void ManagedScenarioProjection_KnownMatchingThresholdsStillCannotExcludeUsb()
    {
        var state = ScenarioSecondWaveFactsService.SummarizeUsb([Row(15)]);
        var fact = ScenarioSecondWaveFactsService.UsbSlowFact(DateTimeOffset.UnixEpoch, () => state);

        Assert.Equal(0, state.UnknownComparisons);
        Assert.Equal(0, state.DownTo2);
        Assert.Equal(0, state.OneStep);
        Assert.Contains("未提供精確最高速率", fact.Value);
        Assert.Contains("不能排除 USB 路徑", fact.Value);
        Assert.DoesNotContain("全部已達", fact.Value);
    }

    [Fact]
    public void ManagedScenarioProjection_KeepsTierGapAndUnknownCountsWithoutExactTenGigabitClaim()
    {
        var state = ScenarioSecondWaveFactsService.SummarizeUsb([Row(2), Row(11), Row(0, hasV2: false)]);
        var fact = ScenarioSecondWaveFactsService.UsbSlowFact(DateTimeOffset.UnixEpoch, () => state);

        Assert.Equal(1, state.DownTo2);
        Assert.Equal(1, state.OneStep);
        Assert.Equal(1, state.UnknownComparisons);
        Assert.Equal(1d, fact.NumericValue); // Existing gap branch reports DownTo2, not total devices.
        Assert.Contains("未達回報 SuperSpeedPlus 等級的 1 個", fact.Value);
        Assert.DoesNotContain("支援 10 Gb/s 只跑到 5 Gb/s", fact.Value);
        Assert.DoesNotContain("USB 這一段不是慢的原因", fact.Value);
    }

    [Fact]
    public void AdditiveMetadata_DefaultsPreserveExplicitLegacyConstruction()
    {
        var suppliedRow = new UsbPortRow("port", 0, "device", "id", "USB", "class",
            "speed", "capability", "port", "power", "verdict", 0);
        var suppliedState = new ScenarioSecondWaveFactsService.UsbSlowState(1, 0, 0, 0, 0);

        Assert.True(suppliedRow.HasCapabilityComparison);
        Assert.False(suppliedState.UsesReportedSpeedTiers);
        Assert.Equal(0, suppliedState.UnknownComparisons);
        var fact = ScenarioSecondWaveFactsService.UsbSlowFact(DateTimeOffset.UnixEpoch, () => suppliedState);
        Assert.Contains("USB 這一段不是慢的原因", fact.Value);
    }

    [Fact]
    public void EnglishConsumer_TranslatesNestedNewTierVerdictsAndBothSummaryForms()
    {
        var rows = new[] { Row(15), Row(11), Row(2), Row(2, speed: 1), Row(2, protocols: 2),
            Row(0, hasV2: false, protocols: 0), Row(0, hasV2: false, speed: 3, protocols: 0) };
        var texts = rows.SelectMany(r => new[] { r.OperatingText, r.Verdict }).ToList();
        texts.Add(UsbLinkDecoder.Summarize([rows[0]]));
        texts.Add(UsbLinkDecoder.Summarize([rows[0], rows[5]]));
        foreach (string text in texts)
            Assert.DoesNotMatch("[\u3400-\u9fff]", EnglishStrings.TranslateProductText(text));
        Assert.Contains("or higher", EnglishStrings.TranslateProductText(rows[0].OperatingText));
    }

    private static UsbPortRow Row(uint flags, bool hasV2 = true, byte speed = 2,
        bool configPresent = true, uint protocols = 4)
    {
        var raw = new byte[36];
        raw[0] = 3;
        // USB device descriptor at EX +4: bcdUSB3.20, mass storage, VID1234/PID5678.
        ReadOnlySpan<byte> descriptor = [18, 1, 0x20, 3, 8, 0, 0, 9,
            0x34, 0x12, 0x78, 0x56, 0, 1, 1, 2, 3, 1];
        descriptor.CopyTo(raw.AsSpan(4));
        raw[22] = 1;
        raw[23] = speed; // The real EX contract reports 2 even for SuperSpeed devices.
        var info = UsbLinkDecoder.DecodeConnectionInfo(raw)
            ?? throw new InvalidOperationException("Synthetic EX descriptor must decode.");
        byte[] config = [9, 2, 0x20, 0, 1, 1, 0, 0x80, 112];
        var power = configPresent ? UsbLinkDecoder.DecodeConfigDescriptor(config) : null;
        return UsbLinkService.CreateRow(info, flags, protocols, hasV2, power,
            "控制器 1／埠 3", 0, "synthetic device");
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Xunit;
using XinSpect;

namespace XinSpect.Tests;

// Managed synthetic table -> parser -> Collect. No default SMBIOS/WMI probe.
public class SmbiosCrossIdentityTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, SmbiosCrossFactsService.BiosKey)]
    [InlineData(1, SmbiosCrossFactsService.SystemKey)]
    [InlineData(2, SmbiosCrossFactsService.BoardKey)]
    public void JoinedDisplayCollisionDoesNotEraseFieldIdentity(int type, string key)
    {
        var facts = Collect(OsFor(type, "A", "B C"), Pair(type, "A B", "C"));
        var fact = Assert.Single(facts, f => f.Key == key);
        Assert.Equal(FactAvailability.Unknown, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.StartsWith("兩邊不同", fact.UnavailableReason);
        Assert.Contains("SMBIOS：A B C；WMI：A B C", fact.Value);
        AssertSummary(facts, 1, 0, 1, 3);
        AssertMetadata(facts, fact);
    }

    [Theory]
    [InlineData(false, "Maker")]
    [InlineData(false, "Other")]
    [InlineData(true, "Maker")]
    [InlineData(true, "Other")]
    public void DisjointPositionsHaveNoComparisonEvenWhenTheirTextMatches(bool reverse, string osValue)
    {
        var facts = reverse
            ? Collect(OsFor(0, osValue, null), Pair(0, null, "Maker"))
            : Collect(OsFor(0, null, osValue), Pair(0, "Maker", null));
        var fact = Assert.Single(facts, f => f.Key == SmbiosCrossFactsService.BiosKey);
        Assert.Equal(FactAvailability.Unknown, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("無從對照", fact.UnavailableReason);
        Assert.DoesNotContain("兩邊不同", fact.UnavailableReason);
        Assert.DoesNotContain("兩邊一致", fact.Value);
        AssertSummary(facts, 0, 0, 0, 4);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EqualSharedFieldWithMissingCounterpartDoesNotClaimWholeGroupAgreement(bool osHasExtra)
    {
        var facts = Collect(OsFor(0, "maker", osHasExtra ? "Model" : null),
            Pair(0, "Maker", osHasExtra ? null : "Model"));
        var fact = Assert.Single(facts, f => f.Key == SmbiosCrossFactsService.BiosKey);
        Assert.Equal(FactAvailability.Unknown, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("無從對照", fact.UnavailableReason);
        Assert.DoesNotContain("兩邊不同", fact.UnavailableReason);
        AssertSummary(facts, 0, 0, 0, 4);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TrueSharedDifferenceSurvivesAnotherMissingCounterpart(bool osHasExtra)
    {
        var facts = Collect(OsFor(0, "Other", osHasExtra ? "Model" : null),
            Pair(0, "Maker", osHasExtra ? null : "Model"));
        var fact = Assert.Single(facts, f => f.Key == SmbiosCrossFactsService.BiosKey);
        Assert.Equal(FactAvailability.Unknown, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.StartsWith("兩邊不同", fact.UnavailableReason);
        Assert.DoesNotContain("無從對照", fact.UnavailableReason);
        AssertSummary(facts, 1, 0, 1, 3);
    }

    [Theory]
    [InlineData(" Maker ", " Model ", "maker", "model")]
    [InlineData("Maker", null, "maker", null)]
    [InlineData("Maker", null, "Maker", "")]
    [InlineData("Maker", null, "Maker", " \t ")]
    [InlineData("Maker", " \t ", "Maker", null)]
    [InlineData("0", "0", "0", "0")]
    public void CorrespondingValuesKeepCaseTrimMissingAndLiteralZeroControls(
        string smbiosA, string? smbiosB, string osA, string? osB)
    {
        var facts = Collect(OsFor(0, osA, osB), Pair(0, smbiosA, smbiosB));
        var fact = Assert.Single(facts, f => f.Key == SmbiosCrossFactsService.BiosKey);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(1d, fact.NumericValue);
        Assert.Null(fact.UnavailableReason);
        Assert.Contains("兩邊一致", fact.Value);
        AssertSummary(facts, 1, 1, 0, 3);
    }

    [Fact]
    public void InternalWhitespaceIsNotNormalizedIntoAgreement()
    {
        var facts = Collect(OsFor(0, "A B", "C"), Pair(0, "A  B", "C"));
        var fact = Assert.Single(facts, f => f.Key == SmbiosCrossFactsService.BiosKey);
        Assert.Equal(FactAvailability.Unknown, fact.Availability);
        Assert.StartsWith("兩邊不同", fact.UnavailableReason);
        AssertSummary(facts, 1, 0, 1, 3);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(32)]
    public void CpuScalarNeverBecomesTextAgreement(int osCount)
    {
        var facts = Collect(Os(cpus: osCount), Cpu());
        var cpu = Assert.Single(facts, f => f.Key == SmbiosCrossFactsService.CpuCountKey);
        Assert.Equal(FactAvailability.Present, cpu.Availability);
        Assert.Equal((double)osCount, cpu.NumericValue);
        Assert.Contains("不是同一個量", cpu.Value);
        AssertSummary(facts, 0, 0, 0, 3);
        AssertMetadata(facts, cpu);
    }

    [Fact]
    public void CpuScalarOneDoesNotAddToActualTextAgreement()
    {
        var facts = Collect(Os("Maker", "Model", 1), Pair(0, "Maker", "Model"), Cpu());
        AssertSummary(facts, 1, 1, 0, 2);
        Assert.Contains("不代表兩邊是同一個來源", Summary(facts).Value);
    }

    [Fact]
    public void CpuScalarOneDoesNotHideActualTextDisagreement()
    {
        var facts = Collect(Os("Other", null, 1), Pair(0, "Maker", "Model"), Cpu());
        AssertSummary(facts, 1, 0, 1, 2);
        Assert.Equal(1d, Assert.Single(facts, f => f.Key == SmbiosCrossFactsService.CpuCountKey).NumericValue);
    }

    [Fact]
    public void MissingCpuSideRetainsExistingFourGroupNoBasisCount()
    {
        var facts = Collect(Os(), Cpu());
        var cpu = Assert.Single(facts, f => f.Key == SmbiosCrossFactsService.CpuCountKey);
        Assert.Equal(FactAvailability.Unknown, cpu.Availability);
        Assert.Null(cpu.NumericValue);
        Assert.Contains("無從對照", cpu.UnavailableReason);
        AssertSummary(facts, 0, 0, 0, 4);
    }

    private static HardwareFact Summary(IReadOnlyList<HardwareFact> facts)
        => Assert.Single(facts, f => f.Key == SmbiosCrossFactsService.ComparableKey);

    private static void AssertSummary(IReadOnlyList<HardwareFact> facts,
        int comparable, int agreed, int disagreed, int noBasis)
    {
        var summary = Summary(facts);
        Assert.Contains($"可對照 {comparable} 組（一致 {agreed}、不一致 {disagreed}）；無從對照 {noBasis} 組", summary.Value);
        Assert.Equal(comparable == 0 ? FactAvailability.NotApplicable : FactAvailability.Present,
            summary.Availability);
        if (comparable == 0)
        {
            Assert.Null(summary.NumericValue);
            Assert.Contains("不給一致率", summary.UnavailableReason);
            Assert.Contains("原本帶了數字 0", summary.UnavailableReason);
        }
        else
        {
            Assert.Equal((double)comparable, summary.NumericValue);
            Assert.Contains("不給一致率", summary.Value);
        }
    }

    private static void AssertMetadata(IReadOnlyList<HardwareFact> facts, HardwareFact fact)
    {
        Assert.Equal(new[] { SmbiosCrossFactsService.BiosKey, SmbiosCrossFactsService.SystemKey,
            SmbiosCrossFactsService.BoardKey, SmbiosCrossFactsService.CpuCountKey,
            SmbiosCrossFactsService.ComparableKey }, facts.Select(f => f.Key).ToArray());
        Assert.Equal("SMBIOS×OS", fact.Category);
        Assert.Equal(FactTrustLevel.Measured, fact.Trust);
        Assert.False(fact.Sensitive);
        Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.Contains("SMBIOS 表列 × WMI", fact.Source);
    }

    private static SmbiosCrossFactsService.OsView Os(string? a = null, string? b = null, int? cpus = null)
        => new(a, b, null, null, null, null, cpus);

    private static SmbiosCrossFactsService.OsView OsFor(int type, string? a, string? b)
        => type switch
        {
            0 => Os(a, b),
            1 => new(null, null, a, b, null, null, null),
            2 => new(null, null, null, null, a, b, null),
            _ => throw new ArgumentOutOfRangeException(nameof(type)),
        };

    private static IReadOnlyList<HardwareFact> Collect(SmbiosCrossFactsService.OsView os, params byte[][] structures)
    {
        var parsed = SmbiosParser.Parse(structures.SelectMany(x => x).ToArray());
        Assert.Equal(structures.Length, parsed.Count);
        return SmbiosCrossFactsService.Collect(At, os, () => parsed);
    }

    private static byte[] Pair(int type, string? a, string? b)
    {
        var data = new byte[type switch { 0 => 0x12, 1 => 0x1B, 2 => 0x0F,
            _ => throw new ArgumentOutOfRangeException(nameof(type)) }];
        data[0] = (byte)type;
        data[1] = (byte)data.Length;
        data[2] = (byte)type;
        data[3] = 1;
        var strings = new List<string>();
        data[0x04] = Add(a);
        data[0x05] = Add(b);
        return Pack(data, strings);

        byte Add(string? value)
        {
            if (string.IsNullOrEmpty(value)) return 0;
            strings.Add(value);
            return (byte)strings.Count;
        }
    }

    private static byte[] Cpu()
    {
        var data = new byte[0x30];
        data[0] = 4;
        data[1] = (byte)data.Length;
        data[3] = 4;
        data[0x18] = 0x41;
        data[0x25] = 32;
        return Pack(data, Array.Empty<string>());
    }

    private static byte[] Pack(byte[] data, IReadOnlyList<string> strings)
    {
        var raw = new List<byte>(data);
        foreach (string value in strings)
        {
            raw.AddRange(Encoding.Latin1.GetBytes(value));
            raw.Add(0);
        }
        if (strings.Count == 0) raw.Add(0);
        raw.Add(0);
        return raw.ToArray();
    }
}

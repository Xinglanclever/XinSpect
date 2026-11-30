using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace XinSpect.Tests;

/// <summary>R389 storage truth regressions; uses the original public API for literal-original negative controls.</summary>
public sealed class StorageEnduranceTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void MissingProviders_DoNotClaimNoHardwareOrFailedAttempt()
    {
        // Suppress real WMI so this regression is entirely synthetic and hardware independent.
        var facts = StorageDeepFactsService.Collect(At, controller: () => []);
        Assert.Equal(6, facts.Count);
        Assert.All(facts.Skip(1), f =>
        {
            Assert.Equal(FactAvailability.NotSupported, f.Availability);
            Assert.Null(f.NumericValue);
            Assert.Equal(FactTrustLevel.Unknown, f.Trust);
            Assert.False(string.IsNullOrWhiteSpace(f.UnavailableReason));
        });
    }

    [Fact]
    public void SameGiBUnits_ComputeConsumedTbwWithout1024OrInventedDwpd()
    {
        var input = new StorageDeepFactsService.DwpdInput(2400, 512, 512);
        var fact = StorageDeepFactsService.DailyWritesFact(At, () => input);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(5.12, fact.NumericValue!.Value, 10);
        Assert.Equal("GiB/日", fact.Unit);
        Assert.Contains("已用 TBW 比例 100%", fact.Value);
        Assert.DoesNotContain("推算 DWPD", fact.Value);
        Assert.DoesNotContain("DWPD", fact.Name);
        Assert.Contains("未提供同碟容量", fact.Value);
        Assert.DoesNotContain("NVMe Health Log", fact.Source);
    }

    [Fact]
    public void SeparateDwpdAndDailyWriteProducers_ArePreservedThroughAllFactsAndSnapshot()
    {
        var dwpd = PlatformDeepDiveFactsService.DwpdFact(At, () => new(1, 1000, 0.5, 5));
        var dailyWrites = StorageDeepFactsService.DailyWritesFact(At, () => new(2400, 512, 512));
        var lab = new EvidenceLabService();

        typeof(EvidenceLabService).GetProperty(nameof(EvidenceLabService.PlatformDeepDiveFacts))!
            .GetSetMethod(nonPublic: true)!.Invoke(lab, [new[] { dwpd }]);
        typeof(EvidenceLabService).GetProperty(nameof(EvidenceLabService.StorageDeepFacts))!
            .GetSetMethod(nonPublic: true)!.Invoke(lab, [new[] { dailyWrites }]);

        var allFacts = lab.AllFacts;
        Assert.Equal(FactAvailability.Present, Assert.Single(allFacts, f => f.Key == PlatformDeepDiveFactsService.DwpdKey).Availability);
        Assert.Equal(FactAvailability.Present, Assert.Single(allFacts, f => f.Key == StorageDeepFactsService.DailyWritesKey).Availability);

        var snapshotFacts = allFacts.Where(f => f.Key is
            PlatformDeepDiveFactsService.DwpdKey or StorageDeepFactsService.DailyWritesKey);
        var snapshot = HardwareSnapshotService.Create("3.36", snapshotFacts, includeSensitive: false);
        Assert.Equal(2, snapshot.Facts.Count);
        Assert.Equal(FactAvailability.Present, Assert.Single(snapshot.Facts, f => f.Key == PlatformDeepDiveFactsService.DwpdKey).Availability);
        Assert.Equal(FactAvailability.Present, Assert.Single(snapshot.Facts, f => f.Key == StorageDeepFactsService.DailyWritesKey).Availability);
    }

    [Fact]
    public void ConsumedTbwOver100Percent_IsNotClampedOrAnnualized()
    {
        var a = StorageDeepFactsService.DailyWritesFact(At, () => new(24, 1024, 512));
        var b = StorageDeepFactsService.DailyWritesFact(At, () => new(2400, 1024, 512));
        Assert.Contains("已用 TBW 比例 200%", a.Value);
        Assert.Contains("已用 TBW 比例 200%", b.Value);
        Assert.Equal(1024, a.NumericValue);
        Assert.Equal(10.24, b.NumericValue!.Value, 10);
    }

    [Fact]
    public void MissingRatedTbw_StillReturnsOnlyPoweredOnDailyGiB()
    {
        var fact = StorageDeepFactsService.DailyWritesFact(At, () => new(48, 100, null));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(50, fact.NumericValue);
        Assert.Contains("標稱 TBW 未知", fact.Value);
        Assert.Contains("通電日不是曆日", fact.Value);
        Assert.Contains("同一顆碟", fact.Value);
    }

    [Fact]
    public void GenuineZeroWrites_WithPositiveTimeIsPresentZero()
    {
        var fact = StorageDeepFactsService.DailyWritesFact(At, () => new(24, 0, 512));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(0, fact.NumericValue);
        Assert.Contains("已用 TBW 比例 0%", fact.Value);
    }

    [Fact]
    public void ZeroPowerOnTime_IsUnknownRatherThanNoHardware()
    {
        var fact = StorageDeepFactsService.DailyWritesFact(At, () => new(0, 100, 512));
        Assert.Equal(FactAvailability.Unknown, fact.Availability);
        Assert.Null(fact.NumericValue);
    }

    public static IEnumerable<object[]> InvalidEnduranceInputs()
    {
        yield return [-1L, 100d, 512d];
        yield return [24L, -1d, 512d];
        yield return [24L, double.NaN, 512d];
        yield return [24L, double.PositiveInfinity, 512d];
        yield return [24L, double.NegativeInfinity, 512d];
        yield return [24L, 100d, 0d];
        yield return [24L, 100d, -1d];
        yield return [24L, 100d, double.NaN];
        yield return [24L, 100d, double.PositiveInfinity];
        yield return [24L, 100d, double.NegativeInfinity];
        yield return [1L, double.MaxValue, null!]; // Finite inputs can overflow the daily rate.
        yield return [24L, double.MaxValue, double.Epsilon]; // Finite inputs can overflow the fraction.
        yield return [long.MaxValue, double.Epsilon, null!]; // A positive value must not become a reported zero.
    }

    [Theory]
    [MemberData(nameof(InvalidEnduranceInputs))]
    public void InvalidOrUnrepresentableEnduranceInput_IsReadError(long hours, double written, double? rated)
    {
        var fact = StorageDeepFactsService.DailyWritesFact(At, () => new(hours, written, rated));
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Empty(fact.Value);
    }

    [Fact]
    public void MissingControllerMode_DoesNotPublishFabricatedZeroDiskTopology()
    {
        var fact = StorageDeepFactsService.ControllerTreeFact(At, () => [new("Controller A", "未回報", 0)]);
        Assert.Equal(FactAvailability.Unknown, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("Controller A", fact.Value);
        Assert.Contains("歸屬磁碟數未回報", fact.Value);
        Assert.DoesNotContain("0 碟", fact.Value);
        Assert.DoesNotContain("碟 0 顆", fact.Value);
    }

    [Fact]
    public void CompleteControllerCounts_DoNotOverflowIntSum()
    {
        var fact = StorageDeepFactsService.ControllerTreeFact(At, () =>
            [new("A", "AHCI", int.MaxValue), new("B", "AHCI", int.MaxValue)]);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(2, fact.NumericValue);
        Assert.Contains("4294967294", fact.Value);
    }

    [Fact]
    public void InvalidControllerAndBridgeRows_RefuseWithoutNullDereference()
    {
        var facts = new[]
        {
            StorageDeepFactsService.ControllerTreeFact(At, () => [null!]),
            StorageDeepFactsService.ControllerTreeFact(At, () => [new("", "AHCI", 1)]),
            StorageDeepFactsService.ControllerTreeFact(At, () => [new("A", "AHCI", -1)]),
            StorageDeepFactsService.BridgeFact(At, () => [null!]),
            StorageDeepFactsService.BridgeFact(At, () => [new("", null, false)]),
        };
        Assert.All(facts, f =>
        {
            Assert.Equal(FactAvailability.ReadError, f.Availability);
            Assert.Null(f.NumericValue);
        });
    }

    [Theory]
    [InlineData(-1, 0, 0)]
    [InlineData(0, -1, 0)]
    [InlineData(0, 0, -1)]
    public void NegativeSpacesCounts_DoNotBecomeAbsentPool(int pools, int physical, int virtualDisks)
    {
        var fact = StorageDeepFactsService.SpacesFact(At, () => new(pools, physical, virtualDisks, "Mirror"));
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
    }

    [Fact]
    public void SpacesWithMissingResiliency_KeepsInventoryAsUnknown()
    {
        var fact = StorageDeepFactsService.SpacesFact(At, () => new(1, 4, 2, null!));
        Assert.Equal(FactAvailability.Unknown, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("儲存池 1 個", fact.Value);
        Assert.Contains("韌性 未回報", fact.Value);
    }

    [Theory]
    [InlineData(-1, 0, 0)]
    [InlineData(0, -1, 0)]
    [InlineData(0, 0, -1)]
    public void NegativeCrossCheckCounts_AreNotAValidComparison(int wmiOnly, int toolOnly, int agreed)
    {
        var fact = StorageDeepFactsService.CrossCheckFact(At, () => new(wmiOnly, toolOnly, agreed, ""));
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
    }

    [Theory]
    [InlineData("", 1, 0)]
    [InlineData("2026-02-30", 1, 0)]
    [InlineData("2026-10-01", -1, 0)]
    [InlineData("2026-10-01", 1, -1)]
    [InlineData("2026-10-01", 1, 2)]
    public void InvalidFirmwareTable_DoesNotClaimKnownIssueResult(string date, int entries, int hits)
    {
        var fact = StorageDeepFactsService.FirmwareKnownFact(At, () => new(date, entries, hits, null));
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
    }

    [Fact]
    public void FirmwareTableWithUnreadFirmware_IsUnknownRatherThanClean()
    {
        var fact = StorageDeepFactsService.FirmwareKnownFact(At, () => new("2026-10-01", 42, null, null));
        Assert.Equal(FactAvailability.Unknown, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("2026-10-01", fact.Value);
        Assert.Contains("讀不到不等於未命中", fact.Value);
    }

    [Fact]
    public void ProvidedNullAndThrowingProviders_AreReadErrors()
    {
        var missingTable = StorageDeepFactsService.FirmwareKnownFact(At, () => null);
        Assert.Equal(FactAvailability.Unknown, missingTable.Availability);
        Assert.Null(missingTable.NumericValue);
        var facts = new[]
        {
            StorageDeepFactsService.ControllerTreeFact(At, () => null),
            StorageDeepFactsService.BridgeFact(At, () => null),
            StorageDeepFactsService.SpacesFact(At, () => null),
            StorageDeepFactsService.CrossCheckFact(At, () => null),
            StorageDeepFactsService.DailyWritesFact(At, () => null),
            StorageDeepFactsService.ControllerTreeFact(At, () => throw new InvalidOperationException()),
            StorageDeepFactsService.BridgeFact(At, () => throw new InvalidOperationException()),
            StorageDeepFactsService.SpacesFact(At, () => throw new InvalidOperationException()),
            StorageDeepFactsService.FirmwareKnownFact(At, () => throw new InvalidOperationException()),
            StorageDeepFactsService.CrossCheckFact(At, () => throw new InvalidOperationException()),
            StorageDeepFactsService.DailyWritesFact(At, () => throw new InvalidOperationException()),
        };
        Assert.All(facts, f =>
        {
            Assert.Equal(FactAvailability.ReadError, f.Availability);
            Assert.Null(f.NumericValue);
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ExplicitAccessDenied_IsInsufficientPrivilegeAcrossAllProbes(int exceptionKind)
    {
        Exception Denied() => exceptionKind switch
        {
            0 => new UnauthorizedAccessException("denied"),
            1 => new System.Security.SecurityException("denied"),
            _ => new System.Runtime.InteropServices.COMException("denied", unchecked((int)0x80070005)),
        };
        var facts = new[]
        {
            StorageDeepFactsService.ControllerTreeFact(At, () => throw Denied()),
            StorageDeepFactsService.BridgeFact(At, () => throw Denied()),
            StorageDeepFactsService.SpacesFact(At, () => throw Denied()),
            StorageDeepFactsService.FirmwareKnownFact(At, () => throw Denied()),
            StorageDeepFactsService.CrossCheckFact(At, () => throw Denied()),
            StorageDeepFactsService.DailyWritesFact(At, () => throw Denied()),
        };
        Assert.All(facts, f =>
        {
            Assert.Equal(FactAvailability.InsufficientPrivilege, f.Availability);
            Assert.Null(f.NumericValue);
            Assert.Empty(f.Value);
        });
    }
}

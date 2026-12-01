using System.ComponentModel;
using System.IO;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.Json;
using Xunit;

namespace XinSpect.Tests;

// Existing public APIs only for the three facts. Offline consumer fixtures use existing publication seams.
// Compile/run this exact file against the saved old source for negative controls; no product API additions.
public sealed class PlatformGovernanceStubTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly string[] Keys =
    [
        PlatformGovernanceFactsService.RasKey,
        PlatformGovernanceFactsService.UwpKey,
        PlatformGovernanceFactsService.VrrKey,
    ];

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void MissingDefaultProviderCannotPublishFabricatedPresentZero(int target)
    {
        var fact = Invoke(target, useDefault: true);
        AssertUnavailable(fact, target, FactAvailability.NotSupported);
        Assert.Contains("未接入", fact.UnavailableReason);
        Assert.DoesNotContain(" 0", fact.Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ExplicitProviderZeroRemainsPresentAndIsNotAbsentHardware(int target)
    {
        var fact = Invoke(target, [0, 0, 0, 0]);
        Assert.Equal(Keys[target], fact.Key);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal(0d, fact.NumericValue);
        Assert.Contains(" 0", fact.Value);
        Assert.Equal(At, fact.MeasuredAtUtc);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ExistingSuppliedNonzeroSummaryStillPreservesAllFieldsAndOneInvocation(int target)
    {
        int calls = 0;
        var fact = Invoke(target, [10, 2, 1, 7], observed: () => calls++);
        Assert.Equal(1, calls);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(10d, fact.NumericValue);
        foreach (int count in new[] { 10, 2, 1, 7 }) Assert.Contains(" " + count, fact.Value);
        Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.Contains("提供者", fact.Source);
        Assert.Contains("來源更新時間未驗證", fact.Source);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void CountersAreNotAssumedToBeMutuallyExclusivePartitions(int target)
    {
        var fact = Invoke(target, [2, 2, 2, 2]);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(2d, fact.NumericValue);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void SuppliedNullRetainsOriginalReadErrorContract(int target)
        => AssertUnavailable(Invoke(target), target, FactAvailability.ReadError);

    public static IEnumerable<object[]> InvalidCounts()
    {
        for (int target = 0; target < 3; target++)
            for (int field = 0; field < 4; field++)
                yield return new object[] { target, field };
    }

    [Theory]
    [MemberData(nameof(InvalidCounts))]
    public void NegativeFieldCannotBePublishedAsSuccessfulSummary(int target, int field)
    {
        int[] counts = [10, 2, 1, 1];
        counts[field] = -1;
        AssertUnavailable(Invoke(target, counts), target, FactAvailability.ReadError);
    }

    public static IEnumerable<object[]> ProviderExceptions()
    {
        for (int target = 0; target < 3; target++)
            for (int kind = 0; kind < 8; kind++)
                yield return new object[] { target, kind };
    }

    [Theory]
    [MemberData(nameof(ProviderExceptions))]
    public void ProviderFailureNeverBecomesZeroAndExplicitDenialIsPreserved(int target, int kind)
    {
        const string privateMessage = "PRIVATE-PROVIDER-DETAIL";
        Exception error = kind switch
        {
            0 => new UnauthorizedAccessException(privateMessage),
            1 => new SecurityException(privateMessage),
            2 => new Win32Exception(5, privateMessage),
            3 => new COMException(privateMessage, unchecked((int)0x80070005)),
            4 => ManagementAccessDenied(privateMessage),
            5 => new IOException(privateMessage),
            6 => new Win32Exception(50, privateMessage),
            7 => new OperationCanceledException(privateMessage),
            _ => throw new InvalidOperationException("unexpected fixture exception"),
        };
        var fact = Invoke(target, error: error);
        AssertUnavailable(fact, target, kind < 5
            ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError);
        Assert.DoesNotContain(privateMessage, fact.UnavailableReason);
    }

    [Fact]
    public void ExistingPublicationAndSnapshotConsumersKeepUnsupportedFactsAndNoNumericZero()
    {
        var memory = PhysicalMemorySnapshotSource.ReadRows(() => Array.Empty<PhysicalMemoryRawRow>());
        var batch = PlatformGovernanceFactsService.CollectPublicationBatch(At, () => memory,
            (at, summary) =>
            [
                PlatformGovernanceFactsService.RasFact(at),
                PlatformGovernanceFactsService.UwpFact(at),
                PlatformGovernanceFactsService.VrrFact(at),
            ]);
        var lab = new EvidenceLabService();
        var lease = lab.BeginPlatformGovernanceCollection(0, CancellationToken.None);
        Assert.True(lab.CollectPlatformGovernance(lease, () => batch));
        Assert.Equal(Keys, lab.PlatformGovernanceFacts.Select(f => f.Key));
        foreach (string key in Keys)
        {
            var fact = Assert.Single(lab.AllFacts, f => f.Key == key);
            Assert.Equal(FactAvailability.NotSupported, fact.Availability);
            Assert.Null(fact.NumericValue);
        }
        var snapshot = HardwareSnapshotService.Create("governance-stubs-candidate",
            lab.PlatformGovernanceFacts, includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        using var document = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        var rows = document.RootElement.GetProperty("facts").EnumerateArray().ToArray();
        Assert.Equal(3, rows.Length);
        foreach (var row in rows)
        {
            Assert.Contains(row.GetProperty("key").GetString(), Keys);
            Assert.Equal("NotSupported", row.GetProperty("availability").GetString());
            Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
            Assert.False(string.IsNullOrWhiteSpace(row.GetProperty("unavailableReason").GetString()));
        }
    }

    private static HardwareFact Invoke(int target, int[]? counts = null, Exception? error = null,
        bool useDefault = false, Action? observed = null)
    {
        if (useDefault) return target switch
        {
            0 => PlatformGovernanceFactsService.RasFact(At),
            1 => PlatformGovernanceFactsService.UwpFact(At),
            2 => PlatformGovernanceFactsService.VrrFact(At),
            _ => throw new ArgumentOutOfRangeException(nameof(target)),
        };
        void Observe() { observed?.Invoke(); if (error is not null) throw error; }
        return target switch
        {
            0 => PlatformGovernanceFactsService.RasFact(At, () =>
            { Observe(); return counts is null ? null : new(counts[0], counts[1], counts[2], counts[3]); }),
            1 => PlatformGovernanceFactsService.UwpFact(At, () =>
            { Observe(); return counts is null ? null : new(counts[0], counts[1], counts[2], counts[3]); }),
            2 => PlatformGovernanceFactsService.VrrFact(At, () =>
            { Observe(); return counts is null ? null : new(counts[0], counts[1], counts[2], counts[3]); }),
            _ => throw new ArgumentOutOfRangeException(nameof(target)),
        };
    }

    private static void AssertUnavailable(HardwareFact fact, int target, FactAvailability expected)
    {
        Assert.Equal(Keys[target], fact.Key);
        Assert.Equal(expected, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Empty(fact.Value);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
        Assert.Equal(At, fact.MeasuredAtUtc);
    }

    private static ManagementException ManagementAccessDenied(string message)
    {
        var constructor = typeof(ManagementException).GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic, null,
            [typeof(ManagementStatus), typeof(string), typeof(ManagementBaseObject)], null)
            ?? throw new InvalidOperationException("ManagementException status constructor was not found.");
        var error = (ManagementException)constructor.Invoke([ManagementStatus.AccessDenied, message, null]);
        Assert.Equal(ManagementStatus.AccessDenied, error.ErrorCode);
        return error;
    }
}

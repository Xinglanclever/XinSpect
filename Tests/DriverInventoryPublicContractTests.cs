using System.ComponentModel;
using System.IO;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using Xunit;

namespace XinSpect.Tests;

// Uses only the original positional DriverListState and DriverListFact API.
// This file can be compiled against the pre-candidate source for a real negative control.
public class DriverInventoryPublicContractTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(-1, 0, 0, 0)]
    [InlineData(1, -1, 2, 0)]
    [InlineData(1, 2, -1, 0)]
    [InlineData(1, 1, 0, -1)]
    [InlineData(3, 1, 1, 0)]
    [InlineData(1, 1, 1, 0)]
    [InlineData(0, int.MaxValue, int.MaxValue, 0)]
    public void InvalidCountsCannotBecomeConfirmedWholeMachineInventory(
        int drivers, int signed, int unsigned, int problems)
    {
        var fact = PlatformGovernanceFactsService.DriverListFact(At,
            () => new(drivers, signed, unsigned, problems));
        AssertUnavailable(fact, FactAvailability.ReadError);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ExplicitAccessDenialIsPreservedWithoutPublishingZero(int kind)
    {
        Exception error = kind switch
        {
            0 => new UnauthorizedAccessException("PRIVATE-NAME"),
            1 => new SecurityException("PRIVATE-NAME"),
            2 => new Win32Exception(5, "PRIVATE-NAME"),
            3 => new COMException("PRIVATE-NAME", unchecked((int)0x80070005)),
            _ => CreateManagementAccessDenied(),
        };
        var fact = PlatformGovernanceFactsService.DriverListFact(At, () => throw error);
        AssertUnavailable(fact, FactAvailability.InsufficientPrivilege);
        Assert.DoesNotContain("PRIVATE-NAME", fact.UnavailableReason);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void NonPermissionFailuresDoNotBecomeZeroOrPrivilegeClaims(int kind)
    {
        Exception error = kind switch
        {
            0 => new IOException("PRIVATE-NAME"),
            1 => new TimeoutException("PRIVATE-NAME"),
            _ => new Win32Exception(6, "PRIVATE-NAME"),
        };
        var fact = PlatformGovernanceFactsService.DriverListFact(At, () => throw error);
        AssertUnavailable(fact, FactAvailability.ReadError);
        Assert.DoesNotContain("PRIVATE-NAME", fact.UnavailableReason);
    }

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(3, 2, 1, 1)]
    public void CompleteValidCountsIncludingTrueZeroRemainReported(
        int drivers, int signed, int unsigned, int problems)
    {
        var fact = PlatformGovernanceFactsService.DriverListFact(At,
            () => new(drivers, signed, unsigned, problems));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal((double)drivers, fact.NumericValue);
        Assert.Null(fact.UnavailableReason);
    }

    [Fact]
    public void MissingProviderResultIsReadError()
        => AssertUnavailable(PlatformGovernanceFactsService.DriverListFact(At, () => null),
            FactAvailability.ReadError);

    private static void AssertUnavailable(HardwareFact fact, FactAvailability availability)
    {
        Assert.Equal(PlatformGovernanceFactsService.DriverListKey, fact.Key);
        Assert.Equal(availability, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Empty(fact.Value);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
    }

    private static ManagementException CreateManagementAccessDenied()
    {
        var constructor = typeof(ManagementException).GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic, null,
            [typeof(ManagementStatus), typeof(string), typeof(ManagementBaseObject)], null)
            ?? throw new InvalidOperationException("ManagementException status constructor was not found.");
        return (ManagementException)constructor.Invoke([ManagementStatus.AccessDenied, "PRIVATE-NAME", null]);
    }
}

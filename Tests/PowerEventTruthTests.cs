using Xunit;

namespace XinSpect.Tests;

// These tests use only the pre-R389 public API so the original source can be
// compiled literally for the negative control; no candidate-only helpers here.
public sealed class PowerEventTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 2, 0, 0, TimeSpan.FromHours(8));

    [Fact]
    public void User32_1074_is_initiated_shutdown_or_restart_not_unexpected()
    {
        var fact = NetworkSecurityInventoryFactsService.PowerEventFact(At, () => new(1, 2, 3));
        Assert.Contains("User32 已發起關機／重啟 1074 2", fact.Value);
        Assert.DoesNotContain("非預期關機 1074", fact.Value);
        Assert.Contains("EventLog 非預期關機 6008 3", fact.Value);
        Assert.Contains("事件筆數不是獨立事故數", fact.Value);
    }

    [Theory]
    [InlineData(-1, 0, 0)]
    [InlineData(0, -1, 0)]
    [InlineData(0, 0, -1)]
    [InlineData(int.MinValue, int.MaxValue, 1)]
    public void Invalid_negative_counts_never_publish_a_numeric_fact(int kernel, int initiated, int unexpected)
    {
        var fact = NetworkSecurityInventoryFactsService.PowerEventFact(At, () => new(kernel, initiated, unexpected));
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Empty(fact.Value);
    }

    [Fact]
    public void Sum_uses_wide_arithmetic_instead_of_wrapping_Int32()
    {
        var fact = NetworkSecurityInventoryFactsService.PowerEventFact(At, () => new(int.MaxValue, int.MaxValue, int.MaxValue));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(6442450941d, fact.NumericValue);
    }

    [Fact]
    public void Injected_counts_do_not_claim_a_native_provider_or_time_scope()
    {
        var fact = NetworkSecurityInventoryFactsService.PowerEventFact(At, () => new(0, 0, 0));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(0d, fact.NumericValue);
        Assert.Contains("未提供 provider、期間或截斷資訊", fact.Value);
        Assert.Contains("來源範圍未提供", fact.Source);
        Assert.Contains("沒事件不等於沒問題", fact.Value);
    }

    [Fact]
    public void Null_and_failed_probe_publish_no_partial_counts()
    {
        var missing = NetworkSecurityInventoryFactsService.PowerEventFact(At, () => null);
        var failed = NetworkSecurityInventoryFactsService.PowerEventFact(At, () => throw new InvalidOperationException());
        foreach (var fact in new[] { missing, failed })
        {
            Assert.Equal(FactAvailability.ReadError, fact.Availability);
            Assert.Null(fact.NumericValue);
            Assert.Empty(fact.Value);
        }
    }

    [Fact]
    public void Explicit_access_denial_is_insufficient_privilege()
    {
        var denied = NetworkSecurityInventoryFactsService.PowerEventFact(At, () => throw new UnauthorizedAccessException());
        var security = NetworkSecurityInventoryFactsService.PowerEventFact(At, () => throw new System.Security.SecurityException());
        foreach (var fact in new[] { denied, security })
        {
            Assert.Equal(FactAvailability.InsufficientPrivilege, fact.Availability);
            Assert.Null(fact.NumericValue);
        }
    }
}

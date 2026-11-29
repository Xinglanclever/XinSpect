using XinSpectCli;
using Xunit;

namespace XinSpect.Tests;

[Collection(WpfCollection.Name)]
public sealed class ExecutionContextStatusTests : IDisposable
{
    private readonly CliLanguage _language = CliLocalization.Current;
    public void Dispose() => CliLocalization.TrySet(_language switch { CliLanguage.English => "en", CliLanguage.Simplified => "zh-S", _ => "zh-T" });
    [Theory]
    [InlineData("S-1-5-18", "SYSTEM")]
    [InlineData("S-1-5-19", "LOCAL SERVICE")]
    [InlineData("S-1-5-20", "NETWORK SERVICE")]
    [InlineData("S-1-5-80-123", "VIRTUAL SERVICE")]
    [InlineData("S-1-5-82-123", "IIS APPPOOL")]
    [InlineData("S-1-5-21-1-2-3-500", "USER")]
    [InlineData(null, "UNKNOWN")]
    public void IdentityUsesSidRatherThanAccountName(string? sid, string expected)
        => Assert.Equal(expected, ExecutionContextStatus.AccountKind(sid));

    [Theory]
    [InlineData(4u, TokenGroupState.Enabled, true)]
    [InlineData(0u, TokenGroupState.Disabled, false)]
    [InlineData(16u, TokenGroupState.DenyOnly, false)]
    [InlineData(20u, TokenGroupState.DenyOnly, false)]
    public void OnlyEffectiveAdministratorGroupGrantsTheSummary(uint attributes, TokenGroupState state, bool admin)
    {
        var group = ExecutionContextStatus.Group("S-1-5-32-544", attributes);
        var token = new ExecutionIdentity("USER", false, [group]);
        Assert.Equal(state, group.State);
        Assert.Equal(admin, token.EffectiveAdministrator);
    }

    [Fact]
    public void RequestedGroupsRemainSeparateAndCanOverlap()
    {
        var token = new ExecutionIdentity("USER", false, new[] { "545", "546", "547", "551" }
            .Select(suffix => ExecutionContextStatus.Group("S-1-5-32-" + suffix, 4)).ToArray());
        Assert.Equal(new[] { "Users", "Guests", "Power Users", "Backup Operators" }, token.Groups.Select(g => g.Name));
        Assert.False(token.EffectiveAdministrator);
        CliLocalization.TrySet("en");
        string summary = SessionStatus.IdentityLabel(token);
        Assert.All(token.Groups, group => Assert.Contains(group.Name, summary));
        Assert.Contains("not elevated", summary);
    }

    [Fact]
    public void UnknownElevationIsNotPresentedAsNotElevated()
    {
        CliLocalization.TrySet("en");
        string summary = SessionStatus.IdentityLabel(new("SYSTEM", null, []));
        Assert.Contains("SYSTEM", summary);
        Assert.Contains("elevation unknown", summary);
        Assert.DoesNotContain("not elevated", summary);
    }

    [Theory]
    [InlineData(1u, WinRing0ServiceState.Stopped)]
    [InlineData(4u, WinRing0ServiceState.Running)]
    [InlineData(2u, WinRing0ServiceState.Pending)]
    [InlineData(0u, WinRing0ServiceState.Unknown)]
    [InlineData(99u, WinRing0ServiceState.Unknown)]
    public void ScmUnknownCannotBecomeStoppedOrNotRegistered(uint native, WinRing0ServiceState expected)
        => Assert.Equal(expected, ExecutionContextStatus.ServiceState(native));

    [Theory]
    [InlineData("zh-T")]
    [InlineData("zh-S")]
    [InlineData("en")]
    public void StatusRetainsIndependentIdentityAndServiceState(string language)
    {
        CliLocalization.TrySet(language);
        string token = SessionStatus.IdentityLabel(new("NETWORK SERVICE", false, []));
        string service = SessionStatus.Ring0Label(new([new("WinRing0_1_2_0", WinRing0ServiceState.Stopped)]));
        Assert.Contains("NETWORK SERVICE", token);
        Assert.Contains("WinRing0.sys", service);
        Assert.DoesNotContain("MSR", service);
        Assert.NotEqual(service, SessionStatus.Ring0Label(new([new("WinRing0", WinRing0ServiceState.NotRegistered)])));
        if (language == "en") Assert.DoesNotMatch("[\u3400-\u9fff]", token + service);
    }
}

using System.Diagnostics.Eventing.Reader;
using System.Reflection;
using Xunit;

namespace XinSpect.Tests;

// Pure synthetic event XML. No EventLog/WMI read; reflection keeps literal-old-source negative builds compilable.
public class BootDurationEventTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    private static HardwareFact Read(Func<string?> probe)
    {
        var method = typeof(BootTimingFactsService).GetMethod("CollectDurationFromEventXml", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);
        try { return (HardwareFact)method.Invoke(null, [At, probe])!; }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        { throw error.InnerException; }
    }

    private static string Event(string fields, string provider = "Microsoft-Windows-Diagnostics-Performance",
        string id = "100", string timestamp = "2026-11-30T23:58:00.123456700Z")
        => $"<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><Provider Name='{provider}'/><EventID>{id}</EventID><TimeCreated SystemTime='{timestamp}'/></System><EventData>{fields}</EventData></Event>";

    [Fact]
    public void NamedBootTimeWinsOverPostBootTimeAndAnyPropertyPosition()
    {
        // The historical positional reader selected BootPostBootTime. Other fields are deliberately reordered.
        string fields = "<Data Name='BootPostBootTime'>3000</Data>"
            + string.Concat(Enumerable.Range(0, 20).Select(index => $"<Data Name='Other{index}'>999</Data>"))
            + "<Data Name='BootTime'>15000</Data><Data Name='MainPathBootTime'>12000</Data>";
        var fact = Read(() => Event(fields));
        Assert.Equal("boot.duration_ms", fact.Key);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal(15000d, fact.NumericValue);
        Assert.Contains("15.0 秒", fact.Value);
        Assert.Contains("2026-11-30 23:58:00 UTC", fact.Value);
        Assert.Contains("不保證本次開機", fact.Value);
    }

    [Theory]
    [InlineData("0", 0d)]
    [InlineData("4294967295", 4294967295d)]
    public void GenuineUInt32BoundaryValuesRemainPresent(string raw, double expected)
    {
        var fact = Read(() => Event($"<Data Name='BootTime'>{raw}</Data>"));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(expected, fact.NumericValue);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<Data Name='BootPostBootTime'>3000</Data>")]
    [InlineData("<Data Name='BootTime'>15000</Data><Data Name='BootTime'>15000</Data>")]
    [InlineData("<Data Name='BootTime'/>")]
    [InlineData("<Data Name='BootTime'>-1</Data>")]
    [InlineData("<Data Name='BootTime'>+1</Data>")]
    [InlineData("<Data Name='BootTime'>1.5</Data>")]
    [InlineData("<Data Name='BootTime'>NaN</Data>")]
    [InlineData("<Data Name='BootTime'>4294967296</Data>")]
    [InlineData("<Data Name='BootTime'> 15000 </Data>")]
    [InlineData("<Data Name='BootTime'><Value>15000</Value></Data>")]
    public void MissingDuplicateOrNonUInt32BootTimeIsReadError(string fields)
        => AssertUnavailable(Read(() => Event(fields)), FactAvailability.ReadError);

    [Theory]
    [InlineData("Other-Provider", "100")]
    [InlineData("Microsoft-Windows-Diagnostics-Performance", "101")]
    public void ProviderAndEventIdentityMustMatch(string provider, string id)
        => AssertUnavailable(Read(() => Event("<Data Name='BootTime'>15000</Data>", provider, id)), FactAvailability.ReadError);

    [Theory]
    [InlineData("")]
    [InlineData("not-a-timestampZ")]
    [InlineData("2026-11-30T23:58:00")]
    [InlineData("2026-12-01T00:00:00.0000001Z")]
    public void MissingMalformedOrFutureSourceTimeCannotBecomePresent(string timestamp)
        => AssertUnavailable(Read(() => Event("<Data Name='BootTime'>15000</Data>", timestamp: timestamp)), FactAvailability.ReadError);

    [Fact]
    public void OldRecordedEventIsLabeledAsHistoricalWithoutInventingAnExpiryThreshold()
    {
        var fact = Read(() => Event("<Data Name='BootTime'>15000</Data>", timestamp: "2020-01-01T00:00:00Z"));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Contains("2020-01-01", fact.Value);
        Assert.Contains("不保證本次開機", fact.Value);
    }

    [Fact]
    public void MissingRecordAndMissingChannelDifferFromPermissionAndReadFailures()
    {
        AssertUnavailable(Read(() => null), FactAvailability.NotSupported);
        AssertUnavailable(Read(() => throw new EventLogNotFoundException()), FactAvailability.NotSupported);
        AssertUnavailable(Read(() => throw new UnauthorizedAccessException()), FactAvailability.InsufficientPrivilege);
        AssertUnavailable(Read(() => throw new System.Security.SecurityException()), FactAvailability.InsufficientPrivilege);
        AssertUnavailable(Read(() => throw new InvalidOperationException()), FactAvailability.ReadError);
        AssertUnavailable(Read(() => "<Event>"), FactAvailability.ReadError);
    }

    [Fact]
    public void EventDataScopeAndTimestampAreRequiredAndDtdIsRejected()
    {
        const string fields = "<Data Name='BootTime'>15000</Data>";
        string valid = Event(fields);
        AssertUnavailable(Read(() => valid.Replace("<EventData>", "<UserData>").Replace("</EventData>", "</UserData>")), FactAvailability.ReadError);
        AssertUnavailable(Read(() => valid.Replace("<TimeCreated SystemTime='2026-11-30T23:58:00.123456700Z'/>", "")), FactAvailability.ReadError);
        AssertUnavailable(Read(() => "<!DOCTYPE Event [<!ENTITY duration '15000'>]>" + Event("<Data Name='BootTime'>&duration;</Data>")), FactAvailability.ReadError);
    }

    [Fact]
    public void XmlDocumentBudgetRejectsOversizedEventWithoutManufacturingZero()
    {
        string Fields(int padding) => "<Data Name='BootTime'>0</Data><Data Name='Padding'>" + new string('x', padding) + "</Data>";
        var withinBudget = Read(() => Event(Fields(64 * 1024)));
        Assert.Equal(FactAvailability.Present, withinBudget.Availability);
        Assert.Equal(0d, withinBudget.NumericValue);
        AssertUnavailable(Read(() => Event(Fields(128 * 1024))), FactAvailability.ReadError);
    }

    [Fact]
    public void ReportedReaderTimeoutIsReadErrorWithoutAZeroDuration()
    {
        // Inject a reported timeout; this does not simulate or prove hard cancellation of native EventLog I/O.
        AssertUnavailable(Read(() => throw new TimeoutException("cooperative read wait expired")), FactAvailability.ReadError);
    }

    [Fact]
    public void ExistingNullableCollectSeamKeepsGenuineZeroAndMissingValueContracts()
    {
        var zero = BootTimingFactsService.Collect(At, () => 0u, () => null).Single(fact => fact.Key == "boot.duration_ms");
        Assert.Equal(FactAvailability.Present, zero.Availability);
        Assert.Equal(0d, zero.NumericValue);
        AssertUnavailable(BootTimingFactsService.Collect(At, () => null, () => null).Single(fact => fact.Key == "boot.duration_ms"), FactAvailability.NotSupported);
    }

    private static void AssertUnavailable(HardwareFact fact, FactAvailability expected)
    {
        Assert.Equal(expected, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
    }
}

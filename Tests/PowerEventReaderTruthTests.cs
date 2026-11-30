using System.IO;
using Xunit;
using static XinSpect.NetworkSecurityInventoryFactsService;

namespace XinSpect.Tests;

// Candidate helper tests: apply these only after the original-API negative run.
public sealed class PowerEventReaderTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 2, 0, 0, TimeSpan.FromHours(8));
    private static readonly PowerEventEntry Kernel = new("Microsoft-Windows-Kernel-Power", 41, At.AddMinutes(-2));
    private static readonly PowerEventEntry Initiated = new("User32", 1074, At.AddMinutes(-1));
    private static readonly PowerEventEntry Unexpected = new("EventLog", 6008, At);

    private sealed class Reader(IEnumerable<PowerEventEntry> entries) : IPowerEventReader
    {
        private readonly Queue<PowerEventEntry> _entries = new(entries);
        internal int Calls { get; private set; }
        internal bool Disposed { get; private set; }
        internal int FailAt { get; init; } = -1;
        internal bool FailDispose { get; init; }
        internal List<TimeSpan> Timeouts { get; } = [];
        public PowerEventEntry? ReadEvent(TimeSpan timeout)
        {
            Timeouts.Add(timeout);
            Calls++;
            if (Calls == FailAt) throw new IOException("injected read failure");
            return _entries.Count == 0 ? null : _entries.Dequeue();
        }
        public void Dispose()
        {
            Disposed = true;
            if (FailDispose) throw new IOException("injected disposal failure");
        }
    }

    private static PowerEventState Read(Reader reader) => ReadPowerEvents(At, _ => reader, () => TimeSpan.Zero);

    [Fact]
    public void Query_qualifies_each_ID_by_its_provider_and_freezes_UTC_cutoff()
    {
        string? query = null;
        var reader = new Reader([]);
        ReadPowerEvents(At, q => { query = q; return reader; }, () => TimeSpan.Zero);
        Assert.NotNull(query);
        Assert.Contains("Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41", query);
        Assert.Contains("Provider[@Name='User32'] and EventID=1074", query);
        Assert.Contains("Provider[@Name='EventLog'] and EventID=6008", query);
        Assert.Contains("TimeCreated[@SystemTime <= '2026-11-30T18:00:00.0000000Z']", query);
        Assert.True(reader.Disposed);
    }

    [Theory]
    [InlineData(0, 0, 1, false)]
    [InlineData(499, 499, 500, false)]
    [InlineData(500, 500, 501, false)]
    [InlineData(501, 500, 501, true)]
    [InlineData(2000, 500, 501, true)]
    public void Counts_at_most_500_and_uses_one_lookahead_to_distinguish_exact_cap(int rows, int counted, int calls, bool truncated)
    {
        var reader = new Reader(Enumerable.Repeat(Kernel, rows));
        var state = Read(reader);
        Assert.Equal(counted, state.KernelPower41);
        Assert.Equal(calls, reader.Calls);
        Assert.True(reader.Disposed);
        Assert.Equal(truncated, state.Scope!.HasMore);
        var fact = PowerEventFact(At, () => state);
        Assert.Equal((double)counted, fact.NumericValue);
        Assert.Contains("最多 500 筆符合 provider／ID", fact.Value);
        Assert.Contains(truncated ? "已截斷" : "查詢已到尾端", fact.Value);
        Assert.Contains("列舉不是原子快照", fact.Value);
        Assert.Contains("已清除／覆寫的記錄不在範圍內", fact.Value);
        Assert.Contains("2026-11-30 18:00:00.0000000 UTC", fact.Value);
        Assert.All(reader.Timeouts, t => Assert.InRange(t, TimeSpan.FromTicks(1), PowerEventReadTimeout));
    }

    [Fact]
    public void Counts_each_semantic_class_and_accepts_clock_changes_without_reordering()
    {
        // Record order is authoritative; TimeCreated may be non-monotonic after a clock change.
        var state = Read(new Reader([Kernel, Unexpected, Initiated, Kernel]));
        Assert.Equal(2, state.KernelPower41);
        Assert.Equal(1, state.InitiatedShutdown1074);
        Assert.Equal(1, state.UnexpectedShutdown1074); // compatibility property
        Assert.Equal(1, state.DirtyShutdown6008);
        Assert.Equal(4d, PowerEventFact(At, () => state).NumericValue);
    }

    public static TheoryData<string?, int> InvalidProviderIds => new()
    {
        { "Other-Provider", 41 }, { "User32", 41 }, { "EventLog", 1074 },
        { "Microsoft-Windows-Kernel-Power", 6008 }, { null, 41 }, { "User32", 6009 },
    };

    [Theory]
    [MemberData(nameof(InvalidProviderIds))]
    public void Wrong_provider_or_id_is_failed_query_integrity_not_a_count(string? provider, int id)
    {
        var reader = new Reader([new(provider, id, At)]);
        var fact = PowerEventFact(At, () => Read(reader));
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.True(reader.Disposed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Missing_or_future_timestamp_is_not_reported_as_a_valid_cutoff(bool missing)
    {
        var reader = new Reader([Kernel with { TimeCreated = missing ? null : At.AddTicks(1) }]);
        var fact = PowerEventFact(At, () => Read(reader));
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.True(reader.Disposed);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(501)]
    public void Failure_after_partial_counts_including_lookahead_invalidates_the_fact(int failAt)
    {
        var reader = new Reader(Enumerable.Repeat(Kernel, 501)) { FailAt = failAt };
        var fact = PowerEventFact(At, () => Read(reader));
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Empty(fact.Value);
        Assert.Null(fact.NumericValue);
        Assert.True(reader.Disposed);
        Assert.Equal(failAt, reader.Calls);
    }

    [Fact]
    public void Query_open_failure_and_missing_reader_do_not_manufacture_zero_counts()
    {
        var failed = PowerEventFact(At, () => ReadPowerEvents(At, _ => throw new IOException()));
        var missing = PowerEventFact(At, () => ReadPowerEvents(At, _ => null!));
        Assert.Equal(FactAvailability.ReadError, failed.Availability);
        Assert.Equal(FactAvailability.ReadError, missing.Availability);
        Assert.Null(failed.NumericValue);
        Assert.Null(missing.NumericValue);
    }

    [Fact]
    public void Disposal_failure_does_not_publish_a_successful_partial_result()
    {
        var reader = new Reader([Kernel]) { FailDispose = true };
        var fact = PowerEventFact(At, () => Read(reader));
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.True(reader.Disposed);
    }

    [Fact]
    public void Budget_expired_after_open_stops_before_reading_and_disposes_reader()
    {
        var reader = new Reader([Kernel]);
        Assert.Throws<TimeoutException>(() => ReadPowerEvents(At, _ => reader, () => PowerEventReadBudget));
        Assert.Equal(0, reader.Calls);
        Assert.True(reader.Disposed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Late_return_including_EOF_is_failure_not_a_successful_partial_result(bool eof)
    {
        var reader = new Reader(eof ? [] : [Kernel]);
        int checks = 0;
        var fact = PowerEventFact(At, () => ReadPowerEvents(At, _ => reader,
            () => checks++ == 0 ? TimeSpan.Zero : PowerEventReadBudget));
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Equal(1, reader.Calls);
        Assert.True(reader.Disposed);
    }

    [Fact]
    public void Per_read_timeout_is_clamped_to_the_remaining_cooperative_budget()
    {
        var reader = new Reader([]);
        ReadPowerEvents(At, _ => reader, () => PowerEventReadBudget - TimeSpan.FromMilliseconds(75));
        Assert.Equal(TimeSpan.FromMilliseconds(75), Assert.Single(reader.Timeouts));
    }
}

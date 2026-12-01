using System.ComponentModel;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security;
using System.Text.Json;
using Xunit;
using static XinSpect.RecoveryInventoryFactsService;

namespace XinSpect.Tests;

// Candidate-only managed ownership seams. These declarations do not compile against the literal original service.
// No fixture opens EventLog, calls Collect/LoadRecoveryInventory or runs an executable collector.
public sealed class RecoveryExhaustReaderTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 19, 0, 0, TimeSpan.Zero);
    private const string PrivateMarker = "synthetic-private-marker-C:/synthetic/exhaust-reader-aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee";

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(499)]
    [InlineData(500)]
    [InlineData(501)]
    [InlineData(502)]
    public void BoundedInventoryDistinguishesExactEofAndDisposesEveryAcquiredRecordIncludingLookahead(int available)
    {
        var records = Enumerable.Range(0, available).Select(_ => new FakeRecord()).ToArray();
        var reader = new FakeReader(records);
        int opens = 0;
        var inventory = ReadExhaustEvents(At, _ => { opens++; return reader; }, () => TimeSpan.Zero);
        Assert.Equal(1, opens);
        Assert.Equal(Math.Min(available, 500), inventory.Events);
        Assert.Equal(Math.Min(available, 500), inventory.LowVirtualMemoryWarnings);
        Assert.Equal(available > 500, inventory.HasMore);
        Assert.Equal(At, inventory.CutoffUtc);
        Assert.Equal(available < 501 ? available + 1 : 501, reader.ReadCalls);
        Assert.Equal(1, reader.DisposeCalls);
        for (int index = 0; index < records.Length; index++)
        {
            bool acquired = index < Math.Min(available, 501);
            Assert.Equal(acquired ? 1 : 0, records[index].DisposeCalls);
            Assert.Equal(acquired ? new[] { "Provider", "Id", "Time" } : Array.Empty<string>(), records[index].Reads);
        }
    }

    [Fact]
    public void LookaheadIsValidatedAndDisposedButDoesNotContributeKnownWarningCount()
    {
        var records = Enumerable.Range(0, 500).Select(_ => new FakeRecord { EventId = 42 })
            .Append(new FakeRecord { EventId = 2004 }).ToArray();
        var reader = new FakeReader(records);
        var inventory = ReadExhaustEvents(At, _ => reader, () => TimeSpan.Zero);
        Assert.Equal(500, inventory.Events);
        Assert.Equal(0, inventory.LowVirtualMemoryWarnings);
        Assert.True(inventory.HasMore);
        Assert.Equal(new[] { "Provider", "Id", "Time" }, records[500].Reads);
        Assert.Equal(1, records[500].DisposeCalls);
        Assert.Equal(1, reader.DisposeCalls);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2004)]
    [InlineData(65535)]
    public void AllNativeEventIdsRemainInventoryAndOnlyKnown2004IsTheWarningDiagnostic(int id)
    {
        var record = new FakeRecord { EventId = id };
        var reader = new FakeReader([record]);
        var inventory = ReadExhaustEvents(At, _ => reader, () => TimeSpan.Zero);
        Assert.Equal(1, inventory.Events);
        Assert.Equal(id == 2004 ? 1 : 0, inventory.LowVirtualMemoryWarnings);
        Assert.False(inventory.HasMore);
        Assert.Equal(1, record.DisposeCalls);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(65536)]
    [InlineData(int.MinValue)]
    [InlineData(int.MaxValue)]
    public void InvalidManagedIdsOutsideNativeUInt16AreReadFailures(int id)
    {
        var record = new FakeRecord { EventId = id };
        var reader = new FakeReader([record]);
        var failure = Assert.Throws<ExhaustReadException>(() => ReadExhaustEvents(At, _ => reader, () => TimeSpan.Zero));
        Assert.IsType<InvalidDataException>(failure.Primary!.Error);
        Assert.Equal("IdAfter", failure.Primary.Stage);
        Assert.Equal(new[] { "Provider", "Id" }, record.Reads);
        Assert.Equal(1, record.DisposeCalls);
        Assert.Equal(1, reader.DisposeCalls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Other-Provider")]
    [InlineData("microsoft-windows-resource-exhaustion-detector")]
    public void MissingOrDifferentProviderNeverBecomesAResourceExhaustionCount(string? provider)
    {
        var record = new FakeRecord { Provider = provider };
        var reader = new FakeReader([record]);
        var fact = ReadExhaustFact(At, _ => reader, () => TimeSpan.Zero);
        AssertFailureFact(fact, FactAvailability.ReadError);
        Assert.Equal(new[] { "Provider" }, record.Reads);
        Assert.Equal(1, record.DisposeCalls);
        Assert.Equal(1, reader.DisposeCalls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOrFutureTimeIsFailureAndReturnedRecordIsStillOwned(bool future)
    {
        var record = new FakeRecord { Created = future ? At.AddTicks(1) : null };
        var reader = new FakeReader([record]);
        var fact = ReadExhaustFact(At, _ => reader, () => TimeSpan.Zero);
        AssertFailureFact(fact, FactAvailability.ReadError);
        Assert.Equal(new[] { "Provider", "Id", "Time" }, record.Reads);
        Assert.Equal(1, record.DisposeCalls);
        Assert.Equal(1, reader.DisposeCalls);
    }

    [Fact]
    public void CutoffUsesUtcAndAcceptsEquivalentTimestampOffsetsWithoutInventingChronologicalOrder()
    {
        var cutoff = At.ToOffset(TimeSpan.FromHours(14));
        var records = new[]
        {
            new FakeRecord { Created = At.AddDays(-10).ToOffset(TimeSpan.FromHours(-10)) },
            new FakeRecord { Created = At.ToOffset(TimeSpan.FromHours(3)) },
            new FakeRecord { Created = DateTimeOffset.MinValue },
        };
        var reader = new FakeReader(records);
        string? query = null;
        var inventory = ReadExhaustEvents(cutoff, q => { query = q; return reader; }, () => TimeSpan.Zero);
        Assert.Equal(3, inventory.Events);
        Assert.Equal(At, inventory.CutoffUtc);
        Assert.Contains("2026-12-01T19:00:00.0000000Z", query);
        Assert.DoesNotContain("EventID=", query);
        Assert.Contains(ExhaustEventProvider, query);
        Assert.All(records, record => Assert.Equal(1, record.DisposeCalls));
    }

    [Fact]
    public void QueryAndScopeDatesAreInvariantUnderAnUnrelatedCurrentCulture()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ar-SA");
            string query = ExhaustEventQuery(At.ToOffset(TimeSpan.FromHours(8)));
            var fact = ReadExhaustFact(At, _ => new FakeReader(), () => TimeSpan.Zero);
            Assert.Contains("2026-12-01T19:00:00.0000000Z", query);
            Assert.Contains("2026-12-01 19:00:00.0000000 UTC", fact.Value);
            AssertUnknownInventory(fact, 0, 0);
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Theory]
    [InlineData("Provider")]
    [InlineData("Id")]
    [InlineData("Time")]
    public void MalformedLookaheadDoesNotMasqueradeAsSuccessfulTruncation(string invalid)
    {
        var records = Enumerable.Range(0, 501).Select(_ => new FakeRecord()).ToArray();
        if (invalid == "Provider") records[500].Provider = null;
        if (invalid == "Id") records[500].EventId = -1;
        if (invalid == "Time") records[500].Created = At.AddTicks(1);
        var reader = new FakeReader(records);
        var fact = ReadExhaustFact(At, _ => reader, () => TimeSpan.Zero);
        AssertFailureFact(fact, FactAvailability.ReadError);
        Assert.Equal(501, reader.ReadCalls);
        Assert.All(records, record => Assert.Equal(1, record.DisposeCalls));
        Assert.Equal(1, reader.DisposeCalls);
    }

    [Theory]
    [InlineData("Read")]
    [InlineData("Provider")]
    [InlineData("Id")]
    [InlineData("Time")]
    public void FailureAfterAnEarlierValidRecordDiscardsThePartialSummaryAndOwnsOnlyAcquiredRecords(string stage)
    {
        var first = new FakeRecord();
        var second = new FakeRecord { FailAt = stage, Error = new IOException(PrivateMarker) };
        var reader = new FakeReader([first, second]);
        if (stage == "Read") { reader.ReadError = second.Error; reader.ThrowAtRead = 2; }
        var fact = ReadExhaustFact(At, _ => reader, () => TimeSpan.Zero);
        AssertFailureFact(fact, FactAvailability.ReadError);
        Assert.Equal(2, reader.ReadCalls);
        Assert.Equal(1, first.DisposeCalls);
        Assert.Equal(stage == "Read" ? 0 : 1, second.DisposeCalls);
        Assert.Equal(1, reader.DisposeCalls);
        Assert.Contains("IOException", fact.UnavailableReason);
    }

    [Fact]
    public void ReadTimeoutIsNotEofAndDoesNotRetryTheReaderOrFallBackToASecondQuery()
    {
        var reader = new FakeReader { ReadError = new SyntheticEventLogException(1460) };
        int opens = 0;
        var fact = ReadExhaustFact(At, _ => { opens++; return reader; }, () => TimeSpan.Zero);
        AssertFailureFact(fact, FactAvailability.ReadError);
        Assert.Equal(1, opens);
        Assert.Equal(1, reader.ReadCalls);
        Assert.Equal(1, reader.DisposeCalls);
        Assert.Contains("Read/SyntheticEventLogException", fact.UnavailableReason);
        Assert.DoesNotContain("查詢已到尾端", fact.Value + fact.UnavailableReason);
    }

    [Fact]
    public void FailureOn501stReadDoesNotPublishTheFirst500AsACompleteResult()
    {
        var records = Enumerable.Range(0, 500).Select(_ => new FakeRecord()).ToArray();
        var reader = new FakeReader(records) { ReadError = new IOException(PrivateMarker), ThrowAtRead = 501 };
        var fact = ReadExhaustFact(At, _ => reader, () => TimeSpan.Zero);
        AssertFailureFact(fact, FactAvailability.ReadError);
        Assert.Equal(501, reader.ReadCalls);
        Assert.All(records, record => Assert.Equal(1, record.DisposeCalls));
        Assert.Equal(1, reader.DisposeCalls);
    }

    [Fact]
    public void MissingReaderAndFactoryFailureDoNotPretendThatTheQueryWasEmpty()
    {
        int opens = 0;
        var missing = ReadExhaustFact(At, _ => { opens++; return null!; }, () => TimeSpan.Zero);
        AssertFailureFact(missing, FactAvailability.ReadError);
        Assert.Equal(1, opens);
        var failed = ReadExhaustFact(At, _ => throw new IOException(PrivateMarker), () => TimeSpan.Zero);
        AssertFailureFact(failed, FactAvailability.ReadError);
        Assert.Contains("Open/IOException", failed.UnavailableReason);
    }

    [Theory]
    [InlineData("QueryBefore", 1)]
    [InlineData("QueryAfter", 2)]
    [InlineData("OpenBefore", 3)]
    [InlineData("OpenAfter", 4)]
    [InlineData("ReadBefore", 5)]
    [InlineData("ReadAfter", 6)]
    [InlineData("Eof", 7)]
    public void ExpiryAtEachEmptyQueryBoundaryIsFailureAndNeverSkipsAcquiredReaderCleanup(string boundary, int observation)
    {
        var clock = new FakeClock();
        clock.BeforeObserve = call => { if (call == observation) clock.Now = ExhaustReadBudget; };
        var reader = new FakeReader();
        int opens = 0;
        var failure = Assert.Throws<ExhaustReadException>(() => ReadExhaustEvents(At, _ => { opens++; return reader; }, clock.Read));
        Assert.Equal(boundary, failure.Primary!.Stage);
        Assert.IsType<ExhaustBudgetExceededException>(failure.Primary.Error);
        Assert.Equal(observation < 4 ? 0 : 1, opens);
        Assert.Equal(observation < 6 ? 0 : 1, reader.ReadCalls);
        Assert.Equal(observation < 4 ? 0 : 1, reader.DisposeCalls);
    }

    [Theory]
    [InlineData("ProviderBefore", 7, 0)]
    [InlineData("ProviderAfter", 8, 1)]
    [InlineData("IdBefore", 9, 1)]
    [InlineData("IdAfter", 10, 2)]
    [InlineData("TimeBefore", 11, 2)]
    [InlineData("TimeAfter", 12, 3)]
    [InlineData("CountAfter", 13, 3)]
    [InlineData("RecordDisposeBefore", 14, 3)]
    [InlineData("RecordDisposeAfter", 15, 3)]
    [InlineData("ReadBefore", 16, 3)]
    [InlineData("ReadAfter", 17, 3)]
    [InlineData("Eof", 18, 3)]
    [InlineData("ReaderDisposeBefore", 19, 3)]
    [InlineData("ReaderDisposeAfter", 20, 3)]
    [InlineData("CompletionAfter", 21, 3)]
    public void ExpiryAcrossMetadataCountingEofAndBothCleanupBoundariesNeverPublishesPartialSuccess(string boundary, int observation, int metadataReads)
    {
        // The observation positions pin the ordered budget contract of one record followed by EOF.
        var clock = new FakeClock();
        clock.BeforeObserve = call => { if (call == observation) clock.Now = ExhaustReadBudget; };
        var record = new FakeRecord();
        var reader = new FakeReader([record]);
        var failure = Assert.Throws<ExhaustReadException>(() => ReadExhaustEvents(At, _ => reader, clock.Read));
        if (boundary.Contains("Dispose", StringComparison.Ordinal) || boundary == "CompletionAfter")
        {
            Assert.Null(failure.Primary);
            Assert.Equal(boundary, failure.SupervisionFailures[0].Stage);
        }
        else
        {
            Assert.Equal(boundary, failure.Primary!.Stage);
            Assert.IsType<ExhaustBudgetExceededException>(failure.Primary.Error);
        }
        Assert.Equal(metadataReads, record.Reads.Count);
        Assert.Equal(1, record.DisposeCalls);
        Assert.Equal(1, reader.DisposeCalls);
        Assert.Equal(observation < 17 ? 1 : 2, reader.ReadCalls);
    }

    [Theory]
    [InlineData("Open")]
    [InlineData("Read")]
    [InlineData("Provider")]
    [InlineData("Id")]
    [InlineData("Time")]
    [InlineData("RecordDispose")]
    [InlineData("ReaderDispose")]
    public void TimeSpentInsideAnOperationCountsAgainstTheSameBudgetAndCleanupStillRuns(string boundary)
    {
        var clock = new FakeClock();
        var record = new FakeRecord();
        var reader = new FakeReader([record]);
        if (boundary == "Read") reader.BeforeRead = _ => clock.Now = ExhaustReadBudget;
        if (boundary is "Provider" or "Id" or "Time") record.OnGet = name => { if (name == boundary) clock.Now = ExhaustReadBudget; };
        if (boundary == "RecordDispose") record.OnDispose = () => clock.Now = ExhaustReadBudget;
        if (boundary == "ReaderDispose") reader.OnDispose = () => clock.Now = ExhaustReadBudget;
        var fact = ReadExhaustFact(At, _ => { if (boundary == "Open") clock.Now = ExhaustReadBudget; return reader; }, clock.Read);
        AssertFailureFact(fact, FactAvailability.ReadError);
        Assert.Equal(1, reader.DisposeCalls);
        Assert.Equal(boundary == "Open" ? 0 : 1, record.DisposeCalls);
    }

    [Fact]
    public void LookaheadReturnedAfterDeadlineIsDisposedEvenBeforeAnyMetadataIsTrusted()
    {
        var clock = new FakeClock();
        var records = Enumerable.Range(0, 501).Select(_ => new FakeRecord()).ToArray();
        var reader = new FakeReader(records) { BeforeRead = call => { if (call == 501) clock.Now = ExhaustReadBudget; } };
        var fact = ReadExhaustFact(At, _ => reader, clock.Read);
        AssertFailureFact(fact, FactAvailability.ReadError);
        Assert.Equal(501, reader.ReadCalls);
        Assert.Empty(records[500].Reads);
        Assert.All(records, record => Assert.Equal(1, record.DisposeCalls));
        Assert.Equal(1, reader.DisposeCalls);
    }

    [Theory]
    [InlineData(-1L)]
    [InlineData(20000000L)]
    [InlineData(20000001L)]
    [InlineData(long.MinValue)]
    [InlineData(long.MaxValue)]
    public void InvalidOrAlreadyExpiredInitialElapsedNeverOpensTheReader(long ticks)
    {
        int opens = 0;
        var fact = ReadExhaustFact(At, _ => { opens++; return new FakeReader(); }, () => TimeSpan.FromTicks(ticks));
        AssertFailureFact(fact, FactAvailability.ReadError);
        Assert.Equal(0, opens);
        Assert.Contains(ticks < 0 ? nameof(ExhaustClockPolicyException) : nameof(ExhaustBudgetExceededException), fact.UnavailableReason);
    }

    [Theory]
    [InlineData("Open")]
    [InlineData("Read")]
    [InlineData("Provider")]
    [InlineData("Id")]
    [InlineData("Time")]
    [InlineData("RecordDispose")]
    [InlineData("ReaderDispose")]
    public void RegressingElapsedIsReadErrorAtEveryOwnedOperationBoundary(string boundary)
    {
        var clock = new FakeClock { Now = TimeSpan.FromMilliseconds(1) };
        var record = new FakeRecord();
        var reader = new FakeReader([record]);
        if (boundary == "Read") reader.BeforeRead = _ => clock.Now = TimeSpan.Zero;
        if (boundary is "Provider" or "Id" or "Time") record.OnGet = name => { if (name == boundary) clock.Now = TimeSpan.Zero; };
        if (boundary == "RecordDispose") record.OnDispose = () => clock.Now = TimeSpan.Zero;
        if (boundary == "ReaderDispose") reader.OnDispose = () => clock.Now = TimeSpan.Zero;
        var fact = ReadExhaustFact(At, _ => { if (boundary == "Open") clock.Now = TimeSpan.Zero; return reader; }, clock.Read);
        AssertFailureFact(fact, FactAvailability.ReadError);
        Assert.Contains(nameof(ExhaustClockPolicyException), fact.UnavailableReason);
        Assert.Equal(1, reader.DisposeCalls);
        Assert.Equal(boundary == "Open" ? 0 : 1, record.DisposeCalls);
    }

    [Theory]
    [InlineData(0L, 2500000L)]
    [InlineData(18750000L, 1250000L)]
    [InlineData(19999999L, 1L)]
    public void EachReadReceivesTheRemainingBudgetClampedTo250msWithoutRoundingUp(long elapsedTicks, long timeoutTicks)
    {
        var reader = new FakeReader([new FakeRecord()]);
        var fact = ReadExhaustFact(At, _ => reader, () => TimeSpan.FromTicks(elapsedTicks));
        AssertUnknownInventory(fact, 1, 1);
        Assert.Equal(2, reader.Timeouts.Count);
        Assert.All(reader.Timeouts, timeout => Assert.Equal(TimeSpan.FromTicks(timeoutTicks), timeout));
        // The actual .NET wrapper truncates TotalMilliseconds to int; this only asserts the supplied TimeSpan contract.
    }

    [Fact]
    public void BudgetIsNotResetAfterARecordAndLaterReadSeesTheReducedRemainingTime()
    {
        var clock = new FakeClock { Now = TimeSpan.FromMilliseconds(1600) };
        var record = new FakeRecord { OnDispose = () => clock.Now = TimeSpan.FromMilliseconds(1900) };
        var reader = new FakeReader([record]) { BeforeRead = call => { if (call == 1) clock.Now = TimeSpan.FromMilliseconds(1800); } };
        var fact = ReadExhaustFact(At, _ => reader, clock.Read);
        AssertUnknownInventory(fact, 1, 1);
        Assert.Equal(new[] { TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(100) }, reader.Timeouts);
        Assert.Equal(1, record.DisposeCalls);
        Assert.Equal(1, reader.DisposeCalls);
    }

    [Fact]
    public void ElapsedProviderFailureIsReadErrorEvenIfTheClockThrowsADenialType()
    {
        var clockError = new UnauthorizedAccessException(PrivateMarker);
        int opens = 0;
        var failure = Assert.Throws<ExhaustReadException>(() => ReadExhaustEvents(At,
            _ => { opens++; return new FakeReader(); }, () => throw clockError));
        var policy = Assert.IsType<ExhaustClockPolicyException>(failure.Primary!.Error);
        Assert.Same(clockError, policy.ClockError);
        Assert.Equal(0, opens);
        var fact = ReadExhaustFact(At, _ => new FakeReader(), () => throw clockError);
        AssertFailureFact(fact, FactAvailability.ReadError);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PrimaryAndEveryCleanupErrorAreRetainedWithoutOverwritingTheirObjects(bool denial)
    {
        Exception primary = denial ? new UnauthorizedAccessException(PrivateMarker) : new IOException(PrivateMarker);
        var recordCleanup = new SecurityException(PrivateMarker);
        var readerCleanup = new Win32Exception(5, PrivateMarker);
        var record = new FakeRecord { FailAt = "Provider", Error = primary, DisposeError = recordCleanup };
        var reader = new FakeReader([record]) { DisposeError = readerCleanup };
        var failure = Assert.Throws<ExhaustReadException>(() => ReadExhaustEvents(At, _ => reader, () => TimeSpan.Zero));
        Assert.Same(primary, failure.Primary!.Error);
        Assert.Equal("Provider", failure.Primary.Stage);
        Assert.Collection(failure.CleanupFailures,
            item => { Assert.Equal("RecordDispose", item.Stage); Assert.Same(recordCleanup, item.Error); },
            item => { Assert.Equal("ReaderDispose", item.Stage); Assert.Same(readerCleanup, item.Error); });
        Assert.Empty(failure.SupervisionFailures);
        Assert.Equal(1, record.DisposeCalls);
        Assert.Equal(1, reader.DisposeCalls);
        Assert.Null(failure.InnerException); // Ordinary exception objects are not flattened into a synthetic exception chain.
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FactKeepsPrimaryClassificationAndAllCleanupDiagnosticsWithNoPrivatePayload(bool denial)
    {
        Exception primary = denial ? new UnauthorizedAccessException(PrivateMarker) : new IOException(PrivateMarker);
        var record = new FakeRecord { FailAt = "Time", Error = primary, DisposeError = new SecurityException(PrivateMarker) };
        var reader = new FakeReader([record]) { DisposeError = new Win32Exception(5, PrivateMarker) };
        var fact = ReadExhaustFact(At, _ => reader, () => TimeSpan.Zero);
        AssertFailureFact(fact, denial ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError);
        Assert.Contains(primary.GetType().Name, fact.UnavailableReason);
        Assert.Contains("RecordDispose/SecurityException", fact.UnavailableReason);
        Assert.Contains("ReaderDispose/Win32Exception", fact.UnavailableReason);
        Assert.Equal(1, record.DisposeCalls);
        Assert.Equal(1, reader.DisposeCalls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CleanupOnlyDenialIsReadErrorAndDoesNotInventAReadPrivilegeFailure(bool recordCleanup)
    {
        var record = new FakeRecord();
        var reader = new FakeReader([record]);
        if (recordCleanup) record.DisposeError = new UnauthorizedAccessException(PrivateMarker);
        else reader.DisposeError = new UnauthorizedAccessException(PrivateMarker);
        var fact = ReadExhaustFact(At, _ => reader, () => TimeSpan.Zero);
        AssertFailureFact(fact, FactAvailability.ReadError);
        Assert.Contains(recordCleanup ? "RecordDispose/UnauthorizedAccessException" : "ReaderDispose/UnauthorizedAccessException", fact.UnavailableReason);
        Assert.Equal(recordCleanup ? 1 : 2, reader.ReadCalls);
        Assert.Equal(1, record.DisposeCalls);
        Assert.Equal(1, reader.DisposeCalls);
    }

    [Fact]
    public void BadClockOverridesPrimaryDenialButPreservesDenialAndCleanupDiagnostics()
    {
        var clock = new FakeClock { Now = TimeSpan.FromMilliseconds(1) };
        var reader = new FakeReader
        {
            BeforeRead = _ => clock.Now = TimeSpan.Zero,
            ReadError = new UnauthorizedAccessException(PrivateMarker),
            DisposeError = new IOException(PrivateMarker),
        };
        var fact = ReadExhaustFact(At, _ => reader, clock.Read);
        AssertFailureFact(fact, FactAvailability.ReadError);
        Assert.Contains("主失敗 Read/UnauthorizedAccessException", fact.UnavailableReason);
        Assert.Contains("ReaderDispose/IOException", fact.UnavailableReason);
        Assert.Contains(nameof(ExhaustClockPolicyException), fact.UnavailableReason);
        Assert.Equal(1, reader.ReadCalls);
        Assert.Equal(1, reader.DisposeCalls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClockOverrideStillKeepsPrimaryDenialAndBothRecordAndReaderCleanupFailures(bool negative)
    {
        var clock = new FakeClock { Now = TimeSpan.FromMilliseconds(1) };
        var record = new FakeRecord
        {
            FailAt = "Time",
            Error = new UnauthorizedAccessException(PrivateMarker),
            OnGet = name => { if (name == "Time") clock.Now = negative ? TimeSpan.FromTicks(-1) : TimeSpan.Zero; },
            DisposeError = new IOException(PrivateMarker),
        };
        var reader = new FakeReader([record]) { DisposeError = new SecurityException(PrivateMarker) };
        var fact = ReadExhaustFact(At, _ => reader, clock.Read);
        AssertFailureFact(fact, FactAvailability.ReadError);
        Assert.Contains("主失敗 Time/UnauthorizedAccessException", fact.UnavailableReason);
        Assert.Contains("RecordDispose/IOException", fact.UnavailableReason);
        Assert.Contains("ReaderDispose/SecurityException", fact.UnavailableReason);
        Assert.Contains(nameof(ExhaustClockPolicyException), fact.UnavailableReason);
        Assert.Equal(1, record.DisposeCalls);
        Assert.Equal(1, reader.DisposeCalls);
    }

    [Fact]
    public void CompletionCheckObservesRegressingClockEvenWhenOpenThrowsBeforeReturningAReader()
    {
        var clock = new FakeClock { Now = TimeSpan.FromMilliseconds(1) };
        int opens = 0;
        var fact = ReadExhaustFact(At, _ =>
        {
            opens++;
            clock.Now = TimeSpan.Zero;
            throw new UnauthorizedAccessException(PrivateMarker);
        }, clock.Read);
        AssertFailureFact(fact, FactAvailability.ReadError);
        Assert.Equal(1, opens);
        Assert.Contains("主失敗 Open/UnauthorizedAccessException", fact.UnavailableReason);
        Assert.Contains("CompletionAfter/ExhaustClockPolicyException", fact.UnavailableReason);
    }

    [Fact]
    public void LookaheadRecordAndReaderCleanupFailuresCannotBecomeSuccessfulHasMore()
    {
        var records = Enumerable.Range(0, 501).Select(_ => new FakeRecord()).ToArray();
        records[500].DisposeError = new IOException(PrivateMarker);
        var reader = new FakeReader(records) { DisposeError = new SecurityException(PrivateMarker) };
        var fact = ReadExhaustFact(At, _ => reader, () => TimeSpan.Zero);
        AssertFailureFact(fact, FactAvailability.ReadError);
        Assert.Contains("RecordDispose/IOException", fact.UnavailableReason);
        Assert.Contains("ReaderDispose/SecurityException", fact.UnavailableReason);
        Assert.Equal(501, reader.ReadCalls);
        Assert.All(records, record => Assert.Equal(1, record.DisposeCalls));
        Assert.Equal(1, reader.DisposeCalls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OrdinaryWrapperContainingDenialIsNotUnwrappedByTheReader(bool aggregate)
    {
        Exception error = aggregate
            ? new AggregateException(PrivateMarker, new UnauthorizedAccessException(PrivateMarker))
            : new InvalidOperationException(PrivateMarker, new UnauthorizedAccessException(PrivateMarker));
        var reader = new FakeReader { ReadError = error };
        var fact = ReadExhaustFact(At, _ => reader, () => TimeSpan.Zero);
        AssertFailureFact(fact, FactAvailability.ReadError);
        Assert.Contains(error.GetType().Name, fact.UnavailableReason);
        Assert.Equal(1, reader.ReadCalls);
        Assert.Equal(1, reader.DisposeCalls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SuccessfulInventoryRemainsUnknownWithTrueTextualZeroOrCountsAndExplicitRetainedScope(bool truncated)
    {
        var records = Enumerable.Range(0, truncated ? 501 : 0).Select(_ => new FakeRecord()).ToArray();
        var fact = ReadExhaustFact(At, _ => new FakeReader(records), () => TimeSpan.Zero);
        AssertUnknownInventory(fact, truncated ? 500 : 0, truncated ? 500 : 0);
        Assert.Equal(fact.Value, fact.UnavailableReason);
        Assert.Contains(truncated ? "已截斷" : "查詢已到尾端", fact.Value);
        Assert.Contains("目前保留", fact.Value);
        Assert.Contains("按記錄逆序最多 500", fact.Value);
        Assert.Contains("不是原子快照", fact.Value);
        Assert.Contains("已清除／覆寫", fact.Value);
        Assert.Contains("不是獨立事故數", fact.Value);
        Assert.DoesNotContain("更早", fact.Value);
        Assert.DoesNotContain("控制代碼 0", fact.Value);
    }

    [Fact]
    public void UnknownInventorySurvivesSnapshotAndMeasuredPublicationWithCountsVisibleInUiReason()
    {
        var reader = new FakeReader([new FakeRecord(), new FakeRecord { EventId = 42 }]);
        var fact = ReadExhaustFact(At, _ => reader, () => TimeSpan.Zero);
        AssertUnknownInventory(fact, 2, 1);
        var snapshot = HardwareSnapshotService.Create("synthetic-exhaust-inventory", new[] { fact }, includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        using var document = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        var snapshotRow = Assert.Single(document.RootElement.GetProperty("facts").EnumerateArray());
        Assert.Equal(nameof(FactAvailability.Unknown), snapshotRow.GetProperty("availability").GetString());
        Assert.Equal(fact.Value, snapshotRow.GetProperty("value").GetString());
        Assert.Equal(fact.UnavailableReason, snapshotRow.GetProperty("unavailableReason").GetString());
        Assert.Equal(JsonValueKind.Null, snapshotRow.GetProperty("numericValue").ValueKind);
        Assert.Equal(nameof(FactTrustLevel.Reported), snapshotRow.GetProperty("trust").GetString());
        var lab = new EvidenceLabService();
        var property = typeof(EvidenceLabService).GetProperty(nameof(EvidenceLabService.RecoveryInventoryFacts))!;
        EvidenceCollection.Measure(lab, "LoadRecoveryInventory", () => property.SetValue(lab, new[] { fact }), budgetOverride: 0);
        var published = Assert.Single(lab.AllFacts, item => item.Key == ExhaustKey);
        Assert.Equal(fact, published);
        var row = Assert.Single(lab.FirmwareSecurityRows, item => item.Name == fact.Name && item.Category == fact.Category);
        Assert.Equal(FactAvailability.Unknown, row.Availability);
        Assert.Contains("provider 事件 2 筆", row.ValueText);
        Assert.Contains("警告 1 筆", row.ValueText);
        Assert.Contains("分類未建立", row.ValueText);
    }

    [Fact]
    public void OfflineCliKeepsUnknownReportedInventoryAndReturnsPartialRatherThanKnownZeroSuccess()
    {
        var fact = ReadExhaustFact(At, _ => new FakeReader(), () => TimeSpan.Zero);
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int calls = 0;
        int exit = CliService.Run(["--json", "evidence", "--only", ExhaustKey],
            () => { calls++; return new[] { fact }; }, stdout, stderr);
        Assert.Equal(CliService.ExitPartial, exit);
        Assert.Equal(1, calls);
        Assert.Equal("", stderr.ToString());
        using var document = JsonDocument.Parse(stdout.ToString());
        Assert.False(document.RootElement.GetProperty("allPresent").GetBoolean());
        var row = Assert.Single(document.RootElement.GetProperty("facts").EnumerateArray());
        Assert.Equal(nameof(FactAvailability.Unknown), row.GetProperty("availability").GetString());
        Assert.Equal(nameof(FactTrustLevel.Reported), row.GetProperty("trust").GetString());
        Assert.Equal(fact.Value, row.GetProperty("value").GetString());
        Assert.Equal(fact.UnavailableReason, row.GetProperty("unavailableReason").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
    }

    private static void AssertUnknownInventory(HardwareFact fact, int events, int warnings)
    {
        Assert.Equal(FactAvailability.Unknown, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Equal(ExhaustKey, fact.Key);
        Assert.Equal("筆", fact.Unit);
        Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.Contains($"provider 事件 {events} 筆", fact.Value);
        Assert.Contains($"低虛擬記憶體警告 {warnings} 筆", fact.Value);
        Assert.Contains("控制代碼事件分類未建立", fact.Value);
        Assert.False(string.IsNullOrWhiteSpace(fact.Source));
        Assert.InRange(fact.UnavailableReason!.Length, 1, 512);
        Assert.DoesNotContain(PrivateMarker, fact.Value + fact.Source + fact.UnavailableReason);
    }

    private static void AssertFailureFact(HardwareFact fact, FactAvailability state)
    {
        Assert.Equal(state, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Equal("", fact.Value);
        Assert.Equal("筆", fact.Unit);
        Assert.Equal(ExhaustKey, fact.Key);
        Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.InRange(fact.UnavailableReason!.Length, 1, 512);
        Assert.DoesNotContain(PrivateMarker, fact.Value + fact.Source + fact.UnavailableReason);
    }

    private sealed class FakeClock
    {
        public TimeSpan Now { get; set; }
        public int Calls { get; private set; }
        public Action<int>? BeforeObserve { get; set; }
        public TimeSpan Read() { BeforeObserve?.Invoke(++Calls); return Now; }
    }

    private sealed class FakeReader(IEnumerable<FakeRecord>? records = null) : IExhaustEventReader
    {
        private readonly List<FakeRecord> _records = records?.ToList() ?? [];
        private int _next;
        public int ReadCalls { get; private set; }
        public int DisposeCalls { get; private set; }
        public List<TimeSpan> Timeouts { get; } = [];
        public Action<int>? BeforeRead { get; set; }
        public Action? OnDispose { get; set; }
        public Exception? ReadError { get; set; }
        public int ThrowAtRead { get; set; } = 1;
        public Exception? DisposeError { get; set; }
        public IExhaustEventRecord? ReadEvent(TimeSpan timeout)
        {
            ReadCalls++;
            Timeouts.Add(timeout);
            BeforeRead?.Invoke(ReadCalls);
            if (ReadError is not null && ReadCalls == ThrowAtRead) throw ReadError;
            return _next < _records.Count ? _records[_next++] : null;
        }
        public void Dispose()
        {
            DisposeCalls++;
            OnDispose?.Invoke();
            if (DisposeError is not null) throw DisposeError;
        }
    }

    private sealed class FakeRecord : IExhaustEventRecord
    {
        public string? Provider { get; set; } = ExhaustEventProvider;
        public int EventId { get; set; } = 2004;
        public DateTimeOffset? Created { get; set; } = At;
        public List<string> Reads { get; } = [];
        public string? FailAt { get; set; }
        public Exception? Error { get; set; }
        public Exception? DisposeError { get; set; }
        public Action<string>? OnGet { get; set; }
        public Action? OnDispose { get; set; }
        public int DisposeCalls { get; private set; }
        public string? ProviderName => Get("Provider", Provider);
        public int Id => Get("Id", EventId);
        public DateTimeOffset? TimeCreated => Get("Time", Created);
        private T Get<T>(string name, T value)
        {
            Reads.Add(name);
            OnGet?.Invoke(name);
            if (FailAt == name) throw Error ?? new IOException(PrivateMarker);
            return value;
        }
        public void Dispose()
        {
            DisposeCalls++;
            OnDispose?.Invoke();
            if (DisposeError is not null) throw DisposeError;
        }
    }

    private sealed class SyntheticEventLogException(int code) : EventLogException(code);
}

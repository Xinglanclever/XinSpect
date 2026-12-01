using System.IO;
using System.Reflection;
using System.Text.Json;
using Xunit;
using static XinSpect.RecoveryDisplayFactsService;

namespace XinSpect.Tests;

// New internal seam tests, requiring the R407 candidate. Not literal-original negative controls.
// Managed ownership fakes and synthetic clocks only: no default DirectXFact, Collect, WMI or real loader.
public sealed class RecoveryDirectXInventoryTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);
    private const string PrivateMarker = "private-device-C:/driver/fixture-11111111-2222-3333-4444-555555555555";

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4095)]
    [InlineData(4096)]
    public void CompletedInventoryDoesNotInventAnyCapabilityIncludingEmptyQuery(int count)
    {
        var graph = new Owners(count);
        var fact = DirectXInventoryFact(At, graph.Open, () => TimeSpan.Zero);
        AssertInventory(fact, count);
        Assert.Equal(count, graph.CurrentReads);
        Assert.Equal(count + 1, graph.MoveCalls);
        Assert.Equal(count, graph.Rows.Count);
        Assert.All(graph.Rows, row => Assert.Equal(1, row.DisposeCalls));
        Assert.Equal(1, graph.SourceDisposeCalls);
        Assert.Equal(1, graph.CollectionDisposeCalls);
        Assert.Equal(1, graph.EnumeratorDisposeCalls);
        Assert.Equal(new[] { "enumerator", "collection", "source" }, graph.Disposals.TakeLast(3));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("3")]
    [InlineData("31.0.101.9999")]
    [InlineData("malformed-driver")]
    public void DriverVersionAndIdentityMetadataCannotBecomeFeatureOrWddmEvidence(string? driverTag)
    {
        var graph = new Owners(2) { DriverTag = driverTag };
        var fact = DirectXInventoryFact(At, graph.Open, () => TimeSpan.Zero);
        AssertInventory(fact, 2);
        Assert.All(graph.Rows, row => Assert.Equal(0, row.MetadataReads));
        Assert.DoesNotContain(PrivateMarker, fact.Value + fact.Source + fact.UnavailableReason);
        Assert.DoesNotContain("硬體 feature level 2", fact.Value);
        Assert.DoesNotContain("WDDM 3.0 2", fact.Value);
    }

    [Fact]
    public void QueryAndTypedRowsExposeInventoryOnly()
    {
        Assert.Equal("SELECT Name FROM Win32_VideoController", DirectXInventoryQuery);
        Assert.DoesNotContain("DriverVersion", DirectXInventoryQuery);
        Assert.DoesNotContain("AdapterCompatibility", DirectXInventoryQuery);
        Assert.Empty(typeof(IDirectXInventoryRow).GetProperties());
        Assert.Equal(4096, DirectXRowLimit);
        Assert.Equal(TimeSpan.FromSeconds(5), DirectXTimeBudget);
    }

    [Theory]
    [InlineData("open", false)]
    [InlineData("open", true)]
    [InlineData("get-rows", false)]
    [InlineData("get-rows", true)]
    [InlineData("get-enumerator", false)]
    [InlineData("get-enumerator", true)]
    [InlineData("move", false)]
    [InlineData("move", true)]
    [InlineData("current", false)]
    [InlineData("current", true)]
    public void AcquisitionFailureKeepsClassificationAndDisposesOnlyAcquiredOwners(string stage, bool denied)
    {
        var graph = new Owners(1);
        graph.Errors[stage] = denied ? new UnauthorizedAccessException(PrivateMarker) : new IOException(PrivateMarker);
        var fact = DirectXInventoryFact(At, graph.Open, () => TimeSpan.Zero);
        AssertFailure(fact, denied ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError);
        Assert.Contains(denied ? nameof(UnauthorizedAccessException) : nameof(IOException), fact.UnavailableReason);
        AssertOwnedOnce(graph);
        Assert.Empty(graph.Rows);
    }

    [Theory]
    [InlineData("open")]
    [InlineData("get-rows")]
    [InlineData("get-enumerator")]
    [InlineData("current")]
    public void MissingAcquisitionNeverBecomesSuccessfulEmptyInventory(string stage)
    {
        var graph = new Owners(1);
        graph.NullAt.Add(stage);
        var fact = DirectXInventoryFact(At, graph.Open, () => TimeSpan.Zero);
        AssertFailure(fact, FactAvailability.ReadError);
        Assert.Contains(nameof(InvalidDataException), fact.UnavailableReason);
        AssertOwnedOnce(graph);
    }

    [Theory]
    [InlineData("row-dispose")]
    [InlineData("enumerator-dispose")]
    [InlineData("collection-dispose")]
    [InlineData("source-dispose")]
    public void CleanupOnlyDenialStaysReadErrorAndRemainingCleanupIsAttempted(string stage)
    {
        var graph = new Owners(1);
        graph.Errors[stage] = new UnauthorizedAccessException(PrivateMarker);
        var fact = DirectXInventoryFact(At, graph.Open, () => TimeSpan.Zero);
        AssertFailure(fact, FactAvailability.ReadError);
        Assert.Contains("清理失敗", fact.UnavailableReason);
        Assert.Contains(nameof(UnauthorizedAccessException), fact.UnavailableReason);
        AssertOwnedOnce(graph);
        Assert.Equal(new[] { "row:0", "enumerator", "collection", "source" }, graph.Disposals);
        Assert.Equal(1, graph.Rows[0].DisposeCalls);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void PrimaryFailureClassificationSurvivesCleanupWithoutUnwrappingArbitraryWrappers(int kind)
    {
        var graph = new Owners(1);
        graph.Errors["move"] = kind switch
        {
            0 => new UnauthorizedAccessException(PrivateMarker),
            1 => new IOException(PrivateMarker),
            2 => new InvalidOperationException(PrivateMarker, new UnauthorizedAccessException(PrivateMarker)),
            _ => new AggregateException(PrivateMarker, new UnauthorizedAccessException(PrivateMarker)),
        };
        graph.Errors["enumerator-dispose"] = new UnauthorizedAccessException(PrivateMarker);
        var fact = DirectXInventoryFact(At, graph.Open, () => TimeSpan.Zero);
        AssertFailure(fact, kind == 0 ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError);
        Assert.Contains("清理亦失敗", fact.UnavailableReason);
        Assert.Contains(graph.Errors["move"].GetType().Name, fact.UnavailableReason);
        AssertOwnedOnce(graph);
    }

    [Fact]
    public void PrimaryAndEveryCleanupExceptionRemainAvailableInTypedLifecycleFailure()
    {
        var graph = new Owners(1);
        var primary = new UnauthorizedAccessException(PrivateMarker);
        var enumeratorError = new IOException(PrivateMarker);
        var collectionError = new InvalidOperationException(PrivateMarker);
        var sourceError = new System.Security.SecurityException(PrivateMarker);
        graph.Errors["move"] = primary;
        graph.Errors["enumerator-dispose"] = enumeratorError;
        graph.Errors["collection-dispose"] = collectionError;
        graph.Errors["source-dispose"] = sourceError;
        var error = Assert.Throws<DirectXLifecycleException>(() => ReadDirectXInventory(graph.Open, () => TimeSpan.Zero));
        Assert.Same(primary, error.OperationError);
        var aggregate = Assert.IsType<AggregateException>(error.CleanupError);
        Assert.Equal(new Exception[] { enumeratorError, collectionError, sourceError }, aggregate.InnerExceptions);
        AssertOwnedOnce(graph);
        Assert.Equal(new[] { "enumerator", "collection", "source" }, graph.Disposals);
    }

    [Fact]
    public void RowsAreDisposedBeforeNextRowAndOwnersAreDisposedInReverseAcquisitionOrder()
    {
        var graph = new Owners(2);
        var state = ReadDirectXInventory(graph.Open, () => TimeSpan.Zero);
        Assert.Equal(2, state.VisibleControllers);
        Assert.Equal(new[] { "row:0", "row:1", "enumerator", "collection", "source" }, graph.Disposals);
        Assert.True(graph.Steps.IndexOf("row-dispose") < graph.Steps.LastIndexOf("current"));
        AssertOwnedOnce(graph);
    }

    [Fact]
    public void RowLimitRejects4097thRowBeforeCurrentWithoutReturningTruncatedSuccess()
    {
        var graph = new Owners(4097);
        var fact = DirectXInventoryFact(At, graph.Open, () => TimeSpan.Zero);
        AssertFailure(fact, FactAvailability.ReadError);
        Assert.Contains(nameof(DirectXRowLimitExceededException), fact.UnavailableReason);
        Assert.Equal(4097, graph.MoveCalls);
        Assert.Equal(4096, graph.CurrentReads);
        Assert.Equal(4096, graph.Rows.Count);
        Assert.All(graph.Rows, row => Assert.Equal(1, row.DisposeCalls));
        AssertOwnedOnce(graph);
    }

    [Fact]
    public void ClockFailureIsReadErrorEvenWhenClockThrowsDenialBeforeAcquisition()
    {
        foreach (Exception error in new Exception[] { new UnauthorizedAccessException(PrivateMarker),
            new System.Security.SecurityException(PrivateMarker), new System.ComponentModel.Win32Exception(5, PrivateMarker) })
        {
            var graph = new Owners(0);
            var fact = DirectXInventoryFact(At, graph.Open, () => throw error);
            AssertFailure(fact, FactAvailability.ReadError);
            Assert.False(graph.SourceAcquired);
            Assert.Contains(nameof(InvalidDataException), fact.UnavailableReason);
            AssertOwnedOnce(graph);
        }
    }

    [Theory]
    [InlineData(4999, false)]
    [InlineData(5000, true)]
    [InlineData(5001, true)]
    public void CooperativeBudgetBoundaryIsInclusiveAndUsesSingleClock(int milliseconds, bool expired)
    {
        var graph = new Owners(0);
        var fact = DirectXInventoryFact(At, graph.Open, () => TimeSpan.FromMilliseconds(milliseconds));
        if (expired)
        {
            AssertFailure(fact, FactAvailability.ReadError);
            Assert.False(graph.SourceAcquired);
            Assert.Contains(nameof(DirectXBudgetExceededException), fact.UnavailableReason);
        }
        else AssertInventory(fact, 0);
        AssertOwnedOnce(graph);
    }

    [Theory]
    [InlineData("open")]
    [InlineData("get-rows")]
    [InlineData("get-enumerator")]
    [InlineData("move")]
    [InlineData("current")]
    [InlineData("row-dispose")]
    [InlineData("enumerator-dispose")]
    [InlineData("collection-dispose")]
    [InlineData("source-dispose")]
    public void BudgetAfterEveryAcquisitionAndCleanupStageRejectsPartialSuccess(string stage)
    {
        TimeSpan now = TimeSpan.Zero;
        var graph = new Owners(1) { OnStage = current => { if (current == stage) now = TimeSpan.FromSeconds(5); } };
        var fact = DirectXInventoryFact(At, graph.Open, () => now);
        AssertFailure(fact, FactAvailability.ReadError);
        Assert.Contains(nameof(DirectXBudgetExceededException), fact.UnavailableReason);
        Assert.Contains("協作式", fact.UnavailableReason);
        Assert.Contains("不能中止", fact.UnavailableReason);
        AssertOwnedOnce(graph);
        Assert.All(graph.Rows, row => Assert.Equal(1, row.DisposeCalls));
    }

    [Fact]
    public void BudgetAccumulatesAcrossStagesRatherThanRestartingAtEachOwner()
    {
        TimeSpan now = TimeSpan.Zero;
        var graph = new Owners(1) { OnStage = _ => now += TimeSpan.FromMilliseconds(1100) };
        var fact = DirectXInventoryFact(At, graph.Open, () => now);
        AssertFailure(fact, FactAvailability.ReadError);
        Assert.Contains(nameof(DirectXBudgetExceededException), fact.UnavailableReason);
        Assert.Equal(1, graph.CurrentReads);
        Assert.Equal(1, graph.Rows[0].DisposeCalls);
        AssertOwnedOnce(graph);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InvalidClockCannotBypassBudget(bool decreasing)
    {
        int reads = 0;
        var graph = new Owners(0);
        TimeSpan Elapsed() => decreasing ? TimeSpan.FromMilliseconds(++reads < 3 ? 2 : 1) : TimeSpan.FromTicks(-1);
        var fact = DirectXInventoryFact(At, graph.Open, Elapsed);
        AssertFailure(fact, FactAvailability.ReadError);
        Assert.Contains(nameof(InvalidDataException), fact.UnavailableReason);
        AssertOwnedOnce(graph);
    }

    [Fact]
    public void MissingSourceFactoryIsReadErrorWithoutNativeFallback()
    {
        var fact = DirectXInventoryFact(At, null!, () => TimeSpan.Zero);
        AssertFailure(fact, FactAvailability.ReadError);
        Assert.Contains(nameof(ArgumentNullException), fact.UnavailableReason);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void InjectedInventoryKeepsUnknownThroughPublicationSnapshotAndOfflineCli(int count)
    {
        var graph = new Owners(count);
        var fact = DirectXInventoryFact(At, graph.Open, () => TimeSpan.Zero);
        AssertInventory(fact, count);
        var lab = new EvidenceLabService();
        var property = typeof(EvidenceLabService).GetProperty(nameof(EvidenceLabService.RecoveryDisplayFacts))
            ?? throw new InvalidOperationException("Recovery publication property missing");
        EvidenceCollection.Measure(lab, "LoadRecoveryDisplay", () => property.SetValue(lab, new[] { fact }), budgetOverride: 0);
        Assert.Equal(fact, Assert.Single(lab.AllFacts, f => f.Key == DirectXKey));
        var visible = Assert.Single(lab.FirmwareSecurityRows, row => row.Name == fact.Name && row.Category == fact.Category);
        Assert.Equal(FactAvailability.Unknown, visible.Availability);
        Assert.Contains($"可見控制器 {count}", visible.ValueText);
        Assert.Equal(fact.UnavailableReason, visible.UnavailableReason);
        var snapshot = HardwareSnapshotService.Create("recovery-directx-inventory-candidate", new[] { fact }, includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        using var json = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        var saved = Assert.Single(json.RootElement.GetProperty("facts").EnumerateArray());
        Assert.Equal(nameof(FactAvailability.Unknown), saved.GetProperty("availability").GetString());
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("numericValue").ValueKind);
        Assert.Equal(fact.UnavailableReason, saved.GetProperty("unavailableReason").GetString());
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int exit = CliService.Run(["--json", "evidence", "--only", DirectXKey], () => new[] { fact }, stdout, stderr);
        Assert.Equal(CliService.ExitPartial, exit);
        Assert.Equal("", stderr.ToString());
        using var exported = JsonDocument.Parse(stdout.ToString());
        Assert.False(exported.RootElement.GetProperty("allPresent").GetBoolean());
        var cli = Assert.Single(exported.RootElement.GetProperty("facts").EnumerateArray());
        Assert.Equal(nameof(FactAvailability.Unknown), cli.GetProperty("availability").GetString());
        Assert.Equal(JsonValueKind.Null, cli.GetProperty("numericValue").ValueKind);
        Assert.Equal(fact.Value, cli.GetProperty("value").GetString());
        Assert.Equal(fact.Source, cli.GetProperty("source").GetString());
        Assert.Equal(fact.Unit, cli.GetProperty("unit").GetString());
    }

    [Fact]
    public void AllFourCleanupFailuresAreRetainedAndNoPartialInventoryIsReturned()
    {
        var graph = new Owners(1);
        Exception[] errors = [new IOException(PrivateMarker), new InvalidOperationException(PrivateMarker),
            new UnauthorizedAccessException(PrivateMarker), new System.Security.SecurityException(PrivateMarker)];
        graph.Errors["row-dispose"] = errors[0];
        graph.Errors["enumerator-dispose"] = errors[1];
        graph.Errors["collection-dispose"] = errors[2];
        graph.Errors["source-dispose"] = errors[3];
        var error = Assert.Throws<DirectXLifecycleException>(() => ReadDirectXInventory(graph.Open, () => TimeSpan.Zero));
        Assert.Null(error.OperationError);
        var aggregate = Assert.IsType<AggregateException>(error.CleanupError);
        Assert.Equal(errors, aggregate.InnerExceptions);
        AssertOwnedOnce(graph);
        Assert.Equal(new[] { "row:0", "enumerator", "collection", "source" }, graph.Disposals);
        Assert.Equal(1, graph.CurrentReads);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void BudgetAfterEndOfEnumerationCannotPublishLateEmptyOrCompletedInventory(int count)
    {
        TimeSpan now = TimeSpan.Zero;
        var graph = new Owners(count);
        graph.OnStage = stage =>
        {
            if (stage == "move" && graph.MoveCalls == count + 1) now = TimeSpan.FromSeconds(5);
        };
        var fact = DirectXInventoryFact(At, graph.Open, () => now);
        AssertFailure(fact, FactAvailability.ReadError);
        Assert.Contains(nameof(DirectXBudgetExceededException), fact.UnavailableReason);
        Assert.Equal(count, graph.CurrentReads);
        AssertOwnedOnce(graph);
    }

    private static void AssertInventory(HardwareFact fact, int count)
    {
        Assert.Equal(FactAvailability.Unknown, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Equal(DirectXKey, fact.Key);
        Assert.Equal("張", fact.Unit);
        Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.Contains($"本次 Win32_VideoController 查詢可見控制器 {count}", fact.Value);
        Assert.Contains("空清單不代表全機沒有 GPU", fact.Value);
        Assert.Contains("未量測逐卡 feature level／WDDM", fact.UnavailableReason);
        Assert.Contains("不跑渲染測試", fact.Value);
        Assert.Contains("能力未量測", fact.Source);
        Assert.DoesNotContain(PrivateMarker, fact.Value + fact.Source + fact.UnavailableReason);
    }

    private static void AssertFailure(HardwareFact fact, FactAvailability availability)
    {
        Assert.Equal(availability, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Equal(DirectXKey, fact.Key);
        Assert.Equal("張", fact.Unit);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
        Assert.DoesNotContain(PrivateMarker, fact.Value + fact.Source + fact.UnavailableReason);
    }

    private static void AssertOwnedOnce(Owners graph)
    {
        Assert.Equal(graph.SourceAcquired ? 1 : 0, graph.SourceDisposeCalls);
        Assert.Equal(graph.CollectionAcquired ? 1 : 0, graph.CollectionDisposeCalls);
        Assert.Equal(graph.EnumeratorAcquired ? 1 : 0, graph.EnumeratorDisposeCalls);
        Assert.All(graph.Rows, row => Assert.Equal(1, row.DisposeCalls));
    }

    private sealed class Owners(int count)
    {
        public readonly Dictionary<string, Exception> Errors = [];
        public readonly HashSet<string> NullAt = [];
        public readonly List<string> Steps = [];
        public readonly List<string> Disposals = [];
        public readonly List<Row> Rows = [];
        public Action<string>? OnStage;
        public string? DriverTag;
        public bool SourceAcquired, CollectionAcquired, EnumeratorAcquired;
        public int SourceDisposeCalls, CollectionDisposeCalls, EnumeratorDisposeCalls, CurrentReads, MoveCalls;
        private readonly int _count = count;
        private int _position;
        public void Step(string stage)
        {
            Steps.Add(stage);
            OnStage?.Invoke(stage);
            if (Errors.TryGetValue(stage, out var error)) throw error;
        }
        public IDirectXInventorySource Open()
        {
            Step("open");
            if (NullAt.Contains("open")) return null!;
            SourceAcquired = true;
            return new Source(this);
        }
        private sealed class Source(Owners owner) : IDirectXInventorySource
        {
            public IDirectXInventoryCollection GetRows()
            {
                owner.Step("get-rows");
                if (owner.NullAt.Contains("get-rows")) return null!;
                owner.CollectionAcquired = true;
                return new Collection(owner);
            }
            public void Dispose()
            {
                owner.SourceDisposeCalls++;
                owner.Disposals.Add("source");
                owner.Step("source-dispose");
            }
        }
        private sealed class Collection(Owners owner) : IDirectXInventoryCollection
        {
            public IDirectXInventoryEnumerator GetEnumerator()
            {
                owner.Step("get-enumerator");
                if (owner.NullAt.Contains("get-enumerator")) return null!;
                owner.EnumeratorAcquired = true;
                return new Enumerator(owner);
            }
            public void Dispose()
            {
                owner.CollectionDisposeCalls++;
                owner.Disposals.Add("collection");
                owner.Step("collection-dispose");
            }
        }
        private sealed class Enumerator(Owners owner) : IDirectXInventoryEnumerator
        {
            public bool MoveNext()
            {
                owner.MoveCalls++;
                owner.Step("move");
                return owner._position++ < owner._count;
            }
            public IDirectXInventoryRow Current
            {
                get
                {
                    owner.CurrentReads++;
                    owner.Step("current");
                    if (owner.NullAt.Contains("current")) return null!;
                    var row = new Row(owner, owner.Rows.Count);
                    owner.Rows.Add(row);
                    return row;
                }
            }
            public void Dispose()
            {
                owner.EnumeratorDisposeCalls++;
                owner.Disposals.Add("enumerator");
                owner.Step("enumerator-dispose");
            }
        }
        public sealed class Row(Owners owner, int index) : IDirectXInventoryRow
        {
            public int DisposeCalls, MetadataReads;
            public object? DriverVersion { get { MetadataReads++; throw new InvalidOperationException(owner.DriverTag); } }
            public object? Name { get { MetadataReads++; throw new InvalidOperationException(PrivateMarker); } }
            public void Dispose()
            {
                DisposeCalls++;
                owner.Disposals.Add($"row:{index}");
                owner.Step("row-dispose");
            }
        }
    }
}

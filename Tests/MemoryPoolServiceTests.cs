using System.Runtime.InteropServices;
using Xunit;

namespace XinSpect.Tests;

/// <summary>
/// 核心記憶體池細目的守門：讀取不丟例外、真機回合理數值、標籤格式正確。
/// </summary>
public class MemoryPoolServiceTests
{
    [Fact]
    public void Read不丟例外且回合理快照()
    {
        var snap = MemoryPoolService.Read();
        Assert.NotNull(snap);
        Assert.True(snap!.PagedPoolMB > 0, "Paged Pool 不該是 0——任何在跑的系統都有核心池");
        Assert.True(snap.NonPagedPoolMB > 0, "Nonpaged Pool 不該是 0");
        Assert.Equal(8, snap.StandbyByPriorityMB.Length);
    }

    [Fact]
    public void Standby總計是各優先級加總()
    {
        var snap = MemoryPoolService.Read();
        Assert.NotNull(snap);
        double sum = snap!.StandbyByPriorityMB.Sum();
        Assert.Equal(snap.StandbyTotalMB, sum, 1);
    }

    [Fact]
    public void 標籤格式是P優先級加MB()
    {
        Assert.Equal("P0 128 MB", MemoryPoolService.StandbyLabel(0, 128.0));
        Assert.Equal("P7 2048 MB", MemoryPoolService.StandbyLabel(7, 2048.0));
    }
}

// Every mutating native entry point in this fixture is a fake. No NtSet is executed.
[Collection(HardwareOperationPolicyCollection.Name)]
public sealed class MemoryNativeContractTests
{
    [Fact]
    public void StatusNotifiesOnChangeAndSuppressesAnUnchangedValue()
    {
        var service = new MemoryService(new MemoryNativeReader(new MemoryNativeFake()), new MemoryFakeClock());
        var notifications = new List<string?>();
        service.PropertyChanged += (_, args) => notifications.Add(args.PropertyName);

        service.RunDetailed(MemOp.PurgeStandby);
        Assert.Equal(new[] { nameof(MemoryService.Status) }, notifications);

        service.RunDetailed(MemOp.PurgeStandby);
        Assert.Equal(new[] { nameof(MemoryService.Status) }, notifications);
    }

    [Fact]
    public void NativeLayoutsMatchPointerWidthAndPrefixOffsets()
    {
        Assert.Equal(22 * IntPtr.Size, Marshal.SizeOf<MemoryListInformation>());
        Assert.Equal(IntPtr.Size == 8 ? 104 : 56, Marshal.SizeOf<MemoryPerformanceInformation>());
        Assert.Equal(112, Marshal.OffsetOf<MemoryPoolPerformancePrefix>(nameof(MemoryPoolPerformancePrefix.PagedPoolPages)).ToInt32());
        Assert.Equal(116, Marshal.OffsetOf<MemoryPoolPerformancePrefix>(nameof(MemoryPoolPerformancePrefix.NonPagedPoolPages)).ToInt32());
    }

    [Theory]
    [InlineData(-1)] [InlineData(0)] [InlineData(175)] [InlineData(177)] [InlineData(4096)]
    public void MemoryListRejectsInvalidReturnedLengthsBeforeReading(int length)
    {
        var api = new MemoryNativeFake { ListReturned = length, WriteList = false };
        var r = new MemoryNativeReader(api).ReadLists(4096);
        Assert.Null(r.Value);
        Assert.Equal(FactAvailability.ReadError, r.Availability);
        Assert.Contains("長度", r.Reason);
        Assert.Single(api.Queries);
    }

    [Theory]
    [InlineData(0)] [InlineData(119)] [InlineData(4097)]
    public void PoolPrefixRequiresItsWholeRangeInsideReturnedBuffer(int length)
    {
        var api = new MemoryNativeFake { PoolReturned = length };
        var r = new MemoryNativeReader(api).ReadPool(4096);
        Assert.Null(r.Value);
        Assert.Equal(FactAvailability.ReadError, r.Availability);
        Assert.Contains("長度", r.Reason);
    }

    [Theory]
    [InlineData(120)] [InlineData(512)] [InlineData(4096)]
    public void PoolPrefixAllowsTheFullStructureToHaveAdditionalFields(int length)
    {
        var r = new MemoryNativeReader(new MemoryNativeFake { PoolReturned = length }).ReadPool(4096);
        Assert.NotNull(r.Value);
        Assert.Equal(0.5, r.Value!.PagedGB);
        Assert.Equal(0.25, r.Value.NonPagedGB);
    }

    [Theory]
    [InlineData(0xC0000061u, FactAvailability.InsufficientPrivilege)]
    [InlineData(0xC0000022u, FactAvailability.InsufficientPrivilege)]
    [InlineData(0xC0000003u, FactAvailability.NotSupported)]
    [InlineData(0xC0000001u, FactAvailability.ReadError)]
    public void NativeStatusRemainsUnavailable(uint status, FactAvailability expected)
    {
        var api = new MemoryNativeFake { ListStatus = unchecked((int)status) };
        var stats = new MemoryService(new MemoryNativeReader(api)).ReadStats();
        Assert.True(stats.PhysicalOk);
        Assert.False(stats.MemoryListsOk);
        Assert.True(double.IsNaN(stats.StandbyGB));
        Assert.Equal(expected, stats.MemoryListsAvailability);
        Assert.Contains(status.ToString("X8"), stats.MemoryListsReason);
    }

    [Fact]
    public void ThrowingTransportIsReportedAndCanBeReadAgain()
    {
        var api = new MemoryNativeFake { ListException = new EntryPointNotFoundException("missing") };
        var reader = new MemoryNativeReader(api);
        var missing = reader.ReadLists(4096);
        Assert.Null(missing.Value);
        Assert.Equal(FactAvailability.NotSupported, missing.Availability);
        api.ListException = null;
        Assert.Equal(8, reader.ReadLists(4096).Value!.StandbyGB);
        Assert.Equal(2, api.Queries.Count);
    }

    [Theory]
    [InlineData("page")] [InlineData("total")] [InlineData("available")] [InlineData("commit")]
    public void InvalidPerformanceSampleClearsPreviousSuccessfulTruth(string kind)
    {
        var api = new MemoryNativeFake();
        var truth = new MemoryTruthService(new MemoryNativeReader(api));
        truth.Refresh();
        Assert.NotNull(truth.Reading);
        var raw = api.Performance;
        switch (kind)
        {
            case "page": raw.PageSize = 0; break;
            case "total": raw.PhysicalTotal = 0; break;
            case "available": raw.PhysicalAvailable = raw.PhysicalTotal + 1; break;
            case "commit": raw.CommitTotal = raw.CommitLimit + 1; break;
        }
        api.Performance = raw;
        truth.Refresh();
        Assert.Null(truth.Reading);
        Assert.Equal(FactAvailability.ReadError, truth.Availability);
        Assert.Equal("—", truth.CommitText);
        Assert.Equal("—", truth.PeakText);
        Assert.Equal("—", truth.PageSizeText);
        Assert.Equal("—", truth.Verdict);
        Assert.Contains("無效", truth.VerdictText);
    }

    [Fact]
    public void Win32FailureIsNotSuccessfulZeroAndListStillHasIndependentState()
    {
        var api = new MemoryNativeFake { PerformanceOk = false, PerformanceError = 5 };
        var stats = new MemoryService(new MemoryNativeReader(api)).ReadStats();
        Assert.Equal(FactAvailability.InsufficientPrivilege, stats.PhysicalAvailability);
        Assert.False(stats.PhysicalOk);
        Assert.False(stats.CommitOk);
        Assert.True(stats.MemoryListsOk);
        Assert.True(double.IsNaN(stats.AvailGB));
        Assert.True(double.IsNaN(stats.CommitUsedGB));
        Assert.False(stats.TryAvailableBytes(out _, out string reason));
        Assert.Contains("5", reason);
    }

    [Fact]
    public void ZeroCommitAndZeroAvailableRemainKnownZero()
    {
        var api = new MemoryNativeFake();
        var raw = api.Performance;
        raw.PhysicalAvailable = raw.CommitTotal = raw.CommitLimit = raw.CommitPeak = 0;
        api.Performance = raw;
        var stats = new MemoryService(new MemoryNativeReader(api)).ReadStats();
        Assert.True(stats.PhysicalOk);
        Assert.True(stats.CommitOk);
        Assert.Equal(0, stats.AvailGB);
        Assert.Equal(0, stats.CommitUsedGB);
        Assert.True(stats.TryAvailableBytes(out long bytes, out _));
        Assert.Equal(0, bytes);
    }

    [Fact]
    public void Non4KbPagesAndHistoricalPeakAboveCurrentLimitAreValid()
    {
        var api = new MemoryNativeFake();
        var raw = api.Performance; raw.PageSize = 65_536; api.Performance = raw;
        var r = new MemoryNativeReader(api).ReadPerformance();
        Assert.Equal(FactAvailability.Present, r.Availability);
        Assert.Equal(32 * 16, r.Value!.TotalGB);
        Assert.Equal(50 * 16, r.Value.PeakGB);
        Assert.True(r.Value.PeakGB > r.Value.LimitGB);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void OverflowingNativeCountsCannotWrapIntoNormalValues(bool sumOverflow)
    {
        var api = new MemoryNativeFake();
        var list = api.Lists;
        list.PageCountByPriority[0] = nuint.MaxValue;
        list.PageCountByPriority[1] = sumOverflow ? (nuint)1 : 0;
        api.Lists = list;
        var r = new MemoryNativeReader(api).ReadLists(sumOverflow ? 1UL : 4096UL);
        Assert.Null(r.Value);
        Assert.Equal(FactAvailability.ReadError, r.Availability);
        Assert.Contains(nameof(OverflowException), r.Reason);
    }

    [Fact]
    public void AllThreeServicesUseSystemCommitCounters()
    {
        var reader = new MemoryNativeReader(new MemoryNativeFake());
        var stats = new MemoryService(reader).ReadStats();
        var truth = new MemoryTruthService(reader); truth.Refresh();
        var pool = MemoryPoolService.Read(reader)!;
        Assert.Equal(20, stats.CommitUsedGB);
        Assert.Equal(stats.CommitUsedGB, truth.Reading!.Value.CommitGb);
        Assert.Equal(stats.CommitLimitGB, truth.Reading.Value.LimitGb);
        Assert.Equal(stats.CommitUsedGB * 1024, pool.CommitUsedMB);
        Assert.True(pool.PerfPagesOk && pool.MemoryListsOk && pool.CommitOk);
        Assert.Equal(FactAvailability.Present, pool.CommitAvailability);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void PoolSnapshotPreservesIndividualFailureAndItsFactDoesNotPublishIt(bool poolFailed)
    {
        var api = new MemoryNativeFake { PerformanceOk = false, PerformanceError = 5,
            PoolReturned = poolFailed ? 0 : 512 };
        var snapshot = MemoryPoolService.Read(new MemoryNativeReader(api))!;
        Assert.False(snapshot.CommitOk);
        Assert.True(double.IsNaN(snapshot.CommitUsedMB));
        Assert.Equal(!poolFailed, snapshot.PerfPagesOk);
        var fact = PerformanceObservationFactsService.PoolFact(DateTimeOffset.UnixEpoch,
            () => PerformanceObservationFactsService.ProjectPool(snapshot));
        Assert.Equal(poolFailed ? FactAvailability.ReadError : FactAvailability.Present, fact.Availability);
        if (poolFailed) Assert.Null(fact.NumericValue);
        else { Assert.Contains("認可不可讀", fact.Value); Assert.DoesNotContain("NaN", fact.Value); }
    }

    [Fact]
    public void NoPoolOrListDataDoesNotReturnAnAllZeroSnapshot()
    {
        var api = new MemoryNativeFake { PoolReturned = 0, ListReturned = 0 };
        Assert.Null(MemoryPoolService.Read(new MemoryNativeReader(api)));
    }

    [Theory]
    [InlineData(2, false)] [InlineData(3, false)] [InlineData(4, false)]
    [InlineData(2, true)] [InlineData(3, true)] [InlineData(4, true)]
    public void DeepCleanRetainsSuccessfulPrefixFailureAndUnexecutedSuffix(int failed, bool throws)
    {
        var api = new MemoryNativeFake { FailCommand = failed, ThrowCommand = throws };
        var service = new MemoryService(new MemoryNativeReader(api));
        var r = service.RunDetailed(MemOp.DeepClean);
        Assert.Equal(failed == 2 ? MemoryCleanupOutcome.Failed : MemoryCleanupOutcome.PartiallySucceeded, r.Outcome);
        Assert.Equal(Enumerable.Range(2, failed - 1), api.Commands);
        foreach (var step in r.Steps)
            Assert.Equal(step.Command < failed ? MemoryCleanupStepState.Succeeded
                : step.Command == failed ? MemoryCleanupStepState.Failed : MemoryCleanupStepState.NotRun, step.State);
        Assert.Equal(throws ? (int?)null : unchecked((int)0xC0000061), r.Steps[failed - 2].NtStatus);
        Assert.Equal(r.Message, service.Status);
        if (failed > 2) Assert.Contains("未回滾", r.Message);
        Assert.NotNull(r.After);
    }

    [Fact]
    public void RejectedOperationDoesNotEvenRequestPrivilegeOrSamples()
    {
        var api = new MemoryNativeFake();
        var service = new MemoryService(new MemoryNativeReader(api));
        var r = service.RunDetailed((MemOp)999);
        Assert.Equal(MemoryCleanupOutcome.Rejected, r.Outcome);
        Assert.Empty(r.Steps);
        Assert.Equal(0, api.PrivilegeCalls);
        Assert.Equal(0, api.PerformanceCalls);
        Assert.Empty(api.Commands);
        Assert.Equal(r.Message, service.Status);
    }

    [Fact]
    public void PrivilegeDenialLeavesAllCommandsUnexecutedAndUpdatesStatus()
    {
        var api = new MemoryNativeFake { PrivilegeOk = false };
        var service = new MemoryService(new MemoryNativeReader(api));
        var r = service.RunDetailed(MemOp.DeepClean);
        Assert.All(r.Steps, s => Assert.Equal(MemoryCleanupStepState.NotRun, s.State));
        Assert.Empty(api.Commands);
        Assert.Equal(0, api.PerformanceCalls);
        Assert.Contains("1300", service.Status);
        Assert.Equal(MemoryCleanupOutcome.Rejected, r.Outcome);
    }

    [Theory]
    [InlineData(MemOp.EmptyWorkingSets, 2)] [InlineData(MemOp.FlushModified, 3)]
    [InlineData(MemOp.PurgeStandby, 4)] [InlineData(MemOp.PurgeLowPriorityStandby, 5)]
    public void IndividualOperationsKeepTheirNativeCommandAndWrapper(MemOp op, int command)
    {
        var api = new MemoryNativeFake();
        var result = new MemoryService(new MemoryNativeReader(api)).Run(op);
        Assert.True(result.ok);
        Assert.Equal(command, Assert.Single(api.Commands));
        Assert.Contains("快照受背景活動影響", result.message);
    }

    [Theory]
    [InlineData(-2)] [InlineData(2)]
    public void SnapshotDifferenceKeepsItsSignAndUsesAMonotonicWindow(int changeGb)
    {
        var api = new MemoryNativeFake();
        var clock = new MemoryFakeClock();
        api.OnSet = _ =>
        {
            clock.Tick += 25;
            clock.Wall = clock.Wall.AddDays(-1); // A wall-clock adjustment must not change elapsed time.
            var raw = api.Performance;
            raw.PhysicalAvailable = (nuint)((12 + changeGb) * 262_144);
            api.Performance = raw;
        };
        var r = new MemoryService(new MemoryNativeReader(api), clock).RunDetailed(MemOp.PurgeStandby);
        Assert.Equal((double?)changeGb, r.AvailableChangeGB);
        Assert.Equal(TimeSpan.FromMilliseconds(25), r.ObservationWindow);
        Assert.True(r.After!.SampleCompletedUtc < r.Before!.SampleCompletedUtc);
        Assert.Contains("不代表持續節省", r.Message);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void MissingBeforeOrAfterSampleCannotProduceADeltaButCommandSuccessSurvives(bool beforeMissing)
    {
        var api = new MemoryNativeFake { PerformanceOk = !beforeMissing };
        api.OnSet = _ => api.PerformanceOk = beforeMissing;
        var r = new MemoryService(new MemoryNativeReader(api)).RunDetailed(MemOp.PurgeStandby);
        Assert.Equal(MemoryCleanupOutcome.Succeeded, r.Outcome);
        Assert.Null(r.AvailableChangeGB);
        Assert.Equal(0, r.StandbyChangeGB);
        Assert.Contains("可用變化不可讀", r.Message);
    }

    [Fact]
    public void AvailableIncludesStandbySoPartitionIsTwentyEightFour()
    {
        var stats = new MemoryService(new MemoryNativeReader(new MemoryNativeFake())).ReadStats();
        Assert.True(MemoryDistribution.TryCreate(stats, out var parts, out _));
        Assert.Equal(new MemoryDistribution(20, 8, 4), parts);
        Assert.Equal(stats.TotalGB, parts.UnavailableGB + parts.StandbyGB + parts.OtherAvailableGB);
        Assert.Equal(stats.AvailGB, parts.StandbyGB + parts.OtherAvailableGB);
    }

    [Fact]
    public void InconsistentSnapshotsDoNotInventAFullPartition()
    {
        var stats = new MemoryService(new MemoryNativeReader(new MemoryNativeFake())).ReadStats();
        Assert.False(MemoryDistribution.TryCreate(stats with { StandbyGB = 13 }, out _, out string reason));
        Assert.Contains("不一致", reason);
        Assert.False(MemoryDistribution.TryCreate(stats with { MemoryListsAvailability = FactAvailability.ReadError }, out _, out _));
    }

    [Theory]
    [InlineData(double.NaN)] [InlineData(double.PositiveInfinity)] [InlineData(-1)] [InlineData(0)] [InlineData(0.5)] [InlineData(1)]
    public void AllocationConsumersNeverClampInvalidOrInsufficientMemoryToAMinimum(double available)
    {
        var stats = MemoryNativeFake.Stats(available);
        Assert.Throws<InvalidOperationException>(() => MemBandwidthService.PlanBuffers(stats));
        Assert.Throws<InvalidOperationException>(() => LatencyCurveService.PlanFootprint(stats));
        Assert.Equal(0, new MemoryTestService(() => stats).Planned(available > 0 && double.IsFinite(available) ? (long)(available * (1L << 30)) : 0));
    }

    [Fact]
    public async Task InvalidMemoryFailsAllThreeProductionEntrypointsBeforeWorkloads()
    {
        var stats = MemoryNativeFake.Stats(12) with { PhysicalAvailability = FactAvailability.InsufficientPrivilege, PhysicalReason = "test access denied" };
        var bandwidth = new MemBandwidthService(() => stats);
        await bandwidth.RunAsync();
        Assert.Empty(bandwidth.Rows);
        Assert.Contains("test access denied", bandwidth.StatusLine);
        Assert.False(bandwidth.IsRunning);
        var latency = new LatencyCurveService(() => stats);
        await latency.RunAsync();
        Assert.Empty(latency.Latencies);
        Assert.Contains("test access denied", latency.StatusLine);
        var settings = new SettingsService(loadFromDisk: false) { AdvancedDiagnosticsEnabled = true };
        HardwareOperationGate.Bind(settings);
        try
        {
            var memoryTest = new MemoryTestService(() => stats);
            Assert.Contains("test access denied", memoryTest.PlanText);
            await memoryTest.RunAsync();
            Assert.Empty(memoryTest.Rows);
            Assert.False(memoryTest.IsRunning);
            Assert.Equal("無法開始", memoryTest.Phase);
            Assert.Contains("未配置", memoryTest.StatusLine);
        }
        finally { HardwareOperationGate.Bind(null); }
    }

    [Fact]
    public void ValidBudgetsRespectReservesAndLegacySamplesRemainUnknown()
    {
        var stats = MemoryNativeFake.Stats(12);
        var buffers = MemBandwidthService.PlanBuffers(stats);
        Assert.Equal(192L << 20, buffers.ArrayBytes);
        Assert.Equal(128L << 20, buffers.ChaseBytes);
        Assert.Equal(1L << 30, LatencyCurveService.PlanFootprint(stats));
        const long reserve = 1L << 30;
        foreach (long room in new[] { 256L << 20, (400L << 20) + 15, 512L << 20, 768L << 20 })
        {
            var sample = MemoryNativeFake.Stats((reserve + room) / (double)reserve);
            var planned = MemBandwidthService.PlanBuffers(sample);
            long payload = 3 * planned.ArrayBytes + planned.ChaseBytes + planned.ChaseBytes / 16;
            long budget = Math.Min(Math.Min((long)((reserve + room) * 0.35), room), 768L << 20);
            Assert.True(payload <= budget, $"All live buffer payloads {payload} must fit budget {budget}.");
            long footprint = LatencyCurveService.PlanFootprint(sample);
            long largest = LatencyCurveMath.BuildSizes(footprint).Max();
            Assert.True(largest + largest / 16 <= room);
            Assert.Equal(0, footprint % 64);
        }
        var legacy = new MemStats(32, 12, 20, 62, 8, 0, 4, 20, 48);
        Assert.False(legacy.TryAvailableBytes(out _, out _));
        Assert.Equal(0, new MemoryTestService().Planned(long.MinValue));
    }

    [Fact]
    public void HistoricalPeakDoesNotClaimPastPhysicalConfigurationOrDiskIo()
    {
        var truth = new MemoryTruthService(new MemoryNativeReader(new MemoryNativeFake())); truth.Refresh();
        Assert.Contains("目前實體", truth.PeakText);
        Assert.Contains("當時實體配置未知", truth.VerdictText);
        var result = BottleneckAnalyzer.Analyze(new BottleneckFacts { CommitGb = 20, CommitPeakGb = 50, PhysicalGb = 32 });
        var finding = Assert.Single(result.Findings, x => x.Kind == BottleneckKind.Memory);
        Assert.Contains("目前實體", finding.Title);
        Assert.Contains("當時實體配置未知", finding.Advice);
    }
}

internal sealed class MemoryFakeClock : TimeProvider
{
    internal long Tick;
    internal DateTimeOffset Wall = DateTimeOffset.UnixEpoch.AddYears(50);
    public override long TimestampFrequency => 1000;
    public override long GetTimestamp() => Tick;
    public override DateTimeOffset GetUtcNow() => Wall;
}

internal sealed class MemoryNativeFake : IMemoryNativeApi
{
    internal MemoryPerformanceInformation Performance = new()
    {
        PageSize = 4096, PhysicalTotal = 32 * 262_144, PhysicalAvailable = 12 * 262_144,
        CommitTotal = 20 * 262_144, CommitLimit = 48 * 262_144, CommitPeak = 50 * 262_144,
    };
    internal MemoryListInformation Lists = new()
    {
        ZeroPageCount = 262_144, FreePageCount = 3 * 262_144,
        PageCountByPriority = [(nuint)(8 * 262_144), 0, 0, 0, 0, 0, 0, 0], RepurposedPagesByPriority = new nuint[8],
    };
    internal bool PerformanceOk = true, PrivilegeOk = true, WriteList = true, ThrowCommand;
    internal int PerformanceError = 5, PerformanceCalls, PrivilegeCalls, ListStatus, FailCommand;
    internal int PoolStatus = 0;
    internal int? ListReturned, PoolReturned;
    internal Exception? ListException;
    internal Action<int>? OnSet;
    internal List<int> Queries = [], Commands = [];
    public bool GetPerformanceInfo(out MemoryPerformanceInformation info, out int error)
    { PerformanceCalls++; info = Performance; error = PerformanceOk ? 0 : PerformanceError; return PerformanceOk; }
    public int QuerySystemInformation(int infoClass, IntPtr buffer, int length, out int returnLength)
    {
        Queries.Add(infoClass);
        if (infoClass == MemoryNativeReader.ListInformationClass)
        {
            if (ListException is not null) throw ListException;
            if (WriteList) Marshal.StructureToPtr(Lists, buffer, false);
            returnLength = ListReturned ?? Marshal.SizeOf<MemoryListInformation>();
            return ListStatus;
        }
        Assert.Equal(2, infoClass);
        Assert.Equal(4096, length);
        Marshal.StructureToPtr(new MemoryPoolPerformancePrefix { PagedPoolPages = 131_072, NonPagedPoolPages = 65_536 }, buffer, false);
        returnLength = PoolReturned ?? 512;
        return PoolStatus;
    }
    public bool EnableProfilePrivilege(out int error)
    { PrivilegeCalls++; error = PrivilegeOk ? 0 : 1300; return PrivilegeOk; }
    public int SetMemoryList(int command)
    {
        Commands.Add(command); OnSet?.Invoke(command);
        if (command == FailCommand && ThrowCommand) throw new InvalidOperationException("test command failure");
        return command == FailCommand ? unchecked((int)0xC0000061) : 0;
    }
    internal static MemStats Stats(double available) => new(32, available, 32 - available, 0, 8, 0, 4, 20, 48)
    {
        PhysicalAvailability = FactAvailability.Present, MemoryListsAvailability = FactAvailability.Present,
        CommitAvailability = FactAvailability.Present, PhysicalReason = "", MemoryListsReason = "", CommitReason = "",
    };
}

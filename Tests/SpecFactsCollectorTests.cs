using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Xunit;

namespace XinSpect.Tests;

public sealed class SpecFactsCollectorTests
{
    private static MainViewModel Vm(MemoryModuleInfo[]? modules = null, PhysicalDiskInfo[]? disks = null,
        SensorService? live = null)
    {
        // Populate only the inputs consumed by this copy action; do not construct hardware services.
        var vm = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        vm.System = new SystemSummary();
        vm.Cpu = new CpuStatic();
        vm.GpuDetails = [new GpuDetail { Name = "Summary GPU fixture" }];
        vm.PhysicalDisks = disks ?? [];
        typeof(MainViewModel).GetField("<Modules>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(vm, new ObservableCollection<MemoryModuleInfo>(modules ?? []));
        typeof(MainViewModel).GetField("_live", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(vm, live);
        return vm;
    }

    [Theory]
    [InlineData("DDR4", "DDR4", 3200, 3200, true, true)]
    [InlineData("DDR4", "DDR4", 2133, 3200, true, false)]
    [InlineData("DDR4", "DDR4", 3200, 0, true, false)]
    [InlineData("DDR4", "DDR5", 3200, 3200, false, true)]
    [InlineData("—", "DDR4", 3200, 3200, false, true)]
    public void SummaryKeepsCommonRawModuleFactsWithoutSelectingTheLargestRate(string typeA, string typeB,
        int speedA, int speedB, bool commonType, bool commonRate)
    {
        var facts = SpecFactsCollector.Collect(Vm([
            new MemoryModuleInfo { CapacityGB = 8, MemoryType = typeA, ConfiguredSpeedMHz = speedA },
            new MemoryModuleInfo { CapacityGB = 8, MemoryType = typeB, ConfiguredSpeedMHz = speedB },
        ]));
        Assert.Contains("清單 2 條", facts.RamDetail);
        if (commonType) Assert.Contains("DDR4", facts.RamDetail);
        else Assert.Contains("型別未取得一致回報", facts.RamDetail);
        if (commonRate) Assert.Contains("WMI 設定 3200（原始值，單位未核實）", facts.RamDetail);
        else Assert.Contains("速率未取得一致回報", facts.RamDetail);
        Assert.DoesNotContain("MT/s", facts.RamDetail);
        Assert.DoesNotContain("MHz", facts.RamDetail);
        Assert.DoesNotContain("DDR4-3200", facts.RamDetail);
    }

    [Fact]
    public void UnknownModuleCapacityCannotHideAnIncompleteRateReport()
    {
        var facts = SpecFactsCollector.Collect(Vm([
            new MemoryModuleInfo { CapacityGB = 8, MemoryType = "DDR4", ConfiguredSpeedMHz = 3200 },
            new MemoryModuleInfo { CapacityGB = 0, MemoryType = "DDR4", ConfiguredSpeedMHz = 0 },
        ]));
        Assert.Contains("清單 2 條", facts.RamDetail);
        Assert.Contains("速率未取得一致回報", facts.RamDetail);
    }

    [Fact]
    public void CopySummaryUsesThePublishedFrameAndDoesNotPollTheProvider()
    {
        using var provider = new SensorObservationTests.DiagnosticMemoryProvider();
        var vm = Vm(live: provider.Live);
        Assert.Equal(32, SpecFactsCollector.Collect(vm).RamGB);
        provider.Used = 16; provider.Available = 48;
        provider.Live.Poll();
        int reads = provider.ValueReads;
        Assert.Equal(32, SpecFactsCollector.Collect(vm).RamGB);
        Assert.Equal(reads, provider.ValueReads);
        provider.Live.PublishSensorObservations();
        Assert.Equal(64, SpecFactsCollector.Collect(vm).RamGB);
    }

    [Fact]
    public void CopySummaryRejectsFailedMemoryCacheAndAcceptsPublishedRecovery()
    {
        using var provider = new SensorObservationTests.DiagnosticMemoryProvider();
        var vm = Vm(live: provider.Live);
        provider.Fail = true;
        Assert.Throws<InvalidOperationException>(provider.Live.Poll);
        provider.Live.PublishSensorObservations();
        int reads = provider.ValueReads;
        var failed = SpecFactsCollector.Collect(vm);
        Assert.Equal(0, failed.RamGB);
        Assert.Contains("記憶體：—", SpecSummary.Build(failed));
        Assert.Equal(reads, provider.ValueReads);
        provider.Fail = false; provider.Live.Refresh();
        Assert.Equal(32, SpecFactsCollector.Collect(vm).RamGB);
    }

    [Fact]
    public void CopySummaryRejectsExpiredOrDisposedMemoryValues()
    {
        using var provider = new SensorObservationTests.DiagnosticMemoryProvider();
        var vm = Vm(live: provider.Live);
        long captured = provider.Live.CurrentSensorFrame.CapturedTimestamp;
        provider.Now = captured + Stopwatch.Frequency * 31;
        Assert.Equal(0, SpecFactsCollector.Collect(vm).RamGB);
        provider.Now = captured + Stopwatch.Frequency * 30;
        Assert.Equal(32, SpecFactsCollector.Collect(vm).RamGB);
        provider.Live.Dispose();
        Assert.Equal(0, SpecFactsCollector.Collect(vm).RamGB);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LargestInventoryDiskDoesNotBecomeTheSystemDisk(bool reverse)
    {
        PhysicalDiskInfo[] disks = [
            new() { Index = 0, Model = "Small fixture", SizeBytes = 500_000_000_000 },
            new() { Index = 1, Model = "Large fixture", SizeBytes = 2_000_000_000_000 },
        ];
        if (reverse) Array.Reverse(disks);
        var facts = SpecFactsCollector.Collect(Vm(disks: disks));
        Assert.True(string.IsNullOrWhiteSpace(facts.SystemDisk));
        string summary = SpecSummary.Build(facts);
        Assert.Contains("系統碟：—", summary);
        Assert.Contains("已列出最大磁碟：Large fixture（2000 GB）", summary);
        Assert.InRange(summary.Split((char)10).Length, 5, 10);
    }

    [Fact]
    public void InvalidDiskSizesDoNotEstablishALargestInventoryDisk()
    {
        var facts = SpecFactsCollector.Collect(Vm(disks: [
            new() { Model = "Unknown fixture", SizeBytes = 0 },
            new() { Model = "Invalid fixture", SizeBytes = -1 },
        ]));
        Assert.True(string.IsNullOrWhiteSpace(facts.SystemDisk));
        Assert.DoesNotContain("已列出最大磁碟", SpecSummary.Build(facts));
        Assert.Contains("系統碟：—", SpecSummary.Build(facts));
    }

    [Fact]
    public void EqualMaximumDiskSizesKeepTheTieInsteadOfSelectingAModel()
    {
        var facts = SpecFactsCollector.Collect(Vm(disks: [
            new() { Model = "Tie fixture A", SizeBytes = 2_000_000_000_000 },
            new() { Model = "Tie fixture B", SizeBytes = 2_000_000_000_000 },
        ]));
        string summary = SpecSummary.Build(facts);
        Assert.Contains("2 顆同容量", summary);
        Assert.DoesNotContain("Tie fixture A", summary);
        Assert.DoesNotContain("Tie fixture B", summary);
        Assert.Contains("系統碟：—", summary);
    }
}

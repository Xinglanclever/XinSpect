using System.Collections.ObjectModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using Xunit;

namespace XinSpect.Tests;

public sealed class UpgradeMemoryRateCollectionTests
{
    [Theory]
    [InlineData(2133, 3200, 2133, 3200, 2133, 3200)]
    [InlineData(3200, 3200, 2400, 3600, 0, 0)]
    [InlineData(2133, 3200, 0, 0, 0, 0)]
    [InlineData(0, 0, 2133, 3200, 0, 0)]
    [InlineData(-1, 3200, 2133, 3200, 0, 0)]
    [InlineData(2133, -1, 2133, 3200, 0, 0)]
    [InlineData(3200, 3200, 3200, 0, 0, 0)]
    [InlineData(2133, 3200, 2133, 3600, 0, 0)]
    [InlineData(2133, 3200, 2400, 3200, 0, 0)]
    [InlineData(0, 0, 0, 0, 0, 0)]
    public void CollectorRequiresACommonValidPairAcrossEveryListedModule(int configuredA, int speedA,
        int configuredB, int speedB, int expectedConfigured, int expectedSpeed)
    {
        var facts = ReadMemory([
            new MemoryModuleInfo { CapacityGB = 8, ConfiguredSpeedMHz = configuredA, RatedSpeedMHz = speedA },
            new MemoryModuleInfo { CapacityGB = 8, ConfiguredSpeedMHz = configuredB, RatedSpeedMHz = speedB },
        ]);
        Assert.Equal(2, facts.MemModules);
        Assert.Equal(16, facts.MemTotalGb);
        Assert.Equal(expectedConfigured, facts.MemSpeedMhz);
        Assert.Equal(expectedSpeed, facts.MemRatedMhz);
    }

    [Fact]
    public void EmptyModuleListDoesNotManufactureRateEvidence()
    {
        var facts = ReadMemory([]);
        Assert.Equal(0, facts.MemModules);
        Assert.Equal(0, facts.MemTotalGb);
        Assert.Equal(0, facts.MemSpeedMhz);
        Assert.Equal(0, facts.MemRatedMhz);
    }

    private static UpgradeFacts ReadMemory(MemoryModuleInfo[] modules)
    {
        // Exercise the existing collector boundary without constructing hardware/background services.
        var vm = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        typeof(MainViewModel).GetField("<Modules>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(vm, new ObservableCollection<MemoryModuleInfo>(modules));
        vm.Timings = new MemoryTimings();
        var facts = new UpgradeFacts();
        typeof(UpgradeFactsCollector).GetMethod("Memory", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [vm, facts, null, null]);
        return facts;
    }
}

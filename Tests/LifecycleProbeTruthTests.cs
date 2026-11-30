using System.ComponentModel;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Security;
using System.Xml;
using Xunit;

namespace XinSpect.Tests;

public class LifecycleProbeTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("el.os")]
    [InlineData("el.driver.summary")]
    [InlineData("el.bios")]
    [InlineData("el.advisory.summary")]
    [InlineData("el.dash")]
    [InlineData("uf.duration.summary")]
    [InlineData("uf.driver.summary")]
    [InlineData("uf.size.summary")]
    [InlineData("dm.taskres.summary")]
    public void MissingDefaultProviderIsUnsupportedWithoutNumericSuccess(string key)
    {
        var fact = key switch
        {
            "el.os" => LifecycleMaintenanceFactsService.OsEolFact(At),
            "el.driver.summary" => LifecycleMaintenanceFactsService.DriverEolFact(At),
            "el.bios" => LifecycleMaintenanceFactsService.BiosEolFact(At),
            "el.advisory.summary" => LifecycleMaintenanceFactsService.AdvisoryFact(At),
            "el.dash" => LifecycleMaintenanceFactsService.EolDashFact(At),
            "uf.duration.summary" => LifecycleMaintenanceFactsService.InstallDurationFact(At),
            "uf.driver.summary" => LifecycleMaintenanceFactsService.DriverUpdateFact(At),
            "uf.size.summary" => LifecycleMaintenanceFactsService.UpdateSizeFact(At),
            _ => LifecycleMaintenanceFactsService.TaskResultFact(At),
        };
        Assert.Equal(key, fact.Key);
        Assert.Equal(FactAvailability.NotSupported, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
    }

    private static HardwareFact[] FromProbe(Func<object?> get) =>
    [
        LifecycleMaintenanceFactsService.OsEolFact(At, () => (LifecycleMaintenanceFactsService.EolState?)get()),
        LifecycleMaintenanceFactsService.BiosEolFact(At, () => (LifecycleMaintenanceFactsService.EolState?)get()),
        LifecycleMaintenanceFactsService.DriverEolFact(At, () => (LifecycleMaintenanceFactsService.DriverEolState?)get()),
        LifecycleMaintenanceFactsService.AdvisoryFact(At, () => (LifecycleMaintenanceFactsService.AdvisoryState?)get()),
        LifecycleMaintenanceFactsService.DepsFact(At, () => (LifecycleMaintenanceFactsService.DepsState?)get()),
        LifecycleMaintenanceFactsService.InstallDurationFact(At, () => (IReadOnlyList<(string, DateTimeOffset, double)>?)get()),
        LifecycleMaintenanceFactsService.DriverUpdateFact(At, () => (IReadOnlyList<(string, DateTimeOffset, double)>?)get()),
        LifecycleMaintenanceFactsService.UpdateSizeFact(At, () => (IReadOnlyList<(string, DateTimeOffset, double)>?)get()),
        LifecycleMaintenanceFactsService.TaskResultFact(At, () => (LifecycleMaintenanceFactsService.TaskResultState?)get()),
        LifecycleMaintenanceFactsService.HiddenTaskFact(At, () => (LifecycleMaintenanceFactsService.HiddenTaskState?)get()),
    ];

    [Fact]
    public void SuppliedProviderWithoutEvidenceIsUnknownForEveryProbe()
    {
        foreach (var fact in FromProbe(() => null))
        {
            Assert.Equal(FactAvailability.Unknown, fact.Availability);
            Assert.Null(fact.NumericValue);
        }
    }

    [Fact]
    public void SuppliedFailuresRemainReadErrorsForEveryProbe()
    {
        foreach (var fact in FromProbe(() => throw new InvalidOperationException("private detail")))
        {
            Assert.Equal(FactAvailability.ReadError, fact.Availability);
            Assert.Null(fact.NumericValue);
            Assert.DoesNotContain("private detail", fact.UnavailableReason ?? "");
        }
    }

    [Fact]
    public void AccessDeniedPreservesPrivilegeStateForEveryProbe()
    {
        Exception[] denied = [new UnauthorizedAccessException(), new SecurityException(),
            new Win32Exception(5), new COMException("", unchecked((int)0x80070005))];
        foreach (var error in denied)
        foreach (var fact in FromProbe(() => throw error))
        {
            Assert.Equal(FactAvailability.InsufficientPrivilege, fact.Availability);
            Assert.Null(fact.NumericValue);
        }
    }

    [Fact]
    public void SuppliedAdvisoryCanProveZeroMatchesAndEmptyCoverage()
    {
        foreach (int entries in new[] { 0, 5 })
        {
            var fact = LifecycleMaintenanceFactsService.AdvisoryFact(At, () => new(entries, 0));
            Assert.Equal(FactAvailability.Present, fact.Availability);
            Assert.Equal(0d, fact.NumericValue);
            Assert.Contains("查無≠沒有公告", fact.Value);
            Assert.Contains("快照日期未由來源提供", fact.Value);
        }
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(5, -1)]
    [InlineData(1, 2)]
    public void ImpossibleAdvisoryCountsAreReadErrors(int entries, int matches)
        => AssertInvalid(LifecycleMaintenanceFactsService.AdvisoryFact(At, () => new(entries, matches)));

    [Fact]
    public void ImpossibleCountRelationsAndOverflowCannotPassAsPresent()
    {
        HardwareFact[] invalid =
        [
            LifecycleMaintenanceFactsService.DriverEolFact(At, () => new(1, 2, 0)),
            LifecycleMaintenanceFactsService.DriverEolFact(At, () => new(10, 2, 3)),
            LifecycleMaintenanceFactsService.DriverEolFact(At, () => new(-1, 0, 0)),
            LifecycleMaintenanceFactsService.DepsFact(At, () => new(2, 1, 0, 0)),
            LifecycleMaintenanceFactsService.DepsFact(At, () => new(1, -1, 2, 0)),
            LifecycleMaintenanceFactsService.DepsFact(At, () => new(int.MaxValue, int.MaxValue, int.MaxValue, 1)),
            LifecycleMaintenanceFactsService.TaskResultFact(At, () => new(2, 1, 0, 0)),
            LifecycleMaintenanceFactsService.TaskResultFact(At, () => new(2, 1, -1, 2)),
            LifecycleMaintenanceFactsService.TaskResultFact(At, () => new(int.MaxValue, int.MaxValue, int.MaxValue, 1)),
            LifecycleMaintenanceFactsService.HiddenTaskFact(At, () => new(1, 2, 1)),
            LifecycleMaintenanceFactsService.HiddenTaskFact(At, () => new(3, 1, 2)),
            LifecycleMaintenanceFactsService.HiddenTaskFact(At, () => new(0, 0, -1)),
        ];
        foreach (var fact in invalid) AssertInvalid(fact);
    }

    [Fact]
    public void CompleteSuppliedEmptyInventoriesKeepLegitimateZeros()
    {
        HardwareFact[] facts =
        [
            LifecycleMaintenanceFactsService.DriverEolFact(At, () => new(0, 0, 0)),
            LifecycleMaintenanceFactsService.DepsFact(At, () => new(0, 0, 0, 0)),
            LifecycleMaintenanceFactsService.TaskResultFact(At, () => new(0, 0, 0, 0)),
            LifecycleMaintenanceFactsService.HiddenTaskFact(At, () => new(0, 0, 0)),
            LifecycleMaintenanceFactsService.DriverUpdateFact(At, () => []),
        ];
        foreach (var fact in facts)
        {
            Assert.Equal(FactAvailability.Present, fact.Availability);
            Assert.Equal(0d, fact.NumericValue);
        }
    }

    [Fact]
    public void MissingEolEvidenceIsUnknownAndInvalidDatesFail()
    {
        foreach (bool bios in new[] { false, true })
        {
            LifecycleMaintenanceFactsService.EolProbe[] unknown =
            [() => new("Windows", "10.0", null, 0, false),
             () => new("Windows", "10.0", null, 0, true),
             () => new("", "10.0", "2030-01-01", 0, true)];
            foreach (var probe in unknown)
            {
                var fact = bios ? LifecycleMaintenanceFactsService.BiosEolFact(At, probe) : LifecycleMaintenanceFactsService.OsEolFact(At, probe);
                Assert.Equal(FactAvailability.Unknown, fact.Availability);
                Assert.Null(fact.NumericValue);
            }
            var invalid = bios
                ? LifecycleMaintenanceFactsService.BiosEolFact(At, () => new("BIOS", "1", "2030-99-99", 0, true))
                : LifecycleMaintenanceFactsService.OsEolFact(At, () => new("Windows", "1", "2030-99-99", 0, true));
            AssertInvalid(invalid);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void ConfirmedEolAllowsTodayOrPastDate(int days)
    {
        var fact = LifecycleMaintenanceFactsService.OsEolFact(At, () => new("Product", "Edition 1", "2026-12-01", days, true));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal((double)days, fact.NumericValue);
    }

    [Fact]
    public void PartialSignatureAndTaskEvidenceDoesNotAssertCompleteSuccess()
    {
        foreach (var fact in new[]
        {
            LifecycleMaintenanceFactsService.DepsFact(At, () => new(2, 1, 0, 1)),
            LifecycleMaintenanceFactsService.TaskResultFact(At, () => new(2, 1, 0, 1)),
        })
        {
            Assert.Equal(FactAvailability.Unknown, fact.Availability);
            Assert.Null(fact.NumericValue);
        }
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-1d)]
    public void InvalidDurationIsNotSilentlyFiltered(double minutes)
        => AssertInvalid(LifecycleMaintenanceFactsService.InstallDurationFact(At, () => [("x", At, 3), ("y", At, minutes)]));

    [Fact]
    public void EmptyDurationsAreUnknownAndRealZeroDurationRemainsASample()
    {
        var empty = LifecycleMaintenanceFactsService.InstallDurationFact(At, () => []);
        Assert.Equal(FactAvailability.Unknown, empty.Availability);
        Assert.Null(empty.NumericValue);
        var fact = LifecycleMaintenanceFactsService.InstallDurationFact(At, () => [("private title", At, 0), ("private second", At, 10)]);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Contains("平均 5", fact.Value);
        Assert.DoesNotContain("private", fact.Value);
    }

    [Fact]
    public void OverflowedDurationAggregateIsRejected()
        => AssertInvalid(LifecycleMaintenanceFactsService.InstallDurationFact(At, () => [("x", At, double.MaxValue), ("y", At, double.MaxValue)]));

    [Fact]
    public void OverlappingTitlesAreClassifiedExactlyOnce()
    {
        var fact = LifecycleMaintenanceFactsService.DriverUpdateFact(At, () => [("Firmware driver private", At, 0), ("Driver private", At, 0), ("Update private", At, 0)]);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Contains("驅動 1、韌體 1、其他 1", fact.Value);
        Assert.DoesNotContain("private", fact.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void MissingTitleCannotBeCountedAsOther(string? title)
    {
        var fact = LifecycleMaintenanceFactsService.DriverUpdateFact(At, () => [(title!, At, 0)]);
        Assert.Equal(FactAvailability.Unknown, fact.Availability);
        Assert.Null(fact.NumericValue);
    }

    [Fact]
    public void HistoryCountCannotBecomeASizeMeasurement()
    {
        var fact = LifecycleMaintenanceFactsService.UpdateSizeFact(At, () => [("x", At, 0)]);
        Assert.Equal(FactAvailability.Unknown, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("不代填", fact.Value);
    }

    private static LifecycleMaintenanceFactsService.HiddenTaskState Parse(string xml)
    {
        var parser = typeof(LifecycleMaintenanceFactsService).GetMethod("ParseHiddenTasks", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(parser);
        try { return (LifecycleMaintenanceFactsService.HiddenTaskState)parser.Invoke(null, [xml])!; }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
    }

    [Fact]
    public void HiddenTaskParserUsesNamespaceAndCountsLogonTrigger()
    {
        var state = Parse("""
            <Tasks xmlns:t="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <t:Task><t:Settings><t:Hidden>1</t:Hidden></t:Settings><t:Triggers><t:LogonTrigger/></t:Triggers></t:Task>
              <t:Task><t:Settings><t:Hidden>false</t:Hidden></t:Settings></t:Task>
              <t:Task><t:Settings><t:Hidden>true</t:Hidden></t:Settings></t:Task>
              <t:Task/>
            </Tasks>
            """);
        Assert.Equal(new LifecycleMaintenanceFactsService.HiddenTaskState(4, 2, 1), state);
        Assert.Equal(new LifecycleMaintenanceFactsService.HiddenTaskState(0, 0, 0), Parse("<Tasks/>"));
        Assert.Equal(new LifecycleMaintenanceFactsService.HiddenTaskState(1, 0, 0), Parse("<Task xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"/>"));
    }

    [Theory]
    [InlineData("not xml")]
    [InlineData("<Task/>")]
    [InlineData("<Tasks><Task/></Tasks>")]
    [InlineData("<Tasks><failure/></Tasks>")]
    [InlineData("<Task xmlns='http://schemas.microsoft.com/windows/2004/02/mit/task'><Settings><Hidden>maybe</Hidden></Settings></Task>")]
    [InlineData("<Task xmlns='http://schemas.microsoft.com/windows/2004/02/mit/task'><Settings><Hidden>true</Hidden><Hidden>false</Hidden></Settings></Task>")]
    [InlineData("<Task xmlns='http://schemas.microsoft.com/windows/2004/02/mit/task'><Settings xmlns=''><Hidden>true</Hidden></Settings></Task>")]
    [InlineData("<Task xmlns='http://schemas.microsoft.com/windows/2004/02/mit/task'><Settings><Hidden><nested>true</nested></Hidden></Settings></Task>")]
    [InlineData("<!DOCTYPE Tasks [<!ENTITY x 'true'>]><Tasks/>")]
    public void InvalidTaskXmlDoesNotBecomeZeroInventory(string xml)
    {
        var error = Record.Exception(() => Parse(xml));
        Assert.True(error is FormatException or XmlException, $"Expected XML/format rejection, got {error?.GetType().Name ?? "no exception"}");
    }

    private static void AssertInvalid(HardwareFact fact)
    {
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
    }
}

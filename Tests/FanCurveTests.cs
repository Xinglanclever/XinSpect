using System.IO;
using System.Text.Json;
using System.Reflection;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Automation;
using LibreHardwareMonitor.Hardware;
using Xunit;

namespace XinSpect.Tests;

[Collection(HardwareOperationPolicyCollection.Name)]
public sealed class FanCurveControlRecoveryTests
{
    [Theory]
    [InlineData("no-service")] [InlineData("no-gpu")] [InlineData("missing")] [InlineData("failed")]
    [InlineData("stale")] [InlineData("future")] [InlineData("disposed")]
    [InlineData("missing-id")] [InlineData("duplicate-id")] [InlineData("ambiguous-role")]
    public void MissingPublishedGpuTemperatureRestoresOwnedFanAndFreshRecoveryCanResume(string state)
    {
        using var rig = new Fixture(); rig.Service.Tick(rig.Provider.Live); Assert.True(rig.Fan.IsManual);
        using var other = new SensorObservationTests.DiagnosticGpuProvider(state);
        SensorService? source = other.Live;
        if (state == "no-service") source = null;
        if (state == "missing") { other.Temperature = null; other.Live.Refresh(); }
        if (state == "failed") { other.Fail = true; Assert.Throws<InvalidOperationException>(other.Live.Poll); other.Live.PublishSensorObservations(); }
        if (state == "stale") other.Now += Stopwatch.Frequency * 31;
        if (state == "future") other.Now--;
        if (state == "disposed") other.Live.Dispose();
        rig.Service.Tick(source);
        Assert.False(rig.Fan.IsManual); Assert.Equal(1, rig.Control.DefaultCalls); Assert.Single(rig.Control.Software);
        Assert.True(rig.Curve.Enabled); Assert.True(double.IsNaN(rig.Curve.LiveTempC));
        rig.Service.Tick(source); Assert.Equal(1, rig.Control.DefaultCalls);
        rig.Service.Tick(rig.Provider.Live); Assert.True(rig.Fan.IsManual); Assert.Equal(2, rig.Control.Software.Count);
    }

    [Fact]
    public void PendingGpuPollCannotLowerFanUntilTheTemperatureIsPublished()
    {
        using var rig = new Fixture(); rig.Provider.Temperature = 80; rig.Provider.Live.Refresh(); rig.Service.Tick(rig.Provider.Live);
        float initial = Assert.Single(rig.Control.Software);
        rig.Provider.Temperature = 30; rig.Provider.Live.Poll(); int reads = rig.Provider.ValueReads;
        rig.Service.Tick(rig.Provider.Live); Assert.Single(rig.Control.Software); Assert.Equal(80, rig.Curve.LiveTempC);
        rig.Provider.Live.PublishSensorObservations(); rig.Service.Tick(rig.Provider.Live);
        Assert.Equal(2, rig.Control.Software.Count); Assert.True(rig.Control.Software[1] < initial);
        Assert.Equal(30, rig.Curve.LiveTempC); Assert.Equal(reads, rig.Provider.ValueReads);
    }

    [Theory]
    [InlineData("missing")] [InlineData("disabled")] [InlineData("gate-off")] [InlineData("disable-all")] [InlineData("detached")]
    public void FailedAutoRestoreRemainsVisibleAndTrackedAcrossTheNextTick(string mode)
    {
        using var rig = new Fixture(); rig.Service.Tick(rig.Provider.Live); rig.Control.FailDefault = true;
        switch (mode)
        {
            case "missing": rig.Service.Tick(null); break;
            case "disabled": rig.Curve.Enabled = false; rig.Service.Tick(rig.Provider.Live); break;
            case "gate-off": rig.Settings.AdvancedDiagnosticsEnabled = false; rig.Service.Tick(rig.Provider.Live); break;
            case "disable-all": rig.Service.DisableAll(); break;
            case "detached": rig.Service.Attach([]); break;
        }
        Assert.Equal(1, rig.Control.DefaultCalls); Assert.True(rig.Fan.IsManual);
        Assert.Contains("自動還原", rig.Service.StatusText); Assert.Contains("未確認", rig.Service.StatusText);
        rig.Service.Tick(rig.Provider.Live); Assert.Equal(2, rig.Control.DefaultCalls); Assert.Single(rig.Control.Software);
        rig.Control.FailDefault = false; rig.Service.Tick(rig.Provider.Live);
        Assert.Equal(3, rig.Control.DefaultCalls); Assert.DoesNotContain("還原失敗", rig.Service.StatusText);
        if (mode == "missing") { Assert.True(rig.Fan.IsManual); Assert.Equal(2, rig.Control.Software.Count); }
        else { Assert.False(rig.Fan.IsManual); Assert.Single(rig.Control.Software); }
    }

    [Theory]
    [InlineData("allow-stop")] [InlineData("preset")]
    public void NumericCacheResetsDoNotForgetOwnershipNeededForMissingTemperatureRecovery(string mode)
    {
        using var rig = new Fixture(); rig.Service.Tick(rig.Provider.Live);
        if (mode == "allow-stop") rig.Service.AllowStop = true; else rig.Service.ApplyPresetToAll(2);
        rig.Service.Tick(null); Assert.Equal(1, rig.Control.DefaultCalls); Assert.False(rig.Fan.IsManual);
    }

    [Fact]
    public void ClosedWriteGateCannotStartManualControlAndNeedsNoUnownedRestore()
    {
        using var rig = new Fixture(); rig.Settings.AdvancedDiagnosticsEnabled = false; rig.Service.Tick(rig.Provider.Live);
        Assert.Empty(rig.Control.Software); Assert.Equal(0, rig.Control.DefaultCalls); Assert.False(rig.Fan.IsManual);
        Assert.Contains("未啟用", rig.Service.StatusText);
    }

    [Fact]
    public void ExplicitReleaseTransfersOwnershipWithoutUndoingTheUsersNextManualSetting()
    {
        using var rig = new Fixture(); rig.Service.Tick(rig.Provider.Live); rig.Service.ReleaseFor(rig.Fan);
        Assert.False(rig.Curve.Enabled); Assert.True(rig.Fan.ApplyManual(66)); rig.Service.Tick(null); rig.Service.DisableAll();
        Assert.Equal(0, rig.Control.DefaultCalls); Assert.True(rig.Fan.IsManual); Assert.Equal(66f, rig.Control.Software[^1]);
    }

    [Theory]
    [InlineData(false, 20f)] [InlineData(true, 0f)]
    public void ValidTemperatureKeepsTheExistingMinimumOutputAndExplicitStopPolicy(bool allowStop, float expected)
    {
        using var rig = new Fixture(); rig.Curve.SetPoints([(30, 0), (90, 100)]); rig.Service.AllowStop = allowStop;
        rig.Provider.Temperature = 20; rig.Provider.Live.Refresh(); rig.Service.Tick(rig.Provider.Live);
        Assert.Equal(expected, Assert.Single(rig.Control.Software)); Assert.Equal(0, rig.Control.DefaultCalls);
    }

    [Fact]
    public void ReattachingAnEmptyInventoryRestoresThePreviouslyOwnedControl()
    {
        using var rig = new Fixture(); rig.Service.Tick(rig.Provider.Live); rig.Service.Attach([]);
        Assert.Equal(1, rig.Control.DefaultCalls); Assert.False(rig.Fan.IsManual); Assert.Empty(rig.Service.Curves);
        rig.Service.Tick(null); Assert.Equal(1, rig.Control.DefaultCalls);
    }

    [Fact]
    public void ThrowingManualControlGetsRestoredAndIsNeverReportedAsApplied()
    {
        using var rig = new Fixture(); rig.Control.FailSoftware = true; rig.Service.Tick(rig.Provider.Live);
        Assert.Single(rig.Control.Software); Assert.Equal(1, rig.Control.DefaultCalls); Assert.False(rig.Fan.IsManual);
        Assert.Contains("手動輸出失敗", rig.Service.StatusText);
    }

    [Fact]
    public void HealthyTemperatureRetainsHysteresisAndAvoidsRepeatedUnchangedWrites()
    {
        using var rig = new Fixture(); rig.Provider.Temperature = 80; rig.Provider.Live.Refresh(); rig.Service.Tick(rig.Provider.Live);
        rig.Service.Tick(rig.Provider.Live); Assert.Single(rig.Control.Software);
        rig.Provider.Temperature = 79; rig.Provider.Live.Refresh(); rig.Service.Tick(rig.Provider.Live); Assert.Single(rig.Control.Software);
        rig.Provider.Temperature = 70; rig.Provider.Live.Refresh(); rig.Service.Tick(rig.Provider.Live); Assert.Equal(2, rig.Control.Software.Count);
    }

    [Theory]
    [InlineData("disable-all")] [InlineData("disable-row")] [InlineData("detach")] [InlineData("gate-off")] [InlineData("release")]
    public void ControlNotificationsCannotReacquireOwnershipAfterRevocationOrExplicitTransfer(string mode)
    {
        using var rig = new Fixture(); bool handled = false;
        rig.Fan.PropertyChanged += (_, e) =>
        {
            if (handled || e.PropertyName != nameof(FanControlRow.IsManual) || !rig.Fan.IsManual) return;
            handled = true;
            switch (mode)
            {
                case "disable-all": rig.Service.DisableAll(); break;
                case "disable-row": rig.Curve.Enabled = false; break;
                case "detach": rig.Service.Attach([]); break;
                case "gate-off": rig.Settings.AdvancedDiagnosticsEnabled = false; break;
                case "release": rig.Service.ReleaseFor(rig.Fan); Assert.True(rig.Fan.ApplyManual(66)); break;
            }
        };
        rig.Service.Tick(rig.Provider.Live); Assert.True(handled);
        rig.Service.Tick(rig.Provider.Live); rig.Service.DisableAll();
        if (mode == "release")
        {
            Assert.True(rig.Fan.IsManual); Assert.Equal(0, rig.Control.DefaultCalls);
            Assert.Equal(2, rig.Control.Software.Count); Assert.Equal(66f, rig.Control.Software[^1]);
        }
        else
        {
            Assert.False(rig.Fan.IsManual); Assert.Equal(1, rig.Control.DefaultCalls); Assert.Single(rig.Control.Software);
        }
    }

    [Fact]
    public void ReentrantTickDuringTheControlNotificationDoesNotStartAnotherManualWrite()
    {
        using var rig = new Fixture(); int notifications = 0;
        rig.Fan.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(FanControlRow.IsManual) || !rig.Fan.IsManual) return;
            notifications++; rig.Service.Tick(rig.Provider.Live);
        };
        rig.Service.Tick(rig.Provider.Live);
        Assert.Equal(1, notifications); Assert.Single(rig.Control.Software); Assert.Equal(0, rig.Control.DefaultCalls);
        Assert.True(rig.Fan.IsManual);
    }

    [Theory]
    [InlineData(double.NaN)] [InlineData(double.PositiveInfinity)] [InlineData(double.NegativeInfinity)]
    public void NonFiniteCurveEditsCannotReplaceValidConfiguration(double invalid)
    {
        var point = new FanCurvePoint(60, 55); var curve = new FanCurve(); curve.LoadPreset(1); int changed = 0;
        curve.Changed += () => changed++;
        point.TempC = invalid; point.Percent = invalid; curve.Hysteresis = invalid;
        Assert.Equal(60, point.TempC); Assert.Equal(55, point.Percent); Assert.Equal(3, curve.Hysteresis); Assert.Equal(0, changed);
        Assert.Throws<ArgumentOutOfRangeException>(() => new FanCurvePoint(invalid, 50));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FanCurvePoint(50, invalid));
        Assert.True(double.IsNaN(curve.Evaluate(invalid)));
        Assert.Equal(FanCurve.TempMin, new FanCurvePoint().TempC);
    }

    [Theory]
    [InlineData("temperature")] [InlineData("percent")] [InlineData("empty")]
    public void InvalidPointReplacementLeavesThePreviousCurveIntact(string mode)
    {
        var curve = new FanCurve(); curve.LoadPreset(1); var original = curve.Points.ToArray(); int changed = 0;
        curve.Changed += () => changed++;
        (double T, double P)[] bad = mode == "empty" ? []
            : mode == "temperature" ? [(30, 20), (double.NaN, 100)] : [(30, 20), (90, double.PositiveInfinity)];
        Assert.Throws<ArgumentException>(() => curve.SetPoints(bad));
        Assert.Equal(original, curve.Points.ToArray()); Assert.Equal(0, changed);
    }

    [Theory]
    [InlineData(-1)] [InlineData(3)] [InlineData(int.MaxValue)]
    public void InvalidSourceEnumCannotBreakTheSourceLabel(int invalid)
    {
        var curve = new FanCurve { Source = FanCurveSource.Gpu }; curve.Source = (FanCurveSource)invalid;
        Assert.Equal(FanCurveSource.Gpu, curve.Source); Assert.Equal(FanCurve.SourceNames[1], curve.SourceText);
    }

    [Theory]
    [InlineData(double.NaN)] [InlineData(double.PositiveInfinity)] [InlineData(double.NegativeInfinity)]
    public void NonFiniteManualRequestsNeverReachTheControl(double invalid)
    {
        using var rig = new Fixture(); rig.Fan.SetPoint = 66; rig.Fan.SetPoint = invalid;
        Assert.Equal(66, rig.Fan.SetPoint); Assert.False(rig.Fan.ApplyManual(invalid)); Assert.Empty(rig.Control.Software);
        Assert.False(rig.Fan.IsControlModeKnown); Assert.Contains("未確認", rig.Fan.ModeText);
        Assert.Contains("有限", rig.Fan.ControlError); Assert.False(Assert.Single(WriteGate.Session).Succeeded);
    }

    [Theory]
    [InlineData(float.NaN, 100f)] [InlineData(0f, float.NaN)]
    [InlineData(float.PositiveInfinity, 100f)] [InlineData(0f, float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity, 100f)] [InlineData(-1f, 100f)]
    [InlineData(0f, 101f)] [InlineData(80f, 20f)]
    public void InvalidNativeRangesRejectManualWritesWithoutInventingAControlMode(float min, float max)
    {
        using var rig = new Fixture(); rig.Control.Minimum = min; rig.Control.Maximum = max;
        Assert.False(rig.Fan.ApplyManual(50)); Assert.Empty(rig.Control.Software); Assert.Equal(0, rig.Control.DefaultCalls);
        Assert.Contains("範圍無效", rig.Fan.ControlError); Assert.False(rig.Fan.IsControlModeKnown);
    }

    [Fact]
    public void ThrowingNativeRangeGetterIsARejectionBeforeAnyOutputWrite()
    {
        using var rig = new Fixture(); rig.Control.FailRange = true;
        Assert.False(rig.Fan.ApplyManual(50)); Assert.Empty(rig.Control.Software);
        Assert.Contains("範圍讀取失敗", rig.Fan.ControlError); Assert.Equal(0, rig.Control.DefaultCalls);
    }

    [Fact]
    public void RevocationDuringRangeReadRejectsTheNativeWriteAtItsBoundary()
    {
        using var rig = new Fixture(); rig.Control.AfterRange = () => rig.Settings.AdvancedDiagnosticsEnabled = false;
        Assert.False(rig.Fan.ApplyManual(50)); Assert.Empty(rig.Control.Software); Assert.Equal(0, rig.Control.DefaultCalls);
        Assert.Contains("已撤回", rig.Fan.ControlError); Assert.False(HardwareOperationGate.CanWriteHardware);
    }

    [Theory]
    [InlineData(30f, 80f, -10d, 30f)] [InlineData(30f, 80f, 1000d, 80f)]
    [InlineData(50f, 50f, 0d, 50f)] [InlineData(0f, 100f, 0d, 0f)]
    public void FiniteRequestsRespectTheControllersInclusiveRange(float min, float max, double requested, float expected)
    {
        using var rig = new Fixture(); rig.Control.Minimum = min; rig.Control.Maximum = max;
        Assert.True(rig.Fan.ApplyManual(requested)); Assert.Equal(expected, Assert.Single(rig.Control.Software));
        Assert.True(rig.Fan.IsControlModeKnown); Assert.True(rig.Fan.IsManual); Assert.Empty(rig.Fan.ControlError);
    }

    [Theory]
    [InlineData("nan")] [InlineData("floor")] [InlineData("inverted")] [InlineData("throw")]
    public void InvalidatedControllerRangeRestoresOwnedFanEvenWhenTheTargetIsUnchanged(string mode)
    {
        using var rig = new Fixture(); rig.Service.Tick(rig.Provider.Live);
        switch (mode)
        {
            case "nan": rig.Control.Minimum = float.NaN; break;
            case "floor": rig.Control.Maximum = 10; break;
            case "inverted": rig.Control.Minimum = 80; rig.Control.Maximum = 30; break;
            case "throw": rig.Control.FailRange = true; break;
        }
        rig.Service.Tick(rig.Provider.Live);
        Assert.Single(rig.Control.Software); Assert.Equal(1, rig.Control.DefaultCalls); Assert.False(rig.Fan.IsManual);
        Assert.Contains("手動輸出失敗", rig.Service.StatusText);
        rig.Control.Minimum = 0; rig.Control.Maximum = 100; rig.Control.FailRange = false;
        rig.Service.Tick(rig.Provider.Live); Assert.True(rig.Fan.IsManual); Assert.Equal(2, rig.Control.Software.Count);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void MinimumOutputCannotBeClampedBelowTwentyWithoutExplicitStopPermission(bool allowStop)
    {
        using var rig = new Fixture(); rig.Control.Maximum = 10; rig.Curve.SetPoints([(20, 0), (100, 0)]);
        rig.Service.AllowStop = allowStop; rig.Service.Tick(rig.Provider.Live);
        if (allowStop) Assert.Equal(0f, Assert.Single(rig.Control.Software));
        else { Assert.Empty(rig.Control.Software); Assert.Contains("最低輸出", rig.Fan.ControlError); }
    }

    [Theory]
    [InlineData("software")] [InlineData("default")]
    public void NativeCommandFailureMarksTheModeUnknownUntilAnotherCommandSucceeds(string operation)
    {
        using var rig = new Fixture(); Assert.True(rig.Fan.ApplyManual(55));
        if (operation == "software")
        {
            rig.Control.FailSoftware = true; Assert.Throws<IOException>(() => rig.Fan.ApplyManual(60));
        }
        else
        {
            rig.Control.FailDefault = true; Assert.Throws<IOException>(rig.Fan.RestoreAuto);
        }
        Assert.False(rig.Fan.IsControlModeKnown); Assert.Contains("未確認", rig.Fan.ModeText); Assert.Contains("IOException", rig.Fan.ControlError);
        rig.Control.FailSoftware = false; rig.Control.FailDefault = false; rig.Fan.RestoreAuto();
        Assert.True(rig.Fan.IsControlModeKnown); Assert.False(rig.Fan.IsManual); Assert.Empty(rig.Fan.ControlError);
    }

    [Theory]
    [InlineData("source")] [InlineData("mismatch")] [InlineData("short")] [InlineData("missing")]
    public void InvalidPersistedCurveCannotSilentlyEnableAFallbackOutput(string mode)
    {
        using var rig = new Fixture();
        var payload = new { AllowStop = true, Curves = new[] { new { Key = rig.Curve.Key, On = true,
            Src = mode == "source" ? 99 : 1, Hys = 3,
            T = mode == "missing" ? null : mode == "short" ? new double[] { 30 } : [30, 90],
            P = mode == "mismatch" ? new double[] { 20, 50, 100 } : new double[] { 20, 100 } } } };
        File.WriteAllText(Path.Combine(rig.Folder, "fancurves.json"), JsonSerializer.Serialize(payload));
        var restored = new FanCurveService(rig.Folder); restored.Attach([rig.Fan]); restored.Tick(rig.Provider.Live);
        Assert.False(Assert.Single(restored.Curves).Enabled); Assert.Empty(rig.Control.Software); Assert.Equal(0, rig.Control.DefaultCalls);
    }

    [Fact]
    public void ClampedCurveTargetsAreCachedWithoutRepeatedUnchangedWrites()
    {
        using var rig = new Fixture(); rig.Control.Minimum = 60; rig.Control.Maximum = 80; rig.Curve.Hysteresis = 0;
        rig.Service.Tick(rig.Provider.Live); rig.Service.Tick(rig.Provider.Live);
        Assert.Equal(60f, Assert.Single(rig.Control.Software));
    }

    [Fact]
    public void ModeKnownNotificationCannotOverwriteAnInnerSuccessfulRestore()
    {
        using var rig = new Fixture(); bool restored = false;
        rig.Fan.PropertyChanged += (_, e) =>
        {
            if (restored || e.PropertyName != nameof(FanControlRow.IsControlModeKnown) || !rig.Fan.IsManual) return;
            restored = true; rig.Service.DisableAll();
        };
        rig.Service.Tick(rig.Provider.Live); Assert.True(restored); Assert.False(rig.Fan.IsManual);
        Assert.True(rig.Fan.IsControlModeKnown); Assert.Single(rig.Control.Software); Assert.Equal(1, rig.Control.DefaultCalls);
        rig.Service.Tick(rig.Provider.Live); Assert.Equal(1, rig.Control.DefaultCalls); Assert.False(rig.Fan.IsManual);
    }

    [Theory]
    [InlineData(FanCurveSource.Cpu, false)] [InlineData(FanCurveSource.Hotter, true)]
    public void SourceSelectionRetainsOnlyTheExplicitHotterSingleSourceFallback(FanCurveSource source, bool writes)
    {
        using var rig = new Fixture(); rig.Curve.Source = source; rig.Service.Tick(rig.Provider.Live);
        Assert.Equal(writes ? 1 : 0, rig.Control.Software.Count);
        if (!writes) Assert.True(double.IsNaN(rig.Curve.LiveTempC));
    }

    [Theory]
    [InlineData(false, 20f)] [InlineData(true, 0f)]
    public void ExplicitManualActionTransfersOwnershipOnlyAfterSuccessAndKeepsTheFloor(bool allowLow, float expected)
    {
        using var rig = new Fixture();
        Assert.True(rig.Service.TryApplyManualFor(rig.Fan, 0, allowLow));
        Assert.False(rig.Curve.Enabled); Assert.True(rig.Fan.IsManual); Assert.Equal(expected, Assert.Single(rig.Control.Software));
        Assert.Equal(expected, rig.Fan.SetPoint); Assert.Contains("命令已送出", rig.Service.ActionStatusText);
        rig.Service.Tick(null); rig.Service.DisableAll(); Assert.Equal(0, rig.Control.DefaultCalls);
    }

    [Theory]
    [InlineData("gate")] [InlineData("range")] [InlineData("nonfinite")]
    public void RejectedExplicitManualActionRestoresPreviouslyOwnedControlAndExplainsTheFailure(string state)
    {
        using var rig = new Fixture(); rig.Service.Tick(rig.Provider.Live);
        if (state == "gate") rig.Settings.AdvancedDiagnosticsEnabled = false;
        if (state == "range") rig.Control.Maximum = 10;
        Assert.False(rig.Service.TryApplyManualFor(rig.Fan, state == "nonfinite" ? double.NaN : 60, false));
        Assert.Single(rig.Control.Software); Assert.Equal(1, rig.Control.DefaultCalls); Assert.False(rig.Fan.IsManual);
        Assert.False(rig.Curve.Enabled); Assert.Contains("重試", rig.Service.ActionStatusText);
    }

    [Fact]
    public void PartialManualActionExceptionKeepsFailedRestorationForTheNextTick()
    {
        using var rig = new Fixture(); rig.Control.FailSoftware = true; rig.Control.FailDefault = true;
        Assert.False(rig.Service.TryApplyManualFor(rig.Fan, 60, false));
        Assert.Single(rig.Control.Software); Assert.Equal(1, rig.Control.DefaultCalls); Assert.False(rig.Fan.IsControlModeKnown);
        Assert.Contains("IOException", rig.Service.ActionStatusText); Assert.Contains("未確認", rig.Service.ActionStatusText);
        rig.Service.Tick(rig.Provider.Live); Assert.Equal(2, rig.Control.DefaultCalls); Assert.Single(rig.Control.Software);
        rig.Control.FailDefault = false; rig.Service.Tick(null); Assert.Equal(3, rig.Control.DefaultCalls); Assert.False(rig.Fan.IsManual);
    }

    [Fact]
    public void ExistingRestoreDebtMustRecoverBeforeAnotherExplicitManualCommand()
    {
        using var rig = new Fixture(); rig.Service.Tick(rig.Provider.Live); rig.Control.FailDefault = true;
        rig.Service.Tick(null); Assert.Equal(1, rig.Control.DefaultCalls);
        Assert.False(rig.Service.TryApplyManualFor(rig.Fan, 60, false));
        Assert.Equal(2, rig.Control.DefaultCalls); Assert.Single(rig.Control.Software);
        rig.Control.FailDefault = false; Assert.True(rig.Service.TryApplyManualFor(rig.Fan, 60, false));
        Assert.Equal(3, rig.Control.DefaultCalls); Assert.Equal(2, rig.Control.Software.Count); Assert.True(rig.Fan.IsManual);
        rig.Service.Tick(null); Assert.Equal(3, rig.Control.DefaultCalls);
    }

    [Fact]
    public void ExplicitSingleRestoreRecordsFailureAndSupportsAnImmediateRetry()
    {
        using var rig = new Fixture(); rig.Control.FailDefault = true;
        Assert.False(rig.Service.TryRestoreAutoFor(rig.Fan)); Assert.Equal(1, rig.Control.DefaultCalls);
        Assert.Contains("失敗", rig.Service.ActionStatusText); Assert.False(rig.Curve.Enabled);
        rig.Control.FailDefault = false; Assert.True(rig.Service.TryRestoreAutoFor(rig.Fan));
        Assert.Equal(2, rig.Control.DefaultCalls); Assert.Contains("命令已送出", rig.Service.ActionStatusText);
        Assert.False(rig.Fan.IsManual); Assert.True(rig.Fan.IsControlModeKnown);
        rig.Service.Tick(null); Assert.Equal(2, rig.Control.DefaultCalls);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void RestoreAllAttemptsEveryAttachedFanOnceAndReportsPartialFailure(bool failSecond)
    {
        using var rig = new Fixture();
        var native = DispatchProxy.Create<IControl, FanProxy>(); var other = (FanProxy)(object)native; other.FailDefault = failSecond;
        var fan = new FanControlRow("Injected second", native, DispatchProxy.Create<ISensor, FanProxy>(), null, 1);
        rig.Service.Attach([rig.Fan, fan]); rig.Settings.AdvancedDiagnosticsEnabled = false;
        Assert.Equal(!failSecond, rig.Service.RestoreAllToAuto());
        Assert.Equal(1, rig.Control.DefaultCalls); Assert.Equal(1, other.DefaultCalls);
        Assert.Empty(rig.Control.Software); Assert.Empty(other.Software); Assert.All(rig.Service.Curves, c => Assert.False(c.Enabled));
        if (failSecond) Assert.Contains("1 顆自動還原失敗", rig.Service.ActionStatusText);
        other.FailDefault = false; rig.Service.Tick(null);
        Assert.Equal(1, rig.Control.DefaultCalls); Assert.Equal(failSecond ? 2 : 1, other.DefaultCalls);
    }

    [Fact]
    public void StaleActionCannotOperateOnADetachedUnownedFan()
    {
        using var rig = new Fixture(); rig.Service.Attach([]);
        Assert.False(rig.Service.TryApplyManualFor(rig.Fan, 50, false)); Assert.False(rig.Service.TryRestoreAutoFor(rig.Fan));
        Assert.Empty(rig.Control.Software); Assert.Equal(0, rig.Control.DefaultCalls); Assert.Contains("綁定已變更", rig.Service.ActionStatusText);
    }

    [Fact]
    public void ExplicitActionsRejectReentryAndDoNotLoseTheOuterManualTransfer()
    {
        using var rig = new Fixture(); int calls = 0;
        rig.Fan.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(FanControlRow.IsManual) || !rig.Fan.IsManual) return;
            calls++; Assert.False(rig.Service.TryApplyManualFor(rig.Fan, 90, false));
            Assert.False(rig.Service.TryRestoreAutoFor(rig.Fan)); Assert.False(rig.Service.RestoreAllToAuto());
            rig.Service.Tick(rig.Provider.Live);
        };
        Assert.True(rig.Service.TryApplyManualFor(rig.Fan, 55, false));
        Assert.Equal(1, calls); Assert.Equal(55f, Assert.Single(rig.Control.Software)); Assert.Equal(0, rig.Control.DefaultCalls);
        rig.Service.Tick(null); Assert.True(rig.Fan.IsManual);
    }

    [Theory]
    [InlineData("apply")] [InlineData("restore")] [InlineData("restore-all")] [InlineData("gate")]
    public void ActualFanPageHandlersExposeFailuresAndAllowExplicitRecovery(string action) => OnFanSta(() =>
    {
        using var rig = new Fixture(); var page = new FanControlView(); page.BindControlService(rig.Service);
        rig.Fan.SetPoint = 60; rig.Control.FailSoftware = action == "apply"; rig.Control.FailDefault = action is "apply" or "restore" or "restore-all";
        if (action == "gate") rig.Settings.AdvancedDiagnosticsEnabled = false;
        var button = new Button { Tag = rig.Fan };
        string handler = action == "restore" ? "Restore_Click" : action == "restore-all" ? "RestoreAll_Click" : "Apply_Click";
        InvokeFanHandler(page, handler, button);
        var status = (TextBlock)page.FindName("ActionStatus");
        Assert.Equal(rig.Service.ActionStatusText, status.Text); Assert.Contains(action == "gate" ? "未啟用" : "失敗", status.Text);
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(status));
        rig.Control.FailSoftware = false; rig.Control.FailDefault = false;
        InvokeFanHandler(page, "Restore_Click", button);
        Assert.Contains("命令已送出", status.Text); Assert.False(rig.Fan.IsManual); Assert.True(rig.Fan.IsControlModeKnown);
        page.BindControlService(null);
    });

    [Fact]
    public void ActualFanTemplateShowsTheBoundControlErrorNearItsActionButtons() => OnFanSta(() =>
    {
        using var rig = new Fixture(); var page = new FanControlView(); page.BindControlService(rig.Service);
        var list = (ItemsControl)page.FindName("FanList");
        var content = (FrameworkElement)list.ItemTemplate.LoadContent(); content.DataContext = rig.Curve;
        var host = new Grid(); host.Resources.MergedDictionaries.Add(new ResourceDictionary
        { Source = new Uri("pack://application:,,,/XinSpect;component/Themes/Theme.xaml") });
        host.Children.Add(content); ArrangeFan(host);
        var error = Assert.Single(FanDescendants(content).OfType<TextBlock>(), x => BindingOperations.GetBinding(x, TextBlock.TextProperty)?.Path?.Path == "Fan.ControlError");
        Assert.Empty(error.Text); Assert.False(rig.Fan.ApplyManual(double.NaN)); ArrangeFan(host);
        Assert.Equal(rig.Fan.ControlError, error.Text); Assert.Contains("有限", error.Text);
        Assert.Equal(TextWrapping.Wrap, error.TextWrapping); Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(error));
        Assert.True(rig.Service.TryRestoreAutoFor(rig.Fan)); ArrangeFan(host); Assert.Empty(error.Text);
        page.BindControlService(null);
    });

    [Fact]
    public void FanPageWithoutAControlServiceCannotFallThroughToNativeWrites() => OnFanSta(() =>
    {
        using var rig = new Fixture(); var page = new FanControlView(); var button = new Button { Tag = rig.Fan };
        foreach (string handler in new[] { "Apply_Click", "Restore_Click", "RestoreAll_Click" }) InvokeFanHandler(page, handler, button);
        Assert.Empty(rig.Control.Software); Assert.Equal(0, rig.Control.DefaultCalls);
        Assert.Contains("尚未就緒", ((TextBlock)page.FindName("ActionStatus")).Text);
    });

    [Fact]
    public void FanPageRebindingDetachesTheOldServicesStatusNotifications() => OnFanSta(() =>
    {
        using var first = new Fixture(); using var second = new Fixture(); var page = new FanControlView();
        page.BindControlService(first.Service); page.BindControlService(second.Service);
        Assert.True(first.Service.RestoreAllToAuto());
        Assert.Empty(((TextBlock)page.FindName("ActionStatus")).Text);
        Assert.True(second.Service.RestoreAllToAuto());
        Assert.Equal(second.Service.ActionStatusText, ((TextBlock)page.FindName("ActionStatus")).Text);
        page.BindControlService(null);
    });

    private static void InvokeFanHandler(FanControlView page, string method, Button button)
        => typeof(FanControlView).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(page, [button, new RoutedEventArgs()]);

    private static IEnumerable<DependencyObject> FanDescendants(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in FanDescendants(VisualTreeHelper.GetChild(root, i))) yield return child;
    }

    private static void ArrangeFan(FrameworkElement root)
    {
        root.Measure(new Size(1400, 2000)); root.Arrange(new Rect(0, 0, 1400, 2000)); root.UpdateLayout();
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    private static void OnFanSta(Action body)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { WpfEnv.Ensure(); body(); } catch (Exception ex) { error = ex; } }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Injected fan action/binding test exceeded30 seconds.");
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }

    [Fact]
    public void BoundFanReadingsUsePublishedEvidenceWithoutReadingPendingProviderCaches()
    {
        using var provider = new FanProvider(); var row = provider.Live.FanControls[0];
        Assert.Equal(50, row.CurrentPercent); Assert.Equal(1200, row.Rpm); Assert.Equal("50 %", row.CurrentText);
        provider.Percent = 80; provider.Speed = 2200; provider.Live.Poll(); int reads = provider.ValueReads;
        provider.Live.FanControlsVisible = true; row.Tick();
        Assert.Equal(50, row.CurrentPercent); Assert.Equal(1200, row.Rpm); Assert.Equal(reads, provider.ValueReads);
        provider.Live.Publish(); Assert.Equal(80, row.CurrentPercent); Assert.Equal(2200, row.Rpm); Assert.Equal(reads, provider.ValueReads);
    }

    [Theory]
    [InlineData("failed")] [InlineData("stale")] [InlineData("future")] [InlineData("disposed")]
    [InlineData("missing-id")] [InlineData("duplicate-id")] [InlineData("ambiguous-role")]
    public void BoundFanReadingsRejectUnavailableOrAmbiguousEvidence(string state)
    {
        using var provider = new FanProvider(state); var row = provider.Live.FanControls[0];
        if (state == "failed") { provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations(); }
        if (state == "stale") provider.Now += Stopwatch.Frequency * 31;
        if (state == "future") provider.Now--;
        if (state == "disposed") provider.Live.Dispose();
        Assert.True(double.IsNaN(row.CurrentPercent)); Assert.Null(row.Rpm); Assert.Equal("—", row.CurrentText); Assert.Equal("—", row.RpmText);
    }

    [Theory]
    [InlineData(null, 1000f, null, 1000d)] [InlineData(float.NaN, 1000f, null, 1000d)]
    [InlineData(-1f, 1000f, null, 1000d)] [InlineData(101f, 1000f, null, 1000d)]
    [InlineData(40f, null, 40d, null)] [InlineData(40f, float.PositiveInfinity, 40d, null)]
    [InlineData(40f, -1f, 40d, null)] [InlineData(40f, 30001f, 40d, null)]
    [InlineData(0f, 0f, 0d, 0d)] [InlineData(100f, 30000f, 100d, 30000d)]
    public void FanFieldsKeepRealZeroAndRejectOnlyTheirOwnInvalidValues(float? output, float? speed, double? expectedOutput, double? expectedSpeed)
    {
        using var provider = new FanProvider(); provider.Percent = output; provider.Speed = speed; provider.Live.Refresh();
        var row = provider.Live.FanControls[0]; Assert.Equal(expectedSpeed, row.Rpm);
        if (expectedOutput is double percent) Assert.Equal(percent, row.CurrentPercent); else Assert.True(double.IsNaN(row.CurrentPercent));
    }

    [Theory]
    [InlineData("mismatch", false)] [InlineData("duplicate-rpm", false)] [InlineData("duplicate-control", false)]
    [InlineData("unnumbered-mismatch", false)] [InlineData("unnumbered-exact", true)]
    [InlineData("multiple-index", false)] [InlineData("overflow-index", false)] [InlineData("cross-node-only", false)]
    public void RpmPairingRequiresAUniqueLocalChannelInsteadOfTheFirstFan(string shape, bool paired)
    {
        using var provider = new FanProvider(shape); var row = provider.Live.FanControls[0];
        Assert.Equal(paired ? 1200d : (double?)null, row.Rpm);
        Assert.Equal(paired ? "1200 RPM" : "—", row.RpmText);
    }

    [Fact]
    public void FanRowsWithEqualChannelLabelsOnDifferentHardwareKeepTheirOwnDeviceEvidence()
    {
        using var provider = new FanProvider("two-devices");
        Assert.Equal(2, provider.Live.FanControls.Count);
        Assert.Equal(1200, provider.Live.FanControls[0].Rpm); Assert.Equal(2400, provider.Live.FanControls[1].Rpm);
        provider.Percent = 0; provider.Speed = 0; provider.Live.Refresh();
        Assert.Equal(0, provider.Live.FanControls[0].Rpm); Assert.Equal(2400, provider.Live.FanControls[1].Rpm);
    }

    [Fact]
    public void FailedAndExpiredFanPublicationsNotifyAndRecoverWithoutRebuildingTheRow()
    {
        using var provider = new FanProvider(); var row = provider.Live.FanControls[0]; var changed = new HashSet<string?>();
        row.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations();
        Assert.Equal("—", row.CurrentText); Assert.Equal("—", row.RpmText);
        Assert.Contains(nameof(FanControlRow.CurrentPercent), changed); Assert.Contains(nameof(FanControlRow.RpmText), changed);
        provider.Fail = false; provider.Percent = 0; provider.Speed = 0; provider.Live.Refresh();
        Assert.Same(row, provider.Live.FanControls[0]); Assert.Equal("0 %", row.CurrentText); Assert.Equal("0 RPM", row.RpmText);
        changed.Clear(); provider.Now += Stopwatch.Frequency * 31; provider.Live.PublishSensorObservations();
        Assert.Equal("—", row.CurrentText); Assert.Null(row.Rpm); Assert.Contains(nameof(FanControlRow.Rpm), changed);
        provider.Live.Refresh(); Assert.Equal("0 RPM", row.RpmText);
    }

    [Fact]
    public void ReentrantFanPublicationCannotWriteAnOlderRawCacheOverNewerEvidence()
    {
        using var provider = new FanProvider(); var row = provider.Live.FanControls[0]; bool reentered = false;
        row.PropertyChanged += (_, e) =>
        {
            if (reentered || e.PropertyName != nameof(FanControlRow.CurrentPercent)) return;
            reentered = true; provider.Percent = 90; provider.Speed = 2500; provider.Live.Refresh();
        };
        provider.Live.Publish(); Assert.True(reentered); Assert.Equal("90 %", row.CurrentText); Assert.Equal("2500 RPM", row.RpmText);
    }

    [Fact]
    public void StandaloneFanRowsKeepTheirExplicitTickAndSetpointContract()
    {
        using var rig = new Fixture(); Assert.True(double.IsNaN(rig.Fan.CurrentPercent));
        rig.Fan.Tick(); Assert.Equal("50 %", rig.Fan.CurrentText); Assert.Null(rig.Fan.Rpm);
        Assert.Equal(50, rig.Fan.SetPoint);
    }

    [Fact]
    public void PublishedFanReadingsDoNotOverwriteTheUsersSeparateManualTarget()
    {
        using var provider = new FanProvider(); var row = provider.Live.FanControls[0]; row.SetPoint = 66;
        provider.Percent = 0; provider.Live.Refresh(); Assert.Equal(0, row.CurrentPercent); Assert.Equal(66, row.SetPoint);
        provider.Percent = 90; provider.Live.Refresh(); Assert.Equal(90, row.CurrentPercent); Assert.Equal(66, row.SetPoint);
    }

    [Fact]
    public void ActualFanTemplateShowsPublishedValuesThenClearsFailedAndExpiredReadings() => OnFanSta(() =>
    {
        using var provider = new FanProvider(); var row = provider.Live.FanControls[0];
        var curve = new FanCurve { Fan = row }; var page = new FanControlView();
        var content = (FrameworkElement)((ItemsControl)page.FindName("FanList")).ItemTemplate.LoadContent(); content.DataContext = curve;
        var host = new Grid(); host.Resources.MergedDictionaries.Add(new ResourceDictionary
        { Source = new Uri("pack://application:,,,/XinSpect;component/Themes/Theme.xaml") }); host.Children.Add(content); ArrangeFan(host);
        TextBlock Bound(string path) => Assert.Single(FanDescendants(content).OfType<TextBlock>(), x => BindingOperations.GetBinding(x, TextBlock.TextProperty)?.Path?.Path == path);
        Assert.Equal("50 %", Bound("Fan.CurrentText").Text); Assert.Equal("1200 RPM", Bound("Fan.RpmText").Text);
        provider.Fail = true; Assert.Throws<InvalidOperationException>(provider.Live.Poll); provider.Live.PublishSensorObservations(); ArrangeFan(host);
        Assert.Equal("—", Bound("Fan.CurrentText").Text); Assert.Equal("—", Bound("Fan.RpmText").Text);
        provider.Fail = false; provider.Percent = 0; provider.Speed = 0; provider.Live.Refresh(); ArrangeFan(host);
        Assert.Equal("0 %", Bound("Fan.CurrentText").Text); Assert.Equal("0 RPM", Bound("Fan.RpmText").Text);
        provider.Now += Stopwatch.Frequency * 31; provider.Live.PublishSensorObservations(); ArrangeFan(host);
        Assert.Equal("—", Bound("Fan.CurrentText").Text); Assert.Equal("—", Bound("Fan.RpmText").Text);
    });

    private sealed class FanProvider : IDisposable
    {
        public float? Percent = 50, Speed = 1200;
        public long Now = Stopwatch.Frequency * 10;
        public int ValueReads;
        public bool Fail;
        public SensorService Live { get; }
        public FanProvider(string shape = "")
        {
            ISensor Sensor(int device, string name, SensorType type, int index, Func<float?> value)
            {
                IControl? native = type == SensorType.Control ? DispatchProxy.Create<IControl, FanProxy>() : null;
                return Fake<ISensor>((method, _) => method.Name switch
                {
                    "get_Name" => name, "get_SensorType" => type, "get_Control" => native,
                    "get_Identifier" => shape == "missing-id" ? null : new Identifier("injected-board", device.ToString(), type.ToString(), index.ToString()),
                    "get_Value" => Read(value), _ => null,
                });
            }
            float? Read(Func<float?> get) { ValueReads++; return get(); }
            string controlName = shape == "unnumbered-exact" ? "Pump" : shape == "unnumbered-mismatch" ? "PWM"
                : shape == "multiple-index" ? "PWM #2 #3" : shape == "overflow-index" ? "Fan #999999999999999999999" : "Control #2";
            string rpmName = shape == "unnumbered-exact" ? "Pump" : shape == "unnumbered-mismatch" ? "Fan"
                : shape == "multiple-index" || shape == "overflow-index" ? controlName : shape == "mismatch" ? "Fan #1" : "Fan #2";
            var sensors = new List<ISensor> { Sensor(0, controlName, SensorType.Control, 0, () => Percent) };
            if (shape != "cross-node-only") sensors.Add(Sensor(0, rpmName, SensorType.Fan, 0, () => Speed));
            if (shape == "duplicate-rpm") sensors.Add(Sensor(0, "Chassis #2", SensorType.Fan, 1, () => 2300));
            if (shape == "duplicate-control") sensors.Add(Sensor(0, "PWM #2", SensorType.Control, 1, () => Percent));
            if (shape == "ambiguous-role") sensors.Add(Sensor(0, controlName, SensorType.Control, 1, () => Percent));
            if (shape == "duplicate-id") sensors.AddRange(sensors.ToArray());
            IHardware Hardware(int device, ISensor[] channels) => Fake<IHardware>((method, _) => method.Name switch
            {
                "get_Name" => "Injected board " + device, "get_HardwareType" => HardwareType.Motherboard,
                "get_Identifier" => new Identifier("injected-board", device.ToString()), "get_Sensors" => channels,
                "get_SubHardware" => Array.Empty<IHardware>(), "Update" => Run(() => { if (Fail) throw new InvalidOperationException("Injected fan poll failure"); }), _ => null,
            });
            var devices = new List<IHardware> { Hardware(0, sensors.ToArray()) };
            if (shape is "two-devices" or "cross-node-only")
            {
                var channels = new List<ISensor> { Sensor(1, "Fan #2", SensorType.Fan, 0, () => 2400) };
                if (shape == "two-devices") channels.Add(Sensor(1, "Control #2", SensorType.Control, 0, () => 70));
                devices.Add(Hardware(1, channels.ToArray()));
            }
            IComputer computer = null!;
            computer = Fake<IComputer>((method, args) => method.Name switch
            {
                "get_Hardware" => devices.ToArray(),
                "Accept" => Run(() => ((IVisitor)args![0]!).VisitComputer(computer)),
                "Traverse" => Run(() => { foreach (var hardware in devices) ((IVisitor)args![0]!).VisitHardware(hardware); }), _ => null,
            });
            Live = new SensorService(computer, () => { }, () => { }, () => Now);
        }
        private static T Fake<T>(Func<MethodInfo, object?[]?, object?> handler) where T : class
        {
            var proxy = DispatchProxy.Create<T, SensorObservationTests.ObservationProxy>();
            ((SensorObservationTests.ObservationProxy)(object)proxy).Handler = handler; return proxy;
        }
        private static object? Run(Action action) { action(); return null; }
        public void Dispose() => Live.Dispose();
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "XinSpectFakeFan_" + Guid.NewGuid().ToString("N"));
        public readonly SettingsService Settings = new(loadFromDisk: false) { AdvancedDiagnosticsEnabled = true, HighRiskHardwareOperationsEnabled = true };
        public readonly SensorObservationTests.DiagnosticGpuProvider Provider = new();
        public readonly FanCurveService Service;
        public readonly FanControlRow Fan;
        public readonly FanProxy Control;
        public string Folder => _folder;
        public FanCurve Curve => Assert.Single(Service.Curves);
        public Fixture()
        {
            HardwareOperationGate.Bind(Settings); WriteGate.Reset();
            var control = DispatchProxy.Create<IControl, FanProxy>(); Control = (FanProxy)(object)control;
            var sensor = DispatchProxy.Create<ISensor, FanProxy>();
            Fan = new FanControlRow("Injected board", control, sensor, null, 0);
            Service = new FanCurveService(_folder); Service.Attach([Fan]); Curve.Source = FanCurveSource.Gpu; Curve.Enabled = true;
        }
        public void Dispose()
        {
            Control.FailDefault = false; Service.DisableAll(); Provider.Dispose();
            HardwareOperationGate.Bind(null); WriteGate.Reset();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
        }
    }

    // Both interfaces are implemented by DispatchProxy. No native controller is constructed.
    public class FanProxy : DispatchProxy
    {
        public readonly List<float> Software = [];
        public int DefaultCalls;
        public bool FailDefault, FailSoftware, FailRange;
        public float Minimum = 0, Maximum = 100;
        public Action? AfterRange;
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            switch (method!.Name)
            {
                case "get_Name": return "Injected fan"; case "get_SensorType": return SensorType.Control;
                case "get_Value": return (float?)50;
                case "get_MinSoftwareValue": if (FailRange) throw new IOException("Injected range read failure"); return Minimum;
                case "get_MaxSoftwareValue": if (FailRange) throw new IOException("Injected range read failure"); AfterRange?.Invoke(); return Maximum;
                case "SetSoftware": Software.Add((float)args![0]!); if (FailSoftware) throw new IOException("Injected partial manual failure"); return null;
                case "SetDefault": DefaultCalls++; if (FailDefault) throw new IOException("Injected default failure"); return null;
                default: return method.ReturnType == typeof(void) || !method.ReturnType.IsValueType ? null : Activator.CreateInstance(method.ReturnType);
            }
        }
    }
}

/// <summary>
/// 風扇曲線的純邏輯測試：線性內插、端點外推、排序、樣板形狀，以及服務層的落地與還原。
/// 不觸碰真實硬體（FanControlRow 需 LHM 控制器，故此處僅測不需風扇的路徑）。
/// </summary>
public sealed class FanCurveTests : IDisposable
{
    private readonly string _dir;

    public FanCurveTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "XinSpectTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { /* 暫存目錄清不掉不影響測試結果 */ }
    }

    private static FanCurve Curve(params (double T, double P)[] pts)
    {
        var c = new FanCurve { Key = "k", Name = "測試風扇" };
        c.SetPoints(pts);
        return c;
    }

    // ── 控制點 ──────────────────────────────────────────────────────────────

    [Fact]
    public void Point_ClampsAndRounds()
    {
        var p = new FanCurvePoint(12.4, 140);
        Assert.Equal(FanCurve.TempMin, p.TempC);     // 低於下限 → 夾到 20
        Assert.Equal(100, p.Percent);                // 高於 100 → 夾到 100

        p.TempC = 61.6;
        p.Percent = -8;
        Assert.Equal(62, p.TempC);                   // 四捨五入
        Assert.Equal(0, p.Percent);
    }

    [Fact]
    public void Point_LabelFollowsValues()
    {
        var p = new FanCurvePoint(50, 60);
        Assert.Equal("50 °C → 60 %", p.Label);
        p.Percent = 75;
        Assert.Equal("50 °C → 75 %", p.Label);
    }

    // ── 內插 ────────────────────────────────────────────────────────────────

    [Fact]
    public void Evaluate_InterpolatesLinearly()
    {
        var c = Curve((40, 20), (60, 60));
        Assert.Equal(20, c.Evaluate(40));
        Assert.Equal(60, c.Evaluate(60));
        Assert.Equal(40, c.Evaluate(50), 3);          // 中點
        Assert.Equal(30, c.Evaluate(45), 3);
    }

    [Fact]
    public void Evaluate_HoldsEndpointsOutsideRange()
    {
        var c = Curve((40, 20), (80, 90));
        Assert.Equal(20, c.Evaluate(20));             // 低於首點 → 首點值
        Assert.Equal(20, c.Evaluate(39));
        Assert.Equal(90, c.Evaluate(95));             // 高於末點 → 末點值
        Assert.Equal(90, c.Evaluate(100));
    }

    [Fact]
    public void Evaluate_AcceptsUnsortedInput()
    {
        var c = new FanCurve();
        c.Points.Add(new FanCurvePoint(80, 90));
        c.Points.Add(new FanCurvePoint(40, 20));      // 故意倒序加入
        Assert.Equal(20, c.Evaluate(40));
        Assert.Equal(55, c.Evaluate(60), 3);
    }

    [Fact]
    public void Evaluate_HandlesDegenerateCurves()
    {
        var empty = new FanCurve();
        Assert.Equal(0, empty.Evaluate(70));          // 無點 → 0

        var single = new FanCurve();
        single.Points.Add(new FanCurvePoint(50, 42));
        Assert.Equal(42, single.Evaluate(20));        // 單點 → 定值
        Assert.Equal(42, single.Evaluate(95));

        var vertical = new FanCurve();
        vertical.Points.Add(new FanCurvePoint(60, 30));
        vertical.Points.Add(new FanCurvePoint(60, 80));
        Assert.Equal(80, vertical.Evaluate(60));      // 同溫兩點 → 取高者，不得除以零
    }

    [Fact]
    public void SetPoints_SortsAndGuaranteesTwoPoints()
    {
        var c = Curve((70, 80), (30, 10));
        Assert.Equal(30, c.Points[0].TempC);
        Assert.Equal(70, c.Points[1].TempC);

        var one = new FanCurve();
        one.SetPoints([(50, 50)]);
        Assert.Equal(2, one.Points.Count);            // 自動補末點以保持可用
        Assert.Equal(FanCurve.TempMax, one.Points[^1].TempC);
    }

    [Fact]
    public void Sort_ReordersInPlaceAfterDrag()
    {
        var c = Curve((30, 10), (50, 40), (70, 80));
        c.Points[0].TempC = 65;                       // 把首點拖過中間點
        c.Sort();
        Assert.Equal([50, 65, 70], c.Points.Select(p => p.TempC));
    }

    // ── 樣板 ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Presets_AreMonotonicAndReachFull(int preset)
    {
        var c = new FanCurve();
        c.LoadPreset(preset);
        Assert.True(c.Points.Count >= 2);
        for (int i = 1; i < c.Points.Count; i++)
        {
            Assert.True(c.Points[i].TempC > c.Points[i - 1].TempC, "溫度須遞增");
            Assert.True(c.Points[i].Percent >= c.Points[i - 1].Percent, "輸出不得回頭");
        }
        Assert.Equal(100, c.Points[^1].Percent);       // 高溫端一律全速
    }

    [Fact]
    public void Presets_QuieterIsAlwaysLower()
    {
        var quiet = new FanCurve(); quiet.LoadPreset(0);
        var mid = new FanCurve(); mid.LoadPreset(1);
        var perf = new FanCurve(); perf.LoadPreset(2);

        foreach (double t in new double[] { 35, 50, 65, 80 })
        {
            Assert.True(quiet.Evaluate(t) < mid.Evaluate(t), $"{t} °C：靜音應低於均衡");
            Assert.True(mid.Evaluate(t) < perf.Evaluate(t), $"{t} °C：均衡應低於效能");
        }
    }

    [Fact]
    public void SourceText_MatchesIndex()
    {
        var c = new FanCurve();
        Assert.Equal(FanCurveSource.Hotter, c.Source);          // 預設兩者取較高
        c.SourceIndex = 0;
        Assert.Equal(FanCurveSource.Cpu, c.Source);
        Assert.Equal(FanCurve.SourceNames[0], c.SourceText);
        c.SourceIndex = 99;                                     // 越界不得改變狀態
        Assert.Equal(FanCurveSource.Cpu, c.Source);
    }

    [Fact]
    public void Hysteresis_ClampsToFifteen()
    {
        var c = new FanCurve { Hysteresis = 40 };
        Assert.Equal(15, c.Hysteresis);
        c.Hysteresis = -3;
        Assert.Equal(0, c.Hysteresis);
    }

    [Fact]
    public void StateText_FollowsEnabled()
    {
        var c = new FanCurve();
        Assert.Equal("未啟用", c.StateText);
        c.Enabled = true;
        Assert.Equal("曲線控制中", c.StateText);
    }

    [Fact]
    public void Changed_FiresOnPointDragAndCollectionEdit()
    {
        var c = Curve((30, 10), (70, 80));
        int hits = 0;
        c.Changed += () => hits++;

        c.Points[0].Percent = 25;
        Assert.Equal(1, hits);

        c.Points[0].Percent = 25;              // 同值不得再觸發（拖曳時避免存檔風暴）
        Assert.Equal(1, hits);

        c.Points.Add(new FanCurvePoint(50, 40));
        Assert.Equal(2, hits);

        c.Enabled = true;                      // 啟用狀態亦須落地
        Assert.Equal(3, hits);
    }

    [Fact]
    public void Changed_StopsAfterPointRemoved()
    {
        var c = Curve((30, 10), (50, 40), (70, 80));
        var removed = c.Points[1];
        int hits = 0;
        c.Changed += () => hits++;

        c.Points.Remove(removed);
        Assert.Equal(1, hits);

        removed.Percent = 99;                  // 已移除的點不得再牽動曲線
        Assert.Equal(1, hits);
    }

    // ── 服務層 ──────────────────────────────────────────────────────────────

    [Fact]
    public void Service_StartsEmptyWithNoFans()
    {
        var svc = new FanCurveService(_dir);
        Assert.False(svc.HasCurves);
        Assert.False(svc.AnyEnabled);
        svc.Attach([]);
        Assert.Equal("未偵測到可控風扇", svc.StatusText);
    }

    [Fact]
    public void Service_TickIsSafeWithoutCurvesOrSensors()
    {
        var svc = new FanCurveService(_dir);
        svc.Tick(null);                       // 無曲線、無感測器：不得拋出
        svc.DisableAll();
        Assert.False(svc.AnyEnabled);
    }

    [Fact]
    public void Service_AllowStopDefaultsOff()
    {
        var svc = new FanCurveService(_dir);
        Assert.False(svc.AllowStop);          // 預設守住 20 % 下限
    }

    [Fact]
    public void Service_PersistsAllowStopAcrossInstances()
    {
        var a = new FanCurveService(_dir) { AllowStop = true };
        a.Attach([]);                         // 觸發一次載入／存檔循環
        WriteCurveFile(_dir, allowStop: true, key: "SYSFAN1|機殼風扇", on: true, src: 0, hys: 5,
                       t: [30, 60, 90], p: [15, 50, 100]);

        var b = new FanCurveService(_dir);
        b.Attach([]);                         // 沒有實體風扇：曲線清空，但 AllowStop 須沿用
        Assert.True(b.AllowStop);
    }

    [Fact]
    public void Service_IgnoresCorruptFile()
    {
        File.WriteAllText(Path.Combine(_dir, "fancurves.json"), "{ 這不是 JSON");
        var svc = new FanCurveService(_dir);
        svc.Attach([]);                       // 壞檔視為沒有設定，不得拋出
        Assert.False(svc.HasCurves);
    }

    [Fact]
    public void Service_PresetToAllOnEmptySetIsHarmless()
    {
        var svc = new FanCurveService(_dir);
        svc.Attach([]);
        svc.ApplyPresetToAll(2);              // 沒有曲線時亦不得拋出
        Assert.False(svc.HasCurves);
    }

    // 手寫一份落地檔，模擬「上次關機前存下的設定」。
    private static void WriteCurveFile(string dir, bool allowStop, string key, bool on, int src, double hys,
                                       double[] t, double[] p)
    {
        var payload = new
        {
            AllowStop = allowStop,
            Curves = new[] { new { Key = key, On = on, Src = src, Hys = hys, T = t, P = p } },
        };
        File.WriteAllText(Path.Combine(dir, "fancurves.json"), JsonSerializer.Serialize(payload));
    }

    [Fact]
    public void PersistedFile_RoundTripsThroughJson()
    {
        WriteCurveFile(_dir, allowStop: false, key: "CPUFAN|處理器風扇", on: true, src: 2, hys: 4,
                       t: [30, 55, 80], p: [20, 55, 100]);

        // 以曲線的 SetPoints 重建：驗證存檔格式（並列的 T/P 陣列）可還原成同一條曲線
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(_dir, "fancurves.json")));
        var row = doc.RootElement.GetProperty("Curves")[0];
        double[] t = [.. row.GetProperty("T").EnumerateArray().Select(x => x.GetDouble())];
        double[] p = [.. row.GetProperty("P").EnumerateArray().Select(x => x.GetDouble())];

        var c = new FanCurve { Key = row.GetProperty("Key").GetString()! };
        c.SetPoints(t.Zip(p).Select(z => (z.First, z.Second)));
        c.SourceIndex = row.GetProperty("Src").GetInt32();
        c.Hysteresis = row.GetProperty("Hys").GetDouble();

        Assert.Equal(3, c.Points.Count);
        Assert.Equal(FanCurveSource.Hotter, c.Source);
        Assert.Equal(4, c.Hysteresis);
        Assert.Equal(37.5, c.Evaluate(42.5), 3);      // 30→20、55→55 之間的中點
    }
}

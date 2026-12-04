using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
﻿using Xunit;
namespace XinSpect.Tests;
public class PcieAnalysisTests
{
    private static PciRawDevice Pnp(string instance) => new() { DeviceId = @"PCI\VEN_1234&DEV_5678\" + instance, Name = "same card" };
    private static PcieLinkRow Link(string location, int width) => new("model name", location, "endpoint", 4, width, 4, 16, "", 0, ven: 0x1234, dev: 0x5678);
    [Fact]
    public void IdenticalCardsKeepIndependentLinkReadingsWithoutModelJoin()
    {
        var rows = PcieAnalysisService.AnalyseSources([Pnp("A"), Pnp("B")], [Link("01:00.0", 8), Link("02:00.0", 16)]);
        Assert.Equal(4, rows.Count);
        var pnp = rows.Where(r => r.RawInstanceId.StartsWith("PCI\\")).ToArray();
        Assert.Equal(2, pnp.Length);
        Assert.All(pnp, r => Assert.Equal(0, r.NegotiatedWidth));
        var links = rows.Where(r => r.RawLocation.Length > 0).ToArray();
        Assert.Equal(new[] { 8, 16 }, links.Select(r => r.NegotiatedWidth));
        Assert.All(links, r => { Assert.Null(r.Address); Assert.Contains("segment", r.LocationLabel); Assert.NotEmpty(r.LinkSource); });
        Assert.False(links[0].IsSplitDetected);
        Assert.Equal("未驗證", links[0].SplitDescription);
    }
    [Fact]
    public void OpaqueOrBusLookingInstanceDoesNotBecomeBusZeroEvidence()
    {
        var row = Assert.Single(PcieAnalysisService.AnalyseSources([Pnp("BUS_01&DEV_00&FUNC_0")], []));
        Assert.Null(row.Address);
        Assert.Contains("未知", row.LocationLabel);
        Assert.Equal(0, row.NegotiatedGen);
        Assert.NotEmpty(row.RawInstanceId);
        Assert.Equal("未知（未驗證拓撲）", new PcieLaneAllocation { Source = LaneSource.Unknown }.SourceLabel);
    }
    [Fact]
    public void DuplicatedPnpIdentityDoesNotDuplicateDeviceRecord()
        => Assert.Single(PcieAnalysisService.AnalyseSources([Pnp("A"), Pnp("a")], []));
    [Fact]
    public void AmbiguousOrInvalidBackendLocationsAreRejected()
    {
        var rows = PcieAnalysisService.AnalyseSources([], [Link("01:00.0", 8), Link("01:00.0", 16), Link("00:20.0", 4), Link("00:00.8", 4)]);
        Assert.Empty(rows);
    }
    [Theory]
    [InlineData("")]
    [InlineData("Unknown CPU")]
    [InlineData("Intel Xeon")]
    [InlineData("AMD Ryzen 9950X")]
    public void CpuNamesCannotEstablishPlatformLaneBudget(string cpu)
    {
        Assert.Equal((0, 0), PcieAnalysisService.EstimatePlatformLanes(cpu));
        var service = new PcieAnalysisService();
        Assert.False(service.PlatformLaneCountsKnown);
        Assert.Equal("未知", service.CpuLaneCountLabel);
        Assert.Equal("未知", service.ChipsetLaneCountLabel);
    }
    [Theory]
    [InlineData(1, 250.0)]
    [InlineData(2, 500.0)]
    [InlineData(3, 984.6153846153846)]
    [InlineData(4, 1969.2307692307693)]
    [InlineData(5, 3938.4615384615386)]
    public void VerifiedGenerationsUseEncodingAdjustedSingleDirectionRate(int gen, double expected)
    {
        var reference = Assert.Single(PcieAnalysisService.GenReferences, row => row.Gen == gen);
        Assert.Equal(expected, PcieAnalysisService.CalculateBandwidthMBps(gen, 1), 8);
        Assert.Equal(expected * 16, PcieAnalysisService.CalculateBandwidthMBps(gen, 16), 7);
        Assert.Equal(expected, reference.TheoreticalSingleLaneMBps, 8);
        Assert.Equal($"{expected:N2}", reference.TheoreticalSingleLaneLabel);
    }
    [Fact]
    public void GenSixKeepsRawRateWithoutInventedPayloadBandwidth()
    {
        var reference = Assert.Single(PcieAnalysisService.GenReferences, row => row.Gen == 6);
        Assert.Equal(64.0, reference.TransferRateGTs);
        Assert.False(reference.BandwidthCalculationSupported);
        Assert.Equal(0, PcieAnalysisService.CalculateBandwidthMBps(6, 16));
        Assert.Equal("未校核", reference.TheoreticalSingleLaneLabel);
        var slot = PcieAnalysisService.AnalyseDevice(new PciRawDevice {
            NegotiatedSpeedCode = 6, NegotiatedWidth = 16, CapableSpeedCode = 6, CapableWidth = 16 });
        Assert.Equal("未知（未校核）", slot.NegotiatedBwLabel);
        Assert.Equal("未知（未校核）", slot.CapableBwLabel);
    }
    [Fact]
    public void ReferenceAndDeviceColumnsBindTheirDistinctBandwidthProperties()
    {
        var folder = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !System.IO.File.Exists(System.IO.Path.Combine(folder.FullName, "Views", "PcieAnalysisView.xaml")))
            folder = folder.Parent;
        Assert.NotNull(folder);
        var xml = System.Xml.Linq.XDocument.Load(System.IO.Path.Combine(folder!.FullName, "Views", "PcieAnalysisView.xaml"));
        var bindings = xml.Descendants().SelectMany(element => element.Attributes("Binding")).Select(attribute => attribute.Value).ToArray();
        Assert.Contains("{Binding TheoreticalSingleLaneLabel}", bindings);
        Assert.Contains("{Binding NegotiatedBwLabel}", bindings);
        Assert.Contains("{Binding CapableBwLabel}", bindings);
        Assert.DoesNotContain(xml.Descendants(), element => (string?)element.Attribute("Path") == "TransferRateGTs");
        var linkXml = System.Xml.Linq.XDocument.Load(System.IO.Path.Combine(folder.FullName, "Views", "PcieLinkView.xaml"));
        var trigger = Assert.Single(linkXml.Descendants(), element =>
            (string?)element.Attribute("Binding") == "{Binding BandwidthEstimateAvailable}");
        Assert.Contains(trigger.Elements(), element => (string?)element.Attribute("TargetName") == "BandwidthBar"
            && (string?)element.Attribute("Value") == "Collapsed");
        Assert.Contains(trigger.Elements(), element => (string?)element.Attribute("TargetName") == "BandwidthUnknown"
            && (string?)element.Attribute("Value") == "Visible");
    }
    [Fact]
    public void ProductionLinkRowsCarrySpeedCodesWithoutSecondRateConversion()
    {
        var row = Assert.Single(PcieAnalysisService.AnalyseSources([], [Link("03:00.0", 16)]));
        Assert.Equal(4, row.NegotiatedGen);
        Assert.Equal(4, row.CapableGen);
        Assert.Equal(31507.69230769231, row.NegotiatedBandwidthMBps, 7);
        Assert.Equal("Gen4 x16", row.NegotiatedLabel);
        var gen1 = new PcieLinkRow("", "04:00.0", "endpoint", 1, 1, 1, 1, "", 0);
        Assert.Equal(250, Assert.Single(PcieAnalysisService.AnalyseSources([], [gen1])).NegotiatedBandwidthMBps);
    }
}

public sealed class SataAnalysisTruthTests
{
    [Theory]
    [InlineData("SAMSUNG SSD", 1000000000000L, "931 GiB")]
    [InlineData("Solid Drive", 137438953472L, "128 GiB")]
    [InlineData("Legacy SSD", 500000000000L, "466 GiB")]
    [InlineData("Large HDD", 2000000000000L, "1.8 TiB")]
    [InlineData("Generic", 1099511627776L, "1.0 TiB")]
    [InlineData("Unknown", 0L, "未知")]
    [InlineData("Unknown", -1L, "未知")]
    [InlineData("SSD 6.0 Gbps", 1125899906842624L, "1024.0 TiB")]
    public void DriveInventoryCannotInferCapabilitiesFromModelOrCapacity(string model, long bytes, string capacity)
    {
        var row = SataAnalysisService.ProjectDrive(model, "fixture-serial", "FW1", bytes,
            "Fixed hard disk", "fixture-pnp", "SCSI", sameModelReportedSata: true);
        Assert.Equal(model, row.Model); Assert.Equal("fixture-serial", row.Serial); Assert.Equal("FW1", row.Firmware);
        Assert.Equal("fixture-pnp", row.PnpId); Assert.Equal(capacity, row.CapacityText);
        Assert.Equal("未確認", row.Generation); Assert.Equal("未確認", row.NegotiatedSpeed);
        Assert.Null(row.NcqSupport); Assert.Equal("未確認", row.NcqText);
        Assert.Contains("未讀 SATA 鏈路或 IDENTIFY NCQ", row.EvidenceText);
    }

    [Theory]
    [InlineData("Intel SATA AHCI Controller")]
    [InlineData("Intel SATA Controller")]
    [InlineData("AHCI 1.3 Controller")]
    [InlineData("AHCI 1.2 Controller")]
    [InlineData("Generic SATA Controller")]
    public void ControllerNamesCannotConfirmModeOrAhciVersion(string name)
    {
        var row = SataAnalysisService.ProjectController(name, "fixture vendor", @"PCI\VEN_1234&DEV_5678&SUBSYS_00000000", "OK");
        Assert.Equal(name, row.Name); Assert.Equal("fixture vendor", row.Manufacturer);
        Assert.Equal("1234", row.VendorId); Assert.Equal("5678", row.DeviceId); Assert.Equal("OK", row.Status);
        Assert.Null(row.IsAhci); Assert.Equal("未確認", row.TypeText); Assert.Equal("未確認", row.AhciVersion);
        Assert.Contains("未讀控制器模式與 AHCI 版本", row.EvidenceText);
    }

    [Theory]
    [InlineData(null, "未確認")] [InlineData(false, "不支援")] [InlineData(true, "支援")]
    public void NcqPresentationDistinguishesUnknownFromExplicitSupport(bool? support, string expected)
    {
        var row = new SataDriveRow { Model = "fixture", Serial = "", Firmware = "", CapacityText = "", MediaType = "", PnpId = "", NcqSupport = support };
        Assert.Equal(expected, row.NcqText);
    }

    [Fact]
    public void InventorySourceNotesRetainModelMatchAndIdeAmbiguity()
    {
        SataDriveRow Row(string iface, bool match) => SataAnalysisService.ProjectDrive("same model", "", "", 0, "", "", iface, match);
        Assert.Contains("型號相同未確認同一實體", Row("SCSI", true).EvidenceText);
        Assert.Contains("尚未區分 ATA／SATA", Row("IDE", false).EvidenceText);
        Assert.StartsWith("Win32_DiskDrive.InterfaceType 回報 SATA", Row("SATA", false).EvidenceText);
        Assert.StartsWith("未確認 SATA 來源", Row("SCSI", false).EvidenceText);
        Assert.Null(Row("SATA", false).NcqSupport);
    }
}

public sealed class SataAnalysisScanTests
{
    private static SataControllerRow Controller(string name = "current controller") =>
        SataAnalysisService.ProjectController(name, "fixture", "", "OK");
    private static SataDriveRow Drive(string model = "current drive") =>
        SataAnalysisService.ProjectDrive(model, "", "", 0, "", "", "SCSI", true);

    [Theory]
    [InlineData(0, false)] [InlineData(1, false)] [InlineData(2, false)]
    [InlineData(0, true)] [InlineData(1, true)] [InlineData(2, true)]
    public void FailedStageRetainsObservedPrefixAndOtherSourcesStillRun(int failedStage, bool denied)
    {
        List<int> calls = [];
        void Finish(int stage)
        {
            calls.Add(stage);
            if (stage == failedStage)
            {
                if (denied) throw new UnauthorizedAccessException("private-path-secret");
                throw new InvalidOperationException("private-path-secret");
            }
        }
        var controller = Controller(); var drive = Drive();
        var result = SataAnalysisService.ScanAll(
            add => { add(controller); Finish(0); },
            add => { add("CURRENT DRIVE"); Finish(1); },
            (names, add) => { Assert.True(names.Contains("current drive")); add(drive); Finish(2); });
        Assert.Equal(new[] { 0, 1, 2 }, calls);
        Assert.Same(controller, Assert.Single(result.Controllers)); Assert.Same(drive, Assert.Single(result.Drives));
        Assert.Equal(3, result.Stages.Count); Assert.False(result.Complete);
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(1, result.Stages[i].ObservedCount);
            Assert.Equal(i == failedStage ? denied ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError : FactAvailability.Present,
                result.Stages[i].Availability);
        }
        Assert.Contains("2/3", result.Summary); Assert.Contains("盤點不完整", result.Status);
        Assert.DoesNotContain("本次查詢完成", result.Status); Assert.DoesNotContain("private-path-secret", result.Status + result.Summary);
        Assert.Contains(result.Stages[failedStage].Source, result.Status);
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)]
    public void FailureBeforeFirstRowCannotMasqueradeAsCompletedEmptySource(int failedStage)
    {
        void Fail(int stage) { if (stage == failedStage) throw new InvalidOperationException("secret"); }
        var result = SataAnalysisService.ScanAll(
            add => { Fail(0); add(Controller()); }, add => { Fail(1); add("current drive"); },
            (_, add) => { Fail(2); add(Drive()); });
        Assert.Equal(FactAvailability.ReadError, result.Stages[failedStage].Availability);
        Assert.Equal(0, result.Stages[failedStage].ObservedCount); Assert.False(result.Complete);
        Assert.Equal(failedStage == 0 ? 0 : 1, result.Controllers.Count);
        Assert.Equal(failedStage == 2 ? 0 : 1, result.Drives.Count);
        Assert.Contains("未列出不代表沒有 SATA 硬體", result.Summary);
    }

    [Theory]
    [InlineData(unchecked((int)0x80070005), FactAvailability.InsufficientPrivilege)]
    [InlineData(unchecked((int)0x80004005), FactAvailability.ReadError)]
    public void ComFailureKeepsPermissionSemanticsWithoutPublishingExceptionMessage(int code, FactAvailability expected)
    {
        var result = SataAnalysisService.ScanAll(_ => { },
            _ => throw new System.Runtime.InteropServices.COMException("private endpoint", code), (_, _) => { });
        Assert.Equal(expected, result.Stages[1].Availability);
        Assert.Contains("MSFT_PhysicalDisk", result.Status); Assert.DoesNotContain("private endpoint", result.Status);
        Assert.False(result.Complete);
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void CooperativeBudgetPreservesPrefixAndDoesNotClaimHardCancellation(bool rowLimit)
    {
        bool diskStageRan = false;
        var result = SataAnalysisService.ScanAll(_ => { }, add =>
        {
            add("current drive");
            SataAnalysisService.CheckEnumerationBudget(rowLimit ? SataAnalysisService.MaximumRowsPerSource : 0,
                rowLimit ? TimeSpan.Zero : SataAnalysisService.SourceBudget);
        }, (names, add) => { diskStageRan = true; Assert.Contains("current drive", names); add(Drive()); });
        Assert.True(diskStageRan); Assert.Single(result.Drives);
        Assert.Equal(FactAvailability.Unknown, result.Stages[1].Availability);
        Assert.Equal(1, result.Stages[1].ObservedCount); Assert.False(result.Complete);
        Assert.Contains(rowLimit ? "4096" : "5秒", result.Stages[1].Detail);
        Assert.Contains("合作式預算不等於硬取消", result.Status);
    }

    [Fact]
    public void ProviderTimeoutIsReadFailureAndOtherStagesAreStillObserved()
    {
        var result = SataAnalysisService.ScanAll(_ => throw new TimeoutException("private timeout context"),
            add => add("current drive"), (_, add) => add(Drive()));
        Assert.Equal(FactAvailability.ReadError, result.Stages[0].Availability);
        Assert.Contains("逾時", result.Stages[0].Detail); Assert.Single(result.Drives);
        Assert.False(result.Complete); Assert.DoesNotContain("private timeout context", result.Status);
    }

    [Fact]
    public void CompletedEmptyQueriesOnlyDescribeTheirObservedScope()
    {
        SataAnalysisService.CheckEnumerationBudget(SataAnalysisService.MaximumRowsPerSource - 1,
            SataAnalysisService.SourceBudget - TimeSpan.FromTicks(1));
        var result = SataAnalysisService.ScanAll(_ => { }, _ => { }, (_, _) => { });
        Assert.True(result.Complete); Assert.Empty(result.Controllers); Assert.Empty(result.Drives);
        Assert.All(result.Stages, s => { Assert.Equal(FactAvailability.Present, s.Availability); Assert.Equal(0, s.ObservedCount); });
        Assert.Contains("3/3", result.Summary); Assert.Contains("未列出不代表沒有 SATA 硬體", result.Summary);
        Assert.Contains("來源更新時間未知", result.Status); Assert.Contains("未保證同拍", result.Status);
    }

    [Fact]
    public async Task RefreshClearsStaleRowsAndRejectsConcurrentScanUntilCurrentPartialResultPublishes()
    {
        var pending = new TaskCompletionSource<SataScanResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        var service = new SataAnalysisService(() => { calls++; return pending.Task; });
        service.Controllers.Add(Controller("stale")); service.Drives.Add(Drive("stale"));
        var running = service.RefreshAsync();
        Assert.True(service.IsLoading); Assert.False(service.CanRefresh);
        Assert.Empty(service.Controllers); Assert.Empty(service.Drives); Assert.Equal("—", service.Summary);
        await service.RefreshAsync(); Assert.Equal(1, calls);
        var result = SataAnalysisService.ScanAll(add => add(Controller()), _ => throw new UnauthorizedAccessException(),
            (_, add) => add(Drive()));
        pending.SetResult(result); await running.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.False(service.IsLoading); Assert.True(service.CanRefresh); Assert.Equal(1, calls);
        Assert.Equal("current controller", Assert.Single(service.Controllers).Name);
        Assert.Equal("current drive", Assert.Single(service.Drives).Model);
        Assert.Equal(result.Summary, service.Summary); Assert.Equal(result.Status, service.Status);
    }

    [Fact]
    public async Task FailedRefreshClearsPreviousSuccessAndAllowsExplicitRetryWithoutPrivateExceptionText()
    {
        int calls = 0;
        var success = SataAnalysisService.ScanAll(add => add(Controller()), _ => { }, (_, add) => add(Drive()));
        var service = new SataAnalysisService(() => ++calls == 2
            ? Task.FromException<SataScanResult>(new InvalidOperationException("private serial and path")) : Task.FromResult(success));
        await service.RefreshAsync(); Assert.Single(service.Controllers); Assert.Single(service.Drives);
        await service.RefreshAsync(); Assert.Empty(service.Controllers); Assert.Empty(service.Drives);
        Assert.DoesNotContain("private serial and path", service.Status + service.Summary);
        Assert.Contains("盤點無法完成", service.Summary); Assert.True(service.CanRefresh); Assert.False(service.IsLoading);
        await service.RefreshAsync(); Assert.Equal(3, calls); Assert.Single(service.Controllers); Assert.Single(service.Drives);
    }

    [Fact]
    public async Task PropertyNotificationsCannotReenterTheScanBeforeGateIsAcquiredOrReleased()
    {
        int calls = 0; int enabledChanges = 0;
        var result = SataAnalysisService.ScanAll(_ => { }, _ => { }, (_, _) => { });
        var service = new SataAnalysisService(() => { calls++; return Task.FromResult(result); });
        service.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(service.CanRefresh)) enabledChanges++;
            if (e.PropertyName == nameof(service.IsLoading)) service.Refresh();
        };
        await service.RefreshAsync();
        Assert.Equal(1, calls); Assert.Equal(2, enabledChanges); Assert.True(service.CanRefresh); Assert.False(service.IsLoading);
    }
}

[Collection(WpfCollection.Name)]
public sealed class SataAnalysisUiTests
{
    [Fact]
    public void ActualSataSummaryBindingsShowPartialSourceFailureWithoutStartingNativeScan()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                WpfEnv.Ensure();
                var result = SataAnalysisService.ScanAll(_ => { }, _ => throw new UnauthorizedAccessException("private value"), (_, _) => { });
                int scans = 0;
                var service = new SataAnalysisService(() => { scans++; return Task.FromResult(result); });
                var view = new SataAnalysisView { DataContext = new { SataAnalysis = service } };
                service.RefreshAsync().GetAwaiter().GetResult();
                view.Measure(new Size(1280, 800)); view.Arrange(new Rect(0, 0, 1280, 800)); view.UpdateLayout();
                view.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.DataBind, new Action(() => { }));
                foreach (var (path, expected) in new[] { ("SataAnalysis.Status", result.Status), ("SataAnalysis.Summary", result.Summary) })
                {
                    var text = Assert.Single(Descendants<TextBlock>(view), t => BindingOperations.GetBinding(t, TextBlock.TextProperty)?.Path.Path == path);
                    text.GetBindingExpression(TextBlock.TextProperty)!.UpdateTarget();
                    Assert.Equal(expected, text.Text); Assert.Equal(TextWrapping.Wrap, text.TextWrapping);
                }
                Assert.Equal(1, scans); Assert.Contains("MSFT_PhysicalDisk", service.Status);
                Assert.Contains("盤點不完整", service.Status); Assert.DoesNotContain("private value", service.Status);
            }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(45)), "Injected WPF status binding check did not finish");
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Fact]
    public void ActualSataTemplatesBindUnknownCapabilitiesAndInlineEvidence()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                WpfEnv.Ensure();
                // Do not attach a window or raise Loaded: the page's automatic WMI scan must not run.
                var view = new SataAnalysisView();
                var drive = SataAnalysisService.ProjectDrive("SSD fixture", "", "FW1", 1000000000000L, "", "", "SCSI", true);
                var controller = SataAnalysisService.ProjectController("Intel AHCI 1.3", "Intel", "", "OK");
                CheckTemplate(view, "SataAnalysis.Drives", drive, ["Generation", "NegotiatedSpeed", "NcqText"], drive.EvidenceText, 6);
                CheckTemplate(view, "SataAnalysis.Controllers", controller, ["TypeText", "AhciVersion"], controller.EvidenceText, 5);
                Assert.Contains(Descendants<TextBlock>(view), t => t.Text.Contains("能力尚未接入讀取"));
            }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(45)), "Injected WPF template check did not finish");
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static void CheckTemplate(SataAnalysisView view, string collectionPath, object row,
        string[] unknownPaths, string evidence, int span)
    {
        var items = Assert.Single(Descendants<ItemsControl>(view), control =>
            BindingOperations.GetBinding(control, ItemsControl.ItemsSourceProperty)?.Path.Path == collectionPath);
        var content = Assert.IsAssignableFrom<FrameworkElement>(items.ItemTemplate.LoadContent()); content.DataContext = row;
        var host = new Grid(); host.Children.Add(content);
        host.Measure(new Size(1280, 800)); host.Arrange(new Rect(0, 0, 1280, 800)); host.UpdateLayout();
        host.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.DataBind, new Action(() => { }));
        var texts = Descendants<TextBlock>(content).ToArray();
        TextBlock Bound(string path)
        {
            var text = Assert.Single(texts, t => BindingOperations.GetBinding(t, TextBlock.TextProperty)?.Path.Path == path);
            text.GetBindingExpression(TextBlock.TextProperty)!.UpdateTarget(); return text;
        }
        foreach (string path in unknownPaths) Assert.Equal("未確認", Bound(path).Text);
        var note = Bound("EvidenceText"); Assert.Equal(evidence, note.Text);
        Assert.Equal(TextWrapping.Wrap, note.TextWrapping); Assert.Equal(1, Grid.GetRow(note)); Assert.Equal(span, Grid.GetColumnSpan(note));
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T match) yield return match;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var item in Descendants<T>(child)) yield return item;
    }
}

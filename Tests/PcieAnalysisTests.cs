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

[Collection(WpfCollection.Name)]
public sealed class SataAnalysisUiTests
{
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

using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Text.Json;
using Xunit;

namespace XinSpect.Tests;

// Candidate only. Existing public/internal seams; no native readers, new product APIs, or validator changes.
public sealed class UnknownSnapshotContractTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private const string Status = "尚未確認（未取得可用樣本）";

    public static IEnumerable<object[]> MissingSamples()
    {
        yield return new object[] { "platform", 0 };
        yield return new object[] { "platform", 1 };
        yield return new object[] { "platform", 2 };
        yield return new object[] { "platform", 3 };
        yield return new object[] { "platform", 4 };
        yield return new object[] { "reconciliation", 0 };
        yield return new object[] { "reconciliation", 1 };
        yield return new object[] { "reconciliation", 2 };
        yield return new object[] { "reconciliation", 3 };
        yield return new object[] { "reconciliation", 4 };
        yield return new object[] { "reconciliation", 5 };
        yield return new object[] { "reconciliation", 6 };
        yield return new object[] { "reconciliation", 7 };
        yield return new object[] { "reconciliation", 8 };
        yield return new object[] { "reconciliation", 9 };
        yield return new object[] { "reconciliation", 10 };
        yield return new object[] { "reconciliation", 11 };
        yield return new object[] { "lifecycle", 0 };
        yield return new object[] { "lifecycle", 1 };
        yield return new object[] { "lifecycle", 2 };
        yield return new object[] { "lifecycle", 3 };
        yield return new object[] { "lifecycle", 4 };
        yield return new object[] { "lifecycle", 5 };
        yield return new object[] { "lifecycle", 6 };
        yield return new object[] { "lifecycle", 7 };
        yield return new object[] { "lifecycle", 8 };
        yield return new object[] { "lifecycle", 9 };
        yield return new object[] { "lifecycle", 10 };
        yield return new object[] { "lifecycle", 11 };
        yield return new object[] { "lifecycle", 12 };
        yield return new object[] { "network", 0 };
        yield return new object[] { "network", 1 };
        yield return new object[] { "deepbench", 0 };
        yield return new object[] { "deepbench", 1 };
        yield return new object[] { "deepbench", 2 };
        yield return new object[] { "deepbench", 3 };
        yield return new object[] { "deepbench", 4 };
        yield return new object[] { "deepbench", 5 };
        yield return new object[] { "deepbench", 6 };
        yield return new object[] { "deepbench", 7 };
        yield return new object[] { "deepbench", 8 };
        yield return new object[] { "deepbench", 9 };
        yield return new object[] { "deepbench", 10 };
        yield return new object[] { "deepbench", 11 };
        yield return new object[] { "engineering", 0 };
        yield return new object[] { "engineering", 1 };
        yield return new object[] { "engineering", 2 };
        yield return new object[] { "engineering", 3 };
        yield return new object[] { "engineering", 4 };
        yield return new object[] { "engineering", 5 };
        yield return new object[] { "engineering", 6 };
        yield return new object[] { "engineering", 7 };
        yield return new object[] { "engineering", 8 };
        yield return new object[] { "engineering", 9 };
        yield return new object[] { "engineering", 10 };
        yield return new object[] { "engineering", 11 };
        yield return new object[] { "engineering", 12 };
        yield return new object[] { "engineering", 13 };
        yield return new object[] { "engineering", 14 };
        yield return new object[] { "engineering", 15 };
        yield return new object[] { "ux", 0 };
        yield return new object[] { "ux", 1 };
        yield return new object[] { "ux", 2 };
        yield return new object[] { "ux", 3 };
        yield return new object[] { "ux", 4 };
        yield return new object[] { "ux", 5 };
        yield return new object[] { "ux", 6 };
        yield return new object[] { "ux", 7 };
        yield return new object[] { "ux", 8 };
        yield return new object[] { "ux", 9 };
        yield return new object[] { "ux", 10 };
        yield return new object[] { "ux", 11 };
        yield return new object[] { "ux", 12 };
        yield return new object[] { "storage", 0 };
        yield return new object[] { "storage", 1 };
        yield return new object[] { "final-inventory", 0 };
        yield return new object[] { "final-inventory", 1 };
        yield return new object[] { "final-inventory", 2 };
        yield return new object[] { "methodology", 0 };
        yield return new object[] { "methodology", 1 };
        yield return new object[] { "methodology", 2 };
        yield return new object[] { "methodology", 3 };
        yield return new object[] { "methodology", 4 };
        yield return new object[] { "methodology", 5 };
        yield return new object[] { "methodology", 6 };
        yield return new object[] { "methodology", 7 };
        yield return new object[] { "methodology", 8 };
        yield return new object[] { "methodology", 9 };
    }

    [Theory]
    [MemberData(nameof(MissingSamples))]
    public void UnknownProducerRetainsItsTruthAcrossSnapshot(string family, int index)
    {
        var fact = Facts(family)[index];
        Assert.Equal(FactAvailability.Unknown, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
        AssertRoundTrip(fact); // Current empty values become ReadError here; do not relax this assertion.
        Assert.Equal(Status, fact.Value); // Status text is not an acquired measurement.
    }

    private static HardwareFact[] Facts(string family) => family switch
    {
        "platform" =>
        [
            PlatformDeepDiveFactsService.UncoreFact(At, () => new(0, 0, 0, 0)),
            PlatformDeepDiveFactsService.SsdFirmwareFact(At, () => new(2, 0, 0)),
            PlatformDeepDiveFactsService.DwpdFact(At, () => new(0, 0, 0, null)),
            PlatformDeepDiveFactsService.KbKnownFact(At, () => new(10, 0, false)),
            PlatformDeepDiveFactsService.HagsFact(At, () => new(null, null, null)),
        ],
        "reconciliation" =>
        [
            PlatformReconciliationFactsService.TurboFact(At, () => null),
            PlatformReconciliationFactsService.EffCurveFact(At, () => []),
            PlatformReconciliationFactsService.EffCurveFact(At, () => [new(3000, 50)]),
            PlatformReconciliationFactsService.MrcFact(At, () => null),
            PlatformReconciliationFactsService.MemLatFact(At, () => []),
            PlatformReconciliationFactsService.TlbFact(At, () => []),
            PlatformReconciliationFactsService.CoreSymFact(At, () => null),
            PlatformReconciliationFactsService.VoltFact(At, () => null),
            PlatformReconciliationFactsService.VoltFact(At, () => new(null, null, null, true)),
            PlatformReconciliationFactsService.SteppingFact(At, () => null),
            PlatformReconciliationFactsService.AffinityFact(At, () => null),
            PlatformReconciliationFactsService.NumaProcFact(At, () => null),
        ],
        "lifecycle" =>
        [
            LifecycleMaintenanceFactsService.OsEolFact(At, () => null),
            LifecycleMaintenanceFactsService.DriverEolFact(At, () => null),
            LifecycleMaintenanceFactsService.BiosEolFact(At, () => null),
            LifecycleMaintenanceFactsService.AdvisoryFact(At, () => null),
            LifecycleMaintenanceFactsService.DepsFact(At, () => null),
            LifecycleMaintenanceFactsService.InstallDurationFact(At, () => null),
            LifecycleMaintenanceFactsService.DriverUpdateFact(At, () => null),
            LifecycleMaintenanceFactsService.UpdateSizeFact(At, () => null),
            LifecycleMaintenanceFactsService.TaskResultFact(At, () => null),
            LifecycleMaintenanceFactsService.HiddenTaskFact(At, () => null),
            LifecycleMaintenanceFactsService.OsEolFact(At, () => new("", "1", null, 0, false)),
            LifecycleMaintenanceFactsService.InstallDurationFact(At, () => []),
            LifecycleMaintenanceFactsService.DriverUpdateFact(At, () => [("", At, 0d)]),
        ],
        "network" =>
        [
            NetworkSecurityInventoryFactsService.NetOffloadFact(At, () => new(2, 2, 2, 2)),
            NetworkSecurityInventoryFactsService.AudioDriftFact(At, () => null),
        ],
        "deepbench" =>
        [
            DeepBenchMethodology2FactsService.PingFact(At, () => null),
            DeepBenchMethodology2FactsService.BenchDriftFact(At, () => null),
            DeepBenchMethodology2FactsService.GpuFp16Fact(At, () => null),
            DeepBenchMethodology2FactsService.FanZonesFact(At, () => null),
            DeepBenchMethodology2FactsService.UsbThroughputFact(At, () => null),
            DeepBenchMethodology2FactsService.BootAllPhasesFact(At, () => null),
            DeepBenchMethodology2FactsService.SurfaceFact(At, () => null),
            DeepBenchMethodology2FactsService.ShareFact(At, () => null),
            DeepBenchMethodology2FactsService.BaselineFact(At, () => null),
            DeepBenchMethodology2FactsService.GradeFact(At, () => null),
            DeepBenchMethodology2FactsService.FanZonesFact(At, () => []),
            DeepBenchMethodology2FactsService.BootAllPhasesFact(At, () => []),
        ],
        "engineering" =>
        [
            EngineeringGovernance2FactsService.CiFact(At, () => null),
            EngineeringGovernance2FactsService.PrTemplateFact(At, () => null),
            EngineeringGovernance2FactsService.PerfRegressFact(At, () => null),
            EngineeringGovernance2FactsService.DocsLinksFact(At, () => null),
            EngineeringGovernance2FactsService.SecurityFact(At, () => null),
            EngineeringGovernance2FactsService.PageNavFact(At, () => null),
            EngineeringGovernance2FactsService.Arm64Fact(At, () => null),
            EngineeringGovernance2FactsService.WinBranchFact(At, () => null),
            EngineeringGovernance2FactsService.FuzzFact(At, () => null),
            EngineeringGovernance2FactsService.RealCorpusFact(At, () => null),
            EngineeringGovernance2FactsService.CoverageFact(At, () => null),
            EngineeringGovernance2FactsService.KeyDocsFact(At, () => null),
            EngineeringGovernance2FactsService.SnapshotMatrixFact(At, () => null),
            EngineeringGovernance2FactsService.SelfTelFact(At, () => null),
            EngineeringGovernance2FactsService.DocsLinksFact(At, () => (0, 0)),
            EngineeringGovernance2FactsService.SnapshotMatrixFact(At, () => (2, 0)),
        ],
        "ux" =>
        [
            UserExperience2FactsService.ProvenanceFact(At, () => null),
            UserExperience2FactsService.PaletteFact(At, () => null),
            UserExperience2FactsService.HelpSearchFact(At, () => null),
            UserExperience2FactsService.UiaFact(At, () => null),
            UserExperience2FactsService.DpiFact(At, () => null),
            UserExperience2FactsService.ThemeFact(At, () => null),
            UserExperience2FactsService.EcoFact(At, () => null),
            UserExperience2FactsService.ErrorsFact(At, () => null),
            UserExperience2FactsService.KeyBrowserFact(At, () => null),
            UserExperience2FactsService.CopyFact(At, () => null),
            UserExperience2FactsService.UiaFact(At, () => (0, 0)),
            UserExperience2FactsService.DpiFact(At, () => (0, false)),
            UserExperience2FactsService.EcoFact(At, () => (0d, false)),
        ],
        "storage" =>
        [
            StorageDeepFactsService.DailyWritesFact(At, () => new(0, 10, null)),
            StorageDeepFactsService.FirmwareKnownFact(At, () => null),
        ],
        "final-inventory" =>
        [
            FinalInventoryFactsService.WolPacketFact(At, () => null),
            FinalInventoryFactsService.WolPacketFact(At, () => new(0, 0)),
            FinalInventoryFactsService.RtcDriftFact(At, () => null),
        ],
        "methodology" =>
        [
            MeasurementMethodologyFactsService.DpcFact(At, () => null),
            MeasurementMethodologyFactsService.XNumaFact(At, () => null),
            MeasurementMethodologyFactsService.TauFact(At, () => null),
            MeasurementMethodologyFactsService.FanCurveFact(At, () => null),
            MeasurementMethodologyFactsService.CoreLatFact(At, () => null),
            MeasurementMethodologyFactsService.CtxSwFact(At, () => null),
            MeasurementMethodologyFactsService.IrqAffFact(At, () => null),
            MeasurementMethodologyFactsService.SleepFact(At, () => null),
            MeasurementMethodologyFactsService.LoopbackFact(At, () => null),
            MeasurementMethodologyFactsService.PsuEffFact(At, () => null),
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(family)),
    };

    [Fact]
    public void SuccessfullyReadEmptyPciBusRetainsAllUnknownInventoryRows()
    {
        int reads = 0;
        var facts = PciCapabilityFactsService.Collect(new FakeMmio(false), new FakeAcpi(Mcfg()), At,
            (bus, device, function) =>
            {
                reads++;
                Assert.Equal((byte)0, bus);
                var page = new byte[4096];
                Array.Fill(page, byte.MaxValue);
                return page;
            });
        Assert.Equal(32, reads);
        Assert.Equal(9, facts.Count);
        foreach (var fact in facts)
        {
            Assert.Equal(FactAvailability.Unknown, fact.Availability);
            Assert.Null(fact.NumericValue);
            AssertRoundTrip(fact);
            Assert.Equal(Status, fact.Value);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void UnavailablePciePathDoesNotEraseUnknownAgreement(bool legacyAvailable, bool ecamAvailable)
    {
        var fact = Assert.Single(PcieConfigAccessFactsService.Collect(new FakePci(legacyAvailable),
            new FakeMmio(ecamAvailable), new FakeAcpi(ecamAvailable ? [Mcfg()] : []),
            new ConfigAccessProbe(0, 0, 0, null, null), At),
            f => f.Key == PcieConfigAccessFactsService.AgreementKey);
        Assert.Equal(FactAvailability.Unknown, fact.Availability);
        Assert.Null(fact.NumericValue);
        AssertRoundTrip(fact);
        Assert.Equal(Status, fact.Value);
    }

    [Theory]
    [InlineData(FactAvailability.Unknown)]
    [InlineData(FactAvailability.Present)]
    public void EmptyIncompleteMemoryBatchPreservesUnknownWithoutClaimingZeroModules(FactAvailability sourceState)
    {
        var summary = new PlatformGovernanceFactsService.MixMatchState(0, 0, 0, 0);
        var memory = new PhysicalMemorySnapshot(summary, [], false, sourceState, "Fixture: no complete module sample");
        var batch = PlatformGovernanceFactsService.CollectPublicationBatch(At, () => memory,
            (at, retained) => [PlatformGovernanceFactsService.MixMatchFact(at, () => retained)]);
        var fact = Assert.Single(batch.GovernanceFacts);
        Assert.Equal(FactAvailability.Unknown, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Equal(memory.Reason, fact.UnavailableReason);
        Assert.DoesNotContain("模組 0", fact.Value);
        AssertRoundTrip(fact);
        Assert.Equal(Status, fact.Value);
    }

    [Fact]
    public void ExistingExplanatoryUnknownValuesRemainIntact()
    {
        HardwareFact[] facts =
        [
            LifecycleMaintenanceFactsService.OsEolFact(At, () => new("fixture", "1", null, 0, false)),
            LifecycleMaintenanceFactsService.DepsFact(At, () => new(1, 0, 0, 1)),
            LifecycleMaintenanceFactsService.TaskResultFact(At, () => new(1, 0, 0, 1)),
            StorageDeepFactsService.SpacesFact(At, () => new(1, 1, 1, "")),
            StorageDeepFactsService.FirmwareKnownFact(At, () => new("2026-12-01", 1, null, null)),
            FinalInventoryFactsService.TimeSourceFact(At, () => new(null, null, null)),
        ];
        foreach (var fact in facts)
        {
            Assert.Equal(FactAvailability.Unknown, fact.Availability);
            Assert.NotEqual(Status, fact.Value);
            Assert.False(string.IsNullOrWhiteSpace(fact.Value));
            Assert.Null(fact.NumericValue);
            AssertRoundTrip(fact);
        }
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("null")]
    [InlineData("whitespace")]
    [InlineData("missing-reason")]
    [InlineData("numeric")]
    public void InvalidUnknownStillProducesAnExplicitRejection(string invalid)
    {
        var fact = new HardwareSnapshotFact
        {
            Key = "fixture.invalid.unknown", Category = "fixture", Name = "fixture",
            Value = invalid switch { "empty" => "", "null" => null!, "whitespace" => "  ", _ => Status },
            NumericValue = invalid == "numeric" ? 0 : null,
            Source = "offline fixture", Trust = FactTrustLevel.Unknown, Sensitive = false,
            MeasuredAtUtc = At, Availability = FactAvailability.Unknown,
            UnavailableReason = invalid == "missing-reason" ? null : "unconfirmed fixture",
        };
        var snapshot = HardwareSnapshotService.Create([fact], ["fixture-machine"], At, "r389-candidate");
        var rejected = Assert.Single(snapshot.Facts);
        Assert.Equal(1, HardwareSnapshotService.CountRejectedFacts(snapshot));
        Assert.Equal(FactAvailability.ReadError, rejected.Availability);
        Assert.StartsWith(HardwareSnapshotService.RejectedMarker, rejected.UnavailableReason);
    }

    private static void AssertRoundTrip(HardwareFact original)
    {
        var snapshot = HardwareSnapshotService.Create("r389-candidate", [original], includeSensitive: false);
        var projected = Assert.Single(snapshot.Facts);
        Assert.Equal(original.Availability, projected.Availability);
        Assert.Equal(original.Value, projected.Value);
        Assert.Equal(original.NumericValue, projected.NumericValue);
        Assert.Equal(original.UnavailableReason, projected.UnavailableReason);
        Assert.Equal(original.Source, projected.Source);
        Assert.Equal(original.Trust, projected.Trust);
        Assert.Equal(original.MeasuredAtUtc, projected.MeasuredAtUtc);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        using var json = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        var row = Assert.Single(json.RootElement.GetProperty("facts").EnumerateArray());
        Assert.Equal("Unknown", row.GetProperty("availability").GetString());
        Assert.Equal(original.Key, row.GetProperty("key").GetString());
        Assert.Equal(original.Value, row.GetProperty("value").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
        Assert.Equal(original.UnavailableReason, row.GetProperty("unavailableReason").GetString());

        string directory = Path.Combine(Path.GetTempPath(), "XinSpect-unknown-snapshot-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "snapshot.json");
            HardwareSnapshotService.Save(path, snapshot);
            var loaded = Assert.Single(HardwareSnapshotService.Load(path).Facts);
            Assert.Equal(projected, loaded);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private sealed class FakePci(bool available) : IPciConfigReader
    {
        public bool Available => available;
        public string? UnavailableReason => available ? null : "fixture unavailable";
        public uint? ReadDword(byte bus, byte device, byte function, uint register)
            => throw new InvalidOperationException("unexpected PCI read");
    }

    private sealed class FakeMmio(bool available) : IMmioReader
    {
        public bool Available => available;
        public string? UnavailableReason => available ? null : "fixture unavailable";
        public string? BackendName => "offline fixture";
        public string? LastFailReason => null;
        public byte[]? ReadBlock(ulong address, int length) => throw new InvalidOperationException("unexpected MMIO read");
    }

    private sealed class FakeAcpi(params byte[][] tables) : IAcpiTableSource
    {
        public bool Available => true;
        public string? UnavailableReason => null;
        public IReadOnlyList<byte[]> ReadAll() => tables;
    }

    private static byte[] Mcfg()
    {
        var bytes = new byte[60];
        Encoding.ASCII.GetBytes("MCFG").CopyTo(bytes, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4, 4), 60);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(44, 8), 0x6000_0000);
        bytes[54] = 0;
        bytes[55] = 255;
        bytes[9] = unchecked((byte)-bytes.Sum(value => (int)value));
        return bytes;
    }
}

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace XinSpect;

public sealed partial class EvidenceLabService
{
    // All measured workers use private immutable inputs/outputs. Revoking publication does not
    // cancel kernel I/O or dispose resources still owned by the source worker.
    private readonly object _stepPublicationGate = new();
    private readonly Dictionary<string, object> _publishedLists = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _propertyVersions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CollectionStepLease> _stepLeases = new(StringComparer.Ordinal);
    private readonly AsyncLocal<CollectionStepLease?> _activeStep = new();
    private long _stepRound;

    internal sealed class CollectionStepLease
    {
        internal required string Name;
        internal required long Round;
        internal required int Budget;
        internal required CancellationToken Cancellation;
        internal long Started = Stopwatch.GetTimestamp();
        internal bool Finished;
        internal Dictionary<string, object> Input = new(StringComparer.Ordinal);
        internal Dictionary<string, long> Versions = new(StringComparer.Ordinal);
        internal Dictionary<string, object> Pending = new(StringComparer.Ordinal);
        internal HashSet<string> Notifications = new(StringComparer.Ordinal);
        internal object? KnowledgeState;
    }

    private IReadOnlyList<T> GetPublishedList<T>([CallerMemberName] string property = "")
    {
        lock (_stepPublicationGate)
        {
            if (_activeStep.Value is { } step)
                return step.Pending.TryGetValue(property, out var pending) ? (IReadOnlyList<T>)pending
                    : step.Input.TryGetValue(property, out var input) ? (IReadOnlyList<T>)input : Array.Empty<T>();
            return _publishedLists.TryGetValue(property, out var value) ? (IReadOnlyList<T>)value : Array.Empty<T>();
        }
    }

    private void SetPublishedList<T>(IReadOnlyList<T> value, [CallerMemberName] string property = "")
    {
        var frozen = Array.AsReadOnly(value.ToArray());
        lock (_stepPublicationGate)
        {
            if (_activeStep.Value is { } step)
            {
                if (!step.Finished) step.Pending[property] = frozen;
                return;
            }
            _publishedLists[property] = frozen;
            _propertyVersions[property] = _propertyVersions.GetValueOrDefault(property) + 1;
        }
    }

    // Source notifications are buffered as well: UI handlers cannot see partial or abandoned outputs.
    private new void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        lock (_stepPublicationGate)
            if (_activeStep.Value is { } step)
            {
                if (!step.Finished && propertyName is not null) step.Notifications.Add(propertyName);
                return;
            }
        base.OnPropertyChanged(propertyName);
    }

    internal void BeginMeasuredCollectionRound()
    {
        lock (_stepPublicationGate)
        {
            _stepRound++;
            foreach (var step in _stepLeases.Values) step.Finished = true;
            _stepLeases.Clear();
        }
    }

    internal CollectionStepLease BeginMeasuredStep(string name, int budget, CancellationToken cancellation)
    {
        if (budget < 0) throw new ArgumentOutOfRangeException(nameof(budget));
        lock (_stepPublicationGate)
        {
            if (_stepLeases.TryGetValue(name, out var prior)) prior.Finished = true;
            // Clear the whole declared output before source work begins, including a source which
            // blocks before its first setter. Never retain a prior successful measurement.
            if (MeasuredStepOutputs.TryGetValue(name, out var outputs))
                foreach (string property in outputs)
                {
                    _publishedLists.Remove(property);
                    _propertyVersions[property] = _propertyVersions.GetValueOrDefault(property) + 1;
                }
            var step = new CollectionStepLease
            {
                Name = name, Round = _stepRound, Budget = budget, Cancellation = cancellation,
                Input = new(_publishedLists, StringComparer.Ordinal),
                Versions = new(_propertyVersions, StringComparer.Ordinal),
            };
            _stepLeases[name] = step;
            return step;
        }
    }

    internal void RunMeasuredStep(CollectionStepLease step, Action action)
    {
        var previous = _activeStep.Value;
        _activeStep.Value = step;
        try { step.Cancellation.ThrowIfCancellationRequested(); action(); }
        finally { _activeStep.Value = previous; }
    }

    internal void RevokeMeasuredStep(CollectionStepLease step)
    {
        lock (_stepPublicationGate)
        {
            step.Finished = true;
            step.Pending.Clear();
            step.KnowledgeState = null;
        }
    }

    internal bool CommitMeasuredStep(CollectionStepLease step)
    {
        string[] notifications;
        lock (_stepPublicationGate)
        {
            bool expired = step.Budget > 0 && Stopwatch.GetElapsedTime(step.Started).TotalMilliseconds >= step.Budget;
            if (step.Finished || step.Round != _stepRound || step.Cancellation.IsCancellationRequested || expired
                || !_stepLeases.TryGetValue(step.Name, out var current) || !ReferenceEquals(current, step)
                || step.Pending.Keys.Any(p => _propertyVersions.GetValueOrDefault(p) != step.Versions.GetValueOrDefault(p)))
            {
                RevokeMeasuredStep(step);
                return false;
            }
            if (step.KnowledgeState is KnowledgePackCollectionState knowledge)
                lock (_knowledgePackLock)
                {
                    if (knowledge.Generation != _knowledgePackGeneration)
                    {
                        RevokeMeasuredStep(step);
                        return false;
                    }
                    Volatile.Write(ref _knowledgePackState, knowledge);
                }
            foreach (var (property, value) in step.Pending)
            {
                _publishedLists[property] = value;
                _propertyVersions[property] = _propertyVersions.GetValueOrDefault(property) + 1;
            }
            step.Finished = true;
            notifications = step.Notifications.Append(nameof(AllFacts)).Append(nameof(FirmwareSecurityRows)).Distinct().ToArray();
        }
        foreach (string property in notifications) base.OnPropertyChanged(property);
        return true;
    }

    private bool StageKnowledgePack(KnowledgePackCollectionState state)
    {
        lock (_stepPublicationGate)
        {
            if (_activeStep.Value is not { } step) return false;
            if (!step.Finished) step.KnowledgeState = state;
            return true;
        }
    }
    // Declared outputs let a source that blocks before any setter clear prior values too.
    private static readonly IReadOnlyDictionary<string, string[]> MeasuredStepOutputs =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["LoadDriverInspection"] = [nameof(DriverInspectionFacts)],
        ["LoadSetupTimeline"] = [nameof(SetupTimelineFacts)],
        ["LoadEtlReadback"] = [nameof(EtlReadbackFacts)],
        ["LoadEtwFilterView"] = [nameof(EtwFilterViewFacts)],
        ["LoadFsMetadataLatency"] = [nameof(FsMetadataLatencyFacts)],
        ["LoadPresentObservation"] = [nameof(PresentObservationFacts)],
        ["LoadSrumReadback"] = [nameof(SrumReadbackFacts)],
        ["LoadAmcache"] = [nameof(AmcacheFacts)],
        ["LoadEspScan"] = [nameof(EspScanFacts)],
        ["LoadAudioEndpoints"] = [nameof(AudioEndpointFacts)],
        ["LoadBootTiming"] = [nameof(BootTimingFacts)],
        ["LoadNetOffload"] = [nameof(NetOffloadFacts)],
        ["LoadListenPorts"] = [nameof(ListenPortFacts)],
        ["LoadLocalSecurityAudit"] = [nameof(LocalSecurityAuditFacts)],
        ["LoadDeepTest"] = [nameof(DeepTestFacts)],
        ["LoadSmartLookupStats"] = [nameof(SmartLookupFacts)],
        ["LoadBuiltinKnowledge"] = [nameof(BuiltinKnowledgeFacts)],
        ["LoadEventIdEvidence"] = [nameof(EventIdEvidenceFacts)],
        ["LoadDeviceTruth"] = [nameof(DeviceTreeFacts), nameof(DeviceTruthFacts), nameof(UsbHubFacts), nameof(XhciFacts)],
        ["LoadMeasurementRepeat"] = [nameof(MeasurementRepeatFacts)],
        ["LoadBcdElements"] = [nameof(BcdElementsFacts), nameof(BootOrderFacts)],
        ["LoadBatteryHealth"] = [nameof(BatteryHealthFacts)],
        ["LoadEdidCta"] = [nameof(EdidCtaFacts)],
        ["LoadVbsState"] = [nameof(CredentialGuardFacts), nameof(VbsServiceFacts), nameof(VbsStateFacts)],
        ["LoadSelfIntegrity"] = [nameof(SelfIntegrityFacts)],
        ["LoadCveOffline"] = [nameof(CveFacts)],
        ["LoadServerCompliance"] = [nameof(ServerComplianceFacts)],
        ["LoadServerRoleDeep"] = [nameof(ServerRoleDeepFacts)],
        ["LoadServerRoleConditional"] = [nameof(ServerRoleConditionalFacts)],
        ["LoadServerRoleFilePrint"] = [nameof(ServerRoleFilePrintFacts)],
        ["LoadDiskFull"] = [nameof(DiskFullFacts)],
        ["LoadFreezeDiagnosis"] = [nameof(FreezeFacts)],
        ["LoadMaintenance"] = [nameof(MaintenanceFacts)],
        ["LoadEnvironmentRuntime"] = [nameof(EnvironmentRuntimeFacts)],
        ["LoadClosing"] = [nameof(ClosingFacts)],
        ["LoadQueryInsight"] = [nameof(QueryInsightFacts)],
        ["LoadChecklist"] = [nameof(ChecklistFacts)],
        ["LoadTrustOps"] = [nameof(TrustOpsFacts)],
        ["LoadZeroTrust"] = [nameof(ZeroTrustFacts)],
        ["LoadDataSecurity"] = [nameof(DataSecurityFacts)],
        ["LoadEndpointPolicy"] = [nameof(EndpointPolicyFacts)],
        ["LoadScenarios"] = [nameof(ScenarioFacts), nameof(ScenarioSecondWaveFacts)],
        ["LoadMultimedia"] = [nameof(MediaProtectionFacts), nameof(MultimediaFacts)],
        ["LoadExportCache"] = [nameof(ExportCacheFacts)],
        ["LoadMaintenanceDashboard"] = [nameof(MaintenanceDashboardFacts)],
        ["LoadVolumeEncryption"] = [nameof(VolumeEncryptionFacts)],
        ["LoadQueryGovernance"] = [nameof(QueryGovernanceFacts)],
        ["LoadInterchangeReports"] = [nameof(InterchangeReportFacts)],
        ["LoadAutomationGuidance"] = [nameof(AutomationGuidanceFacts), nameof(ServiceModeFacts)],
        ["LoadRecoveryPowerInterop"] = [nameof(RecoveryPowerInteropFacts)],
        ["LoadEnvironmentDiagnostics"] = [nameof(EnvironmentDiagnosticsFacts)],
        ["LoadAdvancedSupplement"] = [nameof(AdvancedSupplementFacts)],
        ["LoadOperationsInventory"] = [nameof(OperationsInventoryFacts)],
        ["LoadNetworkSystemInventory"] = [nameof(NetworkSystemInventoryFacts)],
        ["LoadInventoryGovernance"] = [nameof(InventoryGovernanceFacts)],
        ["LoadNetworkSecurityInventory"] = [nameof(NetworkSecurityInventoryFacts)],
        ["LoadFinalInventory"] = [nameof(FinalInventoryFacts)],
        ["LoadRecoveryInventory"] = [nameof(RecoveryInventoryFacts)],
        ["LoadRecoveryDisplay"] = [nameof(RecoveryDisplayFacts)],
        ["LoadSecurityAuditSupplement"] = [nameof(SecurityAuditSupplementFacts)],
        ["LoadLifecycleMaintenance"] = [nameof(LifecycleMaintenanceFacts)],
        ["LoadFirmwareAudit"] = [nameof(FirmwareAuditFacts)],
        ["LoadPlatformDeepDive"] = [nameof(PlatformDeepDiveFacts)],
        ["LoadPlatformExpansion"] = [nameof(PlatformExpansionFacts)],
        ["LoadPlatformReconciliation"] = [nameof(PlatformReconciliationFacts)],
        ["LoadStorageScenarioReconciliation"] = [nameof(StorageScenarioReconciliationFacts)],
        ["LoadPerformanceObservation"] = [nameof(PerformanceObservationFacts), nameof(ServiceBootFacts)],
        ["LoadDeepBenchSecondWave"] = [nameof(DeepBenchSecondWaveFacts)],
        ["LoadGovernanceKnowledge"] = [nameof(GovernanceKnowledgeFacts)],
        ["LoadBusDeepDive"] = [nameof(BusDeepDiveFacts)],
        ["LoadBusCapability"] = [nameof(BusCapabilityFacts)],
        ["LoadEngineeringGovernance"] = [nameof(EngineeringGovernanceFacts)],
        ["LoadVisualization"] = [nameof(VisualizationFacts)],
        ["LoadOfflineAnalysis"] = [nameof(OfflineAnalysisFacts)],
        ["LoadProductPlatform"] = [nameof(ProductPlatformFacts)],
        ["LoadMeasurementMethodology"] = [nameof(MeasurementMethodologyFacts)],
        ["LoadLifecycleSecurity"] = [nameof(LifecycleSecurityFacts)],
        ["LoadDeepBenchMethodology2"] = [nameof(DeepBenchMethodology2Facts)],
        ["LoadEvidenceExport"] = [nameof(EvidenceExportFacts)],
        ["LoadExportUx"] = [nameof(ExportUxFacts)],
        ["LoadUserExperience2"] = [nameof(UserExperience2Facts)],
        ["LoadGpuDeep"] = [nameof(GpuDeepFacts)],
        ["LoadFirmwareDeep"] = [nameof(FirmwareDeepFacts)],
        ["LoadEngineeringGovernance2"] = [nameof(EngineeringGovernance2Facts)],
        ["LoadStorageDeep"] = [nameof(StorageDeepFacts)],
        ["LoadFileSystemVolume"] = [nameof(FileSystemVolumeFacts)],
        ["LoadIscsiSession"] = [nameof(IscsiSessionFacts)],
        ["LoadHyperVInventory"] = [nameof(HyperVInventoryFacts)],
        ["LoadBaselineForecast"] = [nameof(BaselineForecastFacts)],
        ["LoadDevDiagCorrelation"] = [nameof(DevDiagCorrelationFacts)],
        ["LoadSecurityAuditDeep"] = [nameof(SecurityAuditDeepFacts)],
        ["LoadBitLockerRecovery"] = [nameof(BitLockerRecoveryFacts)],
        ["LoadAcpiDeep"] = [nameof(AcpiDeepFacts)],
        ["LoadCppcCapability"] = [nameof(CppcCapabilityFacts)],
        ["LoadMousePollRate"] = [nameof(MousePollRateFacts)],
        ["LoadDataSecurityDeep"] = [nameof(DataSecurityDeepFacts)],
        ["LoadScenarioThirdWave"] = [nameof(ScenarioThirdWaveFacts)],
        ["LoadSbom"] = [nameof(SbomFacts)],
        ["LoadLifecycleReports"] = [nameof(LifecycleReportsFacts)],
        ["LoadGovernanceExtra"] = [nameof(GovernanceExtraFacts)],
        ["LoadFsForensics"] = [nameof(FsForensicFacts)],
        ["LoadPlatformFacts"] = [nameof(AssetFacts), nameof(BatteryStateFacts), nameof(BootFastStartupFacts), nameof(FirmwareDocReconcileFacts), nameof(FirmwareModeFacts), nameof(FirmwareSettingsReachFacts), nameof(FirmwareUpdatableFacts), nameof(FirmwareVariableSurfaceFacts), nameof(MemMmioFacts), nameof(MicrocodeVersionFacts), nameof(MonitorFacts), nameof(OptionRomFacts), nameof(PeripheralFirmwareFacts), nameof(PeripheralFirmwareInventoryFacts), nameof(PlatformFacts), nameof(PpttFacts), nameof(RoleFacts), nameof(ServerModeFacts), nameof(SmbiosCrossFacts), nameof(SmbiosDeepFacts), nameof(SmbiosIdentityFacts), nameof(SmbiosMemoryMapFacts), nameof(SmbiosPowerFacts), nameof(SmbiosProcessorFacts), nameof(SmbiosStructureFacts), nameof(SmbiosTpmFacts), nameof(SmbiosType45Facts), nameof(SurveillancePlanFacts), nameof(ThermalReachFacts), nameof(UefiBootOrderFacts)],
        ["LoadAcpi"] = [nameof(AcpiFacts)],
    };
}

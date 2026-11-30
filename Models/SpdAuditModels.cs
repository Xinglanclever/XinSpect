namespace XinSpect;

/// <summary>SPD 稽核的四種結論；「可疑」不是重刷定論。</summary>
public enum SpdAuditVerdict
{
    Consistent,
    Conflict,
    MissingData,
    Suspicious,
}

public enum SpdAuditSourceKind
{
    NativeSpd,
    CpuZ,
    Smbios,
    CurrentTimings,
}

/// <summary>
/// Locator 的物理定位範圍。相同文字不證明相同範圍；原生匯流排地址與 CPU-Z 插槽編號
/// 不可自行宣告為 SMBIOS 插槽。只有獨立映射已建立時，呼叫端才可明確提供對應範圍。
/// </summary>
public enum SpdAuditLocatorScope
{
    Unspecified,
    SmbiosPhysicalSlot,
}

public enum SpdAuditField
{
    SourceAvailability,
    Checksum,
    JedecVendor,
    PartNumber,
    SerialNumber,
    Capacity,
    Speed,
    ManufactureDate,
    CurrentTimings,
}

/// <summary>
/// 跨來源比較用的正規化 adapter 輸入。既有 CPU-Z 模型沒有序號；呼叫端若另有可信值，
/// 可用 record 的 <c>with</c> 補入，而不必改動既有模型。
/// </summary>
public sealed record SpdAuditSourceInput(
    SpdAuditSourceKind Kind,
    string Source,
    string? Locator = null,
    string? Vendor = null,
    string? PartNumber = null,
    string? SerialNumber = null,
    int? CapacityMiB = null,
    int? SpeedMTs = null,
    int? ManufactureYear = null,
    int? ManufactureWeek = null,
    bool? BaseCrcValid = null,
    bool? ModuleCrcValid = null,
    bool? VendorParityValid = null,
    string? ChecksumText = null,
    SpdAuditLocatorScope LocatorScope = SpdAuditLocatorScope.Unspecified);

/// <summary>單一 finding 內的一筆可追溯證據。</summary>
public sealed record SpdAuditEvidence(SpdAuditSourceKind Kind, string Source, string Value);

/// <summary>欄位級稽核 finding；每一筆都帶來源及其實際值。</summary>
public sealed record SpdAuditFinding(
    SpdAuditField Field,
    SpdAuditVerdict Verdict,
    string Summary,
    IReadOnlyList<SpdAuditEvidence> Evidence);

/// <summary>每個原生 SPD 插槽的完整證據與保守結論。</summary>
public sealed record SpdSlotAudit(
    string Slot,
    SpdAuditVerdict Verdict,
    string Summary,
    IReadOnlyList<SpdAuditSourceInput> Sources,
    IReadOnlyList<SpdAuditFinding> Findings);

/// <summary>所選記憶體數量的全機背景證據，不假裝是單條 DIMM 的專屬值。原始值保留，逐量狀態與範圍決定能否作目前值比較。</summary>
/// <remarks>四參數建構介面保留；未明確提供來源中繼資料的舊物件預設 Unknown，不把有值當成已確認目前值。來源更新時間仍未知。</remarks>
public sealed record CurrentMemoryTimingEvidence(
    string Source,
    string? MemoryType,
    int? DataRateMTs,
    string? PrimaryTimings)
{
    public string? TimingFactSource { get; init; }
    public string? RateFactSource { get; init; }
    public string? RateText { get; init; }
    public FactAvailability TimingFactAvailability { get; init; } = FactAvailability.Unknown;
    public FactAvailability RateFactAvailability { get; init; } = FactAvailability.Unknown;
    public FactTrustLevel TimingFactTrust { get; init; } = FactTrustLevel.Unknown;
    public FactTrustLevel RateFactTrust { get; init; } = FactTrustLevel.Unknown;
    public string? TimingFactReason { get; init; }
    public string? RateFactReason { get; init; }
    public bool TimingIsJedecReference { get; init; }
    public bool RateIsConfigured { get; init; }
    public bool RateIsJedecReference { get; init; }
}

/// <summary>純稽核入口；NativeSpd 順序就是輸出插槽順序。</summary>
public sealed record SpdAuditInput(
    IReadOnlyList<SpdAuditSourceInput> NativeSpd,
    IReadOnlyList<SpdAuditSourceInput> CpuZ,
    IReadOnlyList<SpdAuditSourceInput> Smbios,
    CurrentMemoryTimingEvidence? CurrentTimings = null);

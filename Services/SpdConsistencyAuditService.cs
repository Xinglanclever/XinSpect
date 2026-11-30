using System.Globalization;
using System.Text.RegularExpressions;

namespace XinSpect;

/// <summary>以原生 SPD 為主證據，將 CPU-Z、SMBIOS 與全機目前時序做保守的一致性稽核。</summary>
public static class SpdConsistencyAuditService
{
    private static readonly HashSet<string> GenericValues = new(StringComparer.OrdinalIgnoreCase)
    {
        "", "—", "-", "unknown", "not specified", "not available", "not applicable", "n/a", "na",
        "none", "null", "default string", "system serial number", "system product name", "system version",
        "system manufacturer", "to be filled by o.e.m.",
        "to be filled by oem", "manufacturer", "part number", "serial number", "00000000",
        "0000000000000000", "ffffffff", "ffffffffffffffff",
    };

    public static SpdAuditSourceInput FromNative(SpdDirectRead read, string? locator = null)
    {
        ArgumentNullException.ThrowIfNull(read);
        var s = read.Decoded;
        return new SpdAuditSourceInput(
            SpdAuditSourceKind.NativeSpd,
            $"原生 SPD ・ {read.Bus} ・ 0x{read.Address:X2}",
            locator,
            s.ModuleManufacturer.Name,
            s.PartNumber,
            s.SerialHex,
            Positive(s.Geometry.CapacityMib),
            Positive(s.Timings.MaxJedecDataRate),
            s.ManufactureYear,
            s.ManufactureWeek,
            s.BaseCrc.Valid,
            s.ModuleCrc.Valid,
            s.ModuleManufacturer.ParityOk,
            $"基本段：存 0x{s.BaseCrc.Stored:X4}／算 0x{s.BaseCrc.Computed:X4}；模組段：存 0x{s.ModuleCrc.Stored:X4}／算 0x{s.ModuleCrc.Computed:X4}");
    }

    public static SpdAuditSourceInput FromCpuZ(SpdModule module)
    {
        ArgumentNullException.ThrowIfNull(module);
        ParseManufactureDate(module.ManufacturingDate, out int? year, out int? week);
        return new SpdAuditSourceInput(
            SpdAuditSourceKind.CpuZ,
            NonGeneric(module.Source) ?? "CPU-Z 報告",
            module.Slot,
            module.Manufacturer,
            module.PartNumber,
            CapacityMiB: ParseCapacityMiB(module.Size),
            SpeedMTs: ParseSpeedMTs(module.MaxJedec) ?? ParseSpeedMTs(module.MaxBandwidth),
            ManufactureYear: year,
            ManufactureWeek: week);
    }

    public static SpdAuditSourceInput FromSmbios(SmbiosDimmRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new SpdAuditSourceInput(
            SpdAuditSourceKind.Smbios,
            "SMBIOS Type 17",
            JoinLocator(row.Locator, row.Bank),
            row.Manufacturer,
            row.Part,
            row.Serial,
            ParseCapacityMiB(row.Size),
            ParseSpeedMTs(row.Speed),
            LocatorScope: SpdAuditLocatorScope.SmbiosPhysicalSlot);
    }

    public static CurrentMemoryTimingEvidence? FromCurrentTimings(MemoryTimings? timings)
    {
        if (timings is null) return null;
        // Share the snapshot/AI quantity rules, including partial primary timing and JEDEC Unknown.
        // Loaded does not establish rate scope, source trust or confirmation.
        var facts = EvidenceLabService.CollectMemoryTimingFacts(timings, DateTimeOffset.UnixEpoch);
        var timingFact = facts.FirstOrDefault(x => x.Key == "memory.current");
        var rateFact = facts.FirstOrDefault(x => x.Key == "memory.rate");
        if (timingFact is null && rateFact is null) return null;
        int? rate = ParseSpeedMTs(rateFact?.Value);
        return new CurrentMemoryTimingEvidence(
            string.IsNullOrWhiteSpace(timings.SourceText) ? "目前時序（來源未標示）" : timings.SourceText,
            NonGeneric(timings.MemoryTypeText),
            rate,
            timingFact?.Value)
        {
            TimingFactSource = timingFact?.Source ?? timings.TimingFactSource,
            RateFactSource = rateFact?.Source ?? timings.RateFactSource,
            RateText = rateFact?.Value ?? timings.DataRateText,
            TimingFactAvailability = timingFact?.Availability
                ?? FactStateLattice.Weakest(timings.TimingFactAvailability, FactAvailability.Unknown),
            RateFactAvailability = rateFact?.Availability
                ?? FactStateLattice.Weakest(timings.RateFactAvailability, FactAvailability.Unknown),
            TimingFactTrust = timingFact?.Trust ?? timings.TimingFactTrust ?? FactTrustLevel.Unknown,
            RateFactTrust = rateFact?.Trust ?? timings.RateFactTrust ?? FactTrustLevel.Unknown,
            TimingFactReason = timingFact?.UnavailableReason ?? timings.TimingFactReason,
            RateFactReason = rateFact?.UnavailableReason ?? timings.RateFactReason,
            TimingIsJedecReference = timings.IsJedecReference,
            RateIsConfigured = timings.RateIsConfigured,
            RateIsJedecReference = timings.RateIsJedecReference
                || timings.IsJedecReference && (string.IsNullOrWhiteSpace(timings.RateFactSource)
                    || timings.RateFactSource.Trim() is "—" or "-"),
        };
    }

    public static IReadOnlyList<SpdSlotAudit> Audit(SpdAuditInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var native = input.NativeSpd.Where(x => x.Kind == SpdAuditSourceKind.NativeSpd).ToList();
        var cpuz = input.CpuZ.Where(x => x.Kind == SpdAuditSourceKind.CpuZ).ToList();
        var smbios = input.Smbios.Where(x => x.Kind == SpdAuditSourceKind.Smbios).ToList();
        var cpuzMatches = Match(native, cpuz);
        var smbiosMatches = Match(native, smbios);
        var results = new List<SpdSlotAudit>(native.Count);

        for (int i = 0; i < native.Count; i++)
        {
            var primary = native[i];
            SpdAuditSourceInput? c = cpuzMatches[i];
            SpdAuditSourceInput? s = smbiosMatches[i];
            var sources = new List<SpdAuditSourceInput> { primary };
            if (c is not null) sources.Add(c);
            if (s is not null) sources.Add(s);
            if (input.CurrentTimings is { } t)
                sources.Add(CurrentSource(t));

            var findings = BuildFindings(primary, c, s, input.CurrentTimings);
            var verdict = Overall(findings);
            results.Add(new SpdSlotAudit(
                NonGeneric(primary.Locator) ?? $"DIMM #{i + 1}（原生 SPD）",
                verdict,
                Summary(verdict),
                sources,
                findings));
        }
        return results;
    }

    public static IReadOnlyList<SpdSlotAudit> Audit(
        IEnumerable<SpdDirectRead> native,
        IEnumerable<SpdModule>? cpuz = null,
        IEnumerable<SmbiosDimmRow>? smbios = null,
        MemoryTimings? currentTimings = null)
    {
        var n = native.Select(x => FromNative(x)).ToList();
        var c = cpuz?.Select(FromCpuZ).ToList() ?? [];
        var s = smbios?.Where(x => !IsUninstalled(x.Size)).Select(FromSmbios).ToList() ?? [];
        return Audit(new SpdAuditInput(n, c, s, FromCurrentTimings(currentTimings)));
    }

    private static List<SpdAuditSourceInput?> Match(
        IReadOnlyList<SpdAuditSourceInput> native,
        IReadOnlyList<SpdAuditSourceInput> candidates)
    {
        var result = Enumerable.Repeat<SpdAuditSourceInput?>(null, native.Count).ToList();
        var unused = new HashSet<int>(Enumerable.Range(0, candidates.Count));
        var nativeSerials = native.Select(x => ValidSerial(x.SerialNumber)).ToArray();
        var candidateSerials = candidates.Select(x => ValidSerial(x.SerialNumber)).ToArray();

        // Locator text binds a physical slot only with an independently established shared
        // scope and uniqueness in both complete inventories. Keep actual serial conflicts.
        for (int i = 0; i < native.Count; i++)
        {
            if (native[i].LocatorScope != SpdAuditLocatorScope.SmbiosPhysicalSlot) continue;
            string? locator = IdentityValue(native[i].Locator);
            if (locator is null || native.Count(x => SameScopedLocator(x, native[i])) != 1) continue;
            var exact = Enumerable.Range(0, candidates.Count)
                .Where(j => SameScopedLocator(candidates[j], native[i])).ToArray();
            if (exact.Length != 1 || !unused.Contains(exact[0])) continue;
            result[i] = candidates[exact[0]];
            unused.Remove(exact[0]);
        }

        // A valid equal serial must be unique in both complete inventories. Part/vendor,
        // capacity, speed, date and residual one-to-one counts do not establish identity.
        for (int i = 0; i < native.Count; i++)
        {
            if (result[i] is not null || nativeSerials[i] is not { } serial
                || nativeSerials.Count(x => x == serial) != 1) continue;
            var exact = Enumerable.Range(0, candidates.Count)
                .Where(j => candidateSerials[j] == serial).ToArray();
            if (exact.Length != 1 || !unused.Contains(exact[0])) continue;
            result[i] = candidates[exact[0]];
            unused.Remove(exact[0]);
        }
        return result;

        static bool SameScopedLocator(SpdAuditSourceInput a, SpdAuditSourceInput b)
            => a.LocatorScope == SpdAuditLocatorScope.SmbiosPhysicalSlot
            && a.LocatorScope == b.LocatorScope
            && IdentityValue(a.Locator) is { } left && IdentityValue(b.Locator) == left;

    }

    private static string? IdentityValue(string? value)
    {
        string? normalized = Normalize(value);
        if (string.IsNullOrEmpty(normalized)) return null;
        // Firmware may decorate generic placeholders with punctuation or whitespace.
        return GenericValues.Any(x => Regex.Replace(x, "[^A-Z0-9]", "", RegexOptions.IgnoreCase)
            .ToUpperInvariant() == normalized) ? null : normalized;
    }

    private static string? ValidSerial(string? value)
    {
        string? serial = IdentityValue(value);
        return serial is null || serial.All(x => x == '0') || serial.All(x => x == 'F') ? null : serial;
    }

    private static List<SpdAuditFinding> BuildFindings(
        SpdAuditSourceInput native,
        SpdAuditSourceInput? cpuz,
        SpdAuditSourceInput? smbios,
        CurrentMemoryTimingEvidence? current)
    {
        var list = new List<SpdAuditFinding>();
        AddChecksum(list, native);
        AddTextComparison(list, SpdAuditField.JedecVendor, "JEDEC 廠商", native, cpuz, smbios,
            x => x.Vendor, native.VendorParityValid);
        AddTextComparison(list, SpdAuditField.PartNumber, "料號", native, cpuz, smbios, x => x.PartNumber);
        AddTextComparison(list, SpdAuditField.SerialNumber, "序號", native, cpuz, smbios, x => x.SerialNumber);
        AddNumberComparison(list, SpdAuditField.Capacity, "容量", "MiB", native, cpuz, smbios, x => x.CapacityMiB);
        AddNumberComparison(list, SpdAuditField.Speed, "JEDEC 速度", "MT/s", native, cpuz, smbios, x => x.SpeedMTs);
        AddManufactureDate(list, native, cpuz, smbios);
        AddSourceAvailability(list, cpuz, smbios);
        AddCurrentTimings(list, native, current);
        AddSuspicionAssessment(list);
        return list;
    }

    private static void AddChecksum(List<SpdAuditFinding> list, SpdAuditSourceInput native)
    {
        var evidence = Evidence(native, native.ChecksumText
            ?? $"基本段 {BoolText(native.BaseCrcValid)}；模組段 {BoolText(native.ModuleCrcValid)}");
        bool known = native.BaseCrcValid.HasValue && native.ModuleCrcValid.HasValue;
        bool bad = native.BaseCrcValid == false || native.ModuleCrcValid == false;
        list.Add(new SpdAuditFinding(
            SpdAuditField.Checksum,
            !known ? SpdAuditVerdict.MissingData : bad ? SpdAuditVerdict.Conflict : SpdAuditVerdict.Consistent,
            !known ? "原生 SPD 沒有可核對的 CRC 狀態。"
                : bad ? "至少一段 SPD CRC 不符；這證明受校驗區內容與儲存 CRC 不一致，但單獨不足以判定原因。"
                : "原生 SPD 的基本段與模組段 CRC 均一致。",
            [evidence]));
    }

    private static void AddTextComparison(
        List<SpdAuditFinding> list,
        SpdAuditField field,
        string label,
        SpdAuditSourceInput native,
        SpdAuditSourceInput? cpuz,
        SpdAuditSourceInput? smbios,
        Func<SpdAuditSourceInput, string?> selector,
        bool? nativeValidity = null)
    {
        string? ComparableValue(SpdAuditSourceInput x)
            => field == SpdAuditField.SerialNumber && ValidSerial(selector(x)) is null ? null : selector(x);
        var values = PresentValues(native, cpuz, smbios, ComparableValue);
        var evidence = SourceEvidence(native, cpuz, smbios, x => Display(ComparableValue(x)));
        bool primaryPresent = NonGeneric(ComparableValue(native)) is not null;
        bool conflict = primaryPresent && values.Any(x => x.Source != native &&
            !EqualValue(ComparableValue(native), ComparableValue(x.Source)));
        bool parityBad = nativeValidity == false;
        var verdict = conflict ? SpdAuditVerdict.Conflict
            : parityBad ? SpdAuditVerdict.Suspicious
            : !primaryPresent || values.Count < 2 ? SpdAuditVerdict.MissingData
            : SpdAuditVerdict.Consistent;
        string summary = conflict ? $"{label}在來源間矛盾。"
            : parityBad ? $"原生 SPD 的{label}代碼可辨識，但 JEDEC 奇同位不正確；保守列為可疑資料，不推定重刷。"
            : !primaryPresent ? $"原生 SPD 沒有可用的{label}。"
            : values.Count < 2 ? $"只有原生 SPD 提供可用的{label}，沒有第二來源可交叉核對。"
            : $"各可用來源的{label}一致。";
        list.Add(new SpdAuditFinding(field, verdict, summary, evidence));
    }

    private static void AddNumberComparison(
        List<SpdAuditFinding> list,
        SpdAuditField field,
        string label,
        string unit,
        SpdAuditSourceInput native,
        SpdAuditSourceInput? cpuz,
        SpdAuditSourceInput? smbios,
        Func<SpdAuditSourceInput, int?> selector)
    {
        var sources = Existing(native, cpuz, smbios);
        int? primary = selector(native) is > 0 ? selector(native) : null;
        var usable = sources.Where(x => selector(x) is > 0).ToList();
        bool conflict = primary.HasValue && usable.Any(x => x != native && selector(x) != primary);
        var verdict = conflict ? SpdAuditVerdict.Conflict
            : !primary.HasValue || usable.Count < 2 ? SpdAuditVerdict.MissingData
            : SpdAuditVerdict.Consistent;
        string summary = conflict ? $"{label}在來源間矛盾。"
            : !primary.HasValue ? $"原生 SPD 無法提供可用的{label}。"
            : usable.Count < 2 ? $"只有原生 SPD 提供可用的{label}，沒有第二來源可交叉核對。"
            : $"各可用來源的{label}一致。";
        var evidence = sources.Select(x => Evidence(x,
            selector(x) is > 0 ? $"{selector(x)} {unit}" : "缺資料／通用值")).ToList();
        list.Add(new SpdAuditFinding(field, verdict, summary, evidence));
    }

    private static void AddManufactureDate(
        List<SpdAuditFinding> list,
        SpdAuditSourceInput native,
        SpdAuditSourceInput? cpuz,
        SpdAuditSourceInput? smbios)
    {
        var sources = Existing(native, cpuz, smbios)
            .Where(x => x.ManufactureYear is > 0 && x.ManufactureWeek is >= 1 and <= 53).ToList();
        if (sources.Count == 0) return; // 需求：只有資料存在才顯示。
        string Date(SpdAuditSourceInput x) => $"{x.ManufactureYear}-W{x.ManufactureWeek:00}";
        bool primary = native.ManufactureYear is > 0 && native.ManufactureWeek is >= 1 and <= 53;
        bool conflict = primary && sources.Any(x => x != native && Date(x) != Date(native));
        var verdict = conflict ? SpdAuditVerdict.Conflict
            : !primary || sources.Count < 2 ? SpdAuditVerdict.MissingData
            : SpdAuditVerdict.Consistent;
        list.Add(new SpdAuditFinding(
            SpdAuditField.ManufactureDate,
            verdict,
            conflict ? "製造週年在來源間矛盾。"
                : !primary ? "其他來源有製造週年，但原生 SPD 沒有有效日期。"
                : sources.Count < 2 ? "原生 SPD 有製造週年，但沒有第二來源可核對。"
                : "各可用來源的製造週年一致。",
            sources.Select(x => Evidence(x, Date(x))).ToList()));
    }

    private static void AddSourceAvailability(
        List<SpdAuditFinding> list,
        SpdAuditSourceInput? cpuz,
        SpdAuditSourceInput? smbios)
    {
        var missing = new List<string>();
        if (cpuz is null) missing.Add("CPU-Z");
        if (smbios is null) missing.Add("SMBIOS");
        if (missing.Count == 0) return;
        list.Add(new SpdAuditFinding(
            SpdAuditField.SourceAvailability,
            SpdAuditVerdict.MissingData,
            $"缺少可安全配對的{string.Join("、", missing)}插槽資料；尚無唯一有效相同序號或已確認共同範圍的唯一 locator，未把型號或清單順序當作實體身份。",
            missing.Select(x => new SpdAuditEvidence(
                x == "CPU-Z" ? SpdAuditSourceKind.CpuZ : SpdAuditSourceKind.Smbios,
                x,
                "缺資料／無法唯一配對")).ToList()));
    }

    private static void AddCurrentTimings(
        List<SpdAuditFinding> list,
        SpdAuditSourceInput native,
        CurrentMemoryTimingEvidence? current)
    {
        if (current is null) return;
        var timingState = TimingState(current);
        var rateState = RateState(current);
        string timingLabel = current.TimingIsJedecReference ? "目前時序（僅有 JEDEC 基準）" : "目前時序";
        string rateLabel = current.RateIsJedecReference ? "目前資料速率（僅有 JEDEC 標稱）"
            : current.RateIsConfigured ? "設定資料速率（WMI 回報）" : "目前資料速率";
        var evidence = new List<SpdAuditEvidence>
        {
            new(SpdAuditSourceKind.NativeSpd, native.Source,
                native.SpeedMTs is > 0 ? $"最高 JEDEC {native.SpeedMTs} MT/s" : "最高 JEDEC 速度缺資料"),
            new(SpdAuditSourceKind.CurrentTimings, NonGeneric(current.TimingFactSource) ?? current.Source,
                Quantity(timingLabel, current.PrimaryTimings, timingState, current.TimingFactTrust, current.TimingFactReason)),
            new(SpdAuditSourceKind.CurrentTimings, NonGeneric(current.RateFactSource) ?? current.Source,
                Quantity(rateLabel, NonGeneric(current.RateText)
                    ?? (current.DataRateMTs is > 0 ? current.DataRateMTs + " MT/s" : null),
                    rateState, current.RateFactTrust, current.RateFactReason)),
        };
        bool confirmedCurrentRate = rateState == FactAvailability.Present
            && !current.RateIsConfigured && !current.RateIsJedecReference;
        bool exceeds = native.SpeedMTs is > 0 && confirmedCurrentRate && current.DataRateMTs > native.SpeedMTs;
        bool completeCurrent = confirmedCurrentRate && timingState == FactAvailability.Present
            && !current.TimingIsJedecReference;
        list.Add(new SpdAuditFinding(
            SpdAuditField.CurrentTimings,
            exceeds ? SpdAuditVerdict.Suspicious : completeCurrent ? SpdAuditVerdict.Consistent : SpdAuditVerdict.MissingData,
            exceeds
                ? "目前全機資料速率高於此模組的最高 JEDEC 速率；可能來自 XMP／超頻，不能據此判定 SPD 異常。"
                : completeCurrent ? "已附上全機目前時序作背景證據；它不是單一插槽專屬讀值，不參與身份矛盾判定。"
                : "已保留全機記憶體背景證據及逐量來源／狀態；設定值、JEDEC 基準及未確認值不當作目前運行值，也不據此判定超出 JEDEC。",
            evidence));

        static string Quantity(string label, string? value, FactAvailability state, FactTrustLevel trust, string? reason)
        {
            string content = NonGeneric(value) is not { } raw ? "未取得值"
                : state == FactAvailability.Present ? raw : "保留內容（不得當成已確認目前值）：" + raw;
            return $"{label}：{content}；可用性：{state}（{FactStateLattice.Describe(state)}）；信任：{trust}"
                + (string.IsNullOrWhiteSpace(reason) ? "" : "；原因：" + reason);
        }
    }

    private static void AddSuspicionAssessment(List<SpdAuditFinding> list)
    {
        int independentSignals = 0;
        if (list.Any(x => x.Field == SpdAuditField.Checksum && x.Verdict == SpdAuditVerdict.Conflict)) independentSignals++;
        if (list.Any(x => x.Field == SpdAuditField.JedecVendor && x.Verdict is SpdAuditVerdict.Conflict or SpdAuditVerdict.Suspicious)) independentSignals++;
        if (list.Any(x => x.Field is SpdAuditField.PartNumber or SpdAuditField.SerialNumber
                       or SpdAuditField.Capacity or SpdAuditField.Speed or SpdAuditField.ManufactureDate
                       && x.Verdict == SpdAuditVerdict.Conflict)) independentSignals++;
        if (independentSignals < 2) return;

        var evidence = list.Where(x => x.Verdict is SpdAuditVerdict.Conflict or SpdAuditVerdict.Suspicious)
            .SelectMany(x => x.Evidence).Distinct().ToList();
        list.Add(new SpdAuditFinding(
            SpdAuditField.SourceAvailability,
            SpdAuditVerdict.Suspicious,
            "有至少兩類獨立異常訊號，因此列為「可疑」並建議人工複核；這些證據仍不能單獨證明 SPD 曾被重刷。",
            evidence));
    }

    private static SpdAuditVerdict Overall(IReadOnlyList<SpdAuditFinding> findings)
    {
        bool multiSignalSuspicion = findings.Any(x => x.Verdict == SpdAuditVerdict.Suspicious
            && x.Summary.Contains("至少兩類", StringComparison.Ordinal));
        if (multiSignalSuspicion) return SpdAuditVerdict.Suspicious;
        if (findings.Any(x => x.Verdict == SpdAuditVerdict.Conflict)) return SpdAuditVerdict.Conflict;
        if (findings.Any(x => x.Verdict == SpdAuditVerdict.Suspicious)) return SpdAuditVerdict.Suspicious;
        if (findings.Any(x => x.Verdict == SpdAuditVerdict.MissingData)) return SpdAuditVerdict.MissingData;
        return SpdAuditVerdict.Consistent;
    }

    private static string Summary(SpdAuditVerdict verdict) => verdict switch
    {
        SpdAuditVerdict.Consistent => "可核對的證據一致。",
        SpdAuditVerdict.Conflict => "至少一項跨來源證據矛盾；這是差異，不等同於偽造。",
        SpdAuditVerdict.MissingData => "原生 SPD 已讀取，但外部來源或欄位不足以完整交叉核對。",
        _ => "有多項異常訊號，保守列為可疑並建議人工複核；不據此斷言曾重刷。",
    };

    private static SpdAuditSourceInput CurrentSource(CurrentMemoryTimingEvidence t)
        => new(SpdAuditSourceKind.CurrentTimings, t.Source,
            Vendor: t.MemoryType,
            PartNumber: TimingState(t) == FactAvailability.Present && !t.TimingIsJedecReference ? t.PrimaryTimings : null,
            SpeedMTs: RateState(t) == FactAvailability.Present && !t.RateIsConfigured && !t.RateIsJedecReference
                ? t.DataRateMTs : null);

    private static FactAvailability TimingState(CurrentMemoryTimingEvidence t)
        => t.TimingIsJedecReference || NonGeneric(t.PrimaryTimings) is null
            ? FactStateLattice.Weakest(t.TimingFactAvailability, FactAvailability.Unknown) : t.TimingFactAvailability;

    private static FactAvailability RateState(CurrentMemoryTimingEvidence t)
        => t.RateIsJedecReference || t.DataRateMTs is not > 0
            && !(t.RateIsConfigured && NonGeneric(t.RateText) is not null)
            ? FactStateLattice.Weakest(t.RateFactAvailability, FactAvailability.Unknown) : t.RateFactAvailability;

    private static List<SpdAuditSourceInput> Existing(params SpdAuditSourceInput?[] sources)
        => sources.Where(x => x is not null).Cast<SpdAuditSourceInput>().ToList();

    private static List<(SpdAuditSourceInput Source, string Value)> PresentValues(
        SpdAuditSourceInput native,
        SpdAuditSourceInput? cpuz,
        SpdAuditSourceInput? smbios,
        Func<SpdAuditSourceInput, string?> selector)
        => Existing(native, cpuz, smbios)
            .Select(x => (Source: x, Value: NonGeneric(selector(x))))
            .Where(x => x.Value is not null)
            .Select(x => (x.Source, x.Value!)).ToList();

    private static List<SpdAuditEvidence> SourceEvidence(
        SpdAuditSourceInput native,
        SpdAuditSourceInput? cpuz,
        SpdAuditSourceInput? smbios,
        Func<SpdAuditSourceInput, string> value)
        => Existing(native, cpuz, smbios).Select(x => Evidence(x, value(x))).ToList();

    private static SpdAuditEvidence Evidence(SpdAuditSourceInput source, string value)
        => new(source.Kind, source.Source, value);

    private static bool EqualValue(string? left, string? right)
    {
        string? a = Normalize(left), b = Normalize(right);
        return a is not null && b is not null && a == b;
    }

    private static string? Normalize(string? value)
    {
        value = NonGeneric(value);
        return value is null ? null : Regex.Replace(value, "[^A-Z0-9]", "", RegexOptions.IgnoreCase)
            .ToUpperInvariant();
    }

    private static string? NonGeneric(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        string trimmed = value.Trim();
        if (trimmed.StartsWith("未知（bank ", StringComparison.OrdinalIgnoreCase)) return null;
        return GenericValues.Contains(trimmed) ? null : trimmed;
    }

    private static string Display(string? value) => NonGeneric(value) ?? "缺資料／通用值";
    private static string BoolText(bool? value) => value switch { true => "OK", false => "不符", null => "缺資料" };
    private static int? Positive(int value) => value > 0 ? value : null;
    private static bool IsUninstalled(string? value) => string.Equals(value?.Trim(), "未安裝", StringComparison.Ordinal);

    private static string? JoinLocator(string? locator, string? bank)
    {
        locator = NonGeneric(locator); bank = NonGeneric(bank);
        if (locator is null) return bank;
        if (bank is null || Normalize(locator) == Normalize(bank)) return locator;
        return locator + " / " + bank;
    }

    private static int? ParseCapacityMiB(string? value)
    {
        value = NonGeneric(value);
        if (value is null) return null;
        var m = Regex.Match(value, @"(?<n>[0-9]+(?:[.,][0-9]+)?)\s*(?<u>TiB|GiB|GB|MiB|MB|MBytes|kB)", RegexOptions.IgnoreCase);
        if (!m.Success || !double.TryParse(m.Groups["n"].Value.Replace(',', '.'),
                NumberStyles.Float, CultureInfo.InvariantCulture, out double number)) return null;
        double mib = m.Groups["u"].Value.ToUpperInvariant() switch
        {
            "TIB" => number * 1024 * 1024,
            "GIB" or "GB" => number * 1024,
            "MIB" or "MB" or "MBYTES" => number,
            "KB" => number / 1024,
            _ => 0,
        };
        return mib > 0 ? (int)Math.Round(mib) : null;
    }

    private static int? ParseSpeedMTs(string? value)
    {
        value = NonGeneric(value);
        if (value is null) return null;
        // PC4-25600 等 JEDEC 標記的數字是峰值頻寬（MB/s），不是 MT/s；只取 DDR 後面的才是速率。
        // 先嘗試明確的 DDR 速率格式，再退回到裸數字（但排除 PC4-/PC5- 前綴的頻寬數字）。
        var explicitRate = Regex.Match(value, @"(?:DDR\d?[- ])(?<n>\d{3,5})\s*(?:MT/s)?", RegexOptions.IgnoreCase);
        if (!explicitRate.Success)
            explicitRate = Regex.Match(value, @"(?<!PC\d[- ])\b(?<n>\d{4,5})\s*MT/s", RegexOptions.IgnoreCase);
        return explicitRate.Success && int.TryParse(explicitRate.Groups["n"].Value, out int rate) && rate > 0
            ? rate : null;
    }

    private static void ParseManufactureDate(string? value, out int? year, out int? week)
    {
        year = null; week = null;
        value = NonGeneric(value);
        if (value is null) return;
        var m = Regex.Match(value, @"Week\s*(?<w>\d{1,2})\s*/\s*Year\s*(?<y>\d{2,4})", RegexOptions.IgnoreCase);
        if (!m.Success || !int.TryParse(m.Groups["w"].Value, out int w)
            || !int.TryParse(m.Groups["y"].Value, out int y) || w is < 1 or > 53) return;
        week = w;
        year = y < 100 ? 2000 + y : y;
    }
}

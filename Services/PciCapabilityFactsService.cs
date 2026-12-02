namespace XinSpect;

/// <summary>
/// PCIe 能力深化的<b>事實</b>產出（Vol2 SB 域）：能力鏈盤點（SB-007）、SR-IOV（SB-008）、ACS（SB-009）、
/// L1 PM Substates（SB-010）、DPC（SB-011）、Virtual Channel（SB-012）、AER 完整欄位（SB-013）、
/// 裝置 revision 知識框架（SB-014）。
/// </summary>
/// <remarks>
/// <para><b>走 ECAM</b>：能力鏈<br/>① legacy（0x34 起）與 ② 擴充（0x100 起）都在 4KB 組態空間裡，
/// 擴充能力只有 ECAM/MMIO 讀得到——因此本服務與 <see cref="EcamAerService"/> 同一條路，
/// 讀不到就整段三態標示，不假裝掃過。</para>
/// <para><b>逐項明細收斂回彙總值</b>（本專案的家族上限政策）：每個能力出「有哪些裝置、值是什麼」的摘要，
/// 不為每顆裝置各開一把鍵。</para>
/// <para><b>誠實界線</b>：能力存在≠已啟用（Control 暫存器的啟用位另行陳述）；revision 知識表本版<b>無資料</b>，
/// 只列出實際讀到的 revision 並明說表為空（比照 CVE 離線表的做法）。</para>
/// </remarks>
public static class PciCapabilityFactsService
{
    private const string Category = "PCI 裝置";
    private const byte MaxFunctions = 64;

    /// <summary>讀一顆功能的 4KB 組態空間頁；讀不到回 null（缺席與讀不到由呼叫端分辨）。</summary>
    public delegate byte[]? PageReader(byte bus, byte device, byte function);

    public static IReadOnlyList<HardwareFact> Collect(IMmioReader mmio, IAcpiTableSource acpi, DateTimeOffset at,
        PageReader? pageReader = null)
    {
        var ecam = EcamBase(acpi, out string? ecamReason, out FactAvailability ecamAvailability);
        if (ecam is null)
            return Na(at, ecamReason ?? "無 ECAM 可用", ecamAvailability);

        if (pageReader is null && !mmio.Available)
            return Na(at, $"{mmio.UnavailableReason ?? "缺 MMIO 讀取"}；擴充能力只在 ECAM（>0xFF）讀得到", FactAvailability.InsufficientPrivilege);

        ulong baseAddr = ecam.Base;
        PageReader read = pageReader ?? ((bus, dev, fn) =>
        {
            ulong offset = (ulong)bus << 20 | (ulong)dev << 15 | (ulong)fn << 12;
            if (baseAddr > ulong.MaxValue - offset || baseAddr + offset > ulong.MaxValue - 4095) return null;
            ulong addr = baseAddr + offset;
            return MmioRegionAccess.Bind(mmio, addr, 4096, "ACPI MCFG configuration page").ReadBlock(addr, 4096);
        });

        var scanned = new List<(byte Dev, byte Fn, byte[] Page)>();
        int readErrors = 0, shortReads = 0;
        bool budgetLimited = false;
        for (byte dev = 0; dev < 32; dev++)
        {
            if (scanned.Count >= MaxFunctions) { budgetLimited = true; break; }
            var head = read(0, dev, 0);
            if (head is null) { readErrors++; continue; }
            if (head.Length < 4) { shortReads++; continue; }
            if (BitConverter.ToUInt32(head, 0) == 0xFFFFFFFF) continue; // 空槽：ECAM 慣例全 F
            scanned.Add((dev, 0, head));
            if (head.Length < 4096) shortReads++;
            if (head.Length < 16) continue; // 無法安全讀 header type，不能推定單功能

            bool multi = (BitConverter.ToUInt32(head, 0x0C) & (1u << 23)) != 0; // header type bit7
            if (!multi) continue;
            for (byte fn = 1; fn < 8; fn++)
            {
                if (scanned.Count >= MaxFunctions) { budgetLimited = true; break; }
                var page = read(0, dev, fn);
                if (page is null) { readErrors++; continue; }
                if (page.Length < 4) { shortReads++; continue; }
                if (BitConverter.ToUInt32(page, 0) == 0xFFFFFFFF) continue;
                scanned.Add((dev, fn, page));
                if (page.Length < 4096) shortReads++;
            }
            if (budgetLimited) break;
        }

        if (scanned.Count == 0)
            return Na(at, readErrors + shortReads > 0
                ? $"bus 0 組態空間讀取失敗 {readErrors} 次、短資料 {shortReads} 次——能力鏈不可達"
                : "bus 0 未發現任何裝置（ECAM 讀得到但全為空槽？）",
                readErrors + shortReads > 0 ? FactAvailability.ReadError : FactAvailability.Unknown);

        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var inventories = new List<string>();
        var vfParts = new List<string>();
        var acsParts = new List<string>();
        var l1Parts = new List<string>();
        var dpcParts = new List<string>();
        var vcParts = new List<string>();
        var aerParts = new List<string>();
        var dvsecParts = new List<string>();
        var revisions = new List<string>();
        var seenBodies = new Dictionary<ushort, int>();
        int legacyIncomplete = 0, extendedIncomplete = 0;
        var inventoryIssues = new List<string>();

        foreach (var (dev, fn, page) in scanned)
        {
            string where = $"0:{dev:X2}.{fn}";
            var inspection = PciCapabilities.Inspect(page);
            var caps = inspection.Capabilities;
            if (!inspection.LegacyCoverage.IsComplete)
            {
                legacyIncomplete++;
                inventoryIssues.Add($"{where} legacy鏈未完成（{inspection.LegacyCoverage.StopReason}）");
            }
            if (!inspection.ExtendedCoverage.IsComplete)
            {
                extendedIncomplete++;
                inventoryIssues.Add($"{where} extended鏈未完成（{inspection.ExtendedCoverage.StopReason}）");
            }
            foreach (var c in caps) counts[PciCapabilities.Name(c.Id, c.Extended)] = counts.GetValueOrDefault(PciCapabilities.Name(c.Id, c.Extended)) + 1;
            inventories.Add($"{where}[{string.Join(",", caps.Select(c => PciCapabilities.Name(c.Id, c.Extended)))}]");

            revisions.Add(page.Length > 8 ? $"{where}=rev0x{page[0x08]:X2}" : $"{where}=revision短資料未取得");
            foreach (ushort id in new ushort[] { 0x10, 0x0D, 0x1E, 0x1D, 0x02, 0x01 })
                if (caps.Any(c => c.Extended && c.Id == id)) seenBodies[id] = seenBodies.GetValueOrDefault(id) + 1;

            if (caps.FirstOrDefault(c => c.Extended && c.Id == 0x10) is { Offset: > 0 } sriov && PciCapabilities.Sriov(page, sriov.Offset) is { } vf)
                vfParts.Add($"{where}：InitialVFs {vf.InitialVfs}／TotalVFs {vf.TotalVfs}／NumVFs {vf.NumVfs}／VF offset {vf.VfOffset}、stride {vf.VfStride}");
            if (caps.FirstOrDefault(c => c.Extended && c.Id == 0x0D) is { Offset: > 0 } acs
                && acs.Offset <= page.Length - 6)
                acsParts.Add($"{where}：{PciCapabilities.AcsFlags(page, acs.Offset)}");
            if (caps.FirstOrDefault(c => c.Extended && c.Id == 0x1E) is { Offset: > 0 } l1 && PciCapabilities.L1Pm(page, l1.Offset) is { } l1ss)
                l1Parts.Add($"{where}：cap 0x{l1ss.Capabilities:X8}（PCI-PM L1.2 {(l1ss.Capabilities & 1) != 0}、ASPM L1.1 {(l1ss.Capabilities & 8) != 0}）");
            if (caps.FirstOrDefault(c => c.Extended && c.Id == 0x1D) is { Offset: > 0 } dpc && PciCapabilities.Dpc(page, dpc.Offset) is { } dp)
                dpcParts.Add($"{where}：能力暫存器 0x{dp.Capabilities:X4}（位元語意未收錄，只報原值）");
            if (caps.FirstOrDefault(c => c.Extended && c.Id == 0x02) is { Offset: > 0 } vc && PciCapabilities.VirtualChannel(page, vc.Offset) is { } vci)
                vcParts.Add($"{where}：Port VC Cap1 0x{vci.PortVcCapability1:X8}、Cap2 0x{vci.PortVcCapability2:X8}");
            if (caps.FirstOrDefault(c => c.Extended && c.Id == 0x01) is { Offset: > 0 } aer && PciCapabilities.AerFullDecode(page, aer.Offset) is { } af)
                aerParts.Add($"{where}：不可更正狀態 0x{af.UncorrectableStatus:X8}／遮罩 0x{af.UncorrectableMask:X8}／嚴重度 0x{af.UncorrectableSeverity:X8}；可更正狀態 0x{af.CorrectableStatus:X8}／遮罩 0x{af.CorrectableMask:X8}");
            foreach (var dv in caps.Where(c => c.Extended && c.Id == 0x23))
            {
                if (PciCapabilities.Dvsec(page, dv.Offset) is not { } d)
                {
                    inventoryIssues.Add($"{where} DVSEC@0x{dv.Offset:X}表頭已見，主體短資料未解碼");
                    continue;
                }
                string vendorNote = d.VendorId == 0x1E98 ? "（CXL 聯盟 Vendor ID）" : "";
                dvsecParts.Add($"{where}：vendor 0x{d.VendorId:X4}{vendorNote}、DVSEC ID 0x{d.DvsecId:X4}、rev {d.Revision}、length {d.Length}");
            }

            // MSI-X 表大小（legacy 能力 0x11）：附在能力摘要後面，讓「有幾條中斷向量」也看得到
            if (caps.FirstOrDefault(c => !c.Extended && c.Id == 0x11) is { Offset: > 0 } msix)
                inventories[^1] += PciCapabilities.MsixTableSize(page, msix.Offset) is { } msixSize
                    ? $"（MSI-X 表 {msixSize} 條）" : "（MSI-X表頭已見，主體短資料未解碼）";
        }

        string Coverage(int incomplete) => string.Join("；", new[]
        {
            readErrors > 0 ? $"{readErrors}次讀取失敗" : null,
            shortReads > 0 ? $"{shortReads}份短資料" : null,
            incomplete > 0 ? $"{incomplete}條能力鏈未完成" : null,
            budgetLimited ? $"已達{MaxFunctions}個非空功能上限，尚有原範圍候選未訪" : null,
        }.Where(s => s is not null));
        string extendedLimit = Coverage(extendedIncomplete);
        string inventoryLimit = Coverage(legacyIncomplete + extendedIncomplete);
        string scope = "僅segment 0／bus 0已觀察子集；不代表其他bus或完整裝置總數";
        string inventoryNote = inventoryLimit.Length == 0 ? scope : $"{scope}；覆蓋不完整：{inventoryLimit}";
        bool extendedReadFailure = readErrors + shortReads + extendedIncomplete > 0;

        var topCaps = counts.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .Take(12).Select(kv => $"{kv.Key}×{kv.Value}");

        return
        [
            new HardwareFact("sb.pci.cap.count", Category, "能力鏈盤點已觀察的非空功能數",
                scanned.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), "個功能",
                $"ECAM 4KB 組態空間（legacy 0x34 鏈＋擴充 0x100 鏈）；{inventoryNote}", FactTrustLevel.Measured, false, at, scanned.Count),
            new HardwareFact("sb.pci.cap.summary", Category, "能力鏈盤點",
                $"bus 0 已觀察 {scanned.Count} 個非空功能：{string.Join("、", topCaps)}；{inventoryNote}"
                + "。" + string.Join("；", inventories.Take(10))
                + "。DVSEC：" + (dvsecParts.Count == 0 ? "已解析子集未取得DVSEC主體" : string.Join("；", dvsecParts))
                + (inventoryIssues.Count == 0 ? "" : "；" + string.Join("；", inventoryIssues)),
                "", "ECAM；能力名稱核對 Linux pci_regs.h", FactTrustLevel.Measured, false, at),
            Summary(0x10, "sb.pci.vf.summary", "SR-IOV 虛擬功能", vfParts),
            Summary(0x0D, "sb.pci.acs.summary", "ACS 存取控制", acsParts),
            Summary(0x1E, "sb.pci.l1sub.summary", "L1 PM Substates", l1Parts),
            Summary(0x1D, "sb.pci.dpc.summary", "DPC 下游埠遏制", dpcParts),
            Summary(0x02, "sb.pci.vc.summary", "Virtual Channel", vcParts),
            Summary(0x01, "sb.pcieaer.full.summary", "AER 完整欄位", aerParts),
            new HardwareFact("sb.pci.rev.known", Category, "裝置 revision 與已知修正",
                $"本版僅列出實讀 revision，未附已知修正對照表（知識表快照日期：未附——表為空，不是沒有問題）："
                + string.Join("、", revisions.Take(20)) + $"；{inventoryNote}",
                "", "PCI 組態空間 0x08；知識表框架比照知識包（缺快照日期即拒收）", FactTrustLevel.Measured, false, at),
        ];

        HardwareFact Summary(ushort id, string key, string name, IReadOnlyList<string> parts)
            => Summarize(key, name, parts, seenBodies.GetValueOrDefault(id), extendedLimit,
                extendedReadFailure, budgetLimited, at);
    }

    private static HardwareFact Summarize(string key, string name, IReadOnlyList<string> parts, int seen,
        string coverage, bool readFailure, bool budgetLimited, DateTimeOffset at)
    {
        int bodyFailures = seen - parts.Count;
        string limits = string.Join("；", new[]
        {
            "僅segment 0／bus 0已觀察且主體成功解碼的裝置子集，非完整裝置總數",
            bodyFailures > 0 ? $"{bodyFailures}個裝置表頭已見、主體短資料未解碼" : null,
            coverage.Length > 0 ? $"覆蓋不完整：{coverage}" : null,
        }.Where(s => s is not null));
        if (parts.Count > 0)
            return new HardwareFact(key, Category, name, $"已觀察且成功解碼 {parts.Count} 個裝置：{string.Join("；", parts)}；{limits}", "",
                "ECAM 擴充能力；位移核對 Linux pci_regs.h", FactTrustLevel.Measured, false, at, parts.Count);
        var availability = readFailure || seen > 0 ? FactAvailability.ReadError
            : budgetLimited ? FactAvailability.Unknown : FactAvailability.NotApplicable;
        string reason = availability == FactAvailability.NotApplicable
            ? $"本次segment 0／bus 0有界走訪完成，未觀察到{name}能力表頭；不代表其他bus"
            : $"尚不能判定{name}缺席；{limits}";
        return new HardwareFact(key, Category, name, reason, "", "ECAM 擴充能力", FactTrustLevel.Unknown, false, at,
            null, availability, reason);
    }

    private static McfgEntry? EcamBase(IAcpiTableSource acpi, out string? reason, out FactAvailability availability)
    {
        reason = null;
        availability = FactAvailability.InsufficientPrivilege;
        if (!acpi.Available)
        {
            reason = acpi.UnavailableReason ?? "無法列舉 ACPI 表";
            return null;
        }
        var tables = acpi.ReadAll();
        if (!acpi.Available)
        {
            reason = acpi.UnavailableReason ?? "讀取 ACPI 表時來源失效";
            availability = FactAvailability.ReadError;
            return null;
        }
        McfgEntry? busZero = null;
        bool segmentZeroPresent = false;
        var entries = AcpiTable.McfgEntries(tables, out string issue);
        if (issue != string.Empty)
        {
            reason = $"MCFG 表無效（{issue}）——未授權 ECAM 讀取";
            availability = FactAvailability.ReadError;
            return null;
        }
        foreach (var e in entries)
        {
            if (e.SegmentGroup != 0 || e.Base == 0) continue;
            segmentZeroPresent = true;
            // This service inventories bus 0 only. A valid range starting above
            // zero cannot authorize bus 0, nor hide a later range that does cover it.
            if (busZero is null && e.StartBus == 0) busZero = e;
        }
        // Do not return a selected entry until every supplied MCFG has been validated.
        if (busZero is not null) return busZero;
        if (segmentZeroPresent)
        {
            reason = "MCFG 的 segment 0 範圍未涵蓋 bus 0；本版能力盤點僅掃描 bus 0，未執行範圍外讀取";
            availability = FactAvailability.NotSupported;
            return null;
        }
        reason = "平台未提供 MCFG（segment 0）——無 ECAM 可循";
        availability = FactAvailability.NotApplicable;
        return null;
    }

    private static IReadOnlyList<HardwareFact> Na(DateTimeOffset at, string reason, FactAvailability availability)
    {
        string[] keys =
        [
            "sb.pci.cap.count", "sb.pci.cap.summary", "sb.pci.vf.summary", "sb.pci.acs.summary",
            "sb.pci.l1sub.summary", "sb.pci.dpc.summary", "sb.pci.vc.summary",
            "sb.pcieaer.full.summary", "sb.pci.rev.known",
        ];
        return keys.Select(k => new HardwareFact(k, Category, k, availability == FactAvailability.Unknown ? HardwareSnapshotService.UnknownStatusValue : "", "", "ECAM", FactTrustLevel.Unknown, false, at,
            null, availability, reason)).ToList();
    }
}

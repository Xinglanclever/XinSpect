namespace XinSpect;

/// <summary>
/// 儲存深化第二批（Vol1 第 ST-007、ST-009、ST-013、ST-014、ST-016、ST-018 項）：
/// 控制器拓撲樹（<c>st.ctrl.tree</c>）、外接盒橋接晶片（<c>st.bridge.summary</c>）、
/// Storage Spaces 拓撲（<c>st.ss.summary</c>）、SSD 韌體已知問題表（<c>st.fw.known</c>）、
/// Get-PhysicalDisk 交叉核對（<c>st.xcheck.summary</c>）、每日寫入量（<c>st.daily_write_gib</c>）。
/// </summary>
/// <remarks>
/// <para>
/// <b>這一組全部唯讀。</b>控制器模式、橋接晶片、儲存池拓撲都是列舉事實；韌體問題表是離線知識包；
/// 交叉核對只比對兩份既有讀值，不寫入任何一處。
/// </para>
/// <para>
/// <b>紅線（逐項寫進值與測試）：</b>
/// ① 模式誤判要被聲明——RAID／直通／VMD 有韌體差異，讀不到一律三態；
/// ② 橋接晶片未收錄知識表時如實說「未收錄」，不用晶片型號猜；
/// ③ 無 Storage Spaces 是 NotApplicable 不是錯誤；
/// ④ 韌體問題表的<b>快照日期必印</b>——離線表會過期，日期是它唯一的新鮮度線索；
/// ⑤ 交叉核對不一致是<b>矛盾</b>不是錯誤（兩邊都可能對，差異本身就是要呈現的事實）。
/// </para>
/// </remarks>
public static class StorageDeepFactsService
{
    private const string Cat = "儲存";
    private const string Source = "儲存事實投影（採集通路與覆蓋依各項聲明）";

    // ── 鍵 ────────────────────────────────────────────────────────────────

    /// <summary>ST-007 控制器拓撲樹。</summary>
    public const string ControllerTreeKey = "st.ctrl.tree";
    /// <summary>ST-009 外接盒橋接晶片。</summary>
    public const string BridgeKey = "st.bridge.summary";
    /// <summary>ST-013 Storage Spaces 拓撲。</summary>
    public const string SpacesKey = "st.ss.summary";
    /// <summary>ST-014 SSD 韌體已知問題表。</summary>
    public const string FirmwareKnownKey = "st.fw.known";
    /// <summary>ST-016 Get-PhysicalDisk 交叉核對。</summary>
    public const string CrossCheckKey = "st.xcheck.summary";
    /// <summary>ST-018 每日寫入量；數值為 GiB/日，缺容量不計算 DWPD。</summary>
    public const string DailyWritesKey = "st.daily_write_gib";
    /// <summary>舊 API 相容別名，解析為每日寫入量鍵 <see cref="DailyWritesKey"/>；本服務不發布 DWPD。</summary>
    [Obsolete("StorageDeep reports GiB/day, not DWPD. Use DailyWritesKey.")]
    public const string DwpdKey = DailyWritesKey;

    // ── 探針接縫 ──────────────────────────────────────────────────────────

    /// <summary>控制器名稱、模式（RAID／AHCI／直通／VMD）、歸屬碟數；未回報模式時不採信歸屬數。</summary>
    public sealed record ControllerRow(string Controller, string Mode, int Disks);

    /// <summary>一個外接裝置的橋接資訊：VID/PID、橋接晶片判定（null＝知識表未收錄）、走 UASP 與否。</summary>
    public sealed record BridgeRow(string VidPid, string? Chip, bool Uasp);

    /// <summary>（儲存池數, 實體碟數, 虛擬碟數, 韌性型別）。</summary>
    public sealed record SpacesState(int Pools, int Physical, int Virtual, string Resiliency);

    /// <summary>離線韌體問題表：快照日期＋表項數＋（這一版）命中數。</summary>
    public sealed record FirmwareTableState(string SnapshotDate, int Entries, int? Hits, string? HitDetail);

    /// <summary>WMI 與本工具在同一批碟上的列舉差異：獨有數、雙方共識數、差異樣本。</summary>
    public sealed record CrossCheckState(int WmiOnly, int ToolOnly, int Agreed, string Sample);

    /// <summary>同一顆碟的通電小時、累計寫入 GiB、標稱 TBW GiB（null＝未知）；不含計算 DWPD 必需的容量。</summary>
    public sealed record DwpdInput(long PowerOnHours, double WrittenGiB, double? RatedTbwGiB);

    // Existing probe contract: a supplied null result is an unusable read (ReadError);
    // firmware-table absence is Unknown. An absent probe is separately NotSupported.
    public delegate IReadOnlyList<ControllerRow>? ControllerProbe();
    public delegate IReadOnlyList<BridgeRow>? BridgeProbe();
    public delegate SpacesState? SpacesProbe();
    public delegate FirmwareTableState? FirmwareProbe();
    public delegate CrossCheckState? CrossCheckProbe();
    public delegate DwpdInput? DwpdProbe();

    // ── 收集 ──────────────────────────────────────────────────────────────

    public static IReadOnlyList<HardwareFact> Collect(DateTimeOffset at,
        ControllerProbe? controller = null,
        BridgeProbe? bridge = null,
        SpacesProbe? spaces = null,
        FirmwareProbe? firmware = null,
        CrossCheckProbe? crossCheck = null,
        DwpdProbe? dwpd = null)
        =>
        [
            ControllerTreeFact(at, controller),
            BridgeFact(at, bridge),
            SpacesFact(at, spaces),
            FirmwareKnownFact(at, firmware),
            CrossCheckFact(at, crossCheck),
            DailyWritesFact(at, dwpd),
        ];

    // ── ST-007 控制器拓撲樹 ───────────────────────────────────────────────

    public static HardwareFact ControllerTreeFact(DateTimeOffset at, ControllerProbe? probe = null)
    {
        IReadOnlyList<ControllerRow>? rows;
        try { rows = (probe ?? ReadControllers)(); }
        catch (Exception error) { return ProbeFailure(at, ControllerTreeKey, "控制器拓撲樹", error); }

        if (rows is null)
            return Unavailable(at, ControllerTreeKey, "控制器拓撲樹", FactAvailability.ReadError,
                "控制器歸屬列舉失敗——讀不到就是不猜（控制器模式有韌體差異，猜錯比留白糟）");

        if (rows.Count == 0)
            return Unavailable(at, ControllerTreeKey, "控制器拓撲樹",
                probe is null ? FactAvailability.Unknown : FactAvailability.NotApplicable,
                probe is null ? "Win32_SCSIController 列舉為空；未涵蓋其他控制器類別，無法確認整機沒有儲存控制器"
                    : "沒有列舉到任何儲存控制器——不適用，不是錯誤");

        if (rows.Any(r => r is null || string.IsNullOrWhiteSpace(r.Controller) || r.Disks < 0))
            return Unavailable(at, ControllerTreeKey, "控制器拓撲樹", FactAvailability.ReadError,
                "控制器資料包含空列、缺名稱或負的磁碟數，拒絕發布拓撲");

        // Win32_SCSIController.Name is real inventory, but says nothing about disk associations or mode.
        bool partial = probe is null || rows.Any(r => ModeUnknown(r.Mode));
        string detail = string.Join("；", rows.Take(6).Select(r =>
            probe is null || ModeUnknown(r.Mode) ? $"{r.Controller}（模式與歸屬磁碟數未回報）"
                : $"{r.Controller}（{r.Mode}，{r.Disks} 碟）"));
        string topology = partial
            ? "模式與歸屬磁碟數未完整讀取，不計算整機磁碟總數"
            : $"碟 {rows.Sum(r => (long)r.Disks)} 顆・模式：{string.Join("、", rows.Select(r => r.Mode).Distinct(StringComparer.Ordinal))}";
        return new HardwareFact(ControllerTreeKey, Cat, "控制器拓撲樹",
            $"控制器 {rows.Count} 個・{topology}。{detail}" +
            (rows.Count > 6 ? $"；等 {rows.Count - 6} 個控制器" : "") + "。" +
            "<b>模式誤判聲明</b>：RAID／AHCI／直通／VMD 的舉報會因韌體與驅動而異——" +
            "已回報模式只是來源陳述，不是硬體手冊上的預期模式。",
            "個", probe is null ? "Win32_SCSIController.Name（唯讀盤點；未讀模式與磁碟關聯）"
                : "呼叫端提供的控制器資料（未驗證採集通路）",
            FactTrustLevel.Reported, false, at, partial ? null : rows.Count,
            partial ? FactAvailability.Unknown : FactAvailability.Present,
            partial ? "控制器名單已取得，模式或磁碟歸屬尚未確認" : null);
    }

    private static IReadOnlyList<ControllerRow>? ReadControllers()
    {
        var list = new List<ControllerRow>();
        using var searcher = new System.Management.ManagementObjectSearcher(
            "root\\cimv2", "SELECT Name FROM Win32_SCSIController");
        using var results = searcher.Get();
        foreach (System.Management.ManagementObject m in results)
        {
            using (m)
            {
                string name = m["Name"]?.ToString() ?? "（未具名）";
                list.Add(new ControllerRow(name, "未回報", 0));
            }
        }
        return list;
    }

    // ── ST-009 外接盒橋接晶片 ─────────────────────────────────────────────

    public static HardwareFact BridgeFact(DateTimeOffset at, BridgeProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, BridgeKey, "外接盒橋接晶片", FactAvailability.NotSupported,
                "本版尚未接入外接儲存橋接資訊採集器，未查詢裝置");
        IReadOnlyList<BridgeRow>? rows;
        try { rows = probe(); }
        catch (Exception error) { return ProbeFailure(at, BridgeKey, "外接盒橋接晶片", error); }

        if (rows is null)
            return Unavailable(at, BridgeKey, "外接盒橋接晶片", FactAvailability.ReadError,
                "橋接資訊列舉失敗——讀不到就是不猜");
        if (rows.Count == 0)
            return Unavailable(at, BridgeKey, "外接盒橋接晶片", FactAvailability.NotApplicable,
                "沒有外接儲存裝置——不適用，不是錯誤");

        if (rows.Any(r => r is null || string.IsNullOrWhiteSpace(r.VidPid)))
            return Unavailable(at, BridgeKey, "外接盒橋接晶片", FactAvailability.ReadError,
                "橋接資料包含空列或缺少 VID/PID，拒絕發布盤點");
        int known = rows.Count(r => !string.IsNullOrWhiteSpace(r.Chip));
        int uasp = rows.Count(r => r.Uasp);
        string detail = string.Join("；", rows.Take(5).Select(r =>
            string.IsNullOrWhiteSpace(r.Chip) ? $"{r.VidPid}（知識表未收錄）" : $"{r.VidPid}＝{r.Chip}{(r.Uasp ? "・UASP" : "")}"));
        return new HardwareFact(BridgeKey, Cat, "外接盒橋接晶片",
            $"外接裝置 {rows.Count} 個・知識表命中 {known} 個・走 UASP {uasp} 個。{detail}" +
            (rows.Count > 5 ? $"；等 {rows.Count - 5} 個" : "") + "。" +
            "<b>未收錄如實說</b>：認不出的 VID/PID 一律標「知識表未收錄」，不用相近型號猜——" +
            "猜錯會讓使用者按錯誤的相容性結論行動。",
            "個", Source, FactTrustLevel.Reported, false, at, rows.Count);
    }

    // ── ST-013 Storage Spaces 拓撲 ────────────────────────────────────────

    public static HardwareFact SpacesFact(DateTimeOffset at, SpacesProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, SpacesKey, "Storage Spaces 拓撲", FactAvailability.NotSupported,
                "本版尚未接入 Storage Spaces 採集器，未查詢儲存池");
        SpacesState? s;
        try { s = probe(); }
        catch (Exception error) { return ProbeFailure(at, SpacesKey, "Storage Spaces 拓撲", error); }

        if (s is null)
            return Unavailable(at, SpacesKey, "Storage Spaces 拓撲", FactAvailability.ReadError,
                "儲存池查詢失敗——讀不到就是不猜");
        if (s.Pools < 0 || s.Physical < 0 || s.Virtual < 0)
            return Unavailable(at, SpacesKey, "Storage Spaces 拓撲", FactAvailability.ReadError,
                "儲存池資料包含負的計數，拒絕發布拓撲");
        if (s.Pools == 0)
            return Unavailable(at, SpacesKey, "Storage Spaces 拓撲", FactAvailability.NotApplicable,
                "本機沒有 Storage Spaces 儲存池——不適用，不是錯誤（直連碟不需要儲存池）");

        var v = s;
        return new HardwareFact(SpacesKey, Cat, "Storage Spaces 拓撲",
            $"儲存池 {v.Pools} 個・實體碟 {v.Physical} 顆・虛擬碟 {v.Virtual} 顆・韌性 {(string.IsNullOrWhiteSpace(v.Resiliency) ? "未回報" : v.Resiliency)}。" +
            "<b>實體↔虛擬的對應</b>：虛擬碟的「容量」是所有成員碟分攤後的結果，" +
            "與單顆碟的健康數字不可直接相比；本項只呈現拓撲，不做容量預測。",
            "個", Source, FactTrustLevel.Reported, false, at,
            string.IsNullOrWhiteSpace(v.Resiliency) ? null : v.Pools,
            string.IsNullOrWhiteSpace(v.Resiliency) ? FactAvailability.Unknown : FactAvailability.Present,
            string.IsNullOrWhiteSpace(v.Resiliency) ? "韌性型別尚未回報" : null);
    }

    // ── ST-014 SSD 韌體已知問題表 ─────────────────────────────────────────

    public static HardwareFact FirmwareKnownFact(DateTimeOffset at, FirmwareProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, FirmwareKnownKey, "SSD 韌體已知問題表", FactAvailability.NotSupported,
                "本版沒有內建韌體問題離線表或比對採集器——不假裝比對過");
        FirmwareTableState? s;
        try { s = probe(); }
        catch (Exception error) { return ProbeFailure(at, FirmwareKnownKey, "SSD 韌體已知問題表", error); }

        if (s is null)
            return Unavailable(at, FirmwareKnownKey, "SSD 韌體已知問題表", FactAvailability.Unknown,
                "韌體表採集器尚未提供可比對資料——不假裝比對過");
        if (s.Entries < 0 || s.Hits is < 0 || s.Hits > s.Entries ||
            !DateOnly.TryParseExact(s.SnapshotDate, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out _))
            return Unavailable(at, FirmwareKnownKey, "SSD 韌體已知問題表", FactAvailability.ReadError,
                "韌體表日期無效、計數為負或命中數超出表項數，拒絕發布比對");

        var v = s;
        string hits = v.Hits is { } h
            ? h == 0 ? "本機韌體未命中表項" : $"命中 {h} 項（{(string.IsNullOrWhiteSpace(v.HitDetail) ? "未提供命中明細" : v.HitDetail)}）"
            : "本機韌體版本讀不到，無法比對——讀不到不等於未命中";
        return new HardwareFact(FirmwareKnownKey, Cat, "SSD 韌體已知問題表",
            $"表快照 {v.SnapshotDate}・表項 {v.Entries} 條・{hits}。" +
            "<b>快照日期必印</b>：離線表會過期，沒有日期就沒人分得出「沒問題」與「表太舊」。",
            "條", "呼叫端提供的離線知識表與比對結果（未驗證採集通路）",
            FactTrustLevel.Reported, false, at, v.Hits is null ? null : v.Entries,
            v.Hits is null ? FactAvailability.Unknown : FactAvailability.Present,
            v.Hits is null ? "表已取得，但本機韌體比對結果尚未確認" : null);
    }

    // ── ST-016 Get-PhysicalDisk 交叉核對 ──────────────────────────────────

    public static HardwareFact CrossCheckFact(DateTimeOffset at, CrossCheckProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, CrossCheckKey, "Get-PhysicalDisk 交叉核對", FactAvailability.NotSupported,
                "本版尚未接入同批磁碟雙來源交叉核對採集器，未執行比對");
        CrossCheckState? s;
        try { s = probe(); }
        catch (Exception error) { return ProbeFailure(at, CrossCheckKey, "Get-PhysicalDisk 交叉核對", error); }

        if (s is null)
            return Unavailable(at, CrossCheckKey, "Get-PhysicalDisk 交叉核對", FactAvailability.ReadError,
                "WMI 磁碟列舉失敗——讀不到就是不猜");
        if (s.WmiOnly < 0 || s.ToolOnly < 0 || s.Agreed < 0)
            return Unavailable(at, CrossCheckKey, "Get-PhysicalDisk 交叉核對", FactAvailability.ReadError,
                "交叉核對資料包含負的計數，拒絕發布比對");

        var v = s;
        bool agree = v.WmiOnly == 0 && v.ToolOnly == 0;
        return new HardwareFact(CrossCheckKey, Cat, "Get-PhysicalDisk 交叉核對",
            agree
                ? $"兩邊一致：共識 {v.Agreed} 顆，沒有單邊獨有的碟。（差異 0 是值——不是「沒比對」。）"
                : $"共識 {v.Agreed} 顆・只有 WMI 看得到 {v.WmiOnly} 顆・只有本工具看得到 {v.ToolOnly} 顆。" +
                  $"差異樣本：{(string.IsNullOrWhiteSpace(v.Sample) ? "未提供" : v.Sample)}。<b>不一致是矛盾不是錯誤</b>——兩個來源都可能對（WMI 看的是它認得的物件，" +
                  "本工具看的是實體裝置），差異本身就是要呈現的事實，不是誰壞了。",
            "顆", "呼叫端提供的 WMI ↔ 本工具同批列舉比對（未驗證採集通路）", FactTrustLevel.Derived, false, at, v.Agreed);
    }

    // ── ST-018 每日寫入量（保留三參數輸入）─────────────────────────────────

    public static HardwareFact DailyWritesFact(DateTimeOffset at, DwpdProbe? probe = null)
    {
        const string name = "每日寫入量估計";
        if (probe is null)
            return Unavailable(at, DailyWritesKey, name, FactAvailability.NotSupported,
                "本版尚未接入同碟通電時數與累計寫入量採集器，未估計每日寫入量");
        DwpdInput? s;
        try { s = probe(); }
        catch (Exception error) { return ProbeFailure(at, DailyWritesKey, name, error); }

        if (s is null)
            return Unavailable(at, DailyWritesKey, name, FactAvailability.ReadError,
                "未取得同碟通電時數或寫入量——不編一個 DWPD 出來");
        var v = s;
        if (v.PowerOnHours < 0 || !double.IsFinite(v.WrittenGiB) || v.WrittenGiB < 0 ||
            v.RatedTbwGiB is { } invalidTbw && (!double.IsFinite(invalidTbw) || invalidTbw <= 0))
            return Unavailable(at, DailyWritesKey, name, FactAvailability.ReadError,
                "通電時數或寫入量為負、數值非有限，或已提供的標稱 TBW 非正，拒絕計算");
        if (v.PowerOnHours == 0)
            return Unavailable(at, DailyWritesKey, name, FactAvailability.Unknown,
                "通電時數為 0——時間分母不可用，算不出每日寫入量，不拿 1 小時硬除");

        double days = v.PowerOnHours / 24.0;
        double gibPerDay = v.WrittenGiB / days;
        double? consumedPercent = v.RatedTbwGiB is { } tbw ? v.WrittenGiB / tbw * 100.0 : null;
        if (!double.IsFinite(gibPerDay) || v.WrittenGiB > 0 && gibPerDay == 0 ||
            consumedPercent is { } p && (!double.IsFinite(p) || v.WrittenGiB > 0 && p == 0))
            return Unavailable(at, DailyWritesKey, name, FactAvailability.ReadError,
                "每日寫入量或已用 TBW 比例超出可表示範圍，拒絕發布溢位或捨入為零的數值");

        string rated = v.RatedTbwGiB is { } r
            ? $"標稱 TBW {r:0.###} GiB・已用 TBW 比例 {consumedPercent:0.#}%（累計寫入 GiB ÷ 標稱 TBW GiB）"
            : "標稱 TBW 未知（輸入未提供）——只給每日寫入量，不給 DWPD 比值";
        return new HardwareFact(DailyWritesKey, Cat, name,
            $"通電 {v.PowerOnHours} 小時（{days:0.#} 天）・累計寫入 {v.WrittenGiB:0.#} GiB・每日寫入 {gibPerDay:0.##} GiB。" +
            rated + "。未提供同碟容量，不給 DWPD 比值；DWPD 需要每日寫入量 ÷ 同單位碟容量。" +
            "<b>明標估計</b>：輸入須為同一顆碟且累計區間一致；這是把累計值攤到通電時間上，" +
            "不是量測、也不是預測——通電日不是曆日，換過工作負載的碟會被歷史平均拉平。",
            "GiB/日", "呼叫端提供的同碟通電時數與累計寫入量（未驗證採集通路）", FactTrustLevel.Derived, false, at, gibPerDay);
    }

    [Obsolete("StorageDeep reports GiB/day, not DWPD. Use DailyWritesFact.")]
    public static HardwareFact DwpdFact(DateTimeOffset at, DwpdProbe? probe = null)
        => DailyWritesFact(at, probe);

    // ── helper ────────────────────────────────────────────────────────────

    private static bool ModeUnknown(string? mode)
        => string.IsNullOrWhiteSpace(mode) || mode is "未回報" or "未知";

    private static HardwareFact ProbeFailure(DateTimeOffset at, string key, string name, Exception error)
    {
        bool denied = error is UnauthorizedAccessException or System.Security.SecurityException ||
            error is System.Management.ManagementException { ErrorCode: System.Management.ManagementStatus.AccessDenied } ||
            error is System.Runtime.InteropServices.COMException { HResult: unchecked((int)0x80070005) };
        return Unavailable(at, key, name, denied ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError,
            denied ? "採集器明確回報存取遭拒；未取得資料，不以零值代填" : "採集器執行失敗；未取得資料，不以零值代填");
    }

    private static HardwareFact Unavailable(DateTimeOffset at, string key, string name,
        FactAvailability availability, string reason)
        => new(key, Cat, name, availability == FactAvailability.Unknown ? HardwareSnapshotService.UnknownStatusValue : "", "", Source, FactTrustLevel.Unknown, false, at, null, availability, reason);
}

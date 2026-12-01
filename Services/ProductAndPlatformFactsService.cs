namespace XinSpect;

/// <summary>
/// 產品與平台（Vol2 第 378–384 項）：PO-007 行程樹快照簽章（<c>po.proctree</c>，opt-in L2）、
/// PO-010 工作集排行（<c>po.ws</c>，opt-in L2）、PO-014 系統呼叫延遲樣本（<c>po.syscall.lat</c>）、
/// PL-006 閃爍／字型回退守門（<c>pl.uiquality</c>）、PL-007 多語系截圖基線（<c>pl.shotbaseline</c>）、
/// PL-008 每頁首載預算（<c>pl.pagebudget</c>）、PL-001 便攜／安裝雙包裝（<c>pl.package</c>）。
/// </summary>
/// <remarks>
/// <para>
/// <b>紅線：</b>① PO-007／PO-010 屬 <b>L2 敏感</b>——提供者須在採集前取得同意，未接入提供者＝NotSupported；
/// ② 行程樹「瞬時快照」要聲明，且<b>不列行程名稱／路徑／父行程</b>；③ 系統呼叫延遲是微測，
/// 此契約沒有量測起訖，不冒充已標註期間；④ 首載預算與截圖基線是<b>守門結果</b>不是產品功能；⑤ 雙包裝是產品方向，
/// 未定案即明文「需討論」；⑥ 六態區分未支援、缺樣本、權限與讀取失敗。
/// </para>
/// </remarks>
public static class ProductAndPlatformFactsService
{
    private const string CatPo = "效能觀測";
    private const string CatPl = "產品平台";

    public const string ProcTreeKey = "po.proctree";
    public const string WsKey = "po.ws";
    public const string SyscallKey = "po.syscall.lat";
    public const string UiQualityKey = "pl.uiquality";
    public const string ShotBaselineKey = "pl.shotbaseline";
    public const string PageBudgetKey = "pl.pagebudget";
    public const string PackageKey = "pl.package";

    // ──────────────────────────── 探針接縫 ────────────────────────────

    public delegate (int Processes, int Orphans, bool SnapshotTaken)? ProcTreeProbe();
    public delegate (int Ranked, bool OptedIn)? WsProbe();
    public delegate (double MedianNs, int Samples)? SyscallProbe();
    public delegate (int FlickerCases, int FontFallbacks)? UiQualityProbe();
    public delegate (int Languages, int Baselines, bool AllMatch)? ShotBaselineProbe();
    public delegate (int Pages, int OverBudget)? PageBudgetProbe();
    public delegate (bool PortableMode, bool InstallerMode, bool Decided)? PackageProbe();

    public static IReadOnlyList<HardwareFact> Collect(DateTimeOffset at,
        ProcTreeProbe? procTree = null,
        WsProbe? ws = null,
        SyscallProbe? syscall = null,
        UiQualityProbe? uiQuality = null,
        ShotBaselineProbe? shotBaseline = null,
        PageBudgetProbe? pageBudget = null,
        PackageProbe? package = null)
        =>
        [
            ProcTreeFact(at, procTree),
            WsFact(at, ws),
            SyscallFact(at, syscall),
            UiQualityFact(at, uiQuality),
            ShotBaselineFact(at, shotBaseline),
            PageBudgetFact(at, pageBudget),
            PackageFact(at, package),
        ];

    // ── PO-007 行程樹快照簽章（opt-in L2）─────────────────────────────

    public static HardwareFact ProcTreeFact(DateTimeOffset at, ProcTreeProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, ProcTreeKey, CatPo, "行程樹快照簽章", FactAvailability.NotSupported,
                "本版未接入行程樹快照提供者；L2 敏感採集須先取得明確同意，預設不列舉行程。");

        (int Processes, int Orphans, bool SnapshotTaken)? s;
        try { s = probe(); }
        catch (Exception error) { return ProbeFailure(at, ProcTreeKey, CatPo, "行程樹快照簽章", error); }

        if (s is null)
            return Unavailable(at, ProcTreeKey, CatPo, "行程樹快照簽章", FactAvailability.Unknown,
                "提供者未回傳可確認的樣本；未量不宣稱，不以零值代填。");

        var (procs, orphans, taken) = s.Value;
        if (procs < 0 || orphans < 0)
            return Unavailable(at, ProcTreeKey, CatPo, "行程樹快照簽章", FactAvailability.ReadError,
                "提供者回報無效樣本（負計數或無效量值）；不發布成功摘要。");
        if (!taken)
            return Unavailable(at, ProcTreeKey, CatPo, "行程樹快照簽章", FactAvailability.Unknown,
                "提供者明確回報尚未取得快照；計數未經快照確認，不宣稱已完成採集。");

        return new HardwareFact(ProcTreeKey, CatPo, "行程樹快照簽章",
            $"行程 {procs} 個、疑似異常父行程 {orphans} 個、快照={(taken ? "已取" : "未取")}。" +
            "<b>瞬時快照聲明</b>：行程樹在取樣瞬間成立，下一刻就可能不同；" +
            "本項<b>不列行程名稱、路徑或父行程</b>，只列計數，提供者未傳入簽章。異常父行程是訊號不是判決。",
            "個", "提供者行程樹快照（opt-in L2；來源更新時間未驗證）", FactTrustLevel.Measured, false, at, procs);
    }

    // ── PO-010 工作集排行（opt-in L2）─────────────────────────────────

    public static HardwareFact WsFact(DateTimeOffset at, WsProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, WsKey, CatPo, "工作集排行", FactAvailability.NotSupported,
                "本版未接入具同意閘門的工作集排行提供者；預設不列舉行程，不以零值代填。");

        (int Ranked, bool OptedIn)? s;
        try { s = probe(); }
        catch (Exception error) { return ProbeFailure(at, WsKey, CatPo, "工作集排行", error); }

        if (s is null)
            return Unavailable(at, WsKey, CatPo, "工作集排行", FactAvailability.Unknown,
                "提供者未回傳可確認的樣本；未量不宣稱，不以零值代填。");

        if (!s.Value.OptedIn)
            return Unavailable(at, WsKey, CatPo, "工作集排行", FactAvailability.NotApplicable,
                "L2 敏感且為 opt-in——工作集排行需使用者明確同意，未同意不列舉；不發布提供者的計數。");

        var (ranked, _) = s.Value;
        if (ranked < 0)
            return Unavailable(at, WsKey, CatPo, "工作集排行", FactAvailability.ReadError,
                "提供者回報無效樣本（負計數或無效量值）；不發布成功摘要。");

        return new HardwareFact(WsKey, CatPo, "工作集排行",
            $"已排行的行程 {ranked} 個（僅計數）。<b>不列行程名稱</b>——工作集排行最容易被誤讀成" +
            "『誰佔記憶體』，但那需要看 commit 而非 working set；本項只陳述排行規模。",
            "個", "提供者工作集排行（opt-in L2；來源更新時間未驗證）", FactTrustLevel.Measured, false, at, ranked);
    }

    // ── PO-014 系統呼叫延遲樣本 ────────────────────────────────────────

    public static HardwareFact SyscallFact(DateTimeOffset at, SyscallProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, SyscallKey, CatPo, "系統呼叫延遲", FactAvailability.NotSupported,
                "本版未接入系統呼叫延遲微測提供者；其他 NtQuerySystemInformation 查詢不能代填延遲樣本。");

        (double MedianNs, int Samples)? s;
        try { s = probe(); }
        catch (Exception error) { return ProbeFailure(at, SyscallKey, CatPo, "系統呼叫延遲", error); }

        if (s is null)
            return Unavailable(at, SyscallKey, CatPo, "系統呼叫延遲", FactAvailability.Unknown,
                "提供者未回傳可確認的樣本；未量不宣稱，不以零值代填。");

        var (median, samples) = s.Value;
        if (!double.IsFinite(median) || median < 0 || samples < 0)
            return Unavailable(at, SyscallKey, CatPo, "系統呼叫延遲", FactAvailability.ReadError,
                "提供者回報無效樣本（負計數或無效量值）；不發布成功摘要。");
        if (samples == 0)
            return Unavailable(at, SyscallKey, CatPo, "系統呼叫延遲", FactAvailability.Unknown,
                "提供者回報零個微測樣本；中位延遲尚未確認，不以零延遲代填。");

        string medianDisplay = median.ToString("G6", System.Globalization.CultureInfo.InvariantCulture);
        return new HardwareFact(SyscallKey, CatPo, "系統呼叫延遲",
            $"中位 {medianDisplay} ns（樣本 {samples}）。" +
            "延遲顯示最多六位有效數字（必要時用科學記號），不代表量測精度。" +
            "<b>量測期間標註</b>：此契約未提供量測起訖，事實時間只是投影時間；微測結果受 CPU 頻率、快取、排程干擾。" +
            "這是提供者回報的延遲樣本，不是核心的固定成本；方法與量測期間仍須另附證據。",
            "ns", "提供者系統呼叫微測樣本（方法與來源更新時間未驗證）", FactTrustLevel.Measured, false, at, median);
    }

    // ── PL-006 閃爍／字型回退守門 ──────────────────────────────────────

    public static HardwareFact UiQualityFact(DateTimeOffset at, UiQualityProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, UiQualityKey, CatPl, "UI 品質守門", FactAvailability.NotSupported,
                "本版未接入閃爍與字型回退掃描結果提供者；未掃描不等於零案例或守門通過。");

        (int FlickerCases, int FontFallbacks)? s;
        try { s = probe(); }
        catch (Exception error) { return ProbeFailure(at, UiQualityKey, CatPl, "UI 品質守門", error); }

        if (s is null)
            return Unavailable(at, UiQualityKey, CatPl, "UI 品質守門", FactAvailability.Unknown,
                "提供者未回傳可確認的樣本；未量不宣稱，不以零值代填。");

        var (flicker, fallbacks) = s.Value;
        if (flicker < 0 || fallbacks < 0)
            return Unavailable(at, UiQualityKey, CatPl, "UI 品質守門", FactAvailability.ReadError,
                "提供者回報無效樣本（負計數或無效量值）；不發布成功摘要。");

        return new HardwareFact(UiQualityKey, CatPl, "UI 品質守門",
            $"已知閃爍案例 {flicker}、字型回退點 {fallbacks}。" +
            "這是<b>守門結果</b>不是產品功能——閃爍（雙重算繪）與字型回退（缺字型時改用系統字型）" +
            "是品質檢查項；提供者明確回報的 0 是值，不是「沒掃」的預設值。" +
            "此契約未提供掃描範圍與時間，不據此宣稱全站驗收通過。",
            "項", "提供者 UI 品質掃描結果（範圍與來源更新時間未驗證）", FactTrustLevel.Reported, false, at, flicker);
    }

    // ── PL-007 多語系截圖基線 ──────────────────────────────────────────

    public static HardwareFact ShotBaselineFact(DateTimeOffset at, ShotBaselineProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, ShotBaselineKey, CatPl, "多語系截圖基線", FactAvailability.NotSupported,
                "本版未接入多語系截圖比對結果提供者；既有局部算繪測試不能代填多語系驗收結果。");

        (int Languages, int Baselines, bool AllMatch)? s;
        try { s = probe(); }
        catch (Exception error) { return ProbeFailure(at, ShotBaselineKey, CatPl, "多語系截圖基線", error); }

        if (s is null)
            return Unavailable(at, ShotBaselineKey, CatPl, "多語系截圖基線", FactAvailability.Unknown,
                "提供者未回傳可確認的樣本；未量不宣稱，不以零值代填。");

        var (langs, baselines, allMatch) = s.Value;
        if (langs < 0 || baselines < 0)
            return Unavailable(at, ShotBaselineKey, CatPl, "多語系截圖基線", FactAvailability.ReadError,
                "提供者回報無效樣本（負計數或無效量值）；不發布成功摘要。");
        if (baselines == 0)
            return Unavailable(at, ShotBaselineKey, CatPl, "多語系截圖基線", FactAvailability.Unknown,
                "提供者回報零份截圖基線；沒有可比對樣本，不能確認全部相符。");

        return new HardwareFact(ShotBaselineKey, CatPl, "多語系截圖基線",
            $"語言 {langs} 種、基線 {baselines} 份、全部相符={(allMatch ? "是" : "否")}。" +
            "這是提供者回報的比對結果；此契約未提供語言清單、雜湊方法與比對時間。不符是<b>版面漂移</b>訊號，" +
            "可能是翻譯溢出或佈局改動——是訊號，需人工確認再更新基線。",
            "份", "提供者多語系基線比對結果（方法與來源更新時間未驗證）", FactTrustLevel.Reported, false, at, baselines);
    }

    // ── PL-008 每頁首載預算 ────────────────────────────────────────────

    public static HardwareFact PageBudgetFact(DateTimeOffset at, PageBudgetProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, PageBudgetKey, CatPl, "每頁首載預算", FactAvailability.NotSupported,
                "本版未接入每頁首載量測結果提供者；PerfBudget.All 是指標門檻定義，不是已量測頁面。");

        (int Pages, int OverBudget)? s;
        try { s = probe(); }
        catch (Exception error) { return ProbeFailure(at, PageBudgetKey, CatPl, "每頁首載預算", error); }

        if (s is null)
            return Unavailable(at, PageBudgetKey, CatPl, "每頁首載預算", FactAvailability.Unknown,
                "提供者未回傳可確認的樣本；未量不宣稱，不以零值代填。");

        var (pages, over) = s.Value;
        if (pages < 0 || over < 0)
            return Unavailable(at, PageBudgetKey, CatPl, "每頁首載預算", FactAvailability.ReadError,
                "提供者回報無效樣本（負計數或無效量值）；不發布成功摘要。");
        if (pages == 0)
            return Unavailable(at, PageBudgetKey, CatPl, "每頁首載預算", FactAvailability.Unknown,
                "提供者回報零個已量測頁面；沒有首載樣本，不能確認預算通過。");

        return new HardwareFact(PageBudgetKey, CatPl, "每頁首載預算",
            $"頁面 {pages} 個、超預算 {over} 個。" +
            "首載預算是<b>效能門檻</b>不是功能：每個頁面的第一次載入要有時間上限；" +
            "超預算代表需要最佳化，不是「壞掉」——且量測環境（電源計畫）會影響結果。",
            "個", "提供者首載預算量測結果（環境與來源更新時間未驗證）", FactTrustLevel.Reported, false, at, over);
    }

    // ── PL-001 便攜／安裝雙包裝 ────────────────────────────────────────

    public static HardwareFact PackageFact(DateTimeOffset at, PackageProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, PackageKey, CatPl, "便攜／安裝雙包裝", FactAvailability.NotSupported,
                "本版未接入封裝狀態與產品方向宣告提供者；倉庫有部署器不代表本機安裝狀態或產品決策。");

        (bool PortableMode, bool InstallerMode, bool Decided)? s;
        try { s = probe(); }
        catch (Exception error) { return ProbeFailure(at, PackageKey, CatPl, "便攜／安裝雙包裝", error); }

        if (s is null)
            return Unavailable(at, PackageKey, CatPl, "便攜／安裝雙包裝", FactAvailability.Unknown,
                "提供者未回傳可確認的樣本；未量不宣稱，不以零值代填。");

        var (portable, installer, decided) = s.Value;
        return new HardwareFact(PackageKey, CatPl, "便攜／安裝雙包裝",
            $"便攜模式={(portable ? "有" : "無")}、安裝模式={(installer ? "有" : "無")}、" +
            $"產品方向={(decided ? "已定案" : "**需討論**")}。" +
            "雙包裝是提供者宣告的<b>產品方向決定</b>；此宣告不證明本機已安裝或當前產物已封裝。" +
            (decided ? "已定案。" : "尚未定案，本版明文標記需討論，不假裝已決定。") +
            "性格改變聲明：部署方式與實際檔案、登錄及設定寫入須另行核對；便攜不等於零寫入。",
            "", "提供者封裝／方向宣告（未驗證產物、本機狀態及來源更新時間）", FactTrustLevel.Reported, false, at, portable ? 1 : 0);
    }

    // ──────────────────────────── helper ────────────────────────────

    private static HardwareFact ProbeFailure(DateTimeOffset at, string key, string category, string name, Exception error)
    {
        bool denied = error is UnauthorizedAccessException or System.Security.SecurityException
            || error is System.Management.ManagementException { ErrorCode: System.Management.ManagementStatus.AccessDenied }
            || error is System.ComponentModel.Win32Exception { NativeErrorCode: 5 }
            || error.HResult == unchecked((int)0x80070005);
        return Unavailable(at, key, category, name,
            denied ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError,
            denied ? "提供者明確拒絕存取；未發布零值或部分摘要。" : "提供者執行失敗；未發布零值或部分摘要。");
    }

    private static HardwareFact Unavailable(DateTimeOffset at, string key, string category, string name,
        FactAvailability availability, string reason)
        => new(key, category, name, availability == FactAvailability.Unknown ? HardwareSnapshotService.UnknownStatusValue : "",
            "", "產品平台提供者（唯讀投影）", FactTrustLevel.Unknown, false, at, null, availability, reason);
}

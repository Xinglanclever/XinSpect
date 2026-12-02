using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace XinSpect;

/// <summary>
/// 證據與匯出（Vol2 第 410–419 項）：EV-001 PDF 報告（<c>ev.pdf</c>）、EV-002 證據包匯出（<c>ev.pack</c>）、
/// EV-003 報告差分頁（<c>ev.diff</c>）、EV-005 查詢聚合擴充（<c>ev.query.agg</c>）、EV-006 CLI watch（<c>ev.watch</c>）、
/// EV-007 快照排程器（<c>ev.schedule</c>，寫入經閘門）、EV-008 機隊並排（<c>ev.fleet</c>）、
/// EV-009 規則包版本對帳（<c>ev.rulever</c>）、EV-010 CSV/MD 匯出（<c>ev.csv</c>）、EV-011 自訂儀表板（<c>ev.dash</c>）。
/// </summary>
/// <remarks>
/// 本服務只投影呼叫端提供者的摘要，不產生 PDF、建包、驗證雜湊、執行查詢或建立排程。
/// 匯出遮蔽、manifest 獨立驗證與 WriteGate 等文字是政策，不能當作本次已執行或驗證的證據。
/// </remarks>
public static class EvidenceExportFactsService
{
    private const string Cat = "證據匯出";

    public const string PdfKey = "ev.pdf";
    public const string PackKey = "ev.pack";
    public const string DiffKey = "ev.diff";
    public const string QueryAggKey = "ev.query.agg";
    public const string WatchKey = "ev.watch";
    public const string ScheduleKey = "ev.schedule";
    public const string FleetKey = "ev.fleet";
    public const string RuleVerKey = "ev.rulever";
    public const string CsvKey = "ev.csv";
    public const string DashKey = "ev.dash";

    // ──────────────────────────── 探針接縫 ────────────────────────────

    public delegate (bool FontEmbedded, int Pages)? PdfProbe();
    public delegate (int Files, string ManifestHash)? PackProbe();
    public delegate (int Added, int Removed, int Changed)? DiffProbe();
    public delegate (int Clauses, string[] SupportedOps)? QueryAggProbe();
    public delegate (int IntervalSeconds, int Iterations)? WatchProbe();
    public delegate (bool ViaWriteGate, string Schedule)? ScheduleProbe();
    public delegate (int Machines, int Metrics)? FleetProbe();
    public delegate (string BuiltinVersion, int Rules)? RuleVerProbe();
    public delegate (int Rows, int Redacted)? CsvProbe();
    public delegate (int Keys, bool AllResolvable)? DashProbe();

    public static IReadOnlyList<HardwareFact> Collect(DateTimeOffset at,
        PdfProbe? pdf = null, PackProbe? pack = null, DiffProbe? diff = null, QueryAggProbe? queryAgg = null,
        WatchProbe? watch = null, ScheduleProbe? schedule = null, FleetProbe? fleet = null,
        RuleVerProbe? ruleVer = null, CsvProbe? csv = null, DashProbe? dash = null)
        =>
        [
            PdfFact(at, pdf), PackFact(at, pack), DiffFact(at, diff), QueryAggFact(at, queryAgg),
            WatchFact(at, watch), ScheduleFact(at, schedule), FleetFact(at, fleet),
            RuleVerFact(at, ruleVer), CsvFact(at, csv), DashFact(at, dash),
        ];

    // ── EV-001 PDF 報告 ────────────────────────────────────────────────

    public static HardwareFact PdfFact(DateTimeOffset at, PdfProbe? probe = null)
    {
        if (!TryRead<(bool FontEmbedded, int Pages)>(at, PdfKey, "PDF 報告", "頁",
            probe is null ? null : () => probe(), out var s, out var unavailable)) return unavailable;
        var (font, pages) = s;
        if (pages < 0)
            return Unavailable(at, PdfKey, "PDF 報告", "頁", FactAvailability.ReadError, "提供者回報的頁數不得為負數");
        return new HardwareFact(PdfKey, Cat, "PDF 報告",
            $"提供者回報頁數 {pages}、中文字型嵌入={(font ? "是" : "否")}。" +
            "本摘要未產生或檢查 PDF；中文字型嵌入旗標未獨立驗證。" +
            "本摘要只產生內容不落檔。",
            "頁", SummarySource("PDF 報告"), FactTrustLevel.Reported, false, at, pages);
    }

    // ── EV-002 證據包匯出 ──────────────────────────────────────────────

    public static HardwareFact PackFact(DateTimeOffset at, PackProbe? probe = null)
    {
        if (!TryRead<(int Files, string ManifestHash)>(at, PackKey, "證據包匯出", "檔",
            probe is null ? null : () => probe(), out var s, out var unavailable)) return unavailable;
        var (files, hash) = s;
        if (files < 0)
            return Unavailable(at, PackKey, "證據包匯出", "檔", FactAvailability.ReadError, "提供者回報的檔案數不得為負數");
        if (files == 0)
            return Unavailable(at, PackKey, "證據包匯出", "檔", FactAvailability.NotApplicable,
                "提供者回報沒有可打包的內容——不建構空包");
        return new HardwareFact(PackKey, Cat, "證據包匯出",
            $"提供者回報 {files} 個檔案、manifest 雜湊摘要 {Prefix(hash)}。" +
            "<b>manifest 可獨立驗證</b>是證據包政策；本摘要未建包、重讀內容或驗證雜湊。" +
            "本摘要不上傳；雜湊摘要不是數位簽章。",
            "檔", SummarySource("證據包匯出"), FactTrustLevel.Reported, false, at, files);
    }

    // ── EV-003 報告差分頁 ──────────────────────────────────────────────

    public static HardwareFact DiffFact(DateTimeOffset at, DiffProbe? probe = null)
    {
        if (!TryRead<(int Added, int Removed, int Changed)>(at, DiffKey, "報告差分頁", "項",
            probe is null ? null : () => probe(), out var s, out var unavailable)) return unavailable;
        var (added, removed, changed) = s;
        if (added < 0 || removed < 0 || changed < 0)
            return Unavailable(at, DiffKey, "報告差分頁", "項", FactAvailability.ReadError,
                "提供者回報的新增、移除與變更計數各自不得為負數");
        long total = (long)added + removed + changed;
        return new HardwareFact(DiffKey, Cat, "報告差分頁",
            $"提供者回報新增 {added}、移除 {removed}、變更 {changed} 項；加總 {total} 項。" +
            (total == 0 ? "回報計數加總為零（0 是值）。" : "") +
            "Derived 僅指三個回報計數的加總；本次未載入或比較快照，未獨立驗證差異。",
            "項", SummarySource("報告差分頁"), FactTrustLevel.Derived, false, at, total);
    }

    // ── EV-005 查詢聚合擴充 ────────────────────────────────────────────

    public static HardwareFact QueryAggFact(DateTimeOffset at, QueryAggProbe? probe = null)
    {
        if (!TryRead<(int Clauses, string[] SupportedOps)>(at, QueryAggKey, "查詢聚合擴充", "子句",
            probe is null ? null : () => probe(), out var s, out var unavailable)) return unavailable;
        var (clauses, ops) = s;
        if (clauses < 0 || ops is null)
            return Unavailable(at, QueryAggKey, "查詢聚合擴充", "子句", FactAvailability.ReadError,
                "提供者回報的子句數不得為負數，算子陣列不得為 null");
        return new HardwareFact(QueryAggKey, Cat, "查詢聚合擴充",
            $"提供者回報聚合子句 {clauses} 個、算子 {string.Join("、", ops)}。" +
            "<b>不破壞既有解析</b>是擴充政策；聚合結果是<b>導出數</b>，不取代原始值。" +
            "本摘要未執行查詢、驗證算子支援或檢查解析相容性。",
            "子句", SummarySource("查詢聚合擴充"), FactTrustLevel.Reported, false, at, clauses);
    }

    // ── EV-006 CLI watch ───────────────────────────────────────────────

    public static HardwareFact WatchFact(DateTimeOffset at, WatchProbe? probe = null)
    {
        if (!TryRead<(int IntervalSeconds, int Iterations)>(at, WatchKey, "CLI watch", "秒",
            probe is null ? null : () => probe(), out var s, out var unavailable)) return unavailable;
        var (interval, iters) = s;
        if (interval < 0 || iters < 0)
            return Unavailable(at, WatchKey, "CLI watch", "秒", FactAvailability.ReadError,
                "提供者回報的間隔與迭代次數各自不得為負數");
        if (interval == 0)
            return Unavailable(at, WatchKey, "CLI watch", "秒", FactAvailability.NotApplicable,
                "提供者回報未啟用週期收集——watch 需使用者明確指定間隔，預設不跑");
        return new HardwareFact(WatchKey, Cat, "CLI watch",
            $"提供者回報間隔 {interval} 秒、{iters} 次迭代。" +
            "watch 應由<b>使用者啟動</b>，不是常駐；週期收集有資源成本。" +
            "本摘要未啟動計時器或收集工作，未驗證迭代是否完成。",
            "秒", SummarySource("CLI watch"), FactTrustLevel.Reported, false, at, interval);
    }

    // ── EV-007 快照排程器 ──────────────────────────────────────────────

    public static HardwareFact ScheduleFact(DateTimeOffset at, ScheduleProbe? probe = null)
    {
        if (!TryRead<(bool ViaWriteGate, string Schedule)>(at, ScheduleKey, "快照排程器", "",
            probe is null ? null : () => probe(), out var s, out var unavailable)) return unavailable;
        var (viaGate, schedule) = s;
        return new HardwareFact(ScheduleKey, Cat, "快照排程器",
            $"提供者回報排程「{schedule}」、經寫入閘門={(viaGate ? "是" : "否")}。" +
            "政策要求<b>排程建立經 WriteGate</b>，未經閘門的寫入一律拒絕。" +
            "本摘要未查詢或建立系統排程，未獨立驗證寫入閘門是否執行。",
            "", SummarySource("快照排程器"), FactTrustLevel.Reported, false, at, viaGate ? 1 : 0);
    }

    // ── EV-008 機隊並排 ────────────────────────────────────────────────

    public static HardwareFact FleetFact(DateTimeOffset at, FleetProbe? probe = null)
    {
        if (!TryRead<(int Machines, int Metrics)>(at, FleetKey, "機隊並排", "台",
            probe is null ? null : () => probe(), out var s, out var unavailable)) return unavailable;
        var (machines, metrics) = s;
        if (machines < 0 || metrics < 0)
            return Unavailable(at, FleetKey, "機隊並排", "台", FactAvailability.ReadError,
                "提供者回報的機器數與指標數各自不得為負數");
        if (machines < 2)
            return Unavailable(at, FleetKey, "機隊並排", "台", FactAvailability.NotApplicable,
                "提供者回報少於兩台機器——機隊並排需要至少兩台，單機不假裝有機隊");
        return new HardwareFact(FleetKey, Cat, "機隊並排",
            $"提供者回報 {machines} 台 × {metrics} 項指標。" +
            "<b>並排是呈現不是排名</b>；本摘要未載入機隊快照或執行 RunOnSnapshots，" +
            "未獨立驗證機器識別、指標範圍或匿名化。",
            "台", SummarySource("機隊並排"), FactTrustLevel.Reported, false, at, machines);
    }

    // ── EV-009 規則包版本對帳 ──────────────────────────────────────────

    public static HardwareFact RuleVerFact(DateTimeOffset at, RuleVerProbe? probe = null)
    {
        if (!TryRead<(string BuiltinVersion, int Rules)>(at, RuleVerKey, "規則包版本對帳", "條",
            probe is null ? null : () => probe(), out var s, out var unavailable)) return unavailable;
        var (version, rules) = s;
        if (rules < 0)
            return Unavailable(at, RuleVerKey, "規則包版本對帳", "條", FactAvailability.ReadError,
                "提供者回報的規則數不得為負數");
        return new HardwareFact(RuleVerKey, Cat, "規則包版本對帳",
            $"提供者回報 builtin.json 版本 {version}、規則 {rules} 條。" +
            "規則包版本是<b>公開契約</b>，變更應附版本號與說明。" +
            "本摘要未載入規則包、解析版本或驗證規則數與版本對帳。",
            "條", SummarySource("規則包版本對帳"), FactTrustLevel.Reported, false, at, rules);
    }

    // ── EV-010 CSV/MD 匯出 ─────────────────────────────────────────────

    public static HardwareFact CsvFact(DateTimeOffset at, CsvProbe? probe = null)
    {
        if (!TryRead<(int Rows, int Redacted)>(at, CsvKey, "CSV/MD 匯出", "列",
            probe is null ? null : () => probe(), out var s, out var unavailable)) return unavailable;
        var (rows, redacted) = s;
        if (rows < 0 || redacted < 0)
            return Unavailable(at, CsvKey, "CSV/MD 匯出", "列", FactAvailability.ReadError,
                "提供者回報的列數與遮蔽值數各自不得為負數");
        return new HardwareFact(CsvKey, Cat, "CSV/MD 匯出",
            $"提供者回報可匯出 {rows} 列、{redacted} 個敏感值<b>已遮蔽</b>。" +
            "本摘要只產生內容不落檔；未實際匯出、檢查敏感值遮蔽或執行 CSV/MD 轉義往返驗證。",
            "列", SummarySource("CSV/MD 匯出"), FactTrustLevel.Reported, false, at, rows);
    }

    // ── EV-011 自訂儀表板 ──────────────────────────────────────────────

    public static HardwareFact DashFact(DateTimeOffset at, DashProbe? probe = null)
    {
        if (!TryRead<(int Keys, bool AllResolvable)>(at, DashKey, "自訂儀表板", "鍵",
            probe is null ? null : () => probe(), out var s, out var unavailable)) return unavailable;
        var (keys, resolvable) = s;
        if (keys < 0)
            return Unavailable(at, DashKey, "自訂儀表板", "鍵", FactAvailability.ReadError,
                "提供者回報的鍵數不得為負數");
        if (keys == 0)
            return Unavailable(at, DashKey, "自訂儀表板", "鍵", FactAvailability.NotApplicable,
                "提供者回報未選擇任何鍵——空儀表板不建構");
        return new HardwareFact(DashKey, Cat, "自訂儀表板",
            $"提供者回報選定 {keys} 個鍵、全部可解析={(resolvable ? "是" : "否")}。" +
            "鍵引用政策要求不存在的鍵會顯示空白而非 0。" +
            "本摘要未建立儀表板或執行配置校驗，未獨立驗證可解析旗標。",
            "鍵", SummarySource("自訂儀表板"), FactTrustLevel.Reported, false, at, keys);
    }

    // ──────────────────────────── helper ────────────────────────────

    private static bool TryRead<T>(DateTimeOffset at, string key, string name, string unit,
        Func<T?>? read, out T value, out HardwareFact unavailable) where T : struct
    {
        value = default;
        if (read is null)
        {
            unavailable = Unavailable(at, key, name, unit, FactAvailability.NotSupported,
                $"未接入{name}摘要提供者；本次未執行該項收集或操作，不以預設值代替回報");
            return false;
        }
        T? result;
        try { result = read(); }
        catch (Exception error)
        {
            bool denied = error is UnauthorizedAccessException or System.Security.SecurityException
                || error is System.Management.ManagementException { ErrorCode: System.Management.ManagementStatus.AccessDenied }
                || error is System.ComponentModel.Win32Exception { NativeErrorCode: 5 }
                || error.HResult == unchecked((int)0x80070005);
            unavailable = Unavailable(at, key, name, unit,
                denied ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError,
                $"{name}摘要提供者{(denied ? "拒絕存取" : "讀取失敗")}（{error.GetType().Name}）");
            return false;
        }
        if (result is null)
        {
            unavailable = Unavailable(at, key, name, unit, FactAvailability.ReadError,
                $"已接入{name}摘要提供者未回傳結果");
            return false;
        }
        value = result.Value;
        unavailable = null!;
        return true;
    }

    private static string Prefix(string hash) => string.IsNullOrEmpty(hash) ? "—" : hash[..Math.Min(12, hash.Length)] + "…";

    private static string SummarySource(string name)
        => $"呼叫端提供者摘要（{name}）；來源範圍、方法與來源更新時間未驗證；MeasuredAtUtc 為本次投影時間";

    private static HardwareFact Unavailable(DateTimeOffset at, string key, string name, string unit,
        FactAvailability availability, string reason)
        => new(key, Cat, name, "", unit, SummarySource(name), FactTrustLevel.Unknown, false, at, null, availability, reason);
}

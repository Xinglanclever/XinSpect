namespace XinSpect;

/// <summary>
/// 匯出收尾與使用體驗（Vol2 第 420–429 項）：EV-012 匯出驗證 CLI（<c>ev.verify</c>）、
/// EV-013 審計鏈時間軸（<c>ev.audit.timeline</c>）、EV-014 schema 遷移器（<c>ev.migrate</c>）、
/// EV-015 命名查詢視圖（<c>ev.namedquery</c>，寫入經閘門）、EV-016 報告浮水印（<c>ev.watermark</c>）、
/// EV-017 多語系報告（<c>ev.i18n</c>）、EV-018 .xinsig 密封格式（<c>ev.xinsig</c>）、EV-020 統一匯入框架（<c>ev.import</c>）、
/// UX-002 資料年齡徽章（<c>ux.age</c>）、UX-009 崩潰報告頁（<c>ux.crashreport</c>）。
/// </summary>
/// <remarks>
/// <para>
/// <b>紅線：</b>① 匯出驗證是<b>唯讀檢查</b>不修改 bundle；② 審計鏈與 EvidenceTimeline 並存不重疊；
/// ③ schema 遷移<b>不可逆要聲明</b>；④ 命名查詢／浮水印寫入經 WriteGate；⑤ 匯入值<b>Unknown 起步、不覆蓋本機值</b>；
/// ⑥ 崩潰報告<b>如實不粉飾</b>；⑦ 資料年齡如實（不美化為「即時」）。
/// </para>
/// </remarks>
public static class ExportUxFactsService
{
    private const string CatEv = "證據匯出";
    private const string CatUx = "使用體驗";

    public const string VerifyKey = "ev.verify";
    public const string AuditTimelineKey = "ev.audit.timeline";
    public const string MigrateKey = "ev.migrate";
    public const string NamedQueryKey = "ev.namedquery";
    public const string WatermarkKey = "ev.watermark";
    public const string I18nReportKey = "ev.i18n";
    public const string XinSigKey = "ev.xinsig";
    public const string ImportKey = "ev.import";
    public const string AgeKey = "ux.age";
    public const string CrashReportKey = "ux.crashreport";

    // ──────────────────────────── 探針接縫 ────────────────────────────

    public delegate (bool SchemaValid, string? Error) VerifyProbe();
    public delegate (int Entries, bool HashChained)? AuditTimelineProbe();
    public delegate (int FromVersion, int ToVersion, bool Reversible)? MigrateProbe();
    public delegate (int Profiles, bool ViaWriteGate)? NamedQueryProbe();
    public delegate (bool HasWatermark, string Text)? WatermarkProbe();
    public delegate (int Languages, double CoveragePercent)? I18nProbe();
    public delegate (bool Signed, bool Verifiable)? XinSigProbe();
    public delegate (int Sources, int ImportedFacts)? ImportProbe();
    public delegate (double AgeMinutes, bool IsLive)? AgeProbe();
    public delegate (int Crashes, bool Honest)? CrashReportProbe();

    public static IReadOnlyList<HardwareFact> Collect(DateTimeOffset at,
        VerifyProbe? verify = null, AuditTimelineProbe? auditTimeline = null, MigrateProbe? migrate = null,
        NamedQueryProbe? namedQuery = null, WatermarkProbe? watermark = null, I18nProbe? i18n = null,
        XinSigProbe? xinSig = null, ImportProbe? import = null, AgeProbe? age = null, CrashReportProbe? crash = null)
        =>
        [
            VerifyFact(at, verify), AuditTimelineFact(at, auditTimeline), MigrateFact(at, migrate),
            NamedQueryFact(at, namedQuery), WatermarkFact(at, watermark), I18nReportFact(at, i18n),
            XinSigFact(at, xinSig), ImportFact(at, import), AgeFact(at, age), CrashReportFact(at, crash),
        ];

    // ── EV-012 匯出驗證 CLI ────────────────────────────────────────────

    public static HardwareFact VerifyFact(DateTimeOffset at, VerifyProbe? probe = null)
    {
        const string source = "呼叫端 schema 驗證結果提供者（驗證對象／規格版本／來源時間未驗證）";
        const string name = "匯出驗證 CLI";
        if (probe is null)
            return new HardwareFact(VerifyKey, CatEv, name, "", "", "schema 驗證結果提供者（未接入）",
                FactTrustLevel.Unknown, false, at, null, FactAvailability.NotSupported,
                "未接入匯出 schema 驗證結果提供者；本次未執行 bundle 或 schema 驗證");

        (bool SchemaValid, string? Error) result;
        try { result = probe(); }
        catch (Exception error)
        {
            bool denied = error is UnauthorizedAccessException or System.Security.SecurityException
                || error is System.Management.ManagementException { ErrorCode: System.Management.ManagementStatus.AccessDenied }
                || error is System.ComponentModel.Win32Exception { NativeErrorCode: 5 }
                || error.HResult == unchecked((int)0x80070005);
            return new HardwareFact(VerifyKey, CatEv, name, "", "", source,
                FactTrustLevel.Unknown, false, at, null,
                denied ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError,
                $"schema 驗證結果提供者{(denied ? "拒絕存取" : "讀取失敗")}（{error.GetType().Name}）；驗證狀態不可讀");
        }

        var (valid, err) = result;
        string diagnostic = string.IsNullOrWhiteSpace(err) ? "未提供診斷" : err;
        string verdict = valid
            ? "schema 檢查通過（唯讀檢查：匯出 bundle 結構與規格一致；通過代表格式正確，不代表內容正確）。"
            : $"schema 檢查未通過：{diagnostic}。" +
              "<b>唯讀檢查</b>：驗證不修改 bundle，只報結構是否合規；" +
              "通過代表格式正確，不代表內容正確。";
        return new HardwareFact(VerifyKey, CatEv, "匯出驗證 CLI",
            "提供者回報：" + verdict +
            "界線：本摘要未重新讀取或驗證 bundle；驗證對象、規格版本、方法與來源更新時間未驗證，MeasuredAtUtc 為本次投影時間。",
            "", source, valid ? FactTrustLevel.Reported : FactTrustLevel.Unknown,
            false, at, valid ? 1 : null,
            valid ? FactAvailability.Present : FactAvailability.Unknown,
            valid ? null : "schema 檢查未通過（提供者回報）");
    }

    // ── EV-013 審計鏈時間軸 ────────────────────────────────────────────

    public static HardwareFact AuditTimelineFact(DateTimeOffset at, AuditTimelineProbe? probe = null)
    {
        const string source = "呼叫端審計鏈摘要提供者（紀錄範圍、鏈驗證方法與來源更新時間未驗證）";
        const string name = "審計鏈時間軸";
        if (probe is null)
            return SummaryUnavailable(at, AuditTimelineKey, name, "筆", source, FactAvailability.NotSupported,
                "未接入審計鏈摘要提供者；本次未載入日誌或重算鏈雜湊");

        (int Entries, bool HashChained)? s;
        try { s = probe(); }
        catch (Exception error)
        {
            return SummaryUnavailable(at, AuditTimelineKey, name, "筆", source, FactAvailability.ReadError, "", error);
        }
        if (s is null)
            return SummaryUnavailable(at, AuditTimelineKey, name, "筆", source, FactAvailability.ReadError,
                "審計鏈摘要提供者未回傳結果；審計條目與鏈狀態不可讀");

        var (entries, chained) = s.Value;
        if (entries < 0)
            return SummaryUnavailable(at, AuditTimelineKey, name, "筆", source, FactAvailability.ReadError,
                "審計鏈摘要提供者回報負的審計條目數；拒絕發布計數");
        if (entries == 0)
            return SummaryUnavailable(at, AuditTimelineKey, name, "筆", source, FactAvailability.NotApplicable,
                "提供者回報範圍沒有審計條目——不畫空時間軸；本摘要未驗證該範圍或鏈完整性");

        return new HardwareFact(AuditTimelineKey, CatEv, name,
            $"提供者回報審計條目 {entries} 筆、雜湊鏈旗標={(chained ? "完整" : "斷裂或未啟用")}。" +
            "<b>與 EvidenceTimeline 並存不重疊</b>：Timeline 是事件呈現，審計鏈記錄串接關係，" +
            "兩者刻意分開，不互相取代；雜湊鏈不等於數位簽章或不可否認性認證。" +
            "本摘要未載入日誌或重算雜湊；紀錄範圍、驗證方法與來源更新時間未獨立驗證，MeasuredAtUtc 為本次投影時間。",
            "筆", source, FactTrustLevel.Reported, false, at, entries);
    }

    // ── EV-014 schema 遷移器 ───────────────────────────────────────────

    public static HardwareFact MigrateFact(DateTimeOffset at, MigrateProbe? probe = null)
    {
        const string source = "呼叫端 schema 遷移摘要提供者（schema 身份、版本、可逆性、方法與來源更新時間未驗證）";
        const string name = "schema 遷移器";
        if (probe is null)
            return SummaryUnavailable(at, MigrateKey, name, "", source, FactAvailability.NotSupported,
                "未接入 schema 遷移摘要提供者；本次未讀取 schema 或執行遷移");

        (int FromVersion, int ToVersion, bool Reversible)? s;
        try { s = probe(); }
        catch (Exception error)
        {
            return SummaryUnavailable(at, MigrateKey, name, "", source, FactAvailability.ReadError, "", error);
        }
        if (s is null)
            return SummaryUnavailable(at, MigrateKey, name, "", source, FactAvailability.ReadError,
                "schema 遷移摘要提供者未回傳結果；遷移狀態不可讀");

        var (from, to, reversible) = s.Value;
        if (from < 0 || to < 0)
            return SummaryUnavailable(at, MigrateKey, name, "", source, FactAvailability.ReadError,
                "schema 遷移摘要提供者回報負的來源或目標版本；拒絕發布版本數值");
        if (to == 0)
            return SummaryUnavailable(at, MigrateKey, name, "", source, FactAvailability.NotApplicable,
                "提供者回報目標版本為零，沿用沒有可遷移的 schema 狀態；不需遷移不代表已是最新，本摘要未驗證實際遷移路徑");

        return new HardwareFact(MigrateKey, CatEv, name,
            $"提供者回報 v{from}→v{to}、可逆旗標={(reversible ? "是" : "否")}。" +
            "<b>升級不可逆要聲明</b>：schema 升級若丟棄舊欄位，降版會讀不回來——" +
            "本項保留提供者的可逆性聲明，不假裝升級無痛。" +
            "本摘要未讀取 schema 或執行遷移；schema 身份、版本支援、可逆性、方法與來源更新時間未獨立驗證，MeasuredAtUtc 為本次投影時間。",
            "", source, FactTrustLevel.Reported, false, at, to);
    }

    // ── EV-015 命名查詢視圖 ────────────────────────────────────────────

    public static HardwareFact NamedQueryFact(DateTimeOffset at, NamedQueryProbe? probe = null)
    {
        const string source = "呼叫端命名查詢摘要提供者（查詢範圍、持久化、實際 WriteGate 與來源更新時間未驗證）";
        const string name = "命名查詢視圖";
        if (probe is null)
            return SummaryUnavailable(at, NamedQueryKey, name, "個", source, FactAvailability.NotSupported,
                "未接入命名查詢摘要提供者；本次未盤點查詢視圖或檢查寫入閘門");

        (int Profiles, bool ViaWriteGate)? s;
        try { s = probe(); }
        catch (Exception error)
        {
            return SummaryUnavailable(at, NamedQueryKey, name, "個", source, FactAvailability.ReadError, "", error);
        }
        if (s is null)
            return SummaryUnavailable(at, NamedQueryKey, name, "個", source, FactAvailability.ReadError,
                "命名查詢摘要提供者未回傳結果；查詢視圖不可讀");

        var (profiles, gate) = s.Value;
        if (profiles < 0)
            return SummaryUnavailable(at, NamedQueryKey, name, "個", source, FactAvailability.ReadError,
                "命名查詢摘要提供者回報負的視圖數；拒絕發布計數");

        return new HardwareFact(NamedQueryKey, CatEv, name,
            $"提供者回報已存查詢視圖 {profiles} 個、寫入經閘門旗標={(gate ? "是" : "否")}。" +
            "查詢視圖是<b>使用者資產</b>——持久化是寫入，應經 WriteGate 留痕；" +
            "視圖不改變查詢語意，只記住條件。" +
            "本摘要未盤點視圖或執行寫入；查詢範圍、持久化、實際閘門與來源更新時間未獨立驗證，MeasuredAtUtc 為本次投影時間。",
            "個", source, FactTrustLevel.Reported, false, at, profiles);
    }

    // ── EV-016 報告浮水印 ──────────────────────────────────────────────

    public static HardwareFact WatermarkFact(DateTimeOffset at, WatermarkProbe? probe = null)
    {
        const string source = "呼叫端浮水印摘要提供者（報告身份、設定適用範圍、渲染結果與來源更新時間未驗證）";
        const string name = "報告浮水印";
        if (probe is null)
            return SummaryUnavailable(at, WatermarkKey, name, "", source, FactAvailability.NotSupported,
                "未接入浮水印摘要提供者；本次未讀取或渲染報告，不能確認未設浮水印");

        (bool HasWatermark, string Text)? s;
        try { s = probe(); }
        catch (Exception error)
        {
            return SummaryUnavailable(at, WatermarkKey, name, "", source, FactAvailability.ReadError, "", error);
        }
        if (s is null)
            return SummaryUnavailable(at, WatermarkKey, name, "", source, FactAvailability.ReadError,
                "浮水印摘要提供者未回傳結果；浮水印狀態不可讀");

        var (has, text) = s.Value;
        return new HardwareFact(WatermarkKey, CatEv, name,
            (has ? $"提供者回報已設浮水印「{text}」（設定摘要）。" : "提供者回報未設浮水印。") +
            "本摘要未讀取或渲染報告；報告身份、設定適用範圍、實際顯示與來源更新時間未獨立驗證，MeasuredAtUtc 為本次投影時間。",
            "", source, FactTrustLevel.Reported, false, at, has ? 1 : 0);
    }

    // ── EV-017 多語系報告 ──────────────────────────────────────────────

    public static HardwareFact I18nReportFact(DateTimeOffset at, I18nProbe? probe = null)
    {
        const string source = "呼叫端多語系報告摘要提供者（可用語言、報告／語言範圍、字串分母、方法與來源更新時間未驗證）";
        const string name = "多語系報告";
        if (probe is null)
            return new HardwareFact(I18nReportKey, CatEv, name, "", "%", "多語系報告摘要提供者（未接入）",
                FactTrustLevel.Unknown, false, at, null, FactAvailability.NotSupported,
                "未接入多語系報告摘要提供者；本次未計算指定報告／語言範圍的翻譯覆蓋率，不能確認可用語言數或覆蓋率為零");

        (int Languages, double CoveragePercent)? s;
        try { s = probe(); }
        catch (Exception error)
        {
            bool denied = error is UnauthorizedAccessException or System.Security.SecurityException
                || error is System.Management.ManagementException { ErrorCode: System.Management.ManagementStatus.AccessDenied }
                || error is System.ComponentModel.Win32Exception { NativeErrorCode: 5 }
                || error.HResult == unchecked((int)0x80070005);
            return new HardwareFact(I18nReportKey, CatEv, name, "", "%", source,
                FactTrustLevel.Unknown, false, at, null,
                denied ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError,
                $"多語系報告摘要提供者{(denied ? "拒絕存取" : "讀取失敗")}（{error.GetType().Name}）；報告語言狀態不可讀");
        }

        if (s is null)
            return new HardwareFact(I18nReportKey, CatEv, name, "", "%", source,
                FactTrustLevel.Unknown, false, at, null, FactAvailability.ReadError,
                "多語系報告摘要提供者未回傳結果；報告語言狀態不可讀");

        var (langs, cov) = s.Value;
        if (langs < 0 || !double.IsFinite(cov) || cov < 0 || cov > 100)
            return new HardwareFact(I18nReportKey, CatEv, name, "", "%", source,
                FactTrustLevel.Unknown, false, at, null, FactAvailability.ReadError,
                "多語系報告摘要提供者回報無效語言數或覆蓋率（語言數須非負、百分比須為 0–100 的有限值）；拒絕發布數值");

        return new HardwareFact(I18nReportKey, CatEv, name,
            $"提供者回報語言 {langs} 種、翻譯覆蓋率 {cov:0.#}%。" +
            "<b>翻譯覆蓋率守門</b>：未收錄的字串會回退原文（不是顯示空白）——" +
            "覆蓋率低不代表報告不可用，但要如實標示，不假裝全翻譯。" +
            "實際可用語言、指定報告／語言範圍、字串分母與計算方法及來源更新時間未獨立驗證；" +
            "MeasuredAtUtc 為本次投影時間，不代表來源更新時間。",
            "%", source, FactTrustLevel.Reported, false, at, cov);
    }

    // ── EV-018 .xinsig 密封格式 ────────────────────────────────────────

    public static HardwareFact XinSigFact(DateTimeOffset at, XinSigProbe? probe = null)
    {
        const string source = "呼叫端密封格式摘要提供者（套件身份、格式、簽署者、可驗證性與來源更新時間未驗證）";
        const string name = ".xinsig 密封格式";
        if (probe is null)
            return SummaryUnavailable(at, XinSigKey, name, "", source, FactAvailability.NotSupported,
                "未接入密封格式摘要提供者；本次未讀取套件或驗證數位簽章");

        (bool Signed, bool Verifiable)? s;
        try { s = probe(); }
        catch (Exception error)
        {
            return SummaryUnavailable(at, XinSigKey, name, "", source, FactAvailability.ReadError, "", error);
        }
        if (s is null)
            return SummaryUnavailable(at, XinSigKey, name, "", source, FactAvailability.ReadError,
                "密封格式摘要提供者未回傳結果；密封狀態不可讀");

        var (signed, verifiable) = s.Value;
        return new HardwareFact(XinSigKey, CatEv, name,
            $"提供者回報密封 zip＋簽章旗標={(signed ? "有" : "無")}、內建驗證旗標={(verifiable ? "有" : "無")}。" +
            "<b>格式 spec 公開</b>、接收方可獨立驗證是設計要求；本摘要未讀取套件、驗簽或確認簽署者。" +
            "簽章即使有效也不證明內容正確；套件身份、格式、可驗證性與來源更新時間未獨立驗證，MeasuredAtUtc 為本次投影時間。",
            "", source, FactTrustLevel.Reported, false, at, signed ? 1 : 0);
    }

    // ── EV-020 統一匯入框架 ────────────────────────────────────────────

    public static HardwareFact ImportFact(DateTimeOffset at, ImportProbe? probe = null)
    {
        const string source = "呼叫端外部匯入摘要提供者（來源身份、格式、範圍、完整性與來源更新時間未驗證）";
        const string name = "統一匯入框架";
        if (probe is null)
            return SummaryUnavailable(at, ImportKey, name, "筆", source, FactAvailability.NotSupported,
                "未接入外部匯入摘要提供者；本次未讀取或解析外部來源");

        (int Sources, int ImportedFacts)? s;
        try { s = probe(); }
        catch (Exception error)
        {
            return SummaryUnavailable(at, ImportKey, name, "筆", source, FactAvailability.ReadError, "", error);
        }
        if (s is null)
            return SummaryUnavailable(at, ImportKey, name, "筆", source, FactAvailability.ReadError,
                "外部匯入摘要提供者未回傳結果；匯入狀態不可讀");

        var (sources, facts) = s.Value;
        if (sources < 0 || facts < 0)
            return SummaryUnavailable(at, ImportKey, name, "筆", source, FactAvailability.ReadError,
                "外部匯入摘要提供者回報負的來源或事實數；拒絕發布計數");
        if (sources == 0)
            return SummaryUnavailable(at, ImportKey, name, "筆", source, FactAvailability.NotApplicable,
                "提供者回報沒有可匯入的來源；不從缺來源推論，本摘要未盤點或解析檔案");

        return new HardwareFact(ImportKey, CatEv, name,
            $"提供者回報來源 {sources} 個、匯入事實 {facts} 筆。" +
            "<b>匯入值 Unknown 起步、不覆蓋本機值</b>是匯入政策；與本機實測衝突時應<b>保留兩者</b>供判讀，不靜默覆蓋。" +
            "本摘要只接收計數，未讀取、解析或評估匯入值，也未驗證該政策已執行；" +
            "來源身份、格式、範圍、完整性與來源更新時間未獨立驗證，MeasuredAtUtc 為本次投影時間。",
            "筆", source, FactTrustLevel.Reported, false, at, facts);
    }

    // ── UX-002 資料年齡徽章 ────────────────────────────────────────────

    public static HardwareFact AgeFact(DateTimeOffset at, AgeProbe? probe = null)
    {
        const string source = "呼叫端年齡摘要提供者（範圍／方法／來源更新時間未驗證）";
        const string name = "資料年齡";
        if (probe is null)
            return new HardwareFact(AgeKey, CatUx, name, "", "分鐘", "年齡摘要提供者（未接入）",
                FactTrustLevel.Unknown, false, at, null, FactAvailability.NotSupported,
                "未接入年齡／即時旗標摘要提供者；未讀取來源時戳，不能確認年齡為零或已即時");

        (double AgeMinutes, bool IsLive)? s;
        try { s = probe(); }
        catch (Exception error)
        {
            bool denied = error is UnauthorizedAccessException or System.Security.SecurityException
                || error is System.Management.ManagementException { ErrorCode: System.Management.ManagementStatus.AccessDenied }
                || error is System.ComponentModel.Win32Exception { NativeErrorCode: 5 }
                || error.HResult == unchecked((int)0x80070005);
            return new HardwareFact(AgeKey, CatUx, name, "", "分鐘", source,
                FactTrustLevel.Unknown, false, at, null,
                denied ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError,
                $"年齡摘要提供者{(denied ? "拒絕存取" : "讀取失敗")}（{error.GetType().Name}）；未取得可確認的年齡摘要");
        }

        if (s is null)
            return new HardwareFact(AgeKey, CatUx, name, "", "分鐘", source,
                FactTrustLevel.Unknown, false, at, null, FactAvailability.ReadError,
                "年齡摘要提供者未回傳結果；資料年齡不可讀");

        var (age, live) = s.Value;
        if (!double.IsFinite(age) || age < 0)
            return new HardwareFact(AgeKey, CatUx, name, "", "分鐘", source,
                FactTrustLevel.Unknown, false, at, null, FactAvailability.ReadError,
                "年齡摘要提供者回報無效分鐘數（負數或非有限值）；拒絕發布年齡");

        return new HardwareFact(AgeKey, CatUx, name,
            $"提供者回報資料年齡 {age:0.#} 分鐘、即時旗標={(live ? "是" : "否")}。" +
            "<b>如實不美化</b>：只呈現提供者回報，不讓舊值冒充現況；0 分鐘是值，不代表本工具已確認來源新鮮度。" +
            "來源身份、範圍、取得／來源更新時間、計算方法與時鐘基準，以及即時旗標的真實性均未獨立驗證；" +
            "MeasuredAtUtc 是呼叫端的事實投影時間，不是已知的來源更新時間。",
            "分鐘", source, FactTrustLevel.Reported, false, at, age);
    }

    // ── UX-009 崩潰報告頁 ──────────────────────────────────────────────

    public static HardwareFact CrashReportFact(DateTimeOffset at, CrashReportProbe? probe = null)
    {
        const string source = "呼叫端崩潰摘要提供者（來源／期間／收集方法未驗證）";
        const string name = "崩潰報告頁";
        if (probe is null)
            return new HardwareFact(CrashReportKey, CatUx, name, "", "次", "崩潰摘要提供者（未接入）",
                FactTrustLevel.Unknown, false, at, null, FactAvailability.NotSupported,
                "未接入崩潰摘要提供者；本輪未執行異常結束檢查");

        (int Crashes, bool Honest)? s;
        try { s = probe(); }
        catch (Exception error)
        {
            bool denied = error is UnauthorizedAccessException or System.Security.SecurityException
                || error is System.Management.ManagementException { ErrorCode: System.Management.ManagementStatus.AccessDenied }
                || error is System.ComponentModel.Win32Exception { NativeErrorCode: 5 }
                || error.HResult == unchecked((int)0x80070005);
            return new HardwareFact(CrashReportKey, CatUx, name, "", "次", source,
                FactTrustLevel.Unknown, false, at, null,
                denied ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError,
                $"崩潰摘要提供者{(denied ? "拒絕存取" : "讀取失敗")}（{error.GetType().Name}）；未取得可確認的崩潰摘要");
        }

        if (s is null)
            return new HardwareFact(CrashReportKey, CatUx, name, "", "次", source,
                FactTrustLevel.Unknown, false, at, null, FactAvailability.ReadError,
                "崩潰摘要提供者未回傳結果；崩潰報告不可讀");

        var (crashes, honest) = s.Value;
        if (crashes < 0)
            return new HardwareFact(CrashReportKey, CatUx, name, "", "次", source,
                FactTrustLevel.Unknown, false, at, null, FactAvailability.ReadError,
                "崩潰摘要提供者回報負的異常結束次數；拒絕發布計數");

        return new HardwareFact(CrashReportKey, CatUx, name,
            $"提供者回報異常結束 {crashes} 次{(crashes == 0 ? "（0 是值，僅限提供者回報範圍）" : "")}。" +
            $"報告如實性={(honest ? "提供者聲明如實" : "提供者標示可能未如實")}。" +
            "<b>如實不粉飾</b>：只呈現提供者回報，不美化為「已修復」。" +
            "來源、統計期間與收集方法未驗證；未獨立核對紀錄、發生時間或版本，" +
            "未驗證跨啟動完整性或下次啟動呈現。",
            "次", source, honest ? FactTrustLevel.Reported : FactTrustLevel.Unknown,
            false, at, honest ? crashes : null, honest ? FactAvailability.Present : FactAvailability.Unknown,
            honest ? null : "提供者標示崩潰報告可能未如實；次數僅保留於文字，需人工核對");
    }

    // ──────────────────────────── helper ────────────────────────────

    private static HardwareFact SummaryUnavailable(DateTimeOffset at, string key, string name, string unit, string source,
        FactAvailability availability, string reason, Exception? error = null)
    {
        if (error is not null)
        {
            bool denied = error is UnauthorizedAccessException or System.Security.SecurityException
                || error is System.Management.ManagementException { ErrorCode: System.Management.ManagementStatus.AccessDenied }
                || error is System.ComponentModel.Win32Exception { NativeErrorCode: 5 }
                || error.HResult == unchecked((int)0x80070005);
            availability = denied ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError;
            reason = $"{name}摘要提供者{(denied ? "拒絕存取" : "讀取失敗")}（{error.GetType().Name}）；本摘要未取得可確認的結果";
        }
        return new HardwareFact(key, CatEv, name, "", unit, source, FactTrustLevel.Unknown, false, at, null, availability, reason);
    }

}

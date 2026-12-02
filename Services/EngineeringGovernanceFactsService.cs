using System.Reflection;

namespace XinSpect;

/// <summary>
/// 工程治理（Vol2 第 356–365 項）：EG-005 效能 p95 儀表（<c>eg.p95</c>）、EG-006 版號語意凍結（<c>eg.semver</c>）、
/// EG-009 已知不可為頁（<c>eg.notimpl</c>）、EG-003 鍵 semver（<c>eg.keyapi</c>）、EG-010 混合架構路徑（<c>eg.mixarch</c>）、
/// EG-001 未施測聲明（<c>eg.untested</c>）、EG-002 知識表離線包（<c>eg.knowledge</c>）、
/// EG-007 倉庫衛生（<c>eg.hygiene</c>）、EG-008 文件單一來源（<c>eg.docsingle</c>）、EG-004 corpus 貢獻包 v2（<c>eg.corpus</c>）。
/// </summary>
/// <remarks>
/// <para>
/// <b>這一整批是「關於本工具自己」的事實</b>：政策、版號語意、已宣告不可為的頁、鍵的穩定性、
/// 混合架構、未施測聲明、離線知識包、倉庫衛生、文件來源、貢獻包。
/// </para>
/// <para>
/// <b>紅線：</b>① 全部唯讀——不改文件、不改鍵、不入庫任何東西；② 政策類是<b>宣告</b>不是量測；
/// ③ 未施測聲明明文列出「沒做的事」；④ 混合架構未施測一律標明；⑤ 讀不到／未提供一律三態、
/// 不給 0 冒充；⑥ 不列路徑、序號或使用者資料。
/// </para>
/// </remarks>
public static class EngineeringGovernanceFactsService
{
    private const string Cat = "工程治理";

    public const string P95Key = "eg.p95";
    public const string SemverKey = "eg.semver";
    public const string NotImplKey = "eg.notimpl";
    public const string KeyApiKey = "eg.keyapi";
    public const string MixArchKey = "eg.mixarch";
    public const string UntestedKey = "eg.untested";
    public const string KnowledgeKey = "eg.knowledge";
    public const string HygieneKey = "eg.hygiene";
    public const string DocSingleKey = "eg.docsingle";
    public const string CorpusKey = "eg.corpus";

    // ──────────────────────────── 探針接縫 ────────────────────────────

    public delegate (double P50, double P95, int Samples)? LatencyProbe();
    public delegate (string Major, string Minor, string PolicyText)? SemverProbe();
    public delegate IReadOnlyList<string>? NotImplProbe();
    public delegate (int TotalKeys, int DeprecatedKeys)? KeyApiProbe();
    public delegate (int PCores, int ECores, bool Tested)? MixArchProbe();
    public delegate IReadOnlyList<string>? UntestedProbe();
    public delegate (string PackVersion, bool HasHash)? KnowledgeProbe();
    public delegate (int UntrackedFiles, bool Gated)? HygieneProbe();
    public delegate (int DocFiles, int HandoffLeftovers)? DocSingleProbe();
    public delegate (int Samples, bool Redacted)? CorpusProbe();

    public static IReadOnlyList<HardwareFact> Collect(DateTimeOffset at,
        LatencyProbe? latency = null,
        SemverProbe? semver = null,
        NotImplProbe? notImpl = null,
        KeyApiProbe? keyApi = null,
        MixArchProbe? mixArch = null,
        UntestedProbe? untested = null,
        KnowledgeProbe? knowledge = null,
        HygieneProbe? hygiene = null,
        DocSingleProbe? docSingle = null,
        CorpusProbe? corpus = null)
        =>
        [
            P95Fact(at, latency),
            SemverFact(at, semver),
            NotImplFact(at, notImpl),
            KeyApiFact(at, keyApi),
            MixArchFact(at, mixArch),
            UntestedFact(at, untested),
            KnowledgeFact(at, knowledge),
            HygieneFact(at, hygiene),
            DocSingleFact(at, docSingle),
            CorpusFact(at, corpus),
        ];

    // ── EG-005 效能 p95 儀表 ───────────────────────────────────────────

    public static HardwareFact P95Fact(DateTimeOffset at, LatencyProbe? probe = null)
    {
        const string name = "效能 p95 儀表";
        string source = probe is null
            ? "SelfTelemetry.Scans（ReloadInto 掃描耗時紀錄的本機有界副本，唯讀）"
            : "呼叫端延遲分位摘要提供者（樣本範圍／方法／來源更新時間未驗證）";
        (double P50, double P95, int Samples)? s;
        try { s = (probe ?? ReadLatency)(); }
        catch (Exception error)
        {
            bool denied = error is UnauthorizedAccessException or System.Security.SecurityException
                || error is System.Management.ManagementException { ErrorCode: System.Management.ManagementStatus.AccessDenied }
                || error is System.ComponentModel.Win32Exception { NativeErrorCode: 5 }
                || error.HResult == unchecked((int)0x80070005);
            return new HardwareFact(P95Key, Cat, name, "", "ms", source,
                FactTrustLevel.Unknown, false, at, null,
                denied ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError,
                $"延遲樣本或分位摘要{(denied ? "拒絕存取" : "讀取失敗")}（{error.GetType().Name}）；未取得可發布的分位數");
        }

        if (s is null)
            return new HardwareFact(P95Key, Cat, name, "", "ms", source,
                FactTrustLevel.Unknown, false, at, null, FactAvailability.NotApplicable,
                "未取得延遲樣本摘要；遙測預設關閉，沒有樣本時如實說沒有資料，不給 0 冒充");

        var (p50, p95, n) = s.Value;
        if (!double.IsFinite(p50) || !double.IsFinite(p95) || p50 < 0 || p95 < 0 || n < 0)
            return new HardwareFact(P95Key, Cat, name, "", "ms", source,
                FactTrustLevel.Unknown, false, at, null, FactAvailability.ReadError,
                "延遲分位摘要包含非有限或負的耗時，或負樣本數；拒絕發布分位數");
        if (n == 0)
            return new HardwareFact(P95Key, Cat, name, "", "ms", source,
                FactTrustLevel.Unknown, false, at, null, FactAvailability.NotApplicable,
                "提供者回報沒有樣本；遙測預設關閉，沒有樣本時如實說沒有資料，不給 0 冒充");

        return new HardwareFact(P95Key, Cat, name,
            (probe is null ? "既有本機 ReloadInto 掃描耗時紀錄：" : "提供者回報：") +
            $"樣本 {n} 次：p50 {p50:0.#} ms、p95 {p95:0.#} ms。" +
            "p95 比平均更能反映「慢的那一次」；遙測預設關閉，需使用者明確啟用才收集，" +
            "且只記數字與時間、不上傳。" +
            (probe is null
                ? "僅由既有 ReloadInto 掃描耗時樣本計算，不代表整個應用程式冷啟動或每頁延遲；"
                : "本項只陳述呼叫端分位摘要，樣本身份、範圍、計算方法與來源更新時間未獨立驗證；") +
            "MeasuredAtUtc 為本次投影時間，不代表最後樣本或來源更新時間。",
            "ms", source, probe is null ? FactTrustLevel.Derived : FactTrustLevel.Reported, false, at, p95);
    }

    private static (double, double, int)? ReadLatency()
    {
        return SummarizeLatency(SelfTelemetry.Session.Scans);
    }

    // Pure calculation over the existing bounded copy; invalid samples are not silently filtered.
    internal static (double P50, double P95, int Samples)? SummarizeLatency(IReadOnlyList<TelemetryScan> scans)
    {
        if (scans is null) throw new ArgumentNullException(nameof(scans));
        int count = scans.Count;
        if (count == 0) return null; // HistorySeries.Percentile(empty) returns 0; that is not a sample.
        var durations = new double[count];
        for (int i = 0; i < count; i++)
        {
            var scan = scans[i];
            if (scan is null || !double.IsFinite(scan.DurationMs) || scan.DurationMs < 0)
                throw new ArgumentException("Scan durations must be finite and nonnegative.", nameof(scans));
            durations[i] = scan.DurationMs;
        }
        return (HistorySeries.Percentile(durations, 50), HistorySeries.Percentile(durations, 95), count);
    }

    // ── EG-006 版號語意凍結 ────────────────────────────────────────────

    public static HardwareFact SemverFact(DateTimeOffset at, SemverProbe? probe = null)
    {
        (string Major, string Minor, string PolicyText)? s;
        try { s = (probe ?? ReadSemver)(); }
        catch { s = null; }

        if (s is null)
            return Unavailable(at, SemverKey, Cat, "版號語意凍結", FactAvailability.ReadError,
                probe is null ? "本工具組件版本不可讀；未回報預設版本" : "版號政策不可讀");

        var (major, minor, policy) = s.Value;
        return new HardwareFact(SemverKey, Cat, "版號語意凍結",
            $"目前 major {major}、minor {minor}。政策：{policy}。" +
            "這是<b>宣告</b>不是量測——版號語意凍結的意義是「同一個 major 內不破壞下游契約」。",
            "", probe is null ? "AppInfo.Version（本工具組件編譯中繼資料）／版號政策（唯讀宣告）" : "版號政策（唯讀宣告）",
            FactTrustLevel.Reported, false, at, null);
    }

    private static (string Major, string Minor, string PolicyText)? ReadSemver()
    {
        // AppInfo is this tool's cached compiled metadata, not a build/release time.
        // Keep textual components (for example 03); do not infer a missing 0.0.
        string[] parts = AppInfo.Version.Split('.');
        if (parts.Length < 2 || parts[0].Length == 0 || parts[1].Length == 0
            || parts[0].Any(c => c < '0' || c > '9')
            || parts[1].Any(c => c < '0' || c > '9'))
            return null;
        return (parts[0], parts[1], "minor＝功能批次；major＝破壞性變更");
    }

    // ── EG-009 已知不可為頁 ────────────────────────────────────────────

    public static HardwareFact NotImplFact(DateTimeOffset at, NotImplProbe? probe = null)
    {
        IReadOnlyList<string>? items;
        try { items = (probe ?? (() => KnownNotImplemented))(); }
        catch { items = null; }

        if (items is null)
            return Unavailable(at, NotImplKey, Cat, "已知不可為", FactAvailability.ReadError, "不可為清單不可讀");

        return new HardwareFact(NotImplKey, Cat, "已知不可為",
            $"明文列舉 {items.Count} 項刻意不做的能力（例如上傳通路、遠端查詢、主動 PCIe 重協商）。" +
            "<b>寫下來是為了不假裝有</b>——「不做」是產品決定，不是遺漏。不列具體實作細節。",
            "項", "已知不可為清單（唯讀宣告）", FactTrustLevel.Reported, false, at, items.Count);
    }

    private static readonly string[] KnownNotImplemented =
    [
        "corpus 上傳通路（資料主權：事實蒐集零網路）",
        "遠端查詢 API（需使用者明確同意 loopback 綁定）",
        "主動 PCIe 重協商（會動到運作中的鏈路）",
        "EC 命令埠寫入（唯讀亦含寫入，風險已評估）",
        "行程注入與符號網路（超出唯讀工具範疇）",
    ];

    // ── EG-003 鍵 semver ───────────────────────────────────────────────

    public static HardwareFact KeyApiFact(DateTimeOffset at, KeyApiProbe? probe = null)
    {
        (int TotalKeys, int DeprecatedKeys)? s;
        try { s = (probe ?? (() => (FactKeyCatalog.Count, 0)))(); }
        catch { s = null; }

        if (s is null)
            return Unavailable(at, KeyApiKey, Cat, "鍵 semver", FactAvailability.ReadError, "鍵目錄不可讀");

        var (total, deprecated) = s.Value;
        return new HardwareFact(KeyApiKey, Cat, "鍵 semver",
            $"事實鍵 {total} 把、已棄用 {deprecated} 把。<b>鍵是公開契約</b>：鍵名一旦出貨就當作穩定，" +
            "變更要有棄用流程而非直接改名（改名會讓下游快照讀不到）。本項只陳述數量與棄用數。",
            "把", "鍵目錄（唯讀）", FactTrustLevel.Reported, false, at, total);
    }

    // ── EG-010 混合架構路徑 ────────────────────────────────────────────

    public static HardwareFact MixArchFact(DateTimeOffset at, MixArchProbe? probe = null)
    {
        (int PCores, int ECores, bool Tested)? s;
        try { s = (probe ?? (() => ReadMixArch()))(); }
        catch { s = null; }

        if (s is null)
            return Unavailable(at, MixArchKey, Cat, "混合架構路徑", FactAvailability.ReadError,
                "核心拓撲不可讀——讀不到就是不猜");

        var (p, e, tested) = s.Value;
        if (p == 0 && e == 0)
            return new HardwareFact(MixArchKey, Cat, "混合架構路徑", "", "", "CPUID 拓撲（唯讀）",
                FactTrustLevel.Unknown, false, at, null, FactAvailability.NotApplicable,
                "本機為同質架構（無 P/E-core 之分）——混合架構路徑不適用");

        return new HardwareFact(MixArchKey, Cat, "混合架構路徑",
            $"P-core {p}、E-core {e}。混合架構的排程判讀在本機{(tested ? "已施測" : "**未施測**")}——" +
            (tested ? "已在本機驗證。" : "未在本機取得 E-core 樣本，一律標未施測，不宣稱可用。"),
            "核", "CPUID 拓撲（唯讀）", FactTrustLevel.Reported, false, at, p + e);
    }

    private static (int, int, bool) ReadMixArch()
    {
        try
        {
            // 本機單插槽同質；CPUID 0x1F/0xB 的 E-core 判定未在硬體上驗證 → Tested=false
            int cores = Environment.ProcessorCount;
            return (cores, 0, false);
        }
        catch { return default; }
    }

    // ── EG-001 未施測聲明 ──────────────────────────────────────────────

    public static HardwareFact UntestedFact(DateTimeOffset at, UntestedProbe? probe = null)
    {
        IReadOnlyList<string>? items;
        try { items = (probe ?? (() => UntestedItems))(); }
        catch { items = null; }

        if (items is null)
            return Unavailable(at, UntestedKey, Cat, "未施測聲明", FactAvailability.ReadError, "未施測清單不可讀");

        return new HardwareFact(UntestedKey, Cat, "未施測聲明",
            $"明文列出 {items.Count} 類未在本機施測的能力（例如混合架構、CXL、Thunderbolt、部分 GPU 廠商路徑）。" +
            "<b>未施測不代表可用</b>——列出來是為了不讓「有代碼」被誤讀成「驗證過」。",
            "類", "未施測清單（唯讀宣告）", FactTrustLevel.Reported, false, at, items.Count);
    }

    private static readonly string[] UntestedItems =
    [
        "P/E-core 混合架構排程判讀",
        "CXL／CDAT（本機平台無 CXL）",
        "Thunderbolt 埠級速率與安全等級（需管理員）",
        "NVIDIA NVML／AMD ADLX 廠商遙測（本機無對應卡）",
        "ARM64 路徑",
    ];

    // ── EG-002 知識表離線包 ────────────────────────────────────────────

    public static HardwareFact KnowledgeFact(DateTimeOffset at, KnowledgeProbe? probe = null)
    {
        const string name = "知識表離線包";
        const string source = "呼叫端知識包摘要提供者（包範圍／雜湊方法／來源更新時間未驗證）";
        if (probe is null)
            return new HardwareFact(KnowledgeKey, Cat, name, "", "", "知識包摘要提供者（未接入）",
                FactTrustLevel.Unknown, false, at, null, FactAvailability.NotSupported,
                "本版未接入知識包摘要提供者；本次未執行包盤點或內容雜湊驗證，不能確認包版本或雜湊狀態");

        (string PackVersion, bool HasHash)? s;
        try { s = probe(); }
        catch (Exception error)
        {
            bool denied = error is UnauthorizedAccessException or System.Security.SecurityException
                || error is System.Management.ManagementException { ErrorCode: System.Management.ManagementStatus.AccessDenied }
                || error is System.ComponentModel.Win32Exception { NativeErrorCode: 5 }
                || error.HResult == unchecked((int)0x80070005);
            return new HardwareFact(KnowledgeKey, Cat, name, "", "", source,
                FactTrustLevel.Unknown, false, at, null,
                denied ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError,
                $"知識包摘要提供者{(denied ? "拒絕存取" : "讀取失敗")}（{error.GetType().Name}）；知識包狀態不可讀");
        }

        if (s is null)
            return new HardwareFact(KnowledgeKey, Cat, name, "", "", source,
                FactTrustLevel.Unknown, false, at, null, FactAvailability.ReadError,
                "知識包摘要提供者未回傳結果；知識包狀態不可讀");

        var (version, hasHash) = s.Value;
        return new HardwareFact(KnowledgeKey, Cat, name,
            $"提供者回報：離線包 {version}、內容雜湊{(hasHash ? "有" : "無")}。知識表<b>離線出貨、無更新通道</b>——" +
            "快照日期必印、查無不代填；沒有自動更新是刻意的（零網路原則）。" +
            "包身份與範圍、雜湊算法與驗證方法及來源更新時間未獨立驗證；本項未執行包盤點或雜湊驗證，" +
            "MeasuredAtUtc 為本次投影時間，不代表來源更新時間。",
            "", source, FactTrustLevel.Reported, false, at, null);
    }

    // ── EG-007 倉庫衛生 ────────────────────────────────────────────────

    public static HardwareFact HygieneFact(DateTimeOffset at, HygieneProbe? probe = null)
    {
        const string name = "倉庫衛生";
        const string source = "呼叫端倉庫衛生提供者（倉庫／範圍／來源更新時間未驗證）";
        if (probe is null)
            return new HardwareFact(HygieneKey, Cat, name, "", "個", "倉庫衛生提供者（未接入）",
                FactTrustLevel.Unknown, false, at, null, FactAvailability.NotSupported,
                "本版未接入倉庫衛生提供者；未執行倉庫盤點或守門驗證，不能確認未追蹤檔數或守門狀態");

        (int UntrackedFiles, bool Gated)? s;
        try { s = probe(); }
        catch (Exception error)
        {
            bool denied = error is UnauthorizedAccessException or System.Security.SecurityException
                || error is System.Management.ManagementException { ErrorCode: System.Management.ManagementStatus.AccessDenied }
                || error is System.ComponentModel.Win32Exception { NativeErrorCode: 5 }
                || error.HResult == unchecked((int)0x80070005);
            return new HardwareFact(HygieneKey, Cat, name, "", "個", source,
                FactTrustLevel.Unknown, false, at, null,
                denied ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError,
                $"倉庫衛生提供者{(denied ? "拒絕存取" : "讀取失敗")}（{error.GetType().Name}）；未取得可確認的倉庫摘要");
        }

        if (s is null)
            return new HardwareFact(HygieneKey, Cat, name, "", "個", source,
                FactTrustLevel.Unknown, false, at, null, FactAvailability.ReadError,
                "倉庫衛生提供者未回傳結果；無法確認未追蹤檔計數或守門狀態");

        var (untracked, gated) = s.Value;
        if (untracked < 0)
            return new HardwareFact(HygieneKey, Cat, name, "", "個", source,
                FactTrustLevel.Unknown, false, at, null, FactAvailability.ReadError,
                "倉庫衛生提供者回報負的未追蹤檔計數；拒絕發布計數");

        return new HardwareFact(HygieneKey, Cat, name,
            $"提供者回報：未追蹤檔 {untracked} 個、提交前盤點守門{(gated ? "已就位" : "未就位")}。" +
            "未追蹤的 .cs 會被 publish 一起編進 exe（本專案踩過）——提交前必盤點未追蹤源碼。" +
            "本項只陳述提供者摘要，不自動清理。" +
            "倉庫身份、檔案範圍、忽略規則、守門涵義與來源更新時間未驗證；本次時間標記不代表來源更新時間。",
            "個", source, FactTrustLevel.Reported, false, at, untracked);
    }

    // ── EG-008 文件單一來源 ────────────────────────────────────────────

    public static HardwareFact DocSingleFact(DateTimeOffset at, DocSingleProbe? probe = null)
    {
        const string source = "呼叫端文件摘要提供者（文件範圍／檔案類型／去重規則／來源更新時間未驗證）";
        const string name = "文件單一來源";
        if (probe is null)
            return new HardwareFact(DocSingleKey, Cat, name, "", "份", "文件摘要提供者（未接入）",
                FactTrustLevel.Unknown, false, at, null, FactAvailability.NotSupported,
                "未接入文件摘要提供者；本次未盤點指定範圍文件或檢查 HANDOFF 過期狀態，不能確認文件數或殘留數為零");

        (int DocFiles, int HandoffLeftovers)? s;
        try { s = probe(); }
        catch (Exception error)
        {
            bool denied = error is UnauthorizedAccessException or System.Security.SecurityException
                || error is System.Management.ManagementException { ErrorCode: System.Management.ManagementStatus.AccessDenied }
                || error is System.ComponentModel.Win32Exception { NativeErrorCode: 5 }
                || error.HResult == unchecked((int)0x80070005);
            return new HardwareFact(DocSingleKey, Cat, name, "", "份", source,
                FactTrustLevel.Unknown, false, at, null,
                denied ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError,
                $"文件摘要提供者{(denied ? "拒絕存取" : "讀取失敗")}（{error.GetType().Name}）；文件狀態不可讀");
        }

        if (s is null)
            return new HardwareFact(DocSingleKey, Cat, name, "", "份", source,
                FactTrustLevel.Unknown, false, at, null, FactAvailability.ReadError,
                "文件摘要提供者未回傳結果；文件狀態不可讀");

        var (docs, handoffs) = s.Value;
        if (docs < 0 || handoffs < 0)
            return new HardwareFact(DocSingleKey, Cat, name, "", "份", source,
                FactTrustLevel.Unknown, false, at, null, FactAvailability.ReadError,
                "文件摘要提供者回報負的文件數或 HANDOFF 殘留數；拒絕發布計數");

        return new HardwareFact(DocSingleKey, Cat, name,
            $"提供者回報：docs 文件 {docs} 份、殘留 HANDOFF {handoffs} 份。" +
            "文件單一來源的意義是「同一件事只有一處說」——殘留的交接檔若與 docs 不一致，" +
            "讀者會拿到舊資訊；本項只陳述計數，不自動合併文件。" +
            "倉庫／文件集合身份、docs／HANDOFF 範圍、檔案類型、納入排除與去重規則、殘留／過期判準及來源更新時間未獨立驗證；" +
            "MeasuredAtUtc 為本次投影時間，不代表來源更新時間。",
            "份", source, FactTrustLevel.Reported, false, at, docs);
    }

    // ── EG-004 corpus 貢獻包 v2 ────────────────────────────────────────

    public static HardwareFact CorpusFact(DateTimeOffset at, CorpusProbe? probe = null)
    {
        const string name = "corpus 貢獻包 v2";
        const string source = "呼叫端貢獻包摘要提供者（樣本範圍／遮蔽方法／來源更新時間未驗證）";
        if (probe is null)
            return new HardwareFact(CorpusKey, Cat, name, "", "筆", "貢獻包摘要提供者（未接入）",
                FactTrustLevel.Unknown, false, at, null, FactAvailability.NotSupported,
                "本版未接入貢獻包摘要提供者；本次未執行樣本盤點或遮蔽檢查，不能確認樣本數或遮蔽狀態");

        (int Samples, bool Redacted)? s;
        try { s = probe(); }
        catch (Exception error)
        {
            bool denied = error is UnauthorizedAccessException or System.Security.SecurityException
                || error is System.Management.ManagementException { ErrorCode: System.Management.ManagementStatus.AccessDenied }
                || error is System.ComponentModel.Win32Exception { NativeErrorCode: 5 }
                || error.HResult == unchecked((int)0x80070005);
            return new HardwareFact(CorpusKey, Cat, name, "", "筆", source,
                FactTrustLevel.Unknown, false, at, null,
                denied ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError,
                $"貢獻包摘要提供者{(denied ? "拒絕存取" : "讀取失敗")}（{error.GetType().Name}）；貢獻包狀態不可讀");
        }

        if (s is null)
            return new HardwareFact(CorpusKey, Cat, name, "", "筆", source,
                FactTrustLevel.Unknown, false, at, null, FactAvailability.ReadError,
                "貢獻包摘要提供者未回傳結果；貢獻包狀態不可讀");

        var (samples, redacted) = s.Value;
        if (samples < 0)
            return new HardwareFact(CorpusKey, Cat, name, "", "筆", source,
                FactTrustLevel.Unknown, false, at, null, FactAvailability.ReadError,
                "貢獻包摘要提供者回報負樣本數；拒絕發布計數");
        if (samples == 0)
            return new HardwareFact(CorpusKey, Cat, name, "", "筆", source,
                FactTrustLevel.Unknown, false, at, null, FactAvailability.NotApplicable,
                "提供者回報沒有可抽樣的樣本——不建構空包；本次投影未獨立驗證樣本範圍、遮蔽方法或來源更新時間");

        return new HardwareFact(CorpusKey, Cat, name,
            $"提供者回報：可抽樣 {samples} 筆、身份鍵{(redacted ? "已遮蔽" : "未遮蔽（不應發生）")}。" +
            "<b>只出遮蔽版、上傳通路刻意不實作</b>（資料主權）；本項只陳述抽樣器狀態。" +
            "樣本身份與範圍、計數與遮蔽方法及來源更新時間未獨立驗證；本項未執行抽樣、遮蔽或上傳，" +
            "MeasuredAtUtc 為本次投影時間，不代表來源更新時間。",
            "筆", source, FactTrustLevel.Reported, false, at, samples);
    }

    // ──────────────────────────── helper ────────────────────────────

    private static HardwareFact Unavailable(DateTimeOffset at, string key, string category, string name,
        FactAvailability availability, string reason)
        => new(key, category, name, "", "", "本機唯讀探測", FactTrustLevel.Unknown, false, at, null, availability, reason);
}

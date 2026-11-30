namespace XinSpect;

/// <summary>
/// 工程治理第二批（Vol2 第 470–489 項）：EG-011 GitHub Actions CI（<c>eg.ci</c>）、EG-012 PR/issue 模板（<c>eg.prtemplate</c>）、
/// EG-014 效能回歸守門（<c>eg.perfregress</c>）、EG-017 docs 連結驗證（<c>eg.docslinks</c>）、EG-019 SECURITY.md（<c>eg.security</c>）、
/// EG-020 逐頁導覽文件（<c>eg.pagenav</c>）、EG-021 ARM64 路徑（<c>eg.arm64</c>）、EG-022 Win10/11 分支守門（<c>eg.winbranch</c>）、
/// EG-023 結構化 fuzz（<c>eg.fuzz</c>）、EG-024 真實樣本語料（<c>eg.realcorpus</c>）、EG-025 覆蓋率自動化（<c>eg.coverage</c>）、
/// EG-027 鍵 API 文件產生（<c>eg.keydocs</c>）、EG-028 新舊快照互讀矩陣（<c>eg.snapshot.matrix</c>）、EG-030 SelfTelemetry 可視化（<c>eg.selftel</c>）。
/// </summary>
/// <remarks>
/// <para>
/// <b>這一整批是「關於工程品質基礎設施」的事實</b>：CI、模板、回歸守門、連結驗證、fuzz、覆蓋率等。
/// 都是<b>守門狀態陳述</b>，不是產品功能——只陳述「有沒有、覆蓋多少」，不自動執行。
/// </para>
/// <para>
/// <b>紅線：</b>① 守門類只陳述狀態不執行；② ARM64／Win 分支未施測一律標明；③ fuzz／語料<b>敏感資料必遮蔽</b>；
/// ④ 覆蓋率低不代表品質差要如實；⑤ 無提供者為 NotSupported、無樣本為 Unknown，權限與讀取失敗分開；不從來源工作樹或行程架構推定工程驗收。
/// </para>
/// </remarks>
public static class EngineeringGovernance2FactsService
{
    private const string Cat = "工程治理";

    public const string CiKey = "eg.ci";
    public const string PrTemplateKey = "eg.prtemplate";
    public const string PerfRegressKey = "eg.perfregress";
    public const string DocsLinksKey = "eg.docslinks";
    public const string SecurityKey = "eg.security";
    public const string PageNavKey = "eg.pagenav";
    public const string Arm64Key = "eg.arm64";
    public const string WinBranchKey = "eg.winbranch";
    public const string FuzzKey = "eg.fuzz";
    public const string RealCorpusKey = "eg.realcorpus";
    public const string CoverageKey = "eg.coverage";
    public const string KeyDocsKey = "eg.keydocs";
    public const string SnapshotMatrixKey = "eg.snapshot.matrix";
    public const string SelfTelKey = "eg.selftel";

    // 既有 tuple 接縫不帶來源更新時間；at 只代表本程式投影時刻。
    // ──────────────────────────── 探針接縫 ────────────────────────────

    public delegate (bool WorkflowsExist, bool HardwareTestsExcluded)? CiProbe();
    public delegate (bool PrTemplate, bool IssueTemplate)? PrTemplateProbe();
    public delegate (double StartupMs, bool WithinTolerance)? PerfRegressProbe();
    public delegate (int Links, int Broken)? DocsLinksProbe();
    public delegate (bool SecurityMd, bool DisclosureProcess)? SecurityProbe();
    public delegate (int Pages, int WithScreenshots)? PageNavProbe();
    public delegate (bool Arm64Path, bool Tested)? Arm64Probe();
    public delegate (int VersionApis, bool DowngradeTested)? WinBranchProbe();
    public delegate (int Harnesses, int Formats)? FuzzProbe();
    public delegate (int Decoders, int WithFixture, bool Redacted)? RealCorpusProbe();
    public delegate (double LineCoverage, bool BaselineSet)? CoverageProbe();
    public delegate (int Keys, bool Generated)? KeyDocsProbe();
    public delegate (int Versions, int Combinations)? SnapshotMatrixProbe();
    public delegate (bool Enabled, bool LocalOnly)? SelfTelProbe();

    public static IReadOnlyList<HardwareFact> Collect(DateTimeOffset at,
        CiProbe? ci = null, PrTemplateProbe? prTemplate = null, PerfRegressProbe? perfRegress = null,
        DocsLinksProbe? docsLinks = null, SecurityProbe? security = null, PageNavProbe? pageNav = null,
        Arm64Probe? arm64 = null, WinBranchProbe? winBranch = null, FuzzProbe? fuzz = null,
        RealCorpusProbe? realCorpus = null, CoverageProbe? coverage = null, KeyDocsProbe? keyDocs = null,
        SnapshotMatrixProbe? snapshotMatrix = null, SelfTelProbe? selfTel = null)
        =>
        [
            CiFact(at, ci), PrTemplateFact(at, prTemplate), PerfRegressFact(at, perfRegress),
            DocsLinksFact(at, docsLinks), SecurityFact(at, security), PageNavFact(at, pageNav),
            Arm64Fact(at, arm64), WinBranchFact(at, winBranch), FuzzFact(at, fuzz),
            RealCorpusFact(at, realCorpus), CoverageFact(at, coverage), KeyDocsFact(at, keyDocs),
            SnapshotMatrixFact(at, snapshotMatrix), SelfTelFact(at, selfTel),
        ];

    // ── EG-011 CI ─────────────────────────────────────────────────────

    public static HardwareFact CiFact(DateTimeOffset at, CiProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, CiKey, Cat, "GitHub Actions CI", FactAvailability.NotSupported,
                "本版未接入CI 配置提供者；未讀取工程驗收資料，不推定存在性、零值或通過");

        (bool WorkflowsExist, bool HardwareTestsExcluded)? s;
        try { s = probe(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException) { return Unavailable(at, CiKey, Cat, "GitHub Actions CI", FactAvailability.InsufficientPrivilege, "提供者拒絕存取；未取得工程驗收資料"); }
        catch { return Unavailable(at, CiKey, Cat, "GitHub Actions CI", FactAvailability.ReadError, "提供者執行失敗；不發布零值或部分結果"); }

        if (s is null)
            return Unavailable(at, CiKey, Cat, "GitHub Actions CI", FactAvailability.Unknown, "提供者未回傳樣本；CI 配置尚未確認");

        var (exists, excluded) = s.Value;
        return new HardwareFact(CiKey, Cat, "GitHub Actions CI",
            exists
                ? $"CI 工作流{(excluded ? "已" : "未")}排除硬體測試。" +
                  "<b>runner 差異聲明</b>：CI runner 的環境／硬體可能與本機不同，需硬體的測試（MSR／GPU／感測器）" +
                  "仍需逐路徑驗證——CI 綠不代表本機硬體路徑也綠。此狀態不含最近執行結果。"
                : "提供者回報尚未設定 CI 工作流；此狀態不代表本機全套測試結果。",
            "", "CI 配置（唯讀）", FactTrustLevel.Reported, false, at, exists ? 1 : 0);
    }

    // ── EG-012 PR/issue 模板 ──────────────────────────────────────────

    public static HardwareFact PrTemplateFact(DateTimeOffset at, PrTemplateProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, PrTemplateKey, Cat, "PR/issue 模板", FactAvailability.NotSupported,
                "本版未接入模板狀態提供者；未讀取工程驗收資料，不推定存在性、零值或通過");

        (bool PrTemplate, bool IssueTemplate)? s;
        try { s = probe(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException) { return Unavailable(at, PrTemplateKey, Cat, "PR/issue 模板", FactAvailability.InsufficientPrivilege, "提供者拒絕存取；未取得工程驗收資料"); }
        catch { return Unavailable(at, PrTemplateKey, Cat, "PR/issue 模板", FactAvailability.ReadError, "提供者執行失敗；不發布零值或部分結果"); }

        if (s is null)
            return Unavailable(at, PrTemplateKey, Cat, "PR/issue 模板", FactAvailability.Unknown, "提供者未回傳樣本；模板狀態尚未確認");

        var (pr, issue) = s.Value;
        return new HardwareFact(PrTemplateKey, Cat, "PR/issue 模板",
            $"PR 模板={(pr ? "有" : "無")}、issue 模板={(issue ? "有" : "無")}。" +
            "模板是<b>貢獻指南</b>的落地：引導提交者提供重現步驟與環境，減少來回。" +
            "本項只陳述存在性。",
            "", "貢獻模板（唯讀）", FactTrustLevel.Reported, false, at, (pr && issue) ? 1 : 0);
    }

    // ── EG-014 效能回歸守門 ───────────────────────────────────────────

    public static HardwareFact PerfRegressFact(DateTimeOffset at, PerfRegressProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, PerfRegressKey, Cat, "效能回歸守門", FactAvailability.NotSupported,
                "本版未接入效能基線提供者；未讀取工程驗收資料，不推定存在性、零值或通過");

        (double StartupMs, bool WithinTolerance)? s;
        try { s = probe(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException) { return Unavailable(at, PerfRegressKey, Cat, "效能回歸守門", FactAvailability.InsufficientPrivilege, "提供者拒絕存取；未取得工程驗收資料"); }
        catch { return Unavailable(at, PerfRegressKey, Cat, "效能回歸守門", FactAvailability.ReadError, "提供者執行失敗；不發布零值或部分結果"); }

        if (s is null)
            return Unavailable(at, PerfRegressKey, Cat, "效能回歸守門", FactAvailability.Unknown, "提供者未回傳樣本；效能基線尚未確認");

        var (ms, within) = s.Value;
        if (!double.IsFinite(ms) || ms <= 0)
            return Unavailable(at, PerfRegressKey, Cat, "效能回歸守門", FactAvailability.ReadError, "啟動時間必須是正的有限毫秒值");
        return new HardwareFact(PerfRegressKey, Cat, "效能回歸守門",
            $"啟動 {ms:0.#} ms、在容差內={(within ? "是" : "否")}。" +
            "<b>環境抖動容差聲明</b>：效能受電源計畫、背景負載、熱狀態影響——" +
            "容差是為了區分「真的回歸」與「環境噪音」，不是放寬標準。",
            "ms", "效能基線（唯讀）", FactTrustLevel.Measured, false, at, ms);
    }

    // ── EG-017 docs 連結驗證 ──────────────────────────────────────────

    public static HardwareFact DocsLinksFact(DateTimeOffset at, DocsLinksProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, DocsLinksKey, Cat, "docs 連結驗證", FactAvailability.NotSupported,
                "本版未接入連結驗證提供者；未讀取工程驗收資料，不推定存在性、零值或通過");

        (int Links, int Broken)? s;
        try { s = probe(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException) { return Unavailable(at, DocsLinksKey, Cat, "docs 連結驗證", FactAvailability.InsufficientPrivilege, "提供者拒絕存取；未取得工程驗收資料"); }
        catch { return Unavailable(at, DocsLinksKey, Cat, "docs 連結驗證", FactAvailability.ReadError, "提供者執行失敗；不發布零值或部分結果"); }

        if (s is null)
            return Unavailable(at, DocsLinksKey, Cat, "docs 連結驗證", FactAvailability.Unknown, "提供者未回傳樣本；連結驗證尚未確認");

        var (links, broken) = s.Value;
        if (links < 0 || broken < 0 || broken > links)
            return Unavailable(at, DocsLinksKey, Cat, "docs 連結驗證", FactAvailability.ReadError, "連結計數無效：須為非負且斷裂數不得超過檢查數");
        if (links == 0)
            return Unavailable(at, DocsLinksKey, Cat, "docs 連結驗證", FactAvailability.Unknown, "沒有已檢查的連結樣本；不能宣稱零斷鏈驗證通過");
        return new HardwareFact(DocsLinksKey, Cat, "docs 連結驗證",
            $"檢查 {links} 條連結、斷裂 {broken} 條。" +
            "連結驗證<b>擴全目錄</b>：文件互相引用的相對連結若斷裂，讀者會走到 404——" +
            "這是文件品質的地基，不是功能。0 斷裂是值（全部有效）。",
            "條", "連結掃描（唯讀）", FactTrustLevel.Reported, false, at, broken);
    }

    // ── EG-019 SECURITY.md ────────────────────────────────────────────

    public static HardwareFact SecurityFact(DateTimeOffset at, SecurityProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, SecurityKey, Cat, "SECURITY.md", FactAvailability.NotSupported,
                "本版未接入披露流程狀態提供者；未讀取工程驗收資料，不推定存在性、零值或通過");

        (bool SecurityMd, bool DisclosureProcess)? s;
        try { s = probe(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException) { return Unavailable(at, SecurityKey, Cat, "SECURITY.md", FactAvailability.InsufficientPrivilege, "提供者拒絕存取；未取得工程驗收資料"); }
        catch { return Unavailable(at, SecurityKey, Cat, "SECURITY.md", FactAvailability.ReadError, "提供者執行失敗；不發布零值或部分結果"); }

        if (s is null)
            return Unavailable(at, SecurityKey, Cat, "SECURITY.md", FactAvailability.Unknown, "提供者未回傳樣本；披露流程狀態尚未確認");

        var (md, process) = s.Value;
        return new HardwareFact(SecurityKey, Cat, "SECURITY.md",
            $"SECURITY.md={(md ? "有" : "無")}、披露流程={(process ? "有" : "無")}。" +
            "揭露流程讓安全問題有<B>私下</B>通報的管道，而不是直接開公開 issue；" +
            "對一個讀取硬體的工具尤其重要。",
            "", "披露流程（唯讀）", FactTrustLevel.Reported, false, at, (md && process) ? 1 : 0);
    }

    // ── EG-020 逐頁導覽文件 ───────────────────────────────────────────

    public static HardwareFact PageNavFact(DateTimeOffset at, PageNavProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, PageNavKey, Cat, "逐頁導覽文件", FactAvailability.NotSupported,
                "本版未接入導覽文件狀態提供者；未讀取工程驗收資料，不推定存在性、零值或通過");

        (int Pages, int WithScreenshots)? s;
        try { s = probe(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException) { return Unavailable(at, PageNavKey, Cat, "逐頁導覽文件", FactAvailability.InsufficientPrivilege, "提供者拒絕存取；未取得工程驗收資料"); }
        catch { return Unavailable(at, PageNavKey, Cat, "逐頁導覽文件", FactAvailability.ReadError, "提供者執行失敗；不發布零值或部分結果"); }

        if (s is null)
            return Unavailable(at, PageNavKey, Cat, "逐頁導覽文件", FactAvailability.Unknown, "提供者未回傳樣本；導覽文件狀態尚未確認");

        var (pages, shots) = s.Value;
        if (pages < 0 || shots < 0 || shots > pages)
            return Unavailable(at, PageNavKey, Cat, "逐頁導覽文件", FactAvailability.ReadError, "頁面計數無效：須為非負且有截圖頁數不得超過頁面數");
        return new HardwareFact(PageNavKey, Cat, "逐頁導覽文件",
            $"頁面 {pages} 個、有截圖 {shots} 個。" +
            "逐頁導覽＝每個功能頁都有一段說明與截圖（可理解性）——" +
            "<b>截圖需與當前版同步</b>，否則導覽本身變成誤導。",
            "頁", "逐頁文件（唯讀）", FactTrustLevel.Reported, false, at, pages);
    }

    // ── EG-021 ARM64 路徑 ─────────────────────────────────────────────

    public static HardwareFact Arm64Fact(DateTimeOffset at, Arm64Probe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, Arm64Key, Cat, "ARM64 路徑", FactAvailability.NotSupported,
                "本版未接入ARM64 狀態提供者；未讀取工程驗收資料，不推定存在性、零值或通過");

        (bool Arm64Path, bool Tested)? s;
        try { s = probe(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException) { return Unavailable(at, Arm64Key, Cat, "ARM64 路徑", FactAvailability.InsufficientPrivilege, "提供者拒絕存取；未取得工程驗收資料"); }
        catch { return Unavailable(at, Arm64Key, Cat, "ARM64 路徑", FactAvailability.ReadError, "提供者執行失敗；不發布零值或部分結果"); }

        if (s is null)
            return Unavailable(at, Arm64Key, Cat, "ARM64 路徑", FactAvailability.Unknown, "提供者未回傳樣本；ARM64 狀態尚未確認");

        var (path, tested) = s.Value;
        if (!path && tested)
            return Unavailable(at, Arm64Key, Cat, "ARM64 路徑", FactAvailability.ReadError, "ARM64 測試宣告與路徑不存在互相矛盾");
        return new HardwareFact(Arm64Key, Cat, "ARM64 路徑",
            path
                ? $"ARM64 路徑存在、{(tested ? "已施測" : "**未施測**")}。" +
                  "<b>施測範圍聲明</b>：有代碼不等於在 ARM64 上驗證過。"
                : "提供者回報 ARM64 路徑不存在；本項陳述提供者的範圍——不是缺陷，是範圍。",
            "", "平台路徑（唯讀宣告）", FactTrustLevel.Reported, false, at, path ? 1 : 0);
    }

    // ── EG-022 Win10/11 分支守門 ──────────────────────────────────────

    public static HardwareFact WinBranchFact(DateTimeOffset at, WinBranchProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, WinBranchKey, Cat, "Win10/11 分支守門", FactAvailability.NotSupported,
                "本版未接入版本分支狀態提供者；未讀取工程驗收資料，不推定存在性、零值或通過");

        (int VersionApis, bool DowngradeTested)? s;
        try { s = probe(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException) { return Unavailable(at, WinBranchKey, Cat, "Win10/11 分支守門", FactAvailability.InsufficientPrivilege, "提供者拒絕存取；未取得工程驗收資料"); }
        catch { return Unavailable(at, WinBranchKey, Cat, "Win10/11 分支守門", FactAvailability.ReadError, "提供者執行失敗；不發布零值或部分結果"); }

        if (s is null)
            return Unavailable(at, WinBranchKey, Cat, "Win10/11 分支守門", FactAvailability.Unknown, "提供者未回傳樣本；版本分支狀態尚未確認");

        var (apis, tested) = s.Value;
        if (apis < 0)
            return Unavailable(at, WinBranchKey, Cat, "Win10/11 分支守門", FactAvailability.ReadError, "版本相依 API 計數不可為負");
        return new HardwareFact(WinBranchKey, Cat, "Win10/11 分支守門",
            $"版本相依 API {apis} 個、降級測試={(tested ? "已做" : "未做")}。" +
            "<b>降級測試</b>：呼叫只在 Win11 有的 API 在 Win10 會失敗——" +
            "守門確保用到新版 API 時有降級路徑，不是直接崩。",
            "個", "版本分支（唯讀）", FactTrustLevel.Reported, false, at, apis);
    }

    // ── EG-023 結構化 fuzz ────────────────────────────────────────────

    public static HardwareFact FuzzFact(DateTimeOffset at, FuzzProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, FuzzKey, Cat, "結構化 fuzz", FactAvailability.NotSupported,
                "本版未接入Fuzz 狀態提供者；未讀取工程驗收資料，不推定存在性、零值或通過");

        (int Harnesses, int Formats)? s;
        try { s = probe(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException) { return Unavailable(at, FuzzKey, Cat, "結構化 fuzz", FactAvailability.InsufficientPrivilege, "提供者拒絕存取；未取得工程驗收資料"); }
        catch { return Unavailable(at, FuzzKey, Cat, "結構化 fuzz", FactAvailability.ReadError, "提供者執行失敗；不發布零值或部分結果"); }

        if (s is null)
            return Unavailable(at, FuzzKey, Cat, "結構化 fuzz", FactAvailability.Unknown, "提供者未回傳樣本；Fuzz 狀態尚未確認");

        var (harnesses, formats) = s.Value;
        if (harnesses < 0 || formats < 0 || (harnesses == 0) != (formats == 0))
            return Unavailable(at, FuzzKey, Cat, "結構化 fuzz", FactAvailability.ReadError, "Fuzz 計數無效：須為非負且 harness 與格式須同時有資料");
        if (harnesses == 0)
            return Unavailable(at, FuzzKey, Cat, "結構化 fuzz", FactAvailability.NotApplicable, "提供者已確認尚未建立 fuzz harness；沒有可統計的格式涵蓋範圍");
        return new HardwareFact(FuzzKey, Cat, "結構化 fuzz",
            $"harness {harnesses} 個、涵蓋格式 {formats} 種。" +
            "<b>結構化 fuzz</b>：以合法結構為基礎做變異，比純隨機更能命中解碼器的解析邊界" +
            "（越界、整數溢位、長度錯位）。",
            "個", "Fuzz harness（唯讀）", FactTrustLevel.Reported, false, at, harnesses);
    }

    // ── EG-024 真實樣本語料 ───────────────────────────────────────────

    public static HardwareFact RealCorpusFact(DateTimeOffset at, RealCorpusProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, RealCorpusKey, Cat, "真實樣本語料", FactAvailability.NotSupported,
                "本版未接入語料狀態提供者；未讀取工程驗收資料，不推定存在性、零值或通過");

        (int Decoders, int WithFixture, bool Redacted)? s;
        try { s = probe(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException) { return Unavailable(at, RealCorpusKey, Cat, "真實樣本語料", FactAvailability.InsufficientPrivilege, "提供者拒絕存取；未取得工程驗收資料"); }
        catch { return Unavailable(at, RealCorpusKey, Cat, "真實樣本語料", FactAvailability.ReadError, "提供者執行失敗；不發布零值或部分結果"); }

        if (s is null)
            return Unavailable(at, RealCorpusKey, Cat, "真實樣本語料", FactAvailability.Unknown, "提供者未回傳樣本；語料狀態尚未確認");

        var (decoders, withFixture, redacted) = s.Value;
        if (decoders < 0 || withFixture < 0 || withFixture > decoders)
            return Unavailable(at, RealCorpusKey, Cat, "真實樣本語料", FactAvailability.ReadError, "語料計數無效：須為非負且 fixture 解碼器數不得超過總數");
        return new HardwareFact(RealCorpusKey, Cat, "真實樣本語料",
            $"解碼器 {decoders} 個、有真 fixture {withFixture} 個、敏感資料{(redacted ? "已" : "未")}遮蔽。" +
            "<b>敏感資料必遮蔽</b>：真實 fixture 可能含序號、使用者名稱——入庫前必須遮蔽，" +
            "合成資料只用來造邊界，正確位移一律靠真位元組驗證。",
            "個", "語料 fixture（唯讀）", FactTrustLevel.Reported, false, at, withFixture);
    }

    // ── EG-025 覆蓋率自動化 ───────────────────────────────────────────

    public static HardwareFact CoverageFact(DateTimeOffset at, CoverageProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, CoverageKey, Cat, "覆蓋率自動化", FactAvailability.NotSupported,
                "本版未接入覆蓋率提供者；未讀取工程驗收資料，不推定存在性、零值或通過");

        (double LineCoverage, bool BaselineSet)? s;
        try { s = probe(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException) { return Unavailable(at, CoverageKey, Cat, "覆蓋率自動化", FactAvailability.InsufficientPrivilege, "提供者拒絕存取；未取得工程驗收資料"); }
        catch { return Unavailable(at, CoverageKey, Cat, "覆蓋率自動化", FactAvailability.ReadError, "提供者執行失敗；不發布零值或部分結果"); }

        if (s is null)
            return Unavailable(at, CoverageKey, Cat, "覆蓋率自動化", FactAvailability.Unknown, "提供者未回傳樣本；覆蓋率尚未確認");

        var (cov, baseline) = s.Value;
        if (!double.IsFinite(cov) || cov < 0 || cov > 100)
            return Unavailable(at, CoverageKey, Cat, "覆蓋率自動化", FactAvailability.ReadError, "行覆蓋率必須為 0 至 100 的有限百分比");
        return new HardwareFact(CoverageKey, Cat, "覆蓋率自動化",
            $"行覆蓋率 {cov:0.#}%、基線{(baseline ? "已設" : "未設")}。" +
            "<b>覆蓋率低不代表品質差要如實</b>：高覆蓋率也不保證正確，低覆蓋率只是提示" +
            "哪些路徑沒被測到——本項陳述數字，不下品質判決。",
            "%", "覆蓋率（唯讀）", FactTrustLevel.Measured, false, at, cov);
    }

    // ── EG-027 鍵 API 文件產生 ────────────────────────────────────────

    public static HardwareFact KeyDocsFact(DateTimeOffset at, KeyDocsProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, KeyDocsKey, Cat, "鍵 API 文件產生", FactAvailability.NotSupported,
                "本版未接入鍵文件狀態提供者；未讀取工程驗收資料，不推定存在性、零值或通過");

        (int Keys, bool Generated)? s;
        try { s = probe(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException) { return Unavailable(at, KeyDocsKey, Cat, "鍵 API 文件產生", FactAvailability.InsufficientPrivilege, "提供者拒絕存取；未取得工程驗收資料"); }
        catch { return Unavailable(at, KeyDocsKey, Cat, "鍵 API 文件產生", FactAvailability.ReadError, "提供者執行失敗；不發布零值或部分結果"); }

        if (s is null)
            return Unavailable(at, KeyDocsKey, Cat, "鍵 API 文件產生", FactAvailability.Unknown, "提供者未回傳樣本；鍵文件狀態尚未確認");

        var (keys, gen) = s.Value;
        if (keys < 0)
            return Unavailable(at, KeyDocsKey, Cat, "鍵 API 文件產生", FactAvailability.ReadError, "文件鍵計數不可為負");
        return new HardwareFact(KeyDocsKey, Cat, "鍵 API 文件產生",
            $"文件涵蓋 {keys} 把鍵、由程式產生={(gen ? "是" : "否")}。" +
            (gen ? "<b>由事實鍵目錄產生</b>可減少漂移；提供者僅回報程式產生，仍需核對產物與目錄是否同源。"
                : "提供者回報文件未由程式產生；未驗證文件涵蓋範圍與目前目錄是否一致。"),
            "把", "鍵文件產生器（唯讀）", FactTrustLevel.Reported, false, at, keys);
    }

    // ── EG-028 新舊快照互讀矩陣 ───────────────────────────────────────

    public static HardwareFact SnapshotMatrixFact(DateTimeOffset at, SnapshotMatrixProbe? probe = null)
    {
        if (probe is null)
            return Unavailable(at, SnapshotMatrixKey, Cat, "新舊快照互讀矩陣", FactAvailability.NotSupported,
                "本版未接入快照矩陣狀態提供者；未讀取工程驗收資料，不推定存在性、零值或通過");

        (int Versions, int Combinations)? s;
        try { s = probe(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException) { return Unavailable(at, SnapshotMatrixKey, Cat, "新舊快照互讀矩陣", FactAvailability.InsufficientPrivilege, "提供者拒絕存取；未取得工程驗收資料"); }
        catch { return Unavailable(at, SnapshotMatrixKey, Cat, "新舊快照互讀矩陣", FactAvailability.ReadError, "提供者執行失敗；不發布零值或部分結果"); }

        if (s is null)
            return Unavailable(at, SnapshotMatrixKey, Cat, "新舊快照互讀矩陣", FactAvailability.Unknown, "提供者未回傳樣本；快照矩陣狀態尚未確認");

        var (versions, combos) = s.Value;
        if (versions < 0 || combos < 0 || (versions < 2 && combos != 0))
            return Unavailable(at, SnapshotMatrixKey, Cat, "新舊快照互讀矩陣", FactAvailability.ReadError, "矩陣計數無效：須為非負且至少兩版才有跨版本組合");
        if (versions < 2)
            return Unavailable(at, SnapshotMatrixKey, Cat, "新舊快照互讀矩陣", FactAvailability.NotApplicable, "提供者已確認少於兩個快照版本；單版不假裝有矩陣");
        if (combos == 0)
            return Unavailable(at, SnapshotMatrixKey, Cat, "新舊快照互讀矩陣", FactAvailability.Unknown, "已有多個版本但未提供互讀組合樣本");
        return new HardwareFact(SnapshotMatrixKey, Cat, "新舊快照互讀矩陣",
            $"版本 {versions} 個、組合 {combos} 組。" +
            "<b>相容性矩陣</b>：新版讀舊快照要能讀，舊版讀新快照可能拒收（v1 加了 Unknown 態就有此代價）——" +
            "矩陣把「哪些組合可互讀」寫清楚。",
            "組", "快照相容矩陣（唯讀）", FactTrustLevel.Reported, false, at, combos);
    }

    // ── EG-030 SelfTelemetry 可視化 ───────────────────────────────────

    public static HardwareFact SelfTelFact(DateTimeOffset at, SelfTelProbe? probe = null)
    {
        (bool Enabled, bool LocalOnly)? s;
        try { s = (probe ?? (() => ReadSelfTel()))(); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException) { return Unavailable(at, SelfTelKey, Cat, "SelfTelemetry 可視化", FactAvailability.InsufficientPrivilege, "提供者拒絕存取遙測狀態"); }
        catch { return Unavailable(at, SelfTelKey, Cat, "SelfTelemetry 可視化", FactAvailability.ReadError, "遙測狀態讀取失敗；不推定為關閉"); }

        if (s is null)
            return Unavailable(at, SelfTelKey, Cat, "SelfTelemetry 可視化", FactAvailability.Unknown, "提供者未回傳遙測狀態樣本");

        var (enabled, localOnly) = s.Value;
        return new HardwareFact(SelfTelKey, Cat, "SelfTelemetry 可視化",
            $"遙測{(enabled ? "已啟用" : "未啟用（預設關閉）")}、只記本機={(localOnly ? "是" : "否")}。" +
            (localOnly ? "<b>自己看自己</b>：本機遙測只記數字與時間、不上傳。" : "提供者回報非僅限本機；不能宣稱不上傳。") +
            "本項只陳述開關與儲存範圍，未驗證圖表、樣本數或掃描結果。",
            "", "SelfTelemetry（唯讀）", FactTrustLevel.Reported, false, at, enabled ? 1 : 0);
    }

    // SelfTelemetry 只提供行程內開關與本機數字／時間儲存；讀取失敗由公開邊界保留。
    private static (bool, bool) ReadSelfTel() => (SelfTelemetry.Session.Enabled, true);

    // ──────────────────────────── helper ────────────────────────────

    private static HardwareFact Unavailable(DateTimeOffset at, string key, string category, string name,
        FactAvailability availability, string reason)
        => new(key, category, name, availability == FactAvailability.Unknown ? HardwareSnapshotService.UnknownStatusValue : "", "", "工程治理提供者", FactTrustLevel.Unknown, false, at, null, availability, reason);
}

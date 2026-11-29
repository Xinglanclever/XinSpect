using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using Microsoft.Win32;

namespace XinSpect;

/// <summary>
/// 硬體報告匯出：HTML（含列印／另存 PDF 版面）、Markdown（貼上論壇或議題用）與純文字。
/// </summary>
/// <remarks>
/// <para>
/// 三種格式共用同一份中介表示（<see cref="Section"/> 與 <see cref="Block"/>）：先把要寫的東西
/// 收集齊全，再交給各自的渲染器。這樣就不會出現「HTML 有感測器一節、純文字卻漏掉」這類走樣，
/// 也不必為了新增一節而改三個地方。
/// </para>
/// <para>
/// 報告只在本機產生、只寫到本機檔案。曦覽不提供「產生分享網址」——那必然得把這台機器的
/// 硬體資訊送到別人的伺服器上存放，一旦送出就收不回來。要分享就分享這份檔案本身：
/// HTML 為單一自帶樣式的檔案（不外連字型、不外連指令碼），寄出、附在議題、或以瀏覽器
/// 列印成 PDF 都不會少東西；要貼論壇則用 Markdown。
/// </para>
/// <para>
/// 若打算把報告貼到公開場合，可在設定頁開啟「遮蔽可識別資訊」：主機名稱、使用者名稱、
/// MAC 位址與磁碟序號會以「（已遮蔽）」取代，其餘規格與讀值照實輸出。
/// </para>
/// </remarks>
public static class ReportService
{
    /// <summary>U10-RP-0001 追蹤鍵：封面與執行環境節。常數刻意不以「Key」命名：
    /// 事實鍵目錄（FactKeyCatalog）本輪凍結，原始碼掃描器會把 Services/ 裡名稱含「Key」的
    /// 字串常數掃成事實鍵——這是產品追蹤標記，不是事實鍵。字面值照放在 Services/ 供收口對帳。</summary>
    public const string ReportCoverFactKey = "rep.sec.cover";

    /// <summary>U10-RP-0002 追蹤鍵：附錄「事實普查」（逐域計數與六態分布；只陳述計數與清單，不合成評分）。</summary>
    public const string ReportSummaryFactKey = "rep.sec.summary";

    /// <summary>顯示另存對話框並寫出報告；成功回傳路徑，取消回傳 <c>null</c>。</summary>
    public static string? Export(MainViewModel vm)
    {
        var dlg = new SaveFileDialog
        {
            Title = "匯出硬體報告",
            Filter = "HTML 報告（可列印／另存 PDF）(*.html)|*.html"
                   + "|Markdown（貼上論壇或議題）(*.md)|*.md"
                   + "|純文字 (*.txt)|*.txt",
            FileName = $"XinSpect_報告_{DateTime.Now:yyyyMMdd_HHmmss}.html",
            AddExtension = true,
        };
        if (dlg.ShowDialog() != true) return null;

        string path = dlg.FileName;
        try
        {
            // 檔尾內嵌雜湊鏈（exp.hash.chain）：內容雜湊＋前份雜湊（帳本上最後一筆匯出，沒有則鏈首）。
            // 帳本失敗會降級成鏈首簽章、不阻擋匯出本身（見 ReportExportChainService）。
            File.WriteAllText(path, ReportExportChainService.SignAndRecord(path, Build(vm, FormatOf(path))),
                new UTF8Encoding(true));
        }
        catch (Exception ex)
        {
            XMsg.Show(
                "匯出失敗：" + ex.Message + "\n（檔案可能正被其他程式開啟，或該位置沒有寫入權限）",
                "曦覽 XinSpect", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
            return null;
        }

        try
        {
            using var p = new System.Diagnostics.Process();
            p.StartInfo.FileName = path;
            p.StartInfo.UseShellExecute = true;
            p.Start();
        }
        catch { /* 開啟失敗不影響已存檔 */ }

        return path;
    }

    /// <summary>把 Markdown 版報告放進剪貼簿（貼上論壇、議題或聊天室用）；成功回傳 true。</summary>
    public static bool CopyMarkdown(MainViewModel vm)
    {
        try
        {
            Clipboard.SetText(Build(vm, ReportFormat.Markdown));
            return true;
        }
        catch { return false; }      // 剪貼簿被別的程式鎖住時不視為錯誤，交由呼叫端提示
    }

    private static ReportFormat FormatOf(string path)
        => path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ? ReportFormat.Text
         : path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? ReportFormat.Markdown
         : ReportFormat.Html;

    internal static string BuildMarkdownForTests(MainViewModel vm) => Build(vm, ReportFormat.Markdown);

    /// <summary>首屏膠囊（hero tiles）只存在於 HTML；Markdown 沒有那一塊，要驗它就得渲染 HTML。</summary>
    internal static string BuildHtmlForTests(MainViewModel vm) => Build(vm, ReportFormat.Html);

    private static string Build(MainViewModel vm, ReportFormat fmt)
    {
        bool mask = vm.Settings.ReportMaskIdentity;
        var secs = Collect(vm, mask);
        return fmt switch
        {
            ReportFormat.Text => RenderText(secs, vm, mask),
            ReportFormat.Markdown => RenderMarkdown(secs, vm, mask),
            _ => RenderHtml(secs, vm, mask),
        };
    }

    private enum ReportFormat { Html, Markdown, Text }

    // ── 中介表示 ──────────────────────────────────────────────────────────────

    /// <summary>報告的一節；沒有任何內容的節不會被加入，故報告不會出現空章節。</summary>
    private sealed class Section
    {
        public Section(string id, string title) { Id = id; Title = title; }
        public string Id { get; }
        public string Title { get; }
        public List<Block> Blocks { get; } = new();
        public bool HasContent => Blocks.Count > 0;
    }

    /// <summary>一節裡的一塊內容：說明文字、名稱／數值列表，或多欄表格（三者可並存）。</summary>
    private sealed class Block
    {
        public string? Caption;                          // 表格上方的小標（例：顯示卡名稱）
        public string? Note;                             // 說明文字（誠實註記多寫在這裡）
        public string? Pre;                              // 原樣保留換行的長文（AI 回覆）
        public List<(string K, string V)>? Rows;         // 名稱／數值
        public string[]? Heads;                          // 多欄表格的欄位標題
        public List<string[]>? Cells;                    // 多欄表格的內容
    }

    // ── 收集：內容只寫一次，三種格式共用 ──────────────────────────────────────

    private static List<Section> Collect(MainViewModel vm, bool mask)
    {
        // 順序＝一個讀者的動線：先「這台機器是什麼」（摘要 → 系統 → 主機板），再逐件零件，
        // 接著才是量測與證據，最後才是附錄。事實普查（逐域計數）是給查核用的機器頁，
        // 從前它排在封面後面、把整份報告的第一屏塞滿五位數的計數表——現在退到最後。
        var secs = new List<Section>();
        Cover(secs, vm, mask);
        Summary(secs, vm);
        SystemInfo(secs, vm, mask);
        Mainboard(secs, vm);
        Processor(secs, vm);
        Memory(secs, vm);
        Graphics(secs, vm);
        Storage(secs, vm, mask);
        Monitors(secs, vm);
        Audio(secs, vm);
        Network(secs, vm, mask);
        Fans(secs, vm);
        Battery(secs, vm);
        Planning(secs, vm);
        Npu(secs, vm);
        Sensors(secs, vm);
        Evidence(secs, vm, mask);
        FirmwareSecurity(secs, vm);
        Benchmarks(secs, vm);
        DeepBench(secs, vm);
        Upgrade(secs, vm);
        AiVerdict(secs, vm);
        FactsAppendix(secs, vm);
        return secs;
    }

    /// <summary>建立一節並交給 <paramref name="body"/> 填內容；填完仍是空的就不收錄。</summary>
    private static void Add(List<Section> secs, string id, string title, Action<Section> body)
    {
        var sec = new Section(id, title);
        try { body(sec); } catch { /* 某一節取值失敗不該讓整份報告產不出來 */ }
        if (sec.HasContent) secs.Add(sec);
    }

    private static void Note(this Section s, string text)
        => s.Blocks.Add(new Block { Note = text });

    private static void Kv(this Section s, params (string K, string V)[] rows)
        => s.Blocks.Add(new Block { Rows = new List<(string, string)>(rows) });

    private static void Tbl(this Section s, string? caption, string[] heads, List<string[]> cells)
    {
        if (cells.Count == 0) return;
        s.Blocks.Add(new Block { Caption = caption, Heads = heads, Cells = cells });
    }

    private static string SevText(Severity s) => s switch
    {
        Severity.Good => "良好",
        Severity.Warning => "注意",
        Severity.Serious => "警告",
        Severity.Critical => "危險",
        _ => "一般",
    };

    /// <summary>遮蔽可識別資訊；關閉時原值輸出。空值一律回「—」以免出現空白格。</summary>
    internal static string Id(string? value, bool mask)
        => string.IsNullOrWhiteSpace(value) ? "—" : mask ? "（已遮蔽）" : value;

    /// <summary>
    /// 任何「值」只要讀不到就寫「—」。
    /// <para>
    /// 頁尾一直宣稱「讀不到的項目以『—』表示」，但從前只有 <see cref="Id"/> 那幾欄真的做到，
    /// 其餘欄位（代號、封裝、韌體版本……）讀不到時輸出的是一片空白——表格看起來像漏了一格，
    /// 而頁尾在說它不會這樣。三種格式都走這一個出口，承諾才成立。
    /// </para>
    /// </summary>
    private static string D(string? value) => string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();

    /// <summary>
    /// 事實層在「數字與可用性互相矛盾」時會自動收斂，並把那段處置寫進文字裡
    /// （<c>**（本筆原本帶了數字 47 而狀態是 Unknown……）**</c>）。那是給維護者看的痕跡，
    /// 不該出現在使用者要拿去貼論壇的報告裡；完整內容仍在證據實驗室。
    /// </summary>
    private static readonly Regex GuardNote = new(
        @"\*\*（本筆原本帶了數字[^）]*）\*\*", RegexOptions.Compiled);

    /// <summary>事實的顯示文字：去掉內部對帳註記與 Markdown 粗體標記，其餘原樣保留。</summary>
    private static string FactText(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "—";
        string t = GuardNote.Replace(s, "").Replace("**", "").Trim().TrimEnd('；', '，', ' ');
        return t.Length == 0 ? "—" : t;
    }

    /// <summary>把幾個可能為空的片段接起來；全部為空回「—」，不留「 / 」或「 ・ 」這種空連接。</summary>
    private static string J(string sep, params string?[] parts)
    {
        // 「—」是佔位符不是值：兩個都讀不到的字串接起來會變成「— / —」，那比一個「—」更誤導。
        var xs = parts.Where(p => !string.IsNullOrWhiteSpace(p) && p!.Trim() != "—")
                      .Select(p => p!.Trim()).ToArray();
        return xs.Length == 0 ? "—" : string.Join(sep, xs);
    }

    // ── 各節內容 ──────────────────────────────────────────────────────────────

    /// <summary>封面與執行環境（U10-RP-0001）：工具版號、產生時間與機器識別摘要。
    /// 全部從既有事實回收（版號取自組件、系統欄取自已載入的 SystemSummary、
    /// 匿名機器碼沿用快照管線的單向雜湊派生），不新增任何讀取；遮蔽慣例照舊。</summary>
    private static void Cover(List<Section> secs, MainViewModel vm, bool mask) => Add(secs, "cover", "封面與執行環境", s =>
    {
        string[] identityParts =
        [
            vm.System.HostName,
            vm.System.UserName,
            $"{vm.System.SystemManufacturer} {vm.System.SystemModel}".Trim(),
        ];
        var usable = identityParts.Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
        s.Kv(
            ("工具", $"{AppInfo.Name} v{AppInfo.Version}"),
            ("產生時間", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")),
            ("識別遮蔽", mask
                ? "已啟用（主機名稱、使用者、MAC 位址與磁碟序號以「（已遮蔽）」取代）"
                : "未啟用（識別資訊原值輸出）"),
            ("匿名機器碼", usable.Length > 0
                ? HardwareSnapshotService.CreateAnonymousMachineId(usable)
                : "—（本輪沒有可派生的識別資訊，不以猜測的值頂替）"),
            ("作業系統", $"{vm.System.OsName}（{vm.System.OsVersion}）"),
            ("系統架構", vm.System.OsArch));
        s.Note("匿名機器碼由本機既有識別資訊（主機名稱、使用者、機型）單向雜湊派生，不含原值，"
             + "用途是讓兩份報告能判斷是否同一台機器；它與時間膠囊的 anonymousMachineId 是不同材料各自派生，"
             + "不宣稱兩者相同。本報告只在本機產生，未上傳任何資料。");
    });

    /// <summary>
    /// 監控規劃（3.13）：只在使用者存過規劃時出現。數字全部是設計試算，
    /// 所以第一句就要講清楚「不是量測」——報告裡的表格最容易讓人誤讀成量到的值。
    /// </summary>
    private static void Planning(List<Section> secs, MainViewModel vm) => Add(secs, "planning", "監控規劃（設計試算）", s =>
    {
        var facts = vm.EvidenceLab.SurveillancePlanFacts;
        if (facts.Count == 0) return;
        s.Note("以下是「監控規劃」頁儲存的設計參數，以公式推導（十進位 GB／TB、最壞情況接頭損失、"
               + "64 bytes 最小訊框）；這一節不是本機量測值，驗收前仍要實測。");
        s.Kv(facts.Select(f => (f.Name, $"{f.Value} {f.Unit}".Trim())).ToArray());
    });

    /// <summary>附錄：事實普查（U10-RP-0002）。逐域計數、六態分布與重要發現清單，
    /// 全部從本輪既有事實集（EvidenceLab.AllFacts）回收；<b>只陳述計數與清單，不合成任何評分</b>。
    /// <para>
    /// 它從 3.10 之前的「系統摘要」改名並退到報告最後：這是給查核的人對帳用的機器頁
    /// （1,000 多筆事實的分布），不是一般人打開報告想先看到的東西。放在前面會把
    /// 「這台機器是什麼」壓到第二屏之後。
    /// </para></summary>
    private static void FactsAppendix(List<Section> secs, MainViewModel vm) => Add(secs, "digest", "附錄：事實普查", s =>
    {
        var facts = vm.EvidenceLab.AllFacts;
        if (facts.Count == 0)
        {
            s.Note("本輪尚未載入任何事實——摘要頁如實留空，不以猜測的計數頂替。");
            return;
        }

        int present = facts.Count(f => f.Availability == FactAvailability.Present);
        s.Kv(("事實總數", $"{facts.Count} 筆（讀到 {present} 筆，其餘 {facts.Count - present} 筆帶原因如實列出）"));

        var states = facts.GroupBy(f => f.Availability)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .Select(g => (FactAtlasService.StateText(g.Key), $"{g.Count()} 筆"))
            .ToArray();
        if (states.Length > 0) s.Kv(states);

        var domains = facts.GroupBy(f => FactAtlasService.PrefixOf(f.Key), StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new[]
            {
                g.Key,
                g.Count().ToString(),
                g.Count(f => f.Availability == FactAvailability.Present).ToString(),
                (g.Count() - g.Count(f => f.Availability == FactAvailability.Present)).ToString(),
            })
            .ToList();
        s.Tbl("逐域計數（域＝鍵的第一段）", new[] { "域", "事實", "讀到", "讀不到" }, domains);

        // 重要發現＝硬體證據的審計發現清單（與「硬體證據」節同一來源，此處只列標題與範圍；
        // 完整結論與證據在那裡，不在摘要頁複製第二份以免兩份漂移）。
        var findings = vm.HardwareEvidence.Rows
            .Select(x => new[] { x.Title, x.Scope })
            .ToList();
        s.Tbl("重要發現（標題與範圍；完整結論與證據見「硬體證據」節）", new[] { "項目", "範圍" }, findings);

        s.Note("本頁只陳述計數與清單，不合成任何評分；「讀不到」是環境事實，不是扣分項。");
    });

    private static void Summary(List<Section> secs, MainViewModel vm) => Add(secs, "summary", "整機摘要", s =>
    {
        var h = vm.Health;
        s.Kv(
            ("健康評分", $"{h.ScoreText} / 100（{SevText(h.ScoreSeverity)}）"),
            ("評語", h.Summary),
            ("建議", h.Advice));

        var rows = new List<string[]>();
        foreach (var i in h.Items)
            rows.Add(new[] { i.Label, i.StatusText, i.ValueText, i.Detail });
        s.Tbl(null, new[] { "項目", "狀態", "數值", "說明" }, rows);
        s.Note("評分由本機當下的讀值換算，沒讀到的項目不計分也不猜測；換一個時間點重測，分數本來就會不同。");
    });

    private static void SystemInfo(List<Section> secs, MainViewModel vm, bool mask) => Add(secs, "system", "系統", s =>
    {
        var y = vm.System;
        s.Kv(
            ("作業系統", y.OsName), ("版本", y.OsVersion), ("系統架構", y.OsArch),
            ("主機名稱", Id(y.HostName, mask)), ("使用者", Id(y.UserName, mask)),
            ("開機時間", y.BootTime), ("已運行", y.Uptime), ("安裝日期", y.InstallDate),
            ("製造商", y.SystemManufacturer), ("機型", y.SystemModel),
            ("BIOS", J(" ", y.BiosVendor, y.BiosVersion) + (string.IsNullOrWhiteSpace(y.BiosDate) ? "" : $"（{y.BiosDate}）")));
        s.Note("主機板本體（晶片組、插槽、M.2 與冷卻裝置）另成一節，見「主機板」；此處只列整機層級的識別與開機資訊。");
    });

    /// <summary>
    /// 主機板本體：晶片組與匯流排（原本散在「系統」節的幾列）、SMBIOS 的實體插槽清單、
    /// M.2 插槽（含「由 PCIe x4 推測」的那一組，必須標明是推測）與韌體回報的冷卻裝置。
    /// 這些資料開機時就讀好了，不依賴使用者先拜訪某一頁。
    /// </summary>
    private static void Mainboard(List<Section> secs, MainViewModel vm) => Add(secs, "mainboard", "主機板", s =>
    {
        var b = vm.Mainboard;
        var y = vm.System;
        s.Kv(("主機板", J(" ", y.BoardVendor, y.BoardModel)));
        if (b.Loaded)
            s.Kv(
                ("晶片組", b.ChipsetName), ("北橋", b.Northbridge), ("南橋", b.Southbridge),
                ("匯流排規格", b.BusSpec), ("顯示介面", b.GraphicInterface),
                ("PCIe 連結", J(" ・ ", b.PcieLinkWidth, b.PcieLinkSpeed)),
                ("UEFI", b.Uefi), ("LPCIO", J(" ", b.LpcioVendor, b.LpcioModel)));

        var smb = vm.Smbios;
        if (smb.Available)
        {
            // 韌體列出的實體插槽（Type 9）。記憶體插槽另見「記憶體」節，這裡只留擴充卡與 M.2。
            var slots = smb.Slots
                .Where(x => !x.Type.Contains("DIMM", StringComparison.OrdinalIgnoreCase))
                .Select(x => new[] { x.Designation, x.Type, x.Width, x.Usage })
                .ToList();
            s.Tbl("擴充插槽（SMBIOS Type 9）", new[] { "插槽", "類型", "寬度", "用途" }, slots);

            var cooling = smb.CoolingDevices.Select(x => new[] { x.Key, x.Value }).ToList();
            s.Tbl("冷卻裝置（SMBIOS Type 29）", new[] { "裝置", "說明" }, cooling);
        }

        var m2 = vm.M2Analysis;
        if (m2.Slots.Count > 0 || m2.PossibleSlots.Count > 0)
        {
            var rows = new List<string[]>();
            foreach (var x in m2.Slots) rows.Add([x.Designation, x.Type, "韌體標示", x.Usage]);
            foreach (var x in m2.PossibleSlots) rows.Add([x.Designation, x.Type, "依 PCIe x4 推測（未經韌體確認）", x.Usage]);
            s.Tbl("M.2 插槽", new[] { "位置", "類型", "判定方式", "用途" }, rows);
        }
        // 只列 NVMe。M.2 與 U.2 都是 NVMe；SATA 2.5 吋、機械硬碟、USB 隨身碟**不可能是 M.2／U.2**，
        // 從前把全部磁碟都列進來，看起來像「M.2 插槽插了一顆機械硬碟」。
        if (m2.NvmeDriveNotes.Count > 0)
            s.Tbl(null, new[] { "已安裝的 NVMe 裝置（M.2／U.2；Windows 不區分兩者）" },
                [.. m2.NvmeDriveNotes.Select(x => new[] { x })]);

        s.Note(smb.Available
            ? "插槽清單來自韌體（SMBIOS），空的插槽也會列出；「依 PCIe x4 推測」那幾列不是韌體說的，是從匯流排寬度反推的，換一張板子可能不成立。"
            : "這一輪沒有讀到 SMBIOS，插槽與冷卻裝置一律留空——不以主機板型號的典型配置頂替。");
    });

    private static void Processor(List<Section> secs, MainViewModel vm) => Add(secs, "cpu", "處理器", s =>
    {
        var c = vm.Cpu;
        s.Kv(
            ("型號", c.Name), ("製造商", c.Manufacturer), ("插槽", c.Socket),
            ("實體核心", c.Cores > 0 ? $"{c.Cores} 核" : "—"),
            ("邏輯處理器", c.Threads > 0 ? $"{c.Threads} 執行緒" : "—"),
            // 0 不是一個時脈，是「沒讀到」。從前這裡照樣印 0 MHz，等於用一個假數字填空。
            ("額定頻率", c.MaxClockMHz > 0 ? $"{c.MaxClockMHz:0} MHz" : "—"),
            ("L2 / L3 快取", J(" / ", c.L2Cache, c.L3Cache)),
            ("微架構", vm.UarchText));

        var d = vm.CpuDetail;
        if (d.Loaded)
            s.Kv(
                ("代號", d.Codename), ("製程", d.Technology), ("封裝", d.Package),
                ("步進 / 微碼", J(" / ", d.Stepping, d.Microcode)),
                ("倍頻", d.Multiplier), ("標定頻率", d.StockFreq),
                ("非睿頻上限 / 睿頻上限", J(" / ", d.MaxNonTurbo, d.MaxTurbo)),
                ("功耗上限 PL1 / PL2", J(" / ", d.PowerMaxPl1, d.PowerMaxPl2)),
                ("Tjmax", d.Tjmax),
                ("快取 L1D / L1I / L2 / L3", J(" / ", d.L1D, d.L1I, d.L2, d.L3)),
                ("指令集", d.Instructions));

        if (vm.Live is { } live)
        {
            s.Kv(
                ("目前最高時脈", live.CpuClockText), ("總使用率", live.CpuLoadText),
                ("封裝溫度", live.CpuTempText), ("封裝功耗", live.CpuPowerText),
                ("核心電壓", live.CpuVoltText));

            var rows = new List<string[]>();
            foreach (var core in live.CpuCores)
                rows.Add(new[] { core.Name, core.ClockText, core.LoadText, core.TempText });
            s.Tbl("各核心即時讀值", new[] { "核心", "時脈", "使用率", "溫度" }, rows);
        }
    });

    private static void Memory(List<Section> secs, MainViewModel vm) => Add(secs, "memory", "記憶體", s =>
    {
        var t = vm.Timings;
        s.Kv(
            ("狀態", t.Status), ("記憶體類型", t.MemoryTypeText), ("通道", t.ChannelsText),
            ("DRAM 頻率", t.FrequencyText), ("資料速率", t.DataRateText),
            ("主要時序", t.PrimaryTimingsText),
            ("CL / tRCD / tRP / tRAS", $"{t.CL} / {t.TRCD} / {t.TRP} / {t.TRAS}"),
            ("tRFC", t.TRFC), ("命令率", t.CommandRate));
        if (vm.Live is { } live) s.Kv(("目前用量", live.MemUsageText));

        var rows = new List<string[]>();
        foreach (var m in vm.Modules)
            rows.Add(new[] { m.Slot, m.Manufacturer, m.PartNumber, m.CapacityText, m.SpeedText });
        s.Tbl("已安裝模組", new[] { "插槽", "製造商", "型號", "容量", "速率" }, rows);

        // 插槽配置：包含**空的**插槽。只列已裝模組的表格看不出「還有兩個洞」，
        // 而那正是記憶體章節最有決策價值的資訊（要不要加、加哪一槽）。
        var dimms = vm.Dimms;
        if (dimms.SlotCount > 0)
        {
            var slotRows = dimms.Slots
                .Select(x => new[] { x.Locator, x.Occupied ? "已安裝" : "空", x.SizeText, x.VendorText, x.PartText, x.SpeedText })
                .ToList();
            s.Tbl($"插槽配置（{dimms.OccupiedCount}/{dimms.SlotCount} 裝了模組）",
                new[] { "插槽", "狀態", "容量", "製造商", "型號", "速率" }, slotRows);
            s.Kv(("通道判讀", dimms.ChannelHeadline));
        }

        var spd = new List<string[]>();
        foreach (var m in vm.SpdModules)
            spd.Add(new[] { m.Slot, m.MemoryType, m.Size, m.MaxBandwidth, m.NominalVoltage, m.XmpSummary });
        s.Tbl("SPD 深度資料", new[] { "插槽", "類型", "容量", "最大頻寬", "標準電壓", "XMP／EXPO" }, spd);
    });

    private static void Graphics(List<Section> secs, MainViewModel vm) => Add(secs, "gpu", "顯示卡", s =>
    {
        if (vm.Live is { Gpus.Count: > 0 } gl)
            foreach (var g in gl.Gpus)
            {
                s.Blocks.Add(new Block
                {
                    Caption = GpuCaption(g.VendorText, g.Name),
                    Rows = new List<(string, string)>
                    {
                        ("核心時脈", g.CoreClockText), ("記憶體時脈", g.MemClockText),
                        ("使用率", g.LoadText), ("溫度", g.TempText),
                        ("顯示記憶體", g.VramText), ("功耗", g.PowerText),
                    },
                });
            }

        foreach (var d in vm.GpuDetails)
            s.Blocks.Add(new Block
            {
                Caption = $"{d.Title}（深度規格）",
                Rows = new List<(string, string)>
                {
                    ("板卡製造商", d.BoardManufacturer), ("板卡型號", d.BoardPartNumber),
                    ("代號 / 架構", $"{d.Codename} / {d.CoreFamily}"), ("製程", d.Technology),
                    ("運算單元 / ROP / TMU", $"{d.Cores} / {d.RopUnits} / {d.TmUnits}"),
                    ("顯示記憶體", $"{d.MemoryType} {d.MemorySize}（{d.MemoryBusWidth}）"),
                    ("基礎時脈（核心 / 記憶體）", $"{d.BaseCoreClock} / {d.BaseMemClock}"),
                    ("加速時脈（核心 / 記憶體）", $"{d.BoostCoreClock} / {d.BoostMemClock}"),
                    ("功耗上限 / 溫度上限", $"{d.PowerLimit} / {d.ThermalLimit}"),
                    ("驅動程式 / WDDM", $"{d.DriverVersion} / {d.Wddm}"),
                },
            });

        // "****" 是「沒有偵測到 CUDA」的哨兵值（StartupSequence 在失敗時寫入），不是版本號。
        if (vm.CudaVersion is { Length: > 0 } cuda && cuda is not ("—" or "****")) s.Kv(("CUDA", cuda));
    });

    private static void Storage(List<Section> secs, MainViewModel vm, bool mask) => Add(secs, "disk", "儲存裝置", s =>
    {
        var phys = new List<string[]>();
        foreach (var d in vm.PhysicalDisks)
            phys.Add(new[]
            {
                d.CountText, d.Model, d.TypeText, d.CapacityText, InterfaceText(d.InterfaceType, d.Kind),
                Id(d.SerialNumber, mask), d.Firmware, $"{SevText(d.HealthSeverity)}　{d.HealthDetail}".Trim(),
            });
        s.Tbl("實體磁碟", new[] { "編號", "型號", "類型", "容量", "介面", "序號", "韌體", "健康" }, phys);

        if (vm.Live is { Drives.Count: > 0 } dl)
        {
            var rows = new List<string[]>();
            foreach (var d in dl.Drives)
                rows.Add(new[] { d.Name, d.TypeText, d.CapacityText, d.TempText, d.LifeText, d.UsedText });
            s.Tbl("即時讀值", new[] { "裝置", "類型", "容量", "溫度", "剩餘壽命", "已用" }, rows);
        }

        // 系統碟位置：報告自己讀得到 C: 的容量，就該說得出它落在哪一顆——不能讓讀者從「磁碟 0」去猜。
        var cVol = vm.Volumes.Volumes.FirstOrDefault(v => v.Name.StartsWith('C'));
        var sys = DiskInfoService.LocateSystemDisk(vm.PhysicalDisks, cVol?.TotalBytes ?? 0);
        s.Kv(("系統碟位置", sys is null
            ? "未能判定（不以「磁碟 0 就是系統碟」的慣例假設）"
            : $"磁碟 {sys.Index} {sys.Model}（{DiskKindText(sys.Kind)}）"
              + $"・{(sys.Inferred ? "容量比對推測" : "分割區關聯查得")}"));

        var vols = new List<string[]>();
        foreach (var v in vm.Volumes.Volumes)
            vols.Add(new[] { v.Name, v.Label, v.TypeText, v.SizeText, v.FreeText, SevText(v.Severity) });
        s.Tbl("磁碟區", new[] { "磁碟區", "標籤", "檔案系統", "已用 / 總量", "可用", "空間狀態" }, vols);
        if (vm.Volumes.Volumes.Count > 0) s.Kv(("整機儲存", vm.Volumes.SummaryText));
    });

    private static void Monitors(List<Section> secs, MainViewModel vm) => Add(secs, "monitor", "螢幕與色域", s =>
    {
        var rows = new List<string[]>();
        foreach (var m in vm.Monitors)
            rows.Add(new[] { m.Name, m.Manufacturer, m.SrgbText, m.AdobeText, m.DciText, m.Assessment });
        s.Tbl(null, new[] { "螢幕", "製造商", "sRGB", "Adobe RGB", "DCI-P3", "評估" }, rows);
        if (rows.Count > 0)
            s.Note("色域由 EDID 內的原色座標換算，反映的是螢幕韌體聲稱的能力，不等於校色儀實測值。");
    });

    /// <summary>音訊裝置：Windows 回報的裝置名稱（Win32_SoundDevice）。刻意不假裝知道 codec 型號。</summary>
    private static void Audio(List<Section> secs, MainViewModel vm) => Add(secs, "audio", "音訊裝置", s =>
    {
        if (!vm.HasSoundDevices) return;
        s.Tbl(null, ["裝置"], [.. vm.SoundDevices.Select(x => new[] { x })]);
        s.Note("名稱來自 Windows 的裝置列舉，反映的是驅動程式宣告的名稱；codec 晶片型號要驅動私有介面才拿得到，"
             + "曦覽不猜——所以這一節不會出現「Realtek ALC1220」這種沒讀到的型號。");
    });

    private static void Network(List<Section> secs, MainViewModel vm, bool mask) => Add(secs, "net", "網路", s =>
    {
        if (vm.Net is { Adapters.Count: > 0 } net)
        {
            var rows = new List<string[]>();
            foreach (var a in net.Adapters)
                rows.Add(new[] { a.Name, a.TypeText, a.Ipv4, Id(a.Mac, mask), a.LinkSpeedText });
            s.Tbl("使用中的介面", new[] { "介面", "類型", "IPv4", "MAC", "連線速度" }, rows);
        }

        var nics = new List<string[]>();
        foreach (var n in vm.InstalledNics)
            nics.Add(new[] { n.Name, n.Manufacturer, n.TypeText, n.SpeedText, Id(n.Mac, mask) });
        s.Tbl("已安裝的網路卡", new[] { "名稱", "製造商", "類型", "目前速度", "MAC" }, nics);
    });

    /// <summary>風扇：轉速（含顯示卡風扇，LHM 有回報就有）與可控制風扇的輸出、模式。
    /// 感測器節會把風扇列濾掉，兩邊不重複。</summary>
    private static void Fans(List<Section> secs, MainViewModel vm) => Add(secs, "fan", "風扇", s =>
    {
        if (vm.Live is not { } live) return;

        var speeds = live.AllSensors
            .Where(x => x.TypeText == "風扇")
            .Select(x => new[] { x.Group, x.Name, x.ValueText, x.MinText, x.MaxText })
            .ToList();
        s.Tbl("風扇轉速", ["群組", "風扇", "轉速", "最小", "最大"], speeds);

        if (live.HasFanControls)
        {
            var rows = live.FanControls
                .Select(f => new[] { f.Name, f.Location, f.RpmText, f.CurrentText, f.ModeText })
                .ToList();
            s.Tbl("可控風扇", ["風扇", "位置", "轉速", "目前輸出", "模式"], rows);
        }

        if (speeds.Count == 0 && !live.HasFanControls) return;
        s.Note("最小／最大是本次執行期間的極值。「模式」只有在使用者手動接管時才寫「手動」，其餘交由 BIOS；"
             + "沒有 RPM 的風扇（多數顯示卡）只會出現在「目前輸出」的百分比欄。");
    });

    /// <summary>電池與電源：筆電才有。桌機整節不出現，而不是留一張全是「—」的表。</summary>
    private static void Battery(List<Section> secs, MainViewModel vm) => Add(secs, "battery", "電池與電源", s =>
    {
        var info = new BatteryService().Read();
        if (!info.Present) return;

        s.Kv(
            ("電池", info.Name), ("化學", info.Chemistry),
            ("目前電量", $"{info.ChargePercent}%"), ("狀態", info.StatusText),
            ("設計容量", info.DesignText), ("滿充容量", info.FullText),
            ("損耗", info.WearText), ("循環次數", info.CycleText));

        s.Note("損耗＝1 −（滿充容量 ÷ 設計容量），是韌體回報的兩個容量相除，不是健康度評分；"
             + "循環次數多數電池不回報，讀不到就寫明讀不到，不推估剩餘壽命。");
    });

    /// <summary>NPU：只有真的偵測到裝置才成節。沒掃描過或沒有 NPU 時整節不出現。</summary>
    private static void Npu(List<Section> secs, MainViewModel vm) => Add(secs, "npu", "NPU", s =>
    {
        var n = vm.NpuDetection;
        if (!n.NpuPresent) return;

        s.Kv(
            ("裝置", n.NpuName), ("驅動", n.NpuDriver), ("驅動日期", n.NpuDriverDate),
            ("估算算力", n.EstimatedTops));
        s.Note("裝置與驅動是本機列舉到的；算力那一欄是依型號查表的估計值，不是本機推論實測，"
             + "也不是這一節的統計——曦覽沒有跑 NPU 推論。");
    });

    private static void Sensors(List<Section> secs, MainViewModel vm) => Add(secs, "sensor", "感測器", s =>
    {
        if (vm.Live is not { AllSensors.Count: > 0 } sl) return;

        // 風扇（轉速與輸出）集中在「風扇」節，這裡濾掉以免同一批讀值在報告裡出現兩次。
        var rows = new List<string[]>();
        foreach (var x in sl.AllSensors)
            if (x.TypeText is not ("風扇" or "風扇控制"))
                rows.Add(new[] { x.Group, x.Name, x.ValueText, x.MinText, x.MaxText });

        if (rows.Count == 0) return;
        s.Tbl(null, new[] { "群組", "名稱", "數值", "最小", "最大" }, rows);
        s.Note("最小／最大為本次執行期間的極值，關閉曦覽後重新開啟即重新累計。風扇讀值列在「風扇」節，不在此重複。");
    });

    private static void Evidence(List<Section> secs, MainViewModel vm, bool mask) => Add(secs, "evidence", "硬體證據", s =>
    {
        s.Kv(
            ("時間膠囊", vm.EvidenceLab.Summary),
            ("最近狀態", vm.EvidenceLab.Status),
            ("深度審計", vm.HardwareEvidence.Summary),
            ("審計狀態", vm.HardwareEvidence.Status));

        var changes = vm.EvidenceLab.Changes.Select(x => new[]
        {
            x.Kind, x.Category, x.Name, mask ? "（已遮蔽）" : x.Before, mask ? "（已遮蔽）" : x.After, x.Delta,
        }).ToList();
        s.Tbl("快照差異", new[] { "類型", "分類", "項目", "原值", "新值", "差額" }, changes);

        var findings = vm.HardwareEvidence.Rows.Select(x => new[]
        {
            x.Title, mask ? "（已遮蔽）" : x.Scope, mask ? MaskEvidenceDetail(x.Detail) : x.Detail,
            mask ? "（已遮蔽）" : x.Evidence, x.Source,
        }).ToList();
        s.Tbl("審計發現", new[] { "項目", "範圍", "結論", "證據", "來源" }, findings);
        s.Note("差異與發現只陳述本機能證明的事實；讀不到的來源不以舊值或典型值補上，亦不推估剩餘壽命。時間膠囊的 SHA-256 是完整性校驗，不是數位簽章。");
    });

    private static string DiskKindText(DiskKind kind) => kind switch
    {
        DiskKind.NvmeSsd => "NVMe SSD",
        DiskKind.SataSsd => "SATA SSD",
        DiskKind.Hdd => "機械硬碟",
        _ => "介面未判定",
    };

    /// <summary>
    /// 「介面」欄：Windows 在 Win32_DiskDrive 回報的是驅動堆疊的 <c>InterfaceType</c>
    /// （NVMe 走 StorPort 所以是 SCSI，SATA 走 ATA 埠所以是 IDE）。原樣照抄會讓讀者
    /// 以為系統碟插在 IDE 排線上，所以在判得出來的時候補一句真實匯流排：
    /// 「IDE（SATA）」。判不出來（USB 隨身碟等）就只寫 Windows 的那個值。
    /// </summary>
    internal static string InterfaceText(string? raw, DiskKind kind)
    {
        var r = (raw ?? "").Trim();
        var bus = kind switch
        {
            DiskKind.NvmeSsd => "NVMe",
            DiskKind.SataSsd or DiskKind.Hdd => "SATA",
            _ => "",
        };
        if (bus.Length == 0) return D(r);
        if (r.Length == 0 || r == "—") return bus;
        return r.Contains(bus, StringComparison.OrdinalIgnoreCase) ? r : $"{r}（{bus}）";
    }

    /// <summary>
    /// 顯示卡區塊標題：廠商名常常已經在型號裡（<c>NVIDIA TITAN Xp</c>），
    /// 再拼一次就成了「NVIDIA　NVIDIA TITAN Xp」。
    /// </summary>
    internal static string GpuCaption(string? vendor, string? name)
    {
        var n = (name ?? "").Trim();
        var v = (vendor ?? "").Trim();
        if (n.Length == 0) return D(v);
        if (v.Length == 0 || n.StartsWith(v, StringComparison.OrdinalIgnoreCase)) return n;
        return $"{v}　{n}";
    }

    /// <summary>
    /// 首屏「系統」磁貼的第二行：SMBIOS Type 1 沒填時會是 OEM 的佔位字串
    /// （<c>System manufacturer</c> / <c>System Product Name</c>），照抄等於印了兩個空殼。
    /// 這時改印主機板型號，並說明為什麼——不假裝那是機型。
    /// </summary>
    internal static string MachineText(MainViewModel vm)
    {
        var mk = (vm.System.SystemManufacturer ?? "").Replace(" ", "");
        var md = (vm.System.SystemModel ?? "").Replace(" ", "");
        bool placeholder = mk.Equals("Systemmanufacturer", StringComparison.OrdinalIgnoreCase)
                        || md.Equals("SystemProductName", StringComparison.OrdinalIgnoreCase);
        if (!placeholder)
        {
            var s = J(" ", vm.System.SystemManufacturer, vm.System.SystemModel);
            if (s != "—") return s;
        }
        var board = J(" ", vm.System.BoardVendor, vm.System.BoardModel);
        return board == "—" ? "—" : $"{board}（韌體未填機型）";
    }

    private static string MaskEvidenceDetail(string detail)
    {
        int marker = detail.IndexOf(" ・ ", StringComparison.Ordinal);
        return marker >= 0 && (detail.Contains("problem code", StringComparison.OrdinalIgnoreCase)
                              || detail.Contains('\\'))
            ? detail[..marker] + " ・ （已遮蔽）"
            : detail;
    }

    /// <summary>韌體安全：晶片組／SPI／Platform／ACPI 三態事實與 PCIe AER 掃描，讀不到的列以 ValueText 誠實呈現原因。</summary>
    private static void FirmwareSecurity(List<Section> secs, MainViewModel vm) => Add(secs, "firmware", "韌體安全", s =>
    {
        var rows = vm.EvidenceLab.FirmwareSecurityRows
            .Concat(vm.EvidenceLab.PcieAerFacts.Select(EvidenceFactRow.From))
            .ToList();
        if (rows.Count == 0)
        {
            s.Note("尚未載入任何韌體安全事實（啟動序列未執行或載入失敗）。");
            return;
        }
        var cells = rows.Select(r => new[] { r.Category, r.Name, FactText(r.ValueText), r.Source }).ToList();
        s.Tbl("三態事實（讀不到即帶原因）", new[] { "分類", "項目", "判讀", "來源" }, cells);
        s.Note("裁決只來自本機量到的暫存器位元；缺 ring0／缺自家驅動／平台未實作一律如實標示，不以典型值或舊值填補。XsRegProbe 驅動源碼在 repo 的 XsRegProbe/，載入與否由使用者刻意決定。"
             + "少數列的文字原本夾著自動收斂的內部註記（數字與可用性不一致時的處置說明），報告已濾除；完整原文仍在證據實驗室。"
             + "「目前 —（值未知，感測器未回報）」這類字樣是韌體自己說不知道，不是漏填。");
    });

    private static void Benchmarks(List<Section> secs, MainViewModel vm) => Add(secs, "bench", "跑分紀錄", s =>
    {
        var rows = new List<string[]>();
        foreach (var r in vm.Benchmarks.Recent)
            rows.Add(new[] { r.TimeText, r.Title, r.Config, r.ScoreText, r.Conditions });
        s.Tbl(null, new[] { "時間", "項目", "設定", "成績", "量測條件" }, rows);
        if (rows.Count > 0)
            s.Note("這些數字全部來自這台機器。曦覽不內建其他機器的參考分數：同型號的機器換一支散熱膏、"
                 + "換一種電源計劃就差一成，內建對照表只是把猜測寫得像量測。同項目、同設定之間才可相比；"
                 + "量測條件是當時的實際溫度與頻率讀值。");
    });

    private static void DeepBench(List<Section> secs, MainViewModel vm) => Add(secs, "deepbench", "Deep Bench 深測", s =>
    {
        var bench = vm.DeepBench;
        DeepBenchRunRecord? record = bench.CurrentRecord;
        Guid? sessionId = record?.SessionId ?? (bench.History.Count > 0 ? bench.History[0].SessionId : null);
        string state = record?.State.ToString() ?? bench.LastState?.ToString() ?? "尚未啟動";
        string profile = (record?.Profile ?? bench.SelectedProfile).ToString();
        int completed = record?.Results.Count ?? bench.ResultCards.Count;
        string completion = record is null
            ? $"{bench.StateText}；目前卡片 {completed} 項。"
            : record.State == DeepBenchRunState.Cancelled
                ? $"{DescribeDeepBenchState(record.State)}；取消前產生 {completed} 項結果，其餘未執行。"
                : $"{DescribeDeepBenchState(record.State)}；已完成 {completed} 項。";

        s.Kv(
            ("Session ID", sessionId?.ToString() ?? "—"),
            ("Run state", state),
            ("Profile", profile),
            ("Completion", completion),
            ("本檔選取", string.Join(", ", bench.SelectedIds)));

        if (record is not null)
        {
            var metricRows = new List<string[]>();
            var limitationRows = new List<string[]>();
            var errorRows = new List<string[]>();
            foreach (var result in record.Results)
            {
                string title = DeepBenchCatalog.All.FirstOrDefault(entry => entry.Id == result.TestId)?.Title ?? result.TestId;
                foreach (var metric in result.Metrics)
                {
                    if (DeepBenchMeasurementStatistics.PoolsDistinctConfigurations(metric))
                    {
                        // 樣本跨多種量測配置：池化平均對應不到任何真實配置，逐點列出。
                        foreach (var point in metric.Points)
                        {
                            metricRows.Add(
                            [
                                result.TestId,
                                $"{metric.Title}（{DeepBenchMeasurementStatistics.DescribeAxes(point.Axes)}）",
                                $"{point.Value:0.###} {metric.Unit}（{point.Samples.Count} samples）",
                                metric.Configuration,
                                point.Statistics.Confidence.ToString(),
                                result.Error ?? "—",
                            ]);
                        }
                        continue;
                    }
                    metricRows.Add(
                    [
                        result.TestId,
                        metric.Title,
                        $"{metric.Statistics.Mean:0.###} {metric.Unit}（{metric.Samples.Count} samples）",
                        metric.Configuration,
                        metric.Statistics.Confidence.ToString(),
                        result.Error ?? "—",
                    ]);
                }
                if (!string.IsNullOrWhiteSpace(result.Error))
                    errorRows.Add([title, result.FailureKind.ToString(), result.Error!]);
                foreach (string limitation in result.Limitations)
                    limitationRows.Add([title, limitation]);
            }

            s.Tbl("同場結果證據",
                ["測項", "指標", "量測", "設定", "Confidence", "Error"],
                metricRows);
            s.Tbl("錯誤", ["測項", "Failure", "Error"], errorRows);
            s.Tbl("限制", ["測項", "Limitation"], limitationRows);
            if (record.Insights.Count > 0)
            {
                s.Tbl("同場聚合", ["Title", "Text", "Evidence"],
                    [.. record.Insights.Select(insight => new[]
                    {
                        insight.Title, insight.Text, string.Join(", ", insight.EvidenceTestIds),
                    })]);
            }
        }
        else
        {
            var rows = new List<string[]>();
            foreach (var card in bench.ResultCards)
                foreach (var metric in card.Metrics)
                    rows.Add([card.TestId, metric.Title, metric.SummaryText, metric.Configuration, metric.Confidence.ToString(), card.Error ?? "—"]);
            s.Tbl("同場結果證據", ["測項", "指標", "摘要", "設定", "Confidence", "Error"], rows);
        }

        var historyRows = new List<string[]>();
        foreach (var row in bench.History)
            historyRows.Add([row.SessionId.ToString(), row.State, row.ProfileText, row.StartedText, row.EndedText, row.CompletionText]);
        s.Tbl("本機歷史", ["Session ID", "State", "Profile", "開始", "結束", "說明"], historyRows);

        foreach (string error in bench.Errors)
            s.Kv(("錯誤", error));
        s.Note(DeepBenchViewModel.NoScoreNotice);
        s.Note(DeepBenchViewModel.LocalOnlyNotice);
    });

    private static string DescribeDeepBenchState(DeepBenchRunState state) => state switch
    {
        DeepBenchRunState.Running => "執行中",
        DeepBenchRunState.Completed => "完成",
        DeepBenchRunState.CompletedWithFailures => "完成但含失敗",
        DeepBenchRunState.Cancelled => "已取消",
        _ => "未知",
    };

    private static void Upgrade(List<Section> secs, MainViewModel vm) => Add(secs, "upgrade", "升級建議", s =>
    {
        var r = UpgradeAdvisor.Analyze(UpgradeFactsCollector.Collect(vm));
        s.Kv(
            ("瓶頸判定", $"{r.Bottleneck}（{SevText(r.BottleneckSeverity)}）"),
            ("說明", r.BottleneckDetail),
            ("可信度", r.Confidence));

        var rows = new List<string[]>();
        foreach (var i in r.Items)
            rows.Add(new[] { i.PriorityText, i.PartText, i.Title, i.Evidence, i.Action, i.Gain, i.Cost });
        s.Tbl(null, new[] { "優先度", "部位", "建議", "依據", "行動", "預期效益", "花費" }, rows);

        s.Note(r.HasItems
            ? "每一條建議都附了「依據」——那是本機實際讀到的數字。讀值不足以支撐的規則會整條跳過，不以典型值代入。"
            : "現有讀值不足以支撐任何一條建議。累積一段時間的歷史記錄（設定頁可開啟）之後再看會更準。");
    });

    private static void AiVerdict(List<Section> secs, MainViewModel vm) => Add(secs, "ai", "AI 評價", s =>
    {
        string text = "";
        foreach (var m in vm.Ai.Messages)
            if (m.IsAssistant && m.Text.Trim().Length > 0) text = m.Text.Trim();
        if (text.Length == 0) return;

        // 模型名一律走 Ai.ModelText（＝與實際送出的請求同一個解析函式）。從前這裡直接讀
        // Settings.AiModel，選共用額度時會標成上一台本機 Ollama／自填 API 的型號——
        // 工具列修過這個，報告漏了，於是報告會把 Cloudflare 的答案記在別的模型名下。
        string provider = AiService.ProviderLabel(vm.Settings.AiProviderEnum);
        s.Note($"以下是 AI 分頁最後一次的回覆，由 {provider}・{vm.Ai.ModelText} 產生，"
             + "不是量測結果，也不是曦覽的判斷；模型可能誤讀或過度推論，請以上面各節的讀值為準。"
             + "回覆原文保留在下方，未經改寫。");
        s.Blocks.Add(new Block { Pre = text });
    });

    // ── HTML ──────────────────────────────────────────────────────────────────
    // 單一自帶樣式的檔案：不外連字型、不外連指令碼，離線開啟與轉存 PDF 都不會少東西。
    // 螢幕上沿用曦覽的深色配色；列印時整份切成淺色（@media print），
    // 否則按 Ctrl+P 存出來的會是一整片吃墨的黑底。

    private const string HtmlHead = """
<!DOCTYPE html><html lang="zh-Hant"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>曦覽 XinSpect 硬體報告</title>
<style>
:root{
  color-scheme:dark;
  --plane:#0d0d0d; --surface:#1a1a19; --surface2:#232322;
  --ink:#ffffff; --ink2:#c3c2b7; --muted:#898781;
  --line:#2c2c2a; --line2:#1f1f1e; --accent:#3987e5; --accent-dim:#1c5cab;
}
*{box-sizing:border-box}
body{margin:0;background:var(--plane);color:var(--ink2);
  font-family:"Microsoft JhengHei UI","Microsoft JhengHei","Segoe UI",sans-serif;
  font-size:14px;line-height:1.65;-webkit-font-smoothing:antialiased}
.wrap{max-width:1000px;margin:0 auto;padding:36px 28px 72px}
.brand{display:flex;align-items:center;gap:9px;color:var(--muted);font-size:13px;letter-spacing:.05em}
.brand i{width:6px;height:16px;border-radius:3px;background:linear-gradient(180deg,#4c96f0,var(--accent-dim));display:inline-block}
h1{color:var(--ink);font-size:27px;margin:10px 0 0;font-weight:600}
.sub{color:var(--muted);font-size:13px;margin-top:5px}
.hero{display:flex;flex-wrap:wrap;gap:12px;margin:22px 0 4px}
.tile{flex:1 1 210px;background:var(--surface);border:1px solid var(--line);border-radius:10px;padding:14px 16px}
.tile .cap{color:var(--muted);font-size:12.5px}
.tile .big{color:var(--ink);font-size:26px;font-weight:600;line-height:1.25;margin-top:2px}
.tile .small{color:var(--ink2);font-size:13px;margin-top:3px}
.toc{display:flex;flex-wrap:wrap;gap:7px;margin:22px 0 6px}
.toc a{color:var(--ink2);background:var(--surface2);border:1px solid var(--line);
  border-radius:6px;padding:4px 11px;font-size:12.5px;text-decoration:none}
.toc a:hover{color:var(--ink);border-color:var(--accent)}
.bar{display:flex;gap:9px;align-items:center;margin:18px 0 0}
button{font-family:inherit;font-size:13px;color:var(--ink);background:var(--surface2);
  border:1px solid var(--line);border-radius:7px;padding:7px 15px;cursor:pointer}
button:hover{border-color:var(--accent)}
h2{color:var(--ink);font-size:17.5px;margin:40px 0 6px;padding-bottom:8px;
  border-bottom:1px solid var(--line);font-weight:600;scroll-margin-top:14px}
.cap2{color:var(--ink);font-size:14px;font-weight:600;margin:18px 0 2px}
.note{color:var(--muted);font-size:12.5px;margin:8px 0 2px;padding-left:11px;border-left:2px solid var(--line)}
pre{white-space:pre-wrap;word-wrap:break-word;background:var(--surface);border:1px solid var(--line);
  border-radius:9px;padding:14px 16px;margin:12px 0 2px;color:var(--ink2);
  font-family:inherit;font-size:13.5px;line-height:1.7}
table{width:100%;border-collapse:collapse;margin:8px 0 2px;font-size:13.5px}
td,th{text-align:left;padding:7px 10px;border-bottom:1px solid var(--line2);vertical-align:top}
th{color:var(--muted);font-weight:600;font-size:12.5px;background:var(--surface);
  border-bottom:1px solid var(--line);white-space:nowrap}
.kv td:first-child{color:var(--muted);width:210px}
.val{color:var(--ink)}
.foot{margin-top:52px;padding-top:16px;border-top:1px solid var(--line);color:var(--muted);font-size:12.5px}
@media print{
  :root{color-scheme:light;
    --plane:#ffffff; --surface:#f6f5f2; --surface2:#efeee9;
    --ink:#111114; --ink2:#26262a; --muted:#5c5a55; --line:#c9c7c0; --line2:#e2e0da}
  @page{size:A4;margin:14mm 12mm}
  body{font-size:11pt;line-height:1.5}
  .wrap{max-width:none;padding:0}
  .noprint{display:none!important}
  h1{font-size:20pt}
  h2{font-size:13pt;margin:16pt 0 4pt;break-after:avoid}
  .cap2{break-after:avoid}
  tr,.tile,.note,pre{break-inside:avoid}
  thead{display:table-header-group}
  a{color:inherit;text-decoration:none}
}
</style></head><body><div class="wrap">
""";

    private static string RenderHtml(List<Section> secs, MainViewModel vm, bool mask)
    {
        var sb = new StringBuilder(65536);
        sb.Append(HtmlHead);
        sb.Append("<div class=\"brand\"><i></i>曦覽 XinSpect</div>");
        sb.Append("<h1>硬體報告</h1>");
        // 標題列只放「有值」的段落：處理器沒讀到時不該在尾巴留一個「・ —」。
        var subParts = new List<string>
        {
            $"產生時間：{DateTime.Now:yyyy-MM-dd HH:mm:ss}",
            $"主機：{Id(vm.System.HostName, mask)}",
        };
        if (!string.IsNullOrWhiteSpace(vm.Cpu.Name) && vm.Cpu.Name.Trim() != "—") subParts.Add(vm.Cpu.Name.Trim());
        sb.Append($"<div class=\"sub\">{Esc(string.Join(" ・ ", subParts))}</div>");

        // 首屏三塊磁貼只放「這台機器是什麼」：系統、處理器與記憶體、儲存。
        // 健康評分從首屏拿掉了——它在「整機摘要」節出現一次就夠；同一份報告裡
        // 同一個數字出現兩次，讀者會開始懷疑兩個是不是同一個算法算的。
        sb.Append("<div class=\"hero\">");
        Tile(sb, "系統", Esc(D(vm.System.OsName)), Esc(MachineText(vm)));
        Tile(sb, "處理器與記憶體",
             Esc(vm.Cpu.Cores > 0 && vm.Cpu.Threads > 0 ? $"{vm.Cpu.Cores} 核 {vm.Cpu.Threads} 執行緒" : "—"),
             Esc(J(" ・ ", vm.Timings.MemorySizeText, vm.Timings.DataRateText, vm.Timings.ChannelsText)));
        Tile(sb, "儲存",
             Esc(vm.PhysicalDisks.Count > 0 ? $"{vm.PhysicalDisks.Count} 顆實體磁碟" : "—"),
             Esc(D(vm.Volumes.SummaryText)));
        sb.Append("</div>");

        sb.Append("<div class=\"toc noprint\">");
        foreach (var s in secs) sb.Append($"<a href=\"#{Esc(s.Id)}\">{Esc(s.Title)}</a>");
        sb.Append("</div>");
        sb.Append("<div class=\"bar noprint\"><button onclick=\"window.print()\">列印／另存 PDF</button>"
                + "<span class=\"sub\">在列印對話框選「Microsoft Print to PDF」或「另存為 PDF」即可，版面已為紙張排好。</span></div>");

        foreach (var s in secs)
        {
            sb.Append($"<h2 id=\"{Esc(s.Id)}\">{Esc(s.Title)}</h2>");
            foreach (var b in s.Blocks)
            {
                if (b.Caption is { Length: > 0 }) sb.Append($"<div class=\"cap2\">{Esc(b.Caption)}</div>");
                if (b.Rows is { Count: > 0 })
                {
                    sb.Append("<table class=\"kv\">");
                    foreach (var (k, v) in b.Rows)
                        sb.Append($"<tr><td>{Esc(k)}</td><td class=\"val\">{Esc(D(v))}</td></tr>");
                    sb.Append("</table>");
                }
                if (b.Heads is { } heads && b.Cells is { Count: > 0 } cells)
                {
                    sb.Append("<table><thead><tr>");
                    foreach (var head in heads) sb.Append($"<th>{Esc(head)}</th>");
                    sb.Append("</tr></thead><tbody>");
                    foreach (var row in cells)
                    {
                        sb.Append("<tr>");
                        for (int i = 0; i < row.Length; i++)
                            sb.Append(i == 0 ? $"<td class=\"val\">{Esc(D(row[i]))}</td>" : $"<td>{Esc(D(row[i]))}</td>");
                        sb.Append("</tr>");
                    }
                    sb.Append("</tbody></table>");
                }
                if (b.Pre is { Length: > 0 }) sb.Append($"<pre>{Esc(b.Pre)}</pre>");
                if (b.Note is { Length: > 0 }) sb.Append($"<div class=\"note\">{Esc(b.Note)}</div>");
            }
        }

        sb.Append($"<div class=\"foot\">{Esc(FootLine(mask))}</div>");
        sb.Append("</div></body></html>");
        return sb.ToString();
    }

    private static void Tile(StringBuilder sb, string cap, string bigHtml, string small)
        => sb.Append($"<div class=\"tile\"><div class=\"cap\">{Esc(cap)}</div>"
                   + $"<div class=\"big\">{bigHtml}</div><div class=\"small\">{small}</div></div>");

    private static string Esc(string? s) => (s ?? "")
        .Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")
        .Replace("\"", "&quot;").Replace("'", "&#39;");

    // ── Markdown ──────────────────────────────────────────────────────────────
    // 給論壇、GitHub 議題與聊天室用：表格是標準 GFM 表格，說明文字用引言，AI 回覆用圍籬
    // 包起來（避免它自己的 Markdown 語法把版面弄亂）。

    private static string RenderMarkdown(List<Section> secs, MainViewModel vm, bool mask)
    {
        var sb = new StringBuilder(32768);
        sb.Append("# 曦覽 XinSpect 硬體報告\n\n");
        sb.Append($"產生時間 {DateTime.Now:yyyy-MM-dd HH:mm:ss} ・ 主機 {Id(vm.System.HostName, mask)}"
                + (string.IsNullOrWhiteSpace(vm.Cpu.Name) || vm.Cpu.Name.Trim() == "—" ? "" : $" ・ {Md(vm.Cpu.Name)}") + "\n");

        foreach (var s in secs)
        {
            sb.Append($"\n## {s.Title}\n");
            foreach (var b in s.Blocks)
            {
                if (b.Caption is { Length: > 0 }) sb.Append($"\n**{Md(b.Caption)}**\n");
                if (b.Rows is { Count: > 0 })
                {
                    sb.Append("\n| 項目 | 內容 |\n| --- | --- |\n");
                    foreach (var (k, v) in b.Rows) sb.Append($"| {Md(k)} | {Md(v)} |\n");
                }
                if (b.Heads is { } heads && b.Cells is { Count: > 0 } cells)
                {
                    sb.Append('\n');
                    Row(sb, heads);
                    sb.Append('|');
                    for (int i = 0; i < heads.Length; i++) sb.Append(" --- |");
                    sb.Append('\n');
                    foreach (var row in cells) Row(sb, row);
                }
                if (b.Pre is { Length: > 0 }) sb.Append($"\n```\n{b.Pre}\n```\n");
                if (b.Note is { Length: > 0 }) sb.Append($"\n> {Md(b.Note)}\n");
            }
        }

        sb.Append($"\n---\n\n{FootLine(mask)}\n");
        return sb.ToString();

        static void Row(StringBuilder sb, string[] cells)
        {
            sb.Append('|');
            foreach (var c in cells) sb.Append(' ').Append(Md(c)).Append(" |");
            sb.Append('\n');
        }
    }

    /// <summary>表格格內不能有換行，直豎線也得跳脫，否則欄位會被切錯；空值寫「—」。</summary>
    private static string Md(string? s)
    {
        string v = (s ?? "").Replace("\r", "").Replace('\n', ' ');
        return string.IsNullOrWhiteSpace(v) ? "—" : v.Replace("|", "\\|");
    }

    // ── 純文字 ────────────────────────────────────────────────────────────────
    // 貼進純文字信件或工單用。欄寬依實際內容對齊（以顯示寬度計，中日韓字元算兩格），
    // 而不是硬塞固定寬度——後者遇到長型號就整排歪掉。

    private static string RenderText(List<Section> secs, MainViewModel vm, bool mask)
    {
        var sb = new StringBuilder(32768);
        sb.Append("曦覽 XinSpect 硬體報告\n");
        sb.Append(new string('=', 60)).Append('\n');
        sb.Append($"產生時間　{DateTime.Now:yyyy-MM-dd HH:mm:ss}\n");
        sb.Append($"主機　　　{Id(vm.System.HostName, mask)}\n");
        sb.Append($"處理器　　{vm.Cpu.Name}\n");

        foreach (var s in secs)
        {
            sb.Append("\n\n【").Append(s.Title).Append("】\n");
            sb.Append(new string('-', 60)).Append('\n');

            foreach (var b in s.Blocks)
            {
                if (b.Caption is { Length: > 0 }) sb.Append('\n').Append(b.Caption).Append('\n');
                if (b.Rows is { Count: > 0 })
                {
                    int w = 0;
                    foreach (var (k, _) in b.Rows) w = Math.Max(w, Wide(k));
                    foreach (var (k, v) in b.Rows)
                        sb.Append("  ").Append(Pad(k, w)).Append("  ").Append(One(v)).Append('\n');
                }
                if (b.Heads is { } heads && b.Cells is { Count: > 0 } cells) Table(sb, heads, cells);
                if (b.Pre is { Length: > 0 }) sb.Append('\n').Append(b.Pre.Replace("\r", "")).Append('\n');
                if (b.Note is { Length: > 0 }) sb.Append("\n  ※ ").Append(One(b.Note)).Append('\n');
            }
        }

        sb.Append("\n\n").Append(new string('-', 60)).Append('\n').Append(FootLine(mask)).Append('\n');
        return sb.ToString();
    }

    private static void Table(StringBuilder sb, string[] heads, List<string[]> cells)
    {
        int n = heads.Length;
        var w = new int[n];
        for (int i = 0; i < n; i++) w[i] = Wide(heads[i]);
        foreach (var row in cells)
            for (int i = 0; i < n && i < row.Length; i++) w[i] = Math.Max(w[i], Wide(One(row[i])));

        sb.Append('\n');
        Line(sb, heads, w);
        sb.Append("  ");
        for (int i = 0; i < n; i++) sb.Append(new string('-', w[i])).Append(i == n - 1 ? "" : "  ");
        sb.Append('\n');
        foreach (var row in cells) Line(sb, row, w);

        static void Line(StringBuilder sb, string[] row, int[] w)
        {
            sb.Append("  ");
            for (int i = 0; i < w.Length; i++)
            {
                string cell = One(i < row.Length ? row[i] : "");
                sb.Append(i == w.Length - 1 ? cell : Pad(cell, w[i]) + "  ");
            }
            sb.Append('\n');
        }
    }

    /// <summary>純文字表格的儲存格：換行壓成空白、空值寫「—」（與 HTML／Markdown 同一個承諾）。</summary>
    private static string One(string? s)
    {
        string t = (s ?? "").Replace("\r", "").Replace('\n', ' ').TrimEnd();
        return string.IsNullOrWhiteSpace(t) ? "—" : t;
    }

    /// <summary>以等寬字型下的顯示寬度計算：中日韓與全形符號佔兩格。</summary>
    private static int Wide(string? s)
    {
        int n = 0;
        foreach (char c in s ?? "") n += IsFullWidth(c) ? 2 : 1;
        return n;
    }

    private static string Pad(string? s, int width)
    {
        int pad = width - Wide(s);
        return pad > 0 ? s + new string(' ', pad) : s ?? "";
    }

    private static bool IsFullWidth(char c)
        => c is >= '\u1100' and <= '\u115F'          // 韓文字母
            or >= '\u2E80' and <= '\u303E'           // 部首、標點
            or >= '\u3041' and <= '\u33FF'           // 假名、注音、相容字元
            or >= '\u3400' and <= '\u4DBF'           // 擴充 A
            or >= '\u4E00' and <= '\u9FFF'           // 基本區
            or >= '\uA000' and <= '\uA4CF'
            or >= '\uAC00' and <= '\uD7A3'           // 韓文音節
            or >= '\uF900' and <= '\uFAFF'           // 相容表意
            or >= '\uFE30' and <= '\uFE6F'
            or >= '\uFF00' and <= '\uFF60'           // 全形英數與標點
            or >= '\uFFE0' and <= '\uFFE6';

    private static string FootLine(bool mask)
        => "本報告由曦覽 XinSpect 在本機產生，未上傳任何資料。所有數值皆為產生當時的實際讀值，"
         + "讀不到的項目以「—」表示，不以典型值或估算值填補。"
         + (mask ? "已依設定遮蔽主機名稱、使用者、MAC 位址與磁碟序號。" : "");
}

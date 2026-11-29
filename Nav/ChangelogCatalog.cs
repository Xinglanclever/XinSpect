// ⚠ 未編譯——需作者機驗證（dotnet build/test 命令見 patch-25.md）
// 完整替換檔：Nav/ChangelogCatalog.cs（patch-25，P0-14 之 4：v3.18 條目追加更正注記，
// 唯一改動＝L63 一筆 Items；Latest 版本字串不動，ChangelogTests 不受影響）
namespace XinSpect;

/// <summary>一個版本的更新紀錄：版號、日期、一句話總結，以及逐項改動。</summary>
public sealed class ChangeEntry
{
    /// <summary>版本字串（例如 <c>1.7.4</c>）；還沒有版本編號的階段就直接寫階段名。</summary>
    public string Version { get; init; } = "";

    /// <summary>發佈日期 <c>yyyy-MM-dd</c>。倉庫建立前的版本沒有可靠日期，留空。</summary>
    public string Date { get; init; } = "";

    /// <summary>一句話總結這一版做了什麼。</summary>
    public string Title { get; init; } = "";

    /// <summary>逐項改動；每一項都要對得上真的做過的事。</summary>
    public IReadOnlyList<string> Items { get; init; } = [];

    /// <summary>true＝進入版本控制之前的版本，只有階段層級的描述。</summary>
    public bool BeforeRepo { get; init; }

    /// <summary>版面上顯示的日期。沒有紀錄就如實說沒有，不留白也不編一個出來。</summary>
    public string DateText => Date.Length > 0 ? Date : "日期未留下紀錄";

    /// <summary>版面上的逐項改動：一個 TextBlock 一段，每行一個項目符號。</summary>
    public string ItemsText => string.Join("\n", Items.Select(i => "・" + i));
}

/// <summary>
/// 版本更新紀錄總表，由新到舊，顯示於「關於」頁。
/// <para>
/// <b>規矩：每次改版號，都要在最上面補一筆。</b><c>ChangelogTests</c> 會把最新一筆的版本字串
/// 和組件版本（<c>XinSpect.csproj</c> 的 <c>Version</c>）對比，漏寫就直接紅燈——這條規矩是使用者
/// 親自定下的，靠測試守住而不是靠記性。
/// </para>
/// <para>
/// 寫作原則與全站一致：<b>只寫真的做了的事</b>。1.2.0 之前的四個階段在倉庫建立（2026-08-27）
/// 之前，沒有留下逐項紀錄，就只寫到階段層級並標成 <see cref="ChangeEntry.BeforeRepo"/>，
/// 不為了排面好看去補一份想像出來的清單。
/// </para>
/// </summary>
public static class ChangelogCatalog
{
    /// <summary>最新一筆的版本字串（測試用：必須等於組件版本）。</summary>
    public static string Latest => Entries[0].Version;

    /// <summary>全部紀錄，新到舊。</summary>
    public static IReadOnlyList<ChangeEntry> Entries { get; } =
    [
        new ChangeEntry
        {
            Version = "3.36",
            Date = "2026-11-30",
            Title = "終端權限狀態、完整風扇盤點與新版操作手冊",
            Items =
            [
                "恢復 CLI／TUI 的 Administrator 身分與 WinRing0.sys 服務狀態摘要，新增 status／permissions／whoami／ring0 查詢。",
                "以程序 token 區分 SYSTEM、LOCAL SERVICE、NETWORK SERVICE、管理員及其他群組；分開呈現提升、啟用、停用及 deny-only 狀態。",
                "WinRing0 註冊與執行狀態由 SCM 唯讀查詢，不再顯示固定字串，也不把服務執行等同硬體存取成功。",
                "風扇盤點遞迴全部子硬體並保留 0 RPM／無讀值通道；完整感測器與裝置名稱可在窄終端展開。",
                "新增中英操作說明書 U0–U11、正文搜尋及 TUI 可選章節；保留原百科章號與附錄書籤。",
                "CLI 每次啟動預設繁體中文，F6 固定依繁體、簡體、English 循環；明確 --lang 與會話內切換繼續有效。",
                "補齊 Wi-Fi 清單摘要的英文模板；修正新版說明書與原百科間的章節邊界。",
                "TUI 持續標示測試階段，不保證功能完整；權限查詢不安裝驅動、不啟動服務、不修改權限。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.35",
            Date = "2026-11-29",
            Title = "三語 CLI／TUI 融合、鍵盤導航與徽章可讀性修正",
            Items =
            [
                "CLI 與 TUI 共用命令執行器、快取、歷史及安全設定；tui／cli 命令與 F2 可往返。",
                "TUI 的 help、book、pages 提供可選項目、焦點與返回提示；選單、說明及結果頁保留底部命令列。",
                "補全支援命令與常用參數、Tab 循環及 Shift+Tab 反向；保留普通 k 輸入、歷史草稿與 Unicode 游標邊界。",
                "F6 循環繁中、簡中與 English；命令用法頁本地化，切換時重新呈現離線說明而不重跑硬體命令。",
                "修正四頁桌面介面、狀態列及 CPU 拓撲的語言投影與窄版排版；保留原有資料繫結。",
                "英文模式採用 Gregorian、Julian、Hebrew／Byzantine Anno Mundi 與 Ussher Chronology 紀年名稱；希伯來曆仍按 civil day 顯示。",
                "修正瑞士及淺色主題下特殊型號徽章視窗的黑字，並驗證五種主題的文字對比。",
                "採集步驟逾時後撤銷結果發布權，防止晚到資料污染共享結果；不宣稱已取消底層 I/O。",
                "修正 Driver Store 失敗分類、感測記錄背景寫入、WriteGate 丟棄計數、導航重入與 MMIO 讀取範圍檢查。",
                "中文部署器改以獨立 XinSpect部署器.exe 提供；進度列、速度與剩餘時間檢查維持在建置流程。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.34",
            Date = "2026-11-28",
            Title = "硬體工具整合與多語介面修正",
            Items =
            [
                "感測器使用共用觀測資料、來源與新鮮狀態，並加入統計、可選 CSV 記錄、自訂警示與感測器面板。失敗讀取不會用舊數值代替。",
                "新增記憶體控制器來源資訊、CPU 封裝功率唯讀診斷、Raw Input 滑鼠事件取樣與可取消的磁碟空間分析。",
                "Driver Store 提供盤點與手動匯出，匯出檔案並附 SHA-256 校驗；不安裝、刪除或還原驅動程式。",
                "修正繁體、簡體與英語在視窗、動態訊息與繪圖的更新與保留邏輯；系統原始文字、路徑、識別碼與未知訊息仍保留原值。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.33",
            Date = "2026-11-22",
            Title = "貓貓語、即時監控與雙語部署器",
            Items =
            [
                "貓貓語可在所有桌面主題使用，並記住語言選擇。移除貓貓世界／吉米國主題。",
                "修正貓咪確認按「那算了吧」後反覆彈出。選擇「我就是要你幹」會顯示繁體「嘶——！」或簡體「哈——！」；既有硬體風險確認仍保留。",
                "移除五行圖旁的兩張 GIF，保留透明底插畫與「這不是我的貓」的靜態圖片切換。",
                "關於頁的 AI 協力貢獻表可摺疊，顯示「據作者統計所排名」、「自然人類」與「由人類和多個 AI 模型協力完成」，並新增 XinSpect CLI 入口。",
                "移除桌面工具列的強控台按鈕；設定中的主題叫「瑞士現代主義平面設計」，只有東方之星極限版的頁首副標題顯示 Ultra，並移除文字模糊。",
                "核心訪問後端移至設定頂部。首次啟動可選自動、僅沙箱或允許 WinRing0；此選擇適用於核心後端宿主管理的讀取路徑。",
                "共用路由可使用已安裝的 PawnIO 在 Windows x64 Intel 平台唯讀白名單 MSR。驅動就緒卡顯示試讀結果與 WinRing0 未開啟的原因。",
                "CPU、GPU 與 DIMM 頁頂部新增手動重新擷取。CPU 頁分別標出即時套件功率感測資料和 RAPL 驗證狀態，缺讀值時保留空值。",
                "CLI 的 top 新增 GPU 溫度、使用率、顯存用量，以及系統記憶體使用率和用量；欄寬按終端顯示字寬計算，較窄時換行，無可用讀數時顯示破折號。",
                "CLI 被動監控顯示 CPU 封裝功率的來源和驗證狀態；未驗證的感測器讀值不計入已驗證歷史。",
                "CLI 空提示符按 K 在英文與簡體中文之間往返，介面及快捷鍵說明均有提示；lang 的繁簡短參數為 zh-T／zh-S。",
                "CLI 預設迎賓保留旋轉地球和 Global Village；狀態列第一行顯示 WinRing0.sys，下一行保留分隔線。",
                "部署器提供 XinSpectDeploy.exe（英文）與 XinSpect部署器.exe（預設繁體中文、按 K 切換簡體中文），選單可用 ~ 返回上一層；成品上限為 128 KB。",
                "部署器拿不到官方檔案校驗值時，Y 只下載到獨立資料夾，N 結束，K 返回；如果實際下載與校驗值不符，仍會拒絕該檔案。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.32",
            Date = "2026-11-21",
            Title = "百科下載與桌面部署功能更新",
            Items =
            [
                "Desktop 百科改為按鈕下載，校驗官方 SHA-256 後快取供離線閱讀；CLI 仍自包含百科。",
                "部署器支援 A／B、AC／BC 與 C：C 僅下載百科，百科另做 HTML 與 SHA-256 驗證。",
                "關於頁加入供應商與型號名次，新增 ChatGPT 6 Astra、ChatGPT 6.1 Sol；名次不代表實際 Token 數量。",
                "移除歷史型號功能，監控規劃移至工具箱並標註日文／韓文翻譯未完成。",
                "拜神乖度改用可解析的近期 Minidump，資料不足時保留未知；修正群島名稱與地理說明。",
                "藍色中隊改為外部橋接下載並標註未完工，修正圓環儀表縮放；後端切換只呈現已接入範圍。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.31",
            Date = "2026-11-18",
            Title = "特別版：CLI 記憶體來源與 PCIe ECAM 邊界硬化",
            Items =
            [
                "CLI 共用記憶體採集與發布路徑；WMI 設定速率保留來源與可用狀態，不冒充即時時序或控制器實測。",
                "修正 ECAM 掃描 bus 255 回繞、完整 4KB 位址邊界與短讀處理；畸形 AER 能力回報讀取錯誤並保留先前結果。",
                "DIMM 身份僅在唯一有效序號或已確認共同 locator 範圍時配對；WMI 與 AI 記憶體描述保留來源及未知狀態。",
                "本版全套回歸與硬體實機矩陣結果以發佈驗證記錄為準。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.30",
            Date = "2026-11-16",
            Title = "來源更清楚，量測更可靠",
            Items =
            [
                "WMI 硬體類補遺與官方清單對帳：四類 provider 資料、86 類盤點及 22 類直接查詢分開標示。",
                "SMART Intel/Solidigm 與 HGST 屬性按已核完整型號解讀；未核 OEM、協定或單位保留未知。",
                "修正時鐘回撥、NVMe 查詢封包與描述子驗證、SAS／Storage Spaces 協定路由及來源截止判定。",
                "磁碟唯讀掃描接上桌面與 CLI：可取消、四種塊尺、限定範圍及可選重讀；仍待實機矩陣驗證。",
                "修正 Core Temp 每 CPU 核心數、TjMax 索引與華氏單位；熱力圖備援先收 TjMax 再換算差值，拒絕歧義核心映射。",
                "新增 Core Temp／LHM 核心溫度候選差異展示；來源更新時間與實體核心對應未經實機驗證，不作精度認證。",
                "AI 暫時性 HTTP 錯誤支援首次請求後最多 10 次重試；保留取消、退避與串流輸出後不重試。",
                "新增工程憲法與代理必讀入口：深度、真實、安全、來源追溯及精確定義成為接手要求。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.29",
            Date = "2026-11-16",
            Title = "時序更精確，硬體掃描更可靠",
            Items =
            [
                "修正 EDID established timing 位址與 Apple 1152x870 模式，新增 EDID 時序解碼，完整 DTD 才匹配 DMT。",
                "CTA-861 基本塊與擴充塊加入 checksum 診斷；不完整資料標示 Unknown，保留已驗證的部分宣告。",
                "BCD 錯誤出口碼、缺少物件、badmemorylist 來源與 truncatememory 單位修正；OS 與韌體讀取各用正確命名空間。",
                "SPD 掃描逾時保留已完成模組；自訂工具 URL 與 EXE 參數身份避免誤合併。",
                "修正 XsRegProbe 重疊緩衝區覆寫請求地址，並讓磁碟探測不受共享執行緒集區飽和影響。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.28",
            Date = "2026-11-14",
            Title = "內建工具箱擴充與 Agent 唯讀橋接",
            Items =
            [
                "v3.27 修正併入：SPD 掃描支援取消與 30 秒逾時取消；啟動先呈現 Windows SMBIOS/WMI 記憶體資料，SPD 逾時後總覽回到 WMI 值。",
                "工具箱擴充：完整保留全部內建項目；使用者可新增、編輯、移除自訂 EXE 與 HTTP/HTTPS 網址，獨立保存。",
                "工具去重：相同正規化路徑與參數或相同網址合併為別名；相同程式的不同參數保留為不同動作；EXE 參數逐項傳遞並於啟動前明示權限風險。",
                "Agent 橋接：新增 protocol v1 capabilities、collect_snapshot、get_fact、verify_snapshot；輸出沿用 HardwareSnapshot schema v1，敏感值預設遮蔽。",
                "能力邊界：橋接目前只涵蓋既有 CLI evidence 與儲存可靠性資料，不宣稱完整桌面硬體快照；不嵌入 Agent 主程式，也不提供硬體變更命令。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.27",
            Date = "2026-11-12",
            Title = "記憶體 WMI 即時回退與 SPD 逾時修正",
            Items =
            [
                "記憶體畫面先顯示 Windows SMBIOS/WMI 提供的設定速率與來源，不再等 SPD 直讀結束才更新；第一級進階診斷關閉時也顯示明確的 WMI 狀態，不留「讀取中…」。",
                "SPD 掃描加入 30 秒逾時及可取消的位元組／匯流排邊界；取消時復位 SPD 頁並釋放 SMBus，超時保留 WMI 回退並列出原因。",
                "新增 WMI 即時回退與取消後釋放匯流排回歸測試。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.26",
            Date = "2026-11-12",
            Title = "DIMM SPD 與核心映射修正、審計口徑核實",
            Items =
            [
                "XsRegProbe：MMIO 映射改用 PAGE_READONLY | PAGE_NOCACHE，補頁面保護旗標回歸測試；修正三語文件的突變分數、目錄鍵與內部審計口徑。",
                "BlueSquadron 原型：修正核心連結庫、裝置 GUID 型別與安全字串格式化，完成本機編譯；未封裝、未簽章、未載入驗證。",
                "iMC 尋址：用 Windows PnP 列舉目標 PCI function，取代逐一探測 65,536 個 BDF，縮短 HEDT／伺服器平台的 SPD 匯流排定位時間。",
                "DDR5 偵測：檢查 0x50–0x57 全部標準 hub 位址；DDR5 不再依賴 DDR4 專用切頁器，0x51–0x57 的模組可正常讀取。",
                "來源透明：記錄原生 SPD 讀取耗時、逐匯流排失敗與部分成功；畫面明確區分 SMBIOS/WMI 清單、SPD 直讀和 CPU-Z 回退。",
                "精度：保留完整 SPD 雙讀比對；新增 PCI 位置解碼、DDR5 非 0x50 位址及失敗原因顯示回歸驗證。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.25",
            Date = "2026-11-11",
            Title = "雙級安全模式與平台靶向深測",
            Items =
            [
                "平台靶向：Deep Bench 增加 MSDT、HEDT、MODT 與伺服器／工作站套件；依 CPU 型號、腳座及主機板線索提出建議，使用者手選後不覆寫。Quick／Full 調整被選測項工作量，平台套件決定測項範圍。",
                "舊平台識別：補入 X58／X79／X99／X299、C602／C612／C621／C422、W790、EPYC SP3／SP5 與 WRX80／WRX90 參考資料，並以完整代碼邊界比對避免型號後綴誤命中。",
                "Socket 精準度：區分 LGA1366、LGA2011 v1／v3、SP3、SP5 與 Threadripper TR4／sTRX4；WMI 只回報 LGA2011 時標示版本未明。X58 分開呈現外接 IOH／南橋，不再當成 CPU 整合 Root Complex。",
                "能力敘述：記憶體通道、ECC、PCIe、NUMA 與插槽能力按 CPU SKU／主機板／BIOS 判定；不以晶片組型號冒充實際配置。",
                "雙級安全模式：兩個開關預設關閉；第一級開啟深度唯讀盤點與 CPU／DRAM 負載，第二級需第一級先開，才允許暫存器／SMBus／PCI／GPU／CPU 硬體寫入與合成威脅測試；改從 WinRing0 寫入入口執行時攔截。",
                "啟動 CPU 降載：預設不啟動 CPU-Z／深度硬體盤點與環境自檢；安全態勢改為開啟安全頁才掃描。第一級啟用後才啟動深度盤點，關閉時取消可取消的盤點；感測器建構不再重複掃描硬體樹。",
                "DRAM 完整性：新增最多 16 MiB 程序私有陣列圖樣往返測項，支援取消；不碰實體位址、不注入 ECC 錯誤，也不冒稱 MemTest。",
                "合成威脅測試：以固定 BYOVD 樣本驗證安全評分器的基線與 Critical 判定，不讀寫實際威脅狀態。",
                "回歸：新增平台代碼、Socket 歧義、目標套件映射、自動建議、雙級閘門、合成情境與 DRAM 圖樣讀回測試；更新深測目錄至 44 項。",
                "繁簡轉換：桌面與 CLI 共用 OpenCC 台灣詞組配置及產品術語表；Big5 原始位元組僅在輸入邊界嚴格解碼，CLI 的 char/span 輸出不再漏轉。",
                "EC 安全盤點：新增 Windows PnP ACPI\\PNP0C09 存在性線索，與 ECDT 分開報告；不直接讀寫 EC 埠或 EC RAM。ECC 能力與 WHEA 記錄仍分來源呈現。",
                "CLI 對齊：加入兩級安全設定、平台靶向 Deep Bench、EC／ME／晶片組／ECC 查詢；互動與直接命令皆可用，深測支援含空格的暫存路徑且須帶 --confirm，settings 輸出遮蔽金鑰、密碼與 token。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.24",
            Date = "2026-11-10",
            Title = "降低即時監控開銷與修正流量基準",
            Items =
            [
                "即時監控：網卡流量維持每秒即時統計，介面與 IP 組態改由網路變更事件失效、每 30 秒補查；移除每秒完整列舉的 CPU 開銷，退出時解除事件訂閱。",
                "流量準確度：首讀失敗後重新建立基準，計數器重設不產生尖峰；斷線清除舊速率，重接及新介面由新基準開始。",
                "歷史回放：慢查詢尚未結束時略過自動心跳，避免兩秒計時器反覆讓結果過期，造成持續重查卻不更新畫面。",
                "CPU 與 DRAM：同義欄位優先採核心感測／CPUID／SPD 原生資料，其次 WMI，最後由 CPU-Z 補缺；原生資訊先顯示，外部報告不得整批覆蓋。SPD JEDEC 基準與目前運行時序分開，稽核不再把基準誤標成 CPU-Z 現況。",
                "CPU 識別：CPUID leaf 1A 的 P／E 核類型改讀 EAX[31:24]，原生型號保留完整低 24 位；family 6 model 4F 更正為 Broadwell-E／EP。",
                "工程驗證：修正每週 CI 漏建測試與按名稱終止行程，使用隔離輸出與唯讀健檢；新增六項網路回歸案例，提供同機 45 秒前後量測紀錄。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.23",
            Date = "2026-11-10",
            Title = "硬體解碼與證據準確度修復",
            Items =
            [
                "硬體解碼：修正 SMBIOS 記憶體 ECC、DIMM 類型、容量與擴充速率、CPU 核心與執行緒、快取、UUID、機箱列舉及 BIOS 開機欄位；校正 Type 39 電源、Type 41 裝置與 Type 43 TPM 佈局及特性，撤回虛構的 TPM 啟用與擁有者狀態。",
                "溫度與散熱：改讀 Type 27 冷卻裝置，修正狀態、負溫度與未知值；標稱轉速及溫度界限不再冒充即時讀值；NVMe WCTEMP 由 Kelvin 轉攝氏後比較，修正 APST 位界與 generic 狀態碼。",
                "容量與證據：支援 ATA 4Kn 邏輯磁區，撤回僅憑 IDENTIFY／OS 容量差異確認 HPA，以及把機箱安全狀態當拆機紀錄的判斷；SMART 門檻或有效 normalized 屬性缺失時不再假報零失敗，電源部分功率不再冒充完整合計。",
                "資產與快照：唯一識別需要序號、資產標籤或有效 UUID；敏感識別資料預設遮蔽，顯示文字不再自動變成數值證據。",
                "企業基準與判讀：拒絕重複 JSON 與非 P-256 金鑰，尚未生效、遮蔽或鍵不符的證據不評為符合；重複事實鍵不再中斷知識包合規載入，有歧義的證據不評為符合；修正頻寬飽和及無效更新標籤判斷。",
                "驗證與發佈：補充規格欄位與邊界回歸案例，完整 7,966 項通過；同步 CLI 版本、三語下載資訊與離線百科，修正 book 部號偏移與第 0 部無法讀取。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.22",
            Date = "2026-11-10",
            Title = "企業離線基準與硬體來源契約",
            Items =
            [
                "企業離線基準套件：ECDSA P-256 簽章、預先信任公鑰、嚴格 UTF-8 與大小上限；端點先驗簽再讀快照，結果分為 Satisfied、NotSatisfied 與 Unverifiable，不輸出硬體值。",
                "CLI 企業基準流程：管理端以 stdin 密碼簽署政策，端點以 --trusted-key 評估快照；退出碼、輸入覆寫防護與敏感值界線納入測試。",
                "硬體來源契約：新增來源 descriptor、權限需求、逾時／取消能力與每來源執行結果；缺報鍵保持 Unknown，例外與逾時明確標為 ReadError，衝突來源不投票也不合併。",
                "CLI 在地化：支援繁體／簡體語言選項；JSON、SARIF、JUnit、CEF 與 OTel 等機器輸出保持跨語系穩定。",
                "可靠性修正：同步裝置探測改用 LongRunning 執行緒，來源取消可立即中斷等待，來源描述欄位與敏感度由契約守住，Unknown 事實可安全往返快照。",
                "驗證與文件：完整回歸 7,949 passed / 0 failed / 0 skipped；README、百科、內嵌 HTML 與下載矩陣同步更新。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.21",
            Date = "2026-11-09",
            Title = "深審第二批修正版：第三輪掃掠 15 補丁落地＋審計清單收口＋卷宗合併",
            Items =
            [
                "第三輪掃掠 15 補丁（patch-29~43）全套落地：ADS 真掃描（FindFirstStreamW 三態）、DL-005 改收真命令列（Win32_Process）、裸名執行檔 CWD 植入面家族收口（12 處 7 檔）、假零群四項、同步 ReadToEnd 死鎖面接 ProcessRunner、ThreadMigration 位移驗證三態、y-cruncher 雜湊釘選、NPcap 大小寫、ServerRole 語意與 handle、SecretProtector 空 b64、SelfTelemetry 環形上限。",
                "審計清單其餘真修：P3-11（AI 網路 45 秒預算＋附件 20/5 MB 上限＋OCR stderr 排空＋120 秒砍樹）、P3-19（驅動 unload 路徑）、P3-20（rebuildbcd 前 bcdedit /export 備份）、P4-4（MDTS 全位元／48-bit 最大 LBA／通電時間 0 語意如實）、P4-8（AMD 溫度窗放行 ≤0°C）、P4-12／14／18／19／22／23／24／26／29／36（CLI 與文檔批）、N2（KernelBackendHost 模式切換改退役延遲釋放——在途 guard 保護）、N3（DriverReadyService 真跑一次 MSR 0x1B 試讀，宣稱從此有實據）。",
                "合併修復：v3.20 輪的 P0-4（patch-24-preview 13 個修改點）在 38 補丁樹重新落地，與作者的 P3-11 在 AiService 做三方合併（遮蔽守門＋通知三通道＋附件上限並存）；CLI 深審修復（--elevate 清參進 REPL／compliance 位置參數／管線退出碼三態＋致命回 2／--repair-ring0 查退出碼／ipc 斷線重建＋退出收尾）重新套用；CleanupService 逐檔年齡門檻、時間軸 500 上限、InvariantCulture 時間解析、BaselineStore .bak 金鑰種子、SecurityPosture「未評估」、DnsService 950 編碼、worker.js CORS 等接縫全部重落地。",
                "§3.3 殘留清倉：安裝器門禁 26→32KB 且 BUILD-OK 訊息對齊（R4）、ProtectedData 顯式 PackageReference＋第三方聲明入列、BootOrderReader 的 bcdedit 改 System32 絕對路徑（patch-09 同族收口）、UserAgent 版號跟樹走（3.18→3.21，R2 裁定）、五檔「⚠ 未編譯」headers 解除（建置與全套測試已驗證）、patch-02 Overlapped64 佈局釘死測試入 Tests/、patch-38 實機探針歸位 XsRegProbe/Verifier。",
                "作者方 MediaFoundation P3-9 試改回退：vtable 槽位自檢在實機把最小编碼測試打掛（MFCreateSinkWriterFromURL E_INVALIDARG）——P3-9 維持「需實機定性」原判，不帶未驗證變更出貨。",
                "文檔與修正版：三份 README 下載表對齊 v3.21 實發資產、.github 四檔補回（打包工具再次吞掉 dot-目錄）、REPORT 歸屬注記（審計 T2）、TestSuiteBaseline 7,905→7,906（加入 CLI 單線守門）、指令書 42 條維持。",
                "驗證：全套測試 7,906 passed / 0 failed / 0 skipped；CLI 四種單檔變體建置綠，xsc 單線守門測試通過。",
                "xsc 修正版：輸入提示區移除上邊長線，只保留提交後的一條分隔線，避免書籍內容與指令提示間出現雙長線。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.20",
            Date = "2026-11-08",
            Title = "修復建置＋全庫深審：三處建置復通、P0-4 補齊、CLI／桌面／服務層 30+ 修復",
            Items =
            [
                "修復建置輪：Bridge（SdkIntegrity 的 net48 wintrust interop＋十六進位等價實作）、BlueSquadronBridge 的 IommuProbe Compile Link 補回、DriverReadyService 的 Severity.Neutral 歸位——三處建置全斷復通，本體與兩座橋 Debug／Release 內嵌鏈全綠。",
                "repair-pack 缺口補齊：patch-01 的 changelog 更正注記入檔、patch-10 的 Bridge 四點事件接線（基線完整性三態上報真通）、patch-24-preview（P0-4）整套 13 個修改點落實（✓ 已送出遮蔽標記、零彈窗三通道告知、SharedFree 如實禁用、3 條守門測試）、BS_DRIVER_CAPS「84 位元組」探針勘誤（實際 48 位元組、ActiveCpus@44）。",
                "全庫深審（CLI／桌面／服務層三路並行）發現並修復 30+ 項。CLI：--elevate 提權實例清參進 REPL（原版永遠「未知引數」exit 1）、compliance 位置參數格式真的支援（原被靜默忽略輸出 JSON）、管線退出碼三態入帳（指令例外與 RunCli 回傳值原來全盲，失敗照樣 exit 0）、--repair-ring0 查 sc.exe 退出碼如實回報（失敗不再印成功）。",
                "服務層：CleanupService 刪除改逐檔年齡門檻（舊目錄裡的新檔不再被整鍋帶走，掃描與刪除同一把尺）、BlueSquadron 威脅時間軸 500 筆上限＋InvariantCulture 時間解析（解析失敗標「時間待校」，不再拿「現在」冒充事件時間）、AiService 代理預覽暫停狀態如實（不再照報「完成」）、BaselineStore 金鑰缺失時 .bak 還原路徑修通、SecurityPosture WMI 失敗改「未評估」不再記成乾淨、IBRS 缺列不再誤判「緩解未啟用」。",
                "桌面：CleanupView 清理按鈕 try/finally（清理半途失敗不再永久卡死）、磁碟清單採集移出 UI 執行緒（對齊自家 P3-5 鐵律）、關守護進程不再凍結 UI 最多 3 秒、退出收尾補 BlueSquadron.Dispose、SandboxOnly 修復指引如實（改指手動編輯設定檔——設定頁尚無該入口）。",
                "中轉與網路：worker.js 的 CORS 白名單收進 cors() 本體（非白名單來源不再拿到 ACAO）；DnsService 的 flushdns 失敗如實回報、netsh 輸出改 950 編碼（中文環境不再亂碼）。",
                "文檔與守門：TestSuiteBaseline 7,884→7,897（交付樹實數 7,894＋P0-4 補入 3 條）、README／百科現在式數字全部對齊實況、.github（CI 工作流程／issue 模板／PR 範本）依守門契約重建、指令書補 mascot／refresh 條目（39→42）、xsc 管線模式 spinner 不再汙染重導輸出。",
                "驗證：dotnet test 全套 7,897 passed / 0 failed / 0 skipped（Debug）；Release 內嵌鏈建置綠。實機項（WDK 驅動編譯、testsigning、HVCI 情境）維持補丁自述的界線如實申報。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.18",
            Date = "2026-11-07",
            Title = "審計落實版：116 條修復＋功耗誠實閘門＋按需提權",
            Items =
            [
                "全庫逐行外部審查（約 57,000 行、116 條發現）完成並落實修復：P0 的 sc.exe delete 改唯讀診斷＋顯式 --repair-ring0、AI 代理工具結果過遮蔽、送出預覽涵蓋代理逐輪、進度條誠實中斷列、top Ctrl+C 真可停、管線退出碼三態、OutputEncoding/剪貼簿/Spinner 包 try、D3D11 vtable slot、OVERLAPPED hEvent 偏移 24、EfiSigList 溢出邊界、SMART 改 normalized 現值評門檻、bcdedit 絕對路徑＋DEP fail-open 改 Unknown、DNS 介面名稱 SafeName 全面封口、超頻寫入 await＋嚴格解析（U32/Dbl 轉可空不靜默歸零）。",
                "功耗誠實閘門 RaplEnergyGate：基準窗→負載窗→能量計響應自證，Skylake-X「滿載 1.2W」類壞計數器不再冒充瓦數——CLI 三態呈現、GUI SensorService.CpuPowerW 首讀自證未過回 null，歷史與瓶頸分析不再吃進假功耗。",
                "提權改按需會話：主程式改 asInvoker（最小特權——WebView2、AI 不吃管理員令牌），需要 ring0 時 --enable-deep-access 自我提權一次（UAC 取消 1223 如實處理）；XsRegProbe SDDL 開 Users 唯讀，服務常駐後免提權直讀 MSR；非提權啟動的降級路徑完成首次煙霧測試（存活／視窗／寫入／零崩潰）。",
                "xsc 終端機八項修復：facts 快取可刷新（--refresh／refresh 指令）、Tab 補全清單改由指令書推導＋守門釘住、compliance 旗標可轉發（--out 不再被腳槍吃掉）、管線模式退出碼三態（批次可偵測失敗）、ipc 會話快取（連續指令不再十次冷啟動）、History 有上限有去重、RunCli 快取復用、補全清單守門測試上線。",
                "WMI 互堵治理：EvidenceCollection.Measure 每步專用執行緒＋60 秒步級看門狗（XINSPECT_STEP_BUDGET_MS 可調）——單一採集點卡核心不再拖死整條鏈，實測三度復發的僵屍互堵止血。",
                "內核後端鏈入庫：IKernelBackend 介面＋KernelCapability 旗標＋KernelTrustTier 三級＋KernelBackendSelector 能力路由（Auto／SandboxOnly／UniversalAllowed 三模式、逐能力快取），PawnIO／WinRing0／XsRegProbe 以自證證據決定歸隊。",
                "BlueSquadron 驅動 Phase 2：映像載入回呼丟工作項以 BCrypt SHA-256 比對封鎖清單→Critical 事件、登錄檔回呼以 CmCallbackGetKeyObjectIDEx（五參數）比對敏感前綴→Warning 事件；MsrSnapshot 整檔重寫（per-CPU 基線＋KeSetTargetProcessorDpc 釘核＋KeFlushQueuedDpcs 卸載安全）。",
                "更正注記（changelog 連鎖錯誤，2026-11-07 第二輪審查 P0-12/13/14）：上一條「BlueSquadron 驅動 Phase 2」與本輪 Bridge 相關條目的宣稱超出當時代碼——(1) 驅動四個回呼註冊失敗只 DbgPrint，部分失敗被 STATUS_SUCCESS 掩蓋、能力面完全不可見；(2) Bridge 的 setPolicy「block」回 ok:true 但全程沒有任何執行路徑會阻止活動；(3) ETW 的漏洞驅動比對只有 5 條硬編碼雜湊，不是微軟建議封鎖清單全量。三項差距本輪如實化：能力以 IOCTL_BS_GET_CAPS（Magic＋IoctlVersion＋FeatureMask＋DriverEntry 六步原始 NTSTATUS＋MSR 快照活體健康）申報並進驅動就緒狀態卡（「部分就緒」如實顯示）；封鎖清單全量載入、缺檔或解析失敗退回 5 條後備並標「降級模式」進時間軸；「block」回應帶 implemented:false 與「Phase 1 僅偵測；阻擋需 Phase 2」說明，status 逐防線回 modeImplemented。已發佈歷史條目不改寫，差距留在此注記裡。",
                "更正第 267 輪寫進永久紀錄的格號誤診：ClearRenderTargetView 的 vtable 格號是 50，不是該輪釘死的 49——49 是 CopyStructureCount（d3d11.h 權威序：CopyResource=47、UpdateSubresource=48、CopyStructureCount=49、ClearRenderTargetView=50、ClearUnorderedAccessViewUint=51），以 (rtv, color) 形狀呼叫同樣會誤解參考而 0xC0000005，該輪實機觀察到的 clear 路徑崩潰與格號 50 無關（假陽性回退）。沿用『留著原本的錯誤紀錄並標明，不改寫已發佈歷史』的慣例：2.88 的原始記載保持原樣，格號以本注記回復；DeepBenchReviewFixTests（C2b）與 ReviewFixProbes 的釘死斷言同步反向——49 不得出現、50 必須以命名常量出現。",
                "排程全套回歸上線：GitHub Actions full-regression 每週六 self-hosted runner 執行（前置僵屍進程健檢、紅燈自動開 issue、permissions issues:write 已補），runner xinpect-dev-machine 已註冊（LocalSystem 服務）——「本機自覺」變成「有紀錄的定期驗證」。",
                "發佈完整性回復：SHA256SUMS.txt 回到發佈矩陣（逐資產實算、檔頭寫明防傳輸損毀的界線），v3.17 Release 已補上九資產對帳。",
                "README 換成「修正版」：116 條審查申報＋逐條修復狀態表＋規模表重算（全站 C# 檔 1,587／服務檔 673／CLI 指令 40／內核組件 4）；87 萬字百科底稿、兩份審查報告與 104 萬字總藍圖入庫 docs/，守門測試全部跟隨搬遷（文檔守門子集 427/427 綠）。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.17",
            Date = "2026-11-05",
            Title = "終端機定稿：Claude Code 式界面、永不崩 REPL、百科嵌入",
            Items =
            [
                "輸入框改為 Claude Code 式：兩條全寬長線夾住輸入行，狀態行移到輸入欄下方右對齊。",
                "右下角新增狀態行：● 權限（SYSTEM／administrator／標準，真實偵測目前身分）· ring0 驅動註冊狀態（登錄檔查 WinRing0／XsRegProbe 服務機碼，查無如實標未註冊）。",
                "歡迎框左欄填補 Welcome back!（英文問候）與 Ready when you are.，英文行縮短不再被中欄截斷。",
                "大字 XINSPECT 改 ANSI Shadow 圓角雙線體（字距隨框寬自適應），右下標註 by: xinglanclever。",
                "REPL 永不崩：主迴圈與輸入按鍵迴圈全部 try/catch，任何控制台 IO／句柄例外攔下顯示後繼續——使用者絕不被踢回 cmd 提示符。",
                "即時 resize 重繪：拖動視窗邊緣，整個界面跟著新寬度重排（會清掉捲動歷史，Claude Code 同款取捨）。",
                "框線系統性重構：BoxTop／BoxBot／BoxRow／BoxTwoCol 通用 helpers，角與右框線一律 CHA 絕對定位——全形字寬度計算誤差從源頭根除。",
                "新增 book 指令：整本百科（15 部 362 節）離線嵌入，目錄→部→節→全文＋關鍵字搜節；help 升級分類指令書＋help <指令> 單頁詳解。",
                "採集 spinner：破曉序列 ∙∘○◎☼＋14 個繁中採集動詞、掃描進度條＋計時＋真實 CPU 負載示波器線。",
                "更名 XinSpectConsole.exe（全名上傳）。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.16",
            Date = "2026-11-04",
            Title = "強控台指令控制台＋rf.* 帶外事實域＋主題記憶修正",
            Items =
            [
                "Redfish 離線目錄升格為事實：--redfish 輸出帶 facts 欄，新增 rf.boundary／rf.summary／rf.power.consumed／rf.bundle.warnings 四把靜態鍵與 rf.item. 動態家族；信任等級一律 Reported（值是 BMC 自我宣告），覆蓋申報以明文理由豁免、已檢視基線 444→448。",
                "新增「強控台 Power Console」視窗：主介面按鈕進入（匯出報告旁），瑞士工業風工程檢視——01 即時遙測（主 VM 同源現值，缺值顯示「—」不補 0）、02 Ring0 唯讀（全匯流排 PCI 掃描＋16×16 設定空間 hex dump＋MSR RDMSR，不引用任何 Write 通路）、04 Bridge IPC 終端機（走主程式既有引擎，真 JSON 進出）、05 部署授權（當場計算本機執行檔 SHA-256）。",
                "強控台支援指令行操作：help／pci scan／msr <索引>／ipc <指令>／hash／theme／clear／exit，↑↓ 切命令歷史與節區、Ctrl+1–5 直接跳節區、Esc 關窗；入口按鈕在「匯出報告」旁。",
                "關於頁順序調整：意見反饋 → 留言建議 → 第三方授權 → 鍵盤快捷鍵 → 免責聲明。",
                "WmiGuard 探針改用 LongRunning 專用執行緒：系統滿載時「快速失敗」不再被誤報成「WMI 無回應」（滿載測試改用有界 Sleep，避免事件 Dispose 後的遲到集區工帶走測試行程）。",
                "測試基線 7,882；完整套件 7,882 passed, 0 failed（本機 NVMe 卡死 1 條硬體限時測試照舊排除，未被跳過或改寫）。",
                "本版沒有新增硬體寫入、沒有常駐、沒有主動連網；強控台與 rf.* 都只讀不寫。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.15",
            Date = "2026-11-03",
            Title = "主題記憶修正＋離線 Redfish 目錄＋迷你 HUD 重新喚醒",
            Items =
            [
                "修掉「換了主題、關掉重開又變回深色」：外觀偏好原本只認得淺色與極限版，瑞士版（含深色瑞士）存得進去卻讀不回來，現在改成直接解析主題列舉並確認值在定義內，舊檔或手改的值只回到預設、不會讓啟動失敗。",
                "設定頁一打開不再把已存的深色瑞士洗成淺色瑞士：下拉選單只有四個索引，建構時指派 SelectedIndex 會觸發選變事件並經由 ThemeIndex 的 setter 覆寫，現在載入期間不做回寫。",
                "新增 `--redfish <目錄>`：讀取已匯出到本機的 Redfish 目錄樹，輸出 BMC 管理器、機箱、系統、電源供應器、風扇與溫度的唯讀摘要；沒有任何 HTTP 用戶端，外部 `@odata.id` 與路徑穿越一律拒絕並記警告，缺少的集合不補 0。",
                "`--redfish` 的退出碼：0＝至少讀到一個管理器／機箱／系統、2＝目錄裡沒有可讀資源、1＝參數或致命錯誤；headless 模式目錄因此從 15 增為 16。",
                "主介面在「匯出報告」旁邊加上醒目的「迷你 HUD」按鈕；原本小窗被 Alt+F4 或工作列關掉之後就喚不回來，因為已關閉的 WPF Window 不能再 Show()，現在關閉後會重建一個，位置仍由設定還原。",
                "關於頁重新排序：第三方授權 → 意見反饋 → 留言建議 → 鍵盤快捷鍵 → 免責聲明；鍵盤快捷鍵跟著意見反饋一起，不再隔在授權前面。",
                "「五族共和」五行陣改為使用者指定的型號分組：三個 Claude Opus 合併到頂端一節、ChatGPT 下補 ChatGPT 6.1 Treea、Gemini 一節填 Gemini 3.8 Flash 與 Gemini 4 Argon、預留一格「待定」、DeepSeek／GLM 5.3 Flash／GLM 5.3／Qwen 3.8 Flash 併成一節並把行數上限放寬到 4 行。",
                "本版沒有新增硬體寫入、沒有常駐、沒有主動連網；Redfish 只讀本機檔案，主題修正只動偏好讀寫。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.14",
            Date = "2026-11-03",
            Title = "企業證據出口：合規、Merkle、推測、CI／SIEM 與族群基線",
            Items =
            [
                "新增 `--compliance`：把既有事實對到 NIST SP 800-147／155／193 與 MITRE ATT&CK；缺資料一律 Unverifiable，不因「沒看到問題」而變成通過。",
                "新增 `--merkle`：對穩定的白名單事實建 SHA-256 Merkle 樹，排除敏感／非 Present／易變鍵；輸出只含鍵與葉雜湊，不含事實值。",
                "新增 `--speculation`：七項 `infer.*` 推測，同時帶鍵名前綴、值前綴「【推測】」與 Speculative 信任等級；明列信心、依據鍵與限制，且不進合規判定與 Merkle。",
                "`--compliance` 新增 `--format sarif|junit|cef|otel`：SARIF 2.1.0、JUnit XML、逐行 CEF 與 OTLP/JSON logs；Unverifiable 在四種格式都不會顯示為綠色。",
                "新增 `--compliance-diff`：比較兩份既有合規 JSON，Satisfied／Mitigated 變成其他（含 Unverifiable）標為退步；只讀檔、不重新收集。",
                "新增 `--fleet`：只讀本機快照目錄，彙總同型號族群的 `fleet.*` 基線；不上傳、不跨機傳輸，沒有可比的第二台時回退出碼 2。",
                "AER 增加 Root Port 第一錯誤來源（Error Source Identification），並在事實文字明寫「唯讀；本工具未清除 RW1CS 旗標」。",
                "事實鍵目錄新增 7 把 `infer.*`，公開 schema 的信任等級補上 Speculative；推測層與合規／Merkle 的隔離由測試釘住。",
                "新增 `docs/ENTERPRISE-SPEC-AUDIT-2026-11-03.md` 與 `docs/spec/compliance-export.v1.md`，逐條記錄八個企業模組的可取得性、刻意不做的事與匯出格式契約。",
                "本版沒有新增硬體寫入、沒有常駐、沒有主動連網；CI／SIEM／族群基線都只寫 stdout 或指定檔案。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.13",
            Date = "2026-11-01",
            Title = "監控工程規劃＋藍色中隊新基線",
            Items =
            [
                "新增「監控規劃」頁：NVR 容量、接入頻寬、PoE 預算、交換機背板與包轉發、光纖衰減、攝影機壓降、佈線用線量、RAID 可用容量、無線覆蓋、UPS 續航與機櫃 U 數，十個計算器共用同一套公式與假設。",
                "每個計算器都把「輸入是宣告、輸出是推導」寫在畫面上：讀不到或輸入不足時回「輸入不足」，不給看起來合理的假數字。",
                "藍色中隊改為預設關閉：守護進程不隨程式啟動，想要的人自己到安全頁開啟；唯讀態勢評估照常。",
                "藍色中隊新增 Win11 基線檢查：SMB 簽章與加密、NTLM 限制、ASR 規則、Smart App Control、PowerShell 區塊記錄、PUA 防護、Defender 排除路徑與自動播放。",
                "修掉三處「不知道被記成通過」：BitLocker 與 DMA 保護不再互相頂替、Thunderbolt 讀不到不再宣稱沒有控制器、服務狀態讀取失敗不再算成已停止。",
                "M.2／U.2 分析改成背景收集＋UI 套用，SMBIOS 與 WMI 卡住時不再拖住主視窗；磁碟清單讀不到會分「逾時」與「讀取失敗」。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.12",
            Date = "2026-11-01",
            Title = "以 3.11 Swiss 為底座：新增歷史型號目錄，補齊發佈資產與缺列防護",
            Items =
            [
                "正式採用 3.11 的瑞士現代主義主題（白紙黑墨、直角、Helvetica、瑞士紅短規）作為 3.12 的介面基準，不再從 3.10 另起一條線。",
                "核心熱力圖沿用 3.11 的標籤對位，並補上缺列防護：某一顆核心沒有感測列時保留空格，不再把別顆核心的數值填進來。",
                "網卡判讀補齊三態：PCIe 能力欄位全為 0、或支援速率清單為空時，顯示「未回報」而不是「鏈路到位」或「不是 PCIe」。",
                "新增可選的 CPU／GPU 歷史型號查詢頁；目錄由使用者明確匯入 JSON，程式不內建或散布 workbook 衍生資料，也不含 NC 主機板資料。",
                "安裝器沿用 `releases/latest/download/`（測試釘住「不寫死版本」，否則舊安裝器會停在舊版），下載回來的每個檔案先驗 PE 標頭與大小：exe 至少 100 KB、`.sys` 至少 1 KB，不符就刪掉，不把錯誤頁存成程式。",
                "發佈改為四件資產：XinSpect.exe、BlueSquadronBridge.exe、XinSpectDeploy.exe、SHA256SUMS.txt。",
                "關於頁保留隱藏名言彩蛋：版本資訊旁的淡色點號可滑鼠指向並點擊展開。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.11",
            Date = "2026-10-31",
            Title = "介面換成瑞士現代風格與 Helvetica（測試版）",
            Items =
            [
                "這是一個實驗版，不是正式版本：介面換成瑞士現代主義（International Typographic Style）的語彙，字體換成 Helvetica。合用就留下，不合用整支丟棄——它跑在 experiment/swiss-helvetica 分支上，main 沒有被動到。",
                "字體：拉丁字母與數字走 Helvetica（機器上沒有時退到 Arial，它是 Helvetica 的公制克隆）；中日韓字仍由 Microsoft JhengHei UI 承接——Helvetica 本身沒有漢字，這一點沒有妥協空間。",
                "配色：白紙（#FFFFFF）、黑墨（#000000）、髮絲灰線（#D0D0D0）、瑞士紅（#D6001C）只當點題色。次要墨色仍守 WCAG AA 4.5:1，不是把灰調到看不見。",
                "形狀：所有圓角歸零（卡片、按鈕、輸入框、膠囊卡），標題列與按鈕改成平塗——漸層是另一種風格語彙，留著會讓整個版面變成「深色主題換成白底」而不是瑞士現代。",
                "層級：標題加大加粗（Title 20→24、SectionHeader 15→16 並改 Bold），標籤維持小字──用字重與字級拉開層級，而不是靠陰影、發光或顏色堆疊。",
                "區塊標題左側加一道 3 px 紅色短規：這是整個介面唯一的裝飾，也是這一版最像瑞士現代主義的一個記號。",
                "啟動時固定以淺色（＝瑞士版面）起步，否則存過深色偏好的機器永遠看不到這次實驗；使用者仍可在設定頁切回深色，重開機再回到瑞士版面。強調色八選一照常可用，預設改為瑞士紅（#D6001C）。",
                "標題列加上「測試版」字樣，Release 標記為 Pre-release，不會蓋掉正式版的下載位置。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.10",
            Date = "2026-10-31",
            Title = "總覽先講清楚這台機器是什麼：膠囊摘要＋詳細資訊，儀表預設收起",
            Items =
            [
                "總覽改成「先看清楚這台機器是什麼」：最上面三顆膠囊（機型／系統／已運行時間），接著一張詳細資訊清單（主機板、處理器、記憶體、顯示卡、顯示器、硬碟、聲卡、網卡，一列可放多筆裝置）。資料全部取自開機時已讀好的系統摘要，這一頁不另外掃描，進站不會卡在 WMI 上。",
                "即時儀表、即時走勢與七段數字面板改為預設關閉：它們每秒在跳，卻不是多數人打開這個程式的原因。要看的到「自訂磁貼」勾一下就有，版面會記住；已經存過版面的使用者不受影響——存檔優先於內建預設。",
                "新增兩個介面元件：膠囊卡（CapsuleCard，圓角 16 的半徑才像膠囊）與詳細資訊列（InfoRow，值是任意內容，一列可以放一串裝置）。中文格式字串走既有的 LangFormatConverter，英語與簡體模式才跟得上。",
                "處理器頁「規格」多一列「微架構」：Golden Cove、Cypress Cove、Zen 4……混合架構寫成「Raptor Cove（P 核）＋ Gracemont（E 核）」——同一個 model 兩種核心，只報大核等於只講一半。核型取自 CPUID 0x1A；畫面用的短版與事實層共用同一個判斷，不各寫一份。",
                "新增事實鍵 cpu.uarch：由 CPUID 的廠商字串＋family／model 判斷微架構。Intel 走既有的 MicroarchProfile（與 TMA 分母、超頻參考線同一份事實），其餘走 pytorch/cpuinfo 的 src/x86/uarch.c（BSD-2，已列進 THIRD-PARTY-NOTICES）。只靠 cpuinfo 不行：它最新幾格是伺服器優先，桌機的 0x97／0xB7／0xA7 根本沒有 case，照抄會讓 i5-13600K 顯示「未收錄」。",
                "順帶修掉一個整代標錯：世代表把 0x97 當成 Rocket Lake，而 0x97 是 Alder Lake-S（i5-12600K 的簽章是 6／151／2），Rocket Lake 是 0xA7（i7-11700K 是 6／167／1）——所有第 12 代 Core 桌機都被標成第 11 代。兩張表互相矛盾才讓它現形，現在釘在同一條測試上。",
                "程式內的百科內文跟著外殼一起換深色：舊版在淺色系統上會出現「深色工具列、白色內文」的割裂。檔案用一般瀏覽器開時仍照瀏覽器設定走。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.09",
            Date = "2026-10-31",
            Title = "圖示換成品牌插畫：藍色 X ＋ 兩張視窗卡",
            Items =
            [
                "應用程式圖示換成品牌插畫：藍色 X ＋ 兩張視窗卡。exe 圖示、工作列、視窗左上角與捷徑共用同一個 app.ico，一起換。",
                "六個尺寸（256/128/64/48/32/16）都從 1024 母圖重取樣，不是拿 256 再放大；裁切以下方「XinSpect」字樣之前為界，小尺寸不會糊成一團。",
                "換圖流程收成一行：覆蓋 Assets/brand-source.jpg → 跑 make_icon.ps1（內部呼叫 Tools/make-icon.py）→ 提交 app.ico。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.08",
            Date = "2026-10-31",
            Title = "授權在程式裡也寫成雙授權，並寫明適用於所有版本",
            Items =
            [
                "關於頁的免責聲明改成雙授權的說法，並寫明適用於所有版本（不限最新版）：兩條路二選一、功能相同——AGPL-3.0-or-later 免費、可商業使用，但散布修改版或以網路服務提供時須開源；商業授權付費、供閉源整合與隨硬體出貨，不觸發開源義務。英文對譯同步（字串表以中文原文為鍵，改字沒改鍵會悄悄退回中文）。",
                "三份 README 與 COMMERCIAL-LICENSE.md 同步同一個模型：繁中 §15.6 從「AGPL，另有商業授權」改成分列兩條路的清單，簡中與英文 §24 同一張口徑；COMMERCIAL-LICENSE.md 第〇節新增「適用範圍：所有版本」——商業授權可以涵蓋手上的任何一個版本，兩者不疊加。守門釘住關於頁與文件都要出現「雙授權」「dual licensing」「所有版本」。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.07",
            Date = "2026-10-31",
            Title = "免責聲明與授權一致：拿掉「禁止商業使用」，關於頁加上商業授權路徑與品牌標語",
            Items =
            [
                "免責聲明改成與授權一致。程式與文件原本寫「嚴禁用於任何商業用途」——那是 AGPL 之前的說法，而 AGPL-3.0-or-later 明文允許商業使用，COMMERCIAL-LICENSE.md 賣的正是「不想公開原始碼的閉源整合」；兩句並存等於告訴使用者「可以買授權，但你不准用」。同一句話在四處一起改寫（關於頁、說明目錄、英文對譯、README 的說明目錄）：可自由使用（含商業）、散布修改版或以網路服務提供時須以相同授權開源、不能採用 AGPL 的閉源整合另有商業授權。兩條守門釘住「程式內不得再出現禁止商業使用的字樣」與「英文譯文必須以新的中文原文為鍵」——字串表用中文原文查表，中文改字而鍵沒跟著改，英文模式會悄悄退回中文，不會紅也不會有人發現。",
                "關於頁最上面加兩行品牌標語：Designed in East Asia／Manufactured for the World。16 px、半粗、強調色，比內文（13–13.5）大一圈，但刻意遠小於標題的 30；位置在版號之前，兩行之間用 LineBreak 而不是兩個區塊（否則行距會被區塊邊界吃掉）。原文就是英文，不進翻譯表——這幾句在中文模式與英文模式都該長這樣。守門釘住四件事：兩句都在、中間確實是換行、在版號之前、字級落在 14–17。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.06",
            Date = "2026-10-31",
            Title = "部署器第一次真的畫出下載進度；升級建議的部位徽章改成深灰",
            Items =
            [
                "部署器（XinSpectDeploy.exe）加了下載進度列：條子、即時速度、剩餘時間。順手抓到一個從第一天就在的問題——舊版掛在 WebClient 的 DownloadProgressChanged 上，那個事件只在非同步下載時觸發，同步的 DownloadFile 一次也不回呼，所以進度列從來沒有出現過。改成自己讀回應、逐塊寫檔：速度是實測位元組除以實測秒數，剩餘時間是剩餘位元組除以那個速度；取樣不足 400 ms 就寫「--」，不拿一毫秒的區間除出一個好看的值；伺服器沒給 Content-Length 時只寫已下載量，不編百分比。行寬依主控台寬度算（80 欄時整行 79 字，不折行）。另加一道守門：實收位元組不等於 Content-Length 就當斷線，刪掉半截檔並報錯——截短的 exe 有 MZ 開頭、也夠大，會過舊的 PE 檢查。建置腳本現在會把剛編好的 exe 載入、用本機 HTTP 伺服器真的下載三遍（完整／只回一半就斷／不給長度）才放行。",
                "健康頁「升級建議」的部位徽章（儲存／記憶體／處理器…）改成深灰底淺字。原本用的是 SurfaceBrush（#1a1a19）——比卡片（#232322）更深、又幾乎與頁面底色同色，看起來像卡片上的一個洞而不是標籤，掃視時分不出每條建議屬於哪個部位。另外要說清楚界線：磁碟種類是在 DiskInfoService 由 BusType／MediaType／轉速推斷，不依賴 SMART；三項都沒回報時種類落在 Unknown，HDD／SSD 兩條儲存規則會整條略過。這一版只改標籤的辨識度，沒有改判定。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.05",
            Date = "2026-10-30",
            Title = "官方網站正式掛上：關於頁一顆主色按鈕、起始頁第一格、三份 README 最上面",
            Items =
            [
                "官方網站正式掛上：關於頁版號正下方一顆主色按鈕（地球圖示＋「官方網站 ↗」），按鈕右邊直接寫出將要前往的位址——按鈕本身不透露要去哪裡，而「按下去會離開程式」應該在按之前就看得到。位址收成 AppInfo.OfficialSiteUrl 一個常數，關於頁的 XAML 不寫死（寫死之後改常數不會生效，而且沒有守門會發現）。",
                "內建瀏覽器起始頁的第一格換成官網卡片，整格用強調色描邊——起始頁的目的是先給人看產品自己是什麼，而不是再一次把注意力交給第三方工具站。位置有守門：必須在格線內、且在「硬體檢測」之前。",
                "三份 README 的最上面各加一段引用區塊：標題級連結、一句「一頁看完」，以及「網站只呈現說明，不會掃描你的電腦」。最後那句是「網站」與「程式」的分界，不能省；守門釘住「前 10 行內」，塞在第 300 行等於沒有。",
                "說明目錄 about/關於 補上那顆按鈕的位置與行為：只開網頁、不上傳任何資料、按之前就看得到位址。",
                "六條新守門：位址是 https、無結尾斜線、無查詢參數與帳密；關於頁指向 AppInfo 且 XAML 內不得出現完整位址；起始頁卡片要在格線內且在硬體檢測之前；三份 README 的連結都在前 10 行；三份都寫了「不會掃描你的電腦」；位址不含追蹤參數。這一輪沒有新增任何硬體通路，事實鍵 1,166 不動。",
                "如實申報：全套 7,685 條在本機跑綠（10 分 46 秒）。測的是「四處寫的是同一個 https 位址」，不是「按下去瀏覽器一定開得起來」——後者沒有人測過。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.04",
            Date = "2026-10-30",
            Title = "把「讀不到、量不準、不知道什麼時候量的」都寫成事實：第三圈二十二輪收口，以及一批已在出貨的缺陷",
            Items =
            [
                "第 309 輪：裝置診斷接進事實層。診斷頁早就算出「這台裝置的問題碼是什麼、驅動哪一版、簽章對不對」，但那隻活在畫面裡——時間膠囊、報告、CLI 都看不到。現在是 os.dev.issue.（逐台問題碼＋語意）、os.dev.status.、os.dev.driver. 三個家族加一把 os.dev.summary。四條界線寫死在值裡：問題碼 null 與 0 是兩件事（0 是「Windows 說沒問題」，null 是「Windows 沒說」）；有 finding 卻寫不出摘要標讀取錯誤，不給看起來像「沒事」的空字串；沒有驅動證據的內建節點不進驅動家族（替每台根節點寫一把「讀不到」只會淹掉真正的問題）；值與名稱裡不出現 instance ID——那串常含序號，而報告會離開本機。",
                "第 310 輪：說出「這份報告的數字是什麼時候量的」。每一筆事實都帶著量測時間，但先前沒有任何地方講這些時間戳散得多開——於是一份看起來同時量的報告，可能混著剛讀的感測器、五分鐘前的 SMART、上一次開機留下的東西。mt.stamp.range 給最早／最晚／跨度／幾組不同量測時刻／幾筆沒有時間戳，mt.stamp.lag.{n} 逐域列出落後最新一刻超過 5 秒的。只寫事實不寫評語：落後 3 秒與落後 3 天都是事實，判定交給讀者。",
                "第 311 輪：收集步驟的讀取代價。「這一頁為什麼慢」第一次有數字可查——104 個收集步驟全部包進計時器，mt.cost.summary 說出總計幾毫秒、最慢的三步、其中幾步失敗，mt.cost.step.{n} 依耗時排序。並明寫「逐鍵代價未量」：一個步驟可能生產數十把鍵，攤出來只會得到沒有意義的精確數字。",
                "第 312 輪：逐鍵重複性與可翻閱的百科。mt.repeat.summary 把同一把鍵連量五輪的結果寫成「最小／最大／平均、跨度、首末漂移、N 輪中 M 輪有值」，不給穩定度分數、不比閾值、某一輪沒讀到不補值。同時 README.md 與 手冊.md 產生成自足 HTML（百科.html／手冊.html），檔頭記來源檔的 sha256，程式內用 WebView2 離線翻閱；四條守門釘住產生器冪等、sha256 等於目前 .md、內嵌那份與倉庫檔逐位元組相同。",
                "第 313 輪：逐域量測預算。「CPU 使用率 63%」和「可用記憶體 18,204 MB」看起來一樣可信，但一個是 120 ms 差分、一個是 OS 的瞬時快照。mt.budget.* 把 8 個即時量測域的視窗、換算式、精度由誰決定寫成表格；其中 4 個域精度由驅動決定，本機就明白宣告不給誤差上限——那比隨手寫一個 ±0.5 °C 誠實。表裡不寫死會漂的數字：窗長直接引用程式常數，常數改了文案沒改就紅。",
                "第 314 輪：安全開機四環併成一筆。PK 有了、KEK 空著、db 空著而 dbx 兩千條——這三種組合的意義完全不同，而先前讀者要自己從五把鍵拼出來。secboot.chain 給四環逐環現況＋Setup Mode＋結論，secboot.empty.{環} 標「讀得到但零條簽章」。核心是「空著」與「讀不到」不能混：讀不到時總覽轉未知並指名是哪一環不知道，值裡明寫「但不能說四環齊備」。",
                "第 315 輪：BCD 開機順序與選單等待。「先開誰」第一次說得出來——多系統機器上那份每天看到的清單順序只存在 BCD 裡，沒有第二個地方可以查。boot.order.summary／.default／.timeout／item.{n}。唯讀跑一次 bcdedit /enum（參數寫死，沒有 /set、/delete 路徑），5 秒上限；刻意不指定輸出編碼——bcdedit 重導向時寫的是主控台字碼頁，硬指定 UTF-8 會把中文描述解成亂碼。預設不在清單裡這種真正的不一致會單獨指出。",
                "第 316 輪：電池健康拆成三件事，並修掉一個編出來的「循環 0」。既有摘要從來沒查過循環次數（WMI 的 Win32_Battery 沒有這個欄位），卻固定傳 0 並印成「循環 0」——那不是「沒讀到」，是每一台有電池的機器都被斷言了一次從未發生的事。現在真的去查 BatteryCycleCount，查不到就寫「未回報」。設計容量與滿充容量分成兩把鍵（合成一個「健康%」等於藏證據），磨耗公式寫進值裡，滿充高於設計時記 0 並註明「量測值高於設計值」而不是悄悄夾住。",
                "第 317 輪：類別碼三層解碼。既有的裝置描述把 class／subclass／progIF 壓成一句，但真正的辨識力在第三層：同一個「序列匯流排／USB」，progIF 0x20 是 EHCI（USB 2.0）、0x30 是 XHCI（USB 3.x），混成一個名字就分不出來。progIF 只收錄沒有爭議的七格，其餘一律回 null 並寫「本版沒有這一層的名稱，只報原值」——不拿子類別的名字頂替。bus 0 的走訪抽成一份讓盤點與解碼共用，沒有新增第二條特權通路。",
                "第 318 輪：同一份文件裡的第二個答案。附錄 H（服務檔地圖）接進產生器，正文九個落後的數字回填，另加 11 條守門——包含「三份 README 的站內錨點都要指得到標題」：先前只逐條對 6.3 的目錄，而「事實鍵目錄：N 把鍵」這種標題內嵌會變動的數字的錨點沒人守，鍵數一改目錄就指到上一版的標題，讀者點了停在頁首。",
                "第 319–320 輪：安全狀態從布林變成可對帳的鍵。sec.credguard.chain 把 Credential Guard 從「開／關」拆成四層狀態鏈；VBS 的服務清單從一句人話變成逐服務的鍵。順手修掉一個已在出貨的標籤錯誤：ws.lsa.summary 把 VBS 總開關標成「Credential Guard」，以及 VbsSnapshot 把「清單讀不到」寫成「清單是空的」。",
                "第 321 輪：裝置樹全圖。os 域補上整棵裝置樹——「讀不到」的裝置在哪一層，第一次能在報告與 CLI 裡指出來，不必靠人開著視窗看。",
                "第 322 輪：NTFS 開機磁區。磁碟自己寫的字與驅動的說法對帳：fs.ntfs.bpb（每磁區位元組、每叢集磁區、媒體描述、隱藏磁區、總磁區數、序號、結束標記）與 fs.ntfs.mft.layout（MFT 起始叢集、MFTMirr、每筆記錄叢集數——含負數表示小於一叢集的規則）。三種「不是 Present」分開講：讀不到（權限）、讀得短（不足 512 位元組）、不是 NTFS（OEM ID 不符）。與既有的 NTFS 逐區事實共用同一次 FSCTL 讀取。",
                "第 323 輪：USB 根集線器埠數。「還能不能再接」與它不保證的事。usb.hub.summary／usb.hub.ports.*／usb.hub.boundary；值裡寫明埠數不代表可用頻寬或供電能力。IOCTL 外用 2 秒預算包住，逾時與「回了但不能用」分開講；不在場的殘影根集線器另計，不污染「埠數讀不到」的計數。",
                "第 324 輪：ACPI 根指標表這一層，以及第一批已在出貨的缺陷。ac.root.* 給 RSDP／FADT 的簽章、長度、修訂、DSDT 位址，並如實記錄「兩條 usermode 路徑都不可得」（PhysicalMemory 回找不到、GLOBALROOT 回無效控制代碼），所以 RSDP 的簽章與雙總和本版無法第一手驗證——驗不了的部分也要說清楚在哪一層。同一輪修掉：USB 埠數用 16 位讀把 hub 特性黏進來、IOCTL 傳 null input 讓功能歸零、USB 3 的 0x2A 描述元不採信、殘影根集線器污染計數、LoadDeviceTruth 失敗後留舊值、系統碟寫死 C:、USB IOCTL 無逾時、LoadAcpi 列舉九次而註解聲稱只讀一次、LoadMultimedia 連跑兩次。",
                "第 325 輪：PCIe 設定空間經哪個 API 讀。兩條通道並排（傳統 0xCF8／0xCFC 與 ECAM），並把「一致」的意義限縮清楚——兩條路讀到同一個值只證明這兩個介面同意，不證明值正確。四種「取不到」分開講，不一致時兩邊的值都列出來。",
                "第 326 輪：WHEA 記憶體節區。「哪一條 DIMM」與「韌體沒說」的差別。whea.mem.summary／whea.mem.rec.*／whea.mem.boundary；節區依有效位元逐欄取值，沒被標為有效的欄位一律寫「韌體沒說」而不是 0。外層事件包的包裝沒有可驗證的來源，所以只列事件筆數、不解讀內容——這一點寫進值裡。",
                "第 327 輪：xHCI 版本與支援速度。usb.xhci.* 逐欄照 xHCI 規格解能力區，但刻意不換算成 Mb/s：速度值欄位的位界在公開資料裡互相矛盾（規格表把 PSIM 放在 bits 19:16，Linux 標頭取 bits 31:16），只輸出原始 PSI 值並寫明為什麼不算。控制器由「根集線器（ROOT_HUB30）的父節點」定位，不是靠類別碼；五種取不到的原因分開講。",
                "第 328 輪：同型號族群基線。同一型號換過三台，只有本機基線看得出這台與同型不同。fleet.* 全部在本機計算，只讀自己存過的快照——不是「先上傳再匿名」，是根本不連網（有測試掃兩個檔案的內容，不得出現任何 HTTP 用戶端型別）。「同型號」是字串正規化後相等，不是產品知識；樣本少於 4 份只給中位數與差值，不給 z 分數（兩三個樣本的標準差是裝飾品）；四種「沒有族群」分開講，不把全部快照冒充成一個族群。",
                "第 329 輪：NVMe Identify 保留區掃描，順手抓到一個已在出貨的位移錯誤。nvme.rsvd.* 掃八段保留區共 1,530 位元組（邊界由 Linux nvme.h 逐欄累加，不是憑印象），廠商區 vs（3072–4095）刻意不算進來——那本來就是給廠商放的，算進來會讓每一顆硬碟都「有問題」。非零是硬體自述的矛盾，不是故障判定，而且只指出位移與值、不猜那些位元組是什麼。寫測試時核對 wctemp 位移，發現程式與測試都寫 0x14A，而它落在 sanicap（SANITIZE 能力位圖）裡，正解是 0x10A——smart.wctemp.* 一直在拿能力位圖當溫度門檻，不拋例外也不紅燈，只會印出一個看起來像溫度的荒謬數字。",
                "第 330 輪：四個平時看不出來的缺陷。①子行程執行器：兩個串流都要在「等逾時」之前就開始讀——舊寫法把同步讀排在等待之前，子行程灌爆 stderr 時會雙向死鎖，而等待那一行永遠走不到，那個逾時從來沒有生效過；收成一支共用執行器，逾時殺整棵行程樹。②原子寫入的暫存檔名改為含行程 ID 與序號——固定的 .tmp 在多實例下會讓 A 把 B 的半成品搬成正式檔。③歷史倉的尾端垃圾在載入當場就重寫——否則下一次附加會接在垃圾之後，新的一筆被讀在錯的位移上而丟失。④外部報告加 64 MiB 上限並把界線寫進狀態字串，不是靜默回一個空表。",
                "如實說明：這一版的全套 7,679 條在本機跑綠（10 分 34 秒）；裡面有一部分會讀真機硬體（SMBIOS、SPD、NVMe、感測器），換一台機器可能因「不支援」或「值不一樣」而紅，那是預期行為。外觀仍沒有逐頁在螢幕上看過——「每一頁都建得起來」是跑過的，「看得對」是人類的活。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.03",
            Date = "2026-10-27",
            Title = "看得到的地方都修好了：主頁與論壇導航、感測器儀表板復活、M.2／U.2 兩層判定、懸浮小窗 15 項與雙風格（第 301–308 輪）",
            Items =
            [
                "第 301 輪：內建瀏覽器主頁恢復、感測器儀表板一開就倒的問題修掉、共用免費額度全面開放（自由對話、主動診斷、代理模式都不再需要自備金鑰），故障排查整頁移除。",
                "第 302 輪：時間膠囊存不起來。原因是硬碟逐顆讀取失敗的清單被拼成一條超長原因字串，超過快照 512 字元上限。現在清單最多列 5 顆、其餘只報數量，快照邊界也把超長文字截短並寫出原長。",
                "第 303 輪：錯誤訊息改成人話：中文字段名，不再附帶 (Parameter 'x') 這種程式契約文字；存檔摘要會說出有幾筆被截短、幾筆沒通過格式檢查。",
                "第 304 輪：GPU 探針加上外層預算（2.5 秒），卡住的驅動不再把整個程式停住；超時要說「問不到」而不是「沒有這張卡」。時間膠囊單筆不合格不再讓整份存不了。一鍵評價本機移到工具列最左邊，簡易模式首頁也加一顆。",
                "第 305 輪：內建瀏覽器導航加上社群論壇（PTT、Chiphell、巴哈姆特、Mobile01、滄者極限、Reddit r/hardware、TechPowerUp 論壇、Overclock.net）與科技媒體（TechPowerUp、AnandTech、Tom's Hardware、iThome、4Gamers）。設定可以指定首頁取代內建導航頁，非網頁協定一律視為未設定。",
                "第 306 輪：感測器儀表板建構時不再查歷史倉（檔案被鎖住時整頁會卡在建構子裡），歷史倉讀不到時圖表標題直接說明。M.2／U.2 改成兩層判定並永遠分開顯示：BIOS 標成型別的是量到的事實，BIOS 只標 PCI Express x4 的另列一張卡並註明是推測，兩者都沒有時如實說「未回報（不代表沒有）」。",
                "第 307 輪：懸浮小窗資料項從 7 項增加到 15 項（CPU 功耗與電壓、VRM 溫度、GPU 時脈／風扇／功耗／顯示記憶體用量、記憶體用量），可逐項關閉，預設全開；可切換曦覽與微星 Afterburner 兩種外觀風格。",
                "共用額度的字元預算夾到中轉服務的實際上限 6 萬字元，並用測試直接讀 worker.js 對帳，兩邊改了不同步就紅燈。",
                "版號與文件數字全部由工具機器複算（測試方法數、事實鍵、說明條目），三份 README 的徽章共用同一個來源。",
                "第 308 輪：一鍵安裝器（XinSpectDeploy.exe）可以選來源：按 1 從 GitHub 最新版全自動部署、按 2 從 Google Drive 鏡像、按 3 開中國網盤（123 雲盤）分享頁。網盤沒有穩定直連，所以第 3 格只開瀏覽器並說清楚要按哪裡。鏡像連結集中在 Installer/mirrors.txt，安裝器啟動時抓一份最新的（3 秒逾時，拿不到就用內建的）；某一格還沒有連結時，選單上如實寫「尚未提供」，按下去會先說明再改用 GitHub。下載完成後一律驗 PE 標頭：分享頁、限流頁、Google 的病毒掃描確認頁被存成 XinSpect.exe 會被擋下、刪檔並說出內容像什麼。另外把安裝器的建置寫成 Tools/build-installer.ps1（.NET Framework 4.8 的 csc，成品 13,312 bytes），發佈前一定重編。",
                "如實說明：這一版的全套 7,361 條在本機跑綠（含 95 個畫面的建構測試），「每一頁都建得起來」這次是跑過的；但外觀仍沒有在螢幕上逐頁看過，硬體那幾條讀的是這台機器的值，換一台機器數字會不同。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.02",
            Date = "2026-10-26",
            Title = "看得見的完成與看不見的接線：AI 用量與匯出、頁內尋找、95 個畫面真的建起來（第 292–299 輪）",
            Items =
            [
                "第 292 輪：三語文件對齊。前兩輪把 AI 與瀏覽器加固做進程式，但只有正體版 README 寫到新行為——簡中與英文還停在「API 金鑰存在本機設定」這種在 DPAPI 實作之後就變成不完整的宣稱，瀏覽器那邊則完全沒有「只開 http／https」「下載落在哪裡」「權限一律拒絕」。三份補齊，並加一條守門：三份 README 對同一組硬事實（DPAPI、javascript:、下載資料夾、Retry-After、DevTools 環境變數）必須都寫到，只改一份就紅。",
                "第 293 輪：DevTools 改成預設關閉。`AreDevToolsEnabled = true` 從第一天就寫死，而簡中版的安全表還寫著「DevTools 缺省打开」、英文版 V-01 的緩解欄寫著「Disable DevTools in Release」——前者在加固之後就是錯的敘述，後者是建議而不是現況。現在只有設了環境變數才開，並補上頁面縮放（50%–200%，級距用格數算而不是浮點累加）。",
                "第 294 輪：AI 用量顯示。每次請求結束後顯示端點回報的 token 數與工作階段累計；代理模式一問會連續多次請求，每一次都算一次。端點沒回報就寫「端點沒有回報用量」而不是 0——0 看起來像「這次沒花錢」，而本程式不估算 token（估算要假設 tokenizer，猜出來的數字比沒有更糟）。串流時用量放在最後一塊、那一塊的 choices 是空陣列，所以要先解析用量再判斷 choices，否則永遠讀不到。",
                "第 295 輪：XAML 資源鍵接線守門＋端點自檢。`{StaticResource 不存在的鍵}` 是執行期的 XamlParseException（編譯器不管），`{DynamicResource}` 缺鍵更安靜——控制項直接沒有樣式。新增掃描把所有 XAML 的定義與用法對帳，並要求佈景字典真的被 App.xaml 併進來。另加「測試連線」：只查模型清單、不送出對話，所以不會產生 token 費用。",
                "第 296 輪：95 個畫面真的被建起來一次。這收掉了連續兩輪寫在版本說明裡的申報「UI 只到編譯通過，沒有真的開過」——反射列出所有 UserControl／Window，在 STA 執行緒上逐一 new，不顯示、不觸發 Loaded、不碰硬體。MainWindow 明確排除並寫下理由（建構子會建立整個 MainViewModel 並掛上不會卸下的訂閱）。另加起始頁結構檢查：所有連結必須是 https，且不得出現 http:// 或 javascript:。",
                "第 297 輪：AI 請求路徑變成可測的。加一個假的 HttpMessageHandler 注入點，讓 429 會不會真的重試、串流的用量讀不讀得到、重試時會不會多出一則使用者氣泡，都變成可重跑的測試。同時新增「重試上一則」：把失敗那一則換掉再送（不新增使用者氣泡、附件沿用同一份），正常回答旁邊不給重試鍵——那會讓人以為「再按一次會得到不同答案」。",
                "第 298 輪：AI 對話匯出成 Markdown。標頭自己寫清楚這份檔案是怎麼來的：時間、模型、供應商、遮蔽有沒有開、遮蔽了幾處、以及哪些內容根本不在檔案裡（圖片）。遮蔽關閉時明說「可能含有序號、MAC 或使用者路徑原文」，不含糊帶過。",
                "第 299 輪：瀏覽器頁內尋找。WebView2 沒有內建尋找列，只能叫頁面自己 window.find——那代表使用者的字會被拼進一段 JavaScript，而這一頁跑在管理員權杖下，所以字串一律走 JSON 編碼。十六個測試案例釘住：引號、反斜線、換行、關閉腳本標籤、以及會提早結束字串的引號加分號——全部只能是字串內容。",
                "帳面：測試 7,232 到 7,293 綠、事實鍵目錄 1,131 把不變、動態家族 49 個、覆蓋申報已檢視基線 408。這一版沒有新增任何硬體通路：動的是 AI 送出去的東西、AI 看得見的資訊，以及瀏覽器能走的路。",
                "界線如實寫在這裡：畫面建構測試證明「每一頁都建得起來」，不證明「按下去之後行為正確」，也不證明外觀；互動與視覺仍要人看。DPAPI 綁定本機使用者帳號，換機器或換帳號就解不開——可攜性與加密互相拉扯，這裡選了加密，並在設定頁把實際存放方式寫出來。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.01",
            Date = "2026-10-26",
            Title = "把守門補到會走的地方：沿革逐筆對帳、AI 送出前遮蔽與三段逾時、瀏覽器只走 http／https（第 289–291 輪）",
            Items =
            [
                "第 289 輪：版本沿革與紀錄逐筆對帳。修掉簡體版沿革裡的重複條目——v2.90／v2.89 各有一條短行加一條長行（短行就是長行的開頭被誤留的一份），兩行格式都合法、版號也都在，所以沒有任何守門看得出來，讀者看到的是兩個同名條目而且內容不一樣。補上四條守門：三份 README 的沿革不得有重複版號、第 11.2 節筆數與第 11.3 節節數都要等於紀錄筆數、最新一筆的逐項文字要逐字出現在第 11.3 節、英文版逐版表要涵蓋它自己宣稱的「2.60 以後每一版」（它真的漏了 2.99 那一列）。負對照跑過：故意插一條重複行、刪掉英文版一列，兩條各自指名紅。",
                "第 290 輪：AI 方面六件事，前兩件是安靜出錯的那一類。一是請求長度改成字元預算（預設 60,000）：原本只按「則數」裁歷史，貼一則長檔案就會讓端點回 400，而畫面只說「呼叫失敗」；現在先截斷單則過長訊息、再由最舊的整則丟棄，最後一則提問永遠保留，丟了什麼會寫進系統提示告訴模型。二是三段逾時（標頭 45 秒／串流停滯 90 秒／整段 300 秒）：原本 HttpClient 的整體 45 秒涵蓋「讀回應內容」，等於模型思考超過 45 秒就把連線砍掉，而錯誤訊息長得像斷線。",
                "第 290 輪續：三是暫時性失敗重試（429／502／503／504／408，依端點的 Retry-After、有限次），並且只在還沒吐出任何字之前重試——已串流一半再重試會讓同一段話出現兩次。四是送出前遮蔽：UUID、MAC、標了標籤的 IP、使用者路徑、有標籤的序號與主機名稱換成「（已遮蔽：類別）」，型號、容量、時脈、溫度、電壓一律不動，沒有標籤的 1.0.0.0 也不遮（多半是版本號，遮掉反而少一個線索）；預設開啟，與報告匯出的預設相反——報告留給自己，AI 請求會離開這台電腦。五是 API 金鑰改用 Windows DPAPI 加密後才寫進 settings.json，解不開就是「沒有金鑰＋原因」，絕不拿密文去簽請求，設定頁顯示磁碟上實際的存放方式。六是 AI 分頁的「傳送內容」把這次請求全文攤開，而且用與真正請求同一份組裝流程。",
                "第 291 輪：瀏覽器五件事，規則從事件處理常式搬進 BrowserPolicy 並由測試釘住——現寫的規則沒有人驗，也沒有第二個人知道它存在。一是只開 http／https：file://、javascript:、data:、about:、ms-settings:、steam: 全擋，網址列、頁面連結、target=_blank 與內部呼叫端走同一個判斷（網頁只要能載入本機路徑，就能把這台機器上的檔案內容顯示出來）。二是下載一律落到程式的資料夾、同名不覆蓋、開始與完成都顯示存到哪裡，不再走系統的「另存新檔」——按取消或存到別處都不會留下痕跡。三是裝置權限一律拒絕並提示。四是載入失敗顯示人話原因與「重試／回首頁」，憑證錯誤不略過。五是清除瀏覽資料（Cookie／快取／本機儲存）後回首頁。",
                "帳面：測試 7,149 到 7,231 綠、事實鍵目錄 1,131 把不變、動態家族 49 個、覆蓋申報已檢視基線 408。這一版沒有新增任何硬體通路；動的是「AI 送出去的東西」與「瀏覽器能走的路」。",
                "界線如實寫在這裡：UI 只到「編譯通過＋政策層有測試」，沒有在執行中的視窗上逐項點過；DPAPI 綁定本機使用者帳號，換機器或換帳號就解不開——可攜性與加密互相拉扯，這裡選了加密，並在設定頁把「目前實際是加密還是明文」寫出來。",
            ],
        },
        new ChangeEntry
        {
            Version = "3.00",
            Date = "2026-10-26",
            Title = "誰守著那些「現在式」：README 數字改成機器複算、內建知識表有了清冊、事實形狀變成守門（第 278–288 輪）",
            Items =
            [
                "第 278 輪：README 那兩張「可複算」的表真的由機器複算——新增 ReadmeStatsTests，把十二個現在式數字（鍵數、域數、家族數、測試方法與案例數、檔案數等）釘在這棵樹上。先前這些數字只靠「改的時候記得一起改」，而人會忘；忘的時候文件仍然讀起來很確定。",
                "第 279 輪：README 的逐域展開（149 域、1,108 鍵、48 個動態家族）補上結構守門：每一域的表列數要等於目錄宣告、鍵要出現在它宣告的域、家族條數不得漂移；順手修掉三處停在舊版的敘述。",
                "第 280 輪：Windows 事件 ID 十九把逐列鍵與待核清單（U10-EV-0001～0020），核心是把四種「沒有」分開陳述：事件日誌服務不可用、查詢失敗、查詢成功但區間內沒有事件、那個事件 ID 根本不存在。四者都印成 0 的話，讀者只會看到「一切正常」。",
                "第 281 輪：內嵌 pci.ids 完整離線對照表（2,519 家廠商、21,619 個裝置、快照 2026.10.01，取 BSD-3-Clause 分支）。兩層擔保寫進值裡：社群登錄檔查得到名字，不等於本程式驗證過那個名字。",
                "第 282 輪：README 逐域展開的產生器入版控（Tools/gen-readme-domains.py，--check 一有漂移就非零退出），並納入 CI 的十類守門。文件從此不是手寫同步的產物。",
                "第 283 輪：內建知識表有了清冊（BuiltinKnowledgeInventory）——那句手寫的「內建表有哪些東西」改成算出來的，保證等級與快照日期變成資料而不是形容詞。過程中修掉一個靜態初始化順序的地雷：日期屬性宣告在集合之後，集合建構時讀到的是 default，日期悄悄變成 0001-01-01。",
                "第 284 輪：PCI 名稱查詢把「手工表」與「登錄檔」分開數——同一個名字不再有兩條查詢路徑輪流回答；出處段落用共用常數產生，讓寫入端與回收統計的讀取端不靠相鄰中文猜。",
                "第 285 輪：修掉一個「讀不到被算成命中」的真缺陷——net.oui 的統計改看結構化欄位。WMI 失敗時值是空的，舊碼用字串比對分類，空字串落進「其餘算命中」，於是「一次查詢全部命中」和讀取錯誤同時印在畫面上。修之前先用探針重現，不是看到可疑就改。",
                "第 286 輪：知識表收錄率補齊三張先前沒列的表（SMART 屬性、BugCheck 停止代碼、BugCheck 符號名），並修掉「守門與申報一起多算 1」——計數器把 switch 運算式主體的箭頭也當成 case，宣告值與錯誤的實測值互相印證，兩邊一起錯。真相是 19/19/14，不是 20/20/15。",
                "第 287 輪：事實集的四個基本形狀變成守門——非 Present 必須說得出理由、鍵名與取樣時刻不得留空、數值不得是 NaN 或無限、豁免表的每一條都要對得上目錄且理由不得是佔位字串。從此「沒有報錯的不知道」不再可能。",
                "第 288 輪：README 第六點三節的逐鍵後設資料從 197 筆手寫來源擴到 970 把鍵（名稱 962、出處 807、擔保 786），做法是把建構子引數真的解析一遍，而不是用逗號切字串。同時修掉一個會把表格撐破的產生器缺陷（跨行的字串串接被當成單一引號字面量），並補上「每一列都要是單行」的守門——舊守門用的樣式能跨換行，看不見這種破法。",
                "帳面：測試 7,040 到 7,149 綠、事實鍵目錄 1,108 到 1,131 把、動態家族 48 到 49 個、覆蓋申報已檢視基線 390 到 408。這一版沒有新增任何硬體通路：新增的全是「把已經存在的東西說清楚並守住」。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.99",
            Date = "2026-10-27",
            Title = "EDID CTA-861 擴充塊落地、VIC 知識包，與兩個「安靜地講錯話」的缺陷",
            Items =
            [
                "第 276 輪：EDID CTA-861 擴充塊十把鍵（edid.cta.rev／ycbcr420／vcdb／vsdb.hdmi／hfvsdb／speaker／hdr／colorimetry／unknownblocks 與逐 VIC 家族）全部落地，解碼器與知識表各成一檔並註冊進規格引用覆蓋檢查。VIC 知識表收錄規格定義的全部 154 個編號（1–127 與 193–219），也是本專案唯一分母可確認的知識表，因此收錄率報得出來。",
                "順手照出兩個實質缺陷，都有本機真 EDID 當證據。一是 HDR 能力卡從來沒有找到過 HDR 區塊：舊碼在資料塊集合裡找資料塊標籤 6，而那是保留值，HDR 靜態中繼資料其實是標籤 7 加延伸標籤 6；同一段還有兩個欄位位移各差一格，亮度換算式也寫錯（規格是 50 乘 2 的 CV/32 次方：真機碼值 162 是 1670.8 nits，舊碼會算成 81.5），並且把傳統 gamma 的 HDR 範圍當成支援 HDR。",
                "二是 EDID 全解那把鍵的四個數字只有一個有來源：舊碼只數了顯示器台數，checksum 合格、HDR 區塊、CTA 擴充三個恆為 0 卻照樣印成量到 0——那個 0 剛好把上面那個缺陷藏在裡面。現在四個數字都由真的 EDID 數出來，讀不到就標讀取錯誤並寫明不是 0 台顯示器。",
                "順帶把三份「從登錄檔讀 EDID」的實作收斂成一份，依內容雜湊去重（本機六筆登錄項目其實只有三種內容）。同一份資料三種走法，遲早會漂移成三種答案。",
                "第 275 輪：接管併行自動化留下的社群與貢獻文件批，並補上六條守門把文件裡的「現在式數字」釘到版本與測試基線。最有價值的一條是 CI 過濾字串的類名必須真的存在——類名打錯時測試會零命中並回 0，CI 於是一直綠而什麼都沒跑。",
                "第 277 輪：README 對帳。收下重新產生的版本（鍵數、域數、家族數與執行期案例四個單一來源數字都對上），並把另外兩份文件停在舊版時代的統計補齊。",
                "界線寫進事實本身：VIC 只給時序文字不給像素時脈與前後緣（那要走詳細時序那條路，兩者不得互相代言）；FRL 速率只寫代碼，代碼到速率的對照表本版沒有出處收錄；未解讀的資料塊只列標籤號與長度，不命名。全部唯讀、零網路、零特權。",
                "帳面：測試 6,999 到 7,040 綠、事實鍵目錄 1,099 到 1,108 把、動態家族 47 到 48 個、覆蓋申報已檢視基線 381 到 390。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.91",
            Date = "2026-10-26",
            Title = "把兩把「鍵已登記、值待接入」的收口：SMART 查詢統計接真值、審計鏈互驗補生產端（第 274 輪）",
            Items =
            [
                "這一版不是加新功能，是補上專案自己申報過的兩個缺口。兩把鍵（SMART 廠商屬性對照的查詢統計、審計鏈與證據包清單的互驗）都登記在事實鍵目錄已久、產生它們的程式也早就寫好且有測試，但正式流程從沒有人生產——缺的不是那把鍵，是「什麼時候算得出來」。",
                "SMART 廠商屬性對照接真值：新增 headless 的 SMART 屬性列舉，只走 ATA 通道、專屬執行緒加外層六秒預算；NVMe 日誌頁在收集時一律不讀並把原因寫進事實本身（本機實測會卡在核心不可中斷等待，連工作管理員都殺不掉）。三態分開陳述：沒有 ATA 碟＝不適用、逾時＝讀取錯誤、讀到但零屬性＝未知；非成功態一律不帶數值，統計只在真的讀到屬性時才成立。讀取放在有名字的收集步驟而不是事實集的 getter——那個 getter 被畫面、命令列與報告反覆讀，放一條會阻塞的碟讀取進去，代價是每一次「看一下事實集」都可能付一次磁碟 I/O，而那種成本不會報錯，只會讓人學會不要點那一頁。",
                "審計鏈互驗補上生產端：新增證據包建立命令（--evidence-pack 目錄），一次寫出事實 JSON、審計鏈副本、逐檔 SHA-256 的 manifest 與互驗結果；寫完之後重讀磁碟再驗一次，不信任剛寫進記憶體的值。這是兩把鍵唯一的生產端——互驗比的是「會繼續長的審計鏈」與「某一刻封存的 manifest」，只有在建立包的那一刻兩者才是同一個瞬間的；拿當下的鏈去比過去的 manifest 會永遠對不上，而且那種錯在畫面上只是一個看起來很正常的真假值。",
                "互驗的時機寫成文件（docs/ULTIMATE-10000/CHAIN-VERIFY-DECISION-2026-10-25.md）：決定、理由、代價與「什麼情況下這個決定會失效」都寫明。代價是畫面的事實集看不到這兩把鍵的值——沒有包就沒有可互驗的對象，報告如實說「未建立證據包」比生一個看起來合理的值好。",
                "一條誠實界線寫進程式：檔案不存在不等於驗證通過。既有的審計鏈驗證器對「沒有檔案」回有效（空日誌沒有可被竄改的東西，那個語意是對的），但互驗問的是「有沒有一條真的鏈可以印證 manifest」——所以這裡自己判斷存在性，沒有鏈就標「無從互驗」並說出原因，不借用前者的語意把它講成通過。",
                "帳面：測試 6,969→6,993 綠、事實鍵目錄 1,098→1,099 把、覆蓋申報已檢視基線 379→381。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.90",
            Date = "2026-10-25",
            Title = "第二圈：自負載檢測進深測套件、四個可視化控制項與儀表板頁、匯出與報告擴充（第 272–273 輪）",
            Items =
            [
                "檢測域 12 項逐項查重——收口 3 項（整數單/多執行緒吞吐已被三處既有服務涵蓋、AVX-512 降頻效應已被向量授權降頻服務涵蓋，不重寫），新列 9 項＝5 個自負載服務：向量寬度吞吐（標量到 512 位元、單多執行緒，AVX-512 不支援時如實標不支援、不降級到 256 位元冒充）、快取帶寬階梯（L1/L2/L3，DRAM 層由既有串流帶寬收口不重測）、拷貝核心帶寬（CRT 路徑照實量 managed 呼叫到的實作、不自判編譯器選路）、TSC 跨核偏移（使用者模式沒有 rdtsc 指令，唯一誠實通路是既有的唯讀 MSR 橋——本行程自己的執行緒釘核取樣；橋不可用時整組如實標不支援）、逐核一致性與弱核偵測（偏差門檻是啟發式，值裡標「疑似被限流」不判決）。全部使用者明示觸發才跑、量測預算為常數、單元測試全走合成樣本不跑長負載。五個服務各配深測套件介接（介面卡照既有形狀），深測套件 38→43 項。",
                "可視化四個自繪控制項與一個新頁：核×時間熱圖（色階重用全站唯一來源——不得有第二份色階的教訓查證無違規；缺格留白不冒充、全缺欄壓縮不放大時間軸）、子彈圖（規格區間帶由呼叫端傳入，控制項不內建任何規格值）、日曆熱圖（只回有異常的日，空日留白不補 0；異常件數不是溫度，明文不套溫度色階）、統計過程控制圖（中位數或均值中心線加樣本標準差控制限，方法標籤畫在圖頂並註明「統計監看——不是規格判定」）、感測器儀表板新頁（四區塊全部回收既有服務零新增讀取，計時器只在頁面可見時跑）。",
                "介面三項加一項收口：首頁健康摘要卡（純六態計數、矛盾逐條報規則名、缺源明寫不扣分不點燈——不合成分數、不畫紅綠燈）；全域快捷鍵表（盤點結論：全站 XAML 零按鍵綁定、只有命令面板一組，這個盤點結論本身被測試釘住——日後有人加綁定會紅燈逼著更新表）；事實總表排序（狀態、值、鍵名三模式，未知模式退回目錄順序不靜默）；命令面板列為收口——Ctrl+K 的搜尋跳轉浮層已完整實作，未重複造輪子。",
                "匯出與報告：JSON 匯出帶 schema 版本宣告與四條相容性規則（未知版本如實拒收不硬讀、加法擴充算相容、語意變更必須升版）；選擇性匯出（--only 指定前綴，分母聲明「N 筆中的 M 筆」、零命中退出碼 2，部分報告不得冒充全量）；報告加封面節（工具版號、產生時間、匿名機器碼——從既有識別資訊單向派生、零新讀取）與系統摘要節（六態分布、逐域計數、重要發現——不合成任何評分）；報告鍵級差異對照（--diff-report，輸出只含鍵名與計數、新舊值一律不進輸出，值外洩有測試守門）。",
                "如實申報：本輪三個實作代理兩個逾時回收——工作樹盤點後發現工作近完成，由完成者代理逐檔驗證補齊（前任近乎零斷尾）；整合期發現追蹤鍵常數的命名必須配合鍵掃描器的形狀（名稱含 Key 的字串常數才掃得到），11 個常數統一改名後才註冊進目錄。",
                "帳面：測試 6,801→6,969 綠、事實鍵目錄 1,084→1,098 把、動態家族 42→47、覆蓋申報已檢視基線 365→379。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.89",
            Date = "2026-10-25",
            Title = "候選目錄入庫與第一圈收口：10,022 列、四方查重、30 筆新列與 SMART 知識包（第 268–271 輪）",
            Items =
            [
                "第四組規格庫入庫：ULTIMATE-10000（39 域、10,022 列、十二批展開）——目錄的帳本交給會自動跑的地方：新增守門驗算定義列去重不少於一萬、39 域編號自 0001 起連續無跳號、無候選鍵的列只允許出現在明文不做域。四方查重腳本實測：與既有鍵逐字撞鍵僅 8 筆、家族重疊 53 家族、淨新 9,809 筆——目錄列不是承諾，展開不是完工，圈選才開工。",
                "79 列查重標記逐列實證＝49 收口／30 新列，判定文檔逐列附檔案與行號證據；兩處判定錯誤當場更正並留檔：一處「全庫 0 命中」其實是 grep 大小寫誤判（實碼 Win32_Tpm，WMI 備援早已存在），一處引用了稽核工具「未入版控」的過期註解（該工具早已入版控且成常設守門）。判定文檔自身的統計自洽與證據可回訪也成常設閘——文件守文件。",
                "30 筆新列三批全收。檢測面 12 項：顯示模式清單與刷新率核對、音訊格式探測（共用模式純查詢，不佔用裝置）、插孔描述、端點音量靜音（只讀不寫）、觸控多點與筆壓軸、鍵盤重複率、會話期時鐘漂移（取樣窗不足 60 秒如實拒報）、登錄檔列舉延遲、服務相依深度、記憶體診斷結果交叉——全部唯讀、零網路、零驅動。",
                "硬體與韌體面：TPM 的 TBS 視圖與 Windows WMI 視圖對照（矛盾具名列雙方不仲裁）、dbt／dbr 兩個同構簽章資料庫（GUID 對 EDK2 查證；變數不存在標「韌體未佈建」而非讀不到）、TCPA 表與 TPM2 並存陳述（規格原文缺的欄位如實標未成文）、Boot 條目跳號（跳號是韌體的編號配置不是錯誤）、SGX EPC 逐區列舉、MMIO 洞盤點（描述元步長 20 位元組不是 24，本機真值人工核對）、SMBIOS Type 45 韌體清單全新解碼、FV 分解現況對照（同一份走訪結果的第三個消費者，不重讀快閃）、TCG log 逐事件類型統計、周邊韌體盤點存在面（不自述的裝置留在清單裡標不自述）、VBS/HVCI 狀態與未啟用原因面（未啟用不等於不支援）。",
                "作業系統與治理面：SPD 一致性審計加 Windows WMI 第四源（序號空殼視為缺資料、只出計數不列原值）、登入與裝置插入的時間窗交集（只出次數與存在性，帳號名、識別碼與時間點原值一律遮蔽）、已查詢 WMI 類別的未用欄位盤點（機器掃描實況對照）、報告匯出內嵌雜湊鏈（前份雜湊取自既有審計帳本，不發明第二個存放處；機讀格式刻意不加尾行以免破壞可解析性）、知識包版本演進與撤回流程成文並守門（新版包帶前版序列號、撤回入審計鏈）、事實總表頁走勢欄（沒有歷史的鍵如實留空）、PowerShell 模組補完 11 個逐域 cmdlet（各包裝 CLI headless 呼叫）。",
                "知識包第一批：SMART 六家廠商屬性語意表 140 列——raw 與 normalized 分欄陳述，供應商編碼差異（溫度字組次序、容量以 GiB 計等）寫進 raw 欄；逐家標出處（官方文件或開源解碼表，含抓取日期），查不到語意的屬性一律不收錄。顯示層已在屬性名解析生效（既有行為逐字不變）；查詢統計鍵本版如實申報「未被查詢」——同步直讀有卡死史，逐列統計等顯示層接線完成後接入，不造假查詢次數。",
                "如實申報：本版開發期間與機上的排程自動化代理兩度在同一棵工作樹併行（SGX EPC 逐區與 Boot 條目跳號兩項由它實作，重複部分按「保留已接線版」收斂，其未完成的半成品整批接手修好收編）；另審計鏈互驗輸入等既有缺口維持如實標「未取得」。",
                "帳面：測試 6,581→6,801 綠、事實鍵目錄 1,044→1,084 把、動態家族 28→42、覆蓋申報已檢視基線 327→365（每批都寫明是哪幾把、為什麼留未覆蓋）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.88",
            Date = "2026-10-25",
            Title = "文件也是介面：三語硬核說明、功能與數據辭典，與一個行為測試看不見的格號（第 267 輪）",
            Items =
            [
                "三份說明文件（繁、簡、英）擴寫成硬核版：每個功能寫出資料來源（哪個暫存器、哪個 WMI 類別、哪個 API）、解碼依據、顯示邊界，以及它刻意不做什麼；名詞第一次出現時以括號附上解釋，讓沒有硬體背景的讀者也能讀完。文件本身受機器守門：版號、測試數、下載連結、位元組數、版本沿革首筆只要有一處落後，測試就會紅燈。",
                "新增功能與數據辭典（docs/FEATURE-REFERENCE.md）：它是說明文件的反向索引——63 個可到達的畫面、139 個事實域、1,044 把編譯期事實鍵，逐項回答四件事：它是什麼、它從哪裡來、它憑什麼算數、拿它能做什麼研究。四件事缺一件就標「未成文」，不以聽起來合理的句子填空；凡是讀不到、量不到的地方，保留原樣。",
                "修掉一個行為測試看不見的缺陷：Present 幀節奏引擎以裸 vtable 呼叫 ID3D11DeviceContext，ClearRenderTargetView 的格號寫成 50——那其實是下一個同形狀方法 ClearUnorderedAccessViewUint，把渲染目標視圖當成無序存取視圖解參考，實機上以 0xC0000005 直接結束行程，深測整場陪葬。錯的是格號不是呼叫方式，行為測試看不出來，所以守門改釘原始碼：格號收斂成命名常量（ClearRenderTargetView 為 49、OMSetRenderTargets 為 33），並新增測試釘住字面。",
                "帳面：測試 6,580→6,581 綠。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.87",
            Date = "2026-10-19",
            Title = "證明而不只是陳述：韌體風險六把、周邊可更新性宣告，以及兩張安靜錯掉的匯流排表（第 264–266 輪）",
            Items =
            [
                "階段二的韌體風險陳述六把（fw.risk.facts.*：構成、等級、缺口、基線、差異、報告）。構成改用既有的 29 條對帳規則——每一條規則自己就宣告了它用哪些事實鍵、以及為什麼可以這樣比，規則集就是「分數由哪些事實組成」那份清單，不另立第二份（兩份清單遲早會不一樣）；等級只用「有沒有」判定：有矛盾項／部分未定／無法評估／全部一致。於是沒有任何需要圈定的權重與門檻。",
                "計畫原先把這一群寫成「解鎖條件是產品決定（權重與門檻由使用者圈定）」，實作時發現那個決定可以完全避開——「需要一個產品決定」有時候不是沒有選擇，是還沒找到不需要那個選擇的形狀。代價明寫進事實：等級陳述的是「證據能陳述到什麼程度」，不是風險高低；真的要風險分數（採購或稽核排序用）仍然需要一份有出處的權重表。",
                "風險的基線與差異：基線是 canonical JSON 加內容雜湊（sha256:），不含時間與機器識別，所以可以離線比對；差異只比對參與鍵、跨機器一律標「不適用」而不是給一個看起來合理的數字、也不建立因果。報告沿用既有的離線自足 HTML 產生器，尾端附可重算的內容雜湊，第三方可以自己核對。",
                "周邊韌體可更新性宣告（pdev.fw.updatable）：NVMe 讀韌體槽紀錄頁（log page 0x03：七個槽的版本字串、作用中槽與下次重置啟用槽）與 Identify Controller 的 OACS bit 2；ATA／SAS／SATA 讀 IDENTIFY DEVICE 的 word 83 bit 0（DOWNLOAD MICROCODE）與 word 69 bit 8（DMA 版）。三者都是裝置自述，不是驗證過的可更新性——「支援下載命令」不等於「原廠還提供更新」，也不等於「需要更新」；讀不到就是缺源，不代表不可更新。整片 0 的紀錄一律判成讀不到（部分控制器不轉送這一類命令時回的就是一片 0），不把零解讀成七個空槽。",
                "順手修掉一個安靜的缺陷：匯流排名稱表在專案裡有兩份，兩份都從列舉中段開始位移一格，而且彼此不一致——同一顆碟在兩個畫面可能標成不同匯流排（SAS 被講成 SATA、NVMe 被寫成「SCM/NVMe 類」）。以 Windows SDK 的 STORAGE_BUS_TYPE 逐項核對，並用本機 CIM 的原始值實測對照（NVMe＝17、SATA＝11，與列舉相符，錯的是我們的表）後收斂成唯一一份，SMART 直讀的通道分流與磁碟資訊頁都改呼叫它，並加守門「別處不得再寫一張數值到匯流排名的表」。錯的標籤不會讓程式壞掉，它只會安靜地把 SAS 講成 SATA。",
                "計畫庫的稽核搬進「會自動跑的地方」（第 264 輪）：十階段各 105 列、合計 1,050 個 ID 且編號連續、逐域區塊與輸出前綴對位、懸空依賴與依賴語法全部改成機器檢查，並附上稽核工具自己的自我檢查。原因是那支稽核工具有入版控卻沒有任何東西會跑它（沒有 CI、沒有腳本、測試不引用），於是它在階段目錄多出一份檔案之後連跑都跑不動，而沒有人知道。",
                "更正兩個被寫進永久紀錄的誤診：一是「本機兩個正則引擎都壞了」——實際上那個只允許一位數的樣式對 F10 回 false 是正確答案，壞的是樣式與把預期寫成 true 的探針（誤診比原本的錯更貴，它會讓一個能動的工具被寫成不可信）；二是帳本的「測試 +31 對上 18」不是帳目錯誤，而是拿「執行數的差」去比「單檔的方法數」。兩個更正都留著原本的錯誤紀錄並標明，不改寫已經發佈的歷史。",
                "畫面上一行落後三十幾個版本的版號（第 264 輪）：視窗與關於頁各寫死了一個執行期會被覆寫的舊版號字面值，所以沒有人發現它舊了。修法是不在檢視層寫版號，並新增守門「檢視的 XAML 不得留下舊版號」——允許寫、但不准寫舊的（只掃屬性值，不掃註解）。",
                "帳面：測試 6,454→6,580 綠、事實鍵目錄 1,037→1,044 把、覆蓋申報的已檢視基線 320→327（每一批都寫明是哪幾把、為什麼），階段二 105 列現況：75 把到位、24 把以既有鍵別名收錄、15 把待辦（其餘全部卡在需要 TBS 服務、需要載入驅動並提權、或需要離線知識包與規格文件）。",
                "如實申報的兩件事：審計鏈互驗的輸入（ev.chain.verify）目前只有測試在產生，正式流程沒有任何地方生產它，所以風險報告只能如實寫「未取得」而不是「沒有問題」——補它要先決定誰在什麼時機算互驗；另外本輪新增的讀取路徑沒有跑實機 golden（本機 NVMe 直讀已知會卡住，且專案的證據模式不由腳本啟動），因此它的「本機可量測」欄如實寫成「來源具備、實值待人工掃描」，不寫成完成。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.86",
            Date = "2026-10-18",
            Title = "看得見的完成與看不見的缺陷：事實總表頁、UEFI 變數通路三缺口、NVMe 探針外層預算（第 259–263 輪）",
            Items =
            [
                "事實總表頁（Views/FactAtlasView＋Services/FactAtlasService）：把編譯期目錄的 1,037 把事實鍵攤成一張可搜尋的表——分母是目錄而不是這一輪收集到什麼，改成後者它就會退化成「這次掃到什麼列什麼」，而那正是它要修的問題，並且畫面上看起來完全正常。逐域摘要把「收到」與「量到」分開列，讀不到的原因寫在名稱欄後面。",
                "「本次未收集」與「沒有實作」是兩件事：前者最常見的成因是需要驅動、需要提權、或要使用者自己按下量測，這一頁不猜是哪一種——猜一個原因比留白更糟。非 Present 的列一律留白成「—」，不得帶值也不得帶數字。",
                "故障排查嚮導（TroubleshootView）整頁寫完卻不在 PageRegistry 裡、沒有任何路徑到得了：接入導覽，並新增守門 ViewEntryGateTests——每個檢視要嘛在導覽註冊表，要嘛明文登記為獨立視窗或主頁分頁裡的卡片。",
                "UEFI 變數通路的三個實質缺陷（真機實測）：啟用 SeSystemEnvironmentPrivilege 的實作有四份而兩份是壞的（一份少查 GetLastError 等於假成功、一份根本沒啟用）；「先查大小再讀」把 GetFirmwareEnvironmentVariableEx 的屬性參數當成大小用，於是每個變數都回 null；db／dbx 用了錯的 GUID——EFI_IMAGE_SECURITY_DATABASE_GUID 才讀得到（實測 db 8,188 bytes、dbx 3,724 bytes）。三者合起來的後果是 uefi.db／dbx 與逐條清單從發佈以來一次都沒有真的讀到過。",
                "UEFI 變數通路的修法：新增 Services/FirmwareVariableAccess.cs 單一來源（權限啟用含 1300 檢查、緩衝重試、五種失敗原因各一句話、屬性只列原始值且不展開未對準出處的位元），四份實作收斂成一份，並加守門釘住「這個權限呼叫只能有一處」。錯誤碼是唯一能讓理由欄說真話的東西。",
                "EFI 變數面三把鍵收口（P2-082／089／090）：Windows 只有按名字讀寫 EFI 變數的公開 API、沒有列舉 API，本專案不使用未公開的 NtEnumerateSystemEnvironmentValuesEx。「Legacy BIOS 開機＝不適用」與「UEFI 開機但沒有列舉路徑＝不支援」分開陳述——壓成同一個會讓讀的人以為換一台機器就能看到值。",
                "開機條目家族補登記：uefi.boot.{編號} 一直在執行期產出而目錄與動態家族都沒有它（本機 0–6、8、9，中間跳號）。先前讀不到 EFI 變數，所以這個洞不會顯形；把權限與 GUID 修好之後，執行期對帳立刻把它照出來。",
                "NVMe 健康紀錄探針的外層預算：內層 CancelIoEx 能取消的前提是「呼叫會走到那次等待」，而實測本機 PhysicalDrive 2／4 卡在開檔或 IOCTL 本身，取消根本送不出去。後果不是「這一項讀不到」，而是整條收集鏈卡死——headless 模式跑 35 分鐘沒有輸出、行程連 taskkill /F 都殺不掉（停在核心不可中斷等待）。外層改用專屬執行緒加 6 秒預算：斷路器冷卻期間一顆碟最多洩一條執行緒，不吃執行緒集區。",
                "SMBIOS Type 19 記憶體映射（P2-024 sb.memmap.*）：回答「韌體說位址怎麼映射」，不是「有多少可用記憶體」——範圍含保留區，也可能少列，所以不與 mem.* 互相代言。兩個規格坑按規格處理：32 位元欄位單位是 KiB、擴充欄位是 bytes（弄錯差 1,024 倍且不會有任何錯誤訊息），0xFFFFFFFF 表示改用擴充欄位（不合計也不反推 4 GiB）。本機真值：1 段、0x100000000–0x8FFFFFFFF＝32 GB、分割寬度 4。",
                "熱管理可讀項盤點（P2-094 ec.thermal.readable）：問「有哪些路」不問「幾度」——韌體自述（SMBIOS Type 28／29）、作業系統 ACPI 熱區、以及本專案沒有 EC 那條路（「沒有這一項」與「這一項是 0」在畫面上長得一樣）。四種「沒讀到」分開陳述：路失敗／查成功但沒有這一項／查到但值回 0（0 K 不是溫度，不計入最高溫）／沒有那條路。",
                "階段二規格矩陣與實作逐列對帳成一把事實（P2-105 fw.doc.reconcile）：本輪現況 68 把到位、24 把以既有鍵別名收錄、22 把待辦；別名列附出處（檔案與行號），守門會驗檔案存在且行號在範圍內。FileVersion 欄位落後一版的問題一併修正（它只吃數字，表達不了版號尾碼）。",
                "測試 6,393→6,454 綠；事實鍵目錄 1,030→1,037 把（＋27 個動態家族）；未覆蓋且已檢視的基線 313→320（第六批三把沒有第二個來源可交叉——沒有列舉就沒有第二個視圖，所以留在未覆蓋而不是提高豁免表）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.85",
            Date = "2026-10-16",
            Title = "ULTIMATE-1000 階段一：契約、骨架、出處鏈與守門方法論（105 項）",
            Items =
            [
                "掃描骨架契約：IReadOnlyScanner 介面、逾時必須先宣告、還原契約、中斷保留——骨架只負責順序與還原，不判斷事實意義、不寫入。",
                "來源接縫：來源狀態與事實狀態分開、名稱重複拒絕後來的、主力→備援→三態全鏈留痕、離線掛載狀態與可用性分離、宣告與實際生產雙向對帳。",
                "六態收斂與申報：FactAvailability 六態為全專案唯一定義，格的傳播（取最弱者）成文，逐態計數（六態全在、未出現記 0）、失敗原因彙總、不可用查詢。",
                "出處鏈：spec.ref 家族八把鍵（條數／解析度／覆蓋／版本／係數／衝突／匯出出處）——SpecRefRegistry 早有 46 個解碼器註冊，缺的是把覆蓋面變成事實輸出。",
                "知識包與知識表：kp.* 六把鍵（版次／完整雜湊不截斷／快照／更新通道／換包審計／未收錄）、OUI 與 PCI 查詢三態（命中／未收錄→Unknown／無法解析→ReadError）。",
                "敏感度分級：L0–L3 逐欄標註、匯出預設遮蔽、L2 逐類解除且須留紀錄、L3 禁項掃描守門（含正對照）。L3 與其他三級的差別不是程度而是種類。",
                "寫入閘門與審計鏈：write.allowlist（未登記的動詞直接拒收）、write.count（被拒不是壞事但要看）、write.ledger（四欄缺一不可）、write.rollback、audit.head／verify／state_change／export、ev.manifest／chain.verify 互驗。",
                "出網政策：egress.allowlist 四種觸發只有使用者主動允許、egress.trigger 把「沒有通路」與「沒有觸發」分開、data.egress.report、report.class 由內容推導。",
                "韌性與降級：key.evolution（更名會讓歷史無法比較）、coverage.gap、diag.count（未接住的例外是本程式的缺陷不是機器的問題）、src.circuit、degrade.mode、fact.error.reason、src.retry、scan.failures。",
                "守門方法論：GuardPolicy（五模式、等級宣告含「守不住什麼」、白名單上限、誤報治理——放寬門檻一律不接受）、GuardRegistry 八條守門清冊、GuardBudget 時間預算。",
                "發佈與對外：build.singlefile／reproducible、release.verify、tests.baseline、license.notices、cert.plan、limits.public、contrib.guide、doc.reconcile。",
                "ULTIMATE-1000 階段二（韌體・開機鏈與信任根）開工：ACPI 表逐張解析與校驗、SMBIOS 結構與 WMI 對照、UEFI 映像 FV／FFS 分解、SPI 地圖與 BIOS 區雜湊、FIT／Boot Guard、微碼雙來源對帳、TPM 2.0 屬性與開機鏈重放、電池與 EC 狀態、周邊韌體版本盤點。105 列的實作鍵：61 把到位、24 把以既有鍵別名收錄、28 把待辦。",
                "TPM 讀值修正與備援通路：TPM_PT 屬性編號與 revision 語意整組照 TPM 2.0 Part 2 重對來源（原先實作／註解／fixture／文件四處一致地錯）；TBS 服務不存在時改走 Windows WMI（Win32_Tpm）備援，PCR 與事件日誌那一批標 NotSupported，不因為「有 TPM」就代填成支援。",
                "目錄與執行期對帳補洞：uefi.{db,dbx,kek}.count 與逐條清單先前只有執行期在產、目錄與動態家族都沒登記（掃描器只認字面）；補上字面宣告與家族登記，並加一條守門釘住「執行期產生的鍵都要被目錄或動態家族收錄」。",
                "測試 5512→6393 綠；事實鍵目錄 856→1030 把（＋26 個動態家族）；ULTIMATE-1000 階段一 105 項完成、階段二 105 列進行中。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.84",
            Date = "2026-10-15",
            Title = "儲存／安全／ACPI／視覺化／情境五域深化（第 484–523 項）",
            Items =
            [
                "儲存深化二：控制器拓撲、外接盒橋接晶片、Storage Spaces 拓撲、SSD 韌體問題表、WMI 交叉核對、DWPD 估計。",
                "安全審計深化：替代資料流、已安裝程式簽章、登入歷史聚合、服務二進位 ACL、PATH 可寫性、服務 SDDL——可寫是劫持面不是已劫持，未檢查不等於安全。",
                "ACPI 深化二：電源資源 _PRx、_DSM GUID、BGRT、SPCR、DBG2、表匯總——只做表頭層解碼，不碰 AML 本體。",
                "視覺化二：桑基資料流圖、時間×感測器熱力圖、拓撲樹狀圖（2D；3D 明文不做）——缺格必須是缺口。",
                "資料安全深化二：憑證自動更新、自簽憑證清單（不列主體名稱）、Smart App Control 三態、裝置安裝政策、摘要卡（聚合訊號不是分數）。",
                "情境包第三波：二手驗機精靈（不修復不優化、缺來源顯示為灰）、該不該修摘要、效能為什麼慢（排除法不是因果鏈）、供電穩嗎（觀察不是預測）。",
                "基線預測二與相關性：溫度外推附信賴區間、季節模式兩週門檻、開機自基線、資料品質具名列缺口、逐行程 DLL、句柄哨兵、相關性探索、負載分群。",
                "IN-007 逐條模組鍵與 DL-006 逐行程家族鍵：明細可被單獨選取與匯出。",
                // 本次文件更正（2026-10-14）：v2.84 以前各版沿革的鍵數沿用當時的舊計數基準
                // （例如 v2.84 宣稱 806、v2.72 宣稱 430），該基準無法再從程式碼重現——同一份
                // FactKeyCatalog.Keys 在不同 commit 上量出來的成員數是 183／215／245／274／304／
                // 324／354／375／389／411／433／457／486／567／602／635。已逐版改用本法重測值；
                // 註記①表示該版的增量沒有逐批 commit 可對帳（相鄰兩次量測點之間的累積差）。
                "檔案鑑識補 FS-002 Amcache：只答「裝了什麼」（條目數／版本分布／發行者分布），不答「跑了什麼」，不列完整路徑；空白欄位不併成未知；樣本 <20 自陳只作方向參考；未注入探針＝不適用。",
                "測試 4945→5072 綠；事實鍵目錄 602 把（＋22 個動態家族）。",
                // 2026-10-16：v2.84 這一節的逐項紀錄陸續長出來（523→550 項），試算表式的「鍵幾把、
                // 測試幾條」已經對不上——帳本的 +31 實跑是 +29，鍵數也已經走到 647。與其補一個
                // 會再過期的數字，不如把這句的適用範圍寫清楚：它描述的是本版<b>前段</b>（到第 523 項）
                // 的量測點。真正的鍵數以 FactKeyCatalog 為準、測試數以 TestSuiteBaseline 為準。
                "狀態補述（2026-10-16）：本版逐項推進到第 550 項；鍵數與測試數請以 Services/FactKeyCatalog.cs 與 Tests/TestSuiteBaseline.cs 為單一真相，上面的「測試 4945→5072」只涵蓋本版前段。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.83",
            Date = "2026-10-14",
            Title = "工程治理二（第 470–483 項）＋ NVMe 紀錄頁卡死修復",
            Items =
            [
                "工程治理二：CI 守門、PR/issue 模板、效能回歸容差、docs 連結驗證、SECURITY.md 披露流程、逐頁導覽、ARM64 路徑、Win10/11 分支守門、結構化 fuzz、真實樣本語料、覆蓋率、鍵 API 文件、快照互讀矩陣、SelfTelemetry 可視化。",
                "守門類只陳述狀態不執行；未施測（ARM64／Win 分支）一律標明；fuzz 與語料敏感資料必遮蔽；覆蓋率低不代表品質差要如實；未建立／未提供一律三態。",
                "修復（NVMe 紀錄頁卡死）：改走可取消的 overlapped I/O（FILE_FLAG_OVERLAPPED ＋ WaitForSingleObject ＋ CancelIoEx），結果回報儲存斷路器。原本看門狗「逾時就不等它」會讓卡在核心等待的執行緒永遠不釋放，每讀一次洩一條、把執行緒集區吃光——本機故障碟的 SRB_STATUS_SELECTION_TIMEOUT 就是這樣讓整套測試卡到連結果都印不出來。",
                "測試汙染：新增儲存讀取器接縫，讓只驗接線與鍵對帳的測試改走合成讀取器，不再對實機下驅動查詢。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.82",
            Date = "2026-10-14",
            Title = "離線分析、產品平台與深測方法學（第 371–399 項）",
            Items =
            [
                "離線分析：離線 hive、.evtx 讀回、minidump 批次、BCD 審計、裸碟讀取、快照差異、寫入封鎖聲明。",
                "產品與平台：行程樹/工作集（opt-in L2）、系統呼叫延遲、UI 品質守門、多語系截圖基線、每頁首載預算、便攜/安裝雙包裝、升級測試、設定遷移、多語安裝器。",
                "深測方法學：DPC/ISR、跨 NUMA、熱時間常數、風扇曲線、核心間延遲、內容切換、中斷親和性、睡眠進出、環回吞吐、PSU 效率估計。",
                "安全收口：憑證漫遊（L2 只讀政策）、ESP 簽章基線。",
                "誠實邊界：絕不寫入來源（hive/裸碟唯讀）；擬合＝模型非事實；L2 opt-in 未同意永不執行；未施測一律標明；憑證永不匯出。",
                "測試 52 條（4770→4822）；事實鍵目錄 457→486 把。有效累計 398/600。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.81",
            Date = "2026-10-14",
            Title = "匯流排深化、工程治理與視覺化（第 346–370 項）",
            Items =
            [
                "匯流排深化：TB 安全等級／路由、USB4 埠能力、CXL DVSEC（代碼先行）、USB 描述元全解、USB 電源角色、Hub 電源管理、斷連重置計數、外接 GPU/HBA、USB 速度歷史。",
                "工程治理：效能 p95、版號語意凍結、已知不可為頁、鍵 semver、混合架構路徑、未施測聲明、知識表離線包、倉庫衛生、文件單一來源、corpus 貢獻包 v2。",
                "視覺化：開機甘特圖、能力雷達圖、歷史圖縮放、多軸對照圖、圖表主題匯出。",
                "誠實邊界：埠級速率需權限時不冒充相符；無硬體一律 N/A 但解碼器先行；政策類是宣告非量測；未施測一律標明；呈現層不新增判決。",
                "測試 44 條（4726→4770）；事實鍵目錄 433→457 把。有效累計 369/600。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.80",
            Date = "2026-10-14",
            Title = "效能觀測、深測第二波與治理收口（第 323–345 項）",
            Items =
            [
                "效能觀測：分頁池、記憶體壓縮、頁面錯誤、ReadyBoost、系統 handle、GDI 物件、頻率波動、計時器解析度、服務崩潰重啟史、狀態遷移頻率（推測級）。",
                "深測第二波：溫度響應矩陣、功率-頻率擬合、Vdroop（推測級）、記憶體保持、電池放電曲線、UPS 轉換、封包損失趨勢、原始資料包（匿名化）、多機對照矩陣、夜間自跑（明文不做）。",
                "治理與知識：規則候選輔助（人核可才入）、資料保留政策（裁剪不可逆、審計鏈例外）、文件-程式對帳（防文件說謊）。",
                "誠實邊界：需主動量測／捕獲者一律同意閘門（未同意永不執行）；擬合＝模型聲明非事實；Vdroop 與狀態遷移標推測級；計數 0 是值；不列行程名稱、介面名或 IP。",
                "測試 48 條（4678→4726）；事實鍵目錄 411→433 把。有效累計 344/600。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.79",
            Date = "2026-10-14",
            Title = "平台收口與儲存／情境收口（第 303–322 項）",
            Items =
            [
                "平台收口：Turbo 比率、能效曲線、MRC 盤點、記憶體延遲階梯、TLB 階層、逐核對稱、電壓事實、步進知識表、親和性審計、行程 NUMA 分布。",
                "儲存與情境收口：儲存磨損／TBW、SMART 掉電計數、NVMe sanitize 能力（只讀能力位）、NVMe 錯誤與補充、風扇軸承哨兵、溫度分位數基線、開機階段、換零件對照、壽命預估整合。",
                "誠實邊界：磨損是裝置自報估計非量測；掉電是累計值不推頻率；sanitize 只讀能力永不發命令；軸承退化是訊號不是判決；換零件『事實變≠換零件』；壽命『0% 不是無限』；Identify 位移未對準出處前一律留白。",
                "測試 39 條（4639→4678）；事實鍵目錄 389→411 把。有效累計 321/600。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.78",
            Date = "2026-10-13",
            Title = "平台擴充（第 293–302 項）",
            Items =
            [
                "平台擴充：驅動版本變更史、EOL 包版本化、AML 位元組統計、SMI/C-state 觀測、RAPL 功率牆、記憶體訓練、CPU 熱/NIC 慢/更新卡住引導與崩潰堆疊同意閘門。",
                "誠實邊界：RAPL／SMI／C-state 讀不到不代填；AML 只掃位元組統計不解碼本體；更新與堆疊項只讀不修復、未同意永不執行。",
                "測試 14 條（4625→4639）；事實鍵目錄 389→411 把。有效累計 301/600。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.77",
            Date = "2026-10-13",
            Title = "韌體與開機審計（第 253–272 項）",
            Items =
            [
                "生命週期與維護：OS／驅動／BIOS EOL、韌體公告、EOL 儀表、依賴完整性、安裝時長、驅動更新分類、更新大小、任務結果碼、隱藏任務。",
                "韌體與開機審計：BitLocker 保護器、UEFI Capsule／FMP、SPI Descriptor 權限、SMM 防護、dbx 世代、GPT、BCD、ELAM、WDAC 來源、開機鏈證據聚合。",
                "誠實邊界：EOL／公告為離線表且快照日期必印；BitLocker 金鑰永不輸出；Capsule 只在本機解析使用者供檔；SMM／SPI／GPT／BCD 只讀不寫不修復；ELAM 裝了≠在跑。",
                "測試基礎設施：把 xUnit 測試集合改為序列化，修復 36 執行緒高負載下 testhost 崩潰；測試仍只增不減。",
                "測試 15 條（4571→4586）；事實鍵目錄 375→389 把①。有效累計 271/600（v2.77 發版點：269 已過）。",
            ],
        },

        new ChangeEntry
        {
            Version = "2.76",
            Date = "2026-10-13",
            Title = "恢復深化與安全審計補充（第 223–252 項）",
            Items =
            [
                "恢復盤點（RC-002/003/004/005/006/007/008/009/010/011）：LiveKernelReports、WER、懸掛、PendingFileRename、WinSxS、還原點、備份、資源耗盡、逐行程 I/O、連結審計；只列計數、不刪除不修復。",
                "恢復／電源／顯示（RC-012/015/016、PW-001/004/005/006、GD-001/002/003）：系統目錄 ACL、VSS 供應商、MSI 孤兒、喚醒來源、SleepStudy、電源計畫漂移、Modern Standby、TDR、DirectX、熱插拔；不切換、不建立、不跑渲染。",
                "安全審計補充（SA-004/010/011/012/013/014/015/017/018/019）：COM 劫持、檔案關聯、ADS、簽章、帳戶、自動登入存在性、登入歷史、服務二進位 ACL、PATH 可寫性、WMI 永久訂閱。",
                "自動登入值永不輸出；COM／關聯／WMI 的覆蓋或存在不等於惡意；只列計數與三態，不列 CLSID、路徑、SID、使用者名稱或命令。",
                "測試 42 條（4494→4536，續至 4557 綠）；事實鍵目錄 324→354 把①。有效累計 249/600（v2.76 發版點：244 已過）。",
            ],
        },

        new ChangeEntry
        {
            Version = "2.75",
            Date = "2026-10-13",
            Title = "網路安全與最終盤點（第 203–222 項）",
            Items =
            [
                "網路安全與資產（NW-002/003/004/005/007/013/017/020、AU-003、WS-001）：DNS／hosts、SMB 硬化、防火牆、憑證時間線、Wi-Fi 設定檔、卸載全表、藍牙／印表機韌體、時鐘漂移、供電事件史；不出網、不掃描周圍。",
                "最終盤點（NW-008/009/010/015、WS-006/008/009/011、TM-001/002）：藍牙配對、USB 描述符、EDID 全解、魔術封包計數、LSA／CredGuard、AppX 簽章一致性、虛擬化矛盾、排程任務、時鐘源、RTC 漂移。",
                "誠實邊界：快取殘留＝Unknown；協商速度與 RTC 漂移需施測／重啟，限制已標註；AppX publisher 比對有誤報率；缺源逐項列缺源。",
                "測試 22 條（4451→4473）；事實鍵目錄 304→324 把①。累計至第 222 項、有效累計 219/600；授權維持 AGPL-3.0-or-later。",
            ],
        },

        new ChangeEntry
        {
            Version = "2.74",
            Date = "2026-10-13",
            Title = "盤點、治理與系統清冊（第 173–202 項）",
            Items =
            [
                "作業與資產盤點（NW-006/022、WS-002/007、MS-012、ST-016/019、PV-001/003、TM-004）：虛擬網卡、LPT／COM、服務依賴、傾印設定、NTFS 特性、磁碟交叉、舊式儲存、遙測政策、診斷記錄器、時區資源。",
                "網路與系統盤點（NW-012/014/016/018、WS-005、ST-013/015、PV-002/005、TM-003）：列印佇列、WOL、路由、感應器、事件通道、Storage Spaces、磁碟電源轉換、廣告／活動歷史、語音／輸入、NTP；全程唯讀、不出網。",
                "盤點與治理（AU-001/002、NW-011/019/021、WS-004/012/013、EV-004、MS-018）：APO 處理鏈、隱私開關、ICC、無線電量、USB 埠映射、自啟動、Minifilter、開機驅動、匿名化選擇器、結果哈希鏈。",
                "效能收口：儲存協定查詢斷路器（逾時才記、冷卻 10 分鐘、鍵含查詢）與 Win32_OptionalFeature 慢表合併查詢；暖機第二輪 LoadSoftwareFacts 約 13,140→1,095 ms，事實逐字不變。",
                "測試 4430 綠（本版累計由 4364→4451）；事實鍵目錄 274→304 把①。授權維持 AGPL-3.0-or-later。",
            ],
        },

        new ChangeEntry
        {
            Version = "2.73",
            Date = "2026-10-13",
            Title = "先進補充：快取、虛擬化、執行階段、拓撲與治理（第 163–172 項）",
            Items =
            [
                "平台與虛擬化：CM-005 CPUID leaf 0x04 快取共享拓撲（SharedLogical 只當上界）與 DV-002 巢狀虛擬化能力（Hypervisor／韌體／VBS／選用功能分開陳述）。",
                "執行階段與喚醒：DV-003 .NET／VC++ 執行階段版本不做 EOL 判決；PW-008 以 schtasks XML 唯讀計數 WakeToRun 工作，不列出名稱或命令。",
                "顯示與治理：GD-004 多螢幕排列／DPI 拓撲快照不記序號；DK-005 以正規化硬體描述產生匿名 ID；DK-009 記憶體 JSON 匯出／匯入往返測試。",
                "儲存與多媒體：SC-004 程序 I/O 計數器聚合不判根因；MU-003 PlayReady 登錄就緒不讀授權或內容金鑰；MU-006 空間音訊只讀端點宣告，不開裝置。",
                "測試 +30（4334→4364 綠）；事實鍵目錄 245→274 把①。跨越 v2.73 發版點（164）並維持 AGPL-3.0-or-later。",
            ],
        },

        new ChangeEntry
        {
            Version = "2.72",
            Date = "2026-10-13",
            Title = "生命週期、外部介面與自動化（第 113–142 項）",
            Items =
            [
                "生命週期／治理（EL-002/003、RS-008/009/011、PL-005/010、DS-002、DM-001、HM-002）：Office／瀏覽器版本不做 EOL 判定；機隊 CSV、diff JSON、報告版本比較、公告草稿皆零網路；DHA 未施測聲明、維護事件史、零寫入邊界、錯誤碼兩快照差異。",
                "外部介面／報告輸出（XT-001/002/004/005/006、RS-001/003/004/005/012）：C# 常數產生器、Python 離線 reader、本機檔案觸發、快照整合、schema registry、匿名求助範本、SVG、xlsx、列印版面、離線手冊；敏感值與路徑預設遮蔽。",
                "自動化與情境（AG-001/002/003/004/006/007、SG-001/003、MU-002、XT-007）：headless 模式目錄、YAML 子集組合、退出碼對照、stdin JSONL 批次、輸出輪轉、遠端查詢明文不做、開機／記憶體引導、HEVC/AV1 硬解能力、Sysmon 格式對照。",
                "效能收口：Authenticode 結果改以檔案指紋快取（路徑＋大小＋mtime＋動作），命中不改判定；XINSPECT_SIGCACHE=off 可 A/B 驗證。真實 usermode 更新路徑中位約 12.8s→7.7s。",
                "發版紀律修正：v2.71 Release 漏掛主程式的缺失已補齊並 HTTP 200 驗證；本版腳本明確傳三次 --asset，發佈後 API 再驗三個資產。",
                "測試 78 條（4204→4282 綠）；事實鍵目錄 215→245 把①。有效累計 139/600（本版發版點：134 項已過，含第 113–142 項）。",
            ],
        },

        new ChangeEntry
        {
            Version = "2.71",
            Date = "2026-10-12",
            Title = "情境、多媒體與維護（第 94–112 項）",
            Items =
            [
                "情境引導（SG-006/007/009/013/014）：藍牙、Wi-Fi、印表機、游標卡頓、白屏——PnP 名稱／類別比對只導航不下判決；0 是「沒比對到」不是「沒有」。",
                "多媒體（MU-001/005/007）：Drivers32 編解碼器清單、MMDevices 擷取端點計數（不錄音、不讀音訊內容）、Media Foundation（mfplat.dll 版本；不測播放）。",
                "匯出與查詢（RS-006／QS-007）：JSONL 串流（每行一物件、敏感值預設遮蔽、UTF-8 無 BOM、零網路）、查詢結果快取（事實指紋失效、殘留標 Unknown）。",
                "維護排程（DM-002/004/005/006/008）：Storage Sense、維護視窗、VolumeCaches 清理處理器、TaskScheduler 200/201 時間線、維護摘要——全程唯讀、不觸發維護。",
                "資料安全（DS-001）：BitLocker 卷級狀態（WMI 磁碟加密提供者；提供者不存在標 NotSupported、權限不足與讀取失敗分開；不讀復原金鑰、不讀 TPM 綁定）。",
                "查詢治理（QS-008/010、UF-005、PL-009）：查詢歷史（記憶體上限 50、不落盤、L1 標敏感）、文法版本（semver）、更新時間軸（收口 wu.history.*）、CLI 轉發單一實例（既有具名事件）。",
                "測試 +62（4142→4204 綠，含第 94–103 項）；事實鍵目錄 183→215 把①。有效累計 109/600（本版發版點：104 項已過，含第 104–112 項）。",
            ],
        },

        new ChangeEntry
        {
            Version = "2.70",
            Date = "2026-10-12",
            Title = "零信任與資料安全（第 67–83 項）",
            Items =
            [
                "零信任（ZR-001/002/007）：MDM 註冊狀態（Enrollments 登錄，UPN 不進值）、Entra／WorkplaceJoin 加入狀態（識別資訊刻意不讀）、遠端抹除通道聲明（本工具永不觸發抹除）。",
                "資料安全（DS-003/005/006/007/008/009/010/011/012）：EFS 憑證數、Windows Hello 註冊數（生物特徵永不讀）、憑證店時間線（store×時間窗，不列主體）、憑證自動註冊、自簽憑證數（不是危險判決）、PlayReady、TLS 明文停用、Smart App Control 三態、裝置安裝政策、資料安全摘要（分母不含自己）。",
                "查詢層補完（QS-004/006）：UnitConverter 單位換算層（倍率表＋溫度仿射，未知單位不猜）與 BuildPrefixIndex 域前綴索引（含建索引耗時）。",
                "誠實剔除：UF-002 失敗重試鏈與 HM-004 喚醒記錄為既有能力重複，不重做；DS-001 BitLocker 與 DS-002 DHA 需磁碟加密 WMI／TPM attest 通路，本機未驗證、列入後續不假裝做完。",
                "測試 +66（4022→4137 綠——含第 57–66 項的 QS／SE／RS／ZR／DL 十項）；固定鍵目錄 349→368。",
            ],
        },

        new ChangeEntry
        {
            Version = "2.69",
            Date = "2026-10-12",
            Title = "授權條款成文",
            Items =
            [
                "專案以 GNU Affero General Public License v3.0 or later 釋出（全文見 LICENSE）；三份 README 徽章、下載連結、版本沿革與授權段同步；csproj 加 PackageLicenseExpression=AGPL-3.0-or-later。",
                "第三人元件（Intel XTU SDK／LibreHardwareMonitor／TraceEvent／NAudio／WebView2 等）維持各自授權，不納入本專案的授權範圍；THIRD-PARTY-NOTICES.md 逐欄記載其授權與來源。",
                "授權全文、第三方義務與貢獻條款在這一版一次寫齊，往後每一版沿用同一份。",
            ],
        },

        new ChangeEntry
        {
            Version = "2.68",
            Date = "2026-10-12",
            Title = "Vol2 第 31–55 項：維護／執行環境／收尾三批次＋WPBT",
            Items =
            [
                "IN-009／008／005／006／003：除錯聲明（不反除錯）、設定自我修復（先備份留證再重建）、提權最小化審計（缺權限鍵逐名列出）、自我更新完整性（沒有通道就說沒有）、環境自我聲明（Hypervisor 未回報不猜，不是反 VM）。",
                "NG-003/004/005/001：進度記憶（審計 scope 計數）、報告整合（可用性分布）、導覽歷史（只進記憶體不落盤）、診斷樹導航（導航不等於背書）。",
                "HM-001/002/008/004：未知裝置（缺驅動不等於故障）、錯誤碼分組、裝置樹總覽、喚醒記錄（powercfg 原樣輸出不解析在地化文字）。",
                "FS-008/011/013：BITS 佇列（標準事件碼分組，不讀下載內容）、安裝痕跡（MsiInstaller 1033-1036，產品名 L1 敏感）、隱私禁項邊界成鍵＋禁項掃描白名單宣告檔。",
                "UF-006/009/007/010：更新來源（公用／WSUS／政策停用分開）、服務堆疊版本、更新通道（政策釘版本如實）、更新健康儀表。",
                "DL-003/008/009/010：符號路徑、線程池（本行程界線）、GC 模式（不當洩漏判決）、模組衝突（同名不等於惡意）。",
                "QS-002／SE-010：來源信任分布（只列分布不給分數）＋WPBT 表存在性（由 acpi.tables 推導，只宣告存在不解析內容）。",
                "覆蓋申報補 25 條單一來源豁免（每條寫明為什麼無法交叉）；測試 +61（3994→4055 綠）、固定鍵目錄 306→338。",
            ],
        },

        new ChangeEntry
        {
            Version = "2.67",
            Date = "2026-10-12",
            Title = "Vol2 第 21–30 項：PCIe 能力鏈＋PPTT／Server 角色深化",
            Items =
            [
                "SB-007..014：ECAM 組態空間 legacy＋extended 能力鏈，SR-IOV／ACS／L1SS／DPC／VC／AER 全欄位與 revision 框架；能力存在與啟用分開陳述，無 ECAM 一律三態。",
                "AC-017：PPTT 拓撲解碼（處理器／快取節點）與 OS 邏輯處理器數並列；不一致不挑邊，兩個來源都如實列出。",
                "SV-002／004／009／012／013：IIS 應用池、DNS 區域、Hyper-V 交換器、角色服務與授權狀態；角色缺席＝不適用，授權不讀產品金鑰。",
                "SV-006／007／011：檔案／列印共用、Server Core 判定；共用只列名稱不披露本機路徑。",
                "ACPI 表列舉移進 LoadUsermodeFacts（GUI／CLI 同源）＋acpi.table 動態家族；UEFI Boot#### 掃描加 0x20 上限，修 20 輪掃描編排效能預算（89s→1s 量級）。",
                "測試 +60（3934→3994 綠）；固定鍵目錄 288→306。",
                "IN-009 跟進：除錯偵測聲明（in.debug）——被除錯是事實不是入侵，不做反除錯；＋1 把鍵（306→307）＋3 條測試。",
            ],
        },

        new ChangeEntry
        {
            Version = "2.66",
            Date = "2026-10-11",
            Title = "P0-09 知識表離線更新包（零網路不破）",
            Items =
            [
                "知識包載入層（EG-002／P0-09）：knowledge-pack.json（與執行檔同目錄）——格式＝包版本＋生成時間＋表集合＋serialNumber；完整性＝serialNumber 由「不含 serialNumber 的 canonical JSON」以 SHA-256 推導，同一組輸入得同一份文件；缺 snapshotDate 整包拒收（讀者無從判斷它多舛）、serial 不符拒收並並列兩個值、缺檔＝內建表繼續服役並如實声明（內建快照於 v2.66）。",
                "零網路原則不破：沒有更新通道——包由使用者手動換檔；換包動作走既有 AuditLogService.Append 進審計鏈（append-only、雜湊鏈可驗、--verify-audit 可在 App 外驗）；壞包不記錄（鏈保持原狀）。knowledge.pack.status／tables 兩把固定鍵，零動態家族。",
                "測試 +7（3896 綠）；固定鍵目錄 243 → 245。",
            ],
        },

        new ChangeEntry
        {
            Version = "2.65",
            Date = "2026-10-11",
            Title = "P0-02 FIT 表（開機信任根目錄）＋Boot Guard 界線",
            Items =
            [
                "FIT 解碼（FW-001／P0-02）：快閃尾端 0x400 內向下找 _FIT_ 簽名（16 位元組對齊，經既有 SPIBAR MMIO 後端——WinRing0 內嵌 v2.43 的通路），FWI 版面逐欄：標頭 0x20（BaseAddress u64／Size u32／Signature／Flags）、條目 Type u16／Size u16；型別名收錄微碼／Co-Security ACM／Platform Boot Policy／BIOS Startup／RAM Init／Text Mode／Version／TPM 設定，未收錄如實標。",
                "界線：只呈現「目錄上有什麼」，不判「是否被繞過」、不驗 ACM 簽章；Boot Guard profile 需要 flash descriptor（FLMAP／FMLF）佈局——未對準出處前不出值（如實 NotSupported；有 FIT 目錄不代表 Boot Guard 啟用，兩件事）；驅動未載＝通路三態（本機 CLI 上下文即如此如實標 ReadError，真值等驅動就緒）。",
                "測試 +4（3889 綠）；固定鍵目錄 240 → 243。",
            ],
        },

        new ChangeEntry
        {
            Version = "2.64",
            Date = "2026-10-11",
            Title = "P0-10 第三方授權成文＋P0-07 錯誤聚合（CLI 面）",
            Items =
            [
                "第三方授權清單（EG-018／P0-10）：THIRD-PARTY-NOTICES.md 成文——執行期 7 元件（LHM 0.9.6/0.9.4、WebView2、System.Management、TraceEvent、NAudio、ServiceController）與建置/測試期 4 元件，授權（MPL-2.0／LGPL-WinRing0 兩層來源／MIT）與義務逐欄；對帳測試把 csproj 的每個 PackageReference/PackageDownload 釘進清單——加套件沒寫進來＝紅燈（法務界線硬性）；清單明示「是事實摘要，不構成法律意見」。",
                "錯誤聚合（UX-010／P0-07 的 CLI 面）：CLI --errors——跑一次完整收集，把非 Present 的三態（讀取失敗／權限不足／不支援／未知）集中成清單、逐項帶原因；零錯誤＝空清單如實顯示（不是隱藏頁面）；退出碼 0＝全 Present／2＝有三態事實／1＝致命。聚合本身零 I/O；重試（唯讀重掃）屬 UI 面，本版未做——界線如實記在 ROUND 文件。",
                "測試 +8（3885 綠）。",
            ],
        },

        new ChangeEntry
        {
            Version = "2.63",
            Date = "2026-10-11",
            Title = "P0-03 監聽埠三方對照：socket × 行程 × 簽章",
            Items =
            [
                "監聽埠三方對照（SA-008／P0-03）：回答「這台機器在等誰連入」——TCP 只取監聽中（連線表狀態字串是本機化文字，PortUsageService.TcpStates 對齊）、UDP 整表皆監聽語意；socket×行程×簽章三條腿：前兩條重用既有 PortUsageService（IP Helper＋PID→名稱，不寫第二份 P/Invoke——SV-001 教訓），第三條走 v2.56 抽出的 KernelModuleService.VerifyGenericAuthenticode 共用核心。",
                "鍵面：net.listen.count／entries／unverified 三把彙總固定鍵＋逐埠 net.listen.{proto}.{port} 動態家族（18→19：埠集由機器狀態決定，編譯期列不完——家族理由寫進 FactKeyCatalogTests 註解）。明細列最新 15 條並標敏感（含映像路徑）。",
                "界線寫進值裡：取樣瞬間必標（不是持續監控）；只列舉不阻擋、不主動連線；PID 競態或高完整性行程讀不到映像記 Unknown——「映像讀不到」不是「未簽章」；簽章未通過＝攻擊面事實不是中毒判決；被 hook 的表 API 偵測不做（超界聲明）。",
                "本機實測（Server 2025）：TCP 76＋UDP 31＝107 條監聽；含 Clash 核心（簽章未通過→待查證）、svchost（通過）、PID 4 核心持有（映像不適用）。",
                "測試 +6（3877 綠）；固定鍵目錄 240 把。",
            ],
        },

        new ChangeEntry
        {
            Version = "2.62",
            Date = "2026-10-11",
            Title = "P0-01 TPM 事件日誌重放比對（第三者驗證）",
            Items =
            [
                "重放器（FW-002／P0-01）：TCG log（既有 Tbsi_Get_TCG_Log 通路）逐事件模擬 extend——PCR_new＝Hash(PCR_old∥digest)；模型假設寫進 SpecRef 與值裡：PC Client 起始值（PCR0＝0xFF…FF、其餘 0x00…00）、EV_NO_ACTION（type 0x03，含 Spec ID Event03）不延伸、log 沒有該 bank digest 的事件跳過。解碼器層純計算（合成事件鏈金標：單鏈已知答案、起始值、NO_ACTION、越界 PCR）。",
                "比對：SHA-256 bank 逐顆（0–23）重放值 × TPM 實讀值——一致／不一致／log 未覆蓋／實讀失敗四態如實分列；tpm.replay.summary 摘要＋逐顆 tpm.replay.pcr.sha256.{i}（照 tpm.pcr.* 先例：索引插值鍵不入靜態目錄）。接線在啟動序列 TPM 之後（同 TBS 通路共用 internal 存取器，不寫第二份 P/Invoke）。",
                "界線：不一致＝事實，不是「被入侵」判決——重放模型（起始值／跳過規則）影響結果，log 不完整或平台未延伸某些事件都會造成不一致；一致是強訊號（log 與 TPM 實讀互相印證）；log 缺＝無法重放，不是「量測鏈完整」。",
                "實機交叉：RealHardware 特徵測試跑真 TBS——只驗良構（摘要＋24 顆、log 至少覆蓋一顆 PCR；TBS 不可用時如實單筆）；真實 log 的逐顆比對結果屬機器狀態，在 App 內可見。",
                "測試 +11（3871 綠）。",
            ],
        },

        new ChangeEntry
        {
            Version = "2.61",
            Date = "2026-10-11",
            Title = "P0-04 藍屏考古：Minidump 讀取＋bugcheck 解碼",
            Items =
            [
                "Minidump 讀取（RC-001／P0-04）：C:/Windows/Minidump 唯讀列舉＋PAGEDU64 檔頭解碼——bugcheck 代碼 u32@0x38、四參數 u64@0x40/0x48/0x50/0x58；位移不是背來的：以本機五個真實傾印（0x124 WHEA／0xA IRQL／0xCE 驅動卸載）逐欄驗證。x86 的 PAGEDUMP 版面未對照——如實不解碼。",
                "bugcheck 代碼→符號名知識表 60＋條，逐條出自 Microsoft Learn「Bug Check Code Reference」（2026-10-11 抓取）；未收錄的代碼回「未收錄（不猜名稱）」＋原碼十六進位。",
                "界線：解碼不是診斷——只回答「這台機器藍過幾次、錯誤代碼是什麼」，不宣稱根因；日期取自檔名慣例（MMDDYY）與檔案寫入時間並列；目錄不存在＝好消息如實列（沒有核心傾印紀錄或被清過，兩者分不清、不猜）；參數可能是核心位址——樣本標敏感、匯出預設遮蔽。",
                "本機實測：5 份傾印全解出（09-03 兩份 0xCE、08-23 一份 0x124、06-17／08-22 各一份 0xA），Win 15.26100。",
                "測試 +14（3860 綠）；事實鍵目錄 233 → 236。",
            ],
        },

        new ChangeEntry
        {
            Version = "2.60",
            Date = "2026-10-11",
            Title = "收 v2.56 交接的兩件遺留：事件標註上畫面＋磁碟深掃明示入口",
            Items =
            [
                "事件標註上畫面（BL-007 的 UI 面）：WHEA／TDR／非預期關機／藍屏四類事件與溫度／負載曲線同一個時間軸，列在歷史頁新卡（最多 30 筆、每筆帶時間與一句話）；HelpCatalog 條目與英文標題同步。界線：標註只說「那個時間點發生了這種事件」，不建立因果（非預期關機也可能是停電、電源、硬體或驅動）；事件記錄讀不到如實標示，不畫成 0 筆；記錄被清理會說「記錄可能被清理」。",
                "磁碟深掃明示入口（SG-002 的 --deep）：CLI --disk-usage [--deep]——預設只掃暫存與傾印根；--deep 明示加入使用者設定檔、深度 6（整份遞迴要數十秒，這就是它不進啟動路徑的原因）。只讀排行，不刪任何東西——命令沒有任何刪除路徑；說明文字與 Help 都明說。",
                "測試 +9（3846 綠）。",
            ],
        },

        new ChangeEntry
        {
            Version = "2.59",
            Date = "2026-10-11",
            Title = "Vol2 批次 B 第三波：卷冊層（MFT 統計＋USN 日誌狀態）",
            Items =
            [
                "卷冊層上線（FS-006＋FS-014）：對系統碟發兩個唯讀 FSCTL（常數與結構對準 winioctl.h——GET_NTFS_VOLUME_DATA＝CTL_CODE(9,25,BUFFERED,ANY)＝0x90064、QUERY_USN_JOURNAL＝CTL_CODE(9,61,BUFFERED,ANY)＝0x900F4；NTFS_VOLUME_DATA_BUFFER 96 位元組、USN_JOURNAL_DATA V0 48／V1 56／V2 80 位元組字首一致）。MFT 卷冊統計：有效長度、記錄大小、記錄數估算（長÷大小，未逐條解析）、叢總數與自由數；USN：日誌啟用與否、跨度、上限、配置增量。fs.mft.stat／fs.usn.state 兩把固定鍵，零動態家族。",
                "界線寫進值裡：記錄數是估算不是解析（MFT 逐條解析屬明示觸發，本版未做）；USN 是日誌的存在性與規模不是內容（內容讀回屬 FS-005，本版未做）；只掃系統碟（多卷冊屬明示觸發）；卷序號是機器識別資訊，刻意不列；日誌未啟用（1179）如實標 NotApplicable——不是「沒有檔案變更」；刪除進行中（1178）標過渡狀態。",
                "接線：NtfsVolumeFactsService 走 LoadFsForensics 共用入口（UI 與 CLI 同源）與 AllFacts；開檔用 GENERIC_READ＋共用讀寫、用完即關。",
                "本機實測（Server 2025）：MFT 2,041.8 MiB・記錄 2,090,752 估算・叢已用 52.8%；USN V2 啟用、跨度 34.5 MiB——V2 輸出 80 位元組以 V1 字首解析（winioctl.h 原文欄序核對）。",
                "測試 +12（3837 綠）；事實鍵目錄 231 → 233。",
            ],
        },

        new ChangeEntry
        {
            Version = "2.58",
            Date = "2026-10-11",
            Title = "Vol2 批次 B 第二波：Prefetch 檔名層（MAM 容器不解壓，如實）",
            Items =
            [
                "Prefetch 檔名層（FS-003）：列舉 C:\\Windows\\Prefetch\\*.pf，每檔只讀前 80 位元組交金標檔頭解碼器；Win10/11 的 MAM 壓縮容器辨識得出但刻意不解壓（沒有引用檔案清單與卷冊——LZXpress 解壓屬明示觸發範圍），未壓縮 SCCA 頭解出執行檔名與路徑雜湊（v17/23/26/30/31 五版本，對準 Zimmerman Prefetch 庫逐欄）。fs.pf.count／formats／latest／sample 四把固定鍵，零動態家族。",
                "界線寫進值裡：檔名存在＝曾被預取，不等於執行成功；時間是檔案寫入時間（系統於關機/定期寫入，近似不是精確時刻）；空目錄＝沒有預取資料，不是「沒有執行過程式」（Server 2025 的 SysMain 常停用——本機實測即空目錄，服務如實標 NotApplicable）；檔頭讀不到的檔案計入略過數如實列。",
                "接線：Prefetch 走 LoadFsForensics 共用入口（UI 與 CLI 同源）與 AllFacts；Amcache（NT hive 解析器）與 Prefetch 壓縮內含解壓仍屬明示觸發。",
                "測試 +15（3825 綠）；事實鍵目錄 227 → 231。",
            ],
        },

        new ChangeEntry
        {
            Version = "2.57",
            Date = "2026-10-11",
            Title = "Vol2 批次 B 第一波：檔案鑑識主線（Shimcache／MountedDevices）＋隱私禁項機制化",
            Items =
            [
                "Shimcache 解碼（FS-001）：AppCompatCache 登錄值唯讀讀回＋金標解碼器（版面對準 Zimmerman AppCompatCacheParser 逐欄——Win7 x64 路徑在值內絕對位移、Win10 家族執行旗標在資料 blob 尾端 4 位元組）；fs.shim.count／latest／sample 三把固定鍵，條目明細串在值裡（本輪零動態家族）。界線寫進值裡：執行痕跡≠執行成功（快取可能殘留，不是中毒判決）、時間是檔案修改時間不是執行時間、只讀 CurrentControlSet。Win8/8.1 條目版面未對準出處前不出值（如實標不猜）。本機實測：Server 2025 解析 1024 條（表頭申報 1734，落差如實並列——值被系統截斷或尾段未寫）。",
                "MountedDevices 掛載對照（FS-009）：HKLM\\SYSTEM\\MountedDevices 全值列舉——碟號指派（4 位元組磁碟簽章＋8 位元組分割區起始位移）與磁碟區 GUID 路徑（UTF-16 原樣解碼，跳脫名不代譯）；fs.mount.count／letters／volumes。界線：這是安裝以來掛載過的歷史對照，拔掉的裝置條目會留下，不是現在在線清單。本機實測：7 碟號＋3 磁碟區（含 USBSTOR 裝置路徑）。",
                "隱私禁項機制化（FS-013）：跳轉清單、最近文件與執行習慣追蹤面、縮圖快取這群來源的明文內容本工具不讀，禁令機器釘死：掃描器對假內容咬人（正對照）＋正式碼全庫零命中（負對照），禁項表只許增不許減。",
                "接線：兩組事實走 LoadUsermodeFacts 共用入口（UI 與 CLI 同源）與 AllFacts；Prefetch／Amcache 等要讀檔的 L2 來源屬明示觸發，不在啟動路徑上。樣本條目標敏感（路徑可能含使用者名，匯出預設遮蔽）。",
                "測試 +29（3810 綠）；事實鍵目錄 221 → 227。",
            ],
        },

        new ChangeEntry
        {
            Version = "2.56",
            Date = "2026-10-11",
            Title = "Vol2 三批次：自我完整性／判斷層（自基線與範圍）／伺服器與情境＋SBOM",
            Items =
            [
                "自我完整性組（IN-001/002/004/007/010）：自身二進位 SHA-256 與設定檔雜湊對帳，基線存在既有審計日誌裡（append-only、雜湊鏈可驗）——不新增第二套基線儲存；CLI --integrity-baseline 是唯一寫入路徑，明示觸發而不是偷偷記。另加 token 特權報告（提權／完整性層級／啟用特權數）、載入模組簽章與側載候選（路徑判定不是惡意判決）、一頁摘要。界線寫進值裡：雜湊證明「這份檔案現在是什麼」，不是防篡改保證。",
                "判斷層（BL-001/004/007、QS-001）：自基線引擎把歷史倉每個指標算成本機自己的中位數／P95／平均±標準差，樣本不足 30 點如實標「不給半條基線」；異常評分＝最新一點對基線的最大 z 偏差（分數不是診斷，偏差大只代表跟自己的過去不一樣）；事件標註把 WHEA／TDR／非預期關機／藍屏映到時間軸且不建立因果；事實鍵物理合理域檢查（超域標 Unknown 待人工看、不改寫成 0，無規則不等於沒問題）。",
                "CVE 離線對照（SE-002）只交付框架、不塞資料：離線表格式（快照日期缺漏即拒收）、載入器、組建號數字比較（字串比較會把 26100 判在 9000 之下）、命中一律標「待查證」。隨程式出貨的表是空的——se.cve 如實說「還沒有資料，不是沒有問題」。沒有來源的 CVE 清單比沒有這張表更糟。",
                "伺服器與情境 ＋ SBOM（SV-014、SG-002、SG-011、RS-002）：SV-001（角色盤點）早已存在（role.surface／role.installed.*），故只補聚合摘要（裝了不等於配置好；服務沒在跑也可能是刻意停用）；「磁碟為什麼滿」只讀排行不刪任何東西（預設不掃使用者設定檔，深度上限與略過的讀取都寫進值裡）；「為什麼當」＝四類事件的事實面（觀察不是診斷）；SBOM 走 CycloneDX 1.5，serialNumber 由內容雜湊推導（同一組輸入得同一份文件），CLI --sbom 匯出。",
                "逐項明細全部收斂回彙總值：這一輪沒有新增任何動態家族（家族家數有上限守門；16 → 18 的調整屬於同時進行的另一批工作，已在測試註解說明那兩個新家族為何真的無法靜態枚舉）。事實鍵目錄 208 → 221（新增 13 把固定鍵），並修掉目錄排序與家族上限兩處既有紅燈。",
                "接線：全部新事實走 LoadUsermodeFacts 共用入口（UI 與 CLI 同源）與 AllFacts；鍵範圍檢查與能力矩陣同款派生（輸入是前面各組的聯集、不含自己——無遞迴）。磁碟掃描留在便宜路徑（暫存與傾印根）。",
                "測試 +82（3781 綠）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.55",
            Date = "2026-10-11",
            Title = "寫入稽核卡＋能力矩陣卡＋GPU 在場事實＋本地安全審計組",
            Items =
            [
                "寫入稽核上畫面（韌體安全頁新卡）：WriteGate 帳本逐筆攤開——時間／目標／呼叫者／內容／✓✗ 成敗，唯讀收集時如實顯示沒有寫入。通知由 ReloadInto 的 finally 統一發，畫面永遠是「本次執行」。「點頭之後到底寫了什麼」從此不只 CLI 看得到。守門 +2：卡片與通知接線不得拆除、投影逐筆成敗分明。",
                "本機能力矩陣上畫面（韌體安全頁新卡）：v2.52 的九條 cap.* 從長清單裡提出成一片——顯示「可用」才是真的量到過、三態是環境沒有或通路未就緒、「無法判定」是來源鍵缺席。守門 +2：投影九行全在、卡片接線不得拆除。",
                "硬體 GPU 在場事實（display.hw.gpu）：「沒有硬體顯示卡」是觀察到的 Present 事實而不是三態——缺席的是卡、不是讀取。GPU 實測類功能依這條判斷本機能不能量，不靠例外回頭猜。守門 +3：有卡帶名稱與計數、只有虛擬顯示如實說沒有、基本顯示不算硬體。",
                "本地安全審計組（SA-001/002/003/005/007）：IFEO Debugger／Winlogon Shell／AppInit_DLLs／輔助功能 Debugger／系統代理五個收集器上線——登錄檔持久化劫持面唯讀掃描，命中＝攻擊面事實非中毒判決（輸入法等合法軟體也會掛）；讀不到三態不猜；WinHTTP 二進位 BLOB 佈局未對準公開文件，如實標注未解析。新分類「本地安全審計」進韌體安全頁；鍵 17 把（目錄 15＋sa.ifeo. 家族）。守門 +10：fixture 注入全走注入探測不碰真登錄檔。",
                "測試 +17（3699 綠）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.54",
            Date = "2026-10-10",
            Title = "發版流水線一支腳本：預檢→全綠→tag→發佈→上傳→驗證",
            Items =
            [
                "新增 Tools/release.ps1：把发版的手動十二步收成一支命令——預檢（版號六處＋三份 README 徽章/連結/註腳/沿革＋基線常數逐項比對）→ 全量測試以 trx 計數器為準（failed/error/notExecuted 任一非零即中止）→ commit→ tag→ push（lightweight tag 顯式推＋ls-remote 核對，今晚 v2.53 真的漏推過一次）→ dotnet publish 單檔→ README 位元組數自動同步＋docs commit→ publish_release.py 三資產上傳（逐資產大小對帳）→ verify-release.ps1 收尾。任一步紅立即中止，不带病发下一版。",
                "Tools/publish_release.py 從工作區腳本升級入庫：token 一律 git credential fill、永不回顯；Release 已存在則 PATCH 並刪同名資產重傳；上傳後 size 與本地檔逐一核對（曾有靜默漏傳的教訓）。",
                "本版即由腳本自身發佈（吃自己的狗糧）；-DryRun 只跑預檢＋全套、-SkipTests 僅供 DryRun 後立即接真發。",
                "關於頁新增「檢查更新」按鈕（使用者指定；因同檔改動提前併入本版）：點擊才向 GitHub Releases API 發一次 GET 查最新版本號——不上傳本機任何資料（資料主權聲明同步成文，UpdateCheckService 登記進 opt-in 允許清單）。判定三態誠實：有新版／已是最新／查不到（網路不通、限流或解析失敗——如實顯示，不假裝已是最新）；版本比較逐段數字（2.10 > 2.9，字串比較會判反）；有新版時給「開啟下載頁」連結。守門 UpdateCheckServiceTests 5 條全走純函數不碰網路。",
                "守門 ReleasePipelineTests 3 條：腳本存在＋UTF-8 BOM＋每道歷史出過事的閘門標記都在（trx 計數／ls-remote／顯式推 tag／單檔 publish／REST 上傳／發佈後驗證／docs commit／RELEASE-FAIL 中止）；上傳腳本 token 走管道不回顯且逐資產驗大小；三份 README 主程式列的形狀必須仍是腳本正則能命中的靶子（形狀一变腳本會靜默漏改，由測試釘住）。",
                "工作樹歸檔：根目錄散落的多份 HANDOFF／PROGRAM／CODE-REVIEW／TASK-GAP 歷史文件移入 docs/archive-2026-10/（內容原樣保留、不刪除），隔離的 .orphaned-tests 一併歸檔，4 個建置暫存 _verify_probe/ 刪除（約 190MB）；csproj 補 docs 目錄排除——歸檔裡的歷史 .cs不是本體編譯單位，預設 glob 吞進去會直接破壞建置。",
                "測試 +8（3679 綠）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.53",
            Date = "2026-10-10",
            Title = "算繪快照守門：HeatScale 系像素基線進倉庫",
            Items =
            [
                "新增 Tests/HeatScaleRenderSnapshotTests.cs（主綱 §5.7）：熱區圖、逐核液柱、空板誠實路徑三個場景算繪成固定尺寸點陣圖（RenderTargetBitmap 走 MILSW 軟體光柵化，不經 D3D），PNG 位元組取 SHA-256 與倉庫內 Tests/RenderSnapshots.baseline.json 逐案比對。既有測試驗資料契約與繫結不炸；『顏色悄悄換了』『圖例長歪了』這類像素級回歸只有真的畫出來比對才抓得到。",
                "輸入全凍結：固定假核心資料（含一格無讀值走『—』誠實空格、物理 8 核補兩格）、深色佈景＋藍色強調（不隨其他 WPF 測試殘留）、Motion.Suspend 停動畫、固定版面尺寸。實測連跑多次 hash 相同；負對照測試過——把基線改成錯 hash 即紅、還原即綠。",
                "更新機制是故意設計的一等公民：XINSPECT_RENDER_SNAPSHOT_UPDATE=1 時重生成並寫回基線檔。快照基線與繪製機器的字型／WPF 光柵器版本綁定，換機紅燈時的正確動作為重生成後親眼看過新畫面再 commit 基線——這是『故意更新』，不是放寬守門；缺基線檔時測試直接紅並給出指令，絕不靜默綠。",
                "測試 +4（3671 綠）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.52",
            Date = "2026-10-10",
            Title = "能力矩陣 cap.*：一眼分清「環境不支援」與「通路未就緒」",
            Items =
            [
                "新增 Services/CapabilityMatrixService.cs（主綱 §5.11）：九條 cap.* 事實把散在各頁的「後端可用性」彙總成一片可查詢的矩陣——MSR／MMIO／PCI 設定空間／I/O 埠／SMBus／TPM／UEFI 變數／WMI／PMU。使用者看到「不適用」時能立刻分清是環境沒有這個東西（沒有 TPM 晶片）、通路沒就緒（驅動沒載）、還是收集沒跑到（來源鍵缺席）。",
                "這一版不新增任何探測：每條 cap.* 都是既有來源鍵的彙總，來源翻成三態 cap 跟著翻，來源量到 cap 才可用——彙總層不重新解釋環境，就不會和來源事實打架。來源鍵缺席時如實 Unknown＋「無法判定」：缺席不讀成不支援，也不讀成可用，與 v2.36 六態守恆同一條線。",
                "接線：AllFacts 併入矩陣（輸入為來源群、不含 cap 行，杜絕迴圈），韌體安全頁經 FirmwareSecurityRows 自動多出「能力矩陣」分類，不動 XAML。鍵以 MatrixRow 字面值呼叫並補掃描樣式——覆蓋申報（目錄≡掃描）繼續罩住彙總鍵，「申報看不見的生產」這條專案最貴的缺陷線不因彙總層而破口。",
                "守門 CapabilityMatrixTests 6 條：九列鍵名固定、Present→可用並繼承數值、來源三態原樣搬運（不準變可用）、缺席→Unknown＋無法判定、九鍵已登記目錄、AllFacts 接線與免迴圈源碼斷言。",
                "測試 +6（3661 → 3667）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.51",
            Date = "2026-10-10",
            Title = "寫入閘門最小版：每次硬體寫入自動記帳，CLI 可申報",
            Items =
            [
                "新增 Services/WriteGate.cs（主綱 §5.3 最小落地）：MSR／PCI 設定空間／I/O 埠的每一次寫入都進帳本——時間、目標、呼叫者類別、寫入值、成功或失敗。閘門做在 WinRing0Bridge 底層而不是各服務：實測全庫 17 個寫入呼叫點（PMU 編程 8、RDT 5、SMN／iMC／SMBus／CMOS／TopDown／DRAM 各 1）全部經過橋接的三個寫入 API，在底層收口意味著新服務不可能「忘記接閘門」——漏接線是這個專案最貴的缺陷類別，閘門的設計把它變成結構上不可能。",
                "界線說清楚：同意閘門（危險操作要使用者點頭才跑）在服務層，沒有被這一版取代或繞過；WriteGate 只回答「點頭之後到底寫了什麼」。帳本在記憶體、每輪收集重置（ReloadInto 開新帳——上一輪的寫入不冒充這一輪）、上限 512 筆且截斷時在描述裡明說。",
                "申報面：CLI --json evidence 輸出新增 writeAudit 欄（本次執行的寫入稽核摘要）；跑前先重置保證「本次執行」四個字是真的。UI 頁面的寫入清單留給後續輪（這一版先把資料結構與守門立住）。",
                "守門 WriteGateTests 4 條：①源碼級正對照——橋接的 WriteMsrPair／WritePciConfig／WriteIoPortByte 三個方法體各自必須含 WriteGate.Record（刪掉 Record 行就紅）；②Services/ 內除橋接與閘門外不得出現 Ring0 原生寫入委派（WriteMsr.Invoke 等六個名字）——第二組直接寫入口無處藏；③帳本記錄成敗且描述如實；④上限截斷如實說明。",
                "測試 +4（3657 → 3661）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.50",
            Date = "2026-10-10",
            Title = "建置警告清零＋警告基線守門（沒有東西在數＝沒有守門）",
            Items =
            [
                "主專案 13 條編譯警告全數修掉並重建實測歸零：CS8604／CS8629（可空直接 dereference，各自補明確的 null 分支或模式匹配）、CS0219（未使用變數：UefiSignatureFactsService 的 attrib、MemoryPoolService 的 perf 結構——後者連帶删掉整條誤導注釋）、SYSLIB0057（X509Certificate2 檔案／位元組構造函數在 .NET 10 已過時，改 X509CertificateLoader.LoadCertificateFromFile／LoadCertificate——DeepAccess 自簽 CA 的裝庫路徑行為等價）、CS9191（QueryInterface 的 IID 參數 ref→in，QI 不寫回 IID）、CS8600／CS8602（可空推導與shader 位碼 null 收口）。",
                "順手收掉兩顆會真炸的隱患：SmartFailingNowFactsService 的 probe() 傳入者回 null 時原本直接 .Value 崩（現改為明確的 ReadError 三態條目）；thresholds（0xD1 門檻表）讀不到時原本被當非空傳進評比值——現在門檻缺失如實標「不比對門檻，只列屬性現值」，不是靜默比對出錯誤結論。",
                "新增 WarningBaselineTests：對主專案跑一次真的小組建（獨立輸出目錄 obj/_warncheck/，不碰開發中的建置產物），以「檔案(行,欄): warning 代碼」去重計數（MSBuild 會依 pass／_wpftmp 重複輸出同一條 4 次，去重才是真數——實測 52→13）；基線設 0：任何新增警告讓全套紅，明細直接列在紅燈訊息裡。與測試數基線同款成功模式：先有數字，才守得住。",
                "測試 +1（3656 → 3657）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.49",
            Date = "2026-10-10",
            Title = "三方對帳收口：執行期真正產生的鍵 vs 申報的鍵，逐鍵比對",
            Items =
            [
                "新增 FactKeyRuntimeReconcileTests：把 v2.36 的「目錄≡掃描」與 v2.47 的「執行期接線」拼成完整三方——用 App 啟動與 CLI --json evidence 同一條唯讀路徑跑完三個入口（驅動後端組 ReloadInto、usermode 組 LoadUsermodeFacts、平台組 LoadPlatformFacts），把執行期真正產生的鍵集合與目錄＋動態家族＋條件白名單宣稱的集合逐鍵比對，雙向都要零差集。第一次上線就抓出兩批「天天在生產、覆蓋申報完全看不見」的執行期鍵：驅動組 137 把（pci.dev.／reconcile.／sio.hwm.／audio.endpoint.／drvinsp.／storage.reliability. 等）、平台組 77 把（asset.field.／role.installed.／monitor.／numa.node.／display.adapter.／mon. 等）——共 214 把無主鍵。",
                "214 把拆成兩類收口。可靜態枚舉的 106 把補進全鍵目錄（153 → 170），掃描器（CoverageService.ScanFactKeysFromSource）加六個定向樣式追上「鍵以字面值傳給 helper」的生產寫法（SupportedBit／BuildFact／CollectSigList／MSR 元組表／Bool／ServiceFact），NumaTopologyService 把 key + \".xnode\" 串接改成字面鍵讓掃描器認得。真動態的 13 個家族（成員由機器／匯流排／安裝清單決定，編譯期數不出來）進新設的 FactKeyDynamicCatalog 登記——每個前綴要寫「為什麼動態＋成員由什麼決定」的理由，前綴本身必須在 Services/ 原始碼掃得到（殭屍前綴紅燈，登记表自己也被守），上限 16。",
                "接線入口補齊與漂移修掉：測試用的掃描器副本（FactCoverageReportTests）原本自己維護一套樣式、和生產掃描器已經漂移（2.45 加樣式時只加了一邊）——改為直接呼叫 CoverageService.ScanFactKeysFromSource，單一來源不可能再各掃各的。已接線入口的核心鍵另設反向抽查（wired 清單）：usermode 六支服務承諾「讀不到標三態不是不產」，鍵消失＝接線掉了，紅燈指名。",
                "對帳類跑真 WMI／MMDevice／驅動會話，與並行批次會互相干擾（本輪實測：第一次並行跑抓到假缺口、單跑全綠）——整組歸入禁並行集合（CollectionDefinition DisableParallelization），代價是多幾秒但不再假紅。",
                "測試 +4（3652 → 3656）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.48",
            Date = "2026-10-10",
            Title = "審計鏈的 App 外驗證入口（CLI --verify-audit）＋本機 API 的顯式決定",
            Items =
            [
                "CLI 新增 --verify-audit [日誌路徑]：逐筆重算審計日誌的雜湊鏈（序號連續＋PreviousHash 串接＋內容重算），輸出 fileExists／chainValid／checkedEntries／failureReason。退出碼 0＝鏈完整、2＝鏈斷或檔案損毀、1＝致命。審計日誌從「能產生」補上「能在 App 外被第三方驗證」——能產日誌卻不能證明日誌沒被改，可證明性主張就打了折。本機現況實測：687 筆、鏈完整、退出碼 0。",
                "誠實界線釘進測試：日誌檔案不存在時輸出 fileExists:false＋說明「還沒有任何審計事件」，不是空陣列假稱「驗證通過」；篡改中間一筆，輸出指出斷在第幾筆（改該筆雜湊也逃不過下一筆的 PreviousHash 斷裂）；損毀檔案標為無效而非 0 筆的「完整」。",
                "LocalApiHandler 寫入 WiringDecisions 判定登记表：HTTP 監聽殼刻意不啟動是決定不是遺漏——開監聽等於新增本機攻擊面與外洩路徑，屬需要使用者點頭的產品決定；事實的 headless 出口由 CLI 承擔，README 本機 API 節改寫為這個明確說法（原文「啟動方式隨 CLI 整合輪再定」已由這一輪的 --verify-audit 收掉）。登记表驗證同步支援非 Service 結尾的能力類別。",
                "測試 +4（3648 → 3652）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.47",
            Date = "2026-10-10",
            Title = "Uncore 事實接線＋孤兒服務完整性網（判定登记表：沉默不是選項）",
            Items =
            [
                "UncorePmuService 接進證據實驗室：新增 pmu.uncore.platform／pmu.uncore.ratio_limit／pmu.uncore.perf_status 三把事實鍵（目錄 150 → 153），與效能天花板頁顯示的是同一對 MSR，但這裡讓它們進快照、CLI 與覆蓋申報。平台白名單判定先行——未收錄的平台整組 NotApplicable、一個 MSR 位址都不碰（套用別平台的位址只會讀出垃圾值）；驅動未就緒回 InsufficientPrivilege（可恢復的狀態）；讀回全 0／全 1 標 NotSupported 不當成真實值；個別讀取失敗標 ReadError 帶後端細節。",
                "接線當場被自家掃描器糾正：第一版把鍵經局部函數傳入，事實鍵目錄逐鍵相等測試紅——「登記在目錄、掃不到生產」是 2.43 覆蓋申報缺陷的同款變形。鍵一律改寫成建構呼叫上的字面值，讓覆蓋申報的掃描器認得。",
                "新增 Services/WiringDecisions.cs 判定登记表：把「做了但刻意不接線」從沉默變成寫下來的決定。登記四筆並寫明重新接線的條件——AmdSmuService（SMN 信箱的讀取協定本身就是 PCI 寫入，統一寫入閘門落地前不進自動管線）、LoopbackSignalService（WASAPI loopback 是主動捕獲系統音訊，該走使用者觸發的量測入口，不是啟動即跑）、CorpusUploadService（上傳通路依資料主權原則刻意不實作，接線等於把半成品的外傳擺上畫面）、FakeCapacityTestService（寫入操作必須留在有同意閘門的互動路徑）。",
                "新增 Tests/ServiceOrphanGateTests.cs（4 條完整性網）：Services/ 每個公開 *Service 類別要嘛被生產碼引用、要嘛在登记表有判定——三選一，沉默不是選項；登记表每筆要對應真實類別且仍未被接線（真的接上了還留著也紅燈，防登记表腐化）；理由少於 20 字或含「待補」紅燈。掃描器第三次踩到「檔案級不夠準」：DeepAccessService.cs 尾端宣告 ScmDriverService、同一檔第 60 行 new ScmDriverService() 是真實生產通路，整檔排除會誤報孤兒、整檔放行會放過註解散文——改為行級判斷（跳過註解、類別宣告與同名建構子簽名）。正對照釘住：掃不到任何服務時測試自己紅，不會靜默假綠。",
                "UncorePmuFactsTests 6 條：未收錄平台一個 MSR 都不讀（用呼叫清單做正面證明）、驅動未就緒自帶原因、讀到的值文字與數值如實、全 0 標未實作、個別失敗不污染另一條、本機真實 CPUID 冒煙。",
                "測試 +10（3638 → 3648）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.46",
            Date = "2026-10-10",
            Title = "發佈後驗證腳本與發佈一致性守門（先把發佈管線修好再走）",
            Items =
            [
                "新增 Tools/verify-release.ps1（主綱 §5.9）：對最新 tag 的 GitHub Release 逐一驗證——README 裡每個下載連結真的存在、Release 資產大小與 README 表列的位元組數相符、版號六處（csproj／AboutView／三份 README 徽章）一致；匿名 API 在本機被限流回 403 時自動改向 Git Credential Manager 取 token。任一失敗非零退出。這一版對 v2.45 現況實跑綠燈，即本腳本自己的驗收。",
                "新增 Tests/ReleaseIntegrityTests.cs 三條：①README「位元組數為本版（vX）實際發佈」的宣稱版本必須與同檔下載連結的版本一致——先前出過的事故是升版號時「文字跟著跳、數字沒跳」，表裡放著上一版的大小；②宣稱版本必須等於專案版號（「本版」二字不能指著過去的建置）；③驗證腳本必須還在倉庫、沒被掏空，且帶 UTF-8 BOM——Windows PowerShell 5.1 讀無 BOM 的 UTF-8 會把中文當 ANSI 直接炸掉，這是本專案踩過多次的坑，把它釘成測試。",
                "本版刻意不加任何功能：主綱 T1-5 的立場——發佈流程不可靠時，後面每一版都在補洞。",
                "測試 +3（3635 → 3638）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.45",
            Date = "2026-10-10",
            Title = "環境假設守門（生產碼不得寫死開發機路徑）",
            Items =
            [
                "清掉兩處寫死使用者名稱的路徑：PaddleOCR-VL 的目錄由 「Environment.SpecialFolder.UserProfile」 推導、可用環境變數 「XINSPECT_PADDLEOCR_DIR」 覆寫，找不到 「run_ocr.py」 回 null（如實「辨識不了」，不假裝能用）；CPU-Z 候選清單刪掉硬編碼變體——上一條已由 SpecialFolder 推導桌面，同機重複、異機永遠指到不存在的位置。這與 v2.43 修掉的 WinRing0 快取路徑是同族缺陷：功能在開發機好好的，到使用者手上靜默失靈，失敗長得像「沒有這個功能」而不是「路徑假設錯了」。",
                "新增 Tests/EnvironmentGuardTests.cs：掃生產碼目錄（Services／Views／Controls／ViewModels／Models／Nav／Decoders／Bridge／BlueSquadron／Installer）的 .cs 與 .xaml，命中「磁碟機:\\Users\\<名字>」或「:\\Desktop\\<名字>」字面值即紅燈並列檔案:行號。合法形態不誤報：「%USERPROFILE%」 等環境變數佔位（負向預看 「%」）、「WindowsBuiltInRole.Administrator」 與 「BUILTIN\\Administrators」（角色與 ACL 名是合法詞彙，不是環境假設）、「Environment.GetFolderPath(…)」 推導寫法、註解行（文件描述這條規則的文字不該打紅守門自己）。",
                "白名單每筆必須附「為什麼不算環境假設」的理由且有上限（5，目前為空）；正對照（合成源碼必須被抓到、乾淨寫法必須不誤報）釘住守門有牙。",
                "測試 +3（3632 → 3635）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.44",
            Date = "2026-10-10",
            Title = "時間炸彈守門（測試方法不得同場相遇絕對日期與 UtcNow）",
            Items =
            [
                "新增 Tests/TimeBombTests.cs：測試方法不得在「同一個方法體」裡同時寫絕對日期（new DateTime(20xx…))與 UtcNow——前者的資料基準跟著日历走，後者的查詢窗以「現在」為錨，兩者相遇的測試寫的那天綠、隔天紅，而紅的不是服務是測試自己。這已炸過一次：TrendSentinelServiceTests 的資料基準寫死 2026-10-08、配 UtcNow ± 1 天的窗，隔天 UTC 05:00 起 8 條斷言同時紅（2.43 已修）。",
                "守門刻意做在「方法級」而不是「檔案級」：主綱的檔案級掃描把三支測試檔列為高危（同檔同時出現絕對日期與 UtcNow），方法級逐一核對後其中兩支是誤報——BenchLogTests 的固定時間是寫入讀回的往返、與同檔 UtcNow 不同場；HistoryAndEventsTests 的固定起點是純合成序列（統計桶化）、UtcNow 用在另一支測試。檔案級只有誤報、抓不到真炸彈，方法級才對得準。",
                "守門附正對照（掃描器抓得到雙信號方法）：用一段合成源碼餵給掃描器，確認它真的能把「絕對日期＋UtcNow 同場」的方法名點出來——不會靜默放過；另以兩段乾淨源碼（相對時間寫法／純合成基準）確認不误報。掃描器為啟發式（[Fact]/[Theory] 簽名起點、括號配對取方法體），邊界跑偏的最壞情況是多報而非漏報，正對照釘住它的牙。",
                "測試 +2（3630 → 3632）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.43",
            Date = "2026-10-10",
            Title = "核心熱區圖重做（格數由拓撲決定、色階單一來源）＋ESP 檔案層掃描＋WinRing0 來源內嵌",
            Items =
            [
                "核心熱區圖（CpuView／超頻頁／每核心明細三方共用同一支 Controls/CoreHeatmap）改為格數由拓撲的實體核心數決定（新增 PhysicalCores 屬性），不再由「感測器回了幾筆」決定：感測器少報幾顆時，缺的位置照樣佔一格並如實留白（中性底＋「—」）。把缺的格子拿掉，看起來會像「這顆處理器只有 8 核」——格數是拓撲事實，不是感測器當下的心情。",
                "新增 Models/CoreHeatModels.cs 的共用契約：ICoreHeatCell（Name／TempC／LoadPercent）由 CoreRow（感測器逐核列）與 CoreTempEntry（逐實體核心摘要）兩邊實作，格子因此只有一份畫法，兩種來源不可能各自漂移；CoreHeatCell 是活轉接——來源每秒改值時把通知原樣轉出（兩種來源的屬性名不同，統一在轉接層，不用讓樣板去認兩種名字）。CoreHeatLayout 把「幾顆核心排成幾欄」抽成可測的算式（32 核以內最多 8 欄、之後到 16 欄；整除優先、少留空格、形狀接近一塊晶片）——寫在版面事件裡就只能靠眼睛驗。",
                "色階收斂成單一來源 Controls/HeatScale.cs：核心熱區圖、逐核液柱（CoreColumns）與圖例都讀同一份錨點（30／45／58／68／80／92 °C），錨點對齊 Health.Cpu 的分級（同一顆核心的數字顏色與格子顏色不會各說各話，否則讀者得先決定相信哪一個）。顏色不隨主題或強調色走——換主題 70 °C 還是同一個顏色，讀者記住的色溫對照才不會失效。無讀值（null／NaN）回 null，由版面層以中性色表示「不確定」，不在色階層偷偷換成一個看起來像資料的顏色；墨色（InkFor）依底色亮度選深／白字，負載條底槽色跟著墨色走（黃綠底上白條會消失）。筆刷同色碼共用且凍結——這張圖每秒重畫。舊的 HeatConverter（第二份色階）刪除。",
                "每格的內容與說明：大字溫度、角落核編號（格子太小整條收掉，不留半截字）、底部 3 px 使用率條、滑過去的完整 Tooltip（沒有讀值也說清楚是哪一種沒有：沒有對應的逐核感測器 vs 有列但沒有溫度）；圖例由錨點推導（不另外抄一份溫度表）；統計列寫出最熱／最冷／平均與覆蓋率（有幾格有讀值）。沒有逐核溫度感測器的平台整張圖不出現；灰色格與「—」都代表拿不到讀值，不是 0 °C、也不是涼。",
                "修掉一個編號不同調的缺陷：CoreTempMapService 的逐實體核心摘要標籤原本從「核心 #0」起算，而感測器列與每核心明細都是 1 起算——同一顆核心在兩處差一號。改為 1 起算。",
                "新增 Services/EspScanService.cs（ESP 檔案層掃描，Velociraptor UEFI Artifacts 那條能力的唯讀版）：列舉 EFI 系統分割區上的 .efi 檔（名稱、大小、SHA-256）並與韌體 dbx 交叉引用。本專案早就讀 db/dbx，卻從來沒看過檔案層——Secure Boot 撤銷的是「特定雜湊的 .efi 檔」，那些檔就躺在 ESP 上，兩層對起來才答得出「這台機器的 ESP 上有沒有被 dbx 撤銷的檔」。分割區列舉／檔案讀取／dbx 讀取三個接縫供測試注入。",
                "XinSpect.Decoders/EfiSigList.cs 新增 DecodeSha256Hashes：只認 EFI_CERT_SHA256_GUID（C1C4F266-…）的簽章清單，每筆＝Owner GUID 16 位元組＋SHA-256 雜湊 32 位元組；非雜湊型的清單（憑證型 db／KEK）不在此列——那不是「雜湊對雜湊」能比對的形狀。附 SpecRef（UEFI Specification 2.10 §32.4.1）。",
                "ESP 掃描的誠實界線：命中 dbx 是攻擊面事實（該檔已被微軟撤銷），不判決「已中毒」；沒命中也不代表安全（dbx 只收錄已知惡意）。檔案讀不到逐項標注、不冒充掃完；dbx 讀不到時比對未進行、如實說明，不假裝比對過；找不到 ESP 標「不適用」（非 UEFI 開機是環境狀態，不是錯誤）；列舉失敗標讀取失敗、不猜。檔案數上限 64，超過如實截斷。",
                "接線：LoadUsermodeFacts 共用入口（UI 與 CLI 同源）；事實鍵目錄 143 → 146（esp.partitions.count、esp.files、esp.dbx；本版最終為 150，見接線守門一項）。",
                "WinRing0 來源內嵌（單檔發佈的實質修復）：先前 WinRing0Bridge 只在執行期讀開發機的 NuGet 快取，其中一條候選路徑還寫死了特定使用者名稱——發佈出去的單一執行檔在使用者端等於找不到驅動，MSR／PCI 設定空間／I/O 埠／MMIO 全數讀不到，而驅動就緒卡卻宣稱來源是「內嵌的 0.9.4」。csproj 新增 EmbedLhm094 目標（LHM 0.9.4 以內嵌資源跟著執行檔走，找不到檔案直接建置失敗）＋ PackageDownload [0.9.4]（只下載、不進編譯參考，不與 0.9.6 的參考衝突）。載入順序改為先內嵌資源、再退回開發機的 NuGet 快取；快取路徑一律由環境推導（NUGET_PACKAGES／UserProfile），不再假設使用者名稱。",
                "測試 +38。核心熱區圖 27（契約與雙來源讀得到實際數值、逐實體核心編號從 1 起算、無讀值不畫顏色也不說 0 度、沒有來源列仍佔一格並說清楚、來源每秒改值格子跟著通知、來源用別的通知名也跟得上、停用後不再跟著來源、欄數算式常見核心數 9 組、任何核心數都不吃格子也不留整列空白、色階兩端夾住且中段分得出來、墨色淺底深字深底白字、錨點與嚴重度分級同一條線、圖例一錨點一格且都取得到顏色、18 顆核心畫出 18 格且沒有繫結錯誤、感測器只回 8 顆仍畫 18 格且缺的如實留白、讀值比拓樸多不裁資料並在統計列說明白、沒有逐核感測器不畫格子也不假裝有溫度、集合就地新增格子跟著長出來）；ESP 掃描 8（dbx 金標逐筆解出小寫十六進位、非 SHA-256 清單不進雜湊清單、ESP 清單與 SHA-256 如實、dbx 命中是攻擊面事實不是中毒判決、dbx 未命中明說不代表安全、沒有 ESP 標不適用、列舉失敗標讀取失敗、檔案讀不到逐項標注）；內嵌 LHM 0.9.4 三條（資源存在且是 PE 映像、載得出 Ring0 的四個必要與三個選用方法、內嵌版本帶著 WinRing0 驅動資源）。測試 3590 → 3628，三份 README 的測試徽章同步（本版最終為 3630，見接線守門一項）。",
                "順手拆掉測試自己的一顆定時炸彈：TrendSentinelServiceTests 的資料基準原本寫死 2026-10-08，配上相對查詢窗（UtcNow ± 1 天）——寫測試當天樣本確實在窗內，隔天 UTC 05:00 起窗的起點就越過樣本尾端，8 條斷言同時紅，而服務本身沒有壞。改為相對時間（UtcNow − (筆數+1) 分鐘）。任何寫死的資料基準配上相對查詢窗都會這樣爛掉。",
                "接線守門（新增 Tests/WiringGuardTests.cs）：事實服務寫好了、單元測試也全綠，不代表有人呼叫它——實測掃出三支事實服務的生產引用數為 0（AudioEndpointFactsService／BootTimingFactsService／NetOffloadFactsService），而它們的事實鍵早已登記在目錄裡：目錄宣稱有、執行期沒人生產，覆蓋申報於是把從未生產的事實算成「已考慮」。這一版把三支接進 LoadUsermodeFacts 共用入口（UI 與 CLI 同源）與 AllFacts，並加守門測試：檔案內宣告的 *FactsService 類別若沒有任何生產碼引用即紅燈（以宣告的類別名為準而不是檔名——一個檔案可以宣告兩個服務，用檔名比對會把已接線的誤報成孤兒），白名單每筆必須寫出理由且有數量上限（目前為空）。順帶修掉掃描器的一個盲點：不可得 helper 以字面值傳鍵的兩種形狀原本掃不到，補上後找出 4 個「已生產但目錄沒登記」的鍵（net.offload、amd.sev_es.enabled、amd.sev_snp.enabled、amd.mem_enc.enabled），事實鍵目錄 146 → 150。",
                "測試 +2（接線守門 2 條：每個事實服務都必須被生產入口引用、白名單不得無限長大），本版合計 +40（3590 → 3630）。",
                "三支 DeepBench 真機測試（光柵／編碼／儲存→GPU 往返）的語意修正：它們原本假設「一定量得出數字」——系統重啟後本機只剩虛擬顯示轉接器（無硬體 D3D11 配接器），前兩支必然紅燈，而編碼那支用靜默 return 把缺件偽裝成通過。改為雙路契約：有硬體配接器就必須量出數字並與 CPU 參考核對；沒有就驗證「引擎帶著原因拒絕出數字」這件事本身。紅燈如實反映環境，綠燈不再對量測撒謊。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.42",
            Date = "2026-10-09",
            Title = ".etl 內容讀回——工具缺口清單 #4（寫得出、認得出、讀得回來）",
            Items =
            [
                "新增 Services/EtlReadbackService.cs：本專案寫得出 .etl（EtwTraceService 檔案模式）、認得出（IsValidEtl 檔頭驗證），這一版起也讀得回來——用 TraceEvent 的檔案模式把落地產物解析回事件統計：逐提供者事件數（多者在前）、事件總數、未解事件數、時間範圍。讀回用同一個引擎（TraceEvent 已在相依裡），schema 對得上；自己重寫解析器反而會造出第二份需要維護的真相。",
                "接線：LoadUsermodeFacts 共用入口（UI 與 CLI 同源）；軌跡資料夾裡還沒有 .etl 時如實標「還沒產生過軌跡，不是錯誤」；事實鍵目錄 141 → 143（etl.traces.count、etl.readback）。",
                "誠實界線：未解事件＝TraceEvent 沒有對應 schema 的事件，如實計數、不以 0 補、不丟棄假裝沒看見；全部讀回失敗時的事實帶 ReadError 與逐檔原因，不冒充已量到。",
                "測試過程中抓到並修掉一個會炸行程的真缺陷：把非 .etl 的垃圾位元組餵給 ETWTraceEventSource 會踩到 TraceEvent 的 finalizer 缺陷——半建構的來源物件被 GC 收走時在 Dispose(Boolean) 擲 NullReferenceException、炸掉整個測試主機（實測回合中止在 1288 筆）。修法：建構前先用 EtwTraceService.IsValidEtl 驗檔頭，垃圾永遠不進 TraceEvent。",
                "真機實測（真實 .etl、真實二進位）：系統現成 ReFSLog.etl 讀回 2 事件（Windows Kernel 提供者）、1 個未解事件如實計數、時間範圍正確——缺口閉環。",
                "測試 +5（空資料夾、垃圾檔讀回失敗如實、檔名列出、不存在檔回原因、無 ETW 工作階段的純契約）。測試 3585 → 3590 綠（全套 3591）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.41",
            Date = "2026-10-09",
            Title = "裝置安裝時間線（setupapi.dev.log）——工具缺口清單 #3",
            Items =
            [
                "新增 XinSpect.Decoders/SetupApiLog.cs（純解析器）：解析 Windows 裝置安裝記錄的區段標記（>>>／<<<）、裝置實例 ID（PCI\\、USB\\、ACPI\\、SWD\\ 等匯流排語彙）、起訖時間戳（yyyy/MM/dd 與 yyyy-MM-dd 兩種分隔都認）、結束狀態、!!! 錯誤行與 [Boot Session] 開機段歸屬。",
                "在地化防禦是這一版的設計核心：記錄的標籤文字（「Section start」等）隨系統語言變，字串比對會在別的語言上靜默失效——解析只認三樣語言中立的東西（標記符號、裝置 ID 語彙、時間戳格式），測試把標籤換成繁中在地化形狀也照樣解出時間與狀態。標頭原文照抄供人判讀，不解析。",
                "解析不出如實為 null（時間、狀態都是三值）；完全不是記錄形狀時如實回空。開發過程中測試抓到一個真 bug：record 的 with 表達式建立副本，「current = current with …」把更新留在副本上、清單裡仍是舊值——改為索引式清單替換。",
                "新增 Services/SetupApiTimelineService.cs：唯讀讀回 %WINDIR%\\inf\\setupapi.dev.log，產出 setuptl.sections.count（區段總數＋錯誤行數）與 setuptl.recent（最近 10 個區段的時間、裝置、狀態）。檔案不存在、無權讀取、讀取失敗一律三態；走 LoadUsermodeFacts 共用入口（UI 與 CLI 同源）。事實鍵目錄 139 → 141。",
                "誠實界線：這是「安裝歷史」不是「線上狀態」——曾經裝過不代表現在還在；記錄會被系統輪替清舊，看到的只是現存檔案的內容。",
                "真機實測（真實二進位、真實記錄）：解析出 376 個安裝區段、36 個錯誤標記行，最近區段的裝置與時間線如實呈現。",
                "測試 +9：解析器 5（真實形狀逐欄、在地化標籤混入、無時間戳、破折號日期、非記錄形狀）＋服務 4（事實形狀、無區段冒充、檔案不存在、來源 null）。測試 3576 → 3585 綠（全套 3586）。SpecRef 註冊 37 → 38 個受檢解碼器。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.40",
            Date = "2026-10-09",
            Title = "驅動檔靜態檢視（IOCTL 候選／裝置字串／BYOVD 交叉）——工具缺口清單 #2",
            Items =
            [
                "新增 XinSpect.Decoders/PeInspect.cs（純解碼器）：不載入驅動、不呼叫 IOCTL，只解析檔案的 PE 結構——DOS 頭／PE 簽章／選擇性標頭（PE32 與 PE32+）／區段表／匯入表（全零項終止、上限 64 條如實截斷），掃內嵌裝置與符號連結字串（\\Device\\、\\DosDevices\\、\\??\\，UTF-16LE 與 ASCII 雙編碼），並在 .text 內掃 CTL_CODE 編碼形狀的候選值。",
                "IOCTL 候選的誠實界線：Function 欄落在 0x800–0xFFF（微軟保留 0–0x7FF，自訂碼自 0x800 起）且 DeviceType 在公開的 FILE_DEVICE_* 範圍內才收；即使如此仍會有誤報（程式碼位元組可能湊成同形值），所以欄位命名是「候選」、畫面文字明說「候選不是確認」——要確認得反組譯分派表，那不是這裡的事。METHOD_BUFFERED／IN_DIRECT／OUT_DIRECT／NEITHER 與 FILE_* 存取欄逐欄解出。",
                "解析失敗如實回原因（不是 MZ、e_lfanew 越界、PE 簽章不符、魔術值未收錄），不猜其餘結構。註冊進 SpecRefRegistry（36 → 37 個受檢解碼器）。",
                "新增 Services/DriverInspectionFactsService.cs：對非系統目錄的載入模組（上限 8 顆，超過如實標截斷）逐顆讀檔檢視，與既有 BYOVD 封鎖清單雙道交叉引用（SHA-256 主、檔名輔——命中是攻擊面事實不是中毒判決，與 ByovdCompareService 同一條界線）；封鎖清單不存在時如實標注「沒有可比對的清單」，不假裝比對過。",
                "接線：走 LoadUsermodeFacts 共用入口（UI 啟動與 CLI 同源，v2.38 立的那個名字）——上一版把整組軟體事實留在 LoadSoftwareFacts（UI 專屬路徑）的接線會讓 CLI 拿不到，這次直接放進共用入口。事實鍵目錄 137 → 139（drvinsp.drivers.count、drvinsp.truncated）。",
                "裝置空間路徑正規化：核心模組列舉回來的是 \\Device\\HarddiskVolumeN\\、\\SystemRoot\\、\\??\\ 形狀的路徑，File API 讀不了——以 QueryDosDevice 對映磁碟代號後再讀；對不出來就原樣回傳讓讀取如實失敗，不猜。",
                "真機實測（真實二進位、真實 EnumDeviceDrivers）：非系統目錄模組 235 顆，逐顆解出 PE 結構、匯入表（ntoskrnl.exe 等）與裝置字串；路徑正規化讓「檔案讀不到」從必然變成例外。",
                "測試 +14：解碼器 6（金標 PE 逐欄、CTL 手算答案、篩選守門、雙編碼字串、解析失敗、非 NATIVE）＋服務 5（模組選取、清單讀不到、全在 Windows 目錄、檔案讀不到、BYOVD 雙道與清單不存在）＋路徑正規化 1＋既有接線守門。測試 3563 → 3576 綠（全套 3577）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.39",
            Date = "2026-10-09",
            Title = "UEFI 韌體磁碟區結構解析（FV/FFS）——工具缺口清單 #1",
            Items =
            [
                "新增 XinSpect.Decoders/UefiFv.cs（純解碼器）：依 UEFI PI 規格解析 FV 標頭（'_FVH' 簽章、Attributes、HeaderLength、block map、延伸標頭、FV 表頭校驗和＝標頭所有 u16 總和為 0）、FFS 檔案（FFS3 大檔的 ExtendedSize、資料有效位元、pad 檔不計、抹除極性的狀態位元反相）與區段樹（USER_INTERFACE 的 UTF-16LE 名在補零處停止；GUID_DEFINED 只列出引擎名與資料位移、不解壓；COMPRESSION 聲明解壓後大小、不解壓）。",
                "未收錄的檔案／區段型別代碼一律顯示原始 16 進位（「未收錄 (0xXX)」），不猜名稱——與 PciKnowledge 同一條規矩。解不開的結構如實停在當前位置並計入略過數，不繼續漫遊產生垃圾。",
                "註冊進 SpecRefRegistry（受機器檢查的解碼器 35 → 36 個），每個公開方法附規格引用；hardening 測試的期望清單同步。",
                "新增 Services/UefiFvFactsService.cs：唯讀讀回 SPI 快閃的 BIOS 區（FREG1），產出 ufv.bios.count（總數）與 ufv.fv.{i}.summary（動態鍵，與 storage.reliability 逐碟鍵同一處理）。找不到 _FVH 時如實回 0 並說明可能是整顆壓縮映像；讀取失敗／超上限／無 BIOS 區一律三態。",
                "接線：韌體安全頁新增「UEFI 韌體磁碟區」卡片＋Help 條目；事實組進 AllFacts（交叉對帳、匯出、CLI 同步）；事實鍵目錄 136 → 137。",
                "金標向量按規格逐欄編碼（含正確的 FV 表頭校驗和）。測試 +15：解碼器 11、服務 4。測試過程中當場抓掉三個自己的錯：FV 標頭長度誤用 0x40（block map 終止項在 0x40–0x47，應為 0x48）、Array.Copy 三參數形式把第二個 FV 蓋到開頭、FVH 簽章常數心算錯（SIGNATURE_32('_','F','V','H')＝0x4856465F，不是 0x5652455F——記憶體位元組序 5F 46 56 48 對照 EDK II 核對）。",
                "本機的 MMIO 後端不可用（驅動未載入、服務註冊路徑已清理）——ufv.bios.count 如實三態顯示「PCI 設定空間讀取失敗」，這是設計行為；驅動載入後真值翻轉。讀取通路（SpiFlashService＋ReadRange）與 v2.30 的熵圖同一條已驗路徑，本版新增的是解析層。",
                "測試 3548 → 3563 綠（+15；全套 3564，差的 1 條是本機未追蹤探針）。事實鍵 136 → 137。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.38",
            Date = "2026-10-09",
            Title = "OS 內建查詢接縫化、儲存可靠性計數器、CLI 進入點修復",
            Items =
            [
                "新增 INativeToolSource 接縫（Services/NativeToolSource.cs）：Windows 內建命令（如 powercfg）的原樣輸出帶進畫面——不重寫一份、也不盲派，留下接口把命令與原樣輸出呈現給使用者。宣告（Describe）與執行（Run）分離，可用性與不可用原因如實兩態（查檔案在不在，不猜）；SleepDiagnosticsService 為第一個實作者，測試不開任何行程。",
                "新增 Services/StorageReliabilityFactsService.cs：對應 PowerShell Get-StorageReliabilityCounter 的能力，但不經 PowerShell、直接走 WMI 關聯取 MSFT_StorageReliabilityCounter 的 19 個欄位，逐碟逐欄位變成事實（storage.reliability.*）。值為 0 就是 0（磨損 0%、延遲 0 ms 都是合法值）；提供者沒給的欄位數出來並具名列出（coverage 列）——空值與 0 是兩件不同的事。",
                "修掉「整合沒接線」缺陷：事實鍵接進了 AllFacts 卻沒有任何地方呼叫載入——真實程式與 CLI 裡永遠是空清單，而單元測試一路綠燈。新增具名入口 EvidenceCollection.LoadUsermodeFacts（UI 啟動與 CLI 共用同一個），並加原始碼層守門測試檢查兩處接線還在不在——單元測試測得到服務、測不到「有沒有人接線」。",
                "修掉三態被寫錯的缺陷：一次讀取失敗會被講成「不是錯誤」（先看 Available 再 Read 的順序問題——真實 WMI 來源在查詢之前無從得知會不會失敗）。改為先 Read 再判可用性，來源例外一律變成一筆 ReadError 並附原因；新增 3 條迴歸測試，實測把舊順序改回去會紅 4 條。",
                "修掉 CLI 模式進入點崩潰：.NET 10 的 WPF 把 Application.StartupUri 的 setter 改成 ThrowIfNull，CLI 分支寫 StartupUri = null 在第一行就死、任何 --json 都跑不起來。改用 Shutdown(code) 先於 StartupUri 建立就被處理的機制（與「第二份實例」路徑同一個），並加進入點守門測試。修復後真實二進位端到端實測：--json evidence --query storage.reliability. 回 5 顆碟 46 筆事實。",
                "修掉韌體安全頁虛擬化卡片的兩個繫結路徑錯誤（漏 EvidenceLab. 前綴）——畫面上標題列與依據列一直是空的，而舊煙霧測試建構的每一頁都是空的所以從來沒人發現。新增「證據頁有資料時」的樣板渲染檢查，實測把 XAML 改回缺陷版會紅、修復後該檔全綠。",
                "README 測試徽章的數字改由 Tests/TestSuiteBaseline.cs 單一來源保管：沿革記的是「那一版發佈時」的數字（歷史），徽章講的是「現在」的數字（現在式）——兩者綁在一起時，兩次發版之間加測試就會讓徽章自動落後。分開後加測試只改一處，守門測試把三份 README 釘住；不含未追蹤的本機探針。",
                "新增文件：工具目錄校準版（docs/TOOL-CATALOG-2026-10-09.md，12 能力域重寫去重）與其增量判定（docs/CAPABILITY-ADDITIONS-2026-10-09.md）——五個真缺口（UEFI FV/FFS、驅動 IOCTL 靜態分析、setupapi.dev.log 時間線、.etl 讀回、ESP 檔案層掃描）與十條選型路徑的校準。後續梯次按該清單推進。",
                "測試 3527 → 3548 綠（+21；全套 3549，差的 1 條是本機未追蹤探針）。事實鍵 134 → 136。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.37",
            Date = "2026-10-08",
            Title = "修 v2.36 的覆蓋申報缺陷：掃不到不得冒充「全部都覆蓋了」",
            Items =
            [
                "修掉 v2.36 引進的缺陷：覆蓋申報在發佈版會顯示「所有事實鍵都已被規則考慮或明文豁免」。原因是它在執行期掃 Services/ 原始碼與讀 Rules/builtin.json——開發機上兩者都找得到，但發佈版是單一執行檔、目錄裡只有 Assets/ 與 exe，兩個都找不到。於是事實鍵數與規則數都是 0，而申報把 0 讀成「全部都覆蓋了」。",
                "這是「掃不到」冒充「沒有問題」，也是本專案最不該犯的錯——畫面顯示一個肯定的結論，而那個結論是空的，且不會產生任何錯誤訊息。開發機上測不到，因為測試與開發環境都找得到 Services/。",
                "修法：事實鍵目錄改為編譯期固定（Services/FactKeyCatalog.cs，134 個鍵），規則改用執行期真正在跑的那一份（FactRelationRules.All，26 條）。申報現在完全不依賴檔案系統，發佈版與開發版顯示同一個數字。",
                "一致性由測試守住：FactKeyCatalogTests 重新掃描 Services/ 原始碼並與目錄逐鍵比對——新增事實而忘了更新目錄會紅燈，並列出兩邊的差集。",
                "新增三條迴歸測試釘住這個缺陷：①沒有事實鍵時申報必須說「無法申報」而不是「全部都覆蓋了」；②沒有規則時同理；③掃不到的目錄回空集合而不是丟例外。畫面上的文字也刻意不重述那句假結論，免得使用者掃過去只看到肯定的字樣。",
                "順帶修正一個同源的落差：說明文件寫「規則可分享：Rules/builtin.json 為可編輯的外部形式」，但那個檔沒有隨程式出貨（csproj 完全沒提到 Rules/），生產路徑跑的是內建規則。Help 與覆蓋申報現在都如實說明：內建 26 條在跑、外部形式只在原始碼倉庫裡。",
                "測試 +11：專案測試 3524 綠。全套是 3525，差的那 1 條是本機未追蹤的探針檔（SDK 預設 glob 會把它一起編進測試組件），依本專案慣例不計入專案測試。（這是發佈當下的數字；README 徽章的「現在式」數字由 Tests/TestSuiteBaseline.cs 保管，兩者是不同的兩件事。）",
            ],
        },
        new ChangeEntry
        {
            Version = "2.36",
            Date = "2026-10-08",
            Title = "地基：六態守恆、對帳覆蓋申報、收錄率申報、版號守門擴大",
            Items =
            [
                "可用性由五態擴為六態，新增 Unknown（有值但未確認）：快取殘留、來源可疑、或多來源尚未仲裁的情形，過去無處可放，只能塞進 Present 冒充已確認。現在這一態存在，且事實層有兩條硬規則——值必填、必須說明為何不敢背書，且不得帶 numericValue（允許未確認的值可計算，等於邀請呼叫端拿它去算，而且不會有任何錯誤訊息）。",
                "六態的偏序格與傳播規則（FactStateLattice）：Present ＞ Unknown ＞ NotApplicable ＞ NotSupported ＞ InsufficientPrivilege ＞ ReadError。衍生事實的可用性取來源中最弱者——三個來源都 Present 才是 Present，只要有一個讀不到，結論就不能宣稱可用。這條規則存在的理由很單純：把「讀不到」當 0 帶進算式，是所有誠實工具最常見的塌陷方式，而它不會產生任何錯誤訊息。",
                "格的語意有依據而不是隨手排的：Unknown 比「不適用」弱（不適用是確定的環境事實），環境事實比「權限不足」強（後者可恢復），ReadError 最弱（連失敗原因都不確定）。未收錄的列舉值一律排到最弱，不讓新增的狀態意外取得強位置。",
                "新功能「覆蓋申報」（設定頁）：兩件「我們知道自己不知道什麼」的申報。①事實鍵的對帳覆蓋——本程式有數百個事實鍵而對帳規則只有二十幾條；新增事實時最常見的疏漏就是事實進了快照卻沒有任何規則會去看它，那個數字永遠不會被交叉檢查，而畫面上一切正常。分三種狀態申報：已覆蓋／明文豁免（附理由）／未覆蓋。未覆蓋不是錯誤——強制全覆蓋會逼出一堆湊數的規則，那比誠實申報一個數字更糟。",
                "②知識表收錄率——PCI 廠商與類別碼、Super I/O 晶片家族、MAC OUI 都是手工子集，只收錄有據且確定看得懂的條目。未收錄時顯示的是原始代碼而不是猜出來的名字，那代表知識表沒收錄、不代表裝置有問題。分母無法離線確認的一律留 0 並明說「不編比例」，不編一個看起來很確定的收錄率。",
                "版號守門範圍擴大：過去只釘徽章，管不到三份 README 的下載連結與版本沿革——那些地方真的落後過（v2.26 時期 README 還指著 v2.2.0，點下載會拿到舊版）。現在每一處指得出舊版號的地方都會紅燈。",
                "對帳覆蓋的豁免門檻寫明是「這類事實沒有第二個來源可以交叉」，不是「懶得寫規則」。有幾族刻意不豁免（psu.／gpu.／mem.／smart.／tpm.／cmos.）——它們是可以對的（功率守恆、三方 VRAM、SPD vs SMBIOS vs SMART、開機鏈），有硬體時應補規則，不豁免才能讓它們出現在未覆蓋清單上被看見。",
                "新增 FactStateLattice、FactCoverageReport、KnowledgeCoverage 三個類別與 CoverageService；測試 +59（3514 綠）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.35",
            Date = "2026-10-08",
            Title = "專業音訊延遲、識別與資產、已安裝角色的攻擊面（第四梯收官）",
            Items =
            [
                "新功能「音訊端點緩衝區」（健康頁）：對每個輸出端點實際配置一次獨占模式與共用模式，量出它配得到的緩衝區——那個值才是這個端點的延遲下限。只讀格式而不嘗試配置是問不出來的，因為 Windows 沒有「這個端點能跑多小」的查詢 API。",
                "延遲等級依用途分四級並說明各自的意義：10 ms 以下可做即時監聽（邊聽邊演奏不干擾）、10–20 ms 低延遲（單向錄音可行）、20–40 ms 一般用途沒問題但即時監聽不適合、40 ms 以上只適合播放。同一個數字在「看影片」與「邊聽邊彈」兩種用途下意義完全不同，判讀先講用途再給結論。",
                "兩個容易講錯的地方寫進判讀：①要求值被裝置夾住是常態（要求 1 ms 常配到 21 ms 或 80 ms），那是裝置能提供的最小週期，不是應用程式選的；②共用模式那個值由引擎決定、所有應用程式共享，不能拿來當延遲指標。",
                "新功能「識別與資產」（健康頁）：SMBIOS 的識別欄位與機箱類型，並標出哪些是韌體未填的預設字串。組裝機常填「Default string」「To be filled by O.E.M.」，把它們當序號登錄會讓資產清單出現一堆一樣的值、序號欄位形同虛設。本區如實顯示原字串並加註，給出替代方案但不代為選擇、也不補一個看起來合理的值。",
                "新功能「已安裝角色與功能」（健康頁）：裝了的角色佔磁碟空間、維護時間與可被利用的程式碼面積；沒在用的角色不會因為「沒開」就沒有風險。判讀分開陳述裝了什麼、哪些屬於伺服器角色類、服務跑著還是停著，並明說「服務沒在跑」不等於「不會跑」——服務可由相依、RPC 或觸發條件被拉起來。不建議移除任何項目。",
                "IPMI（SEL／FRU／SDR）、MegaRAID MFI 訊框與 Redfish 信封三個純解碼器納入 SpecRef 覆蓋檢查。三者本機都沒有硬體可驗證，維持「只支援訊息解碼、不宣稱支援通路」的既有界線；納入覆蓋檢查是為了讓它們的規格引用與其他解碼器同一口徑被機器檢查。",
                "新增純解碼器四個（AudioLatencyJudge、AssetJudge、RoleSurfaceJudge，以及三個既有解碼器的註冊），測試 +76（3455 綠）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.34",
            Date = "2026-10-08",
            Title = "佇列深度曲線判讀與 NUMA 的誠實界線",
            Items =
            [
                "新功能「IOCP 佇列深度（QD）曲線判讀」：儲存深測的 IOCP 結果會附上判讀，指出曲線屬於三種形狀中的哪一種——每級明顯上升（還有餘裕）、某級之後不再上升（該點就是本次條件下的實用上限）、或加深反而下降（SLC 快取用盡、過熱降速或驅動排程問題的形狀，值得查）。",
                "為什麼要判讀而不是只給數字：同一顆 SSD 在 QD1 與 QD32 的 IOPS 可以差一個數量級，只報一個數字等於沒說。判讀同時給出「QD1 對上最高 QD 差幾倍」，並說明 QD1 的數字比較接近日常體感（開程式、載入檔案大多落在低佇列深度），高 QD 的數字只在使用者真的同時壓上大量 I/O 時才感受得到。",
                "延遲隨 QD 上升是排隊的必然結果（QD ＝ IOPS × 延遲），判讀會明說這不是故障——該注意的是 IOPS 有沒有明顯趨緩，而不是延遲變大。曲線判讀的每句依據都帶上實測值與成長率，可自行核對。",
                "判讀只描述這次掃描的曲線，不外推裝置的出廠規格；門檻值（成長率 10%）是寬鬆約定而非規格值，程式碼與說明都寫明。",
                "NUMA 的誠實界線：單節點機器的跨節點延遲與頻寬標為「不適用」而不是「正常」，並明說「未驗證不代表可用——沒量到不等於沒有問題」。本機是單節點，這一項會如實顯示無從量測；要驗證跨節點行為需要雙插槽（或多節點）平台。",
                "新增純解碼器 StorageQdJudge，納入 SpecRef 覆蓋檢查；測試 +16（3379 綠）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.33",
            Date = "2026-10-08",
            Title = "記憶體通道配置與螢幕組成——兩處「數一數就好」其實都會算錯",
            Items =
            [
                "新功能「通道配置」（記憶體頁）：把「插槽命名推斷出的通道數」與「每個通道裝了幾支模組」講開。理論頻寬上限的計算前提正是「每支模組各佔一個通道」，而這個前提可以被插槽配置推翻，方向還不一樣：同一個通道掛兩支（每通道 2 條）時上限值不變、但實測通常偏低（達成率偏低是預期中的，不是故障）；全部模組擠在同一個通道才會掉到接近單通道，那才是真的插錯。",
                "「假設站不站得住」明說：記憶體頻寬頁的理論上限過去只寫「假設每支各佔一個通道」，現在會依實際插槽配置說明這個假設在本機成立、不成立、還是無法驗證；不成立時先講清楚，免得使用者把達成率偏低當成硬體有問題。",
                "新功能「螢幕組成」（顯示鏈路頁）：Windows 的顯示器清單混了三種東西——接了線的真實螢幕（EDID 帶製造商、型號、製造年週）、軟體虛擬螢幕（驅動合成的最小 EDID）、以及後面沒有實體裝置的預設監視器物件。判準是 EDID 支撐與實體 PNP 路徑，三者分開陳列；計算「接了幾台螢幕」時只有帶 EDID 的該計入。",
                "EDID 字串的 WMI 地雷：WmiMonitorID 把製造商與產品名回成 ushort 陣列（每字元一元素、尾端補零），直接轉字串會得到「System.UInt16[]」。本版逐元素轉字元並在補零處停止。",
                "本判讀不指名是哪一套虛擬顯示軟體——只陳述欄位證據（有沒有 EDID 識別資料、有沒有實體 PNP 路徑），軟體名稱請對照「顯示轉接器」那一區。猜錯的代價比不猜高。",
                "新增純解碼器兩個（MemoryChannelJudge、MonitorJudge），納入 SpecRef 覆蓋檢查；測試 +26（3363 綠）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.32",
            Date = "2026-10-08",
            Title = "伺服器與工作站視角：虛擬化三態、兩條鏈路的網卡落差、ECC 三層分離",
            Items =
            [
                "新功能「虛擬化平台（元件／服務／虛擬層）」：把「Hyper-V 元件裝了沒」「管理服務在跑沒」「開機有沒有載入虛擬層」三件事分開陳列。Windows 從不把這三件事放在一個地方，於是「裝了但開機未載入」——不會有 VM 能執行、不佔記憶體與 CPU，但 vmms 服務與其攻擊面是開著的——永遠被講成「Hyper-V：已啟用」。本功能分開陳述四種處境：全關（裸機）、裝了未載入、被 VBS 拉起、真正在跑 VM，並標明 MSR／TSC 讀值是否原生。",
                "虛擬層不只 Hyper-V 會拉起來：VBS／記憶體完整性、WSL2、容器都會。判讀會在「虛擬層載入但沒有 VM」時明說這三種來源，不讓使用者以為 Hyper-V 被誰打開了。",
                "新功能「網卡鏈路落差」：一張 PCIe 網卡同時受兩個上限約束——PCIe 匯流排（速度×寬度）與乙太網路線路（協商速率）。只報一個「1 Gbps」等於什麼都沒說，看不出是插槽只給 x1、是接在 1G 交換器上、還是驅動被鎖住。本功能兩條都算，並在 PCIe 供給頻寬不足以餵飽線路速率時明說「這條線路跑不滿」——那是真實的效能上限，不是顯示問題。",
                "頻寬換算扣掉線路編碼：8b/10b 用於 2.5／5.0 GT/s、128b/130b 用於 8.0 GT/s 以上。漏扣會高估 25%（Gen1／Gen2）或 1.6%（Gen3+）——這是很多工具算錯的地方。",
                "新功能「顯示轉接器真偽」：Windows 把真實顯示卡、模擬器／遠端桌面安裝的軟體轉接器、以及沒有廠商驅動時頂上的微軟基本顯示驅動一起列在「顯示卡」底下。本功能以 PnP 識別碼的匯流排來源（PCI VEN_ 開頭 vs ROOT 開頭）為主、驅動回報的視訊處理器與廠商為輔，把三者分開，並說明軟體轉接器不應計入顯示卡張數。",
                "SMBIOS 表補完（Type 1／3／28／29）：系統 UUID 依規格以前三個欄位小端序解（照位元組順序印會得到看似正確實則錯誤的 UUID），全 0 與全 F 如實區分為「未編程」與「不支援」；機箱類型（Type 3）直接回答「這是不是機架式／伺服器」；溫度探針（Type 28）與冷卻裝置（Type 29）的感測器值支援 bit 15「值未知」，不當成數值也不讀出 3276.8 °C 這種荒謬值。",
                "韌體未填的預設字串（「Default string」「To be filled by O.E.M.」等）如實顯示原字串並加註「韌體未填，這是預設字串不是實際值」——直接照登會讓人誤以為那是序號，靜默改掉又會隱藏「韌體沒填」這個事實。",
                "新功能「記憶體錯誤更正三層分離」：ECC、Registered（RDIMM／UDIMM）與平台層錯誤更正能力是三個獨立欄位，混著講就會出現「有 ECC 所以是伺服器記憶體」這種錯——ECC UDIMM 的工作站與 RDIMM 的伺服器在型態那一欄才分得開。三者各自陳述，兩欄對不上時明說「不一致」，讀不到時說讀不到而不是「沒有 ECC」。",
                "誤導防線（每一條都有測試）：上游讀不到不當成「沒有限制」、驅動沒回報支援速率清單不當成「已達最高」、感測器值未知不當成 0、ECC 寬度讀不到不當成 64、虛擬介面不套用 PCIe 結論。",
                "新增純解碼器四個（VirtualizationJudge、NicLinkGap、DisplayAdapterJudge、DimmEccJudge），全數納入 SpecRef 覆蓋檢查；測試 +105（3337 綠）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.31",
            Date = "2026-10-08",
            Title = "PCIe 落差判讀——分辨「插槽限制」「上游限制」與「只是省電」",
            Items =
            [
                "新功能「落差判讀」：PCIe 鏈路頁多一欄，把「裝置宣告的能力」與「實際跑到的鏈路」之間的差距依成因分成五類——相符／寬度受限／速度待確認／省電設計／上游上限／未判定，附上實際欄位值當依據，可自行核對。",
                "分辨得出「這張卡的問題」與「這條走線的問題」：往上游埠（根的埠、橋接的下游埠）讀它的鏈路能力，若上限就在上游，會明說「這張卡不是瓶頸，換插槽或換平台才會改善」——不再讓每一條降速鏈路都被讀成顯示卡有問題。",
                "速度與寬度分開處理：寬度在開機訓練時就定了，x16 的卡跑 x4 是固定損失（插槽走線、M.2／SATA 佔用通道、BIOS 分流設定），不會自己恢復；速度較低則多半只是閒置降速——顯示卡與 NVMe 沒事做時會降到 Gen1 省電，這在靜態快照裡和「真的上不去」一模一樣，判讀會明說要在負載中重量一次。",
                "讀出「協商上限」：PCIe 2.0 以上的裝置多一個 Link Control 2，其中的 Target Link Speed 是鏈路訓練的上限。它被 BIOS、驅動或先前的工具壓低時，再怎麼重測都不會上去——這種情形判讀會直接指出來。能力版本不足時如實標成不適用，不去讀不存在的位址。",
                "上游讀不到就不猜：本版不建整棵 PCIe 拓撲，找不到上游埠時一律標「未判定」，不會當成「上游沒有限制」——這兩件事的處置完全不同。上游埠只在本身是埠類（根埠／上游埠／下游埠）時才採用它的鏈路能力，端點裝置的能力講的是它自己，不拿來當上游依據。",
                "唯讀到底：本功能只比較唯讀欄位，不寫任何暫存器。PCIe 有一條可以主動重協商鏈路速度的路徑（設 Target Link Speed 再觸發 Retrain），那會動到正在運作的鏈路——本專案不跨這條線，判讀只回答「差距多大、是誰造成的、您要怎麼自己確認」。",
                "新增純解碼器 XinSpect.Decoders/PcieLink.cs 與 PcieNegotiationGap.cs（代碼對照、落差分類），納入 SpecRef 覆蓋檢查；測試 +23，全套 3218 綠。另修一條會間歇紅燈的舊測試（Windows 電源 API 取樣窗 80 ms→300 ms，避開 Task.Delay 約 15.6 ms 的排程解析度）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.30",
            Date = "2026-10-08",
            Title = "SPI 快閃熵圖——韌體鑑識第三層，看得出內容組成",
            Items =
            [
                "新功能「SPI 快閃熵圖」：唯讀讀回整顆 SPI 快閃的內容，逐 4 KiB 塊計算 Shannon 熵，再依 FREG 區域（描述符／BIOS／ME／GbE／平台資料／EC）切分，讓您看出這顆快閃的內容組成——哪裡像壓縮或加密的資料、哪裡是空白、哪裡高度規律。",
                "分類標準講明白：高熵（≥7.5 bits/byte）＝看起來像壓縮或加密、低熵（<2.0）＝空白或高度規律、整段全 F＝抹除區（快閃未寫入的標準指紋）。熵只描述「位元組值的分布有多均勻」，範圍 0–8。",
                "誠實界線寫進畫面與說明：熵圖不判斷內容好壞、不判斷是否原廠、更不判斷是否被篡改——原廠 UEFI 韌體本來就含大量壓縮區段，高熵完全正常。要判斷真偽請搭配 BIOS 區雜湊與原廠映像比對。",
                "讀保護的界線如實標注：PRx 讀保護（RPE）攔截的範圍讀出來是全 F，會被算成抹除區，但那其實是「讀不到」而不是「沒內容」；有這種重疊時報告會明說，不讓使用者誤讀。",
                "讀不到一律三態：缺 MMIO 後端標權限不足、快閃超過 64 MiB 上限誠實拒讀、讀取中斷標明中斷位移與已讀位元組數，不以空值或 0 冒充。",
                "新增純解碼器 XinSpect.Decoders/EntropyMap.cs（Shannon 熵、逐塊分析、摘要分類），納入 SpecRef 覆蓋檢查；測試 +22（解碼器 14、服務層 8），全套 3195 綠。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.29",
            Date = "2026-10-08",
            Title = "歷史倉擴充——追蹤指標由 7 項增至 13 項，統計哨兵看得更廣",
            Items =
            [
                "長期歷史倉的追蹤指標由 7 項增至 13 項：新增處理器功耗、處理器電壓、VRM 溫度、顯示卡功耗、記憶體用量、儲存溫度（取最熱的那一顆，不平均——平均會把單一顆過熱的碟稀釋掉，而那正是要抓的情況）。功耗、電壓與溫度一起看才看得出「同一負載下溫度是否逐年墊高」這類老化訊號。",
                "磁碟格式升為 v2，並把版本檢查改為硬性拒收：舊版程式讀到新版檔案會整份忽略、重新開始累積，而不是照著欄位讀——欄位數不同時錯位會產生「看起來很正常」的假讀值，那比沒有歷史更糟。反之亦然：升級後既有 v1 歷史檔會被忽略一次，這是刻意的取捨，取捨理由寫在格式註解裡。",
                "既有 7 個指標的索引與磁碟欄位順序完全未動（新增一律附加在尾端），並加測試釘住這條規矩：欄位順序一被調換，舊檔就會被錯位讀成假讀值。",
                "歷史回放的指標清單加上捲軸（13 列超出一頁時可捲動）。",
                "新增測試：欄位順序守衛、新指標中介資料完整性、舊格式檔拒收、新指標磁碟往返。全套 3174 綠。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.28",
            Date = "2026-10-08",
            Title = "統計哨兵——歷史時序的趨勢、變化點與關係變化判讀",
            Items =
            [
                "新功能「統計哨兵」：在歷史回放頁把目前時間窗內的數列做統計判讀，回答三件事——有沒有單調趨勢（Theil–Sen 穩健斜率＋信賴區間）、有沒有突變（CUSUM 累積和）、兩個數列之間的關係有沒有變（Pearson 前後半比較）。每則結論都附方法、樣本數與實際數字供核對。",
                "定位如實說明：哨兵只陳述「這個數列本身怎麼了」，不對硬體健康或因果下結論；判讀留給使用者。UI 與說明都明文寫出這條界線。",
                "三態誠實：資料點不足時說「樣本不足」而不是硬給趨勢；該指標整段無讀值（本機沒有這顆感測器）時說「本機無此感測器」而不是把一串 0 當量測結果；常數序列回報無變化。",
                "已知限制如實標註：累積和對持續的緩慢漂移終究會觸發（CUSUM 的累積和無界），因此變化點必須與趨勢結論交叉判讀——變化量小的多半是漂移、變化量大的才是階梯式突變。這條寫在說明與每則變化點的依據欄裡。",
                "成本可預期：斜率估計與相關性的配對數是 O(n²)，分析前會把超過 360 點的區間等距降採樣，依據欄如實寫出實際用到的點數。",
                "斜率信賴區間改用中位絕對差（MAD）常態近似：原採 Sen 的無母數區間，但其實測名次間距隨配對數膨脹得比配對數更快（n=12 時半寬已達配對數的 134%、n=50 達 572%），區間寬到覆蓋整個斜率範圍而失去判別力；改用 MAD 後既能判出真實趨勢，也不會給出假精確。",
                "新增純統計核心 XinSpect.Decoders/TrendSentinel.cs（Theil–Sen、CUSUM、Pearson），納入 SpecRef 覆蓋檢查；測試 +30（哨兵核心 20、服務層 10），全套 3170 綠。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.27",
            Date = "2026-10-08",
            Title = "語言模式收尾——自繪控制項與狀態列跟著換語言、即時數值不再被寫死",
            Items =
            [
                "自繪控制項跟著換語言：FieldRow／RadialGauge／HistoryGraph／Oscilloscope／AnalogVoltMeter／DonutChart／SectionHead 的文字是自訂相依屬性、不在視覺樹上，過去三種語言模式都碰不到；現在逐一轉換（先確認控制項型別，避免相依屬性的共用預設值被寫到無關節點，繫結來的屬性也跳過不覆蓋）。",
                "狀態列與時鐘跟著換語言：兩者都是程式拼出來的複合字串（「就緒 ・ 每秒更新中 ・ 啟動耗時 2.6 秒」），整串查表查不到；改為逐段翻譯，段尾的數字與單位原樣接回。",
                "修正即時數值被寫死：有繫結的 TextBlock 以前會被當成行內文字直接寫入，導致 1015 處繫結的內容定在翻譯當下的那一版，之後不再更新（時鐘、狀態列、即時讀值最明顯）；改為有繫結就完全不碰，交給轉換器。",
                "修正簡體模式夾英文：英語模式下產生的英文字串會被當成「原文」存進槽裡，之後切簡體就原樣卡住；現在存槽前先反查回繁中，繁／簡／英三方往返可逆、冪等。",
                "翻譯表補完：新增 308 條（現 1,662 條），涵蓋自繪控制項標籤、狀態列片語與先前收割漏收的字串；檔案對話框的篩選顯示名改為逐段翻譯（模式字串原樣保留）。",
                "已知未收錄：安裝精靈的精靈視窗（Dialogs）內的長篇說明與彩蛋頁文案尚未逐條翻譯，英語模式下這幾處仍顯示繁中原文。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.26",
            Date = "2026-10-08",
            Title = "語言模式修復與部署器檔名修正——英語模式真的可用、StringFormat 綁定字串補完",
            Items =
            [
                "語言模式修復：設定頁的 English 勾選正式接線，英語模式真的能用；簡體模式與語言切換卡住的問題一併修掉（EraCalendar 簡體下民國紀年回退公元）。",
                "綁定字串跟著換語言：StringFormat 缺口補完（48 處）——切換語言後繫結文字的格式也一起改，不再只換標題。",
                "部署器檔名修正：一鍵部署器下載檔名錯字修正（XinSect.exe → XinSpect.exe），才能抓到正確的主程式。",
                "README 修正：下載連結改指實際 Latest 版本、版本沿革補上 2.25——先前落在 v2.2.0，使用者點下載會拿到舊版。",
                "新增文件：功能擴展藍圖落差分析與擴展總藍圖（docs/）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.25",
            Date = "2026-10-07",
            Title = "硬體缺口清空：SuperIO 多家族、DDR5 SPD 直讀、AMD 安全事實與 Radeon 遙測、Intel GPU Level Zero、PMBus 電源軌與 UPS",
            Items =
            [
                "Super I/O：Fintek／Nuvoton NCT67xx 晶片名錄與各家族環境控制器公式（金標出處 coreboot superiotool＋lm-sensors 驅動），0x2E／0x4E 雙埠逐一探測、讀晶片 ID 定家族後才解溫度／風扇／電壓；名稱有收錄但佈局無出處的家族（NCT668x／NCT6106／NPCD378）如實不解。",
                "DDR5 記憶體：SPD 直讀走 SPD5118 hub 通路（MR11 切頁、8 頁 × 128 位元組、連讀兩次逐位元組比對、讀完復位回第 0 頁），解碼器依 JESD400-5（容量推算、皮秒時序、tRFC、CAS 遮罩、製造區、CRC-16/XMODEM）；記憶體頁與原生時序接線。全部標「未在本機驗證」。",
                "AMD 平台安全：SME／SEV／SEV-ES／SNP 支援位（CPUID 0x8000001F）與啟用位（MSR C001_0131）、PSP 安全處理器偵測（PCI 類別碼 0x10800）；非 AMD 平台整組標「不適用」。位元定義以 Linux 核心交叉核對。",
                "GPU 非 NVIDIA：Intel 顯示卡經 Level Zero（ze_loader.dll）唯讀列舉型號／顯存／驅動版本；AMD Radeon 經 ADL（atiadlxx.dll）唯讀溫度／風扇轉速／功耗（PMLog 優先、Overdrive5/6/N 後備）。沒有對應硬體時整組標「不適用」。",
                "電源：PMBus 電源軌唯讀掃描（READ_VIN／READ_VOUT／READ_POUT／READ_TEMPERATURE_1，LINEAR11／LINEAR16 解碼，僅讀不寫）與 UPS 備援（Win32_Battery 電量／狀態／預估續航）。",
                "UEFI 簽章資料庫：db／dbx／KEK／PK 的簽章清單解碼與條目計數、Boot#### 開機條目名稱，接上韌體安全列（需提權）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.2.0",
            Date = "2026-10-04",
            Title = "Olympus 2.5——深度驗機、交叉對帳、驗機殺手級檢測與安全鑑識（系列更名：Everest → Olympus）",
            Items =
            [
                "版本更名：系列代號 Everest（額菲爾士峰／珠穆朗玛峰）更名 Olympus（奧林帕斯山／奧林匹斯山），版號 2.1.0 → 2.2.0。",
                "驗機殺手級：SMART 門檻＋failing-now 判定（現值低於門檻逐項攤開）、NVMe WCTEMP 溫度警告、機箱開啟偵測（SMBIOS Type 3 入侵事件）、HPA 隱藏容量（IDENTIFY 對照 OS 可見）、假容量寫入驗證（同意閘門）、TDR 逾時與 NVML 退休頁。",
                "安全鑑識：Defender 排除清單稽核、事件記錄清除（1102）偵測、非微軟本機信任根、USBSTOR 使用痕跡、BYOVD 逐驅動比對微軟建議封鎖清單（使用者提供清單檔，零出網）。",
                "處理器深化：TME／SGX 記憶體加密狀態、Package C-state 駐留、PMU 能力探索與編程驗證（多輪測試・不保證可用）、die 拓撲（CPUID 0x1F）。",
                "系統與軟體層：Windows Update 歷史、服務盤點、事件記錄摘要、稽核政策、選用功能（Hyper-V/WSL/容器）、核心模組清單與 Authenticode、開機參數、USB 拓撲、螢幕連接介面、網卡錯誤計數與 MAC OUI。",
                "藍色中隊整合進本體：守護進程內嵌於主程式（SHA256 驗證解壓＋ACL 鎖定），不再需要另行下載；安全頁開關保留（關閉＝只做唯讀態勢評估）。",
                "突變測試解鎖：純解碼器抽 XinSpect.Decoders 類別庫，Stryker 分數 82%；公開規格 docs/spec/（快照 JSON Schema／查詢語言／方法學／限制／認證骨架）。",
                "修正：深測中心啟動崩潰（背景執行緒修改 UI 集合）——結果卡／洞察／歷史一律收攏回 UI 執行緒；TPM P/Invoke 簽名修正（ref uint）；深測中心儲存根預設值與瀏覽按鈕。",
                "社群格式骨架：時間膠囊 corpus 貢獻包 v1（只收遮蔽版、身份鍵排除，上傳通路刻意未實作）＋資產生命週期事件（快照差分自動分類）。",
                "驅動裁決：WinRing0 回歸主力（MSR／PCI／實體記憶體 MMIO），XsRegProbe 轉白名單備援；PCIe AER 掃描擴大至 32 條匯流排。",
                "交叉對帳：26 條規則（硬體語義＋管線一致性）外部化至 Rules/builtin.json（可分享格式），判決卡進韌體安全頁頂部，矛盾紅字醒目。",
                "量測開機鏈：TPM 2.0 PCR 0–7（SHA-256）與 TCG 事件 log（Windows TBS 仲介，唯讀）。",
                "SPI 快閃稽核三層：FREG 地圖推導 → BIOS 區 SHA-256 → 與參考映像逐塊比對（大小不符誠實拒比）。",
                "平台事實擴充：PCI Bus 0 裝置盤點與資源、CMOS/RTC 唯讀（電池／時鐘／PC-AT 校驗和）、UEFI 開機設定、Super I/O 名稱對照（coreboot 出處）、TSOD 記憶體溫度、POST 代碼、NUMA 拓撲、網路卸載狀態、音訊端點格式。",
                "匯出 HTML 單檔報告（SHA-256 離線核驗）、原始暫存器快照（.xinraw）建立與逐位元組差分。",
                "查詢語言（key/category/availability/since 管線）、審計日誌（雜湊鏈＋竄改偵測）、效能預算測試（冷啟動實測 2.7 秒）與自家可觀測性（預設關閉）。",
                "IPMI／MegaRAID 訊息解碼器（SEL/FRU/SDR/MFI 純解碼器；本機無 BMC／無 RAID——如實標未施測）。",
                "CLI：--json evidence（退出碼語意）與 --compare-flash；PowerShell 模組 XinSpect.psm1。",
                "驗機殺手級檢測：SMART 門檻與「現正低於門檻」判定（READ THRESHOLDS 0xD1，與 READ DATA 同一 ioctl 通路）、NVMe WCTEMP 門檻對照實溫、機箱開啟偵測（SMBIOS Type3 Security Status——拆機的韌體級證據）、HPA 隱藏容量（ATA IDENTIFY 最大 LBA vs OS 可見大小，不一致即 HPA 作用中；DCO 屬廠商私有命令誠實不做）、假容量寫入驗證（H2testw 式 xorshift 樣本寫滿回讀逐位元組驗證，同意閘門複用危險卡模式——瀕死媒體會加劇損耗，須明示同意才跑）、GPU TDR 逾時設定（TdrLevel/TdrDelay/TdrDpcDelay，未設定＝預設值並明說）與 NVML 顯存退休頁計數（單雙位元合計；此卡不支援退休頁報告時如實記錄）。",
                "安全鑑識：BYOVD 逐驅動比對微軟建議封鎖清單（WDAC SiPolicy XML 寬容解析，檔名不分大小寫＋實檔 SHA-256/SHA-1 雙道比對；清單由使用者提供、零出網，命中標「攻擊面事實而非中毒判決」）、Defender 排除清單逐條攤開（MSFT_MpPreference）、Security 記錄 1102 記錄清除偵測（缺權限與查詢失敗分清）、非微軟本機信任根清查（中間人憑證風險面）、USBSTOR 使用痕跡（唯讀）。",
                "處理器與平台深化：TME/SGX 記憶體加密狀態（CPUID 7＋MSR 0x982 TME_ACTIVATE：啟用位元與演算法欄位）、逐核 C-state 駐留累計（0x60D/0x3FC/0x3F9/0x3FA µs 計數器）、CPUID 0x1F die 拓撲（不退回 0xB 用猜的）、SLIT 距離矩陣（截斷拒解）、時間互校（HPET 表指紋＋FADT PM_TMR_BLK＋QPC vs 牆鐘漂移 ppm）。",
                "軟體層補全：Windows Update 史（WUA COM）、服務清單（非系統目錄服務引號感知解析）、System 記錄七天摘要、稽核政策（LSA 九類別等級）、可選功能（Hyper-V／VM 平台／WSL／容器）、核心模組清查（非系統目錄模組 wintrust DRIVER_ACTION_VERIFY）、USB 拓撲與螢幕連線解碼、SuperIO 溫度電壓風扇（ITE；電壓未經主機板校準如實標）、攝影機 PnP、企業儲存（iSCSI/MPIO/FC；NVMe-oF 如實標 NotSupported）、回環音訊訊號品質（峰值/RMS/削波，dBFS −120 底線）、開機階段計時（Diagnostics-Performance Event 100）、網卡錯誤丟棄計數與 MAC OUI 廠商知識庫、登錄檔微碼 4 位元組變體解碼、Wi-Fi BSS 清單（頻道/BSSID）。",
                "多輪測試模式（處處標註「多輪測試・不保證可用」）：WP27 PMU 編程驗證（最小寫入 0x38D 使能位 OR 併入不碰 PMI、每輪還原保證、3 輪聚合）與 WP22 記憶體壓力探測 10 輪聚合，雙卡接線韌體安全頁；WP22 單發模式帶同意勾選閘門，結果必帶【未經過校驗】標註（機器釘死不可移除）。",
                "資料主權與文件：DataSovereigntyTests 源碼級掃描釘死事實蒐集零網路 API（四個 opt-in 網路檔允許清單）、docs/spec 公開規格五件套（PublicSpecTests 機器對帳）、量測方法學文件（MEASUREMENT-METHODOLOGY.md）、部署文件、corpus 貢獻包骨架（只收遮蔽版、身份鍵排除、上傳通路刻意不實作）、EC 風險評估結案文件（裁定不實作任何 EC 埠存取，重開條件成文）。",
                "查詢與 API：本地 API 純函數處理（/api/facts、/api/query；nonsense 回 400 不偽裝空結果）、CLI 查詢語言相容（一行一子句、key/category/source/value/availability × =/~/^=，未知輸入丟 ParseException 帶修正指引）、「查不到≠沒有」語意釘死。",
                "品質工程：XinSpect.Decoders 類別庫獨立（19 檔遷入，Buildalyzer 不再擋）——dotnet-stryker 突變測試上線，分數 80.50%→82.04%（曾抓到 CpuGeneration extended family 進位真 bug）；公開規格對帳抓到查詢語言運算子文件錯誤並修正；資產變更偵測（快照差分→資產事件，非資產誠實標「狀態」）與時間膠囊比較通知、審計日誌整合。",
                "藍色中隊內嵌回歸（v2.1.0 曾拆開下載）：Release 建置把 BlueSquadronBridge.exe 內嵌為資源，執行期解壓（SHA-256 完整性驗證＋目錄 ACL 鎖定 SYSTEM/Administrators），單一執行檔即含守護進程；Debug 建置不內嵌以保建置速度（開發環境逐層向上找專案輸出）；另仍提供獨立 BlueSquadronBridge.exe 資產（與主程式放同資料夾亦自動啟用，既有滑動開關照常可關）。",
                "修復：深測中心啟動即崩潰（StartAsync 以 ConfigureAwait(false) 續行後在 thread-pool 修改已被 UI CollectionView 綁定的集合——改收攏回 UI 執行緒執行；錯誤訊息彙整同收斂）。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.1.0",
            Date = "2026-10-01",
            Title = "Everest 2.1——守護進程上線、十項原生檢測擴充、風扇頁奔騰金與 AI 頁修整",
            Items =
            [
                "新增韌體安全頁：BIOS 寫入保護（BIOS_CNTL）、SMRAM 鎖定（SMRAMC）、ME 狀態（HFSTS1，佈局依 coreboot intelmetool，先驗 0:16.0 為 Intel HECI 才解讀）逐項下裁決；讀不到就標「缺 ring0／非 Intel／讀取失敗」三態原因，絕不以 0 或典型值填補。",
                "SPI 快閃安全解讀：HSFSTS 鎖定旗號（FLOCKDN／WRSDIS；FDOPSS 只報位元值——各世代文件對它的極性表述不一，寧可報 raw 不冒判決）、FRAP 區域存取權限（主機軟體可否寫 BIOS 區）、FREG0-5 區域地圖與 PR0-4 硬體保護範圍。SPIBAR 由 PCI 0:1F.5 的 BAR 取得，暫存器本體要 MMIO——自家驅動未載時整組如實標「缺自家核心驅動（未載入）」並附已知 SPIBAR 位址。",
                "PCIe AER 進階錯誤回報掃描：從 ACPI MCFG 取 ECAM 基底（usermode 可得、照常顯示），再逐裝置讀 4KB 擴充組態空間、走擴充能力鏈解出 AER 未修正／可修正錯誤狀態（位元命名依 PCIe Spec）；擴充組態空間要 ECAM/MMIO，驅動未載時掃描項三態標示，不假裝掃過。",
                "ACPI 表清單與安全加值：逐表簽章／版本／OEM／校驗和（EnumSystemFirmwareTables，usermode）；HEST 錯誤源數、BERT 開機錯誤區長度照實解出，BERT 的實際錯誤記錄在實體位址、需 ring0，如實標三態。",
                "深層核心存取開關（韌體安全頁）：開＝產生本專案自簽 CA（RSA-4096、CA=TRUE）裝進 Root＋TrustedPublisher（只放行這一張，不開全機 test-signing），再安裝並啟動 XsRegProbe 服務；關＝停止並刪除服務、只移除自己 CA 那張 thumbprint（找不到憑證檔就不動信任庫，不掃庫誤刪）；非提權一律拒做並說明，各步驟逐條回報不謊稱成功。",
                "XsRegProbe 白名單唯讀驅動源碼入庫（XsRegProbe/Driver 連同 BUILD-給使用者.md 窄路簽章建置手冊）：只提供允許清單內的 MSR 批次讀與 MMIO 區塊讀（35 條逐列 MSR＋MCA 銀行範圍；SPIBAR 與 ECAM 兩條 MMIO 範圍），版本化能力協商、資料驅動清單、管理員限定、退出即卸載，不存在任何寫入路徑；.sys 的編譯、簽章與載入是刻意的人工步驟，PCI 設定空間讀取此版仍走 WinRing0（PCICFG 待開發機驗證 BUS_INTERFACE_STANDARD 後再納）。",
                "三態誠實進快照：FactAvailability（Present／NotSupported／InsufficientPrivilege／ReadError／NotApplicable）與 UnavailableReason 加入硬體事實與快照 schema（additive、omit-when-default，舊 .xinsnapshot 逐位元組相容、SHA-256 完整性照舊）；讀不到的事實不得帶數值，介面顯示原因不顯示空白。",
                "證據實驗室新增原始逐位元組差分骨幹：逐來源揮發遮罩逐位元組比較（RawRegisterDiff），可用性轉移標 AvailabilityChanged；與語義快照並存，為完整原始快照收集與持久化打底。",
                "深測中心品質批次：混配置量測不再混池平均（改逐點列出並標可信度不足）、舊快照不再被新場次重貼時間戳、取消場次不再計為失敗、儲存擴展性比例限同單位、D3D11 原生層崩潰與 GPU 全零輸出判定修復等十餘項。",
                "Deep Bench 深測中心：原 38 項全量目錄、Run Session、可信度統計、取消與本機歷史一起上線；目前可執行三十八個已接入測項（全量目錄至此全部可執行）（CPU AES/SHA、Load-to-use/ILP/branch、always／alternate／short-loop／random 25–75% 分支模式矩陣、RDRAND / RDSEED、Intel PMU Top-down、核心延遲、核心到核心共享 buffer 搬運頻寬矩陣、SMT sibling 單緒／獨立雙核／同核雙緒干擾矩陣、混合核心放置——CPUID hybrid + CPUID 0x1A 誠實分類 P-core / E-core，並量 performance-single、efficient-single、performance-pair、efficient-pair、mixed-pair 五種放置吞吐與明示比率；分類或核心數不足時回 Unsupported，不加權合成總分、分離 cache line／false sharing／lock 1→2 scaling、NUMA／TLB／大分頁——遞增 working set 逐頁掃描曲線（2 MiB 至 1 GiB），大分頁對照需 SeLockMemoryPrivilege 且配置成功、跨 NUMA 對照需至少兩個 NUMA 節點，前提不滿足時該子項如實標未執行，掃描是 TLB、prefetch、快取與 page table walk 的混合效應，不宣稱量到 DTLB 規格、DRAM 映射推論——stride 掃描曲線（256 B 至 512 KiB）僅供推論，記憶體控制器位址雜湊無法從使用者模式得知，不宣稱確定 row／bank／rank 映射、記憶體四項——含既有頻寬壓力加 WHEA-Logger 同窗事件關聯、D3D11 硬體 GPU FP32、VRAM 串流讀寫頻寬、PCIe 上傳／下載頻寬、dispatch jitter p50/p95/p99、GPU 光柵／紋理——全螢幕三角形填充率與單取樣／八取樣紋理吞吐，fill 場景 readback 逐位元組對 CPU 參考色驗證，紋理場景以 alpha 全 255 與像素變異確認執行，只量 offscreen render target 的光柵輸出，不外推成遊戲效能、GPU codec 吞吐——合成 NV12 移動圖樣經 Media Foundation Sink Writer（啟用硬體轉換、預先確認硬體 H.264 編碼器存在）編碼成記憶體內 H.264 位元流，量 fps 與輸出 Mbps；沒有捆綁影片、不寫檔不上傳，量的是全管線吞吐不宣稱裸編碼核心時間、I/O→GPU 管線——確定性 PRNG 內容寫入暫存檔並 FlushToDisk 後，磁碟讀取→GPU 上傳→compute 逐元素 FNV-1a→staging 回讀，與 CPU 參考逐元素比對驗證資料生命週期；各階段吞吐與端到端並列輸出，WARP 拒收、多域 Gauntlet——CPU（整數相依鏈）、記憶體（偽隨機掃描）、儲存（暫存檔寫讀驗證）三域同窗並行，逐窗取樣三域吞吐與 early/late 保留率；並行搶資源是設計目的，不合成分數、真實世界合成負載——SHA-256 指紋、確定性資料轉換、合成 JSON 產生與往返剖析三步驟序列流程，逐迭代取樣各步驟吞吐與端到端延遲；不是任何實際應用程式的錄製重播，延遲不外推成 UI 回應速度、可信度引擎自我稽核——以緊密／發散／含無效值／單樣本／混池等已知答案合成樣本集驗證統計引擎分類行為（NaN 不滲漏、百分位不內插、CV 分級、混池判定），分類不符整場拒收；此項不量任何硬體、儲存 QD、混合讀寫、三圖樣寫入驗證、逐 MiB FlushToDisk 持久化驗證、SLC 持續寫入、原生 IOCP engine 寫入／讀回、本機 127.0.0.1 TCP loopback 延遲、WASAPI 靜音供樣回呼間距／速率／疑似掉樣、D3D11 Present 幀節奏——vsync-on/off 逐幀間距、Clear + Present API 耗時與尖峰計數，Windows 睿頻爬升恢復——全核心 managed pulse 切換 idle/load/recovery、電源 API 頻率上限曲線與爬升／衰退／恢復偵測，Windows 吞吐衰退——全核心 managed throughput 分窗長跑、early/late 保留率與相鄰窗最大下降，且頻率只是 P-state 上限換算值，以及 Windows 電源狀態觀察——CallNtPowerInformation 查詢延遲、P-state／C-state 快照範圍與狀態變化偵測間距），其餘如實標 Deferred，不加權總分、不上傳。",
                "GPU 編解碼能力矩陣：D3D11 影像解碼 profile 列舉（H.264/HEVC/AV1/VP9 等）＋MFTEnumEx 硬體編碼器偵測，顯示卡頁新增編解碼卡片；誠實標示「此為能力宣告，非實測解碼速度」。",
                "磁碟表面掃描：循序讀取邏輯卷／實體磁碟、逐塊量延遲，慢區與讀取錯誤如實標記，附進度與結果統計；SMART 是韌體說的，這是實際讀一輪的互補量測（健康頁）。",
                "藍牙外設電量：列舉藍牙裝置並從 WMI BatteryStatus（GATT 電量映射）讀電量，讀不到以 — 呈現不猜值；健康頁新增外設健診卡片。",
                "NPU／算力基準：SIMD（AVX2 FMA）平行浮點實測 GFLOPS，與 NPU 廠標 TOPS 並列對比「標稱 vs 實測」（NPU 偵測頁）。",
                "核心記憶體池細目：NtQuerySystemInformation 直讀分頁池／非分頁池／Standby 各優先級／Modified／Free／Zeroed／Bad／Commit，RAMMap 式細項進記憶體頁，數值以 MB 如實呈現。",
                "外部報告解析：GPU-Z sensor log、AIDA64 XML、HWiNFO CSV 自動辨識匯入，證據實驗室可直接讀入第三方工具的讀值（不捆綁、但能讀別人的證據）。",
                "Wi-Fi 訊號診斷：Native WiFi API 直讀 RSSI／頻道／鏈路速率／認證，網路頁新增即時訊號卡片；原生結構改位元組平移解析，避免 padding 越界。",
                "TPM／Secure Boot 狀態：Win32_Tpm 讀規格版本與啟用狀態、登錄檔讀 UEFISecureBootEnabled（鍵不存在時誠實區分非 UEFI 與已關閉），健康頁新增信任鏈卡片。",
                "Thunderbolt／USB4 控制器：PnP 列舉裝置名稱、協定與驅動版本，USB 連結頁新增卡片；埠級速率需系統管理員，如實標示。",
                "HDR 能力解析：EDID CTA-861 HDR Static Metadata（亮度與支援旗標）＋DisplayConfig 查 Windows HDR 開關，螢幕色域頁新增 HDR 卡片；讀不到標示未知不猜。",                "藍色中隊守護進程真正上線：BlueSquadronBridge 過去從未被啟動（狀態永停在「尚未連線」），現改為啟動序列自動拉起；連線狀態與威脅時間軸提示同步（連線前「正在連線…」、連線後「即時偵測中…」）；開發版執行檔搜尋改逐層向上；重複初始化不會開出第二個進程。",
                "發佈改為兩個檔案分開下載：主程式不再內嵌守護進程（瘦身約 6 MB）；需要藍色中隊者另行下載 BlueSquadronBridge.exe 與主程式放同一資料夾即自動啟用，未安裝則安全頁顯示提示、其他功能不受影響。",
                "守護進程穩定性修復：命令逾時不再直接殺進程——開機高峰期系統查詢雍塞時，bridge 可能只是回應慢而非死掉，過去會被誤殺並顯示「處理程序已結束」；現在逾時僅放棄該筆回應、進程持續存活，握手逾時上限同步放寬到 30 秒、啟動探測 10 秒。",
                "守護進程直接點開時改為顯示提示（「XinSpect BlueSquadron 已開啟」）：說明它是背景服務、應與主程式放同一資料夾，不再是莫名其妙的空白黑視窗；由主程式背景啟動時完全不彈出，通訊零影響。",
                "安全頁總部標頭新增「守護進程」滑動開關：關閉即終止進程並停止輪詢（唯讀態勢評估照常運作），選擇記在設定檔、重開程式不再自動拉起。",
                "防護頁「防線狀態」展開列水平撐滿：×權重徽章與分數靠右對齊，不再擠在標題旁。",
                "系統風扇控制頁整頁改奔騰黃金版金色系（按鈕、滑桿、數值、勾選框），僅影響該頁。",
                "AI 對話：複製按鈕從文字上方移到下方；溫度滑桿加數值顯示；模型欄新增跳設定按鈕；最大輸出上限放寬至 32768，避免長回覆被截斷。",
                "關於頁：GLM 獨立球移出五行輪、DeepSeek 旁改放箭頭與動圖並放大、下方補 GLM 5.3 Flash／GLM 5.3；移除「聽懂掌聲」按鈕。",
                "特殊型號徽章：i9-KS 改亮金、CMP／Instinct 補角標、Quadro 膠囊改銀色與 RTX Pro 區分、至尊 ✕ 字形加粗放大。",
                "螢幕色域：移除 RGB 色彩立方（3D）、保留 CIE 色度圖（2D）；實用工具自檢成功不再顯示勾號（僅失敗標 ⚠）、色域移到清單最上。",
                "圖示庫移除四張超頻名板（ROG MAXIMUS／EVGA DARK／MEG GODLIKE／AORUS TACHYON）。",
                "版本命名：Blackops 改為 Everest、主題「極限版（東方之星）」（並修正上一版誤植的罕見字）。",
                "小修正：算力圖單一維度時改說明資料尚少、不出最強最弱對比；驅動安裝器 LHM 讀值檢查補 null 守衛。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.0.5",
            Date = "2026-10-01",
            Title = "Everest 2.0——超頻配色、懸浮窗、AI 複製、色域 2D/3D、工具箱合併與底層誠實化",
            Items =
            [
                "移除效能天梯榜：分頁、服務、內嵌榜單與 AI 工具一併刪除（AI 工具組 34→33 項）。",
                "顯示卡超頻頁配色修正：控制項固定曦藍強調色，不再隨紅色系主題變成警示紅；數值改一般墨色。",
                "懸浮窗增修：CPU／GPU／記憶體／頻率／FPS／1% Low／0.1% Low 各行可用齒輪選單開關；FPS 三行讀幀時間監測即時值（沒量測顯示 —）；視窗啟動時重申置頂。",
                "AI 對話：每則回覆可複製、整段對話一鍵複製；代理查詢紀錄改為「查了什麼／參數／結果」三段式。",
                "實用工具：載入後逐台背景自我檢測每個子工具可用性，清單標 ✓／⚠。",
                "螢幕色域自工具箱遷出為實用工具獨立子頁，新增 CIE 1931 色度圖（2D）。",
                "一鍵裝機併入工具箱：勾選推薦／全部勾選／批次安裝；winget 清單新增硬體工具與磁碟烤機分類。",
                "設定頁新增「驅動就緒」：WinRing0 實際載入偵測（分就緒／需管理員／缺檔／被擋）＋LHM 感測引擎狀態＋以系統管理員重新啟動。",
                "算力圖展示過程：每條長條標示資料來源、正規化換算與量測限制；新增總結分析與缺資料補測指引。",
                "繪圖管線測試誠實化：每階段做末幀像素檢核（空白幀不計分）、逐秒 FPS 曲線、測法說明與總結分析。",
                "NPU 增修：TOPS 估計改裝置名＋CPU 名雙路比對，擴充 Intel／AMD／Qualcomm 型號表，未命中時明說資料缺口。",
                "記憶體時脈解除 CPU-Z 依賴：SPD 直讀（JEDEC 時序）與 WMI 設定速率補位，來源列如實標示。",
                "螢幕檢測擴充：純色色卡之外新增灰階階梯／灰階漸層／彩色漸層／棋盤（1px・8px）五種圖形測試畫面，查階調、色帶與像素響應。",
                "簡中在地化補詞：螢幕→屏幕、軟體→软件、資訊→信息、影像→图像、滑鼠→鼠标。",
                "拜神按鈕從標題列移到總覽頁標題行（與複製規格摘要、自訂磁貼並排）。",
                "拜神視窗重新設計：視窗加寬至 720px、乖乖圖片放大、香爐與神桌一體化、三根香點火焰、移除右上角 X 按鈕。",
                "新增「燒香」按鈕：長煙霧 3.5 秒、深灰色煙霧、5 秒冷卻（按鈕變灰）、提示「已上香，心誠則靈」。",
                "五條使用守則改寫為一本正經的科普風格（光譜選擇性、密封完整性 SSF 因子、乖乖場指數衰減、空間耦合距離平方反比、薛丁格免責聲明）。",
                "新增泛中華區絕密標注（CLASSIFIED）：大中國（含唐努烏梁海及蒙古）、日本（含琉球）、韓國（含北韓）、印度支那半島、馬來亞半島、印度尼西亞群島。",
                "祈福語不再連續重複（連按「拜」保證每次不同句）；煙霧動畫修復（ResetSmoke 清除殘留，每次必定冒煙）。",
                "共用 AI 模型從 Llama 3.3 70B 升級為 gpt-oss-120b（免費額度內最強）；Worker 補 OpenAI 格式回應解析。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.0.4",
            Date = "2026-09-29",
            Title = "簡體中文在地化修好 ＋ 運算穩定性壓測（y-cruncher 橋接）",
            Items =
            [
                "簡體中文在地化過去其實從未真正生效（2.0.0 列為賣點卻是半套）：重啟必回繁體、側邊欄不跟著轉、繁簡往返還會把「暫存」漂移成「快取」。這一版根治——首次轉換即保存原文、之後永遠從原文出發（可逆、冪等），啟動時套用已存偏好，逐頁與側邊欄全部接線，並補上 Run 行內文字與 ToolTip 的轉換；順手修掉一個含 Run 的文字塊會丟「集合已修改」而崩潰的臭蟲。（系統匣／對話框／更新紀錄等動態文字留待下一批）",
                "新增「運算穩定性壓測」（實用工具）：偵測你已安裝的 y-cruncher（免費可攜工具，本程式不內含其執行檔）→啟動→解析結果，抓出 CPU／記憶體在壓力下的靜默運算錯誤。原生壓測只量溫度與吞吐，這一項驗的是「算得對不對」——判定附上 y-cruncher 原始輸出供人核對，不憑脆弱字串比對下死結論。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.0.3",
            Date = "2026-09-29",
            Title = "驗機對帳擴充：處理器改標偵測 ＋ PCIe 鏈路降速",
            Items =
            [
                "新增 R-CPU-05「改標剋星」：矽晶最大非睿頻倍頻×實測 BCLK 推得的基礎頻率，與處理器回報的基礎頻率對帳——改標改得了品牌字串，改不了燒進矽晶的倍頻上限；兩者對不上常見於改標或外頻超頻。",
                "新增 R-CPU-02 工程樣品標記（品牌字串含 ES／QS 或 \"…0000\"）、R-CPU-03 快取層級異常（L3 為 0，或非混合架構下 L2 總量不能被核心數整除）、R-CPU-04 虛擬層橫幅（偵測到 hypervisor 時提醒 CPUID／MSR 讀值可信度下降）。",
                "新增 R-LNK-01 PCIe 鏈路寬度低於裝置能力（整機取最劣一條）：判定只看寬度——寬度不足不會自己好，速度低多為閒置省電降速、負載中回升，故不拿速度誤報。",
                "以上規則全部自動流入整機驗機報告，仍守相符／矛盾／讀不到三態，不給分數、不下「正品／翻新」結論。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.0.2",
            Date = "2026-09-28",
            Title = "整機驗機報告(可匯出存證) ＋ 逐核微碼一致性",
            Items =
            [
                "新增「整機驗機報告」：把硬體證據實驗室裡所有對帳規則的判定收攏成一份帶時間戳、可分享的整機報告，矛盾排最前、讀不到次之、相符最後，逐條附證據來源（讀取方法）與可能的正當成因。仍守相符／矛盾／讀不到三態，不給分數、不下「正品／翻新」結論——連全相符的總結也只說「讀得到的事實彼此對得上」，不代表機器一定沒問題。",
                "驗機對帳頁新增「匯出驗機報告」按鈕：把最近一次結論輸出成純文字單子（原子寫入），供二手交易存證；還沒跑過驗機時如實提示先跑，不產生空報告。",
                "新增 R-CPU-06 逐核微碼一致性：經簽章驅動直讀每個實體核心的微碼版本（RDMSR 0x8B，唯讀），各核版本不一致可能是 BIOS 只更新了部分核心、微碼載入失敗或遭竄改。嚴守只讀不寫；驅動橋接不可用時標「無法判定」，不猜值。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.0.1",
            Date = "2026-09-25",
            Title = "二手驗機對帳、作業系統分析頁、硬體參考圖、導覽併入分頁",
            Items =
            [
                "新增「二手驗機對帳」（在硬體證據實驗室裡）：把已讀到的硬體事實互相對帳，把矛盾連同證據列出來——記憶體混批／序號異常／未達標稱速度／陣列對不上／ECC 宣稱與位元寬度不符；每顆碟再驗通電小時 vs 累計寫入、已用壽命 vs 寫入量、不安全關機多於通電次數、NVMe 關鍵警告、宣稱容量 vs 可定址容量、宣稱轉速 vs 機械屬性；電池滿充 vs 設計容量。共 12 條規則。只給相符／矛盾／讀不到三種判定，不給分數、不下「正品／翻新」結論，每條矛盾都附可能的正當成因，讀不到就誠實標讀不到。",
                "新增「作業系統分析」頁：版本、授權、更新狀態、安全態勢收攏在一頁。",
                "硬體參考圖：腳座腳位參考、M.2／U.2 介面的 Key 缺口、DIMM 插槽缺口位置都加上示意圖。",
                "導覽重整：主機板／顯示卡／晶片組／SATA／PCIe／供電等獨立分析頁併入對應主檢視的分頁，側邊欄精簡；深入分析整合進硬體群。",
                "磁碟讀取全面加上逾時看門狗：某些碟（特別是走非標準轉接的）的 IOCTL 會卡在核心裡回不來，過去可能讓程式凍住，現在逾時就當「讀不到」，逐碟獨立，不再拖垮整頁。",
            ],
        },
        new ChangeEntry
        {
            Version = "2.0.0",
            Date = "2026-09-19",
            Title = "Everest 2.0：13 項修正、簡體中文、頁面重新歸類、FPU/AVX2 烤機",
            Items =
            [
                "修好 13 個缺陷：HWiNFO 簽章位元序、Core Temp 名稱、晶片組被 SMBus 搶候選、PCIe 讀不存在的登錄值、繪圖測試凍結 UI 15 秒、核心驅動無安全描述符、Core Temp 華氏值標成 °C、距 TjMax 模式整頁空白、BootRepair 註解不實、十個裸 catch 改用 Diag.Swallow、HWiNFO 互斥鎖、HWiNFO ANSI 標籤。",
                "新增 108 組真正的簡體中文技術用語：記憶體→内存、顯示卡→显卡、效能→性能等。在設定頁切換語言即時生效。",
                "15 個頁面重新歸類：硬體分析頁（晶片組、PCIe、顯卡、SATA、供電、驅動、NPU、腳座、DIMM、M.2）從工具箱移到硬體群組，側邊欄直接看得到。算力圖與繪圖管線測試移到監控，一鍵裝機與系統修復移到系統。",
                "烤機加入 FPU 純超越函數與 AVX2 向量浮點兩種模式。AVX2 模式在 Intel 上會觸發 AVX offset 降頻，可用效能天花板頁觀測。不支援 AVX2 時自動退回混合模式。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.9.9",
            Date = "2026-09-08",
            Title = "1.x 終章——Extreme Edition「北極星」：硬體證據實驗室、紅黑 EE 主題、菜鳥儀表板",
            Items =
            [
                "新增「硬體證據實驗室」：版本化硬體時間膠囊（JSON + SHA-256 完整性 + 敏感遮蔽）、保存與載入快照、兩份快照逐欄差異比較（新增/移除/變更/不變 + 數值 delta）。每個事實附穩定鍵、分類、繁中名稱、值、單位、來源、可信度、敏感旗標與量測時間。",
                "新增「PCIe 資源審計」：列舉 present PCI 裝置的完整拓撲（父子/橋接器/Vendor/Device/Subsystem/Revision/Class），顯示 Windows 已配置 BAR/IO/IRQ/DMA 資源，記錄問題碼與錯誤旗標。BAR 標示為「Windows 配置資源」而非 VRAM——兩者是不同的事。",
                "新增「SPD 一致性稽核」：交叉核對原生 SMBus SPD、CPU-Z、SMBIOS 與目前時序；檢查 CRC/checksum、JEDEC 廠商、料號、序號、容量、速度與製造年月；分類為一致/矛盾/缺資料/可疑。不武斷宣稱假貨——每個判定附來源和值。",
                "新增「裝置與驅動故障分析」：列舉 present 與 non-present（幽靈）PnP 裝置，蒐集 instance id、描述、類別、製造商、問題碼、父裝置、服務、驅動版本/日期/簽章；幽靈裝置只標「目前未連接」，不當故障。",
                "新增「證據時間軸」：append-only 版本化 JSONL 格式，支援 counter reset/wrap/缺口辨識；產生客觀事件（PCIe 降級、NVMe 媒體錯誤淨增加、有效頻率比等）。不估算剩餘壽命。",
                "新增「菜鳥儀表板」：大型健康度圓環 + 一句話總結 + 溫度監控條 + 硬體清單摘要 + 一鍵優化入口。簡易模式首頁。",
                "新增「故障排查嚮導」：六個常見場景（電腦很慢、遊戲卡頓、藍屏、風扇太吵、開機很慢、網路不穩）的逐步引導，每步附即時讀值與建議，底部導向相關進階頁。",
                "新增 Extreme Edition「北極星」紅黑主題：深黑（#0D0D0D）+ 紅（#CC0000）工業風配色，設定頁可切換。副標題「北極星」預設模糊，懸停清晰——彩蛋式存在。",
                "感測器閘門修正：Power 0W 改為拒絕。運行中的裝置不可能消耗 0W，LHM 回報 0 代表感測器沒有讀到資料，顯示「—」而非誤導性的 0.0 W。",
                "AI 連線改善：HttpClient 逾時從 180 秒縮短為 45 秒，避免端點不通時枯等三分鐘。錯誤訊息區分共用額度 Worker 不可用與本機 Ollama 未啟動，附替代方案。",
                "SMART 讀取失敗訊息優化：SATA 控制器拒絕 SMART_RCV_DRIVE_DATA 時明確說明是控制器不支援此命令，不是磁碟有問題，並建議使用磁碟原廠工具。",
                "深度規格載入序列化：加入信號量防止啟動與重新初始化的深度規格載入重疊（防 CPU-Z 報告檔案衝突）；移除原生 SPD 讀不到時立即清空的行為，保留既有值直到 CPU-Z 回報完成。",
                "頻率量測防重入：加入 _runTask 欄位，CPU 頁量測進行中時 Evidence Lab 呼叫共用同一個 Task，不再平行跑兩份。快取的頻率事實改用 FreqTruth.LastMeasuredAtUtc 時間戳，不再被標為快照時間。",
                "驅動稽核新增 AllRows 公開屬性：快照與報告改從未篩選清單收集，使用者的搜尋或「只顯示需要注意的」篩選不再影響匯出內容。",
                "SPD CRC 判定修正：兩段都已知才算 known，避免只驗了一段就宣稱「兩段 CRC 均一致」。",
                "裝置在場判定修正：fallback 改為只要 devnode 有狀態就視為在場，不再把 Code 22/28/43 裝置誤標為幽靈。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.9.2",
            Date = "2026-09-05",
            Title = "記憶體 SPD 改為自己直讀（不再需要 CPU-Z），磁碟讀取加上逾時看門狗",
            Items =
            [
                "記憶體頁的 SPD 深度資料改成曦覽自己走 SMBus 讀模組上的 EEPROM，不必再先裝 CPU-Z 並跑過一次。兩條路徑都走：主流桌上平台的 DIMM SPD 掛在晶片組（PCH）的 SMBus 上，HEDT 與伺服器平台（X299、C621、LGA3647、Threadripper）掛在處理器記憶體控制器自己的 SMBus 區段上，而且是兩組——所以同一台機器上會有兩條不同的模組都回報位址 0x50。讀不到就退回原本的 CPU-Z 報告，因此在讀不到的機器上沒有任何改變。",
                "要說清楚一個前提：直讀走的是與 MSR 各頁相同的 WinRing0 橋接，而那個橋接目前是到本機的 NuGet 快取去載入它需要的組件。也就是說便攜執行檔在沒有那份快取的機器上取不到橋接，SPD 直讀（以及頻率真相、MCA、RDT 那些硬核唯讀量測）都會回報讀不到，記憶體頁則退回 CPU-Z 報告。這是既有的散佈方式造成的，不是這一版的改動；把那份組件隨執行檔一起帶著是下一版要處理的事。",
                "匯流排是共享的，所以全程讓路而不搶。先取各家監控軟體共用的具名互斥鎖（CPU-Z、AIDA64、HWiNFO 與主機板燈光軟體都遵守同一個名字），取不到就回報「請關閉它們後重試」；再取控制器的硬體旗號，讀到別人持有就放棄，而且絕不寫回去清掉它——那等於把別人進行中的交易掀掉。每筆交易有毫秒級上限，逾時就收尾放棄、不重試，因為卡住的那筆還在硬體裡，再發一次只是多卡一筆。走處理器那條時還要把韌體的 DIMM 溫度輪詢停下來，結束時原樣還原；不還原的話主機板從此讀不到記憶體溫度，風扇曲線會跟著失準。",
                "只讀不寫，而且那條線是用白名單守住的，不是靠事後檢查。程式碼層只允許 SPD EEPROM 的 0x50–0x57（讀）與 DDR4 的兩個切頁位址 0x36／0x37（寫），其餘一律拋例外，並有測試釘住「連起始訊號都不許送出去」。SPD 的寫入保護指令（SWP0–2、CWP）連程式碼路徑都不存在——寫壞一條模組的 SPD，主機板會認不出它、開機直接不過，而且沒有軟體層的復原方式。",
                "卡片上新增三列。顆粒廠：只有直讀分得出「誰組的模組」與「誰的顆粒」，那是 SPD 裡兩個獨立的欄位。來源：寫明這一筆是從哪一條匯流排讀到的，或者是「CPU-Z 報告」——同一張卡片可能來自兩種可信度完全不同的來源，畫面上要說得出來。SPD 校驗：兩段 CRC 的結果；不符時把存起來的與重算出來的都列出去，那是這顆 SPD 被改寫過而沒有重算校驗的直接證據。",
                "解出來的每一格都拿 CPU-Z 對同一串位元組的獨立解讀對過帳：容量是由顆粒密度、顆粒寬度、rank 數與匯流排寬度算出來的（不是抄某一格）、支援的 CAS 延遲位元圖、最高標準頻率，以及換算到最高標準頻率的時鐘週期 22-22-22-52-74 與兩組 XMP 的 18-23-23-58-81、20-28-28-64-94——三列分別與 CPU-Z 的 JEDEC 第 12 列、XMP 第 1 列、XMP 第 12 列逐格相同。刻意不重現 CPU-Z 那張 13 列的降頻時序表：那是它自己的推導，頻率欄算不出同樣的值（CL10 那列它寫 733 MHz，同一組原始值推出來是 727 MHz），要對上就得猜它的取整規則。改成列出模組裡真正存著的奈秒原始值——奈秒值是事實，時鐘週期是隨頻率而變的推導。",
                "讀不到就說讀不到。全 0 或全 0xFF 一律判為讀不到：不轉送 SMBus 指令的外接盒與多工匯流排會帶 ACK 回一整片 0 或 F，把它當有效值會解出「製造於 2000 年第 0 週」這種看起來很像真的假結論。製造日期是 BCD，欄位沒燒時誠實寫「SPD 裡沒有燒製造日期」而不是留一個橫線讓人以為是讀取失敗。每一條都連讀兩次逐位元組比對，兩次不一樣就判讀不到——因為「SPD 被改過」是一筆發現，「我讀壞了」是我的錯，兩者在驗機上的意義天差地別。DDR5 明說不支援：SPD5 hub 的協定與 DDR4 不同，而沒有真實位元組可以驗證就不寫解碼器。",
                "磁碟讀取全部套上逾時看門狗，修掉一個表現不是錯誤而是「整個程式停住」的風險。實測記錄：一支列舉實體磁碟的程式卡在某顆碟的 IOCTL 裡沒有回來，那個行程連提權後的強制結束都殺不掉（卡在核心模式的不可中斷 I/O），並一路握著檔案鎖直到重開機。同一組同步 IOCTL 正是儲存頁與「這台機器多老了」在用的，所以在某些碟上按一下「讀取」就足以把整個程式凍住。現在每一次磁碟讀取都跑在背景執行緒、單顆碟三秒為限，逾時就當讀不到並指出是哪一顆沒回應，而且不重試、不換路徑。",
                "顯示卡、磁碟與主機板也有專屬的品牌徽章了（原本只有處理器有，其餘一律退回通用字形），並讓徽章支援第二枚膠囊——雙重身分的型號（例如 X5698 掛「Everest」再加一枚藍色「Xeon」）一眼看得出是哪一種。同時補上九條整表不變式檢查，其中一條會在官方 logo 資料夾少掛進專案時直接紅燈：那種缺漏在建置期不會報錯，只會在執行期安靜地退回通用字形。",
                "NVMe 健康紀錄的位移收斂成單一份型別化快照，顯示用的資料列與要對它做算術的地方都從同一份取值。1.9.1-B1 那個位移錯誤的根因就是同一個檔案裡存在兩套位移，一套對一套錯——位移只出現一次，就不會再各自漂移。",
                "另外落下了二手驗機稽核的事實模型、規則引擎（記憶體與儲存共十一條規則）與 SMBIOS 型別化讀取器，但還沒有對應的頁面，這一版看不到它。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.9.1-B1",
            Date = "2026-09-03",
            Title = "NVMe 健康紀錄的位移修正、錯誤日誌，以及 Resizable BAR 與執行緒遷移",
            Items =
            [
                "修好 NVMe 健康紀錄（log page 0x02）的位移錯誤——這是一個從加進來就存在、而且畫面上完全看不出來的缺陷。兩個根因各錯一次：①關鍵警告被當成 2 個位元組，而規格是 1 個，於是溫度、可用備用空間、已使用壽命整批往後平移一格；②那些計數器是 128 位元（16 位元組）而不是 64 位元，於是從累計寫入量開始，電源循環、通電時間、不安全關機、媒體錯誤、錯誤紀錄筆數每一個都落在別的欄位上。結果是每一項都讀得到、看起來也都像合理的數字，只是全都不是它標的那一項。發現的方式是同一個檔案裡的 TryReadPowerOnHours 用的是規格上正確的 0x80，而健康紀錄解碼用 0x50——兩者對不起來。",
                "當時的測試沒有抓到，因為那份合成紀錄是照著實作的位移建的，等於把錯誤鎖了起來。現在整份佈局寫成 NvmeLogDecoder 裡的具名常數，測試改對著規格建資料，並額外釘住兩條直接對應根因的斷言：溫度緊接在 1 個位元組的關鍵警告之後（0x01），以及每個 128 位元計數器相隔 16 位元組。",
                "關鍵警告改為逐位元解讀。原本只顯示「0x0002」這種原始十六進位，等於沒說；現在每一位元都是一句可行動的話：備用空間低於門檻（該準備換碟了）、溫度超出臨界範圍、可靠性已降級、已進入唯讀模式（現在還讀得出來但寫不進去，立刻備份）、揮發性記憶體備份失效（突然斷電可能丟掉已回報完成的寫入）、持久記憶體區唯讀。未定義的位元照實列出位元號，不假裝認得。",
                "新增 NVMe 錯誤資訊紀錄（log page 0x01）：每一筆記著錯誤序號、出錯的命令（提交佇列與命令 ID）、狀態碼與 LBA。這是「這顆碟開始要壞了」最早的證據所在，而 Windows 完全不看它。狀態碼會翻成人看得懂的一句話（讀取無法修正、寫入故障、端到端保護檢查失敗…），查不到的則照實回報原始 SCT／SC，不編一個聽起來合理的說法；LBA 只在媒體類錯誤上有意義，其餘型別寫「—」而不硬印數字；錯誤計數為 0 的空槽位不列——一整排「#0」會被讀成這顆碟上有 64 筆錯誤。讀不到就說讀不到（USB 外接盒多半不轉發 NVMe 命令）。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.9.1",
            Date = "2026-09-03",
            Title = "修好「記憶體延遲曲線」一按量測就整頁當掉，以及那一欄從來沒有顏色",
            Items =
            [
                "修好「記憶體延遲曲線」量測完成之後整頁開不起來的當機。偏差表裡負責上色的轉換器寫成 SeverityToBrushConverter——那是 C# 的類別名稱，資源字典裡登記的鍵其實叫 SeverityToBrush。StaticResource 找不到鍵不會退讓成預設值，而是直接丟例外，再被 XAML 包成 XamlParseException，於是那張卡連著整個「效能」頁一起掛掉，畫面上只剩一連串錯誤對話框。這個錯從 1.7.6 一路帶到 1.8.2 都沒被抓到，盲區和設定頁那個 Run 元素的 Text 繫結一模一樣：邊界對照表與偏差表在量測完成之前都是空的，ItemsControl 沒有資料就不會去具體化它的樣板，樣板裡的錯也就一次都沒被評估過——編譯得過、煙霧測試也過，使用者一按就炸。",
                "同一張表上另一個獨立的缺陷：可信度那一欄永遠是灰的。偏差率的文字顏色本來就是可信度在畫面上唯一的呈現（高可信綠、中可信琥珀、低可信紅），但資料列餵給轉換器的是字串「Good」與「Warning」，而轉換器只認 Severity 列舉，拿到別的型別一律回中性灰。也就是說就算鍵名沒寫錯，三個可信度還是會畫成同一個顏色，這個資訊從加進來那天起就沒有真的傳達出去。資料列改為直接帶 DeviationConfidence 列舉，另給一個對應到狀態色的屬性讓轉換器取用；原本靠字串裡有沒有「高」「低」這幾個字來反推等級的寫法一併刪掉。",
                "補上兩道檢查，一道針對這個錯，一道擋住整類。前者把兩張表填進資料之後真的算繪一次「效能」頁——只有算繪才會迫使樣板被具體化，那正是原本的煙霧測試漏掉的一步——再逐列比對三個可信度是不是真的畫成三種不同的狀態色；它自己也會確認樣板到底有沒有被具體化，否則這條測試會安靜地退化成什麼都沒驗。後者是一遍靜態掃描：全站每一處 StaticResource、DynamicResource 與 FindResource 用到的鍵，都必須在全域資源字典或同一個檔案裡找得到，找不到就紅。這種錯只在樣板真的被畫出來的那一刻才炸，資料是空的時候測試根本走不到那裡，所以只有原始碼掃描抓得住。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.9.0",
            Date = "2026-09-02",
            Title = "體質評分重做、設定頁當機修復，以及一輪面向新使用者的減法",
            Items =
            [
                "「體質評分」整支重寫。舊版是取樣 5 秒、抓峰值頻率與當下電壓這「一個點」，套一條寫死的 Skylake-X 參考線，再用 score ＝ 60 ＋ ΔV/0.05×12 換成 0–100 分。那個分數有四處站不住腳：單點分不出「體質好」與「使用者自己降過壓」；一條寫死的線套到別的世代會系統性偏移，畫面上卻仍是一個看起來合理的分數；那條映射沒有統計意義、也沒有任何不確定度；而峰值頻率正好是整條曲線最右端、外插誤差最大的點。新版改成多點 V/F 特徵化：程式自己控制負載階梯（1／2／4… 顆實體核心滿載）——同時活躍的核心數本身就是睿頻表的索引，所以處理器會自己沿原廠曲線移動，全程唯讀，不寫任何倍頻或電壓。逐階取該階最低電壓與 APERF/MPERF 有效頻率湊成一個工作點，最小平方擬合 V ＝ a ＋ k·f，在重心頻率（OLS 迴歸線必過此點，且預測誤差在此最小）上與世代參考線相減得 ΔV，再以族內離散 σ 換成推估百分位並附 95% 區間。階梯順序刻意由兩端往中間交錯，否則溫度隨核心數單調上升、頻率單調下降，兩者完全相關，事後就分不出斜率裡有多少是漏電隨溫度貢獻的。",
                "體質評分的四道閘門：型號不在參考表內（含伺服器部件）、工作點少於三個、頻率跨距太小、以及「使用者已手動改過核心電壓」——任一成立就只給實測值、不給百分位。最後那一項是舊版最大的漏洞：手動降壓過的機器會拿到一個虛高的體質分數，而畫面上看不出來。頁面上把四件事分開陳列：推估（百分位）、實測（ΔV ± 標準誤、V/F 斜率 mV／100 MHz ± 95%、R²／點數／跨距／殘差、有效切換電容）、條件（信賴度與溫度漂移），以及方法與每個數字的 MSR 出處。取到的每一個工作點連取樣數都逐列列出——那是整份評定的依據，不該藏起來。也順手處理了本機這一級（Skylake-X）的實機陷阱：封裝能量計 0x611 不反映真實功耗（閒置與滿載只差幾個百分點），所以功耗讀值要先拿閒置窗自我驗證，不通過就不列有效切換電容與閒置功耗，並說明原因。",
                "「核心電壓 Vcore」不再自成一卡，併入「目標時脈規劃」。倍頻拉高多少、電壓要跟著給多少本來就是同一個決定，原本分成兩張卡（中間還隔著「快取」）只能來回對照同一個旋鈕。類比電壓錶、微調鈕與危險等級徽章全部搬進去，和倍頻滑桿上下相鄰；電壓仍有自己的「套用電壓」按鈕，不會被「套用目標時脈」連帶寫入，高電壓二次確認也照舊。",
                "修好一個會讓設定頁整頁開不起來的當機：診斷紀錄那一列用了 Run 元素的 Text 繫結，而 Run.Text 在 WPF 裡預設是 TwoWay——繫到唯讀屬性上會在樣板載入的那一刻丟 XamlParseException。已補上 Mode=OneWay，並加了一條靜態掃描守住全站每一處 Run.Text 繫結：這種錯只在樣板真的被具體化時才炸，資料是空清單時測試根本跑不到，所以只有原始碼掃描抓得住。",
                "說明提示與更新紀錄裡的標記語法全部清掉。那些文字畫的是純文字的 TextBlock，所以 Markdown 的雙星號粗體與 HTML 的 b 標籤都不會變粗，只會把那幾個字元原樣顯示出來——寫的時候看起來像在強調，使用者看到的是夾著星號或尖角括號的句子。全站找到五處（隱形停頓、機器年齡、開機耗時分解、簡易模式，以及本次新寫的體質評分條目），一律改用中文引號。並加了一條測試把說明表、更新紀錄、工具箱提示與體質評分產出的每一段文字都掃過：這些欄位禁止任何標記語法，連寫在更新紀錄裡當例子都不行——這一條剛加完就先抓到自己。",
                "修好測試回合的偶發逾時。碰 WPF 的測試類別有五個，xunit 預設讓不同類別平行跑，而 Application 的資源字典與 Dispatcher 綁在建立它的那條執行緒上——兩個類別各自開 STA 執行緒去讀同一份資源、或在非擁有者執行緒上算繪，就會卡住不返回直到逾時。症狀很容易誤判：失敗的是逾時而不是斷言，失敗的組合每次不一樣，單獨跑每個類別又都會過。歸進一個停用平行化的集合即可，整回合從六分鐘（含四個逾時）回到七秒。",
                "修好「簡易模式」從加進來那天起就沒有被存檔的問題：設定檔的結構裡少了對應欄位，所以勾了之後重開程式又變回詳細，而且畫面上沒有任何線索。順手加了一條測試：凡是 setter 會呼叫存檔的設定，都必須真的出現在結構定義、讀取與寫入三段程式裡。",
                "首次啟動時會問一次「要看到多少東西」：簡略（側邊欄只列一般會用到的約 20 頁）或詳細進階（全部頁面，含硬核唯讀量測與超頻模組）。對話框下方直接寫明之後去哪裡換（設定 › 外觀 › 簡易模式），以及被收起來的頁面按 Ctrl+K 照樣搜得到——選錯版本的人第一個念頭就是「怎麼換回來」，如果只能自己摸索，這個對話框就從幫忙變成了阻礙。問過一次就記下來，不會每次啟動都問。",
                "總覽頁移除「AI 評價」磁貼。側邊欄第二項就是完整的 AI 評價頁，在總覽再放一塊只做同一件事的磁貼是重複入口，佔掉的又是第一眼會看到的位置。舊使用者設定檔裡留著的磁貼識別碼會被安靜忽略，整份版面不受影響。",
                "移除「事件時間軸」分頁。它彙整的警示、降頻、磁碟壽命與藍屏紀錄仍然在跑（健康頁、瓶頸分析、升級建議與 AI 工具都還在用這份資料），只是不再有一個專門的頁去看那張清單——同一段時間的溫度與頻率曲線在「歷史回放」看得更清楚。瓶頸分析原本寫「到事件時間軸看發生的時間點」，已一併改指向歷史回放：指一個不存在的分頁比不指更糟。",
                "新增「執行緒遷移」頁（實用工具，需系統管理員）。這一頁補的是「明明還有很多核閒著卻很卡」的另一半——一半是中斷全落在同一顆核上，那在「DPC 延遲」看得到；另一半是執行緒一直被搬來搬去，每次搬動都把已經拉進 L1／L2 的資料留在原地，跨 CCX 或跨 NUMA 時連 L3 都得重新拉。後者在工作管理員裡完全看不見：使用率一樣、頻率一樣，就是慢。機制是 ETW 的核心上下文切換事件（零驅動安裝），把每條執行緒上次落在哪顆核記下來，換了就是一次遷移，再用處理器拓樸分成四層：同實體核心（SMT 兄弟）、同末級快取內換核、跨末級快取、跨 NUMA。一萬次在 SMT 兄弟之間跳和一萬次跨 NUMA 跳是完全不同的兩件事，所以不給一個「每秒遷移數」了事。",
                "執行緒遷移的四個刻意決定。①邊收邊累加成計數，不留原始事件：上下文切換是全系統最高頻的事件之一，本機實測每秒兩萬多筆，留全量只會把記憶體吃光（這一課「DPC 延遲」那一頁上過）。②扣掉自己：量測本身就是一條在跑的執行緒，會製造切換也會被遷移，算進去就是把觀察者算進觀察結果。③行程排名依「遷移率」而不是絕對次數——絕對次數只會把最忙的行程排在最前面，那是同義反覆；切入次數少於 200 的也不列，否則只切了 3 次而其中 2 次換核的背景服務會以 67% 佔住第一名。④只支援單一處理器群組（≤64 邏輯處理器）：多群組機器上事件裡的處理器編號另有一套對應規則，沒有實機驗證過就直接拒絕，不給一個可能錯的分層。",
                "執行緒遷移刻意不下判決。遷移多寡取決於工作型態：I/O 密集的工作每次喚醒都可能落在別的核上，那是排程器把工作放到現在有空的核上，不是缺陷。所以只給分層比例與每秒次數，不說「你的排程有問題」。實機驗證也抓到一個表達上的洞：本機（i9-7980XE，Windows 回報全核共用一片末級快取）根本不會有跨末級快取的遷移，那一列會憑空消失、看起來像量測漏了——現在會明說「本機的末級快取只有一片，所以同末級快取內換核已經是這台機器上最貴的一層」。",
                "「PCIe 鏈路」頁新增「Resizable BAR」卡片：顯示卡的記憶體視窗到底被撐開了沒有。ReBAR 要 BIOS 開啟、驅動支援、CSM 關掉、以純 UEFI 開機、開機碟是 GPT，缺一個就不生效——而 Windows 沒有任何地方告訴你現況，驅動控制台說「支援」也不等於現在真的生效。刻意不走 PCI 設定空間：ReBAR 的能力結構在 0x100 之後，而傳統的 0xCF8／0xCFC 機制只到 0xFF，到不了那裡（同一頁上面那張表就是走那條路的）。改問 Windows「這個裝置實際被指派了哪些記憶體範圍」，那是現在真的生效的視窗而不是能力宣稱值，而且不需要驅動也不需要管理員權限。判定的依據（每一段位址範圍與大小）逐段列出。",
                "Resizable BAR 的兩個判讀原則，都是實機驗證逼出來的。①覆蓋率只當事實看，不拿去打分數：BAR 尺寸一律是 2 的次方，12 GB 的卡最大只拿得到 8 GB 的視窗，覆蓋率 67% 是規格使然而不是設定沒開好——用「要接近 100% 才算生效」這種規則會把正常的機器判成有問題。②模擬器與串流軟體裝的虛擬顯示卡也在顯示卡類別裡，但它們不是 PCI 裝置、沒有 BAR，判成「不適用」而不是「讀不到視窗」，後者是把正常情形講成疑似故障。另外顯示記憶體容量必須靠驅動機碼對上，不能靠列舉順序——實機第一次跑就把 12 GB 掛到了一張虛擬顯示卡上，是名字對不上才發現的；也刻意不用 WMI 的 AdapterRAM，那是 32 位元欄位，超過 4 GB 就溢位。",
                "「PCIe 鏈路」頁改為進頁自動掃一次（唯讀，一個位元都不寫），並且分得出「讀不到」與「真的沒有」。原本要自己按「重新掃描」，而旁邊同樣是唯讀查詢的頁都是自動讀的，於是這一頁看起來就像壞了。更糟的是驅動沒真正開起來時，整趟掃描會安靜地回 0 條、畫面顯示「共 0 條鏈路」——那句話會被讀成「這台機器沒有 PCIe 裝置」，和事實正好相反。現在先探 00:00.0（x86 上必然存在的主機橋接器），連它都讀不到就明講三個可能原因（沒有以管理員執行、驅動未載入、核心隔離或廠商封鎖清單擋掉 WinRing0），掃完也會分別報「掃到幾個 PCI 功能」與「其中幾條有已建立的鏈路」。",
                "允許同時開多份曦覽（設定 › 一般，預設允許，可關回單一實例）。並排比對兩份報告、或一邊燒機一邊在另一個視窗翻別的頁面時用得到。三個實際後果都寫在說明裡而不是藏著：設定與歷史是「最後寫入者贏」（寫檔本身是原子的，不會出現寫一半的檔案）；WinRing0 是全機共用的驅動服務，其中一份結束時會把它收掉，另一份剩下的暫存器讀取就開始顯示「—」；兩份同時做寫入型量測會互相干擾結果。",
                "工具箱移除「曦覽內建：X」標籤與「只看曦覽做得到的」篩選。那枚標籤自 1.6.2 起就不可點（工具箱不做導覽，那是左側欄與 Ctrl+K 的事），剩下的只是在每一列後面重複「我們也有」，佔了位置又不能做任何事；篩選則整個建立在那枚標籤之上，標籤不見了就沒有東西可以對照。對照說明（含曦覽做不到的部分）改為只留在主按鈕的滑鼠提示裡，一句都沒有刪。",
                "騰出來的位置換成真正需要警告的東西：會寫韌體、整碟抹除或改開機結構的工具旁邊掛「危險」或「注意」徽章，滑過去就是最壞情況。目前標為危險的四支——Intel FPT（fptw64）、HDD Low Level Format Tool、RWEverything、Thaiphoon Burner——共同點是出錯要靠外部燒錄器或送修才救得回來，不是重開機能解決的。徽章有測試守住：標了等級就必須寫清楚後果，而且不准用「請小心使用」這種沒有資訊量的話帶過。若你把下載好的執行檔裝進「插槽」，主按鈕會真的啟動它，所以危險等級的工具在這種情況下會先要求確認一次。",
                "工具箱新增三塊曦覽自己做不到的：①真偽與表面檢測——H2testw（寫入亂數再回讀比對，抓假容量的 U 盤與記憶卡）、HDDScan（逐磁區表面掃描與壞道檢測）、HDD Low Level Format Tool（整碟寫零）；②資料救援與開機修復——TestDisk & PhotoRec（修分割表與開機磁區、依檔頭救檔案）、Recuva（誤刪救援）；③韌體與底層——Intel FPT（fptw64）。全部只給官方下載頁，一如既往不內含任何外部執行檔。USB 主控的量產／刷寫工具刻意不收：那些是逐主控晶片的版本，沒有官方發佈站，只能在論壇轉手——曦覽不會為了把清單堆長而指向一個來源不明的連結。",
                "關於頁的協力名單改成一張五行輪：照傳統五行圖的排法（金在正上，順時針木、水、火、土）把五個協力模型各就各位，圓心標「五族共和」——金 Claude Opus 5、木 Claude Opus 5 Thinking、水 Claude Opus 4.8、火 Claude Opus 4.8 Thinking、土 Claude Opus 4.6。圖是自繪元件，版面尺寸由文字實測寬度算出來而不是寫死，換字型或換系統縮放都不會裁到字；自繪的圖對螢幕閱讀器是一片空白，所以整張圖的內容另外用一句話掛在無障礙名稱與滑鼠提示上。「來自 Claude 的一段話」依作者要求暫時下架（原文一字未改留在原始碼註解裡，要放回去隨時可以）。",
                "新增「簡易模式」（設定 › 外觀）：側邊欄只列一般使用者用得到的頁面，直讀暫存器、編程效能計數器那一類的進階頁先收起來。這個程式一路長到四十幾頁，其中不少是給懂的人看的；只想知道「我的電腦是什麼配備、健不健康」的人不需要面對那些。收起來的頁面沒有被停用——按 Ctrl+K 照樣搜得到、照樣打得開，正在看的那一頁若剛好屬於進階也不會被抽掉。",
                "總覽頁新增「複製規格摘要」：把八行規格複製到剪貼簿，貼到論壇或聊天室問人「我這台跑不動這個，該換什麼」。整機報告匯出是留存用的完整檔案，這個是貼得進聊天室的長度，兩者用途不同。刻意不含電腦名稱、使用者名稱、主機板序號與系統 UUID——那些對回答問題毫無幫助，卻會被一起貼出去。讀不到的欄位寫「—」而不是省略，因為「沒有獨立顯示卡」與「讀不到顯示卡」是兩件事。",
                "健康頁新增「這台機器多老了」：由 Windows 安裝日期、韌體建置日期與磁碟累計通電時數三個線索推估。沒有任何暫存器記著出廠日或購買日，所以這是推估而不是查到的事實——三個線索各有偏誤方向，卡片一律講清楚：安裝日期會被重裝與大版本升級重設，只能當年齡下界；韌體日期是韌體被建出來的時間，從沒刷過韌體時會略高於實際、刷過則會低估；通電時數最實在，但換過碟就只代表那顆碟。三個都讀不到就說推不出來，不給任何數字。",
                "新增「Windows 授權」頁：回答三個實際的問題——是不是正版（授權狀態）、重裝之後會不會掉（韌體裡有沒有內嵌金鑰）、能不能移到新電腦（授權通道：隨機版綁主機板，零售版可轉移）。韌體內嵌金鑰預設遮蔽，按下按鈕才顯示，而且只顯示在畫面上：不寫入任何檔案、不進診斷紀錄、不隨報告匯出。本頁不提供啟用、變更或移除授權的功能——那是 Windows 設定裡的事。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.8.2",
            Date = "2026-09-02",
            Title = "強調色按鈕的文字終於看得清楚；四項自己找出來的缺陷",
            Items =
            [
                "主要動作按鈕的白字終於在每個強調色上都看得清楚。上一版把外觀切換修好之後，八個強調色第一次真的會被畫出來——也才看得到按鈕文字寫死白色這件事：配上琥珀那種亮底只有約 2.5:1 的對比，低於無障礙規範對一般文字要求的 4.5:1。做法是把按鈕自己的底色整組壓暗到白字達標，而不是把文字改成深色：按鈕底是一道跨度很大的漸層，深字在暗端只有 2.7:1，換字色只會把問題從一端搬到另一端。壓暗只動亮度、不動色相，所以琥珀還是琥珀，只是更深；別處當文字色與框線用的強調色完全不受影響。八個強調色的漸層兩端與滑過時的純色底都逐一檢查，不到 4.5:1 就讓測試紅。",
                "修正「中斷落在哪顆核」在長時間量測下的記憶體累積：先前把每一筆中斷事件都留了下來，忙碌的機器跑一分鐘可以累到上百萬筆。改為邊收邊累加成計數，量測期間的記憶體佔用不再隨時間長大；並補一條測試釘住「邊收邊累加」與「留全量再算」必須得到相同結果。",
                "可靠性歷史的開機耗時不再只是靜靜空白：這台機器沒有 Windows 的開機效能紀錄頻道時，現在會明說原因（Windows Server 不隨附它，用戶端的 Windows 10／11 才有），與「開機耗時分解」那張卡說法一致。同一個資料來源不該一張卡說得清楚、另一張不說。",
                "前一版新增的四個量測補上「量測期間暫停動畫」。這件事跑分那幾支早就在做了，理由也寫在說明裡：重繪要花 GPU 與封裝功耗，而那會進到量測結果裡。漏掉最嚴重的是「隱形停頓」——它量的就是封裝的省電狀態駐留，而動畫持續重繪本身就會讓封裝進不了深層省電，等於把要量的東西自己破壞掉；大頁的指標追逐與 NVMe 的閒置量測同樣會被汙染。",
                "移除四個沒有任何人讀取的佈景色資源——換色時每次都在更新它們，卻沒有一處用到，是白做工。",
                "README 與關於頁的功能清單補上前一版新增的十一項能力：先前說明文件裡一項都沒提，使用者從說明看不出程式做得到這些事。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.8.1",
            Date = "2026-09-02",
            Title = "深淺主題與強調色終於真的會換；十一項新的唯讀量測",
            Items =
            [
                "修正一個從外觀功能加進來那天就存在的缺陷：切換深／淺主題與八個強調色其實完全沒有生效。原因是換色的做法是就地改寫共用筆刷的顏色，而 WPF 會把放進資源字典的筆刷自動凍結、改不動——每一次改色都被靜靜擋掉，不拋例外、不留錯誤紀錄。深色加曦藍剛好等於樣式檔裡的字面值，所以看起來一直是正常的；淺色主題與另外七個強調色從來沒有真正出現過。",
                "改法是全站佈景色改以動態資源取用，換色時整支換掉資源項目；程式碼繪製的圖表另走一份不放進字典、因此不會被凍結的筆刷。逐核液柱、插槽圖、風扇葉片、七段數字、各張圖表與風扇曲線編輯器也補上換色後重畫——先前它們要等下一次資料變動才跟上，不動的就一直停在舊配色。",
                "淺色主題下看不見的幾處修好：每一個說明點的問號提示（深灰底配近黑文字）、超頻頁的提示、瀏覽器的網址列與承載區。設定頁的主題下拉與「目前：…」提示現在也會跟著命令面板的切換更新。",
                "新增「NVMe 電源狀態」頁：把碟宣告的電源狀態表（各階的類型、功耗、進入與離開延遲）與實測的「刻意閒置 N 毫秒後第一筆 4K 讀取要多久」擺在一起。延遲直方圖告訴你 p99.9 有幾筆特別慢，這一頁回答其中最常見的一種原因。兩者同一量級才敢歸因於省電狀態，差得遠就明說歸因不成立。",
                "新增「顯示鏈路真相」頁：解析度與刷新率開起來了，不代表畫面沒被犧牲——頻寬不夠時驅動會自己把色度降成 YCbCr 4:2:2 或 4:2:0，設定裡照樣寫著 4K144，只有文字邊緣與細紅字會發糊。本頁列出連接技術、實際像素時鐘、色彩編碼、位元深度與 HDR 狀態，並算出這個模式需要多少影像資料率。",
                "新增「睡眠與喚醒」頁：半夜自己醒來看喚醒計時器與上次的喚醒來源，睡不下去看電源請求（哪個程序按著不放）。刻意不解析 powercfg 的輸出文字——那些字隨系統語言翻譯，比對關鍵字會在別的語言上靜靜失效，而「解析失敗」與「沒事」長得一模一樣。",
                "新增「網卡進階屬性」頁：RSS 接收佇列數與驅動開放的每一項設定。RSS「開著」不等於「有效」——只有一條接收佇列時所有收包處理仍落在同一顆核上。屬性一律原樣呈現並附登錄關鍵字，那是跨語言唯一穩定的識別。",
                "DPC／ISR 延遲頁新增「中斷落在哪顆核」：先前只說得出哪顆核的中斷佔比高，現在說得出是誰的中斷。只統計 ISR 真正執行的核心（DPC 可能被排到別的核，混在一起會失去意義），歸屬到驅動映像而非裝置實例。",
                "記憶體頁新增兩張卡：「大頁與位址轉換成本」以同一份亂序指標鏈在 4 KB 頁與大頁上各跑一次，唯一變數是頁面大小，兩者的差就是走表成本；「L3 未命中與 DRAM 實際流量」用架構效能事件數出真的去了記憶體幾次，並先拿一段已知大小的負載自我驗證，對不上就只給原始計數、不換算成頻寬。",
                "處理器頁新增「隱形停頓」：系統管理中斷（SMI）的次數與封裝／核心的 C-state 駐留。SMI 由韌體在作業系統看不見的模式裡處理，工作管理員永遠 0% 但音訊會爆——硬體只留下次數，沒有留下每次待了多久，所以本卡片只給頻率，絕不乘上一個猜出來的耗時。",
                "健康頁新增「開機耗時分解」：Windows 其實早就把「是哪一支服務、驅動或啟動項比平常慢」寫在事件記錄裡了。排序依比平常多花的時間而不是總時間——一支服務本來就要花兩秒不代表有問題。PCIe 鏈路頁另補上自開機以來的錯誤旗標（可修正／不可修正／致命、同位錯誤），顯示卡超頻頁補上 PCIe 實際流量與佔用率。",
                "量不到的東西一律說量不到，不填一個看起來合理的數字：DRAM 的逐通道分佈（記憶體控制器的計數器只走 MMIO，本程式的唯讀路徑到不了）、PCIe 的 AER（在延伸設定空間，傳統設定空間讀取到不了）、開機效能紀錄（Windows Server 不隨附那個頻道）、大頁權限未授與時的比較。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.8.0",
            Date = "2026-09-02",
            Title = "USB 鏈路真相：掉到 480 Mb/s 時分清是埠還是線；磁碟延遲分佈",
            Items =
            [
                "新增「USB 鏈路真相」頁（工具箱）：直接問每個 USB 集線器，把「這個埠支援什麼協定」、「裝置自己宣告的能力」與「現在真的跑在什麼速度」三件事擺在一起比。支援 10 Gb/s 的外接 SSD 只跑 480 Mb/s、USB 3.x 的隨身碟插在只有 2.0 的埠上，在檔案總管裡都看不出來。",
                "掉到 480 Mb/s 時會分清是哪一種：埠也支援 3.x 卻沒跑起來，剩下的變因就是線材（或延長線）；埠本身只有 2.0，就是插錯埠。支援 10 Gb/s 只跑到 5 Gb/s 另外標為差一級，明說多半是埠或線材只到 5 Gb/s、不是故障。",
                "USB 頁的誠實界線：裝置名稱是裝置自己回報的字串描述元（先問裝置支援的語言再取產品字串），問不到就說沒回報，不比對任何型號資料庫；舊的 USB 2.0 集線器不支援能力查詢，那些埠的能力欄如實留空，不拿現況冒充「相符」；空埠與列舉失敗回的都是一片零、分不出來，合併算作「未接或未列舉」；供電是裝置宣告的上限而非實際耗電（單位隨速度變，SuperSpeed 是 8 mA 而非 2 mA）。全程唯讀查詢，不重設埠、不改電源狀態、不寫任何描述元。",
                "外接集線器底下的裝置在列表中往右縮排一格，看得出誰接在誰上面；每一列並列出拓樸位置、USB 版本、裝置類別、廠商／裝置代碼與供電。",
                "磁碟評測（效能頁）新增「延遲分佈」：隨機 4K 讀取與寫入的每一筆延遲都留下來，畫成 1-2-5 級距的直方圖，並給出中位數、p99、p99.9 與最慢一筆。QD1 是逐次同步 I/O，每一筆本來就量到了——平均成 IOPS 會把偶發的停頓整個抹平。",
                "延遲分佈的百分位取排序後真的量到過的那一筆（最近排名，不內插、不抽樣、不套分佈模型），每一筆都含兩次計時器讀取的成本、沒有扣掉；中間的空區間留著不填，因為快慢兩群之間的那段空白本身就是要看的東西。",
                "新增一支測試守住「有資料才會用到的清單樣板」：先前所有頁面都是在空資料下建構，樣板裡寫錯的繫結或沒登記的轉換器會躲過整套測試，直到使用者掃出第一個裝置才當場閃退。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.7.7",
            Date = "2026-09-02",
            Title = "修好儲存頁：「讀取」按了沒反應、SLC 測試偷用 C:",
            Items =
            [
                "修正儲存頁的「讀取」按鈕在預設狀態下按了完全沒反應：磁碟下拉選單的初始選取會在清單還沒送達前被強制清空，之後不會自己回來，按鈕每次都看到「沒有選定磁碟」就靜靜跳過。1.7.6 新增的 S.M.A.R.T. 硬體識別因此在預設狀態下根本按不動——除非使用者自己去拉一下下拉選單。",
                "同一個缺陷讓「SLC 快取斷崖」測試拿不到畫面上選的磁碟區，一律去寫預設的 C:。現在頁面載入完成就有選取，測的就是看到的那一顆。",
                "S.M.A.R.T. 讀取失敗時的訊息不再多出一句英文的「One or more errors occurred.」——那是工作包裝例外時附加的外層文字，不是硬體回報的內容。",
                "儲存卡片的序號改為以裝置自己回報的值優先，並如實標注來源：讀過 S.M.A.R.T. 且拿到 Identify 序號就顯示「序號（裝置直讀）」，否則維持「序號（WMI）」。NVMe 的 WMI 序號是 Windows 重組過的十六進位，跟裝置標籤上印的常常不是同一個東西；進頁不會為了這件事主動對每顆磁碟發查詢。",
                "螢幕閱讀器現在唸得出導覽項目與兩個磁碟下拉選單的名稱。清單項目的自動化名稱取自資料物件本身、不看畫面上的樣板，先前一律被唸成型別名稱（例如「XinSpect.PageDef」）。",
                "記憶體頻寬（效能頁）的說明不再宣稱「約 30 秒」：實際耗時隨核心數而異，改為指向上方的進度列。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.7.6",
            Date = "2026-09-01",
            Title = "記憶體頻寬飽和曲線與快取邊界偏差，S.M.A.R.T. 補上硬體識別",
            Items =
            [
                "記憶體頻寬（效能頁）新增「飽和曲線」：四種存取型態（讀取／複製／相加／三元運算）逐級加執行緒到邏輯處理器數，畫出執行緒數→頻寬的曲線，並自動標出「再往上加執行緒、頻寬增益已不到 5%」的飽和點——看出這台機器到底需要多少執行緒才餵飽記憶體。",
                "記憶體頻寬的判讀文字加上飽和點結論；沿用「誠實量測」界線：這是本程式達成的頻寬，不是控制器理論上限，呈現時明說。",
                "記憶體延遲曲線（效能頁）新增「快取邊界偏差」：每個推導出的快取層級邊界，旁邊標出與廠商宣告大小的偏差百分比；偏差 <20% 高可信、20–50% 中等、>50% 低可信，用顏色與說明精確表達「這是推論」而非鐵證。",
                "S.M.A.R.T. 原始資料（儲存頁）補上硬體識別：NVMe 走 Identify Controller、SATA 走 IDENTIFY DEVICE，讀出型號、序號、韌體、容量、最大傳輸大小、磁區大小、TRIM 支援、旋轉率等識別資訊；讀不到時如實顯示不支援，不猜。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.7.5",
            Date = "2026-08-31",
            Title = "驅動程式稽核，開機啟動項補上排程工作",
            Items =
            [
                "新增「驅動稽核」頁：列出已安裝驅動的簽章狀態、驅動日期、提供者與 INF 檔名，全程唯讀查詢 WMI，不改也不裝任何東西。",
                "驅動稽核不把微軟隨附驅動的 2006-06-21 誤判成「二十年沒更新」——那是微軟給隨附驅動的固定佔位日期，拿它算年紀會把上百支正常驅動全標紅。",
                "只有「關鍵類別而且日期真的偏舊」（顯示卡、網路、儲存控制器、晶片組、USB 等）才會被標記，而且旁邊明說舊不等於壞；沒有日期就承認不知道，不猜。",
                "開機啟動項現在也列出以「登入時」或「開機時」為觸發的排程工作——這一類最常被忽略，工作管理員的啟動頁和登錄 Run 機碼都看不到它們。",
                "排程工作只支援停用／啟用（走 Windows 自己的 schtasks，可逆），不提供刪除；`\\Microsoft\\…` 底下的系統維護工作預設不列出，需要時可勾選顯示。",
                "啟動項改為背景掃描：讀上百個工作定義檔不再讓畫面卡住。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.7.4",
            Date = "2026-08-31",
            Title = "介面誠實標注 Cloudflare Workers AI",
            Items =
            [
                "「免費共用」那條 AI 額度的六處說明全部改為標注真正的上游 Cloudflare Workers AI，不再寫成「作者提供」——模型不是作者的，你也有權知道資料交給了誰。",
                "移除「作者自付費用」這句不實敘述：免費用量之內作者並沒有付錢；改為說明每日免費用量固定、UTC 零時歸零，額度可能用完。",
                "修掉一條會真的把留言送到作者收件匣的測試（每跑一次測試就多一則垃圾留言，還會吃掉真實使用者的留言配額）。",
                "一鍵裝機頁移除所有圓圈問號說明點；AI 預設提示詞的語氣說明不再帶地域限定詞。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.7.3",
            Date = "2026-08-31",
            Title = "免費共用 AI 額度與關於頁的留言建議",
            Items =
            [
                "新增「免費共用（Cloudflare Workers AI）」這個 AI 選項：走作者自架的中轉，程式裡一個金鑰都沒有，只開放「一鍵評價」（自由對話與診斷代理太耗額度，不走這條）。",
                "關於頁新增「留言建議」：不必註冊 GitHub，寫完按上傳就送到作者手上；只送你打的字與版本號，沒有硬體規格、沒有機器識別碼。",
                "修好負載延遲的「達成頻寬」記帳錯誤——原本每條施壓執行緒都讀整個陣列卻各記一整份，算出來的數字會超過記憶體的理論上限。",
                "修掉一條會隨機失敗的記憶體測試（可用記憶體不足時大小檔被夾到同一上限）。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.7.2",
            Date = "2026-08-31",
            Title = "修好一鍵裝機頁的兩個畫面缺陷",
            Items =
            [
                "標題區改成兩欄：換行後的說明文字不再壓在右側按鈕底下。",
                "安裝按鈕上的數量恢復顯示——按鈕的 Content 是 object，WPF 會忽略它上面的格式字串，改繫結現成的字串屬性。",
                "這一版沒有單獨發佈，內容併入 1.7.3 的發佈說明。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.7.1",
            Date = "2026-08-31",
            Title = "每張卡片都說得清自己在量什麼",
            Items =
            [
                "全站每張卡片加上圓圈問號：這是什麼、它在做什麼、動它安不安全——唯讀就寫唯讀，會寫硬體就把最壞情況講明。",
                "新增瓶頸分析頁：把已經量到的數字湊起來回答「這台電腦卡在哪」。",
                "新增 PCIe 鏈路：直接讀 PCI 設定空間，比對協商到的代數與寬度和裝置本身的能力。",
                "新增記憶體頻寬與負載延遲（STREAM 與 MLC 式的量法）。",
                "DPC 延遲擴充為驅動歸因——說得出是哪一支 .sys 卡住的。",
                "一鍵裝機清單瘦身：每一類只留互相不能取代的幾個。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.6.2",
            Date = "2026-08-30",
            Title = "效能天花板：問 MSR「為什麼跑不到該有的頻率」",
            Items =
            [
                "新增效能天花板：把各種頻率上限的來源（溫度牆、功耗牆、倍頻限制、電流限制）一條條列出來對照實測。",
                "CPUID 讀出來的數字要說對，修掉幾處解讀錯誤。",
                "工具箱不再兼任導覽，職責分開。",
                "這一版與其後的修補當時只發佈了 exe、沒有建 Release，內容併入 1.7.1 的發佈說明。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.6.1",
            Date = "2026-08-30",
            Title = "拔掉內嵌的第三方評測執行檔",
            Items =
            [
                "改成會自我驗證的雙引擎棋類跑分：中國象棋與西洋棋各自用 perft 常數當檢核碼，算錯就不算分。",
                "算錯的跑分不入紀錄簿；被喚回的請求不再白白消失。",
                "程式內從此不再夾帶任何外部執行檔。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.6.0",
            Date = "2026-08-30",
            Title = "硬核修補：多處理器群組、管線寬度、跨執行緒當機",
            Items =
            [
                "超過 64 顆邏輯處理器的機器（多處理器群組）不再只看得到第一組。",
                "管線寬度的判讀改為依微架構查表，不再套一個通用值。",
                "跨執行緒當機改為可見化：出錯時把堆疊記下來而不是靜靜地沉掉。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.5.1",
            Date = "2026-08-30",
            Title = "三軸大修：工具目錄、內建工具、AI 升級",
            Items =
            [
                "工具目錄擴充，並補上幾個直接內建、不必外連的小工具。",
                "AI 評價升級：提示詞、資料整理與回覆解析都重寫過。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.5.0",
            Date = "2026-08-30",
            Title = "平台可信度與逐核時間歸因",
            Items =
            [
                "新增平台可信度：把量測環境本身的可信程度講清楚（虛擬化、計時器來源、被降級的時鐘）。",
                "CPUID 補上遺漏的分葉；讀出 BIOS 與 Intel ME 的微碼版本。",
                "新增逐核心時間歸因與電源政策檢視。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.4.0",
            Date = "2026-08-30",
            Title = "頻率真相，與十幾項零特權的硬核量測",
            Items =
            [
                "新增頻率真相：MSR 直讀的倍頻表與實測 BCLK，說明「標稱 4.0GHz」實際上是怎麼組出來的。",
                "新增核心到核心延遲矩陣（親和性釘選＋原子交換往返）、CPUID 晶片直讀、記憶體延遲曲線、SMBIOS 原始表全解。",
                "新增 WHEA 硬體錯誤紀錄與分類、S.M.A.R.T. 原始屬性直讀、可靠性歷史（近 30 天藍屏與非預期關機）。",
                "新增幀時間監測、DPC/ISR 頻次排行、SLC 快取耗盡曲線、黏滯節流位元、MCA 銀行掃描、計時器地基、韌體與開機信任鏈、Top-down 管線歸因、RDT 逐核心 L3 與頻寬。",
                "安全與穩定性強化：橋接程式 SHA256 驗證與 ACL、狀態檔原子寫入、看門狗回復移出 UI 執行緒、開機自啟改工作排程器、單一執行個體防護。",
                "新增 UI 煙霧測試：逐一建構所有頁面並攔截繫結錯誤，「進頁面就閃退」這類問題自動測試就抓得到。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.3.2",
            Date = "2026-08-29",
            Title = "AI 工具箱、精確度打磨、報告與視覺升級",
            Items =
            [
                "AI 工具箱與報告輸出重做，視覺一併升級。",
                "多處數值精確度打磨，並新增三項檢測。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.3.1",
            Date = "2026-08-28",
            Title = "修復：記憶體分頁誤被記憶體整理工具覆蓋",
            Items = ["記憶體分頁的內容不會再被記憶體整理工具蓋掉。"],
        },
        new ChangeEntry
        {
            Version = "1.3.0",
            Date = "2026-08-28",
            Title = "系統風扇控制與原生外設檢測",
            Items =
            [
                "新增系統風扇控制：主機板／Super I/O 可控風扇手動調速，並可一鍵還原自動（真的寫入，不是模擬）。",
                "新增原生螢幕、滑鼠、鍵盤檢測。",
                "內建瀏覽器 A／B 雙分頁；一鍵裝機補上 LINE。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.2.0",
            Date = "2026-08-27",
            Title = "進入版本控制的起點",
            Items =
            [
                "這是倉庫的第一個提交。此時十幾個分頁（總覽、處理器、記憶體、主機板、顯示卡、超頻、儲存、網路、感測器、效能、健康、AI 評價、一鍵裝機、工具箱、行程、天梯、終端機、瀏覽器）都已經成形。",
                "關於頁加上 GitHub 標誌與專案連結，正式開源。",
                "從這一版之後的每一項改動，都能在 Git 紀錄裡逐條查到。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.1",
            BeforeRepo = true,
            Title = "倉庫建立前的版本",
            Items =
            [
                "在進入 Git 之前，這一版沒有留下逐項紀錄，所以這裡不編一份清單出來。",
                "能確定的是：到 1.2.0 進入版本控制時，主要分頁與超頻、風扇這些真的會寫硬體的模組都已經在了。",
            ],
        },
        new ChangeEntry
        {
            Version = "1.0",
            BeforeRepo = true,
            Title = "第一個正式版",
            Items =
            [
                "曦覽第一次以正式版的身分交到使用者手上：靜態規格與即時感測整合在一個介面裡，數值如實呈現、不粉飾也不模擬。",
                "同樣早於 Git，沒有留下逐項紀錄。",
            ],
        },
        new ChangeEntry
        {
            Version = "Release candidate",
            BeforeRepo = true,
            Title = "1.0 之前的最後一次修改",
            Items =
            [
                "功能凍結，只做收尾：把 Beta 期間發現的問題補完，確認每一頁都進得去、每個數字都讀得到。",
                "通過之後就是 1.0。",
            ],
        },
        new ChangeEntry
        {
            Version = "Beta",
            BeforeRepo = true,
            Title = "最早跑得起來的構建",
            Items =
            [
                "還沒有版本編號的階段。這時在確認的是最根本的一件事——能不能真的把硬體讀出來，而不是拼一個好看的殼。",
                "「只說真話：電壓、溫度、時脈如實呈現」這條底線就是在這個階段定下的，之後每一版都沒有讓步。",
            ],
        },
    ];
}

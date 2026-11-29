using XinSpect;
using static XinSpectCli.Tui;

namespace XinSpectCli;

/// <summary>
/// 指令書：所有 xsc 指令的分類目錄與逐條詳解。
/// help ＝ 分類功能表；help &lt;指令&gt; ＝ 單一指令的用法頁（用法、範例、說明、相關指令）。
/// </summary>
internal static class CommandBook
{
    internal sealed record Cmd(
        string Name,
        string Category,
        string Summary,
        string Usage,
        string[] Examples,
        string Details,
        string[] Related);

    internal static readonly Cmd[] Commands =
    [
        new("tui", "導覽", "進入互動選單，保留同一會話",
            "tui", ["tui", "xsc --tui"],
            "CLI 輸入 tui 或在空提示符按 F2。TUI 用方向鍵選擇、Enter 執行；各頁底部可直接輸入命令，Tab 補全、Shift+Tab 反向選擇；F2／Esc 或命令 cli 返回 CLI。快取、歷史、語言與安全開關共用；exit 結束整個程式。", ["cli", "help"]),
        new("cli", "導覽", "返回命令列，保留同一會話",
            "cli", ["cli"],
            "從 TUI 命令列輸入 cli，或在選單按 F2／Esc 返回 CLI；再輸入 tui 即可回到互動選單。", ["tui"]),
        new("facts", "採集與查詢", "採集一輪全機硬體事實進快取",
            "facts",
            ["facts"],
            $"讀 SMBIOS／WMI／PCI／MSR／LHM 全部通路，把事實放進快取。之後的 fact／domain／page 查詢都走這份快取，不必重掃。\n\n靜態鍵共 {FactKeyCatalog.Count:N0} 把、動態家族 {FactKeyDynamicCatalog.Families.Count} 個；實際讀到多少依機器與權限而定，讀不到的如實標示，不編數值。",
            ["fact", "keys", "domain"]),
        new("refresh", "採集與查詢", "重新採集事實快取",
            "refresh",
            ["refresh"],
            "等同 facts --refresh：現有快取作廢、重跑一輪採集。採集期間有轉圈進度，完成後如實回報筆數。",
            ["facts", "fact <關鍵字>"]),
        new("fact <關鍵字>", "採集與查詢", "在事實快取裡搜鍵名或值",
            "fact <關鍵字>",
            ["fact 0x19C", "fact nvme 溫度"],
            "在快取的鍵名與值裡做不分大小寫的搜尋，列出前 30 筆。鍵名是 catalog 裡的正式名稱（如 msr.ia32_therm_status），值是本機實際讀到的內容。",
            ["facts", "domain", "book"]),
        new("keys [字]", "採集與查詢", $"搜尋 {FactKeyCatalog.Count:N0} 把靜態事實鍵目錄",
            "keys [字]",
            ["keys", "keys nvme"],
            "列出靜態鍵目錄（可不帶字＝全部）。這是「這個程式可能讀到什麼」的總清單；本機實際讀到什麼看 facts。",
            ["facts", "domain", "book 6"]),
        new("domain <前綴>", "採集與查詢", "按鍵前綴過濾事實",
            "domain <前綴>",
            ["domain cpu", "domain nvme"],
            "以鍵的網域前綴（如 cpu.、nvme.）過濾快取事實（不分大小寫，帶不帶尾點都通）。前綴清單見 keys 或百科第 6 部；要對鍵名與值做全文搜尋請用 fact。",
            ["fact", "keys", "book 6"]),
        new("health", "採集與查詢", "健康摘要：六態分布與對帳矛盾",
            "health",
            ["health"],
            "把快取裡全部事實按可得性攤開：讀到了幾筆、這台沒有的幾筆、要提權的幾筆、讀取失敗的幾筆，加上交叉對帳有沒有矛盾。只陳述、不判決——健康評分在 GUI 的健康頁，讀取失敗明細在 --errors。",
            ["facts", "bsod", "storage"]),
        new("battery", "採集與查詢", "電池健康（pw.battery.*）",
            "battery",
            ["battery"],
            "列出電池的設計容量、實際滿充容量、循環次數與損耗率。桌上型沒有電池時會如實標 NotApplicable——不是空表冒充查過。",
            ["health", "storage"]),
        new("storage", "採集與查詢", "儲存總表（st.*）",
            "storage",
            ["storage"],
            "儲存域的事實總表：可靠性計數器、檔案系統卷冊、iSCSI、VSS 等。SMART 原始屬性只有 ata.smart.attr.lookup（ATA 碟才有；NVMe 一律不讀——實證會卡在核心不可中斷等待，理由記在百科第 8 部）。",
            ["health", "fact", "book 8"]),
        new("surface <C:> [塊尺] [--repeat]", "深層探針", "固定卷唯讀塊尺掃描",
            "surface <C:> [512|8192|65536|131072|all] [--repeat]",
            ["surface C: all", "surface D: 8192 --repeat"],
            "對本機固定卷作緩衝唯讀掃描，每塊尺最多 64 MiB；可選同一範圍重讀。Ctrl+C 可取消。讀取失敗最多額外重試 10 次／每輪，仍失敗會計入錯誤。重讀速度差不推算快取容量。",
            ["storage", "health"]),
        new("sensor-crosscheck", "採集與查詢", "CPU 溫度候選差異（LHM／Core Temp）",
            "sensor-crosscheck [--out <檔案>]",
            ["sensor-crosscheck", "sensor-crosscheck --out comparison.json"],
            "只啟用 CPU 感測器，不執行全機採集；Core Temp 須已執行。輸出 JSON，0 代表有可比較候選、2 代表無法比較。來源更新時間與物理核心對應尚未經實機驗證，不構成精度認證。",
            ["health", "surface"]),
        new("net", "採集與查詢", "網路總表（net.* 與 nw.*）",
            "net",
            ["net", "net nw"],
            "net.* ＝ 傾聽埠、TCP offload、WMI 缺口對帳；nw.* ＝ 藍牙、DNS、Wi-Fi、WoL、USB 週邊等摘要。網速測試是 GUI 工具頁的活，終端機不連網。",
            ["security", "health"]),
        new("security", "採集與查詢", "安全姿態事實（sec.*）",
            "security",
            ["security"],
            "sec.* ＝ VBS 狀態、Credential Guard 鏈、登入硬體關聯等安全事實。讀的是 facts 採集當下的快取（先跑 facts）。帶權重的防護分數與威脅事件走 ipc posture／ipc threats（藍色中隊引擎）。",
            ["ipc", "compliance"]),
        new("bsod", "採集與查詢", "藍屏記錄（Minidump 掃描）",
            "bsod",
            ["bsod"],
            "掃 C:\\Windows\\Minidump，解析 DUMP_HEADER64 的 BugCheck 代碼與四個參數，對照內建知識表給名稱。唯讀；沒有傾印就是沒有，不編一筆。",
            ["health", "bsod"]),
        new("posture", "採集與查詢", "安全姿態對帳表（13 把鍵）",
            "posture",
            ["posture"],
            "WMI 直讀 13 把安全鍵逐一對帳：HVCI、VBS、IOMMU、DMA 保護、Credential Guard、CET、Secure Boot、測試簽章、投機執行緩解、驅動數、未簽章數、驅動黑名單、雷電安全層級。來源沒回報就寫「未回報」，不猜。帶權重的分數走 ipc posture。\n\n與 security 的分工：posture 是「現在」的現場 WMI 直讀；security 是「facts 採集那一刻」的快取——兩次採集時刻不同，兩個輸出可合法不一致（例如中途開關了 HVCI）。判現況用 posture，對照採集時點用 security。",
            ["security", "ipc", "compliance"]),
        new("usb", "採集與查詢", "USB 鏈路（埠樹與供電）",
            "usb",
            ["usb"],
            "列舉 USB 控制器下的埠：位置、掛著的裝置、USB 版本、現況與判定。讀 USB 節點資訊需要管理員權限。",
            ["pcie", "usb"]),
        new("pcie", "採集與查詢", "PCIe 鏈路（速度／寬度現值與最大值）",
            "pcie",
            ["pcie"],
            "各裝置的 PCIe 鏈路：目前協商速度／寬度、最大能力，與協商落差的判定。鏈路降速是效能問題的常見藏身处。",
            ["usb", "pci", "domain"]),
        new("drivers", "採集與查詢", "驅動盤點（版本／日期／簽章）",
            "drivers",
            ["drivers"],
            "WMI 盤點裝置驅動：裝置名、類別、版本、有沒有簽章。未簽章的驅動是核心安全的經典入口——數量在 posture 的 drivers.unsigned 也有。",
            ["posture", "drivers"]),
        new("firmware", "採集與查詢", "韌體安全總表（fw／uefi／spi／tpm）",
            "firmware",
            ["firmware"],
            "韌體域的事實總表：BIOS 寫入保護、SMRAM 鎖定、ME 狀態、UEFI 開機鏈、SPI 映像、TPM。帶裁決的風險卡在 GUI 韌體安全頁。",
            ["security", "compliance", "book"]),
        new("os", "採集與查詢", "作業系統分析（os.*）",
            "os",
            ["os"],
            "作業系統域的事實總表：版本、授權、更新與安全態勢（Secure Boot／VBS／HVCI／UAC）。",
            ["security", "license"]),
        new("power", "採集與查詢", "電源與睡眠（pw.*）",
            "power",
            ["power"],
            "電源域的事實總表：睡眠能力、喚醒來源、電源計劃漂移、SRUM 能耗讀回。電池細節走 battery。",
            ["battery", "health"]),
        new("history", "採集與查詢", "歷史回放摘要（近 30 天 13 指標）",
            "history",
            ["history"],
            "讀 GUI 歷史記錄的持久化檔，13 指標（溫度／負載／時脈／功耗／電壓／VRM…）各給 min／avg／max／P95。沒開歷史記錄就如實說沒有。",
            ["health", "page history"]),
        new("sys", "即時監控", "即時一行 KPI 快照",
            "sys",
            ["sys"],
            "印一行即時摘要：CPU 溫度／負載、記憶體、GPU——附進度條與走勢。不採集靜態事實，只看感測器現值。",
            ["top", "dash"]),
        new("fan", "即時監控", "風扇轉速（唯讀）",
            "fan",
            ["fan"],
            "遞迴列出 LHM 暴露的所有轉速通道，包括 0 RPM 與無讀值。保留完整感測器名稱及裝置路徑；逐裝置讀取失敗不抹掉其他成功通道。通道數不等於實體風扇數：分接器可能只回一路，LHM 未暴露的通道仍無法讀取。調速曲線只在 GUI 風扇頁。",
            ["sys", "top"]),
        new("top [秒]", "即時監控", "即時表格持續刷新",
            "top [秒]",
            ["top", "top 5"],
            "持續刷新的即時表格，預設 2 秒一拍；Ctrl+C 停下來，提示符會好好回到你手上。",
            ["sys", "dash"]),
        new("dash", "即時監控", "全螢幕即時儀表板",
            "dash",
            ["dash"],
            "切到獨立螢幕（alternate screen）的全螢幕儀表板：溫度／負載／記憶體走勢＋漲落箭頭。q 離開後回到原本對話流，不留殘影。",
            ["sys", "top"]),
        new("msr <索引>", "深層探針", "讀一支 MSR（唯讀）",
            "msr <索引>",
            ["msr 0x19C"],
            "以十六進位索引讀一支 Model Specific Register，只讀不寫。需要 Ring0 通道就緒（驅動已簽章載入）；未就緒時印紅字錯誤行、如實說明原因，不回偽值、不印 [ -- ]。",
            ["pci", "book 6"]),
        new("pci scan", "深層探針", "全匯流排 PCI 掃描（唯讀）",
            "pci scan",
            ["pci scan"],
            "掃 bus 0–255 全部裝置（唯讀），列出廠牌／裝置／類別。",
            ["pci dump", "book 6"]),
        new("pci dump <n>", "深層探針", "看某裝置的 256B 設定空間",
            "pci dump <n>",
            ["pci dump 0"],
            "十六進位傾印第 n 台裝置的完整 256B PCI 設定空間原貌。",
            ["pci scan"]),
        new("ipc <指令>", "深層探針", "送 BlueSquadronBridge（真 JSON 進出）",
            "ipc <指令>",
            ["ipc status"],
            "對守護進程的具名管道送真 JSON、顯示真回應；Bridge 未連線時如實提示，不假裝成功。",
            ["redfish"]),
        new("redfish <目錄>", "證據與合規", "讀離線 Redfish 目錄（帶外事實）",
            "redfish <目錄>",
            ["redfish D:\\Redfish"],
            "解析離線 Redfish 目錄為 rf.* 帶外事實。值是 BMC 的自我宣告，信任等級一律 Reported——與本機量測分開標示。",
            ["compliance", "book 7"]),
        new("compliance [格式]", "證據與合規", "合規判定輸出",
            "compliance [json|sarif|junit|cef|otel]",
            ["compliance", "compliance sarif", "compliance --format sarif"],
            "把快取事實對照合規基準，依指定格式輸出判定結果。格式可寫在後面（compliance sarif）或用 --format（compliance --format sarif），兩種都通；有快取時直接用快取，不重採。",
            ["merkle", "book 7"]),
        new("merkle", "證據與合規", "穩定事實 Merkle 指紋",
            "merkle",
            ["merkle"],
            "對已確認事實計算 SHA-256 Merkle 樹指紋——同一台機器同一狀態應得同一指紋，可用於稽核對帳。嚴格排除 [ -- ] 與未驗證項。",
            ["compliance", "facts", "book 7"]),
        new("pages", "導覽", "GUI 全頁與 CLI 對照表",
            "pages",
            ["pages"],
            "列出 GUI 65 頁與對應的 CLI 用法——常規版功能在終端的對照入口。",
            ["page", "domain", "book 3"]),
        new("page <key>", "導覽", "看某頁的資料",
            "page <key>",
            ["page cpu"],
            "以該頁的關鍵字過濾事實快取，呈現 GUI 某頁在終端會看到的同一批資料。",
            ["pages", "domain"]),
        new("book [部號|節號|關鍵字]", "導覽", "新版說明書與技術百科（離線）",
            "book [部號|節號|關鍵字]",
            ["book", "book U2", "book U4.5", "book search WinRing0", "book reference"],
            "book 開新版操作說明書，U 開頭為新章號，英文模式載入獨立英文稿。book U2 看權限；book U4.5 看風扇排查。book reference 開原技術百科，舊的 book 6、6.3 與 F-2 等書籤保留。book <關鍵字> 搜標題；book search <文字> 搜全文，多個詞必須同節命中，最多顯示 40 節。TUI 目錄與搜尋可選擇開啟，正文左右切前後節，Esc 返回。",
            ["help", "keys", "book 0"]),
        new("elevate", "系統", "以系統管理員重新啟動 xsc（UAC）",
            "elevate",
            ["elevate"],
            "普通終端機下 Ring0 通路（msr／pci 直讀）拿不到 ring0，只能看 [ -- ]。此指令以 runas 重啟自身：UAC 核准後由提權實例接手（先做一次 WinRing0 服務健檢，唯讀）；UAC 被取消會如實回報，本 REPL 原地續命。命令列等價：xsc --elevate。與 --repair-ring0 的分工：elevate 只取得權限、健檢只讀不動手；死指針服務的刪除是 --repair-ring0 的明示修復動作（需要管理員）。",
            ["msr", "pci scan", "ver"]),
        new("settings", "系統", "讀目前使用者設定",
            "settings",
            ["settings"],
            "顯示目前使用者設定；API 金鑰、密碼、token 等欄位會遮蔽。",
            ["changelog", "ver"]),
        new("ec", "採集與查詢", "EC／嵌入式控制器安全盤點",
            "ec",
            ["ec"],
            "查已採集的 ACPI ECDT、Windows PnP 與溫度/WHEA 線索；不直接讀寫 EC 埠或 EC RAM。",
            ["firmware", "ecc"]),
        new("me", "採集與查詢", "Intel ME 韌體版本與狀態",
            "me",
            ["me"],
            "查 HECI/MKHI 直詢 ME 韌體版本與既有 ME 狀態事實；不以 MEI 驅動版本代替韌體版本，不刷寫。",
            ["firmware", "chipset"]),
        new("chipset", "採集與查詢", "晶片組與平台安全暫存器證據",
            "chipset",
            ["chipset"],
            "查本輪已採集的 BIOS_CNTL、ME_HFS、SMRAMC 等暫存器事實；CPU、記憶體與 PCIe 能力仍須按實際 CPU SKU/主機板判讀。",
            ["me", "firmware", "ec"]),
        new("ecc", "採集與查詢", "ECC／記憶體錯誤更正證據",
            "ecc",
            ["ecc"],
            "分開查模組 ECC 位元、RAS 能力與 WHEA 記錄；零筆事件不宣稱 ECC 已驗證正常。",
            ["ec", "memory", "whea"]),
        new("safety [status|diagnostics on|off|hardware on|off]", "系統", "兩級進階診斷與高風險操作開關",
            "safety [status|diagnostics on|off|hardware on|off]",
            ["safety", "safety diagnostics on", "safety hardware on", "safety hardware off"],
            "兩級預設關閉。先開 diagnostics 才能開 hardware；第一級包含高負載 CPU／DRAM 診斷，第二級標記硬體寫入與威脅測試風險。",
            ["deepbench", "settings"]),
        new("deepbench quick|full [target] [--storage <path>] --confirm", "深層探針", "執行平台靶向 Deep Bench",
            "deepbench quick|full [msdt|hedt|modt|server-workstation|all] [--storage <path>] --confirm",
            ["deepbench --help", "deepbench quick msdt --confirm", "deepbench full server-workstation --storage D:\\bench --confirm"],
            "需先開啟第一級診斷並明確附 --confirm。測項依目標套件選擇；涉及磁碟寫入的套件需指定暫存路徑。Ctrl+C 取消後只保留完成樣本。",
            ["safety", "settings"]),
        new("changelog [n]", "系統", "看最近 n 版更新紀錄",
            "changelog [n]",
            ["changelog", "changelog 1"],
            "預設 3 版；方框顯示每版做了什麼。全書 122 版沿革在 book 11。",
            ["book 11"]),
        new("mascot [a|b|c]", "系統", "品牌吉祥物候選預覽",
            "mascot [a|b|c]",
            ["mascot", "mascot a", "吉祥物"],
            "展示 A／B／C 三款 ASCII 吉祥物候選（帶參數只看指定款；C：旋轉地球完整一圈→Global Village 打字機）——純趣味，不讀硬體、不影響任何功能。",
            ["ver"]),
        new("ver", "系統", "版號與承諾",
            "ver",
            ["ver"],
            "顯示版號、代號與「唯讀・不寫硬體・不連網」承諾。",
            ["changelog"]),
        new("lang <zh-T|zh-S|en>", "系統", "切換繁體中文、簡體中文或英文介面",
            "lang [zh-T|zh-S|en]",
            ["lang", "lang zh-S", "lang zh-T", "lang en"],
            "不帶參數顯示目前語言；指定 zh-T、zh-S 或 en 可即時切換終端介面。空提示符按 F6 或 Alt+K，TUI 瀏覽時按 F6，循環切換繁體中文、簡體中文、English；兩種介面共用語言。JSON 與 SARIF 輸出不受影響。",
            ["help", "settings"]),
        new("help [指令]", "系統", "指令書：分類功能表／單一指令詳解",
            "help [指令]",
            ["help", "help book"],
            "不帶字＝分類功能表；帶指令名＝該指令的用法頁（用法、範例、細節、相關指令）。",
            ["book"]),
        new("clear", "系統", "清屏",
            "clear",
            ["clear"],
            "清掉畫面，提示符回到頂端。",
            ["exit"]),
        new("exit", "系統", "離開",
            "exit",
            ["exit"],
            "結束 xsc。Ctrl+C 兩次亦可。",
            []),
        new("status", "系統", "權限與 WinRing0 服務狀態",
            "status", ["status", "permissions", "whoami", "ring0"],
            "唯讀查詢本程序的帳戶身分、token 是否提升、群組 SID 與啟用／停用／僅拒絕屬性。分辨 SYSTEM、LOCAL SERVICE、NETWORK SERVICE、Administrators、Backup Operators、Power Users、Users、Guests 等；群組可以並存，不排成單一權限等級。另從 SCM 顯示 WinRing0 服務註冊及執行狀態，與硬體讀取成功分開。別名 permissions、whoami、ring0 均顯示同一份完整報告。",
            ["elevate", "fan", "book U2"]),
    ];

    // Human-readable usage pages share the same command entries and executor.
    // Translate before ANSI decoration; captured TUI output and normal CLI output then agree.
    private static readonly IReadOnlyDictionary<string, string> EnglishDetails = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["status"] = "Read the process identity, token elevation and group SIDs with enabled, disabled and deny-only attributes. Distinguish SYSTEM, LOCAL SERVICE, NETWORK SERVICE, Administrators, Backup Operators, Power Users, Users, Guests and other token groups. Groups may overlap. Show WinRing0 registration and running state from SCM separately from successful hardware access. Aliases: permissions, whoami, ring0. No privileges or service configuration are changed.",
        ["tui"] = "Type tui or press F2 at an empty CLI prompt. Use arrows to select and Enter to run. Type commands at the bottom of any menu, help, book or result page. Tab completes; Shift+Tab cycles backwards. F2 or cli returns to CLI; Esc goes back. Both views share cache, history, language and safety settings. exit quits the program.",
        ["cli"] = "Type cli in the TUI command line, or press F2 to return to CLI. Esc at the main menu also returns to CLI. Type tui to reopen the menu in the same session.",
        ["facts"] = "Collect hardware facts through the shared SMBIOS, WMI, PCI, MSR and sensor paths into the session cache. Later fact, domain and page queries reuse this snapshot. The key catalog and dynamic families describe possible facts, not guaranteed readings. Availability depends on hardware, permissions and safety settings; missing readings are reported honestly.",
        ["refresh"] = "Equivalent to facts --refresh: invalidate the existing snapshot and collect again. The progress indicator runs during collection; completion reports the actual fact count.",
        ["fact"] = "Search cached fact keys and values, ignoring case, and display up to 30 matches. Keys are catalog identifiers, such as msr.ia32_therm_status; values come from the collected snapshot.",
        ["keys"] = "List the static key catalog, optionally filtered by a search term. With no argument, list all static keys. This describes what the program may collect; facts shows what this machine actually returned.",
        ["domain"] = "Filter cached facts by a domain prefix such as cpu or nvme, ignoring case. A trailing dot is optional. Use keys or book 6 for the domain list. Use fact for a full-text key and value search.",
        ["health"] = "Summarize fact availability and cross-source inconsistencies in the cached snapshot. The GUI health page provides its separate score; --errors lists read failures. Counts describe evidence availability and do not certify hardware health.",
        ["battery"] = "Show reported battery design capacity, full-charge capacity, cycle count and wear. A desktop without a battery is reported as NotApplicable rather than an empty table presented as a successful reading.",
        ["storage"] = "Show storage-domain facts, including reliability counters, file-system volumes, iSCSI and VSS. ata.smart.attr.lookup applies to ATA disks only. The NVMe ATA-SMART path is intentionally excluded because it can stall in non-cancellable kernel I/O; see book 8.",
        ["surface"] = "Perform a buffered read-only scan of a local fixed volume, with up to 64 MiB per selected block size. Optionally repeat reads over the same range. Ctrl+C cancels. Read failures receive at most 10 additional retries per run, then remain reported as errors. Repeat-read speed differences do not establish cache capacity.",
        ["sensor-crosscheck"] = "Enable CPU sensors only, without full-machine collection. Core Temp must already be running. Output is JSON: exit 0 means comparable candidates were found; exit 2 means no comparison is available. Provider update times and physical-core mapping have not been validated on a hardware matrix, so differences are not accuracy certification.",
        ["net"] = "Show net.* and nw.* facts: listening ports, TCP offload, WMI inventory differences, Bluetooth, DNS, Wi-Fi, Wake-on-LAN, USB and related summaries. The GUI toolbox contains the network speed test; this report does not run that test.",
        ["security"] = "Show sec.* security facts from the collected snapshot, including VBS, Credential Guard and related evidence. For the bridge engine's weighted posture and threat events, use ipc posture and ipc threats.",
        ["bsod"] = @"Scan C:\Windows\Minidump and decode DUMP_HEADER64 BugCheck codes and parameters with the built-in knowledge table. This is read-only. If there are no dumps, the report says so.",
        ["posture"] = "Read 13 security keys through WMI, including HVCI, VBS, IOMMU, DMA protection, Credential Guard, CET, Secure Boot, test signing, speculative-execution mitigations, driver counts, signatures, blocklist and Thunderbolt security. Unreported values remain unreported. This reads current WMI data; security uses the earlier facts snapshot, so their timestamps and values can differ. Use ipc posture for the bridge's weighted score.",
        ["usb"] = "Enumerate USB controller ports and attached devices, including location, USB version, status and interpretation. Reading USB node information requires administrator permissions.",
        ["pcie"] = "Show negotiated and maximum PCIe link speed and width for each device, with evidence of any difference. A negotiated downshift may warrant performance investigation.",
        ["drivers"] = "Inventory device driver names, classes, versions and signature status through WMI. posture also reports the unsigned-driver count.",
        ["firmware"] = "Show firmware-domain facts for BIOS write protection, SMRAM locks, management-engine state, UEFI boot evidence, SPI images and TPM. The GUI firmware-security page contains the separate risk interpretation.",
        ["os"] = "Show os.* facts for operating-system version, licensing, updates and security posture, including Secure Boot, VBS, HVCI and UAC.",
        ["power"] = "Show pw.* power facts for sleep capabilities, wake sources, power-plan drift and reported SRUM energy data. Use battery for battery details.",
        ["history"] = "Read the GUI's persisted history for the past 30 days and summarize 13 metrics with minimum, average, maximum and P95. If history logging was not enabled, the report states that no history is available.",
        ["sys"] = "Print a one-line live summary of CPU temperature and load, memory and GPU data, with progress and trend indicators. This reads sensor values and does not collect a static facts snapshot.",
        ["fan"] = "Recursively list every tachometer channel exposed by LHM, including 0 RPM and unavailable readings. Full sensor names and device paths are preserved. A device update failure does not discard other devices. Channels are not a physical fan count: splitters may expose only one tachometer, and unsupported channels remain unavailable. Fan-curve writes are available only in the GUI.",
        ["top"] = "Refresh the live sensor table, every 2 seconds by default. Supply an interval in seconds to change it. Ctrl+C stops monitoring and returns to the prompt.",
        ["dash"] = "Open a full-screen live dashboard in the alternate screen, showing temperature, load and memory trends. Press q to leave and restore the previous terminal view.",
        ["msr"] = "Read one Model Specific Register by hexadecimal index. A working Ring0 path is required. If the driver or permissions are unavailable, report the reason without substituting a fabricated value. No register is written.",
        ["pci scan"] = "Perform a read-only scan of PCI buses 0 through 255 and list vendor, device and class identifiers.",
        ["pci dump"] = "Display the selected device's 256-byte PCI configuration space as a hexadecimal dump. The device index is taken from pci scan.",
        ["ipc"] = "Send a command through the BlueSquadronBridge named pipe and show the actual JSON response. If the bridge is unavailable, report that connection failure.",
        ["redfish"] = "Parse an offline Redfish directory into rf.* out-of-band facts. These are BMC self-reports with Reported trust, kept distinct from local measurements.",
        ["compliance"] = "Compare cached facts with compliance baselines and export the requested format. Both compliance sarif and compliance --format sarif are accepted. Reuse the session cache when it exists.",
        ["merkle"] = "Calculate a SHA-256 Merkle fingerprint of confirmed stable facts for audit comparison. Missing placeholders and unverified facts are excluded. A fingerprint is evidence of the included data, not hardware accuracy certification.",
        ["pages"] = "List the GUI page registry and the corresponding CLI entry points. In the TUI, select a row and press Enter to query that page's facts; a first query may need collection.",
        ["page"] = "Filter the cached hardware facts using the selected GUI page's query keys, so the terminal can present the corresponding evidence. Use pages to find a page key.",
        ["book"] = "Open the new offline operational guide. U-prefixed chapters have a separate English edition: book U2 covers identity; book U4.5 covers missing fans. book reference opens the retained Chinese technical encyclopedia. Original book 6, book 6.3 and appendix F-2 still work. book <keyword> searches titles; book search <text> searches full sections with all terms required, showing up to 40 matches. In the TUI, select with arrows and Enter, use Left/Right for adjacent sections and Esc for the parent.",
        ["elevate"] = "Restart the CLI with runas and request UAC elevation. After approval, the elevated instance takes over and performs a read-only WinRing0 service check. Cancelling UAC leaves the current REPL available. xsc --elevate is equivalent. This does not repair services: removing a stale service requires the separate explicit administrator action --repair-ring0.",
        ["settings"] = "Show the current user's settings. API keys, passwords, tokens and other secret fields are redacted.",
        ["ec"] = "Query collected ACPI ECDT, Windows PnP, temperature and WHEA evidence. This command does not directly access EC ports or EC RAM.",
        ["me"] = "Query HECI/MKHI firmware-version evidence and existing Intel ME facts. The MEI driver version is not substituted for the firmware version. No firmware is flashed.",
        ["chipset"] = "Query this snapshot's chipset evidence, such as BIOS_CNTL, ME_HFS and SMRAMC. CPU, memory and PCIe capabilities still require interpretation against the actual CPU SKU and motherboard.",
        ["ecc"] = "Keep module ECC width, RAS capabilities and WHEA error records separate. Zero recorded events does not establish that ECC has been validated as working.",
        ["safety"] = "Both risk levels default to off. Enable diagnostics before hardware. Diagnostics includes high-load CPU and DRAM tests; hardware marks additional hardware-write and threat-test risks. Commands retain their own permission and confirmation checks.",
        ["deepbench"] = "Enable the diagnostics level first and explicitly supply --confirm. Tests depend on the selected target package. Packages that write temporary disk data require --storage with a path. After Ctrl+C cancellation, retain only completed samples.",
        ["changelog"] = "Show the latest 3 release entries by default, or specify a count. The full project history is in book 11.",
        ["mascot"] = "Preview the A, B and C ASCII mascot candidates, or choose one by letter. C shows a rotating globe followed by Global Village. This is decorative and does not read hardware or change product capabilities.",
        ["ver"] = "Show the version, codename and the terminal's read-only, no-hardware-writes and offline pledge.",
        ["lang"] = "Use lang without arguments for the current language, or specify zh-T, zh-S or en. F6 or Alt+K at an empty prompt cycles languages; F6 also works while browsing the TUI. Both views share language state. JSON and SARIF output is unchanged.",
        ["help"] = "With no argument, open the command list. Supply a command name to read its usage, examples, details and related commands. In the TUI, selecting a help row opens its usage page without running that hardware command.",
        ["clear"] = "Clear the terminal screen and return the prompt to the top.",
        ["exit"] = "Quit the CLI program. The normal CLI also supports its Ctrl+C exit sequence.",
    };

    private static string Display(string text) => InteractiveMenu.MenuText(text);
    private static string DetailKey(Cmd command) => command.Name.StartsWith("pci ", StringComparison.Ordinal)
        ? string.Join(' ', command.Name.Split(' ').Take(2)) : command.Name.Split(' ')[0];

    private static readonly (string Name, string Hint)[] CategoryOrder =
    [
        ("採集與查詢", "先 facts 進快取，再查"),
        ("即時監控", "感測器現值，不落盤"),
        ("深層探針", "Ring0／匯流排／管道，唯讀"),
        ("證據與合規", "稽核出口"),
        ("導覽", "GUI 對照＋百科全書"),
        ("系統", "設定與生命週期"),
    ];

    /// <summary>分類功能表：依類別分組的指令總表。</summary>
    public static void ShowMenu()
    {
        Console.WriteLine(Bold + CliLocalization.Text($"指令書 ・ 全部 {Commands.Length} 個指令", $"COMMAND BOOK / {Commands.Length} commands") + Reset);
        Console.WriteLine("  " + Dim + CliLocalization.Text("help <指令> 看單一指令詳解 ・ book 讀整本百科", "help <command> opens usage; book opens the offline encyclopedia") + Reset);
        Console.WriteLine();
        foreach (var (cat, hint) in CategoryOrder)
        {
            var rows = Commands.Where(c => c.Category == cat)
                .Select(c => new[] { Bold + Display(c.Name) + Reset, Display(c.Summary) }).ToArray();
            if (rows.Length == 0) continue;
            Console.WriteLine($"{SwissRed}{Bold}■{Reset} {Bold}{Display(cat)}{Reset} {Dim}· {Display(hint)}{Reset}");
            Tui.Table([CliLocalization.Text("指令", "Command"), CliLocalization.Text("說明", "Description")], rows);
            Console.WriteLine();
        }
        Console.WriteLine("  " + Dim + CliLocalization.Text("承諾：唯讀 ・ 不寫硬體 ・ 不連網——任何通路只讀，讀不到如實標 [ -- ]。",
            "Pledge: read-only, no hardware writes, offline. Unavailable readings remain [ -- ].") + Reset);
    }

    /// <summary>單一指令的用法頁。</summary>
    public static void ShowCommand(string name)
    {
        var cmd = Commands.FirstOrDefault(c =>
            c.Name.StartsWith(name + " ", StringComparison.OrdinalIgnoreCase) ||
            c.Name.Split(' ')[0].Equals(name, StringComparison.OrdinalIgnoreCase));
        if (cmd is null)
        {
            Console.WriteLine(Tui.SwissRed + CliLocalization.Text($"沒有指令「{name}」。", $"Unknown command: {name}.") + Reset
                + CliLocalization.Text(" help 看功能表。", " Use help for the command list."));
            return;
        }
        Console.WriteLine($"{BrandRed}{Bold}⏺{Reset} {Bold}{Display(cmd.Name)}{Reset}{Dim} ・ {Display(cmd.Category)}{Reset}");
        Console.WriteLine();
        Console.WriteLine("  " + Dim + CliLocalization.Text("用法", "Usage") + Reset);
        Console.WriteLine($"    {Bold}{Display(cmd.Usage)}{Reset}");
        Console.WriteLine();
        if (cmd.Examples.Length > 0)
        {
            Console.WriteLine("  " + Dim + CliLocalization.Text("範例", "Examples") + Reset);
            foreach (var ex in cmd.Examples)
            {
                string example = CliLocalization.Current == CliLanguage.English ? ex switch
                { "book 六態" => "book 0.8", "fact nvme 溫度" => "fact nvme temperature", "吉祥物" => "mascot", _ => Display(ex) } : Display(ex);
                Console.WriteLine($"    {BrandRed}>{Reset} {example}");
            }
            Console.WriteLine();
        }
        Console.WriteLine("  " + Dim + CliLocalization.Text("說明", "Details") + Reset);
        string details = CliLocalization.Current == CliLanguage.English && EnglishDetails.TryGetValue(DetailKey(cmd), out string? english) ? english : Display(cmd.Details);
        foreach (var para in details.Split('\n'))
            Console.WriteLine("    " + para);
        Console.WriteLine();
        if (cmd.Related.Length > 0)
            Console.WriteLine("  " + Dim + CliLocalization.Text("相關", "Related") + Reset + "  " + string.Join(" · ", cmd.Related.Select(r => Bold + Display(r) + Reset)));
        Console.WriteLine("  " + Dim + CliLocalization.Text("百科對照", "Reference") + Reset + "  "
            + CliLocalization.Text("book 指令書第 9 部（命令列與查詢語言）", "book 9 (command line and query language; original Chinese reference)"));
        Console.WriteLine();
    }

    /// <summary>help 的分派：無參數＝功能表；有字＝指令詳解。</summary>
    public static void Run(string? arg)
    {
        if (string.IsNullOrWhiteSpace(arg)) ShowMenu();
        else ShowCommand(arg.Trim());
    }

    internal static MenuResultInfo? ResultInfo(string command)
    {
        string[] parts = command.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;
        string head = parts[0].ToLowerInvariant(), rest = parts.Length > 1 ? parts[1].Trim() : "";
        if (head is "help" or "?")
        {
            return rest.Length == 0
                ? new MenuResultInfo(InteractiveMenu.Text("指令書", "COMMAND BOOK"), Commands.Select(c => new MenuCommand(
                    c.Name, c.Category, c.Summary, c.Usage, c.Examples, Replay: "help " + c.Name.Split(' ')[0])).ToArray())
                : new MenuResultInfo(InteractiveMenu.Text("命令用法", "COMMAND HELP"), ParentCommand: "help",
                    RenderText: () => MenuOutputBuffer.CapturePresentation(() => ShowCommand(rest)));
        }
        if (head is "book" or "百科") return Book.ResultInfo(rest) with
            { RenderText = () => MenuOutputBuffer.CapturePresentation(() => Book.Run(rest)) };
        if (head == "pages") return new MenuResultInfo(InteractiveMenu.Text("頁面目錄", "PAGE DIRECTORY"),
            PageRegistry.Pages.Concat(PageRegistry.Utilities).Select(p => new MenuCommand(
                "page " + p.Key, "", p.Title, Replay: "page " + p.Key)).ToArray());
        return null;
    }

    internal static IReadOnlyList<string> Complete(string input, IReadOnlyList<string>? commandHeads = null)
    {
        var heads = commandHeads ?? Commands.Select(c => c.Name.Split(' ')[0]).ToArray();
        int separator = input.IndexOf(' ');
        IEnumerable<string> candidates;
        if (separator < 0) candidates = heads;
        else
        {
            string head = input[..separator].ToLowerInvariant();
            string argument = input[(separator + 1)..];
            candidates = head switch
            {
                "help" or "?" => heads.Select(name => head + " " + name),
                "book" or "百科" => Book.CompletionArguments(argument).Select(number => head + " " + number),
                "lang" or "language" => new[] { "zh-T", "zh-S", "en" }.Select(value => head + " " + value),
                "page" => PageRegistry.Pages.Concat(PageRegistry.Utilities).Select(p => "page " + p.Key),
                "safety" => new[] { "status", "diagnostics on", "diagnostics off", "hardware on", "hardware off" }.Select(value => "safety " + value),
                _ => [],
            };
        }
        return candidates.Where(value => value.StartsWith(input, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
}

internal sealed class CommandCompletionSession
{
    private string? _last;
    private IReadOnlyList<string> _matches = [];
    private int _index = -1;
    internal void Reset() { _last = null; _matches = []; _index = -1; }
    internal (string Text, string Hint) Next(string input, bool reverse, Func<string, IReadOnlyList<string>> complete)
    {
        if (_last is null || !string.Equals(input, _last, StringComparison.Ordinal))
        {
            _matches = complete(input); _index = reverse ? 0 : -1;
        }
        if (_matches.Count == 0) return (input, InteractiveMenu.Text("沒有符合的補全；可繼續輸入。", "No matching completion; continue typing."));
        _index = (_index + (reverse ? -1 : 1) + _matches.Count) % _matches.Count;
        _last = _matches[_index];
        int start = _index; // Keep the active candidate visible first, including in narrow terminals.
        string hint = $"Tab {_index + 1}/{_matches.Count}  " + string.Join("  |  ", _matches.Skip(start).Take(4)
            .Select((value, i) => start + i == _index ? "[" + value + "]" : value));
        return (_last, hint);
    }
}

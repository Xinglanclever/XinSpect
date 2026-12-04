# XinSpect 量測方法學（公開版）

- **狀態**：已實作的契約成文。本文件描述的是程式**實際遵守**的規則——有機器檢查對帳（`Tests/` 與 `Tests/PublicSpecTests.cs`），文件與程式漂移會紅燈。

## 1. 誠實契約（最高約束）

1. **六態**（2.36 起由五態擴充）：每筆事實帶 `availability`——`Present`（讀到且確認）／
   `Unknown`（**有值但未確認**：快取殘留、來源可疑、多來源尚未仲裁）／
   `NotApplicable`（本機無此硬體，環境事實）／`NotSupported`（平台或本版不提供這條路徑）／
   `InsufficientPrivilege`（權限不足，提權後可得）／`ReadError`（試過但失敗且原因未確認）。
   **讀不到就說讀不到，不以 0、0xFF、典型值或舊值填補；有值但不敢背書的一律標 `Unknown`，不冒充 `Present`。**

   **格上的強弱序**（由強到弱）：`Present` ＞ `Unknown` ＞ `NotApplicable` ＞ `NotSupported` ＞
   `InsufficientPrivilege` ＞ `ReadError`。**衍生事實的可用性取來源中最弱者**（合取傳播）——
   三個來源都 `Present` 才是 `Present`，只要有一個讀不到，結論就不能宣稱可用。
   實作：`Services/FactStateLattice.cs`（`Combine`／`IsTrustworthy`），測試：`Tests/FactStateLatticeTests.cs`。
   這條規則存在的理由很單純：**把「讀不到」當 0 帶進算式，是所有誠實工具最常見的塌陷方式，
   而它不會產生任何錯誤訊息。**
2. **非自造驗證來源**：每筆事實標明來源（暫存器位址＋規格出處、WMI 類別、API 名稱）。
   沒有出處的值不出。
3. **SpecRef**：暫存器解碼器的方法必須附規格引用（文件、章節、暫存器、位元位置）；
   由反射機器檢查（`SpecRefRegistry`）——新解碼方法而未附引用會直接紅燈。
4. **可信度是標示不是保證**：`Unknown`／`Reported`（系統自己記的）／`Derived`（由其他事實推導）／
   `Measured`（本工具量到）／`Speculative`（推測，非量測；只出現在 `infer.*`，值帶「【推測】」，
   不進合規判定與 Merkle）。
5. **不解碼垃圾**：格式異常、長度不足、佈局歧義一律如實拒解（回 null／三態），不猜。

## 2. 量測路徑分層

| 層 | 通路 | 可信度標示慣例 |
|---|---|---|
| 特權層 | WinRing0（MSR/PCI/實體記憶體）／XsRegProbe（白名單備援驅動） | Measured |
| 感測層 | SMBus（SPD/TSOD）、SuperIO、CMOS | Measured |
| 系統層 | WMI／登錄檔／EventLog／LSA／wlanapi／psapi | Reported |
| 韌體仲介 | Windows TBS（TPM）、UEFI 變數 API | Reported（Windows 代轉） |
| 推導 | 交叉對帳規則引擎（26 條，外部化於 `Rules/builtin.json`） | Derived |

## 3. 交叉對帳

- 同一事實的多個獨立來源互相印證（例：微碼修訂版——CPU 自己說的 MSR 0x8B vs Windows 記的登錄檔）。
- 規則結論三種：**一致**（綠）／**矛盾**（紅，具名列輸入）／**無法驗證**（灰，任一輸入缺席）。
- **雙向矛盾拆方向性規則**：當兩側都可能缺席，單條規則無法兩向涵蓋——拆兩條，各宣告保證 Present 的一側。
- 判決不下「你安全／不安全」的結論，只指出事實之間的關係。

## 4. 突變測試

純解碼器抽 `XinSpect.Decoders` 類別庫後以 dotnet-stryker 對帳（門檻 low=70）；
資料型知識表（SuperIoKnowledge／PciKnowledge）刻意排除——逐條字串斷言＝快照重複。

## 5. 效能預算

冷啟動目標 ≤3 秒；舊紀錄的 2.7 秒是當時環境的歷史結果，不代表目前版本或其他硬體。現況須依限定版本、硬體與採集範圍重新量測。其餘門檻見 `Models/PerfBudget.cs`；自我遙測預設關閉、匿名只記數字與時間。


## 記憶體快照的量與來源（R380）

`memory.current` 保留時序各欄實際來源，`memory.rate` 保留速率實際來源；兩者可來自不同通路。
安全且已支援的控制器目前值、Windows WMI 設定值、CPU-Z 目前值依既有優先序補值，
SPD JEDEC 是模組能力基準，不能填補成已確認的控制器目前值。
Windows `ConfiguredClockSpeed` 的速率標為設定值及 `Reported`，不是即時量測。
僅有 SPD JEDEC 時，兩把相容鍵仍保留基準／標稱文字，但 `availability=Unknown`、
`NumericValue=null`，名稱與理由明列尚未取得目前值；不供 Present 條件採信。
目前時序的 CL/tRCD/tRP/tRAS 任一缺值，摘要亦為 Unknown。
來源六態逐量傳播；新中繼資料未填寫的舊物件預設 Unknown，不自動升為 Present。
此修正只改快照投影；不新增硬體讀取或控制器能力，不宣稱來源更新時間已知。

## 預設探針及未量測狀態（R388）

FinalInventory 的 WOL／AppX／排程任務／RTC、NetworkSecurityInventory 的卸載／藍牙與印表機韌體／音訊漂移，
以及 MeasurementMethodology 十鍵，沒有接入採集器時使用 NotSupported，保留鍵但不帶數值；這不是新增硬體讀取。
已提供採集器卻缺樣本為 Unknown；已證實單 NUMA 節點才把跨節點頻寬標成 NotApplicable。
不從 CPU 核心數製造量測核心對數；不把例外、NaN、Infinity 或缺採樣期間的 0 當成功量測。
Invariant TSC 先查最大擴充葉，再讀 CPUID 80000007H EDX bit 8；缺葉是未知。NtpServer 是設定而非最後同步來源。
防火牆 Enabled 按 CIM UInt16 列舉 1/2 解碼；未識別型別／值及部分失敗不算停用或零規則。
全服務庫語法掃描只提供待核線索及增量守門，不代替可達性、來源真實性與實機驗收。

## CLI 記憶體設定速率發布（R386）

CLI 與桌面 usermode 證據採集共用既有 `Win32_PhysicalMemory` 混插摘要查詢的一次列舉，
新增讀取 `ConfiguredClockSpeed`、`SMBIOSMemoryType` 與 `Capacity` 欄位；沒有新增查詢、
SPD／控制器讀取或 CPU-Z 啟動。舊混插摘要仍按 `Speed` 的標稱值算跨度，不用它填設定速率。
只有完整列舉且每條模組設定速率同為正值時，`memory.rate` 才以 WMI 設定值、Reported／Present 發布。
缺值、混速及空集合為 Unknown；列舉中途失敗不採信已保留部分列，權限／讀取錯誤如實保留。
新批開始即清掉上一批成功值；逾時、取消或被新批取代後不得晚到覆寫。
此路徑共用 R380 純投影，不提供 CL／tRCD／tRP／tRAS，故不產生 `memory.current`。
CLI evidence JSON、Agent Bridge snapshot 及 evidence pack 可消費這把設定速率鍵；
這不等於控制器目前時序、即時量測、完整桌面快照或獨立硬體驗證。
來源更新時間仍未知，`MeasuredAtUtc` 是本程式投影時刻。

## 摘要入口、來源缺口與範圍（R389）

工程治理第二批前十三鍵、使用體驗第二批十鍵，以及生命週期、深測、平台與儲存的部分摘要入口，
在沒有實際提供者時回報 NotSupported，保留名稱與目錄不代表完成採集、UI 功能、治理檢查或硬體支援。
工程治理與使用體驗的已提供探針回傳 null 為 Unknown；儲存與平台深化多數入口則把 null 當讀取失敗，
韌體表缺失等另有明確 Unknown 分支。不能用一條「所有 null 都未知」取代各入口契約。

快照 Unknown 必須同時保留非空的人讀文字、具體 UnavailableReason 與 null NumericValue。文字可以是來源仍未確認的明示狀態，
例如「尚未確認（未取得可用樣本）」；這是呈現狀態，不代表取得了一筆觀測。不得把 Unknown 改成空值來繞過快照驗證，
也不得把原因欄的具體缺口換成通用狀態文字。其他不可用狀態可以留空文字或提供範圍說明，仍須保留原因。
權限遭拒與讀取錯誤分別保留；只有來源明確回報、數值有效且範圍完整的零值才是已知零。
UIA、DPI 與取樣間隔沒有有效樣本時，不能把零樣本解讀為通過。

eg.selftel 的內建來源只描述目前行程的遙測開關與本機數字／時間儲存範圍，
沒有驗證圖表、樣本數或掃描結果。生命週期的 SnapshotDate 相容標籤不是來源知識包的更新時間。
更新安裝日期不是安裝時長，QFE 列舉不是完整更新史，也沒有更新大小或最後任務結果碼。
實際模組 Authenticode 驗證只涵蓋本行程已載入模組；驗證失敗不等於未簽章或惡意。
隱藏任務摘要從目前權限可見的任務定義 XML 取樣，不宣稱系統全量；隱藏不等於惡意。

ms.benchdrift 只能描述至少兩次可比測試的差異；比較前須確認測試、單位、設定與環境，
漂移不能證明環境造成差異，也不能排除硬體退化。沒有注入深測提供者時，
不會自動執行網路、GPU、風扇或 USB 寫入型量測。
ms.boot.all 的正式來源是 Diagnostics-Performance Event 100 的 MainPathBootTime
及 BootPostBootTime，並以 BootTime 核對總和；只有兩個不重疊的 Windows 階段，
不涵蓋韌體或完整子階段。boot.duration_ms 讀同事件的具名 BootTime，是 Reported 歷史記錄，
不保證就是目前開機；boot.last_time 另來自 WMI，既有內部例外折為 null 的分類精度缺口仍保留。
本程式採集時刻不能代替來源更新時間；來源未提供者保持未知。

ws.power.events 限定 System 記錄中的 Microsoft-Windows-Kernel-Power 41、
User32 1074 及 EventLog 6008，截止時間為本次採集時刻，逆序最多保留500筆。
額外讀取第501筆符合事件以判斷截斷；截斷時仍回報範圍內的 Reported 計數並明示缺口，
不是完整歷史或獨立事故數。1074 表示已發起關機／重啟，不能一律解作異常掉電。
已清除／覆寫事件不在範圍，列舉也不是原子快照。250毫秒分次讀取與2秒總預算為協作式檢查，
BootTiming 的事件等待同樣不是原生 EventLog 建構、讀取、取屬性與釋放的硬取消保證。

平台摘要不以登錄的處理器 ~MHz 充作 Uncore，不以 CPU／核心數製造逐核樣本，
也不以 FSP／BIOS／MCHBAR 資訊證明 Windows MRC 快取檔存在或不存在。
行程親和性取樣僅涵蓋 GetProcessAffinityMask 的單一 processor group，
不是實體核心、CPU Sets 或逐執行緒限制；多 NUMA 節點仍缺逐行程 page-node 採集器。
QPC 的內建100,000次有界迴圈是含計時與迴圈成本的呼叫吞吐，
Frequency 換算的標稱 tick 期間不是實測解析度、純 API 延遲或已校準開銷百分比。
分區起點對4096取餘數不代表實體扇區或 erase block 對齊；遊戲登錄設定不代表功能正在生效。
VRR 解碼未接線，Game DVR 正式路徑沒有列舉擷取檔。

st.fw.known 仍有 PlatformDeepDive、StorageDeep 兩個同名生產者，來源範圍仲裁未完成；
兩條預設都缺比對提供者。DWPD 已按量拆鍵：PlatformDeepDive 的提供者預估保留 st.dwpd，
StorageDeep 的每日寫入 GiB/日使用 st.daily_write_gib，不再以同鍵混合不同單位。
PlatformDeepDive 接縫接收提供者預估值，沒有容量及期間分母可獨立重算；
StorageDeep 以同碟累計 GiB 除以通電小時計算 GiB/日，缺容量不能稱為 drive-writes/day。
RatedTbwGiB 是額定寫入耐久量，不是磁碟容量；通電日不等於日曆日，歷史平均也不是壽命預測。
僅在來源明確確認零儲存池時才把 Storage Spaces 標為 NotApplicable，不能由缺提供者推定無池。
同一 coverage 字典也重複列出 se.grade、st.ss.summary、st.xcheck.summary；其中 QueryInsight 與 DeepBench 的 se.grade 語意不同，NetworkSystemInventory 與 StorageDeep 的 st.ss.summary、OperationsInventory 與 StorageDeep 的 st.xcheck.summary 亦各自有生產路徑。字典後出現的同名鍵會影響有效值；文案鏡像列明來源差異但沒有解決生產端仲裁。

SPD 一致性審計逐量保留 memory.current 與 memory.rate 的來源、信任、六態及缺值理由，
Loaded 旗標與舊四參數物件不證明目前值可信。僅 Present 且非設定／JEDEC參考的速率，
才可與 DIMM JEDEC 上限比較；完整目前時序仍是 Consistent 結論的前提。
WMI 設定值或 JEDEC 參考不能製造「目前超出 JEDEC」的 Suspicious 結論。
這些目前值仍是全域背景，不是逐 DIMM 證據，也沒有新增控制器讀取。
mem.mixmatch.summary 正式入口保留共用 Win32_PhysicalMemory 批次的完整性與六態；
部分列僅保留未確認文字，數值為 null，不作完整混插判定。
既有 Speed 的標稱跨度不是 SPD／SMBIOS 雙來源差分，也不能填補設定或目前速率。

本段只描述已核對來源的行為與限制；測試、入口實跑、硬體矩陣及完成率須另附當次證據。

## 治理摘要的來源缺口（R391）

mem.ras.summary、pv.uwp.summary、gd.vrr.summary 保留原鍵與提供者介面，
預設未接完整採集器時為 NotSupported／Unknown trust／null NumericValue，不再用常數四個零冒充採集。
SMBIOS Type16／17 既有解碼沒有完整的 patrol scrub／欄位配對定義；AppX 簽章摘要不提供 manifest 權限分類，
顯示卡列舉、EDID 或遊戲登錄設定也不能代填同一顯示路徑的 VRR 能力與目前啟用狀態。
這些實際採集器、欄位範圍、來源時間及平台驗收仍未完成；本輪沒有新增硬體讀取。

已提供探針回傳 null 維持 ReadError；明確拒絕存取為 InsufficientPrivilege，其他例外及任一負計數為 ReadError。
有提供者且四欄均有效的零值保持 Present／Reported；各欄不假設是互斥分區，不以總和自造無效限制。
成功的來源文字明示提供者摘要與未驗證的採集通路／路徑綁定及來源更新時間；MeasuredAtUtc 仍只是投影時刻。
公開 API、十把治理鍵、既有 SMBIOS／顯示採集能力均保留。注入發布及快照回歸不等於原生或完整 CLI 驗收。

## 驅動記錄盤點與失敗保留（R390）

ws.driver.summary 的正式來源只讀 Win32_PnPSignedDriver.IsSigned；數值是目前權限可見的 WMI 記錄數，
不是唯一驅動套件數，也不是安全判決。問題裝置沒有採集，明示未採集，不能顯示為零。
來源更新時間未知，MeasuredAtUtc 是本程式投影時刻；沒有新增鍵、驅動載入或硬體操作。

只有完整列舉且每列 IsSigned 為 bool、清理成功、總數與簽章分類一致，才發布 Present／Reported 的數值，
完整空集合可以是真零。負計數或分類總和不符為 ReadError。明確讀取拒絕存取為 InsufficientPrivilege，
其他讀取、無效欄位、來源逾時及清理失敗為 ReadError；原因不含原例外訊息。
失敗前已確認的前綴只留在文字，明示不是全機統計，NumericValue=null；首列前失敗不以零填補。

列舉器分別保留採集主錯誤與清理錯誤，嘗試釋放每個已取得的 WMI 資源。
同列讀取與釋放同時失敗時，原讀取分類保留；只有清理失敗時維持 ReadError，
不從清理的拒絕存取推定讀取來源拒絕。來源自行逾時與本地五秒預算超時使用不同理由。

五秒單調鐘及 65,536 列上限都是協作式檢查，正常 Dispose 完成後也再次檢查時間。
同步 Get、MoveNext、欄位存取及 Dispose 仍可能阻塞超過預算；沒有原生硬取消、放棄 worker 或重試。
EvidenceLab 的批次 bool 仍只描述記憶體批次完整性，不代表每把治理事實成功。
注入列舉、反射構造的 WMI 權限例外及 AllFacts 回歸只支持所測邏輯，不能充作真 WMI 生命週期或硬體矩陣驗收。

## MCFG 邏輯映射衝突（R392）

MCFG 以 segment、含首尾的 bus 範圍與 bus-0 基底描述 ECAM 映射。單表及整批表先驗證既有封套、
checksum、條目完整性、反向範圍及地址溢位，再拒絕同 segment／相交 bus 範圍卻給出不同非零基底的歧義。
ConflictingEcamAllocation 是 XinSpect 的保守授權政策；不是宣稱規格或 Linux 強制整批拒絕。
相同基底的重複／重疊條目、不同 segment 及相離 bus 範圍保留；Base=0 只保留描述，不授權 MMIO。

AER、PCI capability 及 PCIe config-access 三條既有消費路徑都在選取映射或呼叫 MMIO 前驗完整批 MCFG；
失敗為 ReadError。config-access 的獨立 legacy DWORD 保留，不因 ECAM 拒絕而抹除。
ACPI count/list 對無效 MCFG 回報 ReadError／null numeric，不把拒解變成 Present zero；有效零條目與沒有表仍分開。
有效多表全部列入描述計數，沒有把重複描述去重成另一種韌體事實。

此輪沒有擴大 bus／segment 掃描範圍、增加硬體讀取或取得實機證據；原生來源、資源所有權、平台保留區、
實體地址別名、來源原子性及完整硬取消仍未驗證。此處邏輯衝突檢查不等於完整 MMIO 安全保證。

## MCFG 實體別名與授權預算（R393）

在 R392 邏輯衝突檢查之上，非零基底的授權視窗為含首尾的
`[Base + (StartBus << 20), Base + (((EndBus + 1) << 20) - 1)]`。
只在相同 segment／base 內合併相交 bus 範圍作內部驗證；原始描述、順序及計數不變。
不同邏輯映射的實體視窗相交便以 AliasedEcamAllocation 拒絕整批，即使 segment 不同或 bus 範圍相離；
實體相鄰而不相交仍可接受，Base=0 仍不授權。這是 XinSpect 保守政策，不是 PCI／Linux 強制整批拒絕規則。

本地授權上限為 4,096 份 supplied tables，以及單表／整批各 4,096 份原始 allocation 描述，
重複描述也計入。超額分別回報 McfgTableLimitExceeded／McfgAllocationLimitExceeded，不靜默截斷。
單表數量在 checksum／配置描述集合前檢查；整批取得第 4,097 個元素後拒絕，不解析該元素。
這些不是規格最大值或完整平台相容性證據；大型合法韌體可能被保守拒絕。

三個既有 ECAM 消費端仍先驗後讀；ACPI count/list 拒解為 ReadError／null numeric，
config-access 的獨立 legacy DWORD 保留。沒有新增硬體讀取、後端或擴大掃描範圍。
此預算只限制每次 decoder 授權工作，不涵蓋 source ReadAll／MoveNext／Current／Dispose、
一般 ACPI header/checksum 前置流程、來源配置／阻塞／原子性或整條採集管線；沒有原生硬取消保證。
實體別名拒絕也不證明資源保留／所有權、host-bridge 語意、alignment、MAXPHYADDR、_CBA、
副作用、端點存在、完整多 segment 掃描或 MMIO 後端安全，實機／平台矩陣仍未驗證。

## 產品與平台摘要的提供者契約（R394）

ProductAndPlatformFactsService 的七把既有鍵在未接入提供者時保留為 NotSupported，不以預設計數、方向宣告或 PerfBudget 指標定義數冒充採集結果。
本批明訂這七個入口的已提供委派回傳 null 為 Unknown，代表未取得可確認樣本；這是產品平台 API 的新語意，
不是將其他服務的 null 契約一併改成 Unknown。明確工作集 OptedIn=false 仍為 NotApplicable，且不發布提供者的計數。
提供者須在敏感原生採集前執行同意閘門；摘要投影呼叫委派不等於驗證了同意流程，行程樹 tuple 亦沒有同意欄位。

SnapshotTaken=false、零份基線、零個延遲樣本或零個已量測頁面不能證明守門或採集通過。
有效範圍的已回報零值仍保留，例如有樣本的零延遲、有頁面的零超預算，以及明確提供的 UI 零案例。
負計數、非有限或負延遲不作成功數值；明確拒絕存取與其他執行錯誤分別保留 InsufficientPrivilege／ReadError。
Unknown 具有非空狀態文字、具體原因及 null NumericValue，快照不以空值繞過驗證。

多語系截圖的 NumericValue 計算基線份數，單位為「份」，文字另列語言種類數；tuple 本身不提供雜湊方法或完整語言矩陣。
延遲顯示最多六位有效數字，必要時採科學記號，原 NumericValue 不因顯示格式改寫；顯示位數不代表量測準確度。
延遲量測起訖仍未由 tuple 提供，事實時間是投影時間。產品包裝 tuple 是提供者的方向宣告，未定案是有效宣告，
不證明本機已安裝、產物已封裝或便攜零寫入。這些修正不新增原生採集器、基準測試、UI 驗收或平台支援。

## 行程 I/O 聚合的範圍與失敗語義（R396）

RecoveryInventoryFactsService.ProcessIoFact 的預設讀取器只查詢 Win32_Process.ReadTransferCount 與 WriteTransferCount，聚合當次可列舉且可讀取程序的讀寫 I/O bytes；不查詢程序名稱、ID、路徑或命令列，不包含已退出程序。這不是磁碟專屬 I/O、全機 since-boot 總量、bytes/s、利用率或根因判定；既有顯示名稱雖含「排行」，目前不產生程序排行。來源更新時間、採集起訖與採樣期間未知，列舉不保證原子快照；單一來源的 Reported 值不是獨立交叉驗證。

讀取路徑有兩層協作式界線：最多處理 65,536 列，並以同一個單調鐘使用 5 秒總預算；預算檢查涵蓋 provider acquisition、MoveNext、Current、欄位讀取、轉換、加總與清理。達到列數上限時會再呼叫一次 MoveNext 以確認超額，但不讀取超出的 Current。EnumerationOptions.Timeout 也設為 5 秒，但同步 WMI Get、列舉、欄位存取與 Dispose 仍可能阻塞；這些檢查不能提供原生硬取消，也不宣稱已放棄卡住的 worker。

提供者回傳 null、任一負摘要計數、非法／缺失／浮點／布林／越界計數、checked 加總溢位、列數超限或協作式預算超限，均為 ReadError，不發布成功數值或部分前綴。Samples=0 為 Unknown，保留非空狀態文字、具體原因及空 NumericValue；已確認非空批次的總 bytes 為零時才可呈現 Reported／Present 零值。明確主讀取拒絕（UnauthorizedAccessException、SecurityException、Win32 error 5、E_ACCESSDENIED HRESULT、ManagementException.AccessDenied）為 InsufficientPrivilege；其他取得、列舉、讀取、轉換或清理錯誤為 ReadError。僅清理失敗一律為 ReadError，且不得重分類先前主讀取錯誤；主錯誤與清理錯誤各自保留其角色。

原生計數只接受非負 long／int、uint 及不超過 long.MaxValue 的 ulong；顯示文字保留 Int64 整數表示，Int64→double 的 NumericValue 投影在 binary64 無法精確表示的大值範圍可能捨入，不應宣稱所有大整數仍數值精確。注入列舉與純函式回歸只支持所測邏輯；不等於真 WMI 權限、資源生命週期、硬取消或硬體矩陣驗收。

## Advanced 補充的程序 I/O 摘要（SC-004）

`AdvancedSupplementFactsService.DiskIoFact` 是另一個事實入口，與上方 Recovery 行程 I/O 摘要各自保留來源、名稱與輸出契約。預設查詢 `Win32_Process.Name`、`ReadTransferCount`、`WriteTransferCount`；只描述本次可見且成功列舉的目前程序執行個體，各自自該執行個體建立以來累計的讀／寫 bytes，包含檔案、網路及裝置 I/O。程序名稱不是唯一身份；同名列不合併，也不做跨來源關聯。程序退出或不可見可能使該程序未被列舉；已列舉列若讀取或驗證失敗，整批拒絕發布。列舉不保證原子快照。

此摘要不是全機開機以來總量、實體磁碟專屬流量、bytes/s、即時佔用率或單一根因判定。NumericValue 與單位「筆」表示完整列舉的程序樣本數；讀寫總 bytes 與依讀寫合計排序的最多五筆名稱／數值只呈現在人讀文字。來源更新時間未知；`MeasuredAtUtc` 是本程式投影時間，不代表同時取樣或 provider 更新時刻。

WMI CIM `uint64` 計數必須以 `UInt64` 取得且不超過 `Int64.MaxValue` 才能映射到既有公開 signed-long record。缺失／錯型欄位、超出可表示範圍、非法名稱、負的注入值、列數不一致、部分列舉、加總／排行溢位及預算超限，均拒絕整個結果為 `ReadError`，不保留看似完整的部分排行；明確主讀取拒絕存取為 `InsufficientPrivilege`，清理失敗本身維持 `ReadError`，且不覆蓋主讀取分類。完整空列舉及有效零計數依本入口原契約仍是 `Present` 零樣本／零 bytes；這與 Recovery 入口的零樣本語義不同。

預設 WMI 讀取最多處理 65,536 列，並有一個從 searcher 建立前起算的五秒單調鐘協作式視窗；`EnumerationOptions` 設 `ReturnImmediately=true`、`Rewindable=false` 與五秒 timeout。資料物化後，`DiskIoFact` 再以另一個獨立五秒單調鐘界定列表列舉、資源清理、資料驗證、checked 加總、排行及投影；供應委派執行與 `Count` 取得發生在第二個視窗之前。達列數上限後額外呼叫一次 `MoveNext` 僅確認是否超額，不讀取多出的 `Current`。兩個期限均為合作式：同步建構、Get、MoveNext、欄位 getter 或 Dispose 若阻塞，呼叫端不能在期限內強制中止；操作返回後發現超時會拒絕發布，不代表原生硬取消或完整端到端五秒保證。

測試確認查詢／選項設定與純函式、注入列舉和失敗分類契約；未執行真實 WMI 全生命週期、原生 provider 權限／超時矩陣或跨 Windows 平台驗證，不能據此宣稱 provider 完整性或硬體支援。

## 電池單次電量與區間觀察（TU-006）

`DeepBenchSecondWaveFactsService.BatteryFact` 預設仍執行唯讀 `Win32_Battery.EstimatedChargeRemaining` 查詢，最多觀察本次權限可見且依 provider 順序的首筆，不做全電池聚合、身份綁定、輪詢或自動放電。Microsoft Win32_Battery 文件將該欄位定義為唯讀 `uint16`、剩餘滿電百分比估計；它本身不是已經過的放電分鐘數、兩端電量序列或電池健康度。

首筆有合法 0–100 整數回報時，文字保留真實百分比、信任為 Reported，但區間狀態為 Unknown、NumericValue 為 null；合法 0% 不丟失。首筆欄位為 null 是 Unknown，不補 0%。成功完成且可見列舉為空才是查詢範圍內 NotApplicable，不能推論所有電池硬體不存在。無效型別／範圍、查詢／欄位／清理或預算失敗為 ReadError；明確主讀取拒權為 InsufficientPrivilege，cleanup-only 拒權仍是 ReadError，不覆蓋先前主錯誤。

預設原生路徑從取得 reader 前起算單一兩秒單調鐘協作式預算，WMI 設 ReturnImmediately=true、Rewindable=false、BlockSize=1 及兩秒 timeout。所有已取得的 row、enumerator、collection、searcher 均嘗試清理，單一清理失敗不跳過後續資源；成功清理後再檢查時間。同步建構、Get、MoveNext、Current、欄位 getter 或 Dispose 仍可阻塞超時，這不是硬取消、端到端兩秒保證或原生生命週期矩陣驗收。

原公開 BatteryProbe 的 `(int DischargeMinutes, double StartPct, double EndPct)` 介面保留。缺區間樣本或經驗證的零分鐘為 Unknown，有非空狀態文字、具體原因與 null numeric；負期間、非有限／超出 0–100 的端點或結束高於起始為 ReadError。正期間且端點有效時保留 Reported／Present 的分鐘數；電量未下降仍可為有效回報，不推論沒有耗電。提供者須確認同一電池、放電狀態與單調鐘實際期間，這個 legacy tuple 不能自行證明或承載端點時刻。提供者委派不是本地兩秒 WMI 預算的一部分。

來源更新時間均未知，MeasuredAtUtc 是本程式投影時間。只有兩個端點也不構成完整放電曲線，不據此推算設計容量、健康度或續航。Unknown 文字／原因與 null numeric 必須經既有 HardwareSnapshotService.Create／ToJson 原樣保留，不能靠放寬快照驗證補救 producer。此輪不新增高負載、供電切換、驅動寫入或完整 CLI／跨平台硬體驗收。

來源：Microsoft Learn 的 Win32_Battery／EstimatedChargeRemaining 定義；下載原 HTML、SHA-256、HTTP 收據與欄位摘錄保存於 `work/u10000-20261201-night/next-defects/battery-observation/v3/sources-root/`。


## UEFI 變數空間的提供者回報（FW-017）

`FirmwareDeepFactsService.VarStoreFact` 的 `fw.varstore` 預設沒有接入變數讀取或完整性檢查提供者；未提供委派或明確傳入 null 委派均為 NotSupported、Unknown 信任與 null numeric，原因明示沒有執行完整性檢查。這條預設路徑沒有讀取 UEFI varstore，不以零計數或通過旗標代填。`Collect` 的十六把鍵及其餘十五個韌體 producer 保留原契約；本節只界定 FW-017。

原公開 `VarStoreProbe` 的 `(int Vars, bool IntegrityOk)?` 介面保留。供應委派只調用一次：回傳 null 沿用此入口的 ReadError；負計數無論旗標為何均是 ReadError、null numeric。有效非負計數且旗標為 true 時，保留真正的零與正計數為 Present／Reported，單位為個；這是提供者的回報，不是本工具完成的獨立讀取或完整性驗證。旗標為 false 時，保留非空異常文字、具體原因、Unknown 狀態／信任與 null numeric，供人工核對，不自動修復。既有 false 旗標分支原本已符合快照驗證，這不是另一項快照拒絕缺陷。

委派調用直接拋出的 UnauthorizedAccessException、SecurityException、WMI AccessDenied、Win32 native code 5 或精確 E_ACCESSDENIED HRESULT 0x80070005 為 InsufficientPrivilege；其他主錯誤為 ReadError。輸出只保留例外類型名，不發布可能包含私人資料的 Message；不因任意 inner exception 改判。這個 scalar 投影沒有提供者內部的資源所有權／清理層，也不新增取消或時間保證；同步委派仍可能阻塞。

提供者的採集範圍、檢查方法與來源更新時間均未驗證；MeasuredAtUtc 仍是呼叫端傳入的投影時間。count／bool 不能承載或證明變數類型、儲存區大小／容量、NVRAM 磨損、認證／一般變數分類、完整列舉、格式解析或解析後往返驗證。這些 FW-017 規劃能力尚未由此入口實作。完整性回報不是安全判決，不刪不改、不修復。

既有 EvidenceLab 的特定韌體 loader 以無提供者的 `Collect` 產生 `FirmwareDeepFacts`，再由 AllFacts 發布；共用 CLI collection 的來源可達性不等於可執行入口或原生韌體採集驗收。Unknown 的文字／原因與 null numeric，以及其他狀態、來源、信任、單位與投影時間，須由既有 HardwareSnapshotService.Create／ToJson 與 CLI 既有各自 schema 保留，不放寬驗證器。managed provider、特定 loader 和離線注入 CLI 的驗證範圍，不是完整 collector、原生 provider、平台矩陣或韌體安全驗收。


## 異常結束摘要的提供者回報與既有例外紀錄（UX-009）

`ExportUxFactsService.CrashReportFact` 的 `ux.crashreport` 預設未接入崩潰摘要提供者。省略委派或明確傳入 null 委派均為 NotSupported、Unknown 信任與 null numeric，原因明示本次沒有執行異常結束檢查；不以零次數冒充沒有異常或已完成啟動偵測。`Collect` 的十把鍵及其餘九個 producer 保留原契約，本節只界定此摘要入口。

原公開 `CrashReportProbe` 的 `(int Crashes, bool Honest)?` 介面保留。供應委派只調用一次：回傳 null 沿用此入口的 ReadError；負次數無論 Honest 旗標為何均為 ReadError、null numeric。有效非負次數且 Honest=true 時，保留真正的零與正次數為 Present／Reported，單位為次，文字明示這只是提供者回報範圍內的次數與如實聲明。Honest=false（含零次數）是本入口明定的 Unknown 政策：非空文字保留回報次數與警示、具體原因、Unknown 信任及 null numeric，供人工核對，不改稱讀取失敗。舊有 false 回報原本亦是結構有效的 Present 快照；本次不是修正舊快照被拒絕的問題，也不放寬驗證器。

主委派調用直接拋出的 UnauthorizedAccessException、SecurityException、WMI AccessDenied、Win32 native code 5 或精確 E_ACCESSDENIED HRESULT 0x80070005 為 InsufficientPrivilege；其他錯誤（包括逾時及 unsupported-operation 例外）為 ReadError。輸出只保留例外類型名，不複製可能包含私人訊息、堆疊或路徑的 Message，不因任意 inner exception 改判。這個 scalar 投影不建立提供者內部的資源所有權或 cleanup 層；同步委派仍可能阻塞，沒有新增硬取消或時間保證。

來源身份、統計期間與收集方法未驗證，既有 tuple 不能承載或證明來源時效、完整覆蓋、先前行程身份、成功持久化、異常發生時間／版本或下次啟動呈現。MeasuredAtUtc 仍是呼叫端的事實投影時間，不是已知的異常發生或來源更新時間。如實不粉飾、不美化為「已修復」；提供者聲明如實也不是獨立核對紀錄。原 UX-009 目錄的「下次啟動呈現異常」仍是尚未由此摘要入口實作／驗證的目標，不能由狀態投影宣稱完成。

專案保留真正的 `CrashLog.Write`：本行程例外處理器調用後，在鎖內嘗試建立目錄、裁剪及追加格式化紀錄，並以 bool 回報本次 I/O 成敗；UI 提示使用該結果分辨是否存下紀錄。其 `Count` 在嘗試 I/O 前增加，只是本行程調用 Write 的例外回報次數，可含已處理／非致命例外；它不是成功落地筆數、跨啟動／前次行程計數、完整崩潰歷史或致命終止總數。紀錄可被裁剪，亦不是無限歷史。這些現有寫入、回傳及處理器能力保留；此摘要投影不把 Count 接成採集、不讀／解析 crash.log、不觸發真正崩潰，也不發布原始例外紀錄。

既有特定 `LoadExportUx` 以無提供者的 Collect 產生 ExportUxFacts 並發布至 AllFacts；共用 CLI collection 的來源可達性不等於可執行入口、完整 collector 或啟動流程驗收。HardwareSnapshotService.Create／ToJson 與離線注入 CliService 各自既有 schema 須保留狀態、文字、原因、來源、信任、單位、投影時間與 numeric，Unknown 維持非空文字／原因和 null numeric，不靠 rejected-fact 替代。managed fixture、特定 loader 與離線 CLI 投影的範圍，不是實際歷史紀錄採集、跨啟動完整性、下次啟動 UI 或原生生命週期矩陣證據；未來 collector 仍需定義安全紀錄範圍、隱私遮蔽、期間／身份、完整性、寫入成敗與呈現契約。


## 倉庫衛生摘要與實際開發守門（EG-007）

`EngineeringGovernanceFactsService.HygieneFact` 的 `eg.hygiene` 預設未接入倉庫衛生提供者；省略委派或明確傳入 null 委派均為 NotSupported、Unknown 信任與 null numeric，原因明示本次沒有執行倉庫盤點或守門驗證。這是摘要入口缺少提供者，不是宣稱專案沒有實際開發守門。`Collect` 的十把鍵、公開委派及其餘九個 producer 保留原契約；本節只界定 EG-007。

原公開 `HygieneProbe` 的 `(int UntrackedFiles, bool Gated)?` 介面保留。供應委派只調用一次：回傳 null 沿用此入口既有的 ReadError；負計數無論 Gated 值為何均為 ReadError、null numeric。有效非負計數（包括真正的零及 int.MaxValue）在 Gated=true 與 Gated=false 時一律保留 Present／Reported、原計數及單位「個」。false 是有效的「提供者回報守門未就位」，不自動變成異常、讀取失敗或 Unknown availability，也不作為安全通過判決。舊 false 分支原本已是 Present，舊負計數亦曾為結構有效的 Present；本次不宣稱舊快照拒絕缺陷，不新增 Unknown availability 分支或放寬驗證器。

主委派直接拋出的 UnauthorizedAccessException、SecurityException、WMI AccessDenied、Win32 native code 5 或精確 E_ACCESSDENIED HRESULT 0x80070005 為 InsufficientPrivilege；其他錯誤（包括 cancellation 及一般外層例外包住的 inner denial）為 ReadError。輸出只保留例外類型，不複製可能包含私人倉庫路徑、識別碼或堆疊的 Message，不任意提升 inner exception。這個 scalar 摘要沒有提供者內部資源所有權或 cleanup 層；同步委派仍可能阻塞，沒有新增硬取消、總時限或來源新鮮度保證。

倉庫身份、檔案範圍、忽略規則、守門涵義與來源更新時間均未驗證；既有 count／bool 不能證明目前 checkout／branch、所有檔案或特定副檔名、submodule、忽略檔、hook／CI／pre-push 的覆蓋與實際啟用。MeasuredAtUtc 仍是呼叫端傳入的事實投影時間，不是已知的倉庫來源更新時間。產品入口沒有啟動 Git 子行程、尋找倉庫、列舉使用者目錄、安裝 hook 或自動清理。未追蹤的 .cs 可能被本專案預設建置 glob 納入的既有警告保留，不以提供者摘要替代實際盤點。

本專案現有 `Tools/release.ps1` 確有推送前的未追蹤 .cs preflight，`Tests/TrackedSourcesTests.cs` 確有 buildable .cs 追蹤及守門順序檢查；這些真實開發能力與原 bytes 保留。本摘要沒有執行它們，其存在也不能證明此刻全檔案未追蹤數、目前守門狀態或所有檔案類型的覆蓋。開發時的來源統計是另行唯讀觀察，不能注入產品摘要當作實際倉庫採集證據。未來 collector 仍需定義倉庫／範圍／忽略規則、submodule 與 gate 語意、程序 I/O 預算、部分失敗及隱私契約。

特定 `LoadEngineeringGovernance` 的無提供者 Collect 與共用 CLI collection 可由來源圖追到 AllFacts，但靜態可達性不等於本次執行真 loader、完整原生 collector、桌面或 executable CLI 驗收。既有 HardwareSnapshotService.Create／ToJson 與離線注入 CliService 各自 schema 須保留狀態、值／原因、來源、信任、單位、投影時間與 numeric；有效 Gated=false 的零仍可 allPresent=true／exit0，因其是有效回報而非安全判決。注入 measured-publication seam／UI row 和離線 CLI fixture 只能支持其指定邏輯，不能證明實際倉庫與守門驗收。


## 版號編譯中繼資料與政策宣告（EG-006）

`EngineeringGovernanceFactsService.SemverFact` 的 `eg.semver` 預設由既有 `AppInfo.Version` 讀取已載入本工具組件的版本；省略委派或明確傳入 null 委派均使用此 managed metadata 來源。這裡已有真實來源，不以「未接提供者」的 NotSupported 取代。成功為 Present／Reported／null numeric，Source 區分 AppInfo 編譯中繼資料與政策宣告；預設來源不可讀或前兩段形狀不支援時為 ReadError／Unknown 信任／null numeric，原因明示未回報預設版本，不回填舊 2.80 或捏造 0.0。

`AppInfo.Version` 是已載入本工具組件的 process-cached metadata。既有 reader 在本工具組件內使用 `Assembly.GetExecutingAssembly()`，優先取 `AssemblyInformationalVersionAttribute`；其既有規則在 + 位於非首字元時移除該後綴，缺少 informational metadata 再 fallback `AssemblyName.Version` 的 Major.Minor.Build，讀取失敗標記為「—」。這不是 GetEntryAssembly／testhost、FileVersion、磁碟 csproj、遠端最新版本、build 或 release 時間；本次不修改這個既有 reader 或專案版號。

新的私有 reader 只取前兩個非空 ASCII-digit 文字段，保留 03 等原文字，不轉成數值、不作版本算術；後續段不在本事實範圍。兩段形狀如 3.36-preview 的第二段不合而被拒絕，這不是完整 SemVer parser。0.0 作為有效供應版本仍是文字，不是缺失值或小數 numeric；所有結果 numeric 均為 null。

原公開 `SemverProbe` tuple 契約保留，供應委派只調用一次，Major／Minor／PolicyText 原字串照既約保留，包括 0.0、03 與未知標籤，不新增供應字串驗證。供應 null 或任何例外（包括 denial 與 cancellation）維持原有 ReadError、「版號政策不可讀」及 Unknown 信任，不新增權限分類；不洩漏例外 Message 或私人內容。`Collect` 的十把鍵、公開宣告與其餘九個 producer（包括已完成的 Hygiene）均保留。

合法政策常數「minor＝功能批次；major＝破壞性變更」原文保留。「同一個 major 內不破壞下游契約」仍只是政策宣告，沒有新增 Git、ABI、schema 或變更類型比對，也不證明政策履行或相容性。MeasuredAtUtc 是事實投影時間；process-cached 的 loaded metadata 不能證明目前磁碟或來源已重新建置、來源新鮮度、遠端最新或 build／release 時間。

舊 2.80 本來已是 snapshot-valid、Present、allPresent=true／exit0；本次修正版號內容，不冒稱修正了快照拒絕或 exit-code 缺陷。來源可追到特定 loader／共用 Collect，不等於本次執行真 loader、原生 collector、桌面或 executable CLI 驗收。HardwareSnapshotService.Create／ToJson、注入 measured-publication seam／UI row、離線 CliService fixture 只支持其各自指定邏輯；預設 metadata 不可讀／malformed 沒有原公開 fault-injection seam，這一失敗路徑的執行期覆蓋仍有缺口，不以靜態審查充作實測。


## 提供者年齡摘要與實際來源時效（UX-002）

`ExportUxFactsService.AgeFact` 的 `ux.age` 預設沒有接入年齡／即時旗標摘要提供者；省略委派或明確傳入 null 委派均為 NotSupported、Unknown 信任與 null numeric，原因明示未讀取來源時戳，不能確認年齡為零或已即時。這是這個摘要入口未接入來源，不是宣稱專案沒有任何時效機制。AgeMinutes 的既有單位「分鐘」正確並保留，成功與不可用投影均不換算成秒或其他單位。已供應委派回傳 null 維持既有 ReadError，不以零或 NotApplicable 代替。

原公開 `AgeProbe` 的 `(double AgeMinutes, bool IsLive)?` 契約保留，供應委派只調用一次。有效有限且非負的分鐘數，包括真正的零、負零、極小正數及最大有限 double，在 IsLive=true 與 false 時一律保留 Present／Reported、原 numeric、分鐘單位及 null reason。false 是有效的提供者回報，不是異常、Unknown availability 或已知的快照／快取身份；正年齡配 true 也不因未定義的跨欄規則而拒絕。不另造正數上限；既有 0.# 顯示格式可能把極小值顯成零，numeric 仍保留原值，顯示位數不代表量測精度。

負數或 NaN／正負 Infinity 由 producer 直接拒絕為 ReadError、Unknown 信任與 null numeric，不夾成零、不先當成功發布或交給快照驗證器代為處理。主委派直接拋出的 UnauthorizedAccessException、SecurityException、WMI AccessDenied、Win32 native code 5 或精確 E_ACCESSDENIED HRESULT 0x80070005 為 InsufficientPrivilege；其他例外，包括 cancellation、timeout、NotSupportedException、一般外層包住的 inner denial 與 aggregate denial，維持 ReadError。只保留例外類型及固定說明，不複製 Message、路徑、私人標記或堆疊，不任意走訪 inner exception。同步委派仍可能阻塞，沒有新增硬取消、總時限或提供者內部資源生命週期保證。

成功 Source 只稱呼叫端年齡摘要提供者，信任為 Reported，不是獨立 Measured。這個 legacy tuple 沒有來源身份、範圍、取得與更新的時間端點、計算方法、時鐘基準或可驗證的 live 真實性；即使回傳了合法的分鐘數，也不能由這筆摘要證明來源新鮮度。MeasuredAtUtc 仍是呼叫端的事實投影時間，不是來源更新時間。沒有用 at-at、UtcNow-at、最新的其他 fact、快照保存時間或讀取完成時刻捏造零；本入口也沒有新增計時器、快照／快取讀取或底層 age collector。

既有真實時效能力保留：SensorFrame.IsFresh 使用 process-local 單調鐘判定指定 frame 與 maxAge；SensorService 的 freshness 從 provider traversal 前開始，讀取完成時間不代表來源內部更新時間；SensorPanelRuntime 對自己的 frame 有 10 秒 TTL 與過期／gap 行為；MemoryControllerService.WithFreshness 對本程式 capture 作單調鐘期限處理，仍不知硬體更新時間。RecoveryPowerAndInteropFactsService.SnapshotAgeLabel 也確有以保存快照擷取時間／現在時間及門檻給出的期限政策標籤，遇未來時間不判新鮮。這些都不是已傳入 AgeFact 的全域 age／live provider，不代表所有 facts、每頁徽章或硬體來源已即時更新；不能為修摘要而刪除或改成一律 unsupported。

AgeFact、AgeProbe、Collect 的公開簽名、十把鍵與順序、其餘九個 producer，尤其既有 CrashReport，均保留。舊預設的有限零及合法 false 本來已是結構有效的 Present；本次不冒稱主要修正了快照拒絕缺陷。特定 managed LoadExportUx、AllFacts／UI row、HardwareSnapshotService.Create／ToJson 與離線 singleton CliService 各自只能支持實際執行到的指定邏輯；不等於完整 executable CLI、原生／硬體 collector、全平台或每頁徽章驗收。合法非即時回報仍可 allPresent=true／exit0，意義是所選事實有有效回報，不是本工具已確認新鮮；未接來源的 default 不再以假零混入成功狀態。未來真正 provider 仍須另定身份／範圍、同源時間與時鐘、倒退／重啟、過期及多來源聚合契約，不能從既有 scalar／bool 反向補出這些證據。


## schema 驗證結果摘要與真實驗證入口（EV-012）

ExportUxFactsService.VerifyFact 的 ev.verify 是呼叫端 schema 結果摘要。省略或明確 null 委派為 NotSupported、Unknown 信任與 null numeric，原因明示未接結果提供者且本次未執行 bundle 或 schema 驗證；不再把缺提供者說成已執行但失敗。公開 VerifyProbe 仍為非 nullable 的 (bool SchemaValid, string? Error) tuple；合法 default tuple 是實際 false，不是 supplied-null 結果，不新增回傳 null 的虛構分支。

提供者只調用一次。true 保留 Present、numeric1、空單位與 null reason，信任改為 Reported；numeric1 是既有布林指示，不是驗證檔數、位元組、百分比或完整覆蓋率。false 保留 Unknown availability／Unknown 信任、非空失敗文字與具體原因，由 producer 直接給 null numeric；null、空或空白診斷顯示「未提供診斷」。true 搭配非空診斷也沿既約接受，不新增沒有定義的跨欄矛盾政策。

成功與失敗均明示「提供者回報」。legacy tuple 沒有驗證對象、規格版本、方法、來源更新時間或可追溯 artifact 身份，本摘要不重新讀取或驗證 bundle，MeasuredAtUtc 只是呼叫端投影時間。Reported 不表示本工具已量測、驗證內容真實或取得獨立認證；格式檢查通過也不代表內容正確。不能依 at、空 bundle、任意歷史輸出或其他驗證結果自行造出已驗證來源。

直接主例外為 UnauthorizedAccessException、SecurityException、WMI AccessDenied、Win32 native code5 或 exact E_ACCESSDENIED HRESULT 0x80070005 時為 InsufficientPrivilege；其他錯誤、timeout、cancellation、NotSupportedException，以及普通或 AggregateException 外層包住 denial 時仍為 ReadError。只用直接型別／code／HRESULT，不解析 Message 或遍歷 inner。捕獲例外只刊類型與固定說明，不複製 Message、私人路徑、堆疊或測試私密標記。原 tuple 的 Error 仍是提供者自由診斷文字，未新增全域遮蔽、驗證或長度上限；呼叫端不應放入私密或 raw bundle 內容。短診斷 fixture 的完整保留不能外推任意長字串的 downstream metadata equality。

同步委派仍可阻塞，沒有新重試、工作執行緒、原生 I/O、路徑發現、逾時 owner、硬取消或提供者內部 cleanup 保證。本次只控制單次呼叫和 scalar 投影，不以 scalar 摘要冒充完成真正 schema engine。Collect 的十把鍵與順序、全部公開 declarations、其他九個 producer，尤其已驗 Age 與 CrashReport，以及 shared helper exact bytes 保留。

真實驗證入口仍存在且保留：CliService 的 --agent-bridge verify_snapshot 對明確指定的快照呼叫 HardwareSnapshotService.Load，執行既有格式／資料與 SHA-256 完整性檢查；--verify-audit 經 AuditVerifier 驗指定審計鏈。EvidencePackBuilder.Build 會寫入選定內容／manifest、重讀逐檔 hash 並驗鏈，是獨立寫入路徑，沒有被本摘要偷偷調用。HtmlReportService.Verify 與 ReportExportChainService.VerifyFile／VerifyText 驗指定 HTML／報告內容 hash；它們不是內容真實或簽章信任認證，也沒有自動成為 VerifyProbe。SnapshotSchemaCompatService、snapshot schema、HardwareFact 正規化與 strict snapshot validator 不變，不為接受新摘要放寬六態。

原 false 的 numeric0 早已由 HardwareFact 正規化為 null，附模型修復警示；原 false 因而結構有效，正常 snapshot 保留與 singleton CLI 的 allPresent=false／exit2 原本就成立。這次直接傳 null 以移除不必要的模型修復警示，不宣稱修好 raw／CLI 零洩漏、snapshot 拒絕或 false exit0 缺陷。true 的既有 exit0 亦保留。Present availability 與 null reason 的 snapshot 省略 schema 仍依原契約；CLI JSON 另有明示 state／reason 的既有契約。

特定 managed LoadExportUx 及其 ExportUxFacts／AllFacts／UI row、HardwareSnapshotService.Create／ToJson 與注入 singleton CliService.Run，各自只支持實際執行到的限定邏輯，不能外推完整 executable collector、桌面、原生硬體矩陣、逐檔重算或完整 EV-012 schema-check CLI。原需求的真 bundle/schema 子命令仍未因 scalar 結果摘要而完成；R364 持久化仍 blocked，DWPD 仍暫緩。保留真實 scoped freshness／保存快照期限政策及已驗 Semver，來源版本維持3.36，不發版或 tag。

## 十項來源摘要與有界盤點（R405–414）

匯出 I18n、審計、遷移、命名查詢、浮水印、密封格式、匯入與治理 DocSingle 只投影呼叫端提供者摘要。
缺提供者為 NotSupported，供應 null 或無效負計數為 ReadError；直接拒權獨立保留。
有效摘要為 Reported，真零及旗標依原各項契約保留；不以投影時間冒充來源更新時間。
I18n 覆蓋率僅接受有限 0–100 百分比，單位 %，未重新執行翻譯、驗簽、匯入、遷移或文件掃描。

DirectX 預設保留 Win32_VideoController 盤點，4096 列／五秒單調鐘協作式預算；
列數不是 feature level，驅動版本前綴不是 WDDM。完整／空盤點的能力均 Unknown、numeric null。
Exhaust 預設只盤點 System 中指定 provider 的保留事件，以 at 的 UTC 截止時間查詢，最多 500 筆及一筆已驗證釋放的 lookahead，
兩秒單調鐘協作式預算。ID 2004 只作低虛擬記憶體警告，不推論實體 RAM、控制代碼耗盡或根因；預設摘要 Unknown、numeric null。
兩路徑保留操作及清理錯誤，不保證同步原生呼叫可硬取消；未完成逐卡能力或完整資源分類矩陣。

## 2026-12-02 R415–431 批次來源政策

EvidenceExport 十摘要與 OfflineAnalysis 六摘要只投影提供者回報；缺提供者、失敗及已回報空集合分清。Diff 用 long 的 Derived 僅代表本地加總。WriteBlock 保留有限頂層檔名字串掃描，缺範圍、零檔、讀取／清理錯誤不可轉成成功；其結果不是安全認證。保留舊 public API 及 supplied-null Evtx／Raw NotApplicable，按批次執行定向回歸，原始失敗如實保存。

## Reader 回應、解碼邊界與原生狀態（R432–441）

XsRegProbe 握手先確認完整 24 bytes；MSR 必須有完整 frame 且同槽身份相符，MMIO 先確認實收表頭、NTSTATUS／申報長度與完整 payload。配置好的零 buffer 不代表實際收到零值。失敗握手不接管 channel；Dispose 後 reader 保持不可用。既有 ABI、白名單與兩級風險閘門不變，未新增併發、重試或硬取消。

AppCompat 與 EFI signature list 按剩餘長度驗證，先拒絕溢位、過短表頭與非法入口位移，再窄化或索引；保留已驗證前綴與正常欄位。GPU 虛擬顯示摘要只描述本次完整 WMI 列舉的名稱／PNPDeviceID 啟發式，並不驗證實體／虛擬身份；查詢、列舉或清理失敗不冒充成功零。Timer resolution 保留原生 status，僅成功 status 與正 resolution 顯示毫秒；100ns 單位低於 10,000 才是低於 1ms，不據此判定要求程式。

上述合成／注入回歸驗證對應邏輯，不代表真 WMI、COM、韌體、驅動或全平台硬體矩陣已驗收。

## 讀取格式、量與來源身份（R442–455）

PMBus 的 READ_VOUT 依來源實際提供且受支援的 VOUT_MODE 以 Linear16 解讀，不以 Linear11 猜值。核心 DPC／ISR 的最大值取同一列之和；idle 聚合排除計數倒退的樣本分母。USB 字串描述元只在宣告長度為偶數且未超出實收區域時解讀。

BatteryHealth 的單一 scalar 只在單電池、各可用類別為唯一非空且相同 InstanceName 時投影；多電池、重複或缺乏身份不混合容量與循環值。scope 未確認時維持 Unknown、非空狀態與 null numeric；真正循環0仍有效。這不是跨時刻原子快照或新硬體採集器。

Wi-Fi 連線品質換算的 RSSI 是約值（quality/2−100 dBm），不是直接量測；畫面以約值符號與既有說明揭露。只有目前 association 的 BSSID 可提供對應 channel，同 SSID 不能證成同 AP。原生回覆狀態、604-byte connection 與 BSS 整批結構界限在複製前驗證；未新增漫遊新鮮度或任意原生指標安全保證。

NTFS index-record 大小由 boot sector 的0x44欄位取得，與0x40的MFT編碼分開。CXL CEDT Type1 CFMWS 固定區、目標陣列及編碼交錯路數按來源解讀；截斷、不支援或校驗錯誤為 ReadError／null numeric，不把已解碼前綴冒充完整零／完整數量。有效視窗只是 Reported 韌體宣告，不能代表 online 記憶體或完整 CXL 硬體支援；原 HwSuppVer 相容屬性沒有對應 CFMWS 來源，明示不可用。

## ACPI 格式與缺值投影（R456–470）

DMAR 使用 6-byte scope header 與逐個 PCI path，HAW 先擴寬再加一，INCLUDE_ALL 只作用於同 segment；沒有全機裝置清冊時，覆蓋仍 Unknown／null numeric。ATSR 的顯式 scopes 不等於停用；bit2 只描述平台 opt-in 宣告，不保證隔離實際啟用。畸形／截斷表不發布完整前綴成功。

SRAT processor domain 保留完整低8＋高24；generic 固定32 bytes、raw16 handle與Flags@24。完整 raw 欄位是 Reported 韌體宣告，沒有解析成已驗證 OS 裝置身份。舊 uint Handle 僅低32位，明示不完整；舊 positional API 不冒充完整內容相容。

NFIT SPA 無 cookie 前綴56 bytes，宣告 cookie 至少64；既有較長前綴容忍不是完整相容性驗證。DSDT 的零 X_DSDT 保留32位 fallback，非零 X_DSDT 仍受 OSPM 可用性條件限制；不由欄位差異推論實體根表可達性或實際 OS 選擇。

電池來源存在但選用滿充／磨耗／循環值缺少時，Unknown 保持非空說明與 null numeric，不因空字串被模型改為 ReadError。FPDT 只辨識表內 performance pointers；來源未提供獨立 FBPT payload 時 NotSupported，不把指標或缺資料換成秒數。兩個公開 FPDT layout 常數值按正確格式修正，未新增實體記憶體讀取。WPBT 必須完整52-byte固定區並符合宣告表尾／參數界限；未驗證 handoff image 內容。

## TPM 格式與有限重放（R471–482）

GetCapability成功回應由10-byte標頭、1-byte moreData、4-byte selector及含count的清單組成；清單從回應offset15回傳。已知兩種清單須符合完整declared extent，17／18-byte成功回應拒絕；10-byte TPM錯誤仍保留rc。moreData仍只表示目前頁，未實作完整分頁盤點。

TBS PC Client log先驗legacy SpecID03，再按LE Event2及宣告digestSizes走訪；未知算法保留rawbytes，不宣稱有雜湊實作。Truncated包含未完整走訪；Malformed與Unsupported分開。4MiB／64算法是本版操作預算。SpecID計入事件／型別／PCR出現統計，不是一次extend；完整bytes不證明事件來源、完整啟動鏈或digest內容。

全log摘要與PCR比對不把失敗前綴當成功；非空前綴直方圖可保留，但明示只是部分觀察。EventData null表示舊constructor未保留payload，已知empty則是非null空陣列。保留public positional API，不保證record equality／序列化形狀完全相同。

PCR0普通locality0 seed全零；有效且先於PCR0 extend的唯一StartupLocality3以seed末byte3表示。畸形、晚到、重複或未保留metadata不猜，locality4／H-CRTM不在本模型。只比較static PCR0–15的可用子集，不重建PCR16–23的reset／DRTM生命週期。不可比較與實讀失敗分態，沒有可比較值不發布Present零；比較結果不等於安全、事件完整性或入侵判斷。未執行真TBS／硬體矩陣或新增TPM寫入。


## 來源身份與範圍（R483–496）

AER選用來源取+34h的兩個16-bit欄位，以Root Error Status received旗標及可支持的Root Port／RCEC證據判定；來源0可以有效。來源訊息不等於本地UES／CES非零，+38h不作第二個來源。未知版本只抑制本版不支持的選用來源，不冒充完整規格驗證。

NVMe宣告／APST與所選row及generation綁定，切換或替換inventory立即撤銷；舊read／measure／progress不發布到新選擇。服務作業仍保有busy直至其await完成，失效不等於底層原生I/O硬取消。仍依WPF caller-thread慣例；row-session身份不能證明同一PhysicalDrive槽位未曾hotplug替換。

SMBIOS Type19逐列驗0Fh基本長度、成對sentinel及1Fh擴充欄，再驗起訖。unsigned超出既有signed-long模型明示NotSupported，格式錯誤為ReadError，不clamp成零。decimal保留inclusive大小與加總；壞列不納入且列明排除，全部壞列不輸出成功零合計。範圍合計含重疊，不是OS可用容量或實體拓撲驗證。

## USB回報級別與序號缺值（R497–506）

V2請求使用16-byte結構，明選SupportedUsbProtocols.Usb300；只有成功且足長回應才接受能力旗標。EX.Speed只能支持到HighSpeed，V2 operating SS／SSP旗標決定目前回報級別及bMaxPower的8mA單位；非SS為2mA。bMaxPower是描述元宣告上限，並非實測耗電。OrHigher表示速度門檻，不是精確最高值或吞吐量。

未知能力不得因severity0合併成成功。頁面與managed row-derived摘要保留未知計數；沒有級別差距仍不能排除USB延遲／吞吐量限制。Scenario default ReadUsbSlow仍未接線；明確supplied舊state保留既有文字／numeric相容契約，不作新producer證據。未增加原生呼叫、硬取消或平台認證。

Type17序號存在計數使用raw GetString及既有placeholder政策；缺索引、缺字串或placeholder不由顯示fallback／裝飾文字轉成真實序號。其他facts及全域placeholder政策保持；只計存在，不公開序號內容。

## SMBIOS 格式與完整性政策（R507–516）

Type45的UINT64_MAX映像大小為未知，合法零顯示0 bytes。關聯handle必須完整容納count指定的WORD陣列；未來尾部可接受，不由長度反推個數。缺少／失敗磁碟盤點使交叉結果ReadError／Unknown信任／null numeric，不偽造匹配或未匹配計數；成功空盤點仍可為成功零。版本可用子集與Ordinal匹配政策保持。

Type2／3允許多筆，重複handle與0／1／32 singleton仍檢查。Type7參照最短前綴為0Fh，較長只描述長度差，不證明較新韌體、未解碼欄位或decoder越界。既有cache詳細producer仍有13h門檻，非本批補齊。

Type39最短10h、Type41最短0Bh。已觀察但短於門檻的列不可當成缺席，也不可令合法倖存子集發布完整數量／合計；只使受影響家族ReadError／Unknown信任／null numeric，合法明細明示部分保留。另一家族及全合法行為保持，未將舊sb.psu單鍵納入或宣稱全表驗證。這些是韌體宣告與格式政策，不是硬體量測或平台認證。

## SMBIOS 對應欄位與版本前綴（R517–527）

BIOS／系統／底板按對應字串欄位比較，不比較拼接顯示。沒有共同欄位或一致的共同欄仍缺對側欄時，維持Unknown／無從對照；真實成對差異保留。CPU邏輯數量不是一致旗標，scalar1不得計入文字一致摘要；未改CPU觀察或既有四組noBasis口徑。

Type4 Family FEh需完整Family2 WORD@28h，短欄明示不可解，不以escape或partial值冒充家族。Type7舊0Fh基本前綴可發布既有明細，選用欄各自驗界；Installed Size真正0表示未安裝，缺少FFFFh所需擴充欄仍為未提供。這是韌體宣告，不是CPUID大小或拓撲驗證。

Type3最短09h，Version@06h與Serial@07h在該舊前綴已存在；短列只使機箱鍵ReadError，缺結構仍沿既有缺席政策，敏感標記保持。Type43完整最短1Fh含OEM DWORD@1Bh，短於此值拒解；有效零OEM仍合法，不表示TPM已可用或值得信任。

## SMBIOS 母集合與來源時點（R528–538）

Type17合法15h早期格式可提供容量／寬度，不由較晚Part Number欄決定是否納入。已知空槽、正容量與未解容量分開；任一相關列容量未解，不發布精確完整count／total。此VerifyFact入口省略必要fact，現有驗機規則自然給Unread。缺身份字串不以佔位符變成混批或重複序號證據；真實literal、速度最大值、Type16 scope及正面ECC證據保持。否定ECC需完整母集合及全部有效寬度。

觀察到短Type9不等於沒有插槽；四個slot／M.2鍵局部ReadError／null numeric，不發布倖存子集的完整明細。Type11需完整Count欄且與實際string-set一致，混合壞列不提供完整count／清單成功，OEM清單Sensitive保持。未提供Type42只代表缺這種host-interface宣告，不推無BMC；Unknown與null numeric不新增native或Type38解碼。

直接UI的Type4 serial20h／part22h在合法23h已存在，不受28h counts門檻阻擋。Max Speed標示插槽支援上限，Current Speed標示開機時處理器速度；來源皆韌體自述，不代表即時動態頻率或CPU自身最大能力認證。

## CTA 欄位與缺省值（R539–554）

HDR保留完整mandatory前綴，選用亮度逐欄nullable；缺省不補0。SVD按分段編碼保留高VIC身分，native只用適用區間；Y420VDB同規則，CMDB維持原始SVD序號與未知佔位，不壓縮。HF FRL來自其payload[6]高nibble，不從SCDC旗標湊碼。HDMI VSDB合法5byte前綴仍可提供地址，缺選用TMDS欄明說未宣告；有值碼0不藉本批另定義。

VCDB bit7對YCbCr可選量化、bit6對RGB；PT／IT／CE三組是掃描行為，不是畫面比例或IT內容。Colorimetry需兩個資料byte，第二byte高兩位的DCI-P3／ICtCp納入原fact，未知位保留不猜。本批已辨HF／HDMI OUI或Colorimetry tag的短mandatory欄保留parser issue，沿既有保守投影Unknown／null；提升前的空Value補明確狀態，確保最終快照不因Unknown契約而降成RejectedFact。這些是韌體宣告與managed回歸，不是面板實際量測或整份規範合規認證。

## 提供者結果與頻寬設定基礎（R555–568）

CfgMigrate／I18n未接入結果提供者時為NotSupported／Unknown trust／null numeric；supplied null、負數與實際錯誤按producer契約處理，真零及false不當缺值。有效結果是呼叫端回報，未獨立驗證往返或安裝包。GX-010正式reader的查詢／列舉／屬性／清理失敗不再轉成功零盤點；只有完整成功空列舉支持0。Collect保留既有有界worker與直接拒權分類，不提供底層硬取消。

R796修訂頻寬頁的比較契約：既有WMI清單的每列皆需有限正容量及共同正設定欄位，才列共同原始回報；未知列保留在完整性與列數判定，不取不同速率的最低值冒充共同設定。WMI欄位單位、有效通道及資料寬度未核實時，不從模組數／設定值推整機理論上限、達成率、正常比例或插槽診斷，保留本程式實測吞吐與同輪相對曲線。公開假設算式API仍可供明確已知假設使用，並非生產入口的硬體證據。沒有新增採集或修改工作負載。

R797負載延遲只比較唯一有限正的無負載基線與已測有效負載點；排除無效點時明列有效／提供數，不把最慢已測點稱為硬體滿載。保留實際數值與可表示倍數，倍數溢出／下溢明說不可表示，無吞吐不抹除可用延遲。曲線不能單獨支持瓶頸因果、通用正常比例或升級方向；不保證排程／快取／NUMA已隔離。極端公開整數的階梯邊界修正，不是支持數十億工作執行緒的宣稱。

R798頻寬曲線以執行緒為單位，不改稱實體核心。座標軸只採有效正執行緒／有限正吞吐，無效已提供點在原位置斷線，不把兩側量測連成已知連續曲線；單點仍可見，不足繪圖時明列原因。原始curve點保留，重複有效執行緒級別沒有明定彙整契約時不推唯一平台，無效點不受有效點標記；垂直平台線必須有對應有效讀取點。軸縮放／刻度避免有限極值相乘溢出與小值全印0.0，沒有因此宣稱硬體可達該極值或量測精度認證。

## 知識／圖表摘要與掃描分位數（R569–580）

Knowledge／Corpus與Radar／Zoom／Theme未接入結果提供者為NotSupported，不造離線包版本／雜湊、已知空集合、雷達覆蓋、歷史樣本或主題。已供應null沿各producer原契約：Radar為NotApplicable，其餘ReadError；Corpus真零與Radar真零軸仍N/A。有效來源是caller回報、Reported，未獨驗身份／範圍／來源更新時間；沒有新增包驗證、UI或provider接線。

遙測p50／p95只從SelfTelemetry既有有界ReloadInto掃描耗時樣本，以HistorySeries既有線性插值分位helper推導，不以平均代替。空集合先判斷，負數／非有限耗時不發布數字；本機推導Derived，caller摘要Reported。Session預設關閉、Summary平均API與存檔／ring不變；不表示全app、每頁或全部歷史的效能驗收。

## 季節／分群與抖動摘要的有效樣本（R581–590）

Season的日夜任一空集合不是0°C，足夠日數但缺一側仍N/A；null／非有限樣本與溢出ReadError，真零／負攝氏／不等長群有效。Pattern的multi-group須有相符非空的中心／size向量，缺集合／負數／非有限資料不能發布分群；保留不足樣本與非負0／1群N/A，不新增size加總或負載範圍規則。

Jitter有供應摘要時樣本數須正，p50／p95／jitter有限非負，loss有限且介於0..1；錯誤ReadError／nullnumeric。有效零、loss端點及1–19樣本警語保留；無供應／null／throw仍原opt-in N/A。未新增網路、provider或default loader接線，未重定義原Measured／ms或跨欄統計政策。

## ATA磁區量綱與NVMe逐欄計數狀態（R591–606）

ATA容量依IDENTIFY邏輯磁區bytes換算；裸LBA數不可靜默改成bytes或512B等價個數。可選量綱存在則使用並保留evidence，缺量綱的手工legacy facts明示512假設，有但無效則Unread。word106有效性沿typed fallback，實體倍數獨立處理。TRIM／DevSleep依正確DSM／SATA位元與有效性，未知不冒充不支援。

NVMe Data Units Read／Written各自完整128bit零為未回報，不能作已知零流量。high64非零的現行不可表示值亦不發布截斷DUW事實；其他真零計數保留。DU換算是依千個512B向上取整的近似，不是逐byte精確總量。舊手工snapshot和純數學API相容語義保留，rawdecoder另帶逐欄狀態；本輪rows／驗機消費它，wear與timeline的狀態跟進另批處理，DWPD期間／精度未完成。

## NVMe消費端coverage與PCIe取得有效性（R607–622）

Wear與storage timeline須消費NVMe DUW狀態；全已知才稱總量，部分只列帶n/N的已知小計，全缺或加總溢出明示不可用。磨損／spare／hours與其他timeline metrics獨立保留，不將缺DUW擴成整顆磁碟無資料，也不因此更改DWPD期間／精度。

PCIe摘要與聚合驗機facts依有效raw比較，不能以constructor的成功文字／severity代替；任一returned row無效時不發整組聚合facts，未知coverage明示。原生nullable status取得失敗不是觀察到零；保留已知錯誤陽性，僅兩來源都實讀零才稱clean。此政策不擴張ScanAll返回範圍或硬體覆蓋證明。

## NVMe Identify量與spare有效域（R623–634）

Identify TNVMCAP是完整16-byte unsigned little-endian bytes，不能截成low64或將high-only說成全零。MDTS倍率依CAP.MPSMIN最小頁；只有Identify時基底bytes未知，CC.MPS不能代替，也不能把控制器MDTS=0擴成全堆疊無限制。

NVMe spare／threshold分別只在0..100作正常百分比；保留raw供診斷，PercentageUsed允許>100的既有契約不受影響。Wear／錯誤代理聚合須區分known子集、全缺及真正零，mixed顯示coverage；固定<=10仍只是既有代理，非裝置threshold或故障認證。無樣本只表示本次沒有可用樣本，不證無硬體。保留其他已知wear／DUW／hours，不因spare未知清空整組證據。

## NVMe非DU計數、精度與聚合（R635–648）

健康紀錄的cycles／hours／unsafe／media／entries各16bytes；保留low64相容API不等於完整計數。每欄各有完整性state，高半部非零不能發布完整小值／假零；非DU真零有效。Verify在原ulong轉double之前限0..2^53；timeline decimal保留完整可用ulong，Wear的long時數則獨立驗域。不可用逐欄傳播，其他已知量保留。

實際NvmeExtra以decimal累加可用時數子集，平均明標約值及k/n；空／全不可用不造平均0。實際PowerLoss採完整pair及checked sum，任一必要欄無法表示或總和溢位就不可用；精確ulong文字與近似double scalar分開，超2^53 scalar不發布。原生缺讀coverage未擴充，不推lifetime或重設機制。

ATA rotation row重用既有typed域，reserved／未回報不得印RPM。NVMe錯誤回覆沒有有效entry僅說明本次資料，不證完整歷史無錯；SQID/CID pairFFFF保留非命令特定sentinel及raw，isolated CID不另推義。純128Low與真正64-bit error_count／LBA不改。

## PCI覆蓋與NVMe電源比較（R649–659）

PCI能力只按有界已觀察範圍發布。null／短資料／能力鏈壞尾不能證明能力不存在；legacy與extended分域，正向prefix保留。已見表頭而body缺失為讀取失敗；成功body子集數值附範圍與缺口。完整segment0／bus0無表頭才為有界NotApplicable，僅64功能上限造成未訪為Unknown，不額外讀取以證明截斷。

NPSS有效0..31，宣告數與完整PSD前綴分開；排名逐欄小於宣告數，非法或未確認不印為有效名次。APST資料列設定、目標domain與非運作屬性分別驗證，ITPT0停用且忽略target，缺PSD不能補猜NOPS。APSTA只宣告能力；APSTE是否啟用、本次是否轉換均未查詢或觀察。

EXLAT是退出指定狀態的宣告最大延遲，不是整條I/O耗時上限。首筆讀取差值與最大已報告非運作EXLAT只比較量級；500us／0.5／3沿既有比較門檻，不是校準雜訊、因果或故障／合規判準。各已量測分支保留基線／最慢樣本、閒置時間、差值、可得參考與比例及不確定性。

## 公開decoder偏移與UEFI長度視窗（R660–671）

公開PCI body helper在各自最低位移之上，以offset<=Length-need驗證完整body，不先加offset+need，避免int回繞。保留原null／ACS空字串拒絕形狀與真零，公開極端int反例不是正式硬體pointer會達該值的證據。

FFS校驗先驗完整基本24-byte header、非負offset與可容納的length；缺少資料、負或零長度不能產生checksum通過。仍僅校驗所供header，忽略File／State並保留24／32-byte有效算式，不是韌體認證。FV與FFS長度先比較容器剩餘視窗，避免ulong加法回繞導致重訪；無效FV保留已有prefix停止、無效FFS沿既有skip／break政策。

## UEFI一般／延伸區段與PE32 payload（R672–681）

共通延伸區段的ExtendedSize依UINT32讀取，一般／延伸共通表頭分別4／8 bytes。GUID_DEFINED與COMPRESSION各自子表頭須完整位於本區段內，不能借用後續區段；GUID的DataOffset須在完整子表頭之後且不超過size，等於size的零payload有效。DataOffset回報整份映像的真正資料位移；未知引擎／壓縮type保留原碼，只列出不解壓。

UefiFvSection.CommonHeaderSize為附加metadata，舊constructor預設4；HEADER2解析設8。PE32以該表頭扣除長度，先在ulong域驗證剩餘映像視窗，再安全轉為int及複製，不以固定4 bytes多取後續內容，也不先轉long做可能回繞的加減。合成映像與注入入口只證成各自格式／消費斷言，不是原生SPI或完整韌體驗證。

## PE宣告目錄與驅動解析錯誤（R682–692）

PE32／PE32+固定optional header分別96／112 bytes，目錄probe同時受SizeOfOptionalHeader與NumberOfRvaAndSizes限制；未宣告index不從後續bytes猜import。匯入descriptor的20 bytes同時在宣告directory與同一raw section／file內；全零五DWORD才是終止項，RVA步進與範圍比較避免uint回繞，走訪預算按descriptor計。

解析失敗不是成功取得靜態驅動結構，DriverInspection.Summary須明確ReadError／Unknown trust／nullnumeric及原因；有效PE保留原語意。64 imports與64字元名字仍是既有顯示上限，不是完整依賴清單或PE／驅動安全認證。本批未補header RVA映射、重疊section仲裁或名稱coverage。

## UEFI 頂層區段覆蓋與兩層校驗（R693–707）

UefiFvFile 的 SectionWalkStatus 預設 Unknown；解析器對已提供檔案的頂層區段提供 Complete／Stopped／RAW NotApplicable 與固定停止原因。RAW FFS 不是 RAW section，不解析其不透明 payload。正常 4-byte 對齊不算截斷；GUID／COMPRESSION 刻意不解壓、巢狀 FV 不遞迴不算語法早停。

缺明細或 coverage 未知不能支持完整數量／absence。uefi.pe.count 在 FFS 或 section 早停時 Unknown／null numeric；已見 PE 清單、Cross／Tree 的已觀察結構保留並說明覆蓋限制。Gaps 分帳 FFS 與 section 已記錄早停，Unknown 不發布完整零缺口。FV 與 FFS header checksum 分層呈現，兩者均非韌體真偽判決。固定三個合成 probe 不是對傳入映像突變，也未覆蓋 FV／FFS／section 分支。

Complete 只限已提供檔案的頂層 stream，不保證全映像 FV 掃描完整或嵌套內容已驗證。沿用原 positional constructor，不把 legacy 缺 metadata 自動升為成功；沒有新增硬體 I/O 或更改風險閘門。

FFS 容器另有 FileWalkComplete／FileStopReason，legacy 為未知；HEADER_INVALID 不等於自由空間，不恢復掃描未確認suffix。依polarity確認完整抹除尾段才標自然完成；不足基本表頭的非抹除尾段記停止，不能支持零PE或完整零缺口。共用覆蓋描述有界，為Unknown理由的512字元匯出契約保留預算。

## CPUID頻率欄位與TSC比值（R799）

Intel319433-063 Table1-3、印刷頁1-22（PDF第36頁）定義：leaf0x16 EAX／EBX／ECX各只取15:0，為回報的基準／最大／匯流排MHz，零表示該欄不支援；不能由缺基準值抹除另外兩個可用欄位，31:16保留位也不能混入MHz。這些是規格宣告，不是實際運行頻率，未用來校準其他計數器或判實測準確性。

leaf0x15是TSC／core crystal clock比值，TSC Hz＝ECX Hz × EBX/EAX；core crystal可能與reference／bus／core clock不同。來源晶振或比值缺少時不計算，不假設100MHz、型號晶振或從0x16補猜。有效極小正Hz不格式化成0.0MHz；顯示TSC量別、原始比值與回報晶振基礎，並明說非核心／BCLK實測。

目前CPU卡片把兩個受支援葉位各讀一次並分列，0x16存在不遮蔽0x15，缺值與不同量分開；欄位支援以最大基本葉界線守門。沒有新增MSR／校準／高負載，沒有逐核親和性或虛擬化誠實性認證。原CPUID快取描述元對全域OS核心的總量範圍疑點仍另待核實，不算本批已修復。


## 快取描述元摘要的發布與來源（R800）

CacheShareFact保持原公開CacheShareProbe／CacheShareRow與10鍵Collect介面。供應委派每次調用一次，最多複製65列以檢出本摘要64列預算，之後只對固定陣列驗證、排序與發布。這是發布列數／配置上界，不是委派或MoveNext的硬逾時，也不證明原生64子葉已到type0終止或逐核／封裝完整覆蓋。

明確null回報沿用NotSupported，成功空集合沿用NotApplicable；直接UnauthorizedAccessException／SecurityException／Win32 error5為InsufficientPrivilege，其餘委派與列舉例外為ReadError，不解析Message或inner、不回傳私密例外。空列、空白層級、非正容量、共享上界不在1..4096或超出列數預算一律ReadError／Unknown trust／null numeric；不靜默丟掉異常列後發布正常計數。

共享上界依Intel319433-063 Table1-3／印刷頁1-5／PDF19的leaf4 EAX[25:14]+1（12bit），不能當實體核心或目前排程群組。有效資料逐描述元保留容量、含括旗標與上界，numeric只是收到的描述元列數；供應資料標Reported／呼叫端提供者，原生預設仍Derived／當次執行處理器CPUID。沒有把同層描述元相加成整包／整機總量，也沒有宣稱供應者來源、時效、完整性或獨立驗證。

原始CPUID.RawCache的uint ECX+1／未檢容量乘積、CpuIdVerifyFacts的單描述元到全域OS總量、L1 bool含括性及原生終止／親和性仍是分開的未修範圍。本次發布有效性不等於解碼器或全拓撲已修好。公開簽章、風險開關、版號3.36及README保持原狀；沒有新增硬體存取或原生矩陣認證。


## CPUID品牌字串的界線與共同解碼（R801）

CPU卡片與CpuIdVerifyFacts品牌事實共用ReadBrandText／公開DecodeBrand(byte[])；先看最大擴充葉>=80000004h，才依序各讀一次80000002h、03h、04h。每葉EAX／EBX／ECX／EDX明確按little-endian寫入固定48bytes，不依本機BitConverter端序。三葉缺一或委派拋錯不會發布部分品牌；目前共用reader仍將例外交給原呼叫鏈處理，不新增全域錯誤分類或重試。

DecodeBrand保留既有公開簽章及可列印短輸入相容性；null或超過48bytes為既有「—」不可用標記。只解碼第一個NUL之前的可列印ASCII(20h..7Eh)，該前綴含控制／非ASCII就拒解，不用?替換；首NUL之後是未使用bytes，不當成品牌或工程樣品標記。只移除前後ASCII空格，內部空格、標點、型號與頻率原文保留。48bytes全可列印且沒有NUL仍沿既有介面顯示，不將它宣稱為已驗證NULL終止的標準payload。

依Intel319433-063 The Processor Brand String Method，印刷1-49至1-51／PDF63至65，各葉16個ASCII、組合字串NULL終止；Table1-8的實際暫存器作為獨立literal fixture。採用可列印限制是本工具顯示／驗機政策，非宣稱所有ASCII控制字元在原廠均有相同規定。品牌含頻率只是宣告文字，不是目前時脈量測，本批不解析新頻率數字或更改工程樣品規則。

驗機只在共用解碼得到可用品牌時發布CpuBrandString；缺葉、空字串或畸形bytes不把「—」當品牌，依既有RequiredFacts讓R-CPU-02為Unread。原有FactSource.Cpuid／Native標示不改，也不因此認證虛擬層的品牌真實性、逐核一致或供應商身份。快取原始幾何溢位與全域總量範圍仍未修，不以品牌修復補算其完成。


## CPUID功能位元與葉／子葉界線（R802）

CPU卡片的既有FeatureTable與Features公開形狀保持；AMX-BF16／AVX-512FP16／AMX-TILE／AMX-INT8依Intel319433-063 Table1-3（PDF24／印刷1-10）讀7.0 EDX22..25。7.1 EAX5是不同的AVX-512BF16，保留AMX名稱並另列正確的AVX功能，不用重複別名湊數。7.1 EAX23是AVX_IFMA，24..25保留，本表不再由這些位元誤報舊AMX／FP16名稱。

MOVDIRI／MOVDIR64B為7.0 ECX27／28，ECX26不是MOVDIRI；LZCNT為80000001h ECX5，ECX4不是其證據。位置依同表PDF23、25、48（印刷1-9、1-11、1-34），不是依當前主機的功能清單反推。既有名稱與其他映射保留；本批沒有擴大成全表架構審計。

正式建構路徑共用ReadFeatureChips：先驗最大基本／擴充葉，負表值-1還原80000001h；只在7.0 EAX最大子葉允許時讀7.1（PDF22／印刷1-8）。每次收集的每個葉／子葉最多讀一次，同一組位元及來源標籤來自同一暫存器回報；不代表有逐核親和性、整機／封裝覆蓋、OS已啟用AVX／AMX狀態或指令可執行性認證。沒有新增XGETBV、硬體寫入或全域例外吞噬；讀取失敗交原鏈路，不發布成功的部分集合。


## XSAVE啟用大小、元件界線與原始高位（R803）

Intel319433-063 Table1-5／PDF53／印刷1-39以CPUID1 ECX26宣告XSAVE／XCR0；OSXSAVE是ECX27的不同狀態。本庫CPU卡片共用ReadXSaveRows，先驗最大基本葉>=0Dh及XSAVE能力，再各讀D.0／D.1一次。沒有XSAVE不查D；沒有OSXSAVE不妨礙唯讀CPUID能力列舉，不執行XGETBV或推論目前OS可執行AVX／AMX。

Table1-3／PDF29..30／印刷1-15..16：D.1 EBX是啟用狀態的壓縮格式大小；XSAVES為1時範圍XCR0／IA32_XSS，僅XSAVEC為1時只XCR0，兩者都0就未宣告可用，非零EBX僅留原值。不是全部支援狀態大小，也不是量測OS的配置。D.n ECX1的64-byte對齊只適用壓縮格式；監督者描述元保留大小，不顯示EBX標準格式位移。

本版仍按PDF61／印刷1-47的偽碼使用2..62元件預算，公開DecodeXSaveComponent同樣拒絕預算外索引，不把D.0／D.1或負值當元件描述元。零大小跳過但不終止後續已宣告元件，XCR0有效上半字及低32位IA32_XSS合併後各子葉最多一次。這是本版範圍政策，不宣稱新架構永遠不會定義63。

同一Table1-3的通用有效性註腳寫到32..63及D.1EDX，但D.1EDX又標保留，與2..62偽碼有差異。本批撤回「63／高XSS漏列必然是產品bug」的假說：XCR0位63與D.1非零EDX保留原始回報，顯示未作支援判定，不擴大原生查詢或列正常支援元件。原三參數DecodeXSaveExtras保留，新增四參數供正式collector傳遞原EDX。此差異須後續依適用架構／勘誤再裁定，不由測試合成值充當實機支援。


## Invariant TSC宣告與時間源適用性（R804）

Intel319433-063 Table1-3／PDF49／印刷1-35只定義80000007h EDX8的Invariant TSC宣告，不能由1認證跨核心同步、頻率換算或所有量測精度；0是未宣告，不保證TSC當下必然變速。Microsoft Acquiring high-resolution time stamps的Windows7+與FAQ說明：TSC不適用時Windows可為QPC選平台時間源；Invariant TSC仍可能有跨處理器同步或虛擬化遷移條件。不得由這個位元一概否定Stopwatch／QPC計時。

CPUdecoder、PlatformTrust的該列／結尾及TimerFoundation的該列共用PlatformTrustDecoder.DescribeInvariantTsc(bool?)：true是CPUID自述且精度未驗，false是未宣告且不裁決QPC，null是未取得可用宣告，不把缺葉或讀錯當位0。Timer／Trust使用既有FinalInventoryFactsService的最大擴充葉守門nullable reader，無新硬體種類／重試；原bool helper維持相容，未取得仍false但內部畫面已改用nullable。

本批沒有測漂移、睡眠、跨核時鐘或校準頻率，ordinal182／233不能因宣告文字修正算三源量證據完成。TimerFoundation的registry→QPC實際來源推論與PlatformTrust其他hypervisor／MSR原生結論尚未在本批修復，不能把共用TSC文字修正解讀成整頁可信度認證。

## QPC 計數頻率與設定證據（R805）

TimerFoundation 的正式 Collect 使用 ReadQpcRows，保留 QueryPerformanceFrequency 成功且正值的計數頻率；失敗、非正值或讀取例外顯示不可用，沒有替代頻率。這是 Windows 回報的 counts/second，不一定是底層硬體振盪器頻率，也不是量測精度認證。Windows XP 以後有效 API 參數預期成功；失敗分支是防禦性驗證，不宣稱已在真機觀察到 API 契約失效。

既有 kernel 登錄路徑的 useplatformclock／useplatformtick 各讀一次；缺值、非 DWORD、拒絕與讀取失敗分開，真正的 DWORD 0 保留，帶符號 int 以原 32 位元無符號值顯示。這兩個登錄值沒有核對 BCD 或生效的開機設定，不能認定實際 QPC 時間源。Microsoft BCDEdit /set 文件的 useplatformclock 要求平台計數器，沒有指定一定為 HPET；useplatformtick 禁止合成計時器，沒有指定 PM timer，更不能由它判定 QPC 硬體。兩選項均列為除錯用途，本頁不據此給調校／移除建議。

來源列一律明示實際來源未核實；設定與 QPC 頻率都不能認證精度、跨核同步或所有量測適用性。未新增 BCD 查詢、registry／BCD 寫入、頻率校準或硬體命令。原 TimerFoundationRow／公開 API、QPC 列鍵及其他計時器／CPUID 讀取種類保留；頁面摘要與英文同步移除已能辨識硬體、要求來源或精度的過度宣稱。固定 ordinal232／233 仍缺實測 TSC 交叉、漂移與睡眠證據，不計新增 U 完成。

## CPUID leaf4 算式與表示範圍（R806）

Intel319433-063 Table1-3／PDF19／印刷1-5的ECX31:0是集合數減一；EBX的行長／分割／關聯也分別加一。正式共用DecodeCacheGeometry先以ulong計算ECX+1，能保留4294967296個集合；以UInt128計算容量，四個最大合法欄位的算術乘積為18446744073709551616（2^64）位元組。這是欄位數學上界，不宣稱任何實際CPU具備如此容量。

CPU畫面保留完整集合數及寬容量，容量單位的既有小數格式仍是顯示四捨五入。公開RawCache八個uint positional欄位、建構／解構形狀保留；DecodeCacheRaw無法表示2^32集合時拋OverflowException，不把它改成0或null終止。RawCache.CapacityBytes及ToRow的舊long投影也檢查溢位，不讓外部建構的大值回繞成負數或貌似正常的正數。一般可表示資料沿用原行為。

AdvancedSupplement快取摘要與LatencyCurve正式讀取都改用同一寬幾何。既有摘要／延遲模型容量為long，窄化明確檢查：摘要由原錯誤鏈回ReadError／null numeric，延遲比較丟棄整批宣稱，曲線原流程仍可在沒有CPUID宣稱下運行；不發布部分正常容量當完整結果。type0仍是終止，兩消費者維持原64子葉預算。

本批不驗逐核親和性、64預算內是否遇終止、AMD葉選擇、L1含括性或整機／封裝總量。CpuIdVerifyFacts的局部描述元乘全域核心數推總量仍待另批，不能由這個算式修正認證它。固定ordinal205／341／342原ID不重編，不把純算式邊界通過計為完成共享域圖或硬體矩陣。

## 驗機快取的範圍與來源（R807）

CpuIdVerifyFacts 的正式 Collect 接入 ReadCacheVerificationFacts。leaf4 的每個 L2／L3 描述元分別保留原始四暫存器、子葉、精確容量／集合數與共享 ID 上界，重用 R806 的 ulong／UInt128 幾何。沿用原 16 子葉預算，達預算未見 type0、未識別型別／層級、讀取失敗與先前部分觀察都有明確文字；未觀察到某層不轉成全機零容量。最大基本葉守門未允許的 leaf4／leaf7 不查詢。

未固定執行緒親和性，連續呼叫也未必來自同一邏輯處理器；沒有核對逐核、封裝、共享域或不同快取實例。CpuL3Bytes／CpuL2TotalBytes 保留既有 ID，以 null numeric 明示整機總量未核實，不覆蓋先前同層描述元，不求和或乘上全域 Windows 核心數。原始容量即使為2^64也只在文字證據中精確保留，無 signed-long 窄化。

Windows 核心數獨立於快取成功發布，標 Source.Derived／Trust.Derived 與 GetLogicalProcessorInformationEx(RelationAll) 核心關係計數；模型缺失、未 Loaded 或無正核心數維持 null。它是 OS 回報，不冒稱 CPUID、WMI 或新完成的共享域映射。混合架構宣告缺葉或讀錯也保持 null，與成功讀得 bit0 分開。

R-CPU-03 不再用 L3=0 或 L2總量%核心數做異常／相符判定。既有 scalar facts 不含完整域圖或特定型號的預期容量，即使提供有限正常數值也不足以驗機，故保留四項證據並回 Unread／Neutral。缺 numeric、非有限或畸形輸入不直接解參考／轉 long，也不默認0。既有五組 synthetic 測試保留相同數值，按此定義更正為 Unread，另有舊公開規則15例負控制證實原例外與過度判定。

依據為 Intel319433-063 Table1-3 PDF19（共享欄是addressable-ID上界）與 MicrosoftDocs GLPIEx／CACHE_RELATIONSHIP 官方原始碼（核心、快取、封裝／group affinity 分別描述）。不新增親和性、CPUID葉種類、硬體寫入或機型資料庫；不宣稱 Windows ABI、AMD選葉、完整逐核列舉或真機驗收完成。原1000 ID與ordinal保留，新增U完成宣稱0。R806之前的全機快取待修文字以本段限定修正為準，其餘未解範圍仍保留。

## 快取讀取的最大葉與終止（R808）

LatencyCurveService 的原生快取讀取器在呼叫 leaf4 前先讀一次 CPUID0 EAX 最大基本葉；共用 internal 守門在 max<4 時不呼叫描述元委派。既有 internal 純reader形狀保留，供明確已允許leaf4的輸入解讀與既有測試；正式native入口使用帶max的守門。這是新增本路徑一次既有CPUID0查詢，不是發明新硬體協定。

Latency 與 AdvancedSupplement 的64子葉迴圈只有在預算內觀察到type0，才返回已觀察的清單。原64次呼叫上限不增加；因此本路徑可資格化最多63筆描述元加一筆終止。未見終止、型別4..31或level0不能當完整正常回報；Advanced沿既有ReadError／null numeric，Latency丟棄整批宣稱，仍可單獨呈現曲線推導邊界。部分讀取失敗或long窄化溢位的原行為保留。

64是本庫的呼叫預算，並非規範對硬體快取實例數的上限。公開CacheShareProbe的caller-supplied清單仍維持0／64／65等既有發布契約，本批沒有拒絕已提供的64筆有效清單。新guard／終止回歸為managed注入證據，未執行真native量測或高負載。完成本次呼叫序列也不證明逐核／封裝／整機覆蓋，未固定親和性或新增AMD選葉；CPU卡片自己的16子葉迴圈仍另待核實。原ID／ordinal不重編，新增U完成宣稱0。

## Hypervisor宣告與原生讀值界線（R809）

PlatformTrust與Firmware兩個現有入口共用同一個有界CPUIDreader：非x86不讀，先查最大基本葉再讀leaf1，僅在ECX31=1時讀一次40000000h。存在宣告、未宣告與缺葉／失敗分開；簽章失敗保留已讀到的存在位。原始最大葉／ECX及簽章四暫存器保留為診斷證據，不以不可列印字元或ASCII替換字元發布廠商。

CPUID存在位與Win32_DeviceGuard的VBS0／1／2／未知各自陳列；VBS2與存在位0同時出現時明列來源不一致，不推定原因。廠商簽章僅供診斷，不證明介面相容性、根分割區／客體角色或啟動原因。未宣告不認證裸機；宣告存在也不一概判所有MSR、PMU、TSC失真。逐項讀值仍需核對實際來源／介面及量測條件。InvariantTSC沿R804的三態與未認證同步／換算／精度界線。

依Microsoft TLFS Feature and Interface Discovery（僅限符合該規格的x64介面）及Win32_DeviceGuard VirtualizationBasedSecurityStatus定義。原公開bool Verdict兩個overload保留，新增nullable宣告；原簽章名稱對照仍只用於顯示。此批是純解碼與共用reader注入驗證，不是VBS／WMI／MSR原生採集或主客矩陣認證；DeviceGuard陣列／未知旗標及其他虛擬化頁面的既有推論另待查核。

## CPU卡片的leaf4部分列舉（R810）

CPU卡片維持原64次子葉查詢預算，驗機服務另維持16次；較早交接稱CPU卡片16次是文字誤記，不是本輪更改預算。type0是終止，type4..31與level0為未識別幾何；canonical解碼／舊RawCache顯示投影明確拒絕，保留合法1..3與level1..7及寬算式。

正式建構路徑接同一個可注入的有界reader，最大基本葉小於4時不讀；觀察到終止、無支援葉、例外、無效描述元與預算用盡分開顯示。有效的先前列保留為部分證據，卡片緊接表頭顯示狀態；無效列不解成正常幾何，四暫存器另留於狀態。讀取例外只列型別，不回顯任意訊息；不因快取讀錯中斷其後卡片欄位的初始化。

CPUID容量為來源宣告經幾何算式推導，不是實測容量；即使本次看到終止，也只代表本次查詢序列，未固定親和性、未建立跨核心／封裝共享域，不宣稱整機快取總量。AMD專屬葉選擇、完整共享域及其他leaf的建構失敗隔離仍待核；L1含括性的原顯示不變，這次沒有新證據支持把它當bug。

## PlatformTrust欄位有效性（R811）

Win32_DeviceGuard服務／屬性陣列在PlatformTrust入口保留null＝未知、空清單／[0]＝已知無服務。只接受單維整數陣列與uint32範圍，任一負值／缺元素／非整數／越界即整欄未知，不部分刪除或代成零。收到的有效陣列複製後使用，不持有提供者可變buffer。服務碼6為核心堆疊保護稽核、7為Hypervisor-Enforced Paging Translation，依本機Windows隨附MOF／MFL對帳；這是既有CPU讀值資格頁修正，不宣稱新安全能力驗收。

SYSTEM_CODEINTEGRITY_INFORMATION為Length／CodeIntegrityOptions兩個ULONG、8bytes；PlatformTrust先填Length，僅NTSTATUS成功、returnLength恰8且回讀Length恰8才解碼選項，其他情況明列不推測。恰8是目前固定buffer可驗的契約，新版較大結構不當成現版正常資料。既有已知旗標與未識別mask並列，只有原始Options為0才稱未啟用；未知位元不猜語意、不吞成零。查詢例外只顯示型別，不回顯任意私有訊息。BackendEnvironment的另一路讀取、DeviceGuard逐欄scalar型別與生命週期等尚未由本批核實。

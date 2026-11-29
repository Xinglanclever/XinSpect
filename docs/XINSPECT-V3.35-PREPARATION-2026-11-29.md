# XinSpect v3.35 本機準備與接續紀錄

日期：2026-11-29（Asia/Singapore）。倉庫：`C:\Users\Administrator\XinSpect`。版本 3.35／ULTIMA XXXV 已完成封裝、驗證並公開發布；正式回執及精確範圍見下節。

## 發布收口：TUI 真實結果與 v3.35（2026-11-29 23:45 +0800）

GitHub Release **462316813 已公開發布**：https://github.com/Xinglanclever/XinSpect/releases/tag/v3.35，遠端 latest 已核對。程式碼提交及 v3.35 標籤為 `7d2fbde4d01720b19a5ce7de689e67b95ce15c94`。正式下載恰為 **12 件**，逐件檔名、大小、GitHub SHA-256 digest 與本機封裝一致；公開下載的 SHA256SUMS.txt 內容亦一致。正式標籤保持不變，後續 main 僅另補交接文件。

- 一般命令預設擷取真正結果，修正 usb、pcie、drivers、net 等只出現「到 CLI 看完整輸出」提示的共用根因；結果頁支援捲動、首尾及直接輸入下一條命令。
- TUI 過寬表格改完整欄位換行，保留名稱、位置、狀態及判定；原命令筆數上限仍依各自提示。緩衝上限仍為 1 MiB，超出時明示省略較早內容。
- 互動命令維持原終端方式並 tee 保存輸出；儀表板只保留最後一幀，Ctrl+C 停止後返回會話。英文儀表板與 USB／PCIe 已知產品文案補譯，硬體／OS 原始名稱及未知 provider 資料不改寫。
- 終端產品顯示為 **CLI+TUI**，四種 EXE basename 維持相容；TUI 明確標示仍在測試階段，不保證完整或完善。中文部署器為獨立 `XinSpectDeploy-zh-TW.exe`，不是 ZIP。

驗證分帳：`Tests/TestResults/v335-output-full.trx` 實際 **10,166/10,166**，0 失敗／略過、runner 5 分 39 秒；2,218 份來源／文件／DLL 封存零漂移，testExit、freezeExit 皆 0。其後僅追加儀表板顯示英文補正，透過出貨 EXE 實測，未宣稱重新完整回歸。封裝後定向 `v335-output-postpackage.trx` **216/216**；本機最終 12 件雜湊重查一致，兩官方 generator checks 通過。

真實 ConPTY：主版 USB 9 ports、PCIe 21 links、drivers 及 net 顯示實際結果；主版 dash Ctrl+C 返回且僅保留最後畫面，英文 dash 可見內容無 CJK。主版與 Legacy 另驗 help／book 選擇、Tab、結果首尾、F6 三語及 CLI／TUI 往返，程序 exit 0。Legacy 未另做 dashboard Ctrl+C 實跑；本機結果不代表所有硬體矩陣。證據 `obj/v335-output-main-pty.json`、`v335-shipped-main-pty.json`、`v335-shipped-legacy-pty.json`。

上傳第一次因 TLS／連線重設失敗，原紀錄保留。沿用已驗分段，將其餘分為 2 MiB、四路續傳；全部 69 段核對後由 GitHub runner 還原原始 EXE 並驗證 12 件，再由本機核對後公開。中繼分段已清除，公開下載仍是獨立原始產品檔。收據：`obj/v335-local-final-verification.json`、`v335-runner-receipt.json`、`v335-published-receipt.json`、`v335-public-verification.json`、`v335-release-verify.log`。

**Drive 未同步：G: 沒有掛載，鏡像腳本已嘗試並回報失敗，不能宣稱雲端鏡像已更新。** 全面審查的剩餘項目維持文末清單，百科仍為原始中文正文，底層在途 I/O 不保證能取消。不再核對說明書字數。以下各節保留為其當時的歷史階段紀錄，以本節為目前發布狀態。

## 發布前補正：中文部署器檔名與詳細介紹

本次 GitHub 草稿 Release 為 `462316813`。直接上傳 `XinSpect部署器.exe` 實際收到名稱衝突 422，故遠端中文部署器採用 `XinSpectDeploy-zh-TW.exe`，並加上中文資產標籤；仍為獨立 EXE。Install 入口共用檔名判斷，支援此 ASCII 名稱及原有中文別名，預設繁中／K 切簡中維持原行為。兩個部署器重新編譯為 65,024 bytes，出貨 EXE 的新舊名稱、大小寫、不誤判英文、進度／速度／ETA、完整／中斷／無長度下載檢查均通過，紀錄於 `obj/v335-deployer-ascii-alias-build.log`。

`Tests/TestResults/v335-release-alias-target.trx` 實跑發布／文件／版本守門 37/37、0 失敗／略過；兩個官方文件 generator checks 通過。主體沿用下節已完成的 10,166 項全套，不將追加守門描述成重新完整回歸。三語 README、鏡像資產映射、發版清單及獨立百科連結同步改為 ASCII 下載名稱，保留醒目的中文說明。

使用者要求更詳細的發布介紹，已整理七節繁中說明於 `obj/v335-release-notes.md`，含 CLI／TUI 往返、快捷鍵、三語命令、桌面紀年、徽章、可靠性邊界、下載檔用途及驗證範圍。百科中文正文、底層 I/O 取消及其他審查待辦均如實標明。Drive 的 G: 掛載仍不存在，本輪不能宣稱已同步。GitHub 完整上傳及公開狀態須以後續遠端驗證收據為準。

## 最新狀態：徽章對比、TUI 操作及發版準備

2026-11-29 使用者要求「搞完上傳」，已恢復本輪 v3.35 發布授權。下方 tui13 等紀錄均為當時證據。

- 徽章圖鑑固定使用深色卡片，原本在 Swiss／Light 繼承全域黑色墨水，導致型號與關閉鍵難讀。視窗內限定淺色主／次文字，關閉鍵明確繼承按鈕前景；未修改全域主題。ThemeSwitchTests 實際呈現 Swiss、SwissDark、Light、Dark、ExtremeEdition，驗證文字對比至少 4.5:1；五張圖保留於 `obj/v335-tui14-gallery/`。
- help、book、pages 可選擇；help 項目開啟用法，不會直接採集。百科支援部→節、Esc 上層及左右相鄰章節，附錄 A／F-2 等使用真正識別碼。選單、F1 及結果頁都有底部命令列和操作提示。
- Tab 第一鍵立即補全，可循環命令及 help／book／lang／page／safety 常用參數；Shift+Tab 反向；保留歷史草稿、普通 k 與 Unicode 游標。TUI 瀏覽使用 F6 切語言；CLI／空輸入器使用 F6 或 Alt+K。
- 命令用法頁補齊英文投影；F6 亦重新呈現已開啟的 help／book 正文。只呼叫離線呈現函式，不重播 executor。百科正文仍為原始中文參考，不宣稱已有英文版百科。
- `v335-tui15-target.trx` 111/111 通過；主版及 Legacy 隔離建置各 0 錯誤、7 個 CS0162 警告。`obj/v335-tui15-pty.json` 保存兩版真實 ConPTY 的補全、選擇說明、百科導航、F6 三語更新及 CLI／TUI 往返，兩版 exit 0；這些操作未重跑硬體採集或寫入。
- `Tests/TestResults/v335-tui15-full-final.trx` 完整回歸 **10,166/10,166**、0 失敗／略過、runner 5 分 17 秒。`obj/v335-tui15-full-final-exit.json` 的 testExit、freezeExit 均 0，1,938 份來源／文件／DLL 雜湊零漂移。此輪 freeze 完成後才升版與更新本節；發版組態另存新證據，不覆寫原封存。
- 來源方法統計為 7,585 Fact（含 7 FsCheck Property）＋559 Theory＝8,144 方法；737 服務／1,802 C#／762 頂層測試檔。基線依上述真正全套結果更新為 10,166，並非由方法數推算。

本次只發布已完成、已驗證的修正；全面審查的其他待辦仍保留於文末，沒有改寫成「全數已修」。既有失敗、舊預覽與使用者程式保留。不核對說明書字數。

## 最新接續收口：同一 CLI／TUI 三語與採集疊畫（2026-11-29 17:27 後）

本節為最新狀態，下方 tui10 等紀錄與失敗證據保留為當時結果。最終為 tui13／lang15 隔離建置；產品版本仍 3.34，沒有提交、推送或發布 v3.35。

- **同一程式三語循環**：繁體中文 → 簡體中文 → English → 繁體中文。CLI／共用輸入器空提示符按 Alt+K；TUI 瀏覽選單按 K；`lang zh-T | zh-S | en` 可直接指定。普通 k／K、Ctrl+Alt 與有文字的提示符不會誤切語言。底列顯示當前語言，指令書、F1、lang 文案一致；executor、快取、歷史及設定共用。
- **spinner 根因**：原本先在 CPU 波形行寫下一拍再上移，hasScope 每拍重設卻只每三拍取樣，Stop 又無條件上移。改為保留一欄餘量的固定單行，寬版可帶真實 CPU 負載與取樣軌跡，缺值不造波形，Legacy 不畫第二行。取樣在繪圖鎖外執行；Stop 先撤銷該 animation 的繪製權，遲到取樣不能覆寫結果／下一次 spinner，CTS 在工作確實離開後釋放。首次顯示真實的「採集全機硬體快照」，不再隨機假裝正在展開某硬體階段；失敗不顯示 100%。
- **英文 net**：正式 DomainReport 在裝飾／裁切前翻標題、欄名、已識別的產品摘要與註腳。19 組注入 producer 涵蓋 DNS、SMB、Wi-Fi、卸載、憑證、藍牙、USB、EDID、路由與周邊。只有已辨識的產品摘要走遞迴翻譯；裝置身份、未知 provider 值、路徑與 JSON／SARIF 不走此摘要投影。原 HardwareFact 不因顯示語言改寫。

### 最終證據

- `Tests/TestResults/v335-tui13-target3.trx`：**91/91**。包含三語循環、普通 k、1–200 欄、長 CJK label、取樣有／無／NaN、Legacy、停止／重開／遲到取樣、失敗不可冒稱成功、中文路徑保留及正式 DomainReport 接線。
- `Tests/TestResults/v335-tui13-full-final.trx`：**10,127/10,127**，0 失敗／略過，runner 5 分 5 秒；TRX 17:21:41–17:26:48（+08:00）。`obj/v335-tui13-full-final-exit.json` testExit=0／freezeExit=0；`obj/v335-full-tui13-final-freeze-before.json`、`after.json` 核對 **1,932 份，drift=[]**。交接在封存後回填，沒有覆寫封存。
- 主版／Legacy tui13 建置均 0 錯誤，各 9 個既有 CS0162 警告，輸出 `XinSpectCli/obj/_verify-v335-tui13/`，沒有覆蓋使用者正在用的舊輸出。
- `obj/v335-spinner-old-negative.json` 對照最終 `v335-spinner-main13-positive.json`／`legacy13-positive.json`：真 TTY、80 欄、真 PerformanceCounter 取樣；舊版上移 5 次，新兩版均 0。成功／失敗輸出與停止後無遲到幀通過。這是受控動畫生命週期，不是完整硬體採集。
- `obj/v335-tui13-main-pty.json`：最終 TUI 真正執行 net，**51.60 秒、exit 0**，產生 **2,065 筆快取／138 把網路鍵**；英文擷取完整且可見漢字數 0（本機這次資料範圍，不是所有 provider／命令的保證）。CLI Alt+K 輪替繁／簡／英後，各次 net 命中同批快取、沒有 spinner；TUI 再次進入三語均顯示 2,065，普通 keys 正常，測試程序退出 0。
- 最終相容版動畫綁定 tui13；相容版完整 K／Alt+K 三語、lang、keys、F1、CLI／TUI 往返於 `obj/v335-tui12-legacy-pty.json` 已實跑，相關循環接線之後未改；不要稱為 tui13 相容版完整硬體驗收。
- `obj/v335-tui13-catalog.json`：50 個英文命令預覽 missing=[]。兩官方 generator --check 皆 0；統整及 6 份 binary SHA-256 見 `obj/v335-tui13-verification-summary.json`。

### 失敗保留與範圍

保留 tui11-target1 的舊隨機 phase literal 守門失敗、tui12-target1 的服務行數附錄落後，以及 tui13-target2 的 VMQ「未提供」漏譯；後兩者由官方 generator／字典修正。尤其 `obj/v335-tui12-main-pty.json` 保留**單測綠但 net 沒接翻譯函式**的正式入口失敗；後續只改正確 DomainReport 範圍、加入接線守門，再以最終真 net 重驗。tui11／tui12 的中間 full 僅屬當時來源，不代替最終 tui13 full。

不冒稱採集已加速：net 首次仍走共用全機採集，之後走快取。本輪未新增「取消在途硬體 I/O 並返回選單」；spinner 的 Ctrl+C 指結束程式，Enter／Esc／F2 返回是在命令完成後驗證。原六態、風險開關與硬體讀取閘門維持契約。

來源統計：737 服務／1,802 C#／762 頂層測試檔；**7,580 Fact（含 7 FsCheck Property）＋554 Theory＝8,134 方法**。本輪新增兩個 spinner Fact；v3.34 發布 baseline 仍 10,042，不把案例數當功能完成率。

已開啟 **XinSpect CLI + TUI - Three-language Preview**，預設 zh-S，tui13 PID 43744、responding=true；收據與 exe SHA 見 `obj/v335-tui13-preview-launch.json`。舊 tui10 視窗保留，不會自動取得新程式碼。全面審查、部署器及中國加速待辦依下文接續。

## 最新接續收口：四頁語言、TSOD 與可操作 TUI（2026-11-29 16:29 後）

本節取代下方舊批次的「目前」統計與驗證狀態；舊結果仍為當時紀錄，沒有覆寫或刪除。最新完整測試為 `Tests/TestResults/v335-tui10-full-final.trx`，**10,125/10,125 通過，0 失敗／略過**，runner 4 分 58 秒；TRX 起訖 16:24:37–16:29:37（+08:00）。`obj/v335-tui10-full-final-exit.json` 的 testExit、freezeExit 均 0；`obj/v335-full-tui10-final-freeze-before.json`、`after.json` 核對 1,932 份來源／文件／DLL，drift=[]。本交接的收尾在封存完成後更新，不覆寫該封存。彙總見 `obj/v335-tui10-verification-summary.json`。

### 四頁語言與排版

- 補齊 `ScenesView`、`FirmwareSecurityView`、`HistoryView`、`CpuView` 的產品顯示字串與動態投影。`ProductTextConverter` 採明確 opt-in：Known 保留未知 provider 原值，Composite 分段翻譯；Profile／DeepAccess 保留持久化原文。
- WPF 語言更新保留 BindingExpression；避免 inline Run 更新重入造成 FailFast。遇到 ProductTextConverter 的繫結只保留監看，不再二次簡轉，以 canonical 原文的一次轉換驗證；不恢復會破壞原始路徑的全域轉換。
- CPU 拓撲、快取與 feature chips 已接翻譯，FieldRow 支援換行。History 頂部改 WrapPanel，日期與聚合說明分列，避免窄版覆蓋。
- `obj/v335-language4-visual12/result.json`：正式 XAML、離線合成資料；760／980／1220 寬，English→Simplified→Traditional→English，共 **48 個案例、missing=[]**，另存 4 張 760 寬 CPU 拓撲細節圖，共 52 PNG。原繫結逐一保留；實看窄版歷史頁及英／簡 CPU 拓撲。綁定 DLL SHA-256 為 `6328E649826B8160A895F63950FA5B9BC53C2E6829E1878FE0562E9F3CFE3194`。這不是全產品、全主題或硬體實讀驗收。

### TSOD 目錄邊界

既有 full 的 `smbus.tsod.0x1b` 未登錄失敗已修。`TsodSurveyor` 將 0x18–0x1F 的 8 個允許位址列成靜態常數，由同一 AddressKeys 產生正式鍵；FactKeyCatalog 補登這 8 鍵。沒有擴大讀取範圍或改讀取／失敗路徑，沒有新增動態家族。擴充原有 Fact，以 producer 及全 8 位址合成回應驗證；`v335-tsod-ui-target3.trx` 119/119。靜態鍵 1,216→1,224，162 域／72 家族不變；單鍵／≤3／≥20 鍵域改為 33／67／12。三語 README、百科及兩官方 generators 已同步。原負控制與中途 domain 摘要失敗均保留。

### CLI／TUI 真實互動

- 保留同一 Console、executor、session、風險設定與歷史。TUI 有分類、搜尋、用法預覽、最近命令、共用輸入器及結果捲頁；紅白黑灰配色，窄版自動降階。1 MiB 有界 capture，live／硬體命令保留原終端 scrollback。搜尋不會執行命令，exact command head 優先。
- 真 ConPTY 抓到 `keys` 首字母 k 被語言快捷鍵吃掉，實際變 `eys`。編輯器改為**空提示符 Alt+K**，普通 k／K 可輸入；Ctrl+Alt／Shift+Alt 不會誤觸。TUI 瀏覽選單仍用 K 切語言。同步 lang 文案及底列；底列縮短，避免 80 欄截斷。
- 捲到 keys 結果末頁才發現英文統計句仍是中文，已改為三語 KeyCatalogSummary；沒有改機器格式、事實鍵名或 provider 原文。既有測試增加快捷鍵與三語計數行為斷言，未增測試方法。`v335-tui10-language-target.trx` **72/72**。
- 主版／Legacy fresh build 均 0 錯誤，各 10 個既有 CS0162 警告。使用 `XinSpectCli/obj/_verify-v335-tui10/` 隔離輸出；Legacy 重用已建的專案參考，避免 WPF shared incremental 缺 BAML。
- `obj/v335-tui10-final-pty.json`：主版、Legacy **各 23 步**真 ConPTY，驗 F1、搜尋不執行、ver、最近命令重播、Tab 編輯器、keys／大寫 KEYS、PgDn／End／Home、Alt+K 雙向、F2 與 tui／:cli 往返及 exit 0；兩版各 14 項彙總斷言為 true，附原始輸出與 6 份 binary SHA-256。只跑離線 ver／keys／lang，未採集硬體或跑負載。
- Legacy 返回 CLI 僅有最小 `>`，第一次期待 READY 橫幅的檢查過嚴；接續 KEYS 與 lang 確認已在 CLI，沒有重播按鍵。彙總先移除 ANSI 再核對可見文字，保留原始輸出及檢查診斷。
- `obj/v335-tui10-simplified-pty.json` 補驗簡中啟動、選單 K 雙向、keys 末頁簡中字串與正常退出；第一次 K 的輸出較晚到，以唯讀 poll 確認，沒有重送。
- `obj/v335-tui10-catalog.json`：實際 built CommandBook 的全部 50 命令，150×42 英文預覽 missing=[]。兩官方 generator --check 均退出 0，記於 tui10-readme-check／tui10-html-check 日誌。
- 原 `v335-lang4-full-final.trx` 的 TSOD 失敗、tui8 的 keys→eys、tui9 的英文統計漏翻及 Legacy 初次 BAML 建置失敗均保留。lang11／lang12 的全綠只支持各自當時來源；最後上述 tui10 full 才涵蓋最終快捷鍵與計數句修正。

最新來源統計：737 服務／1,802 C#／762 頂層測試檔，7,578 Fact（含 7 FsCheck Property）＋554 Theory＝8,132 方法；v3.34 發布 baseline 仍為 10,042。方法數、執行期案例數與功能完成率分開，不核對說明書字數。

已用 Windows Terminal 啟動本輪簡中 TUI 預覽（`obj/v335-tui10-preview-launch.json`）；另啟動 lang12 隔離 GUI 預覽（`obj/v335-gui12-preview-launch.json`）。啟動前確認 SimplifiedChinese=true／IsEnglish=false。原 publish-3.34 程序保留；預覽版版本字樣仍為 3.34，不能冒稱 v3.35 已發布。當前全面審查、部署器與中國加速的未完項目仍按文末待辦接續。

## CLI／TUI 決定與實作

採同一支 Console 執行檔、同一個命令執行器與 session，保留同一份事實快取、命令歷史、語言與安全設定。TUI 是選單與鍵盤操作的呈現層。

| 操作 | 行為 |
|---|---|
| CLI 輸入 `tui`，或啟動參數 `--tui` | 進入 TUI |
| CLI 空提示符按 F2 | 進入 TUI |
| CLI／共用編輯器空提示符按 Alt+K | 繁中 → 簡中 → English → 繁中，普通 k／K 仍可輸入 |
| TUI 瀏覽選單按 K | 繁中 → 簡中 → English → 繁中 |
| TUI 方向鍵、PageUp／PageDown、Home／End | 選擇命令 |
| TUI Enter | 執行；需要參數的命令先進入輸入器 |
| TUI Tab 或 `:` | 使用原 CLI 輸入器、補全及歷史 |
| TUI 選單 F2／Esc，或輸入命令 `cli` | 返回 CLI，保留 session |
| 命令結果 Enter／Esc | 返回 TUI 選單 |
| 命令結果 F2 | 返回 CLI |
| `exit` | 結束程式 |

互動終端才啟用 TUI；管線維持既有 CLI 行為。離開選單時由 finally 還原游標、Ctrl+C 與替代畫面狀態。選單不另建一份採集或寫入邏輯。

## 本輪語言與畫面修正

- 效能天花板、算力圖、工具箱及作業系統分析改走產品顯示投影；補動態數值、來源註解、負載窗、歷史、失敗、能量驗證及判決文案。原始證據、自訂工具名稱與來源資料保留。
- 英語標題顯示 XinSpect；簡中使用 OpenCC 與產品詞組。四頁反覆切換語言時保留原 BindingExpression。
- 英語紀年使用 CE／Gregorian、Julian／Russian OS、Hebrew Anno Mundi、Byzantine Anno Mundi、Ussher Chronology，保留 Doraemon 趣味紀年。歷史設定值 0–4 不重新編號。希伯來曆以 civil day 顯示，未實作依所在地日落換日。
- 紀年清單替換曾使索引仍在但實際選取項目消失。改用目前語言的名稱選取、穩定清單及清單更新後的顯示同步；不以切換語言覆寫原有紀年偏好。回歸載入 MainWindow 的正式 ComboBox XAML，使用未執行建構式的 MainViewModel，只驗證顯示邏輯，不啟動硬體。
- 狀態列按 ` ・ ` 逐段翻譯，避免通用秒數模板把先前產品文案當成不透明參數，殘留「啟動耗時」或繁體中文。
- 980 寬英文負載表的六欄標頭增加換行及間距；標題操作列與時鐘分列，檢查 Extreme 長品牌不重疊。
- 新標語：繁中 `Advancements — 我們必須更深入一點`，簡中 `Advancements — 我们必须更深入一点`，英文 `Advancements — We Need to Go Deeper`。

## 驗證與證據

- `Tests/TestResults/v335-final-ui-batch29.trx`：235/235，0 失敗／略過。包含語言生命週期、紀年、畫面字串、CLI／TUI 與 Ceiling 分支。
- `obj/v335-visual-evidence-batch11/result.json`：40 個案例，missing=0。四頁、980／1220 寬、英語／簡中，以及同一個頁面實例六次語言往返；包含正式標題列及狀態列、紀年選取、原繫結及原始證據保留。資料為離線合成，未跑負載或硬體採集，不代表全產品、全主題及硬體矩陣驗收。
- `Tests/TestResults/v335-full-batch32.trx`：完整測試 **10,115/10,115**，0 失敗／略過，runner 5 分 20 秒，命令退出 0。TRX 起訖為 2026-11-29 13:19:07–13:24:29（+08:00）；日誌及退出碼分別為 `obj/v335-full-batch32.log`、`obj/v335-full-batch32-exit.txt`。
- `obj/v335-full-batch32-freeze-before.json`、`obj/v335-full-batch32-freeze-after.json`：測試前後共 1,932 份來源／文件／DLL 的 SHA-256 核對，`drift=[]`。本節與原交接文件的收尾更新在封存核對之後完成；保留原始封存，不覆寫為收尾文件的新雜湊。
- `Tests/TestResults/v335-final-guards-batch31.trx`：42/42，0 失敗／略過；兩個官方 generator 的 `--check` 均退出 0。
- 主版 Console 建置：`obj/v335-cli-build5.log`，0 錯誤／警告；Legacy：`obj/v335-cli-legacy-build2.log`，0 錯誤、12 個既有 CS0162 警告。使用隔離輸出，未替換使用者正在執行的程式。
- `obj/v335-tui-final-pty.json`：真實 Windows ConPTY 驗證，主版 9 步、Legacy 7 步，兩者均確認 TUI／CLI 往返、新標語、`ver` 及英文 footer，`noHan=true`、`exitCode=0`。證據包含原始輸出及六份執行檔／DLL 的 SHA-256。涵蓋 `--lang en --tui` 啟動、Esc、F2、Tab 輸入 `ver`、返回選單、`:cli`，以及主版再次輸入 `tui`、結果畫面 F2 和 `exit`。只執行 `ver`，未執行硬體採集或負載命令。CLI 的 `--lang` 會儲存語言偏好，本輪完成後偏好為英文。

先前 `v335-full-batch17.trx` 的 18 個失敗，以及畫面 batch5／batch8–10、紀年 batch22–26 的中間失敗，均保留。語言漏翻、選取狀態及測試抽取 XAML 的命名空間問題分別定位，沒有刪除失敗證據。

`Tests/TestResults/v335-full-batch30.trx` 為 10,112 通過／3 失敗、0 略過；三項均來自最後一次狀態列修正後，生成服務表仍保留 `LanguageService.cs` 的舊有效行數 398，實際為 401。該輪 1,932 份封存核對亦無漂移。隨後執行兩個官方 generator、確認 checks 及 batch31 守門，再以新 batch32 完整測試通過；原 batch30 TRX、日誌及封存均保留，未略過或削弱斷言。

三語 README 與百科同步來源快照為 2026-11-29：737 個服務檔、1,802 個 C# 檔、762 個頂層測試檔、7,572 個 Fact（含 7 個 FsCheck Property）及 553 個 Theory，共 8,125 個方法。來源方法與執行期案例分開記錄；v3.34 發布基線仍為 10,042。未核對說明書字數。

## 全面審查待續

先前批次已修改 Cat consent、採集步驟發布隔離、Driver Store 分類、CSV 背景寫入、WriteGate 丟棄計數、磁碟 breaker、感測統計唯讀封裝、導航重入及 MMIO 來源範圍等。不能由本輪語言驗證宣稱全面審查已全部完成。

採集步驟逾時後撤銷發布權，防止晚到結果寫回共享資料；這不等於已取消核心 I/O，不能記為已實作 Kill 或真正取消。

待續重點：AuditExportReport 輔助方法的生產接線、AppendAudit 的 Load／Append／Save 併發、權限列舉的部分失敗及 SID 邊界、TCG 大端序與 ACPI 完整性、FIT 指標定位、深層採集清理與 KnowledgePack timeout、CSV 關閉同步排空，以及其餘報告內的硬體與缺值語意。Driver Store／導航／統計的行為回歸亦須逐項對帳。

`SignAndRecord` 已有 hash chain，不能描述為整條稽核鏈未接線；GuardPolicy A22 已判為誤報，不改。部署器與中國加速的後續修理須保留既有使用者優先序。

其餘報告待逐項核對：DefaultProbe 假 Present、`?? 0` 缺值語意、Bottleneck 從文字反推、SMBIOS cache 單位、GpuDeep 開發機快照、DeepAccess ACL／stderr／StartPending、XTU、IPMI sentinel、CMOS 邊界及 Gauge NaN。FIT 仍須改為由 `0xFFFFFFC0` 指標定位；CSV 背景寫入完成不代表關閉時同步排空已解決。

本節原記錄停留於本機整合階段；最新 v3.35 公開發布及驗證狀態見本文最上方「發布收口」。全面審查剩餘項目仍待接續。

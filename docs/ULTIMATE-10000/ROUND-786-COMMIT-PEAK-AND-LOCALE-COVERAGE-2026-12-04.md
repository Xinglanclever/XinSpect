# R786：認可尖峰說明與英文覆蓋修正

2026-12-04。基底 bcd298193de46532bbfd34e874191592faefccdc，來源版本 3.36。Root 單獨執行；固定 U1–1000，沒有新增 U 完成數。README、版本與發版資產保持既有狀態。

## 問題與處置

MemoryTruthService 已區分認可帳面與實際 I/O，但記憶體頁副標題、HelpCatalog 與百科仍把「認可尖峰大於實體」解讀成曾實際使用分頁檔。這些文字也把目前認可量寫成程式歷來要求過的量，與官方欄位定義不符。

本批同步繁中頁面、英文翻譯、記憶體說明與百科兩處正文：目前認可量是 Windows 目前承諾提供的量；尖峰是開機後同時認可量的最大值；比較對象只有目前實體容量。尖峰當時的實體配置未知，不能由此判斷當時是否缺記憶體、是否分頁或發生磁碟 I/O。升級建議說明亦改為容量、設定與使用率歷史的評估線索，移除以認可尖峰直接推導擴充需求的例子。HTML 由 Tools/gen-docs-html.py 產生。

首次集中驗證找出 17 個既有英文目錄缺口，涉及 19 處 XAML 使用位置。對照基底 Git 內容，19 處文字原已存在，其鍵均未收入原翻譯表。本批補齊 MemoryClean、CPU 溫度、WiFi RSSI、NVMe 電源與 SATA 盤點文字的英文翻譯；保留來源文字中的估計值、未確認與量測限制。

## 官方依據與本庫對照

查證日期 2026-12-04。Microsoft Learn 三頁均實際取得 HTTP 200；原始 HTML、擷取文字、SHA-256 與回應時間存於 WORK/next-defects/memory-commit-peak-pagefile-claim/v1/official-sources/。API 文件沒有對應單一硬體版本；依欄位合約核對，未把網站 Last-Modified 當成 API 修訂版。

| 官方依據 | 本庫現值／差異 | 處置與證據 |
|---|---|---|
| [PERFORMANCE_INFORMATION](https://learn.microsoft.com/en-us/windows/win32/api/psapi/ns-psapi-performance_information)：CommitTotal 是目前已認可頁數；CommitPeak 是上次重新開機後同時認可頁數的最大值；PageSize 是每頁位元組數。 | MemoryTruthService 及 MemoryNativeReader 使用對應欄位，換算為 GiB，呈現單位沿用 GB。舊 HelpCatalog、XAML、百科與英文副標題卻宣稱歷史分頁檔使用。 | 修正文案。欄位沒有實際磁碟讀寫計數，不能以認可尖峰證明 I/O。該頁內文更新日期為 2024-02-22；擷取原頁 SHA-256 為 25130c492338cb36f4116cf0f07de650b2adf78a508bcf09520fc831cb228a32。 |
| [GetPerformanceInfo](https://learn.microsoft.com/en-us/windows/win32/api/psapi/nf-psapi-getperformanceinfo) 與 [Memory Performance Information](https://learn.microsoft.com/en-us/windows/win32/memory/memory-performance-information) 說明 API 與效能資訊欄位。 | 本批沒有新增採集路徑；既有 memory native contract 與 CLI publication regression 同組執行。 | 對照只支持欄位及資料流定義，不能推稱硬體相容性或實機量測精度。 |
| 固定指派 catalog commit d90ca6b51ea036340644f82b9e7c73a4f7d1bdb5，第 354 列 U10-MM-0049，mem.os.total 要求實體總量／可用量／保留量。 | 現路徑仍缺 reserved；本批文案修正沒有補足該讀值。 | 保持 partial，新增完成 0。U1–1000 全域 complete／partial／pending 總數仍未完成可驗證對帳。 |

## 驗證與限制

- clean-target01：144 項執行，143 通過、1 失敗。失敗為 EnglishCatalogCoverageTests 的既有 17 個缺鍵；原 TRX、log 與 coverage-failure-provenance.json 均保留。
- clean-target02：Release 測試建置與 CLI 建置均 exit 0，分別 80／6 個警告、0 errors。原集中組再次執行 144/144 通過，0 failed、0 skipped。沒有新增只比對人類文案的測試。
- 原集中組含 HelpCatalog、EnglishCatalogCoverage、EnglishTree、PlainTextCatalog、DocsHtml、MemoryTruthMath、MemoryNativeContract、CliMemoryPublication、ProbeWiringGuard 與 ProbeWiringScannerExtensions。TRX SHA-256：c9d0d5f5ccee3697564a7b6c29ab82d705121deb5e7c6040ece3172dfad2fa4a。
- 兩次執行分別對照當時既有 2,711 個追蹤檔案，執行期間 drift 0；13 個 README 名稱檔均在範圍內。本輪 MD 在測試完成後新增，不屬當次來源凍結。文件生成檢查與 diff check exit 0；scanner／ledger parity 通過，ledger 119 身份未變。
- 這是集中驗證，沒有新 full-suite；完整全綠基線仍為歷史 R432–441 的 12,094。先前 README 統計失敗保留，不能以本批通過數替代全套結果。

## 交付與後續

R785 主目錄的 ref／index 已補同步至 bcd29819；逐檔核對 2,710 個既有追蹤路徑 bytes 無變化，既有 untracked 未移除。首次工具把自行建立的證據誤算成 inventory drift，後續獨立對帳確認新增路徑只有該同步證據；原失敗如實留在 receipt。主目錄仍保留較舊的重疊 memory 候選，已驗證來源是隔離工作樹，不宣稱主目錄乾淨。

本批的 commit／push SHA 以外部 clean-delivery/remote-verified.json 與 checkpoint 為準；不 release/tag。下一個範圍內候選是 UpgradeAdvisor 的記憶體建議：須拒絕非有限／越界輸入，並避免把單一模組直接宣稱為可保證的雙通道效益；先定位生產消費端與平台資料，再集中修正。

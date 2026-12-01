# R397 Advanced 程序累計 I/O 真值（SC-004，2026-12-01）

## 需求、定義與實作

修正 `AdvancedSupplementFactsService.DiskIoFact` 查詢 formatted performance 類別卻索取 Win32_Process 累計欄位、非法值轉零及未 checked 排行／加總的缺陷。公開 key、record、delegate 與十把事實維持；`sc.io.summary` 的數值是程序樣本筆數，讀／寫 bytes 與最多五筆排行留在人讀文字。

預設來源為 Win32_Process.Name／ReadTransferCount／WriteTransferCount。只接受非空名稱及不超過 Int64.MaxValue 的 CIM UInt64 欄位，驗證提供清單與實際列數一致。拒絕缺失／錯型、負值、聚合與排行溢位、部分列舉與預算超限，不發布部分成功；主拒權及平台不支援分開分類。提供者 null 沿用 ReadError，並由公開快照回歸驗證保留。完整空集合及已確認非空零 bytes 仍依此入口原契約保留 Present，與 R396 的零樣本語義分開。

資源 searcher、collection、enumerator 及 row 分別保存主錯誤和 cleanup 錯誤；cleanup-only denial 不冒充採集拒權。原生取得與清單投影各有獨立五秒單調鐘協作式預算，兩者都有成功最終釋放後的時間核對；預設列數上限 65,536，超額 lookahead 不讀取 Current。同步建構、Get、MoveNext、getter、Dispose 可阻塞；沒有硬取消或端到端五秒保證。

## 生產來源與消費端

Collect → EvidenceCollection 的 LoadAdvancedSupplement → EvidenceLabService.AdvancedSupplementFacts → EvidenceStepPublication → AllFacts；CLI 經共用 usermode 採集路徑可達同一事實。這是來源追蹤與注入測試範圍，沒有冒稱完整 CLI 原生執行。程序各自生命週期累計涵蓋檔案／網路／裝置 I/O，不是全機 since-boot、磁碟專屬流量、速率或根因；列舉非原子且來源更新時間未知，MeasuredAtUtc 只是投影時間。

官方來源保存於工作目錄 next-defects/advanced-process-io/final/sources/ 的 Microsoft 文件與 receipts.json，包含 Win32_Process、CimType、ManagementOptions.Timeout 及 I/O 計數定義；曾失敗的 URL 收據保持失敗。未實跑 WMI provider 的型別／權限／掛起／清理矩陣或跨 Windows 硬體驗收。

## 回歸、負控制與保留失敗

- sc004-negative01：literal 原 API 負控 22 案，3 通過／19 預期失敗；來源還原證據及 TRX 保留。
- sc004-positive03：90/90 通過，含 60 個新增案例。新來源方法為 26 Fact＋5 Theory，共31方法，與60個執行案例分開。
- sc004-scanner02：fresh guard 1/1，export 與 ledger 159/159 唯一身份相等，新增／移除皆0，全部既有 metadata 與 HEAD 一致；ledger 不修改。
- sc004-docs04：132/132 通過，含 SC-004、文件與 scanner guards；前幾輪 README C#／AST 數值失敗保留，依真來源修正而非放寬斷言。
- sc004-full01：11,241 通過／1 失敗，唯一失敗是新測試尚未進 Git 索引；前後2,566來源與8 DLL 雜湊一致。preflight input_count 的陣列格式及 post-run 路徑腳本誤報均已更正，只有正確逐檔核對收據用於判定。
- sc004-full02：11,242/11,242、0失敗／略過、命令exit0；缺少測試前八 DLL map，不宣稱其零漂移。
- sc004-full03：fresh 測試／CLI 各自建置 exit0，事前保存非空八 DLL map 後以 --no-build --no-restore 完整實跑 11,242/11,242、0失敗／略過；2,566項輸入及8 DLL前後SHA-256零漂移。TRX：2026-12-01T16:52:32.7819276+08:00 至 2026-12-01T17:00:49.7821091+08:00。

完整證據位於 work/u10000-20261201-night/evidence/ 各同名目錄，原失敗不覆寫。獨立靜態審查見 review/sc004-current-review.md；收口另對照原始 TRX、counters、來源與非空 DLL maps，不能由空漂移陣列推定有效封存。

## 文件及交接

FactCoverageReport、FEATURE-REFERENCE、方法學、百科來源與生成 HTML 均改正原 since-boot／錯誤 provider 說明；三語 README 公開來源統計經守門核對。僅在 full03 合格後，才依真實11242案例更新 TestSuiteBaseline 及目前式公開數字。fresh sc004-postdocs01 已實跑 317/317、0 失敗／略過；測試／CLI 建置 exit 0，2,567 項輸入及 8 DLL 前後 SHA-256 零漂移，TRX 為 2026-12-01T17:04:40.5102841+08:00 至 2026-12-01T17:05:20.2586388+08:00。證據見 work/u10000-20261201-night/evidence/sc004-postdocs01/；此後補 gate 與 full03 分帳，不改寫 full03 freeze。

維持來源3.36，不建立 release、不覆蓋發行資產。只精確 stage 已驗證任務檔並在最終 gate 後提交推送；既有無關／歷史本機檔保留。R364 AuditLog 持續 blocked、DWPD期間／精度仍暫緩；TU-006 電池缺少放電區間的候選另批處理，不納入本輪驗收。

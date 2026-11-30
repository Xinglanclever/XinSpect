# R389：探針真實性、ECAM 驗證與快照狀態（2026-12-01）

本輪由 R388 `ff61855dc2524aac6d08351d01c5000cc1939f7d` 工作樹延續。目標是處理已追到消費端的假零／假成功、MCFG 消費前驗證、來源逐量投影及 scanner ledger 對帳；不把缺少 provider 說成已完成採集，也不把語法命中數當成缺陷數或完成率。

## 修改範圍

- 深測方法學、工程治理、生命週期、平台、儲存、網路安全與使用體驗服務移除多個固定零值、固定否定或錯誤的預設成功；保留顯式讀到的零，按各既有 API 契約將缺 provider／缺樣本／失敗分別映射至六態。
- Event 100 改用具名 BootTime、MainPathBootTime、BootPostBootTime 欄位與有界的階段解讀。電源事件限定 provider／ID，額外探測第 501 筆判斷 500 筆上限，並把例外帶回失敗事實；合作式預算仍不等於原生 API 硬取消。
- MCFG 全表完成長度、checksum、範圍與地址驗證後，才允許 ECAM／PCIe／PCI consumers 使用。保留已讀取的 legacy DWORD 與各來源錯誤，不以非法表格授權 MMIO。
- SPD 審計逐量保留 `memory.current`／`memory.rate` 的來源、信任、六態與缺值理由。只有可信 Present 且不是設定值／JEDEC 參考的目前速率才進入上限比較。
- 記憶體摘要的讀取失敗保留來源批次狀態，不發布部分或預設零摘要。StorageDeep 每日寫入量使用 `st.daily_write_gib`（GiB/日）；PlatformDeepDive 的 provider 預估仍使用 `st.dwpd`（DWPD），不合併不同單位。
- `Unknown` 快照補非空狀態文字，維持 null numeric 與具體 unavailable reason；英文 CLI 加入完整 Unknown 狀態翻譯，並同時測未知 WOL 與有效零值 WOL。
- ProbeWiring scanner 擴充與 `PROBE-WIRING-DEBT.json` 現況重新對帳。ledger 為 **169 個唯一語法命中**；每筆仍須追查來源、消費者與語意。新八個 scanner extension 案例在 prefull10 實際執行；掃描不是全倉庫資料流或實機驗收。
- EvidenceLab 與 SelfIntegrity 的 append callbacks 移入既有 `AuditLogService.Mutate` 交易。這修正兩個呼叫端的 stale-load 競爭窗口，不是 R364 同一檔案物件的持久化、flush、ACL 或崩潰恢復修補。**R364 仍 blocked。**

修改不增加硬體讀取或新驅動、不改版號 3.36、不產生 Release。來源統計、方法數、鍵數與 U10000 完成率分別計算。

## 驗證

前置 `evidence/prefull10` 使用獨立 fresh 輸出，實跑 **763/763 通過、0 失敗／略過**，runner 顯示 21 秒；涵蓋本輪 truth tests、scanner extensions、README／文件與既有相鄰契約。測試及 CLI build 都成功。2,547 份凍結輸入與 8 份輸出 DLL 前後 SHA-256 零漂移。

第一個完整回歸 `evidence/full02` 為 **10,765/10,768 通過，3 失敗**，保留原始 TRX 與日志。失敗分別是英文 Unknown WOL 狀態未翻譯、JEDEC 測試錯誤要求整個 `CurrentMemoryTimingEvidence` 物件為 null，以及 TrackedSources 守門發現 19 個新測試檔未進版本庫。該次 WOL fixture 確實包含 Unknown；JEDEC adapter 應保留原始 `DataRateMTs=3600`，但 Unknown JEDEC 不進入已確認目前速率比較，審計投影的 `SpeedMTs`／`PartNumber` 為 null。三項已修正／精確暫存，使用全新輸出 full03 重跑，沒有覆寫失敗證據。

最終 `evidence/full03` 的 fresh test 與 CLI 建置 exit 0；10,768/10,768 通過、0 失敗／略過。TRX 時間為 **2026-12-01 05:49:44.9226503–05:54:20.5985550（UTC+08:00）**，runner 顯示 4 分 34 秒。測試 build 記 43 warnings／0 errors，CLI build 記 6 warnings／0 errors。2,547 份輸入及 8 份 DLL 前後 SHA-256 零漂移。原始依據：`work/u10000-20261201-night/evidence/full03/result.json`、`tests.trx`、`source-freeze.json`、`build.log`、`cli-build.log`、`test.log`；輸出在 `bin/U10000_20261201_full03/`。

full03 執行時 `TestSuiteBaseline.ProjectTests` 與文件尚未更新至 10,768。全套後才依實跑結果更新測試基線、三語 README、百科及目前入口；後補文件 gate 必須用新的獨立輸出執行，不能宣稱 full03 驗過後續 bytes。`evidence/postdocs-final01` 的 fresh test／CLI build 均 exit 0，定向文件／基線／scanner／CLI gate 實跑 **131/131**、0 失敗／略過，runner 21 秒；2,548 份輸入與 8 DLL 零漂移。TRX 為 2026-12-01 06:20:37.0622765–06:21:00.5604721（UTC+08:00）；最終 handoff 收口仍需以最新文件 bytes 做獨立 fresh gate。

唯讀 runtime smoke 成功結果在 `work/u10000-20261201-night/evidence/runtime02/runtime.json`。它確認六條選定事實在 AllFacts／snapshot 的狀態保留、電源事件計數與同一 provider 上獨立組成的查詢定義相符。兩個事件查詢仍共用 OS provider，不是獨立來源驗證；反射注入 AllFacts 也不是完整正式 CLI／collection 執行。範圍與禁止項詳 `work/u10000-20261201-night/runtime/README.md`。原失敗 runtime-final.json 保留。

獨立靜態 source review 未發現剩餘高可信實作阻擋項，但指出 Audit append 併發測試不保證競爭排程，不能單獨當作 deterministic lock contention 證明；R364 的持久化缺口亦仍在。報告為 `work/u10000-20261201-night/review-final-source.md` 與 `review-jedec-closure.md`。靜態覆核不能代替 full03 實跑、原生來源／硬體矩陣或 driver／ECAM 支援證據。

## 下一項

R390 優先調查 `ws.driver.summary` 的無效公開計數、明確權限分類、列舉中途失敗與 cleanup 失敗、協作式時間／列數上限。獨立候選覆核指出 iterator Dispose 例外可覆蓋主採集失敗分類，且 `ManagementException.AccessDenied` 分支缺直接案例；R390 尚未整合、編譯或執行。實作前先保留舊 API 負控制，修正候選並加入 cleanup 雙重失敗與 WMI 權限案例，再跑 fresh 正控制及 scanner 對帳。注入測試不代表真 WMI provider／權限／清理時序已驗證。

其他持續缺口包括 WMI／EventLog 原生硬取消、目前記憶體控制器時序／WH-0001、來源更新時間及平台矩陣。R364 AuditLog 持久化依原 blocked 狀態處理，不從本輪呼叫端修正推論已完成。

# R794 規格摘要的來源範圍（2026-12-04）

SpecFactsCollector 曾把第一條模組型別與跨模組最高設定速率拼成整機規格，未知容量模組也從計數／速率核對中消失。現在逐清單核對共同型別與共同 SpeedText，缺漏／混合明列未取得一致回報，保留 WMI 原始值與單位未核實，條數標示清單範圍；不推斷通道或剩餘插槽。

容量最大的實體磁碟曾被填入 SystemDisk。現在 SystemDisk 保持未知，新增相容的可選 LargestListedDisk 欄位與「已列出最大磁碟」行，保留原資訊；非正容量不參與比較，同容量並列顆數，不猜第一個型號。既有已確認的 SystemDisk 呼叫端仍可填該欄。摘要最多新增一行，不從複製動作發出 WMI／磁碟查詢。CPU時脈與RAM容量顯示另拒絕非有限數字。

## 排除的疑點

原設想的 RAM stale-cache 缺陷被反證：SensorService.MemTotalGB 已透過 MemTotalGBValue／CaptureMemorySnapshot 檢查發布、失敗、有效期與disposed；三個新增生產消費端案例在原產品就通過。這條來源保持原樣，沒有重複包裝或計作新修復。修正裁定另存 verified-design-correction.json。

## 官方與本庫對照

| 官方依據 | 本庫現值 | 處置 |
|---|---|---|
| Microsoft Win32_DiskDriveToDiskPartition 定義實體磁碟與分割區關聯；Win32_LogicalDiskToPartition 定義邏輯磁碟與分割區關聯。兩頁 metadata 日期2018-05-31，本批HTTP200新取並保存 | DiskInfoService.PhysicalDiskInfo 只有清單身份／容量，SpecFactsCollector 原以容量降序選系統碟，未持有上述歸屬鏈 | 取消歸屬推定；SystemDisk未知與最大已列磁碟分開，不以容量相符當身份 |
| Microsoft Win32_PhysicalMemory 與 DMTF DSP0134 3.8.0 §7.18 頁100–101的單位表述衝突，沿用R792/R793已存官方原頁 | MemoryModuleInfo.SpeedText 已明列原始欄位與單位未核實；舊摘要繞回 Max／DDR名稱拼接 | 重用已修的逐模組文字，只接受清單共同回報，不做新單位換算 |
| 固定 catalog d90ca6b51ea036340644f82b9e7c73a4f7d1bdb5：ordinal354/U10-MM-0049 的 mem.os.total 與 ordinal469/U10-SB-0104 的 sb.type17.speed | 本批只改摘要消費端；沒有新增reserved、原生SMBIOS採集或系統磁碟對映 | 新U完成項0；整體U1–1000去重完成數仍未驗 |

官方原頁：[DiskDriveToDiskPartition](https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-diskdrivetodiskpartition)、[LogicalDiskToPartition](https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-logicaldisktopartition)。HTML SHA-256分別8db4b91468e6624bc522dc42af65b498d5d38aaf1ce110ff202b2103824ca977、3414bd57f9c301f325b69d4ba027ce39acb4bddc11c59bbef2f7f32fe98e7a31。原頁／來源收據在 work/u10000-20261201-night/next-defects/spec-summary-source-evidence/v1/official-sources/。未宣稱新取最新版DMTF或實機版本驗證。

## 集中驗證

原產品19案例為7通過／12語義失敗，無fixture錯誤；改後一次集中 **300/300、0失敗／略過**，含9個新方法／19展開案例、既有摘要／模組／AI／報告／升級／英文／scanner守門。三個原本通過的RAM案例與其餘原本通過的邊界不計作新缺陷。fixture繞過MainViewModel硬體建構，觀測只用既有注入provider。

測試／CLI Release建置exit0，80／6 warnings、0 errors；HTML／diff checks exit0。2,722凍結輸入零漂移，含最新handoff與13個README名檔；scanner／ledger119精確身份一致、ledger bytes未改。TRX SHA-256：ee182cfa143b0fc20e2b71e03540d0a904a9e87b091979c56c00878badd272e9。證據在 work/u10000-20261201-night/evidence/spec-summary-source-evidence-clean-target01/。

最新full仍R789的15116/15129、13失敗，定向數不相加或改寫full。Root單獨，禁止Agent／並行writer；README與版本3.36不變，不release／tag，主目錄原dirty／untracked保留。後續先審 WmiMemoryTimings 的缺值狀態與容量／型別聚合，不能把目前摘要通過當所有速率路徑已修。

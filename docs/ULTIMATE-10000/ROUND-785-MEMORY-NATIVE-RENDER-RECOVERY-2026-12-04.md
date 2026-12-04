# R785：記憶體原生候選的 WPF 渲染重驗

2026-12-04，UTC。base d040f9c3e5835f3002f0f62558bc5c16a3f178ef，來源3.36。固定 U1–1000 尚未證實全完成；本批只重驗既有 R732–747 候選及其必要消費端，不新增 U 完成數。Root 單獨，禁止 Agent；README 十檔不改，不 release/tag。

目前 console 工作階段已回到 Active，獨立 .NET Framework CLR 與 .NET 10.0.11 參考矩形探針均輸出 12,288 個非透明紅色像素。先前 target02 的 XinSpect 單頁失敗與完整診斷保留；本批在乾淨隔離副本重新建置，保留原非空像素斷言，不把參考探針結果冒稱產品驗證。

候選包含 MemoryService、MemoryTruthService、MemoryPoolService、MemoryCleanView 及配置／事實消費端；內容已由 core03 逐檔 SHA-256 封存。所有清理命令仍只用 fake native transport，測試不執行真實 NtSetSystemInformation。

## 官方定義與本庫對照

查證日期：2026-12-04。官方依據為 Microsoft Learn 的 [GetPerformanceInfo](https://learn.microsoft.com/en-us/windows/win32/api/psapi/nf-psapi-getperformanceinfo)、[PERFORMANCE_INFORMATION](https://learn.microsoft.com/en-us/windows/win32/api/psapi/ns-psapi-performance_information)、[Memory Performance Information](https://learn.microsoft.com/en-us/windows/win32/memory/memory-performance-information)、[MEMORYSTATUSEX](https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/ns-sysinfoapi-memorystatusex) 與 [NtQuerySystemInformation](https://learn.microsoft.com/en-us/windows/win32/api/winternl/nf-winternl-ntquerysysteminformation)。這些頁面未提供單一硬體平台修訂版；適用性是 Windows API 合約。

| 官方依據 | 本庫現值與範圍 | 對照與處置 |
|---|---|---|
| `PERFORMANCE_INFORMATION` 的 `CommitTotal` 是目前已認可頁數，`PageSize` 是每頁位元組數；Microsoft 特別指出認可不代表該頁已配置實體記憶體。 | `MemoryNativeReader.ReadPerformance` 以 `CommitTotal × PageSize / 2^30` 產生 commit GB，並拒絕零頁大小、commit 大於 limit 等不變條件。 | 一致。這證明認可帳面，不證明分頁檔曾實際讀寫。`MEMORYSTATUSEX.ullTotalPageFile - ullAvailPageFile` 不是目前 system Commit Total；本服務已改用 `CommitTotal`。 |
| 官方 `PhysicalTotal`／`PhysicalAvailable` 以頁數回報，`PageSize` 以位元組回報；Microsoft 的 memory performance 對照列出 `PhysicalAvailable` 為 standby、free、zero lists 的總和。 | `ReadPerformance` 以同一讀值的頁面大小換算物理總量及可用量；`ReadLists` 另查待命分布，交叉分割時拒絕待命大於可用。 | 一致；不同呼叫的資料可隨背景活動改變，因此結果保留樣本時間與不一致錯誤，不推稱同一瞬間。 |
| U1–1000 固定指派中的 catalog 第 354 列 `U10-MM-0049` 定義 `mem.os.total`：實體總量／可用量／保留量。來源為 `assignments/U1-1000.json`，catalog commit `d90ca6b51ea036340644f82b9e7c73a4f7d1bdb5`。 | R785 讀到 total／available，但此路徑沒有 reserved 欄位。固定指派內未找到獨立的 Windows system `CommitTotal` ordinal。 | **差異／未完成**：本批不計 `U10-MM-0049` 完成，也不新增 U 完成數；reserved 仍待取得有來源的讀值。commit code refactor 不映射到不存在的 assigned row。 |
| Microsoft 說明 `NtQuerySystemInformation` 及其結構屬 OS 內部、可能逐版改變；`ReturnLength` 回報輸出大小。官方頁沒有列出此處使用的 `SystemMemoryListInformation` 0x50 結構定義。 | `Query<T>` 在解構前檢查 `returnLength`；待命讀取要求它與本地 22 個 `SIZE_T` 結構大小完全相等。 | 長度驗證有防護，但 0x50、命令值及結構布局仍是未由 Microsoft 公開合約確認的假設。保持清楚標為不穩定的 native API，不宣稱已官方規格驗證；測試只用 fake transport。 |

官方 API 對照揭出百科既有一句「認可尖峰超過實體＝曾真的動用分頁檔」缺乏此欄位足以支持的證據。為遵守本批已核准的服務／測試範圍，這次不改百科或 README；將該推論列入下一個文件修正項。

## 通知模式變更

依已批准的 bounded change，`MemoryService` 改繼承同層既有 `ObservableObject`，`Status` 改用 `SetProperty`，其 API 與畫面行為不變；測試另外確認值變更通知一次、相同值不重複通知。新測試在舊 setter 下先紅：第二次相同狀態多發一次 `Status`；改用 `SetProperty` 後通過。

## 驗證收據

- clean-target04 以隔離 Release 輸出重新建置測試專案及 CLI，兩者 exit 0；測試專案建置有 80 個警告，CLI 有 6 個警告，均為 0 errors。
- clean-target04 執行 R785 定向範圍 **311/311**，0 failed、0 skipped；包含 58 個 `MemoryNativeContractTests`（先前 clean-target03 為 57），及 MemoryClean presentation、fact consumers、documentation 與 scanner wiring tests。這不是全倉庫 full-suite。TRX：`C:\Users\Administrator\XinSpect\work\u10000-20261201-night\evidence\memory-native-render-recovery-clean-target04\tests.trx`。clean-target03 原 310/310 TRX 與 target01/02 失敗／中斷證據原樣保留。
- `python Tools/gen-docs-html.py --check` exit 0；scanner/ledger parity 測試通過，`PROBE-WIRING-DEBT.json` 仍有 119 個唯一身份；`git diff --check` exit 0。
- 39 項固定輸入中只有本次核准的 `Services/MemoryService.cs`、`Tests/MemoryPoolServiceTests.cs` 與本輪記錄改變；README hash 不變。target03 原始像素失敗仍保留，clean-target03 三張狀態截圖及 clean-target04 presentation regression 是不同種類的證據。
- R785 已由 `ae7b3dfdb80d4f96961f07704929b7e56f295e96` 快進推送到 `origin/main`；推送後 `ls-remote` SHA 與本地 HEAD 相同，工作樹乾淨。此 round note 記錄推送回執。版本維持 3.36；不 release/tag；U1–1000 全域完成數仍未知。

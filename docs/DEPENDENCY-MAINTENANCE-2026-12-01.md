# 依賴維護與驗證紀錄（2026-12-01）

## 範圍與裁定

依使用者同意的方案，先修正 CI 文件基線，再分階段驗證 Actions 與四項 NuGet 維護更新。
本輪不調整產品版號；v3.36 的既有 Release 資產未重建或替換。

| 項目 | 本輪結果 |
|---|---|
| PR #8 | 合併 checkout v7、setup-dotnet v6、github-script v9；保留原本的工作流程與權限 |
| PR #15：TraceEvent | 3.1.16 → 3.2.8 |
| PR #15：WebView2 | 1.0.4129.50 → 1.0.4370.26 |
| PR #15：System.Management | 10.0.11 → 10.0.15；Bridge 的獨立參考未改 |
| PR #15：OpenccNetLib | 1.7.0 → 1.7.1；保留 contentFiles 排除 |
| NAudio | 將浮動的 2.* 改為目前已解析、驗證的 2.4.0 |
| CBOR | 維持 8.0.2，並修正已過時的間接相依註解 |
| LibreHardwareMonitor | 維持 0.9.6 與另外內嵌的 0.9.4，未改動驅動架構 |

第三方清單同步實際版本，原有授權及義務文字保留。

## CI 修正

- CONTRIBUTING、PR 範本、CI 註解與工作名稱的舊值 10,166，改為既有基線 10,200；沒有修改測試斷言或基線常數。
- 刪除另一份 full-regression 註解中無守門的舊案例數，改述其真機依賴。
- 本機與 GitHub API 均確認自架 runner 為 2.338.2，符合已檢查的 Node 24 Actions 最低 runner 要求。
- GitHub 回報該 runner 只有 self-hosted、Windows、X64 標籤；原 CI 把機器名稱 xinpect-dev-machine 當成標籤，無法匹配。改用實際存在的 self-hosted、windows、x64 標籤。
- github-script 使用注入的 github.rest 客戶端，沒有需要轉換的 require('@actions/github') 呼叫。

## 分階段驗證

每階段使用新的輸出目錄。套件依序累加，並非四個互相獨立、各自回到舊版的矩陣。
下表子集彼此重疊，不應加總成不重複案例數。

| 階段 | 通過／總計 | 範圍 |
|---|---:|---|
| 文件基線與 NAudio 固定 | 282／282 | CI 守門子集、授權、音訊 |
| Actions 文件後驗 | 7／7 | CommunityDocsTests；另解析三份 YAML、核對 runner 標籤與 action 版本 |
| TraceEvent | 195／195 | DPC 彙整、ETW、執行緒遷移、授權；幀時間統計另由最終全套覆蓋 |
| System.Management | 139／139 | WMI 相關、記憶體速率與授權 |
| WebView2 | 85／85 | 瀏覽器規則、查找、實際首頁載入與授權 |
| OpenCC | 173／173 | 語言生命週期、繁簡往返、三語顯示、CLI/TUI 與授權 |
| 最終完整回歸 | **10,200／10,200** | 0 失敗、0 略過；runner 顯示 5 分 8 秒 |

完整回歸對應程式提交為 6b5f946ca08c898cd1b0faee30ff838afa98ad1b。
TRX 記錄為 2026-12-01 00:32:11–00:37:21（UTC+8）。
1,947 份來源／組態與第三方清單在該輪驗證前後的 SHA-256 無漂移。
測試組件 SHA-256：bc938c74b9afed3f50c942f670f0df0aff63cabf3e9a7f3db38ec50b0b0efde1。

測試建置 0 錯誤、41 個警告，逐條與本輪舊依賴基線比較無新增或移除；CLI 建置 0 錯誤、6 個警告。
NuGet 對主專案及間接套件的公告掃描命令退出 0，未列出受影響套件；這不代表未來公告或未知問題不存在。
文件新增後再跑與 CI 相同的守門子集，實際 207／207 通過，0 失敗、0 略過。

## 本機執行檢查

另建置隔離的暫存驗證程式，直接呼叫正式組件，不修改使用者設定：

- System.Management：實際唯讀查詢 Win32_OperatingSystem，並確認不存在的 namespace 回傳 InvalidNamespace。
- OpenCC：實際載入內嵌詞庫，檢查繁轉簡與簡轉繁。
- EtwTraceService：DPC、FrameTime、Migration 三種檔案工作階段各寫入約半秒，關閉後以 TraceEvent 讀回 ETL。
  分別讀回 24,661、4,408、219,661 筆記錄；這是記錄數，不是三種特定效能事件的分類計數。
- DpcLatencyService、FrameTimeService、ThreadMigrationService：各完成兩次啟動、停止／取消循環，結束後檢查本次相關 ETW session 均已釋放。
- 實際編譯的 CLI 命令派發器：以不持久化的設定實例，驗證 zh-T、zh-S、en 的 help 與 book U0.1；核對語言標題，並確認簡體輸出再轉簡體時不變。
  這是正式組件的命令派發檢查，不是另一輪實體終端按鍵操作或 Main 啟動流程驗收。

上述是本機短時間相容性證據，未涵蓋其他 Windows／硬體矩陣、長時間 ETW 或新版本單檔發佈包。
未安裝或載入新驅動，未執行硬體寫入或壓力測試；原始 ETL 與詳細輸出留在本機 obj，不隨文件提交。

## 暫緩項目

- PR #5：NAudio 3.x 尚有 IWaveProvider.Read(Span<byte>) 的來源相容性問題，先保留 2.4.0。後續另驗 loopback、音訊格式、裝置切換、啟停與 Dispose。
- PR #12：CBOR 11 保留為獨立候選；本輪 OpenCC 1.7.1 已在 CBOR 8.0.2 下通過驗證。
- PR #16：TraceEvent 4.0.2 保留為獨立主版本候選，與 #15 的 3.2.8 是替代路線，不能把兩者重複合併成兩項增益。

## 原始證據位置

- 前輪 PR、上游文件與既有 CI 評估：obj/dependency-review-20261130/。
- 本輪各階段指令、完整 log、TRX、來源雜湊與套件解析版本：obj/dependency-update-20261201/。
- 最終全套：finalfull/result.json、finalfull/tests.trx；CLI 建置：finalfull/cli-build.log。
- 執行檢查：runtime-live01/result.json、runtime-live01/command.json；可重現來源：runtime-smoke/。
- Actions 靜態與標籤核對：actions-validation.json；警告對照：warning-comparison.json。
- NuGet 公告結果：nuget-vulnerability-audit.json 與對應 stderr log。

# R396 行程 I/O 真值與協作式預算（2026-12-01）

## 目的

延續 R395，處理 RecoveryInventoryFactsService.ReadProcessIo 將 WMI 查詢／非法計數失敗折成成功零值的 scanner finding。修補只涵蓋 rc.io.summary 的現有公開摘要契約，不新增硬體通路或程序排行。

## 實作

- 來源改查 Win32_Process.ReadTransferCount 與 WriteTransferCount，聚合可見程序的讀寫 bytes；不列程序名稱、PID、路徑或命令列。
- 主讀取錯誤與 cleanup 錯誤分開保留；cleanup-only failure 維持 ReadError，拒權、其他讀取錯誤、非法計數與 checked overflow 不發布成功零值。
- Samples=0 為 Unknown；確認的非空零值仍為 Present。
- 加入共用單調鐘 5 秒協作式總預算與 65,536 列上限；達上限時額外 MoveNext 只作超額確認，不讀取超出的 Current。同步 WMI 呼叫仍可能阻塞，未宣稱硬取消。

## Scanner 對帳

R396 初始 fresh scan 為 159 筆；相對現行 160 筆 ledger，唯一移除的是：

Services/RecoveryInventoryFactsService.cs / RecoveryInventoryFactsService.ReadProcessIo / zero-on-error / dd9b13fb7f5ce35ca89658fe73b445fdc17473f13d0862c33d167ad381f7fcda

移除後 ledger 為 159 筆，保留其餘 metadata 不變。fresh scanner guard r396-recovery-scanner-pass01 實跑 1/1 通過；fresh export 與 ledger 身份集合 159/159 相等，無新增、無缺失。對帳收據：work/u10000-20261201-night/evidence/r396-recovery-scanner-pass01/reconciliation.json。

## 驗證

候選經獨立靜態審查後，dotnet build Tests/XinSpect.Tests.csproj -c Release -p:BaseOutputPath=bin/U10000_20261201_recoverybudget/ -m:1 -v:minimal exit 0（46 warnings，0 errors）；RecoveryProcessIo 與 RecoveryInventoryFacts focused tests 為 113/113，0 失敗／略過。TRX：work/u10000-20261201-night/evidence/recovery-budget/recovery-budget.trx。

fresh full gate：r396-full01 實跑 11,182/11,182、0 失敗／略過；測試／CLI 建置 exit 0，2,564 項來源輸入與 8 DLL 前後 SHA-256 零漂移。證據位於 work/u10000-20261201-night/evidence/r396-full01/。fresh postdocs-final01 實跑 1,096/1,096、0 失敗／略過；測試／CLI 建置 exit 0，2,564 項輸入及 8 DLL 前後 SHA-256 零漂移。TRX 時間為 2026-12-01T15:10:30.1156412+08:00 至 2026-12-01T15:11:26.0820992+08:00，證據見 evidence/r396-postdocs-final01/。不製作 release，版本維持 3.36。

## 尚未宣稱

本輪未取得真實 WMI provider 的完整權限／卡住／清理矩陣，也未宣稱硬取消、原生生命週期完整性、全機 I/O since-boot 或硬體支援。R364 AuditLog 持續 blocked；Advanced I/O 候選仍須另做負控、正控、scanner 對帳與完整回歸。

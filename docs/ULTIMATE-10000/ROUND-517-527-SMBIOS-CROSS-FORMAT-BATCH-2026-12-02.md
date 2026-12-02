# R517–527：SMBIOS 欄位比對與格式批次

日期：2026-12-02，Asia/Singapore。來源3.36，不發版／tag。集中11個相關修正位置後驗證；位置不是獨立缺陷數、功能數或U10000百分比。

| 位置 | 修改與邊界 |
|---|---|
| R517 對應欄位 | 廠商／版本或產品逐位置比較，不以拼接顯示文字決定一致。 |
| R518 無重疊欄位 | 不同位置各有文字不代表可比，無共同欄位維持Unknown／無從對照。 |
| R519 部分欄位 | 已成對欄位相同但另欄缺值，不推論整組一致；真實成對差異仍保留。 |
| R520 CPU摘要 | CPU scalar1不再當作一致旗標；CPU fact與四組noBasis既約保持。 |
| R521 Family2 | Type4 Family FEh依WORD@28h擴充家族代碼解讀，不發布escape當實際家族。 |
| R522 Family2短欄 | 未完整容納Family2時明示不足，不由partial WORD或字串區補足。 |
| R523 舊版快取 | Type7合法2.0的0Fh基本格式進入既有count／detail，12h僅作選用欄邊界控制；選用欄各自驗界。 |
| R524 快取零值 | Installed Size真正0表示未安裝；FFFFh缺擴充大小仍不可用。 |
| R525 機箱短資料 | Type3已觀察但不足09h，只使機箱鍵ReadError，不當缺席或成功明細。 |
| R526 舊機箱欄位 | 09h合法舊前綴取Version@06h與Serial@07h，敏感標記保持。 |
| R527 TPM結構 | Type43最短1Fh含OEM DWORD@1Bh；1Bh–1Eh拒解而非完整成功。 |

## 整合與範圍

三包位於WORK/next-defects/smbios-cross-identity-batch/v1、smbios-processor-format-batch/v1及smbios-identity-tpm-format-batch/v1。Root核對base／候選／獨審hash與依賴後整合、逐byte讀回；收據為smbios-cross-format-batch-intake-*.json。靜態PASS與實際集中執行分帳。

Cross以既有逐欄比對契約及已核DMTF DSP0134 3.8.0的Type1／2分欄定義為基礎。Join僅呈現，case／outer trim／literal0保持；共同欄真不同優先保留，無缺口且實際提供的成對欄相同才算一致。同位置都未供應可保留其餘成對比較；未新增比率／評分、第一塊板身份選擇或CPU跨量等價判斷。原本完整CpuCount函式不變，仍只排除其scalar誤計。

Processor與Identity／TPM核官方本機DSP0134 3.8.0相關表。PDF SHA256 41abb49b4510b71ba3418136b4359e14c3173a718b970fd8546f92c5ae1a5138；各REPORT／獨審記原文定位。保留公開API、keys、既有cache helpers及未知代碼原值。這是韌體自述與格式政策，非CPUID／OS實際拓撲、TPM可用性或安全認證；未增加native呼叫或硬體寫入。

Cross作者初版fixture對comparable0把政策文字查錯Value欄位，Root在靜態檢查時發現；NotApplicable時文字應在UnavailableReason。僅精確修測試欄位並保留狀態／計數斷言，非一次執行失敗，也不因此改production。原候選及修正紀錄見包內靜態紀錄。

## 驗證安排

三包raw table→實際SmbiosParser→實際Collect新案例與既有SMBIOS、共享模型及來源／公開文件／scanner集中回歸。新增宣告總量以各sealed report分帳，執行結果只依TRX。Category=RealHardware排除，未把合成／注入案例稱作真硬體矩陣。

完整全綠基線仍R432–441實跑12,094/12,094，不由本批方法或定向數推算。失敗保留，必要時針對修正與收尾；所列變更輸入hash不是全倉庫freeze，DLL僅回合末觀察。scanner依實際export精確身份核對，沒有預先改ledger。R364 blocked，DWPD期間／精度暫緩。

來源AST：739服務／1,882 C#／839測試檔；8,063 Fact（含7 Property）＋972 Theory＝9,035方法。

## 集中實跑

smbios-cross-format-batch-target01：測試與CLI建置exit0，分別80／6個警告、0編譯錯誤。TRX實跑519/519、0失敗／略過；新Cross24、Processor12、Identity／TPM24，共60/60。既有SMBIOS各類、parser、共享模型、snapshot及來源／公開文件／scanner守門在同一回合通過。未執行原碼負控或真韌體／原生硬體矩陣，不將static review或宣告數冒作執行證據。

19個所列變更輸入前後SHA256零漂移，scanner export／ledger皆125個精確身份、零新增／移除，ledger未寫。DLL只記回合末觀察，不是全倉庫或DLL前後freeze。執行過程未遇失敗，production／test內容維持target01；本次僅回填結果與交接，接續沿用成功產物補來源／公開文件／scanner必要收尾。原始log、TRX、result及qualification在WORK/evidence/smbios-cross-format-batch-target01與smbios-cross-format-batch-target01-qualification.json。

smbios-cross-format-batch-close01：沿用target01成功產物，不重建，來源／公開文件／scanner必要守門43/43、0失敗／略過。19個所列輸入前後hash零漂移，scanner／ledger仍125個精確身份相同、零新增／移除。兩輪分帳，不把562次通過稱作一次full。production／test程式內容維持target01，最終只補實際收尾文字，不為此再跑全套。

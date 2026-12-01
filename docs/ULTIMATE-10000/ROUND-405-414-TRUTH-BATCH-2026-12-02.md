# R405–414：十處來源真值修正批次

日期：2026-12-02，Asia/Singapore。依使用者最新要求，累積相關修改後集中建置與測試，不再為每個摘要 producer 各跑全套及重複兩次文件守門。保留原始失敗與既有斷言；測試範圍與未跑項目據實記錄。

前次已交付：R404 `0c57be1aaaef7329723429c2594e5246dabed5b3`，完整 11,570/11,570，遠端 main 已確認。版本維持 3.36，沒有 release/tag。

## 本批修改

| 輪次／位置 | 修正與界線 |
|---|---|
| R405 I18nReportFact | 缺摘要提供者為 NotSupported；驗證非負語言數及有限 0–100 百分比，單位為 %。不宣稱實際翻譯或重新計算報告覆蓋率。 |
| R406 DocSingleFact | 缺摘要提供者不再冒充零文件／零殘留；負計數與拒權分開。不執行文件合併或過期掃描。 |
| R407 DirectXFact／ReadDirectX | 保留真 WMI 控制器盤點，停止用列數及驅動版本猜 feature level／WDDM；能力維持 Unknown。加入有界列舉及資源清理錯誤保存。逐卡能力矩陣仍未完成。 |
| R408 ExhaustFact／ReadExhaust | 保留 EventLog provider 盤點；最多 500 筆與一筆已驗證、釋放的 lookahead，單次兩秒協作式預算。ID 2004 僅作低虛擬記憶體警告，控制代碼分類未完成，預設 Unknown／null numeric。 |
| R409 AuditTimelineFact | 缺提供者不等於沒有審計條目；供應 null／讀取錯誤不再當 NotApplicable。雜湊鏈旗標不等於驗簽或不可否認性。 |
| R410 MigrateFact | 缺提供者、供應 null、負版本及已回報零目標版本分清；保留既有零目標 NotApplicable，不執行遷移。 |
| R411 NamedQueryFact | 缺提供者不再捏造零視圖；驗證非負計數，保留 genuine zero／false。摘要不宣稱已執行 WriteGate。 |
| R412 WatermarkFact | 缺提供者不等於未設浮水印；只投影呼叫端旗標／文字，不宣稱已讀取或渲染報告。 |
| R413 XinSigFact | 缺提供者不再冒充已知簽署／可驗證狀態；保留供應 bool 組合，不冒稱已驗簽或確認來源。 |
| R414 ImportFact | 缺提供者、供應 null、負計數及真零來源分清；保留既有零來源 NotApplicable。匯入政策文字不冒充已執行或已解析檔案。 |

四個既有領域服務、公開 delegate／record、Collect 鍵與順序保留。六個匯出摘要共用小型錯誤投影 helper；不遍歷任意 inner exception 或發布私人錯誤訊息。原生呼叫時間限制為協作式，不保證能硬取消。

## 整合與驗證狀態

候選與獨立靜態覆核位於 `work/u10000-20261201-night/next-defects/` 的 `export-i18n/v1`、`governance-docsingle/v1`、`recovery-directx/v1`、`recovery-exhaust/v1`、`export-summary-batch/v1`。靜態宣告數與實跑案例分帳。

十項來源已整合。批次 target01 測試／CLI 建置皆 exit0；實跑 988 項，987 通過、1 失敗、0 略過。唯一失敗為 scanner 仍對舊 ledger；已按實際 export 精確移除本批十個舊身份，152→142，其餘 metadata／順序保留，零新增。完整回歸嘗試與關閉結果見下，不預填全綠。實際指令、原始 TRX、失敗與修正結果存入 `work/u10000-20261201-night/evidence/batch10-*`。R364 仍 blocked，DWPD 暫緩。

同批靜態覆核另修 DirectX 注入時鐘拋拒權例外的錯誤分類：以 InvalidDataException 保留原例外，投影 ReadError；新增一個迴圈案例驗證尚未取得來源時不報裝置拒權。原候選 bytes 與最終整合 bytes 因此不同，未冒稱逐檔仍與候選 hash 相等。

來源實測統計：739 服務／1,853 C#／810 測試檔／7,860 Fact（含 7 Property）＋796 Theory＝8,656 方法；不是執行期案例數或 U10000 完成率。

## 批次收尾

R405–414 十項修正已完成批次驗證：target01 為 987/988，舊 ledger 對帳修正後 full01 實跑 11,954 項、11,953 通過／1 個 TrackedSources 守門失敗、0 略過；該失敗只因七份新測試尚未 stage。補入 Git 追蹤後 close01 的追蹤／scanner／公開文件守門 33/33 通過，兩個已知失敗均已關閉，原輸出保留。不把不同回合加成一次全綠；最近一次全綠 full 基線仍為 R404 的 11,570。依新政策不為 stage 整理再重跑八分鐘全套。

測試與 CLI 建置皆 exit0；target01／full01／close01 的所列變更檔前後 hash 均無漂移。此為輕量變更範圍觀察，不是整個倉庫 freeze；八份輸出 DLL 只在各階段結束觀察 hash，未宣稱 DLL 前後零漂移。兩官方 generator 的產生與 --check 命令皆 exit0。百科 Part11 歷史 310,954 bytes／SHA-256 209e83fd2cefd0cb65cde927a6539515a3e14820a649a3a84ee3fb0c3b472f20 保留。

原始證據：evidence/batch10-target01、batch10-full01、batch10-close01；精確 ledger 差異見 work/u10000-20261201-night/batch10-ledger-reconciliation.json。沒有 release/tag；不將本批十項真值修正算作新增十個已完成原生能力。

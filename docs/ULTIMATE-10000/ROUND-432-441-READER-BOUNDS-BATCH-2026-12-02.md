# R432–441：reader 回應、解碼邊界與原生狀態批次

日期：2026-12-02，Asia/Singapore。版本 3.36，不建立 release/tag。依使用者批次政策，十個修正位置合併建置與回歸；位置數不是獨立根因數或新增完整能力數。

## 範圍

| 輪次／位置 | 修正與邊界 |
|---|---|
| R432 AppCompat Win10 | 用剩餘長度驗證 payload，防止加法溢位後讀越界。 |
| R433 AppCompat Win7 | 絕對 path offset 先驗非負、緩衝區範圍及剩餘長度，再窄化。 |
| R434 EFI signature lists | 兩入口先要求 28-byte 表頭，避免 unsigned 下溢；循環與 hash 讀取按剩餘長度。 |
| R435 AppCompat 直接入口 | Win10 offset、Win7 短 buffer／缺首筆如實拒解；tail 不為負，正常值與已驗證前綴保留。 |
| R436 MSR frame | 回覆長度須完整，同槽 MSR 身份符合要求；錯槽不重派值，合法兄弟槽及真正零保留。 |
| R437 MMIO payload | 檢查表頭 bytesReturned、NTSTATUS／申報長度與完整 payload，不從配置的零 buffer 補成功。 |
| R438 driver 握手 | QUERY_INFO 必須完整 24 bytes；local channel 僅完整成功後轉移所有權，失敗清理並保留診斷。 |
| R439 reader Dispose | 分離 channel，成功或拋錯後均保持終止不可用，不再假稱 available 或重複釋放。 |
| R440 GX-011 | WMI 查詢、列舉或清理失敗不回成功零；錯誤在工作執行緒內分類，保留真零與既有 timeout。移除開發機敘述。 |
| R441 Timer resolution | 檢查 NtQueryTimerResolution status 與正值欄位，失敗顯示不可讀；以 100ns 單位判斷低於 1ms，不斷言要求程式。 |

公開 API、驅動 ABI、白名單、硬體風險閘門及既有來源限定 fallback 保留。新增測試使用合成 binary／fake channel／注入 row 與 status；不執行硬體寫入。未新增 reader 併發保證、硬取消、重試或全硬體矩陣。GPU cleanup 仍遵循 C# disposal，可能覆蓋先前例外，不宣稱主／cleanup 診斷聚合。

## 整合與驗證

Driver 與 decoder v2 已按 base／candidate SHA-256 安裝，靜態獨審 PASS。GPU／Timer 最終靜態獨審 PASS 並完成安裝，三份新測試均已 stage。三組新測試宣告 20＋42＋32 案，target01 已實際展開並全部通過（94/94）。來源 AST 為 739 服務／1,858 C#／815 測試檔，7,895 Fact（含 7 Property）＋824 Theory＝8,719 方法；不是執行期案例或完成率。

已一次建置測試與 CLI，集中驗證 decoder／driver／GPU／Timer、消費端與來源／文件守門。因涉及低層 reader，定向失敗處理與 scanner／文件對帳後，另跑一次全套以取得本批實證；不逐方法跑 full。結果以新 TRX counters 記錄，不推算全套數或預填通過。

本批開始前最近單輪全綠 full 為 R404 的 11,570；R405–414 的 11,953/11,954 與其後 33/33 分帳，R415–431 收尾為 689/689。R364 blocked、DWPD 暫緩。

## 證據入口

WORK：`work/u10000-20261201-night/`。

- 安裝：`reader-batch-intake.json`、`reader-batch-decoder-intake.json`；native 安裝另記。
- 候選／獨審：`next-defects/driver-response-batch/v1/`、`decoder-bounds-batch/v2/`、`native-status-batch/v1/`。
- 執行：`run-reader-batch.py`，沿用隔離輸出 `bin/U10000_20261202_batch10/`。
- 結果：`evidence/reader-*`。runner 只對所列變更輸入做前後 hash 觀察，不是全庫 freeze；輸出 DLL 為階段結束後觀察，不宣稱 DLL 前後 freeze。


## target01 與 scanner 對帳

測試／CLI 建置 exit0。target01 實跑 1,065 項，1,064 通過／1 失敗／0 略過；唯一失敗為舊 scanner ledger。按實際 export 精確移除 GpuDeep.ReadVdisp 與 Timer.QueryTimerResolution 兩個 zero-on-error 身份，127→125，零新增，其餘 metadata／順序保留。原 TRX／失敗與 input hash 前後零漂移保留於 evidence/reader-target01；對帳見 reader-batch-ledger-reconciliation.json。接續 full01 已取得 12,094/12,094，結果另節記錄，不改寫本次 target 失敗。

## full01 完整實跑

reader-full01 已實跑 **12,094/12,094**、0 失敗／略過，exit0。TRX 時間 2026-12-02T12:17:03.8986351+08:00 至 2026-12-02T12:26:30.9632691+08:00，共 23 個列入輸入前後 hash 無漂移。root 另直接讀 TRX 核對 12,094 個 UnitTestResult 均 Passed，新三類仍為 20＋42＋32＝94/94；TRX SHA-256=512927ed6f99ffe81b74b163f58f8fa2214dc7223b438ebf12c98f1e8a178ce7。scanner export 與 ledger 都是125項，未新增身份。

完整基線由實際 TRX 更新為 12,094。此 run 沿用 target01 的已建置產物；兩階段結束時觀察的輸出 DLL hash 相同，不是前後 DLL freeze。target 與 full 間的帳冊／交接文字變動見 reader-full01-qualification.json；沒有用推算更新案例數，也不宣稱真實原生／全平台認證。最終基線及生成文件已由 close01 小範圍重建／守門驗證，結果如下。

## close01 收尾

基線與公開文件同步後，測試／CLI 重建均 exit0；來源追蹤、scanner、README／百科統計與公開文件守門實跑 **57/57**、0 失敗／略過，列入輸入前後 hash 無漂移。TRX 時間 2026-12-02T12:31:20.4916531+08:00 至 2026-12-02T12:31:47.0906675+08:00。完整回歸 12,094/12,094 與這次 57/57 分帳，不相加。生成器兩項 --check 已通過，百科歷史第11部 SHA-256 不變。證據見 evidence/reader-close01/；本節為結果登錄，其後不為文字收口再跑全套。

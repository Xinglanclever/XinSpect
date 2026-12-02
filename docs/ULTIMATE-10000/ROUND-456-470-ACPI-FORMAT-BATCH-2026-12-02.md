# R456–470：ACPI 格式與缺值投影批次

日期：2026-12-02，Asia/Singapore。來源版本 3.36，不建立 release/tag。依使用者最新指示，約 15 個相關修正位置集中建置與定向回歸；位置數不是獨立根因數、測試案例數或 U10000 完成率。

## 本批範圍

| 位置 | 修正及適用範圍 |
|---|---|
| R456 DMAR scope 格式 | 6-byte 固定標頭加可變 PCI path，保留型別化欄位；不再把不同欄位拼成起訖裝置。 |
| R457 DMAR 位址寬度 | Host Address Width 先擴寬再加一；保留原始 header API。 |
| R458 DMAR INCLUDE_ALL | 僅涵蓋同一 segment；沒有全域裝置清冊時不聲稱完整覆蓋。 |
| R459 DMAR ATSR | ALL_PORTS 清除表示顯式 scope，並非整項停用。 |
| R460 DMAR 完整性 | 不將畸形／截斷表的完整前綴發布為完整成功；短簽章表如實回報讀取失敗。 |
| R461 DMAR bit2 | 更正 DMA 控制平台 opt-in 宣告措辭，不冒充已啟用隔離或安全保證。 |
| R462 SRAT processor domain | 正確拼接低 8＋高 24 位鄰近域。 |
| R463 SRAT generic | 固定 32 bytes、完整 raw16 handle、Flags@24；保留舊 positional API，舊 uint 明示不完整。 |
| R464 NFIT SPA | 無 cookie 前綴 56 bytes、宣告 cookie 至少 64 bytes；保留既有有界前綴容忍政策。 |
| R465 DSDT 投影 | X_DSDT 為零時保留 32 位 fallback；不從兩欄差異推論 RSDT/XSDT 或 OS 實際可達性。 |
| R466 電池滿充缺值 | 有來源但缺選用容量值時發布非空 Unknown，不觸發空字串正規化成 ReadError。 |
| R467 電池磨耗缺值 | 無法算出磨耗值時保留具體缺值原因與 null numeric。 |
| R468 電池循環缺值 | 選用 cycle 值缺席維持 Unknown、單位、來源及 null numeric。 |
| R469 FPDT 指標界線 | 分開 FPDT 指標記錄與外部 FBPT payload；未讀實體記憶體不捏造秒數。 |
| R470 WPBT 固定長度 | 固定前綴 52 bytes，檢查宣告長度及參數範圍；不把舊 48-byte fixture 當標準。 |

## 整合與驗證狀態

15 處已按候選／live base SHA-256 整合，五個工作包靜態獨審 PASS。兩份新測試／fixture 已加入 Git 追蹤。已完成一次本批測試／CLI 建置和定向回歸；實際失敗與修正記於下節，必要收尾已完成，下節分帳記錄。不逐修正重跑 full。

來源 AST：739 服務檔、1,864 C#、821 頂層測試檔；7,953 Fact（含7 Property）＋882 Theory＝8,835 方法。

最近一次完整全綠基線仍是 R432–441 實跑 12,094/12,094，不以本批新增來源宣告、方法數或定向結果加總改寫。本批執行結果以 evidence/acpi-format-* 的實際輸出為準；原始失敗保留，必要收尾通過另列。

## 邊界

本批是受限格式與 facts 投影修正，保留唯讀通路與既有風險閘門。raw 欄位與韌體宣告不等於已驗證的 OS 裝置身份、可用記憶體或隔離能力。沒有新增實體記憶體讀取、硬體寫入、重試或完整硬體矩陣驗證。各包披露的舊版相容、declared length／checksum 與其他型別解碼缺口仍保留。

SRAT／DMAR 舊 positional constructor／Deconstruct 保留不代表二進位 layout、record equality 或舊內容語意完全相容；舊錯誤起訖 scope 與不完整 handle 不再冒充完整身份。NFIT 60-byte 前綴容忍不代表它是標準長度。DSDT 只描述欄位選擇規則，不驗證實體樹或 OS 的實際選擇。

## 證據入口

WORK：work/u10000-20261201-night/。

- 候選／獨審：next-defects/dmar-format-batch/v1、srat-format-batch/v1、acpi-spa-dsdt-batch/v1、battery-missing-publication/v1、fpdt-wpbt-batch/v1。
- 整合收據：acpi-format-intake-*.json。
- runner：run-acpi-format-batch.py；沿用隔離輸出 bin/U10000_20261202_batch10/。
- 原始建置／TRX／scanner：evidence/acpi-format-*。runner 記錄所列變更輸入前後 hash，並非全倉庫 freeze；DLL hash 是階段結束觀察。

R364 blocked、DWPD 暫緩。百科歷史第 11 部原始 bytes 保留。

## target01 實跑與必要修正

測試建置與 CLI 建置均 exit0；分別80與6個警告、0錯誤。集中定向實跑645項：644通過、1失敗、0略過，exit1。31個所列變更輸入前後SHA-256零漂移；不是全倉庫或DLL前後freeze。實際TRX時間為2026-12-02T13:25:41.8490879+08:00至2026-12-02T13:26:08.6458672+08:00；精確結束時間與hash以qualification及原TRX為準。

唯一失敗為 AcpiDmarFactsTests.完整合法表的Unknown值與理由經snapshot及JSON保留，首斷言在原L360：對Present fact讀取不存在的unavailableReason，拋KeyNotFoundException。模型既定契約省略null理由；下一行對Present availability的相同假設亦按WhenWritingDefault靜態修正。Unknown的非空值／具體理由／null numeric、typed snapshot逐欄相等與JSON trust／數值斷言仍保留。這是新測試預期錯誤，沒有修改serializer或生產邏輯，也不把未走到的斷言算作原失敗實證。

同輪實跑：DMAR decoder34/34、facts34通過/1失敗；SRAT39＋25、SPA/DSDT30、電池facts21、FPDT30、TPM2/WPBT35均全數通過。其他來源／快照／公開文件／SpecRef與scanner守門均在645項內。scanner實際export與ledger125個四欄身份完全相同、零新增／移除，ledger未寫入。

執行證據：evidence/acpi-format-target01/、acpi-format-target01-qualification.json、acpi-format-ledger-verification.json。必要收尾已重建測試，執行修正過的DMAR及來源／公開文件／SpecRef／scanner守門；結果如下，不為此測試預期修正重跑完整基線。

## close01 收尾結果

修正新測試JSON預期後，測試建置exit0；沒有其他生產碼改動。收尾實跑158/158、0失敗／略過，exit0；其中DMAR decoder34/34及facts35/35全部通過，target01的唯一已知失敗已關閉。沒有為測試預期或文件收口重跑full，也沒有把644與158加成一次完整全綠。

本輪TRX時間：2026-12-02T13:29:41.1699207+08:00 至 2026-12-02T13:30:06.6696758+08:00。SHA-256：880d650b460487f70c7feb53f0f6fc53aa395cd9c16d964134619ec29e25c87e。31個所列變更輸入前後hash零漂移。證據：evidence/acpi-format-close01/、acpi-format-close01-qualification.json。最終結果文字在本輪輸出後據實補記；其餘來源／生成文件內容未再變更。

完整全綠基線仍12,094；scanner ledger未變。下一批已確認TPM capability回應範圍及TCG event-log格式候選，仍在WORK準備、未整合或執行，不記作本批完成。版本仍3.36，無release/tag。

# R471–482：TPM 回應、事件日誌與重放批次

日期：2026-12-02，Asia/Singapore。來源版本3.36，不建立release/tag。依使用者最新要求，把相關修正合併建置與定向回歸；下列是12個修正位置，不是12個獨立根因、新功能或U10000完成率。

## 本批修正位置

| 位置 | 修正及範圍 |
|---|---|
| R471 capability count | 回傳含count的TPML清單，讓既有algorithm/property消費端讀到正確首欄。 |
| R472 capability envelope | 完整10-byte錯誤標頭保留rc；成功至少19bytes，驗證實收／申報範圍及已知清單完整長度。 |
| R473 log framing | TBS PC Client日誌首筆legacy SpecID03，其後Event2；獨立LE讀取器，不改TPM命令BE格式。 |
| R474 digest framing | 長度來自SpecID算法表；未知算法保留rawbytes，重複／缺漏／矛盾表不猜。 |
| R475 parse failure metadata | 保留完整前綴並區分Malformed與Unsupported；資源上限明示為本版政策。 |
| R476 full-log facts | 失敗走訪不發布完整log計數；保留非空原因與null numeric。 |
| R477 partial statistics | 零事件失敗維持失敗分類；非空前綴只發布明示為部分的觀察統計。 |
| R478 failed replay input | 走訪失敗在任何PCR讀取前退出，不從前綴製造Present比對。 |
| R479 PCR0 seed | 普通static啟動模型使用正確PCR0 seed，不再預設全FF。 |
| R480 StartupLocality | 保留raw event payload並辨識可支持的前置StartupLocality；metadata不明時不猜。 |
| R481 replay scope | 區分static PCR及需其他reset／DRTM模型的PCR，避免越界比較。 |
| R482 comparison summary | 無可比較值不發布成功零值；保留逐PCR不可比較原因與模型界線。 |

## 整合與驗證狀態

三個工作包已靜態獨審PASS並整合。共用Tpm2.cs／TpmFactsTests.cs以原base做雙向結果一致、無衝突的三路合併，PCR增量精確套於log候選；完整readback及pins記在intake。集中執行結果見下方；靜態審查與實跑證據分帳。

新測試來源已精確加入Git追蹤以供原有TrackedSources守門。正式執行由root集中完成；新測試實際通過81＋47＋59＝187個展開案例。最近完整全綠基線仍是R432–441實跑12,094/12,094，不由本批方法或定向數字推算。

## 範圍及限制

純解碼／注入消費端不等於真TBS或實機硬體驗收。沒有新增TPM寫入、clear、重試或硬體負載；舊public positional constructor／Deconstruct保留，不代表record equality或serialized shape不變。GetCapability moreData仍只回目前頁，沒有新增完整分頁盤點。

成功解析僅表示所支持格式下bytes完整，不證明量測鏈、事件來源、payload意義、啟動狀態或裝置安全。PCR重放只報告可支持模型下的比較，不能據此裁定入侵、遠端認證或全平台正確。R364仍blocked、DWPD期間／精度暫緩。

## 證據入口

WORK：work/u10000-20261201-night/。

- next-defects/tpm-capability-batch/v1/、tpm-log-format-batch/v1/、tpm-pcr-replay-batch/v1/。
- tpm-batch-intake-*.json：精確base／候選／獨審及整合readback。
- run-tpm-batch.py、evidence/tpm-batch-*：執行時保存原始建置日誌與TRX，不預填通過。

所列變更輸入前後hash與實際scanner結果另由本輪輸出記錄；不是全倉庫或DLL前後freeze。百科第11部歷史bytes保留，舊PCR0全FF與強訊號說法已由目前勘誤撤回，不重寫歷史內容。

來源AST：739服務／1,871 C#／828測試檔；8,001 Fact（含7 Property）＋920 Theory＝8,921方法。

## 實際集中驗證

| 回合 | 實證 |
|---|---|
| tpm-batch-target01 | 測試專案編譯失敗：新TpmReplayStartupTests缺System.IO，MemoryStream/BinaryWriter各一CS0246；80警告。CLI與測試均未啟動，原始build.log保留。 |
| 編譯修正 | 僅補using System.IO；沒有因此變動生產邏輯。差異與前後SHA見tpm-batch-compile-fix.json。 |
| tpm-batch-target02 | 測試／CLI建置均exit0，分別80／6警告、0錯誤；實跑516/516、0失敗／略過。 |
| 新類別 | capability 59＋12＋10＝81；log 40＋7＝47；startup59；共187/187，包含於516，不重複加總。 |
| scanner對帳 | export與ledger均125個精確(File,Member,Rule,Fingerprint)身份，零新增／移除；ledger未寫。 |
| 輸入範圍 | 28個所列變更檔前後SHA256零漂移；不是全倉庫freeze，DLL僅回合末觀察。 |

完整全綠基線保持R432–441的12,094/12,094；不以本批定向或新增案例推算。未執行Category=RealHardware。原始結果、TRX、資格檢查及scanner比較見WORK/evidence/tpm-batch-target02與tpm-batch-target02-qualification.json。依使用者批次政策，文件收口只檢查來源／公開文件／scanner守門，不另跑full。

文件收口tpm-batch-close01沿用target02相同建置產物，以來源／公開文件／scanner守門實跑43/43、0失敗／略過；28個輸入前後hash零漂移，scanner身份仍125且完全一致。最後只補此實際結果與入口摘要，不重建或重跑full。

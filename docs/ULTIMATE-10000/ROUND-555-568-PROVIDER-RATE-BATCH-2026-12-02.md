# R555–568：提供者結果、GPU盤點與設定速率批次

日期：2026-12-02，Asia/Singapore。來源3.36，不發版／tag。依使用者要求集中14個相關修正位置再建置回歸；它們屬三個缺陷家族，位置數、宣告方法、執行案例與U10000完成率分帳。

| 位置 | 家族與修改 |
|---|---|
| R555 設定往返缺提供者 | 省略／null delegate不再製造schema0及未通過結果。 |
| R556 設定結果有效性 | supplied null／負版本／直接拒權與其他錯誤分開，真0及兩種bool保留。 |
| R557 設定摘要來源 | 明列呼叫端回報與未獨立執行範圍。 |
| R558 安裝器語言缺提供者 | 不再補一種語言，未接入為NotSupported／null numeric。 |
| R559 安裝器結果有效性 | supplied null／負數與直接拒權分類，真0及false仍是有效回報。 |
| R560 安裝器來源範圍 | 不把提供者摘要當獨立包盤點，保留原產品方向說明。 |
| R561 多GPU reader失敗 | 正式查詢不再catch製造成功零盤點。 |
| R562 多GPU完整性 | 同一loop的factory／列舉／屬性／清理失敗不發布部分值。 |
| R563 多GPU有界分類 | 在原worker內分類直接拒權，保留timeout與固定診斷。 |
| R564 多GPU計數guard | 公開負數拒絕，完整成功空集合與原vendor heuristic保留。 |
| R565 記憶體額定補值 | RatedSpeed不再填成ConfiguredSpeed。 |
| R566 記憶體速率覆蓋 | 任一回傳installed row缺設定速率，停用全機比較基礎。 |
| R567 頻寬設定值說明 | PeakNote明列WMI設定、Reported、最低值與通道假設。 |
| R568 頻寬缺值判讀 | Judge缺值文字同步真來源，保留實測頻寬且不給效率百分比。 |

## 來源、界線與整合

封存TRIAGE在WORK/next-defects/next-after-edid-batch/TRIAGE.md，三包lifecycle-result-batch、gpu-multi-reader-batch、membandwidth-configured-batch的v1互不重疊。Root核對baseline／新test absence、作者與獨審後集中整合；收據provider-rate-batch-intake-*.json。候選靜態宣告不是實跑結果。

Lifecycle只改CfgMigrateFact與I18nFact，保留公開nullable delegates、五鍵順序及其他三個producer。未接入NotSupported，supplied null沿原ReadError；非負版本／語言數與兩個bool不被當成缺值，負數在producer拒絕。Source／Value表明呼叫端結果、未驗證對象／方法／來源更新時間；MeasuredAtUtc僅投影時刻。不實施往返、安裝、包盤點或registry採集。直接拒權按本地provider-summary契約，不遍歷inner／Message；固定模板可帶直接type名，不宣稱全域privacy filter。

GPU只改GX-010及其Collect initializer。ReadMultiRows保留同一WMI query，managed seam與正式來源共用唯一計數loop；錯誤傳到fact，成功完整空列舉仍可為0。GuardMultiFact在既有TryRun worker內投影狀態，不增加查詢／重試／硬取消；同步直接Fact仍可等待。其他13 producer、R440、public API、timeout與原vendor啟發式保留，不認證GPU實體身分或實際多GPU模式。C# cleanup仍可能覆蓋先前例外，未新增診斷聚合。

MemBandwidth沿既有單次GetMemoryModules，純selector只檢回傳CapacityGB>0列的設定值完整性，不是證明所有實體模組已盤點。保留capacity filter、Query／Num舊fallback與ReadModuleFacts安全catch；額定能力不能補缺設定。完整設定集合沿既有最低值／每模組一通道的假設算式，未改工作負載、取消、量測或公式。BuildPeakNote供RunAsync真共用，DeepBench仍消費同一PeakNote；不捏造CLI硬體fact接線。舊MathTests僅一個錯誤來源字串assert隨正確語義更新，未減弱行為斷言。

主要依據是本地工程憲法與METHODOLOGY既有六態／提供者／WMI設定契約。另實讀快取DMTF DSP0134 3.8.0實體頁100–101：Type17 Speed是maximum capable，Configured Memory Speed是設定值，0000未知；PDF SHA256 41abb49b4510b71ba3418136b4359e14c3173a718b970fd8546f92c5ae1a5138。來源URL與承接快取、原下載時間未確立的限制見TRIAGE的primary/PROVENANCE.json；沒有新下載或把此語義來源說成即時WMI驗證。

## 驗證安排與限制

新managed cases經真實Fact／Collect／snapshot／JSON與正式共用row loop／速率selector／文字helper。它們不是安裝器、完整CLI、原生WMI、壓測或硬體矩陣，未呼叫RunAsync啟動負載。只在相關修補累積後集中build／target，保留實際失敗再修必要範圍；scanner按真export對帳，不預填身份減少。最近完整全綠仍R432–441的12,094/12,094，不由本批定向推算；不為文件再跑full。列出變更輸入的hash不是全庫freeze，DLL只記回合末觀察。R364 blocked、DWPD暫緩。

來源AST：739服務／1,890 C#／847測試檔；8,107 Fact（含7 Property）＋1029 Theory＝9,136方法。

## 集中執行結果

provider-rate-batch-target01：測試建置exit0（80警告／0錯誤）、CLI建置exit0（6警告／0錯誤）；實跑378項，377通過／1失敗、0略過。唯一失敗是舊scanner ledger對不上已修來源；LifecycleResultTruthTests 52/52、GpuMultiReaderTruthTests 63/63、MemBandwidthConfiguredSpeedCompletenessTests 15/15，合計130個新增展開案例通過，不是130個獨立缺陷。18個所列變更輸入前後SHA-256零漂移；非全庫或DLL freeze。原始TRX、失敗與qualification保持不變。

實際export123、原ledger125：CfgMigrateFact與I18nFact兩條constant-default-probe已消失，精確移除；ReadModuleFacts仍有安全catch回零，其呼叫同selector後body hash改變，所以僅替換既有zero-on-error指紋，保留原pending-review、Reason及順序，不把它當新增／修復缺陷或核准豁免。精確身份層為3移除／1加入，方法規則層為2移除／0新增／1指紋更新；其餘metadata與13個by-design不變。沒有降低scanner規則或測試斷言。收據provider-rate-batch-ledger-reconciliation.json。

收尾沿用本次成功build產物，只驗來源／公開文件／scanner必要守門；結果另記，不為此重跑full。完整全綠基線仍12,094/12,094。原始失敗和收尾不合併為一次全套全綠。

provider-rate-batch-close01：沿用target01成功產物，不重建；來源／公開文件／scanner必要守門43/43、0失敗／略過。19個所列輸入前後hash零漂移，scanner／ledger123個精確身份完全一致、零新增／移除。生產碼與測試保持target01，只有台帳與文件收口；原target01的1個舊ledger失敗已關閉且保留證據，不將兩輪拼成完整全綠。最終只補本段實際收尾文字，不為此重跑全套。

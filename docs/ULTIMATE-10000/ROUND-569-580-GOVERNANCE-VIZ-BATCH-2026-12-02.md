# R569–580：知識／圖表提供者與真實遙測分位數

日期：2026-12-02，Asia/Singapore。來源3.36，不發版／tag。依使用者要求集中12個相關修正位置再建置回歸；它們屬三個缺陷家族，不把位置、方法、執行案例或scanner身份當U10000完成率。

| 位置 | 家族與修改 |
|---|---|
| R569 Knowledge缺提供者 | 不再捏造離線包v1及已有雜湊。 |
| R570 Knowledge結果來源 | supplied null／直接拒權與其他錯誤分開，兩個HasHash旗標保留為回報。 |
| R571 Corpus缺提供者 | 不再把未接入誤說已知空集合，與supplied零樣本分開。 |
| R572 Corpus計數與來源 | 負數在producer拒絕，保留真零N/A、正數與兩個Redacted旗標。 |
| R573 Radar假目錄讀取 | 不從cap鍵目錄推導所有軸都有值。 |
| R574 Radar結果界線 | supplied null／零軸原N/A、負計數拒絕、有值數真零保留。 |
| R575 Zoom假預設 | 缺提供者不再製造0樣本／2點視窗，保留供應真零。 |
| R576 Theme假預設 | 不再固定Default／淺色，保留呼叫端true／false回報。 |
| R577 遙測來源讀取 | 正式ReadLatency改用Session.Scans既有有界副本，不再把平均複用為分位數。 |
| R578 遙測分位算式 | 同production純helper使用既有HistorySeries.Percentile線性插值。 |
| R579 遙測有效性 | 空樣本先處理，負數／非有限耗時或無效樣本數不發布成功數字。 |
| R580 遙測來源範圍 | 本機ReloadInto掃描耗時推導與caller分位摘要分開，不冒稱全app／每頁量測。 |

## 來源與整合

TRIAGE與observed pins見WORK/next-defects/next-after-provider-rate/。Governance N1與N3由同一owner維護同檔候選，Visualization N2另一owner；兩包在v1封存，root核對baseline、新test absence、作者與獨審後集中整合，收據governance-viz-batch-intake-*.json。本批只改兩個既有facts service與focused新回歸，其他producer、公開delegates與Collect鍵順序保留。

Knowledge／Corpus缺delegate為NotSupported／Unknown trust／null numeric；supplied null保留ReadError。有提供者回報的Corpus零仍N/A、不建構空包；正數與Redacted=false保留原政策文字，不新增上傳、hash驗證、包盤點或遮蔽器。成功來源只稱caller摘要，身份、範圍與來源更新時間未獨驗；投影時刻不代表來源freshness。

Radar／Zoom／Theme同樣區分缺來源與有效真零／false。Radar的supplied null、零軸保留原N/A，Zoom／Theme supplied null保留ReadError。count僅拒絕各自負數，不新增withValues<=axes或window<=samples等跨欄政策。移除假的cap目錄來源，不新增CapabilityMatrix回授、HistoryStore或ThemeService/WPF接線；八個Collect鍵及其餘五個producer／真UI不變。這不是交付三張新互動圖表。

P95正式reader將SelfTelemetry.Session.Scans送到同一個純計算helper，沿用lock下副本與500筆ring上限；既有HistorySeries.Percentile按排序位置(p/100)*(n-1)線性插值。非對稱10/20/30/100ms的平均40不等於p50=25與p95=89.5。空集合先處理，不拿通用Percentile(empty)=0當真樣本；無效duration整組拒發、不靜默丟列。本機值標Derived、caller分位摘要Reported；來源限定ReloadInto掃描耗時與該有界樣本，不代表app冷啟動、每頁或全歷史p95。不改SelfTelemetry的Summary平均API、Session啟用預設、RecordScan、存檔格式或ring行為；不在測試啟用／清空global Session。

所有新錯誤分類只看直接type／code與既有exact HRESULT契約，不解析Message或遍歷inner，不增加retry、硬取消、原生讀取或網路。來源為本地憲法／METHODOLOGY六態與既有SelfTelemetry／HistorySeries實作；未新增外部下載或規格驗證宣稱。

## 驗證安排與限制

focused managed回歸包含真Fact／受控Collect／snapshot／JSON、同production分位helper算式與default source wiring守門。helper實算不是對global Session的真ReloadInto或完整executable CLI採集驗收；未執行WPF、原生硬體或硬體矩陣。本批相關位置累積後集中build／target；scanner按實際export精確對帳，保留原始失敗，不預填身份減少。最近完整全綠仍R432–441實跑12,094/12,094，不由本批定向推算、不為文件收口重跑full。所列變更輸入hash不是全庫freeze；DLL僅回合末觀察。R364 blocked、DWPD暫緩。

來源AST：739服務／1,893 C#／850測試檔；8,114 Fact（含7 Property）＋1054 Theory＝9,168方法。

## 集中執行結果

governance-viz-batch-target01：測試建置exit0（80警告／0錯誤）、CLI建置exit0（6警告／0錯誤）；實跑540項，539通過／1失敗、0略過。唯一失敗是舊scanner ledger對不上已修來源；GovernanceProviderTruthTests 49/49、GovernanceLatencyTruthTests 60/60、VisualizationProviderTruthTests 50/50，合計159個新增展開案例通過，不是159個獨立缺陷。15個所列變更輸入前後SHA-256零漂移；非全庫或DLL freeze。原始TRX、失敗與qualification保持不變。

實際export119、原ledger123：KnowledgeFact／CorpusFact／ThemeFact／ZoomFact四條constant-default-probe已消失，精確移除；零新增／指紋替換，其餘metadata及順序與13個by-design保持不變。Radar原無此條身份，不因此推算缺陷或能力數。沒有降低scanner規則或測試斷言。收據governance-viz-batch-ledger-reconciliation.json。

收尾沿用本次成功build產物，只驗來源／公開文件／scanner必要守門；結果另記，不為此重跑full。完整全綠基線仍12,094/12,094。原始失敗和收尾不合併為一次全套全綠。

governance-viz-batch-close01：沿用target01成功產物，不重建；來源／公開文件／scanner必要守門43/43、0失敗／略過。16個所列輸入前後hash零漂移，scanner／ledger119個精確身份完全一致、零新增／移除。生產碼與測試保持target01，只有台帳與文件收口；原target01的1個舊ledger失敗已關閉且保留證據，不將兩輪拼成完整全綠。最終只補本段實際收尾文字，不為此重跑全套。

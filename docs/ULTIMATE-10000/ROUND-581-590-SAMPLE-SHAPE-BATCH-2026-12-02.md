# R581–590：季節／分群樣本形狀與抖動摘要有效性

日期：2026-12-02，Asia/Singapore。來源3.36，不發版／tag。依使用者要求集中10個修補位置再建置回歸；本批是三個既有公開managed producer的有效性家族，位置、方法、案例與scanner身份均不是U10000完成率。

| 位置 | 家族與修改 |
|---|---|
| R581 Season空日間 | 不再以DefaultIfEmpty(0)製造日間均溫。 |
| R582 Season空夜間／雙空 | 明示欠缺哪側樣本，N/A／nullnumeric。 |
| R583 Season有效算式 | null集合／非有限樣本與計算溢出ReadError；真零、負攝氏與不等長有效。 |
| R584 Pattern集合缺失 | 缺Samples／Sizes／Centers分清，避免probe catch以外拋例外。 |
| R585 Pattern多群形狀 | multi-group數量與兩向量長度相符且非空，先於index／Max。 |
| R586 Pattern有效數字 | 負群數／負size／非有限中心／潛在成功的非有限sample及溢出拒絕。 |
| R587 Jitter樣本基礎 | 非正樣本數不再只有警語卻發布Present。 |
| R588 Jitter毫秒摘要 | p50／p95／jitter各自有限非負，不能把NaN藏在文字。 |
| R589 Jitter損失比例 | loss有限且在閉區間0..1，真零及端點保留。 |
| R590 Jitter狀態傳遞 | 明確ReadError／nullnumeric通過Collect與snapshot／JSON；原opt-in N/A及低樣本警語不變。 |

## 來源、邊界與整合

候選和primary provenance見WORK/next-defects/next-after-governance-percentile/。Season／Pattern由同一owner封存，Jitter由另一owner封存；各有獨立靜態覆核。Root核對base與候選hash、完整差異／fixture、公開API及consumer後集中套用，收據sample-shape-batch-intake-*.json。只改SeasonFact、PatternFact與JitterFact及必要delegate XML；siblings／Collect形狀／演算法保留。

Season仍先保留null／throw與不足14天N/A；足夠日數但缺一側或兩側樣本均不能計算日夜差。null集合及非有限輸入／結果ReadError。原day-minus-night模型、成功Derived／°C、真[0]/[0]、負攝氏、不等長兩群均保留；不新增日期對齊、來源採集或溫度範圍政策。

Pattern保留null／throw與不足30點N/A優先；null向量、負群數／size及非有限中心拒絕。非負0／1群仍N/A；只對multi-group成功路徑要求Clusters／Centers.Count／Sizes.Count相符非空，有限samples與有限spread。原成功Derived、群數numeric與呈現保留；不新增size總和、正size、負載範圍、cluster<=samplecount或分群演算法。

Jitter保留缺provider／returned-null／throw的原opt-in N/A，沒有網路或目標解析。有效摘要仍Measured／ms、numeric=jitter，1–19筆保留原警語，20門檻不變；本批只修基本值域，不變更既有trust契約、不加p95>=p50或100%loss與delay跨欄政策。錯誤理由固定，不回顯invalid數字或target。Samples僅caller宣告數量，不定義為送出／回覆／相鄰差。

## 驗證安排與限制

focused managed回歸直接使用既有公開Fact，受控Collect供應所有siblings以避免WMI／網路，並驗snapshot／JSON的state／numeric／reason與零rejected替換。當前EvidenceLab default loaders只傳at，沒有注入這些非空壞資料；本批並未重現當前default桌面／executable CLI／native collector畸形輸入。來源依本地憲法、METHODOLOGY、實際模型及既有producer契約，未新增外部規格下載。

集中一次build／target，按實際scanner export對帳且保留任何原始失敗；必要收尾另記，不為文件收口再跑full。最近完整全綠仍R432–441實跑12,094/12,094；不由新增／定向案例推算。所列變更輸入hash不是全庫freeze，DLL僅回合末觀察；無RealHardware／硬體矩陣驗收。R364 blocked，DWPD暫緩。

來源AST：739服務／1,896 C#／853測試檔；8,126 Fact（含7 Property）＋1068 Theory＝9,194方法。

## 集中執行結果

sample-shape-batch-target01：測試建置exit0（80警告／0錯誤）、CLI建置exit0（6警告／0錯誤）；實跑281項，280通過／1失敗、0略過。唯一失敗是舊scanner ledger指紋對不上已修來源；SeasonSampleTruthTests 15/15、PatternShapeTruthTests 19/19、JitterSummaryTruthTests 31/31，合計65個新增展開案例通過，不是65個獨立缺陷。16個所列變更輸入前後SHA-256零漂移；非全庫或DLL freeze。原始TRX、失敗與qualification保持不變。

實際export與原ledger均119：SeasonFact／PatternFact／JitterFact仍有原有null-fallback語法，只因guard新增改變body指紋，按實際export精確更新三列Fingerprint；保留pending-review、Reason、所有其他metadata及順序，13個by-design不變。精確身份層3移除／3加入，方法規則層0移除／0新增／3指紋替換。沒有把它當新增或清除三個債項，也沒有降低scanner規則或測試斷言。收據sample-shape-batch-ledger-reconciliation.json。

收尾沿用本次成功build產物，只驗來源／公開文件／scanner必要守門；結果另記，不為此重跑full。完整全綠基線仍12,094/12,094。原始失敗和收尾不合併為一次全套全綠。

sample-shape-batch-close01：沿用target01成功產物，不重建；來源／公開文件／scanner必要守門43/43、0失敗／略過。17個所列輸入前後hash零漂移，scanner／ledger119個精確身份完全一致、零新增／移除。生產碼與測試保持target01，只有台帳與文件收口；原target01的1個舊ledger失敗已關閉且保留證據，不將兩輪拼成完整全綠。最終只補本段實際收尾文字，不為此重跑全套。

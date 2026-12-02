# R623–634：NVMe Identify量與spare有效性

日期：2026-12-02，Asia/Singapore。來源3.36，不發版／tag。依使用者要求集中12個相關修補位置後建置回歸；位置、方法、展開案例及scanner身份均不是獨立缺陷數或U10000完成率。

| 位置 | 修改 |
|---|---|
| R623 TNVMCAP寬度 | 使用完整16-byte unsigned little-endian容量。 |
| R624 高半部容量 | high-only不誤當全零未回報。 |
| R625 高低合值 | 不把high+low截成假的小容量。 |
| R626 容量相容 | 既有low64正值、真全零與短buffer政策保留。 |
| R627 MDTS量綱 | 基底改指CAP.MPSMIN，未取得它時不宣稱已核實傳輸bytes。 |
| R628 MDTS範圍 | 保留完整byte指數與既有支援界線，0只描述控制器MDTS不設限。 |
| R629 Spare域 | raw保留，0..100才是有效spare百分比。 |
| R630 Threshold域 | threshold獨立有效性，不錯套到允許>100的PercentageUsed。 |
| R631 正式reader | snapshot與WearSample保留raw及有效投影，各自不污染DUW／wear／hours。 |
| R632 Spare彙總 | all-null不造最低0%，mixed只列已知子集及coverage，真零保留。 |
| R633 錯誤代理 | 沿用<=10政策，部分未知不冒充完整正常；全未知不造count0。 |
| R634 空列狀態 | NvmeErrorFact無樣本為NotApplicable/nullnumeric，不稱已證沒有硬體；特定loader投影跟進。 |

## 來源、消費鏈與邊界

候選nvme-identify-spare-truth/v1依已交付R607–622基底處理三份production與兩新fixture，獨立靜態覆核後由Root核對exact base/candidate/hash集中整合。Primary是既有pinned本地libnvme-types.h／nvme.h；沒有本輪下載或upstream commit收據，不稱最新規格。TNVMCAP單位bytes、128bit寬度；MDTS以CAP.MPSMIN定義最小頁的2次方倍率；spare與threshold的0..100域與PercentageUsed各自分開。

SMART按鈕→ReadAsync→既有IOCTL bytes→DecodeNvmeIdentify／DecodeNvmeHealth→DiskSmart.Rows。容量保留完整無號值，不能以low64冒充完整量。Identify沒有CAP register輸入，不新增MMIO／driver讀取或捏造實際MDTS bytes；raw指數超出既有支援域仍明示。MDTS=0只表示控制器該欄未設限制，不涵蓋OS／驅動／命令堆疊其他限制。

ReadWear→NvmeHealth.Decode→FromNvmeHealth→WearFact／NvmeErrorFact；raw spare／threshold供診斷，nullable有效值才參與正常百分比投影。Wear的numeric仍是最高PercentageUsed，未知spare不抹掉有效wear／寫入量／hours；反向亦然。混合子集保留known min／固定<=10 count並明示coverage，不能把未知算正常。空reader結果只證明本次沒有可用樣本，不證實沒有NVMe硬體。沒有新增裝置threshold故障政策、fact key或schema。

## 驗證安排與限制

集中一次build／CLI與定向回歸，含raw128bit高位、MDTS支援域、spare／threshold域、all-null／mixed／valid-zero、PercentageUsed>100與前批DUW相容控制，以及既有驗機／時間線／runtime鍵集合與來源／公開文件／scanner守門。按實際export精確對帳，保留失敗，必要收尾分帳；未跑項目不能預填通過。

特定UseReaders／EvidenceLab loader測試隔離NVMe讀取，Collect仍有既有Boot EventLog支路；不稱全純managed或無I/O，斷言不依賴本機boot值。合成raw bytes不是原生IOCTL、WPF或硬體矩陣驗收。高位非DU health counters、ATA轉速保留值及error-log歷史措辭另在分診，不在本批認領。DWPD期間／精度仍暫緩，R364 blocked。

完整全綠基線仍R432–441實跑12,094/12,094，不由定向／宣告數推算；所列變更輸入hash不是全庫freeze，DLL只作回合末觀察。

來源AST：739服務／1,902 C#／859測試檔；8,161 Fact（含7 Property）＋1093 Theory＝9,254方法。

## 集中執行結果

nvme-identify-spare-batch-target01：測試建置exit0（80警告／0錯誤），CLI建置exit0（6警告／0錯誤）；實跑522/522、0失敗／略過。NvmeIdentifyQuantityTruthTests15/15與NvmeSpareProjectionTruthTests29/29，合計44個新增展開案例通過，不是44個獨立缺陷。15個所列變更輸入前後SHA-256零漂移，非全庫或DLL freeze。實際TRX／logs與qualification見WORK/evidence/nvme-identify-spare-batch-target01/及同名qualification.json。

當回合scanner export與ledger119個精確身份一致、零新增／移除，ledger SHA256 737fec1dee9403c348cd75beec4b6e72f3c98bcc0880fbf344ec946d7f474732未寫。必要收尾沿用成功產物，不重建或重跑full；完整全綠基線仍R432–441實跑12,094/12,094。收尾結果另記，不將兩輪合併冒充一次full。

nvme-identify-spare-batch-close01：沿用target01成功產物、不重建；來源／公開文件／scanner必要守門43/43、0失敗／略過。15個所列輸入前後SHA-256零漂移；scanner／ledger119個精確身份一致，ledger未寫。未將target與close拼成一次full，完整全綠基線仍12,094。最終僅補本段實際收尾文字，不為此重跑全套。

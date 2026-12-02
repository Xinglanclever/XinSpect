# R607–622：NVMe消費端狀態與PCIe取得有效性

日期：2026-12-02，Asia/Singapore。來源3.36，不發版／tag。依使用者要求集中16個相關修補位置後建置回歸；這些位置、方法、展開案例及scanner身份均不是獨立缺陷數或U10000完成率。

| 位置 | 修改 |
|---|---|
| R607 Wear metadata | 保留四位置建構子／deconstruct，另帶DUW狀態。 |
| R608 ReadWear投影 | 實際reader使用FromNvmeHealth，保留其他wear／spare／hours欄位。 |
| R609 Wear可用域 | 只接受舊相容／Reported狀態及有限非負GiB，未知enum不可用。 |
| R610 完整寫入總量 | 全部已知才列完整總量，合法零保留。 |
| R611 部分寫入量 | 顯示已知n/N小計與省略數，不稱完整總量。 |
| R612 全缺寫入量 | 明示不可用，不捏造0GiB；磨損證據仍保留。 |
| R613 加總溢出 | 不發布非有限寫入總量。 |
| R614 時間線 | 正式CaptureStorageAsync使用純投影，只省略不可用DUW，其餘四metric及身份／時間不變。 |
| R615 PCIe raw有效性 | 共用既有speed／width域與current<=max；Judge拒絕不成立比較。 |
| R616 PCIe摘要 | 從raw重新計算，未知coverage獨立列出，不信任外部Verdict／Severity。 |
| R617 頻寬條 | 只有有效比較及既有Gen1–5域顯示；Gen6比較／facts不變。 |
| R618 拓撲 | 無效own-link不保留偽成功，parent缺失仍與有效own比較分開。 |
| R619 驗機coverage | 實際Collect使用FromRows；任一returned row無效就不發整組聚合facts。 |
| R620 最劣列選擇 | all-valid時依raw寬度不足優先、其次速度，平手保留輸入次序。 |
| R621 錯誤取得狀態 | ReadOne保留原兩個nullable DWORD結果，不將讀取失敗轉成已觀察零。 |
| R622 錯誤投影 | 未讀來源明示未知；已知陽性與嚴重度保留，兩個真零才為原clean。 |

## 整合與正式消費鏈

兩個作者包nvme-state-followthrough/v1與pcie-acquisition-truth/v1各有完整diff、base／candidate pins與獨立靜態覆核。Root讀完整差異／fixtures／review，核對7路徑及44個context後整合。NVMe原19個context有5個、PCIe原27個有3個隨上一批SMART及文件更新；已按實際差異確認相容並記intake config，不能稱原context零漂移或全庫freeze。

WearFact／NvmeErrorFact的正式reader由FromNvmeHealth接同一typed decoder；HardwareEvidenceViewModel.CaptureStorageAsync接BuildStorageSamples。不可用DUW不再被兩個consumer當真零，wear numeric／availability／trust及其他metric維持；舊時間線資料不遷移，也沒有新增缺口marker。DWPD期間／精度政策未變。備用空間超域／all-null與Identify容量／MDTS為已分診下一批，不在本輪認領。

GUI PCIe頁→RefreshAsync→ScanAll→ReadOne／ApplyTopology／Summarize；MachineVerdictService→Collect→FromRows→原驗機引擎。shared validator沿既有speed1..6、width1/2/4/8/12/16/32與current<=max。summary只對有效raw比較計數；任一returned row無效時聚合facts保守省略，原缺依賴規則自然Unread。有效own-link不因parent缺失而失效；既有parent conflict只影響歸因。

ReadOne仍讀cap+0x08與0x04，wrapper保留nullable取得狀態，內部零mask只收已知陽性，不能證明未讀來源clean。舊ushort decoder、public row ctor、band fraction算式、capability walk／BDF／budget／AER／原生寫入範圍不改。coverage只針對ScanAll既有returned rows，沒有聲稱解決未返回裝置、既有both-zero省略、原子快照或完整硬體盤點。

## 來源與驗證界線

PCIe位元來源是本機已安裝SDK ntddk.h與wdm.h的pinned bytes；保留repo既有speed／width政策，沒有最新規格／下載／版本導入主張。NVMe依上一批已交付metadata與既有snapshot／timeline契約。27＋47個新案例是作者靜態展開清單，執行結果另記，不預填通過。

集中一次測試與CLI建置／定向回歸，包含新類、既有NVMe／PCIe／wear／timeline／驗機／runtime鍵集合及來源／公開文件／scanner守門；按實際export精確對帳，失敗保留，必要收尾分帳。未跑原生IOCTL／WPF／硬體矩陣，不以managed helper或靜態call trace冒充實機驗收。完整全綠基線仍R432–441實跑12,094/12,094，不由定向推算。R364 blocked。

來源AST：739服務／1,900 C#／857測試檔；8,156 Fact（含7 Property）＋1085 Theory＝9,241方法。

## 集中執行結果

pcie-nvme-followthrough-batch-target01：測試建置exit0（80警告／0錯誤），CLI建置exit0（6警告／0錯誤）；實跑752/752、0失敗／略過。NvmeStateFollowthroughTests27/27與PcieAcquisitionTruthTests47/47，合計74個新增展開案例通過，不是74個獨立缺陷。17個所列變更輸入前後SHA-256零漂移，非全庫或DLL freeze。實際TRX／logs與qualification見WORK/evidence/pcie-nvme-followthrough-batch-target01/及同名qualification.json。

當回合scanner export與ledger119個精確身份一致、零新增／移除，ledger SHA256 737fec1dee9403c348cd75beec4b6e72f3c98bcc0880fbf344ec946d7f474732未寫。必要收尾沿用成功產物，不重建或重跑full；完整全綠基線仍R432–441實跑12,094/12,094。收尾結果另記，不將兩輪合併冒充一次full。

pcie-nvme-followthrough-batch-close01：沿用target01成功產物、不重建；來源／公開文件／scanner必要守門43/43、0失敗／略過。17個所列輸入前後SHA-256零漂移；scanner／ledger119個精確身份一致，ledger未寫。未將target與close拼成一次full，完整全綠基線仍12,094。最終僅補本段實際收尾文字，不為此重跑全套。

# R649–659：PCI能力覆蓋與NVMe電源有效域／比較語意

日期：2026-12-03，Asia/Singapore。來源3.36，不發版／tag。依使用者要求累積11個修補位置集中驗證；三個家族、位置、方法、案例數均不是獨立缺陷數或U10000完成率。未啟動或重啟Agent。

| 位置 | 修改與正式消費端 |
|---|---|
| R649 PCI缺讀 | Collect分辨null／短頁與全FF空槽，無正向證據時不以缺讀證明六能力缺席。 |
| R650 PCI預算 | 保留64成功非空功能上限；只有下一個原本符合條件的位置未訪才標不完整，不加probe。 |
| R651 能力鏈 | additive Inspect分legacy／extended完整性與停止原因，Enumerate保留排序、未知ID、zero sentinel及已觀察prefix。 |
| R652 能力主體 | 已見表頭但主體短資料不變absence；正向解碼子集保留Measured／numeric並明示限制；DVSEC／MSI-X失敗可見。 |
| R653 NPSS | 0..31才為有效宣告，不合法不夾成32態；宣告數與完整PSD前綴分開。 |
| R654 PSD排名 | 四rank逐欄驗小於宣告數，保留原byte及其他有效欄；未提供metadata的舊initializer顯示未確認。 |
| R655 APST | source row budget、宣告domain及可得PSD分開，active target驗domain／NOPS；ITPT0停用且忽略target。 |
| R656 EXLAT參考 | 最大已報告非運作EXLAT只作參考，不稱最深或已進入。 |
| R657 低差值 | 保留500us及0.5比較分支，不把小差值推成未進入狀態，500us不是校準雜訊界線。 |
| R658 比較判語 | 保留基線／worst／rise及3倍門檻、severity數字；各已量測分支附數值／ratio與限制，不判因果、故障或合規。1／2徽章均Warning。 |
| R659 APST與UI | APSTA能力、APSTE啟用、本次轉換分開；缺feature原因未知；服務與三處既有XAML Text同步。 |

## 來源、設計與範圍

Root重新核對WORK/next-defects/pci-coverage-power-meaning/v1/PROPOSAL.md、本機libnvme-types.h的NPSS／PSD rank／maximum latency定義，以及Windows SDK 10.0.28000.0 nvme.h的APSTE與APST entries。PCI pointer／next header見同SDK wdm.h。它們是既有本機primary，沒有本輪下載，不稱最新上游。base hash、完整原檔與Root單獨覆核見該封包root-base-receipt.json、root-bases/及ROOT-REVIEW.md。不存在獨立reviewer通過或candidate測試證據。

五個production檔：PciCapabilities、PciCapabilityFactsService、NvmePowerDecoder、NvmePowerService及NvmePowerView.xaml。保留九facts的key／順序、既有APIs與required initializer欄位。PcieAerDecoder未改；回歸直接透過其正式DecodeAer驗證壞尾不抹去正向PCIe root header與有效source ID。

PCI範圍仍segment0／bus0與MaxFunctions64，不改MCFG授權、native reader、MMIO位址或bus擴張。無裝置全FF仍Unknown，缺讀且無裝置仍ReadError。六個extended facts的absence只依相關extended覆蓋，不由不相關legacy壞鏈否定。short或null／壞extended為ReadError；僅預算截斷為Unknown；完整有界absence為NotApplicable；body成功子集為Present，numeric明確是已觀察且成功解碼裝置數。

NVMe只解析已完整取得的PSD；合法宣告數不能以Rows.Count取代。APST服務以宣告N設定列數及目標domain，缺目標PSD保留NOPS未知；舊count-only入口不虛構NOPS。無APSTE查詢，收到表不證明啟用；未取得表不推定驅動拒絕。

首筆讀取耗時涵蓋主機排程、驅動與裝置，退出指定狀態的宣告最大延遲不是整條I/O耗時上限。保留MinBy IdleMs基線／MaxBy FirstReadUs最慢樣本與差值，既有500us／0.5／3分支及0／1／2值；不由量級宣稱進入、原因、故障或合規。selected-drive identity、generation、busy、reentrant publication與revocation邏輯不變。XAML只改三個既有Text，layout／binding／style／wiring保留。

## 驗證安排與界線

集中測試／CLI建置及相關定向回歸，原始失敗保留，只按實際失敗補必要收尾。新增fixture包含合成PCI頁、MCFG及managed NvmePowerService入口；既有identity全部回歸，NVMe頁清單樣板煙霧測試另以真WPF綁定檢查。沒有native IOCTL／MMIO／硬體矩陣實跑。

完整全綠基線仍R432–441實跑12,094/12,094，不由本批定向推算。本批所列輸入hash不是全庫或DLL freeze；DLL只回合末觀察。R364 AuditLog blocked、DWPD期間／精度deferred，不改版本或發版。

來源AST：739服務／1,906 C#／863測試檔；8,184 Fact（含7 Property）＋1113 Theory＝9,297方法。

## 集中執行結果

pci-power-meaning-batch-target01：測試專案／CLI建置exit0（80／6警告、0錯誤）；TRX實跑1,135/1,135、0失敗／略過。新增PciCoveragePowerMeaningTruthTests 55/55、未改原NvmePowerIdentityTests 32/32、NvmePowerDecoderTests 12/12、NvmeIdleVerdictTests 8/8及NVMe頁WPF清單樣板1/1通過。WPF樣板只支持本次合成資料的綁定與建構，不等於全頁視覺／真硬體矩陣。

TRX SHA-256 fbafe1e12d19c265164025a4ad6f639096fc61843dd16117ec10c41a8dd56c1b；開始2026-12-03T00:12:53.8099033+08:00、結束2026-12-03T00:14:32.6575721+08:00。19個所列task輸入前後hash零漂移；範圍不是全庫或DLL freeze。當回合scanner export／ledger均119個精確身份、零新增／移除，ledger未寫，SHA-256 737fec1dee9403c348cd75beec4b6e72f3c98bcc0880fbf344ec946d7f474732。原始結果、命令、TRX及qualification在WORK/evidence/pci-power-meaning-batch-target01/與WORK/pci-power-meaning-batch-target01-qualification.json。

XAML XML逐節比較確認只有三個既有Text attribute改動，其餘XML結構／屬性／文字相同，收據WORK/pci-power-meaning-batch-xaml-scope.json。唯讀AER decoder與原identity／UI fixture未改。Root已逐檔自行覆核，沒有獨立reviewer或Agent。

最終文字以一次必要close01來源／公開文件／SpecRef／scanner守門驗證，沿用同一建置產物，不另跑full；實際結果保存在WORK/evidence/pci-power-meaning-batch-close01/及WORK/pci-power-meaning-batch-close01-qualification.json，尚未發生的結果不預填。本記錄target01通過並非新的full基線。

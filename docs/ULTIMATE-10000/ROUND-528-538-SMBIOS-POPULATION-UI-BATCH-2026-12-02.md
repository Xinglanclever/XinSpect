# R528–538：SMBIOS 母集合、完整性與 UI 來源批次

日期：2026-12-02，Asia/Singapore。來源3.36，不發版／tag。依使用者指示，集中11個相關修正位置後驗證；不是11個獨立缺陷、功能或U10000百分比。

| 位置 | 修改與邊界 |
|---|---|
| R528 合法舊DIMM | Type17合法15h容量與寬度不再被選用Part Number欄位門檻排除。 |
| R529 未解容量 | 真正空槽與未知／缺擴充容量分開；未解母集合不發布完整count／total。 |
| R530 選用身份 | 各字串欄獨立驗界；缺值省略該身份fact，不以佔位符製造混批／重複序號。 |
| R531 ECC覆蓋 | 正面寬度證據保留；否定ECC需要完整母集合與全部有效寬度。 |
| R532 短插槽 | 觀察到短Type9時，slot與M.2四鍵不再成功假零。 |
| R533 插槽部分列 | 合法與畸形混合不發布倖存子集的完整count或明細。 |
| R534 OEM宣告 | Type11先驗Count欄與實際string-set一致，不從矛盾資料發布完整字串數。 |
| R535 OEM部分列 | 混合畸形列不合計成完整成功；清單的Sensitive保持。 |
| R536 Type42缺席 | 未提供Type42不能推論沒有BMC，保留Unknown與null numeric。 |
| R537 UI選用欄 | Type4合法23h序號／型號不再被較晚28h counts門檻吞掉。 |
| R538 UI時脈 | 直接UI標籤區分插槽支援最高時脈與開機時處理器時脈，數值／單位不變。 |

## 整合與來源

三包為WORK/next-defects/smbios-memory-population-batch/v1、smbios-deep-format-batch/v1及smbios-ui-processor-batch/v1。Root先核所有live base／候選／獨審hash與相依，再逐byte整合與讀回；收據smbios-population-ui-batch-intake-*.json。各獨審為靜態結果，執行另依原始log／TRX分帳。

官方本機DMTF DSP0134 3.8.0，PDF SHA256 41abb49b4510b71ba3418136b4359e14c3173a718b970fd8546f92c5ae1a5138。Memory以§7.18／Table75及Extended Size定義為基礎；Deep依Type9／11／38／42表；UI依Type4 Table21的版本、欄位及時點定義。各作者與獨審實際讀取頁數／方式見其REPORT，不把靜態primary核對稱作原生採集或實機驗證。

Memory仍是VerifyFact契約：缺必要事實依既有VerifyEngine→Unread，不改schema或放寬規則。正容量已知子集可保留獨立速度／正面ECC及安全身份證據，身份Method標示母集合不完整；完整count／total不刊。逐欄身份保護是放寬舊格式母集合所需的相鄰防護，不另增獨立缺陷數。已供應序號literal、速度取max與Type16第一筆scope政策保持，未做跨array關聯或全域placeholder重寫。

Deep保留13keys／順序與各無結構既約；只將觀察到的Type9／11畸形局部降級。Type11至少容納Count並逐列對照，未來格式尾部不因本批而拒絕，不按Count截斷矛盾多餘字串冒充正確。Type42只界定本表未提供host-interface證據，不新增Type38 decoder或IPMI／Redfish／網路probe。舊OEM helper的Count0配兩字串屬不合規fixture，僅修其Count，原數量／敏感斷言保留。

Root靜態檢查發現初稿mctl改Unknown卻仍給空Value，會違反HardwareSnapshotService的Unknown非空值契約，經NormalizeFacts／ValidateFact後轉成RejectedFact／ReadError；不是HardwareFact建構子直接改state。候選只補固定非空狀態值，保留reason／null numeric，並增強同一既有理論測試的snapshot保存斷言。這是編譯前靜態發現與修正，不記作一次執行失敗，也未放寬validator。

UI修正的是SmbiosService.Processor的獨立直出消費者，並非重做上批SmbiosProcessorFactsService。serial／part仍各自guard；移動與其無關的counts早退位置，未更動counts helper、status、來源取得或UI版面。Max Speed描述system/socket能力，Current Speed是system boot時值；本批不新增即時輪詢、CPUID替代或實際動態時脈認證。

## 驗證安排

三包raw table→實際parser→production consumer集中回歸；Memory經From與真正MachineVerdictService.Build／VerifyEngine，UI經supplied-row SmbiosService→Processor，皆不調FromLive或native。合成資料不是硬體矩陣，Category=RealHardware排除。新增宣告與實跑案例分帳，以TRX為準。

完整全綠基線仍R432–441的12,094/12,094，本批不重跑full，也不從定向或方法數推算。原始失敗保留；修正實際問題後只補必要收尾。所列變更輸入hash不是全倉庫freeze，DLL僅回合末觀察；scanner依實際export精確對帳，不預先改ledger。R364 AuditLog仍blocked，DWPD期間／精度暫緩。

來源AST：739服務／1,885 C#／842測試檔；8,078 Fact（含7 Property）＋992 Theory＝9,070方法。

## 集中實跑

smbios-population-ui-batch-target01：測試與CLI建置exit0，分別80／6個警告、0編譯錯誤。TRX實跑708/708、0失敗／略過；新Memory42、Deep37、UI12，共91/91。既有SMBIOS、VerifyRules／MachineVerdict、parser、共享狀態／snapshot及來源／公開文件／scanner守門在同一回合通過。這是合成managed回歸，未執行原碼負控、原生採集、WPF渲染或硬體矩陣，不將靜態review或宣告數當執行證據。

17個所列變更輸入前後SHA256零漂移，scanner export／ledger皆125個精確身份、零新增／移除，ledger未寫。DLL只記回合末觀察，不是全倉庫或DLL前後freeze。執行過程未遇失敗，production／test內容維持target01；本次僅回填結果與交接，接續沿用成功產物補來源／公開文件／scanner必要收尾。原始log、TRX、result及qualification在WORK/evidence/smbios-population-ui-batch-target01與smbios-population-ui-batch-target01-qualification.json。

smbios-population-ui-batch-close01：沿用target01成功產物，不重建，來源／公開文件／scanner必要守門43/43、0失敗／略過。17個所列輸入前後hash零漂移，scanner／ledger仍125個精確身份相同、零新增／移除。兩輪分帳，不把751次通過稱作一次full。production／test程式內容維持target01，最終只補實際收尾文字，不為此再跑全套。

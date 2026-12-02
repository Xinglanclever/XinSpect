# R539–554：EDID CTA 欄位與呈現批次

日期：2026-12-02，Asia/Singapore。來源3.36，不發版／tag。依使用者最新指示，集中16個相關修正位置後驗證；下表屬六個缺陷家族，位置數、執行案例及U10000完成率分帳。

| 位置 | 家族與修改 |
|---|---|
| R539 HDR最短前綴 | payload3保留EOTF與descriptor，不要求選用亮度。 |
| R540 HDR選用欄 | 最大／平均／最小亮度依各自完整byte才發布nullable碼值。 |
| R541 SVD編碼 | 分段解碼高VIC，不將193折成65。 |
| R542 Native範圍 | Native只用適用的129–192編碼，不把高VIC bit7當原生標記。 |
| R543 Y420VDB | 直接清單沿同一VIC身分解碼。 |
| R544 CMDB | 保留原始SVD位置，不壓縮未知佔位或重排位圖索引。 |
| R545 HF-FRL | FRL改取payload6高nibble，不讀SCDC旗標低nibble。 |
| R546 HF短塊 | 已辨OUI但短mandatory格式保留診斷，不假裝未宣告。 |
| R547 HDMI前綴 | 合法payload5可發布完整實體位址，flags各自有界。 |
| R548 HDMI選用時脈 | 缺選用TMDS欄明說未宣告，不寫0MHz。 |
| R549 VCDB量化 | bit7=YCbCr、bit6=RGB，分清兩個可選量化旗標。 |
| R550 PT掃描 | PT解為掃描行為，不再說4:3／16:9比例。 |
| R551 IT／CE掃描 | 依各欄碼值呈現過掃／欠掃，0保留各自來源含義。 |
| R552 色度學高位 | 第二資料byte的DCI-P3／ICtCp納既有fact文字。 |
| R553 色度學完整性 | 必備兩個資料byte都存在才解；短塊保留診斷。 |
| R554 Unknown快照 | parseIssues提升Unknown時確保非空狀態Value，保留已解文本與具體reason。 |

## 來源與整合

WORK的edid-cta-wire-batch/v1僅改Cta861與其新測試，edid-cta-render-batch/v1僅改EdidCtaFactsService與其新測試；兩包不重疊。Root核base／新路徑absence與靜態獨審後整合，真實執行另以log／TRX記錄。主要候選與來源在next-after-smbios-population及next-after-edid-cta兩份TRIAGE，相關收據edid-cta-batch-intake-*.json。

實際實讀的是固定版本上游程式，不是付費CTA／HDMI規範全文：Google／Android edid-decode鏡像commit a004802a68f85992fb92bc0c93b2773d413d7f9e，parse-cta-block.cpp SHA256 c26aead145ca38af8cd63489d26ebeaa496115b6a4009ed98b2e95c6230edff3；Linux Torvalds鏡像commit 0bdf0621f89f87858ca26344378188eff194eddd，drm_edid.c SHA256 589edf0b8c72a24112d5827acbbd4753e929da1aa5d99f8812dc2b0fa10af065。取得／快取沿用範圍、函式與dispatcher位移見兩份PROVENANCE.json，各作者／獨審的實讀範圍見REPORT。Root亦實讀HDR／SVD／HF／HDMI／VCDB／Colorimetry相關函式、predicate與caller，沒有宣稱讀過未持有的付費全文。

本地Payload不含block header，但保留OUI／extended tag。HDR最低3含tag與兩個mandatory欄，亮度逐欄nullable。高VIC按分段編碼；raw0／128保留既有VIC0未知佔位但不標native，raw220–255保留原編號供未收錄文字，皆不是有效時序認證或與Linux所有策略相同。CMDB繼續按原SVD序號；知識表原有193–219不計新增能力。

HF最短7，FRL取payload[6]高nibble；SCDC／RR及TMDS原值保持。HDMI最短5，flags與TMDS選用尾欄各自有界；沿既有RawPayloadLength渲染缺值，不破壞record API，也不擴張有值碼0語義。Colorimetry保留既有tuple欄名，兩資料byte完整後呈現第二byte bit7／bit6；未解低位不臆造名稱。VCDB三組PT／IT／CE皆屬掃描行為，0按欄位分別缺資料或未支援該類格式，不推沒有面板能力。

可識別HF／HDMI OUI或Colorimetry tag後的短mandatory欄，沿原parser Issues傳遞Unknown／null而非缺塊。未辨完整OUI不猜vendor。既有parseIssues分支會將空Value的N/A fact提升Unknown，若不補狀態文字會被HardwareSnapshotService.NormalizeFacts／ValidateFactCore拒絕；本批只在Value空白時給明確未確認狀態，保留原文字、reason、來源與隱私政策，不改validator。這些是同家族必要邊界防護，不另加缺陷數。

## 驗證與限制

使用checksum正確且DTD起點精確的managed raw EDID，經實際parser／decoder／EdidCtaFactsService.Collect與快照JSON。證據接線已靜態追到EvidenceCollection→LoadEdidCta→AllFacts／rows；不調用會先走DisplayConfig的HdrCapabilityService，也不稱為真面板、線材、輸出端或HDR硬體矩陣。原有checksum／截斷／geometry及R334接線契約保留。

依最新使用者指示集中測試，不對每項單獨重建。不預填編譯／執行通過，失敗保留後修實際問題再補必要範圍。最近完整全綠基線仍R432–441的12,094/12,094，不從方法或定向推算；本批不為文件變化重跑full。列出變更輸入的前後hash不是全倉庫freeze，DLL僅記回合末觀察。scanner依實際export核對，不預先改ledger。R364仍blocked，DWPD期間／精度暫緩。

來源AST：739服務／1,887 C#／844測試檔；8,093 Fact（含7 Property）＋1012 Theory＝9,105方法。

## 集中實跑

edid-cta-batch-target01：測試與CLI建置exit0，分別80／6個警告、0編譯錯誤。TRX實跑351/351、0失敗／略過；新Wire75、Rendering46，共121/121。既有CTA解碼／EDID解析與timings、共享狀態／snapshot、來源／公開文件／SpecRef／scanner守門在同一回合通過。這是合成managed回歸，未執行原碼負控、真面板採集或硬體矩陣，不將靜態review或宣告數當執行證據。

14個所列變更輸入前後SHA256零漂移，scanner export／ledger皆125個精確身份、零新增／移除，ledger未寫。DLL只記回合末觀察，不是全倉庫或DLL前後freeze。執行過程未遇失敗，production／test內容維持target01；本次僅回填結果與交接，接續沿用成功產物補來源／公開文件／scanner必要收尾。原始log、TRX、result及qualification在WORK/evidence/edid-cta-batch-target01與edid-cta-batch-target01-qualification.json。

edid-cta-batch-close01：沿用target01成功產物，不重建，來源／公開文件／scanner必要守門43/43、0失敗／略過。14個所列輸入前後hash零漂移，scanner／ledger仍125個精確身份相同、零新增／移除。兩輪分帳，不把394次通過稱作一次full。production／test程式內容維持target01，最終只補實際收尾文字，不為此再跑全套。

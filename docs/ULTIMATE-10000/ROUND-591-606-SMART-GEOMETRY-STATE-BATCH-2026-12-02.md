# R591–606：ATA磁區量綱、能力位元與NVMe未回報狀態

日期：2026-12-02，Asia/Singapore。來源3.36，不發版／tag。依使用者要求集中16個相關修補位置再建置回歸，三個家族；位置、方法、案例、FactId或scanner身份均不是U10000完成率。

| 位置 | 家族與修改 |
|---|---|
| R591 ATA低DWORD | 避免signed組位再轉ulong的sign extension。 |
| R592 ATA容量算術 | 磁區數與容量採足夠寬度，不先在整數域×512溢出。 |
| R593 ATA邏輯磁區 | valid word106時依117–118的實際words×2，不把bit12硬說4KiB。 |
| R594 ATA實體磁區 | 有效physical ratio以logical bytes×2^exponent，不把bit13硬說4KiB。 |
| R595 ATA有效性 | invalid106保留既有typed decoder的512B fallback，兩投影一致。 |
| R596 ATA量綱傳遞 | collector保留裸LBA語意，另帶邏輯磁區bytes。 |
| R597 ATA驗機 | R-SSD-05按磁區量綱判容量，合法4Kn不再因固定512被誤判。 |
| R598 ATA相容界線 | append-only FactId；缺metadata手工舊fixture明示512假設，有但無效則Unread。 |
| R599 TRIM位元 | 由DSM word169bit0取得，不用word69bit14。 |
| R600 TRIM版本 | 已知適用版本與未知／保留word80分清，不把未知說明確否。 |
| R601 DevSleep | word78bit8與有效SATA word76，不用bit5。 |
| R602 NVMe DU sentinel | Read／Written各自完整16-byte全零才not-reported。 |
| R603 NVMe資料列 | 逐欄未回報與可換算值分清，近似量綱明示。 |
| R604 NVMe驗機前提 | 不提供不可用DUW計算fact，依賴規則自然Unread，其他真零保留。 |
| R605 NVMe高半部 | high64非零明示目前不支援，不能low64=0誤當未回報或真零。 |
| R606 NVMe相容性 | 舊positional snapshot及純數學API保留；raw解碼另帶明確狀態。 |

## 來源、消費鏈與相容性

候選與primary pin見WORK/next-defects/next-after-sample-shape/，作者包smart-geometry-state-batch/v1由單一owner處理重疊來源，另有獨立覆核與consumer檢視。Root核對baseline、完整diff／fixtures與review後集中整合，收據smart-geometry-state-batch-intake-*.json。實際來源為本地pinned Linux ata.h及libnvme types.h，未建立本輪上游commit／下載收據；不稱最新規格或本輪已重下原廠PDF。

正式SMART按鈕→StorageSmartService.ReadAsync→真實IOCTL bytes→row decoder→DiskSmart.Rows；驗機FromLive→同SMART讀取→typed decoder→VerifyFactsCollector→VerifyEngine。managed回歸從合成raw bytes走同一解碼／投影／規則，無需新的summary provider；本批未執行FromLive、IOCTL、WPF或硬體矩陣，不把靜態call trace冒充實機驗收。原生讀取、看門狗、兩級風險閘門與序號身份策略不變。

ATA邏輯／實體幾何重用typed helper，invalid106沿既有512B相容政策；它是fallback，不是獨立量測證明。裸AtaTotalLba仍是磁區個數，附加FactId只append不改原numeric身份；可選metadata存在時依它換算並帶入evidence，缺少的legacy手工facts明示512假設；有欄位卻null／非有限／非正不可fallback成功。TRIM／DevSleep只表示裝置回報支援位，不表示OS已啟用、命令已執行或當前睡眠狀態。

NVMe raw DURead／DUWritten狀態逐欄傳遞：完整16byte零未回報；低64可表示正數才換算；高64非零不使用截斷值，row明示unsupported、DUW fact不發布。舊手工positional snapshot保持LegacyUnspecified數值語義，rawdecoder總給明確狀態。保留DataUnitsToGiB(0)==0與原numeric properties的純數學相容API；這些API本身不等於usable證據。DU正值是向上取整的千個512B單位，換算不是逐byte精確累計。critical warning／media errors／cycles等其他真零與hours0原政策不變。

## 尚未覆蓋的正式消費端

consumer檢視另外找到ReadWear仍讀DataWrittenGiB、CaptureStorageAsync仍把DataUnitsWritten寫timeline。這兩條仍可能使用舊numeric API；本批不宣稱覆蓋所有NVMe consumers，也不宣稱修好DWPD。已列為下一批可執行的狀態傳遞缺陷，須保留其他已知wear／counter欄位而非整組抹掉。DWPD期間／精度契約仍暫緩，不能用本次DU sentinel修正冒充完成。

## 驗證安排與限制

一次集中build／target包含geometry／feature／NVMe state新fixtures與實際shared model／collector／rule消費端；舊錯誤SmartDecoder fixture按上游有效bytes改正，保留原斷言強度。按實際scanner export精確對帳，原始失敗保留，必要收尾另記。最近完整全綠仍R432–441實跑12,094/12,094；不由新增或定向案例推算full。所列變更輸入hash不是全庫freeze，DLL僅回合末觀察。R364 blocked。

來源AST：739服務／1,898 C#／855測試檔；8,132 Fact（含7 Property）＋1077 Theory＝9,209方法。

## 集中執行結果

smart-geometry-state-batch-target01：測試建置exit0（80警告／0錯誤），CLI建置exit0（6警告／0錯誤）；實跑597/597、0失敗／略過。SmartGeometryTruthTests43/43、NvmeDataUnitStateTruthTests16/16，合計59個新增展開案例通過，不是59個獨立缺陷。20個所列變更輸入前後SHA-256零漂移；非全庫或DLL freeze。實際TRX、原始logs及qualification見WORK/evidence/smart-geometry-state-batch-target01/與smart-geometry-state-batch-target01-qualification.json。

當回合scanner export與ledger119個精確身份完全一致，零新增／移除；ledger維持SHA256 737fec1dee9403c348cd75beec4b6e72f3c98bcc0880fbf344ec946d7f474732，未改寫，也不把身份數當缺陷數。必要收尾沿用成功產物，只驗來源／公開文件／scanner守門，結果另記；依使用者政策不重跑full。完整全綠基線仍R432–441實跑12,094/12,094。

smart-geometry-state-batch-close01：沿用target01成功產物、不重建；來源／公開文件／scanner必要守門43/43、0失敗／略過。20個所列輸入前後SHA-256零漂移；scanner／ledger119個精確身份一致，ledger未寫。未將target與close拼成一次full，完整全綠基線仍12,094。最終僅補本段實際收尾文字，不為此重跑全套。

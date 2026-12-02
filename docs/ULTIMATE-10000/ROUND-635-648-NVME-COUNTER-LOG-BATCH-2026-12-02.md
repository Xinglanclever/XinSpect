# R635–648：NVMe計數完整性與轉速／錯誤紀錄投影

日期：2026-12-02，Asia/Singapore。來源3.36，不發版／tag。依使用者要求，14個相關修補位置集中建置及定向回歸。位置、方法、展開案例與scanner身份均不是獨立缺陷數或U10000完成率。

| 位置 | 修改 |
|---|---|
| R635 非DU完整性 | 五個16-byte健康計數各有完整性metadata，保留low64 API，high非零不冒充完整小值。 |
| R636 SMART計數 | 五列逐欄消費state，已知量不被其他欄未知清掉，真零有效。 |
| R637 零小時語義 | 不再把0小時當成全新碟的證據。 |
| R638 Verify精度 | 原ulong先驗完整性與0..2^53域，不能先cast double再補救。 |
| R639 SSD03輸入 | 直接供應double須有限、非負整數且在精確域；合法值保留原大於比較。 |
| R640 Wear時數 | ulong到legacy long前明確驗域，不可用zero carrier附metadata拒絕。 |
| R641 正式時數平均 | 真正NvmeExtra消費known子集，用decimal累加，披露k/n／none，不造平均零。 |
| R642 掉電pair | 真正ReadPowerLoss呼叫同一AggregatePowerLoss；任一必要欄不可用則整pair不可用。 |
| R643 合計溢位 | 分別checked累加cycles／unsafe，任一overflow不得回繞；真零pair保留。 |
| R644 掉電fact | exact ulong文字保留，超double連續整數域numeric null；來源僅稱裝置自報累計、比例約值。 |
| R645 Timeline | 三個非DU metric逐欄state閘控；decimal保留完整ulong，不錯套2^53限制。 |
| R646 ATA轉速 | 正式Identify row重用typed分類，reserved／FFFF不再當RPM。 |
| R647 空錯誤回覆 | 只說本次沒有有效entry，不能推論從未有錯或完整歷史。 |
| R648 命令sentinel | 僅SQID／CID皆FFFF時顯示非命令特定及raw，不亂推isolated CID。 |

## 來源與實際消費鏈

nvme-counter-log-truth/v1以已交付R623–634三份FINAL來源為重疊基底，保留Identify／spare及此前DU修正。Root讀寫明確allowlist，核對完整差異與三份新fixture，經獨立靜態覆核再集中整合。Primary為已釘bytes的本地libnvme-types.h與ata.h；沒有本輪下載，不聲稱最新規格或補造upstream commit。設計、覆核、base provenance及候選manifest／patch均在WORK同名封包。

五個非DU health counters（cycles0x70／hours0x80／unsafe0x90／media0xA0／entries0xB0）各16 bytes。Decode保留舊low64 scalar與14-position ctor／deconstruct，另用每欄正面state whitelist判定完整性。非DU真正全零仍是有效計數，不能套DU的NotReported政策。未知enum拒絕，不以一欄錯誤抹掉其他wear／spare／DUW／溫度。Counter128Low及Error Information真正64-bit error_count／LBA不改。

正式SMART DecodeNvmeHealth逐欄顯示；VerifyFactsCollector在原ulong轉double前檢查可用與<=2^53，不可用就省略fact。R-SSD-03另防護直接供應的null／非有限／負／非整數／超域double；它不能復原呼叫端先前round掉的bit。沒有新增VerifyFact schema或fact key。

ReadWear→FromNvmeHealth→WearSample保留4-position API；hours超long域或raw不完整時明確不可用，不能把相容0載體當觀測0。NvmeExtraFact實際按可用列算平均，decimal避免Sum(long)先溢位；平均最後轉double且明標約值與coverage，非exact integer比較證據。空列N/A、全不可用Unknown，不造平均0；wear／DUW／spare仍各自保留。

LiveReaders.PowerLoss→ReadPowerLoss→AggregatePowerLoss沿既有index0..15可解碼列收集，未新增native讀取或範圍。任一列cycles／unsafe不可用或任一checked ulong和溢位，paired total回null；不略過壞列冒稱完整總量。這沒有補上原生缺讀／全控制器盤點的coverage。PowerLossFact保留精確ulong文字，unsafe超2^53時Present但numeric null；比例約值，不推發生時間或lifetime／reset機制。

CaptureStorageAsync實際使用BuildStorageSamples；media／entries／unsafe各自消費state，保留percentage與可用DUW、unit／source／trust／device／time／CounterBits64。此sink的decimal可精確存完整ulong，故不套double域。沒有修寫歷史timeline、schema、migration或新採集器。

ATA DecodeAtaIdentify重用AtaIdentify typed SSD／mechanical域；0／FFFF未回報、2..0400保留未知、0401..FFFE合法RPM，typed缺model時rotation保守未知並保留raw。其他Identify rows／geometry／TRIM／版本政策不變。Error Information count0仍skip；SQID/CID pairFFFF才解sentinel，isolated情形沿raw既約。status／排序／LBA／namespace及短managed payload契約保留，不新增錯誤歷史儲存。

## 驗證安排與界線

集中一次測試／CLI建置及相關回歸，實際TRX與build輸出另記；不把宣告案例當已跑。原始失敗保留，按實際scanner export精確對帳，必要收尾分帳，不為微小文件收口重跑full。

三份新fixture覆蓋raw高位／真零／未知state／2^53鄰值、long域、實際平均與pair溢位、完整ulong timeline、ATA typed投影與512-byte錯誤回覆。ReadPowerLoss原生call-site另有來源守門；純aggregate與來源接線證據不是native IOCTL實跑。未執行FromLive、VM建構、timeline store、WPF或硬體矩陣；既有針對性loader的Boot EventLog支路與斷言範圍依上批界線，不能稱全回歸無I/O。

完整全綠基線仍R432–441實跑12,094/12,094；不由本批定向或新增方法推算。所列task輸入hash不是全庫或DLL freeze，DLL僅回合末觀察。MachineAge舊ReadPowerOnHours通道、本批以外非DU欄位、DWPD期間／精度及R364 AuditLog均未完成；後兩項維持deferred／blocked。

來源AST：739服務／1,905 C#／862測試檔；8,171 Fact（含7 Property）＋1103 Theory＝9,274方法。

## 集中執行結果

nvme-counter-log-batch-target01：測試建置exit0（80警告／0錯誤），CLI建置exit0（6警告／0錯誤）；定向TRX實跑605/605、0失敗／略過。三個新增fixture實跑38＋14＋11＝63/63通過；展開案例數不等於獨立缺陷數。TRX SHA-256 f1eb4b2f4a59b30cd4308510309b7bb6d9f744a1cbeeaa2e9fa9f3a97c0ec274，TRX時間 2026-12-02T22:03:04.2541005+08:00–2026-12-02T22:04:39.9129658+08:00。

21個所列輸入前後SHA-256零漂移（非全庫／DLL freeze）。當回合scanner export與ledger均119個精確身份，零新增／移除；ledger SHA-256 737fec1dee9403c348cd75beec4b6e72f3c98bcc0880fbf344ec946d7f474732未寫。測試輸出及qualification見WORK/evidence/nvme-counter-log-batch-target01/與WORK/nvme-counter-log-batch-target01-qualification.json。

這是605項定向回歸，不是全套。本批未重跑full；完整全綠基線仍R432–441實跑12,094/12,094，不能由定向結果推算。後續文件／來源／scanner必要守門另回合記錄，不合併計數。

nvme-counter-log-batch-close01：沿用target01已建置產物、不重建；來源追蹤／三語README統計／HTML文件／SpecRef／公開規格／scanner必要守門實跑66/66、0失敗／略過。TRX SHA-256 73f4eb73f03838baa9b136ec30556181a718d85bbcd2856fbabcd682e91f55ac，TRX時間 2026-12-02T22:08:11.1707823+08:00–2026-12-02T22:09:44.4326992+08:00。21個所列輸入前後SHA-256零漂移；當回合scanner export與ledger119個精確身份一致、零新增／移除，ledger未寫。close01 qualification與TRX見WORK/evidence/nvme-counter-log-batch-close01/及WORK/nvme-counter-log-batch-close01-qualification.json。必要收尾只對最終文件守門，不重跑full；兩輪不合併為一次完整測試。

nvme-counter-log-batch-close02：在close01文件收口後再驗最終README摘要／生成HTML／追蹤來源守門24/24、0失敗／略過（ReadmeStats15、DocsHtml7、TrackedSources2）。TRX SHA-256 224ace2491c2d4be11ca83aafd5085f1d1233467ff96233554ea25b0af4be7c8，TRX時間 2026-12-02T22:12:08.4212137+08:00–2026-12-02T22:12:16.7422021+08:00；21個所列輸入前後SHA-256零漂移。此24項為最終文件／來源守門，不是full或scanner run；scanner資格仍以target01與close01各119身份相同為準。

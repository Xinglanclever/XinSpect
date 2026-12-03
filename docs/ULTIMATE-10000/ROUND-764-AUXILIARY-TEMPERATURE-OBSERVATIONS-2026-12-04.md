# R764：VRM與儲存溫度消費同拍發布觀測

2026-12-04，Asia/Singapore。base ea3b74ff4e895b4b9875f4fa62049c1e0a23db24，來源3.36。Root單獨實作／覆核，禁止Agent；不改README、不release／tag。固定U1–1000尚未證實全完成，本批修既有消費端，不新增完成率。

HistoryMetrics最後兩個scalar來源為VrmTempC raw getter與Drives可變row最高溫；HealthReport與BottleneckFactsCollector的磁碟溫度也直接讀rows。這可能把pending快取、失敗前舊值或UI變動當新樣本，健康總評先前項目的通知回呼還可能使磁碟溫度跨拍。

新增CaptureAuxiliaryTemperatureSnapshot，使用指定已發布frame與既有30秒freshness、身份／單位／IsUsable／同名歧義與絕對溫度有效域閘門。記錄motherboard列舉數；只有一塊主機板才採用原選定VRM綁定，多主機板不猜最後一塊，沒有主機板亦null。保留既有FirstDeep選擇與公用raw scalar相容性，不新增板級感測器拓撲認證。

儲存溫度從原儲存綁定逐一取本拍有效觀測，回傳可用樣本最大值與對應名稱；缺值不以0加入聚合，所有缺值則null。部分裝置可用時保留其最大值，這不是全裝置最熱溫度或完整盤點證據。HealthReport明細明示「本拍可用上報溫度的最大值，非完整裝置覆蓋」，無有效樣本為Neutral／「—」與未知明細。Summary的既有核心未知提示與數字Score未擴張成完整覆蓋判定。

HistoryMetrics十三欄現在都先經相應發布觀測snapshot後編碼；GPU／CPU功率信任限制仍依各自契約，並非十三欄皆已有可用數值。VRM與儲存槽共用其餘欄位同一frame，公開HottestDriveTemp helper沿用double及0缺值相容API。長期v2仍13欄、原索引及0缺值編碼，不能區分真零／缺值，不追認舊資料。

健康總評在第一個HealthItem通知前捕獲auxiliary snapshot，磁碟溫度不因前項回呼發布新poll而混拍。卡點Live同frame呼叫CollectLiveStorageTemperature，缺服務清舊MaxDiskTempC。磁碟壽命／活動／SMART與UI／超頻raw scalar另批，未宣稱全服務已修。

新增10方法（5 Fact、5 Theory）宣告33個展開案例待實跑確認：VRM及磁碟非法溫度、8類不可用／歧義、部分可用最大值／名稱、30秒精確邊界、mutable／pending隔離、caller frame、缺服務、多主機板／無主機板、健康通知重入及實際HistoryStore v2存讀。只用注入provider，不開硬體／驅動／RAPL負載／網路，消費端斷言provider讀取數不增加。

乾淨來源8282 Fact（含7 Property）＋1224 Theory＝9506方法，經反射文件守門確認；主樹另有原native候選27方法，來源統計為8297＋1236＝9533，未宣稱主樹本輪完整測試。739服務／1910 C#／867頂層測試檔不變，非功能完成率。

集中clean-target01：測試／CLI建置exit0（80／6 warnings、0 errors），751/751通過、0失敗／略過。SensorObservation299含新增33，SensorCrossCheck24及既有畫面／歷史／健康／診斷、告警與來源／文件／scanner守門通過。50列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119個精確身份與ledger一致、零增刪、ledger未寫。六C#任務檔與主樹exact bytes一致，乾淨來源方法數經反射守門核對。證據WORK/evidence/auxiliary-temperature-observations-clean-target01/及同名qualification。未重跑full，最近完整full仍R432–441的12094；本批無真硬體／驅動、VRM或SMART實機／像素驗收。原R732–747像素候選仍未通過、R364 blocked、DWPD deferred。intake／基底在WORK/next-defects/auxiliary-temperature-observations/v1/。

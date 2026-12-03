# R765：逐核負載同拍觀測與診斷語義

2026-12-04，Asia/Singapore。base 6e87a229f93e68604be0355ff1ba885dbbc824f0，來源3.36。Root單獨實作／覆核，禁止Agent；README不改，不release／tag。固定U1–1000未證實完成；這是既有診斷修補，不新增ordinal完成數。相關拓撲宣告邊界ordinal420／U10-SB-0055與129／U10-CP-0129不因此改判。

BottleneckFactsCollector原先在Live之後另讀CpuCores可變rows；LoadPercent缺值編0，會把缺負載當閒置、失敗前舊值當現在，亦可能混入新poll。新增CaptureCoreLoadDistribution，讀呼叫端同一已發布frame，沿用30秒freshness、身份／單位／IsUsable／同名歧義閘門。僅單CPU且每個已快取CoreBind皆恰好一個有效負載候選才計算最大值／中位數；真0保留，任一缺失不以0補、不取部分分佈。返回Count是已列舉綁定樣本數，非已驗證實體核心／SMT／P-E拓撲。

CoreBind記錄負載候選數，重複數字索引的不同名稱／SMT或P-E別名不任選一個。只阻止診斷採信，既有UI rows／核心標籤／binding選擇相容性保留。存在clock但沒有load的綁定也不冒充閒置。未被provider列出的核心無法據此補齊，本批不提供硬體完整覆蓋認證。

Live將逐核分佈併入CPU／GPU／memory／storage共同caller frame，移除稍後raw rows覆寫；缺服務清除舊count／maximum／median。

原「全核都吃滿了」僅由中位數≥85推論，[0,95,95,95]就是反例；改成「逐核負載中位數偏高」，明示不能證明每顆核心滿載或效能受限。原「卡在單一執行緒」由max≥90且median≤35推論，[0,0,0,0,100,100]含兩個忙碌樣本仍符合；改成「逐核負載分佈不均」，不據此判定忙碌執行緒數或升級效益。保留原檢視分數與門檻，添加有限0–100／max≥median／正count有效域與Unknown說明。

新增10方法（5 Fact、5 Theory）實跑39個新增展開案例通過：28個provider／collector案例涵蓋真0、完整／部分、奇偶中位數、非法、12種不可用／別名、freshness、mutable／pending、caller frame、缺服務；11個規則案例涵蓋9種非法資料袋與兩個推論反例。既有兩個規則案例改驗新語義，沒有刪除斷言要求。純注入不開硬體／驅動／負載／網路；消費端檢查provider getter數不增加。

乾淨來源8287 Fact（含7 Property）＋1229 Theory＝9516方法，經反射文件守門確認；主樹含原native候選27方法，來源統計為8302＋1241＝9543，未宣稱主樹本輪完整測試。739服務／1910 C#／867頂層測試檔不變，均非功能完成率。

集中clean-target01：測試／CLI建置exit0（80／6 warnings、0 errors），790/790通過、0失敗／略過。SensorObservation327含新增28，BottleneckAnalyzer66含新增11，SensorCrossCheck24及既有畫面／歷史／健康／診斷、告警與來源／文件／scanner守門通過。50列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119個精確身份與ledger一致、零增刪、ledger未寫。六C#任務檔與主樹exact bytes一致，乾淨來源方法數經反射守門核對。證據WORK/evidence/core-load-distribution-clean-target01/及同名qualification。未重跑full，最近完整full仍R432–441的12094；本批無真硬體／驅動或像素驗收。未改長期v2零缺值編碼、UI／超頻raw scalar、磁碟壽命／SMART。原native／MemoryCleanView像素候選與失敗保留；R364 blocked、DWPD deferred。intake在WORK/next-defects/core-load-distribution/v1/。

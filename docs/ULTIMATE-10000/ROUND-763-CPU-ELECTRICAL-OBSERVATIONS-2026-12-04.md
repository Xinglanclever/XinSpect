# R763：CPU功率／電壓診斷與歷史沿用發布觀測

2026-12-04，Asia/Singapore。base c5b657603f6e448c480280d053fda95c2c06d708，來源3.36。Root單獨實作／覆核，禁止Agent；不改README、不release／tag。固定U1–1000／ordinal270、U10-MS-0030的RAPL來源正確性修補，不代表MSR原生採集或全固定清單完成。

CPU功率在SensorReading已因缺當拍來源成功／socket綁定而保持Unknown，BottleneckFactsCollector及HistoryMetrics卻仍讀舊CpuPowerW getter；只要全域RAPL verdict為Trusted，未綁定LHM感測器的值就可能進入分析與長期歷史。電壓歷史也直接讀可變provider，可能採用未發布、失敗後快取或非同拍資料。

新增CaptureCpuElectricalSnapshot，在呼叫端指定的同一SensorFrame內確認單CPU、30秒單調鐘freshness、來源身份、單位、IsUsable與角色唯一性。功率只接受可用發布觀測，既有LHM CPU Power目前Unknown，故分析保留null，不因全域RAPL響應成功提升信任。原始上報值與Unknown原因仍保留於詳細感測器row，沒有銷毀證據，也不虛構新的驗證來源。

電壓沿既有SensorSanity generic正值至24V閘門，非CPU特定電氣規格或精度認證；不新增猜測閾值、校準或硬體支援。失敗、過期、未來時間、disposed、缺身份、重複ID、同名角色歧義與多CPU都不供數值消費。

CollectLiveCpu先捕獲frame，CPU三欄與功率共用它；移除Live後續raw功率覆寫，缺服務亦清除先前功率facts。HistoryMetrics CPU功率／電壓跟其餘已修欄位共用frame。長期v2仍13欄與0缺值編碼，Unknown功率為格式缺值0，不是已量到0W，不追認舊資料。VRM／磁碟及UI／超頻相容scalar路徑另批，不能宣稱所有數值消費端已修。

新增8方法（3 Fact、5 Theory）實跑29個新增展開案例通過：generic電壓上下界與非法值、8類不可用／歧義、功率Unknown與獨立有效電壓、30秒精確邊界、pending快取隔離、caller早一拍與實際HistoryStore v2存讀。既有全域Trusted RAPL測試補診斷／歷史斷言，既有缺服務測試補清舊功率；不新增測試計數。只注入cached verdict並finally恢復，不跑RAPL診斷、負載、硬體／驅動／網路。消費端斷言provider讀取次數不增加。

乾淨來源8277 Fact（含7 Property）＋1219 Theory＝9496方法，經反射文件守門確認；主樹另有原native候選27方法，來源統計為8292＋1231＝9523，未宣稱主樹本輪完整測試。739服務／1910 C#／867頂層測試檔不變，非功能完成率。

集中clean-target01：測試／CLI建置exit0（80／6 warnings、0 errors），718/718通過、0失敗／略過。SensorObservation266含新增29，SensorCrossCheck24及既有畫面／歷史／健康／診斷、告警與來源／文件／scanner守門通過。50列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119個精確身份與ledger一致、零增刪、ledger未寫。四C#任務檔與主樹exact bytes一致，乾淨來源方法數經反射守門核對。證據WORK/evidence/cpu-electrical-observations-clean-target01/及同名qualification。未重跑full，最近完整full仍R432–441的12094；本批無真硬體／驅動、RAPL負載或像素驗收。原R732–747像素候選仍未通過、R364 blocked、DWPD deferred。intake／基底在WORK/next-defects/cpu-electrical-observations/v1/。

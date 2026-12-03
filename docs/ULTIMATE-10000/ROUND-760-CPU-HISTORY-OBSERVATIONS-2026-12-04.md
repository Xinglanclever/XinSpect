# R760：CPU／主GPU溫度歷史只採同拍觀測，失敗留缺口

2026-12-04，Asia/Singapore。base 1e10d253d5341f152df7ece7ec7aec6aabb6d0f8，來源3.36。Root單獨實作／覆核；禁止Agent或替代聊天，不改任何README，不release／tag。固定U1–1000未證實全完成，本批修既有歷史消費端。

MetricsPump原以raw CPU load／temperature／clock與可變GPU溫度row推入曲線；輪詢失敗只為記憶體推null，其他走勢沒有對應時間槽。這會把未發布／舊快取放入「目前」資料，也可能把失敗前後連成連續觀測。HistoryMetrics相同四欄也曾從scalar／row寫入長期格式。

新增內部PushPublishedHistories，一次捕獲frame，再取得CPU三欄、記憶體負載與主GPU溫度；五值在第一個MetricHistory.Push回呼前全部取得。這避免某條Updated回呼發布新資料，使後續序列跨拍。缺值推null，真0 CPU負載保留，失敗／過期／未來時間／身份歧義依原snapshot閘門拒絕，不稀釋即時有效樣本統計。

失敗入口改PublishFailedHistories，先發布失敗觀測再為七條即時曲線各推一個null槽；即使發布回呼已重入發布恢復值，本次失敗槽仍不可冒充恢復。舊記憶體內部helper轉呼叫同一路徑，既有失敗與重入測試保留。此改動為圖表增加缺口，不把未跑過的像素驗收當通過。

HistoryMetrics.Read一次捕獲frame供CPU三欄／記憶體／主GPU溫度使用。v2仍13欄、原索引／磁碟排列與0缺值編碼不變，不能因此區分舊零與舊缺值，亦不追認舊資料有效性。GPU負載／VRAM／功率、CPU功率／電壓及其他欄仍有既有取值路徑，另批處理，不宣稱全部長期或圖表來源已修。

新增10方法（6 Fact、4 Theory）共27展開案例：CPU真零與缺值平均、八類不可用／歧義、未發布快取、三欄獨立缺值、七曲線失敗槽、失敗發布回呼重入、成功Push回呼重入、七類GPU溫度、v2實際存讀與30秒邊界。注入provider／純history與自有temp資料夾，不建MainViewModel、不走硬體／驅動／網路；CPU消費路徑斷言不增加provider讀取。

乾淨來源8263 Fact（含7 Property）＋1205 Theory＝9468方法；主樹保留原native候選27方法，為8278＋1217＝9495。739服務／1910 C#／867頂層測試檔不變，非功能完成率。

集中clean-target01：測試／CLI建置exit0（80／6 warnings、0 errors），593/593通過、0失敗／略過。SensorObservation165含新增27，SensorAlertFailedPoll62及既有記憶體畫面／歷史／健康／診斷與來源／文件／scanner守門均通過。49列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119個精確身份與ledger一致、零增刪、ledger未寫。三C#任務檔與主樹exact bytes一致；來源方法數經反射守門核對。證據WORK/evidence/cpu-history-observations-clean-target01/及同名qualification。未重跑full，最近完整full仍R432–441的12094；本批無真硬體／驅動或像素驗收。原R732–747像素候選仍未通過、R364 blocked、DWPD deferred。基底與intake在WORK/next-defects/cpu-history-observations/v1/。

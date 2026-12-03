# R753：記憶體文字與健康狀態不把缺值標成良好

2026-12-04，Asia/Singapore。base 39534d3354da0176b30298da3025171fc7d2a7e0，版本3.36。Root單獨實作／覆核，沒有派遣、fork、恢復Agent或替代聊天。不修改README、不release／tag；固定U1–1000未證實全完成，本批是既有適配／bug修補。

SensorService的記憶體scalar原直接重讀provider.Value，缺值變0、總量用缺側的0相加；MemLoadText與Severity因此把缺讀標0%／Good。現在四個numeric相容getter及Total改讀R750–752的已發布同拍投影；numeric API仍以0保持相容，不提供有效性保證。MemLoadText缺值為「—」、Severity為Neutral，真零仍0%／Good；MemUsageText只用完整有效的Used與Total。規格摘要與升級fallback間接使用的MemTotalGB也不再把單側容量當總量，沒有更改模組表或建議規則本身。

PublishSensorObservations現在對七個記憶體繫結屬性發通知，包括失敗拍只發布frame的路徑及同sequence已過期的情況。一般Publish刪掉重複四通知。HealthReport一次取得同一份記憶體投影，缺讀列顯示「—」及Neutral，Detail解釋缺使用率／缺容量，Summary與Advice明示「記憶體負載尚未確認」，避免舊「各項正常／無異常」。缺讀不扣分、真零有效；原0–100分數算法保留，它是已知指標的既有啟發式分數，不能當完整健康認證。production failed-poll catch也交付Health.Update，防止健康列保留前拍結論。

HealthReport新增接受既有VolumeInfo列舉的內部入口，public VolumeService入口直接轉交；注入測試不用建立VolumeService／MainViewModel或查硬體。即時失敗歷史槽固定推null，即使發布通知的callback同步發布恢復frame，也不把另一拍取代這個failed槽。沒有新增硬體、網路、清理或硬體寫入。

UI技能只採用本機ui-ux-pro-max的Empty States（Feedback／All）明示空狀態與WPF繫結／UI執行緒規則；第一次missing-data查詢的表單回饋結果不適用，縮窄查詢後才選用Empty States。沒有改XAML或新增畫面，驗證範圍為資料／文字／通知。Overview／Bottleneck數字磁貼與RadialGauge仍直接綁numeric0 API，progress／arc亦未提供缺值狀態，不能稱全頁已修好。HistoryGraph逐點validity與長期v2零編碼仍待辦；CPU／GPU舊scalar未改。

本批五個C#檔，新增9方法（5 Fact＋4 Theory）及20展開案例：已發布／pending／raw快取、缺側、非法值、真零、stale／future／disposed、failed／同sequence通知、完整HealthReport更新與缺源摘要、發布通知重入。乾淨來源8238 Fact（含7 Property）＋1176 Theory＝9414方法；主樹含原記憶體候選27方法，為8253＋1188＝9441。739服務／1910 C#／867頂層測試檔不變，不是功能完成率。

集中clean-target01：測試／CLI建置exit0（80／6 warnings、0 errors），411/411通過、0失敗／略過。SensorObservation82含新增20，failed-poll23、alert engine23、store10、Bottleneck55、History／MetricHistory51、Health27、Upgrade49、SpecSummary6、Nic／NVMe健康15及來源／文件／scanner70。34列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119個精確身份與ledger一致、零增刪、ledger未寫。五C#與主樹exact bytes一致；來源方法數經反射守門核對。證據WORK/evidence/memory-presentation-observation-clean-target01/及同名qualification。未重跑full，最近完整full仍R432–441的12094。R749–752定向證據分帳；原R732–747像素未通過、R364 blocked、DWPD deferred。基底／intake在WORK/next-defects/memory-presentation-observation/v1/，不以本批文字測試充作像素通過。

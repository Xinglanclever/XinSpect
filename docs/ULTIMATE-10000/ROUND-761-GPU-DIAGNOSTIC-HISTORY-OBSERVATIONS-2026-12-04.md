# R761：主 GPU 診斷與歷史改用同拍發布觀測

2026-12-04，Asia/Singapore。base 0bdd032321a9d53a2c9ec69950ad03a4cfeab77c，來源3.36。Root單獨實作／覆核；禁止Agent或替代聊天，不改任何README，不release／tag。固定U1–1000未證實全完成，本批修既有GPU消費端，不以R輪次或案例數作完成率。

BottleneckFactsCollector原從可變PrimaryGpu row取負載、溫度與VRAM；缺感測時row曾以0補值，未發布poll及畫面row變動也可能進入診斷。即時GPU負載／VRAM曲線與長期GPU負載／VRAM／功率存在相同取值問題。

新增CaptureGpuDiagnosticSnapshot，沿用原選定主卡綁定，一次呼叫只讀指定已發布SensorFrame，不重新讀provider。負載須0–100，保留真0%；溫度沿用絕對溫度閘門；VRAM used須非負、total須正值；同拍used大於有效total時拒絕used。功率沿用有效正值與既有上限。失敗、超過30秒、未來時間、disposed、缺身份、重複ID及同裝置同名同單位的角色歧義不供數值消費。來源內部更新時間仍未知，未新增硬體精準度或獨立驗證宣稱。

診斷Live在同一frame內取得CPU、記憶體與GPU資料。GPU容量必須used與total兩側完整一致才一起轉成GiB；任一側無效則兩欄null，避免半套容量推論。服務缺席會清除舊facts；主卡缺值不自動換另一張卡。有效used本身可在缺total時獨立進入用量歷史，因其不需除以total；這不構成完整容量或使用率證據。

MetricsPump先捕獲同拍CPU三欄、記憶體與GPU三欄，再Push七條即時曲線。第一條曲線回呼發布新poll，也不能讓後續GPU曲線混拍。缺值保留null槽與有效樣本統計；原失敗入口仍為七曲線保留缺口。

HistoryMetrics的GPU負載、溫度、VRAM及功率改用同拍發布觀測，CPU三欄與記憶體沿用前批接線。長期v2仍13欄、原索引／磁碟排列與0缺值編碼不變；無法區分舊零與舊缺值，不追認舊資料有效性。CPU功率／電壓、VRM、磁碟及其他scalar消費路徑未由本批修復。

新增10方法（5 Fact、5 Theory），實跑39個新增展開案例通過：真零、非法load、10組容量、8類不可用／歧義、7種power、mutable／pending快取隔離、主卡不換卡、Push回呼重入、caller frame與缺服務清舊facts。使用注入provider與純history，不建MainViewModel、不開硬體／驅動／網路。消費端斷言provider讀取次數不增加。

乾淨來源8268 Fact（含7 Property）＋1210 Theory＝9478方法，經反射文件守門確認；主樹另保留原native候選27方法，來源統計為8283＋1222＝9505，未宣稱主樹本輪完整測試。739服務／1910 C#／867頂層測試檔不變，非功能完成率。

集中clean-target01：測試／CLI建置exit0（80／6 warnings、0 errors），632/632通過、0失敗／略過。SensorObservation204含新增39，SensorAlertFailedPoll62及既有畫面／歷史／健康／診斷與來源／文件／scanner守門通過。49列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119個精確身份與ledger一致、零增刪、ledger未寫。五C#任務檔與主樹exact bytes一致；乾淨來源方法數經反射守門核對。證據WORK/evidence/gpu-diagnostic-history-observations-clean-target01/及同名qualification。未重跑full，最近完整full仍R432–441的12094；本批無真硬體／驅動或像素驗收。原R732–747像素候選仍未通過、R364 blocked、DWPD deferred。基底／intake與恢復前diff在WORK/next-defects/gpu-diagnostic-history-observations/v1/。

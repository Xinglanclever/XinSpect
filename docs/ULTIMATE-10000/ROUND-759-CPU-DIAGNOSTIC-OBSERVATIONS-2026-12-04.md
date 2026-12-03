# R759：CPU診斷改用同拍有效觀測並保留真零

2026-12-04，Asia/Singapore。base d8f5e5d4d030dfd42c79b4de722aaf81afb50118，來源3.36。Root單獨實作／覆核；禁止Agent與替代聊天，不改任何README，不release／tag。固定U1–1000仍無全完成證據，本批修既有CPU診斷輸入。

BottleneckFactsCollector原以live.CpuLoad>0判有效，因此真0%也被抹成null；CPU溫度與時脈則由provider可變快取取得，可能與已發布frame不同拍，也未在普通診斷路徑拒失敗、過期或歧義資料。不能用大於0替代有效性判斷。

新增CaptureCpuDiagnosticSnapshot，從一次已發布frame，在原30秒單調有效窗內取得CPU負載、絕對溫度與可用核心時脈最大值。真0負載保留，缺值／非有限／越界／失敗／關閉／過期／未來時間／識別不明或角色歧義保持null；多CPU不把末顆套成全機。最大時脈只涵蓋有效的已觀測核心，不填缺核、不聲稱全核心覆蓋。溫度共用R758的封裝／核心fallback與TjMax排除，不重讀sensor.Value。

新增內部純CollectLiveCpu，實際Live路徑改用它搬運三欄；CPU與記憶體入口均可接受呼叫端已捕獲的同一frame，Live一次捕獲後傳給兩者，避免跨拍。缺服務會清空這三個既有facts，不能保留先前的值。CPU功率仍走既有RAPL gate，GPU／磁碟與逐核分佈仍有其他消費路徑，本批不冒稱全部診斷來源已改成同拍或已完整驗證。公開legacy scalar API、UI與長期歷史格式不改。

新增9方法（4 Fact、5 Theory）共32展開案例：真零／50／100負載、六種非法負載、六種缺失溫度、五種缺失時脈、八類不可用／歧義／多裝置、未發布快取、缺服務清舊facts、呼叫端舊frame與新發布分離，以及稀疏核心時脈最大值。只用注入provider與純collector，不建MainViewModel、不走硬體／驅動／網路，並斷言collector不增加provider讀取。

乾淨來源8257 Fact（含7 Property）＋1201 Theory＝9458方法；主樹保留原native候選27方法，為8272＋1213＝9485。739服務／1910 C#／867頂層測試檔不變，非功能完成率。

集中clean-target01：測試／CLI建置exit0（80／6 warnings、0 errors），566/566通過、0失敗／略過。SensorObservation138含新增32，SensorAlertFailedPoll62及既有記憶體畫面／歷史／健康／診斷與來源／文件／scanner守門均通過。49列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119個精確身份與ledger一致、零增刪、ledger未寫。三C#任務檔與主樹exact bytes一致；來源方法數經反射守門核對。證據WORK/evidence/cpu-diagnostic-observations-clean-target01/及同名qualification。未重跑full，最近完整full仍R432–441的12094；本批無真硬體／驅動或像素驗收。原R732–747像素候選仍未通過、長期v2缺值0編碼未修、R364 blocked、DWPD deferred。基底與intake在WORK/next-defects/cpu-diagnostic-observations/v1/。

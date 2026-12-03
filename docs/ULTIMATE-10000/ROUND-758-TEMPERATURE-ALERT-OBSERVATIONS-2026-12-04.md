# R758：CPU／主GPU溫度告警消費同拍有效觀測

2026-12-04，Asia/Singapore。base d7d95ce7acb5012ab66f2da11be914a39d2f0484，來源3.36。Root單獨實作／覆核，禁止Agent與替代聊天，不改任何README，不release／tag。固定U1–1000未證實全完成，本批是既有告警與來源接線修補。

AlertService普通Check原以CPU raw scalar與GPU可變row取得溫度。這些值可在frame未發布、整拍失敗或過期時仍是正值／舊值；且active但缺值時沒加入banner，造成告警在尚未確認恢復時隱形。先前CheckFailedFrame只保護明確失敗入口，沒有覆蓋普通Check。

新增CaptureTemperatureSnapshot，從一次已發布frame，按原30秒單調有效窗取得nullable溫度，與記憶體共用身份／裝置／單位／IsUsable／同名歧義校驗。不讀sensor.Value或可變GPU row；只在單CPU裝置取封裝／既有fallback／可用core最大值，拒多CPU直接猜末顆。fallback排除TjMax距離／上限標籤，不能把它們當當前絕對溫度；只取實際可用子集最大值，不聲稱完整核心覆蓋。主GPU仍為原先第一顆，不因缺值偷偷換第二顆。

AlertService在任何通知回呼前取得本拍溫度，顯式自訂規則與legacy規則保持同frame；合法溫度才進閾值／遲滯判定。缺值、失敗、過期／未來時間、關閉或身份歧義時，原active latch保持並列「本拍無可用讀值；尚未確認恢復」，不觸發新診斷／通知或宣稱解除。主開關、>=觸發／<閾值減3才恢復、10分鐘診斷冷卻不變；負載與長期格式另批。

新增10方法（3 Fact、7 Theory）共39展開案例：CPU／GPU各自的未發布provider與可變row、16種缺值／非法溫度與恢復遲滯、失敗普通Check、六個過期／未來／關閉、六個身份／角色歧義、多socket拒猜、core fallback與TjMax排除、主GPU不自動換卡、兩類通知重入發布與主開關。只用注入provider、測試自有temp規則檔，不建MainViewModel、不走硬體／MSR／網路，並斷言告警評估不增加provider讀取。

乾淨來源8253 Fact（含7 Property）＋1196 Theory＝9449方法；主樹保留原native候選27方法，為8268＋1208＝9476。739服務／1910 C#／867頂層測試檔不變；這些數字不是功能完成率。

集中clean-target01：測試／CLI建置exit0（80／6 warnings、0 errors），534/534通過、0失敗／略過。SensorAlertFailedPoll62含新增39，SensorObservation106及既有記憶體畫面／歷史／健康／診斷與來源／文件／scanner守門均通過。49列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119個精確身份與ledger一致、零增刪、ledger未寫。四C#任務檔與主樹exact bytes一致；來源方法數經反射守門核對。證據WORK/evidence/temperature-alert-observations-clean-target01/及同名qualification。未重跑full，最近完整full仍R432–441的12094；本批無真硬體／驅動或像素驗收。R732–747像素失敗仍保留、長期v2缺值0編碼未修、R364 blocked、DWPD deferred。基底與intake在WORK/next-defects/temperature-alert-observations/v1/。

# R754：記憶體畫面保留缺值與真零的差別

2026-12-04，Asia/Singapore。base 78a2dc92b50695790bff48ed0c941e920c576053，來源3.36。Root單獨實作／覆核，禁止派遣、fork、恢復Agent或新增替代聊天。不修改任何README，不release／tag；固定U1–1000尚未證實全完成，本批是既有適配／bug修補。

R753已修資料層文字與健康列，但Overview、Bottleneck的七段字、主卡及Memory容量列仍直接綁numeric相容0，RadialGauge也把不可用值當正常0。新增MemLoadValue／HasMemLoad與三個nullable容量getter，均使用同一已發布觀測規則；相容numeric API仍回0，未改簽章。PublishSensorObservations在成功、失敗拍與同sequence過期時通知新屬性，不讀provider快取。有效容量分量可以個別顯示，缺任一側或總和0不捏造總量。

Overview／Bottleneck七段字改綁nullable值，以「--」表示未取得有效觀測；Overview主卡改用MemLoadText。Memory三容量列改用nullable欄位。Overview使用率條與Memory進度條在不可用時Hidden並保留版位；實際0仍是可用的空條與0%。CPU／GPU讀值與樣式、版面結構及歷史格式不在本批改動範圍。

RadialGauge新增向後相容的IsValueAvailable相依屬性，既有呼叫預設true。不可用或Value為NaN／Infinity時停止舊動畫、數字「—」、隱藏單位並清除數值弧線；恢復時直接顯示第一個有效值，避免從捏造0起算動畫。既有有限有效值間的平滑動畫保留；非有限Max採原100比例後備，避免產生非法geometry。記憶體儀表的可用性失去DataContext時亦預設false。

ui-ux-pro-max沿用前批已核讀的Empty States（Feedback／All）及WPF繫結／UI執行緒指引。注入測試使用實際Overview DataTemplate、BottleneckView、MemoryView及RadialGauge，不建立MainViewModel、不啟動採集／清理／高負載操作。新增四個方法（1 Fact、3 Theory），15展開案例：缺值、失敗拍、同sequence過期、身份未知、重複感測器、多記憶體來源、來源替換與同源恢復、真0與正值、兩種缺側容量和三種0容量分量、動畫中失效與三種非有限值。沿用純觀測測試補nullable getter與通知斷言。控制項狀態／實際繫結測試不等於像素或全頁無錯驗收。

乾淨來源8239 Fact（含7 Property）＋1179 Theory＝9418方法；主樹保留原記憶體候選27方法，為8254＋1191＝9445。739服務／1910 C#／867頂層測試檔不變；這些都不是U10000功能完成率。

集中clean-target01：測試／CLI建置exit0（80／6 warnings、0 errors），442/442通過、0失敗／略過。新增MemoryObservationUi15／15、SensorObservation82、DashboardLayout14、RunTextBinding2，以及既有記憶體告警／歷史／健康／診斷與來源／文件／scanner守門。44列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119個精確身份與ledger一致、零增刪、ledger未寫。七個C#／XAML任務檔與主樹exact bytes一致；來源方法數經反射守門核對。證據WORK/evidence/memory-ui-observation-clean-target01/及同名qualification。未重跑full，最近完整full仍R432–441的12094；本批實際繫結／控制項狀態通過，不是像素驗證。前批定向證據分帳；原R732–747像素未通過、長期v2零編碼與圖層逐點validity未修。R364 blocked、DWPD deferred。基底與intake在WORK/next-defects/memory-ui-observation/v1/。

# R757：感測引擎狀態只根據已發布的有效觀測

2026-12-04，Asia/Singapore。base 6d101feb750ae934bdcb56345f64a2826e6de411，來源3.36。Root單獨實作／覆核；禁止派遣、fork、恢復Agent或替代聊天，不修改任何README，不release／tag。本批修現有感測消費端，不新增U10000完成項；固定U1–1000仍無全完成證據。

DriverReadyService原以CpuLoad>0、CpuTemp>-273或MemLoad>0判LHM「已就緒」。這會把有效的0負載當成沒讀到；CPU scalar也可在Poll尚未發布、輪詢失敗或frame過期時讀到provider快取，因此不構成該次狀態的有效觀測證據。

新增SensorService內部CaptureReadinessSnapshot，只取得一次已發布frame並在相同30秒單調計時窗內計數IsUsable觀測；不重新存取sensor.Value／scalar、亦不輪詢硬體。未建立／關閉的服務、空觀測、失敗、非有限或不合理值、缺識別碼／重複身份、來源Unknown與過期／未來時間均不取得綠色狀態。有效負載0或風扇0可計入，不能把有限真零誤當缺值。來源內部是否真正更新仍未知，這一層只驗本程式收到的發布觀測與有效性。

DriverReadyService將LHM狀態改為「已取得有效觀測／未取得有效觀測」，附本拍可用／上報數與限制，明示不代表全部硬體、驅動或感測器就緒。UpdateLhmReadiness與原ProbeAsync共用同一路徑，評估本身不開驅動；完整ProbeAsync仍保留使用者明確操作的MSR路由，測試不呼叫它。補發HasLhmDetail通知，供實際顯示屬性回報。

新增10個方法（6 Fact、4 Theory）共24展開案例：三類真零、六種無效值、0／30秒邊界及多一tick／過期／未來、缺服務、空發布、未發布provider變更、失敗後正值快取與真零恢復、四類Unknown來源、部分觀測與屬性通知、Dispose撤銷就緒。使用注入IComputer／IHardware／ISensor，不建MainViewModel、不用真MSR／驅動／網路，並斷言評估沒有新增provider數值讀取。

乾淨來源8250 Fact（含7 Property）＋1189 Theory＝9439方法；主樹保留原記憶體候選27方法，為8265＋1201＝9466。739服務／1910 C#／867頂層測試檔不變，非功能完成率。

集中clean-target02：測試／CLI建置exit0（80／6 warnings、0 errors），495/495通過、0失敗／略過。SensorObservation106含新增24，既有記憶體畫面／歷史／告警／健康／診斷與來源／文件／scanner守門均通過。49列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119個精確身份與ledger一致、零增刪、ledger未寫。三C#任務檔與主樹exact bytes一致；來源方法數經反射守門核對。首次target01因摘要殘留lhmOk編譯失敗，原結果及log保留；已修正摘要並在MSR等待後重新評估感測有效窗，再以全新輸出跑target02，未改斷言或略過測試。證據WORK/evidence/sensor-readiness-observations-clean-target02/及同名qualification。未重跑full，最近完整full仍R432–441的12094；本批無真硬體／驅動或像素驗收。原R732–747像素候選仍未通過、長期v2缺值0編碼未修、R364 blocked、DWPD deferred。基底與intake在WORK/next-defects/sensor-readiness-observations/v1/。

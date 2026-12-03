# R756：有限歷史平均值與同窗圖表文字

2026-12-04，Asia/Singapore。base 4310e987c343221e7d2d07c0a237b56023c37e69，來源3.36。Root單獨實作／覆核，禁止派遣、fork、恢復Agent或替代聊天。不修改任何README、不release／tag；固定U1–1000尚未證實全完成，本批是既有資料／圖表修補。

MetricHistory只接受有限有效輸入，但原sum/n仍可因兩個有限大值相加溢位而顯示Infinity平均值。改為按視窗最大絕對值正規化、補償求和，再除有效樣本數並還原比例，均值維持有限且在已觀測值範圍；缺值仍不計入，真0與ring wrap保持。這是double運算的穩定性修補，並非任意精度算術；最小次正規數與巨大尺度混合仍有浮點捨入／下溢限制。

HistoryGraph與Oscilloscope原先分開讀CurrentText與SnapshotObservations，背景Push可在兩次讀取間改變最後一槽。新增內部CapturePlotSnapshot，在同一短鎖內複製觀測視窗與CurrentText；兩圖改一次取得文字及geometry輸入。既有公開getter／Snapshot／SnapshotObservations、圖形分段規則、Update事件鎖外呼叫與長期v2格式保持。此契約只保證這個圖表快照的文字與樣本同窗，不宣稱全部獨立getter是一筆原子交易。

新增四方法（3 Fact、1 Theory）與11展開案例：八種同號／異號有限極值的平均、極值相消後小殘差、wrap／缺值／真零、快照文字與陣列的分離及5000次writer／reader並行快照對帳。既有實際geometry與缺值畫面繫結回歸繼續納入集中測，不用純來源字串取代行為斷言。沒有MainViewModel／硬體／網路／清理或高負載操作；geometry／狀態仍不等於像素。

乾淨來源8244 Fact（含7 Property）＋1185 Theory＝9429方法；主樹保留原記憶體候選27方法，為8259＋1197＝9456。739服務／1910 C#／867頂層測試檔不變，非功能完成率。

集中clean-target01：測試／CLI建置exit0（80／6 warnings、0 errors），471/471通過、0失敗／略過。MetricHistory25／25含新增11、HistoryObservationUi16、MemoryObservationUi15、SensorObservation82，以及既有記憶體告警／歷史／健康／診斷、版面／繫結及來源／文件／scanner守門。48列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119個精確身份與ledger一致、零增刪、ledger未寫。四C#任務檔與主樹exact bytes一致；來源方法數經反射守門核對。證據WORK/evidence/history-window-consistency-clean-target01/及同名qualification。未重跑full，最近完整full仍R432–441的12094；本批資料／geometry／狀態驗證不等於像素驗收。前批定向結果分帳，長期v2缺值0編碼尚未修，原R732–747像素仍未通過、R364 blocked、DWPD deferred。基底／intake在WORK/next-defects/history-window-consistency/v1/。

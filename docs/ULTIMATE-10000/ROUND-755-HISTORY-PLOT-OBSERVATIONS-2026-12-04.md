# R755：即時走勢按有效樣本分段，不跨缺值繪圖

2026-12-04，Asia/Singapore。base 99cedbf5612172d6657e2333700c86a2f25add66，來源3.36。Root單獨實作／覆核；禁止派遣、fork、恢復Agent或替代聊天，不修改任何README、不release／tag。固定U1–1000尚未證實全完成，本批是既有圖表適配／bug修補。

R752已讓即時記憶體歷史推入nullable觀測，但圖層仍只取Snapshot的double[]，把內部缺值0連成正常折線／填色，最後一槽缺值還會出現0光點。MetricHistory新增SnapshotObservations，一次複製同一環形視窗的值與有效性；null保留原時間槽，真0仍為0。Push及兩種快照共用短鎖，通知在鎖外發送。舊Snapshot簽章、順序及缺值0編碼保留，不改長期HistoryStore v2格式或13槽索引。

HistoryGraph與Oscilloscope改讀nullable快照，使用共用HistoryPlotGeometry生成連續有效區間的獨立PathFigure。折線與面積都不跨缺值，孤立真值（包含0）有獨立點；最新一槽缺值就不畫最新光點，避免把更早的點當現在值。單一有效初始樣本只顯示點，不捏造整段線。圖形UI物件仍只建立一次，之後更新geometry；不按每段重建視覺樹。沒有有效值或來源被清除時，舊geometry亦清空。

非有限或非正FixedMax走既有auto-scale用途，有限極值的上限留白避免溢位；示波器先縮放再相減，讓有限正負極值不產生Infinity範圍／NaN座標。這不代表完整統計極值精度認證；MetricHistory平均值原有浮點求和策略未改。來源更新時間與取樣有效性沿用既有定義，不新增採集／硬體I/O。

測試以實際HistoryGraph／Oscilloscope的geometry和控制項狀態驗證兩段折線／面積界線、孤立零、末槽缺值、空來源、第一個真值、ring wrap、NaN／Infinity缺值、有限極值／非法比例，以及視覺子物件身份保持。兩個模型測試驗nullable快照分離、wrap與Updated回呼讀取完整視窗；既有真零／非有限／順序斷言亦補nullable對帳。新增七方法（2 Fact、5 Theory）、18展開案例。ui-ux-pro-max沿用已核讀的Empty States與WPF指引；本批為實際geometry／狀態證據，未聲稱像素通過。

乾淨來源8241 Fact（含7 Property）＋1184 Theory＝9425方法；主樹保留原記憶體候選27方法，為8256＋1196＝9452。739服務／1910 C#／867頂層測試檔不變；非U10000功能完成率。

集中clean-target01：測試／CLI建置exit0（80／6 warnings、0 errors），460/460通過、0失敗／略過。HistoryObservationUi16／16、MetricHistory14（含新2）／14、MemoryObservationUi15、SensorObservation82，以及既有記憶體告警／歷史／健康／診斷、DashboardLayout／RunTextBinding和來源／文件／scanner守門。48列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119個精確身份與ledger一致、零增刪、ledger未寫。四個C#任務檔與主樹exact bytes一致；來源方法數經反射守門核對。證據WORK/evidence/history-plot-observations-clean-target01/及同名qualification。未重跑full，最近完整full仍R432–441的12094；本批geometry／狀態通過，不是像素驗證。R754等定向證據分帳。長期v2零編碼尚未修，原R732–747像素仍未通過、R364 blocked、DWPD deferred。基底／intake在WORK/next-defects/history-plot-observations/v1/。

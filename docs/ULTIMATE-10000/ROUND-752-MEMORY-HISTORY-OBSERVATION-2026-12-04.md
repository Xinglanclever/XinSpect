# R752：記憶體歷史消費已發布觀測

2026-12-04，Asia/Singapore。base c08eef68b125191d06969f3ae0189aa45f8796a2，版本3.36。Root單獨實作／覆核；禁止派遣、fork、恢復Agent或替代聊天。不修改README，不release／tag；固定U1–1000尚無逐條全完成證據，本批修既有bug，不按輪次或案例數增加完成數。

HistoryMetrics.Read原從live.MemLoad與MemUsedGB讀可變provider cache，MetricsPump即時記憶體歷史也直接讀scalar。因此成功poll中個別來源缺值、過期或尚未發布的cache可能進入歷史。整拍Poll失敗的production pump原本會發布failed frame後throw，跳過長期HistoryStore.Sample；本批不把這條既有保護說成新增，也不在失敗拍寫入長期歷史。原失敗路徑未推進即時記憶體槽，最新數字因此仍可能停在前拍。

共用CaptureMemorySnapshot加上獨立可用的UsedGb／AvailableGb，沿用單一Memory裝置、identity／unit／state、30秒單調窗、future及disposed守門。每個有效分量可獨立保留，TotalGb仍要求同裝置兩個有效分量、finite且正值，沒有用局部量假裝總容量。HistoryMetrics.Read在入口只取一次記憶體快照，Load及Used兩槽不再讀provider.Value。正常即時歷史也取同一投影；失敗路徑抽出實際呼叫的PublishFailedMemoryHistory，發布failed frame並推null槽，不污染即時平均／極值，真零仍是有效樣本。CPU／GPU其他歷史來源未改。

長期v2仍13槽、原索引與0缺值編碼，沒有改格式或寫入NaN；該格式不能區分逐點缺值與真實零，混合缺值統計與舊資料有效性也未解決。即時MetricHistory能分辨null的最新文字與統計，但既有Snapshot只輸出數字，圖層尚未接收逐點validity，不能宣稱已完成可視斷線。這兩個限制明列待辦，不以本批接線冒稱全面修好記憶體缺值。

四檔來源／測試變更；新增7方法（3 Fact＋4 Theory），23個展開案例。fake provider與可控單調鐘驗證原cache／pending／published、部分缺側、非法／零、stale／future／disposed、未知／歧義identity、多Memory與virtual-only、失敗發布／真零恢復；另從HistoryStore.Sample經Flush／重新載入核對v2佈局與發布讀值。沒有初始化硬體、MainViewModel或WPF視覺，也未執行任何清理。

乾淨來源8233 Fact（含7 Property）＋1172 Theory＝9405方法；主樹含原未提交記憶體27方法，為8248＋1184＝9432。739服務／1910 C#／867頂層測試檔不變，不是功能完成率。集中clean-target01：測試／CLI建置exit0（80／6 warnings、0 errors），294/294通過、0失敗／略過。SensorObservation62含新23，既有failed-poll23、alert engine23、store10、Bottleneck55，History／MetricHistory51及來源／文件／scanner70。28列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner export119個精確身份與ledger相同，零新增／移除、ledger未寫。四C#與主樹exact bytes一致；方法統計由來源／反射守門核對。證據WORK/evidence/memory-history-observation-clean-target01/及同名qualification。沒有重跑full；最近完整全綠仍R432–441的12094。

R749／R750／R751的定向證據保留分帳。原R732–747的WPF像素未通過，不能合併其core03／close03冒稱full；R364 blocked、DWPD deferred。基底／intake與原bytes在WORK/next-defects/memory-history-observation/v1/。

# R750：診斷記憶體資料不再從缺值製造零

2026-12-04，Asia/Singapore。base 6b2f8d5c089a9639d152eff64f25bdcec57c80cc，版本3.36。固定U1–1000未證實全完成，本批只修既有診斷接線，不增加完成項數。Root單獨實作／覆核，禁止派遣、fork、恢復Agent或替代聊天；README不改，不發版／tag。

確認缺陷：BottleneckFactsCollector直接採用SensorService.MemLoad的0回補值，沒有記憶體感測器也會算成正常0%並增加live confidence；MemTotalGB以兩個各自回0的scalar相加，只有已用或可用一側也會成為「總容量」。兩個getter還可能重新讀取provider快取，失敗／過期與顯示中的那拍觀測不能靠數字區分。

現在診斷只消費同一份CurrentSensorFrame，以既有cached sensor binding對到該拍原有身份／單位／六態／信任；不重讀provider.Value。最多走訪既有16,384筆已發布觀測，與統計同樣採30秒單調鐘新鮮度窗。缺值、讀取失敗、非finite、future／stale、已關閉、session-only身份與重複身份都不進診斷數值；同角色同單位同裝置卻有多個ID亦拒絕默選第一筆，多個Memory裝置不默選最後一個。

實體總量必須來自同拍、同裝置的兩個可用GB欄位，相加須finite且正值。真實0%與單邊容量為0仍保留；不把缺側當0補齊，不把Virtual Memory當Physical Memory。BottleneckFactsCollector的生產Live路徑呼叫同一個CollectLiveMemory helper，缺服務時清空原有兩欄，讓R749的Unknowns與confidence規則收到真正null。原始狀態、理由與取得時間留在SensorFrame；來源內部更新時間仍未知。

只改兩份SensorService來源、BottleneckFactsCollector及既有SensorObservationTests；12個新方法（8 Fact＋4 Theory），27個展開案例全部用DispatchProxy假provider與單調鐘，沒有真實硬體輪詢、壓力負載或記憶體清理。檢測的是生產service／collector helper／analyzer鏈，沒有啟動完整WPF MainViewModel。

範圍限制：舊公開scalar getters、UI、其他scalar消費者、升級建議及HistoryStore的0編碼未改；既存歷史的有效性不能由本批追認。原記憶體native／WPF候選繼續保留，target02像素失敗未通過。R749純規則已獨立交付6b2f8d5c，與本批分帳。R364 blocked，DWPD deferred。

乾淨檢出8222 Fact（含7 Property）＋1166 Theory＝9388方法；主工作樹另有27個未提交記憶體方法，為8237＋1178＝9415。739服務／1910 C#／867頂層測試檔不變，均非功能完成率。最近完整全綠仍R432–441的12094/12094。集中clean-target01已完成：測試／CLI建置exit0（80／6 warnings、0 errors），167/167通過、0失敗／略過。SensorObservation39含本批27個新展開案例、既有失敗poll告警3與Bottleneck55；另來源／公開文件／scanner守門70。19個列定輸入前後SHA-256零漂移；TRX時間、hash與分帳保存在WORK/evidence/memory-observation-diagnostic-clean-target01/及同名qualification。原TRX記錄production scanner精確身份對帳守門已通過，ledger現有119筆且bytes與base相同；本次TRX未保留成功測試的stdout，沒有獨立export，不冒稱已回讀匯出。未另重跑scanner或完整全套。四份C#在主目錄與乾淨檢出exact bytes一致；來源方法表由反射一致性守門驗證。

基底、intake及原bytes在WORK/next-defects/memory-observation-diagnosis/v1/。首個多檔apply_patch因collector長分隔線context不符而整筆拒絕，檢查後四檔均未改；後續分開套用，沒有編譯或測試結果被隱藏。

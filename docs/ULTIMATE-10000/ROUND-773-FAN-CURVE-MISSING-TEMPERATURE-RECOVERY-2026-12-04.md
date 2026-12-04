# R773：風扇曲線缺溫度恢復與控制權追蹤

2026-12-04，UTC。base45d26f4e136464ec546dcec803ed58e116c12c06，來源3.36。Root單獨實作／覆核，禁止Agent，README十檔不改、不release／tag。修既有控制流程，不新增U序號／硬體讀取。原生預設自動壓縮，舊比例停工政策撤銷。

原流程在缺溫度時直接略過，可能留下先前低速手動輸出；AllowStop／樣板重置數值快取也會失去接管記錄。還原失敗、停用或重新綁定後則可能忘記仍待還原的控制器。現在控制權獨立於數值快取，缺溫度交還自動，SetDefault失敗保留待重試狀態並顯示硬體狀態未確認，成功後才釋放。空清單、已停用與舊綁定也持續恢復；沒有接管過的不新增還原。

每Tick只捕獲一份已發布且有效的CPU／GPU溫度，不把pending provider cache拿來降低風扇輸出。Hotter單側fallback保留，兩級閘門／WriteGate／最低20%／AllowStop／遲滯保持。撤銷寫入只允許必要還原；既有還原失敗須先成功後才可再手動。手動native throw可能已部分生效，會保留恢復義務，不冒稱套用成功。

手動寫入前追蹤控制權，避免IsManual通知中DisableAll／Attach／ReleaseFor後又被外層重新接管；Tick防同步重入並以清單快照驗綁定。服務摘要分開描述啟用條數、持有控制權數與有效溫度，還原失敗另列。ReleaseFor仍代表使用者明確手動轉交，不撤銷其後的手動設定。

原始TRX確認新增12方法（7 Fact、5 Theory），共31案例通過。十種缺值／失敗／過期／身分歧義、pending publication、五種還原失敗轉換、快取重置、關閉閘門、手動轉交、20%與停轉、detach、native部分失敗、遲滯，以及五種通知撤銷與Tick重入。測試只用注入的假控制器與假provider，沒有真硬體操作或主VM。

來源統計乾淨8319 Fact（含7 Property）＋1269 Theory＝9588方法，主樹含native候選27方法為8334＋1281＝9615。739服務／1910 C#／867頂層測試檔不變，均非案例數或U完成率。集中clean-target01實跑1213/1213、0失敗／略過，測試／CLI建置exit0。新增FanCurveControlRecovery31案例；既有FanCurve24、HardwareOperationGate29、SensorObservation544、共享UI41、GPU row3及發布／告警／歷史／健康／超頻／來源守門亦納入。71列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119身份與ledger一致、零增刪、ledger未寫。兩官方generator checks0。證據WORK/evidence/fan-curve-missing-temperature-recovery-clean-target01/及同名qualification；未跑full、實機或像素驗收。

風扇穩定鍵仍是位置＋顯示名稱，未加原生卡住I/O的硬取消，不宣稱平台相容或真實BIOS模式已驗。原native記憶體候選與MemoryCleanView像素失敗仍保留，各次失敗與回歸分帳。未驗硬體、驅動、完整full或全Windows矩陣，full基線12094；長期v2仍0編缺值，R364 blocked、DWPD deferred，U1–1000未證實完成。

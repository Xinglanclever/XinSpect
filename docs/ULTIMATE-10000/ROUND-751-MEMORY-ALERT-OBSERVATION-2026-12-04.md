# R751：記憶體告警不以缺值或新快取偽造恢復

2026-12-04，Asia/Singapore。base 06f86a4554f80ffb2801ae86ede2daec72978028，版本3.36。Root單獨實作／覆核；禁止派遣、fork、恢復Agent或替代聊天。固定U1–1000未證實全完成，只修既有bug，不按輪次增加完成數；README不改，不release／tag。

確認缺陷：AlertService.Check的自訂感測告警使用CurrentSensorFrame，舊記憶體告警卻兩次讀live.MemLoad。成功poll但Value缺失或非法時，scalar回0會解除先前active latch；尚未發布的provider高值也可能提前觸發。先前CheckFailedFrame只保護明確失敗路徑，不能代替有效性與新鮮度。

現在舊記憶體告警使用與自訂規則同一次取得的不可變frame。R750共用投影改名CaptureMemorySnapshot並接受呼叫端已取得的frame；Bottleneck原入口沿用相同行為。來源失效、過期、future或已關閉時，active latch保持未解並顯示「本拍無可用讀值；尚未確認恢復」，不產生新觸發、不假定恢復；只有有效低讀值（含真實0）才按既有5%遲滯解除。主開關仍可清空latched狀態，既有10分鐘診斷cooldown不改。未讀provider.Value，也未新增任何AI／網路呼叫。

自訂規則通知期間即使又發布一拍，這次舊規則仍使用最初那拍；下一次Check才採用新frame。共用記憶體投影沿用統計的30秒單調窗，自訂引擎的既有窗不改；這不是來源更新時間認證。只有記憶體舊規則遷移，CPU／GPU舊scalar、UI、其他消費者與HistoryStore的0編碼仍未改。

本批兩份服務來源、Bottleneck collector接線名稱及既有SensorAlertFailedPollTests；新增10方法（8 Fact＋2 Theory）、20個展開案例。使用假provider、可控單調鐘偏移、臨時本機規則store與通知事件重入，驗證active／inactive缺值、真零恢復、raw／pending快取、stale／future、disposed、普通Check接失敗frame、master disable及同拍重入。沒有真實硬體、記憶體清理、WPF像素驗收或外部診斷。

乾淨檢出8230 Fact（含7 Property）＋1168 Theory＝9398方法；主樹含另27個未提交記憶體方法，為8245＋1180＝9425。739服務／1910 C#／867頂層測試檔不變，方法與案例數均非功能完成率。集中clean-target01：測試／CLI建置exit0（80／6 warnings、0 errors），220/220通過、0失敗／略過。既有failed-poll類23（含新20）、sensor observation39、alert engine23、alert store10、Bottleneck55，另來源／公開文件／scanner70。22列定輸入前後SHA-256零漂移；scanner119個精確身份與ledger相同，零新增／移除、ledger未寫。四C#與主樹exact bytes一致，來源方法表由反射一致性守門驗證。原TRX、時間、hash與fresh export在WORK/evidence/memory-alert-observation-clean-target01/及同名qualification。沒有重跑full；最近完整全綠仍R432–441的12094。

R749的132及乾淨79、R750乾淨167均保留分帳。原R732–747 target02像素失敗仍未通過，core03 193與close03 70不能拼成full；R364 blocked、DWPD deferred。基底／intake與原bytes在WORK/next-defects/memory-alert-observation/v1/。

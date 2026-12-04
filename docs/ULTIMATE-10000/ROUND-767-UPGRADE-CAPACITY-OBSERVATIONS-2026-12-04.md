# R767：升級建議容量與同拍來源修補

2026-12-04，Asia/Singapore。base d631cf171044634975bb38a1bbbcd454b0d78100，來源3.36。Root單獨實作與覆核、禁止Agent。README不改、不release／tag；固定U1–1000未證實全部完成，本批是既有consumer bug修補，不新增ordinal或硬體採集。

UpgradeFactsCollector原先直接讀取PrimaryGpu.VramTotalMB，可能把失敗前的舊值、可變列值或未發布provider快取當成目前容量。名字與存在狀態亦依可被重排／置換的public Gpus集合，與既有固定主GPU快照可能不同卡。現改用cached binding的不可變Name副本及已發布主GPU的有效total；缺值、失敗、過期、未來時戳、身分不明／重複、同名角色歧義皆不提供數值，不改選另一張有值的卡。

容量沿用MB/1024到既有GB欄位的換算。獨立正total仍可用，不要求used也有效；used大於total不會抹掉已有效的total，沒有用此推算用量。UpgradeFacts的數值缺席仍為0，規則既有>0守門保持，不把0宣稱成已確認容量。GPU盤點標籤與現在數值分開；名稱的獨顯啟發式與未知時保守true政策保持，非硬體分類認證。移除的raw VRAM分類分支本來已被未知名稱最終true涵蓋，沒有新增名稱清單或門檻。

Collect入口先捕獲Live與一個frame，記憶體fallback、GPU與儲存皆接收這個caller frame。記憶體仍以正SMBIOS模組總量優先，只有fallback改用同拍有效的實體used/available pair；真0分量保留，無完整pair不回填舊值。沒有新增WMI、驅動、負載或provider getter呼叫；其他盤點與歷史並非原子硬體快照。

既有SensorObservation類增加9方法（3 Fact、6 Theory），實跑46個新增展開案例通過：獨立total與無效used6、非法total6、不可用狀態8、public rows重排／置換1、published／pending／caller frame與精確30秒邊界1、名稱保守啟發式8、實體pair來源9、零／非法分量6、memory caller frame1。純注入沿用真實helper，未建立完整MainViewModel或實機採集。

乾淨來源8294 Fact（含7 Property）＋1241 Theory＝9535方法，由反射文件守門核對；主樹另含native候選27方法，來源統計為8309＋1253＝9562，不宣稱主樹本輪完整測試。739服務／1910 C#／867頂層測試檔不變，方法數不是案例數或功能完成率。

集中clean-target01已實跑871/871、0失敗／略過，測試／CLI建置exit0（80／6 warnings、0 errors）；SensorObservation408含新增46、SensorCrossCheck24及既有升級／健康／診斷、告警、歷史、畫面繫結與來源／公開文件／scanner守門通過。51列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze。fresh scanner119身份與ledger一致、零增刪、ledger未寫；兩官方generator checks0。證據WORK/evidence/upgrade-capacity-observations-clean-target01/及同名qualification。未跑full、實機或像素驗收。R766舊報告殘留「尚待執行」段落，本次只依其原qualification／TRX回填，不回寫原freeze。intake曾把R765亦列為疑似殘留，實讀已確認R765結果文字正確、未修改它。最近完整full仍12094；原native／MemoryCleanView像素失敗、長期v2零缺值編碼、UI／超頻raw scalar、R364 blocked及DWPD deferred保持。Session1仍Disconnected，無新渲染條件，不重跑像素或削弱斷言。

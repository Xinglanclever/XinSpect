# R762：健康總評使用同拍CPU／GPU／記憶體觀測

2026-12-04，Asia/Singapore。base 7f96cab95ab70e13846c9b31490f0a0698cbcfb2，來源3.36。Root單獨實作／覆核，禁止Agent；不改README、不release／tag。固定U1–1000尚未證實全完成，本批修既有健康總評，非新增計劃完成項。

HealthReport原直接讀CpuTemp、CpuLoad與PrimaryGpu可變row。缺CPU負載時相容scalar回0而顯示Good，未發布poll也可滲入評分。原記憶體snapshot在前三個HealthItem通知之後才取得，任何通知回呼發布新poll都可能使同一份報告跨拍。感測服務沒有GPU時，原文字「無獨立顯示卡」也超出了列舉證據。

Update進入時先捕獲一個已發布SensorFrame，取得CPU負載／溫度、主GPU溫度及記憶體snapshot，之後才更新任何HealthItem。沿用既有身份／單位／有效域／30秒單調鐘freshness閘門，消費端不讀provider。真0%負載保持Good；缺值、失敗、過期、未來時間、disposed、缺身份、重複ID、同名歧義與多CPU不確定選擇保持Neutral與「—」。主卡缺值不改用第二張卡。

CPU／GPU缺值有具體detail，Summary與Advice逐項附「尚未確認」，不再用「各項指標正常」概括未知。未列舉GPU只說服務未列舉、硬體存在性未確認，不推斷沒有獨顯。有效低風險摘要限於已取得的指標；已知Critical／Serious建議仍保留，未知提示不蓋掉真正風險。

原Warning／Serious／Critical扣分8／18／32與數字Score保持相容。Score是已知指標的既有扣分計算，缺值不額外扣分，因此100仍可能伴隨未知提示，不能當完整健康認證。磁碟溫度／空間／壽命仍沿既有取值與規則，本批未改全部健康輸入或長期v2格式。

新增10方法（6 Fact、4 Theory）實跑33個新增展開案例通過：CPU有效負載與分級邊界、非法負載、兩種溫度角色、7類不可用／歧義、pending／mutable隔離、通知回呼重入、主卡不換卡、缺服務／缺列舉、風險與未知共存、恢復真零與多CPU拒猜。注入CPU／GPU／memory provider，不開硬體／驅動／網路，斷言實際HealthItem文字／severity／score／summary／advice。舊記憶體恢復測試原本斷言整份報告沒有任何未知，現收窄成僅清除記憶體未知並確認缺CPU／GPU仍未知，避免把其他來源缺席冒稱恢復。

乾淨來源8274 Fact（含7 Property）＋1214 Theory＝9488方法，經反射文件守門確認；主樹另有原native候選27方法，來源統計為8289＋1226＝9515，未宣稱主樹本輪完整測試。739服務／1910 C#／867頂層測試檔不變，非功能完成率。

集中clean-target01：測試／CLI建置exit0（80／6 warnings、0 errors），665/665通過、0失敗／略過。SensorObservation237含新增33，既有畫面／歷史／健康／診斷、告警與來源／文件／scanner守門通過。49列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119個精確身份與ledger一致、零增刪、ledger未寫。兩C#任務檔與主樹exact bytes一致；乾淨來源方法數經反射守門核對。證據WORK/evidence/health-published-observations-clean-target01/及同名qualification。未重跑full，最近完整full仍R432–441的12094；本批無真硬體／驅動或像素驗收。原R732–747像素候選仍未通過、R364 blocked、DWPD deferred。intake／基底及政策保存見WORK/next-defects/health-published-observations/v1/。

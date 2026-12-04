# R776：風扇發布觀測與唯一RPM通道配對

2026-12-04，UTC。basea85f4a2039f879b1eaa141ca45ae04bcee0c2ccf，來源3.36。Root單獨實作／覆核，禁止Agent，README十檔不改、不release／tag。不新增U序號、採集或控制通路。原生預設自動壓縮，舊比例停工政策撤銷。

原風扇頁在廣義Publish直接重讀provider快取，failed publication與過期不更新列；RPM無法按編號配對時則取第一顆，可能將另一顆轉速顯示到目前控制器。現在服務建立列時綁定固定published accessor，輸出與RPM只用同一不可變CurrentSensorFrame，沿用30秒單調有效窗、單位／來源唯一性／六態／信任檢查，getter不讀provider.Value。隱藏頁面也不保留舊成功；失敗與同序過期均通知清值。外層Publish不再以raw loop覆寫通知內較新發布。

RPM只按同一硬體節點的一對一通道編號配對，無編號時要求唯一且完全相同名稱。重複控制器／RPM編號、多個或溢位索引、配不到與只在其他節點找到均留未知，不再以第一顆或單例猜測。此為provider名稱通道關係，不代表實體插座／接線認證。數值有效性獨立，已知身份下百分比缺值不抹合法RPM；真0%與0RPM保留。

服務綁定列初始50%僅是手動目標預設值，不是量測輸出；後續發布不覆蓋使用者目標。手工建立列保留顯式Tick相容性。沒有新增poll、native命令、寫入豁免或來源內部更新時間。R773–775控制權／安全下限／錯誤回報保持。

原始TRX確認新增10方法（7 Fact、3 Theory），共32案例通過。涵蓋pending／已發布、無額外Value讀取、失敗／過期／未來／disposed／session／重複／role歧義、獨立欄位及真0、八類配對、雙裝置、通知恢復、重入、手工列與目標分離；1個真實FanControlView DataTemplate案例核對輸出／RPM文字從成功到失敗、真0恢復和過期。全為假provider／IControl／ISensor，不執行真風扇控制；控制項與繫結證據非像素。

來源統計乾淨8338 Fact（含7 Property）＋1287 Theory＝9625方法，主樹含native候選27方法為8353＋1299＝9652。739服務／1910 C#／867頂層測試檔不變，均非案例數或U完成率。集中clean-target01實跑1306/1306、0失敗／略過，測試／CLI建置exit0。新增FanCurveControlRecovery32案例，該class共124；含1個實際FanControlView template發布／缺值／真0繫結案例，既有曲線24、Gate29、SensorObservation544、共享UI41及來源／文件／scanner守門亦納入。79列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119身份與ledger一致、零增刪、ledger未寫。兩官方generator checks0。證據WORK/evidence/fan-published-observations-clean-target01/及同名qualification；未跑full、實機或像素驗收。

provider名稱不是實體接線，native硬取消／平台矩陣仍未驗。原native記憶體候選與WPF像素失敗保留，full基線12094；長期v2仍0編缺值，R364 blocked、DWPD deferred，U1–1000未證實完成。

# R772：GPU逐卡顯示與AI摘要的發布觀測

2026-12-04，UTC。base a7cd510f618d26d52322e09738ca4f7fd819018a，來源3.36。Root單獨實作／覆核，禁止Agent，README十檔不改、不release／tag。修既有消費端，不新增U序號／硬體讀取。原生預設自動壓縮，舊比例停工政策撤銷。

GpuView逐卡列原於Publish直接重讀provider caches，缺負載／VRAM補0、failed publication不清舊列；AI亦吃這些mutable文字。現在按cached綁定固定每卡accessor，通知前把所有GPU值凍結於private wrapper，getter只驗CurrentSensorFrame對應與30秒單調期限，無額外provider讀取。通知回呼重入新一拍也不被外層舊row-loop覆寫；公用列重排／替換不改身分。來源內部更新時間未知。

核心／顯存時脈、核心／熱點／顯存溫度、風扇百分比、功耗、已用／總VRAM使用既有身份唯一性／單位／role／六態／通用有效域。失敗、過期、未來、disposed及身分歧義不顯示正常數字。真0負載／風扇與空VRAM保留，缺側容量明列未知，矛盾pair拒絕used。沒有新增RPM fallback或GPU寫入。

服務綁定numeric getter也取發布觀測，但legacy非nullable介面仍以0相容，須另驗可用性；手工建立列的public setters保持相容。逐卡進度條改LoadValue／HasLoad，缺值Hidden且文字—。AI Build呼叫單一GPU-summary helper，將主卡一份觀測格式化，不將pending cache、可變列或第二卡補入；其他AI欄仍獨立，不宣稱全機原子同拍。

原始TRX確認新增11方法（6 Fact、5 Theory），共34案例通過。包含28個sensor／AI案例、5個真實GpuView DataTemplate繫結案例及1個standalone row相容案例。全部可注入fake，沒有啟動主VM、AI網路或真硬體負載。只查控制項數字／visibility與來源行為，不宣稱像素驗收。

來源統計乾淨8312 Fact（含7 Property）＋1264 Theory＝9576方法，主樹含native候選27方法為8327＋1276＝9603。739服務／1910 C#／867頂層測試檔不變，均非案例數或U完成率。集中clean-target01實跑1129/1129、0失敗／略過，測試／CLI建置exit0。SensorObservation544含新增28案例，共享UI41含新增5個實際逐卡模板案例，GpuRow3含新增1個手工列相容案例；其餘發布／告警／歷史／健康／超頻／來源守門亦納入。65列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119身份與ledger一致、零增刪、ledger未寫。兩官方generator checks0。證據WORK/evidence/gpu-row-published-presentation-clean-target01/及同名qualification；未跑full、實機或像素驗收。

UI沿用已讀ui-ux-pro-max一般Empty States與repo既有缺值樣式，沒有新設計／像素認證。記憶體native候選與MemoryCleanView像素失敗仍保留；單複製service會把NaN帶入舊UI寬度及配置consumer，故未當作可獨立交付。原core03／target02／close03各自證據不改寫。未驗硬體、驅動、完整full或全Windows矩陣，full基線12094；長期v2仍0編缺值，R364 blocked、DWPD deferred，U1–1000未證實完成。

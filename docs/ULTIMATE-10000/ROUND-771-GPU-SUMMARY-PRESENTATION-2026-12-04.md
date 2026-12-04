# R771：主GPU總覽的身分、發布與缺值

2026-12-04，UTC。base 593c1d0aef1d880c91807eccf5566c21c2325fec，來源3.36。Root單獨實作／覆核，禁止Agent，README十檔不改、不release／tag。修既有consumer，不新增U序號／硬體讀取。原生預設自動壓縮，舊比例停工政策撤銷。

PrimaryGpu原讀公用Gpus[0]，而診斷／歷史早已固定cached主卡。公用列重排／清掉重建後，總覽名稱與即時數字可能跟另一張卡，或把缺值補0。現在PrimaryGpu descriptor跟隨原cached第一綁定，disposed時無可用descriptor；不是重新列舉、換卡、拓撲或硬體存在認證。

總覽負載／溫度新增nullable value及有效旗標，重用既有發布snapshot的單位、六態、穩定唯一Id／role、30秒單調有效窗。來源內部更新時間未知；真0負載保留。GpuTempPercent只供既有0–100視覺寬度clamp，不是額外溫度量測。getter仍獨立捕獲各次目前frame，不保證跨UI屬性原子同拍。

GPU通知移到PublishSensorObservations，failed與同sequence過期同步清總覽；錶盤缺值—、隱藏單位／弧，溫度hero缺值隱藏條形，名稱綁原主卡且移除HOTSPOT假fallback。主卡缺值不拿第二張填。GPU頁各卡ItemsControl、clocks／fan／VRAM／power與AI row摘要仍是舊介面，本輪不宣稱全修。

原始TRX確認新增8方法（4 Fact、4 Theory）共29案例：pending與mutable row1、失敗／時效／disposed／身分／無GPU8、真0／50／100三例、非法load六例且溫度獨立、主卡身分重排／替換不換卡1、通知／恢復1、實際總覽缺值恢復8及重排／pending／無服務1。全fake，沒有MainViewModel或硬體。已知gauge有動畫，驗綁定數字與availability；缺值驗實際文字／單位／arc與停止動畫，不拿固定瞬間當最終數值。

來源統計乾淨8306 Fact（含7 Property）＋1259 Theory＝9565方法，主樹含native候選27方法為8321＋1271＝9592。739服務／1910 C#／867頂層測試檔不變，均非案例數或U完成率。集中clean-target01實跑1093/1093、0失敗／略過，測試／CLI建置exit0。SensorObservation516含新增20案例，共享UI36含新增9個主GPU實際總覽繫結案例；原診斷／歷史／告警／健康／升級／超頻與來源守門亦納入。63列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119身份與ledger一致、零增刪、ledger未寫。兩官方generator checks0。證據WORK/evidence/gpu-summary-presentation-clean-target01/及同名qualification；未跑full、實機或像素驗收。

UI沿用已讀ui-ux-pro-max一般Empty States與repo既有memory／CPU nullable樣式，沒有新設計／像素認證。未驗硬體、驅動、完整full或全Windows矩陣；原native與MemoryCleanView渲染失敗保留，full基線12094。長期v2仍0編缺值，R364 blocked、DWPD deferred，U1–1000未證實完成。

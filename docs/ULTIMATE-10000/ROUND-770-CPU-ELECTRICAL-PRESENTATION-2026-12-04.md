# R770：CPU功耗上報、電壓、外頻與VRM的發布有效性

2026-12-04，UTC。base 7d6e5362893ddcdcc29018b3662f717b632cb3fc，來源3.36。Root單獨實作／覆核，禁止Agent；README十檔不改、不release／tag。修既有消費端，不新增U序號／硬體能力。原生預設自動壓縮，舊85%／219640人工門檻及按比例停工已撤銷。

CpuPowerW原以全域RaplEnergyGate.Trusted直接批准當前LHM cache；該診斷沒有對應這個來源／插槽，不能代它背書。現在confirmed功率走已發布電氣snapshot，現行Unknown保持null，電流／分析不獲假的已驗證功率。電壓與VRM scalar重用既有發布snapshot，bus依同frame的穩定唯一身分／單位／時效取值，不直接重讀provider。來源內部更新時間仍未知。

封裝功耗的上報欄仍可顯示Reported／Unknown證據，但須單CPU、發布成功的有效有限正值、既有通用上限、唯一穩定Id／device／role和30秒單調有效窗。缺身分、重複、失敗、過期、disposed、多CPU均拒顯正常數字。共用binding helper只處理identity，原diagnostic caller另外仍要求IsUsable；報告專用helper不能將Unknown升成Present。

不論全域RAPL是Unknown／Trusted／NotResponding／NoCounter，該LHM值都只標W（未驗證）；全域失敗也不被誤當此感測器已失敗。狀態文字明列全域結果未綁定此來源／插槽，通過負載檢查仍非該來源校準或更新證據。formatter的verdict參數只保留內部相容，不作來源判定。CpuPackagePowerSensorW的數值只供具名上報欄，不等同confirmed CpuPowerW。

電氣九項通知移到PublishSensorObservations，failed與同sequence過期清舊值，bus補缺漏通知。既有兩個cross-check案例補穩定fake Id，測量／功耗保守上限斷言保留；原source gate改守發布snapshot且禁止舊全域promotion式，原GUI／CLI不啟動RAPL負載斷言保持。沒有修改RaplEnergyGate的顯式診斷、任何load／write閘門、引擎序列化／recovery／watchdog。

原始TRX確認新增6方法（2 Fact、4 Theory）共32案例：pending與發布1、失敗／過期／未來／disposed／身分／多CPU8、非法power／voltage／bus／VRM各欄獨立15、全域RAPL四狀態4、通知／恢復1、實際CPU頁電氣繫結與缺值恢復3。全部fake，沒有真實負載／驅動寫入。24V／12000MHz／130°C／2000W是既有通用SensorSanity篩選上限，不是特定CPU安全界線或校準。

來源統計乾淨8302 Fact（含7 Property）＋1255 Theory＝9557方法，主樹含native候選27方法為8317＋1267＝9584。739服務／1910 C#／867頂層測試檔不變，均非案例數或U完成率。集中clean-target01實跑1064/1064、0失敗／略過，測試／CLI建置exit0。SensorObservation496含新增29案例，共享UI27含新增3電氣頁面案例；SensorCrossCheck24與RaplLoadSafety23、既有超頻序列化／生命週期等皆納入，未啟動真實負載或硬體寫入。61列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119身份與ledger一致、零增刪、ledger未寫。兩官方generator checks0。證據WORK/evidence/cpu-electrical-presentation-clean-target01/及同名qualification；未跑full、實機或像素驗收。

未驗像素、硬體、驅動／XTU／MSR實機、完整full或全Windows矩陣；原native與MemoryCleanView渲染失敗保留，full基線12094。長期v2仍0編缺值，GPU／逐核／磁碟rows raw與舊工作負載nullable缺口另批；R364 blocked、DWPD deferred，U1–1000未證實完成。

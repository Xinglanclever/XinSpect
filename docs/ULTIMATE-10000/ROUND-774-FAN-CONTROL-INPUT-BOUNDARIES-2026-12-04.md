# R774：風扇控制輸入、輸出界線與未知模式

2026-12-04，UTC。base04fb2e13e3d5d285907936547564051f0093fe6d，來源3.36。Root單獨實作／覆核，禁止Agent，README十檔不改、不release／tag。修既有控制流程，不新增U序號或硬體通路；原生預設自動壓縮，撤銷舊比例停工門檻。

原NaN可穿過Math.Clamp進入曲線／滑桿／native請求；控制器min/max也未在寫入邊界統一驗證。現在非有限編輯保留既有有效點／遲滯／SetPoint；帶參數點建構拒絕非有限值，SetPoints先完整驗證再修改，無效enum不破壞來源標籤。Evaluate非有限溫度回未知；落地曲線的來源、點對與長度無效時停用，不能悄悄啟用fallback輸出。

FanControlRow只接受有限請求與0<=min<=max<=100的有限native範圍，保留有限超界請求的clamp相容性。曲線先驗範圍與20%下限；native max低於下限就拒絕，只有明確AllowStop可低於20%。目標先依有效範圍正規化再遲滯／快取，範圍失效即使目標不變也還原已接管控制器。真寫入邊界再驗範圍與權限；不宣稱可讓外部設定切換與原生I/O完全原子。

模式初始未知，native指令丟例外後也未知，不再以舊IsManual旗標冒充已確認BIOS模式。ModeText／IsControlModeKnown明示此界線，ControlError揭露拒絕或例外型別；成功送出後清錯誤，全部模式欄位在通知前更新，避免通知內成功還原被外層舊值覆寫。此為命令返回，不是風扇或BIOS狀態的獨立回讀。原生部分失敗仍交既有曲線恢復追蹤處理。

原始TRX確認新增15方法（4 Fact、11 Theory），共42案例通過。涵蓋非有限值、原子替換、enum、八種無效range、getter例外與撤權、有效端點clamp、範圍變化／安全下限、未知模式、壞落地設定、快取與通知重入、CPU／Hotter來源選擇。全部用注入的假控制器／provider，不操作真風扇。

來源統計乾淨8323 Fact（含7 Property）＋1280 Theory＝9603方法，主樹含native候選27方法為8338＋1292＝9630。739服務／1910 C#／867頂層測試檔不變，均非案例數或U完成率。集中clean-target01實跑1255/1255、0失敗／略過，測試／CLI建置exit0。新增FanCurveControlRecovery42案例，該class共73；既有FanCurve24、HardwareOperationGate29、SensorObservation544、共享UI41、GPU row3及發布／告警／歷史／健康／超頻／來源守門亦納入。72列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119身份與ledger一致、零增刪、ledger未寫。兩官方generator checks0。證據WORK/evidence/fan-control-input-boundaries-clean-target01/及同名qualification；未跑full、實機或像素驗收。

FanControlView直接事件入口的原生例外處理／錯誤顯示仍待後續，未宣稱本批已驗該畫面。控制鍵仍為位置＋名稱，沒有native卡住硬取消或平台相容認證。原記憶體native候選與WPF像素失敗保留；full基線12094，長期v2仍0編缺值，R364 blocked、DWPD deferred，U1–1000未證實完成。

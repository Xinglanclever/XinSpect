# R398 電池單次電量與區間觀察（TU-006，2026-12-01）

## 缺陷、來源及範圍

原 ReadBattery 只讀一次 Win32_Battery.EstimatedChargeRemaining，卻製造(0,pct,pct)並發布成功零分鐘放電曲線；null／錯誤還可能折為沒有電池。修正保留真實既有唯讀能力與公開 BatteryProbe tuple／key／Collect，沒有以移除採集器替代修復。

Microsoft Win32_Battery 文件將 EstimatedChargeRemaining 定義為唯讀 uint16 的剩餘滿電百分比估計，不是放電分鐘或健康度。HTTP200原HTML、SHA-256及欄位摘錄保留於 next-defects/battery-observation/v3/sources-root/；初次excerpt解析失敗亦保留。預設只看本次權限可見、provider順序首筆，沒有全電池聚合或身份綁定；來源更新時間未知。

單次合法0–100整數電量保留在人讀文字，Reported／Unknown／null numeric；首筆缺欄位為Unknown，成功空列舉才是範圍限定NotApplicable。非法型別／值、查詢／欄位／預算／清理錯誤為ReadError，明確主拒權為InsufficientPrivilege；cleanup-only拒權不冒充主拒權，亦不覆蓋原失敗。

既有supplied probe缺樣本或合法零分鐘為Unknown，均有非空狀態文字及具體原因；負期間、非有限／越界／遞增端點拒絕。正期間與合法非遞增端點保留Present／Reported分鐘，零下降仍保留。提供者須先確認同一電池、放電狀態及單調鐘期間，legacy tuple不能承載或證明身份／端點時刻；兩端點不等於完整曲線、設計容量、健康度或續航。

原生reader取得前起算單一兩秒單調鐘協作式預算，WMI ReturnImmediately=true、Rewindable=false、BlockSize=1、Timeout兩秒。全部取得的row／enumerator／collection／searcher逐一嘗試清理，成功清理後仍檢查預算。同步呼叫仍可能阻塞，沒有硬取消、worker放棄或端到端兩秒保證。供應委派不屬本地WMI預算。不自動放電、加負載、切換供電、安裝驅動或寫硬體。

## 消費端與快照

BatteryFact → DeepBenchSecondWaveFactsService.Collect → LoadDeepBenchSecondWave → DeepBenchSecondWaveFacts → AllFacts／公開snapshot；CLI共用usermode接線可達此事實。這是來源追蹤，非完整CLI現場驗收。既有HardwareSnapshotService.Create／ToJson嚴格保留Unknown文字、原因、來源、信任與null numeric，CountRejectedFacts為0；validator／模型未修改。

v1刪除採集能力被拒絕，v2三個空Unknown文字被既有快照契約攔截；v3修正producer文字並新增六個Create／ToJson案例。所有舊sealed artifacts與獨審均保留，不覆寫v1／v2。

## 分階段實跑與掃描帳

- battery-negative01：literal R397 source，原API相容30案為6通過／24預期失敗，2,568輸入及8 DLL零漂移，來源SHA與git show基線逐bytes相同。
- battery-positive01：65/65，2,569輸入及8 DLL零漂移；30公開案例＋35內部managed reader案例。新14 Fact＋8 Theory＝22方法，與65執行案例分帳；這輪純注入，不是native採集。
- battery-scanner01：fresh export158但舊ledger159，guard0/1預期失敗，保留原TRX。只移除 Services/DeepBenchSecondWaveFactsService.cs／DeepBenchSecondWaveFactsService.ReadBattery／zero-measurement-with-metadata／69511dd36cf13572aa8ea334baf4827db0470ab8dc401f50bccfdf2a30381037，其餘metadata及順序不變、零新增。
- battery-scanner02：1/1，fresh export／ledger158/158相等，741 scanner輸入及8 DLL零漂移，綁定positive01建置來源與DLL。
- battery-prefull01：312/312、0失敗／略過，fresh測試／CLI建置exit0，2,569輸入及8 DLL零漂移。
- battery-full01：fresh測試／CLI建置exit0，事前封存8 DLL後以 --no-build --no-restore 無filter實跑11,307/11,307、0失敗／略過，2,569輸入及8 DLL前後SHA-256零漂移。TRX：2026-12-01T17:39:45.2740382+08:00至2026-12-01T17:48:03.1464544+08:00。65個新案例皆在full通過。

各stage原始TRX／建置／測試日誌／source-freeze／非空DLL前後map及result.json位於 work/u10000-20261201-night/evidence/。broad與full可能呼叫預設OS reader，因此native scope記為unclassified-suite、native_runtime_run=null、dedicated_native_runtime_run=false，不能整體稱完全無native。獨審見v3/INDEPENDENT-REVIEW.md及review/battery-evidence-review.md。

## 單機原生觀察與限制

battery-runtime02 單機唯讀 smoke 的 default BatteryFact 回報查詢範圍 NotApplicable／null numeric，Create／ToJson 十欄保留、零拒絕；另一次相同 Win32_Battery provider 查詢亦為可見空列舉。這是同源觀察，不是獨立驗證、完整 CLI 或硬體矩陣。runtime01 因 harness 缺 System.IO 編譯失敗、原生啟動0次，原失敗保留；v2只補引用後用新目錄執行。 v1原harness與編譯失敗證據在 battery-runtime-harness/及evidence/battery-runtime01/；修正後harness與單次執行在 battery-runtime-harness-v2/及evidence/battery-runtime02/。runtime02的default fact為89.8802ms，同provider另查為6.926ms，十欄保留、CountRejectedFacts=0，build／run均exit0；2,569來源及40份selected-stage DLL前後零漂移，實載入XinSpect／System.Management雜湊與stage一致。只執行一次default fact及一次同源查詢，不聲稱全套矩陣。外部20秒process等待界線不證明provider硬取消或真實清理／權限矩陣；沒有把單機空列舉推廣成所有平台無電池。

## 文件與收口

FactCoverageReport、FEATURE-REFERENCE、公開方法學及百科來源／HTML改正名稱／來源／限制；三語README來源統計依AST守門。只有在full01合格後才以真實11307案例更新TestSuiteBaseline及目前式公開基線。fresh battery-postdocs01 已實跑 312/312、0 失敗／略過；測試／CLI 建置 exit 0，2,570 項輸入及 8 DLL 前後 SHA-256 零漂移。TRX 為 2026-12-01T18:03:20.6253159+08:00 至 2026-12-01T18:04:01.4579890+08:00；證據見 evidence/battery-postdocs01/。後補 gate 與 full01 分帳，不改寫 full01 freeze；最終收口文字另由 fresh gate 驗證。

百科第11部歷史bytes保留。來源版號3.36，不建立release／tag或覆蓋發行資產。只精確stage並提交推送本輪驗證過的任務檔，其他歷史／本機資料保留。FW-017 VarStore候選另批，不把既有false anomaly的模型正規化誤稱snapshot拒絕bug；R364仍blocked、DWPD期間／精度契約暫緩。

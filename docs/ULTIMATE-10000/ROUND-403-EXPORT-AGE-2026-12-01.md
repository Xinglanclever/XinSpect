# R403 年齡摘要提供者真值（UX-002，2026-12-01）

## 缺陷、來源與定義

原AgeFact在未供應AgeProbe時以固定(0,false)發布Present／Measured／zero minutes，文字未經驗證就推斷「來自快照或快取」及「剛取得」。本輪移除缺提供者的假成功，只改AgeFact，保留原公開nullable (double AgeMinutes,bool IsLive)? delegate、optional參數、Collect十鍵順序與其他九個producer。Age第九位置不變；原真實零、false、supplied null及snapshot既有契約須分帳，不將所有負控失敗算獨立缺陷。

省略或明確null委派為NotSupported／Unknown trust／null numeric、空Value與具體缺provider原因，明列未讀取來源時戳。supplied delegate只調用一次；回傳null維持ReadError／Unknown trust／null numeric。分鐘是原成功輸出的既有正確單位，本輪在不可用輸出亦明確供應；沒有另一新單位、隱式換算、未支援例外冒充缺provider或新增採集器。

finite非負age，包括真正+0／negative zero／epsilon／double.MaxValue，兩個IsLive旗標均為Present／Reported、null reason，numeric原scalar保留。false是有效提供者回報，不等於異常、快照或cache；positive age＋true也沿既約接受，不新增跨欄一致性規則。沒有任意positive上限。0.#只是顯示格式；小正數可能文字顯示0，不改numeric或冒稱精度。

負數、NaN與正負Infinity在producer即拒絕為ReadError／Unknown trust／null numeric，不clamp、round為zero或依靠snapshotvalidator拒絕。直接UnauthorizedAccessException／SecurityException／WMI AccessDenied／Win32 code5／exact E_ACCESSDENIED HRESULT為InsufficientPrivilege；其他例外、timeout、cancel、NotSupportedException、non-denial code及包住denial的ordinary wrapper／AggregateException維持ReadError。只看直接例外，不解析Message、遍歷inner或洩漏path／stack／private marker。同步delegate仍可能阻塞，沒有硬取消或生命週期保證。

成功Source明列呼叫端摘要與未驗證來源；來源身份、範圍、取得／來源更新時刻、age方法、clock basis及live旗標真實性均未獨立驗證。MeasuredAtUtc是事實投影時間，不是來源時間。沒有UtcNow差、at-at、全域最新fact、任意snapshot或cache timestamp計算，本輪不捏造新鮮zero。Reported不是Measured或freshness認證。

## 生產鏈、真實freshness與保留界線

既有鏈為AgeFact→ExportUxFactsService.Collect第九項→specific EvidenceLabService.LoadExportUx→EvidenceStepPublication／EvidenceCollection→BuildFacts→ExportUxFacts／AllFacts／FirmwareSecurityRows→snapshot及CLI。LoadExportUx未供AgeProbe，managed特定loader測試可觀察修正後缺provider狀態；不是完整usermode graph、可執行CLI或桌面每頁徽章驗收。HardwareSnapshotService.Create／ToJson在未放寬validator前提下保留metadata，zero rejected replacement；Present availability與null reason遵循原省略schema。離線singleton CliService fixture保留allPresent與exit0／2，正確區分valid false與缺provider；不能外推整個executable實跑。

SensorFrame.IsFresh保留process-local monotonic frame／positive序列與max-age規則；SensorService.Observations保留provider遍歷前capture與來源更新未知的界線；SensorPanelRuntime保留10秒TTL、expired／gap與既有視覺鏈；MemoryControllerService.WithFreshness保留scope monotonic application capture。RecoveryPowerAndInteropFactsService.SnapshotAgeLabel是capturedAtUtc保存快照期限／時鐘倒轉政策提示，非已接AgeFact provider或硬體現況。這些真實機制及測試exact bytes均保留，不稱全部freshness未實作，也不拿它們定義全facts的age摘要。

ExportUx原prefix與含R400 CrashReport的suffix exact bytes保留，公開declarations／keys及shared helper不變；CrashLog、例外處理器／測試和strict snapshot模型／service不變。R402 Semver source/test及Hygiene test exact bytes保留，Semver仍讀既有AppInfo.Version process-cached loaded compilemetadata；來源Version3.36／FileVersion3.36.0.0不改。真release／tracked-source gates不由本輪事實重新驗收。

## 真實執行與掃描對帳

- age-negative01：literal原來源SHA-256 28522fe542164b329dc11422e728c6ae8d4694f3581b6f956243253f1af2c630，實際57案16通過／41預期失敗；2,579輸入／8非空DLL零漂移，測試／CLI建置exit0、testexit1。負控首斷言為availability 13、Unit 17、Trust 9與離線exit 2；Unit先失敗不能證成其後拒權／ReadError分類斷言，失敗案例不等於獨立缺陷數。missing 2與specific loader 1案為NotSupported→Present，invalid 10案為ReadError→Present，均先在AssertUnavailable第259行失敗。supplied null 1與例外 16案先在AssertCommon第250行分鐘Unit預期有值、actual空字串；其中直接拒權6與其他錯誤10個scenario尚未走到後續availability檢查，不將這組誤稱availability或拒權分類負控證明。finite有效 8與negative-zero 1案先為Reported→Measured，分別第50／76行。離線CLI僅invalid／missing共2案先在第222行exit2→0。Collect 9與其他離線CLI 7案通過是保留／equality及metadata控制，不證明新source／trust語意；全部41個失敗不當獨立缺陷數。
- age-positive01：exact sealed source 69a079791dedd90f83d8a1ee11c0147eae70a82e18349e9477e41b655e6ba5f9與test b334e564196204b561239215a12c3fd8581e046e98d21319e7b9fbe808521620，57/57、0失敗／略過；2,579輸入／8非空DLL零漂移，三命令exit0。3 Fact＋6 Theory＝9方法、54 InlineData與57 runner案例分帳；negative-zero Fact內循環不另算runnercase。全部57案名稱multiset須與負控、broad及full一致。
- age-scanner01：export153對old ledger154，guard0/1預期失敗保留。首失敗須為frozen ProbeWiringGuardTests第272行terminal ledger equality，唯獨Age舊finding在expected存在而actual缺；其他失敗不可替代。唯一移除Services/ExportUxFactsService.cs／ExportUxFactsService.AgeFact／constant-default-probe／d2802aee4dc01056fcafd7859ffb592462c186e6e699611ade93e142ce97acb8。
- age-scanner02：fresh guard1/1；153 unique身份等於ledger，零新增、retained metadata／順序與by-design rows精確保留；ExportUx其他8列保留。兩輪各742 scanner inputs／8非空DLL零漂移，綁positive01build；兩輪只變ledger。語法命中是待核線索，不是確認缺陷數或完成率。
- age-prefull01：577/577、0失敗／略過，fresh測試／CLI建置exit0，2,579輸入／8非空DLL零漂移。exact broad filter先AgeFactTruth、SensorObservation、SensorPanel與MemoryController，再接actualR40222clauses，共26且唯一；兩次postdocs同filter。總數只取actualTRX，不由57案推估。Semver21及Hygiene54全部case names保留。
- age-full01：fresh測試／CLI建置exit0，事前封存exact八個非空DLL；canonical --no-build --no-restore、無filter完整實跑11,530/11,530、0失敗／略過，2,579輸入／8 DLL前後SHA-256零漂移。TRX為2026-12-02T00:29:31.7039022+08:00至2026-12-02T00:38:39.7299538+08:00；Age57、Semver21及Hygiene54全部保留，fresh export153與ledger身份相等，真scanner guard只執行一次。

每階段rawTRX、logs、source-freeze、preflight、八DLL前後maps及result.json保留在work/u10000-20261201-night/evidence/。負／正控synthetic-only／native_runtime_run=false；broad／full為unclassified-suite／native_runtime_run=null／dedicated_native_runtime_run=false，不宣稱整個suite沒有native calls或作專項原生驗收。候選獨審見next-defects/export-age/v1/INDEPENDENT-REVIEW.md，實跑證據另由review/age-evidence-review.md獨審，本紀錄不替代該獨審。

## 文件、基線與收口

FactCoverageReport、FEATURE-REFERENCE、方法學及百科明分caller分鐘摘要、投影時間與未獨立驗證freshness，保留scope真實freshness與R402 Semver。七檔docprep必須applied=true、exact作者／獨審PASS seals與source-scope完整map匹配；source statistics只作宣告方法盤點，不推算runner結果。來源統計739服務／1,845 C#／802測試檔／7,826 Fact（含7 Property）＋733 Theory＝8,559方法；與實跑案例、語法線索及U10000完成率分帳。只有actualfull合格後才依raw counters的11530將八檔baseline／公開現在式數從completedR402的11,473更新，歷史輪次結果不改；另四份入口／交接／輪次形成初次十二檔更新。fresh age-postdocs01 已實跑 577/577、0 失敗／略過；測試／CLI 建置 exit0，2,580 項輸入及8 DLL前後SHA-256零漂移。TRX為2026-12-02T01:22:00.2417076+08:00至2026-12-02T01:22:49.6111780+08:00；證據見 evidence/age-postdocs01/。此後補 gate 與age-full01分帳，不改寫full freeze；最終收口文字仍須另由fresh age-postdocs02驗證，不能預填通過。

百科準備→official generator只准AppendixH ExportUx row286/1→311/1，經sealed literal／candidate shapes、officialgenerator SHA及唯一rawrow反向wholeSHA驗證，不跳過百科或預填future fullhash。初次baseline及R402→R403 development-tree labels由receipt綁定，--close反向重建exact fullbook。Part11歷史310,954 rawbytes／SHA-256 209e83fd2cefd0cb65cde927a6539515a3e14820a649a3a84ee3fb0c3b472f20原樣保留。initial後root另跑official generators與fresh age-postdocs01；close只按該actual結果改四prose，再要求distinct fresh age-postdocs02驗證最後文字，不預填通過、不改寫fullfreeze。

completedR402 commit為9b797d8810bbd11f8219b42f3ce792250998b466、actualfull為11,473，與本輪結果分帳。R364仍blocked、DWPD暫緩。來源3.36，不發版／tag；只精確提交推送已驗任務檔，後續候選另批。沒有建立Release；R364／DWPD不冒稱完成。

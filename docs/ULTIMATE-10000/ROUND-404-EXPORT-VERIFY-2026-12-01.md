# R404 schema結果摘要提供者真值（EV-012，2026-12-01）

## 缺陷、來源與定義

原VerifyFact在未供應VerifyProbe時以default(false,null)發布Unknown與schema檢查失敗文字，錯把本次未執行說成已執行失敗，並非原為成功。原false的numeric0在HardwareFact建構時已正規化為null並附模型修復警示；正常snapshot結構有效，singleton CLI的allPresent=false／exit2原本成立。這次直接傳null移除不必要的修復警示，沒有舊raw／CLI零洩漏、snapshot拒絕或false exit0修復的宣稱。

本輪只改VerifyFact。省略或明確null委派為NotSupported／Unknown trust／null numeric，空Value與具體缺provider原因明列本次未執行bundle或schema驗證。公開VerifyProbe仍回傳非nullable (bool SchemaValid,string? Error) tuple，supplied default tuple是真false；沒有虛構的supplied-null結果分支。提供者只調用一次；Collect十鍵順序與九個siblings，包括已驗Age與CrashReport，以及所有public declarations／shared helper均保留。

true保留Present、numeric1、空單位與null reason，信任改為Reported，Value與Source明示提供者回報。numeric1是既有布林指示，不是驗證檔數、bytes、百分比或完整覆蓋率。false維持Unknown availability／Unknown信任、非空失敗文字與具體原因，numeric由producer直接給null；null／空／空白diagnostic顯示未提供診斷。true附非空diagnostic仍沿既約接受，不新增未定義的跨欄矛盾政策。

直接UnauthorizedAccessException／SecurityException／WMI AccessDenied／Win32 native code5／exact E_ACCESSDENIED HRESULT 0x80070005為InsufficientPrivilege；其他例外、timeout、cancellation、NotSupportedException、non-denial code及ordinary／AggregateException外層包住denial仍ReadError。分類不解析Message或遍歷inner；caught-error固定原因只刊類型，不複製Message、path、stack或私密fixture標記。原catch也未洩漏Message，不捏造舊隱私洩漏。呼叫端tuple.Error仍是自由診斷，未新增全域遮蔽、長度上限或驗證；短fixture保留不能外推任意長診斷的downstream metadata equality。

來源是呼叫端schema結果摘要，對象、schema版本、方法、artifact身份及來源更新時間均未驗證。MeasuredAtUtc是投影時間；Reported不是本工具已獨立執行驗證或內容真實認證。同步delegate可阻塞，未新增bundle I/O、路徑發現、原生採集、重試、worker、deadline owner、硬取消或內部cleanup保證。

## 生產鏈與真實驗證界線

VerifyFact→Collect首項→specific EvidenceLabService.LoadExportUx→EvidenceStepPublication／EvidenceCollection→BuildFacts→ExportUxFacts／AllFacts／UI row→snapshot及CLI既有消費鏈保留。特定managed loader可觀察缺provider的NotSupported；HardwareSnapshotService.Create／ToJson保留實際metadata且零rejected replacement，Present availability與null reason沿原省略schema。注入singleton CliService.Run各scenario保留既有allPresent／exit0或2與CLI顯式state／reason schema；不是完整executable collector、桌面、原生硬體矩陣或整個EV-012 schema engine驗收。

真實驗證能力仍保留，各自有明確目標：--agent-bridge verify_snapshot經HardwareSnapshotService.Load驗指定snapshot格式／資料及SHA-256；--verify-audit經AuditVerifier驗指定鏈；EvidencePackBuilder.Build寫入選定內容／manifest後重讀逐檔hash並驗audit chain，是獨立寫入路徑；HtmlReportService.Verify與ReportExportChainService.VerifyFile／VerifyText重算指定HTML／報告內容hash。它們不等於內容真實或簽章信任認證，也沒有偷偷成為VerifyProbe。AuditVerifier既有missing-file-as-empty-valid政策仍由CLI fileExists另行揭示，本輪不更改或全面背書。SnapshotSchemaCompatService與strict fact／snapshot validator不變，不為接受新摘要放寬六態。原EV-012真bundle/schema子命令尚未因scalar修補而完成。

ExportUx Verify區域前綴SHA-256 122af24df58660d8c17c294cf95e6528f5e7046e25c18889ffa96565377fdd6c與含Age／CrashReport的suffix 9dc690d78c82a55dd6708d60b8b35a07d49d0f6374e4faecced5fa00e1b566b6逐bytes保留；真實verifier／audit／schema、CrashLog／handler、Semver／Hygiene、SensorFrame／SensorService／SensorPanel／MemoryController scope freshness與Recovery SnapshotAgeLabel保存政策source/test均按保護map保留。來源Version3.36／FileVersion3.36.0.0與AppInfo loaded metadata不改；沒有另驗remote最新版、release或全域source freshness。

## 真實執行與掃描對帳

- verify-negative01：literal R403 source SHA-256 69a079791dedd90f83d8a1ee11c0147eae70a82e18349e9477e41b655e6ba5f9，實際40案10通過／30預期失敗，2,581輸入／8非空DLL零漂移，測試／CLI建置exit0、testexit1。TRX原時區為2026-12-02T01:50:49.8532755+08:00至2026-12-02T01:50:52.7726675+08:00。負控首斷言為缺provider／specific loader NotSupported→Unknown 3、直接拒權InsufficientPrivilege→ReadError 6、true Reported→Measured 2、false Value缺提供者回報4、Source缺提供者11、既有模型修復警示4；30失敗不是30個獨立缺陷，未走到的後續斷言不算驗證。AssertUnavailable第222行分開缺provider／loader與直接拒權；true在第48行、false在第50行。10個一般／wrapper例外及supplied default tuple在第226行Source wording失敗，先前availability／trust／null numeric已通過；離線CLI的missing／fail／empty-error／default-false在第203行警示文字失敗，先前metadata／numeric／exit已通過。7個Collect與離線CLI pass／error／denied共10案通過是既有保留控制。原false已Unknown、numeric由HardwareFact正規化為null、snapshot有效且allPresent=false／exit2；不宣稱舊零洩漏、快照拒絕、false exit0或缺provider原為成功。
- verify-positive01：exact source c00748f216759dfdd4f51a9d36975a3e878a83645c003041d9f4baa3e12abdcc與test 2df3c5207ca16e9d129a3e09d87b2960ad8c066f220f8ce0b15c2cb1718fc08c，40/40、0失敗／略過；2,581輸入／8非空DLL零漂移，三命令exit0，TRX為2026-12-02T01:54:28.1517355+08:00至2026-12-02T01:54:31.6064132+08:00。2 Fact＋5 Theory＝7方法、38 InlineData與40 runner cases分帳。40案名稱multiset與negative／broad／full完全相等，非40缺陷。
- verify-scanner01：export152對old ledger153，guard0/1預期失敗保留；首失敗須為frozen ProbeWiringGuardTests第272行terminal ledger equality，唯一Verify舊finding在expected存在而actual缺。其他失敗不可替代。唯一移除Services/ExportUxFactsService.cs／ExportUxFactsService.VerifyFact／constant-default-probe／71fe4f3c302c3400867f4632ca919471a55b6d03af259fcd48c27e64e86ea765。
- verify-scanner02：fresh guard1/1，152個unique身份等於ledger，零新增、retained metadata／順序及by-design rows精確保留，ExportUx其他7列保留。兩輪各742scanner inputs／8非空DLL零漂移、綁positive build，兩輪只變ledger；語法命中是待核線索，不是確認缺陷數或完成率。
- verify-prefull01：實際656/656、0失敗／略過，fresh測試／CLI建置exit0，2,581輸入／8非空DLL零漂移。exact35clause filter由Verify＋actual R40326clauses＋8個已存在real-verifier suites組成，兩次postdocs同filter；runner總數只取actual TRX。Age57／Semver21／Hygiene54全部case-name multisets保留。
- verify-full01：fresh測試／CLI建置exit0，事前封存exact八個非空DLL；canonical --no-build --no-restore、無filter完整實跑11,570/11,570、0失敗／略過，2,581輸入／8 DLL前後SHA-256零漂移。TRX為2026-12-02T02:16:07.0423401+08:00至2026-12-02T02:25:44.1276346+08:00；Verify40／Age57／Semver21／Hygiene54保留，fresh export152與ledger身份相等，真scanner guard只執行一次。

各stage rawTRX、logs、source-freeze、preflight、八DLL前後maps與result.json保留在work/u10000-20261201-night/evidence/；時間保留各TRX實際offset，不改成另一時區或倒填。負／正控synthetic-only／native_runtime_run=false；broad／full為unclassified-suite／native_runtime_run=null／dedicated_native_runtime_run=false，不宣稱整個suite沒有native calls或作專項原生驗收。候選靜態獨審next-defects/export-verify/v1/INDEPENDENT-REVIEW.md與實跑review/verify-evidence-review.md分帳；本輪紀錄不取代獨審。

## 文件、基線與收口

七檔prep receipt必須applied=true，explicit preparer／author／independent exact SHA與完整source-scope map匹配；FactCoverageReport、FEATURE-REFERENCE、方法學、百科與三語README明分caller schema摘要、未執行與未驗證範圍。來源統計739服務／1,846 C#／803測試檔／7,828 Fact（含7 Property）＋738 Theory＝8,566方法；與實跑案例、語法線索及U10000完成率分帳。只有actualfull合格後才依raw counters的11570將八份baseline／公開現在式數由completedR403的11,530更新，歷史輪次結果不改；另四份入口／交接／輪次組成初次exact12path update。fresh verify-postdocs01 已實跑 656/656、0 失敗／略過；測試／CLI 建置 exit0，2,582 項輸入及8 DLL前後SHA-256零漂移。TRX為2026-12-02T03:12:40.7141285+08:00至2026-12-02T03:13:30.4696777+08:00；證據見 evidence/verify-postdocs01/。此後補 gate 與verify-full01分帳，不改寫full freeze；最終收口文字仍須另由fresh verify-postdocs02驗證，不能預填通過。

百科prep→officialgenerator只准Appendix H ExportUx row311/1→329/1，經sealed literal／candidate shapes、官方generator SHA與唯一raw row反向whole SHA驗證，不能跳過百科或預填future full hash。初次baseline及R403→R404 development-tree labels由receipt綁定，--close反向重建exact full book。Part11歷史310,954raw bytes／SHA-256 209e83fd2cefd0cb65cde927a6539515a3e14820a649a3a84ee3fb0c3b472f20完全保留。initial後root另跑official generators及fresh verify-postdocs01；--close只依該actual結果改四prose，仍要求distinct fresh verify-postdocs02驗證最終文字，不預填通過、不改寫full freeze。

completedR403 commit為944a838e0e2a9b2cae6d0e3be4ead8525f817641、actualfull 11,530，與本輪分帳。R364仍blocked、DWPD暫緩。來源3.36，不發版／tag；只精確提交推送已驗任務檔，後續候選另批。沒有Release；R364／DWPD不冒稱完成。

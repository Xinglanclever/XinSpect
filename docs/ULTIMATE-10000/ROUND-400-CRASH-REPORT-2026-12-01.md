# R400 崩潰摘要提供者真值（UX-009，2026-12-01）

## 缺陷、契約與生產範圍

原CrashReportFact在未供應provider時用(0,true)發布零次數與如實成功，正式LoadExportUx沒有供應provider。這是未執行異常結束檢查卻假成功。本輪只改該producer，保留公開nullable (int Crashes, bool Honest)? delegate、Collect十鍵、其他九個producer及嚴格snapshot validator。

省略或明確null委派為NotSupported／Unknown trust／null numeric，原因明示沒有執行異常結束檢查；供應委派只調用一次，回傳null沿用ReadError。負次數無論Honest為何均ReadError／null numeric；有效非負且Honest=true保留Present／Reported與確切次數，包括真正零。Honest=false（含零）是本輪明定的新Unknown政策：非空文字保留警示與回報次數、具體原因、Unknown trust及null numeric。舊false分支原本結構有效且snapshot-valid，不能另算舊快照拒絕缺陷。

直接主呼叫的UnauthorizedAccessException、SecurityException、WMI AccessDenied、Win32 code5及精確HRESULT 0x80070005分為InsufficientPrivilege；一般錯誤保持ReadError。只輸出例外類型名，不洩漏私人Message／堆疊或由任意inner exception提升拒權。同步scalar委派仍可能阻塞，沒有新增提供者內部ownership／cleanup層、硬取消或執行期限保證。

來源是caller provider回報；tuple不能證明來源身份、期間、收集方法、紀錄更新時間、版本、成功持久化、完整跨啟動歷史或下次啟動呈現。MeasuredAtUtc是呼叫端投影時間。如實旗標不是獨立核對；不美化為已修復。原UX-009目錄的「下次啟動呈現異常」仍未由此摘要入口實作／驗證。

## 既有紀錄能力與消費端邊界

Services/CrashLog.cs、App.xaml.cs與Tests/CrashLogTests.cs exact bytes保留。CrashLog.Write仍執行既有目錄建立、裁剪／追加並以bool回報I/O成敗；UI依結果分辨有沒有存下紀錄。Count在I/O嘗試前增加，只是本行程Write／例外回報調用數，可含已處理／非致命例外；不是成功落地筆數、完整歷史、跨啟動數或致命崩潰總數。本輪不把Count接成採集、不讀／解析crash.log，不新增下次啟動UI或觸發真正崩潰。

CrashReportFact→Collect→特定LoadExportUx→ExportUxFacts／AllFacts的managed接線、HardwareSnapshotService.Create／ToJson及離線注入CliService投影均有斷言。Unknown文字／原因、null numeric、來源／信任／單位／投影時間與其他狀態保留，零rejected facts；未放寬schema。共用CLI來源可達性不等於完整可執行collector、真紀錄歷史採集、跨啟動完整性、下次啟動UI或原生生命週期／硬體矩陣驗收。

## 真實執行與掃描對帳

- crashreport-negative01：literal原來源SHA-256 e25732bb3f6dbffd8cc3aa9df0a9134d0512a030b1907f8e99005ab844d75a3c，47案8通過／39預期失敗；2,573輸入／8 DLL零漂移，測試／CLI建置exit0、testexit1。39失敗入口／斷言分組為缺provider6、false-Honest新政策8、負次數6、明確拒權8、provenance／wording11（有效直接案4、一般例外來源文字6、supplied-null來源文字1）；不是39個獨立缺陷。一般例外controls先在來源文字斷言失敗，不誤稱availability分類錯誤。
- crashreport-positive01：exact sealed source 28522fe542164b329dc11422e728c6ae8d4694f3581b6f956243253f1af2c630、test b84873e115aa5550cf54f0a073ac5ef6c3d1393059010b4c612e9530b5f8434e，47/47、0失敗／略過；2,573輸入／8 DLL零漂移，三命令exit0。3 Fact＋7 Theory＝10方法、44 InlineData與47 runner案例分帳；負／正／完整回歸的47案名稱multiset一致。
- crashreport-scanner01：export156對舊ledger157，guard0/1預期失敗保留。唯一移除Services/ExportUxFactsService.cs／ExportUxFactsService.CrashReportFact／constant-default-probe／24a51b5b77136b5b8d7b7f94f9250b936f598e7230b18b3e54c52a4580a275bd。
- crashreport-scanner02：fresh guard1/1；156 unique身份等於ledger，零新增，其餘metadata與順序精確保留、其他九個ExportUx findings保留。兩輪各741 scanner輸入／8 DLL零漂移，綁positive01建置；兩輪輸入只變ledger。語法命中是待核線索，不是確認缺陷數或完成率。
- crashreport-prefull01：345/345、0失敗／略過，fresh測試／CLI建置exit0，2,573輸入／8 DLL零漂移。
- crashreport-full01：fresh測試／CLI建置exit0，事前封存exact八個非空DLL；--no-build --no-restore canonical無filter完整實跑11,398/11,398、0失敗／略過，2,573輸入／8 DLL前後SHA-256零漂移。TRX為2026-12-01T19:11:16.1615356+08:00至2026-12-01T19:20:03.2402829+08:00；全部47新案例通過，fresh export156與ledger身份相等。

各fresh建置／測試階段的rawTRX、日誌、source-freeze、preflight、非空DLL前後map及result.json保留於work/u10000-20261201-night/evidence/；scanner兩輪沒有獨立preflight，另保留guard TRX、掃描輸出與來源freeze，並綁定positive01的建置／preflight及八DLL。負／正控為純managed注入；broad／full記為unclassified-suite、native_runtime_run=null、dedicated_native_runtime_run=false，不能整體宣稱無native calls或當成專項原生驗收。候選獨審見next-defects/crash-report/v2/INDEPENDENT-REVIEW.md，實跑證據另見review/crashreport-evidence-review.md。

## 文件、基線與收口

FactCoverageReport、FEATURE-REFERENCE、方法學與百科明示provider-summary及未完成的collector／下次啟動範圍。七檔prose／來源統計預備更新有獨立封存及receipt；來源統計採read-only Roslyn public instance宣告方法盤點，與實跑案例分帳。來源統計739服務／1,842 C#／799測試檔／7,820 Fact（含7 Property）＋715 Theory＝8,535方法；與實跑案例、156條語法線索及U10000完成率分帳。只有真full合格後才依raw counters的11398更新八檔baseline／公開現在式數字；不由47新案例或方法數推算。fresh crashreport-postdocs01 已實跑 345/345、0 失敗／略過；測試／CLI 建置 exit0，2,574 項輸入及8 DLL前後SHA-256零漂移。TRX為2026-12-01T19:53:48.8234468+08:00至2026-12-01T19:54:39.3671340+08:00；證據見 evidence/crashreport-postdocs01/。此後補 gate 與full01分帳，不改寫full01 freeze；最終收口文字仍須另由fresh crashreport-postdocs02驗證，不能預填通過。

百科Part11歷史310,954 bytes、SHA-256 209e83fd2cefd0cb65cde927a6539515a3e14820a649a3a84ee3fb0c3b472f20原樣保留。hygiene的54宣告案例候選仍另批未整合；R364仍blocked、DWPD暫緩。來源3.36，不發版／tag；只精確提交推送已驗任務檔。沒有建立Release；hygiene候選54宣告案例不混入本輪數字，R364／DWPD不冒稱完成。

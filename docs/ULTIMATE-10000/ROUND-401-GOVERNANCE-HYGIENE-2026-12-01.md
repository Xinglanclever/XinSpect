# R401 倉庫衛生提供者真值（EG-007，2026-12-01）

## 缺陷、契約與生產範圍

原HygieneFact在缺少HygieneProbe時用(0,true)發布零個未追蹤檔與提交前盤點守門已就位，正式LoadEngineeringGovernance沒有供應該provider。這是不盤點倉庫／不觀察守門便發布假成功。本輪只改該producer，保留公開nullable (int UntrackedFiles, bool Gated)? delegate、Collect十鍵、其他九個producer及嚴格snapshot validator。

省略或明確null委派為NotSupported／Unknown trust／null numeric；原因只界定本摘要沒有provider與未執行倉庫盤點／守門驗證，不宣稱專案沒有真實開發守門。提供者只調用一次，供應委派回傳null沿用ReadError。任何負計數均ReadError／null numeric。有效非負計數，包括真正零及int.MaxValue，無論Gated=true或false均Present／Reported並保留精確計數與所報守門狀態。Gated=false是有效回報，原本就是Present；舊負計數也結構有效，不能把wording失敗誤稱舊零／false狀態錯誤或快照拒絕缺陷。本輪沒有新增Unknown availability分支。

直接主呼叫的UnauthorizedAccessException、SecurityException、WMI AccessDenied、Win32 code5或精確HRESULT 0x80070005分為InsufficientPrivilege；一般錯誤、取消與包住inner denial的普通外層仍ReadError。只輸出例外類型名，不洩漏私人Message／堆疊／倉庫路徑，不依訊息文字分類。同步scalar委派仍可能阻塞，沒有硬取消、硬期限或provider ownership／cleanup保證。

來源是caller provider摘要；tuple不能證明倉庫身份、檔案範圍、ignore／submodule規則、守門涵義、來源更新時間或新鮮度。MeasuredAtUtc是呼叫端投影時間，非來源更新時間。尚無產品Git subprocess、repository discovery、實際目錄盤點、hook安裝或清理；真collector需另定義scope、隱私、bounded process I/O及失敗契約。

## 真實開發守門與消費端邊界

Tools/release.ps1確有pre-push未追蹤來源preflight；Tests/TrackedSourcesTests.cs確有buildable .cs追蹤／guard順序檢查，兩份exact bytes保留。本摘要的NotSupported不刪除、不替代也不驗收這些真守門；filtered .cs scope不能代表所有未追蹤檔。原publish會包含未追蹤.cs的警示及不自動清理語意保留。

靜態生產鏈為HygieneFact→Collect→LoadEngineeringGovernance→EvidenceStepPublication／EvidenceCollection→BuildFacts→EngineeringGovernanceFacts／AllFacts／FirmwareSecurityRows→snapshot及CLI。54案使用原公開API與managed注入；Collect供應其餘九個確定性delegates，publication採既有reflection setter seam與budgetOverride:0，沒有呼叫真LoadEngineeringGovernance或完整usermode graph。HardwareSnapshotService.Create／ToJson保留狀態、原因、來源、信任、單位、時間與numeric，零rejected replacement；Present／null reason遵循既有省略schema。CLI另保留explicit availability／nullable reason與allPresent、exit0／2；有效ungated零仍allPresent=true／exit0，不把合法回報當安全認證。注入CLI不是完整可執行collector或真實倉庫證據。

## 真實執行與掃描對帳

- hygiene-negative01：literal原來源SHA-256 71782595daff46899d2be13c2420faec00cd80c7797657a37b5a8c3bc2526bc3，實際54案13通過／41預期失敗，split只採rawTRX；2,575輸入／8非空DLL零漂移，測試／CLI建置exit0、testexit1。失敗入口／斷言分組為error15、missing2、valid8、Collect matrix4、CLI4、negative4、Collect-only-missing1、supplied-null1、publication2；error的6拒權與9一般／取消／nested-denial controls及supplied-null，首失敗均在AssertCommon Unit期望「個」實際空，不能全算availability分類錯誤；valid8首失敗在新「提供者回報」字樣，不是舊真正零或Gated=false狀態缺陷。這些是失敗入口與第一斷言，不是41個獨立缺陷；不按宣告方法數推執行數。
- hygiene-positive01：exact sealed source 2c7018a48010ad53b3dc8dbe60a4ba39e963303f52070b7135083c324a3bd8cd與test de89943f89c044c44bfeffa59c6c9caca2bc0f5e8de5b19a2b75849b16ef4123，54/54、0失敗／略過；2,575輸入／8非空DLL零漂移、三命令exit0。2 Fact＋7 Theory＝9方法、52 InlineData與54 runner案例分帳；負／正／broad／full的54案名稱multiset一致。
- hygiene-scanner01：export155對舊ledger156，guard0/1預期失敗保留。唯一移除Services/EngineeringGovernanceFactsService.cs／EngineeringGovernanceFactsService.HygieneFact／constant-default-probe／a8d6a4a1fdfbc814a7d32d1500eb695442652edf0bdf3836873261a7922bab60。
- hygiene-scanner02：fresh guard1/1；155 unique身份等於ledger，零新增，其餘metadata與順序精確保留、其他四個EngineeringGovernance findings保留。兩輪各741 scanner輸入／8非空DLL零漂移，綁positive01建置；兩輪只變ledger。語法命中是待核線索，不是確認缺陷數或完成率。
- hygiene-prefull01：413/413、0失敗／略過，fresh測試／CLI建置exit0，2,575輸入／8非空DLL零漂移。broad filter是HygieneTruth、EngineeringGovernanceFacts加R400原18個clause，與後補gate相同；總數只讀真TRX。
- hygiene-full01：fresh測試／CLI建置exit0，事前封存exact八個非空DLL；canonical --no-build --no-restore、無filter完整實跑11,452/11,452、0失敗／略過，2,575輸入／8 DLL前後SHA-256零漂移。TRX為2026-12-01T20:28:59.4808965+08:00至2026-12-01T20:38:12.0487022+08:00；全部54新案通過，fresh export155與ledger身份相等，真scanner guard只執行一次。

每階段rawTRX、日誌、source-freeze、preflight、八DLL前後map與result.json保留在work/u10000-20261201-night/evidence/。負／正控為synthetic-only／native_runtime_run=false；broad／full為unclassified-suite／native_runtime_run=null／dedicated_native_runtime_run=false，不能宣稱整個suite沒有native calls或當專項原生／硬體／真倉庫驗收。候選獨審見next-defects/governance-hygiene/INDEPENDENT-REVIEW.md，實跑證據另由review/hygiene-evidence-review.md獨審；本紀錄不替代該獨審。

## 文件、基線與收口

FactCoverageReport、FEATURE-REFERENCE、方法學與百科分開provider summary及真collector、保留既有真守門。七檔doc-prep獨立receipt必須applied=true，來源統計採read-only Roslyn public instance宣告方法盤點；宣告案例不推算runner結果。來源統計739服務／1,843 C#／800測試檔／7,822 Fact（含7 Property）＋722 Theory＝8,544方法；與實跑案例、155條語法線索及U10000完成率分帳。只有真full合格後才依raw counters的11452將八檔baseline／公開現在式數從已驗R400的11,398更新，R400歷史結果不改；另外四份入口／交接／輪次文字構成初次十二檔更新。fresh hygiene-postdocs01 已實跑 413/413、0 失敗／略過；測試／CLI 建置 exit0，2,576 項輸入及8 DLL前後SHA-256零漂移。TRX為2026-12-01T21:11:30.2798089+08:00至2026-12-01T21:12:16.9965953+08:00；證據見 evidence/hygiene-postdocs01/。此後補 gate 與hygiene-full01分帳，不改寫full freeze；最終收口文字仍須另由fresh hygiene-postdocs02驗證，不能預填通過。

百科準備→官方generator只准AppendixH Hygiene source row312/1→337/1，經sealed literal／candidate shapes、official generator SHA及唯一rawrow反向wholeSHA驗證；不跳過百科、不預填future full hash。初次baseline替換及R400→R401 development-tree labels由receipt綁定，--close再反向重建exact fullbook。百科Part11歷史310,954 bytes／SHA-256 209e83fd2cefd0cb65cde927a6539515a3e14820a649a3a84ee3fb0c3b472f20原樣保留。

R400 completed commit為16fccf4a07e54a943d26f9d28a52ecda09190473；其真full為11,398，與本輪結果分帳。R364仍blocked、DWPD暫緩。來源3.36，不發版／tag；只精確提交推送已驗任務檔，後續候選另批。沒有建立Release；R364／DWPD不冒稱完成。

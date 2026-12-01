# R402 版號編譯中繼資料與政策真值（EG-006，2026-12-01）

## 缺陷、來源與定義

原SemverFact在未供應SemverProbe時以固定2.80與合法政策常數發布Present／Reported，即使本工具已載入組件的版本metadata為3.36。舊值原本已snapshot-valid、Present且離線CLI allPresent=true／exit0；缺陷是預設文字來源過期，不是快照validator拒絕或exit-code錯誤。本輪只改Semver區段及新增其私有ReadSemver reader，不變更公開nullable (string Major, string Minor, string PolicyText)? tuple delegate、Collect十鍵或其餘九個producer；已完成R401 Hygiene原區段raw bytes及54案保留。

省略委派或明確null委派都讀既有AppInfo.Version，不改為缺provider的NotSupported。此既有reader在本工具組件內使用Assembly.GetExecutingAssembly()，優先AssemblyInformationalVersionAttribute；+在非首字元時沿既約移除該後綴，無informational metadata則以AssemblyName.Version的Major.Minor.Build fallback，失敗標記為「—」。AppInfo是process-cached loaded metadata，不是GetEntryAssembly／testhost、FileVersion、磁碟csproj、遠端最新、build或release時間。本輪保留該reader原bytes與專案Version 3.36／FileVersion 3.36.0.0，不改預設專案版號。

新私有reader只取前兩個非空ASCII-digit文字段，保留03等原格式，不轉數值、不做版本算術；後續段不屬本事實範圍。3.36-preview因第二段不符而拒絕，這不是完整SemVer parser。預設成功Present／Reported／null numeric，Source明列AppInfo編譯中繼資料與政策宣告；預設不可讀或形狀不支援為ReadError／Unknown信任／null numeric，原因明示未回報預設版本，不回填舊2.80或捏造0.0。

供應delegate只調用一次，Major／Minor／PolicyText原字串照既約保留，包括顯式2.80、真正0.0、03與unknown標籤，不新增供應字串驗證或Unknown availability分支。供應null與任何例外，包括denial、cancellation，仍ReadError／Unknown信任與「版號政策不可讀」，不新增權限分類、不洩漏私人Message。所有結果numeric均為null；0.0是文字版本，不是缺失值或小數numeric。同步委派仍可能阻塞，未新增硬取消或provider生命週期保證。

原政策「minor＝功能批次；major＝破壞性變更」與「同一個major內不破壞下游契約」均僅宣告。沒有新增Git、ABI、schema或變更類型比較，也不驗證政策履行、相容性、完整SemVer或來源新鮮度。MeasuredAtUtc是事實投影時間，不能將process-cached loaded metadata當目前磁碟已重建、遠端最新或build／release時間。

## 生產鏈與驗證邊界

靜態生產鏈為SemverFact→Collect→LoadEngineeringGovernance→EvidenceStepPublication／EvidenceCollection→BuildFacts→EngineeringGovernanceFacts／AllFacts／FirmwareSecurityRows→snapshot及CLI。21案使用原公開API與已載入managed metadata；Collect供應其他九個確定性delegates，publication採既有reflection setter seam與budgetOverride:0，未呼叫真LoadEngineeringGovernance或完整usermode graph。HardwareSnapshotService.Create／ToJson保留來源、文字、信任、狀態、原因、時間與null numeric，零rejected replacement；Present／null reason遵循既有省略schema。離線CliService fixture保留explicit availability、nullable reason、allPresent及exit0／2，但舊預設2.80本來已是成功狀態。注入publication／離線CLI不是完整executable collector、桌面或原生硬體矩陣驗收。

預設metadata不可讀／malformed沒有原公開fault-injection seam；該新失敗路徑的執行期覆蓋仍有缺口，不能以靜態reader審查或供應delegate例外測試冒稱已實跑。Models/AppInfo.cs、兩專案版號、Tools/release.ps1與TrackedSourcesTests.cs exact bytes保留；其真實release／追蹤來源守門不由本事實重新驗收。

## 真實執行與掃描對帳

- semver-negative01：literal原來源SHA-256 2c7018a48010ad53b3dc8dbe60a4ba39e963303f52070b7135083c324a3bd8cd，實際21案16通過／5預期失敗；2,577輸入／8非空DLL零漂移，測試／CLI建置exit0、testexit1。失敗入口／首斷言分組為default直接呼叫2、Collect 1、publication 1、CLI 1；首失敗均為Contains的舊2.80文字與實測metadata 3.36不符。供應字串4、供應null／錯誤7、publication非default 2、CLI非default 3案仍通過；舊2.80本已snapshot-valid、Present、allPresent=true／exit0，不能當5個獨立缺陷或新快照／exit-code修復。按入口與首斷言分帳，不是5個獨立缺陷。
- semver-positive01：exact sealed source 5f30972a0a8f0e137fdecc9365a1417630a4b3891eb729c6e179995df4ef8774及test 5bb88013375a6dec77668238379c66b7ec74b977535fe89f9a8cf6848d2ab30c，21/21、0失敗／略過；2,577輸入／8非空DLL零漂移、三命令exit0。1 Fact＋5 Theory＝6方法、20 InlineData與21 runner案例分帳；負／正／broad／full的全部21案名稱multiset一致。
- semver-scanner01：export154對舊ledger155，guard0/1預期失敗保留。首失敗必須是frozen ProbeWiringGuardTests第272行terminal ledger equality缺少唯一舊Semver finding，不能以其他失敗替代。唯一移除Services/EngineeringGovernanceFactsService.cs／EngineeringGovernanceFactsService.SemverFact／constant-default-probe／ba8f29dcb25a0ffbef9b0cc2c634cef6573e31f488f81087a046aae14785f999。
- semver-scanner02：fresh guard1/1；154 unique身份等於ledger，零新增，其餘metadata與順序精確保留、其他三個EngineeringGovernance findings保留。兩輪各742 scanner輸入／8非空DLL零漂移，綁positive01建置；兩輪只變ledger。語法命中是待核線索，不是確認缺陷數或完成率。
- semver-prefull01：437/437、0失敗／略過，fresh測試／CLI建置exit0，2,577輸入／8非空DLL零漂移。exact broad filter先列SemverTruth與AppInfoTests，再接R401實際20-clause filter，共22 clauses，與兩次後補gate相同；總數只讀真TRX。R401的54個Hygiene case names完整保留。
- semver-full01：fresh測試／CLI建置exit0，事前封存exact八個非空DLL；canonical --no-build --no-restore、無filter完整實跑11,473/11,473、0失敗／略過，2,577輸入／8 DLL前後SHA-256零漂移。TRX為2026-12-01T22:14:38.6595262+08:00至2026-12-01T22:23:05.3220661+08:00；全部21新案與R401 Hygiene54案通過，fresh export154與ledger身份相等，真scanner guard只執行一次。

每階段rawTRX、日誌、source-freeze、preflight、八DLL前後map與result.json保留在work/u10000-20261201-night/evidence/。負／正控為synthetic-only／native_runtime_run=false；broad／full為unclassified-suite／native_runtime_run=null／dedicated_native_runtime_run=false，不能宣稱整個suite沒有native calls或作專項原生驗收。候選獨審見next-defects/governance-semver/INDEPENDENT-REVIEW.md；實跑證據另由review/semver-evidence-review.md獨審，本紀錄不替代該獨審。

## 文件、基線與收口

FactCoverageReport、FEATURE-REFERENCE、方法學與百科分開loaded metadata、原供應tuple與政策宣告。七檔doc-prep獨立receipt必須applied=true、exact v2及獨審PASS seal匹配；來源統計採read-only Roslyn public instance宣告方法盤點，不能推算runner結果。來源統計739服務／1,844 C#／801測試檔／7,823 Fact（含7 Property）＋727 Theory＝8,550方法；與實跑案例、154條語法線索及U10000完成率分帳。只有真full合格後才依raw counters的11473將八檔baseline／公開現在式數從已驗R401的11,452更新，R401歷史結果不改；另外四份入口／交接／輪次文字構成初次十二檔更新。fresh semver-postdocs01 已實跑 437/437、0 失敗／略過；測試／CLI 建置 exit0，2,578 項輸入及8 DLL前後SHA-256零漂移。TRX為2026-12-01T23:00:40.9790049+08:00至2026-12-01T23:01:28.7925677+08:00；證據見 evidence/semver-postdocs01/。此後補 gate 與semver-full01分帳，不改寫full freeze；最終收口文字仍須另由fresh semver-postdocs02驗證，不能預填通過。

百科準備→官方generator只准AppendixH source row337/1→351/1，經sealed literal／candidate shapes、official generator SHA及唯一rawrow反向wholeSHA驗證；不跳過百科、不預填future full hash。初次baseline替換及R401→R402 development-tree labels由receipt綁定，--close再反向重建exact fullbook。百科Part11歷史310,954 bytes／SHA-256 209e83fd2cefd0cb65cde927a6539515a3e14820a649a3a84ee3fb0c3b472f20原樣保留。完成初次更新後由root另跑官方generators及fresh semver-postdocs01；close只據該次實際結果替換四份prose，再要求distinct fresh semver-postdocs02驗證最終文字，不能預填通過或回寫full freeze。

R401 completed commit為cecbd7fe2e0914da57386e3056a2aec696cc987b；其真full為11,452，與本輪結果分帳。R364仍blocked、DWPD暫緩。來源3.36，不發版／tag；只精確提交推送已驗任務檔。R403 age摘要候選另批，不納本輪。沒有建立Release；R364／DWPD不冒稱完成。

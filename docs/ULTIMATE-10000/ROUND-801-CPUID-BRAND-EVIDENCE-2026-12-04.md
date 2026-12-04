# R801 CPUID品牌字串的終止、字元與共同讀取（2026-12-04）

CPU頁面的DecodeBrand原本只移除尾端空白／NUL，第一個NUL後的QS或其他未使用bytes仍進品牌；控制字元也保留，非ASCII會被ASCII decoder換成?。CpuIdVerifyFacts另有自己的品牌解碼，雖已截第一個NUL，字元規則和padding處理仍與頁面不同。

現在兩條生產入口共用ReadBrandText及原公開DecodeBrand(byte[])。最大擴充葉不足80000004h時不讀三個品牌葉；足夠才依序各讀80000002h、03h、04h一次，EAX／EBX／ECX／EDX明確以little-endian寫入48bytes，再進同一decoder。讀取例外仍交給既有呼叫鏈，不發布部分品牌，未新增全域錯誤分類、重試、原生讀取種類或風險操作。

decoder保留短可列印輸入相容性；null／超過48bytes回既有「—」。首NUL終止，前綴限20h..7Eh可列印ASCII；控制／非ASCII不改成正常?品牌。兩側ASCII空格是padding，內部空格、型號、標點與頻率字樣照留。NUL後的bytes完全不當成品牌或工程樣品標記。48個可列印bytes且無NUL沿既有API顯示，不宣稱已驗NULL終止；這是相容性界線。

驗機從共同讀取結果發布品牌事實；缺葉／空白／畸形只缺事實，既有R-CPU-02 required-facts為Unread，不能將「—」當品牌產生綠色Match。正常文字仍走原工程樣品規則，不改FactSource.Cpuid／Native，也不認證虛擬層、來源真實性或逐核一致。

## 原始定義與證據

Intel319433-063 The Processor Brand String Method／How Brand Strings Work，印刷1-49至1-51／PDF63至65，三個葉各16個ASCII、字串NULL終止。Table1-8的完整暫存器值作獨立literal fixture，得到Intel(R) Pentium(R) 4 CPU 1500MHz；1-51明說品牌頻率不是目前運行頻率，本批保留字樣而不新推頻率。可列印限制為本工具顯示政策，不將ASCII控制範圍政策冒充原廠精確要求。三整頁渲染已視讀；PDF SHA-256 cd8c4e425eb748fae108d58bbe35e03d56496fe1ee84cf8736da6fca03a4ef48，原件／PNG／文字／spec-qualification在work/u10000-20261201-night/next-defects/cpuid-brand-evidence/v1/。

- 原公開decoder red01：22例6通過／16失敗、0略過。其中尾端fixture錯把NUL覆蓋，是fixture缺陷；保留原test副本與TRX，補正成真正NUL後資料後只跑該例red02仍0/1，原產品未改。兩輪分帳，不能把fixture誤差或多次跑同例當額外缺陷。
- 修後一次集中target01 **298/298**，0失敗／略過；decoder22與共同reader／驗機9例共31新增展開案例全部通過，15個新方法。新internal seam例是注入選葉／接線證據，沒有冒稱literal舊建構式或真硬體驗收。既有測試未修改／弱化。
- 測試／CLI Release建置exit0、83／6 warnings、0errors；HTML與diff checks0。2,739凍結輸入及8DLL零漂移、13README名檔未改，scanner／ledger120精確身份相同；ledger工作檔bytes符合freeze、canonical blob與HEAD相同，未補帳。
- target TRX 9d338439b1e493aa563014c203116cddf0eb7465c6c496cd62f2a58e0be1e406；原red01 84fc02522967dec4daf4b03cf4b23a99c672885f94298d2f405426900788b19c；補正fixture的red02 8b968fe0668d1f05cfc0ff815e5d6b8439e5ea283fc40dfb4a70a1004d720f85。原輸出未覆寫。測後HANDOFF與本輪MD另核，不改寫source freeze或重跑full。

兩次patch工具輸入在驗證階段失敗（NUL context及生成script多行hunk），均未改來源；確認原始hash後才由archive守門script套用。這些為工具錯誤，不是產品失敗或測試通過。

固定catalog d90ca6b51ea036340644f82b9e7c73a4f7d1bdb5、ordinal3／U10-CP-0003不重編，本批新增U完成宣稱0；全段去重完成／待驗／來源缺口／阻擋總數仍未核實，不以R801或298案例推完成率／工期。RawCache集合數／容量溢位、CpuIdVerifyFacts快取整機範圍、L1含括／原生終止與親和性仍未修。ordinal354 reserved、ordinal469原生速率、R364 blocked及DWPD deferred不變。

最新full仍R78915,116/15,129、13失敗，後續定向修復不替代full；五個README統計／生成器失敗依禁止修改保留。Root單獨、禁止Agent／並行writer，Goal active無budget／原生預設壓縮；來源3.36、README不改、不release-tag，MAIN原dirty／untracked及失敗證據保留，只精確交付本批七檔，推送狀態以clean-delivery收據為準。

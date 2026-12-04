# R800 快取描述元發布的有效性、失敗與範圍（2026-12-04）

原CacheShareFact把委派例外一律折成null／NotSupported；把排序列舉放在catch之外，空列或壞列舉可直接逃出。容量0／負數、空層級、共享0／超12bit欄位及任意多列仍會發布Present／正常數字。供應資料也標Derived並宣稱Intel SDM／AMD APM來源，未區分當次CPUID與呼叫端提供者。

本批只修這個既有發布入口，保留CacheShareProbe／CacheShareRow公開簽章、10鍵Collect及正常描述元內容。提供者只調一次，讀取與最多65列的固定複製同在catch內，64列是本摘要發布預算；超限整筆ReadError，不把前64列當完整成功。此列數界線不等於委派／MoveNext硬逾時、原生終止驗證或完整盤點。

直接UnauthorizedAccessException／SecurityException／Win32 error5為InsufficientPrivilege，其他委派／列舉錯誤為ReadError；不解析Message或inner、不輸出錯誤私密文字。明確null沿用NotSupported，成功空集合沿用NotApplicable；兩個原本正確的對照分支保留。缺列／層級、非正容量及共享上界不在1..4096皆拒絕正常數字，所有不可用態Unknown trust／null numeric並可通過既有快照驗證。沒有靜默刪掉異常列後發布部分計數。

有效描述元各自保留，不把同層容量相加；numeric只數收到的有效列。供應資料標Reported／呼叫端快取描述元提供者，預設CPUID仍Derived且明列當次執行處理器。文字明示未驗逐核／封裝覆蓋，描述元容量不能當整機總量。這不是來源身份、時效、獨立性、同一處理器親和性或硬體正確性的證明。英文對應補入既有字典；既有English守門隨批通過，未新增完整英文桌面驗收宣稱。

## 定義與實跑

Intel Architecture Instruction Set Extensions and Future Features Programming Reference，319433-063 Table1-3／印刷頁1-5／PDF19，EAX[25:14]加1是可定址邏輯處理器上界；12bit定義支持1..4096，不能當實際核心數。印刷1-46／PDF60說明從subleaf0開始至type0終止。兩整頁PNG及文字已視讀；PDF SHA-256 cd8c4e425eb748fae108d58bbe35e03d56496fe1ee84cf8736da6fca03a4ef48，對應原檔及spec-qualification在work/u10000-20261201-night/next-defects/cache-share-publication/v1/。沒有把這份Intel文件當AMD leaf4規格或整機總量證明。

- 原公開入口對照：23實跑，2通過／21失敗、0略過。失敗包含狀態／信任首斷言及NullReference／列舉例外；不是21個獨立缺陷，也不把首斷言之後未達的scope斷言算舊碼證據。原TRX 6211757e4545bf53aaab25888439a0b4fd9772adfc2e3c5350a78a4b812b40eb。
- 一次集中target01：320/320、0失敗／略過，11個新測試方法展開23案全部通過；既有CPU／拓樸／快照／六態／英文／規格／追蹤來源／scanner一併驗證，無舊測試修改或弱化。
- 測試／CLI Release建置exit0，83／6 warnings、0 errors；HTML與diff checks0。2,736凍結輸入及8DLL核對零漂移，13個README名檔未改；scanner與ledger120個精確身份相同，ledger工作檔bytes保持測前值、canonical blob與HEAD相同。target TRX 519daa98a60b1f957fc4e2680cb9a1772fbeb5416eb7873e83fdc76a2227241e。
- 測後只更新HANDOFF結果並新增本輪MD，另核最終檔案hash；不改寫source freeze、原失敗或已通過產物，不重跑full。

## 邊界與交付

本批沒有修public RawCache的uint ECX+1／未檢容量乘積、CpuIdVerifyFacts單描述元對全域OS核心的總量、L1 bool含括性，或原生64子葉終止／親和性。正數但已回捲的原始幾何仍可能穿過發布檢查，不能把本批稱為完整快取解碼修復；這些是獨立未結項目。

固定catalog d90ca6b51ea036340644f82b9e7c73a4f7d1bdb5、U1–1000原ID／ordinal不動；本批只支援ordinal205／341／342的既有快取鏈，新增U完成宣稱0。全段去重完成／待驗／來源缺口／阻擋總數仍未核實，不以R800、方法或320案例當完成率或ETA。ordinal354 reserved、ordinal469完整原生速率、R364 blocked及DWPD deferred保持原狀。

最新full仍R78915,116/15,129、13失敗；R790／R791集中修復不替代full，五個README統計／生成器失敗依禁改README保留。沒有硬體頻率／快取準確性、逐核、像素、平台矩陣或全套全綠宣稱。Root單獨，禁止Agent／並行writer，Goal active無budget／原生預設壓縮；來源3.36、README不改、不release-tag，主目錄原dirty／untracked及失敗證據保留。只精確交付本批六個資格檔，實際提交以外部clean-delivery收據為準。

# R803 XSAVE能力守門、壓縮格式與保留高位（2026-12-04）

原CPU卡片只按最大基本葉讀0Dh，未驗CPUID1 ECX26的XSAVE能力。D.1 EBX一律寫「含監督者狀態共需」，未區分僅XSAVEC的XCR0壓縮格式、XSAVES的XCR0／IA32_XSS範圍及兩者均缺席；D.n對齊說明也未限於壓縮格式。公開component helper可把負值、D.0／D.1或極端索引當正常元件列，雖原native loop本來就只走2..62。

正式constructor現在共用ReadXSaveRows，先驗最大基本葉與ECX26能力，再D.0／D.1各一次、依既有非連續位圖走2..62。OSXSAVE是不同的OS狀態，未作為唯讀CPUID能力的前提；沒有XGETBV、指令試執行或寫入。每個已宣告元件只讀一次；零大小不終止後續位元，例外不變成成功的部分結果。現有公開簽章保留，三參數Extras代理到高字0版本，正式路徑用四參數傳遞原始EDX。

## 官方依據與本庫資料

Intel319433-063 Table1-3／PDF28..30、印刷1-14..16；Table1-5／PDF53、印刷1-39；列舉說明／PDF61、印刷1-47。五整頁PNG已視讀；PDF SHA-256 cd8c4e425eb748fae108d58bbe35e03d56496fe1ee84cf8736da6fca03a4ef48。原件／PNG／文字／spec-qualification及來源URL保存在work/u10000-20261201-night/next-defects/cpuid-xsave-evidence/v1/；沒有宣稱取得未下載的其他SDM或新勘誤。

| 官方依據 | 本庫原值／宣告 | 一致性與處置 |
|---|---|---|
| CPUID1 ECX26 XSAVE；ECX27 OSXSAVE | native未守能力；pinned catalog ordinal60／61鍵為b27／b28 | 正式guard用26；兩個catalog鍵差異保留，原ID不重編 |
| D.1 EAX3 XSAVES／EAX1 XSAVEC決定EBX啟用範圍 | 一律含監督者狀態大小 | 分XCR0／XCR0+IA32_XSS壓縮格式；兩位均0只留EBX原值，未發布可用大小 |
| D.n ECX1是壓縮格式64-byte對齊 | 泛稱需64-byte對齊 | 補適用格式；標準格式位移仍只在非監督者列顯示 |
| PDF61 pseudocode i=2..62 | native本來2..62，publichelper未檢index | 保留native範圍，公開helper加同預算守門；這是本版政策，不是對新架構永久禁63 |
| D.1 EDX標保留，但同表通用有效性註腳寫32..63；又與PDF61範圍不同 | 舊D.1只傳ECX，D.0顯示完整mask卻無差異說明 | 保留D.1非零EDX及D.0位63原值，明示未作支援判定，不擴大native查詢 |

先前「bit63／監督者高32位漏列必然是bug」假說已撤回：補讀同版偽碼及保留欄後不足以支持直接擴大列舉。這不是已確認高位元件／硬體能力修復。本批採原始回報與未定義限制，未把合成位元當新硬體支援證明。

固定catalog commit d90ca6b51ea036340644f82b9e7c73a4f7d1bdb5、ordinal147／U10-CP-0147原定義為leafD逐狀態size／offset，範圍一致但完整實機／跨平台仍未驗。本批不因decoder或注入例通過計完成；前提ordinal60／61原key的位元差異另留catalog-comparison。

## 驗證

- 原公開decoders red01實跑19例：2通過／17首斷言失敗、0略過；涉及文案範圍、公開索引與診斷政策，不是17個獨立硬體缺陷，也未執行舊nativeconstructor。原native2..62本已正確受限，沒有宣稱舊程式曾原生查負索引／63。
- 改後一次集中target01 **362/362**、0失敗／略過；19decoder＋12collector／英文例共31新增展開案例，15個新方法。既有測試未改。高bit63／reservedEDX例驗證僅原值與限制，不讀新子葉。
- Release測試／CLI建置exit0、83／6 warnings、0errors；HTML與diff checks0。2745凍結輸入及8DLL零漂移，13README檔未改；scanner／ledger120精確身份相同、canonical ledger與HEAD同值，未補帳。
- target TRX 1a6fffd9233c767e6ef4ceed89c4da2cb8fd00068cdb8b699cfa1f2bbd5e5ffb；原red01 6eb2cc4b9a0fb71c296037c663348b205c49a4f1a1696a64bc620b28eed371ba。測後HANDOFF及本MD另核，不回寫原freeze、不為收口重跑full。新增文案經實際TranslateProductText保留數值／hex對照。

作者單人覆核：能力／OS狀態分開、分支byte意義、保留高位、稀疏／重複／零大小與讀取失敗、constructor實際接線、舊API相容與原source凍結；依使用者禁Agent無獨立審查。

固定1000原ordinal／ID重核，本批新增U完成宣稱0，全段去重完成／待驗／來源缺口／blocked總數未核。ordinal354 reserved、ordinal469原生速率、R364 blocked及DWPD deferred保持原狀。TSC過度判讀、RawCache容量算式及快取整機範圍仍待別批；本批不新增實機或原生矩陣證據。

最新full仍R78915,116/15,129、13失敗；定向修復不替代full，5 README統計失敗依禁止修改保留。Root單獨、Goal active無budget／原生預設壓縮；README／3.36未改，不release-tag，MAIN原dirty／untracked及失敗證據保留。只精確交付本批七檔，推送以clean-delivery實際收據為準。

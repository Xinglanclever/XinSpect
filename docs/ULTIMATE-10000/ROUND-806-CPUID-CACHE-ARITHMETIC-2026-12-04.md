# R806 CPUID leaf4集合數與容量算式（2026-12-04）

DecodeCacheRaw原先用uint做ECX+1，使合法編碼FFFFFFFFh的4294967296集合回繞成0；RawCache.CapacityBytes未檢查long乘積，會回負值。公開RawCache允許外部自行建構更大欄位，甚至能回繞成貌似正常的正容量。CPU頁、共享摘要與延遲比較都接到此路徑。

正式共用DecodeCacheGeometry以ulong保留集合數、UInt128保留精確容量。CPU頁DecodeCacheSubleaf使用寬幾何，完整顯示集合數，容量維持既有單位與四捨五入格式。公開RawCache原八個uint positional參數、建構與解構形狀保留；DecodeCacheRaw若集合數超uint會拋OverflowException，CapacityBytes與ToRow若超long也明確拒絕，不能返回正常零／負／正wrap或null終止。這是有意收緊溢位行為；外部使用舊窄介面者須處理例外，無法同時讓uint欄位表示2^32而保持數值真實。

AdvancedSupplement與LatencyCurve的原生wrapper接入可注入正式讀取迴圈，消費同一寬幾何；原CPUID leaf/subleaf種類及64筆預算不變。既有模型容量long明確checked窄化；共享摘要沿既有錯誤鏈變ReadError/nullnumeric，延遲比較丟棄整批宣稱，不用部分結果冒充完整。延遲曲線仍可在無CPUID宣稱時運行，未做實機高負載。type0終止不因其他暫存器大值改變。

## 官方依據與本庫對照

Intel319433-063 Table1-3，PDF19／印刷1-5已渲染視讀：ECX31:0為集合數欄位，註腳要求加一；EBX11:0行長、21:12分割、31:22關聯也加一。欄位最大算式4096×1024×1024×4294967296=18446744073709551616（2^64）bytes。這是格式數學上界，不是讀到或認證了這種實體快取。

| 官方依據 | 本庫原值 | 處置 |
|---|---|---|
| ECX全32bits加一 | uint ecx+1可變0 | 正式幾何ulong，舊uint投影拒絕不能表示值 |
| 三個EBX欄位與集合數形成容量 | unchecked long可負值；外部RawCache可正數wrap | 精確UInt128；long投影checked，不截斷／飽和／虛構上限 |
| catalog205/U10-CP-0205、341/U10-MM-0036要求leaf4逐欄／容量 | 正式消費者都用舊窄結果 | 改接同源寬幾何與明確表示界線，原ID保留 |
| catalog342/U10-MM-0037要求逐核共享域 | 本批仍當次執行CPU的描述元 | 沒有affinity／逐核圖認證，不計U完成 |

固定catalog commit d90ca6b51ea036340644f82b9e7c73a4f7d1bdb5，原row／差異存catalog-comparison.json。原官方PDF、page19 PNG/text與SHA在WORK/next-defects/cpuid-cache-arithmetic/v1/；PDF為原exact-byte重用，非查證了最新修訂。web工具無可用referenceID，未使用虛構引用。

## 驗證與限制

- 舊公開decoder/RawCache red01實跑6例0通過／6失敗。含實際零集合、未拒絕long溢位及公開幾何正數wrap；沒有原生硬體失敗宣稱。
- target01實跑179/181。兩個新summary案例已通過ReadError/nullnumeric，後續誤查Value中的原因字串；既有Unavailable契約把原因放UnavailableReason且Value空。原fixture與兩失敗保留，僅改斷言取欄位，產品不變、狀態與溢位要求不放寬。
- 使用獨立輸出目錄的target02 **181/181**、0失敗／略過；22新增展開案例／13方法全部通過。6 literal exact幾何、2^64頁顯示、舊API解構／普通容量、2^32集合的摘要與延遲消費、超long拒絕、部分清單清除、終止及64預算。兩輪來源只差一個fixture欄位，原target01 DLL仍保留，未把重跑相加成full。
- 兩輪Release測試／CLI建置exit0、83／6 warnings、0errors；各2754輸入及各8DLL hash可核，執行期零漂移。README13不變；target02 HTML/diff checks0；scanner/ledger120精確身份一致、canonicalledger未變。後補HANDOFF/本MD另核，不重跑full。
- target02 TRX 862c6c55f371008e1ac20ff6fffe8e7a461b7e9daf68d63812d285eaaa4fd2ce；target01 d0ee6ddda1fb0d1c010e8916be4dba4975f7871645aef2dcc341cb71f835cb48；red01 d0e9f9a3d807c263a30845b683d82d9c6918aa4546662d35f56fd604418b2645。原results/logs/inputs及fixture-correction.json均保留。

作者單獨覆核算式、legacy介面、三consumer接線、checked窄化、部分失敗及來源／catalog。沒有獨立審查、實機矩陣或像素認證。原64迴圈未保證一定遇終止，Latency原最大葉守門、AMD葉選擇、L1含括性與逐核親和性仍待驗；CpuIdVerifyFacts另有本地描述元／整機總量及自己的算式，未納本批。不能稱全部cache偵測已修好。

固定1000原ID／ordinal不重編，新增U完成宣稱0、全段去重完成／待驗／gap/blocked總數仍未知。latestfull仍R78915116/15129、13失敗；後續定向不替代full，五README統計／生成器失敗依禁改保留。ordinal354／469、R364blocked、DWPDdeferred不變。

Root單獨、禁止Agent／parallelwriter，Goalactive/no-budget/native-default-compaction；README/version3.36未改，不release/tag，MAIN原dirty/untracked及失敗證據保留。精確交付八檔，push以clean-delivery正式receipt為準。

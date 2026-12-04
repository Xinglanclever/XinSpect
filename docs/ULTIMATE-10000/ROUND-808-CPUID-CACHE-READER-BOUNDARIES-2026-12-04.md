# R808 快取列舉的最大葉與終止（2026-12-04）

Latency原生讀取在未確認最大基本葉時呼叫leaf4；Latency與AdvancedSupplement的64子葉迴圈則在預算用盡時直接返回已讀前綴，沒有證明遇到type0終止。保留型別4..31與level0也會被包裝成正常描述元。公開摘要因此能把不完整清單發布為Present，延遲比較也可能取得不合格宣稱。

正式Latency入口現在先讀一次CPUID0 EAX，透過同一internal守門在max<4時不查leaf4；既有internal純reader形狀保留。兩個64子葉迴圈只有預算內type0終止才返回清單；保留型別／level0立即中止。Advanced拋明確InvalidDataException，由原CacheShareFact失敗鏈成ReadError／null numeric；Latency丟棄整批宣稱，仍可依原流程運行曲線。頁面缺值說明及英文明確表示「未取得可用的快取宣稱」。

64次上限未增加。最多63個描述元加一筆終止可在此預算內資格化；64個描述元後仍有終止的硬體也可能超出本路徑預算，不能把本限制當硬體容量／描述元數上限。公開caller-supplied的64筆清單仍按既有契約發布，沒有把native終止規則錯套給提供者已回報的清單。寬幾何與checked long投影保留。

## 原始規格與對照

Intel319433-063 Table1-3：PDF18／印刷1-4的leaf0 EAX為MAX_LEAF；PDF19／印刷1-5的type0為no more caches，4..31為保留、level從1開始。PDF18原圖本輪視讀，PDF19沿R807視讀後的exactbytes重用；PDF SHA256 cd8c4e425eb748fae108d58bbe35e03d56496fe1ee84cf8736da6fca03a4ef48。64只來自本庫預算，未引用成規範常數。

固定catalog205／U10-CP-0205、341／U10-MM-0036、342／U10-MM-0037的原列與範圍沿R807存檔，source commit d90ca6b51ea036340644f82b9e7c73a4f7d1bdb5，不重編ID。終止本次呼叫序列並不保證逐核／封裝／共享域或整機覆蓋；尚未固定親和性、選AMD擴充葉或修改CPU卡片的16子葉迴圈。新增U完成宣稱0，全段去重驗收總數仍未核。

## 驗證與界線

- 舊同reader注入red01：3/10通過、7失敗。三組合法終止0／1／63保留為正對照；七失敗捕獲未終止清單、Present假成功及保留型別／level0未中止。這些是原internal實作的注入執行，不是native硬體；新maxguard不冒稱已在舊native入口負控制。
- 單次target01 **283/283**，0失敗／略過；14新增展開案例／8方法全通過，另保留既有64呼叫budget斷言，修正該案例對不完整結果仍正常返回的舊預期。包含R807規則／來源、原wide geometry、公開提供者64／65發布、延遲／render、英文與來源／scanner守門。
- Release測試／CLI建置exit0，83／6 warnings、0errors；2760輸入及8DLL前後hash零漂移，README13不變，scanner／ledger120精確身份一致且帳冊未寫，HTML／diff checks0。測後HANDOFF收口與本MD另核，不重跑full。
- target TRX SHA256 16d9e933d03fdf279830989c8b340565952b34aaf06864b495079457fecef58b；red TRX e486153e70e3b4d4947aea9c32161f64dcf4514225e0c5ce861487fc12a6cc72。原source、規格、TRX、logs與freeze均在WORK/next-defects/cpuid-cache-reader-boundaries/v1及WORK/evidence相應目錄。

作者單獨覆核native maxguard接線、有限終止、保留欄位、失敗投影及public provider相容性。沒有派Agent、獨立審查、真native benchmark、高負載、像素或硬體矩陣認證。CPU卡片16迴圈、L1含括性、AMD選葉與全機域圖仍待驗。最新actual full仍R78915116/15129、13失敗；後續定向不代替full，五README統計／生成器失敗按禁改保留。

ordinal354／469、R364blocked、DWPDdeferred不變。Root單獨、Goalactive/no-budget/native-default-compaction；README／版本3.36未改，不release／tag，MAIN原dirty／untracked保留。九檔精確交付以clean-delivery正式收據為準。

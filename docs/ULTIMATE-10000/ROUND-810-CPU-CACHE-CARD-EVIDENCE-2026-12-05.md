# R810 CPU卡片的快取宣告、部分列舉與有效幾何（2026-12-05）

原CPU卡片在leaf4最多64次查詢後直接發布已取得的描述元，沒有終止／部分狀態；讀取例外會離開constructor，保留型別與level0由共用decoder正常輸出。XAML把幾何推導量稱為實測容量。這些狀態與來源不確定性沒有在正常數字旁交代。

正式constructor現在使用同一個可注入ReadCacheRows：最大基本葉小於4不讀，type0終止／空序列、無效描述元、讀取例外、預算用盡分開。有效先前列保留為部分證據，緊接快取表頭的狀態明示未終止／失敗及範圍。異常描述元四暫存器另留，任意例外訊息不回顯。宣告容量與實測容量分清；即使看到終止，也未建立固定親和性／跨核心封裝共享域或整機總量。

canonical DecodeCacheGeometry與Manual RawCache.ToRow拒絕type4..31／level0，type0仍以null終止，合法type1..3與所有編碼level1..7保留。寬算式及舊公開RawCache positional shape不變。驗機服務先辨識type／保存原始值再呼叫decoder，避免提早拒解吞掉異常證據。其他summary／latency消費者拒絕策略及預算保留。CPU卡片原預算實際為64、驗機為16；較早CPUcard16交接字樣為誤記，本輪沒有提高任何預算。

## 規格與驗收範圍

Intel319433-063 November2026 Table1-3，PDF19／印刷1-5原圖本輪視讀，明列type0 no more caches、4..31 reserved、level starts at1及幾何欄位；PDF SHA256 cd8c4e425eb748fae108d58bbe35e03d56496fe1ee84cf8736da6fca03a4ef48。最大葉沿PDF18原文。64／16是本庫預算，不是規範硬體上限。原件／圖／hash及原catalog205／341／342保存，不重編固定U1–1000原ID、不宣稱完成任何新U。

L1含括性維持既有顯示；沒有新證據支持把它當bug。AMD選葉、逐核親和性、全機快取域圖仍待驗；其他CPUID leaf的constructor例外隔離未納本批。

## 驗證

- 原公開decoder red01為4/9通過、5失敗；四個合法／type0是正對照，五失敗抓保留型別／level0與手工legacy投影。這是公開純函式控制，不是舊native constructor。新collector的16案例是共用正式邏輯的注入執行。
- target01 **306/308**，25新案例全過；既有兩個UnrecognizedGeometryKeepsRawEvidence案例抓到canonical提早拒解使驗機原始證據退化。原TRX／source freeze保留，新增歸檔該原服務後修正式處理順序，未改測試／斷言。兩輪間只有Services/CpuIdVerifyFacts.cs變更。
- fresh target02 **308/308**、0失敗／略過，25新展開案例／11方法全部通過。Release測試／CLI建置exit0，83／6 warnings、0errors；2767輸入及8DLL前後hash零漂移，README13不變，scanner／ledger120精確一致且帳冊未寫，HTML／diff0。測後HANDOFF與本MD另核，不重跑full。
- target02 TRX SHA256 7a73bda2ad4b6cc00c3d92c59ed304663916a11dc0692259a28e4613d12b25d5；target01 91d8b8fb1d053b14c7becd06e7f36e32c08d521ef9b7a9db79970a4f05c93e02；red 292e80a22cf305820252690328214557de114c14675b8fd90c9bbfd2290a4b67。證據在WORK/evidence/cpu-cache-card-evidence-*及WORK/next-defects/cpu-cache-card-evidence/v1。

copy腳本曾在更新XAML後因CRLF造成英文key的行尾匹配失敗；保留原失敗及腳本hash，續作以archive重算相同XAML並驗bytes、只對未寫的英文／文件完成精確替換。沒有降低whitespace／測試檢查；此工具失敗不是產品案例。CPU XAML原BOM保留。

作者單獨覆核最大葉／終止／異常與部分結果、舊API、寬幾何、實際constructor接線、驗機原始證據及英譯；沒有Agent、獨立審查、真CPUID／benchmark／像素／硬體矩陣認證。最新actual full仍R78915116/15129、13失敗；後續定向不當full。五README統計／生成器失敗按禁改保留；固定既知缺口205／341／342／354／469及R364blocked、DWPDdeferred不變。

Root單獨，Goal active無budget／原生預設壓縮；max／重連20政策非runtime認證。README與版本3.36不變，不release／tag，MAIN原dirty／untracked保留。九個資格檔精確交付以clean-delivery正式收據為準。

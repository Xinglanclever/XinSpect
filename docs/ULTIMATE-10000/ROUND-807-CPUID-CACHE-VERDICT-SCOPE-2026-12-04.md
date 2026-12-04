# R807 驗機快取的範圍與來源（2026-12-04）

CpuIdVerifyFacts 原先把最後一個 L3 描述元當成整包總量，並以局部 L2 與共享上界推個數，再乘全域 Windows 核心數。程式沒有核對親和性、封裝或共享域，同層多筆也會互相覆蓋。R-CPU-03 隨後把這組數值用於 L3 缺失／L2 整除驗機；缺 numeric 更會直接解參考 nullable 而丟例外。

正式 Collect 現在接入同一 ReadCacheVerificationFacts 路徑，保留每筆 L2／L3 的原始四暫存器、子葉、精確容量／集合數與共享 ID 上界；沿用原16子葉預算及R806寬幾何。未核實的 CpuL3Bytes／CpuL2TotalBytes 保持既有ID、numeric=null，明說整機總量未知，未把多筆相加或乘核心數。達預算、畸形型別／層級或讀錯都保留原因與先前部分觀察；沒取得某層也不等於全機零容量。

Windows 核心關係計數獨立於快取成敗，標 Derived／GetLogicalProcessorInformationEx，不再冒稱 CPUID／Native。混合架構缺葉或讀錯是 null，與成功讀到位0分開。未新增 CPUID 葉種類、Windows API、親和性操作或硬體寫入；既有非x86提早返回不變。

R-CPU-03 保留原ID與四項依賴，改回 Unread／Neutral並保留證據。舊scalar資料沒有完整域圖與特定型號預期，因此提供正常數字也不足以判定改標、異常或相符。本批有意撤除沒有物理依據的整除／L3=0裁決，並非完成了新的拓撲驗證器。五個既有合成案例保留原輸入，改按此定義檢查Unread。英文標題、理由與採集模板同步；沒有像素認證。

## 來源與本庫對照

Intel319433-063（封面November2026）Table1-3，PDF19／印刷1-5原圖本輪視讀。EAX25:14是共享快取之addressable logical-processor IDs上界，不能拿全域核心數與它推實際快取個數。R806 exact-byte PDF SHA256為 cd8c4e425eb748fae108d58bbe35e03d56496fe1ee84cf8736da6fca03a4ef48。

MicrosoftDocs官方sdk-api原始碼的GLPIEx（2023-02-27）區分core/cache/package/group關係；CACHE_RELATIONSHIP（2018-12-05）記錄CacheSize與group affinity。兩raw下載皆curl exit0／明確HTTP200，原Learn兩次TLS35／HTTP000失敗保留。2018頁面不是現行完整ABI認證，本批未新增ABI解碼。web.run無可用reference ID／內容，證據是已存原件與hash，不使用虛構網頁引用。

| 固定ordinal／原ID | 需求與處置 |
|---|---|
| 205／U10-CP-0205 | leaf4逐欄含共享域；本批只保留局部原始描述元與正確範圍 |
| 341／U10-MM-0036 | 容量／行大小／關聯彙總；不把未知整機量填成正常數字 |
| 342／U10-MM-0037 | 逐核共享域圖；仍未建立，不計完成 |

原catalog commit d90ca6b51ea036340644f82b9e7c73a4f7d1bdb5的三列與差異存catalog-comparison.json，原ID／ordinal不重編。本批新增U完成宣稱0，全段去重驗收完成／待驗／gap／blocked總數仍未核。

## 驗證

- 舊公開VerifyEngine／VerifyRules red01為0/15：4個null觸發Nullable例外，其餘11個得到Match或Conflict。沒有為此執行舊private native-only TryCaches，也未把新注入reader測試冒稱舊原生控制。
- 單次target01 **268/268**，0失敗／略過。31個新增展開案例／12方法全部通過；涵蓋缺numeric、非法與合法scalar、同層多描述元、raw保留、2^32集合／2^64容量、缺葉、16預算未終止、讀取部分失敗、核心來源與hybrid缺值。含既有規則、驗機聚合、cache／延遲消費端、英文及來源／scanner守門。
- Release測試／CLI建置exit0，83／6 warnings、0errors；2757輸入及8DLL hash前後無漂移。README13不變，scanner／ledger120精確身份一致且帳冊未改，HTML／diff checks0。測後只有HANDOFF收口段與本MD另核，不為文件再跑full。
- target TRX SHA256：4f437b8e020cbcd515d70584c96138b124b00ea945d86e191cccff966de8b3f6。red TRX SHA256：bcb0807763b5327ca30dbe09470173f1fc534f64e994adf5bc1fb2d761ff6a43。原TRX、logs、freeze、source原件及官方下載收據保留在WORK/evidence與WORK/next-defects/cpuid-cache-verdict-scope/v1。

作者單獨覆核Collect接線、範圍、來源、精確算式、部分失敗與規則證據鏈。依使用者禁止Agent指示，沒有獨立審查或額外writer。沒有實機／逐核／AMD選葉／Windows ABI矩陣認證。Latency原最大葉守門、其他64子葉reader的預算終止及CPU卡片L1含括性仍待核；這不是全部快取偵測已完成。

最新actual full仍R789的15116/15129、13失敗；後續定向不替代full，五個README統計／生成器失敗依禁改保留。ordinal354／469、R364blocked與DWPDdeferred不變。Root單獨、Goalactive/no-budget/native-default-compaction；README／版本3.36不變，不release／tag，MAIN原dirty／untracked保留。九檔精確交付以clean-delivery正式收據為準。

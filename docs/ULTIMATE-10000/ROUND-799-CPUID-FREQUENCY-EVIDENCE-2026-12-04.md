# R799 CPUID頻率的欄位寬度、量別與獨立缺值（2026-12-04）

原DecodeFreq16把三個32-bit暫存器整值直接印成MHz，EAX為0就抹除其他欄；DecodeFreq15由晶振及比值算TSC卻列在標稱核心頻率下，微小正數可印成0.0MHz。生產建構式只要支援0x16便完全不讀0x15，兩個不同量因此相互遮蔽。

現在0x16只取各欄15:0，基準／最大／匯流排各自保留，零獨立視為未提供。0x15顯示TSC量別、回報晶振與分子／分母，缺任一必要值不計算，不從型號、100MHz或0x16猜補；小值採可表示Hz與G6。0x16明說宣告，TSC明說非核心／BCLK實測；兩葉各自受最大基本葉守門、各讀一次並分列。實際CPU摘要保留換行、換行寬度與既有ProductTextConverter，英文投影保留所有數值與量別。公開decoder簽章不變，沒有MSR、校準、親和性或新壓力工作負載。

## 原始定義與驗證範圍

依實際下載的Intel Architecture Instruction Set Extensions and Future Features Programming Reference、319433-063，Table1-3／印刷頁1-22／PDF第36頁：0x15列TSC與crystal的比例、兩種clock可不同；0x16列低16位、零值不支援及資訊不反映實際值。原PDF SHA-256為cd8c4e425eb748fae108d58bbe35e03d56496fe1ee84cf8736da6fca03a4ef48；原檔、整頁PNG／文字及spec-qualification存於work/u10000-20261201-night/next-defects/cpuid-frequency-evidence/v1/。原intake的Table1-2／頁1-14定位有誤，後補明確更正為實讀Table1-3／頁1-22，未回寫原intake或保留無法解析的web引用標記。

原產品公開decoder14例實跑5通過／9語義失敗，0略過；對照包括普通有效值與缺比值原本正確的分支，保留高位反例、小正Hz與TSC量別失敗。新增的六個注入選葉／組合案例驗有效葉界線、兩個量分列及英文產品投影；它們不是舊建構式的真硬體實驗。

target01測試／CLI Release建置exit0、83／6 warnings、0 errors；集中 **294/295**，20個新增展開案例全部通過，唯一失敗是scanner指出ReadFrequencyText的缺葉提示分支未記入帳冊。原TRX保留：442d1901d5a6daa1580b7277294c4c05d6fe485c8a8990e0d52354ba12cfa91b。2,734凍結輸入與8DLL當輪零漂移；該輪因測試非零而未繼續HTML／diff，沒有把未跑步驟列成通過。

## Scanner精確補帳與收尾

新增指紋80a8a128beac7a87bd618ffb099db90de2a7a51335c32959f493328fff0be603僅命中maxLeaf<0x15時固定的「葉位未提供」文字，不產生零MHz或成功量測。生產委派確實調用X86Base.CpuId(leaf,0)，已支援葉分列真暫存器解碼；缺葉例驗證不調用讀取委派。具體by-design理由入帳，119原列的metadata／順序完全保留，無移除；總帳119→120。沒有改scanner規則、來源程式或測試斷言來避開命中。

僅帳冊更新後，使用相同產物close01實跑 **14/14 scanner守門**，0失敗／略過，HTML與diff checks0；8DLL與target01相同，2,734輸入零漂移，兩輪之間只有ledger bytes不同。close TRX：e0dbcf63340b95f2b83c5210c80bdb793d677562cd7ebb82126faa3100b6cb24。原295輪、close14輪分開，不相加／改名為新full。測後HANDOFF與本輪MD另核，原source freeze及失敗TRX不覆寫。

固定catalog d90ca6b51ea036340644f82b9e7c73a4f7d1bdb5、U1–1000原ordinal／ID不變。本批新增U完成宣稱0；全段去重已完成／待驗／來源缺口／阻擋數未逐項核，不用9個新方法／20案例或R799當完成率。快取單描述元與全域核心乘算的範圍疑點仍另待核實。ordinal354 reserved、ordinal469完整原生速率證據、R364 blocked及DWPD deferred保留原狀。

最新full仍R78915,116/15,129、13失敗；R790/R791集中修復不替代full，5 README統計／生成器失敗依禁改README保留。無硬體頻率準確性、虛擬化、逐核、像素或平台矩陣認證。Root單獨，禁止Agent／並行writer；Goal active無budget、原生預設壓縮。13 README名檔／來源3.36未改，不release／tag，主目錄dirty／untracked保留，只精確交付本批資格檔。

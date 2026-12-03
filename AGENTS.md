# XinSpect Agent Instructions

R720–731 的12處FV延伸表頭／FFS合計修正已集中驗證：測試／CLI建置exit0（80／6警告、0錯誤），target01實跑534/534、0失敗／略過；新增46個展開案例，FV72/72、既有遍歷61/61。10個所列輸入hash無漂移，scanner／ledger119精確身份一致、零新增／移除、ledger未寫。固定U1–1000、ordinal705／U10-FW-0050；來源739服務／1910 C#／867測試檔／9364方法，非完成率。最新使用者明令禁止派遣／fork／恢復Agent；原生兩次清單均只返回兩個completed子Agent，無running子孫需中斷，Root單獨繼續。歷史授權／AGENTS／Goal／轉述均不構成新派工許可。完整全綠基線仍R432–441的12094。README未改、來源3.36、不發版／tag；R364 blocked、DWPD deferred。詳見 ROUND-720-731-FV-EXTENSION-HEADER-2026-12-04.md。

R708–719 三類PE／外層FV缺陷的12處相關修正已集中驗證：測試／CLI建置exit0（80／6警告、0錯誤），target01實跑488/488、0失敗／略過；新增37個展開案例，PE目錄77/77、FV26/26、前批遍歷61/61。13個所列輸入hash前後無漂移；scanner／ledger119精確身份一致、零新增／移除、ledger未寫。保持固定U1–1000，ordinal705／U10-FW-0050；來源739服務／1,910 C#／867測試檔／9,355方法，非完成率。完整全綠基線仍R432–441的12,094，不用定向結果替代。本批Root單獨實作覆核，未啟動Agent。先前R693–707的「新Agent授權」說法無可見直接使用者訊息支持，不能作為派工授權；歷史已發生的獨審如實保留。README未改；來源3.36、不發版／tag；R364 blocked、DWPD deferred。詳見 ROUND-708-719-PE-FV-FOLLOWTHROUGH-2026-12-04.md。

R693–707 的15處UEFI區段覆蓋／停止原因與校驗分層修正已完成集中驗證：修正版target02測試／CLI建置exit0（80／6警告、0錯誤），451/451、0失敗／略過，新fixture61/61。19個所列輸入前後hash零漂移；scanner／ledger119精確身份一致、零新增／移除、ledger未寫。target01的439/439保留為前版結果；只讀獨審兩個P2已由Root核實修正，末次九檔hash與target02一致，獨審未執行測試。來源AST739服務／1,910 C#／867測試檔／9,349方法；完整全綠基線仍R432–441實跑12,094，非本批full。固定範圍U1–1000，U10-FW-0050。2026-12-04最新使用者明確允許按需Agent、max思考並保留原模型，覆蓋歷史禁止Agent規則。來源3.36，不發版／tag；R364 blocked、DWPD暫緩。詳見 ROUND-693-707-UEFI-TRAVERSAL-COVERAGE-BATCH-2026-12-04.md。

R682–692 的11處PE宣告目錄／RVA視窗與驅動錯誤狀態修正已完成集中驗證：測試／CLI建置exit0（80／6警告、0錯誤），target01實跑385/385、0失敗／略過；新fixture51/51、既有UefiFv15/15及PE32消費端12/12通過。14個所列輸入前後hash零漂移；scanner／ledger119精確身份一致、零新增／移除、ledger未寫。來源AST739服務／1,909 C#／866測試檔／9,333方法；完整全綠基線仍R432–441實跑12,094，非本批full。使用者禁止啟動Agent，Root單獨覆核及實作，未作獨立審查。來源3.36，不發版／tag；R364 blocked、DWPD暫緩。詳見 ROUND-682-692-PE-DIRECTORY-BOUNDS-BATCH-2026-12-03.md。

R672–681 的10處UEFI一般／延伸區段子表頭與PE32內容範圍修正已完成集中驗證：測試／CLI建置exit0（80／6警告、0錯誤），target01實跑339/339、0失敗／略過；新fixture78/78、既有UefiFv15/15及PE32消費端12/12通過。13個所列輸入前後hash零漂移；scanner／ledger119精確身份一致、零新增／移除、ledger未寫。來源AST739服務／1,908 C#／865測試檔／9,316方法；完整全綠基線仍R432–441實跑12,094，非本批full。使用者禁止啟動Agent，Root單獨覆核及實作，未作獨立審查。來源3.36，不發版／tag；R364 blocked、DWPD暫緩。詳見 ROUND-672-681-UEFI-SECTION-SHAPE-BATCH-2026-12-03.md。

R660–671 的12處公開PCI decoder偏移／UEFI長度範圍修正已完成集中驗證：測試／CLI建置exit0（80／6警告、0錯誤），target01實跑1,037/1,037、0失敗／略過；新fixture37/37、既有UefiFvTests15/15通過。13個所列輸入前後hash零漂移；scanner／ledger119精確身份一致、零新增／移除、ledger未寫。來源AST739服務／1,907 C#／864測試檔／9,304方法；完整全綠基線仍R432–441實跑12,094，非本批full。使用者禁止啟動Agent，Root單獨覆核及實作，未作獨立審查。來源3.36，不發版／tag；R364 blocked、DWPD暫緩。詳見 ROUND-660-671-DECODER-OFFSET-BATCH-2026-12-03.md。

R649–659 的11處PCI能力覆蓋／NVMe電源有效域與比較語意修正已完成集中驗證：測試／CLI建置exit0（80／6警告、0錯誤），target01實跑1,135/1,135、0失敗／略過；新增fixture55/55、原identity32/32與NVMe頁WPF樣板1/1通過。19個所列輸入前後hash零漂移；scanner／ledger119精確身份一致、零新增／移除、ledger未寫。來源AST739服務／1,906 C#／863測試檔／9,297方法；完整全綠基線仍R432–441實跑12,094，非本批full。使用者禁止啟動Agent，Root單獨覆核及實作，未作獨立審查。來源3.36，不發版／tag；R364 blocked、DWPD暫緩。詳見 ROUND-649-659-PCI-POWER-MEANING-BATCH-2026-12-03.md。

R635–648 的14處NVMe計數完整性／消費端精度與ATA轉速／錯誤紀錄投影修正已完成集中驗證：測試／CLI建置exit0（80／6警告、0錯誤），target01實跑605/605、close01來源／公開文件／scanner守門66/66，均0失敗／略過；三個新增fixture38＋14＋11＝63/63。兩輪各21個所列輸入hash零漂移；scanner／ledger均119個精確身份、零新增／移除，ledger未寫。來源AST739服務／1,905 C#／862測試檔／9,274方法；最近一次完整全綠基線仍R432–441實跑12,094，並非本批full。來源3.36，不發版／tag；R364 blocked、DWPD暫緩。詳見 ROUND-635-648-NVME-COUNTER-LOG-BATCH-2026-12-02.md。

R623–634 的12處NVMe Identify容量／MDTS與spare有效域／缺值投影修正已完成集中回歸：測試／CLI建置exit0（80／6警告、0錯誤），target01實跑522/522、0失敗／略過，新兩類15＋29＝44/44通過。15個所列輸入前後hash零漂移；scanner／ledger119個精確身份一致、零新增／移除，ledger未寫。來源AST 739服務／1,902 C#／859測試檔／9,254方法；完整全綠基線仍R432–441實跑12,094。原生IOCTL／WPF／硬體矩陣未跑；來源3.36，不發版／tag，R364 blocked、DWPD暫緩。詳見 ROUND-623-634-NVME-IDENTIFY-SPARE-BATCH-2026-12-02.md。

R607–622 的16處NVMe磨損／時間線狀態與PCIe有效性／錯誤來源修正已完成集中回歸：測試／CLI建置exit0（80／6警告、0錯誤），target01實跑752/752、0失敗／略過，新兩類27＋47＝74/74通過。17個所列輸入前後hash零漂移；scanner／ledger119個精確身份一致、零新增／移除，ledger未寫。來源AST 739服務／1,900 C#／857測試檔／9,241方法；完整全綠基線仍R432–441實跑12,094。原生IOCTL／WPF／硬體矩陣未跑；來源3.36，不發版／tag，R364 blocked、DWPD暫緩。詳見 ROUND-607-622-PCIE-NVME-FOLLOWTHROUGH-BATCH-2026-12-02.md。

R591–606 的16處ATA容量／磁區／能力位與NVMe逐欄狀態修正已完成集中回歸：測試／CLI建置exit0（80／6警告、0錯誤），target01實跑597/597、0失敗／略過，兩新類43＋16＝59/59通過。20個所列輸入前後hash零漂移；scanner／ledger119個精確身份一致、零新增／移除，ledger未寫。原生IOCTL／WPF／硬體矩陣未跑，wear與timeline兩正式消費者另批跟進。來源AST 739服務／1,898 C#／855測試檔／9,209方法；完整全綠基線仍R432–441實跑12,094。來源3.36，不發版／tag；R364 blocked、DWPD暫緩。詳見 ROUND-591-606-SMART-GEOMETRY-STATE-BATCH-2026-12-02.md。

R581–590 的10處季節／分群樣本形狀與抖動摘要有效性修正已完成集中回歸：測試／CLI建置exit0（80／6警告、0錯誤），target01實跑281項、280通過／1個舊ledger失敗、0略過，新增三類15＋19＋31＝65/65通過。16個所列輸入前後hash零漂移；按實際export只刷新Season／Pattern／Jitter三個既有body指紋，保留pending-review及所有metadata／順序，ledger119不變、無新方法規則。原始失敗保留，必要收尾另記。來源AST 739服務／1,896 C#／853測試檔／9,194方法；完整全綠基線仍R432–441實跑12,094。來源3.36，不發版／tag；R364 blocked、DWPD暫緩。詳見 ROUND-581-590-SAMPLE-SHAPE-BATCH-2026-12-02.md。

R569–580 的12處知識／圖表提供者及遙測分位數修正已完成集中回歸：測試／CLI建置exit0（80／6警告、0錯誤），target01實跑540項、539通過／1個舊ledger失敗、0略過，新增三類49＋60＋50＝159/159通過。15個所列輸入前後hash零漂移；按實際export精確移除Knowledge／Corpus／Theme／Zoom四舊身份，ledger123→119、零新增，其餘metadata／順序與13個by-design不變。原始失敗保留，必要收尾另記。來源AST 739服務／1,893 C#／850測試檔／9,168方法；完整全綠基線仍R432–441實跑12,094。來源3.36，不發版／tag；R364 blocked、DWPD暫緩。詳見 ROUND-569-580-GOVERNANCE-VIZ-BATCH-2026-12-02.md。

R555–568 的14處提供者結果、GPU盤點與記憶體設定速率修正已完成集中回歸：測試／CLI建置exit0，target01實跑378項、377通過／1個舊ledger失敗、0略過，新三類52＋63＋15＝130/130通過。18個所列輸入前後hash零漂移；按實際export移除CfgMigrate／I18n兩舊身份，並只更新MemBandwidth既有安全catch的body指紋、保留pending-review與metadata，ledger125→123、無新member/rule。原始失敗保留，必要收尾另記。來源739服務／1,890 C#／847測試檔／9,136方法；完整全綠基線仍R432–441實跑12,094。來源3.36，不發版／tag；R364 blocked、DWPD暫緩。詳見 ROUND-555-568-PROVIDER-RATE-BATCH-2026-12-02.md。

R539–554 的16處EDID CTA解碼與呈現修正已完成集中驗證：測試／CLI建置exit0，target01實跑351/351、0失敗／略過，兩類新案75＋46＝121/121。14個所列輸入前後hash零漂移，scanner／ledger125個精確身份一致，零新增／移除、ledger未寫。來源739服務／1,887 C#／844測試檔／9,105方法；完整全綠基線仍R432–441實跑12,094。本批只補必要收尾、不重跑full。來源3.36，不發版／tag；R364 blocked、DWPD暫緩。詳見 ROUND-539-554-EDID-CTA-BATCH-2026-12-02.md。

R528–538 的11處SMBIOS記憶體母集合、插槽／OEM完整性與處理器UI來源修正已完成集中驗證：測試／CLI建置exit0，target01實跑708/708、0失敗／略過，三類新案42＋37＋12＝91/91。17個所列輸入前後hash零漂移，scanner／ledger125個精確身份一致，零新增／移除、ledger未寫。來源739服務／1,885 C#／842測試檔／9,070方法；完整全綠基線仍R432–441實跑12,094。本批只補必要收尾、不重跑full。來源3.36，不發版／tag；R364 blocked、DWPD暫緩。詳見 ROUND-528-538-SMBIOS-POPULATION-UI-BATCH-2026-12-02.md。

R517–527 的11處SMBIOS欄位比對、處理器／快取與機箱／TPM格式修正已完成集中驗證：測試／CLI建置exit0，target01實跑519/519、0失敗／略過，三類新案24＋12＋24＝60/60。19個所列輸入前後hash零漂移，scanner／ledger125個精確身份一致，零新增／移除、ledger未寫。來源739服務／1,882 C#／839測試檔／9,035方法；完整全綠基線仍R432–441實跑12,094。本批只補必要收尾、不重跑full。來源3.36，不發版／tag；R364 blocked、DWPD暫緩。詳見 ROUND-517-527-SMBIOS-CROSS-FORMAT-BATCH-2026-12-02.md。

R507–516 的10處SMBIOS Type45大小／關聯／盤點、結構政策及Type39／41短資料修正已完成集中驗證：測試／CLI建置exit0，target01實跑286/286、0失敗／略過，三類新案32＋9＋19＝60/60。18個所列輸入前後hash零漂移，scanner／ledger125個精確身份完全一致，零新增／移除、ledger未寫。來源739服務／1,879 C#／836測試檔／9,008方法；完整全綠基線仍R432–441的12,094。本批只補必要收尾守門、不重跑full。來源3.36，不發版／tag；R364 blocked、DWPD暫緩。詳見 ROUND-507-516-SMBIOS-POLICY-BATCH-2026-12-02.md。

R497–506 的10處USB請求／速度級別／缺值摘要及SMBIOS Type17序號計數修正已完成集中驗證：測試／CLI建置exit0，target01實跑347/347、0失敗／略過，含USB新25與Type17新20案。18個所列輸入前後hash零漂移；scanner／ledger身份125完全一致，零新增／移除。來源739服務／1,876 C#／833測試檔／8,985方法；完整全綠基線仍R432–441的12,094。本批只補必要收尾守門，不重跑full。來源3.36，不發版／tag；R364 blocked、DWPD暫緩。詳見 ROUND-497-506-USB-SERIAL-TRUTH-BATCH-2026-12-02.md。

R483–496 的14處AER來源／NVMe身份及發布／SMBIOS Type19範圍修正已完成集中驗證：target01測試／CLI建置exit0，335項334通過／1個Type19新測試hex常數失敗、0略過；只按獨立算式補正測試後，close01重建測試exit0、Type19與來源／公開文件／scanner守門68/68通過。原失敗保留，不將兩輪合併冒充全套全綠。18個所列輸入各輪前後hash零漂移，scanner／ledger身份125完全一致。來源739服務／1,874 C#／831測試檔／8,959方法；完整全綠基線仍R432–441的12,094。版本3.36，不發版／tag；R364 blocked、DWPD暫緩。詳見 ROUND-483-496-SOURCE-IDENTITY-RANGE-BATCH-2026-12-02.md。

R471–482 的12處TPM回應／日誌／有限重放修正已完成集中驗證：target01編譯遇新測試缺System.IO的兩個CS0246，尚未執行測試；只補引用後target02測試／CLI建置exit0、實跑516/516、0失敗／略過，新增三包共187個展開案例均通過。28個所列輸入前後hash零漂移，scanner／ledger身份均125、零新增／移除。完整全綠基線仍為R432–441實跑12,094；本批不重跑full；close01沿用相同產物，來源／公開文件／scanner守門43/43通過。來源AST 739服務／1,871 C#／828測試檔／8,921方法，版本3.36，不發版／tag；R364 blocked、DWPD暫緩。詳見 ROUND-471-482-TPM-FORMAT-REPLAY-BATCH-2026-12-02.md。

R456–470 的15處 ACPI 格式／缺值投影修正已完成：測試／CLI建置exit0；target01實跑645項，644通過／1個DMAR新測試JSON預期失敗、0略過。按既有省略契約修正測試後，close01重建測試並實跑158/158、0失敗／略過，生產碼未因此改動。原始失敗保留，兩輪不合併冒充完整全綠。31個所列輸入各輪前後hash零漂移；scanner／ledger身份均125、零新增／移除。來源AST 739服務／1,864 C#／821測試檔／8,835方法；完整全綠基線仍為R432–441實跑12,094。依使用者政策只作必要收尾、不重跑full。來源3.36，不發版／tag；R364 blocked、DWPD暫緩。詳見 ROUND-456-470-ACPI-FORMAT-BATCH-2026-12-02.md。

R442–455 的14處格式／單位／來源身份修正已整合：測試／CLI建置均exit0，集中target01實跑448/448、0失敗／略過，29個所列輸入前後hash零漂移。四份新類101/101，加上NTFS新增4與CXL新增31，共136個新增展開案例通過；不是136個獨立缺陷。scanner身份與ledger完全一致，維持125、零新增／移除。來源AST 739服務／1,862 C#／819測試檔／8,781方法；完整基線仍為R432–441實跑12,094，不以定向推算。文件細節已修，按使用者政策只作必要收尾，不重跑full。來源3.36，不發版／tag；R364 blocked、DWPD暫緩。詳見 ROUND-442-455-FORMAT-IDENTITY-BATCH-2026-12-02.md。

R432–441 reader 批次已整合十個修正位置，靜態獨審 PASS；測試／CLI 建置 exit0，target01 實跑 1,065 項、1,064 通過／1 個舊 ledger 失敗、0 略過，新增三類測試實際 20＋42＋32＝94/94 通過。按實際 export 精確移除 GPU 與 Timer 兩個 zero-on-error 身份，ledger 127→125、零新增，其餘 metadata／順序保留。full01 已實跑 12,094/12,094、0 失敗／略過；已記錄輸入前後 SHA-256 零漂移，完整基線按此更新。full01 沿用 target01 已建置產物；最終基線／文件已由 close01 重建測試與 CLI（exit0），來源／scanner／公開文件守門 57/57、0 失敗／略過；兩輪實證分帳，不再重跑全套。來源 AST 739 服務／1,858 C#／815 測試檔／8,719 方法，不是執行期案例或完成率。版本 3.36，不發版／tag；R364 blocked、DWPD 暫緩。 詳見 docs/ULTIMATE-10000/ROUND-432-441-READER-BOUNDS-BATCH-2026-12-02.md。

R415–431 批次 target01：測試／CLI 建置 exit0；實跑 689 項，687 通過、2 失敗、0 略過，功能回歸未見失敗。兩項為舊 scanner ledger 與來源 EOF 清理後的附錄 H 行數，已按實際 export 精確移除 15 舊身份（142→127、零新增、其餘 metadata／順序保留），文件同步後 close01 同範圍 689/689 通過、0 失敗／略過；不重跑逐摘要全套。來源 AST 為 739 服務／1,855 C#／812 測試檔／8,679 方法，非執行期案例數。詳見 `docs/ULTIMATE-10000/ROUND-415-431-SUMMARY-BATCH-2026-12-02.md`。不把摘要修正當成完整匯出／離線功能完成。


## 使用者更新：批次推進與測試頻率（2026-12-02）

使用者明確要求加速、放寬測試頻率，約累積 10–20 項相關修改再集中測試。此指示優先於下方歷史逐 producer 全套／兩次 postdocs 流程。接續工作按批次建置與定向回歸，修正實際失敗後做一次批次收尾檢查；只有風險、變更範圍或失敗需要時才擴大，不為微小文件收口重跑全套。保留原始失敗，不降低斷言、不將未跑案例記為通過；安全閘門、公開 API 與來源真實性要求維持。Root 負責 live 修改、執行與精確 Git 提交，代理在各自 WORK 候選／覆核範圍協作；來源仍 3.36，不發版或 tag。

R405–414 十項修正已完成批次驗證：target01 為 987/988，舊 ledger 對帳修正後 full01 實跑 11,954 項、11,953 通過／1 個 TrackedSources 守門失敗、0 略過；該失敗只因七份新測試尚未 stage。補入 Git 追蹤後 close01 的追蹤／scanner／公開文件守門 33/33 通過，兩個已知失敗均已關閉，原輸出保留。不把不同回合加成一次全綠；最近一次全綠 full 基線仍為 R404 的 11,570。依新政策不為 stage 整理再重跑八分鐘全套。 詳見 `docs/ULTIMATE-10000/ROUND-405-414-TRUTH-BATCH-2026-12-02.md`。

## R404 歷史入口（2026-12-01）

先讀 docs/ULTIMATE-10000/HANDOFF-2026-12-01.md 及 docs/ULTIMATE-10000/ROUND-404-EXPORT-VERIFY-2026-12-01.md。R404（EV-012）修正缺schema結果提供者卻被說成已執行schema檢查失敗的摘要。省略或明確null委派為NotSupported／Unknown trust／null numeric，明列本次未執行；supplied true保留Present／numeric1、改為Reported；false保留Unknown並直接給null numeric，不再依靠HardwareFact修復數字。提供者只調用一次，default非nullable tuple是真false，不是缺provider或null結果。直接明確拒權為InsufficientPrivilege，其他錯誤／wrapper／cancel為ReadError。verify-full01完整實跑11,570/11,570、0失敗／略過，測試／CLI建置exit0，2,581輸入及8 DLL前後SHA-256零漂移。原API負控40案10通過／30預期失敗；正控40/40、前置656/656。負控首斷言為缺provider／specific loader NotSupported→Unknown 3、直接拒權InsufficientPrivilege→ReadError 6、true Reported→Measured 2、false Value缺提供者回報4、Source缺提供者11、既有模型修復警示4；30失敗不是30個獨立缺陷，未走到的後續斷言不算驗證。scanner／ledger由153精確移除VerifyFact唯一舊指紋至152，零新增、其餘metadata／順序不變，fresh guard1/1。 只改VerifyFact，保留公開非nullable (bool SchemaValid,string? Error) tuple delegate、Collect十鍵與其他九個producer，含Age與CrashReport。true numeric1只是既有布林指示，不是檔數、bytes、百分比或完整覆蓋率。false維持非空失敗文字與具體原因，缺診斷顯示未提供診斷；true附診斷仍接受，不新增跨欄政策。來源明示呼叫端提供者回報；驗證對象、schema版本、方法及來源更新時間未驗證，MeasuredAtUtc只是投影時間。本摘要不重讀或驗證bundle，不代表內容正確、獨立認證或完整schema CLI。原false早已由HardwareFact正規化為null、保持Unknown且snapshot有效，singleton CLI原本allPresent=false／exit2；不宣稱修好舊numeric0洩漏、snapshot拒絕、false exit0或缺provider假成功。拒權只看直接型別／code／exact HRESULT，不解析Message或遍歷inner，固定caught-error原因不洩漏path／stack／私密標記；呼叫端Error仍是自由診斷，不宣稱全域遮蔽或長度上限。同步delegate仍可阻塞，未新增I/O、重試、硬取消或cleanup保證。保留真實snapshot Load／verify_snapshot、AuditVerifier／verify-audit、EvidencePackBuilder、HtmlReport與ReportExportChain驗證入口，它們沒有自動成為VerifyProbe；strict snapshot／schema、真實scope freshness／快照保存政策及Semver均保留。specific managed LoadExportUx與注入離線CLI只支持各自鏈路，不是完整executable collector、桌面或原生矩陣驗收。 fresh verify-postdocs01 已實跑 656/656、0 失敗／略過；測試／CLI 建置 exit0，2,582 項輸入及8 DLL前後SHA-256零漂移。TRX為2026-12-02T03:12:40.7141285+08:00至2026-12-02T03:13:30.4696777+08:00；證據見 evidence/verify-postdocs01/。此後補 gate 與verify-full01分帳，不改寫full freeze；最終收口文字仍須另由fresh verify-postdocs02驗證，不能預填通過。 R364仍blocked、DWPD暫緩。來源3.36，不發版／tag；只精確提交推送已驗任務檔，後續候選另批。

## R403 歷史入口（2026-12-01）

先讀 docs/ULTIMATE-10000/HANDOFF-2026-12-01.md 及 docs/ULTIMATE-10000/ROUND-403-EXPORT-AGE-2026-12-01.md。R403（UX-002）移除缺年齡摘要提供者卻以固定零分鐘發布Present／Measured的預設。省略或明確null委派為NotSupported／Unknown trust／null numeric；supplied null仍ReadError。提供者finite非負分鐘與兩個IsLive旗標均保留Present／Reported；真正零、negative zero及false有效。負數／NaN／正負Infinity為ReadError；直接明確拒權為InsufficientPrivilege，其他錯誤／wrapper／cancel為ReadError。age-full01完整實跑11,530/11,530、0失敗／略過，測試／CLI建置exit0，2,579輸入及8 DLL前後SHA-256零漂移。原API負控57案16通過／41預期失敗；正控57/57、前置577/577。負控首斷言為availability 13、Unit 17、Trust 9與離線exit 2；Unit先失敗不能證成其後拒權／ReadError分類斷言，失敗案例不等於獨立缺陷數。scanner／ledger由154精確移除AgeFact唯一舊指紋至153，零新增、其餘metadata／順序不變，fresh guard1/1。 只改AgeFact，保留公開nullable (double AgeMinutes,bool IsLive)? delegate、Collect十鍵與其他九個producer，含R400 CrashReport。分鐘為原成功輸出的既有單位，不可用輸出亦明確保留；成功是呼叫端摘要Reported，不是本工具已獨立量測或驗證freshness。來源身份、範圍、取得／來源更新時間、age方法、clock basis及live旗標真實性均未驗證；MeasuredAtUtc只是投影時間。false不等於快照／快取或異常；positive age＋true也不新增一致性政策。0.#僅顯示格式、numeric保留finite scalar；不做clamp／年齡上限／時戳相減或捏造zero。保留SensorFrame／SensorService／SensorPanel及MemoryController真實scope freshness與SnapshotAgeLabel保存政策；它們不定義全facts的AgeFact摘要，未新增provider、每頁徽章、硬取消或來源新鮮度認證。拒權分類只看直接例外型別／code／exact HRESULT，不遍歷inner、不解析Message或洩漏私密內容。specific managed LoadExportUx與注入離線CLI只支持各自鏈路，不是完整executable collector、桌面或原生矩陣驗收。Semver保持AppInfo.Version既有loaded compilemetadata、3.36／3.36.0.0與政策宣告；不另驗remote最新或release。 fresh age-postdocs01 已實跑 577/577、0 失敗／略過；測試／CLI 建置 exit0，2,580 項輸入及8 DLL前後SHA-256零漂移。TRX為2026-12-02T01:22:00.2417076+08:00至2026-12-02T01:22:49.6111780+08:00；證據見 evidence/age-postdocs01/。此後補 gate 與age-full01分帳，不改寫full freeze；最終收口文字仍須另由fresh age-postdocs02驗證，不能預填通過。 R364仍blocked、DWPD暫緩。來源3.36，不發版／tag；只精確提交推送已驗任務檔，後續候選另批。

## R402 歷史入口（2026-12-01）

先讀 docs/ULTIMATE-10000/HANDOFF-2026-12-01.md 及 docs/ULTIMATE-10000/ROUND-402-GOVERNANCE-SEMVER-2026-12-01.md。R402（EG-006）以已載入本工具的AppInfo.Version編譯中繼資料取代舊2.80預設常數。省略或明確null委派使用同一managed reader；前兩個非空ASCII-digit文字段保留原格式。成功Present／Reported／null numeric；預設不可讀或形狀不支援為ReadError／Unknown信任，不回填0.0。供應tuple／null／例外維持既約，政策仍是宣告。semver-full01完整實跑11,473/11,473、0失敗／略過，測試／CLI建置exit0，2,577輸入及8 DLL前後SHA-256零漂移。原API負控21案16通過／5預期失敗；正控21/21、前置437/437。負控首失敗均為Contains的舊2.80文字與實測metadata 3.36不符，按default／Collect／publication／CLI分帳；舊值原本已snapshot-valid、Present、allPresent=true／exit0，不宣稱修復快照拒絕或exit-code缺陷。scanner／ledger由155精確移除SemverFact唯一舊指紋至154，零新增、其餘metadata／順序不變，fresh guard1/1。 保留公開nullable tuple delegate、Collect十鍵及其他九個producer，包括R401 Hygiene；保留AppInfo既有reader、專案3.36／3.36.0.0及真release／tracked-source守門。只讀process-cached loaded metadata，不是磁碟或遠端最新版、build／release時間或來源新鮮度證明；不是完整SemVer parser，也未比對Git／ABI／schema或驗證政策履行／相容性。供應字串含0.0／03／unknown照既約保留，所有numeric為null；denial／cancellation仍ReadError，不新增分類。預設metadata不可讀／malformed缺原公開fault-injection seam，執行期覆蓋仍有缺口。未執行真loader、原生collector、桌面或完整executable CLI；注入publication／離線CLI僅支持各自邏輯。 fresh semver-postdocs01 已實跑 437/437、0 失敗／略過；測試／CLI 建置 exit0，2,578 項輸入及8 DLL前後SHA-256零漂移。TRX為2026-12-01T23:00:40.9790049+08:00至2026-12-01T23:01:28.7925677+08:00；證據見 evidence/semver-postdocs01/。此後補 gate 與semver-full01分帳，不改寫full freeze；最終收口文字仍須另由fresh semver-postdocs02驗證，不能預填通過。 R364仍blocked、DWPD暫緩。來源3.36，不發版／tag；只精確提交推送已驗任務檔。R403 age摘要候選另批，不納本輪。

## R401 歷史入口（2026-12-01）

先讀 docs/ULTIMATE-10000/HANDOFF-2026-12-01.md 及 docs/ULTIMATE-10000/ROUND-401-GOVERNANCE-HYGIENE-2026-12-01.md。R401（EG-007）修正缺倉庫衛生提供者卻發布零檔案／守門已就位的假成功。省略或明確null委派為NotSupported／Unknown trust／null numeric；supplied delegate回傳null沿用ReadError。負計數為ReadError；有效非負計數與Gated=true／false均保留Present／Reported及真正零，拒權與一般失敗分開。hygiene-full01完整實跑11,452/11,452、0失敗／略過，測試／CLI建置exit0，2,575輸入及8 DLL前後SHA-256零漂移。原API負控54案13通過／41預期失敗；正控54/54、前置413/413。負控失敗按入口／首斷言分帳；error／supplied-null先敗Unit、valid先敗provider wording，不能全算availability／零／false缺陷。scanner／ledger由156精確移除HygieneFact唯一舊指紋至155，零新增、其餘metadata／順序不變，fresh guard1/1。 只改HygieneFact，保留公開nullable tuple delegate、Collect十鍵及其他九個producer；舊Gated=false原本就是有效Present，負計數原本也結構有效，不宣稱舊false或快照拒絕缺陷。摘要的倉庫身份、檔案範圍、忽略規則、守門涵義與來源更新時間未驗證，本次投影時間不代表來源新鮮度。保留Tools/release.ps1與TrackedSourcesTests的真實pre-push／追蹤來源守門；缺provider不表示專案沒有守門。未新增產品Git subprocess、repository discovery、檔案盤點、hook、清理、硬取消或原生矩陣驗收；注入publication／離線CLI證據不等於真loader／完整可執行collector或真實倉庫驗收。 fresh hygiene-postdocs01 已實跑 413/413、0 失敗／略過；測試／CLI 建置 exit0，2,576 項輸入及8 DLL前後SHA-256零漂移。TRX為2026-12-01T21:11:30.2798089+08:00至2026-12-01T21:12:16.9965953+08:00；證據見 evidence/hygiene-postdocs01/。此後補 gate 與hygiene-full01分帳，不改寫full freeze；最終收口文字仍須另由fresh hygiene-postdocs02驗證，不能預填通過。 R364仍blocked、DWPD暫緩。來源3.36，不發版／tag；只精確提交推送已驗任務檔，後續候選另批。

## R400 歷史入口（2026-12-01）

先讀 docs/ULTIMATE-10000/HANDOFF-2026-12-01.md 及 docs/ULTIMATE-10000/ROUND-400-CRASH-REPORT-2026-12-01.md。R400（UX-009）修正缺崩潰摘要提供者卻發布零次數／如實成功的假成功。省略或明確null委派為NotSupported／Unknown trust／null numeric；supplied delegate回傳null沿用ReadError。負次數為ReadError；有效非負且Honest=true保留Present／Reported與真正零，Honest=false（含零）採新Unknown政策，保留非空警示／次數文字與原因、null numeric。crashreport-full01完整實跑11,398/11,398、0失敗／略過，測試／CLI建置exit0，2,573輸入及8 DLL前後SHA-256零漂移。原API負控47案8通過／39預期失敗；正控47/47、前置345/345。scanner／ledger由157精確移除CrashReportFact唯一舊指紋至156，零新增、其餘metadata／順序不變，fresh guard1/1。 只改CrashReportFact，保留公開nullable tuple delegate、Collect十鍵及其他九個producer；舊false-Honest事實原本結構有效，不宣稱舊快照拒絕缺陷。只投影提供者回報，來源／期間／收集方法／跨啟動完整性未驗證，MeasuredAtUtc是投影時間。既有CrashLog.Write與例外處理器／測試exact bytes保留；Count在I/O前遞增，是本行程Write／例外回報調用數，可含已處理／非致命例外，不能當成功落地筆數、歷史或致命崩潰總數。未新增crash.log讀取／解析、下次啟動UI、硬取消或原生矩陣驗收；特定loader／離線注入CLI證據不等於完整可執行collector。 fresh crashreport-postdocs01 已實跑 345/345、0 失敗／略過；測試／CLI 建置 exit0，2,574 項輸入及8 DLL前後SHA-256零漂移。TRX為2026-12-01T19:53:48.8234468+08:00至2026-12-01T19:54:39.3671340+08:00；證據見 evidence/crashreport-postdocs01/。此後補 gate 與full01分帳，不改寫full01 freeze；最終收口文字仍須另由fresh crashreport-postdocs02驗證，不能預填通過。 hygiene的54宣告案例候選仍另批未整合；R364仍blocked、DWPD暫緩。來源3.36，不發版／tag；只精確提交推送已驗任務檔。

## R399 歷史入口（2026-12-01）

先讀 docs/ULTIMATE-10000/HANDOFF-2026-12-01.md 及 docs/ULTIMATE-10000/ROUND-399-VARSTORE-PROVIDER-2026-12-01.md。R399（FW-017）修正未提供VarStore採集器卻發布零計數／完整性通過的假成功。缺提供者為NotSupported，supplied null沿用ReadError；有效true零／正計數保留Present／Reported，false異常保留Unknown文字／原因及null numeric。負計數、拒權及一般讀取失敗分開；來源範圍、檢查方法與更新時間未驗證。varstore-full01完整實跑11,351/11,351、0失敗／略過，測試／CLI建置exit0，2,571輸入及8 DLL前後SHA-256零漂移。原API負控44案為10通過／34預期失敗；正控44/44、前置338/338。scanner／ledger由158精確移除VarStoreFact唯一舊指紋至157，零新增、其餘metadata及順序不變，fresh guard1/1。 只改VarStoreFact，保留公開API、16鍵與其他15個producer；未新增UEFI讀取／寫入、修復、解析往返或安全認證。舊false anomaly本已snapshot-valid，不能另算快照拒絕缺陷。特定loader及離線注入CLI測試不等於完整可執行CLI或原生硬體矩陣。 fresh varstore-postdocs01 已實跑 338/338、0 失敗／略過；測試／CLI 建置 exit0，2,572 項輸入及8 DLL前後SHA-256零漂移。TRX為2026-12-01T18:45:01.7796684+08:00至2026-12-01T18:45:45.9306928+08:00；證據見 evidence/varstore-postdocs01/。此後補 gate 與full01分帳，不改寫full01 freeze；最終收口文字另由fresh gate驗證。 來源3.36，不發版；R364仍blocked、DWPD暫緩。UX-009另有未整合候選，只精確提交推送已驗任務檔。

## R398 歷史入口（2026-12-01）

先讀 docs/ULTIMATE-10000/HANDOFF-2026-12-01.md 及 docs/ULTIMATE-10000/ROUND-398-BATTERY-OBSERVATION-2026-12-01.md。R398（TU-006）保留 Win32_Battery.EstimatedChargeRemaining 的唯讀首筆電量，單次 0–100% 回報為 Reported／Unknown／null numeric，不再捏造零分鐘放電成功。成功空列舉只支持查詢範圍的 NotApplicable；缺樣本、非法值、主拒權與清理錯誤分開。兩秒單調鐘預算為協作式，沒有硬取消或完整曲線。battery-full01 完整實跑 11,307/11,307、0 失敗／略過，測試／CLI 建置 exit0，2,569 項輸入與 8 DLL 前後 SHA-256 零漂移。原 API 負控30案為6通過／24預期失敗，正控65/65，前置312/312。scanner／ledger由159精確移除ReadBattery唯一舊指紋至158，其餘metadata不變，fresh guard1/1。 battery-runtime02 單機唯讀 smoke 的 default BatteryFact 回報查詢範圍 NotApplicable／null numeric，Create／ToJson 十欄保留、零拒絕；另一次相同 Win32_Battery provider 查詢亦為可見空列舉。這是同源觀察，不是獨立驗證、完整 CLI 或硬體矩陣。runtime01 因 harness 缺 System.IO 編譯失敗、原生啟動0次，原失敗保留；v2只補引用後用新目錄執行。 fresh battery-postdocs01 已實跑 312/312、0 失敗／略過；測試／CLI 建置 exit 0，2,570 項輸入及 8 DLL 前後 SHA-256 零漂移。TRX 為 2026-12-01T18:03:20.6253159+08:00 至 2026-12-01T18:04:01.4579890+08:00；證據見 evidence/battery-postdocs01/。後補 gate 與 full01 分帳，不改寫 full01 freeze；最終收口文字另由 fresh gate 驗證。 來源3.36，不發版；R364仍blocked、DWPD暫緩。FW-017 VarStore候選尚未整合／執行，下一批分帳；只精確提交推送驗證過的任務檔。

## R397 歷史入口（2026-12-01）

先讀 docs/ULTIMATE-10000/HANDOFF-2026-12-01.md 及 docs/ULTIMATE-10000/ROUND-397-ADVANCED-PROCESS-IO-2026-12-01.md。R397（SC-004）改查 Win32_Process 的 Name／ReadTransferCount／WriteTransferCount，嚴格驗證 UInt64 與 signed-long 邊界，保留主讀取／清理錯誤及兩個獨立五秒協作式視窗，最多 65,536 列；不是硬取消或全機開機總量。sc004-full03 完整實跑 11,242/11,242、0 失敗／略過；測試／CLI 建置 exit 0，2,566 項來源輸入與 8 DLL 前後 SHA-256 零漂移。scanner export／ledger 159/159 身份相等、metadata 不變；原 API 負控 3 通過／19 預期失敗，正控 90/90。 fresh sc004-postdocs01 已實跑 317/317、0 失敗／略過；測試／CLI 建置 exit 0，2,567 項輸入及 8 DLL 前後 SHA-256 零漂移，TRX 為 2026-12-01T17:04:40.5102841+08:00 至 2026-12-01T17:05:20.2586388+08:00。證據見 work/u10000-20261201-night/evidence/sc004-postdocs01/；此後補 gate 與 full03 分帳，不改寫 full03 freeze。 來源維持 3.36、不發版；R364 持續 blocked、DWPD 暫緩。電池 TU-006 另有工作目錄候選，未納本批。只精確提交推送已驗證的任務變更。

## R396 歷史入口（2026-12-01）

先讀docs/ULTIMATE-10000/HANDOFF-2026-12-01.md及ROUND-396-RECOVERY-PROCESS-IO-2026-12-01.md，再參照R395紀錄。R396已修正RecoveryInventoryFactsService.ReadProcessIo的WMI欄位配對、錯誤／零樣本語義、主錯誤／cleanup錯誤保留，以及65,536列／5秒單調鐘協作式預算；同步WMI呼叫仍可能阻塞，沒有宣稱硬取消。Recovery scanner由160精確對帳為159筆，fresh guard 1/1，export與ledger 159/159身份相等，無新增／缺失；focused build exit0、113/113 focused tests通過。R396 full01已實跑11,182/11,182、0失敗／略過，2,564項輸入與8 DLL前後零漂移；fresh postdocs-final01再跑1,096/1,096、0失敗／略過，測試／CLI建置exit0，2,564項輸入與8 DLL零漂移。來源3.36、不發版；R364仍blocked、DWPD暫緩，Advanced I/O候選另批。以下各段依歷史輪次解讀。

## R393 歷史入口（2026-12-01）

先讀docs/ULTIMATE-10000/HANDOFF-2026-12-01.md及ROUND-393-MCFG-PHYSICAL-ALIASES-2026-12-01.md。R393 fresh full01完整回歸實跑11,053/11,053、0失敗／略過，2,558輸入及8 DLL前後SHA-256零漂移；測試／CLI建置exit0、警告46／6。TRX為2026-12-01T08:49:45.3813660+08:00至2026-12-01T08:54:12.5041120+08:00。 原API負控161案53通過／108預期失敗，別名與預算分帳，兩預算emergency guard例外不算優雅拒絕。target01的389/390與FsCheck seed保留，只修不應別名的property fixture；fresh target02 390/390、前置791/791。decoder為獨審候選exact bytes，四服務不變；新政策拒絕實體別名，4096上限只限decoder授權工作，不宣稱全管線或完整MMIO安全。scanner167筆全metadata不變。full後才依真實counters更新baseline及公開現在式數；fresh postdocs01另建測試／CLI並實跑791/791、0失敗／略過，2,558輸入及8 DLL零漂移，包含CommunityDocs及兩官方generator checks。TRX為2026-12-01T08:56:18.2526066+08:00至2026-12-01T08:56:43.9108098+08:00，證據另存evidence/r393-postdocs01，不回寫full01 freeze。 R392已推送9a28ad1b；只精確提交推送驗過的任務檔。來源3.36、不發版；R364仍blocked，DWPD期間／精度待釐清。以下各段依歷史輪次解讀。

## R392 歷史入口（2026-12-01）

先讀docs/ULTIMATE-10000/HANDOFF-2026-12-01.md及ROUND-392-MCFG-CONFLICTS-2026-12-01.md。R392 fresh full01完整回歸實跑10,892/10,892、0失敗／略過，2,555輸入及8 DLL前後SHA-256零漂移；測試／CLI建置exit0、警告46／6。TRX為2026-12-01T08:31:37.0193384+08:00至2026-12-01T08:36:17.0500190+08:00。 原API負控29案5通過／24預期失敗；定向229/229、前置630/630。五份MCFG邏輯衝突／ACPI真值修補在MMIO前驗證整批；legacy DWORD保留。scanner仍167筆、全metadata未變，無新增鍵。full後才依真實counters更新baseline及公開現在式數；fresh postdocs01另建測試／CLI並實跑630/630、0失敗／略過，2,555輸入及8 DLL零漂移，包含CommunityDocs及兩官方generator checks。TRX為2026-12-01T08:37:03.4335154+08:00至2026-12-01T08:37:29.7847026+08:00，證據另存evidence/r392-postdocs01，不回寫full01 freeze。 跨segment／相離logical範圍的實體別名及授權預算是另批候選，未套用／未驗；不宣稱完整MMIO安全。R391已推送aa3a5d7d；本輪只精確提交推送驗過的任務檔。版號3.36、不發版；R364仍blocked，DWPD期間／精度契約待釐清。以下各段依歷史輪次解讀。

## R391 歷史入口（2026-12-01）

先讀docs/ULTIMATE-10000/HANDOFF-2026-12-01.md及ROUND-391-GOVERNANCE-SOURCES-2026-12-01.md。R391 fresh full01實跑10,863/10,863、0失敗／略過，2,553輸入及8 DLL零漂移；測試／CLI建置exit0、警告43／6。定向401/401，原API最終52案負控制18通過／34預期失敗，原來源逐bytes還原。三個治理常數reader移除；缺提供者NotSupported，真零保留，null／拒權／負值分清。ledger167筆，恰好三舊指紋移除、零新增，其餘metadata不變；驅動工廠by-design保留。full後更新baseline與公開文件，fresh postdocs01另實跑401/401、0失敗／略過，2,553輸入及8 DLL零漂移，兩官方generator checks皆0，不回寫full freeze。三個實際採集器／原生矩陣未完成。R390已推送77ade8e5；本輪只精確提交推送驗過的任務檔，不stage其他檔。版號3.36、不發版；R364仍blocked。MCFG下一批候選待驗，實體別名缺口另記。以下各段依其歷史輪次解讀。

## R390 歷史入口（2026-12-01）

先讀 docs/ULTIMATE-10000/HANDOFF-2026-12-01.md 及 ROUND-390-DRIVER-INVENTORY-2026-12-01.md。R390 fresh full02 實跑10,811/10,811、0失敗／略過，2,551輸入及8DLL零漂移；前置227/227與342/342另記。full01兩項文件計數失敗保留，已同步貢獻／PR／CI現在式數字；full02後依真實結果更新baseline；fresh postdocs01實跑349/349、0失敗／略過，2,551輸入及8DLL零漂移，含CommunityDocs。收口文字已由r390-postdocs02 fresh 349/349確認。原生單次smoke為12筆確認後ReadError、numeric null、快照八欄保留，不是完整盤點成功或生命週期矩陣。驅動完整性、權限、主錯誤與清理失敗分開保留；五秒WMI預算為協作式。scanner ledger170筆，只新增已覆核的延遲列舉器工廠by-design語法命中，原169列未改。版本3.36、不發版；可精確提交推送通過驗證的任務變更，不得stage無關檔案。R364仍blocked。以下各段依其當時輪次解讀。

## R389 歷史入口（2026-12-01）

先讀 docs/ULTIMATE-10000/HANDOFF-2026-12-01.md 及 ROUND-389-PROBE-TRUTH-2026-12-01.md。本輪在 R388 上修正多組探針假成功與六態投影、Event 100／電源事件、MCFG 驗證、SPD 逐量來源及 DWPD 單位衝突，並把掃描器新增規則及 ledger 對帳納入驗收。完整回歸 10,768/10,768、0 失敗／略過；2,547 份輸入及 8 DLL 前後 SHA-256 零漂移，證據見 work/u10000-20261201-night/evidence/full03；後補文件守門另以 fresh 輸出實跑並記錄，不回寫 full03 freeze。掃描帳有 169 個唯一語法命中，是待核線索，不是確認缺陷數或 U10000 完成率。版號維持 3.36，沒有建立 Release；R364 AuditLog 持久化仍 blocked。

## R372–382 聯合全套與後驗收口（2026-11-17，最新狀態）

**本次完整回歸已實跑 9,420/9,420 通過，0失敗／略過，runner 8分1秒；2,151 來源／文件＋3份同輪 DLL 共2,154份 SHA-256 零漂移。** 範圍為已套 R372–382，排除 R364 blocked 來源及仍在 obj 的 R383–387。原證據 `obj/audit/r382/joint-final02/r382-full.trx`、`full-command-exit.json`、`freeze-verification.json`、`actual-full-result.json` 綁定真 counters、時間、source／DLL freeze；此 freeze 不在後驗文件更新後重新驗覆寫。baseline 由最近合格 R371 的9,257依本次真 full更新為9,420，8份公開文件／常數的精確差異與套用收據保留於 baseline-plan、baseline-applied.json；百科 Part11 原 bytes SHA78876283… 未改。

前置第一次140/141的CN前綴摘要161錯字已按真實162修正，失敗與原seal保留；fresh final02前置141/141通過且來源零變更，才建立新freeze並跑full。更新baseline後，fresh後驗文件守門 **85/85**、0失敗／略過，runner13秒，兩官方generator checks0。CLI fresh建置0錯誤、13個既有CS0162警告、1分18.12秒；9個離線smoke退出0／1／2／2／0／0／0／0／0且內容／遮蔽／scope鍵集合斷言全部通過，包括canonical asset鍵與省略Present的Fleet讀入、Redfish私密欄遮蔽、雙控制器兩順序保留各值而scalar null及唯一320W scalar。這是合成離線入口驗證，不是BMC／WMI／XPF真producer或硬體矩陣驗收。

R380的目前控制器時序沒有新增實讀；WH-0001仍partial。XPF CLI生產接線是靜態trace＋注入service證據，沒有將本次普通CLI smoke冒稱XPF實際採集。memory.current／rate仍缺CLI即時採集，R386橋接修補另在obj候選；R383正面DIMM身份、R384按來源WMI、R385 AI來源描述已獨審修訂，尚未套用／編譯／C#實跑。新R387 ECAM bus255 wrap／讀取邊界修補正在obj獨審。R364 AuditLog仍blocked，另研究同object journal格式與恢復契約，未套來源。

本次公開來源706服務／1,715 C#／722頂層測試檔／7,712方法及1,216鍵／162域／72家族均不是10000完成率。下一步先驗本段收口文件，再串行套用R383–385負控／正控並推進386／387，保留歷史失敗與各階段證據。本機無commit、push、上傳或發版。以下各段是當時歷史狀態，本段為目前合格full／postfull狀態；收口文字回填後的獨立文件守門另記原TRX，不預填通過。

## R372–382 接續整合（2026-11-17，最新狀態）

R372–382 修補已套用；R364 AuditLog 仍 blocked、未套用。R376–379 最終定向實跑 294/294 通過；R380–382 首次定向為 294 通過／4 失敗，共 298，已保留原 TRX，定位為漏登既有 memory.current/rate 兩鍵、未覆蓋數及 README 對帳、Present 省略契約測試四處。修正後 `obj/audit/r382/r380-382-target-2.trx` 真實 298/298 通過，0 失敗／略過、runner 4 秒、命令退出 0；原始 counters、分帳與 SHA 見 `target2-verified-root.json`。R380–382 診斷負控制共 57 例、27 失敗，含 same-API 舊語意 mutant／instrumented 舊行為及舊 typed-retention 接線，並非全數 literal 原碼，候選已逐檔 hash 還原；各輪文件記錄具體口徑。

本批新增記憶體逐量來源／信任／六態、離線 CPER XPF processor section 解碼及通電時數協定派發；不宣稱新增控制器目前時序實讀或 WH-0001 全部完成。XPF 的 executable CLI 採集鏈已靜態追到共用 WHEA 服務，尚缺該入口實際 XPF 執行證據；memory.current/rate 目前只在桌面 EvidenceLab 路徑，CLI 接線缺口已列 R386 候選。CPU／DRAM 來源優先序及兩級安全閘門保持既有契約。

新 R372–382 聯合 full／同輪 freeze 待驗，**最近合格全套仍是 R371 的 9,257/9,257**，不可由本批定向或方法數預填。公開來源統計已同步：706 服務檔、1,715 C#、722 頂層測試檔、7,712 測試方法；1,216 catalog 鍵／162 域／72 動態家族，reviewed uncovered 481。兩把既有 memory 鍵因改為可掃描 producer 而顯現，不是新增兩能力；來源／鍵／方法數均不是 ULTIMATE-10000 完成率。百科 Part 11 歷史 bytes 保留。

新全套前置第一次 `obj/audit/r382/joint-final01/r382-prefull.trx` 實跑 140 通過／1 失敗，共141，0略過；source seal 比較零變更，未進入 full。唯一失敗是簡體 README 摘要表仍寫161個前綴，實際162；兩官方generator checks皆0未涵蓋這個摘要 literal，既有 ReadmeStatsTests 正確攔截。root只修該欄為162，不改斷言；原失敗、seal與收據完整保留，另建 fresh final02 前置／full，不重用輸出。

下一批 R383 DIMM 正面身份綁定、R384 分來源 WMI 對帳、R385 AI 記憶體來源描述與 R386 CLI 記憶體橋接僅在 obj 候選／提案，未納本輪正式來源或 full。獨審提出的弱身份誤配、placeholder 假矛盾與六態遺失仍須逐項完成候選修訂和實跑。本機尚無 commit、push 或發版。以下歷史段落依其當時階段解讀，以本段為目前整合狀態。

## 359–371聯合驗證收口（2026-11-17，最新狀態）

**聯合full已實跑9,257/9,257通過、0失敗／略過，runner8分7秒；2,079來源／文件＋3DLL共2,082份SHA-256零漂移。** 範圍359–371排除未套用的R364 AuditLog來源。`obj/audit/r371/r371-full.trx`、`full-command-exit.json`（TestExit0／FreezeExit0）、`freeze-verification.json`（Checked2082／Drift0）及`actual-full-result-root.json`保留原始counters、時間及hash；原freeze不重驗覆寫。TRX 2026-11-17T17:34:06.1163433+08:00–17:42:16.8309114+08:00。

baseline依此次合格實跑由9,029更新9,257（`baseline-update.json`）；三語README、百科來源／HTML及守門基線已同步。兩官方generator checks均0，更新後`r371-final-docs.trx`實際78/78通過、0失敗／略過（runner14秒）。CLI建置0錯誤／13個既有CS0162警告（1分15.70秒）；六個離線smoke退出0／1／2／2／0／0且內容斷言通過，三個Redfish電力scope補充退出0／0／0，20／200兩順序保留各筆而scalar null、單一320保scalar320，逐筆遮蔽及key集合斷言通過。它們是離線合成案例，不是BMC實機／硬體精準度驗收。

postfull第一次在電力scope前置檢查中停止：R358複製模板誤留Checked2056，與R371實際2082不符；已有78項文件／CLI建置／六項smoke結果保留。root另版只修此前置常數，再跑原三項scope，沒有重跑full或改freeze。原失敗與修正版hash見`postfull-original-failure-root.json`，真實收口見`postfull-root-result.json`。本段回填後的文件守門另存新TRX，不預填成功。

下面的「新full待驗／baseline9,029」屬先前階段紀錄，以本段為最新驗證狀態；歷史351 Drift2、357三紅、359–363定向失敗、361原碼負控制與371編譯／prefull失敗均保留。來源統計704服務／1,701 C#／711頂層測試檔／7,644方法不是10000完成率。R364仍blocked；下一批R372重啟路徑、R373查詢enum及R374 RAPL回繞候選已備，尚未套用／編譯／執行，AI序號與Ceiling worker後續推進。本機無commit、push或發版。

Before working on this repository, read `docs/ENGINEERING-CONSTITUTION.md` and the applicable source specifications. They define the required depth, reliability, evidence, definitions, provenance, safety defaults, and verification discipline.

For ULTIMATE-10000 work, also read `docs/ULTIMATE-10000/HANDOFF-2026-11-16.md` and the relevant round/candidate record. Historical metrics are not current evidence. Follow the user's latest instructions when they update an older local rule.

## Delegation policy (2026-11-17)

- The user requires `high` reasoning for newly dispatched subagents. Pass the task context explicitly when the tool requires a fresh history to set this option.
- A failed agent request may be retried up to 100 times after the initial request for transient transport, rate-limit, or service-unavailable errors. Use bounded backoff, retain the attempt record, and resume existing artifacts rather than duplicating completed work.
- Preserve failure evidence. A compiler error, failing assertion, permanent authentication error, or invalid input requires diagnosis or correction; it is not a transient success-seeking retry.
- This policy governs development-agent dispatch. Application request retries and hardware-operation budgets retain their separately documented contracts.

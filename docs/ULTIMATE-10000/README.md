# ULTIMATE-10000 候選能力目錄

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

R432–441 reader 批次已整合十個修正位置，靜態獨審 PASS；測試／CLI 建置 exit0，target01 實跑 1,065 項、1,064 通過／1 個舊 ledger 失敗、0 略過，新增三類測試實際 20＋42＋32＝94/94 通過。按實際 export 精確移除 GPU 與 Timer 兩個 zero-on-error 身份，ledger 127→125、零新增，其餘 metadata／順序保留。full01 已實跑 12,094/12,094、0 失敗／略過；已記錄輸入前後 SHA-256 零漂移，完整基線按此更新。full01 沿用 target01 已建置產物；最終基線／文件已由 close01 重建測試與 CLI（exit0），來源／scanner／公開文件守門 57/57、0 失敗／略過；兩輪實證分帳，不再重跑全套。來源 AST 739 服務／1,858 C#／815 測試檔／8,719 方法，不是執行期案例或完成率。版本 3.36，不發版／tag；R364 blocked、DWPD 暫緩。 詳見 ROUND-432-441-READER-BOUNDS-BATCH-2026-12-02.md。

R415–431 批次 target01：測試／CLI 建置 exit0；實跑 689 項，687 通過、2 失敗、0 略過，功能回歸未見失敗。兩項為舊 scanner ledger 與來源 EOF 清理後的附錄 H 行數，已按實際 export 精確移除 15 舊身份（142→127、零新增、其餘 metadata／順序保留），文件同步後 close01 同範圍 689/689 通過、0 失敗／略過；不重跑逐摘要全套。來源 AST 為 739 服務／1,855 C#／812 測試檔／8,679 方法，非執行期案例數。詳見 `ROUND-415-431-SUMMARY-BATCH-2026-12-02.md`。不把摘要修正當成完整匯出／離線功能完成。


**R405–414 歷史入口（2026-12-02）：[R405–414 十項批次](ROUND-405-414-TRUTH-BATCH-2026-12-02.md)／[最新交接](HANDOFF-2026-12-01.md)。** R405–414 十項修正已完成批次驗證：target01 為 987/988，舊 ledger 對帳修正後 full01 實跑 11,954 項、11,953 通過／1 個 TrackedSources 守門失敗、0 略過；該失敗只因七份新測試尚未 stage。補入 Git 追蹤後 close01 的追蹤／scanner／公開文件守門 33/33 通過，兩個已知失敗均已關閉，原輸出保留。不把不同回合加成一次全綠；最近一次全綠 full 基線仍為 R404 的 11,570。依新政策不為 stage 整理再重跑八分鐘全套。

**R404 歷史入口（2026-12-01）：[最新交接](HANDOFF-2026-12-01.md)／[R404 schema結果摘要提供者](ROUND-404-EXPORT-VERIFY-2026-12-01.md)。** R404（EV-012）修正缺schema結果提供者卻被說成已執行schema檢查失敗的摘要。省略或明確null委派為NotSupported／Unknown trust／null numeric，明列本次未執行；supplied true保留Present／numeric1、改為Reported；false保留Unknown並直接給null numeric，不再依靠HardwareFact修復數字。提供者只調用一次，default非nullable tuple是真false，不是缺provider或null結果。直接明確拒權為InsufficientPrivilege，其他錯誤／wrapper／cancel為ReadError。verify-full01完整實跑11,570/11,570、0失敗／略過，測試／CLI建置exit0，2,581輸入及8 DLL前後SHA-256零漂移。原API負控40案10通過／30預期失敗；正控40/40、前置656/656。負控首斷言為缺provider／specific loader NotSupported→Unknown 3、直接拒權InsufficientPrivilege→ReadError 6、true Reported→Measured 2、false Value缺提供者回報4、Source缺提供者11、既有模型修復警示4；30失敗不是30個獨立缺陷，未走到的後續斷言不算驗證。scanner／ledger由153精確移除VerifyFact唯一舊指紋至152，零新增、其餘metadata／順序不變，fresh guard1/1。 只改VerifyFact，保留公開非nullable (bool SchemaValid,string? Error) tuple delegate、Collect十鍵與其他九個producer，含Age與CrashReport。true numeric1只是既有布林指示，不是檔數、bytes、百分比或完整覆蓋率。false維持非空失敗文字與具體原因，缺診斷顯示未提供診斷；true附診斷仍接受，不新增跨欄政策。來源明示呼叫端提供者回報；驗證對象、schema版本、方法及來源更新時間未驗證，MeasuredAtUtc只是投影時間。本摘要不重讀或驗證bundle，不代表內容正確、獨立認證或完整schema CLI。原false早已由HardwareFact正規化為null、保持Unknown且snapshot有效，singleton CLI原本allPresent=false／exit2；不宣稱修好舊numeric0洩漏、snapshot拒絕、false exit0或缺provider假成功。拒權只看直接型別／code／exact HRESULT，不解析Message或遍歷inner，固定caught-error原因不洩漏path／stack／私密標記；呼叫端Error仍是自由診斷，不宣稱全域遮蔽或長度上限。同步delegate仍可阻塞，未新增I/O、重試、硬取消或cleanup保證。保留真實snapshot Load／verify_snapshot、AuditVerifier／verify-audit、EvidencePackBuilder、HtmlReport與ReportExportChain驗證入口，它們沒有自動成為VerifyProbe；strict snapshot／schema、真實scope freshness／快照保存政策及Semver均保留。specific managed LoadExportUx與注入離線CLI只支持各自鏈路，不是完整executable collector、桌面或原生矩陣驗收。 fresh verify-postdocs01 已實跑 656/656、0 失敗／略過；測試／CLI 建置 exit0，2,582 項輸入及8 DLL前後SHA-256零漂移。TRX為2026-12-02T03:12:40.7141285+08:00至2026-12-02T03:13:30.4696777+08:00；證據見 evidence/verify-postdocs01/。此後補 gate 與verify-full01分帳，不改寫full freeze；最終收口文字仍須另由fresh verify-postdocs02驗證，不能預填通過。 R364仍blocked、DWPD暫緩。來源3.36，不發版／tag；只精確提交推送已驗任務檔，後續候選另批。 不是U10000完成數。

本目錄收納 XinSpect 的 10,000 級候選能力規格庫。

| 檔案 | 性質 |
|---|---|
| `ULTIMATE-10000-EXPANSION-2026-10-25.md` | **主目錄（唯一正典）**——39 域、10,022 列，十二批展開＋五輪收尾（含 27 列勘誤植入、鍵消歧、待辦處置、79 列判定回寫）。 |
| `DEDUP-VERDICTS-2026-10-25.md` | 79 列〔查重〕標記之**程式碼級**判定（四證據面：鍵目錄／Services 原始碼／測試／UI；收口 49、新列 30）。與主目錄鍵級稽核（AUDIT-dedup）互補——鍵級看「鍵存在與否」，此表看「能力是否已在程式碼裡」。 |
| `AUDIT-dedup.md` | **2026-10-25 歷史**鍵級稽核（當時 1,044 鍵＋28 家族）；數字不是目前實作完成率。最新重算與限制讀當前交接。 |
| `AUDIT-semantic.md` | 語意抽審（五域 30 列，正確率 30/30）。 |
| `AUDIT-pending.md` | 待核 75 列攻堅（定案 65 含 27 列勘誤、部分 7、仍待核 3——缺口為微軟未公開 manifest）。 |
| `CIRCLE-2-CANDIDATES-2026-10-25.md` | 第二圈 30 項候選（使用者功能層：檢測／圖表／介面／匯出）。 |
| `CIRCLE-2-VERDICTS-2026-10-25.md` | 第二圈 30 項逐項收口判定（收口 6／部分收口 16／新列 8）＋對上一輪判定的三條更正。 |
| `CIRCLE-3-CANDIDATES-2026-10-29.md` | **第三圈 30 項候選（可信度層：說清楚為什麼讀不到＋量測嚴謹化）**，附每列初判線索與建議批次；尚未圈選。 |
| `ROUND-276-EDID-CTA-2026-10-27.md` | 第 276 輪工作紀錄：GP 域十列（`edid.cta.*`）落地、VIC 知識包（154 條，唯一分母可確認）、以及順手修掉的兩個實質缺陷（HDR 區塊標籤判錯、`nw.edid.summary` 三個數字沒來源）。 |
| `CIRCLE-3-PROGRESS-2026-10-29.md` | 第三圈（第 309–317 輪）進度報告：主題、逐輪一覽、九輪抓到的八個真問題、固定方法、還剩什麼、怎麼複算。 |
| `ROUND-318-README-RECONCILIATION-2026-10-30.md` | 第 318 輪：**沒有新增硬體通路**，只清掉 README 裡「同一批數字的第二個答案」——附錄 H 接進產生器（615 列→639）、正文九個舊數字回填、6.2 補第 12 個 ≥20 鍵域（`os`）、新增 11 條守門。 |
| `ROUND-319-CREDGUARD-CHAIN-2026-10-30.md` | 第 319 輪（U10-SE-0005）：Credential Guard 從一個布林變成四層狀態鏈（`sec.credguard.chain`），並修掉 `ws.lsa.summary` 把 VBS 總開關標成「Credential Guard」的標籤錯誤、以及 `VbsSnapshot` 把「清單讀不到」寫成「清單是空的」。 |
| `ROUND-320-VBS-SERVICES-2026-10-30.md` | 第 320 輪（U10-SE-0004）：VBS 安全服務清單從一句人話變成逐服務的鍵（`sec.vbs.services.summary`＋`sec.vbs.svc.*`）；代碼 0（無服務）是哨兵不進家族、兩張清單的成員取聯集、缺一張時只出讀得到的那一半。沒有新增讀取面。 |
| `ROUND-321-DEVTREE-2026-10-30.md` | 第 321 輪（U10-OS-0001）：裝置樹全圖（`os.devtree.summary`＋`os.devtree.root.*`）——層級分布、「根」有兩種（真的沒有父／父不在清單）分開計數、成環節點如實申報。樹在第 309 輪就建好了，這一輪只多一個消費者。 |
| `ROUND-322-NTFS-BOOT-2026-10-30.md` | 第 322 輪（U10-FS-0001＋FS-0002）：NTFS 開機磁區的 BPB 逐欄（`fs.ntfs.bpb`）與 MFT／MFTMirr 起點對帳（`fs.ntfs.mft.layout`）——把「磁碟自己寫的字」跟 `FSCTL_GET_NTFS_VOLUME_DATA` 並排；順手釘住有號位元組的 −10＝2^10 位元組陷阱，並拒絕為 0x50 的校驗和欄編一條規則。 |
| `ROUND-323-USB-HUB-PORTS-2026-10-30.md` | 第 323 輪（U10-NP-0003）：USB 根集線器埠數（`usb.hub.summary`＋`usb.hub.ports.*`＋`usb.hub.boundary`）——「空埠」＝埠數（hub descriptor）−在場子裝置數（PnP 樹），減法不成立時不給數字；NP-0002 的控制器版本在 MMIO、本版讀不到，寫進界線宣告。 |
| `ROUND-324-ACPI-ROOT-2026-10-30.md` | 第 324 輪（U10-AC-0001＋AC-0002）：ACPI 根指標表這一層（`ac.root.summary`／`.dsdt`／`.boundary`）——實測 RSDP 與 RSDT／XSDT 在 usermode 都拿不到（29 張表逐張看過，兩張都不在），所以「缺的表」的原因是 OS 沒給；能驗的照驗：FADT 的 FACS／DSDT 32 與 64 位位址。同輪修掉外部審查指出的 USB 埠數三處缺陷（D1 位元組寬度、D2 IOCTL input、D3 0x2A）與 D5／D6／D7／D8／D12／D13。 |
| `ROUND-325-PCIE-ACCESS-2026-10-30.md` | 第 325 輪（U10-PC-0001）：PCIe 設定空間的存取方法宣告（`pcie.access.summary`／`.agreement`／`.boundary`）——舊式 0xCF8／0xCFC（前 256 位元組）與 ECAM（4 KiB/功能）兩條通道的可用性分開寫，並比對 0:0.0 那一格；「一致」只證明兩條通道通到同一台裝置，不證明 ID 正確。沒有新增讀取後端。 |
| `ROUND-326-WHEA-MEMORY-2026-10-30.md` | 第 326 輪（U10-WH-0003＋WH-0004）：WHEA 記憶體節區（`whea.mem.summary`／`whea.mem.rec.*`／`whea.mem.boundary`）——CPER 逐欄位移照 cper.h 的 CPER_FIELD_CHECK；**ValidBits 沒設的欄位不印成 0**（「Module 0」與「韌體沒說」是兩件事）；錯誤類型碼只收 0x00–0x0C。事件 data 段的外層包裝沒有可核出處，**因此本版不拆 blob**——列得出筆數，說不出哪一條 DIMM，並把這件事寫成事實。 |
| `ROUND-327-XHCI-2026-10-30.md` | 第 327 輪（U10-NP-0002）：xHCI 版本與支援速度（`usb.xhci.summary`／`usb.xhci.ctrl.*`／`usb.xhci.boundary`）——能力區逐欄照 xHCI 規格 1.1 §5.3；控制器由 ROOT_HUB30 的父節點找出（不靠 class code 猜）。**速度值不換算成 Mb/s**：PSIM／PSIS 的位界在規格表與 Linux 標頭互相矛盾，只輸出原值。讀不到時只說缺哪一步，不從驅動版本反推。 |
| `ROUND-328-FLEET-BASELINE-2026-10-30.md` | 第 328 輪（U10-EN-0001）：同型號族群基線（`fleet.summary`／`fleet.peer.*`／`fleet.boundary`）——只讀本機快照目錄、**不上傳**（型別層有守門：兩個檔案不得出現 HttpClient／WebRequest／Socket）；型號是字串相等不是 SKU 知識；樣本少於 4 份只給中位數不給 z 分數；只比每份都有數值的鍵。 |
| `ROUND-329-NVME-RESERVED-2026-10-30.md` | 第 329 輪（U10-NV-0029）：NVMe Identify 保留區非零掃描（`nvme.rsvd.summary`／`nvme.rsvd.disk.*`／`nvme.rsvd.boundary`）——八段保留區共 1,530 位元組（邊界由 nvme.h 逐欄累加）；廠商區 vs 不算保留區。**同輪抓到已在出貨的缺陷**：WCTEMP 位移寫成 0x14A（實際落在 sanicap 裡），正解是 0x10A——程式與測試用了同一個錯誤假設，所以一路綠燈。 |
| `ROUND-330-PROCESS-RUNNER-2026-10-30.md` | 第 330 輪（修外部缺陷報告 D4／D9／D10／D11）：① `Services/ProcessRunner.cs`——兩個串流都用非同步讀**且在 `WaitForExit` 之前就開始讀**，逾時殺整棵行程樹（舊寫法下 `timeoutMs` 是安慰劑：子行程灌爆 stderr 時 `WaitForExit` 那行永遠走不到）；② `AtomicWrite` 暫存名由固定 `.tmp` 改為含行程 ID 與序號（多實例併發會把別人的半成品搬成正式檔）；③ `HistoryStore` 尾端垃圾在載入當場重寫（否則下一次 append 接在垃圾後、新的一筆讀在錯位移而丟失）；④ `ExternalReportService` 加 64 MiB 上限並把界線寫進 Status。19 條新測試，含會灌爆 pipe、併發 300 次、造 64 MB 檔案的情境。 |
| `ROUND-334-ACCURACY-EDID-BCD-2026-11-16.md` | 第 334 輪：BCD 錯誤狀態與欄位精度、DMT 位圖／時序校正、EDID/CTA checksum 診斷、Volume 排程與 v3.28 回歸修補；記錄下一批 WMI 候選的查重邊界。 |
| `HANDOFF-2026-11-16.md` | **第四圈交接文檔**：現況總帳、四輪摘要、剩餘批次的精確規格（WMI 補遺／SMART Intel+HGST／唯讀檢測）、已知問題與驗證指令——給接手者的單一入口。 |
| `CIRCLE-4-CANDIDATES-2026-11-15.md` | **第四圈 32 項候選（意義層：解碼表讓自述能被讀懂＋BCD 現值＋WMI 補遺）**，六批次（WHEA 知識包／DMT／BCD／WMI／SMART 補遺／唯讀檢測）；附孤兒盤點的工具誤判教訓（`grep` 需 `-a`）。 |
| `ROUND-333-BCD-ELEMENTS-2026-11-16.md` | 第 333 輪（第四圈批次三）：BCD 開機元素現值十把鍵（toolsdisplayorder／bootsequence／device+path／nx／hypervisorlaunchtype／badmemory／mem.trim／fwbootmgr／BD-0030 界線）——/enum 與 /enum firmware 兩次唯讀呼叫，兩層各自三態。 |
| `ROUND-332-DMT-KP-2026-11-16.md` | 第 332 輪（第四圈批次二）：DMT 顯示時序知識包——DMT 全表 88 條＋established timing 兩張位圖（17＋44）；est3 全數對到 DMT、est1 四條遺產模式如實列名；表體由抽取腳本從 Linux drm_edid.c 機器生成。 |
| `ROUND-331-WHEA-SECTION-KP-2026-11-15.md` | 第 331 輪（第四圈批次一）：WHEA 節區知識包——`whea.sec.*` 六把鍵（15 節區 GUID＋8 通知類型＋9 格 PCIe 埠型別）；IA64 條目因 Linux cper.h 的 GUID_INIT 位元組數不符（9≠8、巨集未展開）**不命名、待核**；接手一條既有紅燈（6.2 守門的讀取對象跟著 v3.28 重構搬到百科）。 |
| `ROUND-346-PARALLEL-INTEGRITY-2026-11-17.md` | 第 346 輪：七路審查整合，SPD、熱力圖、磁碟重試、感測時序、CLI 與硬體寫入閘門修補；含未驗證邊界。 |
| `ROUND-347-ENTERPRISE-BOUNDARIES-2026-11-17.md` | 第 347 輪：WHEA 有效位、Fleet 可比性、Redfish 匯出、拓撲有界解析、SPD 後續交易及知識包預算；保留失敗與實機缺口。 |
| `IMPLEMENTATION-QUEUE-2026-11-17.md` | 下一批具體缺陷、候選 ID、驗收證據與分工；不是 10,022 項完成率。 |
| `dedup_check.py`／`sample_check.py` | `dedup_check.py` 已由腳本位置找倉庫，可指定 `--repo`；`sample_check.py` 是歷史抽樣器，仍依賴外部暫存來源，且預設主目錄路徑過時，不能當成當前驗證證據。 |
| `ULTIMATE-10000-EXPANSION-2026-10-24.md` | 歷史快照（十二批完成時點；**已被 10-25 版取代**，保留供對帳）。 |
| `ULTIMATE-5000-RESERVOIR-2026-10-24.md` | 前導文件（歸檔；已被主目錄取代）。 |

凡內容與主目錄牴觸，一律以主目錄（10-25 版）為準。

## 目錄性質：候選規格庫，不是待辦清單

主目錄的每一列（`U10-<域>-<編號>`）都是**候選**規格，寫進來不代表已實作。
原先以逐項圈 ID 排程；使用者於 2026-11-16 至 2026-11-17 明確授權持續推進並帶現有七個代理全面工作，
現在可按風險與依賴主動選批，須在當前交接或工作佇列記錄 ID、定義、查重與驗收證據。這項授權不代表全部候選已完成，也不代表後續自動發版。
同理，**展開不是完工**：把目錄寫滿 10,022 列是規格作業，與「這些能力已經在產品裡量得到」是兩件事。

## 既定開工順序

對任何一個被圈選的 ID，動工前依序走這四步：

1. **查重腳本**——比對既有事實鍵目錄（`Services/FactKeyCatalog.cs`）與 `docs/` 既有規格庫，確認候選鍵不重複、不撞鍵。
2. **TS 唯讀檢測**——用唯讀方式在真機上探測該能力可否取值（不寫入、不改狀態），留下探測證據。
3. **查重收口**——依探測結果修正鍵名與歸域，把查重結論釘死，才准寫進正典實作。
4. **知識包**——把能力包成可被取用、可被驗算的知識單元接進產品。

## 機器驗算

`Tests/Ultimate10000CatalogTests.cs` 對主目錄做結構驗算（條目數下限、每域編號連續、定義列的候選鍵覆蓋率、解析器自我檢查）。
以表格中以 `| U10-` 開頭的列為「ID 定義列」——同一 ID 在批次總帳或示例中的引用不計入。

> **2026-10-25 整合記錄**：主目錄更名為 10-25 版（內容含勘誤植入與判定回寫，ID 與項數不變，
> 結構驗算應照常通過）；79 列之程式碼級判定已以〔判定 2026-10-25：…〕形式回寫至主目錄各列，
> 原始宣稱文字保留。舊 10-24 檔轉為歷史快照。

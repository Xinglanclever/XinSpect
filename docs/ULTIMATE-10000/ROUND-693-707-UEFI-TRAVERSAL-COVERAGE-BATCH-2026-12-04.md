# R693–707：UEFI 頂層區段走訪覆蓋與校驗分層

日期：2026-12-04，Asia/Singapore。固定分工 U1–1000：ordinal 705／U10-FW-0050（fw.fv.cross），保留原 U10 ID；R 編號不是 definition-row ordinal。涉及既有 ufv／uefi.section／uefi.pe 投影，並未因此完成 ordinal 765／U10-FW-0110 的完整 DXE 模組盤點。來源 3.36，不 release／tag。

| 位置 | 實作與界線 |
|---|---|
| R693 model | UefiFvFile 附加 SectionWalkStatus／SectionStopReason；原 positional constructor 保留，預設 Unknown。 |
| R694 RAW FFS | RAW 檔沒有 section stream，不將巧合 payload 當 PE／區段；NotApplicable 與未知分開。 |
| R695 共通／延伸表頭 | 短表頭、長度小於 header／超出檔案保留有效 prefix 並提供固定停止原因。 |
| R696 子表頭 | GUID_DEFINED／COMPRESSION 短表頭及 GUID offset 異常提供各自有界原因。 |
| R697 對齊 | 正常區段後 0–3 bytes 對齊不當作短 header；對齊算式使用 long，避免 int 加 3 回繞。 |
| R698 共用覆蓋摘要 | 有界摘要保留 snapshot 理由欄512字元預算，只統計已提供 FV 的檔案明細；未知 metadata、缺列、計數不符及 FFS／section 停止各自保留。 |
| R699 Cross | 移除無條件「頂層區段全數分解過」，保留已列檔案／名稱／容器正面證據。 |
| R700 Gaps | 分帳 FFS 容器早停與檔案區段早停；未知覆蓋不給完整零缺口。 |
| R701 PE count／list | 不完整／未知覆蓋的總數及 absence 為 Unknown／null numeric；已見模組清單保留並帶限制。 |
| R702 Tree／Depth | 保留已見區段與形狀計數，附早停／未知覆蓋說明，非全映像總數。 |
| R703 Checksum／summary | FV header 與 FFS header 分層，summary／UI 同源呈現；SkippedCount 對應實際長度／截斷分支。 |
| R704 Tolerance | 三個固定合成 probe 的事實只證明該三輸入不丟例外，不冒稱對輸入映像或 fvCount 做過突變。 |
| R705 FFS metadata | UefiFvInfo 附加 nullable FileWalkComplete／FileStopReason，舊物件未知；不重寫恢復掃描。 |
| R706 無效表頭 | HEADER_INVALID 不能直接當自由空間；非抹除停止／抹除表頭後仍有資料，覆蓋不足。 |
| R707 FFS 尾端 | 不足24 bytes 的非抹除尾段記停止；完整抹除尾段按兩種 polarity 確認，未完成不能支持 absence。 |

這是十五個相連修正位置，不是十五個獨立功能或 U10000 完成率。base bf877437，六份 production 原檔、hash、後補兩個 fixture 原 Git blob 及 scope receipt 在 WORK/next-defects/uefi-traversal-coverage/v1/。原 intake 的「禁止 Agent／未實作」為其建立時狀態，最新進展依本記錄及 checkpoint；歷史原證據保留。

## 定義與規格

SectionWalkStatus 只描述已提供 FFS 檔案內頂層區段串流；Complete 不代表整張映像的 FV 掃描完整、所有格式欄位正確、巢狀資料已解開或韌體真偽。RAW FFS 沒有 section stream，與 RAW section（0x19，仍是區段）不同。GUID_DEFINED／COMPRESSION／FV_IMAGE 刻意不解壓、不遞迴不記為語法早停。

Primary 沿用固定 edk2 commit 9816c5cd6d79895342b19886afc0160878b71f4c 的 PiFirmwareFile.h（前批已封存）；本批另下載同 commit 的 MdeModulePkg/Core/Dxe/FwVol/FwVolRead.c 與 FwVol.c；後者分別檢查抹除內容與HEADER_INVALID，不把invalid當free。FvReadFileSection 對 EFI_FV_FILETYPE_RAW 回 EFI_NOT_FOUND。原 bytes、SHA-256、URL／commit／取得時間在 primary/PROVENANCE.json，不宣稱是最新全部 PI 格式規範。

FFS FileWalkComplete 對無效狀態與非抹除短尾段明示 false，legacy 缺欄位為未知。只對 polarity 相符且剩餘內容全抹除時標自然完成；不恢復掃描可疑suffix。FFS SkippedCount 沒有改為 section 缺口計數；它仍記原先容器表頭／長度分支。GapsKey 是兩層已記錄早停合計：原SkippedCount＋未被其計到的容器停止＋區段停止，不能重複計同一停點；已知正面停止保留在文字，若明細覆蓋未知則 numeric null。Cross／Tree／PE List 保留已觀察正面證據，與「全部數量／不存在」分開。FV／FFS checksum 只依原解碼結果分層，不新增驗證演算法或真偽裁決。

## 測試安排及相容性

新 UefiTraversalCoverageTruthTests 直接合成完整 FV／FFS，走正式 DecodeFvs → CollectFromBytes → 六組 consumer；涵蓋各種 section stop、正常對齊、RAW FFS、空 stream、未解壓容器、有效 PE prefix、FFS stop、legacy Unknown、缺明細、四種 FV／FFS checksum 組合與固定 probe 範圍。

原 Gaps 手建 fixture 宣稱 FileCount=3 卻 Files=[]，現補足明細及明示 Complete；零缺口斷言仍保留，原過強「自然結束」字串改驗已記錄早停為 0、並禁止全映像無損壞斷言。原 section constructor 相容性 fixture 補明示 file 及 FV 容器 coverage，仍驗 4-byte 預設及 PE Present；另加真正 legacy file／FV constructor 預設 Unknown 的強斷言。沒有降低數值／狀態斷言或略過測試。

按使用者要求約 10–20 處相關修正後集中建置／定向測試；必要時只補 close，原始失敗保留，不把多回合拼為全綠 full。新 fixture 在 TrackedSources 守門前先 stage。補充無效／部分抹除表頭後隱藏真PE、短FFS尾段、兩種抹除polarity與長reason，並直接驗Create／ToJson正式匯出。獨立只讀 Agent 以原模型／max 思考覆核，實際結果另記；Root 負責 live 修改、測試、精確 Git，不動其他 clone。

完整全綠基線仍 R432–441 實跑 12,094/12,094，不以本輪 target／方法數替代；本批無 SPI／WPF／驅動實載或真硬體矩陣。所列輸入 hash 不是全庫／DLL freeze，DLL 僅回合末觀察。空 FV 清單與全映像 FV 掃描完整度、PE 名稱／raw 映射／重疊 section 等仍是後續有界候選；R364 AuditLog blocked、DWPD 期間／精度 deferred。

來源 AST：739服務／1,910 C#／867測試檔；8,202 Fact（含7 Property）＋1,147 Theory＝9,349方法，不是執行案例數。

## 首輪執行與獨立覆核後擴充

target01測試／CLI建置exit0（80／6 warnings、0 errors），439/439，0失敗／略過；當時新fixture49/49。19個所列輸入hash零漂移，scanner／ledger119身份精確一致、ledger未寫。原TRX／資格在WORK/evidence/uefi-traversal-coverage-batch-target01/及同名qualification.json。

此綠燈不替後續來源背書。只讀Agent指出兩個原測試未覆蓋的實際漏洞：Unknown空PE清單的Value空字串違反正式snapshot契約；HEADER_INVALID或非抹除短FFS尾段未列SkippedCount，因此僅以該數推論完整不足。Root已對照正式ValidateFactCore與固定edk2來源核對，補非空Unknown值／正式匯出斷言及R705–707容器metadata。這是靜態確認後修正，未宣稱先跑過紅燈。沒有降低原斷言。

修正版target02已以新來源集中重建：測試／CLI建置exit0，80／6 warnings、0 errors；451/451、0失敗／略過，新增fixture61/61。既有UefiFv15/15、section shape78/78、PE directory51/51、PE模組消費端12/12均包含在同一451結果中，不另相加。19個所列輸入前後hash零漂移；scanner／ledger119個精確身份一致、零新增／移除、ledger未寫。TRX、指令、時間、原log及資格分別保存在WORK/evidence/uefi-traversal-coverage-batch-target02/與同名qualification.json。target01是前版439/439，不與451拼成full，完整基線仍12,094。

審查報告在WORK/next-defects/uefi-traversal-coverage/v1/INDEPENDENT-REVIEW.md。Root disposition已逐項核實R1、R2，並核對reviewer末次九檔SHA-256與target02來源一致；理由長度亦由正式快照回歸驗證。審查是只讀靜態檢查，build/test由Root執行。文件完成後只作一次必要close01，實際結果另存原始TRX／qualification，不預填、不重跑無關full。

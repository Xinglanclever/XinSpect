# R708–719：PE 名稱範圍、RVA 歧義與外層 FV 停止證據

2026-12-04，Asia/Singapore。固定分工 U1–1000，ordinal705／U10-FW-0050（fw.fv.cross）。這是三類缺陷的十二處相關修正位置，不是十二個獨立功能，也不是固定清單完成數。來源3.36，不發版／tag，不修改任何 README。

| 位置 | 修正與邊界 |
|---|---|
| R708 名稱映射 | 回傳 raw 可讀視窗；不借 overlay、下一 raw 區段或 EOF 外資料。 |
| R709 名稱終止 | NUL 必須位於唯一映射範圍內，否則拒解而非回正常前綴。 |
| R710 搜尋預算 | 終止搜尋每項最多4096 bytes，包含NUL；這是本版預算，非格式長度限制。 |
| R711 顯示截斷 | 保留64字元顯示上限，附 TruncatedImportNames；驅動摘要明示截斷。 |
| R712 RVA 重疊 | 整個被使用的 descriptor 視窗須唯一，不以區段表順序選答案。 |
| R713 名稱中途重疊 | 包含 virtual-only 衝突；可讀視窗在下一個歧義開始前截止。未使用重疊和不同RVA的raw alias不混為同一缺陷。 |
| R714 RVA 上界 | descriptor完整20 bytes及名稱視窗不得跨越32-bit RVA域，算術使用long／ulong。 |
| R715 外層結果 | DecodeFvsDetailed附Volumes／ScanComplete／CandidatesSeen／StopOffset／StopReason；舊DecodeFvs仍回同一核心結果的清單。 |
| R716 短候選表頭 | 有完整_FVH但不足64-byte基本表頭仍記候選與早停，保留保守停止策略，不恢復漫遊。 |
| R717 總數 | 外層早停時ufv.bios.count為Unknown／null numeric，保留已辨識前綴和原因。 |
| R718 分解對照 | fw.fv.cross區分經掃描確認無候選、未附覆蓋的空清單及早停；早停保留明細但不發布完整合計。 |
| R719 明細列 | FV明細附同一次外層掃描狀態，不把保留下來的前綴當全映像。 |

既有 positional constructors、PeSectionInfo.ContainsRva、兩參數 FirmwareFvCrossFactsService.Collect 及 DecodeFvs 保留。新增屬性預設0；legacy空FV清單語義有意收緊為Unknown。非空legacy清單仍只陳述提供的FV，不宣稱外層掃描完成。沒有新增SPI／驅動I/O或改動風險閘門。

依據為既有 Microsoft PE Format 官方封存（前批 pe-directory-bounds/v1/primary 的revision與原bytes）及 UEFI PI Vol.3 FV表頭定義；重疊拒解與4096-byte預算是本程式的保守政策，不宣稱Windows loader或規格要求同一政策。原intake為靜態候選，Root核實後實作；本批未啟動Agent、未請外部模型覆核。

新增回歸在既有 PeDirectoryBoundsTruthTests／UefiFvTests，涵蓋PE32／PE32+、overlay／EOF、NUL邊界、長名稱、整段RVA重疊、兩種表序、virtual-only衝突、raw alias正控、FV首候選／前綴早停、真無候選與正式snapshot JSON。既有空FV cross測試改由實際無標記位元組走生產入口，並新增legacy空清單Unknown強斷言，沒有降低數值／狀態要求。

本批不改 README；舊README來源快照保留其原日期／範圍，不能當本批來源統計。百科及生成HTML按現行來源同步。完整全綠基線仍R432–441實跑12,094/12,094；此次集中建置／定向488/488通過；具體結果見下列原始證據。所列輸入hash不是全庫或DLL前後freeze。

工作原始碼與receipt：WORK/next-defects/uefi-pe-followthrough/v1/；base 787bb083。R364 AuditLog blocked、DWPD deferred。完整DXE盤點與硬體矩陣仍未完成，不能從局部測試推定U1–1000完成。記憶體核查另在 memory-native-user-review/v1/ROOT-REVIEW.md，當前仍待修。

## 實際集中驗證

target01測試／CLI建置exit0、80／6警告、0錯誤；實跑488/488、0失敗／略過。新增37個展開案例不是37個獨立缺陷。PeDirectoryBoundsTruthTests由51增為77；UefiFvTests由15增為26；既有遍歷61/61與全部來源／公開文件／scanner守門通過。13所列輸入前後hash無漂移；scanner與ledger均119個唯一精確身份、零新增／移除、ledger未寫。

原始指令、TRX、時間、log與SHA在WORK/evidence/pe-fv-followthrough-batch-target01/；同名qualification JSON重新解析TRX並核對scanner。DLL只在回合末觀察hash，不宣稱前後freeze。測試入口是合成位元組／假件與managed consumers，不是SPI實機、Windows loader驗收或硬體相容矩陣。Root單獨覆核，未啟動Agent，也沒有執行舊版負控或外部獨審。

來源方法口徑8204 Fact（含7 Property）＋1151 Theory＝9355；本批沒有新增C#或測試檔，仍739服務／1910 C#／867測試檔。README按使用者指示不修改，不能把其歷史來源快照作為當前方法數。百科及其生成HTML已同步；不更新完整實跑基線。

收口後只補一次必要來源／公開文件／scanner檢查，不為文字微調重跑full。最終close結果及Git提交／遠端核對另存WORK receipt，不回寫target01原始凍結。

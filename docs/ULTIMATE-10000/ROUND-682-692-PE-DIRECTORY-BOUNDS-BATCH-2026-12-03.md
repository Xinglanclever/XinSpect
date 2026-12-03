# R682–692：PE宣告目錄與RVA視窗

日期：2026-12-03，Asia/Singapore。來源3.36，不發版／tag。Root單獨覆核、實作與集中驗證，不啟動或重啟Agent。十一個修正位置屬PE視窗、匯入走訪及消費端錯誤三個相連家族，不是十一個獨立缺陷或U10000完成率。

| 位置 | 修改 |
|---|---|
| R682 RVA membership | 以差值比較範圍，避免VirtualAddress+maxSize的uint終點回繞。 |
| R683 Optional header | 先驗magic的2-byte域與宣告header的input視窗，不借用後續內容。 |
| R684 固定欄位 | PE32／PE32+各自96／112 bytes；合法零目錄header不再錯拒。 |
| R685 目錄數 | 先讀NumberOfRvaAndSizes，0／1項時不碰未宣告import index1。 |
| R686 宣告header域 | import index1須完整位於SizeOfOptionalHeader內；section table亦按剩餘域驗證。 |
| R687 匯入基礎形狀 | 真正0／0保持沒有import；非空地址／長度不足明確Fail。 |
| R688 目錄長度 | 20-byte descriptors與終止項不可超出importSize借其他bytes。 |
| R689 終止項 | 五DWORD全零才終止；非空descriptor缺DLL Name RVA不默認全零。 |
| R690 raw域 | 每個完整descriptor須由同一raw section與file支撐，名稱RVA未對映明確Fail。 |
| R691 走訪預算 | 最多64個descriptor、RVA步進先在ulong域驗證，不按成功名字才計數。 |
| R692 消費狀態 | DriverInspection.Summary收到Parsed=false明確ReadError／Unknown trust／nullnumeric並保留原因。 |

## 來源、消費鏈及相容性

base3d057bab。精確原檔、hash、Root自行覆核及後來consumer scope expansion見WORK/next-defects/pe-directory-bounds/v1/。Production只改PeInspect.cs與DriverInspectionFactsService.Summary唯一失敗分支，無loader／native I/O或驅動風險變更。R692是集中測試前靜態追到的默認Present缺陷，不冒稱已先實跑紅燈。

Primary為Microsoft Learn官方PE Format已下載HTML282122 bytes，SHA-256 3084e8271637207c3e804a78f7b20ff341fd45b5ffb805ce57bf19db22aabee1；頁面metadata引用commit55e845e9f3a6a3261f59a2f460f61edc25ffcdd5，ms.date／updated_at為2026-09-10。這是HTML與頁面revision metadata，不稱已下載Git blob或最新全部PE規格。Optional Header段要求以SizeOfOptionalHeader及NumberOfRvaAndSizes限制特定目錄probe；Import Directory段列20-byte五DWORD及全零終止；Section Data提供raw範圍定義。原下載、抽取文字、完整provenance與GitHub API 403 rate-limit失敗均保留，未重試同一失敗API。

正式消費為DriverInspectionFactsService及既有UefiPeModuleFactsService／CollectFromBytes。舊PeInspectTests金標雖填import資料，卻未宣告NumberOfRvaAndSizes；只補為16（0xF0 header確有16項），原機器／子系統／匯入與service斷言全保留。公開結果constructor、max(VirtualSize,RawSize)、未知型別、訊號掃描、64項顯示cap與64字元DLL名稱cap保留。

超過64 imports仍為既有顯示subset，未將該上限變成整檔損壞；未宣稱完整格式驗證／依賴完整性或驅動真偽。header RVA映射、重疊section仲裁、名稱終止／raw邊界及coverage metadata另待核。前批UEFI section coverage與過強全數／absence字樣亦仍待處理。

## 驗證安排與界線

新增PeDirectoryBoundsTruthTests直接調用ContainsRva與Inspect，涵蓋uint高位、PE32／PE32+最小header、宣告count0／1與bait、header跨界、目錄截斷、raw跨界、全零／非全零終止、高RVA與回繞、64項cap、注入驅動ReadError及UEFI Unknown。既有PE與UEFI格式／消費、新前批fixture及來源公開文件scanner一併定向。

按使用者要求集中一次測試／CLI建置，實際按TRX記錄、原始失敗保留，必要時只補close。完整全綠基線仍R432–441實跑12,094/12,094，不由定向／新增案例推算；所列輸入hash不是全庫／DLL freeze，DLL僅回合末觀察。無RealHardware／驅動實載／SPI或平台矩陣驗收。R364 blocked、DWPD期間／精度deferred。

來源AST：739服務／1,909 C#／866測試檔；8,194 Fact（含7 Property）＋1,139 Theory＝9,333方法。

## 集中執行結果

pe-directory-bounds-batch-target01：測試專案／CLI建置exit0（80／6警告、0錯誤）；TRX實跑385/385、0失敗／略過。新增PeDirectoryBoundsTruthTests 51/51，既有UefiFvTests 15/15、UefiPeModuleFactsTests 12/12、PeInspectTests 13/13與前批DecoderOffsetBoundsTruthTests 37/37通過。含宣告目錄／高RVA／驅動ReadError與UEFI Unknown整合；仍是合成映像／managed入口，非SPI真硬體或全平台矩陣。

TRX SHA-256 461a94dbace8d1c692b6e74d4f99df611589c7aae10d9e59a94bb079fd19c408；開始2026-12-03T23:50:17.1669155+08:00、結束2026-12-03T23:51:13.0275381+08:00。14個所列task輸入前後hash零漂移；不是全庫或DLL freeze，DLL僅回合末觀察。scanner export／ledger均119個精確身份、零新增／移除，ledger未寫，SHA-256 737fec1dee9403c348cd75beec4b6e72f3c98bcc0880fbf344ec946d7f474732。原始命令、TRX及qualification在WORK/evidence/pe-directory-bounds-batch-target01/與WORK/pe-directory-bounds-batch-target01-qualification.json。

Root逐檔自行覆核，沒有Agent或獨立reviewer。最終文字以一次必要close01來源／公開文件／SpecRef／scanner守門驗證，沿用同一建置產物，不另跑full；實際結果另存WORK/evidence/pe-directory-bounds-batch-close01/及WORK/pe-directory-bounds-batch-close01-qualification.json，不預填尚未發生的結果。本批不是新的full基線。

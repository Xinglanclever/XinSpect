# R392：MCFG 邏輯映射衝突與 ACPI 拒解真值

日期：2026-12-01，Asia/Singapore。基底為已推送的 R391 aa3a5d7d25aa5d5fbca854e5a43df3de442bbfe6。來源版號維持3.36，不建立Release。

## 需求與範圍

原 MCFG 解析器只驗單筆範圍，三個 ECAM 消費端取第一個匹配；同 segment／含首尾相交的 bus 範圍若有不同非零基底，輸入順序便決定授權地址。R392 在單表及跨表整批驗證此歧義，以 ConflictingEcamAllocation 拒絕整批，沒有截短、修復或選任一勝者。相同基底的重複／重疊、相離 bus 範圍、不同 segment 及不授權的零基底描述仍保留。

修改為 XinSpect.Decoders/AcpiTable.cs 及 EcamAerService、PciCapabilityFactsService、PcieConfigAccessFactsService、AcpiTableService。AER、capability、config-access 全在任何 MMIO 前驗證整批 MCFG。config-access 仍保留獨立 legacy DWORD。ACPI count/list 對無效 MCFG 回報 ReadError、空文字與null numeric，沒有把拒解變成成功零；有效零條目保持Present zero、沒有表保持NotApplicable，有效多表全部計入。原描述順序／重複計數保留。

生產接線是 EvidenceCollection 的 Win32AcpiTableSource → EvidenceLabService.LoadAcpi／LoadPcieAer／ReloadDriverBackedFacts → 既有四個服務。這是靜態追蹤；本輪回歸使用合成表及假 MMIO，不執行實體硬體，也不擴大原掃描範圍。

## 來源、政策與限制

保存的 EDK2 edk2-stable202511 MemoryMappedConfigurationSpaceAccessTable.h 支持欄位布局；Linux v6.18 mmconfig-shared.c 支持 segment／含首尾bus查找及 bus-0 基底算式。整批拒絕是本程式保守授權政策，不歸因為 Linux 或 PCI 規範的強制行為。完整 PCI-SIG／ACPI 規範原文與精確繼承章節尚未重新取得，不虛構 ECN 日期。來源URL／SHA及靜態獨審位於 work/u10000-20261201-night/next-defects/mcfg-overlap/。

此輪不驗實體視窗別名、alignment、MAXPHYADDR、保留區／資源所有權、host-bridge quirks、_CBA、韌體正確性或完整多segment盤點；聚合基數／來源取得仍未顯式限額，阻塞provider及來源原子性亦未解。不同segment或相離logical bus可以映射同一實體地址，已另備候選，未套用／未驗，不得由本輪綠燈宣稱完整MMIO安全。McfgPrimaryEcam既有文件說segment0但選首筆的另一不一致亦未修。

## 原 API 反證、整合與正向驗證

五份正式生產檔在套用前逐一符合候選捕獲基線SHA；只先加入最終回歸測試，literal R391來源負控制r392-negative01實跑29案：5通過／24預期失敗、0略過，2,554輸入及5 DLL零漂移，build exit0／test exit1。三個消費端各有獨立四例，不會因另一個斷言先失敗而漏測；每個明確斷言零MMIO，capability要求九個已知鍵，config-access保留三鍵／一次legacy讀值。此失敗是反證，不是成功產品驗收。

隨後只以五份基線到候選的narrow patch經git apply --check套用，各正式檔SHA逐一等於候選。沒有用完整mirror覆蓋或修改掃描器規則。r392-target01 fresh建置測試及CLI後，指定MCFG／AER／capability／config-access／ACPI／property／synthetic／SpecRef／decoder守門實跑229/229、0失敗／略過，2,554輸入及8 DLL零漂移。29個新案例均含在其中；它們是注入／純解析邏輯證據，不是實機驗證。

完整TRX、result.json、source-freeze及日誌保存在 work/u10000-20261201-night/evidence/ 各同名目錄；整合映射／patch與receipt位於候選目錄。獨立靜態審查沒有發現窄範圍阻擋，但不是執行證據。

## 完整回歸與後補文件狀態

前置r392-prefull01 fresh建置測試／CLI，聯合MCFG與文件／scanner／CLI／治理守門實跑630/630、0失敗／略過，2,555輸入及8 DLL零漂移；包含29個本輪新案例。新scanner導出167筆與R391 ledger完全同鍵／指紋，每個既有metadata不變，沒有修改ledger或掃描規則。反射／文件守門核對來源739服務／1,831 C#／788測試檔、7,737 Fact（含7 Property）／658 Theory／8,395方法；與執行案例及U10000完成率分帳。

**fresh full01完整回歸實跑10,892/10,892、0失敗／略過，2,555輸入及8 DLL前後SHA-256零漂移；測試／CLI建置exit0、警告46／6。TRX為2026-12-01T08:31:37.0193384+08:00至2026-12-01T08:36:17.0500190+08:00。** 完整TRX、result與source-freeze在evidence/r392-full01，29個新MCFG案例全部通過；受測輸出bin/U10000_20261201_r392full01/。runner末行原文另保留test.log。這是當次既有斷言通過，沒有實機MMIO或完整平台矩陣驗收。

full後才依真實counters更新baseline及公開現在式數；fresh postdocs01另建測試／CLI並實跑630/630、0失敗／略過，2,555輸入及8 DLL零漂移，包含CommunityDocs及兩官方generator checks。TRX為2026-12-01T08:37:03.4335154+08:00至2026-12-01T08:37:29.7847026+08:00，證據另存evidence/r392-postdocs01，不回寫full01 freeze。 百科Part11相對R391 HEAD保持原bytes；新full不改寫歷史R391、負控制或前置證據。

## 下一項證據

完成後補文件最終確認後精確提交推送。下一批實體別名與授權預算候選維持獨立；產品／平台摘要假零亦在候選獨審。R364 AuditLog仍blocked，DWPD零估值仍因期間／精度契約暫緩。不發版、不動無關未追蹤檔。

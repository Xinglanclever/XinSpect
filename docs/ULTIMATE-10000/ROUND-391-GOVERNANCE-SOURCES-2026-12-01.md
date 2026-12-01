# R391：三個治理摘要的來源缺口與假零修正

日期：2026-12-01，Asia/Singapore。起點為 R390 commit 77ade8e55836ec9513cd989b9a6efef0b206c10b；已核對 origin/main 相同。來源版號維持 3.36，不建立 Release。

## 需求、定義與生產範圍

ReadRas、ReadUwp、ReadVrr 原本只有四個常數零，沒有採集來源，卻經 RasFact／UwpFact／VrrFact 以 Present／Reported 發布 numeric 0。這不是確認後的空集合。本輪依工程憲法及 METHODOLOGY 六態契約修補，保留 mem.ras.summary、pv.uwp.summary、gd.vrr.summary、公開 positional records、delegates、方法簽名與十把治理鍵。

預設缺提供者為 NotSupported／Unknown trust／null numeric；已提供探針回 null 維持 ReadError。明確 UnauthorizedAccess、Security、WMI AccessDenied、Win32 code5 或 E_ACCESSDENIED 為 InsufficientPrivilege；一般失敗、取消與負計數為 ReadError，原因不含原例外私密內容。真實提供者的有效零保持 Present／Reported；不假設四欄是互斥分區，也不創造跨欄總和限制。成功文字保留四欄值與來源限制；來源更新時間及採集通路／路徑綁定未驗證。

既有 SMBIOS Type16／17 解碼沒有完整 patrol scrub／配對計數定義；AppX 簽章摘要不是 manifest 權限分類；顯示卡、EDID 及登錄設定不能代填同路徑 VRR 能力與目前啟用。既有能力保留，三個採集器仍未完成；本輪沒有新增硬體讀取。

靜態生產鏈為 CollectGovernance → CollectPublicationBatch → EvidenceCollection 共用 usermode graph → EvidenceLabService.CollectPlatformGovernance → AllFacts → HardwareSnapshotService。回歸透過既有記憶體發布 seam 驗證三鍵、六態與 JSON numeric null；它不執行完整預設 Collect 或原生 CLI，不是硬體矩陣驗收。R390 驅動區段與其他七個治理 fact 的語意保持原樣。

## 原 API 負控制與整合過程

- r391-negative01：只加入原 49 案回歸至 literal R390 來源，18 通過／31 預期失敗、0 略過；2,552 輸入與5 DLL零漂移。缺來源、負計數與拒權分類被攔截；有效零及其他相容控制保留。
- 獨立靜態覆核後補強來源標示、非互斥計數與 WMI fixture 的 ErrorCode 斷言。r391-negative02 使用最終52案及完整原 R390 source bytes，18通過／34預期失敗、0略過；2,552輸入與5 DLL零漂移。三項新增失敗為原來源文字尚未明示提供者與來源時間；非互斥計數本身仍通過。還原收據確認候選來源逐bytes回復。
- 原 candidate.patch 使用CRLF而正式來源為LF，git apply --check先拒絕。僅將候選patch換行正規化為LF後檢查並套用三個範圍，未用完整mirror覆蓋來源。另把提供者null原因改為使用者可理解的具體缺口，沒有在產品文字顯示API相容性細節。
- r391-scanner01：fresh建置exit0；唯一scanner守門如預期失敗，導出167個唯一命中。原ledger170筆恰好移除ReadRas／ReadUwp／ReadVrr三個原指紋，沒有新增命中；剩餘167筆的Status／Reason及指紋全部相同。工廠ReadDriverSignatureStates保留R390的by-design身份。精確更新ledger與守門，不放寬掃描規則。

上述原TRX、result.json、source-freeze.json與日誌位於 work/u10000-20261201-night/evidence/ 各同名目錄；patch正規化、負控制還原與scanner對帳另保存在 next-defects/governance-stubs/。兩份來源獨立靜態覆核不當成編譯、執行或原生驗收。

## 正向驗證與完整回歸狀態

r391-focused01以fresh輸出建置測試與CLI，實跑401/401、0失敗／略過，2,553輸入及8 DLL零漂移；包含最終52治理回歸、43驅動回歸、記憶體發布／失敗、Unknown快照、scanner本體／extension、來源追蹤、三語文件／generator／CommunityDocs及CLI守門。反射／文件守門已核對目前來源為739服務、1,830 C#、787測試檔；7,733 Fact（含7 Property）與650 Theory，共8,383方法。它們與執行期案例分帳。

**R391 fresh full01完整回歸實跑10,863/10,863、0失敗／略過；2,553輸入及8 DLL前後SHA-256零漂移。測試及CLI建置exit0，警告43／6。TRX時間為2026-12-01T08:08:42.6449988+08:00至2026-12-01T08:13:08.3550165+08:00。** runner原始末行保留在test.log；本輪52個治理案例及43個驅動案例均在full中通過。完整TRX、result及source-freeze位於work/u10000-20261201-night/evidence/r391-full01/，受測輸出bin/U10000_20261201_r391full01/。

full後才依真實counters更新baseline及公開現在式數；fresh postdocs01另建測試／CLI並實跑401/401、0失敗／略過，2,553輸入及8 DLL零漂移，兩官方generator checks皆0。TRX為2026-12-01T08:17:33.5442539+08:00至08:17:58.9526812+08:00；證據另存evidence/r391-postdocs01，不改寫full01 freeze。百科Part11相對R390 HEAD的原bytes保持一致；scanner仍167筆，沒有新增鍵或採集能力。

## 未完成與下一項證據

三個實際採集器、明確欄位範圍／實體身份／來源時間、原生取消與平台矩陣仍缺證據；本輪只清除可達假零。R364 AuditLog持久化仍blocked。下一批為MCFG同segment／bus衝突候選：各消費端案例正在獨立化，尚未整合／編譯／執行。跨segment實體視窗別名是另項未解安全問題，不能由本候選的邏輯bus檢查宣稱完整MMIO安全。DWPD零估值仍因期間／精度契約缺口暫緩。

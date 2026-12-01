# R394：產品與平台摘要真值及提供者契約

日期：2026-12-01，Asia/Singapore。基底為已推送 R393 6fd5f6e9f512382a9ae8b636e0421d5b6af27176；來源版本3.36，不發版。

## 定義、修改及範圍

七把既有鍵保留公開 API、Collect 順序及正式 EvidenceCollection → EvidenceLabService.LoadProductPlatform → AllFacts → HardwareSnapshotService 路徑。正式呼叫不供應 provider；現在明示 NotSupported／null numeric，不用常數 UI／截圖／包裝結果或 PerfBudget.All 的指標定義數冒充已量頁面。本輪只修投影，沒有新增採集器、硬體讀取或平台支援。

供應委派卻回傳 null 明訂為這七個產品入口的新 Unknown 語意，不泛化其他服務的 null 契約。Unknown 保留非空狀態文字、具體原因及 null numeric。明確 WS OptedIn=false 仍為 NotApplicable 並隱藏計數，提供者必須在敏感原生工作前實施同意閘門；呼叫委派不等於驗證了同意。行程樹 tuple 沒有同意／簽章欄位。

負計數、非有限／負延遲為 ReadError；明確拒權與其他例外分為 InsufficientPrivilege／ReadError，原因不洩漏原例外訊息。未取得快照及零份基線／零樣本／零已量頁面為 Unknown；有有效樣本的真零保留。沒有加上跨計數分區或不明等式。截圖 scalar 單位改為份；延遲採 invariant G6、原 double 不變，小正值不顯示為零；顯示位數不是準確度。

來源時間、方法、取樣期間、語言清單、雜湊算法、UI 範圍及封裝／本機安裝證據均未由 tuple 證明。包裝未定案是有效宣告，便攜不等於零寫入。前三量保留 Measured、後四量 Reported 只是既有標示，不是獨立驗證或精度／矩陣驗收。

七個 coverage reason 精確替換，ReviewedUncoveredBaseline481、鍵／順序／重複／其他 bytes 不變；百科現行來源／信任及片段、功能參考與歷史規劃更正註同步。百科 Part11 歷史 bytes 保留。

## 反證、失敗與更正

原API negative01 在 literal R393 service／old-tests 上實跑35案：1通過、34預期失敗，0略過。它們是案例與群組斷言，不是34個獨立產品缺陷，也不證明每個群組子斷言都曾失敗。

首次 source git apply 已成功，但 exact hash 檢查因 LF／候選 CRLF 不同而失敗；讀回兩份 normalized bytes 完全相同，再只恢復已獨審候選換行 bytes，收據 r394-integration-recovery.json 保留，不重跑不確定寫入。

target01 fresh測試／CLI建置成功，305案298通過／7失敗，0略過。七個失敗皆在新測試 helper 無條件讀取 JSON availability，違反既有省略預設 Present／null reason 的契約；沒有修改生產 serializer。保留原測試與原TRX，只修 helper 的 Present 預設解讀，非Present仍要求顯式 availability／reason，其他來源、值、信任、單位、時間、numeric與delegate次數斷言不變。

corrected negative02 重新用 exact literal R393 service／old-tests及同份修正後新測試實跑35：1通過／34預期失敗，0略過；唯一通過是明確工作集opt-out。之後恢復 exact reviewed service／old-test candidate。所有上述stage來源／DLL零漂移；原失敗與freeze不覆寫。修改測試及整合收據保存在 work/u10000-20261201-night/next-defects/product-platform/。

完整回歸後的文件收口腳本在八個預定基線／文件寫入後，因 CRLF 段落邊界與 LF-only sentinel 不符而停止。逐檔逆轉預定計數替換後，確認這八個檔案都精確還原為 full freeze bytes；其餘收口段落再另行完成。收據 r394-document-close-recovery.json 保留；這是文件腳本邊界錯誤，不是 C# 或 full 回歸失敗。

## 驗證結果與後補文件

target02 fresh測試／CLI建置後305/305、0失敗／略過，2,559輸入及8 DLL零漂移，含35新案例及12既有產品案例。scanner scan01為13/14，唯一失敗是預期的舊ledger不符；實際export160唯一指紋，相對R393的167恰刪七個指定舊命中、零新增，其餘所有metadata不變。對帳後只將產品服務加入repaired-family守門，未改掃描規則或新增豁免。

前置r394-prefull01 fresh測試／CLI建置後983/983、0失敗／略過，2,560輸入及8 DLL零漂移，包含產品、快照六態、coverage／KeyCatalog、scanner、MCFG、source追蹤與文件／CLI守門。反射／文件守門核實739服務／1,834 C#／791測試檔、7,750 Fact（含7 Property）及674 Theory／8,424方法；不將方法與執行案例或U10000完成率混算。

**fresh full01完整回歸實跑11,088/11,088、0失敗／略過，2,560輸入及8 DLL前後SHA-256零漂移；測試／CLI建置exit0、警告46／6。TRX為2026-12-01T09:22:15.6539786+08:00至2026-12-01T09:26:56.0879407+08:00。** 完整結果含35新產品案例及12既有產品案例全部通過。原始TRX／result／source-freeze／日誌保存在evidence/r394-full01，輸出bin/U10000_20261201_r394full01/；原負控、target01及scan01失敗不覆寫。全套包含既有I/O／temp／native fixtures，不宣稱完全無I/O，也不是新提供者、原生／硬體矩陣或精度驗收。

full後才依真實counters更新baseline及公開現在式數；首次fresh postdocs01為982/983、1項失敗／0略過，失敗是XinSpectCliTests.CLI文字輸出包裝器會跟隨互動中的語言切換之英文EDID翻譯斷言，原TRX與零漂移freeze保留；同一測試獨立fresh執行1/1通過，fresh postdocs02另建測試／CLI實跑983/983、0失敗／略過，2,560輸入及8 DLL零漂移，含CommunityDocs及兩官方generator checks。postdocs02 TRX為2026-12-01T09:43:00.4762655+08:00至2026-12-01T09:43:31.5167058+08:00，證據另存evidence/r394-postdocs02，不回寫full01 freeze。 百科Part11相對R393原bytes310,954及SHA-256 209e83fd2cefd0cb65cde927a6539515a3e14820a649a3a84ee3fb0c3b472f20保持不變。

## 後續fresh重跑與翻譯追蹤

在postdocs02通過後，另行fresh執行postdocs03仍為982/983、1失敗／0略過；建置exit0，2,560輸入與8 DLL零漂移。唯一失敗仍是同一CLI互動語言測試，但這次輸出為nw.icc.summary中文；postdocs01原始失敗則為nw.edid.summary中文。兩份TRX與freeze均保留，不能用postdocs02或孤立1/1結果覆蓋。xunit.runner.json設定測試集合不平行執行；兩把摘要在EnglishStrings.Desktop.cs都有錨定模板。共享UiTextTranslation.Build原設25毫秒有限regex期限，MatchSafely timeout會回傳null並保留原文；證據與該路徑相符，但TRX沒有記錄實際例外，故不把逾時宣稱為已直接觀測。

R395改用NonBacktracking模板及16,384字元輸入上限，超長產品文字保持原文，並在既有CLI測試為EDID／ICC新增精確英文摘要斷言；原聚合無中文與provider原文保留斷言不變。舊focused／prefull證據與postdocs03失敗均保留；完整回歸、fresh scanner及最終文件gate須以新輸出目錄重跑。版號仍3.36、不發release。

不執行新原生採集、深測、驅動安裝或發版。R364 AuditLog 仍blocked；DWPD零估值期間／精度暫緩。完成本輪後繼續 recovery-process-I/O、AdvancedSupplement I/O 及 primary-helper 等各自獨審候選，以實跑結果決定整合，不把候選當已完成。

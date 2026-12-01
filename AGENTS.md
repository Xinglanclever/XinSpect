# XinSpect Agent Instructions

## 目前入口：R395（2026-12-01）

先讀docs/ULTIMATE-10000/HANDOFF-2026-12-01.md及ROUND-395-CLI-TRANSLATION-TIMEOUT-2026-12-01.md，再參照ROUND-394-PRODUCT-PLATFORM-2026-12-01.md。R395現行來源使用NonBacktracking模板及16,384字元輸入上限，超長產品文字保持原文。fresh full04已實跑11,090/11,090、0失敗／略過，2,561項來源輸入及8 DLL前後SHA-256零漂移；測試／CLI建置exit0。fresh postdocs07已實跑983/983、0失敗／略過，2,561項來源輸入及8 DLL前後SHA-256零漂移；full03與postdocs06仍只有TRX／日誌，full02、prefull04、postdocs05及scanner02的DLL map為空，不能把其空漂移陣列解作DLL驗證；scanner02的export仍與160列ledger逐鍵相等且1/1通過。歷史失敗均保留；原故障未直接觀測RegexMatchTimeoutException。來源3.36、不發版；R364仍blocked、DWPD暫緩，recovery／Advanced I/O候選各自獨審實跑後再整合。以下各段依歷史輪次解讀。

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

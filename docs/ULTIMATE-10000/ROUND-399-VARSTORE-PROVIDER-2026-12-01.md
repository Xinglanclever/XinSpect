# R399 UEFI VarStore提供者真值（FW-017，2026-12-01）

## 缺陷、範圍與契約

原VarStoreFact在缺provider時以(0,true)發布零計數及完整性通過，正式LoadFirmwareDeep未供應provider。這是未執行檢查卻假成功的缺陷。本輪只改該producer，保持公開delegate／方法／Collect、16鍵、其他15producer與嚴格snapshot validator。

缺提供者為NotSupported／Unknown trust／null numeric，並明示沒有執行完整性檢查；supplied null沿用ReadError。負count無論旗標為何均ReadError；有效非負count且true為Present／Reported，包括真正零。false anomaly有非空文字、具體原因、Unknown及null numeric。舊false分支本已被HardwareFact正規化且snapshot-valid，候選顯式null只避免矛盾註記，不另算快照拒絕bug。

主拒權依UnauthorizedAccessException、SecurityException、WMI AccessDenied、Win32 code5及精確E_ACCESSDENIED分類InsufficientPrivilege；其他例外ReadError。只露類型名，不露私人Message或由任意innerexception提升拒權。Scalar委派只呼叫一次；沒有提供者內部的ownership／cleanup層或硬取消保證。

來源明示caller provider；count／bool不能證明採集範圍、完整性方法、來源更新時間、類型／容量／磨損、認證／一般分類、完整列舉、格式解析或解析往返。MeasuredAtUtc是投影時間。保留不刪不改、不修復、非安全判決；沒有新增原生UEFI操作。

## 生產消費端及測試邊界

VarStoreFact→Collect→LoadFirmwareDeep→FirmwareDeepFacts→AllFacts／UI／snapshot；共用CLI usermode collection來源可達。新測試只跑公開API注入、特定loader、Create／ToJson及離線CliService singleton，不是完整可執行collector、原生provider或硬體矩陣。Unknown文字／原因與null numeric、各狀態與來源／信任／時間經既有schema保留，零rejected facts。

## 實跑與掃描對帳

- varstore-negative01：literal R398來源e81eae431ffddf0a40d372e7717075bb8a02e954ec2151665c6e2635408fdbff，44案10通過／34預期失敗，2,571輸入／8 DLL零漂移；測試／CLI建置exit0、testexit1。34失敗含多入口與provenance斷言，不是34個獨立缺陷。
- varstore-positive01：exact sealed source4481df7080852084d34e8873ba7741845dd8b528b5a367301e01e9ebeb6a17bd，44/44、0失敗／略過，2,571輸入／8 DLL零漂移。3Fact＋7Theory＝10方法、41InlineData／44案例分帳。
- varstore-scanner01：export157對舊ledger158，guard0/1預期失敗保留。恰移除Services/FirmwareDeepFactsService.cs／FirmwareDeepFactsService.VarStoreFact／constant-default-probe／571f115db36eb744048de160279bce96fd968f6638aa8d858bcc79901bb0cf32。
- varstore-scanner02：fresh1/1，157unique身份等於ledger，零新增，其餘Status／Reason與順序不變，其他15個FirmwareDeep findings保留；741scanner輸入／8 DLL零漂移，綁positive01建置。
- varstore-prefull01：338/338、0失敗／略過，fresh測試／CLI建置exit0，2,571輸入／8 DLL零漂移。
- varstore-full01：fresh測試／CLI建置exit0，事前封存8 DLL後 --no-build --no-restore 無filter實跑11,351/11,351、0失敗／略過，2,571輸入／8 DLL前後SHA-256零漂移。TRX為2026-12-01T18:32:47.1773135+08:00至2026-12-01T18:41:03.7276045+08:00，全部44新案例通過。

每階段rawTRX／日誌／source-freeze／preflight／非空DLL前後map／result.json保存於work/u10000-20261201-night/evidence/。負控與正控純managed注入；broad／full記為unclassified-suite、native_runtime_run=null、dedicated_native_runtime_run=false，不能整體聲稱無nativecalls或當成專項原生驗收。獨審見next-defects/firmware-varstore/INDEPENDENT-REVIEW.md及review/varstore-evidence-review.md。

## 文件與收口

FactCoverageReport、FEATURE-REFERENCE、方法學與百科列明缺collector及count／bool限制；三語README及百科來源統計由Roslyn核對，兩官方generators核對同源輸出。只有本輪真full合格後才依11351更新baseline／公開目前式數字。fresh varstore-postdocs01 已實跑 338/338、0 失敗／略過；測試／CLI 建置 exit0，2,572 項輸入及8 DLL前後SHA-256零漂移。TRX為2026-12-01T18:45:01.7796684+08:00至2026-12-01T18:45:45.9306928+08:00；證據見 evidence/varstore-postdocs01/。此後補 gate 與full01分帳，不改寫full01 freeze；最終收口文字另由fresh gate驗證。

百科Part11歷史bytes保留。來源3.36，不建立release／tag。只精確提交推送本輪任務檔，不納歷史未追蹤資料。UX-009 CrashReport另批候選未整合；R364AuditLog仍blocked，DWPD期間／精度契約暫緩。方法數、實跑數及scanner debt均不是U10000完成率。

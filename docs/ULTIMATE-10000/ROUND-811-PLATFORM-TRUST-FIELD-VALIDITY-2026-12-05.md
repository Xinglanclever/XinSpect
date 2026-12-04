# R811 PlatformTrust欄位有效性（2026-12-05）

缺少服務清單原本會顯示成「無」，轉型失敗／負數／浮點也可能塌成空清單或正常代碼。現在null／無效整欄保留未知，單維uint32範圍整數與真正空清單／[0]保留，複製有效清單後使用。服務碼6改為核心堆疊保護稽核、7改為Hypervisor-Enforced Paging Translation，原兩個顛倒預期同步更正。

CodeIntegrity原本把未知mask列成未啟用或靜默略掉。現在已知與未識別mask並列，只有rawOptions0才稱未啟用。PlatformTrust原生wrapper接同一個可注入query，先填8byte結構，只有status0、returned8、header8才讀Options；失敗／長度不符／例外明列未知，任意例外訊息不回顯。R809CPUID／VBS／TSC來源範圍不變。

Microsoft SDK NtQuerySystemInformation原件HTTP200，metadata日期2018-12-05，SHA256 47dd6f329e88cabe0f7e53cc90c46fa571d266dfe1f1333bee7f7376acb757af：兩個ULONG、callerLength與實際ReturnLength。Windows隨附MOF／MFL的6／7列對照原件亦保存。固定8byteguard是本路徑能驗的界線，不宣稱未來ABI或所有平台；未知位元未猜語義。先前commentary無可用web標記撤回，以落盤原件及spec-qualification.json為準。

原公開API red01為3/10通過、7失敗；三個真空／零值正對照保留。單次target01 **169/169**，0失敗／略過，37新展開案例／15方法全過。27個新collection案例包含清單型別／完整性／buffer複製、實際共用wrapper的status／returned／header／失敗與未知mask；這是注入，不是ntdll／WMI實機。三個既有測試方法只修null及6／7的錯誤預期，其餘斷言保留。

測試／CLI Release建置exit0，83／6 warnings、0errors；2770輸入與8DLL前後hash零漂移，README13未變，scanner／ledger120精確一致且帳冊未改，HTML／diff0。測後HANDOFF與本MD另核，不為文件重跑測試／full。TRX SHA256 f38df8e66939e91d75ec42e39a380c1ab41a44ac9f5eb8c62db1a63d6ff64de7；red 0b8a221ba71ffe4bfc34af9c6f5f52f092c26478b26259657e02f263370c2e59。原件／logs／freeze／source存WORK相應evidence與next-defects/platform-trust-field-validity/v1。

作者單獨覆核實際callsite、記憶體finally釋放、status／size／header先於解碼、未知mask、完整清單與英譯。沒有Agent、獨立審查、WMI／ntdll／硬體矩陣證據。這是既有CPU/PlatformTrust資格消費者修補，新增U完成宣稱0，全段去重驗收總數未知。BackendEnvironment仍有忽略returned的另一路；PlatformTrust scalarToUInt與WMI生命週期、其他Virtualization頁面推論仍待查。

最新actual full仍R78915116/15129、13失敗；後續定向不替代full，五README檢查按禁改保留。R364blocked／DWPDdeferred與既知五列最小驗收缺口不變。Root單獨，Goalactive/no-budget/native-default-compaction，max／重連20政策非runtime認證；README／3.36不變、不release-tag，MAIN原dirty／untracked保留。十檔交付以正式收據為準。

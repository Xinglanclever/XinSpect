# R780：系統卷冊目標未知及原生失敗原因

2026-12-04，UTC。based2a2543d265d4e128f81e6992b97d22d62f3f626，來源3.36。固定U996–1000既有路徑及其共用前置修正，沒有新增U序號。Root單獨，禁止Agent；README十檔不改，不release／tag。

原SystemVolume在推不出系統路徑時猜C:，可能讀到另一個卷冊仍標系統碟。現在只由Environment.SystemDirectory取得絕對本機磁碟機根，未知便回null；boot沿用同一解析器。內部純接縫驗證本機絕對根，保留大小寫正規化；drive-relative、UNC、NUL、空白及未支援的extended路徑保持未知。未知不是卷冊不存在，不發CreateFileW、讀取、配置或FSCTL。兩探針的resolvePath注入可驗null與非C:，預設生產resolver沒有改成猜測。

VolumeProbeResult／BootSectorReadResult新增選填FailureReason與TargetUnknown。未知目標保持Unknown、非空尚未確認文字、null numeric與未發I/O的具體原因，不造Win32錯誤碼。真正CreateFileW／ReadFile／DeviceIoControl失敗即使GetLastError為0也保持ReadError與階段原因，不變成短讀、不報正常資料；權限錯誤5仍InsufficientPrivilege。native錯誤或明示失敗優先於看似完整Data，MFT不外流driverSide。既有USN共用分支遵循相同優先序，1178與1179分類保持；沒有新journal內容讀取或範圍外能力。

原始TRX確認新增12方法（8 Fact、4 Theory），共30案例通過。包含14種路徑、未知目標零I/O、D:路徑傳至原生開檔、錯誤碼0的失敗階段，以及完整buffer不可覆蓋失敗。SafeFileHandle均是假handle、不擁有OS handle，原生讀取及FSCTL是假實作；沒有讀真卷冊。既有原生資源生命週期、長度與解碼有效性守門沿用。

乾淨8361 Fact（含7 Property）＋1311 Theory＝9672方法；主樹含native候選為8376＋1323＝9699。739服務／1910 C#／867頂層測試檔不變，均非案例數或U完成率。集中clean-target01實跑324/324、0失敗／略過，測試／CLI建置exit0。新增30案例，boot101、native probe38、MFT事實45及既有decoder／系統碟定位／來源／文件／scanner守門。33列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119身份與ledger一致、零增刪、ledger未寫。兩官方generator checks0。證據WORK/evidence/ntfs-volume-path-failure-clean-target01/及同名qualification；未跑full、實機或像素驗收。

未跑full、原生卷冊或像素；同步I/O沒有硬取消保證。原memory-native／WPF失敗及dirty／untracked全保留，full基線12094，R364 blocked、DWPD deferred。U1–1000未證實全部完成。現行原生預設自動壓縮，舊85%／219640與等待compacted才可工作的人工門檻不適用。

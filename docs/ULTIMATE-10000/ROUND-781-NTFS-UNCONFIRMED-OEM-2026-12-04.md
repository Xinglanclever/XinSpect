# R781：卷首 OEM 欄位未確認不等於檔案系統不存在

2026-12-04，UTC。base89ce60718a15d61cad8776817dca7a820dd39e8b，來源3.36。固定U996–1000既有BPB辨識及MFT前置的修bug；沒有新增U序號、檔案系統探測器或原生查詢。Root單獨，禁止Agent；README十檔不改，不release／tag。

原邏輯只憑OEM不是NTFS就回NotApplicable。相同前綴也可能來自損壞的NTFS開機欄位，這份證據不能證明本機不適用。現在兩把既有boot事實都保留Unknown、null numeric、尚未確認文字及明列無法區分非NTFS與損壞的原因；不解後續BPB或MFT欄位，不把猜測當不存在。開檔／讀取錯誤、未知目標及短讀優先序保持。

只呈現已讀緩衝的八個OEM原始位元組。安全可列印ASCII保留；控制字元、非ASCII、反引號與markup字元以逐byte轉義顯示。高位bytes不因ASCII取代成問號而失去證據；不把相鄰開機碼或卷序號複製進理由。轉義是原始bytes呈現，不是假稱格式已解碼。

原EXFAT案例改驗Unknown並更名，加上null numeric／Unknown trust及損壞歧義斷言；更名不算新增案例。原始TRX確認新增2方法（0 Fact、2 Theory），共15案例通過。12種byte測試涵蓋NUL、控制、高位及markup，另3個案例走實際HardwareSnapshotService.Create／ToJson，驗兩鍵保留、Unknown、null numeric、理由及零拒絕。全為合成輸入，不讀真卷冊。

乾淨8361 Fact（含7 Property）＋1313 Theory＝9674方法；主樹含native候選為8376＋1325＝9701。739服務／1910 C#／867頂層測試檔不變，均非案例數或U完成率。集中clean-target01實跑339/339、0失敗／略過，測試／CLI建置exit0。新增15案例及既有EXFAT誤判案例修正，boot116、native probe38、MFT事實45及來源／文件／scanner守門。34列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119身份與ledger一致、零增刪、ledger未寫。兩官方generator checks0。證據WORK/evidence/ntfs-unconfirmed-oem-clean-target01/及同名qualification；未跑full、實機或像素驗收。

未跑full、實機或像素；不宣稱NTFS缺席已驗證。原memory-native／WPF失敗、dirty／untracked全保留，full基線12094，R364 blocked、DWPD deferred。U1–1000未證實全部完成。原生預設自動壓縮，無人工比例門檻。

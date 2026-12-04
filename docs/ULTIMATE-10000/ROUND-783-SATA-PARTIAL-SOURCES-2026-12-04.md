# R783：SATA 三來源失敗與本次部分結果

2026-12-04，UTC。base09091b632e018f61c613d3234dab3bd46bffc10d，來源3.36。固定U908–910（U10-AT-0013／0014／0015）既有SATA消費端前置修bug；不新增ATA能力或U完成數。Root單獨，禁止Agent。README十檔不改，不release／tag。

原ReadSataDiskNames吞掉次來源錯誤，讓空／部分型號集看似正常；任一主來源例外也會阻斷其餘來源並抹掉本次已觀察列。現在生產ScanAll將Win32_PnPEntity、MSFT_PhysicalDisk與Win32_DiskDrive分別執行並記錄六態、已觀察候選數與固定原因。中途或清理失敗保留已讀prefix，其餘來源照常嘗試；次來源已有的型號線索仍可用，但同型號不保證實體身份。權限不足與讀取錯誤分開；未列出候選不能證明沒有硬體。

三來源的searcher、query collection及逐列ManagementObject明確Dispose。每來源最多處理4096列、5秒單調鐘合作式預算，WMI也設定Timeout及forward-only單列block。列舉器可能在檢查前已取得下一列，其欄位不處理；自然結束的4096列查詢不被誤判截斷。同步Get／MoveNext／Dispose仍可阻塞，預算不是硬取消、無硬性牆鐘上限，也不自動重試。來源依序讀取而非同拍；來源更新時間未知。注入回歸不證明原生WMI資源生命週期或硬體矩陣已驗收。

RefreshAsync在任何屬性通知前以Interlocked取得唯一執行權；刷新即清上次列／摘要，失敗不留舊成功。每來源的部分結果與缺口經既有Summary／Status繫結直接顯示；未預期掃描失敗只公開固定原因，不轉出原始exception.Message中的私密路徑／識別。失敗後可明確重新掃描，未提供強制取消或背景無限續發。

原始TRX確認新增10方法（6 Fact、4 Theory），共19案例通過。涵蓋三來源各自權限／讀取中途失敗、讀首列前失敗、COM權限分流、合作式列數／時間邊界、provider逾時、完整空查詢的範圍語意、真刷新清舊／單一執行／失敗再試、通知重入及實際SataAnalysisView摘要繫結。畫面fixture不附Window、不發Loaded、不建MainViewModel，不觸發原生WMI，也沒有像素認證。

乾淨8369 Fact（含7 Property）＋1320 Theory＝9689方法；主樹含native候選為8384＋1332＝9716。739服務／1910 C#／867頂層測試檔不變，均非案例數或U完成率。集中clean-target01實跑143/143、0失敗／略過，測試／CLI建置exit0。新增19案例含三來源失敗與真刷新／實際摘要繫結，既有SATA／PCIe／ATA及來源／文件／scanner守門。34列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119身份與ledger一致、零增刪、ledger未寫。兩官方generator checks0。證據WORK/evidence/sata-partial-sources-clean-target01/及同名qualification；未跑full、實機或像素驗收。

未跑full／實機／像素；完整全綠基線12094，原memory-native／WPF像素失敗及全部dirty／untracked保留，R364 blocked、DWPD deferred。原生預設自動壓縮，不按上下文比例停工。完成單批不代表固定U1–1000全部完成。

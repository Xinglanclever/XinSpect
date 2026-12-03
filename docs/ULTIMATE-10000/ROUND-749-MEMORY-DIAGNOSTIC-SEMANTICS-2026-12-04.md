# R749：記憶體診斷的帳面、分位數與有效輸入

2026-12-04，Asia/Singapore。base 1ef4dfb374319d60e46fa921315650d9b3be0564，版本3.36。固定U1–1000尚未證實全完成，本批只修既有規則，不按R編號增加完成數。禁止派遣／fork／恢復Agent，Root單獨續作；不改README、不發版／tag。

使用者指出的認可與實體混淆在目前BottleneckAnalyzer分支仍成立：舊建議雖說不是當下寫盤，卻又斷言頁面一旦使用就降至磁碟等級；使用率門檻也直接推論已搬到分頁檔。現在只報告帳面比較與使用率警示，明列要對照同時段分頁I/O與工作集。認可大於實體改為Warning／65的帳面提示，沒有新增效能量測或實體駐留推算。歷史尖峰仍僅對目前實體比較，不能還原當時實體配置；允許歷史尖峰高於目前認可上限。

P95高分位不證明一直滿載，也不保證加容量改善；門檻相等改稱已達到。多個findings的排序只表本引擎優先度，不推定因果。這些是同一記憶體證據鏈的界線修正，並非新增功能數。

純規則對百分比與門檻驗finite及0–100，容量驗finite／非負，物理總量及認可上限須正值。當前認可不能超過同次上限或歷史尖峰；已提供的帳面欄位非法／矛盾時不生成帳面比較。缺值列入Unknowns，非法即時容量不塞入Evidence，無效使用率不算live類數，無效帳面不算深入資料。真正零、相等、缺上限但有效的局部比較與缺目前認可但有歷史尖峰均保留。

本批只修改Services/BottleneckAnalyzer.cs與既有Tests/BottleneckAnalyzerTests.cs，不改採集器或硬體。既有未提交的歷史Peak文字修補一併重新驗證；其餘記憶體native／WPF候選保留，WPF空白像素尚未通過。新測試12方法、35展開案例，測真實規則入口與邊界，不做實際清理或壓力負載。

定義沿用已封存Microsoft PERFORMANCE_INFORMATION（CommitTotal為已認可頁、CommitLimit為目前認可上限、CommitPeak為開機後尖峰）與本計畫公開方法學。封存來源與hash在memory-native-user-review/v1/PROVENANCE.json；本批基底與intake在memory-diagnostic-semantics/v1/。SensorService.MemLoad缺失回0並由BottleneckFactsCollector照抄另列下一批線索，未在本批修復，不能把本批finite邊界冒稱已解決缺值來源。

主工作樹已執行 memory-diagnostic-batch-target01：測試與CLI建置exit0；132/132通過、0失敗／略過，20個列定輸入前後SHA-256零漂移。Bottleneck整類55項（本批新增35展開案例）通過；scanner／ledger119個精確身份一致、零新增／移除。證據在WORK/evidence/memory-diagnostic-batch-target01/及同名qualification。這是混合目前記憶體候選的開發樹證據，不是乾淨交付或完整全套。

為避免混入尚有WPF像素失敗的記憶體候選，從上述base建立Root單獨使用的乾淨Git檢出，只複製兩份C#，再從該檢出原百科更新對應統計與生成HTML。乾淨交付來源8214 Fact（含7 Property）＋1162 Theory＝9376方法；主工作樹包含另外27個未提交記憶體方法，為8229＋1174＝9403。兩者都不是功能完成數；739服務／1910 C#／867頂層測試檔不變。乾淨檢出已完成必要收尾 memory-diagnostic-clean-close01：測試與CLI建置exit0（80／6 warnings、0 errors），79/79通過、0失敗／略過；Bottleneck55、ReadmeStats15、DocsHtml7與TrackedSources2。15個列定輸入前後SHA-256零漂移，TRX原時間與hash見同名result及qualification。來源方法表由該檢出的反射一致性守門驗證，沒有混入另外27個記憶體候選方法。兩份C#與live target01 exact bytes相同。

最近完整全綠仍R432–441的12094/12094，並非本批full。原記憶體target02 274/275、core03 193/193、close03 70/70屬不同回合；WPF失敗保留，不把定向結果拼成完整全綠。README原bytes保持、版本3.36、不發版／tag。SensorService的缺值來源另批處理。

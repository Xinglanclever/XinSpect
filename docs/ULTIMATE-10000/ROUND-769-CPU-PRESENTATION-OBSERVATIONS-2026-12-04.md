# R769：CPU總覽負載／溫度／時脈的發布與缺值

2026-12-04，UTC。base d35f7990e4b6ee40bac2faec8f57e1d98bf839f1，來源3.36。Root單獨實作／覆核，禁止Agent；README十檔不改、不release／tag。修既有consumer，沒有新增ordinal或U1–1000完成宣稱。

SensorService的CPU總覽原直接讀LHM可變cache，pending poll尚未發布便顯新值，failed poll仍顯舊值，缺總負載補0使UI像正常待機。現在負載／絕對溫度／可用核心最高時脈重用既有發布snapshot，保留單CPU、身分／role唯一、單位、六態與單調30秒有效窗。來源更新時間仍未知；時脈並非MPERF／APERF有效頻率或完整核心拓撲認證。

新增CpuLoadValue與HasCpuLoad、HasCpuTemp及CpuClockValue，畫面取nullable或有效旗標。舊double CpuLoad／CpuClock仍以0保相容，工作負載Sample等舊介面尚未增加nullable；不能把相容0當已確認樣本。getter各自讀目前發布frame，不宣稱跨UI多getter原子同拍。CPU電力／bus、GPU／逐核與磁碟rows仍另批。

變更通知移到PublishSensorObservations，失敗發布或同sequence因時間過期仍清舊CPU顯示，並補CpuClock數值通知。兩個總覽錶盤用明示availability，數字與卡點讀nullable load，hero條形缺值隱藏，真0負載仍可用。溫度仍優先封裝、缺則可用核心最高，排除TjMax差值；同步總覽／卡點／CPU頁／新手頁標籤，不再將這條來源固定寫成MSR0x19C。

原始TRX確認新增8方法（4 Fact、4 Theory）共29案例：發布前cache與恢復1、失敗／過期／未來／disposed／身分與多CPU8、真負載0／50／100三例、非法load六例且其他欄獨立、核心絕對溫度fallback1、失敗與同sequence通知1；共享MemoryObservationUi fixture加入實際XAML缺值恢復8及pending／無服務1。全用fake provider，不啟動MainViewModel或硬體。已知值錶盤有620ms動畫，檢查實際binding target與availability；缺值則檢查文字—、單位隱藏、arc清空及動畫停止，不假定固定動畫瞬間。

兩項舊readiness測試原刻意確認scalar可讀pending／failed舊值，本批更新為scalar也拒用，保留原readiness、published frame與provider讀取計數斷言。來源統計乾淨8300 Fact（含7 Property）＋1251 Theory＝9551方法，主樹含native候選27方法為8315＋1263＝9578。739服務／1910 C#／867頂層測試檔不變，均非案例數或U完成率。集中clean-target01實跑1032/1032、0失敗／略過，測試／CLI建置exit0。SensorObservation467含新增20案例，既有共享MemoryObservationUi24含新增CPU實際繫結9案例；原告警／歷史／健康／診斷及超頻序列化／生命週期／負載閘門亦納入。59列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119身份與ledger一致、零增刪、ledger未寫。兩官方generator checks0。證據WORK/evidence/cpu-presentation-observations-clean-target01/及同名qualification；未跑full、實機或像素驗收。

ui-ux-pro-max首次query回傳無關submit feedback／chip reflow，retry Empty States僅一般缺值提示；本次具體行為遵循repo既有memory nullable UI契約。未驗像素、硬體、驅動、完整full或全Windows矩陣；原native與MemoryCleanView渲染失敗保留，full基線12094。長期v2仍0編缺值，R364 blocked、DWPD deferred保留。

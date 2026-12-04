# R775：風扇頁面操作、還原追蹤與錯誤回饋

2026-12-04，UTC。basef57a824e15b67a49c17953d80d1806e24e41d4f8，來源3.36。Root單獨實作／覆核，禁止Agent，README十檔不改、不release／tag。修既有頁面，不新增U序號或硬體通路。原生預設自動壓縮，舊比例停工規則撤銷。

原頁面在手動寫入前ReleaseFor，native拒絕／例外便可能丟失舊曲線控制權；單顆還原例外直接冒泡，全部還原重複經服務和SensorService兩路且失敗靜默。現在實際按鈕共用FanCurveService操作：成功送出、核對綁定／模式／授權後才完成手動轉交；拒絕恢復先前控制權，可能部分生效的例外則保留恢復義務。既有還原未成功前不能新增手動輸出。操作期間Tick／明確操作重入不新增native命令。

單顆與全部還原涵蓋使用者手動控制，全部以attached與owned聯集每顆一次，逐顆繼續、保留失敗並提供重試。撤銷風險模式仍只允許必要還原，不新增手動豁免。過期綁定不寫舊控制器。SetPoint反映經下限／native範圍夾值的成功目標；命令成功不是實際轉速或BIOS控制的獨立回讀。

新增ActionStatusText保留最近明確操作原因與重試提示，放在不隨曲線空狀態隱藏的位置；逐卡按鈕旁綁Fan.ControlError，沿用WarningBrush與折行。WPF LiveSetting=Polite供輔助工具，沒有聲稱已驗真實螢幕閱讀器。服務重綁解除舊狀態通知；測試走同一production BindControlService，無需主VM。

原始TRX確認新增12方法（8 Fact、4 Theory），共19案例通過。含7個實際FanControlView handler／binding展開案例：套用／單顆／全部／關閉閘門失敗與重試、逐卡錯誤文字、缺服務拒寫、重綁移除舊通知；其餘驗轉交、部分失敗、先前恢復債、雙風扇逐顆還原、過期綁定與重入。全部用假IControl／ISensor與provider，沒有真硬體寫入；控制項／繫結證據非像素。

來源統計乾淨8331 Fact（含7 Property）＋1284 Theory＝9615方法，主樹含native候選27方法為8346＋1296＝9642。739服務／1910 C#／867頂層測試檔不變，均非案例數或U完成率。集中clean-target01實跑1274/1274、0失敗／略過，測試／CLI建置exit0。新增FanCurveControlRecovery19案例，該class共92，含7個實際FanControlView handler／binding案例；既有FanCurve24、HardwareOperationGate29、SensorObservation544、共享UI41及發布／告警／歷史／健康／超頻／來源守門亦納入。78列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119身份與ledger一致、零增刪、ledger未寫。兩官方generator checks0。證據WORK/evidence/fan-control-action-feedback-clean-target01/及同名qualification；未跑full、實機或像素驗收。

UI沿用已讀ui-ux-pro-max的Error Recovery／Error Feedback：在操作旁說明錯誤並提供重試，不換主題。風扇RPM配對／來源發布、名稱鍵歧義、native生命週期與硬取消及硬體矩陣仍待後續。原native記憶體候選與WPF像素失敗保留，full基線12094；長期v2仍0編缺值、R364 blocked、DWPD deferred，U1–1000未證實完成。

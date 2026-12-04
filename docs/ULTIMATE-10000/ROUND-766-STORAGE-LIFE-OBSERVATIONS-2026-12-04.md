# R766：磁碟壽命觀測與既有SMART狀態分開

2026-12-04，Asia/Singapore。base 3cc50965ca2fc4c67533346875760afbb2369474，來源3.36。Root單獨實作／覆核、禁止Agent；README不改、不release／tag。固定U1–1000尚未證實完成，這是既有感測／健康診斷的bug修補，不增加ordinal完成數或SMART採集能力。

健康、卡點與升級建議原先從可變StorageRow.RemainingLife讀最低值；升級溫度亦raw rows。失敗前舊值、pending provider快取或UI變動可能當現在，健康前項通知還可使後項跨拍。另查明原健康分支在沒有壽命百分比但cached SMART為Good時，錯寫「S.M.A.R.T.異常」。

新增CaptureStorageLifeSnapshot，從指定發布frame、既有30秒freshness、身份／單位／IsUsable／同名歧義閘門讀原Life binding。Remaining Life直接使用，Percentage Used沿原LifeConsumed方向轉為100-level；真0有效。僅在既有通用百分比合理域下消費，不新增NVMe協定或改寫來源。來源更新時間仍未知；讀不到不回填0、不沿用舊rows。

聚合保留可用上報樣本的最低剩餘百分比與相應名字，不代表所有裝置都有資料；部分缺失不取消其他有效樣本。這是provider上報耐寫度估計，不保證剩餘使用時間。超出既有通用百分比契約的原始protocol值仍是已知限制，本批沒有擴展解碼或認證SMART正確性。

Bottleneck Live與其他觀測共用caller frame；Upgrade的磁碟壽命／溫度helper共用其捕獲frame，無服務清舊facts。Health在第一個item通知前捕獲發布life及另份cached SMART tuple陣列；兩種來源分開，cached SMART明示「既有盤點／來源更新時間未知」，不冒充這輪LHM新採樣。缺life與SMART中立顯示—／Neutral並附未知明細；已有SMART警示仍保留。Good不再寫異常，原嚴重度合併與Score扣分規則不變。

新增10方法（4 Fact、6 Theory），實跑35個新增展開案例通過：方向與真0邊界6、非法6、不可用／歧義8、部分最低值／名稱5、freshness3、cached SMART三態3，以及mutable／pending隔離、caller frame／缺服務、Health重入與失敗不抹cached警示4例。純注入不開硬體／驅動／負載／網路；消費端不增加provider getter呼叫。

乾淨來源8291 Fact（含7 Property）＋1235 Theory＝9526方法，經反射文件守門確認；主樹含原native候選27方法，來源統計為8306＋1247＝9553，未宣稱主樹本輪完整測試。739服務／1910 C#／867頂層測試檔不變，均非功能完成率。

集中clean-target01已實跑825/825、0失敗／略過，測試／CLI建置exit0，新增35個展開案例；50列定輸入零漂移，fresh scanner119身份與ledger一致、零增刪、ledger未寫，兩官方generator checks0。證據WORK/evidence/storage-life-observations-clean-target01/及同名qualification。這是當時定向回歸，不含full、硬體或像素驗收；最近完整full仍12094。長期v2仍零缺值編碼、UI／超頻raw scalar及SMART身分／時效完整矩陣未修；原native／MemoryCleanView像素失敗、R364 blocked、DWPD deferred保留。intake在WORK/next-defects/storage-life-observations/v1/。

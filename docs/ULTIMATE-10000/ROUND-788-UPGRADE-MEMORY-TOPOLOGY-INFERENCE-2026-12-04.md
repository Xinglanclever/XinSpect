# R788：升級建議不再由裝置數推定通道效益

2026-12-04。基底 0c663c6388c647897771449732d97c9aa1ca0d90，版本 3.36。Root 單獨執行，固定 U1–1000，沒有新增 U 完成數。

## 根因與處置

UpgradeFactsCollector 以 vm.Modules.Count 填入 MemModules，另有一段通道文字；沒有清單完整性、控制器通道拓撲、插槽可擴充性或實測效益。UpgradeAdvisor 卻把一個裝置當成單通道，宣稱頻寬只有雙通道一半，並按是否獨顯提高購買建議優先度；這段提前判斷還會蓋過已讀到的 CPU／GPU 使用率訊號。

現在仍保留單裝置的配置核對提示，但改為 Neutral、score20，列明裝置數不能確認控制器通道配置，原通道文字標為未核實。行動改為查主機板手冊、插槽佔用、控制器資料及相容性，移除頻寬翻倍與固定效能增幅；不再因一個裝置直接判為通道瓶頸。CPU／GPU 已成立的判斷可正常顯示。

同一記憶體建議的容量效益改為需依工作負載驗證；16／32 GB 仍是既有產品建議目標，擴充前須查平台、焊接記憶體、插槽與容量上限。使用率證據改稱樣本的 95 百分位，85% 門檻只屬既有提示政策，不足以單獨確認容量是瓶頸。新產品字串及格式化模板有英文翻譯。

## 官方定義與本庫對照

2026-12-04 實際取得 Microsoft [Win32_PhysicalMemory](https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-physicalmemory) HTTP200；原頁及 SHA-256 存於 WORK/next-defects/upgrade-memory-topology-inference/v1/official-sources/。原頁 hash：1691e9d178bfe74c83721914253dd6cbd8ac34dc1982a81082f61271d0981a26。

官方描述的對象是實體記憶體裝置；本庫 Collector 消費的是裝置清單筆數及來源文字，並未讀得一份已核實的控制器通道配置。由此推導「單一列舉裝置不能確認有效通道數與升級效果」，是對資料範圍的限制判斷，不是新增平台支援認證。Type17／WMI 與控制器拓撲分開處理，沒有以模組數填入通道數，也沒有新增猜測後備。

Kingston DDR5 原頁的直接擷取回傳 HTTP403；web 工具沒有返回可用來源標記。該失敗已記入 intake，不把其內容當成已取得並核實的原頁，也不以 DDR5 子通道數認證本機控制器配置。範圍仍是現有建議的錯誤推論，不建立新拓撲採集架構。

固定指派 ordinal354／U10-MM-0049 的保留量仍缺，維持 partial；本批沒有補足該量，也不能以 164 個測試折算 U 完成數。全域 U1–1000 完成狀態總數仍未知。

## 驗證與交付

- 純函式 red01：8/8 失敗，0 fixture error。六種顯卡／通道文字輸入均錯誤提高建議嚴重度；兩種 CPU／GPU 情境被單裝置判斷搶先覆蓋。原 TRX 與 log 保留。
- clean-target01：164/164 通過，0 failed／skipped。既有單模組測試改為六個配置情境，新增一個方法展開兩個 precedence 情境，淨新增 7 個執行案例；包含上一批 29 個數值邊界與既有 collector／語言／scanner 回歸。
- Release 測試與 CLI 建置 exit0（80／6 warnings、0 errors），HTML 同步與 diff check exit0。2,713 個既有 tracked inputs 在驗證期間 drift0，含 13 個 README 名稱檔；ledger119 parity 通過且未改 ledger。
- TRX：WORK/evidence/upgrade-memory-topology-inference-clean-target01/tests.trx，SHA-256 bd302e15887e7076dcff0210c618e209a69ed6e3d2e85c0775c9217b5c767614。此 MD 在集中測試後新增，不在該來源凍結範圍內。

本批作者自行覆核，禁止 Agent。這是集中驗證；完整全綠基線仍歷史 12,094，舊 README 統計失敗保留。README、版本、release/tag 不改；commit／push SHA 以外部 clean-delivery receipt 與 checkpoint 為準。

下一步對目前已提交來源做一次全套結果盤點及凍結對帳，保留所有失敗，不為通過而改 README。之後接續配置頻率與 XMP 建議的適用性缺口。

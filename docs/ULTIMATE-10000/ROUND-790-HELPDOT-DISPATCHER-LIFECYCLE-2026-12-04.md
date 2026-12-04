# R790 HelpDot 執行緒與生命週期修復（2026-12-04）

全域語言／主題事件曾直接同步呼叫 HelpDot.Apply；其他 STA 保留的控制項因此在讀 HelpKey 時拋出跨執行緒錯誤，讓語言及外觀切換中斷。R789 的七項 WPF 失敗共用此根因。

這批將事件更新非同步排入控制項自身 Dispatcher，同一 owner 執行緒仍即時更新。執行佇列工作時再檢查訂閱與 IsLoaded，卸載後到達的事件快照不更新離線節點。Loaded 重新訂閱並套用當前語言；Unloaded、Dispatcher 關閉、已結束的 owner 執行緒都會解除全域訂閱。沒有用跨 Dispatcher 同步 Invoke，也沒有用 catch 吞掉 UI 錯誤。HelpKey 及公開 API 不變。

## 實證

- 新增六個測試方法／十個展開案例，透過真實 Window 載入 HelpDot，擷取實際事件訂閱者並由另一執行緒呼叫；不新增產品測試入口，不改外觀偏好檔。驗證返回時 owner 尚未 pump、tooltip 真正更新及通知執行緒、卸載／重新載入／關閉生命週期。
- red01：舊產品 2 通過／8 失敗。target01：92／94，兩項失敗是測試錯把沒有英譯的 What 說明當作必然翻譯。改用既有「處理器 → Processor」標題；不為測試新增產品翻譯。更正後 red02 仍在舊產品得到 2 通過／8 真實失敗，候選產品逐位元組恢復。
- target02：**94／94 通過、0 失敗／略過**。含全部新十案、R789 原七項 UI 失敗與語言／頁面／HelpCatalog／scanner 相關回歸。兩個 Release 建置 exit 0，測試／CLI 為 80／6 warnings、0 errors；HTML 與 diff check exit 0。
- 驗證期間 2,716 個凍結輸入無漂移，含新測試與十三個 README 名檔；來源、測試及 DLL hash 存於 evidence/result.json。scanner export／ledger 119 個精確身份相同，ledger bytes 未改。
- 綠燈證據：work/u10000-20261201-night/evidence/helpdot-dispatcher-lifecycle-clean-target02/。TRX SHA-256：551bd99d5d38afe1f45a00cd614a249a3e870b63505d9f6825890b6593febfef。

官方 Microsoft WPF threading-model、Dispatcher.BeginInvoke 文件及 dotnet/wpf Dispatcher.cs 原頁已 HTTP 200 保存至候選 official-sources，附擷取日期與 SHA-256。原始碼確認 shutdown state 可跨執行緒讀取，關閉後不能依賴排入工作必定執行。本次只驗這個控制項，不宣稱所有 UI 訂閱者都已完成同樣審核。

本輪是定向綠燈；R789 完整結果仍為 15,116／15,129、13 個原失敗，不能回寫成新全綠基線。五個 README 檢查依指示維持，另一發版 commit 文字斷言待改成行為驗證。Root 單獨、禁止 agent；README／版本 3.36／release／tag 不變，主目錄既有 dirty／untracked 全保留。新增 U 完成項 0、固定 U1–1000 全體驗收總數仍未知。

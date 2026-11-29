# XinSpect v3.36：終端權限、風扇與操作手冊交接

日期：2026-11-30，Asia/Singapore。本輪接續 v3.35；不改寫既有 v3.35 公開資產。使用者明確授權完成後自動提交、上傳與發布。

## 內容與行為

- CLI 每次啟動預設繁體中文；F6 固定繁體 → 簡體 → English → 繁體。明確 --lang／lang 仍有效，CLI 與 TUI 共用會話語言。初始化預設不覆寫桌面語言偏好。
- ExecutionContextStatus 以程序 token 讀身分、群組與提升狀態；Administrators、Backup Operators、Power Users、Users、Guests 及服務帳戶分開辨識，群組啟用、停用及 deny-only 不混用。
- WinRing0 服務以登錄列名及 SCM 查狀態。status／permissions／whoami／ring0 提供詳細查詢；CLI 提示符與 TUI 顯示快取摘要，約五秒刷新。查詢不安裝、不啟動驅動、不改權限。服務狀態不等於硬體讀取成功。
- FanInventoryReader 遞迴子硬體、保留 0 RPM 與無讀值、依 sensor identifier 去重。單裝置更新失敗保留錯誤並繼續其他裝置，不使用舊 RPM 冒充新值。fan 保留完整感測器與裝置名稱，窄視窗可改欄位展開。
- 新 book 主冊 U0–U11 以中英文各自嵌入，WithCulture=false 避免被分成衛星文化資源；簡體沿用呈現轉換。book guide、正文搜尋、TUI 可選章節、新章補全及舊百科書籤均保留。
- 修正主冊最後一節與舊百科的邊界；補齊 Wi-Fi 設定檔摘要的英文模板。
- 終端命令一次性入口接回共用分派；機器格式仍走原 headless 通路，exit 的互動哨兵轉為正常程序退出。
- TUI 持續標示 beta，不保證功能完整或操作完善。

## 實際驗證

- 定向第三輪 permission-fan-guide-target-3.trx：124 通過、0 失敗、0 略過。
- 發布前 v336-prefull-2.trx：98 通過、0 失敗、0 略過。
- 完整 v336-full-2.trx：10,200 通過、0 失敗、0 略過，runner 約四分三十七秒。
- 全套後更新測試基線、版本文件與一次性參數分流，v336-postfull.trx：180 通過、0 失敗、0 略過。未把此定向結果冒稱另一次全套。
- 四種正式 CLI 成品實際執行 39 次：預設繁中、中英主冊、簡體章節、正文搜尋、舊 6.3、管線、錯誤參數、exit、機器格式 capabilities、status 與 fan。
- ConPTY 實按 F6 驗證繁中 → 簡中 → English → 繁中；F2 往返保留英文；TUI 結果頁底部輸入 sta 後 Tab 補全 status 並執行。
- 本機 fan 列出 7 個轉速通道：2 個正轉速、5 個 0 RPM；這是當次本機結果，不代表七顆實體風扇或其他平台覆蓋。
- 本機真程序讀到 Administrator 已提升；WinRing0 服務未註冊。SYSTEM／LOCAL SERVICE／NETWORK SERVICE 等為注入邏輯回歸，沒有宣稱使用各帳戶登入實機跑過。
- 七種可執行檔建置與部署器、驅動編譯完成；部署器進度列／速度／剩餘時間／斷線檢查通過。

保留 permission-fan-guide 初輪、v336-prefull-1、v336-full-1 等失敗證據。首輪完整回歸 10,190 通過、10 失敗；修正版本翻譯、部署器常數、文件統計與新增來源追蹤後再跑全套。成品探針首輪的 stdin 編碼錯誤也保留，修正探針編碼後才完成 39 次驗證。原始 TRX／私密本機輸出留在 obj 與 Tests/TestResults，不隨公開資產上傳。

## 發布與限制

發布矩陣：GUI 兩版、CLI 四版、Bridge、兩種部署器、XsRegProbe.sys、獨立百科，加上兩份新主冊與 SHA256SUMS.txt。中文部署器與主冊都是獨立檔案，無須 ZIP。公開發布及鏡像收據在完成後追加。

未解事項：A17／A19 常數／stub 探針族沒有因本次文件更新而修復；全庫機械化掃描與部分過時文件另列後續。A22 優先序先前已判定為誤報，不重新宣稱修復。分接器與未被 LHM 暴露的風扇通道仍可能無法取得。沒有執行硬體寫入、調速、服務帳戶提權或驅動安裝。

新手冊：docs/XINSPECT-USER-GUIDE.zh-TW.md、docs/XINSPECT-USER-GUIDE.en.md。不再進行說明書字數核對。

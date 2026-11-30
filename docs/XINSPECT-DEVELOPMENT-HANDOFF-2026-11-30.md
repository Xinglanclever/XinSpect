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

## 實際發布收據（2026-11-30，Asia/Singapore）

- v3.36 已公開，Release ID 462540360：https://github.com/Xinglanclever/XinSpect/releases/tag/v3.36 。發布時間為 2026-11-30 01:59:46 +08:00；匿名 API 確認 draft=false、prerelease=false 且為 latest。
- 成品來源 commit 為 13293c1a2acbce30f352bb309f8f0d880cba1771；既有 v3.36 annotated tag 未移動。14 件公開資產合計 540,842,269 bytes，檔名、大小、uploaded 狀態與每件 SHA-256 均和本機發布矩陣相同。匿名下載 SHA256SUMS.txt、獨立中文部署器及兩份新主冊，再核對四件實際下載 bytes 的 SHA-256，全數一致。
- 大檔以 zstd 差分傳到本次專用暫存分支，由 GitHub Actions 還原原始成品後上傳；每件差分均先在本機 roundtrip 校驗，再由 runner 驗證基底與還原結果。Action 46292338332 成功；14 件 Release 資產均為原始檔案。來源／成品未因傳輸方式重建。完成公開驗證後已刪除本次暫存分支，未改 v3.35。
- 公開前資產全部驗證成功，但 GitHub 在 draft=false 更新後把發布頁關聯到自動產生的 untagged 標籤；獨立公開查詢攔下此問題。已將同一 Release 重新關聯既有 v3.36，並重做匿名驗證。Tools/publish_release.py 此後在更新與發布時均明確帶 tag_name，發布後另行 GET，若仍是草稿或標籤錯誤則失敗；本機三項無網路回歸包含歷史缺標籤突變與讀回漂移，全部通過。此腳本修補不改已發布執行檔。
- Drive latest/ 掛載副本共 13 件（不含 SHA256SUMS.txt）已覆寫，逐件本地 SHA-256 與發布來源相同；標準十件大小穩定 30 秒，另三件為中文部署器與兩份新主冊。這是 File Stream 掛載副本與穩定性證據，並非獨立查證 Google 雲端服務已同步完成。
- 官網 https://xinspect.de5.net 已部署 v3.36，Cloudflare 部署識別 fb94cd5f；雙語頁新增獨立中文部署器按鈕、兩份主冊連結、三語循環與 TUI beta 提醒。13 件產品／文件的檔名與大小全數對帳；更正部署器舊檔名及 29 KB 舊說明。Tools/verify-site.sh 線上全部通過，雙語頁內聯 JS 語法檢查均為 0 失敗。
- 發布後初次 verify-release 攔下三語 README 共 21 個舊大小欄位，已依成品矩陣修正並保留原失敗紀錄；第二次 verify-release.ps1 成功。額外文件回歸初次誤用了舊預設輸出目錄的測試 DLL，6 通過／12 失敗；改以本輪 permission-fan-guide 測試組件執行後，v336-postpublish-docs-2.trx 實際 20／20 通過、0 失敗／略過。未改斷言，也未把這次定向或三項 Python 回歸稱為另一次完整測試。

詳細本機收據：obj/v336-assets.json、obj/v336-remote-verified.json、obj/v336-release-tag-repair.json、obj/v336-relay-cleanup.json、obj/v336-gdrive.log、obj/v336-site-deploy.log、obj/v336-verify-site.log、obj/v336-verify-release-2.log。原失敗輸出保留；不隨 Release 上傳本機私密診斷資料。

## 舊 Release 清理與 TC 對外命名（2026-11-30，Asia/Singapore）

依使用者最新要求，GitHub 原有 125 個 Release 已移除舊版 124 個，只保留 v3.36（ID 462540360）。這次刪除的是舊 Release 及其附件；沒有刪 Git 標籤或改寫原始碼歷史。v3.36 annotated tag 仍指向既有成品來源 13293c1a2acbce30f352bb309f8f0d880cba1771，未移動。上節 14 件資產是清理前收據；目前資產集合更新如下。

- 繁中公開附件改為 XinSpectDeploy-zh-TC.exe、XinSpect-User-Guide.zh-TC.md、XinSpect_MagnumOpus_600s_ZH_TC.mp4，TC 代表 Traditional Chinese。README、雙語官網、校驗清單與後續發版／鏡像腳本同步使用 TC。內部標準文化名稱及既有嵌入文件來源 zh-TW 保留；部署器仍接受舊 TW 檔名作為已下載副本的相容別名。
- 新 TC 檔名必須正確啟動繁中部署器介面，因此修改精確檔名辨識並重建部署器；英語版與 TC 版皆為 65,536 bytes，SHA-256 相同，為 50ca064fd7cd19b0c37a60da1cbbf9161f0a53eb4548a29d6c00b8bd6334aabc。檔名正反例、進度／速度／剩餘時間及本機 HTTP 下載／斷線檢查全部通過。
- 刪除舊版之前，先將官網仍使用的三支影片從 v3.28 搬到 v3.36；Action 46443251893 成功，三件大小與 SHA-256 均和原件相同。核對 Action 與 head SHA 後已刪除本輪專用 media 暫存分支，並讀回確認分支不存在。
- v3.36 現有 17 件公開附件：13 件產品／文件、SHA256SUMS.txt 與三支影片。匿名 API 核對完整名稱集合、uploaded 狀態、大小及 SHA-256；另匿名實際下載英語部署器、TC 部署器、TC 主冊與 SHA256SUMS.txt，逐件雜湊一致。校驗清單含其餘 16 件附件；三支影片的公開下載 HEAD 大小也相符。
- 官網已部署，識別 5dfbcc00。雙語頁使用 TC 名稱及 v3.36 影片網址；沿革中的舊版連結改指保留的 Git tag 來源。公開兩頁文字與連結讀回通過；線上 Tools/verify-site.sh 全部通過，HTML 與內聯 JavaScript 檢查均為 0 失敗。
- 本輪 fresh 隔離測試組件的 ReleasePipelineTests／ReadmeStatsTests／UserGuideTests 合計 28/28，0 失敗／略過，TRX 為 Tests/TestResults/v336-tc-naming.trx。沒有重跑或重新宣稱 10,200 項全套。三語 README 與 GitHub 資產對帳沿用未改斷言的 Tools/verify-release.ps1 通過。
- 驗證首輪遇到 SSL EOF／逾時，官網首輪末段兩項 header 讀取失敗，原 log 保留。公開下載以有界重試重驗；README 對帳改由 PowerShell 7 的本輪暫存傳輸包裝器讀取同一份即時 API 快照，保留原驗證斷言。第一版包裝器的變數範圍錯誤亦保留，修正後才通過。官網重驗僅加入有界 curl 重試，未降低任何斷言。
- Drive latest/ 掛載恢復後，13 件產品／文件的掛載副本 SHA-256 均與新版一致；舊 TW 名稱在確認原雜湊後移除。這仍是掛載副本證據，沒有獨立查證雲端同步完成。

本輪證據目錄為 obj/v336-tc-migration/：releases-before.json、deleted-releases.json、cleanup-verified.json、assets.json、assets-final-verified.json、public-verified.json、media-cleanup-verified.json、mirror-verified.json、installer-build.log、target-tests.log、release-verify-4.log、site-verify-2.log。舊 manifest、失敗 log 及錯誤紀錄均保留，未將私密診斷或憑證上傳。

# R791 發版文件提交失敗閘門（2026-12-04）

R789 的發版測試只因 commit 訊息改寫而失敗，舊斷言並不能證明文件真的被 stage、commit、push。這次刪除該人類文案比對，保留原有全綠、tag、資產、雜湊等守門；新增隔離的實際文件提交區段測試。

測試以 Windows PowerShell AST 從原腳本取出唯一文件提交 conditional，執行該產品程式區段；只在外部 Git 命令邊界記錄參數並注入退出碼。不呼叫 release 入口、建立資產、修改 README、操作實際 Git 或連線。成功時依序 stage 指定檔案、commit、push HEAD；沒有變動時不調用 Git；任一步失敗必須停止後續動作。

測試確認了真實缺陷：舊碼在文件 git add／commit 失敗後仍會 push。Tools/release.ps1 已補兩處退出碼檢查，使用既有 Fail 路徑退出。UTF-8 BOM 保留。

- red01：1／5 通過；除真實失敗外，stub 的函式陣列參數形狀與 native Git 不同，造成兩個額外 assertion 失敗。調整 test stub 將路徑陣列攤平，不據此宣稱驗證 native argv 的 -- 行為。
- red02：舊產品 **3／5 通過、2 失敗**；只剩 add／commit 故障仍跑到第三個命令的語義缺陷。push 失敗、成功與無變動三案原已通過。
- green target01：**64／64、0 失敗／略過**，含五個新案例、全部 ReleasePipeline／ReleaseIntegrity／ReleaseReport／InstallerMirrors 與 scanner 回歸。測試／CLI Release 建置 exit 0，測試建置為沿用已編譯測試的增量建置 0 warnings，CLI 6 warnings。HTML／diff checks exit 0。
- 2,717 個 tracked inputs 執行期間零漂移，十三個 README 名檔 hashes 不變；scanner／ledger 119 精確身份相等，ledger 未改。
- evidence：work/u10000-20261201-night/evidence/release-docs-command-gates-clean-target01/；TRX SHA-256：15542f20dc2016168b11f323125ee8a21f5a288bf32d75d1f079a8762a716830。

只驗文件提交區段與既有測試，沒有宣稱執行端到端發版，也不把 stub 命令紀錄當作遠端發布成功。本批未審完腳本其他 commit/tag 的退出碼處理，列為後續候選。R789 原始完整結果與五項 README 失敗均保留；沒有重跑 full 或建立新完整全綠基線。

Root 單獨，禁止 agent。版本 3.36、README／release／tag 不變；原主目錄 dirty／untracked 保留。新增 U 完成數 0，固定 U1–1000 完成率未驗。

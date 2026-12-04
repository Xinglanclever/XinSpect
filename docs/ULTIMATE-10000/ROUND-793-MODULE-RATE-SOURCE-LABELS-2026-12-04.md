# R793 模組速率的原始來源標示（2026-12-04）

MemoryModuleInfo.SpeedText 原本把 ConfiguredClockSpeed 顯示成 MHz，只有 Speed 更大時才附「額定」。這會把來源欄位當成已核實的設定檔規格，並隱藏較低、相等及只有 Speed 的回報。現在兩個有效正值分別保留、明列 WMI 設定欄／Speed 原始欄與「單位未核實」；全缺仍為 —。舊公開名稱保留相容，沒有更改採集、換算或判定 XMP／EXPO 狀態。

總覽 DisplayText、記憶體模組表、既有報告模組列與 get_memory_detail 共用此修正。110px 模組欄與總覽記憶體摘要明確換行並取消省略號，其他總覽列保留原模板；這是來源／繫結檢查與編譯證據，沒有宣稱像素或真機驗收。英文三個格式覆蓋完整／單邊回報。

## 官方依據與本庫對照

本批沿用保存的官方頁面，不冒稱重新取得或最新版。Microsoft Learn 的 Win32_PhysicalMemory 頁面 metadata 日期為2018-05-31；DMTF 摘錄標示 DSP0134 3.8.0，未含發行日期，也未證明目前裝置的 SMBIOS 版本。

| 官方依據 | 本庫現值／鍵 | 對照與處置 |
|---|---|---|
| Microsoft Win32_PhysicalMemory：ConfiguredClockSpeed 的 Units 是 MHz，Speed 的 Units 是 nanoseconds；均對映 Memory Device | Services/SystemInfoService.cs 把兩個 WMI 欄位存進 ConfiguredSpeedMHz／RatedSpeedMHz；Models/HardwareModels.cs 曾統稱額定 MHz | 名稱不等於已驗證單位；本批保留原始數字，撤除 MHz／額定說法，沒有乘二或倒數換算 |
| DMTF DSP0134 3.8.0 §7.18，頁100–101：Type17 offset15h Speed 是最大能力、20h 是 Configured Memory Speed，單位均 MT/s；0為未知 | 固定 catalog ordinal469、U10-SB-0104、sb.type17.speed 規定兩欄分列、不同語意 | 保留欄位差異，沒有把 WMI 顯示修正追認為原生 SMBIOS 完成或 SPD 設定檔支援 |
| 上述正式文件在單位表述上不同，不能單靠數值外觀選擇解讀 | R792 的升級建議已撤除比例推斷；本批處理其餘共用模組文字 | 未核實狀態在摘要與 AI 生產入口仍可見；其他時序／頻寬消費端另行審核 |

來源：

- Microsoft：[Win32_PhysicalMemory](https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-physicalmemory)。保存 HTML SHA-256：1691e9d178bfe74c83721914253dd6cbd8ac34dc1982a81082f61271d0981a26。
- DMTF：[DSP0134 3.8.0](https://www.dmtf.org/sites/default/files/standards/documents/DSP0134_3.8.0.pdf)，頁100–101摘錄 SHA-256：fe3ecbff95db94c8f334bc1ef122320b1c53d83a71980a44c6cf9244ce63fe64。
- 原頁／摘錄與來源收據：work/u10000-20261201-night/next-defects/module-rate-source-labels/v1/official-sources/。Web 呼叫未返回可用引用 ID，不使用虛構網頁引文。
- Catalog 固定 commit d90ca6b51ea036340644f82b9e7c73a4f7d1bdb5；本批產品基底2099ca5b39bcd330a5ea567f5f71a0fc8f9e72ad。ordinal469 不因本批文字修正增加完成數。

## 驗證與限制

原產品的10個新案例實際1通過／9語義失敗。red01 是測試生成的換行編譯錯誤，沒有TRX；修正後 red02 的原始TRX與1／9結果保留，其最後 console 列印另遇cp950編碼錯誤，結果JSON早已落盤，不把列印錯誤當產品缺陷。未降低產品斷言。

改後集中 **275／275，0失敗／略過**；含兩個新方法、10展開案例、修訂一個既有摘要斷言，以及既有報告／來源／升級／英文與scanner守門。AI測試經現有 MainViewModel 版工具註冊入口，只注入模組／時序／SPD清單並繞過硬體服務建構。

測試／CLI Release 建置exit0，80／6 warnings、0 errors；HTML／diff checks exit0。2,720凍結輸入零漂移，含13個README名檔；scanner／ledger119精確身份相同且ledger bytes未改。TRX SHA-256：1ae4f26f65d2b258337c2ba5d78d474ffed4bb8e0fed66c6ad364fbed9cca92d。證據在 work/u10000-20261201-night/evidence/module-rate-source-labels-clean-target01/。

R789仍是最新full：15,116通過／15,129執行、13失敗；定向綠燈不取代它。Root單獨、禁止Agent與並行writer；README／版本3.36不變，不release／tag。主目錄原dirty／untracked保留。新U完成項0，固定U1–1000總完成數仍未經去重驗收。下一批先審 SpecFactsCollector 的跨模組Max及最大磁碟冒稱系統碟，避免摘要再次把不確定性藏成確定值。

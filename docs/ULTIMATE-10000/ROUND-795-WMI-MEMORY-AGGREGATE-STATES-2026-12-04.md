# R795 WMI 記憶體清單聚合的狀態與完整性（2026-12-04）

共享 WmiMemoryTimings.Build 原本在設定速率缺漏或不同時，雖然數值清為0／—，仍將 RateFactAvailability 標成 Present 並宣稱取得速率；混合型別只拿第一條；容量缺漏、負值、非有限或加總溢位仍可被加總成看似正常的數字。

現在無共同正速率時維持 Unknown、附原因與未取得狀態；共同原始設定回報仍為 Reported／Present。只有全部模組提供同一有效型別，才允許既有型別專屬時脈投影；混合或空型別明列—，原始共同速率不受影響。容量要求每條及總和皆為有限正數，完整時標「清單合計」，不完整時只保留清單列數及原因；G6避免小正容量四捨五入成0 GB。沒有新WMI查詢。

## 定義對照與保留缺口

| 依據 | 舊值／新值 | 範圍 |
|---|---|---|
| 本庫六態方法學：缺值與成功分開；Microsoft Win32_PhysicalMemory ConfiguredClockSpeed 原始欄位可缺漏；DMTF DSP0134 3.8.0 §7.18頁100–101的設定速率0表未知 | 無共同速率原仍Present／成功文字；新Unknown與原因，數值保持0／— | 沿用桌面StartupSequence與CLI實體模組批次共享投影；不把清單一致當完整盤點 |
| 每條WMI模組具有獨立SMBIOSMemoryType／Capacity；本庫來源與範圍契約不容許跨模組混出單一規格 | 原第一條型別及無條件Sum；新全清單共同型別、有限完整容量加總與清單範圍 | 保留未知模組在完整性判定中，不以缺容量過濾它 |
| Microsoft舊頁的ConfiguredClockSpeed為MHz、Speed為nanoseconds；DMTF 3.8.0兩欄為MT/s，R792/R793已有存檔及雜湊 | **尚未在本批解決單位衝突**。有效共同速率的歷史DataRateText與DRAM時脈換算保留相容 | 其他消費端／memory.rate／configured-rate對單位的宣稱仍需專批，不能把本批稱為所有速率實測或規格對齊 |
| 固定catalog d90ca6b51ea036340644f82b9e7c73a4f7d1bdb5：ordinal469／U10-SB-0104／sb.type17.speed及ordinal354／U10-MM-0049／mem.os.total | 原始ID未改，沒有reserved或新增原生來源 | 本批新U完成項0，U1–1000去重總完成數未驗 |

官方原頁沿用已保存的 Microsoft [Win32_PhysicalMemory](https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-physicalmemory)（metadata2018-05-31）與 DMTF [DSP0134 3.8.0](https://www.dmtf.org/sites/default/files/standards/documents/DSP0134_3.8.0.pdf)頁100–101；本批未宣稱重新取得／最新版本。副本在 work/u10000-20261201-night/next-defects/wmi-memory-aggregate-states/v1/official-sources/；SHA-256分別1691e9d178bfe74c83721914253dd6cbd8ac34dc1982a81082f61271d0981a26、fe3ecbff95db94c8f334bc1ef122320b1c53d83a71980a44c6cf9244ce63fe64。

## 驗證

舊產品15個新邊界案例1通過／14語義失敗；改後一次集中 **416/416、0失敗／略過**，包含3個新方法／15展開案例，以及既有桌面／CLI記憶體採集投影、控制器／SPD來源、模型／摘要／AI／報告／英文與scanner守門。兩個既有容量字串斷言更新為明確清單範圍；未降低缺值或來源斷言。

測試／CLI Release建置exit0，80／6 warnings、0 errors；HTML／diff checks exit0。2,723凍結輸入零漂移，含13個README名檔；scanner／ledger119精確身份相同、ledger bytes未改。TRX SHA-256：7341166133a0fbd460af938369271a5318038a2ec27efd31463950bfcaf3667d。證據在 work/u10000-20261201-night/evidence/wmi-memory-aggregate-states-clean-target01/。

這是注入／離線生產入口證據，無新硬體矩陣或像素驗收；最新full仍R78915116/15129、13失敗，歷史全綠基線12094，定向不相加為full。Root單獨，禁止Agent／並行writer；README／來源3.36不變，不release／tag，主目錄原dirty／untracked保留。下一項先核對 MemBandwidth 的容量／型別假設及實際理論值呈現，未取得可靠速率／通道證據不得顯示確定理論帶寬。

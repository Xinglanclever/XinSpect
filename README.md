[简体中文](README.zh-CN.md) · 繁體中文 · [English](README.en.md)

[![官方網站](https://img.shields.io/badge/%F0%9F%8C%90_%E5%AE%98%E6%96%B9%E7%B6%B2%E7%AB%99-xinspect.de5.net-4C8DFF?style=for-the-badge&logo=cloudflare&logoColor=white)](https://xinspect.de5.net)

> 官方網站只呈現說明（產品總覽、事實目錄、版本沿革、下載），**不會掃描你的電腦**，也不需要安裝。

# 曦覽 XinSpect

**免費開源的 Windows 電腦工具箱：日常維護、硬體驗機、即時監控與深入診斷。**

讓常用工具好找，讓每一個讀值有據可查。

**更深、更準、更穩——更誠實。**
*Altius, accuratius, stabilius—veracius.*

[下載](#下載) · [從任務開始](#從你要做的事開始) · [發展方向](#走向更完整的工具箱) · [參與開發](CONTRIBUTING.md)

![版本](https://img.shields.io/badge/version-3.36-4C8DFF)
![平台](https://img.shields.io/badge/platform-Windows%20x64-0A7EA4)
![框架](https://img.shields.io/badge/.NET-10.0--windows%20(WPF)-512BD4)
![測試](https://img.shields.io/badge/tests-12094%20passed-3FB950)
![突變分數](https://img.shields.io/badge/Stryker-82%25-8B5CF6)
> Stryker 82% 僅涵蓋 `XinSpect.Decoders` 純解碼器類別庫，不代表整個 GUI、CLI 或核心存取層。
![授權](https://img.shields.io/badge/license-AGPL--3.0--or--later-blue)
![商業授權](https://img.shields.io/badge/license-%E5%95%86%E6%A5%AD%E6%8E%88%E6%AC%8A%E5%8F%AF%E8%AB%87-8B5CF6)

從 DNS、Hosts、啟動項與清理，到鍵盤／滑鼠／螢幕測試、感測器、壓力測試與韌體檢查，按你要解決的問題選工具。內建工具、可自訂的 EXE／網址入口，以及可匯出的診斷資料，都服務同一件事：把電腦看清楚、用順手。

單一執行檔、免安裝。底層讀取**預設唯讀**；進階診斷與 CPU／DRAM 壓力測試**預設關閉**；硬體寫入另有第二級開關並需逐項確認。**不收集、不上傳任何使用者資料。**

> 測試徽章對應下方已記錄的完整回歸基線；開發中的分支與硬體相容性須另外驗證。

## 目錄

- [這是什麼](#這是什麼)
- [從你要做的事開始](#從你要做的事開始)
- [畫面](#畫面)
- [主要功能](#主要功能)
- [走向更完整的工具箱](#走向更完整的工具箱)
- [三源對帳與六態](#三源對帳與六態)
- [下載](#下載)
- [快速開始](#快速開始)
- [xsc 終端機](#xsc-終端機)
- [安全邊界與資料主權](#安全邊界與資料主權)
- [誠實邊界](#誠實邊界)
- [從原始碼建置](#從原始碼建置)
- [文件導覽](#文件導覽)
- [參與與回饋](#參與與回饋)
- [授權](#授權)

## 這是什麼

曦覽把日常系統工具、硬體檢視與深入診斷放在同一個入口。一般使用者可以先處理網路、啟動項與周邊測試；需要追查問題時，再深入感測器、韌體、原始來源與報告。

曦覽的立場很簡單：**一台電腦的每一項性質，都應該分成三份陳述來看**——硬體自己說的（暫存器、SPD、SMART）、韌體說的（SMBIOS、ACPI、SPI 防寫狀態）、作業系統說的（WMI、PnP、ETW）。三者一致時你得到一個可信的數字；三者不一致時，工具的工作是**把矛盾指出來**，而不是挑一個順眼的蓋掉。

- **適合**：日常維護與網路工具、驗機與周邊測試、感測器監控、藍屏與效能排查，以及需要保留來源與紀錄的深入檢查。
- **不適合**：想要「跑分排名」、想要「一鍵超頻到最高」、想要一句「這台值不值得買」。本工具不給採購建議，也不跨機型排名。

## 從你要做的事開始

| 你想做什麼 | 可用工具與入口 |
|---|---|
| 處理日常系統問題 | DNS、Hosts、啟動項、右鍵選單、垃圾清理、電源設定 |
| 檢查新機、二手機或升級結果 | 處理器、記憶體三來源、主機板、顯示卡、SMART／NVMe |
| 測試周邊與穩定性 | 鍵盤／滑鼠／螢幕測試；需要負載時再開啟對應壓力測試 |
| 追查卡頓、溫度與藍屏 | 感測器、歷史回放、幀時間、DPC 延遲、藍屏分析 |
| 留下紀錄或交給腳本處理 | 報告與事實匯出、[xsc 終端機](#xsc-終端機)、離線百科 |

一般功能先以普通權限使用；需要提權、負載或寫入的操作，依功能說明與安全開關逐項啟用。

## 畫面

| 處理器 | 深測中心 |
|---|---|
| ![處理器頁](docs/screenshots/cpu.png) | ![深測中心](docs/screenshots/deepbench.png) |
| 規格與即時狀態並列，讀值附出處 | 38 項可執行項全量登記，不做的項目也列出來 |

| 韌體安全 | 防護 |
|---|---|
| ![韌體安全](docs/screenshots/firmware-security.png) | ![防護](docs/screenshots/bluesquadron.png) |
| 讀到就給裁決，缺權限就誠實標示原因 | 防護頁與獨立橋接入口（尚未完工） |

> 上列畫面擷取自 **v2.5.0**；v3.28 的頁面數量、版面與資訊密度均已變動，實際以程式為準。

## 主要功能

63 個可到達導覽頁面，依用途分六組：

| 分組 | 內容 |
|---|---|
| **驗機與對帳** | 總覽、處理器（含腳座位位腳圖）、NPU 檢測、記憶體（SPD 直讀／SMBIOS-WMI／CPU-Z 三來源並列）、主機板、顯示卡、儲存裝置（SMART／NVMe）、網路、感測器、事實地圖 |
| **監控與量測** | 即時感測器、歷史回放、感測器儀表板、幀時間（ETW）、DPC 延遲、網路速度、功耗（RAPL 能量計驗證）、健康 |
| **效能與壓力** | 效能天花板、算力圖、繪圖管線測試、GPU 算繪測試、深測中心（44 項 Run Session）、CPU／DRAM／GPU 壓力測試、磁碟掃描、硬體測試（鍵盤／滑鼠／螢幕）、瓶頸診斷 |
| **韌體與安全** | 韌體安全（晶片組安全暫存器、ACPI 錯誤表、SPI BIOS 防寫）、驅動分析、系統分析、BlueSquadron 防護入口（未完工；保留橋接介面） |
| **系統工具** | DNS、Hosts、右鍵選單、開機修復、啟動項、垃圾清理、記憶體清理、休眠／顯示連結／NVMe 電源、連接埠、藍屏分析、系統遷移、超頻（CPU／GPU）、風扇、監控規劃（工具箱視窗；日韓標注未完工） |
| **證據與治理** | 證據實驗室、合規報告、Merkle 證據、審計日誌雜湊鏈、企業離線基準、來源與授權頁 |

另有 **AI 評價**（自備 API 金鑰）與**內建瀏覽器**（只開 http／https，界線見下節）。

## 走向更完整的工具箱

下一階段會同時推進**工具箱的易用性**與**XS 核心的深度、穩定性和相容性**：常用工具更容易找到，深入檢查仍保留來源、失敗原因與安全邊界。

- **工具箱體驗**：整理任務入口、搜尋與說明，讓內建工具和外部工具的來源、用途與操作後果更清楚。
- **U10000 與 XS 核心**：逐項補齊採集、解碼、GUI／CLI 接線、匯出與驗證；10,000 是候選目錄規模，不能當成已完成的獨立功能數。
- **相容性、發佈與社群**：累積實機矩陣、改善分發與簽章流程，讓硬體回報、文件與測試都能成為可合併的貢獻。

這些是發展方向，**不代表目前已完成 U10000、EV 程式碼簽章或微軟驅動簽章**。範圍、完成標準與參與方式見[產品方向與完成標準](docs/PRODUCT-DIRECTION.md#zh-tw)。

## 三源對帳與六態

每一頁的資料都標出**它從哪裡來**。同一個欄位有兩條以上來源時，曦覽會並排列出，不一致就紅字標示「硬體說 X／作業系統說 Y」。

讀不到的時候，它不是填 0、也不是填一條看起來很正常的假值，而是給出**原因**：缺權限、硬體不支援、驅動未載入、韌體未實作、逾時、被安全設定擋下。這就是所謂的六態：**「讀不到」與「值是零」在畫面上必須長得不一樣**，否則一份看起來完整的報告就是一份騙人的報告。

未提權不是壞掉——那些頁面會整片顯示「—」與原因，這正是六態降級設計存在的理由。

## 下載

| 檔案 | 大小 | 說明 |
|---|---|---|
| [XinSpect.exe](https://github.com/Xinglanclever/XinSpect/releases/download/v3.36/XinSpect.exe) | 28,186,777 bytes | 主程式；不內嵌藍色中隊。防護頁標示未完工並保留橋接介面；關於頁提供 CLI 下載入口 |
| [XinSpectConsole.exe](https://github.com/Xinglanclever/XinSpect/releases/download/v3.36/XinSpectConsole.exe) | 94,922,012 bytes | XinSpect CLI+TUI（TUI 測試版）。可獨立執行；自含 .NET 10 執行階段故體積較大（見下方說明） |
| [BlueSquadronBridge.exe](https://github.com/Xinglanclever/XinSpect/releases/download/v3.36/BlueSquadronBridge.exe) | 6,531,620 bytes | 獨立橋接資產；藍色中隊功能尚未完工，不會內嵌於 Desktop |
| [XinSpect-full.exe](https://github.com/Xinglanclever/XinSpect/releases/download/v3.36/XinSpect-full.exe) | 200,953,024 bytes | 主程式・帶環境版：.NET 10 Desktop Runtime 一併打包，免裝執行階段（功能與 XinSpect.exe 相同） |
| [XinSpectConsole-nort.exe](https://github.com/Xinglanclever/XinSpect/releases/download/v3.36/XinSpectConsole-nort.exe) | 56,510,470 bytes | 曦覽終端機・Windows 11／Server 2025・不帶環境：需已裝 .NET 10 Desktop Runtime |
| [XinSpectConsole-legacy-nort.exe](https://github.com/Xinglanclever/XinSpect/releases/download/v3.36/XinSpectConsole-legacy-nort.exe) | 56,506,462 bytes | 曦覽終端機・Windows 10／2016/2019/2022・不帶環境：純文字界面，需已裝 .NET 10 Desktop Runtime |
| [XinSpectDeploy.exe](https://github.com/Xinglanclever/XinSpect/releases/download/v3.36/XinSpectDeploy.exe) | 65,536 bytes | 部署器：A＝Desktop、B＝CLI+TUI、AC／BC＝產品加百科、C＝只下載百科；產品可選 GitHub／Drive／加速節點，百科固定由 GitHub Release 下載並校驗 |
| [中文部署器 · XinSpectDeploy-zh-TC.exe](https://github.com/Xinglanclever/XinSpect/releases/download/v3.36/XinSpectDeploy-zh-TC.exe) | 65,536 bytes | 獨立執行檔：預設繁體中文，按 K 切換簡體中文 |
| [XinSpect-Encyclopedia.html](https://github.com/Xinglanclever/XinSpect/releases/download/v3.36/XinSpect-Encyclopedia.html) | 2,079,540 bytes | Desktop 使用者點擊「百科」後自動下載、校驗並快取；CLI 百科仍自包含 |
| [XsRegProbe.sys](https://github.com/Xinglanclever/XinSpect/releases/download/v3.36/XsRegProbe.sys) | 24,064 bytes | XsRegProbe 內核探測驅動（白名單唯讀 MSR／MMIO；內部檢視不構成第三方認證）。未微軟簽章：主程式以提權會話安裝到 `ProgramData\XinSpect\Driver\` 並建服務；手動載入需測試簽章環境（testsigning） |
| [XinSpectConsole-legacy.exe](https://github.com/Xinglanclever/XinSpect/releases/download/v3.36/XinSpectConsole-legacy.exe) | 94,918,004 bytes | 曦覽終端機（CLI）**純文字相容版**：給 Windows 10／Windows Server 2016、2019、2022 的傳統主控台——無色彩、無框線定位，其餘功能（facts／book／help）相同 |

> 本表的位元組數為本版（v3.36）實際發佈的檔案大小；下載後可用 `SHA256SUMS.txt` 核對。

v3.33 新增英文 `XinSpectDeploy.exe` 與預設繁中的 `XinSpect部署器.exe`；兩者的發佈檔案均為 62,976 bytes，部署器大小上限為 128 KB（131,072 bytes）。完整變更見 [v3.33 更新說明](docs/RELEASE-NOTES-3.33.md)。

**需求**：Windows 10 1903 以上／Windows 11、x64。不帶環境的版本需先安裝 .NET 10 Desktop Runtime；`XinSpect-full.exe` 與 `XinSpectConsole.exe` 已自帶執行階段。

**安裝器**（`XinSpectDeploy.exe`）接受 **A**（Desktop，另下載獨立橋接檔）、**B**（CLI）、**AC**（Desktop＋百科）、**BC**（CLI＋百科）及 **C**（只下載百科）。百科是獨立 HTML 資產，固定從 GitHub Release 下載並以 `SHA256SUMS.txt` 校驗，不跟隨產品鏡像選擇；CLI 仍自包含百科。執行檔下載則檢查 PE 標頭與大小門檻；第三方加速節點只驗 PE 標頭，不能驗發佈者簽章。

## 快速開始

1. **下載** `XinSpect.exe`（或跑 `XinSpectDeploy.exe` 一鍵裝）。想先看它會做什麼，可開[官方網站](https://xinspect.de5.net)——網站只呈現說明，不掃描你的電腦。
2. **直接執行**。預設以一般權限啟動（asInvoker，最小特權）：驗機、對帳、匯出報告都能用。
3. **要看完整功能**（感測器、MSR 直讀、超頻、韌體安全深層項）時，才「以系統管理員身分執行」——不提權只是那些頁面顯示「—」與原因，不是壞掉。
4. 進階診斷與壓力測試在**安全頁**才打得開；硬體寫入是第二級開關，且每一次寫入都要逐項確認。

解除安裝：主程式是單一執行檔，刪掉即可；若曾安裝 XsRegProbe 服務，於安全頁或 `xsc --repair-ring0` 清理。

## xsc 終端機

**XinSpect CLI+TUI**：TUI 仍處於測試階段，不保證功能完整或操作完善；可用 F2 或 `cli` 返回命令列。

`XinSpectConsole.exe`（`xsc`）是同一個產品對終端與腳本的入口：**53 個已編入指令目錄的命令**，與 GUI 共用同一套唯讀服務——不新增寫入、不常駐、不連網。

```text
xsc                          # 進入 REPL（↑↓ 歷史、Tab 補全、Ctrl+C 停）
xsc help                     # 指令總表
xsc facts                    # 採集全機事實
xsc page cpu                 # 單頁事實
xsc domain storage           # 依事實域查詢
xsc fact cpu.model           # 單一事實
xsc msr 0x19C                # 直讀 MSR（需提權）
xsc pci scan                 # PCI 掃描
xsc health                   # 健康摘要
xsc compliance               # 合規證據導出
xsc merkle                   # Merkle 證據
xsc book                     # 離線百科（CLI 自包含）
xsc --lang zh-S              # 介面語言（簡體中文）
```

- `xsc top` 是即時刷新檢視，**Ctrl+C 停止**；管線模式下會拒絕啟動，不讓腳本掛死。
- `xsc --repair-ring0` 是**明示**的修復動作（刪除死指針的 WinRing0 服務）——系統寫入不藏在別的旗標底下；唯讀健檢另有 `DiagnoseRing0Service`。
- `xsc --verify-audit [日誌路徑]` 逐筆重算審計日誌的雜湊鏈：退出碼 0＝鏈完整、2＝鏈斷或檔案損毀、1＝致命。

## 安全邊界與資料主權

- **預設採安全讀取政策**。讀取通路可能包含受限的位址選擇或控制交易，仍須處理副作用、所有權及逾時；未核安全條件的通路拒絕執行。進階診斷與 CPU／DRAM 壓力測試預設關閉；硬體狀態變更需第二級開關＋逐項確認。
- **沒有任何遙測**。不收集、不上傳使用者資料，沒有帳號、沒有雲端同步；所有即時資料只留在這台機器。
- **需要連網的功能全部逐項 opt-in**，共五條路徑；其餘一律本機完成。
- **API 金鑰以 Windows DPAPI 加密後才寫進 settings.json**，解不開就是「沒有金鑰＋原因」，設定頁顯示磁碟上實際的存放方式。
- **內建瀏覽器只開 http／https**：`file://`、`javascript:`、`data:`、`about:` 等一律擋下，左下角說明被擋的是什麼。
- **瀏覽器下載落在 `%USERPROFILE%\XinSpect\Downloads`**，不落系統下載資料夾。
- **暫時性失敗重試**（429／502／503／504／408，最多重試 10 次、依端點的 `Retry-After`），且只在還沒吐出任何字之前重試。
- **開發者工具預設關閉**，只在明確設定 `XINSPECT_BROWSER_DEVTOOLS=1` 後才開啟。
- **提權是可選的**：主程式以最小特權啟動，只有需要核心通路的頁面才要求管理員。

## 這棵樹的事實表（可複算）

下表每一個數字都能在乾淨 checkout 上當場數出來，數法寫在第三欄。**數法是內容的一部分**：換一種數法得到別的數字是正常的，但數法必須寫出來，否則讀者無從反駁，也無從複算。

| 類別 | 數量 | 數法（在倉庫根執行） |
|---|---:|---|
| 編譯期事實鍵 | **1,225** | `Services/FactKeyCatalog.cs` 的 `Keys` 成員數 |
| 事實域（鍵的第一段前綴） | **162** | 1,225 把鍵各自取第一段後去重 |
| 動態鍵家族 | **72** | `Services/FactKeyDynamicCatalog.cs` 的 `Families` 成員數 |
| 一鍵域／≤3 鍵域／≥20 鍵域 | 33／67／12 | 以域分組後計數 |
| 可到達畫面（`PageRegistry`） | **63** | `Nav/PageRegistry.cs` 的 `Key =` 條目數 |
| XAML 檔（含對話框與控制項） | **87** | `ls Views/*.xaml` |
| 全站說明條目（圓圈問號） | **287** | `Nav/HelpCatalog.cs` 的 `Entries` 成員數 |
| 服務檔 | **739** | `find Services -name '*.cs' \| wc -l` |
| 全域 C# 檔 | **1,942** | 走訪所有 `*.cs`，排除 `obj/`、`bin/`、`work/`、`publish-*/`、`.git/`、`node_modules/`、`TestResults/`、`_trx/` |
| 版本紀錄筆數 | **141** | `Nav/ChangelogCatalog.cs` 的 `Entries` 成員數 |
| 最近一次完整測試 | **12,094** | R432–441 開發樹完整回歸（2026-12-02）實跑結果 |
| 專案測試基線 | **12,094** | `Tests/TestSuiteBaseline.cs` 的 `ProjectTests` |
| CLI 指令（`Execute` case 標籤） | **54** | `grep -c 'case "' XinSpectCli/Program.cs` |
| 核心後端接線狀態 | **部分完成** | PawnIO Native 尚未綁定；WMI 是獨立 Windows 回報來源；WinRing0／XsRegProbe 尚未全面共用 `IKernelBackend` 選路；BlueSquadron 驅動未封裝 |
| AI 輔助內部審查編目 | **116** | `docs/審查報告-v3.17.md` 的編目條目；v3.18 另列 111 條。不是確認缺陷數，也不是第三方審計 |

來源快照（2026-12-05，提交 `23e9dfe1`）：739 個服務檔、1,942 個 C# 檔、899 個頂層測試檔；編譯後測試組件共有 8,473 個 public instance Fact 方法及 1,454 個 Theory 方法，共 9,927 個（`DeclaredOnly` 口徑，Fact 含 FsCheck Property）。這是來源與方法盤點，不換算成執行期案例或 ULTIMATE-10000 完成率；12,094 仍是 R432–441 開發樹最近一次完整回歸實跑案例數。

**這張表不能證明什麼。** 1,225 是硬體、作業系統、安全、診斷、來源與治理等項目的整體目錄數，不是 1,225 項硬體讀值。審查編目也不是確認缺陷數；報告記錄了代理發現與作者驗證，不能替代獨立第三方審計。

---

## 誠實邊界

讀之前，先把不能做的事說清楚：

1. **核心後端邊界**：共用 `IKernelBackend` 選路只完成部分接線，不能宣稱所有核心讀取都已可互換切換。**PawnIO Native 尚未綁定**；WMI 是獨立的 Windows 回報來源，不是核心後端；WinRing0 與 XsRegProbe 的既有呼叫尚未全面納入共用選路。**BlueSquadron** 的 C 核心驅動未封裝、未簽章、未執行驗證，**不列為生產核心路徑**。
2. **沒有微軟簽章**（EV 憑證＋WHQL 是錢與流程）。因此「從 GitHub Release 直連下載」是使用者的必要紀律；`SHA256SUMS.txt` 只能防傳輸損毀，不能防替換整個 Release 的攻擊者。
3. **審查不是第三方認證**。v3.17 的 116 條與 v3.18 的 111 條是作者與 AI 代理輔助的內部檢視，含審計者自己的誤報；完整清單與修復狀態見 [docs/審查報告-v3.17.md](docs/審查報告-v3.17.md)、[docs/審查報告-v3.18.md](docs/審查報告-v3.18.md)。
4. **硬體長尾**：1,225 把鍵在主流平台上覆蓋良好，特殊晶片組、OEM 客製 BIOS、虛擬機與老平台會落回六態的「讀不到＋原因」，那不是 bug 被藏起來，而是原因被寫出來。
5. **判讀留給人**：本工具不回答性能排名、推薦配置、購買建議，也不跨機型比大小。
6. **文檔稅**：代碼、鍵目錄、說明條目、百科、README 是五重表示；守門測試釘住一致性，而守門也會紅燈失守——長期解法是單一來源生成。
7. **bus factor**：專案由單人＋AI 代理維護，品質依賴守門人本人；HANDOFF 制度是對沖，不是解藥。

## 從原始碼建置

需要 .NET 10 SDK（本專案以 `net10.0-windows` 編譯，WPF＋WinForms 系統匣），文件工具另需 Python 3。

```bash
git clone https://github.com/Xinglanclever/XinSpect.git
cd XinSpect

dotnet build XinSpect.csproj -c Release          # 主程式
dotnet build XinSpectCli/XinSpectCli.csproj -c Release
dotnet test Tests/XinSpect.Tests.csproj          # 最近一次完整回歸：12,094 項通過（R432–441 開發樹）

python Tools/gen-docs-html.py                    # 百科來源與手冊 → 百科.html／手冊.html
python Tools/gen-readme-domains.py --check       # 守門：百科逐域展開與鍵目錄一致
```

送 PR 前請先讀 [CONTRIBUTING.md](CONTRIBUTING.md)；安全問題請依 [SECURITY.md](SECURITY.md) 回報，不要在 issue 裡貼未修補的細節。

## 文件導覽

| 文件 | 內容 |
|---|---|
| [官方網站](https://xinspect.de5.net) | 產品總覽、事實目錄、功能與資料源、版本沿革、下載（雙語，不掃描你的電腦） |
| [百科.html](百科.html) · [手冊.html](手冊.html) | 自足 HTML，含目錄與錨點，離線可讀；Desktop 點擊「百科」後下載、校驗並快取，CLI 仍內嵌百科 |
| [docs/百科-v3.17.md](docs/百科-v3.17.md) | 百科敘事主體（87 萬字）：逐頁解剖、逐鍵出處、門檻速查 |
| [docs/FEATURE-REFERENCE.md](docs/FEATURE-REFERENCE.md) | 功能與資料源對照 |
| [產品方向與完成標準](docs/PRODUCT-DIRECTION.md#zh-tw) | 工具箱、XS 核心、U10000、相容性與社群的後續方向 |
| [docs/AUDIT-CLAIMS-2026-11-12.md](docs/AUDIT-CLAIMS-2026-11-12.md) | 審計指控逐條核查 |
| [WHITEPAPER.md](WHITEPAPER.md) | 設計白皮書 |
| [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) | 第三方元件授權與來源 |
| [APPLICATION-LOG.md](APPLICATION-LOG.md) · [docs/ITERATIONS.md](docs/ITERATIONS.md) | 開發日誌與迭代紀錄 |

## 參與與回饋

- 送 PR／回報問題前先讀 [CONTRIBUTING.md](CONTRIBUTING.md)；本專案的行為準則見 [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md)。
- 安全問題請依 [SECURITY.md](SECURITY.md) 私下回報，不要在 issue 裡貼未修補的細節。
- 使用問題與已知限制見 [SUPPORT.md](SUPPORT.md)。

## 授權

雙授權，兩條路二選一、功能相同：

- **AGPL-3.0-or-later**：免費、可商業使用，但散布修改版或以網路服務提供時須以相同授權開源。
- **商業授權**（見 [COMMERCIAL-LICENSE.md](COMMERCIAL-LICENSE.md)）：付費，供閉源整合、隨硬體出貨或組織政策禁用 copyleft 的情況，不觸發原始碼公開義務。

第三人元件（Intel XTU SDK／LibreHardwareMonitor／TraceEvent／NAudio／WebView2 等）維持各自授權，`THIRD-PARTY-NOTICES.md` 逐欄記載其授權與來源。

## 版本沿革（近期）

- **v3.36 終端權限狀態、完整風扇盤點與新版操作手冊**（2026-11-30）：終端權限狀態、完整風扇盤點與新版操作手冊
- **v3.35 三語 CLI／TUI 融合、鍵盤導航與徽章可讀性修正**（2026-11-29）：三語 CLI／TUI 融合、鍵盤導航與徽章可讀性修正
- **v3.34 硬體工具整合與多語介面修正**（2026-11-28）：硬體工具整合與多語介面修正
- **v3.33 貓貓世界、即時監控與雙語部署器**（2026-11-22）：貓貓世界、即時監控與雙語部署器
- **v3.32 百科下載與桌面部署功能更新**（2026-11-21）：百科下載與桌面部署功能更新
- **v3.31 特別版：CLI 記憶體來源與 PCIe ECAM 邊界硬化**（2026-11-18）：WMI 設定速率保留來源狀態；修正 ECAM bus 255 回繞、短讀及畸形 AER 解碼。
- **v3.30 來源更清楚，量測更可靠**（2026-11-16）：來源更清楚，量測更可靠
- **v3.29 時序更精確，硬體掃描更可靠**（2026-11-16）：時序更精確，硬體掃描更可靠
- **v3.28 內建工具箱擴充與 Agent 唯讀橋接**（2026-11-14）：保留內建工具，新增自訂 EXE／網址及 protocol v1 唯讀橋接。
- **v3.27 記憶體 WMI 即時回退與 SPD 逾時修正**（2026-11-12）：記憶體 WMI 即時回退與 SPD 超時修正。
- **v3.26 DIMM SPD 偵測與診斷修正**（2026-11-12）：iMC 改用 Windows PnP 定位；補上 DDR5 0x51–0x57 hub 偵測及直讀／SMBIOS-WMI／CPU-Z 來源與耗時診斷。
- **v3.25 雙級安全模式與平台靶向深測**（2026-11-11）：兩級開關預設關閉；桌面與 CLI 共用安全設定及平台靶向 Deep Bench。新增 OpenCC 繁簡轉換與嚴格 Big5 解碼、PnP EC 存在性線索，並保留 EC 埠/RAM 不直接讀寫的界線。
- **v3.24 監控效能修復**（2026-11-10）：降低即時監控開銷與修正流量基準。CPU／DRAM 同義欄位依原生直讀 → WMI → CPU-Z 補缺；SPD JEDEC 基準不再被當成目前運行時序，修正歷史慢查詢重複取代結果。
- **v3.23 硬體判讀修復**（2026-11-10）：硬體解碼與證據準確度修復。
- **v3.22 企業離線基準**（2026-11-10）：企業離線基準與硬體來源契約。
- **v3.21**（2026-11-09）：深審第二批修正版：第三輪掃掠 15 補丁落地＋審計清單收口＋xsc 輸入區單線。
- **v3.20**（2026-11-08）：修復建置＋全庫深審：三處建置復通、CLI／桌面／服務層 30+ 修復。
- **v3.18**（2026-11-07）：審計落實版：116 條修復＋功耗誠實閘門＋按需提權。
- **v3.17**（2026-11-05）：終端機定稿：Claude Code 式界面、永不崩 REPL、百科嵌入。

完整 141 筆沿革見 [docs/百科-v3.17.md](docs/百科-v3.17.md) 第 11 部；逐版發布說明見 [Release 頁](https://github.com/Xinglanclever/XinSpect/releases)。

<a id="crypto-sponsorship"></a>

## 贊助

若你願意支持個人維護，可請作者喝杯咖啡；每筆贊助請至少等值 **1.5 USD**（USDT 約 1.5 USDT）。這只是自願贊助渠道，不附帶支援或回覆承諾。請先核對幣種與網路；鏈上轉帳通常無法撤回。

| 幣種 | 網路 | 地址 |
|---|---|---|
| USDT | Tron (TRC20) | `TQPk1DfaHBCKNt8W5UUJDH3XkwAArmmNqH` |
| USDT | Solana | `34o5GGmamdV8k9vYYaaRABZpSNXpphbSXdhBsASN8XN4` |
| USDT | BNB Smart Chain (BEP20) | `0x8811d8EF822cC9cf546fe24C565b861291e1B704` |
| USDC | Ethereum (ERC20) | `0x8811d8EF822cC9cf546fe24C565b861291e1B704` |
| USDC | Solana | `34o5GGmamdV8k9vYYaaRABZpSNXpphbSXdhBsASN8XN4` |
| USDC | BNB Smart Chain (BEP20) | `0x8811d8EF822cC9cf546fe24C565b861291e1B704` |
| ETH | Ethereum | `0x8811d8EF822cC9cf546fe24C565b861291e1B704` |
| BTC | Bitcoin | `1PsY7aUbmHEVdM4g5EVQLncMFDEFnak3qF` |

# R805 QPC計數頻率與時間源證據（2026-12-04）

TimerFoundation原先忽略QueryPerformanceFrequency成功值並把任何frequency顯示Hz；從kernel登錄值useplatformclock=1推QPC走HPET、useplatformtick=1推PM timer，再宣稱精度較差並建議移除。缺值／非int／例外全成0，讓無資料冒充預設狀態。頁面摘要也宣稱已知實際時間源、解析度要求來源與全部量測精度。

正式Collect現在使用ReadQpcRows。QPF成功且正值才發布counts/second，非正值／失敗／拒權／例外保留不可用，沒有猜頻率。這是counter頻率，不一定是底層硬體頻率，也沒有精度認證。WindowsXP+有效參數下QPF按官方契約預期成功，防禦性注入分支不代表已在真機重現native API違約。

原兩個登錄值各讀一次；真正DWORD0保留，負int以原32bit無符號值保留。缺值、非DWORD、拒權和讀錯分開，不顯示非DWORD任意payload或例外私密字串。這些是既有registry讀值，未核對BCD或生效開機設定；來源一律未核實。不從frequency或setting猜HPET、PMtimer、TSC或準確性。公開row形狀／列鍵保留，頁面摘要、英文及方法學同步；沒有BCD查詢或registry/BCD寫入、校準、新硬體種類或效能調校。

## 官方定義與本庫對照

| 官方依據 | 本庫原值／catalog | 處置與限制 |
|---|---|---|
| Microsoft QueryPerformanceFrequency，文件日期2020-06-25：成功值為counts/sec，開機時固定；失敗回0 | Collect不驗回傳bool | 同時要求成功及正frequency；未知沒有Hz |
| Microsoft Acquiring high-resolution time stamps：QPF頻率可經縮放或固定10MHz，不等同硬體oscillator | 頻率沒界定量別，頁面宣稱精度來源 | 明示計數頻率與精度未驗，未以頻率辨識timer |
| BCDEdit /set，文件日期2022-03-16：useplatformclock為平台clock；useplatformtick要求platform source/no synthetic timers；均debug用途 | 兩registry值直接推HPET／PM timer及精度下降 | 只留raw及取得狀態，未讀BCD，不發調校建議 |
| 固定catalog232/U10-CP-0232與233/U10-CP-0233要求TSC實測交叉／三源分列 | 本批僅修QPC依據 | 原ID／ordinal不重編，沒有測TSC頻率、漂移或睡眠，新增U完成0 |

官方Markdown從MicrosoftDocs原始碼下載，非第三方轉述；來源URL、ms.date、SHA及使用段落在WORK/next-defects/qpc-source-evidence/v1/spec-qualification.json。QPC guidance是R804原HTTP200頁的exact-byte重用，不冒稱fresh。QPF/BCD Learn頁urllib失敗，curl又遇TLS35／connect28；其後官方raw檔curl exit0並核實內容，沒有另外捕獲raw HTTP code，故不虛報200。web工具沒有可用reference，commentary中無效引用已明確撤回，不列證據。固定catalog commit d90ca6b51ea036340644f82b9e7c73a4f7d1bdb5及兩原始row存catalog-comparison.json。

## 驗證

- 舊服務private QpcSource負控制實際唯讀執行1例0通過／1失敗；當機回傳預設TSC/系統最佳選擇，未標未核實。這不是舊版本四種settings均重現，也不是舊collector注入或原生失敗矩陣。
- 一次集中target01實跑 **172/174**，0略過。29個新增展開案例／9方法全部通過：頻率bool/非正/上界、例外分類、四種0/1組合、獨立缺值／DWORDunsigned／非DWORD／讀錯、每項單次讀取、英文原因與raw保留。既有native status／TSC／Trust／英文等通過。
- 兩個失敗原TRX保留：TrackedSourcesTests因兩新測試檔尚未入index；scanner因舊ReadRegDword換為ReadRegistrySetting。補git intent-to-add及精確帳後，同8DLL不重建的close01僅相關守門 **16/16**，0失敗／略過；不是重寫target01為174全綠，也不是新full。
- scanner120不變；精確移除舊ReadRegDword constant-reader-branch c8265750…，新增ReadRegistrySetting 5257417c…，作者覆核其常數為缺值／型別／錯誤字串、非正常數字，by-design理由明列；其他119列metadata與順序不變。原ledger及差異存ledger-update.json，不降低scanner斷言。
- Release測試／CLI建置exit0、83／6 warnings、0errors；兩次2751凍結輸入各零漂移，8DLL同一組，README13未改。close的HTML／diff checks0。後補HANDOFF與本MD另核，不重跑full。
- target TRX SHA256 9b9776f0fb913deb4ae22f83bf519c255bdcacf51e17cdb446d3fdb4180132d3；close 679a9a3468d8963c4e996ad8646f32b1212810d6018cbf354091767b9ba85caa；red c8dca0dd6b25b7bada47977c6a0e4ad4366d8b1ebf209e5770d4398ec47ff4ef。原始logs/inputs/results均在WORK/evidence/qpc-source-evidence-*。

作者單獨覆核正式Collect接線、API不變、失敗／raw互不冒充、英文、來源及ledger。使用者禁止Agent，沒有獨立審查、像素驗證、實機QPC來源辨識或硬體矩陣認證。真正timestamp精度、frequency calibration、timer requester與PlatformTrust其他hypervisor/MSR結論仍未驗。

最新full仍R78915116/15129、13失敗；R790/791等定向修復不替代full。五README統計／生成器失敗依禁改保留。固定1000原ID／ordinal未重編，整段去重完成／待驗／缺口／blocked總數仍未知；ordinal354reserved、469原生速率、R364blocked、DWPDdeferred保持原狀。

Root單獨、Goalactive無budget、原生預設壓縮；不因上下文比例停工。README／版本3.36不改、不release/tag，MAIN dirty／untracked與失敗證據保留。僅精確交付本批九檔，實際push以clean-delivery收據為準。

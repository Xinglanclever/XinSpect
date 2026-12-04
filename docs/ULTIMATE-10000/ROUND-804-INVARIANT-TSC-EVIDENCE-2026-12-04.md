# R804 Invariant TSC宣告、缺值與計時適用性（2026-12-04）

CPUdecoder原先由EDX8=1直接稱時間換算成立，由0稱TSC一定隨頻率變動、任何TSC計時不可信；PlatformTrust同樣把宣告當成計時裁決。TimerFoundation未驗最大擴充葉就查80000007h，將非x86／缺葉／讀失敗壓成false，該列再說計時精度受限。這些都超出CPUID宣告可證成的範圍。

CPUdecoder、PlatformTrust的TSC列／verdict結尾、TimerFoundation的TSC列現在共用PlatformTrustDecoder.DescribeInvariantTsc(bool?)。true只說CPUID回報、跨核同步／頻率換算／精度未驗；false是未宣告且不推必然變速、不裁決QPC；null是未取得可用宣告，不能冒充bit0。Timer／Trust重用既有FinalInventoryFactsService.ReadInvariantTsc的nullable／最大擴充葉守門reader，該reader本身未改，沒有新硬體種類或重試。

保留CpuIdDecoder2.InvariantTscSupported()、CpuIdService.Decoder.DecodeInvariantTsc(uint)、PlatformTrustDecoder.Verdict(bool,uint?,bool)公開簽章；boolhelper仍依相容語意在未知回false，但內部畫面已用nullable。新增nullable Verdict與row seam支持正式consumer鏈；不新增全域狀態模型或量測校準。

## 官方依據與本庫對照

Intel319433-063 Table1-3，PDF49／印刷1-35，80000007h EDX8定義為TSC_INVARIANT宣告。整頁渲染已視讀；PDF SHA-256 cd8c4e425eb748fae108d58bbe35e03d56496fe1ee84cf8736da6fca03a4ef48。Microsoft Acquiring high-resolution time stamps的Windows7／Server2008R2、power-management FAQ及硬體timer段落說明TSC不適用時可選HPET／PM timer作QPC時間源；即使Invariant TSC仍有多處理器同步與VM遷移限制。QueryPerformanceCounter官方API原頁亦保留。

兩份Microsoft實際HTTP200頁、原URL／finalURL、SHA與Intel原件／PNG／文字在work/u10000-20261201-night/next-defects/invariant-tsc-evidence/v1/。web.run沒有可用引用；較早commentary的無效source標記已撤回，沒有將其當來源證據。來源是落盤原頁，不宣稱已驗證實機QPC來源或量測準確性。

| 官方依據 | 本庫原值／catalog | 判斷與處置 |
|---|---|---|
| CPUID EDX8僅宣告InvariantTSC | ordinal182／U10-CP-0182 bit8與官方一致；舊decoder卻升成時間換算保證 | 保留原ID／位元，只述宣告、未驗證限制 |
| Windows可改用平台counter、Invariant不保證跨處理器同步 | 舊CPU／Trust泛稱沒有bit就是所有相關計時不可信 | 移除一概否定與成功保證，不變更QPC實作 |
| 三源各自保留 | ordinal233／U10-CP-0233明定宣告／實測漂移／睡眠分列不合成 | 本批只修宣告consumer；漂移／睡眠未驗，新增完成0 |
| 先查最大擴充葉 | Timerboolhelper未守、主庫已有nullable reader | 重用既有reader，畫面缺葉／讀錯保留unknown |

固定catalog commit d90ca6b51ea036340644f82b9e7c73a4f7d1bdb5，兩原始row保存catalog-comparison.json。沒有以功能表／資料庫一致當成實機支援證明。

## 驗證與邊界

- 原公開CPUdecoder／TrustVerdict red01實跑10例0通過／10失敗、0略過。literal bitwords及publicboolverdict直接執行；這些是過度宣稱的首斷言失敗，不是十個獨立硬體缺陷。
- 改後一次集中target01 **437/437**、0失敗／略過；新增10＋14＝24展開案例／9方法。兩個舊測試曾強制不可信文案，改為依官方定義檢查未宣告、QPC限制及不一概裁決；其餘舊測試未改。注入正式timerrow覆蓋缺葉、位0／1、bit31不誤認、最大葉及宣告各讀一次、兩階段例外不洩私密字串；Trustnullable row／結尾與英文同源。
- Release測試／CLI建置exit0、83／6 warnings、0errors；HTML與diff checks0。2748凍結輸入／8DLL零漂移、13README未改。scanner／ledger120精確相同、canonicalledger與HEAD不變、無補帳。
- target TRX 4075aa6f6c91a27d73f281198eee05f71b0560bce02dac31179aec2f91dc093e；原red01 a17a38fdf5c9dcb20cb4949411976921f9bf19952a3daf4ee9b6706a8f6e3b21。後補HANDOFF與本MD另核，不覆寫原freeze、不為收口重跑full。

作者單人覆核正式接線、原API相容、nullable缺值、reader再用、英文及原始來源；使用者禁止Agent，無獨立審查。TimerFoundation以registry猜QPC實際來源、PlatformTrust其餘hypervisor／原生MSR結論仍未修，本批不認證整頁可信度。RawCache算式、整機cache範圍及XSAVE規範分歧仍待另批。

固定1000原ordinal／ID已重核，本批新增U完成宣稱0、全段去重完成／待驗／來源缺口／blocked總數未核。ordinal354 reserved、ordinal469完整原生速率、R364blocked及DWPDdeferred保持原狀。最新full仍R78915,116/15,129、13失敗；後續定向修復不替代full，五README統計失敗依禁改保留。

Root單獨、Goalactive無budget／原生預設壓縮；README／3.36未改，不release-tag，MAIN原dirty／untracked及所有失敗證據保留。只精確交付本批十二檔，推送以clean-delivery實際收據為準。

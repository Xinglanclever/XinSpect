# R802 CPUID功能位元、子葉界線與單次回報（2026-12-04）

現有CPU卡片FeatureTable把AMX／FP16四項放在7.1 EAX，把AVX512_BF16當AMX-BF16；MOVDIR兩位左移一位、LZCNT取ECX4。正式constructor逐功能重讀相同葉／子葉，並未依7.0 EAX檢查7.1存在性。這會漏報正確功能、誤報錯誤名稱，且同一張清單的同葉位元未必來自同次回報。

本批保留FeatureTable公開tuple形狀、全部原功能名稱、Features集合與來源標籤格式。修正七個既有名稱的映射，另把不同的AVX-512BF16正名列出，沒有重複別名。constructor使用ReadFeatureChips；先驗最大基本／擴充葉，負表值-1還原80000001h，7.1須由7.0 EAX最大子葉允許；每次收集各葉／子葉僅讀一次，所有同葉位元由同份回報解碼。例外仍向原鏈路傳播，不吞錯或回成功部分集合。

## 官方依據與本庫對照

Intel319433-063 Table1-3，PDF22／23／24／25／48，印刷1-8／1-9／1-10／1-11／1-34。PDF SHA-256 cd8c4e425eb748fae108d58bbe35e03d56496fe1ee84cf8736da6fca03a4ef48，五整頁渲染已視讀；原PDF、文字、PNG及spec-qualification在work/u10000-20261201-night/next-defects/cpuid-feature-evidence/v1/。來源URL記於intake；web.run此次開啟沒有可用body／引用，依實際落盤官方PDF，不捏造網頁引用。

| 原ID／ordinal | 官方定義 | 原Services/CpuIdService.cs | pinned catalog現值 | 處置 |
|---|---|---|---|---|
| U10-CP-0117／117 | 7.0 ECX27 MOVDIRI | ECX26 | b27，與官方一致 | 生產映射改27 |
| U10-CP-0118／118 | 7.0 ECX28 MOVDIR64B | ECX27 | b28，與官方一致 | 生產映射改28 |
| U10-CP-0134／134 | 7.0 EDX22 AMX_BF16 | 7.1 EAX5 | b14／key b14_amx_bf16，差異 | 生產改22；原ID／key保留、catalog差異待治理 |
| U10-CP-0135／135 | 7.0 EDX23 AVX512_FP16 | 7.1 EAX23 | b15／key b15_avx512_fp16，差異 | 生產改23；catalog差異保留 |
| U10-CP-0136／136 | 7.0 EDX24 AMX_TILE | 7.1 EAX24 | b16／key b16_amx_tile，差異；另要求leaf1D設定上限 | 生產位元改24；不冒稱完整設定上限 |
| U10-CP-0137／137 | 7.0 EDX25 AMX_INT8 | 7.1 EAX25 | b17／key b17_amx_int8，差異 | 生產改25；catalog差異保留 |
| U10-CP-0143／143 | 7.1 EAX5 AVX512_BF16 | 名稱誤成AMX-BF16 | b5，與官方一致 | 列出獨立AVX-512BF16 |
| U10-CP-0166／166 | 80000001h ECX5 LZCNT | ECX4 | b5，與官方一致 | 生產改5 |

catalog固定commit d90ca6b51ea036340644f82b9e7c73a4f7d1bdb5；本次保留八個原ID與原始定義，比對保存catalog-comparison.json。7.1 EAX23其實AVX_IFMA、24..25保留，不因它們為1就輸出AMX／FP16；ECX26亦不再成MOVDIRI。位元回報不等於OS已啟用AVX／AMX狀態或指令可執行性，沒有新增XGETBV、親和性或整機／逐核覆蓋承諾。

## 實跑與限制

- 原公開FeatureTable映射red01實跑16例：3通過／13語義失敗、0略過。literal暫存器fixtures經test-only投影查產品表；這是原產品映射資料證據，未執行舊原生constructor。失敗數不是獨立缺陷數。
- 改後一次集中target01 **331/331**，0失敗／略過；新增映射16例、正式collector注入17例，共33展開案例／10新方法。包含真正／錯誤位元、基本／擴充葉上限、7.1存在性、每葉一次、bit31／擴充unsigned、來源標籤和失敗傳播；既有測試未修改。
- Release測試／CLI建置exit0，83／6 warnings、0errors；HTML與diff checks0。2742凍結輸入與8DLL零漂移、13README名檔未改。scanner／ledger120身份精確相同，ledger canonical blob與HEAD相同，未補帳。
- target TRX 0e4a1b052f74722a187be3d83af9e9bde6b111167e2b562ff99d180ed6af5238；原red01 3ce5c651f4b7d90f65c7af3d124faabccdf5f63c8ebfab1c4d22034cc97649cb。後補HANDOFF及本MD另核，不改寫原freeze，不為收口重跑full。

runner產生script第一次查找模板空白行失敗，尚未寫runner、stage或啟動測試；修正錨點後才生成並執行。保留為工具錯誤，不冒充產品缺陷。作者單人覆核，使用者禁止獨立Agent。

固定1000個原ordinal／唯一ID已重核，本批新增U完成宣稱0，全段去重完成／待驗／來源缺口／blocked總數仍未核實。原catalog四項鍵差異、ordinal136附加設定要求不能因位元修正就算完成。ordinal354 reserved、ordinal469完整原生速率、R364 blocked、DWPD deferred不變。XSAVE高位圖、TSC過度判讀、RawCache算式及快取整機範圍仍待另批。

最新full保持R78915,116/15,129、13失敗；後續定向修復不替代full，五個README統計失敗依禁止修改保留。Root單獨、Goal active無budget／原生預設壓縮，README／3.36不改、不release-tag；MAIN原dirty／untracked與失敗證據保留。只精確交付本批六檔，推送以clean-delivery實際收據為準。

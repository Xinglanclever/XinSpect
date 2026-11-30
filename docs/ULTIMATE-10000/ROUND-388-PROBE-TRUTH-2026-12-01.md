# R388：A17/A19 探針真實性與服務庫掃描

日期：2026-12-01（UTC+08:00）。本輪修正既有能力的正確性，不新增鍵、不新增硬體寫入，也不把測試或掃描命中數換算為 U10000 完成率。

## 範圍與查重

使用原有 FinalInventoryFactsService、MeasurementMethodologyFactsService、NetworkSecurityInventoryFactsService 的鍵與讀取接縫；未建立同義能力。三者由 EvidenceCollection.CollectUsermodeSources 呼叫 EvidenceLabService.Load*，並經快照的事實串流輸出。CLI 的 CollectForCli 亦進入這條 usermode 路徑。這是來源接線追蹤，不冒稱整條 CLI 實機採集已驗收。

| 修補 | 原來的問題 | 本輪定義 |
|---|---|---|
| WOL／AppX／排程任務／RTC | 常數結構被發布為成功的零值 | 無實際 provider 時 NotSupported；保留鍵及注入接縫，不宣稱新增採集能力 |
| 方法學十鍵 | 推定單 NUMA，核心數冒充已量核心對，缺樣本冒充不適用 | 無採集器 NotSupported；缺樣本 Unknown；已提供單節點證據才 NotApplicable；非法／非有限數值與失敗樣本不發布數值 |
| 卸載／藍牙韌體／印表機韌體／音訊漂移 | 固定 -1／0 假成功 | 無 provider 時 NotSupported；音訊須有正的取樣期間及兩時鐘增量；真實零漂移仍可成立 |
| Invariant TSC | IsSupported && false 永遠否 | 先核最大擴充葉，再取 CPUID 80000007H:EDX[8]；缺葉／失敗為未知，不查不存在的葉 |
| 時間來源文字 | NtpServer 設定冒稱上次同步來源 | 明示是設定，未取實際上次來源；不輸出伺服器名稱 |
| LSA 程序數 | 沒列舉卻填 0 | 可空欄位，正式讀取顯示未讀取 |
| 防火牆 | CIM UInt16 被當 bool，全算停用；例外回成功零值 | 按 1=True、2=False 解碼，其他型別／值拒解；空 profile 或部分失敗不發布成功；WMI collection 確實釋放 |
| 電源事件 | 讀取例外回成功 0/0/0 | 公開 fact 邊界回讀取失敗，不把部分計數當完整成功 |

CPUID 位義沿用既有 CpuIdService／PlatformTrustService 所據 Intel SDM 葉契約。防火牆依 Windows MSFT_NetFirewallProfile CIM 類與 NetSecurity Enabled 列舉。本機唯讀檢查證實欄位為 UInt16、列舉 1/2，當時三份 profile 都回 1；此證據只適用這台 Windows。

## 掃描不是能力驗收

ProbeWiringGuardTests 使用 SDK 內附 Roslyn（僅測試專案參考，不增加產品套件），遞迴掃描全 Services/**/*.cs。規則包括常數 Read 回傳、常數預設 lambda、固定布林短路、catch 零值 aggregate、零量測配動態中繼資料。註解和字串中的假程式碼不算讀取器；方法及巢狀 lambda／local function 的 return 分開處理。

記帳 **196 個語法命中：184 項待核實、12 項已確認是安全拒絕／不可用後端或成功布林**，詳 PROBE-WIRING-DEBT.json。不是 196 個已確認缺陷，也不是 196 項已實作能力。每筆記錄檔案、成員、規則、正規化方法內容 SHA-256 與原因；新增／移除／方法內容變動都須重新核實。三個本輪服務另有零命中強制斷言，不能藉擴大債務帳重新放入同族問題。

此為語法層增量守門，**尚非全倉庫資料流／完整可達性證明**。目前只涵蓋服務庫、預設解析條件中的方法，不涵蓋所有屬性、常數別名、外部 factory、其他目錄及所有條件編譯組態。待核項目不因 baseline 綠燈而清零。CI push/PR 已加入掃描與掃描器負控測試。

## 驗證證據

工作目錄：obj/u10000-20261201-probes/。測試輸出採獨立 bin/U10000_20261201_*，不使用舊 Release DLL。

- scan01.trx：1 通過／1 失敗；初版空債務帳正確攔截掃描命中。
- target02.trx：78 通過／1 失敗；剩餘失敗為尚未記帳的掃描；建置 0 錯誤、41 個既有警告。
- target03.trx：136 通過／3 失敗；失敗為文件 Fact／Theory 方法數、總方法數與服務行數未同步，未降低守門或回寫預估全套數。
- negative.trx：**0 通過／2 預期失敗**。相容舊行為 mutant 恢復假核心延遲與假藍牙零數，兩項回歸均攔截到 Present 冒充 NotSupported。不是 literal 原碼重建或產品通過。negative-receipt.json 證明實驗後兩份來源 SHA-256 完全還原。
- firewall-schema.json：本機唯讀 CIM 型別與列舉證據，不含 profile 名稱或裝置識別資訊。
- runtime-smoke.log 與 runtime-diagnostic02.log：第一次正式讀取未通過，診斷為原有規則查詢選取不存在的 Name 屬性。CIM schema 確認只有 InstanceID 等欄位；改查 InstanceID，只計數而不輸出識別值。失敗紀錄保留，不把先前單元測試當實機成功。

最終 prefull05 定向 139/139 通過。full01 完整回歸 **10,218/10,218、0 失敗／略過、runner 5 分 33 秒**；2,240 份來源／設定／文件及 8 份 DLL 前後 hash 零漂移。runtime-smoke03／runtime-result 的 5 組唯讀檢查通過，包括 18 筆未支援投影、EvidenceLab 發布、快照 JSON、真實 CPUID 與防火牆計數。基線依實跑更新，見 baseline-applied.json。後補文件守門另記；上述歷史失敗不覆寫。完整收口與下一批見 [目前交接](HANDOFF-2026-12-01.md)。

後補文件／基線驗證 postdocs06 已另以 fresh 輸出建置並實跑 **292/292，0 失敗／略過，runner 1 分 4 秒**；2,241 份來源／設定／文件及 8 份 DLL 前後 hash 零漂移。TRX 時間為 2026-12-01 01:43:41.374084–01:44:47.136167（UTC+08:00），證據為 obj/u10000-20261201-probes/postdocs06/tests.trx 及 result.json。此結果驗證更新後基線及文件，不取代或改寫 full01 的 10,218 項凍結紀錄。

## 尚未完成與下一批

- 184 項語法候選須追到生產消費端與狀態投影。優先核實 ReadCi、ReadErrors、ReadAdvisory、ReadMrc、ReadDwpd、ReadBenchDrift 的成功零值或固定結論，再分小批實作來源與反例。
- 未新增主動 NUMA／核心延遲微測、音訊取樣、睡眠測試、WOL 計數器、韌體讀取或 AppX 簽章驗證；仍缺實際 provider。
- WMI／EventLog 核心呼叫硬取消、來源更新時間、完整平台矩陣未完成。電源事件 provider 篩選、1074 語意與截斷範圍另核。
- R383–387 記憶體身份／來源／CLI／ECAM 狀態須按現有來源重整，不能拿 11-17 的「候選未套」覆蓋後來實作。WH-0001／目前控制器時序及 R364 AuditLog 不因本輪測試而完成。

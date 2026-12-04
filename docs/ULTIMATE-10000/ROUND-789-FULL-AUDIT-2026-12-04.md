# R789 完整回歸與失敗分流（2026-12-04）

在 `0d74a6f017972dbf40c388e2b1166614c8d23d3b` 凍結來源，沿用 R788 已驗證的 Release 測試組件，執行不帶 filter 的完整回歸。實跑 **15,129 項，15,116 通過、13 失敗、0 略過**；runner exit 1、約 6 分 29 秒。這是有來源資格的失敗結果，不能稱為新全綠基線。歷史完整全綠基線仍為 12,094。

## 證據資格

- `work/u10000-20261201-night/evidence/r789-full-audit-current-source01/` 保留 runner 結果、完整 log、原始 TRX、前後 manifest 與 failure-triage。
- 2,714 個既有 tracked inputs 的前後 SHA-256 完全一致；八個相關 XinSpect DLL 的前後 SHA-256 完全一致，HEAD 與工作樹未變。
- 原始 TRX SHA-256：`170d3132f4bd895ed8c8ba74816d00c41e7e0ea3566680b58932b438568d822d`。
- build provenance 為 R788 focused batch 的測試／CLI Release 建置，兩者 exit 0、80／6 warnings；本次 full runner 沒有重建或重新凍結 DLL。

## 真實失敗

| 分組 | 數量 | 證據及續作 |
|---|---:|---|
| WPF 跨 Dispatcher | 7 | SensorPanelUiTests 一項、ThemeSwitchTests 六項。全域語言／主題事件同步呼叫另一 STA 的 HelpDot，Apply 讀 HelpKey 時觸發 VerifyAccess。優先修正 owner dispatcher 與載入／卸載生命週期，新增可重現回歸。 |
| README 統計／生成檢查 | 5 | 保留原失敗；依使用者禁止修改 README 的指示，不改檔案、不停用或移除測試。 |
| 發版腳本文字斷言 | 1 | ReleasePipelineTests 比對已過時的 commit 說明字串；後續核對實際腳本閘門，再決定合適的語義測試。沒有執行發版。 |

此報告不把七個同根因失敗算成七個獨立產品缺陷，也不把測試數折成 U 項完成數。固定 U1–1000 的全體 complete／partial／pending／failed 總數仍未完成對照驗證；ordinal 354／U10-MM-0049 缺 reserved，維持 partial，本輪新完成 U 項為 0。

Root 單獨執行，禁止任何子 agent 或並行 writer。保留全部原 dirty／untracked 與歷史失敗。README 未改、版本 3.36、不建立 release／tag；原生預設自動壓縮政策不變。

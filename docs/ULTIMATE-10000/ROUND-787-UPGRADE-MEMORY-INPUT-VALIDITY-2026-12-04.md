# R787：升級建議的記憶體數值邊界

2026-12-04。基底 e32fcad08c17abecd27a6593fbc2d797121b2dbd，來源版本 3.36。固定 U1–1000，Root 單獨執行，沒有新增 U 完成數。

## 缺陷與修正

UpgradeAdvisor 原先只以容量小於等於零作為缺資料判斷，NaN 會繞過檢查，正無限大也會被列入建議證據；正無限大與超過 100 的使用率會觸發擴容建議。沒有有效記憶體資料時，最後的報告還可能回傳 Good，宣稱仍有餘裕。另有短於既有 30 分鐘門檻的資料被寫入「長期使用率」證據。

現在容量須為有限正值，使用率須為有限的 0–100，且達到既有歷史時長門檻才能提供長期壓力證據。容量或使用率歷史無效且沒有其他已成立的瓶頸時，報告維持 Neutral／尚無定論，並列明缺口；不影響其他部位已成立的判斷。新增的三句產品文字有對應英文翻譯。

UpgradeFactsCollector 的模組容量總和若無效，改走既有已發布的實體記憶體快照；仍拿不到有效快照時保留原未知慣例 0，不把它呈現為正常零容量。測試確認不增加 live sensor 讀取，仍遵守同一 frame、過期與失敗規則。本批沒有新資料來源、硬體命令或拓撲推測。

## 官方依據與本庫對照

Microsoft Learn [Double.IsFinite，.NET 10](https://learn.microsoft.com/en-us/dotnet/api/system.double.isfinite?view=net-10.0) 說明有限值檢查排除 NaN 及無限值，零仍屬有限值。2026-12-04 實際取得 HTTP 200，原頁及 receipt 存於 WORK/next-defects/upgrade-memory-input-validity/v1/official-sources/，SHA-256 ba5fef21f80a83879f68b0959b4023b610f983c5f34acafdd061ee59cfdfb5c8。

對照本庫：UpgradeAdvisor.Memory 原先只有 <= 0 與 >= 85 比較，Collector 原先優先接受任何 > 0 的模組總量；現在均在比較前加有限值與領域範圍檢查。容量須大於零、百分比 0–100 是本庫量的定義；30 分鐘與 85 門檻是既有產品政策，並非 Microsoft 的硬體標準或支援認證。

固定指派中，ordinal354／U10-MM-0049 的 mem.os.total 仍缺 reserved，維持 partial。文字搜尋另找到 ordinal417／U10-SB-0052，但它是 SMBIOS Type4 CPU upgrade 欄位，與這次記憶體建議無關，不能借用該 ID 計完成。全域 U1–1000 complete／partial／pending 對帳仍未知。

## 驗證

- red01：29 項中 20 失敗、9 通過，其中兩個失敗是 nullable double 的 InlineData 誤用 Int32。只修 fixture 的 -1 為 -1.0 後，未改生產碼即跑 red02：29 項中 20 個語意失敗、9 通過，0 fixture error。兩次 TRX／logs 原樣保留。
- clean-target01：157/157 通過，0 failed、0 skipped；包含 6 個新方法展開的 29 案例、既有 UpgradeAdvisor、相關 SensorObservation 升級消費端、英文目錄／語言往返及 scanner parity。
- 測試與 CLI Release 建置 exit0，80／6 warnings、0 errors；HTML 生成同步檢查與 diff check exit0。2,712 個既有 tracked inputs 在執行期間 drift0，包含 13 個 README 名稱檔。scanner ledger 119 身份不變。
- TRX：WORK/evidence/upgrade-memory-input-validity-clean-target01/tests.trx；SHA-256 d88a92af320afb00ff4f2ff2fd02dae60d1aab10d7d0a35ea73982bc5bcef589。此 MD 在測試後新增，不在當次凍結來源內。

這是集中驗證，非新 full-suite；完整全綠基線仍歷史 12,094，先前 README 統計失敗保留。作者自行覆核，未派獨立 Agent。README、版本、release/tag 均未變；提交／遠端 SHA 另見 clean-delivery receipt 與 checkpoint。

下一項：單支記憶體模組不等於已知通道配置，也不證明增加一支會有固定效益；接續核對官方資料與現有 consumer，修正該建議的過度推論。

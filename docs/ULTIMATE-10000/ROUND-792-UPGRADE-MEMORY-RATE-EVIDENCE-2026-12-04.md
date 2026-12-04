# R792 記憶體速率建議的來源適配（2026-12-04）

升級建議原本把 WMI ConfiguredClockSpeed 與 Speed 各自取所有模組的最大值，再以九成比例斷言 XMP／EXPO 未開，直接要求修改 BIOS 並承諾遊戲／轉檔增益。兩個最大值可能來自不同裝置，缺欄位也會被最大值掩蓋；這些原始欄位沒有設定檔支援或目前啟用狀態的證據。

現在只接受本次清單所有模組共有的有效欄位配對；缺值、負值或不同配對留 0／未知，模組數與容量的既有來源保留。清單一致不代表全機盤點完整，也不證明物理通道拓撲。UpgradeFacts 的既有公開名稱 MemSpeedMhz／MemRatedMhz 保留相容，註解明確標示是原始回報，不是控制器實測或 SPD 設定檔額定值。

兩個有效原始值不同時只提供 Neutral、score20 的來源／平台配置核對，成本與效益待確認；不再計算九成比例、斷言未開或直接建議開啟設定檔。兩值相同也不能確認設定檔支援／啟用，Confidence 持續明示尚無此狀態。相關文字補英文。

## 官方定義的限制

已保存的 Microsoft Win32_PhysicalMemory 原頁將 ConfiguredClockSpeed 定義為 MHz、Speed 定義為 nanoseconds，並將兩者對應到 SMBIOS Memory Device。已保存的 DMTF DSP0134 3.8.0 第100–101頁則將 Speed 與 Configured Memory Speed 定義為 MT/s，Speed 是最大能力，不是目前實測。此處明確保留文件衝突，不從數字外觀推測單位，也不做乘二／倒數換算。產品提示將兩欄列為原始值與未核實單位，不宣稱修完其他畫面或所有速率消費端。

兩份來源及 SHA-256 存於 work/u10000-20261201-night/next-defects/upgrade-memory-rate-evidence/v1/official-sources/；沿用已取得官方原頁，不冒稱本次重新取得。

- Microsoft HTML SHA-256：1691e9d178bfe74c83721914253dd6cbd8ac34dc1982a81082f61271d0981a26。
- DMTF 頁面摘錄 SHA-256：fe3ecbff95db94c8f334bc1ef122320b1c53d83a71980a44c6cf9244ce63fe64。
- Web 工具未提供可解析引用 ID；先前兩次引文錯誤及本輪一次錯誤已明確撤回，不以虛構 ID 作為來源資格。

## 批次驗證

舊產品的24個相關案例得到9通過／15真實失敗。改後一次集中 **187／187、0失敗／略過**；含四個新方法與一個修訂方法、淨增23展開案例，以及既有建議／sensor fallback／英文／scanner守門。collector 測試繞過 MainViewModel 建構式，只替換其模組與時序容器並呼叫現有 Memory 邊界，不啟動硬體服務。

測試／CLI Release 建置 exit0，80／6 warnings、0 errors；HTML／diff checks exit0。2,719 個凍結輸入零漂移（含新測試與十三個 README 名檔）；scanner／ledger119精確身份相同、ledger bytes 未改。TRX SHA-256：c5adfe9d697792b2c45423111fa4a9fe8ac5d26ed28ac6539dce7933b9a904d2。證據在 work/u10000-20261201-night/evidence/upgrade-memory-rate-evidence-clean-target01/。

本輪定向結果不能取代 R789 完整15116／15129的失敗紀錄。歷史全綠full基線12094；README檢查仍依指示保留。Root單獨、禁止Agent／並行writer，README／版本3.36／release／tag不變，所有主目錄dirty／untracked保留。新U完成項0，固定U1–1000整體完成狀態仍未對照驗證。後續候選是模組卡片仍把同一WMI Speed顯示為「額定」MHz，另批修正。

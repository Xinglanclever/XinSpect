# R796 記憶體頻寬比較的證據邊界（2026-12-04）

原生產入口將WMI模組數當成獨立通道數，將ConfiguredClockSpeed原始欄位當成已核MT/s，再把這個假設的理論分母用於每列達成率、插槽錯誤診斷與60–85%正常比例。即使文字提到假設，仍不足以支持整機配置結論。容量未知的清單列被過濾、不同原始速率取最低值，也會讓不完整清單看似具有共同設定。

現在生產量測保留本程式吞吐、同輪相對條形與負載曲線；實際共用BuildMeasuredRows不接收理論分母，達成率列顯示—。Judge保留實測文字與未作配置診斷的Severity0，不據此指示換插槽，也不設定正常比例。清單每列須有有限正容量及共同正原始設定，才呈現共同回報；任一未知列仍計入清單列數。WMI單位、有效通道與資料寬度未核實時，維持不做理論比較。GB/s／假設比值的共用數學及顯示拒絕非有限結果；原有公開假設算式API保留供明確已知假設的呼叫者，不代表硬體證據。

BenchView同時移除「並行量測一定不超過已知理論上限」的斷言；只說明兩種程式量測方法不同。沒有執行重負載RunAsync或新增硬體採集。LoadedLatency的比例判讀及階梯極大整數邊界另列下一批，不由本批綠燈推定修好。

## 定義、來源與範圍

| 定義依據 | 修正 | 仍未取得的證據 |
|---|---|---|
| 本庫工程憲法／方法學要求同一量、單位、裝置與範圍才可比較；Reported不是實測認證 | 不從DIMM列數推獨立通道，不從WMI未核單位推整機上限 | 有效通道、資料寬度、單位及完整硬體盤點 |
| Microsoft Win32_PhysicalMemory的ConfiguredClockSpeed／Speed單位與DMTF DSP0134 3.8.0 Type17頁100–101存在既有文件差異，R792–795已保存原頁／hash | 共同原始數字保留，不在本入口擅自換算MT/s | 其他速率消費端仍有歷史單位宣稱，不稱全部已解 |
| STREAM測量的是指定程式與存取型態達成的頻寬；量測方法不構成DIMM／通道拓撲證據 | 實際量測列與相對曲線保留，取消無根據的達成率／插槽診斷 | 硬體矩陣、精度與像素未驗 |
| 固定catalog d90ca6b51ea036340644f82b9e7c73a4f7d1bdb5，ordinal469／U10-SB-0104／sb.type17.speed | 原ID與定義不變；本批是既有消費端適配 | 新U完成項0；U1–1000去重總完成數未驗 |

原始來源：[Microsoft Win32_PhysicalMemory](https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-physicalmemory)、[DMTF DSP0134 3.8.0](https://www.dmtf.org/sites/default/files/standards/documents/DSP0134_3.8.0.pdf)、[STREAM FAQ](https://www.cs.virginia.edu/stream/ref.html)。Microsoft／DMTF副本沿用R793歸檔，不宣稱當次重新下載或最新版本；SHA-256分別1691e9d178bfe74c83721914253dd6cbd8ac34dc1982a81082f61271d0981a26、fe3ecbff95db94c8f334bc1ef122320b1c53d83a71980a44c6cf9244ce63fe64。

## 驗證

舊產品17個新邊界案例1通過／16語義失敗，原TRX保留。改後一次集中 **509/509、0失敗／略過**；六個新方法18展開案例，另修訂七個既有測試方法與一個共用斷言helper。最後新增的1例直接執行正式共用量測row投影；它沒有被冒稱納入先前舊產品17例。假設算式的既有API測試保留。

測試／CLI Release建置exit0，80／6 warnings、0 errors；HTML／diff checks exit0。2,724個凍結輸入與8份DLL核對無漂移，含13個README名檔；scanner／ledger119精確身份相同、ledger bytes未改。TRX SHA-256：c517a1280052304105069e5d835884fe72127bd01a9012d6cf5147a46f394818。證據在 work/u10000-20261201-night/evidence/bandwidth-comparison-evidence-clean-target01/。新增輪次文檔在測後另行核對，沒有回寫測試freeze。

最新full仍R789：15,116通過／15,129執行、13失敗；其中7項HelpDot已在R790集中修正、1項過時release文字斷言於R791換成可執行失敗閘門，5項README統計／生成器在禁止README範圍內保留。沒有把後續定向綠燈相加成新full；歷史全綠基線12,094。Root單獨、禁止Agent與並行writer；README／來源3.36不變，不release／tag，主目錄原dirty／untracked保留。

# R797 負載延遲的有效樣本、判讀與階梯邊界（2026-12-04）

原SummarizeLoaded將三倍延遲當成記憶體瓶頸與升級方向，較低倍數稱通用常見範圍；沒有驗NaN／Infinity或基線唯一性，最高已測點也被文字當成滿載。LoadedLatencyRow可以顯示∞ ns。ThreadLadder／LoadLadder的int倍增則會回繞到負數與0，LoadLadder的int.MinValue先減1亦回繞，公開極端輸入無法終止。

現在只用唯一有限正基線與有效負載延遲比較；排除無效點時明列有效／提供數，保留最慢的已測點與當時吞吐。缺吞吐不抹除有效延遲。不能表示的倍數明說不可表示；極小正數用G6避免顯示0.0。數值變大或變小都不再推出硬體因果、正常比例或升級方向。排程、快取、負載分布與NUMA未隔離，未設定親和性不稱保留實體核心。初始比較提示沿用未核實基礎。

階梯先處理既有非正／單邏輯CPU fallback，再用long倍增並在int正域內轉回；int.MaxValue只產有界點列，不代表支援建立數十億執行緒。公開簽章、核心工作負載與風險門檻不變，無新採集／重負載／硬體操作。方法學更新R796的共同原始欄位與不推理論分母契約，交接補R794–796已交付結果。

## 定義與原始證據

| 依據 | 原／新行為 | 限制 |
|---|---|---|
| 工程憲法／公開方法學：量測範圍與因果分開；Intel MLC官方說明負載延遲與快取／記憶體、NUMA條件 | 原三倍導出通道／頻率升級、較低稱正常；新保留數值／倍數與已測點比較，明示無法定位因果 | 沒有把本程式稱Intel MLC或取得同等量測條件，也未驗真實應用升級收益 |
| C# unchecked整數運算回繞；原兩個for用int乘2，LoadLadder先減1 | 原極端輸入不終止；新更寬倍增與先驗邊界 | 公開API反例，不代表Environment.ProcessorCount實際會達這個數 |
| 固定catalog d90ca6b51ea036340644f82b9e7c73a4f7d1bdb5／U1–1000原ID | 既有消費端／純數學修正，不新增原生欄位或重新編號 | 本批新U完成項0；去重總完成數仍未驗 |

官方定義：[Intel Memory Latency Checker](https://www.intel.com/content/www/us/en/developer/articles/tool/intelr-memory-latency-checker.html)、[Microsoft checked／unchecked](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/statements/checked-and-unchecked)、[.NET GC heap hard limit](https://learn.microsoft.com/en-us/dotnet/core/runtime-config/garbage-collector)。僅作量測與運算定義對照，沒有以官方工具名稱認證本程式。

## 實跑與交付資格

舊產品17例6通過／11語義失敗，原TRX保留。原始Math source逐bytes複製至獨立console harness，未插樁；每次程序限制32MiB GC heap與5秒wall budget。正常ThreadLadder(24)輸出[1,2,4,8,16,24]；ThreadLadder(int.MaxValue)、LoadLadder(int.MaxValue)、LoadLadder(int.MinValue)三次均捕捉受限堆耗盡exit42，沒有timeout。原source SHA與啟動時讀到的32MiB上限、每次stdout／exit均保存；這些是預期失敗，沒有記成產品通過。舊無界函式未在xunit host執行。

改後一次集中 **555/555、0失敗／略過**，含9個新方法／23展開案例（負載17、階梯6），以及實際MemoryEccWheaStress與legacy adapter、既有DeepBench／記憶體來源／CLI／模型／英文／scanner守門。兩個既有過度判讀測試改驗實測數字與不作因果／正常比例結論；未放寬數值斷言。

測試／CLI Release建置exit0、80／6 warnings、0 errors，HTML／diff checks0；2,727凍結輸入及8DLL SHA核對無漂移，13個README名檔不變，scanner／ledger119精確身份相同且ledger bytes未改。TRX SHA-256：e92d68a166de24101a065e0768b65e38a439b333e0e6c640fe726d4444117800。原始證據在 work/u10000-20261201-night/evidence/loaded-latency-evidence-clean-target01/，紅控與受限harness在loaded-latency-evidence-red01/。輪次文檔測後另核，沒有回寫原freeze。

無新full／硬體矩陣／像素；最新full仍R78915,116/15,129、13失敗，後續定向修復不替代full；歷史全綠基線12,094。5個README統計／生成器失敗依禁改README保留。Root單獨，禁止Agent／並行writer；README／來源3.36、不release／tag，原主目錄dirty／untracked保留。

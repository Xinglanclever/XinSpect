# R720–731：FV 延伸表頭邊界與 FFS 不完整合計

2026-12-04，Asia/Singapore。固定U1–1000、ordinal705／U10-FW-0050。下表是12處相關修正，不是12個獨立功能或清單完成數。base a7e4cbb943df2714b5dd15e821dfc735e3efd8cd；版本3.36，不release／tag，不改任何README。

| 位置 | 修正與界線 |
|---|---|
| R720 宣告保留 | 非零ExtHeaderOffset即保留ExtHeader宣告；固定結構不在範圍內亦不能靜默當作無延伸。 |
| R721 對齊 | ExtHeaderOffset依PI規格須4-byte對齊；首FFS另依8-byte對齊。 |
| R722 固定欄位 | 拒絕延伸表頭起點與FV固定0x38-byte欄位交疊。 |
| R723 固定結構 | 完整GUID＋UINT32共20 bytes須位於自身FV，不借相鄰FV或輸入尾段。 |
| R724 有號性 | ExtHeaderSize按UINT32讀取；高位值保留為實際尺寸並拒絕越界，不能負值fallback。 |
| R725 最小長度 | 0至19均不足以容納固定延伸結構。 |
| R726 完整範圍 | 以剩餘長度驗證整個宣告尺寸，不先做可能溢出的相加。 |
| R727 首檔位置 | 延伸結尾對齊後不能落回HeaderLength內；不要求ExtHeaderOffset大於HeaderLength，保留涵蓋延伸結構／填充的正控。 |
| R728 停止而不猜 | 無效宣告停止內部FFS，FileWalkComplete=false並附有界原因；保留FV正面表頭、舊API與外層後續FV掃描，SkippedCount原義不改。 |
| R729 摘要 | 明說宣告延伸標頭及已列檔案，覆蓋原因與正常空集合分開。 |
| R730 合計 | fw.fv.cross遇FFS容器早停或缺列，完整檔案數Unknown／null numeric；可見明細保留。單純內部區段停止不否定已完整列出的FFS檔案數。 |
| R731 明細列 | 零已列檔案但FFS未走完時明說未完成，不能顯示「無已生效檔案」。 |

原UefiFvInfo positional constructor、DecodeFvs與cross兩參數方法均保留。ExtHeader旗標明確只表示宣告，不能當有效性認證。非空legacy清單仍陳述已提供項目；本批只對明確FFS早停／計數不一致及外層早停收緊合計。區段樹的數字仍是已觀察節點，不推論完整總數。

來源：UEFI PI 1.8A Vol.3 §3.2.1／3.2.2（2026-12-04經web讀到官方Code Definitions；獨立urllib下載HTML的403原失敗保留，沒有冒稱保存HTML）。固定edk2 commit9816c5cd6d79895342b19886afc0160878b71f4c之PiFirmwareVolume.h、Pei/FwVol/FwVol.c與GenFvInternalLib.c原bytes、SHA及下載時間在WORK/next-defects/fv-extension-header/v1/primary/。上游將延伸表頭放PAD payload，首FFS從延伸結尾對齊；固定欄位／起點交疊停止是本版保守政策。

合成回歸覆蓋尺寸0–19／超界／高位、固定結構截斷、位移對齊、固定欄位及HeaderLength關係；合法PAD＋延伸＋後續FFS、HeaderLength涵蓋延伸、恰好FV結尾、零宣告為正控。另驗相鄰FV不借資料、內外停止分離、PE／gaps／cross／summary／DescribeRows及正式snapshot JSON六態、原因512字元契約和輸入不被修改。FFS缺列既有測試改為更強Unknown／null斷言，沒有跳過或降低失敗要求。

本批集中build/test已完成，target01為534/534通過；詳見下列實際證據。集中驗證使用新隔離輸出bin/U10000_20261204_batch24/，保留原始log/TRX及所列輸入hash；不是全庫／DLL前後freeze。完整全綠基線仍R432–441的12,094/12,094，不能用本批定向替代。AST現況8206 Fact（含7 Property）＋1158 Theory＝9364方法、739服務／1910 C#／867測試檔，不是runtime案例數。

本批沒有新增硬體讀取，沒有驗證SPI實機、WPF互動、原生記憶體整理或完整硬體矩陣。尚未驗證完整block map內容及extension entry逐項格式／語義；不因本次範圍驗證宣稱整個FV合法。R364 AuditLog仍blocked，DWPD deferred；使用者MemoryService核查的修復另批處理。

使用者最新禁止派遣Agent；原生清單兩次只有Root running、兩個子Agent completed，無running子孫需中斷。實際stop呼叫清單為空；agent-stop-state.json與checkpoint已如實記錄，不冒稱中斷。Root單獨實作及覆核，沒有外部獨審或新聊天派工；保留既有成果。

## 實際集中驗證

target01測試／CLI建置均exit0，警告80／6、0錯誤；實跑534/534、0failed／skipped。UefiFvTests由26增為72（新增46個展開案例），既有遍歷61/61、區段形狀78/78、PE目錄77/77、FFS cross5/5及全部所選來源／文件／scanner守門通過。這些是同一輪filter的分帳，不能再重複相加。

十個所列輸入SHA前後無漂移；scanner與ledger均119個唯一精確身份一致，零新增／移除，ledger未寫。TRX、真counters／時間／命令／log見WORK/evidence/fv-extension-batch-target01/；qualification重新解析並核對原TRX hash。DLL僅為回合末hash觀察，不是前後freeze。沒有執行full、舊版負控、native SPI／WPF互動或硬體矩陣。

百科／生成HTML按實際來源AST同步8206 Fact（含7 Property）＋1158 Theory＝9364方法；README四檔與base hash完全相同。兩官方generator --check均exit0；原先HTML下載403與其原證據保留，web成功讀取不改寫成檔案下載成功。

收尾只用既有本輪產物補一次來源／公開文件／scanner守門；結果與Git提交／遠端核對另存WORK receipt，不回寫target01原始證據。

# R507–516：SMBIOS 格式與完整性政策批次

日期：2026-12-02，Asia/Singapore。來源3.36，不發版／tag。按使用者要求，集中10個相關修正位置後驗證；不是10個獨立缺陷、功能或U10000百分比。

| 位置 | 修改與邊界 |
|---|---|
| R507 Type45未知大小 | UINT64_MAX轉成null，不再展示為巨大已知映像。 |
| R508 Type45合法零 | 0 bytes明確顯示，保留其他合法64-bit值；item numeric原本即null。 |
| R509 Type45關聯範圍 | 先驗18h固定區，再驗18h+2*n；缺少任何宣告handle不發布截斷清單，未來尾部仍接受。 |
| R510 Type45盤點失敗 | null／throwing磁碟盤點只使交叉事實ReadError／Unknown trust／null numeric；真正空盤點仍成功零。 |
| R511 Type2多筆 | 移除不適用的singleton限制，保留重複handle檢查。 |
| R512 Type3多筆 | 多機箱不再只因筆數被判重複singleton；0／1／32仍檢查。 |
| R513 Type7最短前綴 | 參照最短長度13h改0Fh；不等於既有cache詳細producer新增legacy發布。 |
| R514 長度描述 | MinimumPrefixLength名稱與計數只描述參照前綴差異，長尾不證成較新韌體或未解碼欄位。 |
| R515 Type39短資料 | 三個PSU家族鍵不再將短結構當缺席或完整子集合計；有效明細僅列為部分。 |
| R516 Type41短資料 | 兩個onboard鍵獨立保留格式失敗；另一家族與全合法輸出保持。 |

## 整合與定義

三包位於WORK/next-defects/smbios-type45-format-batch/v1、smbios-structure-policy-batch/v1、smbios-power-format-batch/v1。Root依base／候選及獨審hash核對、逐byte整合與讀回；收據為smbios-policy-batch-intake-*.json。三份獨審只代表靜態PASS，實際集中執行另記，不預填通過。

Type45與Power以本機官方DMTF DSP0134 3.8.0 Table133／116／120核對；Type2／3多筆與Type7前綴另由作者及獨審核對正式3.6／3.8。3.8 PDF為1,341,607 bytes，SHA256 41abb49b4510b71ba3418136b4359e14c3173a718b970fd8546f92c5ae1a5138。Type45未成功獨立取得EDK2，不宣稱已讀。詳細規格定位及實際生產消費鏈見各REPORT與INDEPENDENT-REVIEW。

保留公開positional API、key與順序、既有seams。Type45版本交叉比對仍使用既有可用版本子集、Ordinal匹配；null NIC計數不使磁碟盤點失效。未增加handle目標身份驗證。Type7長度13h相對0Fh參照會由Present變Unknown；0Fh由ReadError變Present，0Eh仍ReadError，1Bh仍Unknown。SmbiosProcessorFactsService仍只接受>=13h cache詳細列。

Type39合法最短為10h而非16h，後者含較晚選用handle；Type41為0Bh。短列只使該家族ReadError／Unknown信任／null numeric，count／sum不刊倖存子集，正常明細加部分標示。真正0W、8000h未知sentinel、未在位及無此type政策保持。舊單鍵sb.psu不在本批，沒有宣稱全SMBIOS完整性。

## 集中驗證安排

新增三類共23方法（12 Fact＋11 Theory）、60個宣告展開案例，另精確修改既有Power一個Fact的舊缺席預期；皆待本批實跑，宣告不是runner結果。集中範圍含raw parser→實際Collect、Type45／Structure／Power舊新回歸、相關共享模型與來源／公開文件／scanner守門。Category=RealHardware排除，未跑真韌體／WMI／硬體矩陣。

完整全綠基線仍為R432–441的12,094/12,094，本批不重跑full或由方法／定向數推算。原始失敗保留，必要時只修實際錯誤並做必要收尾。所列變更輸入hash不是全倉庫freeze，DLL僅回合末觀察；scanner按實際export精確身份核對，未預先改ledger。R364 AuditLog仍blocked，DWPD期間／精度暫緩。

來源AST：739服務／1,879 C#／836測試檔；8,052 Fact（含7 Property）＋956 Theory＝9,008方法。

## 集中實跑

smbios-policy-batch-target01：測試與CLI建置exit0，80／6個警告、0編譯錯誤。TRX實跑286/286、0失敗／略過，包含Type45新32、Structure新9與Power新19，共60/60；既有三類與raw parser及相關共享模型亦在同一回合通過。沒有執行原碼負控或真硬體矩陣，不補稱已驗。

18個所列變更輸入前後SHA256零漂移；scanner export／ledger均125個精確身份，零新增／移除、ledger未寫。DLL只記回合末觀察，非全倉庫或DLL前後freeze。本批無失敗修補，source及測試程式內容保持target01（最終Type45測試EOF清理另記）；結果及交接更新後僅沿用成功產物補來源／公開文件／scanner必要收尾，不重建或重跑full。原始log、TRX與qualification在WORK/evidence/smbios-policy-batch-target01及smbios-policy-batch-target01-qualification.json。

smbios-policy-batch-close01：沿用target01成功產物，不重建，來源／公開文件／scanner必要守門實跑43/43、0失敗／略過。18個所列輸入前後hash零漂移；scanner與ledger仍125個精確身份相同。兩輪分帳，不把329次通過稱作一次full。source及測試程式內容維持target01（最終Type45測試EOF清理另記），最後僅補實際結果文字，不為此再跑全套。

最終Git whitespace守門捕獲Type45新測試多一個EOF空白行，Root僅刪此外部空白行，沒有更動C# token／斷言；原候選與target01 hash及smbios-policy-batch-eof-correction.json分帳保留。依使用者批次政策，不為EOF清理重建或重跑已通過的回歸。

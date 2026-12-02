# R483–496：來源身份、非同步發布與範圍批次

日期：2026-12-02，Asia/Singapore。來源3.36，不發版／tag。14個修正位置按使用者政策集中建置與回歸，不是14個完整功能、獨立缺陷或U10000百分比。

| 位置 | 本批邊界 |
|---|---|
| R483 AER來源欄位 | 正確讀取+34h的一組correctable／uncorrectable Source ID；+38h不是第二個來源。 |
| R484 AER有效旗標 | 依Root Status收到訊息的旗標，保留有效的Source ID零。 |
| R485 AER來源範圍 | 可支持的Root Port／RCEC角色、版本及長度證據才給選用來源；不改既有本地狀態相容性。 |
| R486 AER文字 | 本地狀態與root收到的訊息來源分述。 |
| R487 NVMe綁定 | 宣告表只配對本次讀取所綁定的selected row。 |
| R488 NVMe撤銷 | 換選擇／inventory立即撤銷舊宣告、APST及結果；A→B→A仍須重讀。 |
| R489 NVMe晚到結果 | read／measure／progress受row＋generation約束。 |
| R490 NVMe通知重入 | 同步事件改選擇時延後collection清空，避免舊發布穿透。 |
| R491 NVMe忙碌所有權 | 真正服務作業結束才解除busy，舊finally不覆蓋新作業。 |
| R492 NVMe重新列舉 | refresh與讀取共用busy，替換row須重讀，失效的待完成inventory不發布。 |
| R493 Type19基本長度 | 實際formatted長度先驗0Fh，再讀欄位；壞列不拖垮其他列。 |
| R494 Type19 sentinel | legacy sentinel須成對；選用extended須完整1Fh。 |
| R495 Type19範圍 | 反向起訖為失敗，不clamp成成功零。 |
| R496 Type19表示／加總 | unsigned先驗signed模型範圍，inclusive大小以decimal避免溢位；壞列明示排除。 |

## 整合狀態

三包已按精確base及候選SHA整合並讀回；AER及NVMe靜態獨審PASS，Type19由root完整閱讀來源及測試確認無範圍內阻擋，獨審並行完成中。實跑證據見下方。

## 範圍

AER僅解碼與有限fake-MMIO回歸，不執行硬體或寫狀態；版本白名單是本版支持政策。NVMe只修選擇session及發布，原Sweep／native APST尾段保持一致；不宣稱hotplug穩定物理身份或硬取消，保留既有WPF caller-thread慣例。Type19仍是韌體宣告範圍加總，含重疊、不等於OS可用容量；signed-long公開地址模型保留，以上unsigned地址明示不支持。

public positional形狀保留，新增metadata可影響record equality／序列化。完整全綠基線仍R432–441實跑12,094/12,094；不以新增方法／定向案例推算。本批不跑Category=RealHardware。R364 blocked、DWPD暫緩。

## 證據入口

WORK：work/u10000-20261201-night/；三份next-defects工作包、format2-batch-intake-*.json、run-format2-batch.py與evidence/format2-batch-*。實跑結果、scanner精確身份與所列輸入hash另據實填寫；DLL只記回合末觀察，不宣稱全倉庫或DLL前後freeze。

來源AST：739服務／1,874 C#／831測試檔；8,021 Fact（含7 Property）＋938 Theory＝8,959方法。

## 集中實跑與修正

format2-batch-target01：測試／CLI建置均exit0，80／6警告、0錯誤；335個執行案例，334通過、1失敗、0略過。新AER36/36及NVMe32/32通過，Type19為24通過／1失敗。

唯一失敗是新near4TiB測試的start expected少一個hex F：0x3FF_FFFF_800並非0xFFFFFFFE×1024。獨立整數算式應為start=4,398,046,509,056（0x3FF_FFFF_F800）、end=start+1023（0x3FF_FFFF_FBFF）。只補正測試這兩個常數；首斷言失敗時end還沒執行，不冒充兩個原始失敗。作者及root靜態readback均未抓到此fixture錯誤，原始TRX保留，修正receipt分開；沒有因此更動生產邏輯。

本輪18個所列變更輸入前後hash零漂移；scanner export／ledger125精確身份完全一致，零新增／移除，ledger未寫。已按下方close01重建測試及補跑Type19與來源／公開文件／scanner守門，沒有重跑335或full。

format2-batch-close01測試重建exit0（80警告、0錯誤），實跑68/68、0失敗／略過，其中Type19完整25/25。所列18輸入前後hash零漂移，scanner仍125精確身份且完全一致。AER36、NVMe32與Type1925各自通過，分別來自target01／close01，不把93算成單輪新增全綠或獨立缺陷數。只改新測試預期，所有生產C#與target01的輸入hash相同，CLI沿用其已成功建置，不重跑full。

AER及NVMe有已封存的獨立靜態PASS。Type19整合時root已完整閱讀source與test並記錄無範圍內阻擋，另份代理獨審仍並行，沒有冒充第三份代理PASS；該覆核不是本批執行結果。fixture少位常數的疏漏與原始失敗已明列。最後僅補實際結果／入口文字，不為此再重建。

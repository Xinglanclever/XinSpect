# R660–671：PCI公開偏移與UEFI長度範圍

日期：2026-12-03，Asia/Singapore。來源3.36，不發版／tag。Root單獨覆核、實作與集中驗證，不啟動或重啟Agent。12個修補位置屬PCI偏移與UEFI範圍兩家族，不是12個獨立缺陷或U10000完成率。

| 位置 | 修改 |
|---|---|
| R660 DVSEC | 公開offset驗證使用Length-10，避免int上溢。 |
| R661 Link Capabilities | 保留最低0x40與16-byte需求，安全驗偏移。 |
| R662 MSI-X | 保留4-byte需求與N-1有效零，避免int上溢。 |
| R663 ACS | 保留6-byte需求及原空字串不可用形狀。 |
| R664 SR-IOV | 保留24-byte需求與所有原欄位，只修公開偏移guard。 |
| R665 L1 PM | 保留16-byte需求與三個raw register。 |
| R666 DPC | 保留6-byte需求與raw capability。 |
| R667 Virtual Channel | 保留原16-byte需求／欄位政策，不混入格式變更。 |
| R668 AER full | 保留28-byte需求與六個raw register。 |
| R669 FFS校驗 | 完整基本表頭至少24 bytes，負位移／負或零長度／不足／越界回false，不讀越界或真空校驗成功。 |
| R670 FV視窗 | fvLen與inputLength-pos比較，避免pos+fvLen回繞後重訪。 |
| R671 FFS視窗 | size與fvEnd-p比較，保留invalid size的skip／break政策，避免回繞重訪同檔。 |

## 來源與正式消費鏈

base為8ea66dcb。完整原檔、hash與Root單獨設計覆核見WORK/next-defects/decoder-offset-bounds/v1/。Production僅PciCapabilities.cs與UefiFv.cs；前一批PCI走訪與coverage、服務、NVMe及XAML未改。

PCI九個公開body helper的極端int偏移可令舊offset+need回繞、繞過檢查後在span slice拋例外。本批沿同API修正guard，不新增4KB body offset政策，不改最低位移、位元欄位、零值或未知／保留值政策。正式Collect由已讀header的有限pointer取得offset，未證明其會收到int.MaxValue；測試分清公開API與正常consumer證據。

UEFI在非零FV位置／FFS位置遇ulong極端長度時，舊加法可回繞，Align8可能回到同一位置；本批改為先驗剩餘視窗，不新增重試或任意迭代上限。保留有效prefix、正常FV／FFS3大header、erase polarity及checksum mismatch計數。FFS校驗仍只驗所供header區間，File與State視為0；通過不是完整FFS結構、內容或韌體真偽認證。

基本FFS header與校驗來源已取得edk2 commit 9816c5cd6d79895342b19886afc0160878b71f4c 的MdePkg/Include/Pi/PiFirmwareFile.h：17,868 bytes，SHA-256 5d88e855e33c30effa4a48e27ad28f95460202d7f2cef1e89d80e3081e956be1。24–26行明定File／State假定零；基本欄位總長24 bytes，HEADER2另加8-byte ExtendedSize。下載時間及commit lookup／固定URL見primary/PROVENANCE.json，不稱最新PI規格。PCI來源沿各公開方法既有SpecRef；本批只處理算術有效域，不重定義硬體格式。

## 驗證安排與界線

新增DecoderOffsetBoundsTruthTests，直接調用九個公開API的極端／負／差一byte／恰好結尾控制，以及FFS校驗短資料／零負長度／24與32-byte完整校驗、FV／FFS ulong回繞及正常exact-end。既有PCI服務、AER與UEFI parser／fake-MMIO回歸保持正式消費路徑；沒有新native I/O、真硬體讀寫或從本地映像推論實機影響。

集中一次測試／CLI建置與相關回歸，結果按實際TRX記錄，原始失敗保留。只補必要close，不重跑full；完整全綠基線仍R432–441實跑12,094/12,094。所列輸入hash不是全庫／DLL freeze，DLL僅回合末觀察。R364 blocked、DWPD期間／精度deferred。

另待核線索：UEFI extended section size寬度與consumer，未納本批完成範圍。

來源AST：739服務／1,907 C#／864測試檔；8,185 Fact（含7 Property）＋1119 Theory＝9,304方法。

## 集中執行結果

decoder-offset-batch-target01：測試專案／CLI建置exit0（80／6警告、0錯誤）；TRX實跑1,037/1,037、0失敗／略過。新增DecoderOffsetBoundsTruthTests 37/37、既有UefiFvTests 15/15及PCI／ECAM／UEFI相關定向通過；純合成／fake-MMIO回歸不等於真硬體矩陣。

TRX SHA-256 bf06f24656e02f2016a48bf0f38c3330b43bc9ee56b8f5adf2186d25c19eda15；開始2026-12-03T22:42:33.3453599+08:00、結束2026-12-03T22:43:44.9040990+08:00。13個所列task輸入前後hash零漂移；範圍不是全庫或DLL freeze，DLL僅回合末觀察。當回合scanner export／ledger均119個精確身份、零新增／移除，ledger未寫，SHA-256 737fec1dee9403c348cd75beec4b6e72f3c98bcc0880fbf344ec946d7f474732。原始命令、TRX及qualification在WORK/evidence/decoder-offset-batch-target01/與WORK/decoder-offset-batch-target01-qualification.json。

Root逐檔自行覆核，沒有Agent或獨立reviewer。最終文字以一次必要close01來源／公開文件／SpecRef／scanner守門驗證，沿用同一建置產物，不另跑full；實際結果另存WORK/evidence/decoder-offset-batch-close01/及WORK/decoder-offset-batch-close01-qualification.json，不預填尚未發生的結果。本批通過不是新的full基線。

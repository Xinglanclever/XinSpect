# R672–681：UEFI區段子表頭與PE32內容範圍

日期：2026-12-03，Asia/Singapore。來源3.36，不發版／tag。Root單獨覆核、實作與集中驗證，不啟動或重啟Agent。十個修正位置屬共通表頭、型別子表頭及PE32消費三個相連家族，不是十個獨立缺陷或U10000完成率。

| 位置 | 修改 |
|---|---|
| R672 ExtendedSize | 共通HEADER2的長度為UINT32，不讀8 bytes或把payload高位當長度；依剩餘容器域拒解越界。 |
| R673 GUID子表頭 | 至少共通表頭+20 bytes，不能從下一區段借GUID／offset欄位。 |
| R674 GUID欄位 | GUID與DataOffset相對實際4／8-byte共通表頭。 |
| R675 GUID有效域 | DataOffset不得位於子表頭內或超出本區段，等於size的真零payload有效。 |
| R676 GUID payload | DataOffset回報真正資料在整份映像的位移，保留padding。 |
| R677 壓縮子表頭 | 需要完整UINT32 UncompressedLength+UINT8 CompressionType，且在本區段內。 |
| R678 壓縮欄位 | 依實際共通表頭讀宣告長度及原始CompressionType，不猜未收錄演算法。 |
| R679 壓縮payload | 指向完整5-byte子表頭之後，仍只列出、不解壓。 |
| R680 相容metadata | UefiFvSection新增CommonHeaderSize，舊positional constructor與initializer預設4，解析HEADER2為8。 |
| R681 PE32消費 | 以實際4／8-byte共通表頭扣除長度，先驗域／剩餘視窗再轉int，拒絕外部record的溢位範圍。 |

## 來源、消費鏈與界線

base為d90ca6b5，精確原檔、hash與Root設計覆核見WORK/next-defects/uefi-section-shape/v1/。Production僅XinSpect.Decoders/UefiFv.cs及Services/UefiPeModuleFactsService.cs，不改SPI／PCI native I/O、風險閘門、FFS erase polarity或checksum政策。

Primary沿用edk2 commit 9816c5cd6d79895342b19886afc0160878b71f4c 的MdePkg/Include/Pi/PiFirmwareFile.h，17868 bytes、SHA-256 5d88e855e33c30effa4a48e27ad28f95460202d7f2cef1e89d80e3081e956be1。EFI_COMMON_SECTION_HEADER2明定UINT32 ExtendedSize；GUID_DEFINED及COMPRESSION的normal／extended structs各自接在共通表頭之後，GUID DataOffset由區段起算；副本保留前批原下載provenance，不冒稱新下載或最新PI規格。

正式鏈為UefiFvFactsService.CollectFromBytes→DecodeFvs→UefiPeModuleFactsService；PE32只使用本次同一映像，未增加讀取。舊模型constructor維持一般4-byte表頭；外部建構HEADER2者須填CommonHeaderSize=8。GUID／壓縮DataOffset現在跳過完整型別表頭，其他型別仍在共通表頭之後。未收錄GUID及CompressionType保留原碼，不解壓、不遞迴、不把結構存在說成韌體真偽驗證。

無效區段仍沿既有方式保留有效prefix並停止，不新增任意scan／重試。小型HEADER2案例是既有寬鬆解析的結構控制，不宣稱滿足所有格式版本或最小大型區段語意；另有實際0x01000000-byte區段、FFS3大檔金標驗證跨過24-bit門檻。區段提前停止尚未輸出coverage metadata，部分消費者的全數／absence字樣另待處理，不納本批完成宣稱。

## 驗證安排

新增UefiSectionShapeTruthTests直接調用公開DecodeFvs及正式PE32／CollectFromBytes入口，涵蓋一般／延伸UI與未知型別、8-byte恰好結尾、大於24-bit長度、型別子表頭不借相鄰資料、GUID padding／offset域／真零payload、壓縮宣告真零／uintMax與原始type、PE32恰好結尾及外部model極端ulong。既有UefiFv／PE32／解析缺口／tree／cross與來源公開文件scanner守門一併集中回歸。

按使用者要求集中一次測試／CLI建置，實際結果按TRX記錄、原始失敗保留，必要時只補close，不為文件反覆full。完整全綠基線仍R432–441實跑12,094/12,094，不由定向或新增案例推算；所列輸入hash不是全庫／DLL freeze，DLL僅回合末觀察。無RealHardware／原生SPI／硬體矩陣驗收。R364 blocked、DWPD期間／精度deferred。

來源AST：739服務／1,908 C#／865測試檔；8,188 Fact（含7 Property）＋1,128 Theory＝9,316方法。

## 集中執行結果

uefi-section-shape-batch-target01：測試專案／CLI建置exit0（80／6警告、0錯誤）；TRX實跑339/339、0失敗／略過。新增UefiSectionShapeTruthTests 78/78，既有UefiFvTests 15/15、UefiPeModuleFactsTests 12/12、PeInspectTests 13/13與前批DecoderOffsetBoundsTruthTests 37/37通過。含真正16MiB區段與同映像CollectFromBytes整合；仍是合成映像／managed入口，非SPI真硬體或全平台矩陣。

TRX SHA-256 9749f68d8c032b1d03cfafb6dfd3468ae132c7eecf3eb97dac287d6b9f4ce690；開始2026-12-03T23:20:16.7424951+08:00、結束2026-12-03T23:21:13.0539684+08:00。13個所列task輸入前後hash零漂移；不是全庫或DLL freeze，DLL僅回合末觀察。scanner export／ledger均119個精確身份、零新增／移除，ledger未寫，SHA-256 737fec1dee9403c348cd75beec4b6e72f3c98bcc0880fbf344ec946d7f474732。原始命令、TRX及qualification在WORK/evidence/uefi-section-shape-batch-target01/與WORK/uefi-section-shape-batch-target01-qualification.json。

Root逐檔自行覆核，沒有Agent或獨立reviewer。最終文字以一次必要close01來源／公開文件／SpecRef／scanner守門驗證，沿用同一建置產物，不另跑full；實際結果另存WORK/evidence/uefi-section-shape-batch-close01/及WORK/uefi-section-shape-batch-close01-qualification.json，不預填尚未發生的結果。本批不是新的full基線。

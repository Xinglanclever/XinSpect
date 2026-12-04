# R784：ATA 韌體命令能力先驗欄位有效標記

2026-12-04，UTC。baseabd27615963f98a7559ff16c4ef6f96e70bb0b24，來源3.36。固定U914（U10-AT-0019，word83）既有解碼與韌體消費端前置修bug；不新增ATA命令、硬體讀取或U完成數。Root單獨，禁止Agent。README十檔不改，不release／tag。

原FirmwareUpdateCapability只要word83 bit0或word69 bit8為1便回true，無視各欄位有效標記。現在word83能力位必須搭配bits15:14=01b，word69 bit8必須搭配word53 bit1；任一有效來源為true即可證明裝置自述支援，兩來源皆有效且皆false才明確false，其餘null。原始DownloadMicrocodeSupported／DownloadMicrocodeDmaSupported布林保留讀到的bit，包括無效欄位中的set bit；它們不是已驗證能力。公開record constructor、屬性與六態聚合的既有形狀保持。

來源是已安裝Windows SDK10.0.28000.0 km/ata.h，word53、69與83欄位／行段與整檔SHA-256記於WORK/next-defects/ata-firmware-field-validity/v1/sdk-reference.json。未從第三方推導位元，也未對磁碟送命令。既有Decode的SpecRef已含word53／69／83，本批不新增解碼位址。

FirmwareUpdatableFactsService真路徑仍從既有ReadUpdatability呼叫AtaIdentify.Decode(raw)?.FirmwareUpdateCapability，沒有另一套判定。缺值文字現區分IDENTIFY讀不到或欄位有效性不足；不把成功讀到但有效標記缺失說成已支援。兩個既有聚合事實仍表示盤點及有可引用證據的顆數，false也算明確證據、null不算；未改既有全體盤點的Present語意或資料來源時間政策。

既有測試原先允許word69設bit但word53無valid就true，現改為有效正控，並保留原輸入增加null反例；不是降低斷言。原始TRX確認新增2個Theory方法，共20案例通過。16組欄位有效／支援組合驗證保留raw位元、無效全1與有效替代來源；4組從合成IDENTIFY解碼後進真Collect，檢查pdev.fw.updatable與pdev.fw.surface的三態文字／證據數、信任及唯讀界線。沒有WMI／磁碟實機或像素。

乾淨8369 Fact（含7 Property）＋1322 Theory＝9691方法；主樹含native候選為8384＋1334＝9718。739服務／1910 C#／867頂層測試檔不變，均非案例數或U完成率。集中clean-target01實跑155/155、0失敗／略過，測試／CLI建置exit0。新增20案例驗ATA有效標記與解碼到兩個韌體事實；既有ATA／NVMe／韌體與來源／文件／scanner守門。31列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119身份與ledger一致、零增刪、ledger未寫。兩官方generator checks0。證據WORK/evidence/ata-firmware-field-validity-clean-target01/及同名qualification；未跑full、實機或像素驗收。

未跑full；完整全綠基線12094，原memory-native／WPF像素失敗及全部dirty／untracked保留，R364 blocked、DWPD deferred。固定U1–1000全部完成尚無證據；原生預設自動壓縮，無人工比例門檻。

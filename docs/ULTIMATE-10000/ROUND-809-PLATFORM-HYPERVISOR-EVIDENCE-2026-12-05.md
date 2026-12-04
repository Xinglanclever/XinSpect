# R809 Hypervisor宣告、VBS與原生讀值界線（2026-12-05）

原PlatformTrust在非x86或未取得CPUID時以false發布「否」，未守最大基本葉；公開Verdict的false分支無論VBS輸入為何，一律說VBS未執行、裸機執行與MSR／PMU／TSC由硬體直接回應。true分支則從VBS0／1歸因hypervisor來自別處，從VBS2推成Hyper-V分割區。Firmware重複同一套原生宣稱與未守門讀取。這些結論超出輸入能證明的範圍。

兩個現有入口現在共用有界CPUIDreader：非x86不讀，先讀0最大基本葉，再讀支援的1；僅在ECX31=1時讀40000000h，一次最多三個查詢。缺葉／例外為null，clear bit保留false；簽章失敗保留已讀到的true。原始最大葉／ECX與簽章四暫存器保留，例外只顯示型別，不回顯任意私有訊息。

簽章只供診斷；非可列印ASCII或內嵌NUL不轉成正常廠商字串，原始暫存器仍可查。這是本專案顯示政策，不冒稱通用hypervisor ABI。VBS0／1／2／未知與CPUID分開，VBS2加clear bit明列來源不一致且不歸因；各MSR／PMU／TSC仍須逐項核對實際通路。保留兩個公開bool Verdict overload，新增nullable宣告，R804 InvariantTSC三態與同步／換算／精度未認證界線不變。Health說明與英文同步。

## 來源與固定範圍

MicrosoftDocs TLFS Feature and Interface Discovery原文下載exit0／HTTP200，ms.date2020-10-15，SHA256 089da08c9981df96bfb5222fd89090da17d84b4f0d48e06d41d7f1f18c611c27。該合約限定符合規格的x64介面；存在位先於hypervisor葉、廠商簽章僅供診斷、相容性應由40000001介面簽章判定。本批不讀或認證該介面，也不判主客角色／啟動原因。

VBS原raw網址HTTP404，Learn下載curl56／HTTP000及Python握手逾時保留；web.run未取得可用引用，早先commentary兩個標記已撤回。改以本Windows隨附Win32_DeviceGuard.mof的ValueMap0／1／2與MFL的Off／Enabled／Running對帳，兩原件與hash留存，沒有查詢WMI實例或宣稱全平台schema相同。Intel319433-063最大基本葉定義沿R808已視讀PDF18文字重用。libvirt原件也保留，但hidden條目只談MSR發現，沒有拿它聲稱會清CPUIDbit31。完整收據在spec-qualification.json，TLS驗證未關閉。

固定source catalog d90ca6b51ea036340644f82b9e7c73a4f7d1bdb5的ordinal65／U10-CP-0065與214／U10-CP-0214原ID／定義不動。本批只補現有消費者的證據界線，未核完整MSR／時序交叉鏈，新增U完成宣稱0；全段去重驗收總數仍未知。

## 驗證與未解項

- 原公開API red01為3/16通過、13失敗；3個合法簽章是正對照。失敗包括覆蓋VBS輸入、無根據的原生／來源歸因，以及三種無效簽章被正常解碼。13個案例不等於13個獨立產品缺陷。新reader／row projection為注入證據，不冒稱舊native負控制。
- target01為131/132，37個新案例全過；唯一SpecRef失敗定位到原保留bool／nullableTSC overload缺註記。補同一規格註記後fresh target02 **132/132**，0失敗／略過；37新展開案例／15方法全過。兩輪之間只有該decoder註記一檔變更；未改斷言追綠。四個舊方法只更正超出官方定義的Verdict／TSC文案預期，其原輸入與非相關斷言保留。
- Release測試／CLI建置exit0，83／6 warnings、0errors；2764輸入／8DLL前後hash零漂移，README13不變，scanner／ledger120精確一致且帳冊未寫，HTML／diff checks0。測後HANDOFF與本MD另核，不為文件重跑測試或full。
- target02 TRX SHA256 34f61bacb00b24e8d497301527114e3ecae0445ffd2db05fd5bd5e57749a54b4；target01 1c69da2bcd127c26e7cce5a83315b64b3bc0730d55d267000413d02611154860；原red 96c841196ec0c9b6cef7f4bc3258bf722b8344e8302ff92a26dc8f04aa2d3627。證據在WORK/evidence/platform-hypervisor-evidence-*及WORK/next-defects/platform-hypervisor-evidence/v1。

作者依requesting-code-review要點自行覆核兩個實際callsite、最多三讀與最大葉／bit31順序、部分成功、簽章字元、原始值、例外遮蔽、nullable／兩舊overload、VBS矛盾及英譯。無Agent、獨立審查、WMI／MSR實讀、高負載、視覺或硬體矩陣認證。PlatformTrust既有DeviceGuard陣列缺值塌陷、服務碼6／7映射及CodeIntegrity未知位／returnLength，其他Virtualization頁面推論、微碼採集仍分開待查；本輪未隱藏為已修。

最新actual full仍R78915116/15129、13失敗；定向結果不代替full。五README統計／生成器失敗按禁改保留；R364blocked、DWPDdeferred及固定已知缺口205／341／342／354／469不變。Goal active無budget、原生預設自動壓縮，max／重連20政策不冒稱runtime已驗；Root單獨，README與3.36不變，不release／tag，MAIN原dirty／untracked保留。十二檔精確交付以clean-delivery收據為準。

# R782：SATA 盤點與尚未讀取的能力

2026-12-04，UTC。base2559b374a2016a6077b4cb8e79ba108af6f781fb，來源3.36。固定U908–910（U10-AT-0013／0014／0015）既有能力消費端的共用修bug；不新增讀取或能力完成數。Root單獨，禁止Agent；README十檔不改，不release／tag。

原頁面從SSD／Solid型號或1TB容量猜SATA III／6.0Gbps，NCQ固定true，Intel名稱猜AHCI>=1.3，所有候選也被填成AHCI。現在生產ScanAll共用ProjectController／ProjectDrive投影：未讀模式／AHCI版本、SATA世代／協商速度及NCQ都明示未確認；nullable布林區分未知與明確否，仍保留型號、容量、韌體、PNP與WMI狀態盤點。沒有新增IDENTIFY、控制器暫存器或運輸層呼叫。

保留既有InterfaceType與同名MSFT_PhysicalDisk篩選覆蓋，但明確標候選。同名不保證同一實體；IDE回報也未區分ATA／SATA。逐列下方寫具體來源與缺口，採換行，不讓未確認只靠顏色表達。頁首／摘要描述WMI盤點範圍，靜態速度參考與本機欄位分開，常見參考值不稱本機實測最大值。容量原除1024卻標GB／TB，現改GiB／TiB，1024GiB才切TiB。

ui-ux-pro-max查驗：首查data uncertainty status labels偏向表單，未採用；重查empty states data unavailable命中Feedback／Empty States、Platform All，僅用於缺值解釋文字。未重設整頁視覺或引進新設計系統。

原始TRX確認新增5方法（2 Fact、3 Theory），共18案例通過。八組型號／容量、五個控制器名稱、NCQ三態、來源歧義以及實際SataAnalysisView列模板繫結。WPF只載入頁面及其DataTemplate，不附Window、不發Loaded、不建MainViewModel或觸發自動WMI。驗文字、換行及理由位置，沒有像素認證。

乾淨8363 Fact（含7 Property）＋1316 Theory＝9679方法；主樹含native候選為8378＋1328＝9706。739服務／1910 C#／867頂層測試檔，均非案例數或U完成率。集中clean-target02實跑124/124、0失敗／略過，測試／CLI建置exit0。新增18案例含實際SATA列模板繫結，既有PCIe／ATA及來源／文件／scanner守門。34列定輸入前後SHA-256零漂移，非整庫或DLL前後freeze；fresh scanner119身份與ledger一致、零增刪、ledger未寫。兩官方generator checks0。證據WORK/evidence/sata-inventory-evidence-clean-target02/及同名qualification；未跑full、實機或像素驗收。

既有WMI列舉的部分失敗、次通路吞錯與同步阻塞尚未在本批解決，不能宣稱盤點完整。未跑full／實機／像素；原memory-native／WPF失敗及dirty／untracked保留，full基線12094，R364 blocked、DWPD deferred。U1–1000未證實全部完成；原生預設自動壓縮，無人工比例門檻。

首次target01實跑122/124、兩失敗：新測試檔使凍結README的C#檔數不符，及未掛入layout的列模板尚未完成繫結。保留原TRX／來源hash；新類別改放既有介面分析測試檔，不修改README、不刪案例或降低斷言。模板加入本地Grid並Measure／Arrange／排清DataBind，仍不附Window或發頁面Loaded。另存target02集中回歸，不覆寫target01。

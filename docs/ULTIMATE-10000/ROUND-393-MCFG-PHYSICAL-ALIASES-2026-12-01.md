# R393：MCFG 實體別名與有界授權驗證

日期：2026-12-01，Asia/Singapore。基底是已推送 R392 9a28ad1bdfc07cac00e42747ee43784a49f1765a；版號維持 3.36，不建立 Release。

## 需求、定義與來源

R392 只拒絕同 segment／相交 bus 的不同基底；不同 segment 或相離 bus 仍可指向重疊實體位址。IMmioReader 接收平面實體地址，沒有 segment 參數，因此 R393 採保守授權政策拒絕此歧義：實體視窗為 Base+(StartBus<<20) 至 Base+(((EndBus+1)<<20)-1)，含兩端。只對相同 segment／base 的相交 bus 作內部正規化，原始順序／重複計數／輸入 bytes 保留。跨映射相交回 AliasedEcamAllocation；相鄰視窗接受，零基底不授權。

只修改 XinSpect.Decoders/AcpiTable.cs；四個 R392 消費端 bytes 不變，繼續整批驗證後才可 MMIO。config-access 保留獨立 legacy DWORD，ACPI count/list 不把無效 MCFG 變成 Present zero。沒有新增採集器或擴大 bus／segment 掃描。

4,096 supplied tables 與單表／整批各 4,096 原始描述是本地相容性取捨，不是 PCI 最大值。單表超額在 checksum／集合配置前拒絕；整批取得第 4,097 個元素但不解析它。每次授權的 checksum 上界保守為 311,296 bytes，排序 O(T+A log A)，不是全管線時間／記憶體保證。ReadAll、列舉 getter／MoveNext／Dispose、一般 ACPI header/checksum 與原生阻塞不在此界限內。

保留的 EDK2 edk2-stable202511 MCFG header 與 Linux v6.18 mmconfig-shared.c、Documentation/PCI/acpi-info.rst 支持欄位布局及 bus-0 基底算式；精確 URL／SHA 在 work/u10000-20261201-night/next-defects/mcfg-physical-alias/sources/receipts.json。整批拒絕及預算均是 XinSpect 政策，沒有把上游 fixup 當規範強制要求。完整 PCI-SIG／ACPI 規範及繼承表號未重新取得，不虛構 ECN 日期。

不宣稱 alignment、MAXPHYADDR、資源所有權／保留區、host-bridge quirks、韌體正確性、_CBA、端點存在、讀取副作用、來源原子性、完整多 segment 或後端安全。沒有實機 MMIO／平台矩陣驗收。McfgPrimaryEcam 的第一筆／segment0 契約不一致另批候選，未包含本輪。

## 反證、整合與失敗保留

先只加入兩份原 API 回歸測試，五份生產檔保持精確 R392 bytes。r393-negative01 fresh build exit0，161 案為 53 通過／108 預期失敗、0 略過；2,557 輸入及 5 DLL 零漂移。別名組 147 案為 49 通過／98 失敗；預算組 14 案為 4 通過／10 失敗。預算其中兩個表數案例以 synthetic emergency guard 例外失敗，不是產品優雅拒絕，也不算別名反證。三個 MMIO 消費端與 ACPI 發布各自獨立斷言，包含 injected PageReader。

只套用已獨審的 decoder narrow patch，正式 SHA 等於候選 39C8050257E271AFF94671049BB2B0732F8D6DAA15029AA797ECBA0320B63BE2；兩測試亦保持候選雜湊。r393-target01 首次 389/390、一項 property 失敗：舊生成器把所有 segment 放在同一 E0000000／bus0..255，確為新政策拒絕的實體別名。保留原失敗及 FsCheck seed；只把該 count/trailing-byte property 的 fixture 改成每 segment 不相交的 256 MiB 視窗，斷言／樣本預算不降級。r393-target02 fresh 測試／CLI 建置後 390/390、0 失敗／略過，2,557 輸入及 8 DLL 零漂移。

來源739服務／1,833 C#／790測試檔，預期7,742 Fact（含7 Property）與671 Theory／8,413方法；由前置反射／文件守門再核對。18 新方法展開161案例，均不是 U10000 完成率。完整 TRX／result／source-freeze／日誌在 evidence/r393-*，映射／patch／收據在候選資料夾；靜態獨審不是執行證據。

## 完整回歸與後補文件狀態

前置r393-prefull01 fresh測試／CLI建置後791/791、0失敗／略過，2,558輸入及8 DLL零漂移；兩組161新案例均通過。scanner仍167筆，與R392 ledger同一組指紋且所有metadata未變，不修改規則／ledger。反射／文件守門確認739服務／1,833 C#／790測試檔、7,742 Fact（含7 Property）及671 Theory／8,413方法；方法、執行案例與U10000完成率分帳。

**fresh full01完整回歸實跑11,053/11,053、0失敗／略過，2,558輸入及8 DLL前後SHA-256零漂移；測試／CLI建置exit0、警告46／6。TRX為2026-12-01T08:49:45.3813660+08:00至2026-12-01T08:54:12.5041120+08:00。** 原始TRX／result／source-freeze／日誌保存在evidence/r393-full01，輸出bin/U10000_20261201_r393full01/；完整結果含147別名及14預算案例全部通過。runner耗時另留test.log；這不是實機／平台安全驗收。

full後才依真實counters更新baseline及公開現在式數；fresh postdocs01另建測試／CLI並實跑791/791、0失敗／略過，2,558輸入及8 DLL零漂移，包含CommunityDocs及兩官方generator checks。TRX為2026-12-01T08:56:18.2526066+08:00至2026-12-01T08:56:43.9108098+08:00，證據另存evidence/r393-postdocs01，不回寫full01 freeze。 百科Part11相對R392保持原bytes，負控與target01失敗及各原始freeze保留。

## 下一項證據

完成後補文件確認後精確提交推送。本輪不發版、不動無關檔案。產品／平台缺提供者候選、primary-helper 契約候選與後續 scanner 線索分開驗；R364 AuditLog 仍 blocked，DWPD 零估值的期間／精度缺口暫緩。

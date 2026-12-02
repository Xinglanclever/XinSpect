# R497–506：USB 回報級別與序號缺值批次

日期：2026-12-02，Asia/Singapore。來源3.36，不發版／tag。按使用者政策集中驗10個修正位置，不是10個獨立缺陷、完整功能或U10000百分比。

| 位置 | 本批邊界 |
|---|---|
| R497 USB V2請求 | 16-byte請求明確填Usb300輸入bit，輸出旗標初值為零。 |
| R498 USB目前級別 | 使用V2 operating旗標補EX.Speed只支持到HighSpeed的限制。 |
| R499 USB電流單位 | 實際SS／SSP operating證據選bMaxPower的8mA單位，USB2仍2mA；只是宣告上限。 |
| R500 USB門檻 | OrHigher標示為以上級別，不當精確5／10Gb/s或最高速率。 |
| R501 USB判讀 | SSP位包含SS級別，較低實況使用其真實legacy速度文字；級別差距不判精確上限或故障。 |
| R502 USB總覽 | V2缺值與已知比對分開計數，不因severity0發布全部達標。 |
| R503 USB管理摘要 | 既有row-derived路徑保留未知與級別邊界，不排除USB延遲／吞吐量問題。 |
| R504 英文消費端 | 只新增相關8個字串對照，保留CLI翻譯鏈與控制流程。 |
| R505 Type17索引 | 無效／缺失序號索引不再以顯示用破折號算作存在。 |
| R506 Type17 placeholder | 直接使用raw字串及既有placeholder政策；顯示註記不再算成真序號。 |

## 整合與來源

USB六檔及Type17兩檔按精確base／候選SHA核對後整合並讀回，兩包靜態獨審PASS；原生／建置／測試驗收尚未預填。工作包為next-defects/usb-link-format-batch/v1與smbios-type17-serial-batch/v1，收據為usb-serial-batch-intake-*.json。USB官方Microsoft V2／EX／flags及USBView觀察、Type17 raw parser及placeholder定義詳各包REPORT與獨審。

真正USB鏈為ReadPort→CreateV2Request／CreateRow→頁面Rows／Summarize與既有CLI消費端；新增seam為internal純managed投影，不增加I/O。Scenario的ReadUsbSlow仍null，沒有新增default native接線。UsbPortRow與UsbSlowState positional constructor保留，新增metadata有相容預設；明確supplied legacy state保留舊文字與numeric政策，未冒充已修的新producer。新record屬性可能影響equality／序列化，不宣稱byte相容。

Type17僅改serial presence predicate，使用一次raw GetString及既有IsPlaceholder；其他12個facts、顯示與全域placeholder政策不改。文字0／全零與非placeholder子字串仍按原政策有效，沒有發布序號內容。

## 驗證安排與限制

兩包新增26方法（19 Fact＋7 Theory），45個靜態展開案例全待實跑；宣告不是runner通過。集中範圍包括USB解碼／真row投影／英文消費、Scenario、raw SMBIOS parser→Collect及來源／公開文件／scanner守門。排除Category=RealHardware；沒有真USB／SMBIOS實機或桌面互動矩陣驗收。完整全綠基線仍R432–441實跑12,094/12,094，不以本批定向推算。

來源AST：739服務／1,876 C#／833測試檔；8,040 Fact（含7 Property）＋945 Theory＝8,985方法。

證據入口work/u10000-20261201-night/evidence/usb-serial-batch-*；只記所列變更輸入前後hash，非全倉庫freeze，DLL僅回合末觀察。尚未改scanner ledger，須按實際export精確核對。R364 AuditLog仍blocked，DWPD期間／精度暫緩。

## 上批補充覆核

R483–496提交後，Type19代理獨審已交付：production static PASS，僅適用root補正兩個hex常數的整合版本；原v1測試oracle缺F與覆核漏失已明列。INDEPENDENT-REVIEW.md為5,567bytes，SHA256 a6ab024fd6c534585560cc7565f7e56d5b664953bb55dd0ca1770f84ee6ab635。這是稍後靜態覆核，不回寫成上批執行freeze或新增實跑。

## 集中實跑

usb-serial-batch-target01：測試／CLI建置均exit0，80／6個警告、0編譯錯誤。TRX實跑347/347、0失敗／略過；USB新類25/25、Type17新類20/20，既有USB47、Scenario20、英文消費InteractiveMenu59等亦在同一回合通過。此45案是新增展開案例，不是45個缺陷。

18個所列變更輸入前後SHA256零漂移，scanner export／ledger均125個精確身份、零新增／移除，ledger未寫。DLL只記回合末觀察，不是全倉庫或DLL前後freeze。本批無失敗修補，生產來源與測試保持target01 bytes；結果／交接更新後只補來源／公開文件／scanner收尾守門，沿用此成功產物，不重建或重跑full。

usb-serial-batch-close01沿用target01成功產物，實跑68/68、0失敗／略過（43個來源／公開文件／scanner守門與25個Type19既有回歸）。18個所列輸入前後hash零漂移，scanner仍125個精確身份且完全一致。兩輪分帳，不把415次通過叫成一次full；本批生產與測試bytes均維持target01，最後只補實際結果文字，不再為此重建。

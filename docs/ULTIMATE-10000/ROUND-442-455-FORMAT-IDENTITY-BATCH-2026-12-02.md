# R442–455：格式、單位與來源身份批次

日期：2026-12-02，Asia/Singapore。來源版本 3.36，不建立 release/tag。依使用者最新指示，14 個修正位置整批建置與定向回歸；位置數不是獨立根因數、測試案例數或 U10000 完成率。

## 本批範圍

| 位置 | 修正及適用範圍 |
|---|---|
| R442 PMBus 字串區塊 | D0/D1 必要製造商／型號讀取不以缺資料冒充成功。 |
| R443 PMBus READ_VOUT | 先取得支援的 VOUT_MODE，再以 Linear16 解讀；不猜 Linear11。 |
| R444 核心 DPC／ISR | 對同列 DPC＋ISR 求最大值，避免兩個不同核心的最大值相加。 |
| R445 核心 idle 聚合 | 分母排除計數倒退的無效樣本，保留有效樣本及真正零。 |
| R446 USB 字串描述元 | bLength 必須為偶數且落在實際收到的區域內；畸形或截斷如實拒解。 |
| R447 電池數量範圍 | 多電池或重複列不能混成單一設計／滿充／循環值。 |
| R448 電池身份配對 | 可用類別須有唯一且相同的非空 InstanceName；scope 不明時 Unknown、非空狀態與 null numeric。 |
| R449 NTFS index record | index-size 編碼 byte 由錯誤的 0x41 改為 0x44；修正既有同錯 fixture 與 SpecRef。 |
| R450 Wi-Fi connection ABI | 完整結構604 bytes，association@520、security@588；複製前驗狀態及長度。 |
| R451 Wi-Fi BSS list | totalSize@0／count@4，以擴寬算術驗整個 entry 區後才複製；不接受部分成功。 |
| R452 Wi-Fi BSS entry | 更正 BSSID@40、RSSI@56、品質@60、頻率@92、原生 stride360。 |
| R453 Wi-Fi RSSI | 品質值約換算 quality/2−100；既有欄位顯示緊湊約值，說明及提示明列 dBm 與非直接量測。 |
| R454 Wi-Fi association | 只由目前 BSSID 配對的 BSS 提供 channel，不能用同 SSID 的另一 AP 代替。 |
| R455 CXL CEDT | CFMWS Type1、36-byte固定區與目標陣列、交錯碼與完整性按規格解讀；失敗不報 Present零或已完成前綴數。 |

## 狀態與驗證政策

14 處已按候選／live base SHA-256 整合，相關工作包靜態獨審 PASS。四份新測試已加入 Git 追蹤。新增宣告案例為 PMBus28、聚合／USB20、電池23、NTFS4、Wi-Fi30、CXL31，合計136；此宣告數另與下方 target01 實際結果分帳。

來源 AST：739 服務檔、1,862 C#、819 頂層測試檔；7,928 Fact（含7 Property）＋853 Theory＝8,781 方法。完整回歸基線仍是上一批 R432–441 實跑12,094/12,094，本批不由新增宣告推算更新基線。

已做一次測試／CLI 建置及涵蓋本批、快照、來源／公開文件與 scanner 的定向回歸；結果如下。不逐修正重跑全套，也不將定向結果當成新的完整基線。

## 定義與限制

保留既有公開 positional API／Deconstruct、風險閘門、白名單及唯讀通路。本批為受限格式、投影與狀態修正，沒有新增硬體寫入、硬取消、時間預算、重試或完整硬體矩陣。電池身份檢查只對單一樣本範圍有意義，不是跨時刻原子快照；既有 optional-missing 空 Unknown 分支仍另列待修。Wi-Fi 使用合成 managed copy seams 驗證，沒有宣稱原生配置大小、漫遊新鮮度或畫面實測。CXL 是韌體宣告 Reported，不代表已安裝／online 記憶體或完整平台驗證；舊 HwSuppVer 相容屬性不可用，不再展示為讀值。NTFS 磁碟 I/O 與其他欄位未重寫。

## 證據入口

WORK：work/u10000-20261201-night/。

- 整合收據：format-batch-intake-first7.json、format-batch-intake-ntfs.json、format-batch-intake-cxl.json、format-batch-intake-wifi.json。
- 候選與獨審：next-defects/pmbus-reader-batch/v1、aggregation-usb-batch/v1、battery-reader-batch/v2、ntfs-offset-batch/v1、wifi-reader-batch/v2、cxl-cedt-batch/v1。實際路徑以各整合收據為準。
- 執行：run-format-batch.py；沿用隔離輸出 bin/U10000_20261202_batch10/。
- 原始輸出與 TRX：evidence/format-*；結果見下節。runner 記錄所列變更輸入前後雜湊，並非全倉庫 freeze；DLL 雜湊為階段結束觀察，不宣稱前後 freeze。

DMAR 為下一批 WORK 候選，未納本批；R364 blocked、DWPD 暫緩。百科歷史第11部原始 bytes 保留。

## target01 實跑結果

測試專案與 CLI 建置均 exit0，分別80及6個warnings、0 errors，不宣稱零警告。集中定向回歸實跑 **448/448**、0失敗／略過，runner exit0。root 直接讀原始TRX核對448個UnitTestResult均Passed。四份新類實際28＋20＋23＋30＝101/101；NTFS22/22（新增4）與CXL35/35（新增31）也全通過。136是此批新增展開案例，不是136處獨立缺陷。

TRX時間：2026-12-02T12:49:50.8507846+08:00 至 2026-12-02T12:50:17.7031467+08:00；SHA-256 a310f3d968e65e9affd07b9db4fa9dff3c5b556d02b61cab8507db25c6db96bd。所列29個輸入前後雜湊零漂移。scanner export與ledger的File／Member／Rule／Fingerprint身份完全一致，維持125、零新增／移除，無需修改帳冊。

後驗diff另攔到百科一個與統計值同字的原始碼行號被誤替換，以及方法學多餘EOF空白；已局部恢復該行號815並清理EOF，未變更產品或測試來源。生成器校驗與必要文件守門另記close01，不為這兩個文件清理重跑全套。原target01結果與輸入觀察維持原樣。

## close01 必要文件收尾

沿用本批已建置產物，來源／scanner／README／百科／公開文件守門實跑40/40、0失敗／略過、exit0，列入輸入前後雜湊零漂移。兩項官方生成器 --check 與 Git whitespace check 通過；百科歷史第11部hash不變。448/448與40/40為兩輪，不相加；完整實跑基線仍12,094。本節僅登錄已取得結果，不為結果文字再跑全套。

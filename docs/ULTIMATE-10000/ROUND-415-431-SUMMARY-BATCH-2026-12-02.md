# R415–431：證據匯出與離線摘要批次

日期：2026-12-02，Asia/Singapore。版本維持 3.36，不發版或 tag。依使用者最新政策，17 個方法位置合併建置及定向回歸；位置數不是獨立根因數或新增完整能力數。

## 修正範圍

- R415–424：EvidenceExport 的 Pdf、Pack、Diff、QueryAgg、Watch、Schedule、Fleet、RuleVer、Csv、Dash。缺提供者不冒充成功；null、負數、拒權及一般失敗分清。兩處加總之一用 long，QueryAgg 拒絕 null 算子容器，保留真零／false 與既有空集合 NotApplicable。
- R425–430：OfflineAnalysis 的 Hive、Evtx、Dump、Bcd、Raw、Diff。保留公開 tuple、Collect 鍵及順序；Evtx／Raw 已供應 null 仍按舊約 NotApplicable。Diff 保留 Derived，僅代表回報計數的本地 long 加總。
- R431：WriteBlock 保留 Services 頂層有限檔名範圍的字串掃描；缺目錄、零掃描檔、讀取與清理錯誤不得轉成安全成功。文字命中／未命中均不證明實際寫入或唯讀安全。

摘要不執行 PDF、建包、驗證雜湊、查詢、排程、掛載、離線 parser 或裸碟操作。正常摘要為 Reported，本地差異加總為 Derived。WriteBlock 正常乾淨掃描的 numeric1 僅保留既有布林指示，不是覆蓋率或安全認證；同步讀取沒有新增硬取消或整體時間／大小預算。

## 證據與狀態

兩組候選及獨立靜態審查均 PASS，位於 WORK/next-defects/evidence-export-batch/v1 與 offline-analysis-batch/v1。四檔按 base／candidate SHA-256 核對後安裝，記錄於 batch17-intake.json；兩份新測試已先 stage。候選靜態案例 20＋26，不等於執行通過數。

來源 AST 與目錄實數：739 服務／1,855 C#／812 測試檔，7,877 Fact（含 7 Property）＋802 Theory＝8,679 方法。這些不是執行期案例或 U10000 完成率；單次全綠完整回歸基線仍 11,570（R404）。R405–414 的完整嘗試為 11,953/11,954，Git 追蹤失敗已由後續 33/33 守門關閉，不能加成一輪全綠。

R415–431 批次 target01：測試／CLI 建置 exit0；實跑 689 項，687 通過、2 失敗、0 略過，功能回歸未見失敗。兩項為舊 scanner ledger 與來源 EOF 清理後的附錄 H 行數，已按實際 export 精確移除 15 舊身份（142→127、零新增、其餘 metadata／順序保留），文件同步後 close01 同範圍 689/689 通過、0 失敗／略過；不重跑逐摘要全套。來源 AST 為 739 服務／1,855 C#／812 測試檔／8,679 方法，非執行期案例數。 原始 TRX／失敗、實際命令及雜湊存 WORK/evidence/batch17-target01；輸入範圍前後 hash 無漂移。來源與測試只另做 EOF 空白行清理，記於 intake；與原候選 bytes 不再全相等。close01 實跑 689/689，含兩份新測試實際展開的 46 案，0 失敗／略過，輸入範圍前後 hash 無漂移。沿用本批建置二進位；建置後只對測試 EOF 空白作非功能整理，不冒稱重建或全庫 freeze。其後僅補本結果文字，不追加重型測試儀式。R364 blocked、DWPD 暫緩；後續真 reader／decoder 缺陷另批。

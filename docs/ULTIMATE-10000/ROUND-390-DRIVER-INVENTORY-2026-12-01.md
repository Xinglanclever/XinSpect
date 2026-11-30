# R390：驅動記錄完整性、權限與清理失敗

日期：2026-12-01，Asia/Singapore。起點為已推送的 R389（524af5750b7158468ddb764dcf1b742dbf23847b）。版號維持 3.36，不建立 Release。

## 需求、範圍與來源

R389 已移除原生驅動讀取吞錯後發布累積零值的缺陷；本輪接續 WS-003 的公開計數驗證、明確權限分類及正式列舉的部分結果與資源生命週期。保留 DriverListState 四個 positional 參數、DriverListProbe、DriverListFact、ws.driver.summary 與六態契約，新增 internal 完整性中繼資料。

生產來源為 SELECT IsSigned FROM Win32_PnPSignedDriver；不讀名稱、路徑、DeviceID 或問題裝置。共用生產鏈為 CollectGovernance → CollectPublicationBatch → EvidenceCollection 的 usermode source graph → EvidenceLabService.CollectPlatformGovernance → AllFacts；CLI 與桌面沿用該圖。這是靜態接線追蹤，定向 AllFacts 案例是注入整合，不是完整原生 CLI 執行。

完整資料與成功清理才可發布目前權限可見的記錄數；真空集合保持零。負計數、簽章總和不符、無效 IsSigned、列數或時間預算、讀取及清理失敗均拒絕全機 numeric。失敗前已確認的記錄僅保留為不完整文字。簽章不構成安全判決，問題裝置明示未採集；來源更新時間未知。

改為明確擁有 searcher、collection、enumerator 及每列 ManagementObject 的列舉器。任何讀取主錯誤優先於隨後清理錯誤，仍嘗試所有剩餘清理；只有清理失敗統一 ReadError。讀取明確拒絕保留 InsufficientPrivilege，不輸出例外私密內容。本地五秒預算與來源 TimeoutException 有不同原因。正常 Dispose 後再次檢查預算；65,536 列與五秒均為協作式，沒有同步 WMI 硬取消保證。

## 反證與定向驗證

- r390-negative-public01：在原 R389 API 路徑加當時 17 個公開案例，6 通過、11 預期失敗，0 略過；七項非法計數與四種拒絕存取被舊碼錯報。它不包含後加的 ManagementException.AccessDenied 案例，也不是舊 private WMI reader 的 native 負控制。原來源與 DLL freeze 零漂移，保留原 TRX、輸出與雜湊。
- r390-focused01：首建置失敗，原因是測試直接呼叫不可公開的 ManagementException status 建構子；保留日誌。測試改用反射建立指定 AccessDenied 形狀，不改套件 API。
- r390-focused02：實跑 222 案，221 通過／1 失敗；唯一失敗為 scanner 增量守門，發現新的延遲列舉器工廠語法命中。r390-scanner01 額外導出該命中，守門仍預期失敗，未靜默當成功。
- r390-focused03：fresh 測試及 CLI 建置 exit 0；實跑 227/227，0 失敗／略過，runner 12 秒；2,550 份輸入及 8 DLL 前後 SHA-256 零漂移。包括兩份驅動回歸、治理、記憶體發布／失敗、Unknown 快照、scanner 本體與八項 extension，以及追蹤來源守門。

以上證據位於 work/u10000-20261201-night/evidence/ 各同名目錄，原始 counters 與時間以 result.json／tests.trx 對帳。FINAL-REVIEW.md 與 SCANNER-REVIEW.md 為不同 Agent 的只讀靜態覆核，不冒稱編譯或實機驗收。

## Scanner ledger

fresh r390-scan-findings02.json 為 170 個唯一語法命中；相較 R389 169 筆只新增 ReadDriverSignatureStates 工廠的 constant-reader 命中，沒有移除舊列或改掃描規則。其方法只 new 延遲列舉器，真正來源在 MoveNext，故逐方法指紋以 by-design 記錄具體理由；三個未修 ReadRas／ReadUwp／ReadVrr 仍是 pending-review。這不是 170 個確認缺陷或 U10000 完成數。

## 完整回歸與收口狀態

r390-prefull01 fresh建置測試與CLI後實跑342/342、0失敗／略過，2,551份輸入與8DLL零漂移。它包含文件與來源統計守門，但沒有CommunityDocsTests。

r390-full01實跑10,811案、10,809通過／2失敗、0略過，source／DLL零漂移。兩項CommunityDocsTests因貢獻指南及CI仍寫10,218、而R389已驗基線為10,768失敗；貢獻測試在指南斷言處停止，不能宣稱後面的PR範本斷言當次執行。靜態另確認PR範本也停在10,218。這是R389後補文件gate漏涵蓋的現在式數字，不改寫當時baseline仍10,218的full03成功紀錄。先將三份文件同步到當時有效的10,768，r390-docsync01 fresh實跑7/7、0失敗／略過，2,551輸入及5DLL零漂移，再另建full02；沒有降斷言或跳過。

**r390-full02完整回歸實跑10,811/10,811，0失敗、0略過，runner4分33秒。** TRX時間為2026-12-01 07:29:21.5644626–07:33:56.8966069（UTC+08:00）。測試與CLI建置exit0，分別43／6警告；2,551份輸入及8DLL前後SHA-256零漂移，43個新驅動案例全部通過。相對full01 freeze只有CONTRIBUTING、PR範本與ci.yml三份現在式計數不同。證據為work/u10000-20261201-night/evidence/r390-full02/的tests.trx、result.json、source-freeze.json與日誌，受測輸出bin/U10000_20261201_r390full02/。

full02完成後才依真實計數把TestSuiteBaseline、三語README、貢獻／PR／CI及百科目前狀態更新為10,811，保留R389歷史與百科Part11原bytes。當前來源為739服務、1,829 C#、786測試檔；7,732 Fact（含7 Property）及643 Theory，共8,375方法，方法數與執行期案例分列。後補文件與baseline另以r390-postdocs01 fresh建置測試及CLI，實跑349/349、0失敗／略過，runner24秒；2,551份輸入與8DLL零漂移。包含CommunityDocs及原prefull全部守門；TRX時間07:40:59.1279523–07:41:25.4014415（UTC+08:00）。full02後回填的收口敘述再由r390-postdocs02 fresh建置測試與CLI驗證349/349、0失敗／略過，runner24秒；2,551份輸入與8DLL零漂移，TRX時間07:42:36.7297875–07:43:03.9403063（UTC+08:00）。後驗freeze獨立記錄，沒有冒稱full02測過其後bytes。

## 限縮原生觀察與界線

r390-driver-runtime01只呼叫一次預設DriverListFact，使用full02來源freeze及同輪DLL雜湊核對的輸出；harness建置0錯誤／警告，11項輸入零漂移。原生結果為ReadError、235.6809毫秒，保留12筆已確認記錄（12已簽章／0未簽章）文字與numeric null；這些是確認前綴，不能當全機總數。runExit=2明確代表未取得完整盤點，不列原生成功。公開CreateWithAnonymousMachineId／ToJson於記憶體內保留key、availability、numeric、value、source、trust、reason與timestamp八欄；未輸出原文、機器身份或raw snapshot。

這次觀察支持本機失敗狀態與部分值的投影，不證明成功列舉、原生cleanup故障／掛起、權限例外形狀、完整CLI或跨平台矩陣。來源更新時間未知，協作式預算不能中斷同步WMI。R364 AuditLog持久化仍blocked，未改其來源。下一項先核三個已確認的治理常數讀取器；DWPD零估值候選因缺期間／精度契約暫緩，不能以累計寫入量直接判定提供者估值錯誤。

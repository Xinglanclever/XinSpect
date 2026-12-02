using System;
using System.Collections.Generic;
using System.Linq;

namespace XinSpect;

/// <summary>
/// 事實鍵的對帳覆蓋申報：哪些鍵有規則考慮、哪些明文豁免、哪些還沒被任何規則碰到。
/// </summary>
/// <remarks>
/// <para>
/// <b>為什麼要申報而不是要求全覆蓋：</b>本程式有數百個事實鍵，而對帳規則只有二十幾條。
/// 要求「每個鍵都被規則考慮」不現實，硬湊出來的規則只會製造假訊號。
/// 但「哪些鍵還沒被考慮」必須<b>看得見</b>——因為新增事實時最常見的疏漏，
/// 就是事實進了快照、卻沒有任何規則會去看它，於是那個數字永遠不會被交叉檢查，
/// 而畫面上看起來一切正常。
/// </para>
/// <para>
/// <b>三種狀態：</b>
/// </para>
/// <list type="bullet">
/// <item><b>已覆蓋</b>——至少一條對帳規則把它列為輸入。</item>
/// <item><b>明文豁免</b>——刻意不對帳，且附理由（見 <see cref="Exemptions"/>）。</item>
/// <item><b>未覆蓋</b>——沒被規則碰到、也沒豁免。這<b>不是錯誤</b>，但應該是一個已知的數字。</item>
/// </list>
/// <para>
/// <b>本類別只申報，不強制。</b>把「未覆蓋」當成紅燈會逼出一堆湊數的規則，
/// 那比誠實申報一個數字更糟。
/// </para>
/// </remarks>
public static class FactCoverageReport
{
    /// <summary>已檢視的未覆蓋上限（README 的「覆蓋基線」就是這個數字）。</summary>
    /// <remarks>
    /// 這個數字每往上移一條，都必須在 <c>FactCoverageReportTests</c> 寫明「為什麼沒有第二條通路」——
    /// 它不是配額，是「我逐條看過這些，並承認它們只能靠一條路徑」的申報。
    /// 放在這裡而不是只寫在測試裡，是為了讓 README 的守門有單一來源可讀：
    /// 一個數字寫在文件、一個寫在測試、第三個寫在腦子裡，遲早三個都不一樣。
    /// </remarks>
    public const int ReviewedUncoveredBaseline = 481;

    /// <summary>明文豁免：刻意不對帳的事實鍵前綴與理由。</summary>
    /// <remarks>
    /// 豁免的門檻是「這類事實沒有第二個來源可以交叉」——不是「懶得寫規則」。
    /// 每一條都要寫得出為什麼。
    /// </remarks>
    public static IReadOnlyDictionary<string, string> Exemptions { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // ── 單一來源：這類事實本來就沒有第二條路徑可以對 ──────────────────
            ["asset."] = "識別欄位（序號、SKU、資產標籤）只有韌體一個來源，沒有第二個來源可交叉。"
                       + "可對帳的是「有沒有填」，那已寫在 asset.identify 的判讀裡，不是值的本身。",
            ["audio."] = "音訊端點緩衝區是 IAudioClient 的配置結果，單一來源。"
                       + "它與取樣率的關係是算術（毫秒＝框架÷取樣率），不是對帳。",
            ["role."] = "已安裝角色與功能來自選用功能與服務清單，單一來源；服務狀態是同一份資料的延伸。",
            ["display."] = "顯示轉接器識別來自 WMI 單一來源。PNP 匯流排來源與 EDID 的交叉已寫在判讀層。",
            ["edid.timings"] = "顯示器宣告時序來自登錄檔 EDID 單一讀取面；DMT 是解碼參照表，不是第二份面板時序。",
            ["monitor."] = "顯示器組成來自 WMI 的 EDID 解析結果，單一來源。",
            ["mon."] = "顯示器連接介面（VideoOutputTechnology）單一來源。",
            ["virt."] = "虛擬化的三個觀測值（CPUID／選用功能／服務）本來就是刻意分開陳述的三件事。"
                     + "硬綁成一條對帳規則，會把「裝了但未載入」這種正常狀態判成矛盾。",
            ["nic."] = "網卡落差已在判讀層把 PCIe 與線路兩側並列。兩者本來就該不同，不構成矛盾。",
            ["ent."] = "企業儲存偵測（iSCSI／MPIO／FC）來自 SCM 與 WMI 的服務存在性，屬環境事實。",
            ["oob."] = "帶外管理存在性探測（SMBIOS Type 38）；本機無硬體時本來就不適用。",
            ["raid."] = "RAID 控制器存在性（PCI 類別碼盤點），單一來源。",
            ["cam."] = "攝影機裝置列舉來自 Windows 媒體裝置類別，單一來源，沒有第二條路徑可交叉。",
            ["usbstor."] = "USB 儲存裝置列舉來自裝置介面 GUID 查詢，單一來源，沒有第二條路徑可交叉。",
            ["usb."] = "USB 拓撲列舉來自 USB 控制器與中樞的裝置樹，單一來源，沒有第二條路徑可交叉。",
            ["ups."] = "電池／UPS 事實來自 Windows 電池 API，單一來源。",
            ["cert."] = "憑證存放區列舉，單一來源（CertOpenStore）。",
            ["defender."] = "Defender 狀態與排除清單來自 WMI，單一來源。",
            ["byovd."] = "易受攻擊驅動比對的來源是微軟的封鎖清單，沒有第二份清單可對。",
            ["hpa."] = "HPA／DCO 容量落差本身就是「宣稱容量 vs 可定址容量」的對帳，已內含。",
            ["time."] = "時間來源事實（HPET／PM Timer／漂移）是量測結果，單一來源。",
            ["dbg."] = "除錯與診斷輸出（開機選項、核心旗標），不是硬體事實。",
            ["evt."] = "事件記錄摘要的來源就是事件記錄本身，自我對帳無意義。",
            ["audit."] = "稽核政策事實來自 LSA 與事件記錄，單一來源。",
            ["boot."] = "BootTiming 讀 Event 100 的 BootTime 與 WMI LastBootUpTime；POST 代碼另走唯讀埠路徑。各鍵的來源與時間範圍不同，不能統稱同一量測或目前狀態。",
            ["chassis."] = "機箱安全狀態（入侵偵測、鎖）來自 SMBIOS Type 3，單一來源。",
            ["cxl."] = "CXL 事實來自 ACPI 表（CEDT／CHBS），單一來源；本機無 CXL 硬體。",
            ["gp."] = "遊戲／繪圖管線的合成負載結果，無第二來源。",
            ["smbus."] = "SMBus 唯讀事實（TSOD）走單一控制器路徑。",
            ["acpi."] = "ACPI 表的檢查和自檢已內含在解碼器裡（逐表驗證），不另立跨來源規則。",
            ["amd."] = "AMD 專屬事實（SMU／PSP 存在性）本機為 Intel 平台，無法驗證；"
                     + "有真機時應補對帳規則，屆時本條豁免要移除。",
            ["numa."] = "NUMA 拓撲來自 kernel32 與 ACPI SLIT，兩者已在解碼層並列；"
                      + "逐節點可用 bytes 由 GetNumaAvailableMemoryNodeEx 單一來源回報，不是總／安裝容量，亦非跨節點延遲或頻寬；"
                      + "單節點機器的跨節點項目本來就無從量測。",

            // ── 刻意不豁免（列在下方註解，讓它們出現在「未覆蓋」裡）────────────────
            // psu.：PMBus 市電 vs RAPL vs NVML 是可以對的（藍圖的「功率守恆交叉對帳」），
            //       有硬體時應該補規則——不豁免才能讓它出現在未覆蓋清單上被看見。
            // gpu.：NVML、WMI 與登錄檔的 VRAM 三者可交叉，尚未寫規則。
            // mem.／smart.：SPD、SMBIOS 與 SMART 三方對記憶體與磁碟的說法可交叉。
            // tpm.：TPM 的 PCR 與 UEFI 的 db/dbx 可交叉（開機鏈存證）。
            // cmos.：RTC 與系統時間、NTP 可交叉。
            // topology.／gauntlet.／reconcile.：這三個家族不經「事實鍵」的建立路徑
            //   （topology 與 gauntlet 是深測指標、reconcile 是對帳結果本身），
            //   因此不會出現在掃描結果裡——不列豁免，免得豁免看起來比實際乾淨。
        // Vol2 維護／執行環境／收尾批次（2026-10-12，第 32–55 項）：以下全是「單一來源類」事實——
        // 沒有第二個來源可以交叉（進度只有審計鏈、報告只有事實集自己、環境聲明只有 WMI 一張嘴）。
        // 豁免不是免檢：每條都寫明為什麼無法交叉，界線另外寫在服務註解與值裡。
        ["ng.progress"] = "檢查進度記憶（NG-003）：唯一來源是審計日誌，無第二來源可交叉；數字是計數不是結論。",
        ["ng.report"] = "診斷報告整合（NG-004）：輸入是全部事實的可用性分布，自己對自己交叉沒有意義（刻意無遞迴）。",
        ["qs.trust"] = "來源信任分布（QS-002）：只列 Trust 標示的分布，刻意不做分數與判定。",
        ["ng.tree"] = "診斷樹導航（NG-001）：頁面清單是 UI 導航結構，不是硬體事實。",
        ["hm.unknown."] = "未知裝置（HM-001）：WMI 單來源；缺驅動不等於故障，判決不適合機器對帳。",
        ["hm.prob."] = "裝置錯誤碼（HM-002）：ConfigManagerErrorCode 單來源；逐項意義已由 DeviceDiagnosticRules 承載。",
        ["hm.tree"] = "裝置樹總覽（HM-008）：與裝置診斷頁是同一來源的兩種呈現。",
        ["fs.amcache.count"] = "Amcache 條目數（FS-002）：答「裝了什麼」不是「跑了什麼」——執行痕跡由 fs.shim.* 負責；**不列完整路徑**（含使用者名／專案代號），空白欄位不併成「未知」。",
        ["fs.amcache.versions"] = "Amcache 版本分布（FS-002）：未對準出處的欄位不顯示；樣本 <20 時自陳只作方向參考。",
        ["fs.amcache.publishers"] = "Amcache 發行者分布（FS-002）：空白不併進「未知」——沒欄位與寫著 unknown 是兩件事。",
        ["fs.bits."] = "BITS 佇列痕跡（FS-008）：事件記錄單來源；下載內容與 URL 刻意不讀。",
        ["fs.insthist."] = "安裝痕跡（FS-011）：MsiInstaller 事件單來源；產品名屬 L1 軟體清單。",
        ["uf.source"] = "更新來源（UF-006）：政策登錄單來源；該不該更新不在事實層。",
        ["uf.servicing"] = "服務堆疊版本（UF-009）：CBS 登錄單來源，無第二來源。",
        ["uf.channel"] = "更新通道（UF-007）：政策登錄單來源。",
        ["uf.dash"] = "更新健康儀表（UF-010）：由 uf.source/channel/servicing 湊成，交叉會自我指涉。",
        ["in.env"] = "執行環境自我聲明（IN-003）：WMI 單來源；刻意不做反 VM，無交叉對象。",
        ["in.update.sig"] = "自我更新完整性（IN-006）：本工具沒有自我更新通道——沒有就是申報本身。",
        ["in.elevation."] = "提權最小化審計（IN-005）：輸入是本輪事實的可用性，自己對自己交叉無意義。",
        ["ng.history"] = "導覽歷史（NG-005）：只在記憶體的使用者行為軌跡（L1），刻意不落盤不交叉。",
        ["dl.sympath"] = "符號路徑（DL-003）：環境變數單來源。",
        ["dl.etw.summary"] = "ETW 篩選視圖（DL-001）：既有 .etl 的事後過濾單一來源；**留下與丟掉都要報**，空子集不是「沒發生過」。",
        ["dl.etw.filter"] = "ETW 逐提供者篩選結果（DL-001）：同一次讀回的提供者分布；不建立新工作階段、不啟用任何提供者。",
        ["dl.threadpool."] = "線程池（DL-008）：本行程執行期狀態，無第二來源。",
        ["dl.gc."] = "GC 模式與計數（DL-009）：本行程執行期狀態，無第二來源。",
        ["dl.modconflict."] = "模組衝突（DL-010）：Process.Modules 單來源；同名不等於惡意，判定不機器化。",
        ["hm.wake."] = "裝置喚醒（HM-004）：powercfg 原樣輸出、不解析在地化文字——無法機器交叉。",
        ["fs.srum.count"] = "SRUM 資料庫骨架（FS-004）：**只讀結構不讀內容**——不列行程、不列帳號、不列資料量；沒有資料庫是「沒有這份資料」不是 0 筆。",
        ["fs.srum.range"] = "SRUM 涵蓋範圍（FS-004）：日期只到「日」不到「時」；保留期到了不代表機器沒在用。",
        ["fs.privacy.boundary"] = "隱私禁項邊界（FS-013）：禁令清單本身，由 ForensicBanGateTests 機器釘住。",
        ["qs.unit"] = "單位標示檢查（QS-004）：讀的是事實集自己的 Unit 欄，沒有第二來源可交叉。",
        ["qs.index"] = "查詢索引統計（QS-006）：域前綴計數，純鍵集運算。",
        ["qs.keydiff"] = "鍵集 diff（QS-009）：兩份鍵集的集合運算，結果由DiffKeySets決定。",
        ["qs.help"] = "說明覆蓋率（QS-005）：HelpCatalog 與 PageRegistry 的對照，兩者都是本專案自己的資產。",
        ["se.grade"] = "QueryInsight 有真實事實集分級彙總，DeepBench 同鍵另需注入提供者且預設 NotSupported；coverage 重複鍵未仲裁兩輸出，分級均不是安全背書。",
        ["se.pipe."] = "Named pipe 列舉（SE-004）：pipe 目錄單來源；列舉不等於可連線、也不代表有人在用。",
        ["rs.sig"] = "報告簽章（RS-010）：審計鏈頭與驗證結果，鏈的完整性由 AuditVerifier 的專門測試守，不再用規則對帳。",
        ["hm.hwdiff"] = "硬體變更時間軸（HM-007）：輸入是兩份快照的比較結果，已是第三者對照，不再疊規則。",
        ["zr.passkey"] = "Passkey 支援（ZR-005）：檔案存在＋組建號的條件陳述，無第二來源。",
        ["dl.dump"] = "行程傾摘閘門（DL-002）：只宣告同意狀態，本版無傾印實作——沒有值可以對帳。",
        ["zr.mdm"] = "MDM 註冊狀態（ZR-001）：Enrollments 登錄單來源；只報狀態不讀識別資料。",
        ["zr.aadj"] = "Entra 加入狀態（ZR-002）：AAD／WorkplaceJoin 登錄單來源。",
        ["zr.wipe"] = "遠端抹除能力（ZR-007）：由 MDM／FindMyDevice 推導的能力聲明，本工具永不觸發。",
        ["ds.cert."] = "憑證時間線（DS-005）：X509Store 單來源，只取時間窗計數（不列主體）。",
        ["se.audit2."] = "進階稽核政策（SE-005）：auditpol 原樣輸出、不解析在地化文字，無法機器對帳。",
        ["dl.cmdline."] = "行程命令列（DL-005）：L2 明示同意才讀；同意與否本身決定有無值。",
        ["hm.sensdrift"] = "感測器交叉（HM-005）：多點溫度彼此比較，跨幅是事實不是判準，無第二來源可對。",
        ["mu.hdr"] = "HDR 影片就緒（MU-008）：VideoSettings 登錄單來源。",
        ["ds.efs."] = "EFS 憑證數（DS-003）：X509Store 單來源計數；不列主體。",
        ["ds.hello."] = "Windows Hello 註冊數（DS-004）：登錄計數；生物特徵永不讀。",
        ["ds.cert.auto"] = "憑證自動註冊（DS-006）：AutoEnrollment 政策單來源。",
        ["ds.selfsigned."] = "自簽憑證數（DS-007）：X509Store 的簽章型態計數。",
        ["ds.drm"] = "PlayReady（DS-008）：登錄鍵存在性單來源。",
        ["ds.tls."] = "TLS 停用（DS-009）：SCHANNEL 登錄單來源；未列版本不代表啟用。",
        ["ds.sac"] = "Smart App Control（DS-010）：登錄狀態單來源。",
        ["ds.devpol."] = "裝置安裝政策（DS-011）：政策登錄單來源。",
        ["se.rdp.cert"] = "RDP 憑證狀態（SE-006）：登錄鍵存在性；憑證內容不匯出。",
        ["se.ntlm"] = "NTLM 政策（SE-007）：LmCompatibilityLevel 單來源。",
        ["se.kerb."] = "Kerberos 政策（SE-008）：Parameters 鍵政策值，生命週期由 KDC 決定。",
        ["se.winre."] = "WinRE 存在性（SE-013）：登錄控制鍵；Reagentc 才是權威來源。",
        ["zr.cba"] = "憑證型登入（ZR-003）：政策單來源；生效與否取決於 CA 與卡片註冊。",
        ["zr.dynlock"] = "動態鎖定（ZR-006）：政策單來源；proximity 硬體不在宣稱範圍。",
        ["zr.report"] = "合規報告（ZR-008）：聚合陳述、不做判決。",
        ["uf.ready"] = "功能更新就緒度（UF-004）：登錄線索的唯讀評估。",
        ["hm.conflict."] = "PnP 資源衝突（HM-003）：WMI 問題碼 12/24/31；根因不重述。",
        ["mu.cam."] = "相機裝置數（MU-004）：只數裝置、不開啟鏡頭。",
        ["dm.sense"] = "Storage Sense 狀態（DM-002）：登錄單來源。",
        ["dm.conflict"] = "維護視窗（DM-004）：登錄設定；衝突判定需任務清單交叉，本項只報視窗。",
        ["dm.clean"] = "清理處理器數（DM-005）：VolumeCaches 子鍵計數；不執行清理。",
        ["dm.timeline."] = "任務運行時間線（DM-006）：TaskScheduler 事件 200/201，痕跡不是現況。",
        ["dm.dash"] = "維護摘要（DM-008）：本組可用性聚合，分母不含自己。",
        ["ds.bl.summary"] = "BitLocker 卷級（DS-001）：WMI 單來源，不含金鑰；保護器交叉在 FW-003。",
        ["qs.history"] = "查詢歷史（QS-008）：記憶體環狀緩衝、不落盤（L1）；由快取測試釘住。",
        ["qs.grammar"] = "文法版本（QS-010）：常數＋semver 斷言。",
        ["uf.timeline"] = "更新時間軸（UF-005）：由既有 wu.history.* 收口；來源本身已有專屬服務。",
        ["pl.forward"] = "CLI 轉發單一實例（PL-009）：既有機制的描述；訊號存在性由原始碼掃描測試釘住。",
        ["ds.summary"] = "資料安全摘要（DS-012）：本組事實的可用性聚合，分母不含自己。",
        ["sg."] = "情境引導（SG-006/007/009/013/014）：PnP 名稱比對與導航文字，不下判決、無第二來源可機器對帳。",
        ["mu.codec."] = "編解碼器清單（MU-001）：Drivers32 登錄單來源；清單不等於可用性。",
        ["mu.mic."] = "擷取端點數（MU-005）：MMDevices 登錄計數；不錄音、不讀內容。",
        ["mu.mf."] = "媒體基礎（MU-007）：mfplat.dll 版本與 Platform 鍵；不測播放。",
        ["rs.jsonl"] = "JSONL 串流（RS-006）：匯出能力的描述；格式由序列化測試釘住。",
        ["qs.cache"] = "查詢結果快取（QS-007）：本行程記憶體狀態；指紋失效由專門測試守。",
        ["se.wpbt"] = "WPBT 表存在性（SE-010）：由 acpi.tables 推導的存在性聲明，只宣告存在、不解析內容，無第二來源。", 
        ["dm.maint.summary"] = "自動維護狀態史（DM-001）：TaskScheduler 操作記錄單來源；事件是痕跡，不是維護現況。",
        ["ds.dha"] = "DHA 未施測聲明（DS-002）：本機沒有可驗證的 attest 通路，這是誠實聲明，不是量測值。",
        ["el.browser.versions"] = "瀏覽器版本（EL-003）：Edge／Chrome／Firefox 更新登錄單來源；只讀版本，不讀瀏覽記錄。",
        ["el.office.version"] = "Office 版本（EL-002）：ClickToRun 登錄單來源；不做 EOL 判定。",
        ["pl.portable"] = "綠色零寫入邊界（PL-005）：宣告加原始碼掃描守門，沒有第二個執行期來源。",
        ["pl.releasenote"] = "版本公告草稿（PL-010）：由 ChangelogCatalog 產生，草稿不代表已發佈，無第二來源可交叉。",
        ["rs.diff.json"] = "機器可讀 diff JSON（RS-009）：序列化表示法，格式由測試釘住，沒有第二條事實來源。",
        ["rs.fleet"] = "機隊 CSV（RS-008）：序列化表示法，格式與敏感值政策由測試釘住，沒有第二條事實來源。",
        ["rs.rdiff"] = "報告版本比較（RS-011）：兩份鍵集的集合運算，結果由 QueryInsightFactsService.DiffKeySets 決定。",
        ["xt.csharp"] = "C# 常數產生器（XT-001）：鍵集的程式碼表示法，格式由產生器測試釘住，沒有第二條事實來源。",
        ["xt.py"] = "Python 離線讀取範例（XT-002）：格式範例不是機器事實；零網路由範例測試釘住。",
        ["xt.trigger"] = "本機檔案觸發（XT-004）：觸發檔是呼叫端指定的訊號，單一來源；不揭露 token 或路徑。",
        ["xt.snapshot.fs"] = "快照檔案整合（XT-005）：包裝既有 HardwareSnapshotService，完整性由該服務與專屬測試負責。",
        ["xt.registry"] = "schema registry（XT-006）：由 FactKeyCatalog／FactKeyDynamicCatalog 匯出，兩者已是同一份程式目錄。",
        ["rs.helpfmt"] = "匿名求助範本（RS-001）：事實集的 Markdown 表示法；遮蔽由專屬測試釘住，無第二來源可交叉。",
        ["rs.svg"] = "SVG 圖表（RS-003）：事實集的視覺表示法；不是新的量測來源。",
        ["rs.xlsx"] = "xlsx 匯出（RS-004）：事實集的 OOXML 表示法；格式由 zip／worksheet 測試釘住。",
        ["rs.print"] = "列印版面（RS-005）：既有 HtmlReportService 的列印入口，內容仍由同一份事實集決定。",
        ["rs.manual"] = "離線手冊（RS-012）：HelpCatalog 的 HTML 再呈現，不是新的說明內容來源。",
        ["ag.headless"] = "CLI headless 模式目錄（AG-001）：本程式命令面的自我描述，沒有第二個硬體來源可交叉。",
        ["ag.compose"] = "YAML 檢查組合（AG-002）：輸入是呼叫端給定的清單文件，結果由組合規則決定，不是機器量測值。",
        ["ag.exitcode"] = "退出碼對照（AG-003）：本程式自己的 CLI 契約，由測試釘住；不適用硬體對帳。",
        ["ag.stdin"] = "stdin 批次模式（AG-004）：只包裝既有事實集合，查詢結果仍由原事實來源負責。",
        ["ag.rotate"] = "排程輸出輪轉（AG-006）：呼叫端指定檔案的搬移規則，不是本機硬體事實。",
        ["ag.remote"] = "遠端查詢（AG-007）：明文不做；這是零網路政策聲明，沒有值可交叉。",
        ["sg.boot.summary"] = "開機引導摘要（SG-001）：聚合開機事件與啟動登錄計數；服務明細屬導航不是診斷。",
        ["sg.mem.summary"] = "記憶體佔用摘要（SG-003）：Process.WorkingSet64 單來源快照；不以此判洩漏。",
        ["mu.hwdec.summary"] = "HEVC／AV1 硬解（MU-002）：D3D11/MFT 的能力宣告，單一來源；不跑影片所以不實測速度。",
        ["xt.sysmon.map"] = "Sysmon 格式對照（XT-007）：外部事件格式對照表，不是本機量測，無第二來源可交叉。",
        ["rc.hiber.summary"] = "休眠檔審計（RC-013）：系統根目錄檔案 metadata＋HiberbootEnabled，單一來源。",
        ["rc.fastboot.summary"] = "快速啟動（RC-014）：HiberbootEnabled 單一登錄值；未設定不代填 Windows 預設。",
        ["pw.usbsel"] = "USB 選擇性暫停（PW-002）：作用中電源計畫的 AC／DC 設定索引，單一來源。",
        ["pw.shutdown.summary"] = "停機時長（PW-007）：System 6006／6005 事件配對；事件是痕跡不是精確關機耗時。",
        ["ie.grafana"] = "Grafana 匯出（IE-002）：面板骨架產生器，輸出由鍵清單決定，非機器量測。",
        ["ie.ps.template"] = "PowerShell 範本（IE-005）：本機 CLI 呼叫範例；零網路，範例不執行。",
        ["ie.deeplink"] = "deep-link（IE-006）：URI 格式產生器；不註冊 scheme、不啟動外部程式。",
        ["ie.completion"] = "參數補完（IE-007）：CLI 契約產生的 PowerShell 補完腳本，單一來源。",
        ["dk.alias.summary"] = "鍵別名（DK-003）：固定別名到正式鍵的映射；別名不是第二個事實來源。",
        ["dk.snapshot.age"] = "快照期限（DK-008）：擷取時間與現在時間的生命週期標籤；保存政策提示，不是硬體狀態。",
        ["pw.sleep.cap"] = "睡眠能力矩陣（PW-003）：CallNtPowerInformation 平台宣告單一來源；目前計畫是否可用另判。",
        ["dv.wsl.summary"] = "WSL 發行版盤點（DV-001）：使用者登錄單一來源；不列發行版名稱或路徑。",
        ["dv.env.path"] = "PATH 重複審計（DV-004）：Machine／User PATH 聯集計數；不列本機路徑。",
        ["dv.container.summary"] = "容器 runtime（DV-007）：Docker／containerd／Podman 服務單一來源；不等於映像或容器可用。",
        ["dv.toolchain.summary"] = "工具鏈版本（DV-008）：PATH 上找到的工具與 FileVersionInfo；不代表專案使用的版本。",
        ["gd.shcache.summary"] = "著色器快取（GD-005）：LOCALAPPDATA 常見快取目錄 metadata，單一來源。",
        ["gd.hdr.summary"] = "HDR 能力鏈（GD-006）：EDID 宣告與 DisplayConfig 開關合併；不做畫質判定。",
        ["gd.tablet.count"] = "繪圖板／數位筆（GD-008）：PnP 名稱比對計數；不開啟裝置。",
        ["sc.uptime.summary"] = "重啟摘要（SC-007）：Environment.TickCount64 是系統 uptime；不等於更新已套用。",
        ["sc.netdrop.summary"] = "網路中斷事件（SC-009）：NetworkProfile 事件痕跡；不是根因判決。",
        ["in.cfg.repair"] = "設定自我修復（IN-008）：狀態只有 settings.json 一個來源；修復動作另有往返測試。",
        ["nw.vnic.summary"] = "虛擬網卡盤點（NW-006）：Win32_NetworkAdapter 分類計數；不列名稱、MAC 或 IP。",
        ["nw.legacy.summary"] = "LPT／COM 盤點（NW-022）：SERIALCOMM 裝置對映計數；0 是值，不列裝置名稱或路徑。",
        ["ws.svc.graph"] = "服務依賴圖（WS-002）：Win32_Service 的圖形摘要；不列服務名稱，未對應依賴不判故障。",
        ["ws.dumpcfg.summary"] = "傾印設定審計（WS-007）：CrashControl 設定值；只審計不調整，不揭露傾印路徑。",
        ["pl.upgrade"] = "安裝器升級測試（PL-002）：測試結果非功能；未施測不代表可用。",
        ["pl.cfgmigrate"] = "設定遷移測試（PL-003）：往返測試結果；不修改設定檔。",
        ["pl.i18ninstaller"] = "多語安裝器（PL-004）：產品方向；與 PL-001 連動。",
        ["se.credroam"] = "憑證漫遊（SE-009）：L2 只陳述政策；永不匯出憑證內容。",
        ["se.espbaseline"] = "ESP 簽章基線（SE-011）：攻擊面事實非中毒判決；不列檔名或雜湊。",
        ["fw.ucode.cve"] = "微碼 CVE 對照（FW-008）：空表如實出貨；快照日期必印。",
        ["fw.me"] = "CSME 足跡（FW-009）：未施測聲明；版本是足跡非判決。",
        ["fw.psp"] = "AMD PSP 足跡（FW-009）：與 CPUID/MSR 面互補；非 AMD N/A。",
        ["fw.me.manifest"] = "CSME manifest（FW-015）：SVN 防降級；未對準欄位留白。",
        ["fw.psp.dir"] = "PSP Directory（FW-016）：entry 標未施測，不以推測填位址。",
        ["fw.varstore"] = "UEFI 變數空間（FW-017）：未接提供者為 NotSupported；只投影提供者的計數／完整性回報，不代表實讀、類型／容量或獨立驗證；異常保留 Unknown，不修復。",
        ["fw.rt"] = "Runtime Services（FW-018）：指標落點異常是訊號；只陳述位置大小。",
        ["fw.tcgl.phase"] = "TCG log 階段（FW-019）：邊界誤判率聲明，分類是近似。",
        ["fw.fv"] = "FV 空間統計（FW-020）：統計非安全值。",
        ["fw.ucode.winner"] = "微碼載入鏈（FW-021）：缺一源即明說，不宣稱勝出者。",
        ["fw.bg.acm"] = "Boot Guard ACM（FW-022）：不可讀＝檢索級聲明；只呈現設定不判繞過。",
        ["fw.acpi.missing"] = "ACPI 對照（FW-023）：「應有」需 SpecRef 級源；查無不代填。",
        ["fw.fpdt"] = "FPDT（FW-024）：表缺席 N/A；與 OS 開機量測點不同。",
        ["fw.var.attr"] = "UEFI 變數屬性（FW-025）：與 FW-017 互補不重複。",
        ["fw.dbx.sbat"] = "dbx SBAT（FW-007）：表過期明說。",
        ["fw.wdac.layer"] = "WDAC 來源層級（FW-013）：判讀不執行。",
        ["gx.nv.state"] = "NVML 全狀態（GX-001）：無卡 N/A；唯讀不設時脈/功率。",
        ["gx.nv.fan"] = "NVIDIA 風扇（GX-002）：OEM 鎖定時不可讀如實標；不改風扇。",
        ["gx.nv.pl"] = "NVIDIA 功率限制（GX-003）：只讀現值不調整。",
        ["gx.nv.ecc"] = "NVIDIA ECC（GX-004）：不支援是能力事實非缺陷。",
        ["gx.amd"] = "ADLX 感測器（GX-005）：無卡 N/A；深度遙測唯讀。",
        ["gx.intel"] = "Intel Xe 感測器（GX-006）：無 iGPU 或驅動未提供則不適用。",
        ["gx.vbios"] = "VBIOS 版本（GX-007）：途徑不足如實標；版本不代表安全。",
        ["hist.vram"] = "VRAM 使用歷史（GX-008）：入倉歷史；虛擬轉接器無真實計數器。",
        ["gx.drvchain"] = "驅動版本鏈（GX-009）：三者互相約束；只列版本不列路徑。",
        ["gx.multi"] = "多 GPU 模式（GX-010）：只陳述轉接器數，不推論目前模式。",
        ["gx.vdisp"] = "虛擬顯示器偵測（GX-011）：本次 WMI 列舉的名稱／PNPDeviceID 啟發式計數；失敗不補零，判定≠惡意，不驗證實體／虛擬身分。",
        ["gx.depth"] = "色深事實（GX-012）：需面板與內容都支援才看得到差異。",
        ["gx.cap.rt"] = "RT/AI 能力（GX-013）：能力旗標來自 D3D；不保證效能。",
        ["hist.gpudriver"] = "GPU 驅動史（GX-014）：時間線；變更與問題因果需交叉。",
        ["ux.provenance"] = "此入口缺溯源探針時為 NotSupported，無樣本為 Unknown；保留鍵不能證明 UI 已逐值接線，錨點數也不是正確性背書。",
        ["ux.palette"] = "此入口需命令數與 Ctrl+K 狀態探針；缺探針為 NotSupported，不由保留鍵推定導覽功能已驗證。",
        ["ux.help.search"] = "此入口需檢索條目數與離線狀態探針；缺探針為 NotSupported，不由保留鍵認定全文索引已驗證。",
        ["ux.uia"] = "此入口需 UIA 元素與未命名元素樣本；缺探針為 NotSupported，零樣本為 Unknown，不等於無障礙通過。",
        ["ux.dpi"] = "此入口需 DPI 基線數與比對結果；缺探針為 NotSupported，零基線為 Unknown，不能宣稱版面穩定。",
        ["ux.theme"] = "此入口需跟隨系統及高對比狀態探針；缺探針為 NotSupported，不由保留鍵推定主題行為已驗證。",
        ["ux.eco"] = "此入口需閒置取樣間隔與預算狀態探針；缺探針為 NotSupported，零間隔無樣本，不能宣稱節能效果。",
        ["ux.errors"] = "此入口需錯誤數與重試唯讀狀態探針；缺探針為 NotSupported，不能預填零錯誤或宣稱重試流程已驗證。",
        ["ux.keybrowser"] = "此入口需瀏覽鍵數及版本顯示狀態探針；缺探針為 NotSupported，鍵目錄存在不證明瀏覽器 UI 完整。",
        ["ux.copy"] = "此入口需複製欄名與時間戳狀態探針；缺探針為 NotSupported，不由保留鍵宣稱全域複製行為已驗證。",
        ["ev.verify"] = "呼叫端 schema 驗證結果摘要（EV-012）：未接提供者為 NotSupported；true 為 Present／Reported，false 為 Unknown／null numeric；本摘要不重讀 bundle，對象、規格版本、方法與來源更新時間未驗證，格式通過不代表內容正確。",
        ["ev.audit.timeline"] = "審計鏈摘要（EV-013）：呼叫端條目數／旗標回報，未獨立驗證雜湊鏈。",
        ["ev.migrate"] = "遷移摘要（EV-014）：呼叫端版本／備份回報，不執行格式轉換。",
        ["ev.namedquery"] = "命名查詢摘要（EV-015）：呼叫端計數／旗標回報，不代表已執行持久化或 WriteGate。",
        ["ev.watermark"] = "浮水印摘要（EV-016）：呼叫端設定回報，不代表報告已渲染。",
        ["ev.i18n"] = "多語系報告摘要（EV-017）：呼叫端語言數及 0–100% 覆蓋率回報，未重新計算覆蓋率。",
        ["ev.xinsig"] = "密封格式摘要（EV-018）：呼叫端旗標回報，不代表已驗簽或確認來源。",
        ["ev.import"] = "匯入摘要（EV-020）：呼叫端來源／衝突數回報；Unknown／不覆蓋為政策文字，不代表本次已解析或執行。",
        ["ux.age"] = "提供者回報的資料年齡摘要（UX-002）：未接提供者為 NotSupported；有效有限非負分鐘與任一 live 旗標為 Reported，false 仍是有效回報；來源身份、範圍、計算方法、時鐘基準與來源更新時間未驗證，投影時間不是來源更新時間。",
        ["ux.crashreport"] = "崩潰摘要（UX-009）：未接提供者為 NotSupported；只投影提供者的次數／如實性回報，來源與期間未驗證；不代表已讀 crash.log、完整跨啟動歷史或下次啟動呈現，不美化為已修復。",
        ["ev.pdf"] = "PDF 頁數／字型旗標摘要：缺提供者為 NotSupported；只作回報，未產生或檢查 PDF。",
        ["ev.pack"] = "證據包檔數／雜湊摘要：缺提供者與讀取錯誤分開，回報零檔保留 NotApplicable；未建包或驗證雜湊。",
        ["ev.diff"] = "差異計數摘要：三欄非負計數以 long 加總為 Derived；未載入或比較快照。",
        ["ev.query.agg"] = "查詢條件數／算子摘要：驗非負計數及非 null 容器；缺提供者不冒充查詢已執行。",
        ["ev.watch"] = "監看間隔／輪次摘要：回報零間隔保留 NotApplicable；未啟動 timer 或 worker。",
        ["ev.schedule"] = "排程／閘門旗標摘要：只作提供者回報，政策不代表本次已建立排程或執行 WriteGate。",
        ["ev.fleet"] = "機隊台數／指標摘要：回報零或一台保留 NotApplicable；未讀取或合併快照。",
        ["ev.rulever"] = "規則版本／規則數摘要：只作回報，未讀取規則包或驗證版本。",
        ["ev.csv"] = "匯出列數／遮蔽計數摘要：兩欄各驗非負；未驗證匯出轉義或實際遮蔽。",
        ["ev.dash"] = "儀表板鍵數／解析旗標摘要：回報零鍵保留 NotApplicable；未建立或驗證儀表板。",
        ["ms.ping"] = "缺目標量測提供者為 NotSupported；預設不發網路請求，白名單與 opt-in 仍是量測前提。",
        ["ms.benchdrift"] = "缺漂移提供者為 NotSupported；至少兩次有限且同測試、單位、設定與環境的可比樣本才有意義。差異不能歸因環境或排除硬體退化。",
        ["ms.gpu.fp16"] = "缺 GPU 冒煙提供者為 NotSupported，不能推定無 GPU；明確不支援須由提供者回報，冒煙也非效能排名。",
        ["ms.fanzones"] = "缺風扇分區量測提供者為 NotSupported；不能由保留鍵宣稱風扇對應發熱區，未知對應須保留。",
        ["ms.usbps"] = "缺吞吐提供者為 NotSupported；預設不做寫入型複製測試，仍需明確同意。",
        ["ms.boot.all"] = "目前讀 Diagnostics-Performance Event 100 的 MainPathBootTime 與 BootPostBootTime 並與 BootTime 核對；只有兩個不重疊 Windows 階段，不含韌體或完整子階段，也非目前開機保證。",
        ["se.surface"] = "此入口缺攻擊面彙總提供者為 NotSupported；沒有結果不表示未發現攻擊面。",
        ["se.share"] = "此入口缺 SMB 共用權限提供者為 NotSupported；沒有結果不是零共用或零風險。",
        ["se.baseline"] = "此入口缺安全基線提供者為 NotSupported；快照標籤不代替來源日期或標準符合性驗證。",
        ["se.grade"] = "QueryInsight 有真實事實集分級彙總，DeepBench 同鍵另需注入提供者且預設 NotSupported；coverage 重複鍵未仲裁兩輸出，分級均不是安全背書。",
        ["ms.fslat.summary"] = "檔案系統 metadata 微延遲（ST-010）：opt-in 微測單一來源；**未量是 NotApplicable 不是 0 µs**，冷熱混合不宣稱是哪一種。",
        ["ms.fslat.detail"] = "metadata 微延遲逐操作（ST-010）：create／stat／delete 三項 p50／p99；樣本不足時明說 p99 只是雜訊；不報路徑。",
        ["ms.dpc"] = "DPC/ISR 延遲（MS-001）：ETW session 開銷標註；p99 非平均。",
        ["ms.xnuma"] = "跨 NUMA 頻寬（MS-002）：單節點 N/A；三角量測非規格。",
        ["ms.tau"] = "熱時間常數（MS-004）：擬合＝模型非事實；單 τ 是等效近似。",
        ["ms.fancurve"] = "風扇曲線（MS-005）：有滯後；模型可能與 BIOS 不符。",
        ["ms.corelat"] = "核心間延遲（MS-009）：同 socket 範圍；跨 socket 未施測。",
        ["ms.ctxsw"] = "內容切換基準（MS-010）：量測期間標註；相對基準非絕對。",
        ["ms.irqaff"] = "中斷親和性（MS-011）：取樣瞬間；不列裝置名稱。",
        ["ms.sleep"] = "睡眠計時（MS-015）：Modern Standby 未施測要標明。",
        ["ms.lo.throughput"] = "環回吞吐（MS-017）：在零網路原則內；非網卡吞吐。",
        ["ms.psu.eff"] = "PSU 效率（MS-006）：明標估計；80 PLUS 是特定負載點。",
        ["po.proctree"] = "缺行程樹提供者為 NotSupported；已提供委派回傳 null 為本產品契約的 Unknown。L2 同意須由提供者於原生採集前執行，投影不驗證同意；只列瞬時計數，未傳入簽章或採集期間，非獨立驗證。",
        ["po.ws"] = "缺工作集排行提供者為 NotSupported；本產品已提供委派回傳 null 為 Unknown。明確 OptedIn=false 為 NotApplicable 並隱藏計數；提供者須先取得 L2 同意。只列排行規模，來源更新時間未驗證，非 commit 排名或第二來源。",
        ["po.syscall.lat"] = "缺延遲提供者為 NotSupported；本產品已提供委派回傳 null 或零樣本為 Unknown。僅投影提供者中位 ns 與樣本數，方法及量測起訖未提供；G6 顯示最多六位有效數字，不代表精度或核心固定成本，非獨立量測。",
        ["pl.uiquality"] = "缺 UI 掃描結果提供者為 NotSupported；本產品已提供委派回傳 null 為 Unknown。明確回報零案例是值；掃描範圍與時間未提供，不宣稱全站閃爍／字型回退守門通過，單一提供者結果不是獨立驗證。",
        ["pl.shotbaseline"] = "缺截圖比對提供者為 NotSupported；本產品已提供委派回傳 null 或零份基線為 Unknown。scalar 是基線份數、單位為份，語言種類另列；tuple 未提供雜湊方法、語言清單或比對時間，不保證 SHA-256／完整語言矩陣；不符須人工確認。",
        ["pl.pagebudget"] = "缺首載結果提供者為 NotSupported；本產品已提供委派回傳 null 或零個已量頁面為 Unknown。PerfBudget 定義數不是量測頁數；只投影提供者的頁數／超預算數，環境與期間須另附證據，非全頁驗收或第二來源。",
        ["pl.package"] = "缺封裝／方向宣告提供者為 NotSupported；本產品已提供委派回傳 null 為 Unknown。未定案是有效宣告；單一提供者方向不證明產物已封裝或本機已安裝，來源更新時間未驗證，便攜不等於零寫入。",
        ["of.hive"] = "離線 hive／鍵數與可寫旗標摘要：缺提供者為 NotSupported；未掛載、開檔或驗證唯讀。",
        ["of.evtx"] = "離線事件檔數／bytes 摘要：缺提供者及錯誤分開，提供者未給輸入保留 NotApplicable；未解析檔案。",
        ["of.dump"] = "離線傾印數／解析旗標摘要：回報零集合保留 NotApplicable；未解析傾印或判定根因。",
        ["of.bcd"] = "離線 BCD 項數／唯讀旗標摘要：只作提供者回報，未執行 bcdedit 或驗證來源。",
        ["of.raw"] = "離線分割區／bytes 與唯讀旗標摘要：提供者未給輸入保留 NotApplicable；未開啟裸碟。",
        ["of.diff"] = "離線差異計數摘要：非負三欄用 long 加總為 Derived；未讀取或比較來源。",
        ["of.writeblock"] = "有限範圍原始碼字串掃描：缺目錄、零檔與讀取失敗分開；文字命中或未命中均非寫入安全保證。",
        ["vr.gantt"] = "開機甘特圖（VR-004）：呈現層；不新增判決、不推論瓶頸。",
        ["vr.radar"] = "能力雷達圖（VR-005）：缺席不讀成不支援；分布呈現非評分。",
        ["vr.zoom"] = "歷史圖縮放（VR-006）：檢視非重測；樣本量如實陳述。",
        ["vr.multiaxis"] = "多軸對照圖（VR-007）：提醒虛假相關，需統計支撐。",
        ["vr.theme"] = "圖表主題匯出（VR-008）：只產生描述字串不落檔；不影響事實值。",
        ["eg.p95"] = "效能 p95（EG-005）：遙測預設關閉、只記數字；無樣本給 N/A 不給 0。",
        ["eg.semver"] = "版號編譯中繼資料與政策（EG-006）：預設由 AppInfo.Version 讀取已載入本工具的 major／minor，保留文字格式；政策為宣告，不是相容性、完整 SemVer 或來源時效驗證。",
        ["eg.notimpl"] = "已知不可為（EG-009）：明文列刻意不做者，寫下來不假裝有。",
        ["eg.keyapi"] = "鍵 semver（EG-003）：鍵是公開契約；改名要有棄用流程。",
        ["eg.mixarch"] = "混合架構路徑（EG-010）：同質架構 N/A；未施測一律標明。",
        ["eg.untested"] = "未施測聲明（EG-001）：未施測不代表可用。",
        ["eg.knowledge"] = "知識表離線包（EG-002）：離線出貨無更新通道；快照日期必印。",
        ["eg.hygiene"] = "倉庫衛生摘要（EG-007）：未接提供者為 NotSupported；只投影提供者回報的未追蹤檔數／守門旗標，false 仍是有效回報；倉庫、範圍、忽略規則、守門涵義及時效未驗證；既有 .cs 開發守門保留，不自動清理。",
        ["eg.docsingle"] = "文件單一來源摘要（EG-008）：呼叫端計數回報，不執行去重、合併或過期掃描。",
        ["eg.corpus"] = "corpus 貢獻包 v2（EG-004）：只出遮蔽版、上傳通路不實作。",
        ["uv.tb.sec"] = "TB 安全等級（UV-001）：PnP 存在性；埠級等級需管理員，不冒充相符。",
        ["uv.tb.route"] = "TB 路由路徑（UV-002）：可讀範圍聲明；不是完整路由。",
        ["uv.usb4"] = "USB4 埠能力（UV-003）：與 TbUsb4Service 交叉；不列裝置名稱。",
        ["uv.cxl.summary"] = "CXL DVSEC（UV-004）：無硬體 N/A；解碼器代碼先行、金標釘死。",
        ["uv.usb.desc"] = "USB 描述元全解（UV-006）：NW-009 深化；不列廠商字串或序號。",
        ["uv.usb.pwr"] = "USB 電源角色（UV-008）：Type-C 協商結果，取樣瞬間。",
        ["uv.hub"] = "Hub 電源管理（UV-010）：宣告供電上限非實際耗電；不列名稱。",
        ["uv.usb.err"] = "USB 斷連／重置（UV-011）：次數多不等於裝置壞；不畫成 0。",
        ["uv.ext"] = "外接 GPU／HBA 電源（UV-012）：只陳述存在性；無硬體 N/A。",
        ["hist.usb.speed"] = "USB 速度歷史（UV-007）：只陳述歷史範圍，不推論原因。",
        ["dk.candidate"] = "規則候選輔助（DK-002）：矛盾提為候選；人核可才入庫，不自動。",
        ["dk.retention"] = "資料保留政策（DK-007）：裁剪不可逆；審計鏈明文例外不裁剪。",
        ["dk.docmap"] = "文件-程式對帳（DK-010）：只比計數與存在性；不自動改文件。",
        ["tu.thermresp"] = "溫度響應矩陣（TU-002）：Theil–Sen 趨勢；模型聲明非事實。",
        ["tu.pfreq"] = "功率-頻率擬合（TU-003）：相關性漂移；模型聲明非硬體事實。",
        ["tu.vdroop"] = "Vdroop 觀測（TU-004）：低頻取樣只反映趨勢，推測級。",
        ["tu.memhold"] = "記憶體保持（TU-005）：同意閘門；未同意永不執行。",
        ["tu.battery"] = "電池區間觀察（TU-006）：預設只保留可見首筆單次電量為 Unknown；正期間端點由提供者回報，不代表完整曲線、健康度或續航。",
        ["tu.ups"] = "UPS 轉換（TU-007）：同意閘門且影響供電；未同意永不執行。",
        ["hist.pktloss"] = "封包損失趨勢（TU-009）：介面計數去識別；不列介面名稱或 IP。",
        ["tu.rawpack"] = "深測原始資料包（TU-011）：只建構不落檔、只出遮蔽版。",
        ["tu.matrix"] = "多機對照矩陣（TU-012）：並排呈現非排名；單機 N/A。",
        ["tu.nightly"] = "深測夜間自跑（TU-010）：產品方向待決，本版明文不做。",
        ["po.pool"] = "分頁池（PO-001）：核心池計數；單次取樣，趨勢需歷史倉。",
        ["po.compression"] = "記憶體壓縮（PO-002）：壓縮頁佔用；不是壓縮率效益。",
        ["po.pgflt"] = "頁面錯誤（PO-003）：軟錯誤是常態；速率為取樣瞬間。",
        ["po.rboost"] = "ReadyBoost（PO-004）：裝置存在性與啟用狀態；未使用不代表有問題。",
        ["po.handles"] = "系統 handle（PO-008）：計數快照；長期上升才是徵兆，且不列目標。",
        ["po.gdi"] = "GDI 物件（PO-009）：本行程用量；洩漏需長期觀察。",
        ["po.freqvar"] = "頻率波動（PO-011）：變異係數；不是效能判決。",
        ["po.timerres"] = "計時器解析度（PO-013）：系統目前值；本工具不呼叫 timeBeginPeriod。",
        ["po.svccrash"] = "服務崩潰重啟（PO-006）：事件痕跡不是根因；不列服務名稱。",
        ["po.trans"] = "狀態遷移頻率（PO-012）：推測級；不是 C/P-state 切換率本身。",
        ["st.ntfs.summary"] = "NTFS 特性審計（MS-012）：卷冊數與檔案系統設定原值；不做效能或安全判決。",
        ["st.xcheck.summary"] = "OperationsInventory 實際對比 Win32_DiskDrive／MSFT_PhysicalDisk 容量多重集，StorageDeep 同鍵另需注入提供者且預設 NotSupported；coverage 重複鍵未仲裁兩路輸出。",
        ["st.legacy.summary"] = "舊式儲存盤點（ST-019）：光碟機／軟碟機計數；不讀媒體內容。",
        ["pv.telemetry"] = "遙測層級事實（PV-001）：AllowTelemetry 政策字面值；未設定不代填 Windows 預設。",
        ["tm.tzdb"] = "時區／DST 資源（TM-004）：TimeZoneInfo 與 tzres.dll 版本；Windows 不提供 IANA tzdb 版本。",
        ["pv.ddv"] = "診斷記錄器狀態（PV-003）：Autologger 登錄計數；不啟停記錄器、不讀事件內容。",
        ["nw.print.summary"] = "列印佇列健康（NW-012）：Win32_Printer 狀態計數；不列印表機名稱或連接埠。",
        ["nw.wol.summary"] = "WOL 事實化（NW-014）：電源管理登錄宣告；設定關不等於硬體不支援。",
        ["nw.route.summary"] = "路由歸屬（NW-016）：路由表計數與 metric；不列網段、閘道或介面名稱。",
        ["nw.sensor.summary"] = "感應器清單（NW-018）：PnP 名稱／類別計數；不讀值、不開裝置。",
        ["ws.channel.summary"] = "事件通道健全性（WS-005）：通道啟用計數；不讀事件內容，停用不等於清空。",
        ["st.ss.summary"] = "NetworkSystemInventory 實際查詢 Storage WMI，StorageDeep 同鍵則需注入提供者且預設 NotSupported；coverage 重複鍵未仲裁，明確零池才可 N/A。",
        ["st.pstrans.summary"] = "磁碟電源轉換（ST-015）：裝置自報累計計數；不等於 idle↔active 觀察次數。",
        ["pv.adid.summary"] = "廣告與活動歷史設定（PV-002）：政策原值；未設定不代填預設。",
        ["pv.speech.summary"] = "語音／輸入設定（PV-005）：政策原值；不讀語音或輸入內容。",
        ["tm.ntp.summary"] = "NTP 同步狀態（TM-003）：本機服務與登錄狀態；不出網查詢。",
        ["au.apo.summary"] = "APO 處理鏈（AU-001）：MMDevices APO 登錄計數；不列音訊內容或裝置名稱。",
        ["au.privacy.summary"] = "隱私開關（AU-002）：ConsentStore 政策原值；不讀使用紀錄或生物特徵。",
        ["nw.icc.summary"] = "ICC 綁定（NW-011）：設定檔與關聯計數；不讀檔內容。",
        ["nw.hidbat.summary"] = "無線周邊電量（NW-019）：BatteryStatus 電量；不列名稱或識別碼。",
        ["nw.usb.port.summary"] = "USB 埠映射（NW-021）：Enum/USB 持久化實例計數；不列序號或硬體識別碼。",
        ["ws.autostart.summary"] = "自啟動聚合（WS-004）：Run／啟動資料夾／排程工作計數；不列命令、路徑或任務名稱。",
        ["ws.minifilter.summary"] = "Minifilter 拓撲（WS-012）：FltMgr 註冊計數；不載入、不列驅動名稱。",
        ["ws.bootdrv.summary"] = "開機驅動（WS-013）：Start 值分組計數；不列驅動名稱、不做故障判決。",
        ["ev.anon"] = "匿名化選擇器（EV-004）：匯出政策欄位與遮蔽類別；不讀敏感欄位。",
        ["ms.bench.chain"] = "結果哈希鏈（MS-018）：記憶體 SHA-256 鏈；不寫檔、不修改結果。",
        ["nw.dns.summary"] = "DNS 設定＋hosts（NW-002）：本機解析器與 hosts 計數；不出網查 DNS。",
        ["nw.smb.summary"] = "SMB／NetBIOS 硬化（NW-003）：政策原值；設定關不等於攻擊面關。",
        ["nw.fw.summary"] = "防火牆概覽（NW-004）：設定檔與規則計數；只讀不建議。",
        ["nw.cert.summary"] = "憑證信任店（NW-005）：根憑證計數與到期；存在性非信任判決，不列主體。",
        ["nw.wifi.summary"] = "Wi-Fi 設定檔（NW-007）：驗證類型計數；不含密碼、不掃描周圍。",
        ["nw.offload2.summary"] = "卸載全表（NW-013）：RSC／USO／VMQ／QoS；未提供不等於停用。",
        ["nw.bt.fw"] = "藍牙韌體（NW-017）：無線電與版本收錄計數；查無＝未收錄。",
        ["nw.printer.summary"] = "印表機韌體（NW-020）：印表機與版本聚合；缺源如實列缺源。",
        ["au.drift"] = "時鐘漂移（AU-003）：取樣量測結果；不是長期保證。",
        ["ws.power.events"] = "讀 System 的 Kernel-Power 41、User32 已發起關機／重啟 1074、EventLog 6008；截至採集時刻最多500筆且明示截斷，受保留記錄與協作式讀取預算限制，事件非事故數或根因。",
        ["nw.bt.pairing"] = "藍牙配對（NW-008）：配對／連線／快取計數；殘留＝Unknown，不列名稱或 MAC。",
        ["nw.usb.desc.summary"] = "USB 描述符（NW-009）：USB／BOS／SuperSpeed 計數；協商速度未施測。",
        ["nw.edid.summary"] = "EDID 全解（NW-010）：顯示器／checksum／HDR／CTA 計數；不列序號。",
        ["nw.wol.packets"] = "魔術封包計數（NW-015）：接收計數；沒有計數器不等於沒收到，不送封包。",
        ["ws.lsa.summary"] = "LSA／CredGuard（WS-006）：保護設定聚合；缺源列缺源，不判整體安全。",
        ["ws.appx.summary"] = "AppX 簽章一致性（WS-008）：publisher 比對有誤報率；不列套件或憑證。",
        ["ws.virt.contra"] = "虛擬化矛盾卡（WS-009）：服務與 hypervisor 型態交叉；矛盾是待查不是錯誤。",
        ["ws.task.summary"] = "排程任務全解（WS-011）：觸發器與孤兒計數；不列名稱或命令。",
        ["tm.source"] = "時鐘源（TM-001）：Invariant TSC 與 W32Time 設定；不出網、不顯示伺服器。",
        ["tm.rtc.drift"] = "RTC 漂移（TM-002）：需關機／重啟配合，限制已標註。",
        ["rc.lkr.summary"] = "LiveKernelReports（RC-002）：報告／minidump 計數；不讀 dump 內容。",
        ["rc.wer.summary"] = "WER 崩潰史（RC-003）：報告計數；不列程式名稱或使用者路徑。",
        ["rc.hang.summary"] = "懸掛歷史（RC-004）：Event 1002 計數；事件是痕跡不是根因。",
        ["rc.pending"] = "PendingFileRename（RC-005）：待重啟操作計數；不列檔名或路徑。",
        ["rc.winsxs.summary"] = "WinSxS 健康（RC-006）：CBS 狀態計數；不清理、不修復。",
        ["rc.rp.summary"] = "還原點清單（RC-007）：還原點計數與最近時間；不建立或還原。",
        ["rc.backup.summary"] = "備份狀態（RC-008）：開關與 VSS 數量；不執行備份或還原。",
        ["rc.exhaust.summary"] = "資源耗盡盤點（RC-009）：System 指定 provider 的有界事件盤點；ID 2004 為低虛擬記憶體警告，控制代碼分類未完成。",
        ["rc.io.summary"] = "逐行程 I/O（RC-010）：以 Win32_Process.ReadTransferCount／WriteTransferCount 聚合可見程序；不列程序名稱，不是 since-boot 總量／bytes/s；失敗、零樣本與 65,536 列／5 秒協作式預算超限分開呈現。",
        ["rc.link.summary"] = "連結審計（RC-011）：重解析點分類計數；不列目標路徑。",
        ["rc.acl.summary"] = "系統目錄 ACL（RC-012）：權限計數；不列路徑，弱權限是風險面。",
        ["rc.vss.summary"] = "VSS 供應商（RC-015）：供應商／影子副本計數；不建立或掛載。",
        ["rc.msi.orphan.summary"] = "MSI 孤兒（RC-016）：快取與註冊差集；刪除判斷留給人。",
        ["pw.wake.summary"] = "喚醒來源（PW-001）：計時器／裝置計數；不列裝置名稱。",
        ["pw.sleepstudy.summary"] = "SleepStudy（PW-004）：報告 metadata；未施測不代填。",
        ["pw.plan.drift"] = "電源計畫漂移（PW-005）：計畫覆寫計數；不切換、不顯示 GUID。",
        ["pw.ms.compat"] = "Modern Standby（PW-006）：檢查清單；未施測明確聲明。",
        ["gd.tdr.summary"] = "TDR 事件（GD-001）：重置事件計數；痕跡不是根因。",
        ["gd.dx.summary"] = "顯示控制器盤點（GD-002）：WMI 有界盤點不推算 feature level／WDDM，完整能力矩陣仍未知。",
        ["gd.plug.summary"] = "熱插拔事件（GD-003）：顯示器／擴充座事件計數；不讀事件內容。",
        ["sa.comhij.summary"] = "COM 劫持（SA-004）：覆蓋計數；覆蓋≠惡意，不列 CLSID。",
        ["sa.assoc.summary"] = "檔案關聯（SA-010）：現況計數；無基線不作異動判定。",
        ["sa.ads.summary"] = "ADS 掃描（SA-011）：掃描範圍與計數；不列檔名或內容。",
        ["sa.uninst.summary"] = "程式簽章（SA-012）：登錄項與計數；不列程式名稱或憑證。",
        ["sa.acct.summary"] = "帳戶審計（SA-013）：群組與 SID 計數；存在性非判定。",
        ["sa.autologon"] = "自動登入（SA-014）：只報存在性，值永不輸出。",
        ["sa.logon.summary"] = "登入歷史（SA-015）：4624／4625／4740 聚合；不列使用者或 IP。",
        ["sa.svcbin.summary"] = "服務二進位 ACL（SA-017）：可寫計數；可寫是劫持面非已劫持。",
        ["sa.path.summary"] = "PATH 可寫性（SA-018）：目錄 ACL 計數；不列路徑。",
        ["sa.wmisub.summary"] = "WMI 永久訂閱（SA-019）：物件計數；存在≠惡意，不列查詢或命令。",
        ["el.os"] = "缺產品／版本 EOL 表提供者為 NotSupported；保留鍵或既有日期標籤不證明 OS 生命週期已查表。",
        ["el.driver.summary"] = "缺驅動支援／EOL 表提供者為 NotSupported；不由驅動列舉推定支援狀態或零過期。",
        ["el.bios"] = "缺產品／版本 BIOS EOL 表提供者為 NotSupported；SMBIOS 日期本身不是支援終止日期。",
        ["el.advisory.summary"] = "缺韌體廠商公告表與裝置版本比對提供者為 NotSupported；沒有表不表示沒有公告。",
        ["el.dash"] = "缺生命週期彙總來源為 NotSupported；不能由保留鍵推定各表已存在或完成比對。",
        ["in.deps.integrity"] = "實際讀本行程載入模組並驗 Authenticode；未檢查列保留 Unknown，驗證失敗不等於未簽章或惡意，也非全部依賴的內容完整性證明。",
        ["uf.duration.summary"] = "缺更新開始／結束或時長提供者為 NotSupported；QFE 安裝日期不能當安裝時長。",
        ["uf.driver.summary"] = "缺含標題的更新歷史提供者為 NotSupported；QFE 無 Title，也不是完整驅動更新史。",
        ["uf.size.summary"] = "預設缺更新歷史提供者為 NotSupported；既有標題／日期／分鐘接縫沒有 bytes，提供歷史後大小仍 Unknown。",
        ["dm.taskres.summary"] = "缺 LastTaskResult 來源為 NotSupported；任務定義 XML 沒有最後執行結果，不能補零。",
        ["dm.hidden.summary"] = "讀 schtasks 任務 XML 的 Settings/Hidden 與 LogonTrigger；僅限目前權限可見任務，不宣稱系統全量，隱藏不等於惡意。",
        ["fw.bitlocker.summary"] = "BitLocker（FW-003）：保護狀態與保護器計數；金鑰值永不輸出。",
        ["fw.capsule.summary"] = "UEFI Capsule（FW-004）：使用者供檔本機解析；不上傳，壞包如實。",
        ["fw.spiperm.summary"] = "SPI 權限矩陣（FW-005）：descriptor 權限計數；唯讀不寫 flash。",
        ["fw.smm.summary"] = "SMM 防護（FW-006）：SMM_FEATURE_CONTROL／TSEG／SMRAMC 事實；不判等級。",
        ["fw.dbx.generation"] = "dbx 世代（FW-007）：離線釋出表；表過期明說，查無不代填。",
        ["fw.gpt.summary"] = "GPT 審計（FW-010）：分割區與備份頭計數；只審計不修復。",
        ["fw.bcd.summary"] = "BCD 審計（FW-011）：組合事實；只審計不修改。",
        ["fw.elam.summary"] = "ELAM（FW-012）：註冊驅動計數；裝了≠在跑。",
        ["fw.wdac.source"] = "WDAC 來源（FW-013）：生效來源計數；判讀不執行。",
        ["fw.bootchain.summary"] = "開機鏈（FW-014）：五環聚合；缺口列未收集，不自創證據。",
        ["sa.sddl.summary"] = "服務 SDDL（SA-020）：權限計數；權限事實非漏洞判決。",
        ["mem.mixmatch.summary"] = "正式路徑讀 Win32_PhysicalMemory 完整性與 Speed 標稱速率跨度；不是 SPD／SMBIOS 雙來源差分。部分列僅保留未確認文字，不發布完整混插判定。",
        ["mem.ras.summary"] = "SMBIOS RAS（CM-009）：未接完整欄位提供者時為 NotSupported；既有 Type16／17 解碼不代填 patrol scrub／一致性計數。注入摘要不代表實際採集。",
        ["ws.driver.summary"] = "驅動清單（WS-003）：目前權限可見的 Win32_PnPSignedDriver 記錄及簽章分類；問題裝置未採集。部分失敗不發布全機數值，不列驅動名稱。",
        ["hist.rules.summary"] = "規則命中史（EV-019）：快照與規則計數；規則結果≠事實。",
        ["pv.uwp.summary"] = "UWP 權限（PV-004）：未接 AppX manifest 權限列舉與分類提供者時為 NotSupported；提供者摘要不列套件名稱，未列舉不等於零。",
        ["dv.sdk.summary"] = "SDK 盤點（DV-005）：PATH／登錄計數；不代表專案使用。",
        ["gd.vrr.summary"] = "VRR 交叉（GD-007）：未接同一顯示路徑的能力／啟用提供者時為 NotSupported；顯示卡列舉與登錄設定不能代填，不代為判定。",
        ["pw.battery.summary"] = "電池健康（AU-004）：設計／滿充／循環；無電池 N/A，不預測壽命。",
        ["hist.nicerr.summary"] = "NIC 錯誤趨勢（NW-001）：健康讀數計數；不列 MAC 或名稱。",
        ["cpu.thermal.events"] = "預設未接已核實熱節流語意及時間窗來源（NotSupported）；不能把所有 Kernel-Processor-Power 事件當熱節流。",
        ["cm.whea.timeline"] = "預設未接具修正狀態、來源數與完整性資訊的 WHEA 摘要（NotSupported）；不靠事件 ID 猜分類。",
        ["hm.drivhist.summary"] = "驅動版本變更史（HM-006）：兩份驅動清單差異，不是連續事件史；不列裝置名稱。",
        ["el.pack.summary"] = "EOL 包版本化（EL-008）：離線包版本與快照；已驗證才標 Measured，較新包仍可能缺項。",
        ["ac.aml.stat"] = "AML 統計（AC-007）：只做 DSDT／SSDT 位元組與 opcode 統計，不解碼 AML 本體。",
        ["rf.summary"] = "帶外管理摘要（RF-001）：BMC 自我宣告的計數；單一來源，沒有第二條通路。",
        ["rf.boundary"] = "帶外資料邊界（RF-002）：申報文字本身，不是可對帳的量測。",
        ["rf.bundle.warnings"] = "離線目錄警告（RF-003）：讀取過程的警告清單，沒有第二條通路。",
        ["rf.power.consumed"] = "電力控制讀數（RF-004）：僅唯一已解析範圍的 BMC 觀測；非整包總功耗，多筆不選首筆、不加總；原始身份預設遮蔽。",
        ["cpu.smi.cstate.summary"] = "SMI／C-state（CM-002／006）：MSR 差分；SMI 只有次數沒有時間。",
        ["cpu.pl.summary"] = "RAPL 功率牆（CM-015）：MSR 0x606／0x610／0x614；讀不到不宣稱沒有牆。",
        ["hist.memtrain.summary"] = "記憶體訓練時長（CM-017）：開機事件單一來源；無事件不寫 0 毫秒。",
        ["sg.hot"] = "CPU 熱引導（SG-004）：功率牆與 SMI 導航；觀察不是根因判決。",
        ["sg.nicslow"] = "NIC 慢引導（SG-005）：鏈路與卸載事實；不列 MAC／名稱。",
        ["sg.updcap"] = "更新卡住引導（SG-012）：更新狀態計數；只讀不修復、不重啟。",
        ["dl.stack"] = "崩潰堆疊閘門（DL-004）：只宣告同意狀態；未同意永不執行、無實作不假裝。",
        ["cpu.turbo.summary"] = "實際沿既有後端唯讀 MSR 0x1AD／0x1AE／0xCE；後端缺失與讀取錯誤分態，不涵蓋全部插槽／核心或 AVX offset。",
        ["cpu.eff.curve"] = "缺成對頻率／功率樣本提供者為 NotSupported；至少兩個可比樣本才構成曲線，不以規格或零值代替。",
        ["mem.mrc.summary"] = "缺 MRC 快取位置與盤點提供者為 NotSupported；FSP／BIOS／MCHBAR 資訊不能證明 Windows 訓練快取檔存在或不存在。",
        ["ms.memlat.summary"] = "缺 pointer-chase 樣本提供者為 NotSupported；速率與時序不是本工具量得的存取延遲。",
        ["ms.tlb.summary"] = "缺 working-set 掃描提供者為 NotSupported；保留鍵不能推定 TLB 已施測或硬體大小。",
        ["ms.coresym.summary"] = "缺逐核 APERF／MPERF 提供者為 NotSupported；CPU／核心數不能製造逐核頻率跨度。",
        ["cpu.volt.summary"] = "缺可靠 VCCSA／VCCIO／VDDQ 來源為 NotSupported；不由典型電壓或其他 rail 補值。",
        ["cpu.stepping.known"] = "讀實際 CPUID leaf 1 並比對小型靜態條件表；僅有 family 6／model 0x55／stepping 4 等既有範圍，查無不是無勘誤問題。",
        ["cm.affinity.summary"] = "GetProcessAffinityMask 只報單一 processor group 的行程遮罩取樣；不是實體核心數、CPU Sets、逐執行緒限制或連續監測。",
        ["cm.numa.proc.summary"] = "已確認單 NUMA 節點才 NotApplicable；多節點仍缺逐行程 page-node 取樣而為 NotSupported，拓撲與行程數不能推成零跨節點行程。",
        ["hist.uncore.summary"] = "缺 Uncore PMU 歷史提供者為 NotSupported；處理器登錄 ~MHz 不是 Uncore 頻率。",
        ["st.fw.known"] = "PlatformDeepDive 與 StorageDeep 各有同名生產者且預設缺比對提供者；前者需 SSD 身份／韌體表，後者需表及磁碟輸入。同名輸出仲裁未解，日期標籤也不證明來源新鮮。",
        ["st.align.summary"] = "讀 Win32_DiskPartition.StartingOffset 對4096的餘數；只表示分區起點，不代表實體扇區或 erase block 對齊。",
        ["st.daily_write_gib"] = "StorageDeep 僅發布由同碟累計寫入量與通電時數推得的 GiB/日；這不是 DWPD。缺同碟容量時不計算 DWPD，通電日也不是日曆日。",
        ["st.dwpd"] = "PlatformDeepDive 的提供者估計 DWPD；本接縫未提供同碟容量與期間分母，無法獨立重算，不作壽命保證。",
        ["ws.kb.known"] = "缺更新歷史與已知問題表比對提供者為 NotSupported；QFE 不等於完整 Windows Update 歷史，固定日期標籤不證明來源新鮮。",
        ["tm.qpc.cost"] = "內建有界100,000次 Stopwatch 呼叫吞吐取樣；含迴圈／計時成本，標稱 tick 期間不是實測解析度或純 API 延遲，也未校準開銷百分比。",
        ["gp.hags"] = "實際讀 GraphicsDrivers／GameBar 登錄設定；VRR 解碼未接，缺設定不是停用，設定也不表示目前生效。",
        ["gp.dvr.summary"] = "正式路徑只讀 HKCU GameDVR／GameBar 設定；擷取檔數未知且未列舉，不代表目前正在擷取。",
        ["cm.cache.share.summary"] = "快取共享拓撲（CM-005）：CPUID leaf 0x04 共享遮罩單一來源；上界由硬體回報，無第二通路可交叉。",
        ["dv.nested"] = "巢狀虛擬化能力（DV-002）：Hypervisor／韌體／VBS／選用功能合併陳述；能力存在不等於來賓必定可巢狀，不判決。",
        ["dv.runtime.summary"] = ".NET／VC++ 執行階段（DV-003）：登錄與目前 CLR 版本單一來源；不做 EOL 判決，不代表專案使用版本。",
        ["pw.waketask.summary"] = "排程喚醒對照（PW-008）：schtasks XML 唯讀解析；不列任務名稱或命令，也不判是否一定喚醒。",
        ["hist.mon.summary"] = "多螢幕拓撲快照（GD-004）：EnumDisplayMonitors 排列與 DPI 單一來源；不記序號或 EDID。",
        ["dk.anon.stability"] = "匿名 ID 穩定性（DK-005）：正規化硬體描述的 SHA-256；不讀序號或 UUID，不保跨機唯一性。",
        ["dk.roundtrip"] = "匯出／匯入往返（DK-009）：記憶體 JSON 往返測試；驗序列化一致性，不驗外部媒體。",
        ["sc.io.summary"] = "I/O 來源聚合（SC-004）：Win32_Process 目前列舉程序各自生命週期累計（檔案／網路／裝置）；不是開機總量、磁碟專屬或即時佔用，不判根因。",
        ["st.wear.summary"] = "儲存磨損／TBW（ST-003）：裝置自報 PercentageUsed 與寫入量；明標估計，不是本工具量測。",
        ["st.powerloss"] = "SMART 掉電計數（ST-004）：裝置自報累計值；不推論掉電頻率。",
        ["st.sanitize.cap"] = "NVMe sanitize 能力（ST-005）：只讀能力位，永不發 sanitize 命令。",
        ["st.nvme.err"] = "NVMe 錯誤列舉（ST-011）：錯誤日誌計數；不列 LBA、命令或事件內容。",
        ["st.nvme.extra"] = "NVMe 補充能力（ST-012）：健康紀錄差集計數；重複欄位不重列。",
        ["sc.fanbearing"] = "風扇軸承哨兵（SC-005）：RPM／溫度趨勢；退化是訊號不是判決。",
        ["sc.tbaseline"] = "溫度分位數基線（SC-008）：歷史樣本分位數；樣本量不足不宣稱。",
        ["ms.boot.summary"] = "開機階段（MS-003）：Diagnostics-Performance 單次觀察；不是現況。",
        ["sc.swap"] = "換零件對照（SC-006）：兩份快照差異計數；事實變不等於換零件。",
        ["bl.life"] = "壽命預估（BL-003）：磨損事實線性外推；0% 不是無限，估計不是預言。",
        ["mu.drm.summary"] = "DRM 就緒（MU-003）：PlayReady 登錄存在性；不測播放、不讀授權或金鑰。",
        ["mu.spatial.summary"] = "空間音訊（MU-006）：MMDevices 端點登錄宣告；不開裝置、不測空間效果。",
        ["eg.ci"] = "此入口缺 CI 狀態提供者為 NotSupported；保留鍵不代表工作流已掃描或硬體測試排除已驗證。",
        ["eg.prtemplate"] = "此入口缺 PR／issue 模板提供者為 NotSupported；保留鍵不代表模板存在或內容已檢查。",
        ["eg.perfregress"] = "此入口缺效能回歸提供者為 NotSupported；保留鍵不代表啟動基線、容差或執行結果已量測。",
        ["eg.docslinks"] = "此入口缺文件連結提供者為 NotSupported；保留鍵不代表連結已掃描或零斷鏈。",
        ["eg.security"] = "此入口缺 SECURITY 流程提供者為 NotSupported；保留鍵不代表披露流程已核實或通報已處理。",
        ["eg.pagenav"] = "此入口缺逐頁文件提供者為 NotSupported；保留鍵不代表頁面／截圖已盤點或同步。",
        ["eg.arm64"] = "此入口缺 ARM64 路徑提供者為 NotSupported；保留鍵不代表該平台已建置或驗證。",
        ["eg.winbranch"] = "此入口缺 Windows 分支提供者為 NotSupported；保留鍵不代表相依 API 或降級路徑已盤點。",
        ["eg.fuzz"] = "此入口缺 fuzz 提供者為 NotSupported；保留鍵不代表 harness 已執行或格式無缺陷。",
        ["eg.realcorpus"] = "此入口缺語料提供者為 NotSupported；保留鍵不代表 fixtures 已盤點或遮蔽已驗證。",
        ["eg.coverage"] = "此入口缺覆蓋率提供者為 NotSupported；保留鍵不代表行覆蓋率已量測或達到基線。",
        ["eg.keydocs"] = "此入口缺鍵 API 文件提供者為 NotSupported；保留鍵不代表文件已生成或與目錄一致。",
        ["eg.snapshot.matrix"] = "此入口缺快照矩陣提供者為 NotSupported；保留鍵不代表版本組合已執行互讀。",
        ["eg.selftel"] = "實際來源僅回報行程內遙測開關及本機數字／時間儲存範圍；不涵蓋圖表、樣本數或掃描結果驗證。",
        ["st.ctrl.tree"] = "預設缺控制器模式及磁碟歸屬提供者為 NotSupported；明確空集合才是零列，未知模式不能證明磁碟歸屬。",
        ["st.bridge.summary"] = "預設缺裝置及橋接知識表提供者為 NotSupported；未收錄不能用相近型號猜測。",
        ["st.ss.summary"] = "NetworkSystemInventory 實際查詢 Storage WMI，StorageDeep 同鍵則需注入提供者且預設 NotSupported；coverage 重複鍵未仲裁，明確零池才可 N/A。",
        ["st.fw.known"] = "PlatformDeepDive 與 StorageDeep 各有同名生產者且預設缺比對提供者；前者需 SSD 身份／韌體表，後者需表及磁碟輸入。同名輸出仲裁未解，日期標籤也不證明來源新鮮。",
        ["st.xcheck.summary"] = "OperationsInventory 實際對比 Win32_DiskDrive／MSFT_PhysicalDisk 容量多重集，StorageDeep 同鍵另需注入提供者且預設 NotSupported；coverage 重複鍵未仲裁兩路輸出。",
        ["st.daily_write_gib"] = "StorageDeep 每日寫入量估計（GiB/日）：同碟寫入量除以通電天數；缺容量不計算 DWPD，通電日不是日曆日。",
        ["st.dwpd"] = "PlatformDeepDive 的提供者估計 DWPD；本接縫未提供同碟容量與期間分母，無法獨立重算，不作壽命保證。",
        ["bl.temp.forecast"] = "溫度外推（BL-002）：Theil–Sen 穩健斜率加信賴區間；估計非預言，區間比中點重要。",
        ["bl.season.summary"] = "季節模式（BL-005）：日夜均值粗粒度代理；未達兩週門檻不宣稱季節。",
        ["bl.boot.summary"] = "開機基線（BL-008）：本機多次開機的自基線；不是廠商標稱值，單次快慢都可能是更新。",
        ["bl.ci.summary"] = "預測不確定性（BL-011）：本批衍生值與區間覆蓋計數；不確定性與數字一起交付。",
        ["bl.quality"] = "資料品質聲明（BL-012）：具名列出樣本缺口；不給分數，讓人自己判斷哪條預測能用。",
        ["bl.corr.summary"] = "相關性探索（BL-006）：平滑後相關強度為判準；觀察不是因果，兩條單調序列相關係數趨近 ±1。",
        ["bl.pattern"] = "負載模式分類（BL-009）：穩健分群結果；推測級聲明，不對每一群貼用途標籤。",
        ["dl.dll.summary"] = "逐行程 DLL（DL-006）：L2 聚合視角，未同意則 NotApplicable；只列計數與判定，不列路徑。",
        ["dl.leak.summary"] = "句柄哨兵（DL-007）：本行程 handle 斜率加區間；訊號不是判決，單調上升可能只是載入快取。",
        ["sa.ads.deep"] = "替代資料流掃描（SA-011）：只掃系統目錄可執行檔；未檢查不等於乾淨。",
        ["sa.uninst.deep"] = "已安裝程式簽章（SA-012）：解除安裝清單的簽章計數；未通過不是惡意判決。",
        ["sa.logon.deep"] = "登入歷史聚合（SA-015）：只到聚合層級；不列使用者名稱、來源位址或時間點。",
        ["sa.svcbin.deep"] = "服務二進位 ACL（SA-017）：可寫＝劫持面非已劫持；不列服務名稱或路徑。",
        ["sa.path.deep"] = "PATH 可寫性（SA-018）：防禦視角唯讀；可寫目錄也可能是刻意設計。",
        ["sa.sddl.deep"] = "服務 SDDL 權限（SA-020）：權限事實非漏洞判決；兩組計數並列，判斷留給使用者。",
        ["ac.pwres.summary"] = "電源資源 _PRx（AC-004）：只到存在性與計數；內容在 AML 位元碼裡，無評估層即不宣稱。",
        ["ac.dsm.summary"] = "_DSM GUID（AC-005）：只列 GUID 與計數；GUID 語意須對規格書，本項不代查不猜用途。",
        ["ac.bgrt.deep"] = "BGRT 開機 logo（AC-011）：表本身的存在與欄位；有表不等於開機畫面會顯示。",
        ["ac.spcr.deep"] = "SPCR 序列主控台（AC-012）：配置事實；不開啟任何序列埠、不送字元。",
        ["ac.dbg2.deep"] = "DBG2 除錯埠（AC-013）：埠存在性；不開啟、不寫入、不探測除錯埠。",
        ["ac.tables.deep"] = "ACPI 表匯總（AC-018）：版本與校驗和分布；逐表列舉在既有那條路上，不重複列。",
        ["vr.sankey"] = "桑基資料流圖（VR-001）：節點與邊的形狀；條寬只是比例，不判斷分配好壞。",
        ["vr.heatmap2d"] = "時間×感測器熱力圖（VR-002）：有值格數與覆蓋率並列；缺格在圖上必須是缺口。",
        ["vr.tree"] = "拓撲樹狀圖（VR-003）：樹的深度與可折疊數；3D 明文不做，只做 2D 可折疊樹。",
        ["ds.cert.update"] = "憑證自動更新（DS-006）：設定狀態非結果；設定對了不保證更新成功。",
        ["ds.selfsigned.list"] = "自簽憑證清單（DS-007）：只列數量與存放區分布；不列主體名稱（常含機器或使用者名）。",
        ["ds.sac.deep"] = "Smart App Control（DS-010）：關閉／強制／評估中三態分明；評估中不是已啟用。",
        ["ds.devpol.deep"] = "裝置安裝限制政策（DS-011）：只陳述政策設定；政策存在不等於安全或不安全。",
        ["ds.dashboard"] = "資料安全摘要（DS-012）：聚合訊號不是分數；故意不產出分數，只指路。",
        ["sc.verifycheck.summary"] = "二手驗機精靈（SC-001）：聚合既有規則；不修復不優化，缺來源顯示為灰不是綠。",
        ["sc.verdict.summary"] = "該不該修摘要（SC-002）：聚合既有 Warning／Critical；不給分數、不下正品翻新結論。",
        ["sc.slow.summary"] = "效能為什麼慢（SC-003）：各環節量測值並列；排除法不是因果鏈，不宣稱元凶。",
        ["sc.pcurve.summary"] = "供電穩嗎（SC-010）：電壓波動與斜率；觀察不是預測，5% 已近量測精度邊緣。",
        ["sv.cluster.state"] = "容錯移轉叢集（SV-010）：登錄 Services\\ClusSvc 單一來源；只陳述節點身分與起動型態，**不列叢集名稱、節點清單或仲裁設定**。",
        ["sv.core"] = "Server Core 判定（SV-011）：InstallationType 登錄值單一來源；OS SKU 就是它自己。",
        ["sv.summary"] = "伺服器合規摘要（SV-014）：本組角色事實的可用性聚合；分母不含自己，不再疊規則。",
        ["sv.roles.services"] = "角色服務實際狀態（SV-013）：固定角色清單比對 SCM 狀態；清單是政策不是第二個來源。",
        ["sv.licensing"] = "授權與啟用（SV-012）：SoftwareLicensingProduct 單一來源；<b>刻意不讀產品金鑰</b>（L3 禁項）。",
        ["sv.shares"] = "檔案／列印共用（SV-006／SV-007）：Win32_Share 單一來源；只列共用名稱、不披露本機路徑。",
        ["sv.hyperv.switches"] = "Hyper-V 虛擬交換器（SV-009）：Msvm_VirtualEthernetSwitch 單一來源；零個是值、角色不在是不適用。",
        ["sv.dns.zones"] = "DNS 區域（SV-004）：DNS Server 登錄單一來源；只讀區域名稱，不讀區域資料或 AD 內容。",
        ["sv.iis.apppools"] = "IIS 應用程式池（SV-002）：applicationHost.config 定義值單一來源；設定檔不記載執行期狀態。",
        ["sv.adds"] = "AD DS 狀態（SV-003）：NTDS\\Parameters 單一來源；只陳述是不是 DC 與功能層級，不列帳號、站台或複寫夥伴。",
        ["sv.dhcp"] = "DHCP 伺服器（SV-005）：DHCPServer\\Configuration 單一來源；只讀授權範圍數與繫結介面數，不列配發紀錄。",
        ["sv.rds"] = "遠端桌面服務（SV-008）：RDMS／TermService 登錄單一來源；授權子角色只陳述存在（金鑰屬 L3 禁項），工作階段只報數量。",
        ["nw.eee.caps"] = "EEE 節能乙太網路（NW-014）：網卡驅動的 EEE／節能登錄值單一來源；驅動沒開欄位是不適用，不是 0 筆。",
        ["st.fs.volumes"] = "檔案系統卷冊盤點（ST-006）：Win32_Volume 單一來源；只報各檔案系統的容量分布，不列磁碟機代號與卷標。",
        ["st.fs.refs"] = "ReFS 完整性串流（ST-006）：組態計數單一來源；沒有 ReFS 卷是不適用不是 0，NTFS 沒有 Integrity Streams 這個機制。",
        ["st.fs.vss"] = "VSS 儲存空間（ST-006）：Win32_ShadowStorage 單一來源；只列空間與關聯數，不列陰影建立時間與來源機器名。",
        ["sa.bl.recovery"] = "BitLocker 復原金鑰輪廓（SA-016）：保護器型別計數單一來源；**金鑰值永不讀取、輸出、落地**（查詢欄位不含 NumericalPassword）。",
        ["st.iscsi.sessions"] = "iSCSI 工作階段（ST-020）：MSFT_iSCSISession 單一來源；未連線是 0 條不是不適用，**不列目標位址與 IQN**。",
        ["st.iscsi.paths"] = "iSCSI 多路徑（ST-020）：MSFT_Disk BusType=10 的路徑計數；單路徑不是缺點，不判斷哪條路徑好。",
        ["dv.vm.count"] = "虛擬機數量（DV-006）：Msvm_ComputerSystem 單一來源；零台是誠實空清單，**不列 VM 名稱**（名稱常含專案或客戶代號）。",
        ["dv.vm.inventory"] = "虛擬機資源配置（DV-006）：配置值不是使用量；超額配置是刻意的管理決策，本項不判斷合理性。",
        ["ac.cpc.summary"] = "CPPC 能力輪廓（AC-002）：CPUID／事件／登錄三個 OS 層來源；**刻意不解碼 AML 的 _CPC 物件**——解不出來卻有值比誠實說沒有更糟。",
        ["gp.present.summary"] = "幀呈現觀測（GP-003）：呈現鏈路 liveness 三態單一來源；**「沒看到」不等於「沒有畫面」**，呈現模式不解析就不顯示。",
        ["gp.present.count"] = "逐行程呈現計數（GP-003）：以 pid 與匿名序號表示，**不列行程名稱**；事件數不是幀數保證，不當 FPS 用。",
        ["gp.pollrate"] = "滑鼠報告到達率（GP-004）：由滑鼠檢測視窗明確啟動 Raw Input 取樣，依裝置分組；未取樣或無輸入為 Unknown，不是 0 Hz 或沒有滑鼠。保留取樣窗，接收端頻率不代表實體 USB 輪詢率。",
        ["uf.retry."] = "更新失敗重試鏈（UF-002）：wu.history 的聚合視角；重試不等於失敗，門檻看失敗次數不是嘗試次數。",
        ["mu.drm.components"] = "DRM 元件盤點（MU-003）：固定候選機碼清單的存在性與版本；元件存在不等於可播，不讀授權、金鑰或內容識別碼。",
        ["mu.spatial.formats"] = "空間音訊格式（MU-006）：格式註冊名稱清單；支援格式與目前使用中是兩件事，格式名不在地化。",
        ["uv.cdat"] = "CDAT 結構表（UV-005）：只到版本與條目數，**不逐條解讀**——規範版本與條目語意是外部規格，沒對準出處就不出值。",
        ["uv.usb.trim"] = "USB 隨身碟 TRIM（UV-009）：裝置宣告不等於執行；沒插隨身碟是不適用不是 0。",
        ["sv.file.shares"] = "檔案共用視角（SV-006）：路徑只歸類不揭露、ACL 只報廣度不列帳號；共用存在不等於網路可及。",
        ["sv.print.queues"] = "列印服務視角（SV-007）：實體與虛擬印表機分開計數——佇列存在不等於有裝置。",
        ["sg.usbslow"] = "USB 為什麼慢（SG-008）：複用 UsbLinkDecoder.Judge 的判讀；分清楚是線材還是埠（處置不同），空清單不講成正常。",
        ["sg.audio"] = "聲音為什麼斷（SG-010）：只並列 APO／端點／預設三個面向，不斷言元凶——排除法的起點。",
        ["fw.fpdt.post"] = "FPDT 開機階段（FW-024）：版面出處 ACPI 5.2.24＋Linux fpdt.h；表缺席是不適用不是 0 秒，時間軸回捲不回 0。",
        ["ng.checklist"] = "自訂檢查清單（NG-002）：使用者資產，逐行驗證並帶行號；不做靜默部分成功，認不得的鍵名不算錯，只驗證不執行。",
        ["zr.compliance."] = "裝置合規基線（ZR-004）：使用者提供的存在性清單（知識包表）；**缺資料不能偽裝成通過**，Present 亦不代表符合，缺比較條件及期望值回報 NotSupported；快照日期必印，不列條目文字。",
        ["ag.service"] = "背景服務模式（AG-005）：能力盤點與成本量級；**不建立服務、不註冊排程**——回答「如果要，缺什麼」，「可以做」與「正在做」是兩件事。",
        ["xt.rest"] = "REST 範例集（XT-003）：**明文不做**——出一份可用的範例等於提供連未承諾端點的程式碼；替代路徑為 CLI --json 與檔案交換。",
        ["po.svcboot."] = "服務就緒時間線（PO-005）：相對開機的秒數；**時間是事實、原因不是**，不評級不裁決慢，不列服務名稱。",
        ["tu.jitter"] = "本機抖動量測（TU-008）：與 ms.ping 同一套 opt-in 白名單；未指定目標＝不出網也不是 0 ms；樣本數與抖動定義都寫明。",


            // ── ULTIMATE-1000 階段一（2026-10-16，P1-001–P1-050）：架構層的自我申報 ──
            // 這一族的共同性質是「來源就是它自己」：骨架申報自己的順序與還原、
            // 來源層申報自己的可用性與優先序、六態申報自己的分布、出處申報自己的覆蓋面。
            // 對帳的前提是有兩個獨立來源；這些鍵沒有第二個來源，能對的是「紀錄與實際是否一致」，
            // 那寫在各自的單元測試裡。豁免不是免檢——每一條都寫明為什麼無法交叉。
            ["scan."] = "掃描骨架的自我申報（順序、逾時、還原、中斷保留）。來源就是骨架自己——它沒有第二個來源可以對，能對的是「骨架的紀錄與實際執行的步驟是否一致」，那在單元測試裡。",
            ["src."] = "來源接縫的自我申報（可用性、註冊數、裁決鏈、能力矩陣）。來源清單就是本機事實，沒有第二份清單可對；裁決鏈的「哪一段被用了」正是對帳結果本身。",
            ["state."] = "六態的分布與格的陳述。這是全部事實的統計量，不是某一項事實——拿它去對帳等於自己對自己交叉（刻意無遞迴），與 ng.report 同一類。",
            ["fact.readerror.reason"] = "讀取失敗原因的彙總：來源就是那些失敗的事實本身，自己對自己交叉沒有意義。",
            ["fact.why_unreadable"] = "不可用原因的查詢結果：同上，它是查詢介面而不是受查的事實。",
            ["fact.provenance"] = "值與出處的對應稽核結果：它檢查的就是「有沒有出處」，再拿它去跟另一個來源對帳會變成無限後退。",
            ["fact.sensitivity"] = "敏感度分級的統計量：分級依據是鍵名與 Sensitive 標記，單一來源。",
            ["spec."] = "規格引用的覆蓋面申報（條數、解析度、覆蓋、版本）。來源是本專案自己的 SpecRef 登錄，沒有第二份登錄可對；能對的是「引用內容與外部規格是否相符」，那需要人工查規格。",
            ["kp."] = "知識包的自我申報（版次、雜湊、快照、更新通道、換包審計、未收錄）。雜湊的驗證在載入時就做了（不符即整包拒收），不需要另立對帳規則。",
            ["mc.cve"] = "微碼 CVE 對照：來源是離線知識包，本機端只有一個微碼修訂版，沒有第二條路徑。「查不到」已如實標示為 NotSupported，不是靠對帳發現的。",
            ["secure.dbx"] = "撤銷清單版本：本機只有一份 dbx，比對對象是知識包裡的已知最新值——那個比對已經寫在這把鍵的值裡，不另立規則。",
            ["psu.model"] = "電源型號對照：型號來自 SMBIOS／WMI 單一來源，容量來自知識包，兩者一個是本機讀值一個是查表，不是兩個獨立來源的交叉。",
            ["net.oui"] = "OUI 廠商對照的查詢統計：來源是離線知識表（IEEE 登記的知名前綴子集），單一來源，沒有第二條路徑可交叉。",
            ["pci.id"] = "PCI 名稱對照的逐段出處統計（手工表／登錄檔／未收錄）：兩層都取自同一份離線語料（手工表與 pci.ids 快照），沒有第二條路徑可以交叉——分層是為了標明擔保強度，不是為了互證。",
            ["egress."] = "出網許可清單與觸發紀錄：來源就是政策宣告本身與本程式的行為紀錄，沒有第二個來源。這一項的驗證方式是「清單為空」，不是交叉對帳。",
            ["export.mask"] = "匯出遮蔽的統計量：依敏感度政策計算，單一來源。",
            ["export.release"] = "L2 解除紀錄：來源是使用者的選擇，沒有第二個來源可對。",
            ["export.provenance"] = "匯出出處的統計量：來源是匯出動作本身，自己對自己交叉沒有意義。",
            ["off.mount.kind"] = "離線來源掛載的彙總：來源是掛載動作本身，單一來源。",
            ["file.input.zero_egress"] = "供檔零出網的宣告：來源是供檔路徑的行為紀錄，沒有出網就不會有第二個來源可對——這一項的驗證是「有沒有出網嘗試」。",



            // ── ULTIMATE-1000 階段一後半（2026-10-16，P1-051–P1-105）：韌性、發佈與自我申報 ──
            // 與前一批同一個判斷：這一族的來源就是它自己——韌性申報自己的重試與斷路器、
            // 發佈申報自己的建置與基線、文件對帳申報自己的數字。對帳的前提是有兩個獨立來源。
            ["key.evolution"] = "鍵的演進申報（版號與增刪）：來源是目錄本身的版本紀錄，單一來源。",
            ["diag.count"] = "診斷紀錄計數：來源是本程式的診斷機制自己，自己對自己交叉沒有意義。",
            ["degrade.mode"] = "降級模式申報：來源是各功能的模式宣告，不是量測值。",
            ["build."] = "建置與發佈形態（單檔、可重現、驗證）：來源是建置產物本身；可重現性的驗證方式是「兩次建置比對」，不是跨來源對帳。",
            ["release.verify"] = "發佈驗證：來源是發佈資產的雜湊與驗證腳本，單一來源。",
            ["tests.baseline"] = "測試基線：來源是測試執行結果；它與徽章的關係是同一份數字的兩種呈現。",
            ["license.notices"] = "授權與第三方聲明：來源是本專案自己的宣告，沒有第二份清單可對。",
            ["cert.plan"] = "認證計畫：來源是認證項目的狀態宣告，不是量測值。",
            ["limits.public"] = "公開限制清單：來源是本專案自己的限制聲明——它不是量測，是承諾的邊界。",
            ["contrib.guide"] = "貢獻者指南：文件內容不是機器事實，沒有第二個來源可以交叉——"
                              + "它的正確性由「照著做能不能跑起來」驗證，那要人工執行。",
            ["doc.reconcile"] = "文件數字對帳：來源是文件與程式兩邊的對照結果，已是第三者對照，不再疊規則。",
            ["scan.failures"] = "掃描失敗總表：輸入是全部步驟的成敗分布，自己對自己交叉沒有意義（同 ng.report）。",
            ["fact.error.reason"] = "失敗原因彙總：來源就是那些失敗的事實本身，同 fact.readerror.reason。",
            ["src.circuit"] = "來源斷路器狀態：來源是本程式的保護機制自己，單一來源。",
            ["src.retry"] = "重試統計：來源是掃描骨架的重試紀錄，單一來源。",
            ["coverage.gap"] = "覆蓋缺口清單：來源就是覆蓋申報的分母運算結果，自己對自己沒有意義。",
        };

    /// <summary>一個鍵的覆蓋狀態。</summary>
    public enum Coverage
    {
        /// <summary>至少一條對帳規則把它列為輸入。</summary>
        Covered,
        /// <summary>明文豁免（附理由）。</summary>
        Exempt,
        /// <summary>沒被規則碰到、也沒豁免。</summary>
        Uncovered,
    }

    /// <summary>覆蓋申報的整體結果。</summary>
    /// <param name="Total">掃到的事實鍵總數。</param>
    /// <param name="Covered">已覆蓋數。</param>
    /// <param name="Exempt">明文豁免數。</param>
    /// <param name="Uncovered">未覆蓋數。</param>
    /// <param name="UncoveredKeys">未覆蓋的鍵（排序後，供人核對）。</param>
    /// <param name="RuleCount">對帳規則條數。</param>
    /// <param name="RuleInputCount">規則引用的相異鍵數。</param>
    public readonly record struct Summary(
        int Total, int Covered, int Exempt, int Uncovered,
        IReadOnlyList<string> UncoveredKeys, int RuleCount, int RuleInputCount)
    {
        /// <summary>已申報（覆蓋＋豁免）的比例。未覆蓋的不算失敗，但這個數字應該被看見。</summary>
        public double DeclaredRatio => Total > 0 ? (Covered + Exempt) / (double)Total : 0;

        /// <summary>一句話申報。措辭刻意不說「通過」——未覆蓋不是錯誤。</summary>
        public string Headline =>
            $"事實鍵 {Total} 個：{Covered} 個有規則考慮、{Exempt} 個明文豁免、{Uncovered} 個尚未被任何規則碰到"
            + $"（{RuleCount} 條規則共引用 {RuleInputCount} 個鍵）。";
    }

    /// <summary>判斷一個鍵的覆蓋狀態。</summary>
    [SpecRef("本程式的對帳覆蓋約定（非外部規格）：事實鍵有規則考慮＝Covered、明文豁免＝Exempt（見 Exemptions）、其餘＝Uncovered。覆蓋率不設門檻——強制全覆蓋會逼出湊數的規則，那比誠實申報一個數字更糟。")]
    public static Coverage Classify(string key, IReadOnlyCollection<string> ruleInputs)
    {
        if (ruleInputs.Contains(key)) return Coverage.Covered;
        foreach (string prefix in Exemptions.Keys)
            if (key.StartsWith(prefix, StringComparison.Ordinal)) return Coverage.Exempt;
        return Coverage.Uncovered;
    }

    /// <summary>產生申報。</summary>
    [SpecRef("同上：彙總事實鍵的對帳覆蓋狀態，並列出未覆蓋的鍵供人核對。")]
    public static Summary Report(
        IReadOnlyCollection<string> factKeys,
        IReadOnlyList<(string Id, IReadOnlyList<string> Inputs)> rules)
    {
        var ruleInputs = rules.SelectMany(r => r.Inputs).ToHashSet(StringComparer.Ordinal);
        int covered = 0, exempt = 0;
        var uncovered = new List<string>();
        foreach (string key in factKeys)
        {
            switch (Classify(key, ruleInputs))
            {
                case Coverage.Covered: covered++; break;
                case Coverage.Exempt: exempt++; break;
                default: uncovered.Add(key); break;
            }
        }
        uncovered.Sort(StringComparer.Ordinal);
        return new Summary(factKeys.Count, covered, exempt, uncovered.Count, uncovered,
                           rules.Count, ruleInputs.Count);
    }

    /// <summary>
    /// 每一條豁免都要有理由，且理由不得是「不知道」「待補」這類佔位。
    /// </summary>
    [SpecRef("同上：豁免的品質約定——沒有理由的豁免等於沒豁免。")]
    public static IReadOnlyList<string> ExemptionsWithoutReasons()
        => Exemptions.Where(kv => string.IsNullOrWhiteSpace(kv.Value)
                               || kv.Value.Length < 20
                               || kv.Value.Contains("待補", StringComparison.Ordinal)
                               || kv.Value.Contains("TODO", StringComparison.OrdinalIgnoreCase))
                     .Select(kv => kv.Key).ToList();
}

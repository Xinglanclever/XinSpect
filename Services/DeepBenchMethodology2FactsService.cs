using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Security;
using System.Xml;
using System.Xml.Linq;

namespace XinSpect;

/// <summary>
/// 深測方法學第二批與攻擊面收口（Vol2 第 400–409 項）：MS-007 網路目標延遲（<c>ms.ping</c>，opt-in 白名單）、
/// MS-008 Benchmark 漂移（<c>ms.benchdrift</c>）、MS-013 GPU FP16/int8 冒煙（<c>ms.gpu.fp16</c>，明示支援狀態）、
/// MS-014 多風扇分區階躍（<c>ms.fanzones</c>）、MS-016 USB 吞吐（<c>ms.usbps</c>，同意閘門）、
/// MS-003 開機階段計時（<c>ms.boot.all</c>，Event 100 主路徑與登入後兩段）、SE-001 攻擊面匯總（<c>se.surface</c>）、
/// SE-003 SMB 共用權限（<c>se.share</c>）、SE-012 安全基線報告（<c>se.baseline</c>）、SE-014 安全摘要分級（<c>se.grade</c>）。
/// </summary>
/// <remarks>
/// <para>
/// <b>紅線：</b>① MS-007 是<b>唯一出網</b>的項——必須使用者明確指定目標（白名單模式），未注入＝絕不出網；
/// ② MS-013 缺採集器或樣本不能證明無卡，採集器可明確回報不支援；
/// ③ MS-016 是寫入操作（複製測）走<b>同意閘門</b>；④ 匯總／分級類<b>不下安全判決</b>；
/// ⑤ 基準表快照日期必印、查無不代填；⑥ 不列共用名稱、IP 或路徑。
/// </para>
/// </remarks>
public static class DeepBenchMethodology2FactsService
{
    private const string CatMs = "深測方法學";
    private const string CatSe = "安全審計";

    public const string PingKey = "ms.ping";
    public const string BenchDriftKey = "ms.benchdrift";
    public const string GpuFp16Key = "ms.gpu.fp16";
    public const string FanZonesKey = "ms.fanzones";
    public const string UsbThroughputKey = "ms.usbps";
    public const string BootAllPhasesKey = "ms.boot.all";
    public const string SurfaceKey = "se.surface";
    public const string ShareKey = "se.share";
    public const string BaselineKey = "se.baseline";
    public const string GradeKey = "se.grade";

    // ──────────────────────────── 探針接縫 ────────────────────────────

    /// <summary>（目標主機別名, 中位往返 ms）——目標只在使用者明確指定後才有。</summary>
    public delegate (string Target, double MedianMs, double JitterMs)? PingProbe();
    /// <summary>可比較的基準及目前結果所算漂移；Runs 是至少包含基準與目前結果的執行數。</summary>
    public delegate (double DriftPercent, int Runs)? BenchDriftProbe();
    /// <summary>（FP16 GFLOPs, INT8 TOPS, 是否支援）。缺樣本回 null；確認不支援回 Supported=false。</summary>
    public delegate (double Fp16, double Int8, bool Supported)? GpuFp16Probe();
    public delegate IReadOnlyList<(string Zone, double RpmDelta)>? FanZonesProbe();
    public delegate (double ReadMBps, double WriteMBps, bool Consented)? UsbThroughputProbe();
    /// <summary>同次開機、互不重疊且可相加的階段；不可把總時長與子階段一起加總。</summary>
    public delegate IReadOnlyList<(string Phase, double Ms)>? BootAllProbe();
    /// <summary>（紅, 黃, 灰）——攻擊面聚合結果。</summary>
    public delegate (int Red, int Yellow, int Grey)? SurfaceProbe();
    public delegate (int Shares, int WithWeakAcl)? ShareProbe();
    /// <summary>（對照項, 快照日期字串）——離線基線表。</summary>
    public delegate (int Checks, string SnapshotDate)? BaselineProbe();
    public delegate (int Red, int Yellow, int Grey, string Grade)? GradeProbe();

    public static IReadOnlyList<HardwareFact> Collect(DateTimeOffset at,
        PingProbe? ping = null, BenchDriftProbe? benchDrift = null, GpuFp16Probe? gpuFp16 = null,
        FanZonesProbe? fanZones = null, UsbThroughputProbe? usbThroughput = null, BootAllProbe? bootAll = null,
        SurfaceProbe? surface = null, ShareProbe? share = null, BaselineProbe? baseline = null, GradeProbe? grade = null)
        =>
        [
            PingFact(at, ping), BenchDriftFact(at, benchDrift), GpuFp16Fact(at, gpuFp16),
            FanZonesFact(at, fanZones), UsbThroughputFact(at, usbThroughput), BootAllPhasesFact(at, bootAll),
            SurfaceFact(at, surface), ShareFact(at, share), BaselineFact(at, baseline), GradeFact(at, grade),
        ];

    // ── MS-007 網路目標延遲（opt-in 白名單，唯一出網）──────────────────

    public static HardwareFact PingFact(DateTimeOffset at, PingProbe? probe = null)
    {
        if (probe is null)
            return Missing(at, PingKey, CatMs, "網路目標延遲", "未接入 opt-in 目標延遲採集器；未指定＝絕不出網");
        (string Target, double MedianMs, double JitterMs)? s;
        try { s = probe(); }
        catch (Exception ex) { return Failed(at, PingKey, CatMs, "網路目標延遲", ex); }

        if (s is null)
            return new HardwareFact(PingKey, CatMs, "網路目標延遲", HardwareSnapshotService.UnknownStatusValue, "", "—",
                FactTrustLevel.Unknown, false, at, null, FactAvailability.Unknown,
                "採集器未提供目標延遲樣本；需使用者明確指定目標——未指定＝絕不出網");

        var (target, median, jitter) = s.Value;
        if (string.IsNullOrWhiteSpace(target) || !Nonnegative(median) || !Nonnegative(jitter))
            return Invalid(at, PingKey, CatMs, "網路目標延遲");
        return new HardwareFact(PingKey, CatMs, "網路目標延遲",
            $"目標「{target}」→ 中位 {median:0.#} ms、抖動 {jitter:0.#} ms。" +
            "<b>使用者指定才出網</b>：目標由使用者輸入（白名單），" +
            "不自動掃描、不預設目標；延遲受路徑與對端影響，不是本機效能。",
            "ms", "使用者指定的目標（opt-in 出網）", FactTrustLevel.Measured, false, at, median);
    }

    // ── MS-008 Benchmark 漂移 ──────────────────────────────────────────

    public static HardwareFact BenchDriftFact(DateTimeOffset at, BenchDriftProbe? probe = null)
    {
        if (probe is null)
            return Missing(at, BenchDriftKey, CatMs, "Benchmark 漂移",
                "未接入同一測項、單位與環境可比較的歷史基準採集器；不自動執行 benchmark");
        (double DriftPercent, int Runs)? s;
        try { s = probe(); }
        catch (Exception ex) { return Failed(at, BenchDriftKey, CatMs, "Benchmark 漂移", ex); }

        if (s is null)
            return Unavailable(at, BenchDriftKey, CatMs, "Benchmark 漂移", FactAvailability.Unknown,
                "沒有可比較的基準結果——讀不到就是不猜");

        var (drift, runs) = s.Value;
        if (!double.IsFinite(drift) || runs < 2)
            return Invalid(at, BenchDriftKey, CatMs, "Benchmark 漂移");
        return new HardwareFact(BenchDriftKey, CatMs, "Benchmark 漂移",
            $"相對基準漂移 {drift:+0.#;-0.#;0}%（{runs} 次執行）。" +
            "<b>漂移可能是環境問題</b>：熱節流、背景負載、電源計畫或驅動均可能影響結果，" +
            "單憑漂移不能判定是不是硬體退化——需核對同一測項、單位、設定、溫度與負載。",
            "%", "DeepBench 哨兵（唯讀）", FactTrustLevel.Derived, false, at, drift);
    }

    // ── MS-013 GPU FP16/int8 冒煙（無卡雙軌契約）──────────────────────

    public static HardwareFact GpuFp16Fact(DateTimeOffset at, GpuFp16Probe? probe = null)
    {
        if (probe is null)
            return Missing(at, GpuFp16Key, CatMs, "GPU FP16/int8 冒煙", "未接入 FP16/int8 採集器；未執行 GPU 工作負載，不推定本機無 GPU");
        (double Fp16, double Int8, bool Supported)? s;
        try { s = probe(); }
        catch (Exception ex) { return Failed(at, GpuFp16Key, CatMs, "GPU FP16/int8 冒煙", ex); }

        if (s is null)
            return new HardwareFact(GpuFp16Key, CatMs, "GPU FP16/int8 冒煙", HardwareSnapshotService.UnknownStatusValue, "", "DeepBench D3D（唯讀）",
                FactTrustLevel.Unknown, false, at, null, FactAvailability.Unknown,
                "採集器未提供 GPU FP16/int8 樣本；缺樣本不能證明無 GPU");

        var (fp16, int8, supported) = s.Value;
        if (!supported)
            return new HardwareFact(GpuFp16Key, CatMs, "GPU FP16/int8 冒煙", "", "", "DeepBench D3D（唯讀）",
                FactTrustLevel.Unknown, false, at, null, FactAvailability.NotSupported,
                "GPU 未提供 FP16/int8 擴充運算——不支援是環境事實，不是錯誤");
        if (!Nonnegative(fp16) || !Nonnegative(int8))
            return Invalid(at, GpuFp16Key, CatMs, "GPU FP16/int8 冒煙");

        return new HardwareFact(GpuFp16Key, CatMs, "GPU FP16/int8 冒煙",
            $"FP16 {fp16:0.#} GFLOPs、INT8 {int8:0.#} TOPS。" +
            "採集器回報支援與量測；這是<b>冒煙測試</b>（能不能跑）不是效能排名，" +
            "驅動與時脈會影響數值。",
            "GFLOPs", "DeepBench D3D 冒煙（唯讀）", FactTrustLevel.Measured, false, at, fp16);
    }

    // ── MS-014 多風扇分區階躍 ──────────────────────────────────────────

    public static HardwareFact FanZonesFact(DateTimeOffset at, FanZonesProbe? probe = null)
    {
        if (probe is null)
            return Missing(at, FanZonesKey, CatMs, "多風扇分區階躍", "未接入同步風扇記錄採集器；不自動調整風扇或執行負載");
        IReadOnlyList<(string Zone, double RpmDelta)>? zones;
        try { zones = probe(); }
        catch (Exception ex) { return Failed(at, FanZonesKey, CatMs, "多風扇分區階躍", ex); }

        if (zones is null || zones.Count == 0)
            return Unavailable(at, FanZonesKey, CatMs, "多風扇分區階躍", FactAvailability.Unknown,
                "沒有分區風扇的同步記錄——不從缺樣本推論分區");
        if (zones.Any(z => string.IsNullOrWhiteSpace(z.Zone) || !double.IsFinite(z.RpmDelta)))
            return Invalid(at, FanZonesKey, CatMs, "多風扇分區階躍");

        double maxDelta = zones.Max(z => Math.Abs(z.RpmDelta));
        return new HardwareFact(FanZonesKey, CatMs, "多風扇分區階躍",
            $"分區 {zones.Count} 個、最大轉速變化 {maxDelta:0} RPM。" +
            "<b>分區對應未知聲明</b>：每個風扇接頭對應哪個發熱區（CPU／GPU／機殼）由主機板設計決定，" +
            "本工具<b>無法確認對應</b>——只記錄同步變化，不宣稱「這個風扇就是 CPU 的」。",
            "RPM", "同步風扇記錄（唯讀）", FactTrustLevel.Measured, false, at, maxDelta);
    }

    // ── MS-016 USB 吞吐（同意閘門）────────────────────────────────────

    public static HardwareFact UsbThroughputFact(DateTimeOffset at, UsbThroughputProbe? probe = null)
    {
        if (probe is null)
            return Missing(at, UsbThroughputKey, CatMs, "USB 吞吐量測", "未接入需同意的 USB 採集器；不自動寫入裝置");
        (double ReadMBps, double WriteMBps, bool Consented)? s;
        try { s = probe(); }
        catch (Exception ex) { return Failed(at, UsbThroughputKey, CatMs, "USB 吞吐量測", ex); }

        if (s is null)
            return Unavailable(at, UsbThroughputKey, CatMs, "USB 吞吐量測", FactAvailability.Unknown, "採集器未提供 USB 吞吐樣本");
        if (!s.Value.Consented)
            return new HardwareFact(UsbThroughputKey, CatMs, "USB 吞吐量測", "", "", "—",
                FactTrustLevel.Unknown, false, at, null, FactAvailability.NotApplicable,
                "複製測是寫入操作——需同意閘門（FakeCapacity 前例），未同意永不執行、不寫入裝置");

        var (read, write, _) = s.Value;
        if (!Nonnegative(read) || !Nonnegative(write))
            return Invalid(at, UsbThroughputKey, CatMs, "USB 吞吐量測");
        return new HardwareFact(UsbThroughputKey, CatMs, "USB 吞吐量測",
            $"讀 {read:0.#} MB/s、寫 {write:0.#} MB/s。" +
            "<b>同意閘門</b>：這是使用者明確觸發的複製測（會寫入裝置再刪除）；" +
            "快閃隨身碟的寫入快取會讓短測量偏高——是相對比較不是規格。",
            "MB/s", "USB 複製測（同意閘門）", FactTrustLevel.Measured, false, at, read);
    }

    // ── MS-003 開機全階段計時（收口子鍵）─────────────────────────────

    public static HardwareFact BootAllPhasesFact(DateTimeOffset at, BootAllProbe? probe = null)
    {
        IReadOnlyList<(string Phase, double Ms)>? rows;
        try { rows = (probe ?? ReadBootAll)(); }
        catch (EventLogNotFoundException)
        {
            return Missing(at, BootAllPhasesKey, CatMs, "開機階段計時", "本機未提供 Diagnostics-Performance 事件通道");
        }
        catch (Exception ex) { return Failed(at, BootAllPhasesKey, CatMs, "開機階段計時", ex); }

        if (rows is null || rows.Count == 0)
            return Unavailable(at, BootAllPhasesKey, CatMs, "開機階段計時", FactAvailability.Unknown,
                "未提供可用的開機階段樣本；不推論開機耗時為零");
        if (rows.Any(r => string.IsNullOrWhiteSpace(r.Phase) || !Nonnegative(r.Ms)) ||
            rows.Select(r => r.Phase).Distinct(StringComparer.Ordinal).Count() != rows.Count)
            return Invalid(at, BootAllPhasesKey, CatMs, "開機階段計時");

        double total = rows.Sum(r => r.Ms);
        if (!double.IsFinite(total)) return Invalid(at, BootAllPhasesKey, CatMs, "開機階段計時");
        var slowest = rows.OrderByDescending(r => r.Ms).First();
        return new HardwareFact(BootAllPhasesKey, CatMs, "開機階段計時",
            $"階段 {rows.Count} 個、合計 {total:0} ms、最耗時「{slowest.Phase}」{slowest.Ms:0} ms。" +
            "正式採集取 Event 100 的 MainPathBootTime 與 BootPostBootTime 兩段；不含韌體時間或完整子階段。" +
            "<b>一次開機的觀察非現況</b>，驅動更新與硬體變更都會改變它。",
            "ms", "Diagnostics-Performance Event 100（唯讀，Windows 回報；來源更新時間未提供）", FactTrustLevel.Reported, false, at, total);
    }

    private static IReadOnlyList<(string, double)>? ReadBootAll()
    {
        var q = new EventLogQuery("Microsoft-Windows-Diagnostics-Performance/Operational", PathType.LogName,
            "*[System[Provider[@Name='Microsoft-Windows-Diagnostics-Performance'] and EventID=100]]")
            { ReverseDirection = true };
        using var reader = new EventLogReader(q);
        using var evt = reader.ReadEvent(TimeSpan.FromSeconds(2));
        return evt is null ? null : ParseBootEventXml(evt.ToXml());
    }

    // EventRecord.ToXml retains field names; positional Properties[19] is not BootTime.
    // Only the two non-overlapping segments are returned, after reconciliation to BootTime.
    internal static IReadOnlyList<(string Phase, double Ms)> ParseBootEventXml(string xml)
    {
        using var input = new StringReader(xml);
        using var reader = XmlReader.Create(input, new XmlReaderSettings
        { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 128 * 1024 });
        var document = XDocument.Load(reader);
        XNamespace ns = "http://schemas.microsoft.com/win/2004/08/events/event";
        var root = document.Root;
        var system = root?.Element(ns + "System");
        if (root?.Name != ns + "Event" || system?.Element(ns + "EventID")?.Value != "100" ||
            (string?)system.Element(ns + "Provider")?.Attribute("Name") != "Microsoft-Windows-Diagnostics-Performance")
            throw new InvalidDataException("Expected Diagnostics-Performance Event 100.");
        var fields = root.Element(ns + "EventData")?.Elements(ns + "Data").ToArray() ?? [];
        uint ReadMs(string name)
        {
            var values = fields.Where(d => (string?)d.Attribute("Name") == name).ToArray();
            if (values.Length != 1 || !uint.TryParse(values[0].Value, NumberStyles.None, CultureInfo.InvariantCulture, out uint value))
                throw new InvalidDataException("Missing, duplicate or invalid Event 100 duration.");
            return value;
        }
        uint boot = ReadMs("BootTime"), main = ReadMs("MainPathBootTime"), post = ReadMs("BootPostBootTime");
        if ((ulong)main + post != boot)
            throw new InvalidDataException("Event 100 segments do not reconcile to BootTime.");
        return [("主路徑", main), ("登入後", post)];
    }

    // ── SE-001 攻擊面匯總 ──────────────────────────────────────────────

    public static HardwareFact SurfaceFact(DateTimeOffset at, SurfaceProbe? probe = null)
    {
        if (probe is null) return Missing(at, SurfaceKey, CatSe, "攻擊面匯總", "未接入 SA/RC/FW 聚合採集器");
        (int Red, int Yellow, int Grey)? s;
        try { s = probe(); }
        catch (Exception ex) { return Failed(at, SurfaceKey, CatSe, "攻擊面匯總", ex); }

        if (s is null)
            return Unavailable(at, SurfaceKey, CatSe, "攻擊面匯總", FactAvailability.Unknown, "採集器未提供攻擊面聚合樣本");

        var (red, yellow, grey) = s.Value;
        if (red < 0 || yellow < 0 || grey < 0) return Invalid(at, SurfaceKey, CatSe, "攻擊面匯總");
        return new HardwareFact(SurfaceKey, CatSe, "攻擊面匯總",
            $"紅 {red}、黃 {yellow}、灰 {grey}（聚合 SA/RC/FW 各域）。" +
            "<b>匯總不下安全判決</b>：紅黃是「需要看的面向」不是「有問題」——" +
            "命中代表某項審計達到其門檻，需逐項看證據。",
            "項", "SA/RC/FW 聚合（唯讀）", FactTrustLevel.Derived, false, at, red);
    }

    // ── SE-003 SMB 共用權限審計 ────────────────────────────────────────

    public static HardwareFact ShareFact(DateTimeOffset at, ShareProbe? probe = null)
    {
        if (probe is null) return Missing(at, ShareKey, CatSe, "SMB 共用權限審計", "未接入完整 SMB 共用與 ACL 採集器；不自動列舉共用或掃描 ACL");
        (int Shares, int WithWeakAcl)? s;
        try { s = probe(); }
        catch (Exception ex) { return Failed(at, ShareKey, CatSe, "SMB 共用權限審計", ex); }

        if (s is null)
            return Unavailable(at, ShareKey, CatSe, "SMB 共用權限審計", FactAvailability.Unknown,
                "採集器未提供完整共用與 ACL 樣本");

        var (shares, weak) = s.Value;
        if (shares < 0 || weak < 0 || weak > shares) return Invalid(at, ShareKey, CatSe, "SMB 共用權限審計");
        return new HardwareFact(ShareKey, CatSe, "SMB 共用權限審計",
            shares == 0
                ? "本機沒有 SMB 共用（0 是值）。"
                : $"共用 {shares} 個、ACL 較寬 {weak} 個。" +
                  "<b>共用名稱不列入值</b>；Everyone 有寫入權是<b>風險面</b>不是判決——" +
                  "取決於共用用途。需與 ACL 逐條交叉。",
            "個", "SMB 共用↔ACL（唯讀，L2）", FactTrustLevel.Reported, false, at, shares);
    }

    // ── SE-012 安全基線報告 ────────────────────────────────────────────

    public static HardwareFact BaselineFact(DateTimeOffset at, BaselineProbe? probe = null)
    {
        if (probe is null) return Missing(at, BaselineKey, CatSe, "安全基線報告", "未接入離線基線對照採集器");
        (int Checks, string SnapshotDate)? s;
        try { s = probe(); }
        catch (Exception ex) { return Failed(at, BaselineKey, CatSe, "安全基線報告", ex); }

        if (s is null)
            return Unavailable(at, BaselineKey, CatSe, "安全基線報告", FactAvailability.Unknown,
                "沒有可對照的離線基線表——對照需要資料，缺表不判");

        var (checks, snapshot) = s.Value;
        if (checks < 0 || !DateOnly.TryParseExact(snapshot, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            return Invalid(at, BaselineKey, CatSe, "安全基線報告");
        return new HardwareFact(BaselineKey, CatSe, "安全基線報告",
            $"對照 {checks} 項、基線表快照 {snapshot}。" +
            "<b>快照日期必印、查無不代填</b>：基線表是離線出貨（零網路），" +
            "對照結果反映的是「相對某個基準的差異」，不是「符合某個安全標準」。",
            "項", "離線基線表（唯讀）", FactTrustLevel.Reported, false, at, checks);
    }

    // ── SE-014 安全摘要分級 ────────────────────────────────────────────

    public static HardwareFact GradeFact(DateTimeOffset at, GradeProbe? probe = null)
    {
        if (probe is null) return Missing(at, GradeKey, CatSe, "安全摘要分級", "未接入全域分級聚合採集器");
        (int Red, int Yellow, int Grey, string Grade)? s;
        try { s = probe(); }
        catch (Exception ex) { return Failed(at, GradeKey, CatSe, "安全摘要分級", ex); }

        if (s is null)
            return Unavailable(at, GradeKey, CatSe, "安全摘要分級", FactAvailability.Unknown, "採集器未提供分級聚合樣本");

        var (red, yellow, grey, grade) = s.Value;
        if (red < 0 || yellow < 0 || grey < 0 || string.IsNullOrWhiteSpace(grade) || grade.Trim() == "—")
            return Invalid(at, GradeKey, CatSe, "安全摘要分級");
        return new HardwareFact(GradeKey, CatSe, "安全摘要分級",
            $"分級「{grade}」（紅 {red}、黃 {yellow}、灰 {grey}）。" +
            "<b>分級不等於安全背書</b>：灰（未施測／不適用）不是「通過」——" +
            "本工具有限的能力範圍內的分級，不能推論為整體安全狀態。",
            "", "全域紅黃灰聚合（唯讀）", FactTrustLevel.Derived, false, at, red);
    }

    // ──────────────────────────── helper ────────────────────────────

    private static bool Nonnegative(double value) => double.IsFinite(value) && value >= 0;

    private static HardwareFact Missing(DateTimeOffset at, string key, string category, string name, string reason)
        => Unavailable(at, key, category, name, FactAvailability.NotSupported, reason);

    private static HardwareFact Invalid(DateTimeOffset at, string key, string category, string name)
        => Unavailable(at, key, category, name, FactAvailability.ReadError, "採集器樣本格式或數值無效；不發布成功數值");

    private static HardwareFact Failed(DateTimeOffset at, string key, string category, string name, Exception exception)
        => Unavailable(at, key, category, name,
            exception is UnauthorizedAccessException or SecurityException ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError,
            exception is UnauthorizedAccessException or SecurityException ? "採集器權限不足" : "採集器讀取失敗；不以零值替代");

    private static HardwareFact Unavailable(DateTimeOffset at, string key, string category, string name,
        FactAvailability availability, string reason)
        => new(key, category, name, availability == FactAvailability.Unknown ? HardwareSnapshotService.UnknownStatusValue : "", "", "本機唯讀探測", FactTrustLevel.Unknown, false, at, null, availability, reason);
}

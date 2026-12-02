namespace XinSpect;

/// <summary>一條 PCIe 裝置的鏈路實況（目前）對能力（最大）。</summary>
public sealed class PcieLinkRow
{
    public PcieLinkRow(string name, string location, string kind,
                       int curSpeed, int curWidth, int maxSpeed, int maxWidth,
                       string verdict, int severity,
                       string errorText = "未讀取", int errorSeverity = 0,
                       ushort ven = 0, ushort dev = 0,
                       PcieNegotiationGap.Verdict? gap = null)
    {
        Name = name; Location = location; Kind = kind;
        CurSpeed = curSpeed; CurWidth = curWidth; MaxSpeed = maxSpeed; MaxWidth = maxWidth;
        Verdict = verdict; Severity = severity;
        ErrorText = errorText; ErrorSeverity = errorSeverity;
        Ven = ven; Dev = dev;
        if (gap is { } g)
        {
            _gapKind = g.Kind; _gapHeadline = g.Headline; _gapEvidence = g.Evidence;
            GapBadge = MapSeverity(g.Severity);
        }
    }

    private readonly PcieNegotiationGap.GapKind? _gapKind;
    private readonly string _gapHeadline = "";
    private readonly string _gapEvidence = "";

    /// <summary>
    /// 落差成因（純解碼器的判讀結果）。為什麼不是直接沿用 <see cref="Severity"/>：
    /// 那一欄是「這條鏈路的現況有多值得注意」，而落差判讀問的是「這個落差是誰造成的」——
    /// 同一條 Gen4 x16 的卡跑在 Gen3 x8，Severity 只講得出「寬度不足」，
    /// 判讀卻能指出瓶頸在上游埠、這張卡本身沒問題。兩者用途不同，故並存。
    /// </summary>
    public string GapKindText => _gapKind is null ? "—" : _gapKind.Value switch
    {
        PcieNegotiationGap.GapKind.None => "相符",
        PcieNegotiationGap.GapKind.WidthLimited => "寬度受限",
        PcieNegotiationGap.GapKind.SpeedMaybeIdle => "速度待確認",
        PcieNegotiationGap.GapKind.SpeedByDesign => "省電設計",
        PcieNegotiationGap.GapKind.UpstreamLimit => "上游上限",
        _ => "未判定",
    };

    /// <summary>落差判讀的顏色語意（供 SeverityToBrush 使用；與 <see cref="GapKindText"/> 同一組結果）。</summary>
    public global::XinSpect.Severity GapBadge { get; } = global::XinSpect.Severity.Neutral;

    /// <summary>落差判讀的一行結論（無判讀結果時如實留白，不編一句）。</summary>
    public string GapHeadline => _gapHeadline;

    /// <summary>落差判讀的依據：實際欄位值與推論步驟，供使用者自行核對。</summary>
    public string GapEvidence => _gapEvidence;

    private static global::XinSpect.Severity MapSeverity(PcieNegotiationGap.GapSeverity s)
        => s == PcieNegotiationGap.GapSeverity.WorthChecking
            ? global::XinSpect.Severity.Warning
            : global::XinSpect.Severity.Neutral;

    /// <summary>裝置型號識別碼；不是唯一實體身份，不可單獨配對 WMI instance。</summary>
    public ushort Ven { get; }
    public ushort Dev { get; }

    /// <summary>自開機以來偵測到過的錯誤（黏滯位；不是計數器）。</summary>
    public string ErrorText { get; }

    /// <summary>0＝中性（未見旗標或讀取未完整）、1＝可修正或不支援的請求、2＝不可修正／致命／同位錯誤。</summary>
    public int ErrorSeverity { get; }

    /// <summary>
    /// 錯誤旗標的顏色語意（供 SeverityToBrush 使用）。
    /// 型別要完整限定：本類別有一個同名的 <see cref="Severity"/> 整數屬性，會蓋掉列舉型別名稱。
    /// </summary>
    public global::XinSpect.Severity ErrorBadge => ErrorSeverity switch
    {
        2 => global::XinSpect.Severity.Critical,
        1 => global::XinSpect.Severity.Warning,
        _ => global::XinSpect.Severity.Neutral,
    };
    public string Name { get; }
    /// <summary>bus:device.function（PCI 位置，和裝置管理員顯示的一致）。</summary>
    public string Location { get; }
    /// <summary>裝置／通訊埠類別（端點、根埠、下游埠…）。</summary>
    public string Kind { get; }
    public int CurSpeed { get; }
    public int CurWidth { get; }
    public int MaxSpeed { get; }
    public int MaxWidth { get; }
    public string Verdict { get; }
    /// <summary>0＝中性（相符或未校核）、1＝速度低於能力、2＝寬度低於能力；有效性另按原始欄位判斷。</summary>
    public int Severity { get; }

    public string CurrentText => PcieLinkDecoder.LinkText(CurSpeed, CurWidth);
    public string CapableText => PcieLinkDecoder.LinkText(MaxSpeed, MaxWidth);
    /// <summary>目前頻寬佔能力頻寬的比例（畫長條用；能力為 0 時回 0）。</summary>
    public bool BandwidthEstimateAvailable => PcieLinkDecoder.ValidComparison(CurSpeed, CurWidth, MaxSpeed, MaxWidth)
        && CurSpeed <= 5 && MaxSpeed <= 5;
    public string BandwidthEstimateLabel => BandwidthEstimateAvailable ? "理論頻寬比例（非實測）" : "頻寬未知（未校核）";
    public double BarFraction => PcieLinkDecoder.BandwidthFraction(CurSpeed, CurWidth, MaxSpeed, MaxWidth);
}

/// <summary>
/// PCIe 設定空間的鏈路欄位解讀（純函式，單元測試涵蓋）。位移依 PCI Express Base Spec：
/// PCIe 能力結構（Cap ID 0x10）內 <b>+0x0C＝Link Capabilities</b>（速度 bits 3:0、寬度 bits 9:4）、
/// <b>+0x12＝Link Status</b>（目前速度 bits 3:0、協商寬度 bits 9:4）。
/// </summary>
public static class PcieLinkDecoder
{
    /// <summary>PCIe 能力結構的能力 ID。</summary>
    public const byte PcieCapId = PcieLink.PcieCapId;

    /// <summary>Link Capabilities（+0x0C）→（最大速度代碼，最大寬度）。轉呼叫純解碼器。</summary>
    public static (int Speed, int Width) DecodeLinkCap(uint linkCap) => PcieLink.DecodeLinkCap(linkCap);

    /// <summary>Link Status（+0x12 的 16 位）→（目前速度代碼，協商寬度）。轉呼叫純解碼器。</summary>
    public static (int Speed, int Width) DecodeLinkStatus(ushort linkStatus) => PcieLink.DecodeLinkStatus(linkStatus);

    /// <summary>速度代碼 → 世代名稱。轉呼叫純解碼器（單一實作來源）。</summary>
    public static string SpeedName(int code) => PcieLink.SpeedName(code);

    /// <summary>速度代碼 → 每條通道的 GT/s（不認得的代碼回 0，不硬掰）。</summary>
    public static double GtPerSecond(int code) => code switch
    {
        1 => 2.5, 2 => 5, 3 => 8, 4 => 16, 5 => 32, 6 => 64, _ => 0,
    };

    /// <summary>「Gen4 x16」這樣的一句話；資料不足時回「—」。</summary>
    public static string LinkText(int speed, int width)
        => speed <= 0 || width <= 0 ? "—" : $"{SpeedName(speed)} x{width}";

    /// <summary>非 FLIT 模式單向理論頻寬（GB/s，未扣封包開銷）。僅 Gen1–5；Gen6 FLIT/FEC 未校核回 0。</summary>
    public static double BandwidthGbps(int speed, int width)
    {
        double gt = GtPerSecond(speed);
        if (speed is < 1 or > 5 || gt <= 0 || width <= 0) return 0;
        double efficiency = speed <= 2 ? 8.0 / 10 : 128.0 / 130;
        return gt * width * efficiency / 8;
    }

    /// <summary>目前頻寬 ÷ 能力頻寬，夾在 0–1（畫長條用）。</summary>
    public static double BandwidthFraction(int curSpeed, int curWidth, int maxSpeed, int maxWidth)
    {
        if (curSpeed is < 1 or > 5 || maxSpeed is < 1 or > 5) return 0;
        double cap = BandwidthGbps(maxSpeed, maxWidth);
        if (cap <= 0) return 0;
        return Math.Clamp(BandwidthGbps(curSpeed, curWidth) / cap, 0, 1);
    }

    /// <summary>PCIe 能力暫存器（+0x02）bits 7:4 → 裝置／通訊埠類別。</summary>
    public static string PortTypeName(int code) => code switch
    {
        0x0 => "端點",
        0x1 => "舊式端點",
        0x4 => "根埠",
        0x5 => "交換器上游埠",
        0x6 => "交換器下游埠",
        0x7 => "PCIe→PCI 橋接",
        0x8 => "PCI→PCIe 橋接",
        0x9 => "根複合體整合端點",
        0xA => "根複合體事件收集器",
        _ => $"類別 {code}",
    };

    /// <summary>自身鏈路比較的已校核範圍；不依賴父橋是否可解析。</summary>
    internal static bool ValidComparison(int curSpeed, int curWidth, int maxSpeed, int maxWidth)
        => PcieParentResolver.ValidSpeed(curSpeed) && PcieParentResolver.ValidSpeed(maxSpeed)
            && PcieParentResolver.ValidWidth(curWidth) && PcieParentResolver.ValidWidth(maxWidth)
            && curSpeed <= maxSpeed && curWidth <= maxWidth;

    /// <summary>
    /// 目前對能力的判讀。<b>0＝中性（相符或未校核）、1＝速度較低、2＝寬度較低</b>。
    /// </summary>
    /// <remarks>
    /// 速度較低只代表本次狀態與能力不同，不能從單次快照確認閒置策略或故障。
    /// </remarks>
    public static (string Text, int Severity) Judge(int curSpeed, int curWidth, int maxSpeed, int maxWidth)
    {
        if (maxSpeed <= 0 || maxWidth <= 0) return ("—（裝置沒回報鏈路能力）", 0);
        if (curSpeed <= 0 || curWidth <= 0) return ("—（讀不到目前鏈路狀態）", 0);
        if (!ValidComparison(curSpeed, curWidth, maxSpeed, maxWidth))
            return ("—（鏈路欄位未校核：保留或互相矛盾）", 0);

        if (curWidth < maxWidth)
            return ($"⚠ 寬度只有 x{curWidth}，這張卡本身支援 x{maxWidth}——多半是插槽走線、M.2 佔用通道或 BIOS 分流設定，通常不會自己恢復。", 2);

        if (curSpeed < maxSpeed)
            return ($"目前 {SpeedName(curSpeed)}，能力 {SpeedName(maxSpeed)}——單次快照無法確認降速原因；可在負載中再量一次，比較速度是否改變。", 1);

        return ($"已達裝置能力（{LinkText(maxSpeed, maxWidth)}）。", 0);
    }

    /// <summary>整體結論。沒有任何裝置時要說「沒讀到」，不能說「一切正常」。</summary>
    public static string Summarize(IReadOnlyList<PcieLinkRow> rows)
    {
        if (rows.Count == 0)
            return "沒有讀到任何帶 PCIe 能力結構的裝置——這通常是權限不足或 PCI 設定空間讀取不可用，不代表機器沒有 PCIe 裝置。";

        var valid = rows.Where(r => ValidComparison(r.CurSpeed, r.CurWidth, r.MaxSpeed, r.MaxWidth)).ToArray();
        int unknown = rows.Count - valid.Length;
        // 公開列可由呼叫端建構；嚴重度與文字不是欄位有效性或比較結果的證據。
        int narrow = valid.Count(r => r.CurWidth < r.MaxWidth);
        int slow = valid.Count(r => r.CurWidth == r.MaxWidth && r.CurSpeed < r.MaxSpeed);
        // 落差判讀能分辨「瓶頸在上游埠」與「這張卡自己降速」——這兩者的處置完全不同，
        // 所以在標題句就把上游那幾條挑出來講，不讓使用者一律去怪裝置。
        int upstream = valid.Count(r => r.GapKindText == "上游上限");
        string up = upstream > 0 ? $"，其中 {upstream} 條的上限在上游連接埠（不是這張卡的問題）" : "";
        if (unknown > 0)
            return $"共 {rows.Count} 條鏈路：{valid.Length} 條可校核（{narrow} 條寬度低於裝置能力、{slow} 條速度較低且原因未確認、{valid.Length - narrow - slow} 條速度與寬度相符）{up}；{unknown} 條未校核（欄位缺失、保留或互相矛盾）。";
        if (narrow > 0)
            return $"共 {rows.Count} 條鏈路：{narrow} 條的寬度低於裝置能力（值得查）{up}，{slow} 條速度較低（原因未確認）。";
        if (slow > 0)
            return $"共 {rows.Count} 條鏈路，寬度全部與能力相符；{slow} 條目前速度較低——單次快照無法確認原因，可比較負載中的結果{up}。";
        return $"共 {rows.Count} 條鏈路，速度與寬度全部與裝置能力相符{up}。";
    }

    // ── 錯誤旗標（自開機以來的黏滯位）──────────────────────────────────────

    /// <summary>裝置狀態暫存器在 PCIe 能力結構內的位移（16 位元，位於 +0x08 的高半字）。</summary>
    public const uint DeviceStatusOffset = 0x0A;

    /// <summary>投影實際 DWORD 讀取結果；缺來源保留未知覆蓋，不當成已觀察到的零旗標。</summary>
    internal static (string Text, int Severity) DecodeErrorStatus(uint? deviceControlStatus, uint? commandStatus)
    {
        var observed = DecodeErrorFlags(
            (ushort)((deviceControlStatus ?? 0u) >> 16),
            (ushort)((commandStatus ?? 0u) >> 16));
        if (deviceControlStatus.HasValue && commandStatus.HasValue) return observed;

        string missing = deviceControlStatus.HasValue ? "傳統 PCI 狀態"
            : commandStatus.HasValue ? "PCIe 裝置狀態" : "PCIe 裝置狀態、傳統 PCI 狀態";
        string coverage = $"錯誤旗標讀取覆蓋未知（未讀取：{missing}）";
        // 零只用於收集已讀來源的陽性旗標；缺來源永遠由 coverage 留在結果中。
        return observed.Severity > 0
            ? (observed.Text + "；" + coverage, observed.Severity)
            : ($"—（{coverage}；無法確認是否沒有錯誤）", 0);
    }

    /// <summary>
    /// 解 PCIe 裝置狀態與傳統 PCI 狀態裡的錯誤位元。
    /// </summary>
    /// <remarks>
    /// 這些是<b>黏滯位</b>：一旦偵測到就一直是 1，直到有人寫 1 去清。所以只知道「發生過」，
    /// <b>不知道發生了幾次</b>——PCIe 的標準結構裡沒有錯誤計數器（AER 也沒有，它同樣是狀態位）。
    /// 本程式唯讀，絕不清除：清掉就會抹去別的工具或使用者正在追的線索。
    /// <para>
    /// 也刻意不去讀 AER 擴充能力：它落在延伸設定空間（位移 0x100 起），
    /// 而本程式的設定空間讀取走的是傳統 CF8/CFC 機制，只到 0xFF。到不了就不假裝讀得到。
    /// </para>
    /// </remarks>
    public static (string Text, int Severity) DecodeErrorFlags(ushort deviceStatus, ushort pciStatus)
    {
        var flags = new List<string>();
        int severity = 0;

        void Add(string name, int level) { flags.Add(name); severity = Math.Max(severity, level); }

        // PCIe 裝置狀態：bit 4（AUX 電源）與 bit 5（傳輸進行中）不是錯誤，不能列進來
        if ((deviceStatus & 0x0001) != 0) Add("可修正錯誤", 1);
        if ((deviceStatus & 0x0002) != 0) Add("不可修正（非致命）錯誤", 2);
        if ((deviceStatus & 0x0004) != 0) Add("致命錯誤", 2);
        if ((deviceStatus & 0x0008) != 0) Add("不支援的請求", 1);

        // 傳統 PCI 狀態暫存器（位移 0x06）
        if ((pciStatus & 0x0100) != 0) Add("主控端資料同位錯誤", 2);
        if ((pciStatus & 0x0800) != 0) Add("發出目標中止", 1);
        if ((pciStatus & 0x1000) != 0) Add("收到目標中止", 1);
        if ((pciStatus & 0x2000) != 0) Add("收到主控中止", 1);
        if ((pciStatus & 0x4000) != 0) Add("發出系統錯誤", 2);
        if ((pciStatus & 0x8000) != 0) Add("偵測到同位錯誤", 2);

        if (flags.Count == 0) return ("沒有偵測到錯誤", 0);

        return (string.Join("、", flags)
              + "（自開機以來偵測到過；這些是黏滯位而非計數器，所以不知道次數。本程式唯讀，不清除它們）",
                severity);
    }
}

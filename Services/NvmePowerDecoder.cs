namespace XinSpect;

/// <summary>
/// 一個 NVMe 電源狀態。資料來自 Identify Controller 偏移 2048 起的電源狀態描述元
/// （Power State Descriptor，每筆 32 位元組）。
/// </summary>
/// <remarks>
    /// 這些是<b>裝置自己宣告</b>的數字，不是量到的：進入／離開延遲是該狀態轉換的宣告最大值，
/// 實際多久要另外量。功耗欄位同理，是宣告值而非當下耗電。
/// </remarks>
public sealed class NvmePowerStateRow
{
    public required int State { get; init; }

    /// <summary>非運作狀態（NOPS＝1）：待在這個狀態時無法處理 I/O，要先花「離開延遲」爬回來。</summary>
    public required bool NonOperational { get; init; }

    /// <summary>最大功耗（W）；裝置回報 0 代表未回報，此時為 null。</summary>
    public double? MaxPowerW { get; init; }

    /// <summary>進入此狀態所需時間（µs）；0 代表未回報。</summary>
    public uint? EntryLatencyUs { get; init; }

    /// <summary>離開此狀態的宣告最大延遲（µs）；0未回報，不是整條I/O耗時上限。</summary>
    public uint? ExitLatencyUs { get; init; }

    /// <summary>閒置功耗（W）；刻度欄位為 0（未回報）時即為 null，不採用數值欄。</summary>
    public double? IdlePowerW { get; init; }

    /// <summary>作用功耗（W）；同樣看刻度欄位決定是否可用。</summary>
    public double? ActivePowerW { get; init; }

    /// <summary>作用功耗的工作型態提示（APW）；0 代表未回報。</summary>
    public byte ActiveWorkload { get; init; }

    // 以下四欄是「相對排名」（0 最好），不是吞吐量也不是延遲值
    public required byte RelRead { get; init; }
    public required byte RelReadLatency { get; init; }
    public required byte RelWrite { get; init; }
    public required byte RelWriteLatency { get; init; }
    public int? DeclaredStateCount { get; init; }
    public byte? RawRelRead { get; init; }
    public byte? RawRelReadLatency { get; init; }
    public byte? RawRelWrite { get; init; }
    public byte? RawRelWriteLatency { get; init; }

    public string Name => $"PS{State}";
    public string KindText => NonOperational ? "非運作（睡眠，不處理 I/O）" : "運作";
    public string MaxPowerText => MaxPowerW is { } w ? Watts(w) : "未回報";
    public string IdlePowerText => IdlePowerW is { } w ? Watts(w) : "未回報";
    public string ActivePowerText => ActivePowerW is { } w ? Watts(w) : "未回報";
    public string EntryLatencyText => Latency(EntryLatencyUs);
    public string ExitLatencyText => Latency(ExitLatencyUs);

    public string RelativeText =>
        $"讀取吞吐{Rank(RelRead, RawRelRead)}、讀取延遲{Rank(RelReadLatency, RawRelReadLatency)}；"
        + $"寫入吞吐{Rank(RelWrite, RawRelWrite)}、寫入延遲{Rank(RelWriteLatency, RawRelWriteLatency)}（有效排名0最好，只在同一顆碟內比較）";

    private string Rank(byte rank, byte? raw) => DeclaredStateCount is >= 1 and <= 32
        ? rank < DeclaredStateCount.Value ? $"排名 第 {rank}"
            : $"原始碼 {rank}（byte 0x{raw ?? rank:X2}，超出宣告{DeclaredStateCount}態的排名範圍）"
        : $"原始碼 {rank}（byte 0x{raw ?? rank:X2}，支援數未確認，未確認排名）";

    /// <summary>功耗文字：小於 0.1 W 改用毫瓦，否則瓦。</summary>
    internal static string Watts(double w)
        => w < 0.1 ? $"{w * 1000:0.#} mW" : $"{w:0.##} W";

    /// <summary>延遲文字：未回報就說未回報，不寫成 0。</summary>
    internal static string Latency(uint? us)
    {
        if (us is not { } v || v == 0) return "未回報";
        if (v < 1_000) return $"{v} µs";
        if (v < 1_000_000) return $"{v / 1000.0:0.##} ms";
        return $"{v / 1_000_000.0:0.##} 秒";
    }
}

/// <summary>APST表的一列設定；不證明APSTE已啟用或實際轉換。</summary>
public sealed class NvmeApstRow
{
    public required int State { get; init; }
    /// <summary>閒置門檻（ms）；0 代表這個狀態不自動降態。</summary>
    public required uint IdleMs { get; init; }
    public required int TargetState { get; init; }
    public bool? TargetInRange { get; init; }
    public bool? TargetNonOperational { get; init; }

    public string Name => $"PS{State}";
    public string Text => IdleMs == 0
        ? $"此列停用（ITPT=0）；目標原始碼 {TargetState} 忽略"
        : $"表列閒置 {IdleMs:N0} ms、目標 PS{TargetState}；"
            + (TargetInRange == false ? "目標超出宣告支援範圍，無效設定"
                : TargetInRange is null ? "目標範圍未確認"
                : TargetNonOperational == false ? "目標為運作狀態，不符合非運作目標要求"
                : TargetNonOperational is null ? "目標非運作屬性未確認（缺描述元）"
                : "目標為宣告的非運作狀態")
            + "；APSTE啟用未知，不證明本次轉換";
}

/// <summary>宣告數與已收齊的PSD前綴分帳；非法NPSS不製造普通狀態列。</summary>
public sealed record NvmePowerStateInspection(byte? RawNpss, int? DeclaredStateCount,
    List<NvmePowerStateRow> Rows, string Diagnostic)
{
    public bool IsComplete => DeclaredStateCount is { } count && Rows.Count == count;
}

/// <summary>一次「先閒置、再量單筆讀取」的結果。</summary>
/// <param name="IdleMs">量測前刻意閒置的毫秒數。</param>
/// <param name="FirstReadUs">閒置結束後<b>第一筆</b> 4K 讀取的耗時（µs）。</param>
public sealed record IdleLatencySample(int IdleMs, double FirstReadUs)
{
    public string IdleText => IdleMs == 0 ? "不閒置（基線）" : $"{IdleMs:N0} ms";

    /// <summary>實測值一律照實印出，不會出現「未回報」——量到了就是量到了。</summary>
    public string ReadText => Measured(FirstReadUs);

    /// <summary>實測耗時文字（µs／ms／秒）。與宣告值的格式一致，方便並排比較。</summary>
    internal static string Measured(double us)
        => us < 1_000 ? $"{us:0} µs"
         : us < 1_000_000 ? $"{us / 1000.0:0.##} ms"
         : $"{us / 1_000_000.0:0.##} 秒";
}

/// <summary>閒置後首筆讀取耗時差與EXLAT的數值比較，不作因果或故障裁定。</summary>
public sealed class NvmeIdleVerdict
{
    public required string Headline { get; init; }
    public required string Detail { get; init; }
    /// <summary>既有比較分支：0＝差值低於500us或不足資料、1＝一般比較、2＝差值大於參考值三倍。</summary>
    public required int Severity { get; init; }
}

/// <summary>
/// NVMe 電源狀態與 APST 的解碼（純函式，不碰硬體）。
/// </summary>
public static class NvmePowerDecoder
{
    /// <summary>電源狀態描述元表在 Identify Controller 內的起始位移。</summary>
    private const int PsdBase = 2048;

    /// <summary>規格上限：PS0–PS31。</summary>
    private const int MaxStates = 32;

    /// <summary>解出全部宣告存在的電源狀態。表格其餘部分是保留區，不能當成「0 W 的狀態」列出來。</summary>
    public static List<NvmePowerStateRow> PowerStates(byte[] identify)
        => InspectPowerStates(identify).Rows;

    [SpecRef("NVMe Identify Controller NPSS@263為零起算支援數，0..31；PSD@2048每筆32 bytes；libnvme nvme_id_psd ranks < supported state count")]
    public static NvmePowerStateInspection InspectPowerStates(byte[] identify)
    {
        var rows = new List<NvmePowerStateRow>();
        if (identify.Length <= 263) return new(null, null, rows, "短資料：未取得NPSS宣告");
        byte raw = identify[263];
        if (raw >= MaxStates) return new(raw, null, rows, $"NPSS原始值{raw}超出0..31，支援狀態數無效");
        int declared = raw + 1;
        int count = Math.Min(declared, Math.Max(0, (identify.Length - PsdBase) / 32));
        for (int s = 0; s < count; s++) rows.Add(One(identify, PsdBase + s * 32, s, declared));
        return new(raw, declared, rows, count == declared
            ? $"宣告{declared}態，完整解析{count}態" : $"短資料：宣告{declared}態，只完整解析{count}態");
    }

    private static NvmePowerStateRow One(byte[] id, int o, int state, int declared)
    {
        ushort mp = (ushort)(id[o] | (id[o + 1] << 8));
        byte flags = id[o + 3];
        bool mxps = (flags & 0x01) != 0;          // 1：MP 的單位是 0.0001 W
        bool nops = (flags & 0x02) != 0;

        uint enlat = BitConverter.ToUInt32(id, o + 4);
        uint exlat = BitConverter.ToUInt32(id, o + 8);

        ushort idlp = (ushort)(id[o + 16] | (id[o + 17] << 8));
        byte ips = (byte)(id[o + 18] >> 6);       // 0：未回報、1：0.0001 W、2：0.01 W
        ushort actp = (ushort)(id[o + 20] | (id[o + 21] << 8));
        byte apsFlags = id[o + 22];
        byte aps = (byte)(apsFlags >> 6);
        byte apw = (byte)(apsFlags & 0x07);

        return new NvmePowerStateRow
        {
            State = state,
            NonOperational = nops,
            MaxPowerW = mp == 0 ? null : mp * (mxps ? 0.0001 : 0.01),
            EntryLatencyUs = enlat == 0 ? null : enlat,
            ExitLatencyUs = exlat == 0 ? null : exlat,
            IdlePowerW = Scaled(idlp, ips),
            ActivePowerW = Scaled(actp, aps),
            ActiveWorkload = apw,
            RelRead = (byte)(id[o + 12] & 0x1F),
            RelReadLatency = (byte)(id[o + 13] & 0x1F),
            RelWrite = (byte)(id[o + 14] & 0x1F),
            RelWriteLatency = (byte)(id[o + 15] & 0x1F),
            DeclaredStateCount = declared,
            RawRelRead = id[o + 12], RawRelReadLatency = id[o + 13],
            RawRelWrite = id[o + 14], RawRelWriteLatency = id[o + 15],
        };
    }

    /// <summary>依刻度欄位換算功耗；刻度為 0（未回報）時回 null——數值欄的內容此時無意義，不能拿來用。</summary>
    private static double? Scaled(ushort raw, byte scale) => scale switch
    {
        1 => raw * 0.0001,
        2 => raw * 0.01,
        _ => null,
    };

    /// <summary>APST 是否受支援（Identify Controller 的 APSTA，位移 265 位 0）。</summary>
    public static bool ApstSupported(byte[] identify)
        => identify.Length > 265 && (identify[265] & 0x01) != 0;

    /// <summary>
    /// 解 Get Features 0x0C 的資料區（32 筆 × 8 位元組）：
    /// 位 31:8＝閒置門檻（ms）、位 7:3＝目標電源狀態。
    /// </summary>
    public static List<NvmeApstRow> ApstTable(byte[] data, int stateCount)
        => ApstTable(data, stateCount, stateCount is >= 1 and <= MaxStates ? stateCount : null, null);

    [SpecRef("NVMe APST：32×8 bytes，ITPS bits7:3須為支援的非運作狀態，ITPT bits31:8為ms且0停用；APSTE另於Feature CDW11 bit0")]
    public static List<NvmeApstRow> ApstTable(byte[] data, int rowBudget, int? supportedStateCount,
        IReadOnlyList<NvmePowerStateRow>? descriptors)
    {
        var rows = new List<NvmeApstRow>();
        int count = Math.Clamp(rowBudget, 0, Math.Min(MaxStates, data.Length / 8));
        for (int s = 0; s < count; s++)
        {
            ulong v = BitConverter.ToUInt64(data, s * 8);
            uint idle = (uint)((v >> 8) & 0xFFFFFF);
            int target = (int)((v >> 3) & 0x1F);
            bool? inRange = idle == 0 || supportedStateCount is not (>= 1 and <= MaxStates)
                ? null : target < supportedStateCount.Value;
            var descriptor = inRange == true ? descriptors?.FirstOrDefault(d => d.State == target) : null;
            rows.Add(new NvmeApstRow
            {
                State = s,
                IdleMs = idle, TargetState = target,
                TargetInRange = inRange, TargetNonOperational = descriptor?.NonOperational,
            });
        }
        return rows;
    }

    // ── 宣告值 × 實測值 ───────────────────────────────────────────────────

    /// <summary>既有比較門檻，並非經校準的量測雜訊界線。</summary>
    private const double RiseFloorUs = 500;

    /// <summary>
    /// 對照整條讀取路徑的耗時差與最大已報告EXLAT；只比較量級，不判定進入狀態、因果或合規。
    /// </summary>
    public static NvmeIdleVerdict Verdict(
        IReadOnlyList<NvmePowerStateRow> states, bool apstSupported, IReadOnlyList<IdleLatencySample> samples)
        => Verdict(states, (bool?)apstSupported, samples);

    public static NvmeIdleVerdict Verdict(
        IReadOnlyList<NvmePowerStateRow> states, bool? apstSupported, IReadOnlyList<IdleLatencySample> samples)
    {
        if (samples.Count < 2)
            return new NvmeIdleVerdict { Headline = "尚未量測", Severity = 0, Detail = "按下量測後才有實測值可以對照宣告的離開延遲。" };

        var baseline = samples.MinBy(s => s.IdleMs)!;
        var worst = samples.MaxBy(s => s.FirstReadUs)!;
        double rise = worst.FirstReadUs - baseline.FirstReadUs;

        string host = apstSupported == true ? "裝置宣告支援 APST；APSTE是否啟用與本次是否轉換未知。"
            : apstSupported == false ? "裝置未宣告支援 APST；不能據此證明主機端曾執行電源轉換。"
            : "未取得APSTA支援宣告；APST支援、啟用與本次轉換均未知。";
        string measured =
            $"基線（閒置 {baseline.IdleMs} ms）{IdleLatencySample.Measured(baseline.FirstReadUs)}，"
            + $"最慢的一筆是閒置 {worst.IdleMs} ms 之後的 {IdleLatencySample.Measured(worst.FirstReadUs)}，"
            + $"差值 {IdleLatencySample.Measured(rise)}。";
        var reference = states.Where(s => s.NonOperational && s.ExitLatencyUs is > 0)
                              .MaxBy(s => s.ExitLatencyUs!.Value);
        double? declared = reference?.ExitLatencyUs;
        string comparison = reference is null ? "未取得可用的非運作狀態EXLAT，無比較基準。"
            : $"最大已報告非運作EXLAT為 {reference.Name} 的 {reference.ExitLatencyText}；差值為參考值的 {rise / declared!.Value:0.#} 倍。";
        string limits = "整條讀取路徑含主機排程、驅動與裝置等耗時；EXLAT僅描述退出指定狀態的宣告最大延遲。"
            + "本頁未觀察實際電源狀態，不能由量級判定進入哪態、因果、故障或合規。" + host;
        string detail = measured + comparison + limits;

        if (rise < RiseFloorUs)
            return new NvmeIdleVerdict
            {
                Headline = "耗時差低於既有比較門檻",
                Severity = 0,
                Detail = detail + $"差值不到 {RiseFloorUs:0} µs；此門檻不是經校準的雜訊界線。",
            };

        if (reference is null)
            return new NvmeIdleVerdict
            {
                Headline = "已有耗時差，缺少EXLAT比較基準",
                Severity = 1,
                Detail = detail,
            };

        if (rise > declared!.Value * 3)
            return new NvmeIdleVerdict
            {
                Headline = "耗時差大於EXLAT參考值三倍",
                Severity = 2,
                Detail = detail,
            };

        if (rise < declared.Value * 0.5)
            return new NvmeIdleVerdict
            {
                Headline = "耗時差小於EXLAT參考值一半",
                Severity = 1,
                Detail = detail,
            };

        return new NvmeIdleVerdict
        {
            Headline = "耗時差與EXLAT參考值量級接近",
            Severity = 1,
            Detail = detail,
        };
    }
}

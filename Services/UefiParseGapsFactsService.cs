using System;
using System.Collections.Generic;
using System.Linq;

namespace XinSpect;

/// <summary>
/// 映像截斷與突變耐受（ULTIMATE-1000 階段二 P2-037）。
///
/// <para>
/// <b>這一項不新增解碼器——它把既有解碼器的「停損行為」變成可查詢的事實。</b>
/// <see cref="UefiFv"/> 的 FV 走訪有五處提前結束，而其中
/// <see cref="UefiFvInfo.SkippedCount"/> 只計兩種：<b>截斷</b>與<b>損壞</b>。
/// 「走到自由空間」<b>不計</b>——因為那是 FV 的正常結尾。
/// 那個設計是對的，而本服務把它說出來。
/// </para>
///
/// <para>
/// <b>為什麼「不崩潰」不能只是宣稱：</b>
/// 一個解碼器在正常輸入上正確，不代表它在截斷的輸入上不亂讀。
/// 所以本服務的測試包含<b>突變組</b>——截斷、亂數、極短、全 0xFF——
/// 要求解碼器不丟例外，並把「讀到一半就停」如實回報。
/// </para>
///
/// <para>
/// <b>界線：缺口不是「這顆韌體壞了」。</b>
/// 高度壓縮的映像、非 FV 佈局、以及抹除極性不同的平台，
/// 都會讓走訪在看起來奇怪的地方停下。本服務只陳述「停在哪、為什麼停」，
/// <b>不判斷那是不是問題</b>。
/// </para>
/// </summary>
public static class UefiParseGapsFactsService
{
    private const string Category = "韌體";
    private const string Source = "UEFI PI FV/FFS 走訪的停損計數（XinSpect.Decoders/UefiFv.cs）";

    public const string GapsKey = "uefi.parse.gaps";
    public const string TolerantKey = "uefi.parse.tolerant";

    /// <summary>
    /// 收集缺口事實。<paramref name="fvs"/> 是既有解碼器的輸出。
    /// </summary>
    public static IReadOnlyList<HardwareFact> Collect(DateTimeOffset at,
        IReadOnlyList<UefiFvInfo>? fvs)
    {
        if (fvs is null)
            return Na(at, "沒有解碼結果——本服務不自己去讀 BIOS 區"
                + "（那條路徑有它自己的可及性事實）", FactAvailability.NotSupported);

        if (fvs.Count == 0)
            return
            [
                new HardwareFact(GapsKey, Category, "走訪缺口", "", "處", Source,
                    FactTrustLevel.Measured, false, at, null, FactAvailability.NotApplicable,
                    "沒有辨識出任何 FV——**「沒有 FV」與「FV 裡沒有缺口」是不同的斷言**："
                    + "前者代表整張映像可能是壓縮的或非 FV 佈局，那時根本沒有走訪可以談"),
                Tolerant(at),
            ];

        var withGaps = fvs.Where(f => f.SkippedCount > 0 || f.FileWalkComplete == false
            || f.Files.Any(x => x.SectionWalkStatus == UefiSectionWalkStatus.Stopped)).ToList();
        var coverage = UefiSectionCoverage.Read(fvs);
        int ffsStops = coverage.FfsStops;
        int total = ffsStops + coverage.StoppedFiles;

        string detail = total == 0
            ? $"{fvs.Count} 個已提供 FV 的已記錄早停為 0 處"
            : $"{withGaps.Count} 個 FV 有缺口，共 {total} 處："
              + string.Join("；", withGaps.Take(8).Select(f =>
                  $"FV #{f.Index} 跳過 {f.SkippedCount} 處"
                  + (f.FileWalkComplete == false && f.SkippedCount == 0 ? "（另有未完成的 FFS 容器尾段）" : "")
                  + $"（走訪自 0x{f.Offset:X} 起、長度 0x{f.Length:X}、"
                  + $"解出 {f.FileCount} 個檔案；區段早停 {f.Files.Count(x => x.SectionWalkStatus == UefiSectionWalkStatus.Stopped)} 處）"));

        return
        [
            new HardwareFact(GapsKey, Category, "走訪缺口", detail, "處", Source,
                coverage.HasUnknown ? FactTrustLevel.Unknown : FactTrustLevel.Measured, false, at,
                coverage.HasUnknown ? null : total,
                coverage.HasUnknown ? FactAvailability.Unknown : FactAvailability.Present,
                coverage.Description + "。" + (total == 0
                    ? "**「走到自由空間」不是缺口，是 FV 的正常結尾**——"
                      + "僅在已提供檔案的區段覆蓋已確認時，0 這個數字是有意義的；不推論全映像無損壞"
                    : "**缺口不是「這顆韌體壞了」**：高度壓縮的映像、非 FV 佈局、"
                      + "以及抹除極性不同的平台，都會讓走訪在看起來奇怪的地方停下。"
                      + "本服務只陳述「停在哪、跳過幾處」，**不判斷那是不是問題**")),
            Tolerant(at),
        ];
    }

    /// <summary>
    /// 「不崩潰」的陳述。<b>它必須來自一次真的突變測試，而不是推論。</b>
    /// </summary>
    private static HardwareFact Tolerant(DateTimeOffset at)
    {
        // 固定合成序列的 32-byte prefix、64 bytes 與空輸入；沒有 FV 標記。
        // 這不是對傳入映像或 FV／FFS／區段分支的突變驗證。
        bool held = true;
        string? note = null;
        try
        {
            var probe = new byte[64];
            for (int i = 0; i < probe.Length; i++) probe[i] = (byte)(i * 7);
            _ = UefiFv.DecodeFvs(probe[..32]);   // 截斷一半
            _ = UefiFv.DecodeFvs(probe);          // 完整
            _ = UefiFv.DecodeFvs([]);             // 空
        }
        catch (Exception ex)
        {
            held = false;
            note = ex.GetType().Name + "：" + ex.Message;
        }

        return new HardwareFact(TolerantKey, Category, "走訪的突變耐受",
            held ? "固定合成的 32-byte 前綴、64-byte 序列與空輸入均不丟例外" : $"**有輸入讓解碼器丟出例外（{note}）**",
            "", Source + "；三個固定合成 probe（不是傳入映像）", FactTrustLevel.Measured, false, at, held ? 1 : 0,
            held ? FactAvailability.Present : FactAvailability.ReadError,
            held
                ? "只執行三個固定合成 probe，未對傳入映像做截斷或突變，也未覆蓋 FV／FFS／區段分支；"
                  + "**這一項只證明「這幾種輸入不丟例外」**，"
                  + "不證明「所有異常輸入都安全」——完整的突變組在測試裡，"
                  + "而**測試通過的範圍就是它證明的範圍**"
                : "解碼器對某種輸入丟出了例外——那是缺陷，如實回報，不吞掉");
    }

    private static IReadOnlyList<HardwareFact> Na(DateTimeOffset at, string reason,
        FactAvailability availability)
    {
        string[] keys = [GapsKey, TolerantKey];
        return keys.Select(k => new HardwareFact(k, Category, k, "", "", Source,
            FactTrustLevel.Unknown, false, at, null, availability, reason)).ToList();
    }
}

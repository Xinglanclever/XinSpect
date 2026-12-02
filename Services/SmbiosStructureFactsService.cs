using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace XinSpect;

/// <summary>
/// P2-030／P2-031 的結構政策事實（ULTIMATE-1000 階段二）。
///
/// <para><b>P2-029 的 Type 44 那半不在這裡——它退回未開工</b>（欄位佈局沒有依據）。
/// Type 43 那一半已完成，在 <see cref="SmbiosTpmFactsService"/>。</para>
///
/// <para>
/// <b>為什麼把三項放一起：</b>它們都是「走過整份 SMBIOS 表」的橫向檢查——
/// Type 44 要對照 Type 4 的插槽字串，P2-030 要量每一列的尾巴長度，
/// P2-031 要驗每一個結構的邊界。三者共用同一次走訪。
/// </para>
///
/// <para>
/// <b>界線：這些是「表的自我一致性」檢查，不是「表有沒有說謊」。</b>
/// 格式區長度只與本服務列出的最小前綴參考比較。超出此前綴可能是合法欄位，
/// 不代表那些欄位尚未解碼；未超出也不證明完整格式或所有欄位都有效。
/// 本服務沒有取得表的 SMBIOS 版本，不能取代版本相依的完整格式驗證。
/// </para>
/// </summary>
public static class SmbiosStructureFactsService
{
    private const string Category = "SMBIOS";

    public const string TrailingKey = "sb.trailing.count";
    public const string BoundsKey = "sb.bounds.ok";

    /// <summary>
    /// 本服務採用的格式區最小前綴參考長度（含 4-byte 標頭，不含字串表）。
    /// 這是固定的舊版前綴對照，不是各版完整長度，也不是解碼器讀取上限；
    /// 沒列到的型別不參與比較。Type 7 的 0Fh 來自 SMBIOS 2.0，
    /// 後續 2.1／3.1 的 13h／1Bh 格式仍可合法超出這個參考。
    /// </summary>
    private static readonly Dictionary<byte, int> MinimumPrefixLength = new()
    {
        [0] = 0x12, [1] = 0x08, [2] = 0x08, [3] = 0x09,
        [4] = 0x1A, [7] = 0x0F, [9] = 0x0C,
        [11] = 0x05, [16] = 0x0F, [17] = 0x15, [19] = 0x0F,
        [32] = 0x0B, [39] = 0x10, [42] = 0x05, [43] = 0x1B,
    };

    public static IReadOnlyList<HardwareFact> Collect(DateTimeOffset at,
        Func<IReadOnlyList<SmbiosStruct>>? structsProbe = null)
    {
        IReadOnlyList<SmbiosStruct> structs;
        try { structs = (structsProbe ?? (() => new SmbiosService().Structs))(); }
        catch (Exception ex)
        {
            return Na(at, "SMBIOS 表讀取失敗：" + ex.Message, FactAvailability.ReadError);
        }

        if (structs.Count == 0)
            return Na(at, "SMBIOS 表不可用或無結構（GetSystemFirmwareTable('RSMB') 未回表）",
                FactAvailability.NotSupported);

        return
        [
            Trailing(at, structs),
            Bounds(at, structs),
        ];
    }

    // ── Type 44：處理器附加資訊（未開工）──────────────────────────────

    // P2-029 的 Type 44 那半退回未開工。欄位佈局我沒有可靠依據：
    // 參考控制代碼是 u16，而我把「處理器型別」放在 @0x05
    // ——兩者重疊，型別會蓋掉控制代碼的高位元組。
    //
    // 徵狀是 0x0400 被讀成 0x0300（差值固定 0x0100）——那正是「被覆寫」的形狀。
    // 我花了兩輪在測試 helper 的參數上找原因，而線索一直是那個數字本身。
    //
    // 修好的路徑：找到 SMBIOS 規格 Table 7.45（Type 44）的欄位圖。
    // Type 43 的那一半（sb.tpmdev）已完成並保留。

    // ── P2-030：結構長度政策 ────────────────────────────────────────────

    private static HardwareFact Trailing(DateTimeOffset at, IReadOnlyList<SmbiosStruct> structs)
    {
        // 只比較本服務參考表已列出的型別；計數單位是結構，不是欄位。
        var measured = structs.Where(s => MinimumPrefixLength.ContainsKey(s.Type)).ToList();
        if (measured.Count == 0)
            return new HardwareFact(TrailingKey, Category, "超出參考前綴的結構數",
                "沒有任何型別列入本服務的最小前綴參考", "個", "SMBIOS 最小前綴參考長度對照",
                FactTrustLevel.Derived, false, at, 0, FactAvailability.NotApplicable,
                "未列入參考的型別不做長度比較；這不表示它們沒有額外欄位或符合完整規範");

        var over = measured.Where(s => s.Length > MinimumPrefixLength[s.Type]).ToList();
        var under = measured.Where(s => s.Length < MinimumPrefixLength[s.Type]).ToList();

        string value = over.Count == 0
            ? $"{measured.Count} 個已列參考型別的結構都未超出最小前綴參考"
            : string.Join("、", over.GroupBy(s => s.Type)
                .Select(g => $"Type {g.Key}（{g.Count()} 個，最多多 "
                    + $"{g.Max(s => s.Length - MinimumPrefixLength[g.Key])} bytes）"));

        return new HardwareFact(TrailingKey, Category, "超出參考前綴的結構數", value, "個",
            "SMBIOS 最小前綴參考長度對照（不是版本相依的完整格式或解碼覆蓋率驗證）",
            FactTrustLevel.Derived, false, at, over.Count,
            under.Count > 0 ? FactAvailability.ReadError
                : over.Count > 0 ? FactAvailability.Unknown
                : FactAvailability.Present,
            under.Count > 0
                ? $"{under.Count} 個結構短於本服務的最小前綴參考"
                  + $"（{string.Join("、", under.GroupBy(s => s.Type).Select(g => $"Type {g.Key}"))}）"
                  + "；此比較未通過，不代表已證實解碼器越界或讀入字串表，"
                  + "也未驗證宣告的 SMBIOS 版本與各型別完整格式"
                : over.Count > 0
                    ? "超出最小前綴參考可能包含合法的後續版本或可選欄位；"
                      + "此計數是結構數，不是未解碼欄位數，"
                      + "也不能證明解碼器讀取上限或完整格式符合規範"
                    : null);
    }

    // ── P2-031：校驗與範圍 ──────────────────────────────────────────────

    private static HardwareFact Bounds(DateTimeOffset at, IReadOnlyList<SmbiosStruct> structs)
    {
        // 每一個結構的長度都必須至少涵蓋它自己的固定部分。
        // 「固定部分是 4 bytes」是 SMBIOS 的最小值（型別 1 ＋ 長度 1 ＋ 控制代碼 2）。
        var tooShort = structs.Where(s => s.Length < 4).ToList();

        // 控制代碼重複：SMBIOS 要求每個結構的控制代碼唯一，重複代表表本身有問題。
        var dupHandles = structs.GroupBy(s => s.Handle).Where(g => g.Count() > 1).ToList();

        // Type 0／1／32 的單一實例限制；Type 2／3 可有多個基板／機箱。
        // 此處不驗證 Type 2 的 contained-handle 清單或完整機箱拓撲。
        byte[] singleton = [0, 1, 32];
        var duplicated = singleton
            .Where(t => structs.Count(s => s.Type == t) > 1)
            .ToList();

        var problems = new List<string>();
        if (tooShort.Count > 0) problems.Add($"{tooShort.Count} 個結構短於最小固定長度 4 bytes");
        if (dupHandles.Count > 0)
            problems.Add($"{dupHandles.Count} 個控制代碼重複"
                + $"（{string.Join("、", dupHandles.Take(5).Select(g => $"0x{g.Key:X4}"))}）");
        if (duplicated.Count > 0)
            problems.Add($"{duplicated.Count} 個單一實例型別出現多次"
                + $"（{string.Join("、", duplicated.Select(t => $"Type {t}"))}）");

        bool ok = problems.Count == 0;
        return new HardwareFact(BoundsKey, Category, "表結構邊界",
            ok ? $"{structs.Count} 個結構的邊界與控制代碼都一致"
               : string.Join("；", problems),
            "", "SMBIOS 結構走訪（最小固定長度、控制代碼唯一、單一實例型別）",
            FactTrustLevel.Derived, false, at, problems.Count,
            ok ? FactAvailability.Present : FactAvailability.ReadError,
            ok ? null
               : "以上都是表的自我一致性問題——**不代表值錯了**，"
                 + "但代表以控制代碼建立關聯時可能指到錯的結構");
    }

    // ── 共用 ────────────────────────────────────────────────────────────

    private static string Str(SmbiosStruct s, int offset)
    {
        if (offset >= s.Length) return "";
        string? v = s.GetString(s.ByteAt(offset));
        return v is null || v.Length == 0 || SmbiosService.IsPlaceholder(v) ? "" : v;
    }

    private static IReadOnlyList<HardwareFact> Na(DateTimeOffset at, string reason,
        FactAvailability availability)
    {
        string[] keys = [TrailingKey, BoundsKey];
        return keys.Select(k => new HardwareFact(k, Category, k, "", "", "SMBIOS",
            FactTrustLevel.Unknown, false, at, null, availability, reason)).ToList();
    }
}

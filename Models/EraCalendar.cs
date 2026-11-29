using System.Globalization;

namespace XinSpect;

/// <summary>日期紀年模式（供標題列時鐘切換）。</summary>
public enum EraMode
{
    /// <summary>西元紀年（預設，格里曆）。</summary>
    Gregorian = 0,
    /// <summary>民國紀年：中華民國元年為西元 1912 年，西元年 − 1911。</summary>
    Minguo = 1,
    /// <summary>中華黃帝紀元：以西元前 2698 年為元年，西元年 + 2698。</summary>
    Huangdi = 2,
    /// <summary>宣統紀年〔大清〕：清宣統元年為西元 1909 年，西元年 − 1908。</summary>
    Xuantong = 3,
    /// <summary>哆啦A夢紀元〔惡搞〕：以哆啦A夢誕生年（西元 2112 年，22 世紀）為元年；此前的年份為「哆啦A夢前 ◯ 年」。</summary>
    Doraemon = 4,
    // Persisted values 0–4 must retain their original meanings. English-only modes are appended.
    Julian = 5,
    HebrewAnnoMundi = 6,
    ByzantineAnnoMundi = 7,
    UssherChronology = 8,
}

/// <summary>依所選紀年將時間格式化為時鐘顯示字串。</summary>
public static class EraCalendar
{
    /// <summary>下拉選單顯示名稱（依語言回傳；簡體模式隱藏民國紀年、西元→公元）。</summary>
    public static string[] GetNames(bool simplified)
    {
        if (simplified)
            return new[] { "公元纪年", "中华黄帝纪元", "宣统纪年〔大清〕", "哆啦A梦纪元〔恶搞〕" };
        return new[] { "西元紀年", "民國紀年", "中華黃帝紀元", "宣統紀年〔大清〕", "哆啦A夢紀元〔惡搞〕" };
    }

    /// <summary>簡體模式下的可用模式（隱藏民國）。順序須與 <see cref="GetNames(bool)"/> 對應。</summary>
    public static EraMode[] GetAvailableModes(bool simplified)
        => simplified
            ? new[] { EraMode.Gregorian, EraMode.Huangdi, EraMode.Xuantong, EraMode.Doraemon }
            : new[] { EraMode.Gregorian, EraMode.Minguo, EraMode.Huangdi, EraMode.Xuantong, EraMode.Doraemon };

    /// <summary>English has its own calendar list and index mapping.</summary>
    public static string[] GetNamesEnglish() =>
        ["CE / Gregorian", "Julian / Russian (OS)", "Hebrew Anno Mundi",
         "Byzantine Anno Mundi", "Ussher Chronology", "Doraemon Era (Fun)"];

    public static EraMode[] GetAvailableModes(AppLanguage language) => language == AppLanguage.English
        ? [EraMode.Gregorian, EraMode.Julian, EraMode.HebrewAnnoMundi, EraMode.ByzantineAnnoMundi,
           EraMode.UssherChronology, EraMode.Doraemon]
        : GetAvailableModes(language == AppLanguage.Simplified);

    public static string[] GetNames(AppLanguage language) => language == AppLanguage.English
        ? GetNamesEnglish() : GetNames(language == AppLanguage.Simplified);

    public static EraMode FromIndex(AppLanguage language, int index)
    {
        var modes = GetAvailableModes(language);
        return index >= 0 && index < modes.Length ? modes[index] : EraMode.Gregorian;
    }

    public static int IndexOf(AppLanguage language, EraMode mode)
        => Math.Max(0, Array.IndexOf(GetAvailableModes(language), mode));

    public static EraMode ForLanguage(AppLanguage language, EraMode mode)
        => GetAvailableModes(language).Contains(mode) ? mode : EraMode.Gregorian;

    public static string Description(AppLanguage language, EraMode mode) => language == AppLanguage.English
        ? mode switch
        {
            EraMode.Julian => "Julian calendar / Russian Old Style (OS). Dates are converted from the Gregorian calendar; the day difference varies by century.",
            EraMode.HebrewAnnoMundi => "Hebrew Anno Mundi. Epoch: sunset on October 6, 3761 BCE (proleptic Julian). Civil-date projection: the clock uses the local civil day, without a location-based sunset rollover. Supported civil dates: 1583–2239.",
            EraMode.ByzantineAnnoMundi => "Byzantine (Eastern Roman) Anno Mundi. Epoch: September 1, 5509 BCE (proleptic Julian). Year 1 ends on August 31, 5508 BCE. The year changes on Julian September 1.",
            EraMode.UssherChronology => "Ussher Chronology. Epoch: October 23, 4004 BCE (proleptic Julian). The displayed era year changes on Julian October 23; this is a calendar convention based on Ussher's chronology.",
            EraMode.Doraemon => "Doraemon Era (Fun). Year 1 begins in 2112 CE. Gregorian month and day.",
            _ => "Common Era (CE) / Gregorian calendar.",
        }
        : LanguageService.T("切換日期紀年方式");

    /// <summary>顯示索引 → 模式（簡體清單不含民國，索引與列舉值在簡體下不對應——2026-10-07 修的卡住 bug）。</summary>
    public static EraMode FromIndex(bool simplified, int index)
    {
        var modes = GetAvailableModes(simplified);
        return index >= 0 && index < modes.Length ? modes[index] : EraMode.Gregorian;
    }

    /// <summary>模式 → 顯示索引（找不到回 0＝西元）。</summary>
    public static int IndexOf(bool simplified, EraMode mode)
    {
        int i = Array.IndexOf(GetAvailableModes(simplified), mode);
        return i >= 0 ? i : 0;
    }

    /// <summary>相容舊呼叫端：繁體模式的完整名稱陣列。</summary>
    public static readonly string[] Names = GetNames(false);

    /// <summary>
    /// 1.5.1 以前的舊編號 → 現行 <see cref="EraMode"/> 的遷移。
    /// </summary>
    /// <remarks>
    /// <see cref="EraMode"/> 的數值在 1.5.1 重新排序過（民國提前到 1），而設定檔存的是<b>裸整數</b>，
    /// 不是名稱。若不遷移，舊使用者原本選的「民國」(舊 3) 會靜默變成「宣統」(新 3)——
    /// 這種「設定沒壞但意思變了」的回歸比當掉更難察覺，故必須明確處理。
    ///
    /// 舊編號：0 西元、1 黃帝、2 宣統、3 民國、4 大漢、5 哆啦A夢。
    /// 「大漢紀年」在 1.5.1 已移除；無法照原意還原，退回同屬上古中國連續紀元的黃帝紀元，
    /// 而不是悄悄丟回西元——使用者選的是「某種古代紀年」，這個意圖仍然保得住。
    /// 超出範圍的值一律回西元（預設），不猜。
    /// </remarks>
    public static EraMode MigrateLegacyValue(int legacy) => legacy switch
    {
        0 => EraMode.Gregorian,
        1 => EraMode.Huangdi,
        2 => EraMode.Xuantong,
        3 => EraMode.Minguo,
        4 => EraMode.Huangdi,   // 大漢紀年已移除，退回同類的黃帝紀元
        5 => EraMode.Doraemon,
        _ => EraMode.Gregorian,
    };

    /// <summary>把任意整數夾成合法的 <see cref="EraMode"/>；超出範圍回西元而不是拋例外。</summary>
    public static EraMode Coerce(int value)
        => Enum.IsDefined(typeof(EraMode), value) ? (EraMode)value : EraMode.Gregorian;

    /// <summary>格式化時間；全部紀年統一以「◯年◯月◯日 時:分:秒」自然排列呈現。</summary>
    public static string Format(DateTime t, EraMode mode) => LanguageService.IsEnglish
        ? FormatEnglish(t, mode)
        : LanguageService.IsSimplified ? LanguageService.ToSimplified(FormatChinese(t, mode)) : FormatChinese(t, mode);

    /// <summary>英語模式的紀年字串。日期照 en-US 習慣（月名＋序數日），紀年名稱用同一套翻譯。</summary>
    internal static string FormatEnglish(DateTime t, EraMode mode)
    {
        string date = t.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture);
        string time = t.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        return mode switch
        {
            EraMode.Julian => FormatJulian(t, EraMode.Julian),
            EraMode.HebrewAnnoMundi => FormatHebrew(t),
            EraMode.ByzantineAnnoMundi => FormatJulian(t, EraMode.ByzantineAnnoMundi),
            EraMode.UssherChronology => FormatJulian(t, EraMode.UssherChronology),
            EraMode.Doraemon => (t.Year >= 2112
                                    ? (t.Year == 2112 ? "Doraemon year 1" : $"Doraemon {t.Year - 2111}")
                                    : $"Doraemon minus {2112 - t.Year}")
                                + $" · {date}  {time}",
            _ => $"{date} CE  {time}",
        };
    }

    private static string FormatJulian(DateTime t, EraMode mode)
    {
        var calendar = new JulianCalendar();
        int year = calendar.GetYear(t), month = calendar.GetMonth(t), day = calendar.GetDayOfMonth(t);
        string monthName = CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(month);
        string time = t.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        // There is no year zero between 1 BCE and 1 CE. Both eras use Julian dates.
        return mode switch
        {
            EraMode.ByzantineAnnoMundi => $"Byzantine AM {year + (month >= 9 ? 5509 : 5508)} · {monthName} {day} OS  {time}",
            EraMode.UssherChronology => $"Ussher AM {year + (month > 10 || month == 10 && day >= 23 ? 4004 : 4003)} · {monthName} {day} OS  {time}",
            _ => $"{monthName} {day}, {year} OS  {time}",
        };
    }

    private static string FormatHebrew(DateTime t)
    {
        var calendar = new HebrewCalendar();
        if (t < calendar.MinSupportedDateTime || t > calendar.MaxSupportedDateTime)
            return $"Hebrew calendar unavailable · {t.ToString("yyyy-MM-dd  HH:mm:ss", CultureInfo.InvariantCulture)} CE";
        int year = calendar.GetYear(t), month = calendar.GetMonth(t), day = calendar.GetDayOfMonth(t);
        string[] months = calendar.IsLeapYear(year)
            ? ["Tishri", "Heshvan", "Kislev", "Tevet", "Shevat", "Adar I", "Adar II", "Nisan", "Iyar", "Sivan", "Tammuz", "Av", "Elul"]
            : ["Tishri", "Heshvan", "Kislev", "Tevet", "Shevat", "Adar", "Nisan", "Iyar", "Sivan", "Tammuz", "Av", "Elul"];
        return $"{months[month - 1]} {day}, {year} AM (civil)  {t.ToString("HH:mm:ss", CultureInfo.InvariantCulture)}";
    }

    private static string FormatChinese(DateTime t, EraMode mode) => mode switch
    {
        EraMode.Minguo   => $"民國 {t.Year - 1911} 年 {t.Month} 月 {t.Day} 日  {t:HH:mm:ss}",
        EraMode.Huangdi  => $"中華黃帝紀元 {t.Year + 2698} 年 {t.Month} 月 {t.Day} 日  {t:HH:mm:ss}",
        EraMode.Xuantong => $"宣統 {t.Year - 1908} 年 {t.Month} 月 {t.Day} 日  {t:HH:mm:ss}",
        // 哆啦A夢誕生於西元 2112 年（22 世紀）＝元年；在此之前為「哆啦A夢前 ◯ 年」（如 2026 年＝哆啦A夢前 86 年）。
        EraMode.Doraemon => (t.Year >= 2112
                                ? (t.Year == 2112 ? "哆啦A夢元年" : $"哆啦A夢 {t.Year - 2111} 年")
                                : $"哆啦A夢前 {2112 - t.Year} 年")
                            + $" {t.Month} 月 {t.Day} 日  {t:HH:mm:ss}",
        _                => (LanguageService.IsSimplified
                                ? $"公元 {t.Year} 年 {t.Month} 月 {t.Day} 日  {t:HH:mm:ss}"
                                : $"西元 {t.Year} 年 {t.Month} 月 {t.Day} 日  {t:HH:mm:ss}"),
    };
}

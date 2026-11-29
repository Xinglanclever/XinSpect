using System.Globalization;
using Xunit;

namespace XinSpect.Tests;

public sealed class EnglishEraCalendarTests
{
    [Fact]
    public void EnglishListHasIndependentStableMappingsAndNoChineseEraNames()
    {
        var expected = new[] { EraMode.Gregorian, EraMode.Julian, EraMode.HebrewAnnoMundi,
            EraMode.ByzantineAnnoMundi, EraMode.UssherChronology, EraMode.Doraemon };
        Assert.Equal(expected, EraCalendar.GetAvailableModes(AppLanguage.English));
        var names = EraCalendar.GetNamesEnglish();
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], EraCalendar.FromIndex(AppLanguage.English, i));
            Assert.Equal(i, EraCalendar.IndexOf(AppLanguage.English, expected[i]));
            Assert.DoesNotMatch("[\u3400-\u9fff]", names[i]);
        }
        Assert.Equal(EraMode.Gregorian, EraCalendar.FromIndex(AppLanguage.English, -1));
        Assert.Equal(EraMode.Gregorian, EraCalendar.FromIndex(AppLanguage.English, names.Length));
        Assert.Equal(EraMode.Gregorian, EraCalendar.ForLanguage(AppLanguage.English, EraMode.Minguo));
        Assert.Equal(EraMode.Gregorian, EraCalendar.ForLanguage(AppLanguage.Traditional, EraMode.Julian));
        Assert.Equal(EraMode.Minguo, EraCalendar.ForLanguage(AppLanguage.Traditional, EraMode.Minguo));
    }

    [Theory]
    [InlineData(2026, 11, 29, "November 16, 2026 OS  13:05:09")]
    [InlineData(1900, 3, 14, "March 1, 1900 OS  13:05:09")]
    [InlineData(2100, 3, 15, "March 1, 2100 OS  13:05:09")]
    public void JulianConvertsTheActualDayIncludingCenturyLeapDifferences(int y, int m, int d, string expected)
        => Assert.Equal(expected, EraCalendar.FormatEnglish(new(y, m, d, 13, 5, 9), EraMode.Julian));

    [Theory]
    [InlineData(2023, 9, 16, "Tishri 1, 5784 AM")]
    [InlineData(2024, 3, 24, "Adar II 14, 5784 AM")]
    [InlineData(2025, 3, 14, "Adar 14, 5785 AM")]
    public void HebrewUsesLunisolarMonthsAndLeapMonths(int y, int m, int d, string prefix)
    {
        string actual = EraCalendar.FormatEnglish(new(y, m, d, 13, 5, 9), EraMode.HebrewAnnoMundi);
        Assert.StartsWith(prefix, actual);
        Assert.EndsWith("(civil)  13:05:09", actual);
    }

    [Fact]
    public void HebrewOutsideRuntimeRangeIsExplicitlyUnavailable()
        => Assert.StartsWith("Hebrew calendar unavailable",
            EraCalendar.FormatEnglish(new(1500, 1, 1), EraMode.HebrewAnnoMundi));

    [Theory]
    [InlineData(2026, 9, 13, "Byzantine AM 7534 · August 31 OS")]
    [InlineData(2026, 9, 14, "Byzantine AM 7535 · September 1 OS")]
    public void ByzantineNewYearUsesJulianSeptemberFirst(int y, int m, int d, string prefix)
        => Assert.StartsWith(prefix, EraCalendar.FormatEnglish(new(y, m, d), EraMode.ByzantineAnnoMundi));

    [Theory]
    [InlineData(2026, 11, 4, "Ussher AM 6029 · October 22 OS")]
    [InlineData(2026, 11, 5, "Ussher AM 6030 · October 23 OS")]
    public void UssherAnniversaryUsesJulianOctoberTwentyThird(int y, int m, int d, string prefix)
        => Assert.StartsWith(prefix, EraCalendar.FormatEnglish(new(y, m, d), EraMode.UssherChronology));

    [Fact]
    public void EraYearsHaveNoYearZeroAtTheBceCeBoundary()
    {
        var julian = new JulianCalendar();
        DateTime septemberFirst = julian.ToDateTime(1, 9, 1, 0, 0, 0, 0);
        DateTime octoberTwentyThird = julian.ToDateTime(1, 10, 23, 0, 0, 0, 0);
        Assert.StartsWith("Byzantine AM 5509", EraCalendar.FormatEnglish(septemberFirst.AddDays(-1), EraMode.ByzantineAnnoMundi));
        Assert.StartsWith("Byzantine AM 5510", EraCalendar.FormatEnglish(septemberFirst, EraMode.ByzantineAnnoMundi));
        Assert.StartsWith("Ussher AM 4004", EraCalendar.FormatEnglish(octoberTwentyThird.AddDays(-1), EraMode.UssherChronology));
        Assert.StartsWith("Ussher AM 4005", EraCalendar.FormatEnglish(octoberTwentyThird, EraMode.UssherChronology));
    }

    [Fact]
    public void EnglishBrandAndEpochDescriptionsAreEnglish()
    {
        LanguageService.SetEnglishForTests(true);
        try
        {
            Assert.Equal("XinSpect", AppInfo.Name);
            Assert.Equal("Hardware overview", LanguageService.T("硬體資訊總覽"));
            foreach (var mode in EraCalendar.GetAvailableModes(AppLanguage.English))
            {
                Assert.DoesNotMatch("[\u3400-\u9fff]", EraCalendar.Description(AppLanguage.English, mode));
                Assert.DoesNotMatch("[\u3400-\u9fff]", EraCalendar.Format(new(2026, 11, 29), mode));
            }
            string hebrew = EraCalendar.Description(AppLanguage.English, EraMode.HebrewAnnoMundi);
            Assert.Contains("sunset on October 6, 3761 BCE", hebrew);
            Assert.Contains("without a location-based sunset rollover", hebrew);
            Assert.Contains("September 1, 5509 BCE", EraCalendar.Description(AppLanguage.English, EraMode.ByzantineAnnoMundi));
            Assert.Contains("October 23, 4004 BCE", EraCalendar.Description(AppLanguage.English, EraMode.UssherChronology));
        }
        finally { LanguageService.SetEnglishForTests(false); }
        Assert.Equal("曦覽 XinSpect", AppInfo.Name);
    }
}

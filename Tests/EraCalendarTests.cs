using Xunit;

namespace XinSpect.Tests;

/// <summary>紀年格式化：五種紀年的換算基準與自然排列格式。</summary>
public class EraCalendarTests
{
    private static readonly DateTime Sample = new(2026, 8, 28, 13, 5, 9);

    [Fact]
    public void Names_MatchEnumOrder()
    {
        // Chinese retains its existing five modes; English has a separate list and mapping.
        Assert.Equal(EraCalendar.GetAvailableModes(false).Length, EraCalendar.Names.Length);
        // 使用者指定的順序：西元第一、民國第二、黃帝第三
        Assert.Equal(0, (int)EraMode.Gregorian);
        Assert.Equal(1, (int)EraMode.Minguo);
        Assert.Equal(2, (int)EraMode.Huangdi);
        Assert.Equal("西元紀年", EraCalendar.Names[(int)EraMode.Gregorian]);
        Assert.Equal("民國紀年", EraCalendar.Names[(int)EraMode.Minguo]);
        Assert.Equal("中華黃帝紀元", EraCalendar.Names[(int)EraMode.Huangdi]);
    }

    [Fact]
    public void Xuantong_名稱不冠大清而以括號標明朝代()
    {
        string name = EraCalendar.Names[(int)EraMode.Xuantong];
        Assert.Equal("宣統紀年〔大清〕", name);
        Assert.DoesNotContain("惡搞", name);
        Assert.False(name.StartsWith("大清", StringComparison.Ordinal));
    }

    [Fact]
    public void Gregorian_UsesNaturalOrder()
        => Assert.Equal("西元 2026 年 8 月 28 日  13:05:09", EraCalendar.Format(Sample, EraMode.Gregorian));

    [Theory]
    [InlineData(EraMode.Huangdi, "中華黃帝紀元 4724 年")]    // 2026 + 2698
    [InlineData(EraMode.Xuantong, "宣統 118 年")]            // 2026 − 1908
    [InlineData(EraMode.Minguo, "民國 115 年")]              // 2026 − 1911
    public void Eras_UseCorrectEpoch(EraMode mode, string expectedPrefix)
        => Assert.StartsWith(expectedPrefix, EraCalendar.Format(Sample, mode));

    [Fact]
    public void Doraemon_BeforeBirthYear_CountsDown()
        => Assert.StartsWith("哆啦A夢前 86 年", EraCalendar.Format(Sample, EraMode.Doraemon));

    [Fact]
    public void Doraemon_BirthYear_IsFirstYear()
        => Assert.StartsWith("哆啦A夢元年", EraCalendar.Format(new DateTime(2112, 1, 1), EraMode.Doraemon));

    [Fact]
    public void Doraemon_AfterBirthYear_CountsUp()
        => Assert.StartsWith("哆啦A夢 2 年", EraCalendar.Format(new DateTime(2113, 1, 1), EraMode.Doraemon));

    [Fact]
    public void AllModes_ContainTimeOfDay()
    {
        foreach (var mode in Enum.GetValues<EraMode>())
            Assert.Contains("13:05:09", EraCalendar.Format(Sample, mode));
    }

    // ── 舊設定檔遷移 ────────────────────────────────────────────────────────
    //
    // EraMode 的數值在 1.5.1 重排過，而 settings.json 存的是裸整數。不遷移的話，
    // 舊使用者選的「民國」(舊 3) 會靜默變成「宣統」(新 3)——設定沒壞但意思變了，
    // 比當掉更難察覺，所以這組測試把每一格舊編號都釘住。

    [Theory]
    [InlineData(0, EraMode.Gregorian)]
    [InlineData(1, EraMode.Huangdi)]
    [InlineData(2, EraMode.Xuantong)]
    [InlineData(3, EraMode.Minguo)]     // 關鍵那一格：舊 3 是民國，不是新 3 的宣統
    [InlineData(5, EraMode.Doraemon)]
    public void MigrateLegacyValue_PreservesTheUsersOriginalChoice(int legacy, EraMode expected)
        => Assert.Equal(expected, EraCalendar.MigrateLegacyValue(legacy));

    [Fact]
    public void MigrateLegacyValue_RemovedDahan_FallsBackToTheNearestAncientEra()
    {
        // 「大漢紀年」(舊 4) 已移除，無法照原意還原；退回同屬上古中國連續紀元的黃帝紀元，
        // 保住「使用者想要某種古代紀年」的意圖，而不是悄悄丟回西元。
        Assert.Equal(EraMode.Huangdi, EraCalendar.MigrateLegacyValue(4));
    }

    [Theory]
    [InlineData(6)]
    [InlineData(99)]
    [InlineData(-1)]
    public void MigrateLegacyValue_OutOfRange_FallsBackToGregorianWithoutGuessing(int legacy)
        => Assert.Equal(EraMode.Gregorian, EraCalendar.MigrateLegacyValue(legacy));

    [Fact]
    public void MigrateLegacyValue_CoversEveryLegacyNumberInUse()
    {
        // 舊編號 0–5 全部要對到合法的現行紀年，不能有哪一格落到範圍外
        for (int legacy = 0; legacy <= 5; legacy++)
            Assert.Contains(EraCalendar.MigrateLegacyValue(legacy), Enum.GetValues<EraMode>());
    }

    // ── 讀入時的夾取 ────────────────────────────────────────────────────────

    [Theory]
    [InlineData(0, EraMode.Gregorian)]
    [InlineData(1, EraMode.Minguo)]
    [InlineData(4, EraMode.Doraemon)]
    [InlineData(5, EraMode.Julian)]
    [InlineData(6, EraMode.HebrewAnnoMundi)]
    [InlineData(7, EraMode.ByzantineAnnoMundi)]
    [InlineData(8, EraMode.UssherChronology)]
    public void Coerce_PassesValidValuesThrough(int value, EraMode expected)
        => Assert.Equal(expected, EraCalendar.Coerce(value));

    [Theory]
    [InlineData(9)]
    [InlineData(1000)]
    [InlineData(-3)]
    public void Coerce_OutOfRange_ReturnsGregorianInsteadOfThrowing(int value)
        => Assert.Equal(EraMode.Gregorian, EraCalendar.Coerce(value));

    [Fact]
    public void Coerce_AcceptsEverythingNamesCanDisplay()
    {
        foreach (var mode in Enum.GetValues<EraMode>())
            Assert.Equal(mode, EraCalendar.Coerce((int)mode));
        Assert.Equal(EraMode.Gregorian, EraCalendar.Coerce(9));
    }

    [Fact]
    public void Migration_IsIdempotentOnceTheSchemaIsStamped()
    {
        // 遷移後必須回寫 SchemaVersion；否則下次啟動會把「已是新編號」的值再遷移一次，
        // 民國 → 宣統，每次啟動往後跳一格。這裡驗的是「第二次走的是 Coerce 而非 Migrate」。
        var once = EraCalendar.MigrateLegacyValue(3);            // 舊 3（民國）→ Minguo(1)
        var twice = EraCalendar.Coerce((int)once);               // 已標記結構版本 → 原值通過
        Assert.Equal(EraMode.Minguo, once);
        Assert.Equal(EraMode.Minguo, twice);

        // 反面對照：若忘記回寫版本、第二次仍走遷移，就會變成黃帝——這正是要避免的漂移
        Assert.NotEqual(once, EraCalendar.MigrateLegacyValue((int)once));
    }

    [Fact]
    public void SettingsSchema_IsStampedAtTheVersionThatRenumberedEras()
        => Assert.Equal(1, SettingsService.CurrentSchema);
}

/// <summary>
/// 2026-10-07 修正的卡住 bug：簡體模式清單少了民國，索引↔列舉必須經顯示清單映射，
/// 否則「選宣統（顯示索引 2）會套到黃帝（列舉 2）」——切換看起來像卡住。
/// </summary>
public class EraCalendarMappingTests
{
    [Fact]
    public void 簡體模式索引映射_選宣統要真的套到宣統()
    {
        Assert.Equal(EraMode.Gregorian, EraCalendar.FromIndex(simplified: true, 0));
        Assert.Equal(EraMode.Huangdi, EraCalendar.FromIndex(simplified: true, 1));
        Assert.Equal(EraMode.Xuantong, EraCalendar.FromIndex(simplified: true, 2));
        Assert.Equal(EraMode.Doraemon, EraCalendar.FromIndex(simplified: true, 3));
        Assert.Equal(EraMode.Gregorian, EraCalendar.FromIndex(simplified: true, 4));  // 越界回退西元
        Assert.Equal(EraMode.Gregorian, EraCalendar.FromIndex(simplified: true, -1));
    }

    [Fact]
    public void 繁體索引與列舉一致_簡體反向映射_往返不變()
    {
        Assert.Equal(EraMode.Minguo, EraCalendar.FromIndex(simplified: false, 1));
        Assert.Equal(1, EraCalendar.IndexOf(simplified: false, EraMode.Minguo));
        Assert.Equal(1, EraCalendar.IndexOf(simplified: true, EraMode.Huangdi));   // 不是列舉值 2
        Assert.Equal(0, EraCalendar.IndexOf(simplified: true, EraMode.Minguo));    // 被排除回西元
        foreach (var m in new[] { EraMode.Gregorian, EraMode.Huangdi, EraMode.Xuantong, EraMode.Doraemon })
        {
            Assert.Equal(m, EraCalendar.FromIndex(true, EraCalendar.IndexOf(true, m)));
            Assert.Equal(m, EraCalendar.FromIndex(false, EraCalendar.IndexOf(false, m)));
        }
    }
}

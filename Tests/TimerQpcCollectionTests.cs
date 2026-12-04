using System.ComponentModel;
using System.Globalization;
using System.IO;
using Xunit;

namespace XinSpect.Tests;

public sealed class TimerQpcCollectionTests
{
    [Theory]
    [InlineData(false, 0L)]
    [InlineData(false, 10_000_000L)]
    [InlineData(true, 0L)]
    [InlineData(true, -1L)]
    [InlineData(true, long.MinValue)]
    public void UnsuccessfulOrNonpositiveFrequencyNeverBecomesUsableHz(bool success, long frequency)
    {
        var rows = TimerFoundationService.ReadQpcRows(() => (success, frequency), _ => null);
        Assert.Equal("—", rows[0].Value);
        Assert.NotEmpty(rows[0].Note);
        Assert.Equal("未核實", rows[1].Value);
        Assert.Contains("未找到此登錄值", rows[1].Note);
    }

    [Theory]
    [InlineData(1L, "1 Hz")]
    [InlineData(10_000_000L, "10000000 Hz")]
    [InlineData(long.MaxValue, "9223372036854775807 Hz")]
    public void PositiveFrequencyIsRetainedWithoutIdentifyingHardware(long frequency, string expected)
    {
        var rows = TimerFoundationService.ReadQpcRows(() => (true, frequency), _ => null);
        Assert.Equal(expected, rows[0].Value.Replace(CultureInfo.CurrentCulture.NumberFormat.NumberGroupSeparator, ""));
        Assert.Contains("計數頻率", rows[0].Note);
        Assert.Contains("不是硬體時鐘頻率", rows[0].Note);
        Assert.Equal("未核實", rows[1].Value);
    }

    [Theory]
    [InlineData(0, "遭拒絕存取")]
    [InlineData(1, "遭拒絕存取")]
    [InlineData(2, "查詢失敗")]
    public void FrequencyFailureDoesNotHideIndependentSettingsOrPrivateDetails(int kind, string reason)
    {
        var rows = TimerFoundationService.ReadQpcRows(() => throw Error(kind), name => name == "useplatformclock" ? 1 : 0);
        Assert.Equal("—", rows[0].Value);
        Assert.Contains(reason, rows[0].Note);
        Assert.Contains("useplatformclock=DWORD 0x00000001 (1)", rows[1].Note);
        Assert.Contains("useplatformtick=DWORD 0x00000000 (0)", rows[1].Note);
        Assert.DoesNotContain("private-qpc-marker", string.Join(" ", rows.Select(row => row.Value + row.Note)));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    public void RawSettingsNeverSelectACounterOrCondemnAccuracy(int clock, int tick)
    {
        var rows = TimerFoundationService.ReadQpcRows(() => (true, 10_000_000L), name => name == "useplatformclock" ? clock : tick);
        var source = rows[1];
        Assert.Equal("未核實", source.Value);
        Assert.Contains("未讀取 BCD", source.Note);
        Assert.DoesNotContain("QPC 走 HPET", source.Note);
        Assert.DoesNotContain("QPC 走 ACPI PM timer", source.Note);
        Assert.DoesNotContain("降級", source.Note);
        Assert.DoesNotContain("建議移除", source.Note);
    }

    [Fact]
    public void EachSettingAndFrequencyIsReadOnceWithDistinctMissingAndUnsignedDword()
    {
        int frequencies = 0;
        var names = new List<string>();
        var rows = TimerFoundationService.ReadQpcRows(() => { frequencies++; return (true, 1L); }, name =>
        {
            names.Add(name);
            return name == "useplatformclock" ? null : -1;
        });
        Assert.Equal(1, frequencies);
        Assert.Equal(new[] { "useplatformclock", "useplatformtick" }, names);
        Assert.Contains("useplatformclock=未找到此登錄值", rows[1].Note);
        Assert.Contains("useplatformtick=DWORD 0xFFFFFFFF (4294967295)", rows[1].Note);
        Assert.Equal(new[] { "QPC 頻率", "QPC 時間源" }, rows.Select(row => row.Key));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnexpectedTypesAreNotConvertedOrExposed(bool numericLookingText)
    {
        object value = numericLookingText ? "private-qpc-marker-1" : 1L;
        var rows = TimerFoundationService.ReadQpcRows(() => (true, 1L), _ => value);
        Assert.Contains("非 DWORD", rows[1].Note);
        Assert.DoesNotContain("DWORD 0x00000001", rows[1].Note);
        Assert.DoesNotContain("private-qpc-marker", rows[1].Note);
        Assert.Equal("未核實", rows[1].Value);
    }

    [Theory]
    [InlineData(0, "登錄值讀取遭拒絕")]
    [InlineData(1, "登錄值讀取遭拒絕")]
    [InlineData(2, "登錄值讀取失敗")]
    public void SettingFailureIsIndependentAndNeverDefaultsToZero(int kind, string reason)
    {
        var rows = TimerFoundationService.ReadQpcRows(() => (true, 1L), name => name == "useplatformclock" ? throw Error(kind) : 0);
        Assert.Contains("useplatformclock=" + reason, rows[1].Note);
        Assert.Contains("useplatformtick=DWORD 0x00000000 (0)", rows[1].Note);
        Assert.DoesNotContain("useplatformclock=DWORD 0x00000000", rows[1].Note);
        Assert.DoesNotContain("private-qpc-marker", rows[1].Note);
        Assert.Equal("1 Hz", rows[0].Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void EnglishPublicationPreservesUnknownRawValuesAndFailureReasons(int kind)
    {
        var rows = TimerFoundationService.ReadQpcRows(
            () => kind == 5 ? throw Error(0) : kind == 6 ? throw Error(2) : (kind != 3, kind == 4 ? 0L : 1L),
            _ => kind switch { 0 => null, 1 => -1, 2 => "private-qpc-marker", 3 => throw Error(0), 4 => throw Error(2), _ => 0 });
        foreach (var row in rows)
        foreach (string text in new[] { row.Key, row.Value, row.Note })
        {
            string english = EnglishStrings.TranslateProductText(text);
            Assert.DoesNotMatch(@"[\u3400-\u9fff]", english);
            Assert.DoesNotContain("private-qpc-marker", english);
        }
        Assert.Equal("Unverified", EnglishStrings.TranslateProductText(rows[1].Value));
        if (kind == 1)
            Assert.Contains("DWORD 0xFFFFFFFF (4294967295)", EnglishStrings.TranslateProductText(rows[1].Note));
    }

    private static Exception Error(int kind) => kind switch
    {
        0 => new UnauthorizedAccessException("private-qpc-marker"),
        1 => new Win32Exception(5, "private-qpc-marker"),
        _ => new IOException("private-qpc-marker"),
    };
}

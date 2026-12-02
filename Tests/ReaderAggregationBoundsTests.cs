using System;
using System.Globalization;
using System.Text;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Pure production decoder seams; no native sampling, USB requests or hardware.</summary>
public sealed class ReaderAggregationBoundsTests
{
    [Theory]
    [InlineData(600L, 0L, 0L, 600L, false)]
    [InlineData(990L, 0L, 0L, 990L, false)]
    [InlineData(600L, 399L, 599L, 400L, false)]
    [InlineData(600L, 400L, 200L, 100L, true)]
    [InlineData(1000L, 0L, 0L, 0L, true)]
    [InlineData(0L, 1000L, 0L, 0L, true)]
    public void DpcIsrWarningUsesOneCpuCombinedLoadAtTheExistingThreshold(
        long dpc0, long isr0, long dpc1, long isr1, bool warning)
    {
        var first = DiffRow(0, dpc0, isr0);
        var second = DiffRow(1, dpc1, isr1);
        foreach (var rows in new[] { new[] { first, second }, new[] { second, first } })
        {
            string summary = CoreTimeDecoder.Summarize(rows);
            Assert.Equal(warning, summary.Contains("⚠", StringComparison.Ordinal));
            Assert.Equal(warning, summary.Contains("單顆的 DPC＋中斷合計", StringComparison.Ordinal));
            if (warning) Assert.Contains("DPC／ISR 延遲排行", summary);
        }
    }

    [Fact]
    public void SeparateDpcAndIsrLeaderDisplaysAndTheBusiestCpuRemainUnchanged()
    {
        var rows = new[] { DiffRow(0, 600, 0, idle: 9000), DiffRow(1, 0, 600, idle: 1000) };
        string summary = CoreTimeDecoder.Summarize(rows);
        Assert.Contains("2 顆邏輯處理器", summary);
        Assert.Contains("最忙 CPU 1", summary);
        Assert.Contains("DPC 最高 CPU 0", summary);
        Assert.Contains("中斷最高 CPU 1", summary);
        Assert.DoesNotContain("⚠", summary);
        Assert.Equal(1, rows[0].Severity);
        Assert.Equal(1, rows[1].Severity);
    }

    [Theory]
    [InlineData(0.5, 2000.0)]
    [InlineData(1.0, 1000.0)]
    [InlineData(2.0, 500.0)]
    public void IdleAverageExcludesRollbackFromItsDenominatorAndRetainsElapsedTime(double seconds, double expectedMillions)
    {
        string text = CoreTimeDecoder.DescribeIdleCycles([100, 500], [1_000_000_100, 200], seconds);
        Assert.Contains(Millions(expectedMillions), text);
        Assert.Contains("1 顆的計數器回退，已排除", text);
        Assert.Contains("TSC 週期而非時間", text);
        Assert.Contains("不能與上表的百分比互相換算", text);
    }

    [Fact]
    public void IdleAverageIncludesEveryValidCounterInsteadOfDividingByTheOriginalCpuCount()
    {
        string partial = CoreTimeDecoder.DescribeIdleCycles(
            [100, 500, 1000, 800], [2_000_000_100, 200, 4_000_001_000, 700], 1.0);
        Assert.Contains(Millions(3000), partial);
        Assert.Contains("2 顆的計數器回退，已排除", partial);
        string complete = CoreTimeDecoder.DescribeIdleCycles([0, 0], [3_000_000_000, 1_000_000_000], 1.0);
        Assert.Contains(Millions(2000), complete);
        Assert.DoesNotContain("已排除", complete);
    }

    [Fact]
    public void IdleCounterWithGenuineZeroDeltaStillCountsAsValid()
    {
        string text = CoreTimeDecoder.DescribeIdleCycles([100, 500, 600], [100, 1_000_000_500, 100], 1.0);
        Assert.Contains(Millions(500), text); // Two valid CPUs: zero plus one billion cycles.
        Assert.Contains("1 顆的計數器回退，已排除", text);
        string zeros = CoreTimeDecoder.DescribeIdleCycles([100, 200], [100, 200], 1.0);
        Assert.Contains(Millions(0), zeros);
        Assert.DoesNotContain("已排除", zeros);
    }

    [Fact]
    public void AllRegressedIdleCountersRemainUnavailableWithoutPublishingAnAverage()
    {
        string text = CoreTimeDecoder.DescribeIdleCycles([500, 500], [1, 2], 1.0);
        Assert.StartsWith("—", text);
        Assert.Contains("所有計數器都回退", text);
        Assert.DoesNotContain("平均每顆", text);
    }

    [Theory]
    [InlineData(6, 4)]
    [InlineData(8, 6)]
    [InlineData(5, 5)]
    [InlineData(5, 6)]
    [InlineData(255, 256)]
    [InlineData(4, 3)]
    public void UsbStringRejectsTruncatedDeclaredLengthAndOddDeclaredLength(int declared, int received)
    {
        var descriptor = new byte[received];
        descriptor[0] = (byte)declared;
        descriptor[1] = 3;
        descriptor[2] = 0x41;
        Assert.Null(UsbLinkDecoder.DecodeStringDescriptor(descriptor));
    }

    [Fact]
    public void UsbCompleteUtf16StringsKeepTrimmingUnicodeAndIgnoreBytesBeyondTheDeclaredLength()
    {
        foreach (var (raw, expected) in new[]
        {
            (" \tA\0 ", "A"), ("裝置 Ω", "裝置 Ω"), ("USB 🚀", "USB 🚀"),
            (new string('A', 126), new string('A', 126)), // Largest even one-byte bLength: 254.
        })
        {
            byte[] chars = Encoding.Unicode.GetBytes(raw);
            var descriptor = new byte[2 + chars.Length];
            descriptor[0] = checked((byte)descriptor.Length);
            descriptor[1] = 3;
            chars.CopyTo(descriptor, 2);
            Assert.Equal(expected, UsbLinkDecoder.DecodeStringDescriptor(descriptor));

            var framed = new byte[2 + descriptor.Length + 3];
            framed[0] = 0xFF; framed[1] = 0xFF;
            descriptor.CopyTo(framed, 2);
            framed[^3] = 0x42; framed[^2] = 0; framed[^1] = 0x43;
            Assert.Equal(expected, UsbLinkDecoder.DecodeStringDescriptor(framed.AsSpan(2)));
        }
        Assert.Null(UsbLinkDecoder.DecodeStringDescriptor([4, 3, 0, 0]));
        Assert.Null(UsbLinkDecoder.DecodeStringDescriptor([4, 2, 0x41, 0]));
    }

    private static CoreTimeRow DiffRow(int cpu, long dpc, long isr, long idle = 5000)
        => Assert.IsType<CoreTimeRow>(CoreTimeDecoder.Diff(cpu, default,
            new CoreTimeSample(idle, 10_000, 0, dpc, isr, 0), 1.0));

    private static string Millions(double value) => value.ToString("N1", CultureInfo.CurrentCulture) + " 百萬週期";
}

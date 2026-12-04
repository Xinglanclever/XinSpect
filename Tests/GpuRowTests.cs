using Xunit;
using XinSpect;

namespace XinSpect.Tests;

public class GpuRowTests
{
    [Fact]
    public void StandaloneRowsRetainTheirManualDisplayAndNotificationContract()
    {
        var row = new GpuRow("Manual GPU"); var names = new HashSet<string>();
        row.PropertyChanged += (_, e) => { if (e.PropertyName is not null) names.Add(e.PropertyName); };
        row.CoreClockMHz = 1800; row.MemClockMHz = 7000; row.LoadPercent = 50; row.FanPercent = 25;
        row.TempC = 40; row.VramTotalMB = 8192; row.VramUsedMB = 0; row.PowerW = 75;
        Assert.Equal("1800 MHz", row.CoreClockText); Assert.Equal("7000 MHz", row.MemClockText);
        Assert.Equal("50 %", row.LoadText); Assert.Equal(50, row.LoadValue); Assert.True(row.HasLoad);
        Assert.Equal("25 %", row.FanText); Assert.Equal("40 °C", row.TempText);
        Assert.Equal("0 / 8192 MB", row.VramText); Assert.Equal("75 W", row.PowerText);
        Assert.Contains(nameof(GpuRow.LoadValue), names); Assert.Contains(nameof(GpuRow.HasLoad), names);
    }

    [Fact]
    public void GpuRow_HotSpotAndVramTemp_TextReflectsValue()
    {
        var row = new GpuRow("Test GPU");

        Assert.Equal("—", row.HotSpotText);
        Assert.Equal("—", row.VramTempText);

        row.HotSpotC = 87;
        row.VramTempC = 92;

        Assert.Equal("87 °C", row.HotSpotText);
        Assert.Equal("92 °C", row.VramTempText);
    }

    [Fact]
    public void GpuRow_HotSpotAndVramTemp_NullShowsDash()
    {
        var row = new GpuRow("Test GPU");

        row.HotSpotC = 80;
        row.VramTempC = 85;
        row.HotSpotC = null;
        row.VramTempC = null;

        Assert.Equal("—", row.HotSpotText);
        Assert.Equal("—", row.VramTempText);
    }
}

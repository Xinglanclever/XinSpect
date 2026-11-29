using Xunit;

namespace XinSpect.Tests;

public class FitDecoderTests
{
    // FIT 1.6 / Intel FirmwareInterfaceTable.h: header is itself entry zero.
    private static byte[] Table() => Convert.FromHexString("5F4649545F2020200400000000010000"
        + "000000FF000000000010000000010100"
        + "000010FF000000000000000000010200"
        + "000020FF000000000020000000010700");

    [Fact]
    public void 標頭與條目逐欄比對()
    {
        var t = Assert.IsType<FitTable>(FitDecoder.Parse(Table()));
        Assert.Equal(3, t.Entries.Count);
        Assert.Equal(64u, t.TotalSize);
        Assert.Equal("微碼（Microcode）", t.Entries[0].TypeName);
        Assert.Equal(0xFF000000ul, t.Entries[0].Address);
        Assert.Equal(0x1000u, t.Entries[0].Size);
        Assert.Equal(16u, t.Entries[0].Offset);
        Assert.Equal((ushort)0x0100, t.Entries[0].Version);
        Assert.Equal("Startup ACM", t.Entries[1].TypeName);
        Assert.Equal("BIOS Startup Module", t.Entries[2].TypeName);
        Assert.Null(t.TruncatedReason);
    }

    [Fact]
    public void 大小是24位元且第12位元組是版本不是大小()
    {
        var bytes = Table(); bytes[11] = 1;
        Assert.Null(FitDecoder.Parse(bytes));
        bytes = Table(); bytes[10] = 1;
        var t = Assert.IsType<FitTable>(FitDecoder.Parse(bytes));
        Assert.Equal(0x10004u * 16, t.TotalSize);
        Assert.NotNull(t.TruncatedReason);
        Assert.Equal(3, t.Entries.Count);
    }

    [Fact]
    public void 完整簽名與保留欄必須符合規格()
    {
        Assert.Null(FitDecoder.Parse(new byte[64]));
        var bytes = Table(); bytes[7] = 0;
        Assert.Null(FitDecoder.Parse(bytes));
        bytes = Table(); bytes[8] = 0;
        Assert.Null(FitDecoder.Parse(bytes));
    }

    [Fact]
    public void 截斷保留已解條目但不能宣稱完整()
    {
        var t = Assert.IsType<FitTable>(FitDecoder.Parse(Table()[..^1]));
        Assert.Equal(2, t.Entries.Count);
        Assert.NotNull(t.TruncatedReason);
    }

    [Fact]
    public void 宣告校驗和時必須驗證且未知型別仍可列出()
    {
        var bytes = Table(); bytes[14] = 0x80;
        var bad = Assert.IsType<FitTable>(FitDecoder.Parse(bytes));
        Assert.Empty(bad.Entries); Assert.NotNull(bad.TruncatedReason);
        bytes[15] = unchecked((byte)-bytes.Sum(v => v));
        Assert.Null(FitDecoder.Parse(bytes)!.TruncatedReason);
        bytes = Table(); bytes[30] = 0x55;
        Assert.Equal("未收錄", FitDecoder.Parse(bytes)!.Entries[0].TypeName);
    }
}

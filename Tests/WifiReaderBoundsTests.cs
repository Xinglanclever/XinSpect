using System.Text;
using Xunit;

namespace XinSpect.Tests;

// SDK-layout synthetic buffers only. Never call WifiSignalService.Read or any WLAN/native API here.
public sealed class WifiReaderBoundsTests
{
    private const string CurrentBssid = "9A:3B:8F:C3:C8:32";

    [Theory]
    [InlineData(604u)]
    [InlineData(608u)]
    [InlineData(uint.MaxValue)]
    public void Connection_Sdk604Layout_只複製固定結構且欄位不串位(uint reportedSize)
    {
        byte[] data = Connection();
        int copies = 0, bssCalls = 0;
        var row = WifiSignalService.ReadConnection("injected interface", 0, reportedSize, size =>
        {
            copies++;
            Assert.Equal(604, size);
            return data;
        }, () =>
        {
            bssCalls++;
            return [new WifiBssEntry("HomeAP", CurrentBssid, -30, 100, 36)];
        });
        Assert.NotNull(row);
        Assert.Equal(1, copies);
        Assert.Equal(1, bssCalls);
        Assert.Equal("injected interface", row.InterfaceName);
        Assert.Equal("HomeAP", row.Ssid);
        Assert.Equal(CurrentBssid, row.Bssid);
        Assert.Equal(-64, row.Rssi); // quality72 -> derived -64; do not substitute the BSS RSSI -30.
        Assert.Equal(36, row.Channel);
        Assert.Equal($"{866000 / 1000.0:F0} Mbps", row.LinkSpeed);
        Assert.Equal("WPA2-Personal", row.Auth); // security588=true, OneX592=false, auth596=6.
        Assert.True(row.Connected);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(87)]
    public void Connection_失敗status不複製也不讀Bss(int status)
        => Assert.Null(WifiSignalService.ReadConnection("injected", status, 604,
            _ => throw new InvalidOperationException("must not copy"),
            () => throw new InvalidOperationException("must not read BSS")));

    [Theory]
    [InlineData(0u)]
    [InlineData(520u)]
    [InlineData(603u)]
    public void Connection_短回應在複製前拒絕(uint size)
        => Assert.Null(WifiSignalService.ReadConnection("injected", 0, size,
            _ => throw new InvalidOperationException("must not copy"),
            () => throw new InvalidOperationException("must not read BSS")));

    [Fact]
    public void Connection_複製結果不足或查詢已斷線不發布已連線列()
    {
        Assert.Null(WifiSignalService.ReadConnection("injected", 0, 604, _ => new byte[603],
            () => throw new InvalidOperationException("must not read BSS")));
        byte[] disconnected = Connection();
        U32(disconnected, 0, 4);
        Assert.Null(WifiSignalService.ReadConnection("injected", 0, 604, _ => disconnected,
            () => throw new InvalidOperationException("must not read BSS")));
    }

    [Theory]
    [InlineData(0u, -100)]
    [InlineData(50u, -75)]
    [InlineData(100u, -50)]
    [InlineData(99u, -51)]
    public void Connection_品質換算RSSI保留端點中點與整數精度(uint quality, int expected)
    {
        byte[] data = Connection();
        U32(data, 576, quality);
        var row = WifiSignalService.ReadConnection("injected", 0, 604, _ => data, () => []);
        Assert.NotNull(row);
        Assert.Equal(expected, row.Rssi);
        Assert.True(row.Connected);
    }

    [Theory]
    [InlineData(101u)]
    [InlineData(uint.MaxValue)]
    public void Connection_品質超出SDK範圍拒絕而非截成成功值(uint quality)
    {
        byte[] data = Connection();
        U32(data, 576, quality);
        Assert.Null(WifiSignalService.ReadConnection("injected", 0, 604, _ => data,
            () => throw new InvalidOperationException("must not read BSS")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Connection_同SSID不同BSSID不借另一台AP頻道(bool reverse)
    {
        byte[] bss = BssList(2); // Both entries have HomeAP as SSID.
        byte[] otherMac = [0x02, 0, 0, 0, 0, 1];
        otherMac.CopyTo(bss, 8 + 40);
        U32(bss, 8 + 92, 2412000); // Other AP is channel1; associated AP remains channel36.
        if (reverse)
        {
            byte[] first = bss.AsSpan(8, 360).ToArray();
            Array.Copy(bss, 368, bss, 8, 360);
            first.CopyTo(bss, 368);
        }
        var row = WifiSignalService.ReadConnection("injected", 0, 604, _ => Connection(),
            () => WifiSignalService.ReadBssList(0, (offset, size) => Slice(bss, offset, size)));
        Assert.NotNull(row);
        Assert.Equal(CurrentBssid, row.Bssid);
        Assert.Equal(36, row.Channel);
    }

    [Fact]
    public void Connection_無相同BSSID保留連線證據與未知頻道()
    {
        byte[] data = Connection();
        U32(data, 588, 0); // Security disabled, despite OneX=true and non-open auth in the next fields.
        U32(data, 592, 1);
        byte[] bss = BssList(1);
        byte[] otherMac = [0x02, 0, 0, 0, 0, 1];
        otherMac.CopyTo(bss, 8 + 40);
        var row = WifiSignalService.ReadConnection("injected", 0, 604, _ => data,
            () => WifiSignalService.ReadBssList(0, (offset, size) => Slice(bss, offset, size)));
        Assert.NotNull(row);
        Assert.Equal("HomeAP", row.Ssid);
        Assert.Equal(CurrentBssid, row.Bssid);
        Assert.Equal(0, row.Channel);
        Assert.Equal(-64, row.Rssi);
        Assert.Equal("Open", row.Auth);
        Assert.True(row.Connected);
    }

    [Fact]
    public void BssList_以count非totalSize列舉_保留尾端IE且不越界複製()
    {
        byte[] data = BssList(1, trailingBytes: 13);
        var calls = new List<(int Offset, int Size)>();
        var entries = WifiSignalService.ReadBssList(0, (offset, size) =>
        {
            calls.Add((offset, size));
            return Slice(data, offset, size);
        });
        var entry = Assert.Single(entries);
        Assert.Equal(new[] { (0, 8), (8, 360) }, calls);
        Assert.Equal("HomeAP", entry.Ssid);
        Assert.Equal(CurrentBssid, entry.Bssid);
        Assert.Equal(-58, entry.Rssi);
        Assert.Equal(72u, entry.LinkQuality);
        Assert.Equal(36, entry.Channel);
    }

    [Fact]
    public void BssList_成功零項只複製表頭()
    {
        int copies = 0;
        byte[] data = BssList(0);
        Assert.Empty(WifiSignalService.ReadBssList(0, (offset, size) =>
        {
            copies++;
            Assert.Equal(0, offset);
            Assert.Equal(8, size);
            return data;
        }));
        Assert.Equal(1, copies);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(87)]
    public void BssList_失敗status不碰緩衝區(int status)
        => Assert.Empty(WifiSignalService.ReadBssList(status,
            (_, _) => throw new InvalidOperationException("must not copy")));

    [Theory]
    [InlineData(0u, 0u)]
    [InlineData(7u, 0u)]
    [InlineData(367u, 1u)]
    [InlineData(368u, 2u)]
    [InlineData(uint.MaxValue, 1u)]
    [InlineData(368u, uint.MaxValue)]
    public void BssList_大小與項目不一致在複製項目前拒絕(uint totalSize, uint count)
    {
        byte[] header = new byte[8];
        U32(header, 0, totalSize);
        U32(header, 4, count);
        int copies = 0;
        Assert.Empty(WifiSignalService.ReadBssList(0, (offset, size) =>
        {
            copies++;
            Assert.Equal(0, offset);
            Assert.Equal(8, size);
            return header;
        }));
        Assert.Equal(1, copies);
    }

    [Fact]
    public void BssList_短表頭或中途短複製不發布部分項目()
    {
        Assert.Empty(WifiSignalService.ReadBssList(0, (_, _) => new byte[7]));
        byte[] data = BssList(2);
        var calls = new List<(int Offset, int Size)>();
        Assert.Empty(WifiSignalService.ReadBssList(0, (offset, size) =>
        {
            calls.Add((offset, size));
            return offset == 368 ? new byte[359] : Slice(data, offset, size);
        }));
        Assert.Equal(new[] { (0, 8), (8, 360), (368, 360) }, calls);
    }

    [Fact]
    public void BssDecoder_零RSSI與零品質保留原始零值()
    {
        var entry = WifiBssDecoder.DecodeEntry(new byte[360]);
        Assert.NotNull(entry);
        Assert.Equal(0, entry.Rssi);
        Assert.Equal(0u, entry.LinkQuality);
        Assert.Equal(0, entry.Channel);
    }

    private static byte[] Connection()
    {
        // Literal SDK offsets independently derived from wlanapi.h:586–602,631–637.
        var data = new byte[604];
        U32(data, 0, 1);
        U32(data, 4, 0);
        Encoding.Unicode.GetBytes("Profile is not SSID").CopyTo(data, 8);
        U32(data, 520, 6);
        Encoding.UTF8.GetBytes("HomeAP").CopyTo(data, 524);
        U32(data, 556, 1);
        byte[] mac = [0x9A, 0x3B, 0x8F, 0xC3, 0xC8, 0x32];
        mac.CopyTo(data, 560);
        U32(data, 568, 7);
        U32(data, 572, 17);
        U32(data, 576, 72);
        U32(data, 580, 123000);
        U32(data, 584, 866000);
        U32(data, 588, 1);
        U32(data, 592, 0);
        U32(data, 596, 6);
        U32(data, 600, 4);
        return data;
    }

    private static byte[] BssList(int count, int trailingBytes = 0)
    {
        var data = new byte[8 + 360 * count + trailingBytes];
        U32(data, 0, (uint)data.Length);
        U32(data, 4, (uint)count);
        for (int i = 0; i < count; i++)
        {
            int entry = 8 + 360 * i;
            U32(data, entry, 6);
            Encoding.UTF8.GetBytes("HomeAP").CopyTo(data, entry + 4);
            byte[] mac = [0x9A, 0x3B, 0x8F, 0xC3, 0xC8, 0x32];
            mac.CopyTo(data, entry + 40);
            U32(data, entry + 56, unchecked((uint)-58));
            U32(data, entry + 60, 72);
            U32(data, entry + 92, 5180000);
        }
        return data;
    }

    private static byte[] Slice(byte[] data, int offset, int size)
    {
        Assert.InRange(offset, 0, data.Length);
        Assert.InRange(size, 0, data.Length - offset);
        return data.AsSpan(offset, size).ToArray();
    }

    private static void U32(byte[] data, int offset, uint value)
    {
        data[offset] = (byte)value;
        data[offset + 1] = (byte)(value >> 8);
        data[offset + 2] = (byte)(value >> 16);
        data[offset + 3] = (byte)(value >> 24);
    }
}

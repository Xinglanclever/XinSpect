using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using XinSpect;

namespace XinSpect.Tests;

/// <summary>
/// ACPI SRAT 解碼器的守門（ULTIMATE-1000 階段二 P2-007）。
///
/// <para>
/// <b>這一組最重要的一條是鄰近域的拼法。</b>型別 0 的鄰近域低 8 位元在 @2、
/// 高 24 位元在 @9..11，這四個位元組拼起來才是
/// 一個 32 位元的值。把任一半當成完整值，會得到一個「看起來像節點編號」的數字
/// ——而那正是最難發現的錯。
/// </para>
/// </summary>
public class AcpiSratTests
{
    private static byte[] Build(params byte[][] structures)
    {
        var body = new List<byte>();
        body.AddRange(new byte[12]);   // 固定欄位 @36..47
        foreach (var s in structures) body.AddRange(s);

        var table = new byte[AcpiTable.HeaderLength + body.Count];
        "SRAT"u8.CopyTo(table.AsSpan());
        BitConverter.GetBytes((uint)table.Length).CopyTo(table, 4);
        table[8] = 3;
        "TESTID"u8.CopyTo(table.AsSpan(10));
        body.CopyTo(table, AcpiTable.HeaderLength);
        table[36] = 1;
        table[8] = 3;
        table[9] = unchecked((byte)(-table.Sum(b => b)));
        return table;
    }

    /// <summary>處理器親和（型別 0，長 16）：低 8 位元加高 24 位元。</summary>
    private static byte[] ProcAffinity(uint domain, byte apicId, bool enabled)
    {
        var b = new byte[16];
        b[0] = 0; b[1] = 16;
        b[2] = (byte)domain;                // Proximity Domain [7:0]
        b[3] = apicId;
        BitConverter.GetBytes(enabled ? 1u : 0u).CopyTo(b, 4);
        b[9] = (byte)(domain >> 8);         // Proximity Domain [15:8]
        b[10] = (byte)(domain >> 16);
        b[11] = (byte)(domain >> 24);
        return b;
    }

    /// <summary>處理器 x2APIC 親和（型別 2，長 24）。</summary>
    private static byte[] X2ApicAffinity(uint domain, uint x2apicId, bool enabled)
    {
        var b = new byte[24];
        b[0] = 2; b[1] = 24;
        BitConverter.GetBytes(domain).CopyTo(b, 4);
        BitConverter.GetBytes(x2apicId).CopyTo(b, 8);
        BitConverter.GetBytes(enabled ? 1u : 0u).CopyTo(b, 12);
        return b;
    }

    /// <summary>記憶體親和（型別 1，長 40）。</summary>
    private static byte[] MemAffinity(uint domain, ulong baseAddr, ulong length, bool enabled)
    {
        var b = new byte[40];
        b[0] = 1; b[1] = 40;
        BitConverter.GetBytes(domain).CopyTo(b, 2);
        BitConverter.GetBytes(baseAddr).CopyTo(b, 8);
        BitConverter.GetBytes(length).CopyTo(b, 16);
        BitConverter.GetBytes(enabled ? 1u : 0u).CopyTo(b, 28);
        return b;
    }

    /// <summary>一般親和（型別 5，長 32）；舊測試呼叫的 uint 只寫入低四 bytes。</summary>
    private static byte[] GenericAffinity(uint domain, byte handleType, uint handle)
    {
        var b = new byte[32];
        b[0] = 5; b[1] = 32;
        b[3] = handleType;
        BitConverter.GetBytes(domain).CopyTo(b, 4);
        BitConverter.GetBytes(handle).CopyTo(b, 8);
        BitConverter.GetBytes(1u).CopyTo(b, 24);
        return b;
    }

    // ── 走訪 ────────────────────────────────────────────────────────────

    [Fact]
    public void 走訪_從表頭36加12之後起算()
    {
        var s = AcpiSrat.Structures(Build(ProcAffinity(0, 0, true)));
        Assert.Single(s);
        Assert.Equal(AcpiTable.HeaderLength + 12, s[0].Offset);
    }

    [Fact]
    public void 走訪_長度為零要停而不是無窮迴圈()
    {
        Assert.Empty(AcpiSrat.Structures(Build(new byte[] { 0, 0 })));
    }

    [Fact]
    public void 走訪_長度超出表尾要停()
    {
        Assert.Empty(AcpiSrat.Structures(Build(new byte[] { 0, 200 })));
    }

    // ── 處理器親和的鄰近域拼法 ──────────────────────────────────────────

    [Fact]
    public void 處理器親和_鄰近域要拼低8與高24位元()
    {
        // 0x0102 = 低 0x02、高三 bytes 01 00 00。
        var t = Build(ProcAffinity(domain: 0x0102, apicId: 7, enabled: true));
        var p = Assert.Single(AcpiSrat.ProcessorAffinities(t));

        Assert.Equal(0x0102u, p.ProximityDomain);
        Assert.Equal((byte)7, p.ApicId);
        Assert.True(p.Enabled);
        Assert.False(p.IsX2Apic);
    }

    [Fact]
    public void 處理器親和_只讀低位會得到錯的節點()
    {
        // 這一條把「拼法」的失敗模式說清楚：域 0x0100 的低位是 0，
        // 只讀低位會得到「節點 0」——一個完全合理但錯的答案。
        var t = Build(ProcAffinity(domain: 0x0100, apicId: 1, enabled: true));
        var p = Assert.Single(AcpiSrat.ProcessorAffinities(t));

        Assert.Equal(0x0100u, p.ProximityDomain);
        Assert.NotEqual(0u, p.ProximityDomain);
    }

    [Fact]
    public void 處理器親和_停用旗標要如實回報()
    {
        var t = Build(ProcAffinity(0, 5, enabled: false));
        Assert.False(Assert.Single(AcpiSrat.ProcessorAffinities(t)).Enabled);
    }

    [Fact]
    public void 處理器親和_長度不足16要略過()
    {
        var b = new byte[12];
        b[0] = 0; b[1] = 12;
        Assert.Empty(AcpiSrat.ProcessorAffinities(Build(b)));
    }

    // ── x2APIC 親和 ─────────────────────────────────────────────────────

    [Fact]
    public void x2APIC親和_兩個欄位都是32位元()
    {
        // 用超過 255 的值驗——寫成 byte 會立刻看得出來。
        var t = Build(X2ApicAffinity(domain: 0x0000_0123, x2apicId: 0x0000_0456, enabled: true));
        var p = Assert.Single(AcpiSrat.X2ApicAffinities(t));

        Assert.Equal(0x123u, p.ProximityDomain);
        Assert.Equal(0x456u, p.ApicId);
        Assert.True(p.IsX2Apic);
    }

    [Fact]
    public void x2APIC親和_長度不足24要略過()
    {
        var b = new byte[16];
        b[0] = 2; b[1] = 16;
        Assert.Empty(AcpiSrat.X2ApicAffinities(Build(b)));
    }

    // ── 記憶體親和 ──────────────────────────────────────────────────────

    [Fact]
    public void 記憶體親和_位址與長度都是64位元()
    {
        // 用超過 32 位元的位址驗——截成 32 位元會讓高位消失，
        // 而剩下來的位址看起來仍然「像個位址」。
        var t = Build(MemAffinity(domain: 1, baseAddr: 0x1_0000_0000, length: 0x4000_0000, enabled: true));
        var m = Assert.Single(AcpiSrat.MemoryAffinities(t));

        Assert.Equal(1u, m.ProximityDomain);
        Assert.Equal(0x1_0000_0000ul, m.BaseAddress);
        Assert.Equal(0x4000_0000ul, m.Length);
        Assert.True(m.Enabled);
    }

    [Fact]
    public void 記憶體親和_長度不足40要略過()
    {
        var b = new byte[32];
        b[0] = 1; b[1] = 32;
        Assert.Empty(AcpiSrat.MemoryAffinities(Build(b)));
    }

    // ── 一般親和 ────────────────────────────────────────────────────────

    [Fact]
    public void 一般親和_欄位偏移正確()
    {
        var t = Build(GenericAffinity(domain: 2, handleType: 0, handle: 0x0001_0000));
        var g = Assert.Single(AcpiSrat.GenericAffinities(t));

        Assert.Equal(2u, g.ProximityDomain);
        Assert.Equal((byte)0, g.DeviceHandleType);
        Assert.Equal("00000100000000000000000000000000", g.FullDeviceHandle!.Value.RawHex);
        Assert.Equal(1u, g.Flags);
    }

    // ── 型別統計 ────────────────────────────────────────────────────────

    [Fact]
    public void 型別統計_未收錄型別也要留下來()
    {
        var unknown = new byte[] { 99, 4, 0, 0 };
        var t = Build(ProcAffinity(0, 1, true), MemAffinity(0, 0, 0x1000, true), unknown);

        var c = AcpiSrat.CountByType(t);
        Assert.Equal(1, c[0]);
        Assert.Equal(1, c[1]);
        Assert.Equal(1, c[99]);
        Assert.Null(AcpiSrat.DescribeType(99));
    }

    [Fact]
    public void 型別名稱_六個已知型別都有中文名且互異()
    {
        byte[] known = [0, 1, 2, 3, 4, 5];
        var names = known.Select(AcpiSrat.DescribeType).ToList();
        Assert.All(names, n => Assert.False(string.IsNullOrWhiteSpace(n)));
        Assert.Equal(6, names.Distinct(StringComparer.Ordinal).Count());
    }

    // ── 界線 ────────────────────────────────────────────────────────────

    [Fact]
    public void 空表或過短表不得丟例外()
    {
        Assert.Empty(AcpiSrat.Structures([]));
        Assert.Empty(AcpiSrat.Structures(new byte[20]));
        Assert.Empty(AcpiSrat.ProcessorAffinities(new byte[20]));
        Assert.Empty(AcpiSrat.X2ApicAffinities(new byte[20]));
        Assert.Empty(AcpiSrat.MemoryAffinities(new byte[20]));
        Assert.Empty(AcpiSrat.GenericAffinities(new byte[20]));
    }

    [Fact]
    public void 非SRAT簽章回空()
    {
        var t = Build(ProcAffinity(0, 1, true));
        "XXXX"u8.CopyTo(t.AsSpan());
        Assert.Empty(AcpiSrat.Structures(t));
    }

    [Fact]
    public void 處理器親和_標準原始位元組保留完整32位元鄰近域()
    {
        // 固定規格反例：低 78@2，高 56 34 12@9..11。舊實作會誤解為 0x7856。
        byte[] entry = [0, 16, 0x78, 7, 1, 0, 0, 0, 0xFE, 0x56, 0x34, 0x12, 0xAA, 0xBB, 0xCC, 0xDD];
        var actual = Assert.Single(AcpiSrat.ProcessorAffinities(Build(entry)));
        Assert.Equal(0x1234_5678u, actual.ProximityDomain);
        Assert.Equal(7u, actual.ApicId);
        Assert.True(actual.Enabled);
        Assert.False(actual.IsX2Apic);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(0xFFu)]
    [InlineData(0x100u)]
    [InlineData(0x1_0000u)]
    [InlineData(0x100_0000u)]
    [InlineData(0xFFFF_FFFFu)]
    public void 處理器親和_每個鄰近域位元組均保留(uint domain)
    {
        Assert.Equal(domain, Assert.Single(AcpiSrat.ProcessorAffinities(
            Build(ProcAffinity(domain, 1, true)))).ProximityDomain);
    }

    [Theory]
    [InlineData((byte)0)]
    [InlineData((byte)1)]
    [InlineData((byte)254)]
    public void 一般親和_完整16位元組與型別均保留(byte type)
    {
        var entry = GenericAffinity(0x1234_5678, type, 0);
        Convert.FromHexString("00112233445566778899AABBCCDDEEFF").CopyTo(entry, 8);
        BitConverter.GetBytes(0xA5A5_0003u).CopyTo(entry, 24);
        var actual = Assert.Single(AcpiSrat.GenericAffinities(Build(entry), out var reason));
        Assert.Null(reason);
        Assert.Equal(0x1234_5678u, actual.ProximityDomain);
        Assert.Equal(type, actual.DeviceHandleType);
        Assert.Equal(new SratGenericDeviceHandle(type, 0x7766_5544_3322_1100ul,
            0xFFEE_DDCC_BBAA_9988ul), actual.FullDeviceHandle);
        Assert.Equal("00112233445566778899AABBCCDDEEFF", actual.FullDeviceHandle!.Value.RawHex);
        Assert.Equal(0xA5A5_0003u, actual.Flags);
        Assert.Null(actual.DeviceHandleUnavailableReason);
    }

    [Fact]
    public void 一般親和_旗標取24不取控制代碼中段12()
    {
        var entry = GenericAffinity(1, 1, 0x4433_2211);
        BitConverter.GetBytes(0xDEAD_BEEFu).CopyTo(entry, 12);
        BitConverter.GetBytes(2u).CopyTo(entry, 24);
        var actual = Assert.Single(AcpiSrat.GenericAffinities(Build(entry)));
        Assert.Equal(2u, actual.Flags);
        Assert.Equal("11223344EFBEADDE0000000000000000", actual.FullDeviceHandle!.Value.RawHex);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(24)]
    [InlineData(31)]
    public void 一般親和_短於32位元組拒絕並保留具體診斷(int length)
    {
        var entry = new byte[length];
        entry[0] = 5; entry[1] = (byte)length;
        Assert.Empty(AcpiSrat.GenericAffinities(Build(entry), out var reason));
        Assert.Contains("短於 32 bytes", reason);
        Assert.Empty(AcpiSrat.GenericAffinities(Build(entry)));
    }

    [Fact]
    public void 一般親和_完整前綴後遇到短結構不得發布部分清單()
    {
        var bad = new byte[16]; bad[0] = 5; bad[1] = 16;
        Assert.Empty(AcpiSrat.GenericAffinities(Build(GenericAffinity(1, 0, 7), bad), out var reason));
        Assert.Contains("短於 32 bytes", reason);
    }

    [Fact]
    public void 一般親和_宣告32但實際31要拒絕完整前綴()
    {
        var truncated = GenericAffinity(1, 0, 7);
        Array.Resize(ref truncated, 31);
        var table = Build(GenericAffinity(0, 0, 1), truncated);
        Assert.Empty(AcpiSrat.GenericAffinities(table, out var reason));
        Assert.Contains("超出表尾", reason);
        Assert.Single(AcpiSrat.Structures(table)); // 舊走訪 API 仍只保留完整前綴。
    }

    [Fact]
    public void 一般親和_額外尾端位元組不混入固定欄位()
    {
        var entry = GenericAffinity(4, 1, 5);
        Array.Resize(ref entry, 36); entry[1] = 36; entry[32] = 0xCC;
        var actual = Assert.Single(AcpiSrat.GenericAffinities(Build(entry), out var reason));
        Assert.Null(reason);
        Assert.Equal(1u, actual.Flags);
        Assert.Equal("05000000000000000000000000000000", actual.FullDeviceHandle!.Value.RawHex);
    }

    [Fact]
    public void 一般親和_同低32位元不合併完整控制代碼()
    {
        var first = GenericAffinity(1, 0, 0x1122_3344);
        var second = (byte[])first.Clone(); second[16] = 1; // ACPI _UID 的低位元組。
        var actual = AcpiSrat.GenericAffinities(Build(first, second));
        Assert.Equal(2, actual.Count);
        Assert.NotEqual(actual[0].FullDeviceHandle, actual[1].FullDeviceHandle);
        Assert.Equal("44332211000000000100000000000000", actual[1].FullDeviceHandle!.Value.RawHex);
    }

    [Fact]
    public void 一般親和_完整全零控制代碼仍不同於未提供()
    {
        var actual = Assert.Single(AcpiSrat.GenericAffinities(Build(GenericAffinity(0, 0, 0))));
        Assert.NotNull(actual.FullDeviceHandle);
        Assert.Equal(new string('0', 32), actual.FullDeviceHandle!.Value.RawHex);
        Assert.Null(actual.DeviceHandleUnavailableReason);
    }

    [Fact]
    public void 一般親和_舊四參數建構與解構保留但不捏造完整身份()
    {
        var legacy = new SratGenericAffinity(7, 1, 0x1122_3344, 3);
        var (domain, type, handle, flags) = legacy;
        Assert.Equal(7u, domain); Assert.Equal((byte)1, type);
        Assert.Equal(0x1122_3344u, handle); Assert.Equal(3u, flags);
        Assert.Null(legacy.FullDeviceHandle);
        Assert.Contains("低 32 位元", legacy.DeviceHandleUnavailableReason);
        var property = typeof(SratGenericAffinity).GetProperty("Handle")!;
        var obsolete = Assert.IsType<ObsoleteAttribute>(Attribute.GetCustomAttribute(property, typeof(ObsoleteAttribute)));
        Assert.Contains("不是完整裝置身份", obsolete.Message);
    }

    [Fact]
    public void 走訪_末尾孤立位元組不得被當作完整表()
    {
        var table = Build(ProcAffinity(1, 2, true), new byte[] { 5 });
        Assert.Single(AcpiSrat.Structures(table, out var reason));
        Assert.Contains("表頭不完整", reason);
    }
}

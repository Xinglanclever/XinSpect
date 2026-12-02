using System;
using System.Linq;
using Xunit;
using XinSpect;
using static XinSpect.Tests.DmarFormatTestData;

namespace XinSpect.Tests;

/// <summary>VT-d DMAR wire layout；固定 literal 向量獨立於 parser 與 fixture builder。</summary>
public class AcpiDmarTests
{
    private static byte[] Table(params byte[][] structures) => Build(0x2A, 0x03, structures);

    [Fact]
    public void 表頭保留原始編碼與旗標()
    {
        var h = AcpiDmar.Header(Table(Drhd(1, 0, 0xFED90000)));
        Assert.NotNull(h);
        Assert.Equal(0x2A, h!.Value.HostAddressWidth);
        Assert.Equal(0x03, h.Value.Flags);
    }

    [Fact]
    public void 表頭非DMAR或過短回null()
    {
        Assert.Null(AcpiDmar.Header("XXXX"u8.ToArray()));
        Assert.Null(AcpiDmar.Header(new byte[40]));
    }

    [Fact]
    public void 子結構從固定表頭48之後起算()
    {
        var structure = Assert.Single(AcpiDmar.Structures(Table(Drhd(1, 0, 0xFED90000))));
        Assert.Equal(48, structure.Offset);
        Assert.Equal(16, structure.Length);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(65535)]
    public void 非法子結構長度明確不完整而非完整空表(int length)
    {
        byte[] bad = [0, 0, (byte)(length & 255), (byte)(length >> 8)];
        var parsed = AcpiDmar.Parse(Table(bad));
        Assert.False(parsed.Complete);
        Assert.Empty(parsed.Structures);
        Assert.Equal(48, parsed.IssueOffset);
        Assert.False(string.IsNullOrWhiteSpace(parsed.Issue));
    }

    [Fact]
    public void DRHD欄位與segment範圍旗標()
    {
        var d = Assert.Single(AcpiDmar.Drhds(Table(Drhd(1, 0, 0xFED90000))));
        Assert.Equal(1, d.Flags);
        Assert.Equal(0, d.Segment);
        Assert.Equal(0xFED90000ul, d.RegisterBase);
        Assert.True(d.IncludeAllPciDevicesInSegment);
        Assert.True(d.CoversWholeMachine); // 保留的歷史 raw-bit 別名，不是全機保證。
    }

    [Fact]
    public void DRHD段號仍是16位元()
    {
        var d = Assert.Single(AcpiDmar.Drhds(Table(Drhd(0, 0x0102, 0x1000))));
        Assert.Equal(0x0102, d.Segment);
        Assert.False(d.IncludeAllPciDevicesInSegment);
    }

    [Fact]
    public void 單一endpoint的八個wirebytes是一個scope()
    {
        // 一個 scope：type1, length8, flags0, reserved0, enum0, bus0, device31, function2。
        byte[] wire = [0x01, 0x08, 0, 0, 0, 0, 0x1F, 0x02];
        var table = Table(Drhd(0, 0, 0xFED90000, wire));
        Assert.True(AcpiDmar.Parse(table).Complete);
        var d = Assert.Single(AcpiDmar.Drhds(table));
        var scope = Assert.Single(d.ScopeEntries);
        Assert.Equal(1, scope.Type);
        Assert.Equal(8, scope.Length);
        Assert.Equal(0, scope.StartBus);
        Assert.Equal(new DmarPciPath(31, 2), Assert.Single(scope.PciPath));
        Assert.Empty(d.DeviceScopes); // wire 沒有 Start／End，不能再填虛構範圍。
    }

    [Fact]
    public void 多級PCIpath不會多算scope而且保留全部標頭材料()
    {
        byte[] wire = [2, 10, 0x80, 0x55, 7, 0x40, 0x1C, 0, 3, 2];
        var d = Assert.Single(AcpiDmar.Drhds(Table(Drhd(0, 2, 0x1000, wire))));
        var scope = Assert.Single(d.ScopeEntries);
        Assert.Equal(2, scope.Type);
        Assert.Equal(0x80, scope.Flags);
        Assert.Equal(0x55, scope.Reserved);
        Assert.Equal(7, scope.EnumerationId);
        Assert.Equal(0x40, scope.StartBus);
        Assert.Equal(new[] { new DmarPciPath(28, 0), new DmarPciPath(3, 2) }, scope.PciPath);
    }

    [Fact]
    public void 相鄰scopes各依自身length前進且保留未知type()
    {
        byte[] first = [1, 8, 0, 0, 0, 0, 2, 0];
        byte[] second = [0x7F, 10, 0, 0, 9, 8, 0x14, 0, 1, 3];
        var scopes = Assert.Single(AcpiDmar.Drhds(Table(Drhd(0, 1, 0x1000, first, second)))).ScopeEntries;
        Assert.Equal(2, scopes.Count);
        Assert.Equal(0x7F, scopes[1].Type);
        Assert.Equal(9, scopes[1].EnumerationId);
        Assert.Equal(8, scopes[1].StartBus);
        Assert.Equal(2, scopes[1].PciPath.Count);
    }

    [Fact]
    public void RMRR基底上限及真實scope欄位()
    {
        var r = Assert.Single(AcpiDmar.Rmrrs(Table(Rmrr(0x0102, 0x8F00_0000, 0x8FFF_FFFF,
            Scope(1, 0, (20, 0))))));
        Assert.Equal(0x0102, r.Segment);
        Assert.Equal(0x8F00_0000ul, r.BaseAddress);
        Assert.Equal(0x8FFF_FFFFul, r.Limit);
        Assert.Equal(new DmarPciPath(20, 0), Assert.Single(Assert.Single(r.ScopeEntries).PciPath));
        Assert.Empty(r.DeviceScopes);
    }

    [Fact]
    public void RMRR固定24bytes即可表示沒有scope而無需FFFF()
    {
        var table = Table(Rmrr(0, 0x1000, 0x1FFF));
        Assert.True(AcpiDmar.Parse(table).Complete);
        Assert.Empty(Assert.Single(AcpiDmar.Rmrrs(table)).ScopeEntries);
    }

    [Fact]
    public void 舊FFFF假終止資料現在拒解()
    {
        byte[] fakeTerminator = [0xFF, 0xFF, 0, 0];
        var parsed = AcpiDmar.Parse(Table(Rmrr(0, 0x1000, 0x1FFF, fakeTerminator)));
        Assert.False(parsed.Complete);
        Assert.Equal(72, parsed.IssueOffset);
        Assert.Empty(parsed.Structures);
    }

    [Theory]
    [InlineData(0, 15)]
    [InlineData(1, 23)]
    [InlineData(2, 7)]
    public void 已支援容器固定欄位短少不能變成完整無資料(int type, int length)
    {
        var data = new byte[length];
        WriteHeader(data, (ushort)type, (ushort)length);
        var table = Table(data);
        Assert.False(AcpiDmar.Parse(table).Complete);
        Assert.Empty(AcpiDmar.Drhds(table));
        Assert.Empty(AcpiDmar.Rmrrs(table));
        Assert.Empty(AcpiDmar.Atsrs(table));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(10)]
    public void scope長度小於六奇數path或超出容器均拒解(int declared)
    {
        byte[] scope = [1, (byte)declared, 0, 0, 0, 0, 31, 2];
        var parsed = AcpiDmar.Parse(Table(Drhd(0, 0, 0x1000, scope)));
        Assert.False(parsed.Complete);
        Assert.Empty(parsed.Structures);
        Assert.Equal(64, parsed.IssueOffset);
        Assert.Contains("Device Scope", parsed.Issue);
    }

    [Fact]
    public void 完整scope後一個殘byte不能靜默忽略()
    {
        byte[] wire = [1, 8, 0, 0, 0, 0, 31, 2, 0xCC];
        var parsed = AcpiDmar.Parse(Table(Drhd(0, 0, 0x1000, wire)));
        Assert.False(parsed.Complete);
        Assert.Equal(72, parsed.IssueOffset);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ATSR欄位與ALLPORTS精確語意(int flags)
    {
        var a = Assert.Single(AcpiDmar.Atsrs(Table(Atsr((byte)flags, 0x0102, Scope(2, 0, (28, 0))))));
        Assert.Equal(flags, a.Flags);
        Assert.Equal(0x0102, a.Segment);
        Assert.Equal(flags == 1, a.AllPortsInSegment);
        Assert.Single(a.ScopeEntries);
        Assert.Empty(a.DeviceScopes);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void 合法前綴加截斷尾端保留診斷但不得標完整(int tailLength)
    {
        byte[] truncatedRmrrHeader = [1, 0, 24, 0];
        var table = Table(Drhd(1, 0, 0x1000), truncatedRmrrHeader[..tailLength]);
        var parsed = AcpiDmar.Parse(table);
        Assert.False(parsed.Complete);
        Assert.Equal(64, parsed.IssueOffset);
        Assert.Single(parsed.Structures);
        Assert.Single(AcpiDmar.Structures(table)); // 相容 API 仍可取得已驗前綴。
        Assert.False(string.IsNullOrWhiteSpace(parsed.Issue));
    }

    [Fact]
    public void 宣告表長限制走訪而不是使用buffer尾端()
    {
        var prefix = Table(Drhd(1, 0, 0x1000)); // 宣告長度64且checksum有效。
        var table = prefix.Concat(Rmrr(0, 0x1000, 0x1FFF)).ToArray();
        Assert.True(AcpiTable.TryParseHeader(table, out var header));
        Assert.True(header.ChecksumValid);
        var parsed = AcpiDmar.Parse(table);
        Assert.True(parsed.Complete);
        Assert.Single(parsed.Structures);
        Assert.Empty(AcpiDmar.Rmrrs(table));
    }

    [Theory]
    [InlineData(47)]
    [InlineData(1000)]
    public void 宣告表長過短或超buffer拒解(int declared)
    {
        var table = Table(Drhd(1, 0, 0x1000));
        BitConverter.GetBytes((uint)declared).CopyTo(table, 4);
        var parsed = AcpiDmar.Parse(table);
        Assert.False(parsed.Complete);
        Assert.Equal(4, parsed.IssueOffset);
        Assert.Empty(parsed.Structures);
    }

    [Fact]
    public void 型別統計包含未知型別且保留既有型別名稱API()
    {
        byte[] unknown = [99, 0, 4, 0];
        var table = Table(Drhd(1, 0, 0x1000), Rmrr(0, 0x1000, 0x1FFF), unknown);
        var counts = AcpiDmar.CountByType(table);
        Assert.Equal(1, counts[0]);
        Assert.Equal(1, counts[1]);
        Assert.Equal(1, counts[99]);
        Assert.Null(AcpiDmar.DescribeType(99));
        var names = new ushort[] { 0, 1, 2, 3, 4, 5 }.Select(AcpiDmar.DescribeType).ToList();
        Assert.All(names, n => Assert.False(string.IsNullOrWhiteSpace(n)));
        Assert.Equal(6, names.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void 空短表及非DMAR均不丟例外()
    {
        Assert.False(AcpiDmar.Parse([]).Complete);
        Assert.Empty(AcpiDmar.Structures([]));
        Assert.Empty(AcpiDmar.Drhds(new byte[20]));
        Assert.Empty(AcpiDmar.Rmrrs(new byte[20]));
        Assert.Empty(AcpiDmar.Atsrs(new byte[20]));
        Assert.Empty(AcpiDmar.CountByType(new byte[20]));
        var table = Table(Drhd(1, 0, 0x1000));
        "XXXX"u8.CopyTo(table);
        Assert.Empty(AcpiDmar.Structures(table));
    }

    [Fact]
    public void 舊public位置建構及解構簽名仍可使用()
    {
        var d = new DmarDrhd(1, 2, 0x1000, true, Array.Empty<(ushort Start, ushort End)>());
        var (flags, segment, address, legacyBit, legacyScopes) = d;
        Assert.Equal(1, flags);
        Assert.Equal(2, segment);
        Assert.Equal(0x1000ul, address);
        Assert.True(legacyBit);
        Assert.Empty(legacyScopes);
        var (_, _, _, rmrrScopes) = new DmarRmrr(0, 0x1000, 0x1FFF, []);
        var (_, _, atsrScopes) = new DmarAtsr(0, 0, []);
        Assert.Empty(rmrrScopes);
        Assert.Empty(atsrScopes);
    }
}

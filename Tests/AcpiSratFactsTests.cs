using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using XinSpect;

namespace XinSpect.Tests;

/// <summary>
/// SRAT 事實輸出的守門（ULTIMATE-1000 階段二 P2-007）。
/// 解碼器的逐欄位測試在 <see cref="AcpiSratTests"/>；這裡測事實層的三態與措辭。
/// </summary>
public class AcpiSratFactsTests
{
    private static readonly DateTimeOffset At = new(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void 列舉後來源失效要標ReadError而不是缺SRAT()
    {
        const string reason = "ACPI 來源於表讀取期間失效";
        var source = new ChangingAcpiTableSource(reason, true, Build(ProcAffinity(0, 0)));

        var f = Assert.Single(AcpiSratFactsService.Collect(source, At));

        Assert.Equal(FactAvailability.ReadError, f.Availability);
        Assert.Contains(reason, f.UnavailableReason);
    }

    private sealed class FakeSource(bool available, params byte[][] tables) : IAcpiTableSource
    {
        public bool Available { get; } = available;
        public string? UnavailableReason => Available ? null : "測試：來源不可用";
        public int ReadCount { get; private set; }
        public IReadOnlyList<byte[]> ReadAll() { ReadCount++; return tables; }
    }

    private static byte[] Build(params byte[][] structures)
    {
        var body = new List<byte>();
        body.AddRange(new byte[12]);
        foreach (var s in structures) body.AddRange(s);

        var table = new byte[AcpiTable.HeaderLength + body.Count];
        "SRAT"u8.CopyTo(table.AsSpan());
        BitConverter.GetBytes((uint)table.Length).CopyTo(table, 4);
        "TESTID"u8.CopyTo(table.AsSpan(10));
        body.CopyTo(table, AcpiTable.HeaderLength);
        table[36] = 1;
        table[8] = 3;
        table[9] = unchecked((byte)(-table.Sum(b => b)));
        return table;
    }

    private static byte[] ProcAffinity(uint domain, byte apicId, bool enabled = true)
    {
        var b = new byte[16];
        b[0] = 0; b[1] = 16;
        b[2] = (byte)domain;
        b[3] = apicId;
        BitConverter.GetBytes(enabled ? 1u : 0u).CopyTo(b, 4);
        b[9] = (byte)(domain >> 8);
        b[10] = (byte)(domain >> 16);
        b[11] = (byte)(domain >> 24);
        return b;
    }

    private static byte[] MemAffinity(uint domain, ulong baseAddr, ulong length, bool enabled = true)
    {
        var b = new byte[40];
        b[0] = 1; b[1] = 40;
        BitConverter.GetBytes(domain).CopyTo(b, 2);
        BitConverter.GetBytes(baseAddr).CopyTo(b, 8);
        BitConverter.GetBytes(length).CopyTo(b, 16);
        BitConverter.GetBytes(enabled ? 1u : 0u).CopyTo(b, 28);
        return b;
    }

    private static byte[] GenericAffinity(uint domain, uint handle)
    {
        var b = new byte[32];
        b[0] = 5; b[1] = 32;
        BitConverter.GetBytes(domain).CopyTo(b, 4);
        BitConverter.GetBytes(handle).CopyTo(b, 8);
        BitConverter.GetBytes(1u).CopyTo(b, 24);
        return b;
    }

    // ── 三態 ────────────────────────────────────────────────────────────

    [Fact]
    public void 來源不可用要標不支援()
    {
        var f = Assert.Single(AcpiSratFactsService.Collect(new FakeSource(false), At),
            x => x.Key == AcpiSratFactsService.SummaryKey);
        Assert.Equal(FactAvailability.NotSupported, f.Availability);
    }

    [Fact]
    public void 沒有SRAT表時要說沒有它不代表沒有NUMA()
    {
        var f = Assert.Single(AcpiSratFactsService.Collect(new FakeSource(true), At),
            x => x.Key == AcpiSratFactsService.SummaryKey);

        Assert.Equal(FactAvailability.NotApplicable, f.Availability);
        Assert.Contains("不代表沒有 NUMA", f.UnavailableReason);
        Assert.Contains("只代表韌體沒有用它描述歸屬", f.UnavailableReason);
    }

    [Fact]
    public void 表短於表頭時標讀取失敗()
    {
        var b = Build(ProcAffinity(0, 1));
        Array.Resize(ref b, AcpiTable.HeaderLength + 2);

        var f = Assert.Single(AcpiSratFactsService.Collect(new FakeSource(true, b), At),
            x => x.Key == AcpiSratFactsService.SummaryKey);
        Assert.Equal(FactAvailability.ReadError, f.Availability);
    }

    // ── 彙總 ────────────────────────────────────────────────────────────

    [Fact]
    public void 彙總要報出處理器與記憶體歸屬數()
    {
        var t = Build(ProcAffinity(0, 0), ProcAffinity(0, 1),
            MemAffinity(0, 0, 0x4000_0000));
        var s = AcpiSratFactsService.Collect(new FakeSource(true, t), At)
            .Single(f => f.Key == AcpiSratFactsService.SummaryKey);

        Assert.Equal(FactAvailability.Present, s.Availability);
        Assert.Equal(2.0, s.NumericValue);
        Assert.Contains("2 個處理器歸屬", s.Value);
        Assert.Contains("1 段記憶體歸屬", s.Value);
    }

    [Fact]
    public void 表存在但沒有任何歸屬時要指認它()
    {
        // 空表（只有一個我認不得的型別）——「被提供了卻沒有內容」值得指認。
        var unknown = new byte[] { 99, 4, 0, 0 };
        var t = Build(unknown);
        var s = AcpiSratFactsService.Collect(new FakeSource(true, t), At)
            .Single(f => f.Key == AcpiSratFactsService.SummaryKey);

        Assert.Contains("值得指認", s.Value);
        Assert.Contains("那與「沒有 NUMA」不同", s.Value);
    }

    // ── 處理器歸屬 ──────────────────────────────────────────────────────

    [Fact]
    public void 處理器歸屬要報出APIC對到哪個節點()
    {
        var t = Build(ProcAffinity(1, 8));
        var p = AcpiSratFactsService.Collect(new FakeSource(true, t), At)
            .Single(f => f.Key == AcpiSratFactsService.ProcKey);

        Assert.Equal(FactAvailability.Present, p.Availability);
        Assert.Contains("APIC 8→節點 1", p.Value);
    }

    [Fact]
    public void 有處理器標為停用時要說那是韌體自述()
    {
        var t = Build(ProcAffinity(0, 0, enabled: true), ProcAffinity(0, 1, enabled: false));
        var p = AcpiSratFactsService.Collect(new FakeSource(true, t), At)
            .Single(f => f.Key == AcpiSratFactsService.ProcKey);

        Assert.Equal(FactAvailability.Unknown, p.Availability);
        Assert.Contains("不代表 OS 不會用它們", p.UnavailableReason);
    }

    [Fact]
    public void 沒有傳統APIC歸屬時標不適用並與x2APIC互相印證()
    {
        var unknown = new byte[] { 99, 4, 0, 0 };
        var t = Build(unknown);
        var p = AcpiSratFactsService.Collect(new FakeSource(true, t), At)
            .Single(f => f.Key == AcpiSratFactsService.ProcKey);

        Assert.Equal(FactAvailability.NotApplicable, p.Availability);
        Assert.Contains("互相印證", p.UnavailableReason);
    }

    // ── 記憶體歸屬 ──────────────────────────────────────────────────────

    [Fact]
    public void 記憶體歸屬要算出大小並標節點()
    {
        // 0x4000_0000 = 1 GiB
        var t = Build(MemAffinity(2, 0x1_0000_0000, 0x4000_0000));
        var m = AcpiSratFactsService.Collect(new FakeSource(true, t), At)
            .Single(f => f.Key == AcpiSratFactsService.MemKey);

        Assert.Equal(FactAvailability.Present, m.Availability);
        Assert.Contains("節點 2", m.Value);
        Assert.Contains("1 GiB", m.Value);
    }

    [Fact]
    public void 沒有記憶體歸屬時要說它回答不了關鍵問題()
    {
        var t = Build(ProcAffinity(0, 0));
        var m = AcpiSratFactsService.Collect(new FakeSource(true, t), At)
            .Single(f => f.Key == AcpiSratFactsService.MemKey);

        Assert.Equal(FactAvailability.Unknown, m.Availability);
        Assert.Contains("回答不了", m.UnavailableReason);
        Assert.Contains("延遲解讀的關鍵", m.UnavailableReason);
    }

    // ── 鄰近域 ──────────────────────────────────────────────────────────

    [Fact]
    public void 單一鄰近域要說跨節點行為無從驗證()
    {
        var t = Build(ProcAffinity(0, 0), MemAffinity(0, 0, 0x1000));
        var d = AcpiSratFactsService.Collect(new FakeSource(true, t), At)
            .Single(f => f.Key == AcpiSratFactsService.DomainKey);

        Assert.Equal(1.0, d.NumericValue);
        Assert.Contains("無從驗證", d.Value);
        Assert.Contains("未驗證不代表可用", d.Value);
    }

    [Fact]
    public void 多個鄰近域要全部列出且不帶未驗證的說明()
    {
        var t = Build(ProcAffinity(0, 0), ProcAffinity(1, 1), MemAffinity(0, 0, 0x1000));
        var d = AcpiSratFactsService.Collect(new FakeSource(true, t), At)
            .Single(f => f.Key == AcpiSratFactsService.DomainKey);

        Assert.Equal(2.0, d.NumericValue);
        Assert.Contains("節點 0", d.Value);
        Assert.Contains("節點 1", d.Value);
        Assert.Null(d.UnavailableReason);
    }

    // ── 一般啟動器 ──────────────────────────────────────────────────────

    [Fact]
    public void 有一般啟動器時才產出那把鍵()
    {
        var withGeneric = Build(ProcAffinity(0, 0), GenericAffinity(1, 0x10000));
        var facts = AcpiSratFactsService.Collect(new FakeSource(true, withGeneric), At);
        var g = facts.Single(f => f.Key == AcpiSratFactsService.GenericKey);

        Assert.Contains("原始 16 bytes 00000100000000000000000000000000", g.Value);
        // **Present 的事實不得帶理由欄**（HardwareFact 的不變式）：說明被併進了 Value，
        // 所以這一節的斷言讀 f.Value，不是 f.UnavailableReason。
        Assert.Contains("超出處理器與記憶體", g.Value);

        // 沒有一般啟動器時，那把鍵不該出現——它是條件產出，不是固定欄位。
        var without = Build(ProcAffinity(0, 0));
        Assert.DoesNotContain(AcpiSratFactsService.GenericKey,
            AcpiSratFactsService.Collect(new FakeSource(true, without), At).Select(f => f.Key));
    }

    // ── 未收錄 ──────────────────────────────────────────────────────────

    [Fact]
    public void 未收錄型別要標Unknown()
    {
        var t = Build(ProcAffinity(0, 0), new byte[] { 99, 4, 0, 0 });
        var u = AcpiSratFactsService.Collect(new FakeSource(true, t), At)
            .Single(f => f.Key == AcpiSratFactsService.UnrecordedKey);

        Assert.Equal(FactAvailability.Unknown, u.Availability);
        Assert.Contains("型別 99", u.Value);
    }

    // ── 覆蓋申報與目錄 ──────────────────────────────────────────────────

    [Fact]
    public void SRAT要登記進解碼器覆蓋申報()
    {
        Assert.True(AcpiDeep.HasDedicatedDecoder("SRAT"));
        Assert.True(AcpiDeep.HasDedicatedDecoder("srat"));
    }

    [Fact]
    public void 所有輸出鍵都要在目錄裡()
    {
        var t = Build(ProcAffinity(0, 0), GenericAffinity(1, 0x1000));
        var catalog = FactKeyCatalog.Keys.ToHashSet(StringComparer.Ordinal);
        var unknown = AcpiSratFactsService.Collect(new FakeSource(true, t), At)
            .Select(f => f.Key).Where(k => !catalog.Contains(k)).ToList();

        Assert.True(unknown.Count == 0,
            "SRAT 事實產出了目錄裡沒有的鍵：\n" + string.Join("\n", unknown.Select(u => "  • " + u)));
    }

    [Fact]
    public void 標準完整32位元鄰近域要投影到處理器與域清單()
    {
        byte[] processor = [0, 16, 0x78, 7, 1, 0, 0, 0, 0xFE, 0x56, 0x34, 0x12, 0xAA, 0xBB, 0xCC, 0xDD];
        var facts = AcpiSratFactsService.Collect(new FakeSource(true,
            Build(processor, MemAffinity(0x1234_5678, 0, 0x1000))), At);
        var proc = facts.Single(f => f.Key == AcpiSratFactsService.ProcKey);
        Assert.Equal(FactAvailability.Present, proc.Availability);
        Assert.Contains("APIC 7→節點 305419896", proc.Value);
        var domains = facts.Single(f => f.Key == AcpiSratFactsService.DomainKey);
        Assert.Equal(1.0, domains.NumericValue);
        Assert.Contains("節點 305419896", domains.Value);
        Assert.DoesNotContain("節點 30806", domains.Value);
    }

    [Fact]
    public void 一般啟動器發布完整原始欄位與正確旗標且不宣稱已綁定裝置()
    {
        var entry = GenericAffinity(2, 0);
        entry[3] = 0;
        Convert.FromHexString("00112233445566778899AABB00000000").CopyTo(entry, 8);
        BitConverter.GetBytes(3u).CopyTo(entry, 24);
        var source = new FakeSource(true, Build(ProcAffinity(0, 1), entry));
        var actual = AcpiSratFactsService.Collect(source, At)
            .Single(f => f.Key == AcpiSratFactsService.GenericKey);
        Assert.Equal(1, source.ReadCount);
        Assert.Equal(FactAvailability.Present, actual.Availability);
        Assert.Equal(FactTrustLevel.Reported, actual.Trust);
        Assert.Equal(1.0, actual.NumericValue);
        Assert.Equal("個", actual.Unit);
        Assert.Equal(At, actual.MeasuredAtUtc);
        Assert.Contains("原始 16 bytes 00112233445566778899AABB00000000", actual.Value);
        Assert.Contains("型別 0，旗標 0x00000003", actual.Value);
        Assert.Contains("→節點 2", actual.Value);
        Assert.Contains("韌體宣告", actual.Value);
        Assert.Contains("尚未解析或綁定 OS 裝置身份", actual.Value);
        Assert.DoesNotContain("控制代碼 857870592", actual.Value);
        Assert.Null(actual.UnavailableReason);
    }

    [Fact]
    public void 一般啟動器同低32位元不同UID仍發布兩個完整原始身份()
    {
        var first = GenericAffinity(1, 0x1122_3344); first[16] = 1;
        var second = GenericAffinity(2, 0x1122_3344); second[16] = 2;
        var actual = AcpiSratFactsService.Collect(new FakeSource(true, Build(first, second)), At)
            .Single(f => f.Key == AcpiSratFactsService.GenericKey);
        Assert.Equal(2.0, actual.NumericValue);
        Assert.Contains("44332211000000000100000000000000", actual.Value);
        Assert.Contains("44332211000000000200000000000000", actual.Value);
        Assert.Contains("→節點 1", actual.Value);
        Assert.Contains("→節點 2", actual.Value);
    }

    [Theory]
    [InlineData(16)]
    [InlineData(31)]
    public void 混合表中型別5過短不可靜默消失後發布完整摘要(int length)
    {
        var bad = new byte[length]; bad[0] = 5; bad[1] = (byte)length;
        var actual = Assert.Single(AcpiSratFactsService.Collect(
            new FakeSource(true, Build(ProcAffinity(0, 1), bad)), At));
        Assert.Equal(AcpiSratFactsService.SummaryKey, actual.Key);
        Assert.Equal(FactAvailability.ReadError, actual.Availability);
        Assert.Equal(FactTrustLevel.Unknown, actual.Trust);
        Assert.Null(actual.NumericValue);
        Assert.Contains("短於 32 bytes", actual.UnavailableReason);
    }

    [Fact]
    public void 一般啟動器前綴有效但後續記錄被截斷時不發布部分計數()
    {
        var truncated = GenericAffinity(2, 1);
        Array.Resize(ref truncated, 31);
        var actual = Assert.Single(AcpiSratFactsService.Collect(
            new FakeSource(true, Build(GenericAffinity(1, 1), truncated)), At));
        Assert.Equal(FactAvailability.ReadError, actual.Availability);
        Assert.Null(actual.NumericValue);
        Assert.Contains("超出表尾", actual.UnavailableReason);
    }

    [Fact]
    public void 一般啟動器未啟用依24位移真旗標保留未知而不是控制代碼中段()
    {
        var entry = GenericAffinity(1, 0);
        BitConverter.GetBytes(1u).CopyTo(entry, 12); // 舊錯誤偏移看起來是 enabled。
        BitConverter.GetBytes(0u).CopyTo(entry, 24);
        var actual = AcpiSratFactsService.Collect(new FakeSource(true, Build(entry)), At)
            .Single(f => f.Key == AcpiSratFactsService.GenericKey);
        Assert.Equal(FactAvailability.Unknown, actual.Availability);
        Assert.Equal(FactTrustLevel.Reported, actual.Trust);
        Assert.Null(actual.NumericValue);
        Assert.Contains("旗標 0x00000000", actual.Value);
        Assert.Contains("1 筆韌體未設啟用旗標", actual.UnavailableReason);
    }

    [Fact]
    public void 一般啟動器未知型別仍明示原始欄位與未解析限制()
    {
        var entry = GenericAffinity(1, 0); entry[3] = 254;
        var actual = AcpiSratFactsService.Collect(new FakeSource(true, Build(entry)), At)
            .Single(f => f.Key == AcpiSratFactsService.GenericKey);
        Assert.Equal(FactAvailability.Unknown, actual.Availability);
        Assert.Null(actual.NumericValue);
        Assert.Contains("1 筆為未識別的裝置控制代碼型別", actual.UnavailableReason);
        Assert.Equal(FactTrustLevel.Reported, actual.Trust);
        Assert.Contains("型別 254", actual.Value);
        Assert.Contains(new string('0', 32), actual.Value);
        Assert.Contains("尚未解析", actual.Value);
        Assert.Contains("不證明裝置存在", actual.Value);
    }
}

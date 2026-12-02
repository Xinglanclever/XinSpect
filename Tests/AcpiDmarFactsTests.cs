using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using static XinSpect.Tests.DmarFormatTestData;
using Xunit;
using XinSpect;

namespace XinSpect.Tests;

/// <summary>
/// DMAR 事實輸出的守門（ULTIMATE-1000 階段二 P2-010）。
/// 解碼器的逐欄位測試在 <see cref="AcpiDmarTests"/>；這裡測事實層的三態與措辭。
/// </summary>
public class AcpiDmarFactsTests
{
    private static readonly DateTimeOffset At = new(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);

    private sealed class FakeSource(bool available, params byte[][] tables) : IAcpiTableSource
    {
        public bool Available { get; } = available;
        public string? UnavailableReason => Available ? null : "測試：來源不可用";
        public IReadOnlyList<byte[]> ReadAll() => tables;
    }

    private static byte[] Build(params byte[][] structures)
        => DmarFormatTestData.Build(0x2A, 0x01, structures);

    // ── 三態 ────────────────────────────────────────────────────────────

    [Fact]
    public void 來源不可用要標不支援()
    {
        var f = Assert.Single(AcpiDmarFactsService.Collect(new FakeSource(false), At),
            x => x.Key == AcpiDmarFactsService.SummaryKey);
        Assert.Equal(FactAvailability.NotSupported, f.Availability);
    }

    [Fact]
    public void 沒有DMAR表時要說沒有這張表不代表沒有IOMMU()
    {
        var f = Assert.Single(AcpiDmarFactsService.Collect(new FakeSource(true), At),
            x => x.Key == AcpiDmarFactsService.SummaryKey);

        Assert.Equal(FactAvailability.NotApplicable, f.Availability);
        Assert.Contains("不代表沒有 IOMMU", f.UnavailableReason);
        Assert.Contains("只代表韌體沒有用它描述範圍", f.UnavailableReason);
    }

    [Fact]
    public void 表短於表頭時標讀取失敗()
    {
        var b = Build(Drhd(1, 0, 0x1000));
        Array.Resize(ref b, AcpiTable.HeaderLength + 1);

        var f = Assert.Single(AcpiDmarFactsService.Collect(new FakeSource(true, b), At),
            x => x.Key == AcpiDmarFactsService.SummaryKey);
        Assert.Equal(FactAvailability.ReadError, f.Availability);
    }

    [Fact]
    public void 列舉後來源失效要標ReadError而不是缺DMAR()
    {
        const string reason = "ACPI 來源於表讀取期間失效";
        var source = new ChangingAcpiTableSource(reason, true, Build(Drhd(1, 0, 0x1000)));

        var f = Assert.Single(AcpiDmarFactsService.Collect(source, At));

        Assert.Equal(FactAvailability.ReadError, f.Availability);
        Assert.Contains(reason, f.UnavailableReason);
    }

    // ── 彙總 ────────────────────────────────────────────────────────────

    [Fact]
    public void 彙總要報出各項計數與三個旗標()
    {
        var t = Build(Drhd(1, 0, 0xFED90000), Rmrr(0, 0x1000, 0x1FFF));
        var facts = AcpiDmarFactsService.Collect(new FakeSource(true, t), At);
        var s = facts.Single(f => f.Key == AcpiDmarFactsService.SummaryKey);

        Assert.Equal(FactAvailability.Present, s.Availability);
        Assert.Contains("主機位址寬度 43 位元", s.Value);
        Assert.Contains("1 個硬體單位", s.Value);
        Assert.Contains("1 個保留記憶體區域", s.Value);
        Assert.Contains("中斷重映射 已宣告", s.Value);
    }

    [Fact]
    public void 未設INCLUDEALL仍可明確宣告scope且不產生DMA缺口斷言()
    {
        var t = Build(Drhd(0, 0, 0x1000, Scope(1, 0, (2, 0))));
        var facts = AcpiDmarFactsService.Collect(new FakeSource(true, t), At);
        var summary = facts.Single(f => f.Key == AcpiDmarFactsService.SummaryKey);
        var drhd = facts.Single(f => f.Key == AcpiDmarFactsService.DrhdKey);
        Assert.Equal(FactAvailability.Present, summary.Availability);
        Assert.Equal(FactTrustLevel.Reported, summary.Trust);
        Assert.Null(summary.UnavailableReason);
        Assert.DoesNotContain("不在這份表的轉譯範圍內", summary.Value);
        Assert.Equal(FactAvailability.Present, drhd.Availability);
        Assert.Contains("使用明確 scopes", drhd.Value);
        Assert.Contains("1 個 scope", drhd.Value);
        Assert.DoesNotContain("未涵蓋全機", drhd.Value);
    }

    [Fact]
    public void 沒有硬體單位時要說那只代表沒宣告轉譯範圍()
    {
        var t = Build(Rmrr(0, 0x1000, 0x1FFF));
        var facts = AcpiDmarFactsService.Collect(new FakeSource(true, t), At);

        var s = facts.Single(f => f.Key == AcpiDmarFactsService.SummaryKey);
        Assert.Contains("沒有宣告轉譯範圍", s.Value);

        var d = facts.Single(f => f.Key == AcpiDmarFactsService.DrhdKey);
        Assert.Equal(FactAvailability.Unknown, d.Availability);
        Assert.Contains("與「IOMMU 沒有運作」是兩件事", d.UnavailableReason);
    }

    // ── RMRR：例外清單 ──────────────────────────────────────────────────

    [Fact]
    public void 沒有保留區域時要說那不代表沒有其他路徑繞過轉譯()
    {
        var t = Build(Drhd(1, 0, 0x1000));
        var facts = AcpiDmarFactsService.Collect(new FakeSource(true, t), At);
        var r = facts.Single(f => f.Key == AcpiDmarFactsService.RmrrKey);

        Assert.Equal(0.0, r.NumericValue);
        Assert.Contains("不代表沒有其他路徑繞過轉譯", r.Value);
    }

    [Fact]
    public void 有保留區域時保留韌體範圍但不認證實際保護()
    {
        // 0x8F000000 ~ 0x8FFFFFFF = 0x01000000 bytes = 16 MB
        // （第一版在註解裡寫成 256 MB，而期望值也照著寫錯的那個數字填——
        //   守門抓到了算錯的人，不是算錯的程式。）
        var t = Build(Drhd(1, 0, 0x1000),
            Rmrr(0, 0x8F00_0000, 0x8FFF_FFFF, Scope(1, 0, (20, 0))));
        var facts = AcpiDmarFactsService.Collect(new FakeSource(true, t), At);
        var r = facts.Single(f => f.Key == AcpiDmarFactsService.RmrrKey);

        Assert.Equal(FactAvailability.Unknown, r.Availability);
        Assert.Contains("16.0 MB", r.Value);
        Assert.Contains("1 個 scope", r.Value);
        Assert.Null(r.NumericValue);
        Assert.Equal(FactTrustLevel.Reported, r.Trust);
        Assert.Contains("這一項只陳述韌體宣告了 RMRR", r.UnavailableReason);
        Assert.Contains("不能據此認定存在繞過路徑", r.UnavailableReason);
    }

    [Fact]
    public void 保留區域一個八byteScope只算一個()
    {
        var t = Build(Drhd(1, 0, 0x1000), Rmrr(0, 0x1000, 0x1FFF, Scope(1, 0, (20, 0))));
        var r = AcpiDmarFactsService.Collect(new FakeSource(true, t), At)
            .Single(f => f.Key == AcpiDmarFactsService.RmrrKey);

        Assert.Contains("1 個 scope", r.Value);
        Assert.DoesNotContain("2 個 scope", r.Value);
    }

    // ── 覆蓋 ────────────────────────────────────────────────────────────

    [Fact]
    public void INCLUDEALL僅是segment範圍而全機覆蓋仍Unknown()
    {
        var t = Build(Drhd(1, 1, 0x1000));
        var facts = AcpiDmarFactsService.Collect(new FakeSource(true, t), At);
        var d = facts.Single(f => f.Key == AcpiDmarFactsService.DrhdKey);
        var c = facts.Single(f => f.Key == AcpiDmarFactsService.CoverageKey);
        Assert.Contains("該 segment 全部 PCI 裝置", d.Value);
        Assert.DoesNotContain("涵蓋全機", d.Value);
        Assert.Equal(FactAvailability.Unknown, c.Availability);
        Assert.Null(c.NumericValue);
        Assert.Contains("段 1：1 個 INCLUDE_ALL 單位", c.Value);
        Assert.Contains("無法確認全機覆蓋", c.UnavailableReason);
    }

    [Fact]
    public void explicitOnly不等於已知部分覆蓋或已知DMA缺口()
    {
        var t = Build(Drhd(0, 0, 0x1000, Scope(1, 0, (2, 0)), Scope(1, 0, (20, 0))));
        var c = AcpiDmarFactsService.Collect(new FakeSource(true, t), At)
            .Single(f => f.Key == AcpiDmarFactsService.CoverageKey);
        Assert.Equal(FactAvailability.Unknown, c.Availability);
        Assert.Equal(FactTrustLevel.Reported, c.Trust);
        Assert.Null(c.NumericValue);
        Assert.Contains("段 0：0 個 INCLUDE_ALL 單位、2 個明確 scope", c.Value);
        Assert.Contains("未設旗標仍可用明確 scopes", c.UnavailableReason);
        Assert.DoesNotContain("部分覆蓋", c.UnavailableReason);
    }

    // ── 未收錄型別 ──────────────────────────────────────────────────────

    [Fact]
    public void 未收錄型別要標Unknown()
    {
        var unknown = new byte[] { 99, 0, 4, 0 };
        var t = Build(Drhd(1, 0, 0x1000), unknown);
        var u = AcpiDmarFactsService.Collect(new FakeSource(true, t), At)
            .Single(f => f.Key == AcpiDmarFactsService.UnrecordedKey);

        Assert.Equal(FactAvailability.Unknown, u.Availability);
        Assert.Contains("型別 99", u.Value);
    }

    // ── 覆蓋申報與目錄 ──────────────────────────────────────────────────

    [Fact]
    public void DMAR要登記進解碼器覆蓋申報()
    {
        Assert.True(AcpiDeep.HasDedicatedDecoder("DMAR"));
        Assert.True(AcpiDeep.HasDedicatedDecoder("dmar"));
    }

    [Fact]
    public void 所有輸出鍵都要在目錄裡()
    {
        var t = Build(Drhd(1, 0, 0x1000));
        var catalog = FactKeyCatalog.Keys.ToHashSet(StringComparer.Ordinal);
        var unknown = AcpiDmarFactsService.Collect(new FakeSource(true, t), At)
            .Select(f => f.Key).Where(k => !catalog.Contains(k)).ToList();

        Assert.True(unknown.Count == 0,
            "DMAR 事實產出了目錄裡沒有的鍵：\n" + string.Join("\n", unknown.Select(u => "  • " + u)));
    }

    [Fact]
    public void 兩個segment的includeAll不得擴張成全機保證()
    {
        var t = Build(Drhd(1, 1, 0xFED90000),
            Drhd(0, 0, 0xFED91000, Scope(1, 0, (31, 2))));
        var facts = AcpiDmarFactsService.Collect(new FakeSource(true, t), At);
        var coverage = facts.Single(f => f.Key == AcpiDmarFactsService.CoverageKey);
        Assert.Equal(FactAvailability.Unknown, coverage.Availability);
        Assert.Null(coverage.NumericValue);
        Assert.Contains("段 0：0 個 INCLUDE_ALL 單位、1 個明確 scope", coverage.Value);
        Assert.Contains("段 1：1 個 INCLUDE_ALL 單位、0 個明確 scope", coverage.Value);
        Assert.All(facts, f => Assert.DoesNotContain("涵蓋全機", f.Value));
    }

    [Theory]
    [InlineData(0, "明確列出的 root-port scopes：1 個 scope")]
    [InlineData(1, "ALL_PORTS：該 segment 全部 root ports")]
    [InlineData(128, "明確列出的 root-port scopes：1 個 scope")]
    public void ATSR旗標是能力範圍而非啟用或禁用(int flags, string expected)
    {
        var atsr = flags == 1 ? Atsr((byte)flags, 3)
            : Atsr((byte)flags, 3, Scope(2, 0, (28, 0)));
        var fact = AcpiDmarFactsService.Collect(new FakeSource(true,
            Build(Drhd(1, 0, 0x1000), atsr)), At)
            .Single(f => f.Key == AcpiDmarFactsService.AtsrKey);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Contains("段 3", fact.Value);
        Assert.Contains($"旗標 0x{flags:X2}", fact.Value);
        Assert.Contains(expected, fact.Value);
        Assert.Contains("未驗證 ATS 是否啟用", fact.Value);
        Assert.DoesNotContain("不允許 ATS", fact.Value);
        Assert.DoesNotContain("（允許 ATS）", fact.Value);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(42, 43)]
    [InlineData(255, 256)]
    public void HAW編碼先轉int加一且不捏造硬體能力驗證(int encoded, int bits)
    {
        var table = DmarFormatTestData.Build((byte)encoded, 0, Drhd(1, 0, 0x1000));
        var fact = AcpiDmarFactsService.Collect(new FakeSource(true, table), At)
            .Single(f => f.Key == AcpiDmarFactsService.SummaryKey);
        Assert.Equal(encoded, AcpiDmar.Header(table)!.Value.HostAddressWidth);
        Assert.Contains($"主機位址寬度 {bits} 位元（編碼 {encoded}）", fact.Value);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Contains("未驗證 OS 啟用或實際 DMA 保護", fact.Value);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void 合法DRHD前綴加截斷RMRR不得發布Present零(int tailLength)
    {
        byte[] rmrrHeader = [1, 0, 24, 0];
        var table = Build(Drhd(1, 0, 0xFED90000), rmrrHeader[..tailLength]);
        Assert.True(AcpiTable.TryParseHeader(table, out var header));
        Assert.True(header.ChecksumValid);
        var failure = Assert.Single(AcpiDmarFactsService.Collect(new FakeSource(true, table), At));
        Assert.Equal(AcpiDmarFactsService.SummaryKey, failure.Key);
        Assert.Equal(FactAvailability.ReadError, failure.Availability);
        Assert.Null(failure.NumericValue);
        Assert.Contains("位移 64", failure.UnavailableReason);
        Assert.Contains("已驗證前綴 1 個子結構", failure.UnavailableReason);
    }

    [Fact]
    public void 合法前綴後的壞scope也不得隱藏成完整表()
    {
        byte[] invalidScope = [1, 7, 0, 0, 0, 0, 31, 2];
        var table = Build(Drhd(1, 0, 0x1000), Drhd(0, 1, 0x2000, invalidScope));
        var fact = Assert.Single(AcpiDmarFactsService.Collect(new FakeSource(true, table), At));
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.Contains("位移 80", fact.UnavailableReason);
        Assert.Contains("已驗證前綴 1 個子結構", fact.UnavailableReason);
    }

    [Fact]
    public void 三種容器保留bus與完整path且不將hop數當scope數()
    {
        byte[] wire = [2, 10, 0, 0, 7, 0x40, 0x1C, 0, 3, 2];
        var table = Build(Drhd(0, 0, 0x1000, wire), Rmrr(0, 0x1000, 0x1FFF, wire), Atsr(0, 0, wire));
        var facts = AcpiDmarFactsService.Collect(new FakeSource(true, table), At);
        foreach (string key in new[] { AcpiDmarFactsService.DrhdKey, AcpiDmarFactsService.RmrrKey, AcpiDmarFactsService.AtsrKey })
        {
            var fact = facts.Single(f => f.Key == key);
            Assert.Contains("1 個 scope", fact.Value);
            Assert.Contains("起始 bus 0x40", fact.Value);
            Assert.Contains("列舉 ID 7", fact.Value);
            Assert.Contains("PCI path 1C.0/03.2", fact.Value);
            Assert.DoesNotContain("2 個 scope", fact.Value);
        }
    }

    [Fact]
    public void 完整合法表的Unknown值與理由經snapshot及JSON保留()
    {
        byte[] unknown = [99, 0, 4, 0];
        var table = Build(Drhd(0, 0, 0x1000, Scope(1, 0, (31, 2))),
            Rmrr(0, 0x1000, 0x1FFF, Scope(1, 0, (20, 0))), unknown);
        var facts = AcpiDmarFactsService.Collect(new FakeSource(true, table), At);
        Assert.Equal(6, facts.Count);
        Assert.All(facts.Where(f => f.Availability == FactAvailability.Unknown), f =>
        {
            Assert.False(string.IsNullOrWhiteSpace(f.Value));
            Assert.False(string.IsNullOrWhiteSpace(f.UnavailableReason));
            Assert.Null(f.NumericValue);
        });
        var snapshot = HardwareSnapshotService.Create("fixture", facts, false);
        Assert.Equal(facts.Count, snapshot.Facts.Count);
        Assert.All(snapshot.Facts, f =>
        {
            var original = facts.Single(x => x.Key == f.Key);
            Assert.Equal(original.Value, f.Value);
            Assert.Equal(original.UnavailableReason, f.UnavailableReason);
            Assert.Equal(original.Availability, f.Availability);
            Assert.Equal(original.Trust, f.Trust);
            Assert.Equal(original.NumericValue, f.NumericValue);
        });
        using var json = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        var saved = json.RootElement.GetProperty("facts");
        Assert.Equal(facts.Count, saved.GetArrayLength());
        foreach (var fact in saved.EnumerateArray())
        {
            var original = facts.Single(f => f.Key == fact.GetProperty("key").GetString());
            Assert.Equal(original.Value, fact.GetProperty("value").GetString());
            if (original.UnavailableReason is null)
                Assert.False(fact.TryGetProperty("unavailableReason", out _));
            else
                Assert.Equal(original.UnavailableReason, fact.GetProperty("unavailableReason").GetString());
            if (original.Availability == FactAvailability.Present)
                Assert.False(fact.TryGetProperty("availability", out _));
            else
                Assert.Equal(original.Availability.ToString(), fact.GetProperty("availability").GetString());
            Assert.Equal(original.Trust.ToString(), fact.GetProperty("trust").GetString());
            if (original.NumericValue is { } numeric)
                Assert.Equal(numeric, fact.GetProperty("numericValue").GetDouble());
            else
                Assert.Equal(JsonValueKind.Null, fact.GetProperty("numericValue").ValueKind);
            Assert.DoesNotContain("rejected", fact.GetProperty("key").GetString()!);
        }
    }


    [Fact]
    public void Summary的bit2是平台選入而非退出()
    {
        var table = DmarFormatTestData.Build(42, 4, Drhd(1, 0, 0x1000));
        var fact = AcpiDmarFactsService.Collect(new FakeSource(true, table), At)
            .Single(f => f.Key == AcpiDmarFactsService.SummaryKey);
        Assert.Contains("DMA 控制平台選入 有", fact.Value);
        Assert.DoesNotContain("DMA 控制平台退出", fact.Value);
        Assert.Contains("x2APIC 退出 無", fact.Value);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(35)]
    [InlineData(36)]
    [InlineData(37)]
    [InlineData(47)]
    public void 已識別DMAR簽章的短buffer是ReadError而非缺表(int length)
    {
        var table = Build(Drhd(1, 0, 0x1000));
        Array.Resize(ref table, length);
        var fact = Assert.Single(AcpiDmarFactsService.Collect(new FakeSource(true, table), At));
        Assert.Equal(AcpiDmarFactsService.SummaryKey, fact.Key);
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Null(fact.NumericValue);
        Assert.DoesNotContain("表列裡沒有 DMAR", fact.UnavailableReason);
    }

}

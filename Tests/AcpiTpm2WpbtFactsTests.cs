using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using XinSpect;

namespace XinSpect.Tests;

/// <summary>
/// TPM2 與 WPBT 表事實的守門（ULTIMATE-1000 階段二 P2-017）。
/// </summary>
public class AcpiTpm2WpbtFactsTests
{
    private static readonly DateTimeOffset At = new(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);

    /// <summary>造一張 ACPI 表：簽章 ＋ 長度 ＋ 指定的內容。</summary>
    private static byte[] Table(string signature, int totalLength, Action<byte[]>? fill = null)
    {
        var t = new byte[totalLength];
        System.Text.Encoding.ASCII.GetBytes(signature).CopyTo(t, 0);
        BitConverter.GetBytes((uint)totalLength).CopyTo(t, 4);
        fill?.Invoke(t);
        return t;
    }

    private static byte[] Tpm2(ushort platformClass, ulong address, uint method)
    {
        var t = Table("TPM2", 0x34);
        BitConverter.GetBytes(platformClass).CopyTo(t, 0x24);
        BitConverter.GetBytes(address).CopyTo(t, 0x28);
        BitConverter.GetBytes(method).CopyTo(t, 0x30);
        return t;
    }

    private static byte[] Wpbt(uint length, ulong address)
    {
        var t = Table("WPBT", 52);
        BitConverter.GetBytes(length).CopyTo(t, 0x24);
        BitConverter.GetBytes(address).CopyTo(t, 0x28);
        t[8] = 1; // WPBT revision 1.
        t[48] = 1; t[49] = 1; // Layout and type are part of the fixed 52B table.
        FixWpbtChecksum(t);
        return t;
    }

    private static void FixWpbtChecksum(byte[] table)
    {
        table[9] = 0;
        uint declared = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(table.AsSpan(4, 4));
        int length = declared <= table.Length ? (int)declared : table.Length;
        int sum = 0;
        for (int i = 0; i < length; i++) sum += table[i];
        table[9] = unchecked((byte)-sum);
    }

    // Independent 52B primary-layout vector, not produced by Wpbt(length, address).
    // header36; handoff size0x2000@36; address0x100000@40; layout1/type1/zero args@48.
    private static byte[] WpbtWire()
    {
        byte[] table =
        [
            0x57, 0x50, 0x42, 0x54, 0x34, 0x00, 0x00, 0x00,
            0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x00, 0x20, 0x00, 0x00,
            0x00, 0x00, 0x10, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x01, 0x01, 0x00, 0x00,
        ];
        FixWpbtChecksum(table);
        return table;
    }

    private static Dictionary<string, byte[]> Tables(params byte[][] tables)
        => tables.ToDictionary(
            t => System.Text.Encoding.ASCII.GetString(t, 0, 4),
            t => t, StringComparer.Ordinal);

    // ── 三態 ────────────────────────────────────────────────────────────

    [Fact]
    public void 沒有表來源時要標不支援()
    {
        var facts = AcpiTpm2WpbtFactsService.Collect(At, null);
        Assert.All(facts, f => Assert.Equal(FactAvailability.NotSupported, f.Availability));
    }

    [Fact]
    public void 沒有TPM2表要說那與沒有TPM不同()
    {
        var facts = AcpiTpm2WpbtFactsService.Collect(At, Tables(Wpbt(100, 0x1000)));
        var t = facts.Single(f => f.Key == AcpiTpm2WpbtFactsService.Tpm2Key);

        Assert.Equal(FactAvailability.NotApplicable, t.Availability);
        Assert.Contains("「韌體沒有描述 TPM 的位置」與「沒有 TPM」是不同的斷言", t.UnavailableReason);
        Assert.Contains("直接探測常見的 MMIO 位址", t.UnavailableReason);
    }

    [Fact]
    public void TPM2表長度不足要如實拒解()
    {
        var facts = AcpiTpm2WpbtFactsService.Collect(At, Tables(Table("TPM2", 40)));
        var t = facts.Single(f => f.Key == AcpiTpm2WpbtFactsService.Tpm2Key);

        Assert.Equal(FactAvailability.ReadError, t.Availability);
        Assert.Contains("如實拒解，不猜", t.UnavailableReason);
    }

    // ── TPM2 內容 ───────────────────────────────────────────────────────

    [Fact]
    public void TPM2要報出控制區域位址與韌體宣告方法()
    {
        var facts = AcpiTpm2WpbtFactsService.Collect(At,
            Tables(Tpm2(0, 0xFED40000, 7)));
        var t = facts.Single(f => f.Key == AcpiTpm2WpbtFactsService.Tpm2Key);

        Assert.Contains("客戶端（Client）", t.Value);
        Assert.Contains("0xFED40000", t.Value);
        Assert.Contains("起始方法 CRB（命令回應緩衝區）", t.Value);
        Assert.Equal((double)0xFED40000, t.NumericValue);
    }

    [Fact]
    public void 伺服器平台類別要認得()
    {
        var facts = AcpiTpm2WpbtFactsService.Collect(At,
            Tables(Tpm2(1, 0xFED40000, 2)));
        var t = facts.Single(f => f.Key == AcpiTpm2WpbtFactsService.Tpm2Key);

        Assert.Contains("伺服器（Server）", t.Value);
    }

    [Fact]
    public void TPM2要說出它是第三個獨立來源()
    {
        var facts = AcpiTpm2WpbtFactsService.Collect(At,
            Tables(Tpm2(0, 0xFED40000, 7)));
        var t = facts.Single(f => f.Key == AcpiTpm2WpbtFactsService.Tpm2Key);

        // **Present 的事實不得帶理由欄**（HardwareFact 的不變式）：說明被併進了 Value，
        // 所以這一節的斷言讀 f.Value，不是 f.UnavailableReason。
        Assert.Contains("只描述「TPM 在哪、怎麼跟它講話」", t.Value);
        Assert.Contains("tpm.*", t.Value);
        Assert.Contains("sb.tpmdev", t.Value);
        Assert.Contains("三個獨立來源並列的事實", t.Value);
    }

    [Fact]
    public void 起始方法要解出CRB()
    {
        var facts = AcpiTpm2WpbtFactsService.Collect(At,
            Tables(Tpm2(0, 0xFED40000, 7)));
        var m = facts.Single(f => f.Key == AcpiTpm2WpbtFactsService.Tpm2MethodKey);

        Assert.StartsWith("CRB（命令回應緩衝區）", m.Value);
        Assert.Equal(7.0, m.NumericValue);
    }

    [Fact]
    public void 起始方法只讀規格欄位而忽略表尾的誘餌值()
    {
        var tpm = Tpm2(0, 0xFED40000, 7);
        Array.Resize(ref tpm, 0x3C);
        BitConverter.GetBytes(2u).CopyTo(tpm, 0x38); // Old incorrect offset must not override method@0x30.
        var method = AcpiTpm2WpbtFactsService.Collect(At, Tables(tpm))
            .Single(f => f.Key == AcpiTpm2WpbtFactsService.Tpm2MethodKey);
        Assert.Equal(7d, method.NumericValue);
        Assert.StartsWith("CRB（命令回應緩衝區）", method.Value);
    }

    [Fact]
    public void 起始方法要說出協定宣告與實際可用是兩件事()
    {
        var facts = AcpiTpm2WpbtFactsService.Collect(At,
            Tables(Tpm2(0, 0xFED40000, 7)));
        var m = facts.Single(f => f.Key == AcpiTpm2WpbtFactsService.Tpm2MethodKey);

        Assert.Contains("實際可用是兩件事", m.Value);
        Assert.Contains("TBS 的回應", m.Value);
    }

    [Fact]
    public void 起始方法名稱表要涵蓋常見值()
    {
        Assert.Equal("不允許的方法（0）", AcpiTpm2WpbtFactsService.StartMethodName(0));
        Assert.Equal("保留方法（3）", AcpiTpm2WpbtFactsService.StartMethodName(3));
        Assert.Equal("記憶體映射（TIS／FIFO）", AcpiTpm2WpbtFactsService.StartMethodName(6));
        Assert.Equal("CRB（命令回應緩衝區）", AcpiTpm2WpbtFactsService.StartMethodName(7));
        Assert.Equal("CRB 搭配 ARM FF-A", AcpiTpm2WpbtFactsService.StartMethodName(15));
        Assert.Contains("方法 99", AcpiTpm2WpbtFactsService.StartMethodName(99));
    }

    [Fact]
    public void 沒有TPM2表時起始方法要標不適用()
    {
        var facts = AcpiTpm2WpbtFactsService.Collect(At, Tables(Wpbt(100, 0x1000)));
        var m = facts.Single(f => f.Key == AcpiTpm2WpbtFactsService.Tpm2MethodKey);

        Assert.Equal(FactAvailability.NotApplicable, m.Availability);
        Assert.Contains("沒有 TPM2 表", m.UnavailableReason);
    }

    // ── WPBT ────────────────────────────────────────────────────────────

    [Fact]
    public void 沒有WPBT時要說那是一件好事並說出理由()
    {
        var facts = AcpiTpm2WpbtFactsService.Collect(At,
            Tables(Tpm2(0, 0xFED40000, 7)));
        var w = facts.Single(f => f.Key == AcpiTpm2WpbtFactsService.WpbtKey);

        Assert.Equal(FactAvailability.NotApplicable, w.Availability);
        Assert.Contains("那是一件好事", w.UnavailableReason);
        Assert.Contains("要求 OS 在開機時執行韌體提供的一段程式", w.UnavailableReason);
    }

    [Fact]
    public void WPBT存在要報出映像位址與長度並標敏感()
    {
        var facts = AcpiTpm2WpbtFactsService.Collect(At, Tables(Wpbt(0x2000, 0x100000)));
        var w = facts.Single(f => f.Key == AcpiTpm2WpbtFactsService.WpbtKey);

        Assert.Equal(FactAvailability.Present, w.Availability);
        Assert.True(w.Sensitive);
        Assert.Contains("0x100000", w.Value);
        Assert.Contains("8192 bytes", w.Value);
    }

    [Fact]
    public void WPBT要說出它不是弱點但值得知道()
    {
        var facts = AcpiTpm2WpbtFactsService.Collect(At, Tables(Wpbt(0x2000, 0x100000)));
        var w = facts.Single(f => f.Key == AcpiTpm2WpbtFactsService.WpbtKey);

        Assert.Contains("本身不是弱點", w.Value);
        Assert.Contains("由韌體發起、在使用者登入前執行", w.Value);
        Assert.Contains("不解析那段映像的內容", w.Value);
    }

    [Fact]
    public void WPBT長度不足要如實拒解()
    {
        var facts = AcpiTpm2WpbtFactsService.Collect(At, Tables(Table("WPBT", 40)));
        var w = facts.Single(f => f.Key == AcpiTpm2WpbtFactsService.WpbtKey);

        Assert.Equal(FactAvailability.ReadError, w.Availability);
        Assert.Contains("如實拒解", w.UnavailableReason);
    }

    [Fact]
    public void WPBT_標準52B零Arguments保留既有投影與敏感標記()
    {
        byte[] table = WpbtWire();
        Assert.Equal(52, table.Length);
        Assert.True(AcpiTable.TryParseHeader(table, out var header));
        Assert.True(header.ChecksumValid);
        var w = AcpiTpm2WpbtFactsService.Collect(At, Tables(table))
            .Single(f => f.Key == AcpiTpm2WpbtFactsService.WpbtKey);
        Assert.Equal(FactAvailability.Present, w.Availability);
        Assert.True(w.Sensitive);
        Assert.Equal(8192d, w.NumericValue);
        Assert.Contains("0x100000", w.Value);
        Assert.Contains("8192 bytes", w.Value);
    }

    [Theory]
    [InlineData(48)]
    [InlineData(49)]
    [InlineData(50)]
    [InlineData(51)]
    public void WPBT_48到51B即使宣告與校驗和正確仍是固定區截斷(int actualLength)
    {
        byte[] table = WpbtWire();
        Array.Resize(ref table, actualLength);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(4, 4), (uint)actualLength);
        FixWpbtChecksum(table);
        Assert.True(AcpiTable.TryParseHeader(table, out var header));
        Assert.True(header.ChecksumValid);
        var w = AcpiTpm2WpbtFactsService.Collect(At, Tables(table))
            .Single(f => f.Key == AcpiTpm2WpbtFactsService.WpbtKey);
        Assert.Equal(FactAvailability.ReadError, w.Availability);
        Assert.Null(w.NumericValue);
        Assert.Contains("52", w.UnavailableReason);
        Assert.Equal("", w.Value);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(51u)]
    [InlineData(53u)]
    [InlineData(uint.MaxValue)]
    public void WPBT_宣告長度必須涵蓋固定區且不得超出來源(uint declaredLength)
    {
        byte[] table = WpbtWire();
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(4, 4), declaredLength);
        FixWpbtChecksum(table);
        var w = AcpiTpm2WpbtFactsService.Collect(At, Tables(table))
            .Single(f => f.Key == AcpiTpm2WpbtFactsService.WpbtKey);
        Assert.Equal(FactAvailability.ReadError, w.Availability);
        Assert.Null(w.NumericValue);
        Assert.Contains("宣告長度", w.UnavailableReason);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(65535)]
    public void WPBT_Arguments宣告超出有效表尾不產出Present(int argumentsLength)
    {
        byte[] table = WpbtWire();
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(table.AsSpan(50, 2), (ushort)argumentsLength);
        FixWpbtChecksum(table);
        var w = AcpiTpm2WpbtFactsService.Collect(At, Tables(table))
            .Single(f => f.Key == AcpiTpm2WpbtFactsService.WpbtKey);
        Assert.Equal(FactAvailability.ReadError, w.Availability);
        Assert.Null(w.NumericValue);
        Assert.Contains("arguments length", w.UnavailableReason);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void WPBT_Arguments恰在宣告表尾內仍保留合法表(int argumentsLength)
    {
        byte[] table = WpbtWire();
        Array.Resize(ref table, 52 + argumentsLength);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(4, 4), (uint)table.Length);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(table.AsSpan(50, 2), (ushort)argumentsLength);
        if (argumentsLength == 4) table[52] = 0x41; // UTF-16 A plus terminating NUL; no payload parsing.
        FixWpbtChecksum(table);
        var w = AcpiTpm2WpbtFactsService.Collect(At, Tables(table))
            .Single(f => f.Key == AcpiTpm2WpbtFactsService.WpbtKey);
        Assert.Equal(FactAvailability.Present, w.Availability);
        Assert.Equal(8192d, w.NumericValue);
        Assert.True(w.Sensitive);
        Assert.Contains("0x100000", w.Value);
    }

    [Fact]
    public void WPBT_Array附加內容不能替宣告範圍補Arguments()
    {
        byte[] table = WpbtWire();
        Array.Resize(ref table, 54); // Declared length remains 52.
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(table.AsSpan(50, 2), 2);
        FixWpbtChecksum(table);
        var w = AcpiTpm2WpbtFactsService.Collect(At, Tables(table))
            .Single(f => f.Key == AcpiTpm2WpbtFactsService.WpbtKey);
        Assert.Equal(FactAvailability.ReadError, w.Availability);
        Assert.Null(w.NumericValue);
        Assert.Contains("arguments length", w.UnavailableReason);
    }

    [Fact]
    public void WPBT_合法宣告表尾外的額外Buffer不參與校驗或Arguments()
    {
        byte[] table = WpbtWire();
        Array.Resize(ref table, 56);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(table.AsSpan(4, 4), 54);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(table.AsSpan(50, 2), 2);
        table[54] = 0xFF; table[55] = 0xFF;
        FixWpbtChecksum(table);
        var w = AcpiTpm2WpbtFactsService.Collect(At, Tables(table))
            .Single(f => f.Key == AcpiTpm2WpbtFactsService.WpbtKey);
        Assert.Equal(FactAvailability.Present, w.Availability);
        Assert.Equal(8192d, w.NumericValue);
    }

    [Fact]
    public void WPBT_校驗和錯誤如實拒解()
    {
        byte[] table = WpbtWire();
        table[9] ^= 1;
        var w = AcpiTpm2WpbtFactsService.Collect(At, Tables(table))
            .Single(f => f.Key == AcpiTpm2WpbtFactsService.WpbtKey);
        Assert.Equal(FactAvailability.ReadError, w.Availability);
        Assert.Null(w.NumericValue);
        Assert.Contains("校驗和", w.UnavailableReason);
    }

    [Fact]
    public void WPBT_Dictionary鍵名不能替代Wire簽章()
    {
        byte[] table = WpbtWire();
        table[0] = (byte)'X';
        FixWpbtChecksum(table);
        var w = AcpiTpm2WpbtFactsService.Collect(At,
            new Dictionary<string, byte[]> { ["WPBT"] = table })
            .Single(f => f.Key == AcpiTpm2WpbtFactsService.WpbtKey);
        Assert.Equal(FactAvailability.ReadError, w.Availability);
        Assert.Null(w.NumericValue);
    }

    // ── 鍵集合與目錄 ────────────────────────────────────────────────────

    [Fact]
    public void 失敗路徑與成功路徑的鍵集合必須相同()
    {
        var ok = AcpiTpm2WpbtFactsService.Collect(At,
            Tables(Tpm2(0, 0xFED40000, 7), Wpbt(100, 0x1000)))
            .Select(f => f.Key).OrderBy(k => k, StringComparer.Ordinal).ToList();
        var none = AcpiTpm2WpbtFactsService.Collect(At, null)
            .Select(f => f.Key).OrderBy(k => k, StringComparer.Ordinal).ToList();

        Assert.Equal(ok, none);
    }

    [Fact]
    public void 所有輸出鍵都要在目錄裡()
    {
        var catalog = FactKeyCatalog.Keys.ToHashSet(StringComparer.Ordinal);
        var facts = AcpiTpm2WpbtFactsService.Collect(At,
            Tables(Tpm2(0, 0xFED40000, 7), Wpbt(100, 0x1000)));
        var unknown = facts.Select(f => f.Key).Where(k => !catalog.Contains(k)).ToList();

        Assert.True(unknown.Count == 0,
            "TPM2／WPBT 事實產出了目錄裡沒有的鍵：\n"
            + string.Join("\n", unknown.Select(u => "  • " + u)));
    }
}

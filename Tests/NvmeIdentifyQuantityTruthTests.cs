using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Synthetic Identify buffers only; no native reads or controller-register assumptions.</summary>
public sealed class NvmeIdentifyQuantityTruthTests
{
    private const string Capacity = "容量（TNVMCAP）";
    private const string Mdts = "最大資料傳輸大小（MDTS）";

    [Theory]
    [InlineData(0UL, 1UL, "18446744073709551616")]
    [InlineData(4096UL, 1UL, "18446744073709555712")]
    [InlineData(512000000000UL, 0UL, "512000000000")]
    [InlineData(1UL, 0UL, "1")]
    [InlineData(ulong.MaxValue, 0UL, "18446744073709551615")]
    [InlineData(0UL, 0x8000000000000000UL, "170141183460469231731687303715884105728")]
    [InlineData(ulong.MaxValue, ulong.MaxValue, "340282366920938463463374607431768211455")]
    public void CapacityUsesAllSixteenUnsignedLittleEndianBytes(ulong low, ulong high, string decimalBytes)
    {
        var rows = StorageSmartService.DecodeNvmeIdentify(Raw(low, high));
        string value = Assert.Single(rows, r => r.Name == Capacity).ValueText;
        string expected = BigInteger.Parse(decimalBytes, CultureInfo.InvariantCulture).ToString("N0", CultureInfo.CurrentCulture);
        Assert.StartsWith(expected + " 位元組（≈", value);
        Assert.EndsWith(" GB）", value);
        Assert.DoesNotContain("-", value);
        AssertUnchanged(rows, StorageSmartService.DecodeNvmeIdentify(Raw(512000000000UL, 0)), Capacity);
        Assert.Equal("0x144D", rows[0].ValueText);
        Assert.Equal("Synthetic NVMe", rows[1].ValueText);
        Assert.Equal("SER-CAPACITY", rows[2].ValueText);
        Assert.Equal("FW12", rows[3].ValueText);
        Assert.Equal("3", rows[4].ValueText);
    }

    [Fact]
    public void ZeroCapacityKeepsDashAndDoesNotReadNeighborBytes()
    {
        var raw = Raw(0, 0);
        raw[279] = 0xFF;
        raw[296] = 0xFF;
        var rows = StorageSmartService.DecodeNvmeIdentify(raw);
        Assert.Equal("—", Assert.Single(rows, r => r.Name == Capacity).ValueText);
        AssertUnchanged(rows, StorageSmartService.DecodeNvmeIdentify(Raw(0, 0)), Capacity);
    }

    [Theory]
    [InlineData(1, "2")]
    [InlineData(7, "128")]
    [InlineData(31, "2147483648")]
    public void MdtsMultiplierUsesCapMinimumPageAndDoesNotInventBytes(int rawMdts, string decimalPages)
    {
        var rows = StorageSmartService.DecodeNvmeIdentify(Raw(512000000000UL, 0, (byte)rawMdts));
        string value = Assert.Single(rows, r => r.Name == Mdts).ValueText;
        string pages = ulong.Parse(decimalPages, CultureInfo.InvariantCulture).ToString("N0", CultureInfo.CurrentCulture);
        Assert.StartsWith(pages + " 頁", value);
        Assert.Contains("CAP.MPSMIN", value);
        Assert.Contains("未讀 CAP", value);
        Assert.Contains("實際位元組數未知", value);
        Assert.DoesNotContain("CC.MPS", value);
        Assert.DoesNotContain("4 KiB", value);
        AssertUnchanged(rows, StorageSmartService.DecodeNvmeIdentify(Raw(512000000000UL, 0)), Mdts);
    }

    [Fact]
    public void ZeroMdtsOnlyDeclinesAControllerLimitAndRetainsStackCaveat()
    {
        string value = Assert.Single(StorageSmartService.DecodeNvmeIdentify(Raw(1, 0, 0)), r => r.Name == Mdts).ValueText;
        Assert.Contains("控制器未宣告 MDTS 上限", value);
        Assert.Contains("MDTS=0", value);
        Assert.Contains("不代表儲存堆疊無其他限制", value);
        Assert.DoesNotContain("無限制", value);
        Assert.DoesNotContain("CC.MPS", value);
    }

    [Theory]
    [InlineData(32, "0x20")]
    [InlineData(255, "0xFF")]
    public void OutOfConventionalRangeMdtsKeepsFullRawByte(int mdts, string hex)
    {
        string value = Assert.Single(StorageSmartService.DecodeNvmeIdentify(Raw(1, 0, (byte)mdts)), r => r.Name == Mdts).ValueText;
        Assert.Equal(hex + "（慣用範圍外，如實列原始值）", value);
        Assert.DoesNotContain("頁", value);
    }

    [Fact]
    public void ShortIdentifyRetainsExistingFailureContract()
    {
        Assert.Throws<InvalidOperationException>(() => StorageSmartService.DecodeNvmeIdentify(new byte[4095]));
        Assert.Throws<InvalidOperationException>(() => StorageSmartService.DecodeNvmeIdentify(Array.Empty<byte>()));
    }

    private static byte[] Raw(ulong low, ulong high, byte mdts = 7)
    {
        var raw = new byte[4096];
        BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(0, 2), 0x144D);
        PutAscii(raw, 4, 20, "SER-CAPACITY");
        PutAscii(raw, 24, 40, "Synthetic NVMe");
        PutAscii(raw, 64, 8, "FW12");
        raw[77] = mdts;
        BinaryPrimitives.WriteUInt64LittleEndian(raw.AsSpan(280, 8), low);
        BinaryPrimitives.WriteUInt64LittleEndian(raw.AsSpan(288, 8), high);
        BinaryPrimitives.WriteUInt32LittleEndian(raw.AsSpan(516, 4), 3);
        return raw;
    }

    private static void PutAscii(byte[] raw, int offset, int length, string text)
    {
        for (int i = 0; i < length; i++) raw[offset + i] = i < text.Length ? (byte)text[i] : (byte)' ';
    }

    private static void AssertUnchanged(IReadOnlyList<SmartRow> actual, IReadOnlyList<SmartRow> baseline, string changed)
    {
        Assert.Equal(new[] { "廠商（Vendor ID）", "型號（Model）", "序號（Serial）", "韌體版本（Firmware）",
            "總命名空間數（NN）", Capacity, Mdts }, actual.Select(r => r.Name));
        Assert.Equal(baseline.Select(r => (r.Name, r.WorstText, r.RawText, r.Id, r.RawValue)),
            actual.Select(r => (r.Name, r.WorstText, r.RawText, r.Id, r.RawValue)));
        Assert.Equal(baseline.Where(r => r.Name != changed).Select(r => r.ValueText),
            actual.Where(r => r.Name != changed).Select(r => r.ValueText));
    }
}

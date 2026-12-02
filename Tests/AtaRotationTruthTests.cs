using System;
using System.Buffers.Binary;
using System.Linq;
using System.Text;
using Xunit;

namespace XinSpect.Tests;

/// <summary>ATA word217 typed classification and the actual SMART Identify row share one domain.</summary>
public sealed class AtaRotationTruthTests
{
    private const string RotationRow = "媒體旋轉率（Word 217）";

    private static void Word(byte[] data, int word, ushort value) =>
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(word * 2, 2), value);

    private static void AtaText(byte[] data, int word, int words, string text)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(text.PadRight(words * 2));
        for (int i = 0; i < words; i++)
        {
            data[2 * (word + i)] = bytes[2 * i + 1];
            data[2 * (word + i) + 1] = bytes[2 * i];
        }
    }

    private static byte[] Identify(ushort rotation, bool model = true, ushort versions = 0x0080)
    {
        var data = new byte[512];
        if (model) AtaText(data, 27, 20, "SYNTHETIC ATA ROTATION");
        AtaText(data, 10, 10, "SYNTHETIC"); AtaText(data, 23, 4, "TEST01");
        Word(data, 80, versions); Word(data, 217, rotation);
        return data;
    }

    [Theory]
    [InlineData(0x0000, false, false, "未回報")]
    [InlineData(0x0001, true, false, "SSD（無旋轉）")]
    [InlineData(0x0002, false, false, "保留／未知（raw=0x0002）")]
    [InlineData(0x0400, false, false, "保留／未知（raw=0x0400）")]
    [InlineData(0x0401, false, true, "1025 RPM")]
    [InlineData(5400, false, true, "5400 RPM")]
    [InlineData(7200, false, true, "7200 RPM")]
    [InlineData(0xFFFE, false, true, "65534 RPM")]
    [InlineData(0xFFFF, false, false, "未回報")]
    public void Word217DomainMatchesTypedClassificationAndVisibleRow(int raw, bool ssd, bool mechanical, string expected)
    {
        var data = Identify((ushort)raw);
        var typed = AtaIdentify.Decode(data);
        Assert.NotNull(typed);
        Assert.Equal((ushort)raw, typed!.RotationRate);
        Assert.Equal(ssd, typed.IsSolidState); Assert.Equal(mechanical, typed.IsMechanical);
        Assert.Equal(7, typed.AcsMajorVersion);
        var rows = StorageSmartService.DecodeAtaIdentify(data);
        string text = Assert.Single(rows, r => r.Name == RotationRow).ValueText;
        Assert.Equal(expected, text);
        if (!mechanical) Assert.DoesNotContain("RPM", text);
        Assert.Equal("SYNTHETIC ATA ROTATION", Assert.Single(rows, r => r.Name == "型號（Model）").ValueText);
        Assert.Equal("SYNTHETIC", StorageSmartService.SerialFromRows(rows));
        Assert.Equal("TEST01", Assert.Single(rows, r => r.Name == "韌體（Firmware）").ValueText);
    }

    [Fact]
    public void MissingModelMakesOnlyRotationConservativeAndKeepsRawAndOtherRows()
    {
        var data = Identify(7200, model: false);
        Assert.Null(AtaIdentify.Decode(data));
        var rows = StorageSmartService.DecodeAtaIdentify(data);
        string text = Assert.Single(rows, r => r.Name == RotationRow).ValueText;
        Assert.Contains("未知", text); Assert.Contains("0x1C20", text); Assert.DoesNotContain("RPM", text);
        Assert.Equal("SYNTHETIC", StorageSmartService.SerialFromRows(rows));
        Assert.Equal("TEST01", Assert.Single(rows, r => r.Name == "韌體（Firmware）").ValueText);
        Assert.Contains(rows, r => r.Name == "邏輯磁區大小"); Assert.Contains(rows, r => r.Name == "支援 TRIM");
    }

    [Theory]
    [InlineData(0x0000)] [InlineData(0x0040)] [InlineData(0x0080)] [InlineData(0xFFFF)]
    public void RotationProjectionDoesNotIntroduceANewVersionPolicy(int versions)
    {
        var data = Identify(7200, versions: (ushort)versions);
        Assert.True(AtaIdentify.Decode(data)!.IsMechanical);
        Assert.Equal("7200 RPM", Assert.Single(StorageSmartService.DecodeAtaIdentify(data), r => r.Name == RotationRow).ValueText);
    }
}

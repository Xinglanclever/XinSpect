using System;
using System.Buffers.Binary;
using System.Linq;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Full 512-byte Error Information responses; short managed controls do not imply native reachability.</summary>
public sealed class NvmeErrorLogTruthTests
{
    private static void Entry(byte[] log, int slot, ulong count, ushort sqid = 3, ushort cid = 33,
        ushort status = 0x000C, ulong lba = 0, uint ns = 1)
    {
        // nvme_error_log_page is a 64-byte entry with true 64-bit count and LBA, not Health's 16-byte fields.
        int p = slot * 64;
        BinaryPrimitives.WriteUInt64LittleEndian(log.AsSpan(p, 8), count);
        BinaryPrimitives.WriteUInt16LittleEndian(log.AsSpan(p + 8, 2), sqid);
        BinaryPrimitives.WriteUInt16LittleEndian(log.AsSpan(p + 10, 2), cid);
        BinaryPrimitives.WriteUInt16LittleEndian(log.AsSpan(p + 12, 2), status);
        BinaryPrimitives.WriteUInt64LittleEndian(log.AsSpan(p + 16, 8), lba);
        BinaryPrimitives.WriteUInt32LittleEndian(log.AsSpan(p + 24, 4), ns);
    }

    [Fact]
    public void EmptyFullResponseCannotEstablishLifetimeNoErrors()
    {
        var log = new byte[512];
        Assert.Empty(NvmeLogDecoder.ErrorEntries(log));
        string text = Assert.Single(StorageSmartService.DecodeNvmeErrorLog(log)).ValueText;
        Assert.Contains("沒有任何一筆", text); Assert.Contains("有效紀錄", text); Assert.Contains("本次回覆", text);
        Assert.Contains("無法據此判定完整錯誤歷史", text);
        Assert.DoesNotContain("從未", text); Assert.DoesNotContain("終身無錯", text); Assert.DoesNotContain("健康", text);
    }

    [Fact]
    public void PairFFFFKeepsOneRealErrorButDoesNotPublishOrdinaryCommandIds()
    {
        var log = new byte[512]; Entry(log, 0, 1, 0xFFFF, 0xFFFF, 0x000C, ulong.MaxValue, 0xFFFFFFFF);
        var entry = Assert.Single(NvmeLogDecoder.ErrorEntries(log));
        Assert.Equal(1UL, entry.ErrorCount); Assert.Equal(0, entry.StatusCodeType); Assert.Equal(6, entry.StatusCode);
        Assert.Equal("控制器內部錯誤", entry.StatusText);
        Assert.Contains("非特定命令", entry.QueueText); Assert.Contains("不適用", entry.QueueText);
        Assert.Contains("SQID 0xFFFF", entry.QueueText); Assert.Contains("CID 0xFFFF", entry.QueueText);
        Assert.DoesNotContain("SQ 65535", entry.QueueText); Assert.DoesNotContain("CID 65535", entry.QueueText);
        Assert.Equal("—", entry.LbaText); Assert.Equal("—", entry.NamespaceText);
        var rows = StorageSmartService.DecodeNvmeErrorLog(log);
        Assert.Equal(2, rows.Count); Assert.Contains("1 筆", rows[0].ValueText);
        Assert.Contains("控制器內部錯誤", rows[1].ValueText); Assert.Contains("SCT 0 ／ SC 0x06", rows[1].ValueText);
        Assert.Contains("SQID 0xFFFF", rows[1].ValueText);
    }

    [Theory]
    [InlineData(0, 0, "SQ 0 ／ CID 0")]
    [InlineData(3, 33, "SQ 3 ／ CID 33")]
    [InlineData(3, 0xFFFF, "SQ 3 ／ CID 65535")]
    [InlineData(0xFFFF, 33, "SQ 65535 ／ CID 33")]
    public void OnlyTheSupportedPairIsInterpretedAsNonCommandSentinel(int sqid, int cid, string expected)
    {
        var log = new byte[512]; Entry(log, 0, 1, (ushort)sqid, (ushort)cid);
        var entry = Assert.Single(NvmeLogDecoder.ErrorEntries(log));
        Assert.Equal(expected, entry.QueueText); Assert.DoesNotContain("非特定命令", entry.QueueText);
        Assert.Contains(expected, StorageSmartService.DecodeNvmeErrorLog(log)[1].ValueText);
    }

    [Fact]
    public void InvalidGarbageSlotsStayInvalidAndMixedCountsKeepExistingOrder()
    {
        var log = new byte[512];
        Entry(log, 0, 7, 0, 0); Entry(log, 1, 9, 3, 33);
        Entry(log, 2, 0, 0xFFFF, 0xFFFF, 0xFFFF, ulong.MaxValue, uint.MaxValue);
        var entries = NvmeLogDecoder.ErrorEntries(log);
        Assert.Equal(new[] { 9UL, 7UL }, entries.Select(e => e.ErrorCount));
        Assert.Equal(new[] { "SQ 3 ／ CID 33", "SQ 0 ／ CID 0" }, entries.Select(e => e.QueueText));
        var rows = StorageSmartService.DecodeNvmeErrorLog(log);
        Assert.Equal(3, rows.Count); Assert.Contains("2 筆", rows[0].ValueText);
        Assert.Contains("#9", rows[1].Name); Assert.Contains("#7", rows[2].Name);
        var garbageOnly = new byte[512]; Entry(garbageOnly, 0, 0, 0xFFFF, 0xFFFF, 0xFFFF, ulong.MaxValue, uint.MaxValue);
        Assert.Empty(NvmeLogDecoder.ErrorEntries(garbageOnly));
        Assert.Contains("本次回覆", Assert.Single(StorageSmartService.DecodeNvmeErrorLog(garbageOnly)).ValueText);
    }

    [Theory]
    [InlineData(0U)] [InlineData(0xFFFFFFFFU)] [InlineData(1U)]
    public void True64BitFieldsDoNotConsumeFollowingBytesAndApplicabilityIsPreserved(uint ns)
    {
        var log = new byte[512];
        Entry(log, 0, ulong.MaxValue, 0x1234, 0x5678, (2 << 9) | (0x81 << 1), ulong.MaxValue - 1, ns);
        log[28] = 0xAB; log[29] = 0xCD; log[30] = 0xEF; log[31] = 0xFF;
        var entry = Assert.Single(NvmeLogDecoder.ErrorEntries(log));
        Assert.Equal(ulong.MaxValue, entry.ErrorCount); Assert.Equal(ulong.MaxValue - 1, entry.Lba);
        Assert.Equal((ushort)0x1234, entry.SubmissionQueueId); Assert.Equal((ushort)0x5678, entry.CommandId);
        Assert.Equal($"{ulong.MaxValue - 1:N0}", entry.LbaText);
        Assert.Equal(ns is 0 or 0xFFFFFFFF ? "—" : "1", entry.NamespaceText);
        Assert.Equal(2, entry.StatusCodeType); Assert.Equal(0x81, entry.StatusCode);
        Assert.Equal(ulong.MaxValue, NvmeLogDecoder.Counter128Low(log, 0));
    }

    [Fact]
    public void UnknownStatusAndManagedPartialPayloadRetainExistingFallbacks()
    {
        var log = new byte[512]; Entry(log, 0, 1, status: (5 << 9) | (0xAB << 1));
        var entry = Assert.Single(NvmeLogDecoder.ErrorEntries(log));
        Assert.Equal(5, entry.StatusCodeType); Assert.Equal(0xAB, entry.StatusCode);
        Assert.Contains("SCT 5", entry.StatusText); Assert.Contains("SC 0xAB", entry.StatusText);
        Assert.Equal("—", entry.LbaText);
        Assert.Empty(NvmeLogDecoder.ErrorEntries(Array.Empty<byte>()));
        Assert.Empty(NvmeLogDecoder.ErrorEntries(new byte[63]));
        Assert.Single(NvmeLogDecoder.ErrorEntries(log[..64]));
        Assert.Single(NvmeLogDecoder.ErrorEntries(log[..65]));
    }
}

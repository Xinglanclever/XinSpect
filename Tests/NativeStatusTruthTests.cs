using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Xunit;

namespace XinSpect.Tests;

// Every native-facing dependency used here is injected. Do not call Refresh or an unbound GPU Collect.
public sealed class NativeStatusTruthTests
{
    private static readonly DateTimeOffset At = DateTimeOffset.UnixEpoch;
    private const string Private = "private-native-status-marker";

    [Fact]
    public void VdispReader_共用投影_只列舉一次且大小寫規則不變()
    {
        int calls = 0;
        var result = GpuDeepFactsService.ReadVdisp(() =>
        {
            calls++;
            return new (string?, string?)[]
            {
                ("physical GPU", "PCI\\GPU"),
                ("BASIC DISPLAY adapter", "PCI\\BASIC"),
                ("remote adapter", null),
                (null, "root\\display"),
            };
        });
        Assert.Equal(1, calls);
        Assert.Equal((4, 3), result);
    }

    [Fact]
    public void VdispReader_成功空枚舉保留真正零()
    {
        var result = GpuDeepFactsService.ReadVdisp(() => Array.Empty<(string?, string?)>());
        var fact = GpuDeepFactsService.VdispFact(At, () => result);
        Assert.Equal((0, 0), result);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Equal(0, fact.NumericValue);
        Assert.Null(fact.UnavailableReason);
    }

    [Theory]
    [InlineData(0, FactAvailability.InsufficientPrivilege)]
    [InlineData(1, FactAvailability.InsufficientPrivilege)]
    [InlineData(2, FactAvailability.InsufficientPrivilege)]
    [InlineData(3, FactAvailability.ReadError)]
    [InlineData(4, FactAvailability.ReadError)]
    [InlineData(5, FactAvailability.ReadError)]
    public void VdispReader_查詢錯誤不變成成功零_只分類直接錯誤(int kind, FactAvailability expected)
    {
        var fact = GpuDeepFactsService.VdispFact(At, () =>
            GpuDeepFactsService.ReadVdisp(() => throw ReadError(kind)));
        AssertUnavailable(fact, expected);
    }

    [Fact]
    public void VdispReader_列舉途中失敗丟棄部分結果並清理()
    {
        bool disposed = false;
        IEnumerable<(string? Name, string? PnpDeviceId)> Rows()
        {
            try
            {
                yield return ("virtual adapter", null);
                throw new IOException(Private);
            }
            finally { disposed = true; }
        }
        var fact = GpuDeepFactsService.VdispFact(At, () => GpuDeepFactsService.ReadVdisp(Rows));
        Assert.True(disposed);
        AssertUnavailable(fact, FactAvailability.ReadError);
    }

    [Fact]
    public void VdispReader_清理失敗不發布剛讀到的部分結果()
    {
        IEnumerable<(string? Name, string? PnpDeviceId)> Rows()
        {
            try { yield return ("physical GPU", null); }
            finally { throw new IOException(Private); }
        }
        var fact = GpuDeepFactsService.VdispFact(At, () => GpuDeepFactsService.ReadVdisp(Rows));
        AssertUnavailable(fact, FactAvailability.ReadError);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(1, -1)]
    [InlineData(1, 2)]
    public void VdispFact_非法計數不發布(int total, int virtualCount)
        => AssertUnavailable(GpuDeepFactsService.VdispFact(At, () => (total, virtualCount)), FactAvailability.ReadError);

    [Fact]
    public void VdispFact_提供者沒有結果仍是讀錯而非零()
        => AssertUnavailable(GpuDeepFactsService.VdispFact(At, () => null), FactAvailability.ReadError);

    [Theory]
    [InlineData(0, FactAvailability.InsufficientPrivilege)]
    [InlineData(3, FactAvailability.ReadError)]
    [InlineData(4, FactAvailability.ReadError)]
    public void VdispCollect_預算工作內保留錯誤分類(int kind, FactAvailability expected)
    {
        var fact = CollectVdisp(() => GpuDeepFactsService.ReadVdisp(() => throw ReadError(kind)));
        AssertUnavailable(fact, expected);
        Assert.DoesNotContain("沒有回來", fact.UnavailableReason);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(2, 0)]
    public void VdispCollect_完整成功的零計數不被誤拒(int total, int virtualCount)
    {
        var fact = CollectVdisp(() => (total, virtualCount));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(0, fact.NumericValue);
        Assert.Null(fact.UnavailableReason);
        Assert.Contains($"本次 WMI 提供者列舉顯示轉接器 {total} 個，其中疑似虛擬 {virtualCount} 個。", fact.Value);
        Assert.Contains("啟發式計數", fact.Value);
        Assert.Contains("不驗證實體／虛擬身分", fact.Value);
        Assert.DoesNotContain("本機就有", fact.Value);
        Assert.DoesNotContain("實體 GPU 已拔除", fact.Value);
    }

    [Fact]
    public void VdispCollect_逾時既約保留且不採稍後回傳值()
    {
        using var release = new ManualResetEventSlim(false);
        using var completed = new ManualResetEventSlim(false);
        try
        {
            var fact = CollectVdisp(() =>
            {
                try { release.Wait(); return (2, 0); }
                finally { completed.Set(); }
            }, budgetMs: 50);
            AssertUnavailable(fact, FactAvailability.ReadError);
            Assert.Contains("沒有回來", fact.UnavailableReason);
        }
        finally
        {
            release.Set();
            Assert.True(completed.Wait(TimeSpan.FromSeconds(5)), "Injected worker did not finish after release.");
        }
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(0x80000001u)]
    [InlineData(0xC0000001u)]
    public void TimerResolution_非成功status不採看似正常的out值(uint status)
    {
        var row = TimerFoundationService.ReadTimerResolutionRow(() => (status, 5000u, 156250u, 5000u));
        Assert.Equal("—", row.Value);
        Assert.Contains($"0x{status:X8}", row.Note);
        Assert.DoesNotContain("耗電", row.Note);
    }

    [Theory]
    [InlineData(0u, 156250u, 5000u)]
    [InlineData(5000u, 0u, 5000u)]
    [InlineData(5000u, 156250u, 0u)]
    public void TimerResolution_成功status但零resolution欄位不變成零ms(uint current, uint min, uint max)
    {
        var row = TimerFoundationService.ReadTimerResolutionRow(() => (0u, current, min, max));
        Assert.Equal("—", row.Value);
        Assert.Contains("零值", row.Note);
        Assert.DoesNotContain("耗電", row.Note);
    }

    [Theory]
    [InlineData(0, "拒絕存取")]
    [InlineData(3, "查詢失敗")]
    public void TimerResolution_例外顯示不可讀且不洩漏診斷(int kind, string expected)
    {
        var row = TimerFoundationService.ReadTimerResolutionRow(() => throw ReadError(kind));
        Assert.Equal("—", row.Value);
        Assert.Contains(expected, row.Note);
        Assert.DoesNotContain(Private, row.Note);
        Assert.DoesNotContain("耗電", row.Note);
    }

    [Theory]
    [InlineData(5000u, true)]
    [InlineData(9999u, true)]
    [InlineData(10000u, false)]
    [InlineData(156250u, false)]
    public void TimerResolution_保留成功讀值與100ns單位門檻(uint current, bool subMillisecond)
    {
        int calls = 0;
        var row = TimerFoundationService.ReadTimerResolutionRow(() =>
        {
            calls++;
            return (0u, current, 156250u, 5000u);
        });
        Assert.Equal(1, calls);
        Assert.Equal($"{current / 10000.0:0.00} / {156250 / 10000.0:0.00} / {5000 / 10000.0:0.00} ms", row.Value);
        Assert.Equal(subMillisecond, row.Note.Contains("低於 1 ms", StringComparison.Ordinal));
        Assert.DoesNotContain("有程式", row.Note);
    }

    private static Exception ReadError(int kind) => kind switch
    {
        0 => new UnauthorizedAccessException(Private),
        1 => new Win32Exception(5, Private),
        2 => new COMException(Private, unchecked((int)0x80070005)),
        3 => new IOException(Private),
        4 => new InvalidOperationException(Private, new UnauthorizedAccessException(Private)),
        _ => new OperationCanceledException(Private),
    };

    private static HardwareFact CollectVdisp(GpuDeepFactsService.VdispProbe probe, int budgetMs = 2000)
        => GpuDeepFactsService.Collect(At,
            vbios: () => "injected", drvChain: () => ("injected", "injected", "injected"),
            multi: () => (0, false), vdisp: probe, depth: () => 8, gpuDrvHist: () => [], budgetMs: budgetMs)
            .Single(fact => fact.Key == GpuDeepFactsService.VdispKey);

    private static void AssertUnavailable(HardwareFact fact, FactAvailability expected)
    {
        Assert.Equal(expected, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
        Assert.DoesNotContain(Private, fact.UnavailableReason);
        Assert.Empty(fact.Value);
    }
}

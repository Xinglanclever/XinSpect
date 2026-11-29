using Xunit;

namespace XinSpect.Tests;

public sealed class WinRing0MmioReaderTests
{
    [Fact]
    public void 失敗橋接必須三態並保留原因()
    {
        using var bridge = WinRing0Bridge.CreateFailed("橋接掛了");
        using var reader = new WinRing0MmioReader(bridge);
        Assert.False(bridge.MemoryReadAvailable);
        Assert.Null(bridge.ReadMemoryBlock(0xFED10000, 0x88));
        Assert.False(reader.Available);
        Assert.Null(reader.ReadBlock(0xFED10000, 0x88));
        Assert.Equal("橋接掛了", reader.LastFailReason);
    }

    [Theory]
    [InlineData(KernelBackendMode.Auto)]
    [InlineData(KernelBackendMode.SandboxOnly)]
    public void 非通用模式不得建立WinRing0或執行探測(KernelBackendMode mode)
    {
        int creates = 0, probes = 0;
        var fallback = new FakeMmio(true, true);
        var chosen = MmioBackendSelector.Select(() => { creates++; return new FakeMmio(true, true); },
            () => fallback, _ => { probes++; return true; }, () => mode);
        Assert.Same(fallback, chosen); Assert.Equal(0, creates); Assert.Equal(0, probes);
        Assert.Equal(0, fallback.ReadCount);
    }

    [Fact]
    public void 通用模式仍拒絕未綁定範圍且每次讀取重查撤銷()
    {
        var mode = KernelBackendMode.UniversalAllowed;
        int reads = 0;
        using var reader = new WinRing0MmioReader((_, length) => { reads++; return new byte[length]; }, () => mode);
        Assert.True(reader.Available);
        Assert.Null(reader.ReadBlock(0, 16)); Assert.Null(reader.ReadBlock(0x100000, 16));
        Assert.Null(reader.ReadBlock(0xFED10000, 16)); Assert.Equal(0, reads);
        var scoped = MmioRegionAccess.Bind(reader, 0xFED10000, 4096, "PCI SPIBAR fixture");
        Assert.Equal(16, scoped.ReadBlock(0xFED10020, 16)!.Length); Assert.Equal(1, reads);
        mode = KernelBackendMode.Auto;
        Assert.False(reader.Available); Assert.Null(scoped.ReadBlock(0xFED10020, 16)); Assert.Equal(1, reads);
    }

    [Theory]
    [InlineData(0xFED0FFFFUL, 16)]
    [InlineData(0xFED10FFFUL, 2)]
    [InlineData(0xFED10000UL, 0)]
    [InlineData(0xFED10000UL, -1)]
    [InlineData(0xFED10000UL, 4097)]
    [InlineData(ulong.MaxValue, 2)]
    public void 越界溢位或過大讀取在碰驅動前拒絕(ulong address, int length)
    {
        var backend = new FakeMmio(true, true);
        var scoped = MmioRegionAccess.Bind(backend, 0xFED10000, 0x1000, "PCI BAR fixture");
        Assert.Null(scoped.ReadBlock(address, length)); Assert.Equal(0, backend.ReadCount);
        Assert.Contains("範圍", scoped.LastFailReason);
    }

    [Fact]
    public void 無效來源範圍不讀取而邊界內完整4096可讀()
    {
        var backend = new FakeMmio(true, true);
        Assert.False(MmioRegionAccess.Bind(backend, ulong.MaxValue - 1, 4, "overflow").Available);
        Assert.Null(MmioRegionAccess.Bind(backend, 0, 4096, "RAM").ReadBlock(0, 16));
        Assert.Equal(0, backend.ReadCount);
        var scoped = MmioRegionAccess.Bind(backend, 0xFED10000, 4096, "BAR");
        Assert.Equal(4096, scoped.ReadBlock(0xFED10000, 4096)!.Length);
        Assert.Equal(1, backend.ReadCount);
    }

    [Fact]
    public void 主力實讀失敗才讀同一授權範圍的備援而不探低位RAM()
    {
        var primary = new FakeMmio(true, false); var fallback = new FakeMmio(true, true);
        var chosen = MmioBackendSelector.Select(() => primary, () => fallback, readMode: () => KernelBackendMode.UniversalAllowed);
        Assert.Equal(0, primary.ReadCount); Assert.Equal(0, fallback.ReadCount);
        var scoped = MmioRegionAccess.Bind(chosen, 0xFED10000, 4096, "PCI SPIBAR fixture");
        Assert.Equal(16, scoped.ReadBlock(0xFED10020, 16)!.Length);
        Assert.Equal(new[] { 0xFED10020UL }, primary.Addresses);
        Assert.Equal(primary.Addresses, fallback.Addresses);
        ((IDisposable)chosen).Dispose(); Assert.Equal(1, primary.DisposeCount); Assert.Equal(1, fallback.DisposeCount);
    }

    [Fact]
    public void 可讀主力成功時不向備援發出讀取()
    {
        var primary = new FakeMmio(true, true); var fallback = new FakeMmio(true, true);
        var chosen = MmioBackendSelector.Select(() => primary, () => fallback, readMode: () => KernelBackendMode.UniversalAllowed);
        Assert.NotNull(MmioRegionAccess.Bind(chosen, 0xFED10000, 4096, "BAR").ReadBlock(0xFED10000, 16));
        Assert.Equal(1, primary.ReadCount); Assert.Equal(0, fallback.ReadCount);
        ((IDisposable)chosen).Dispose();
    }

    [Fact]
    public void 兩者皆不可用時帶完整原因並交還資源()
    {
        var primary = new FakeMmio(false, false, "HVCI 封鎖"); var fallback = new FakeMmio(false, false, "驅動裝置不存在");
        var chosen = MmioBackendSelector.Select(() => primary, () => fallback, readMode: () => KernelBackendMode.UniversalAllowed);
        Assert.False(chosen.Available); Assert.Contains("HVCI 封鎖", chosen.UnavailableReason);
        Assert.Contains("驅動裝置不存在", chosen.UnavailableReason);
        Assert.Equal(1, primary.DisposeCount); Assert.Equal(1, fallback.DisposeCount);
    }

    private sealed class FakeMmio(bool available, bool readable, string? reason = null) : IMmioReader, IDisposable
    {
        public bool Available => available; public string? UnavailableReason => reason;
        public string? LastFailReason => readable ? null : "讀取失敗（假件）";
        public int DisposeCount { get; private set; }
        public int ReadCount => Addresses.Count;
        public List<ulong> Addresses { get; } = [];
        public byte[]? ReadBlock(ulong address, int length) { Addresses.Add(address); return readable ? new byte[length] : null; }
        public void Dispose() => DisposeCount++;
    }
}

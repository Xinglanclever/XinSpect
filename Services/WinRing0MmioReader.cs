namespace XinSpect;

/// <summary>WinRing0 MMIO requires explicit Universal mode and a source-bound region for every read.</summary>
public sealed class WinRing0MmioReader : IMmioReader, IDisposable
{
    private readonly WinRing0Bridge? _bridge;
    private readonly Func<KernelBackendMode> _readMode;
    private readonly Func<MmioReadRegion, ulong, int, byte[]?> _read;
    private string? _lastFailReason;
    private bool _disposed;
    internal const string ModeReason = "WinRing0 MMIO 需要明確選擇 Universal 模式；目前模式不載入此後端";

    public WinRing0MmioReader() : this(KernelBackendHost.CurrentMode == KernelBackendMode.UniversalAllowed
        ? WinRing0Bridge.Create() : WinRing0Bridge.CreateFailed(ModeReason)) { }

    public WinRing0MmioReader(WinRing0Bridge bridge)
    {
        _bridge = bridge; _readMode = () => KernelBackendHost.CurrentMode;
        _read = bridge.ReadMemoryRegion;
    }

    internal WinRing0MmioReader(Func<ulong, int, byte[]?> read, Func<KernelBackendMode> readMode)
    { _read = (_, address, length) => read(address, length); _readMode = readMode; }

    public bool Available => !_disposed && (_bridge is null || _bridge.MemoryReadAvailable)
        && _readMode() == KernelBackendMode.UniversalAllowed;
    public string? BackendName => "WinRing0 實體記憶體";
    public string? UnavailableReason => _disposed ? "MMIO 會話已關閉"
        : _bridge is { Available: false } ? _bridge.Error
        : _readMode() != KernelBackendMode.UniversalAllowed ? ModeReason
        : _bridge is { MemoryReadAvailable: false } ? "WinRing0 驅動未提供實體記憶體讀取" : null;
    public string? LastFailReason => _lastFailReason;

    public byte[]? ReadBlock(ulong address, int length)
    {
        _lastFailReason = !Available ? UnavailableReason : "MMIO 必須先綁定 PCI BAR／MCFG／快閃映射來源範圍";
        return null;
    }

    internal byte[]? ReadRegion(MmioReadRegion region, ulong address, int length)
    {
        _lastFailReason = null;
        if (!Available) { _lastFailReason = UnavailableReason; return null; }
        if (!region.Contains(address, length))
        { _lastFailReason = "MMIO 範圍／長度未通過來源閘門"; return null; }
        var data = _read(region, address, length);
        if (data?.Length == length) return data;
        _lastFailReason = $"MMIO 0x{address:X}+{length} 讀取失敗或短讀（{region.Source}）";
        return null;
    }
    public void Dispose() { _disposed = true; _bridge?.Dispose(); }
}

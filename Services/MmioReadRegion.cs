namespace XinSpect;

internal readonly record struct MmioReadRegion(ulong Start, ulong Length, string Source)
{
    internal const int MaxReadBytes = 4096;
    internal bool IsValid => Start != 0 && Length > 0 && Length - 1 <= ulong.MaxValue - Start
        && !string.IsNullOrWhiteSpace(Source);
    internal bool Contains(ulong address, int length) => IsValid && length is > 0 and <= MaxReadBytes
        && address >= Start && (ulong)length <= Length && address - Start <= Length - (ulong)length;
}

/// <summary>Bind each read to the PCI BAR, MCFG page or decoded flash range resolved by its producer.</summary>
internal static class MmioRegionAccess
{
    internal static IMmioReader Bind(IMmioReader reader, ulong start, ulong length, string source)
        => new BoundedReader(reader, new(start, length, source));

    private sealed class BoundedReader(IMmioReader reader, MmioReadRegion region) : IMmioReader
    {
        private string? _failure;
        public bool Available => reader.Available && region.IsValid;
        public string? UnavailableReason => !region.IsValid ? "來源宣告的 MMIO 範圍無效或溢位" : reader.UnavailableReason;
        public string? BackendName => reader.BackendName;
        public string? LastFailReason => _failure ?? reader.LastFailReason;
        public byte[]? ReadBlock(ulong address, int length)
        {
            _failure = null;
            if (!Available) { _failure = UnavailableReason; return null; }
            if (!region.Contains(address, length))
            {
                _failure = $"MMIO 讀取超出來源範圍（{region.Source}）或單次 4096 bytes 上限";
                return null;
            }
            return reader switch
            {
                WinRing0MmioReader win => win.ReadRegion(region, address, length),
                MmioFallbackReader fallback => fallback.ReadRegion(region, address, length),
                _ => reader.ReadBlock(address, length),
            };
        }
    }
}

/// <summary>Retry only the same authorized region through the fallback; never probe arbitrary RAM.</summary>
internal sealed class MmioFallbackReader(IMmioReader primary, IMmioReader fallback) : IMmioReader, IDisposable
{
    private string? _failure;
    public bool Available => primary.Available || fallback.Available;
    public string? BackendName => $"{primary.BackendName} → {fallback.BackendName}";
    public string? UnavailableReason => Available ? null : $"{primary.UnavailableReason}；{fallback.UnavailableReason}";
    public string? LastFailReason => _failure;
    public byte[]? ReadBlock(ulong address, int length)
    {
        _failure = "MMIO 必須先綁定來源宣告的範圍";
        return null;
    }
    internal byte[]? ReadRegion(MmioReadRegion region, ulong address, int length)
    {
        _failure = null;
        var first = MmioRegionAccess.Bind(primary, region.Start, region.Length, region.Source);
        if (first.ReadBlock(address, length) is { } data && data.Length == length) return data;
        var second = MmioRegionAccess.Bind(fallback, region.Start, region.Length, region.Source);
        if (second.ReadBlock(address, length) is { } backup && backup.Length == length) return backup;
        _failure = $"{first.LastFailReason ?? first.UnavailableReason ?? "主力短讀"}；{second.LastFailReason ?? second.UnavailableReason ?? "備援短讀"}";
        return null;
    }
    public void Dispose() { (primary as IDisposable)?.Dispose(); (fallback as IDisposable)?.Dispose(); }
}

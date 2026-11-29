namespace XinSpect;

/// <summary>Choose MMIO without reading arbitrary RAM. Retry actual source-bound reads through XsRegProbe.</summary>
public static class MmioBackendSelector
{
    public static IMmioReader Select(Func<IMmioReader>? primaryFactory = null,
        Func<IMmioReader>? fallbackFactory = null, Func<IMmioReader, bool>? probe = null,
        Func<KernelBackendMode>? readMode = null)
    {
        bool allowWinRing0 = (readMode ?? (() => KernelBackendHost.CurrentMode))() == KernelBackendMode.UniversalAllowed;
        var primary = allowWinRing0 ? (primaryFactory ?? (() => new WinRing0MmioReader()))()
            : new UnavailableMmioReader(WinRing0MmioReader.ModeReason);
        // Optional injected diagnostics may veto a backend; production performs no address probe.
        bool usable = primary.Available && (probe?.Invoke(primary) ?? true);
        var fallback = (fallbackFactory ?? (() => new DriverMmioReader()))();
        if (usable && fallback.Available) return new MmioFallbackReader(primary, fallback);
        if (usable) { (fallback as IDisposable)?.Dispose(); return primary; }
        string primaryReason = primary.UnavailableReason ?? primary.LastFailReason ?? "來源範圍診斷失敗";
        (primary as IDisposable)?.Dispose();
        if (fallback.Available) return fallback;
        string fallbackReason = fallback.UnavailableReason ?? "原因不明";
        (fallback as IDisposable)?.Dispose();
        return new UnavailableMmioReader($"WinRing0 實體記憶體不可用（{primaryReason}）；XsRegProbe 不可用（{fallbackReason}）");
    }
}

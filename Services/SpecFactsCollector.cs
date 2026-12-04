using System.Windows;

namespace XinSpect;

/// <summary>
/// 從執行中的檢視模型湊出 <see cref="SpecFacts"/>。
/// </summary>
/// <remarks>
/// 與 <c>UpgradeFactsCollector</c>／<c>BottleneckFactsCollector</c> 同一個分工：
/// 取值放這裡、產生文字放純函式那邊，這樣文字的規則才測得動。
/// <para>
/// 取不到就留空字串，交給 <see cref="SpecSummary"/> 統一寫成「—」——這裡不負責決定
/// 讀不到要怎麼呈現，那是文字層的事。
/// </para>
/// </remarks>
public static class SpecFactsCollector
{
    public static SpecFacts Collect(MainViewModel vm) => new()
    {
        Os = Clean(vm.System.OsName),
        OsVersion = Clean(vm.System.OsVersion),

        Cpu = Clean(vm.Cpu.Name),
        Cores = vm.Cpu.Cores,
        Threads = vm.Cpu.Threads,
        CpuMaxMHz = vm.Cpu.MaxClockMHz,

        Board = Join(Clean(vm.System.BoardVendor), Clean(vm.System.BoardModel)),
        Bios = Clean(vm.System.BiosVersion),

        RamGB = vm.Live?.MemTotalGB ?? 0,
        RamDetail = RamDetail(vm),

        Gpu = Gpu(vm),
        // This inventory does not contain a logical-volume/partition/disk identity association.
        // Leave SystemDisk unknown; capacity order cannot establish the operating-system disk.
        LargestListedDisk = LargestListedDisk(vm),
        Display = Display(),
    };

    /// <summary>記憶體清單的共同欄位與列數；不推斷完整盤點、通道或可擴充插槽。</summary>
    private static string RamDetail(MainViewModel vm)
    {
        var mods = vm.Modules;
        if (mods.Count == 0) return "";

        var types = mods.Select(m => Clean(m.MemoryType)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        string type = types is [{ Length: > 0 } commonType] ? commonType : "型別未取得一致回報";
        var rates = mods.Select(m => m.SpeedText).Distinct(StringComparer.Ordinal).ToArray();
        string rate = rates is [{ Length: > 0 } commonRate] && commonRate != "—"
            ? commonRate : "速率未取得一致回報";
        return $"{type} ・ {rate} ・ 清單 {mods.Count} 條";
    }

    /// <summary>顯示卡：優先用深度規格裡的名稱，其次用 NVML 回報的名稱。</summary>
    private static string Gpu(MainViewModel vm)
    {
        if (vm.GpuDetails.Count > 0 && Clean(vm.GpuDetails[0].Name) is { Length: > 0 } n) return n;
        return Clean(vm.GpuOc.GpuName);
    }

    /// <summary>只代表本次清單中容量最大的磁碟；沒有系統卷冊歸屬。序號不納入摘要。</summary>
    private static string LargestListedDisk(MainViewModel vm)
    {
        var disks = vm.PhysicalDisks.Where(d => d.SizeBytes > 0).OrderByDescending(d => d.SizeBytes).ToArray();
        if (disks.Length == 0) return "";
        long maximum = disks[0].SizeBytes;
        int tied = disks.Count(d => d.SizeBytes == maximum);
        double gb = maximum / 1e9;
        if (tied > 1) return $"{gb:0} GB（清單有 {tied} 顆同容量）";
        string model = Clean(disks[0].Model);
        return model.Length > 0 ? $"{model}（{gb:0} GB）" : $"{gb:0} GB（型號未取得）";
    }

    /// <summary>主顯示器的解析度。取自 WPF 的系統參數，不需要任何硬體查詢。</summary>
    private static string Display()
    {
        try
        {
            double w = SystemParameters.PrimaryScreenWidth, h = SystemParameters.PrimaryScreenHeight;
            return w > 0 && h > 0 ? $"{w:0} × {h:0}" : "";
        }
        catch { return ""; }
    }

    private static string Clean(string? s)
        => string.IsNullOrWhiteSpace(s) || s.Trim() == "—" ? "" : s.Trim();

    private static string Join(string a, string b)
        => a.Length > 0 && b.Length > 0 ? $"{a} {b}" : a.Length > 0 ? a : b;
}

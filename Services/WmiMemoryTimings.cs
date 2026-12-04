namespace XinSpect;

/// <summary>Pure Windows configured-rate projection shared by desktop startup and CLI evidence.</summary>
internal static class WmiMemoryTimings
{
    internal static MemoryTimings? Build(IReadOnlyList<MemoryModuleInfo> mods)
    {
        if (mods is { Count: > 0 })
        {
            var rates = mods.Select(m => m.ConfiguredSpeedMHz).Distinct().ToArray();
            int configured = rates.Length == 1 && rates[0] > 0 ? rates[0] : 0;
            double totalGb = mods.Sum(m => m.CapacityGB);
            bool completeCapacity = mods.All(m => double.IsFinite(m.CapacityGB) && m.CapacityGB > 0)
                && double.IsFinite(totalGb) && totalGb > 0;
            var types = mods.Select(m => m.MemoryType?.Trim() ?? "").Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            string type = types is [{ Length: > 0 } common] && common is not ("—" or "-" or "N/A") ? common : "—";
            bool knownType = type != "—";
            string prefix = knownType ? type : "記憶體";
            return new MemoryTimings
            {
                Loaded = false,   // 時序欄位沒有來源，不假裝有
                SourceText = "Windows 設定速率（WMI）",
                RateIsConfigured = true,
                RateFactTrust = FactTrustLevel.Reported,
                RateFactAvailability = configured > 0 ? FactAvailability.Present : FactAvailability.Unknown,
                RateFactReason = configured > 0 ? null : "設定速率缺漏或模組回報不一致，未取得可用的共同設定值。",
                Status = configured > 0
                    ? "已由 Windows（WMI）取得目前設定的資料速率；時序（CL／tRCD 等）WMI 不提供，"
                      + "需 SPD 直讀（以系統管理員執行）或 CPU-Z 報告才讀得到。"
                    : "Windows 已列出記憶體模組，但設定速率缺漏或不一致，未取得全清單共同設定值；時序未取得。",
                MemoryTypeText = type,
                DataRateText = configured > 0 ? $"{prefix}-{configured}（WMI 設定值）" : "—",
                DramFrequencyMHz = !knownType ? 0 : type.Contains("DDR", StringComparison.OrdinalIgnoreCase)
                    ? configured / 2.0 : configured,
                MemorySizeText = completeCapacity ? $"清單合計 {totalGb:G6} GB（{mods.Count} 條）"
                    : $"清單 {mods.Count} 條，容量未取得完整回報",
            };
        }

        return null;
    }
}

using System.Diagnostics;
using System.IO;
using System.Management;
using Microsoft.Win32;

namespace XinSpect;

/// <summary>Vol2 第 283–292 項：平台深度補充。缺少對應採集器時保留鍵並明示未支援。</summary>
/// <remarks>全部唯讀；離線表快照日期必印；DWPD 明標估計；缺失事件不等於沒有硬體問題。</remarks>
public static class PlatformDeepDiveFactsService
{
    private const string CatCpu = "處理器與平台";
    private const string CatStorage = "儲存";
    private const string CatSystem = "Windows 系統";
    private const string CatTime = "時間";
    private const string CatGame = "遊戲與顯示";
    public const string ThermalKey = "cpu.thermal.events";
    public const string WheaKey = "cm.whea.timeline";
    public const string UncoreKey = "hist.uncore.summary";
    public const string SsdFwKey = "st.fw.known";
    public const string AlignKey = "st.align.summary";
    public const string DwpdKey = "st.dwpd";
    public const string KbKnownKey = "ws.kb.known";
    public const string QpcKey = "tm.qpc.cost";
    public const string HagsKey = "gp.hags";
    public const string DvrKey = "gp.dvr.summary";
    public const string SnapshotDate = "2026-10-13";

    public sealed record ThermalState(int ThermalEvents, int WindowDays, int? CurrentThrottle);
    public sealed record WheaState(int Corrected, int Uncorrected, int Sources, DateTimeOffset? Latest);
    public sealed record UncoreState(int Samples, int MinMhz, int MaxMhz, int AvgMhz);
    public sealed record SsdFirmwareState(int Disks, int FirmwareEntries, int KnownIssues);
    public sealed record AlignState(int Partitions, int Aligned4K, int Misaligned4K, int Unknown);
    public sealed record DwpdState(int Disks, long WrittenBytes, double EstimatedDwpd, int? WarrantyYears);
    public sealed record KbKnownState(int Updates, int KnownIssues, bool TablePresent);
    public sealed record QpcState(double ApiCallsPerSecond, double ResolutionNs, double OverheadPercent);
    public sealed record HagsState(int? HagsEnabled, int? VrrEnabled, int? GameModeEnabled);
    public sealed record DvrState(int? GameDvrEnabled, int? GameBarEnabled, int Captures);
    public delegate ThermalState? ThermalProbe();
    public sealed record WheaStateProbe(WheaState State);
    public delegate WheaState? WheaProbe();
    public delegate UncoreState? UncoreProbe();
    public delegate SsdFirmwareState? SsdFirmwareProbe();
    public delegate AlignState? AlignProbe();
    public delegate DwpdState? DwpdProbe();
    public delegate KbKnownState? KbProbe();
    public delegate QpcState? QpcProbe();
    public delegate HagsState? HagsProbe();
    public delegate DvrState? DvrProbe();

    public static IReadOnlyList<HardwareFact> Collect(DateTimeOffset at) =>
    [
        ThermalFact(at), WheaFact(at), UncoreFact(at), SsdFirmwareFact(at), AlignFact(at),
        DwpdFact(at), KbKnownFact(at), QpcFact(at), HagsFact(at), DvrFact(at),
    ];

    public static HardwareFact ThermalFact(DateTimeOffset at, ThermalProbe? probe = null)
    {
        if (probe is null) return Unavailable(at, ThermalKey, CatCpu, "溫度節流事件史", FactAvailability.NotSupported, "未接入已核實熱節流語意與時間窗的來源；不能將所有 Kernel-Processor-Power 事件當熱節流");
        ThermalState? s; try { s = probe(); } catch (Exception error) { return ReadFailure(at, ThermalKey, CatCpu, "溫度節流事件史", error); }
        if (s is null) return Unavailable(at, ThermalKey, CatCpu, "溫度節流事件史", FactAvailability.ReadError, "熱節流事件讀取失敗");
        if (s.ThermalEvents < 0 || s.WindowDays <= 0 || s.CurrentThrottle is < 0 or > 1)
            return Unavailable(at, ThermalKey, CatCpu, "溫度節流事件史", FactAvailability.ReadError, "熱節流計數、時間窗或狀態無效");
        return new(ThermalKey, CatCpu, "溫度節流事件史", $"近 {s.WindowDays} 天熱事件 {s.ThermalEvents}；目前節流狀態 {Raw(s.CurrentThrottle)}。log 缺＝時間窗聲明，不代表沒發生。", "筆", "提供者熱節流事件與時間窗（只讀）", FactTrustLevel.Reported, false, at, s.ThermalEvents);
    }

    public static HardwareFact WheaFact(DateTimeOffset at, WheaProbe? probe = null)
    {
        if (probe is null) return Unavailable(at, WheaKey, CatCpu, "WHEA 錯誤時間線", FactAvailability.NotSupported, "未接入已核實修正狀態、來源數及完整性的 WHEA 摘要；不靠事件 ID 猜分類");
        WheaState? s; try { s = probe(); } catch (Exception error) { return ReadFailure(at, WheaKey, CatCpu, "WHEA 錯誤時間線", error); }
        if (s is null) return Unavailable(at, WheaKey, CatCpu, "WHEA 錯誤時間線", FactAvailability.ReadError, "WHEA 事件讀取失敗");
        long total = (long)s.Corrected + s.Uncorrected;
        if (s.Corrected < 0 || s.Uncorrected < 0 || s.Sources < 0 || s.Latest > at ||
            (total > 0 && (s.Sources == 0 || s.Latest is null)) ||
            (total == 0 && (s.Sources != 0 || s.Latest is not null)))
            return Unavailable(at, WheaKey, CatCpu, "WHEA 錯誤時間線", FactAvailability.ReadError, "WHEA 計數、來源或時間資訊不一致");
        return new(WheaKey, CatCpu, "WHEA 錯誤時間線", $"已修正 {s.Corrected}、未修正 {s.Uncorrected}、來源 {s.Sources}" + (s.Latest is null ? "；最近未回報。" : $"；最近 {s.Latest:yyyy-MM-dd HH:mm}。") + "未施測≠沒問題；不讀事件內容。", "筆", "提供者 WHEA 摘要（只讀計數）", FactTrustLevel.Reported, false, at, total);
    }

    public static HardwareFact UncoreFact(DateTimeOffset at, UncoreProbe? probe = null)
    {
        if (probe is null) return Unavailable(at, UncoreKey, CatCpu, "Uncore 頻率歷史", FactAvailability.NotSupported, "未接入 Uncore 頻率歷史；處理器登錄 ~MHz 不是 Uncore 頻率");
        UncoreState? s; try { s = probe(); } catch (Exception error) { return ReadFailure(at, UncoreKey, CatCpu, "Uncore 頻率歷史", error); }
        if (s is null) return Unavailable(at, UncoreKey, CatCpu, "Uncore 頻率歷史", FactAvailability.ReadError, "Uncore 樣本讀取失敗");
        if (s.Samples < 0 || s.MinMhz < 0 || s.MaxMhz < s.MinMhz || s.AvgMhz < s.MinMhz || s.AvgMhz > s.MaxMhz)
            return Unavailable(at, UncoreKey, CatCpu, "Uncore 頻率歷史", FactAvailability.ReadError, "Uncore 樣本數或頻率範圍無效");
        if (s.Samples == 0) return Unavailable(at, UncoreKey, CatCpu, "Uncore 頻率歷史", FactAvailability.Unknown, "未取得 Uncore 歷史樣本");
        return new(UncoreKey, CatCpu, "Uncore 頻率歷史", $"樣本 {s.Samples}；最小 {s.MinMhz} MHz、最大 {s.MaxMhz} MHz、平均 {s.AvgMhz} MHz。只讀 PMU 讀數；來源與平台白名單由提供者確認。", "MHz", "提供者 Uncore PMU 歷史樣本（唯讀）", FactTrustLevel.Measured, false, at, s.AvgMhz);
    }

    public static HardwareFact SsdFirmwareFact(DateTimeOffset at, SsdFirmwareProbe? probe = null)
    {
        if (probe is null) return Unavailable(at, SsdFwKey, CatStorage, "SSD 韌體已知問題", FactAvailability.NotSupported, "未接入 SSD 身份與韌體問題表比對；磁碟列舉不能證明零項問題");
        SsdFirmwareState? s; try { s = probe(); } catch (Exception error) { return ReadFailure(at, SsdFwKey, CatStorage, "SSD 韌體已知問題", error); }
        if (s is null) return Unavailable(at, SsdFwKey, CatStorage, "SSD 韌體已知問題", FactAvailability.ReadError, "韌體樣本讀取失敗");
        if (s.Disks < 0 || s.FirmwareEntries < 0 || s.KnownIssues < 0 || (s.Disks == 0 && s.KnownIssues > 0))
            return Unavailable(at, SsdFwKey, CatStorage, "SSD 韌體已知問題", FactAvailability.ReadError, "磁碟、表項或命中計數無效");
        if (s.FirmwareEntries == 0) return Unavailable(at, SsdFwKey, CatStorage, "SSD 韌體已知問題", FactAvailability.Unknown, "未提供可比對的韌體問題表；無表不代表沒有問題");
        return new(SsdFwKey, CatStorage, "SSD 韌體已知問題", $"磁碟 {s.Disks}、韌體條目 {s.FirmwareEntries}、已知問題 {s.KnownIssues}；快照日期 {SnapshotDate}。表過期明說，查無不代填。", "項", "提供者 SSD 身份與離線表比對（唯讀）", FactTrustLevel.Reported, false, at, s.Disks);
    }

    public static HardwareFact AlignFact(DateTimeOffset at, AlignProbe? probe = null)
    {
        AlignState? s; try { s = (probe ?? new AlignProbe(ReadAlign))(); } catch (Exception error) { return ReadFailure(at, AlignKey, CatStorage, "分區起點 4K 對齊", error); }
        if (s is null) return Unavailable(at, AlignKey, CatStorage, "分區起點 4K 對齊", FactAvailability.ReadError, "分區配置讀取失敗；不發布部分計數");
        if (s.Partitions < 0 || s.Aligned4K < 0 || s.Misaligned4K < 0 || s.Unknown < 0 ||
            (long)s.Aligned4K + s.Misaligned4K + s.Unknown != s.Partitions)
            return Unavailable(at, AlignKey, CatStorage, "分區起點 4K 對齊", FactAvailability.ReadError, "分區計數不完整或不一致");
        return new(AlignKey, CatStorage, "分區起點 4K 對齊", $"分割區 {s.Partitions}：4K 對齊 {s.Aligned4K}、未對齊 {s.Misaligned4K}、未知 {s.Unknown}。未對齊是效能風險面不是故障；不代表實體扇區或 erase block 對齊。", "個", "Win32_DiskPartition.StartingOffset（唯讀）", FactTrustLevel.Reported, false, at, s.Partitions);
    }

    private static AlignState ReadAlign()
    {
        int parts = 0, aligned = 0, mis = 0, unknown = 0;
        using var searcher = new ManagementObjectSearcher("SELECT StartingOffset FROM Win32_DiskPartition");
        using var rows = searcher.Get();
        foreach (ManagementObject row in rows) using (row)
        {
            parts++;
            if (row["StartingOffset"] is not { } raw) { unknown++; continue; }
            ulong offset = Convert.ToUInt64(raw);
            if (offset % 4096 == 0) aligned++; else mis++;
        }
        return new(parts, aligned, mis, unknown);
    }

    public static HardwareFact DwpdFact(DateTimeOffset at, DwpdProbe? probe = null)
    {
        if (probe is null) return Unavailable(at, DwpdKey, CatStorage, "DWPD 計算", FactAvailability.NotSupported, "未接入具有磁碟身份、寫入量與 DWPD 分母的來源；不以固定零值假裝成功");
        DwpdState? s; try { s = probe(); } catch (Exception error) { return ReadFailure(at, DwpdKey, CatStorage, "DWPD 計算", error); }
        if (s is null) return Unavailable(at, DwpdKey, CatStorage, "DWPD 計算", FactAvailability.ReadError, "寫入量樣本讀取失敗");
        if (s.Disks < 0 || s.WrittenBytes < 0 || !double.IsFinite(s.EstimatedDwpd) || s.EstimatedDwpd < 0 ||
            s.WarrantyYears is <= 0 || (s.WrittenBytes == 0 && s.EstimatedDwpd != 0))
            return Unavailable(at, DwpdKey, CatStorage, "DWPD 計算", FactAvailability.ReadError, "DWPD 計數、估計值或保固年數無效");
        if (s.Disks == 0) return Unavailable(at, DwpdKey, CatStorage, "DWPD 計算", FactAvailability.Unknown, "沒有已確認的磁碟樣本；不由零筆推斷硬體不存在");
        return new(DwpdKey, CatStorage, "DWPD 計算", $"磁碟 {s.Disks}、累計寫入 {s.WrittenBytes} bytes、提供者估計 DWPD {s.EstimatedDwpd:0.###}、保固 {Raw(s.WarrantyYears)} 年。明標估計；本接縫未提供容量或時間分母，未獨立重算，不作壽命保證。", "DWPD", "提供者預先估計（容量與期間分母未獨立驗證）", FactTrustLevel.Derived, false, at, s.EstimatedDwpd);
    }

    public static HardwareFact KbKnownFact(DateTimeOffset at, KbProbe? probe = null)
    {
        if (probe is null) return Unavailable(at, KbKnownKey, CatSystem, "KB 已知問題表", FactAvailability.NotSupported, "未接入更新與已知問題表比對；QFE 列舉不是完整 Windows Update history");
        KbKnownState? s; try { s = probe(); } catch (Exception error) { return ReadFailure(at, KbKnownKey, CatSystem, "KB 已知問題表", error); }
        if (s is null) return Unavailable(at, KbKnownKey, CatSystem, "KB 已知問題表", FactAvailability.ReadError, "更新樣本讀取失敗");
        if (s.Updates < 0 || s.KnownIssues < 0 || (s.Updates == 0 && s.KnownIssues > 0)) return Unavailable(at, KbKnownKey, CatSystem, "KB 已知問題表", FactAvailability.ReadError, "更新或問題計數無效");
        if (!s.TablePresent) return Unavailable(at, KbKnownKey, CatSystem, "KB 已知問題表", FactAvailability.Unknown, "已知問題表缺失；不能發布零命中");
        return new(KbKnownKey, CatSystem, "KB 已知問題表", $"已安裝更新 {s.Updates}、離線表命中 {s.KnownIssues}、表存在 {s.TablePresent}；快照日期 {SnapshotDate}。查無不代填。", "項", "提供者更新與離線表比對（唯讀）", FactTrustLevel.Reported, false, at, s.Updates);
    }

    public static HardwareFact QpcFact(DateTimeOffset at, QpcProbe? probe = null)
    {
        if (probe is null) return ReadQpcSample(at);
        QpcState? s; try { s = probe(); } catch (Exception error) { return ReadFailure(at, QpcKey, CatTime, "QPC 成本基準", error); }
        if (s is null) return Unavailable(at, QpcKey, CatTime, "QPC 成本基準", FactAvailability.ReadError, "QPC 成本樣本讀取失敗");
        if (!double.IsFinite(s.ApiCallsPerSecond) || s.ApiCallsPerSecond <= 0 || !double.IsFinite(s.ResolutionNs) || s.ResolutionNs <= 0 ||
            !double.IsFinite(s.OverheadPercent) || s.OverheadPercent < 0 || s.OverheadPercent > 100)
            return Unavailable(at, QpcKey, CatTime, "QPC 成本基準", FactAvailability.ReadError, "QPC 速率與 tick 期間須為有限正值，百分比須在 0–100");
        return new(QpcKey, CatTime, "QPC 成本基準", $"每秒呼叫約 {s.ApiCallsPerSecond:N0} 次、計時器 tick 期間 {s.ResolutionNs:0.###} ns、提供者開銷約 {s.OverheadPercent:0.##}%。tick 期間不等於實測解析度；百分比基準由提供者定義，量測結果非長期保證。", "calls/s", "提供者 QPC 成本樣本（唯讀）", FactTrustLevel.Measured, false, at, s.ApiCallsPerSecond);
    }

    private static HardwareFact ReadQpcSample(DateTimeOffset at)
    {
        try
        {
            long frequency = Stopwatch.Frequency;
            if (frequency <= 0) throw new InvalidDataException("計時器頻率無效");
            const int calls = 100_000; // Preserve the existing bounded sampling workload.
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < calls; i++) _ = Stopwatch.GetTimestamp();
            double seconds = Stopwatch.GetElapsedTime(start).TotalSeconds;
            double rate = calls / seconds;
            if (seconds <= 0 || !double.IsFinite(rate) || rate <= 0)
                throw new InvalidDataException("計時器取樣期間無效");
            double nominalTickNs = 1_000_000_000d / frequency;
            return new(QpcKey, CatTime, "QPC 呼叫取樣",
                $"{calls:N0} 次呼叫的迴圈吞吐約 {rate:N0} calls/s；計時器頻率 {frequency} Hz、標稱 tick 期間 {nominalTickNs:0.###} ns。含迴圈與計時成本，非純 API 延遲；未校準開銷百分比，tick 期間不是實測解析度。量測結果非長期保證。",
                "calls/s", "Stopwatch.GetTimestamp / Frequency（本機有界取樣）", FactTrustLevel.Measured, false, at, rate);
        }
        catch (Exception error) { return ReadFailure(at, QpcKey, CatTime, "QPC 呼叫取樣", error); }
    }

    public static HardwareFact HagsFact(DateTimeOffset at, HagsProbe? probe = null)
    {
        HagsState? s; try { s = (probe ?? new HagsProbe(ReadHags))(); } catch (Exception error) { return ReadFailure(at, HagsKey, CatGame, "HAGS／VRR／遊戲模式事實", error); }
        if (s is null) return Unavailable(at, HagsKey, CatGame, "HAGS／VRR／遊戲模式事實", FactAvailability.ReadError, "GPU 排程設定讀取失敗");
        if (s.HagsEnabled is < 0 or > 2 || s.VrrEnabled is < 0 or > 1 || s.GameModeEnabled is < 0 or > 1)
            return Unavailable(at, HagsKey, CatGame, "HAGS／VRR／遊戲模式事實", FactAvailability.ReadError, "設定不在已知列舉範圍");
        if (s.HagsEnabled is null && s.VrrEnabled is null && s.GameModeEnabled is null)
            return Unavailable(at, HagsKey, CatGame, "HAGS／VRR／遊戲模式事實", FactAvailability.Unknown, "未讀到可解釋的設定；缺值不能判定停用");
        return new(HagsKey, CatGame, "HAGS／VRR／遊戲模式事實", $"HAGS 設定 {Raw(s.HagsEnabled)}、VRR 設定 {Raw(s.VrrEnabled)}、遊戲模式設定 {Raw(s.GameModeEnabled)}。只讀登錄事實，不切換；設定不等於功能正在生效。", "", "GraphicsDrivers／GameBar 登錄（唯讀）", FactTrustLevel.Reported, false, at);
    }

    private static HagsState ReadHags() => new(
        ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode"),
        // DirectXUserGlobalSettings is a string, not a VRR DWORD; no verified VRR decoder is wired here.
        null, ReadDword(Registry.CurrentUser, @"SOFTWARE\Microsoft\GameBar", "AutoGameModeEnabled"));

    public static HardwareFact DvrFact(DateTimeOffset at, DvrProbe? probe = null)
    {
        if (probe is null) return ReadDvrSettings(at);
        DvrState? s; try { s = probe(); } catch (Exception error) { return ReadFailure(at, DvrKey, CatGame, "Game DVR 清單", error); }
        if (s is null) return Unavailable(at, DvrKey, CatGame, "Game DVR 清單", FactAvailability.ReadError, "Game DVR 樣本讀取失敗");
        if (s.GameDvrEnabled is < 0 or > 1 || s.GameBarEnabled is < 0 or > 1 || s.Captures < 0)
            return Unavailable(at, DvrKey, CatGame, "Game DVR 清單", FactAvailability.ReadError, "Game DVR 設定或檔案計數無效");
        return new(DvrKey, CatGame, "Game DVR 清單", $"Game DVR {Raw(s.GameDvrEnabled)}、Game Bar {Raw(s.GameBarEnabled)}、擷取檔 {s.Captures}。只讀狀態；不列遊戲名稱或檔案。", "個", "提供者 GameBar／Captures 完整清單（唯讀）", FactTrustLevel.Reported, false, at);
    }

    private static HardwareFact ReadDvrSettings(DateTimeOffset at)
    {
        try
        {
            int? appCapture = ReadDword(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled");
            int? gameBar = ReadDword(Registry.CurrentUser, @"SOFTWARE\Microsoft\GameBar", "UseNexusForGameBarEnabled");
            if (appCapture is < 0 or > 1 || gameBar is < 0 or > 1)
                throw new InvalidDataException("擷取設定不在已知列舉範圍");
            if (appCapture is null && gameBar is null)
                return Unavailable(at, DvrKey, CatGame, "Game DVR 設定", FactAvailability.Unknown, "未讀到 Game DVR／Game Bar 設定；擷取檔清單未列舉");
            return new(DvrKey, CatGame, "Game DVR 設定",
                $"Game DVR 設定 {Raw(appCapture)}、Game Bar 按鈕設定 {Raw(gameBar)}；擷取檔數未知（未列舉）。只讀登錄設定，不代表目前正在擷取；不列遊戲名稱或檔案。",
                "", "HKCU GameDVR／GameBar DWORD（唯讀；未列舉擷取檔）", FactTrustLevel.Reported, false, at);
        }
        catch (Exception error) { return ReadFailure(at, DvrKey, CatGame, "Game DVR 設定", error, "擷取檔清單未列舉"); }
    }

    private static int? ReadDword(RegistryKey root, string path, string name)
    {
        using var key = root.OpenSubKey(path);
        object? value = key?.GetValue(name);
        if (value is null) return null;
        if (value is int number && key!.GetValueKind(name) == RegistryValueKind.DWord) return number;
        throw new InvalidDataException("登錄設定並非 DWORD");
    }

    private static HardwareFact ReadFailure(DateTimeOffset at, string key, string category, string name,
        Exception error, string detail = "")
    {
        bool denied = error is UnauthorizedAccessException or System.Security.SecurityException ||
            error is ManagementException { ErrorCode: ManagementStatus.AccessDenied } ||
            error.HResult == unchecked((int)0x80070005); // E_ACCESSDENIED from native/COM providers.
        return Unavailable(at, key, category, name,
            denied ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError,
            (denied ? "來源存取遭拒；未發布值。" : "來源讀取失敗；未發布值。") + detail);
    }

    private static string Raw(int? v) => v?.ToString() ?? "未知（未讀取或未設定）";
    private static HardwareFact Unavailable(DateTimeOffset at, string key, string category, string name, FactAvailability availability, string reason)
        => new(key, category, name, availability == FactAvailability.Unknown ? HardwareSnapshotService.UnknownStatusValue : "", "", "本機唯讀探測", FactTrustLevel.Unknown, false, at, null, availability, reason);
}

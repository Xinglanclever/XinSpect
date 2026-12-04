using System.Collections.ObjectModel;
using System.Runtime.InteropServices;

namespace XinSpect;

/// <summary>一列計時器地基資訊。</summary>
public sealed class TimerFoundationRow
{
    public TimerFoundationRow(string key, string value, string note) { Key = key; Value = value; Note = note; }
    public string Key { get; }
    public string Value { get; }
    public string Note { get; }
}

/// <summary>
/// 計時器資訊：QPC 計數頻率、既有登錄值、系統計時器解析度與 Invariant TSC 宣告。
/// 登錄值未核對 BCD，不能辨識實際 QPC 時間源或認證量測精度。
/// </summary>
public sealed class TimerFoundationService : ObservableObject
{
    [DllImport("ntdll.dll")]
    private static extern uint NtQueryTimerResolution(out uint minRes, out uint maxRes, out uint currentRes);

    [DllImport("kernel32.dll")]
    private static extern bool QueryPerformanceFrequency(out long frequency);

    private bool _loading;
    public bool IsLoading { get => _loading; private set { if (SetProperty(ref _loading, value)) OnPropertyChanged(nameof(CanRefresh)); } }
    public bool CanRefresh => !_loading;

    private string _status = "尚未讀取。";
    public string Status { get => _status; private set => SetProperty(ref _status, value); }

    public ObservableCollection<TimerFoundationRow> Rows { get; } = [];

    public void Refresh()
    {
        if (_loading) return;
        _ = RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        IsLoading = true;
        Status = "讀取中…";
        Rows.Clear();
        try
        {
            var rows = await Task.Run(Collect);
            Rows.Clear();
            foreach (var r in rows) Rows.Add(r);
            Status = "讀取完成。";
        }
        catch (Exception ex)
        {
            Status = "讀取失敗：" + ex.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }

    private List<TimerFoundationRow> Collect()
    {
        var rows = ReadQpcRows(QueryQpcFrequency, ReadRegistryValue);

        // 計時器解析度（NtQueryTimerResolution，單位 100 ns）
        rows.Add(ReadTimerResolutionRow(QueryTimerResolution));

        // Invariant TSC（CPUID 0x80000007 EDX bit 8）
        rows.Add(ReadInvariantTscRow());

        return rows;
    }

    internal static TimerFoundationRow ReadInvariantTscRow(
        Func<uint, (uint Eax, uint Edx)>? read = null)
        => new("Invariant TSC", PlatformTrustDecoder.DescribeInvariantTsc(
            FinalInventoryFactsService.ReadInvariantTsc(read)), "");

    // QPF reports counts/second, not necessarily the underlying oscillator's rate.
    // Microsoft: QueryPerformanceFrequency; Acquiring high-resolution time stamps.
    internal static List<TimerFoundationRow> ReadQpcRows(
        Func<(bool Success, long Frequency)> queryFrequency,
        Func<string, object?> readRegistry)
    {
        var rows = new List<TimerFoundationRow> { ReadQpcFrequencyRow(queryFrequency) };
        string clock = ReadRegistrySetting("useplatformclock", readRegistry);
        string tick = ReadRegistrySetting("useplatformtick", readRegistry);
        rows.Add(new TimerFoundationRow("QPC 時間源", "未核實",
            "Windows 選擇 QPC 時間源；本頁未讀取 BCD 或辨識實際硬體，不能由設定值判定時間源或量測精度。\n" +
            $"登錄值（未核對 BCD）：useplatformclock={clock}；useplatformtick={tick}。"));
        return rows;
    }

    private static TimerFoundationRow ReadQpcFrequencyRow(Func<(bool Success, long Frequency)> query)
    {
        const string key = "QPC 頻率";
        try
        {
            var (success, frequency) = query();
            if (!success)
                return new(key, "—", "QueryPerformanceFrequency 未成功；未取得可用頻率。");
            if (frequency <= 0)
                return new(key, "—", "QueryPerformanceFrequency 回應含非正頻率；未發布讀值。");
            return new(key, $"{frequency:N0} Hz",
                "QueryPerformanceFrequency 回報的計數頻率；不是硬體時鐘頻率或量測精度的認證。");
        }
        catch (Exception error)
        {
            return new(key, "—", IsAccessDenied(error)
                ? "QPC 頻率查詢遭拒絕存取；未取得可用讀值。"
                : "QPC 頻率查詢失敗；未取得可用讀值。");
        }
    }

    private static string ReadRegistrySetting(string name, Func<string, object?> read)
    {
        try
        {
            return read(name) switch
            {
                null => "未找到此登錄值",
                int raw => $"DWORD 0x{unchecked((uint)raw):X8} ({unchecked((uint)raw)})",
                _ => "非 DWORD（未解讀）",
            };
        }
        catch (Exception error)
        {
            return IsAccessDenied(error) ? "登錄值讀取遭拒絕" : "登錄值讀取失敗";
        }
    }

    private static object? ReadRegistryValue(string name)
    {
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\kernel");
        return key?.GetValue(name, null, Microsoft.Win32.RegistryValueOptions.DoNotExpandEnvironmentNames);
    }

    private static (bool Success, long Frequency) QueryQpcFrequency()
    {
        bool success = QueryPerformanceFrequency(out long frequency);
        return (success, frequency);
    }

    internal static TimerFoundationRow ReadTimerResolutionRow(
        Func<(uint Status, uint Current, uint Min, uint Max)> read)
    {
        const string key = "系統計時器解析度（目前/最小/最大）";
        try
        {
            var (status, cur, min, max) = read();
            if (status != 0)
                return new TimerFoundationRow(key, "—", $"NtQueryTimerResolution 未成功（NTSTATUS 0x{status:X8}）；未取得可用讀值");
            if (cur == 0 || min == 0 || max == 0)
                return new TimerFoundationRow(key, "—", "計時器解析度回應含無效的零值；未發布讀值");
            return new TimerFoundationRow(key,
                $"{cur / 10000.0:0.00} / {min / 10000.0:0.00} / {max / 10000.0:0.00} ms",
                cur < 10000 ? "目前系統計時器解析度低於 1 ms（可能增加耗電；未判定要求來源）" : "");
        }
        catch (Exception error)
        {
            return new TimerFoundationRow(key, "—", IsAccessDenied(error)
                ? "計時器解析度查詢遭拒絕存取；未取得可用讀值" : "計時器解析度查詢失敗；未取得可用讀值");
        }
    }

    private static bool IsAccessDenied(Exception error)
        => error is UnauthorizedAccessException or System.Security.SecurityException
            || error is System.ComponentModel.Win32Exception { NativeErrorCode: 5 }
            || unchecked((uint)error.HResult) == 0x80070005u;

    private static (uint Status, uint Current, uint Min, uint Max) QueryTimerResolution()
    {
        uint status = NtQueryTimerResolution(out uint min, out uint max, out uint cur);
        return (status, cur, min, max);
    }
}

/// <summary>CPUID 相關純函式（單元測試涵蓋）。</summary>
public static class CpuIdDecoder2
{
    /// <summary>leaf 0x80000007 EDX bit 8 ＝ Invariant TSC 支援。</summary>
    public static bool InvariantTscSupported()
        => FinalInventoryFactsService.ReadInvariantTsc() == true;
}

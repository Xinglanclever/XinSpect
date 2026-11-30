using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Management;
using System.Xml;
using System.Xml.Linq;

namespace XinSpect;

/// <summary>
/// WP26 開機計時（usermode）：開機耗時取自 Diagnostics-Performance 事件記錄 Event 100 的
/// BootTime 屬性（毫秒）——Windows 開機時自己量的，本工具只解讀、**不評級**（快慢是使用者的判斷）；
/// 最近一筆完整事件不保證屬於目前這次開機；事件記錄時間另列，最近開機時間戳取
/// Win32_OperatingSystem.LastBootUpTime。事件缺席＝NotSupported，權限不足與查詢失敗分別保留。
/// </summary>
public static class BootTimingFactsService
{
    private const string Category = "系統與軟體";
    private const string Channel = "Microsoft-Windows-Diagnostics-Performance/Operational";
    private const string Provider = "Microsoft-Windows-Diagnostics-Performance";
    private const string Source = "事件記錄 Microsoft-Windows-Diagnostics-Performance/Operational 最近一筆 Event 100（EventData.BootTime；不保證本次開機）";

    public static IReadOnlyList<HardwareFact> Collect(DateTimeOffset at,
        Func<uint?>? bootEventProbe = null, Func<DateTimeOffset?>? lastBootProbe = null)
    {
        var durationFact = bootEventProbe is null
            ? CollectDurationFromEventXml(at, ReadLatestBootEventXml)
            : DurationFact(at, ReadDuration(() => bootEventProbe() is { } ms
                ? new DurationResult(ms, FactAvailability.Present, null) : MissingEvent()));

        DateTimeOffset? lastBoot;
        bool lastBootFailed = false;
        try { lastBoot = (lastBootProbe ?? FetchLastBootTime)(); }
        catch { lastBoot = null; lastBootFailed = true; }
        var lastFact = lastBoot is { } t
            ? new HardwareFact("boot.last_time", Category, "最近一次開機", $"{t:yyyy-MM-dd HH:mm:ss} UTC", "",
                "WMI Win32_OperatingSystem（LastBootUpTime）", FactTrustLevel.Reported, false, at, null)
            : Unavailable(at, "boot.last_time", "最近一次開機",
                lastBootFailed ? "WMI 查詢失敗" : "WMI 沒有回報 LastBootUpTime", lastBootFailed ? FactAvailability.ReadError : FactAvailability.NotSupported);

        return [durationFact, lastFact];
    }

    // Nullable compatibility API for existing guidance/scenario consumers: no value on any unavailable state.
    // Collect uses the classified path directly so failures do not become an absent-event success.
    /// <summary>最近一筆指定 provider Event 100 的具名 BootTime（ms）；缺席或讀取失敗回 null，不代表本次開機。</summary>
    public static uint? FetchLastBootDuration()
        => ReadEventDuration(DateTimeOffset.UtcNow, ReadLatestBootEventXml).DurationMs;

    private sealed record DurationResult(uint? DurationMs, FactAvailability Availability, string? Reason,
        DateTimeOffset? EventLoggedAtUtc = null);

    private static HardwareFact CollectDurationFromEventXml(DateTimeOffset at, Func<string?> probe)
        => DurationFact(at, ReadEventDuration(at, probe));

    private static DurationResult ReadEventDuration(DateTimeOffset at, Func<string?> probe)
        => ReadDuration(() => probe() is { } xml ? ParseBootEventXml(xml, at) : MissingEvent());

    private static DurationResult ReadDuration(Func<DurationResult> read)
    {
        try { return read(); }
        catch (EventLogNotFoundException)
        { return new(null, FactAvailability.NotSupported, "開機事件頻道不存在"); }
        catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException)
        { return new(null, FactAvailability.InsufficientPrivilege, "開機事件讀取權限不足"); }
        catch (PlatformNotSupportedException)
        { return new(null, FactAvailability.NotSupported, "平台不提供 Windows 開機事件通路"); }
        catch
        { return new(null, FactAvailability.ReadError, "事件記錄查詢失敗，或最近一筆事件的欄位／時間無法確認"); }
    }

    private static DurationResult MissingEvent() => new(null, FactAvailability.NotSupported,
        "沒有開機事件（記錄可能被清理，或自安裝後尚無完整開機）");

    private static HardwareFact DurationFact(DateTimeOffset at, DurationResult result)
        => result.DurationMs is { } ms
            ? new HardwareFact("boot.duration_ms", Category, "開機耗時",
                $"{ms / 1000.0:F1} 秒（{ms} ms）" + (result.EventLoggedAtUtc is { } logged
                    ? $"；事件記錄時間 {logged:yyyy-MM-dd HH:mm:ss} UTC（最近一筆完整事件，不保證本次開機）" : ""),
                "ms", Source, FactTrustLevel.Reported, false, at, ms)
            : Unavailable(at, "boot.duration_ms", "開機耗時", result.Reason!, result.Availability);

    private static string? ReadLatestBootEventXml()
    {
        var query = new EventLogQuery(Channel, PathType.LogName,
            $"*[System[Provider[@Name='{Provider}'] and EventID=100]]") { ReverseDirection = true };
        using var reader = new EventLogReader(query);
        // Cooperative EventLog wait budget, not hard cancellation of native I/O. Query/ToXml also have no hard deadline.
        // Do not abandon a worker or retry a still-running read; resources remain owned until this call returns.
        using var evt = reader.ReadEvent(TimeSpan.FromSeconds(2));
        // Read precisely the newest matching record. A corrupt newest record is an error, not permission to use older data.
        return evt?.ToXml();
    }

    private static DurationResult ParseBootEventXml(string xml, DateTimeOffset observedAt)
    {
        using var text = new System.IO.StringReader(xml);
        using var reader = XmlReader.Create(text, new XmlReaderSettings
        { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 128 * 1024 });
        var document = XDocument.Load(reader);
        XNamespace ns = "http://schemas.microsoft.com/win/2004/08/events/event";
        var root = document.Root;
        if (root?.Name != ns + "Event") throw new System.IO.InvalidDataException("Invalid event root.");
        var system = root.Elements(ns + "System").Single();
        if ((string?)system.Elements(ns + "Provider").Single().Attribute("Name") != Provider
            || system.Elements(ns + "EventID").Single().Value != "100")
            throw new System.IO.InvalidDataException("Wrong boot event identity.");

        string? timestamp = (string?)system.Elements(ns + "TimeCreated").Single().Attribute("SystemTime");
        if (timestamp is null || !timestamp.EndsWith('Z'))
            throw new System.IO.InvalidDataException("Missing UTC event timestamp.");
        var loggedAt = XmlConvert.ToDateTimeOffset(timestamp).ToUniversalTime();
        if (loggedAt > observedAt) throw new System.IO.InvalidDataException("Event timestamp is in the future.");

        var bootTime = root.Elements(ns + "EventData").Single().Elements(ns + "Data")
            .Where(field => (string?)field.Attribute("Name") == "BootTime").Single();
        if (bootTime.HasElements || !uint.TryParse(bootTime.Value, NumberStyles.None, CultureInfo.InvariantCulture, out uint ms))
            throw new System.IO.InvalidDataException("BootTime is not a UInt32 millisecond value.");
        // Zero is a real provider value; absence/malformed data never manufactures it. No positional fallback.
        return new(ms, FactAvailability.Present, null, loggedAt);
    }

    private static DateTimeOffset? FetchLastBootTime()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT LastBootUpTime FROM Win32_OperatingSystem");
            foreach (var m in searcher.Get())
                return ManagementDateTimeConverter.ToDateTime(m["LastBootUpTime"].ToString()!);
            return null;
        }
        catch { return null; }
    }

    private static HardwareFact Unavailable(DateTimeOffset at, string key, string name, string reason, FactAvailability availability) =>
        new(key, Category, name, "", "", Source, FactTrustLevel.Unknown, false, at, null, availability, reason);
}

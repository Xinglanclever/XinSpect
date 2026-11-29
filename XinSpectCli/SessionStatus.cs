using XinSpect;

namespace XinSpectCli;

/// <summary>Shared CLI and TUI presentation. Cached read-only queries keep key handling responsive.</summary>
internal static class SessionStatus
{
    private static ExecutionIdentity? _identity;
    private static WinRing0Registration? _ring0;
    private static long _readAt;
    private static string Text(string zh, string en) => CliLocalization.Text(zh, en);
    private static void Refresh(bool force = false)
    {
        if (!force && _identity is not null && Environment.TickCount64 - _readAt < 5000) return;
        _identity = ExecutionContextStatus.ReadIdentity();
        _ring0 = ExecutionContextStatus.ReadWinRing0();
        _readAt = Environment.TickCount64;
    }
    internal static string IdentityLabel(ExecutionIdentity id)
    {
        string account = id.Account;
        if (account == "USER")
        {
            if (id.EffectiveAdministrator) account = "Administrator";
            else if (id.Groups.Any(g => g.Sid == "S-1-5-32-544")) account = Text("Administrator（受限）", "Administrator (filtered)");
            else
            {
                var roles = id.Groups.Where(g => g.State == TokenGroupState.Enabled && g.Sid.StartsWith("S-1-5-32-", StringComparison.Ordinal))
                    .Select(g => g.Name).ToArray();
                account = roles.Length > 0 ? string.Join(" / ", roles) : Text("一般使用者", "User");
            }
        }
        if (account == "UNKNOWN") account = Text("身分未知", "Unknown identity");
        string elevation = id.Elevated switch { true => Text("已提升", "elevated"), false => Text("未提升", "not elevated"), _ => Text("提升狀態未知", "elevation unknown") };
        return account + " [" + elevation + "]";
    }
    internal static string StateLabel(WinRing0ServiceState state) => state switch
    {
        WinRing0ServiceState.Running => Text("已註冊／執行中", "registered/running"),
        WinRing0ServiceState.Stopped => Text("已註冊／已停止", "registered/stopped"),
        WinRing0ServiceState.Pending => Text("已註冊／狀態轉換中", "registered/pending"),
        WinRing0ServiceState.Paused => Text("已註冊／已暫停", "registered/paused"),
        WinRing0ServiceState.NotRegistered => Text("未註冊", "not registered"),
        _ => Text("狀態未知", "unknown"),
    };
    internal static string Ring0Label(WinRing0Registration registration)
    {
        var states = registration.Services.Select(s => s.State).Distinct().ToArray();
        string text = states.Length == 0 ? StateLabel(WinRing0ServiceState.Unknown) : string.Join(", ", states.Select(StateLabel));
        if (registration.Error is not null) text += Text("（查詢不完整）", " (partial query)");
        return "WinRing0.sys: " + text;
    }
    internal static string Summary()
    { Refresh(); return IdentityLabel(_identity!) + " · " + Ring0Label(_ring0!); }
    internal static void Show()
    {
        Refresh(true);
        Console.WriteLine(IdentityLabel(_identity!));
        Console.WriteLine(Text("來源：本程序 TokenUser／TokenGroups／TokenElevation；群組可同時存在。",
            "Source: process TokenUser/TokenGroups/TokenElevation; groups may overlap."));
        Console.WriteLine(Text("只顯示本次 token，並非帳戶的完整目錄群組清單。",
            "This is the current token, not a full account-directory membership listing."));
        Tui.Table([Text("群組／SID", "Group / SID"), Text("狀態", "State")], _identity!.Groups.Select(g => new[]
        { g.Name == g.Sid ? g.Sid : g.Name + " (" + g.Sid + ")", g.State switch
            { TokenGroupState.Enabled => Text("已啟用", "enabled"), TokenGroupState.DenyOnly => Text("僅拒絕（不授予權限）", "deny-only (no grants)"), _ => Text("已停用", "disabled") } }), preserveValues: true);
        if (_identity.Error is not null) Console.WriteLine(Text("權限查詢不完整：", "Incomplete token query: ") + _identity.Error);
        Console.WriteLine();
        Console.WriteLine(Ring0Label(_ring0!));
        Tui.Table([Text("服務", "Service"), Text("狀態", "State"), "ImagePath / Win32"], _ring0!.Services.Select(s => new[]
        { s.Name, StateLabel(s.State), s.Error is int error ? "Win32 " + error : s.ImagePath ?? "—" }), preserveValues: true);
        if (_ring0.Error is not null) Console.WriteLine(Text("服務查詢不完整：", "Incomplete service query: ") + _ring0.Error);
        Console.WriteLine(Text("來源：SCM QueryServiceStatus；服務註冊／執行狀態不代表裝置可開啟或 MSR 試讀成功。",
            "Source: SCM QueryServiceStatus. Registration/running state does not prove device access or a successful MSR read."));
        Console.WriteLine(Text("此查詢不安裝、不啟動驅動，也不變更權限。", "This query does not install/start drivers or change privileges."));
    }
}

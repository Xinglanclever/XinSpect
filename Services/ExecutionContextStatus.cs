using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace XinSpect;

public enum TokenGroupState { Enabled, Disabled, DenyOnly }
public sealed record TokenGroupStatus(string Sid, string Name, TokenGroupState State);
public sealed record ExecutionIdentity(string Account, bool? Elevated,
    IReadOnlyList<TokenGroupStatus> Groups, string? Error = null)
{
    public bool EffectiveAdministrator => Groups.Any(g => g.Sid == "S-1-5-32-544" && g.State == TokenGroupState.Enabled);
}
public enum WinRing0ServiceState { NotRegistered, Stopped, Running, Pending, Paused, Unknown }
public sealed record DriverServiceStatus(string Name, WinRing0ServiceState State, string? ImagePath = null, int? Error = null);
public sealed record WinRing0Registration(IReadOnlyList<DriverServiceStatus> Services, string? Error = null);

/// <summary>Read-only process token and SCM status. No elevation, service creation/start or device IO.</summary>
public static class ExecutionContextStatus
{
    internal static readonly IReadOnlyDictionary<string, string> KnownGroups = new Dictionary<string, string>
    {
        ["S-1-5-32-544"] = "Administrators", ["S-1-5-32-545"] = "Users",
        ["S-1-5-32-546"] = "Guests", ["S-1-5-32-547"] = "Power Users",
        ["S-1-5-32-548"] = "Account Operators", ["S-1-5-32-549"] = "Server Operators",
        ["S-1-5-32-550"] = "Print Operators", ["S-1-5-32-551"] = "Backup Operators",
        ["S-1-5-32-555"] = "Remote Desktop Users", ["S-1-5-32-558"] = "Performance Monitor Users",
        ["S-1-5-32-578"] = "Hyper-V Administrators", ["S-1-5-32-580"] = "Remote Management Users",
        ["S-1-1-0"] = "Everyone", ["S-1-5-11"] = "Authenticated Users",
        ["S-1-5-4"] = "INTERACTIVE", ["S-1-5-6"] = "SERVICE", ["S-1-5-2"] = "NETWORK",
        ["S-1-5-14"] = "REMOTE INTERACTIVE LOGON",
    };

    internal static string AccountKind(string? sid) => sid switch
    {
        "S-1-5-18" => "SYSTEM", "S-1-5-19" => "LOCAL SERVICE", "S-1-5-20" => "NETWORK SERVICE",
        null => "UNKNOWN",
        _ when sid.StartsWith("S-1-5-80-", StringComparison.Ordinal) => "VIRTUAL SERVICE",
        _ when sid.StartsWith("S-1-5-82-", StringComparison.Ordinal) => "IIS APPPOOL",
        _ => "USER",
    };

    internal static TokenGroupStatus Group(string sid, uint attributes) => new(sid,
        KnownGroups.TryGetValue(sid, out var name) ? name : sid,
        (attributes & 0x10) != 0 ? TokenGroupState.DenyOnly
            : (attributes & 0x4) != 0 ? TokenGroupState.Enabled : TokenGroupState.Disabled);

    public static ExecutionIdentity ReadIdentity()
    {
        IntPtr token = IntPtr.Zero;
        try
        {
            if (!OpenProcessToken(GetCurrentProcess(), 0x8, out token)) throw new Win32Exception();
            using var identity = new WindowsIdentity(token);
            bool? elevated = null;
            IntPtr elevation = Marshal.AllocHGlobal(4);
            try
            {
                if (GetTokenInformation(token, 20, elevation, 4, out uint returned) && returned == 4)
                    elevated = Marshal.ReadInt32(elevation) != 0;
            }
            finally { Marshal.FreeHGlobal(elevation); }
            var groups = new List<TokenGroupStatus>();
            bool valid = TokenPrivilegeReader.TryGetVariableTokenInfo(token, 2, (buffer, size) =>
            {
                int offset = IntPtr.Size == 8 ? 8 : 4, stride = IntPtr.Size == 8 ? 16 : 8;
                if (size < offset) throw new InvalidOperationException("Invalid TOKEN_GROUPS header");
                uint count = unchecked((uint)Marshal.ReadInt32(buffer));
                if ((ulong)offset + (ulong)count * (uint)stride > size) throw new InvalidOperationException("Invalid TOKEN_GROUPS length");
                for (int i = 0; i < count; i++)
                {
                    IntPtr entry = IntPtr.Add(buffer, offset + i * stride);
                    IntPtr sid = Marshal.ReadIntPtr(entry);
                    long relative = sid.ToInt64() - buffer.ToInt64();
                    if (relative < 0 || relative + 8 > size) throw new InvalidOperationException("Invalid token SID");
                    int length = 8 + 4 * Marshal.ReadByte(sid, 1);
                    if (relative + length > size) throw new InvalidOperationException("Truncated token SID");
                    var bytes = new byte[length]; Marshal.Copy(sid, bytes, 0, length);
                    groups.Add(Group(new SecurityIdentifier(bytes, 0).Value, unchecked((uint)Marshal.ReadInt32(entry, IntPtr.Size))));
                }
            });
            return new(AccountKind(identity.User?.Value), elevated, groups,
                !valid ? "TokenGroups query failed" : elevated is null ? "TokenElevation query failed" : null);
        }
        catch (Exception ex) { return new("UNKNOWN", null, [], ex.GetType().Name); }
        finally { if (token != IntPtr.Zero) CloseHandle(token); }
    }

    public static WinRing0Registration ReadWinRing0()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "WinRing0_1_2_0", "WinRing0", "WinRing0x64" };
        string? error = null;
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var services = root.OpenSubKey(@"SYSTEM\CurrentControlSet\Services");
            if (services is null) error = "Service registry unavailable";
            else foreach (string name in services.GetSubKeyNames())
                if (name.StartsWith("WinRing0", StringComparison.OrdinalIgnoreCase)) names.Add(name);
        }
        catch (Exception ex) { error = ex.GetType().Name; }
        IntPtr scm = OpenSCManagerW(null, null, 1);
        if (scm == IntPtr.Zero) return new([], "SCM: Win32 " + Marshal.GetLastWin32Error());
        try
        {
            var rows = new List<DriverServiceStatus>();
            foreach (string name in names.Order(StringComparer.OrdinalIgnoreCase))
            {
                IntPtr service = OpenServiceW(scm, name, 4);
                if (service == IntPtr.Zero)
                {
                    int code = Marshal.GetLastWin32Error();
                    if (code != 1060) rows.Add(new(name, WinRing0ServiceState.Unknown, Error: code));
                    continue;
                }
                try
                {
                    if (!QueryServiceStatus(service, out var state))
                    { rows.Add(new(name, WinRing0ServiceState.Unknown, Error: Marshal.GetLastWin32Error())); continue; }
                    string? path = null;
                    try
                    {
                        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
                        using var key = root.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + name);
                        path = key?.GetValue("ImagePath") as string;
                    }
                    catch { /* SCM status remains valid; image path is optional evidence. */ }
                    rows.Add(new(name, ServiceState(state.CurrentState), path));
                }
                finally { CloseServiceHandle(service); }
            }
            if (rows.Count == 0 && error is null) rows.Add(new("WinRing0", WinRing0ServiceState.NotRegistered));
            return new(rows, error);
        }
        finally { CloseServiceHandle(scm); }
    }

    internal static WinRing0ServiceState ServiceState(uint state) => state switch
    { 1 => WinRing0ServiceState.Stopped, 4 => WinRing0ServiceState.Running, 7 => WinRing0ServiceState.Paused, 2 or 3 or 5 or 6 => WinRing0ServiceState.Pending, _ => WinRing0ServiceState.Unknown };

    [StructLayout(LayoutKind.Sequential)] private struct ServiceStatus
    { public uint ServiceType, CurrentState, ControlsAccepted, Win32ExitCode, ServiceSpecificExitCode, CheckPoint, WaitHint; }
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool GetTokenInformation(IntPtr token, int infoClass, IntPtr info, uint length, out uint returned);
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr OpenSCManagerW(string? machine, string? database, uint access);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr OpenServiceW(IntPtr manager, string name, uint access);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool QueryServiceStatus(IntPtr service, out ServiceStatus status);
    [DllImport("advapi32.dll")] private static extern bool CloseServiceHandle(IntPtr handle);
}

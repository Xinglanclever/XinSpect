using System.Runtime.InteropServices;
using System.Text;

namespace XinSpect;

/// <summary>一列 Wi-Fi 訊號資訊：介面名稱、SSID、品質換算的約略 RSSI、速率、認證。頻道 0＝讀不到不猜。</summary>
public sealed record WifiSignalRow(
    string InterfaceName, string Ssid, string Bssid,
    int Rssi, int Channel, string LinkSpeed, string Auth, bool Connected);

/// <summary>
/// Wi-Fi 即時訊號診斷：Native WiFi API（wlanapi.dll）讀取連線品質／速率／認證；RSSI 依品質線性換算，並非直接量測。
/// 原生資料以位元組平移解析，避免 Managed struct layout 差一個 padding 就讀越界。
/// 全部零特權、不啟動子行程、不上網。
/// </summary>
public static class WifiSignalService
{
    private const int DescriptionChars = 256;
    private const int InterfaceInfoSize = 16 + DescriptionChars * 2 + 4; // 532
    private const int ConnectionAttributesSize = 604; // state(4) + mode(4) + WCHAR profile[256](512) + association(68) + security(16)

    [DllImport("wlanapi.dll", SetLastError = true)]
    private static extern int WlanOpenHandle(uint clientVersion, IntPtr reserved, out uint negotiatedVersion, out IntPtr handle);

    [DllImport("wlanapi.dll", SetLastError = true)]
    private static extern int WlanCloseHandle(IntPtr handle, IntPtr reserved);

    [DllImport("wlanapi.dll", SetLastError = true)]
    private static extern int WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr listPtr);

    [DllImport("wlanapi.dll", SetLastError = true)]
    private static extern int WlanQueryInterface(IntPtr handle, ref Guid guid, uint queryType, IntPtr reserved,
        out uint dataSize, out IntPtr dataPtr, IntPtr opCode);

    [DllImport("wlanapi.dll", SetLastError = true)]
    private static extern int WlanGetNetworkBssList(IntPtr handle, ref Guid guid, IntPtr ssid, uint bssType,
        bool securityEnabled, IntPtr reserved, out IntPtr listPtr);

    [DllImport("wlanapi.dll", SetLastError = true)]
    private static extern void WlanFreeMemory(IntPtr p);

    private const uint WlanQueryConnection = 7;

    /// <summary>列舉所有無線介面的目前連線狀態。無 Wi-Fi 或 API 失敗回空列表。</summary>
    public static List<WifiSignalRow> Read()
    {
        var rows = new List<WifiSignalRow>();
        if (WlanOpenHandle(2, IntPtr.Zero, out _, out IntPtr h) != 0)
        {
            // 舊平台退回 client version 1；兩者都失敗時才是真的讀不到。
            if (WlanOpenHandle(1, IntPtr.Zero, out _, out h) != 0) return rows;
        }
        try
        {
            if (WlanEnumInterfaces(h, IntPtr.Zero, out IntPtr listPtr) != 0) return rows;
            try
            {
                uint count = ReadUInt32(listPtr, 0);
                // C header 的[1]陣列是 inline：指標欄位不是 pointer，資料就在 list header 後面。
                IntPtr items = listPtr + 8;

                for (uint i = 0; i < count; i++)
                {
                    var info = ReadInterfaceInfo(items + (int)(i * InterfaceInfoSize));
                    var guid = info.Guid;

                    // 未連線的介面也如實列一列（SSID 空、RSSI 0）——「介面存在但沒連線」是有用的資訊，
                    // 跟「沒有介面」不一樣，不能混在一起報「未找到」。
                    bool connected = info.State is 1 or 2; // wlan_interface_state：connected / ad_hoc
                    if (!connected)
                    {
                        rows.Add(new WifiSignalRow(info.Description, "", "", 0, 0, "—", "—", Connected: false));
                        continue;
                    }

                    int status = WlanQueryInterface(h, ref guid, WlanQueryConnection, IntPtr.Zero,
                        out uint dataSize, out IntPtr connPtr, IntPtr.Zero);
                    try
                    {
                        if (connPtr == IntPtr.Zero) continue;
                        var row = ReadConnection(info.Description, status, dataSize, size =>
                        {
                            var data = new byte[size];
                            Marshal.Copy(connPtr, data, 0, size);
                            return data;
                        }, () => EnumBssList(h, guid));
                        if (row is not null) rows.Add(row);
                    }
                    finally { if (connPtr != IntPtr.Zero) WlanFreeMemory(connPtr); }
                }
            }
            finally { WlanFreeMemory(listPtr); }
        }
        finally { WlanCloseHandle(h, IntPtr.Zero); }
        return rows;
    }

    private readonly record struct NativeInterfaceInfo(Guid Guid, string Description, uint State);

    private static NativeInterfaceInfo ReadInterfaceInfo(IntPtr p)
    {
        var guidBytes = new byte[16];
        Marshal.Copy(p, guidBytes, 0, 16);
        var descriptionBytes = new byte[DescriptionChars * 2];
        Marshal.Copy(p + 16, descriptionBytes, 0, descriptionBytes.Length);
        int end = Array.IndexOf(descriptionBytes, 0);
        if (end < 0) end = descriptionBytes.Length;
        string description = Encoding.Unicode.GetString(descriptionBytes, 0, end).TrimEnd('\0');
        return new(new Guid(guidBytes), description, ReadUInt32(p, 16 + DescriptionChars * 2));
    }

    // The production copy and parser share this status/size gate; injected tests never need native pointers.
    internal static WifiSignalRow? ReadConnection(string interfaceName, int status, uint dataSize,
        Func<int, byte[]> copyData, Func<IEnumerable<WifiBssEntry>> readBss)
    {
        if (status != 0 || dataSize < ConnectionAttributesSize) return null;
        byte[] data = copyData(ConnectionAttributesSize);
        if (data.Length != ConnectionAttributesSize) return null;
        if (ReadUInt32(data, 0) is not (1 or 2)) return null;

        // SDK wlanapi.h: state, connection mode, WCHAR profile[256], association@520, security@588.
        const int assoc = 520;
        const int security = 588;
        uint ssidLength = Math.Min(ReadUInt32(data, assoc), 32u);
        string ssid = Encoding.UTF8.GetString(data, assoc + 4, (int)ssidLength);
        string bssid = string.Join(":", data.Skip(assoc + 40).Take(6).Select(b => b.ToString("X2")));
        uint signalQuality = ReadUInt32(data, assoc + 56);
        if (signalQuality > 100) return null;
        uint txRate = ReadUInt32(data, assoc + 64);
        uint securityEnabled = ReadUInt32(data, security);
        uint authAlgorithm = ReadUInt32(data, security + 8); // bOneXEnabled is at +4, not auth.

        // BSSID is connection evidence. Only a BSS row with that identity may supply its channel.
        // Same SSID is not proof of the same AP; no match keeps the connection BSSID and unknown channel.
        int channel = 0;
        foreach (var bss in readBss())
        {
            if (string.Equals(bss.Bssid, bssid, StringComparison.OrdinalIgnoreCase))
            {
                channel = bss.Channel;
                break;
            }
        }

        return new(
            interfaceName,
            ssid,
            bssid,
            (int)(signalQuality / 2) - 100, // SDK linear interpolation: quality 0..100 -> approximate -100..-50 dBm; integer truncation.
            channel,
            txRate > 0 ? $"{txRate / 1000.0:F0} Mbps" : "—",
            securityEnabled != 0 ? AuthText(authAlgorithm) : "Open",
            Connected: true);
    }

    /// <summary>列舉 BSS list（現有基地台掃描結果）；無線電關閉或查詢失敗回空——呼叫方以 0／空如實呈現。</summary>
    private static List<WifiBssEntry> EnumBssList(IntPtr handle, Guid guid)
    {
        // 參數：pDot11Ssid=null（不過濾）、dot11BssType=infrastructure(1)、bSecurityEnabled=false。
        int status = WlanGetNetworkBssList(handle, ref guid, IntPtr.Zero, 1, false, IntPtr.Zero, out IntPtr listPtr);
        try
        {
            if (listPtr == IntPtr.Zero) return [];
            return ReadBssList(status, (offset, size) =>
            {
                var data = new byte[size];
                Marshal.Copy(listPtr + offset, data, 0, size);
                return data;
            });
        }
        finally { if (status == 0 && listPtr != IntPtr.Zero) WlanFreeMemory(listPtr); }
    }

    // SDK WLAN_BSS_LIST has byte size@0 and item count@4; validate the entire fixed-entry region before any entry copy.
    internal static List<WifiBssEntry> ReadBssList(int status, Func<int, int, byte[]> copyData)
    {
        var entries = new List<WifiBssEntry>();
        if (status != 0) return entries;
        byte[] header = copyData(0, 8);
        if (header.Length != 8) return entries;
        uint totalSize = ReadUInt32(header, 0);
        uint count = ReadUInt32(header, 4);
        if (totalSize < 8 || totalSize > int.MaxValue ||
            (ulong)count * WifiBssDecoder.EntrySize > totalSize - 8u) return entries;
        for (uint i = 0; i < count; i++)
        {
            int offset = checked(8 + (int)(i * WifiBssDecoder.EntrySize));
            byte[] data = copyData(offset, WifiBssDecoder.EntrySize);
            if (data.Length != WifiBssDecoder.EntrySize) return []; // Do not retain a partial inventory.
            if (WifiBssDecoder.DecodeEntry(data) is not { } entry) return [];
            entries.Add(entry);
        }
        return entries;
    }

    private static uint ReadUInt32(byte[] data, int offset)
        => (uint)(data[offset] | data[offset + 1] << 8 | data[offset + 2] << 16 | data[offset + 3] << 24);

    private static uint ReadUInt32(IntPtr p, int offset)
    {
        int value = Marshal.ReadInt32(p, offset);
        return unchecked((uint)value);
    }

    /// <summary>一句話解讀 RSSI。誠實：中間值不硬貼等級。</summary>
    public static string Interpret(int rssi) => rssi switch
    {
        >= -40 => "極佳",
        >= -55 => "良好",
        >= -67 => "可用（適合一般瀏覽；串流或傳檔可能受限）",
        >= -75 => "偏弱（容易斷線或降速）",
        >= -85 => "微弱",
        _ => "極弱或讀取失敗",
    };

    private static string AuthText(uint auth) => auth switch
    {
        1 => "Open",
        2 => "Shared",
        3 => "WPA-Enterprise",
        4 => "WPA-Personal",
        5 => "WPA2-Enterprise",
        6 => "WPA2-Personal",
        7 => "WPA3-Enterprise",
        8 => "WPA3-Personal",
        9 => "WPA3-Enterprise 192-bit",
        _ => $"Unknown({auth})",
    };
}

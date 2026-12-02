using System.Text;

namespace XinSpect;

/// <summary>一個 BSS（基地台）的解碼結果。Channel=0 表示中心頻率換算不出頻道——不猜。</summary>
public sealed record WifiBssEntry(string Ssid, string Bssid, int Rssi, uint LinkQuality, int Channel);

/// <summary>
/// WLAN_BSS_ENTRY 的純解碼器（ITER44）：頻道由 BSS list 的中心頻率換算——頻率是量到的、
/// 換算是查表公式，兩步都有據；頻率落在任何等差之外就回 0（呼叫方顯示 —，不猜）。
/// 佈局依 Windows SDK 10.0.26100.0 wlanapi.h：sizeof=360（DOT11_SSID 36＋ULONG uPhyId@36＋
/// BSSID@40＋RSSI@56＋LinkQuality@60＋中心頻率@92，單位 kHz）。
/// </summary>
public static class WifiBssDecoder
{
    /// <summary>WLAN_BSS_ENTRY 的位元組數（wlanapi.h）。</summary>
    public const int EntrySize = 360;

    /// <summary>解單一 BSS 項目。緩衝過短（不足解到中心頻率欄）回 null。</summary>
    [SpecRef("Microsoft Windows SDK 10.0.26100.0 wlanapi.h:516–536：WLAN_BSS_ENTRY sizeof=360；dot11Ssid(DOT11_SSID 36)、uPhyId(ULONG, offset 36)、dot11Bssid(6, offset 40)、lRssi(offset 56)、uLinkQuality(offset 60)、ulChCenterFrequency(offset 92, kHz)")]
    public static WifiBssEntry? DecodeEntry(byte[] entry)
    {
        if (entry.Length < 96) return null;
        uint ssidLen = Math.Min(ReadU32(entry, 0), 32);
        string ssid = Encoding.UTF8.GetString(entry, 4, (int)ssidLen).TrimEnd('\0');
        string bssid = $"{entry[40]:X2}:{entry[41]:X2}:{entry[42]:X2}:{entry[43]:X2}:{entry[44]:X2}:{entry[45]:X2}";
        int rssi = unchecked((int)ReadU32(entry, 56));
        uint quality = ReadU32(entry, 60);
        int channel = CenterFrequencyToChannel(ReadU32(entry, 92)) ?? 0;
        return new WifiBssEntry(ssid, bssid, rssi, quality, channel);
    }

    /// <summary>
    /// 中心頻率（kHz）→ 802.11 頻道號。換算不出（頻段外／非 5 MHz 格點）回 null 不猜。
    /// </summary>
    [SpecRef("IEEE 802.11-2020 Annex E 頻道編號：2.4 GHz 中心頻率＝2407+5×ch（ch 14＝2484 特例）、4.9 GHz＝4000+5×ch、5 GHz＝5000+5×ch、6 GHz＝5955+5×(ch-1)；wlanapi ulChCenterFrequency 單位為 kHz")]
    public static int? CenterFrequencyToChannel(uint centerFreqKhz)
    {
        uint mhz = centerFreqKhz / 1000;
        return mhz switch
        {
            2484 => 14,
            >= 2412 and <= 2472 when (mhz - 2407) % 5 == 0 => (int)((mhz - 2407) / 5),
            >= 4910 and <= 4990 when (mhz - 4000) % 5 == 0 => (int)((mhz - 4000) / 5),
            >= 5000 and <= 5885 when (mhz - 5000) % 5 == 0 => (int)((mhz - 5000) / 5),
            >= 5955 and <= 7115 when (mhz - 5955) % 5 == 0 => (int)((mhz - 5955) / 5 + 1),
            _ => null,
        };
    }

    private static uint ReadU32(byte[] b, int off)
        => (uint)(b[off] | (b[off + 1] << 8) | (b[off + 2] << 16) | (b[off + 3] << 24));
}

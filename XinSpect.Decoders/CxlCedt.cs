using System.Buffers.Binary;

namespace XinSpect;

/// <summary>一個韌體宣告的 CXL 固定記憶體窗口（CFMWS），不是已上線記憶體或實測容量。</summary>
/// <param name="HwSuppVer">只保留原始四參數 API 的相容性欄位；CFMWS 沒有此欄，解碼器回 0 表示不可用，不是版本。</param>
public sealed record CedtCfmws(
    [property: Obsolete("CFMWS 沒有 HwSuppVer 欄位；此成員僅供相容，解碼器的 0 表示不可用，不能作版本證據。")]
    uint HwSuppVer, ulong BaseHpa, ulong WindowSize, uint InterleaveWays);

/// <summary>
/// ACPI CEDT 的純解碼器：只解 Type 1 CFMWS。Type 0 是 CHBS，不能當成窗口或挪用其版本。
/// CFMWS 固定部分為 36 bytes：BaseHPA u64@8、WindowSize u64@16、encoded ways u8@24、targets u32[]@36。
/// 記錄與目標陣列不足、未知 ways 編碼即停在已驗證前綴，並由診斷 overload 回報原因。
/// </summary>
public static class CedtDecoder
{
    private const string CfmwsSpec = "ACPICA/Linux commit 693c2e04e3f1d4c59af236e1211b7b8cb165a790: include/acpi/actbl1.h enum acpi_cedt_type and struct acpi_cedt_cfmws (Type 1; header 4, reserved u32, BaseHPA u64@8, WindowSize u64@16, encoded ways u8@24, targets u32[]@36); drivers/cxl/cxl.h eiw_to_ways (0..4 => 1,2,4,8,16; 8..10 => 3,6,12); drivers/cxl/acpi.c cxl_acpi_cfmws_verify target-array length check";

    /// <summary>相容入口：回傳已完整解碼的前綴；需要分辨空表與拒解時使用帶診斷的 overload。</summary>
    [SpecRef(CfmwsSpec)]
    public static IReadOnlyList<CedtCfmws> DecodeCfmws(byte[] cedt) => DecodeCfmws(cedt, out _);

    /// <summary>驗證 CEDT 宣告範圍與校驗和，解出 CFMWS；非窗口子表跳過，失敗時原因非 null。</summary>
    [SpecRef(CfmwsSpec)]
    public static IReadOnlyList<CedtCfmws> DecodeCfmws(byte[] cedt, out string? unavailableReason)
    {
        var windows = new List<CedtCfmws>();
        unavailableReason = null;
        if (!AcpiTable.TryParseHeader(cedt, out var header) || header.Signature != "CEDT")
        {
            unavailableReason = "CEDT 通用表頭不足或簽章不符";
            return windows;
        }
        if (header.Length < AcpiTable.HeaderLength || header.Length > cedt.Length)
        {
            unavailableReason = "CEDT 宣告長度超出可用表範圍";
            return windows;
        }
        if (!header.ChecksumValid)
        {
            unavailableReason = "CEDT 校驗和不符，未採信窗口宣告";
            return windows;
        }

        int tableLength = (int)header.Length;
        int off = AcpiTable.HeaderLength;
        while (off < tableLength)
        {
            int remaining = tableLength - off;
            if (remaining < 4)
            {
                unavailableReason = "CEDT 子表表頭截斷";
                break;
            }
            byte type = cedt[off];
            int recordLength = BinaryPrimitives.ReadUInt16LittleEndian(cedt.AsSpan(off + 2, 2));
            if (recordLength < 4 || recordLength > remaining)
            {
                unavailableReason = "CEDT 子表長度不足或超出宣告表範圍";
                break;
            }
            if (type == 1)
            {
                if (recordLength < 36)
                {
                    unavailableReason = "CFMWS 固定欄位截斷";
                    break;
                }
                byte encodedWays = cedt[off + 24];
                uint? decodedWays = encodedWays switch
                {
                    <= 4 => 1u << encodedWays,
                    >= 8 and <= 10 => 3u << (encodedWays - 8),
                    _ => null,
                };
                if (decodedWays is not { } ways)
                {
                    unavailableReason = $"CFMWS Interleave Ways 編碼 0x{encodedWays:X2} 未支援";
                    break;
                }
                if (ways > (uint)((recordLength - 36) / 4))
                {
                    unavailableReason = $"CFMWS 目標 UID 陣列截斷：宣告 {ways} 路";
                    break;
                }
                ulong baseHpa = BinaryPrimitives.ReadUInt64LittleEndian(cedt.AsSpan(off + 8, 8));
                ulong windowSize = BinaryPrimitives.ReadUInt64LittleEndian(cedt.AsSpan(off + 16, 8));
                // 0 僅保留舊建構子形狀；CFMWS 無硬體版本，服務不得以此當成版本宣告。
                windows.Add(new CedtCfmws(0, baseHpa, windowSize, ways));
            }
            off += recordLength;
        }
        return windows;
    }
}

using System.Buffers.Binary;
using System.Text;

namespace XinSpect;

/// <summary>FIT entry. Offset is relative to the table; Address is physical.
/// Size is the raw 24-bit field and depends on Type.</summary>
public sealed record FitEntry(ushort Type, string TypeName, uint Offset, uint Size,
    ulong Address = 0, ushort Version = 0, bool HasChecksum = false);
public sealed record FitTable(IReadOnlyList<FitEntry> Entries, uint TotalSize, string? TruncatedReason);

/// <summary>Intel FIT revision 1.6 fixed 16-byte entries. Searches only the supplied buffer.</summary>
public static class FitDecoder
{
    public const int HeaderBytes = 16;
    public const int TailSearchBytes = 0x400;
    public static readonly IReadOnlyDictionary<ushort, string> TypeNames =
        new System.Collections.ObjectModel.ReadOnlyDictionary<ushort, string>(new Dictionary<ushort, string>
        {
            [0x00] = "FIT Header", [0x01] = "微碼（Microcode）",
            [0x02] = "Startup ACM", [0x03] = "Diagnostic ACM",
            [0x04] = "Protected Boot Policy", [0x05] = "MMC Firmware Image",
            [0x06] = "FIT Reset State", [0x07] = "BIOS Startup Module",
            [0x08] = "TPM Policy", [0x09] = "BIOS Policy", [0x0A] = "TXT Policy",
            [0x0B] = "Key Manifest", [0x0C] = "Boot Policy Manifest",
            [0x0D] = "FSP Boot Manifest", [0x7F] = "Skip",
        });

    [SpecRef("Intel FIT rev1.6 / Intel edk2-platforms FirmwareInterfaceTable.h: signature '_FIT_   '@0; count u24 LE@8; reserved@11; version u16@12; type/C_V@14; checksum@15; entries16B: address u64,size u24,reserved,version,type/C_V,checksum")]
    public static FitTable? Parse(byte[] tail)
    {
        if (tail is null || tail.Length < HeaderBytes) return null;
        for (int start = (tail.Length - HeaderBytes) & ~15; start >= 0; start -= 16)
        {
            if (!tail.AsSpan(start, 8).SequenceEqual("_FIT_   "u8)) continue;
            uint count = U24(tail, start + 8);
            if (count == 0 || tail[start + 11] != 0 || (tail[start + 14] & 0x7F) != 0) continue;
            uint totalSize = count * HeaderBytes;
            int available = (tail.Length - start) / HeaderBytes;
            int complete = (int)Math.Min(count, (uint)available);
            var entries = new List<FitEntry>();
            string? error = count > available ? $"FIT 宣告 {count} 筆（含表頭），緩衝僅有 {available} 筆；目錄截斷" : null;
            if (error is null && (tail[start + 14] & 0x80) != 0)
            {
                int sum = 0;
                for (int i = start; i < start + totalSize; i++) sum = (sum + tail[i]) & 0xFF;
                if (sum != 0) return new FitTable(entries, totalSize, "FIT 表校驗和不符；拒絕採信目錄");
            }
            for (int i = 1; i < complete; i++)
            {
                int offset = start + i * HeaderBytes;
                ushort type = (ushort)(tail[offset + 14] & 0x7F);
                ushort version = BinaryPrimitives.ReadUInt16LittleEndian(tail.AsSpan(offset + 12, 2));
                // Startup ACM v2 repurposes size/reserved/checksum as CPU match fields.
                if (tail[offset + 11] != 0 && !(type == 2 && version == 0x0200))
                {
                    error = $"FIT 第 {i} 筆保留欄非零；停止解碼";
                    break;
                }
                entries.Add(new FitEntry(type, TypeNames.TryGetValue(type, out var name) ? name : "未收錄",
                    (uint)(i * HeaderBytes), U24(tail, offset + 8),
                    BinaryPrimitives.ReadUInt64LittleEndian(tail.AsSpan(offset, 8)),
                    version, (tail[offset + 14] & 0x80) != 0));
            }
            return new FitTable(entries.AsReadOnly(), totalSize, error);
        }
        return null;
    }

    private static uint U24(byte[] bytes, int offset)
        => (uint)(bytes[offset] | bytes[offset + 1] << 8 | bytes[offset + 2] << 16);
}

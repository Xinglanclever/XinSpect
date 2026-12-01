namespace XinSpect;

/// <summary>ACPI 表標準表頭（36 bytes）。純解碼、不碰韌體；實際取表由服務層經 GetSystemFirmwareTable 取得後餵進來。</summary>
public readonly record struct AcpiTableHeader(
    string Signature, uint Length, byte Revision, string OemId, string OemTableId, bool ChecksumValid);

/// <summary>MCFG 條目：一個 PCI segment group 的 ECAM 基底與 bus 範圍。</summary>
public sealed record McfgEntry(ulong Base, ushort SegmentGroup, byte StartBus, byte EndBus);

/// <summary>HEST source descriptor boundary. It contains only source identity and byte range, never error-record payload.</summary>
public sealed record HestErrorSourceDescriptor(int Index, ushort Type, ushort? SourceId, int Offset, int Length, bool IsKnownType);

/// <summary>Result of structurally parsing a HEST table. Issue is a stable machine-readable code; partial Sources are complete descriptors only.</summary>
public sealed record HestParseResult(
    bool IsValid, bool ChecksumValid, uint? DeclaredSourceCount, IReadOnlyList<HestErrorSourceDescriptor> Sources, string Issue, int? ErrorOffset);

/// <summary>ACPI 表的純解析器。校驗和需要整表位元組（和 mod 256 = 0）；只有頭 36 bytes 時無法驗證即標 false，不假裝有效。</summary>
public static class AcpiTable
{
    public const int HeaderLength = 36;
    private const uint MaxHestSourceCount = 4096; // Bound allocation/work on malformed firmware tables.
    // Local authorization budgets, not ACPI/PCI limits. Match the existing HEST
    // 4096-descriptor work ceiling; aggregate checks also bound empty/non-MCFG input.
    private const int MaxMcfgTableCount = 4096;
    private const int MaxMcfgAllocationCount = 4096;

    [SpecRef("ACPI Spec, 表頭通用格式（36 bytes）：Signature@0、Length@4、Revision@8、OEMID@10、OEM Table ID@16、Checksum@9，全表位元組和 mod 256 = 0")]
    public static bool TryParseHeader(ReadOnlySpan<byte> table, out AcpiTableHeader header)
    {
        header = default;
        if (table.Length < HeaderLength) return false;

        string sig = System.Text.Encoding.ASCII.GetString(table[..4]).TrimEnd('\0', ' ');
        uint length = BitConverter.ToUInt32(table[4..8]);
        byte revision = table[8];
        string oemId = System.Text.Encoding.ASCII.GetString(table[10..16]).TrimEnd('\0', ' ');
        string oemTableId = System.Text.Encoding.ASCII.GetString(table[16..24]).TrimEnd('\0', ' ');

        // 校驗和只有在拿得到整表（長度 >= 宣告長度）時才驗；拿不到就標 false，不假裝有效。
        bool checksumValid = length >= HeaderLength && table.Length >= length && Checksum(table[..(int)length]) == 0;

        header = new AcpiTableHeader(sig, length, revision, oemId, oemTableId, checksumValid);
        return true;
    }

    /// <summary>HEST 錯誤源數：標頭(36)+ErrorSourceCount(u32@36)。非 HEST 或過短回 null。</summary>
    [SpecRef("ACPI Spec, HEST 表：Error Source Count u32 @36")]
    public static uint? HestErrorSourceCount(ReadOnlySpan<byte> table)
    {
        if (table.Length < 40 || !table[..4].SequenceEqual("HEST"u8)) return null;
        uint declaredLength = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(table[4..8]);
        return declaredLength >= 40 && declaredLength <= table.Length
            ? System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(table[36..40])
            : null;
    }

    /// <summary>
    /// Parses HEST source boundaries without reading hardware or interpreting error payloads.
    /// Known legacy source types use their ACPI-defined fixed prefixes; revision 2 types 12+ use
    /// their standard Type+Length header and are safely retained as unknown descriptors.
    /// A bad checksum or malformed structure is never reported as valid.
    /// </summary>
    [SpecRef("ACPI Spec §18.3.2, HEST Table 18.2–18.16: source structures and length-coded extensions")]
    public static HestParseResult ParseHest(ReadOnlySpan<byte> table)
    {
        static HestParseResult Fail(string issue, bool checksumValid = false, uint? sourceCount = null,
            List<HestErrorSourceDescriptor>? sources = null, int? errorOffset = null)
        {
            IReadOnlyList<HestErrorSourceDescriptor> parsed = sources is null
                ? Array.Empty<HestErrorSourceDescriptor>()
                : sources.AsReadOnly();
            return new(false, checksumValid, sourceCount, parsed, issue, errorOffset);
        }

        if (table.Length < 40) return Fail("TableTooShort", errorOffset: table.Length);
        if (!table[..4].SequenceEqual("HEST"u8)) return Fail("NotHest");

        uint declaredLength = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(table[4..8]);
        if (declaredLength < 40) return Fail("DeclaredLengthTooSmall", errorOffset: 4);
        if (declaredLength > table.Length) return Fail("DeclaredLengthExceedsBuffer", errorOffset: 4);

        int tableLength = (int)declaredLength;
        ReadOnlySpan<byte> declaredTable = table[..tableLength];
        uint sourceCount = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(declaredTable[36..40]);
        if (Checksum(declaredTable) != 0) return Fail("ChecksumMismatch", sourceCount: sourceCount, errorOffset: 9);
        byte revision = declaredTable[8];
        if (revision is < 1 or > 2) return Fail("UnsupportedRevision", true, sourceCount, errorOffset: 8);
        // Every standard source has at least a 4-byte Type+Length header. This also bounds work
        // before iterating a potentially malicious u32 source count.
        int bodyLength = tableLength - 40;
        if (sourceCount > (uint)(bodyLength / 4))
            return Fail("SourceCountExceedsTable", checksumValid: true, sourceCount: sourceCount, errorOffset: 36);
        if (sourceCount > MaxHestSourceCount)
            return Fail("SourceCountLimitExceeded", true, sourceCount, errorOffset: 36);

        int offset = 40;
        ushort? previousLegacyType = null;
        var sources = new List<HestErrorSourceDescriptor>((int)sourceCount);
        for (int index = 0; index < (int)sourceCount; index++)
        {
            int remaining = tableLength - offset;
            if (remaining < 2) return Fail("TruncatedSourceType", true, sourceCount, sources, offset);
            ushort type = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(declaredTable[offset..]);

            int length;
            bool knownType = true;
            ushort? sourceId = null;
            if (type >= 12)
            {
                if (revision < 2)
                    return Fail("UnsupportedLegacySourceType", true, sourceCount, sources, offset);
                if (remaining < 4) return Fail("TruncatedExtensionHeader", true, sourceCount, sources, offset);
                length = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(declaredTable[(offset + 2)..]);
                if (length < 4) return Fail("InvalidExtensionLength", true, sourceCount, sources, offset + 2);
                knownType = false;
            }
            else
            {
                // ACPI HEST source types 3–5 are reserved; their layouts are not defined.
                if (type is >= 3 and <= 5) return Fail("ReservedSourceType", true, sourceCount, sources, offset);
                int prefixLength;
                int bankCountOffset = -1;
                int bankSize = 28;
                switch (type)
                {
                    case 0: prefixLength = 40; bankCountOffset = 32; break; // IA-32 MCE
                    case 1: prefixLength = 48; bankCountOffset = 44; break; // IA-32 corrected MCE
                    case 2: prefixLength = 20; break;                      // IA-32 NMI
                    case 6: prefixLength = 48; break;                      // PCIe Root Port AER
                    case 7: prefixLength = 44; break;                      // PCIe Device AER
                    case 8: prefixLength = 56; break;                      // PCIe Bridge AER
                    case 9: prefixLength = 64; break;                      // Generic Hardware Error
                    case 10: prefixLength = 92; break;                    // Generic Hardware Error v2
                    case 11: prefixLength = 48; bankCountOffset = 44; break; // Deferred IA-32 MCE
                    default: return Fail("UnsupportedLegacySourceType", true, sourceCount, sources, offset);
                }

                if (remaining < prefixLength) return Fail("TruncatedSource", true, sourceCount, sources, offset);
                sourceId = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(declaredTable[(offset + 2)..]);
                length = prefixLength;
                if (bankCountOffset >= 0)
                {
                    int bankCount = declaredTable[offset + bankCountOffset];
                    length += bankCount * bankSize;
                }
            }

            if (length > remaining) return Fail("TruncatedSource", true, sourceCount, sources, offset);
            if (revision >= 2 && type < 12)
            {
                if (previousLegacyType is { } previous && type < previous)
                    return Fail("LegacySourceTypesOutOfOrder", true, sourceCount, sources, offset);
                previousLegacyType = type;
            }

            sources.Add(new HestErrorSourceDescriptor(index, type, sourceId, offset, length, knownType));
            offset += length;
        }

        if (offset != tableLength) return Fail("UnexpectedTrailingBytes", true, sourceCount, sources, offset);
        return new HestParseResult(true, true, sourceCount, sources.AsReadOnly(), string.Empty, null);
    }

    /// <summary>BERT 開機錯誤區長度：標頭(36)+BootErrorRegionLength(u32@36)。非 BERT 或過短回 null。實際錯誤記錄在實體位址，需 ring0（Phase 3）。</summary>
    [SpecRef("ACPI Spec, BERT 表：Boot Error Region Length u32 @36（Boot Error Region 位址在同表 @40 起）")]
    public static uint? BertBootErrorRegionLength(ReadOnlySpan<byte> table)
        => table.Length >= 48 && table[..4].SequenceEqual("BERT"u8) ? BitConverter.ToUInt32(table[36..40]) : null;

    /// <summary>MCFG 的全部條目。條目格式：基底 u64@0、PCI 群組 u16@8、起始 bus@10、結束 bus@11。
    /// 僅採用宣告長度內、校驗和與全部範圍均有效的完整表；任何條目畸形時整表拒解。
    /// 非 MCFG、無條目或畸形表回空陣列；需區分原因的呼叫端使用帶 issue 的多載。</summary>
    [SpecRef("ACPI 6.6 §5.2.6 Table 5.4: declared Length and whole-table Checksum; PCI Firmware Spec §4.1.2 Tables 4-2/4-3: MCFG 44-byte prefix, 16-byte allocation entries; PCIe Base Spec §7.2.2: bus-based ECAM offset, 1 MiB per bus")]
    public static IReadOnlyList<McfgEntry> McfgEntries(ReadOnlySpan<byte> table)
        => McfgEntries(table, out _);

    /// <summary>MCFG parser with a stable diagnostic code. Empty issue means a valid table, including a table with zero entries.</summary>
    [SpecRef("ACPI 6.6 §5.2.6 Table 5.4: declared Length and whole-table Checksum; PCI Firmware Spec §4.1.2 Tables 4-2/4-3: MCFG allocation structure; PCIe Base Spec §7.2.2: Base + bus/device/function/register ECAM addressing")]
    public static IReadOnlyList<McfgEntry> McfgEntries(ReadOnlySpan<byte> table, out string issue)
    {
        issue = string.Empty;
        if (table.Length < 4 || !table[..4].SequenceEqual("MCFG"u8))
        {
            issue = "NotMcfg";
            return [];
        }
        if (table.Length < 44)
        {
            issue = "TableTooShort";
            return [];
        }
        uint declaredLength = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(table[4..8]);
        if (declaredLength < 44)
        {
            issue = "DeclaredLengthTooSmall";
            return [];
        }
        if (declaredLength > table.Length)
        {
            issue = "DeclaredLengthExceedsBuffer";
            return [];
        }
        int length = (int)declaredLength; // bounded by the ReadOnlySpan length above
        if ((length - 44) % 16 != 0)
        {
            issue = "IncompleteAllocationEntry";
            return [];
        }
        int count = (length - 44) / 16;
        if (count > MaxMcfgAllocationCount)
        {
            issue = "McfgAllocationLimitExceeded";
            return [];
        }
        var declaredTable = table[..length];
        if (Checksum(declaredTable) != 0)
        {
            issue = "ChecksumMismatch";
            return [];
        }

        var entries = new List<McfgEntry>(count);
        for (int i = 0; i < count; i++)
        {
            int off = 44 + i * 16;
            ulong baseAddress = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(declaredTable[off..(off + 8)]);
            ushort segment = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(declaredTable[(off + 8)..(off + 10)]);
            byte startBus = declaredTable[off + 10], endBus = declaredTable[off + 11];
            if (startBus > endBus)
            {
                issue = "ReversedBusRange";
                return [];
            }
            // MCFG Base describes bus 0 even when StartBus is nonzero. Validate the
            // last byte of the entire declared bus window, not only the bounded scan.
            ulong lastOffset = (((ulong)endBus + 1) << 20) - 1;
            if (baseAddress > ulong.MaxValue - lastOffset)
            {
                issue = "EcamAddressOverflow";
                return [];
            }
            entries.Add(new McfgEntry(baseAddress, segment, startBus, endBus));
        }
        if (HasConflictingMcfgAllocations(entries))
        {
            issue = "ConflictingEcamAllocation";
            return [];
        }
        if (HasAliasedMcfgAllocations(entries))
        {
            issue = "AliasedEcamAllocation";
            return [];
        }
        return entries;
    }

    /// <summary>Parse a complete ACPI enumeration before authorizing an ECAM address.
    /// Conflicting nonzero bases for the same segment/bus are rejected across table boundaries.
    /// Equal (segment, base) overlaps/duplicates remain valid; distinct logical maps
    /// may not intersect physically. Work is limited to 4096 tables/allocations.</summary>
    [SpecRef("PCI Firmware Spec §4.1.2 Tables 4-2/4-3: MCFG layout (inherited attribution); Linux v6.18 Documentation/PCI/acpi-info.rst and arch/x86/pci/mmconfig-shared.c: bus-0-based inclusive physical windows; conflict/alias rejection and 4096-table/allocation budgets are XinSpect policy, not normative PCI limits")]
    public static IReadOnlyList<McfgEntry> McfgEntries(IEnumerable<byte[]> tables, out string issue)
    {
        var entries = new List<McfgEntry>();
        int tableCount = 0;
        foreach (var table in tables)
        {
            if (++tableCount > MaxMcfgTableCount)
            {
                issue = "McfgTableLimitExceeded";
                return [];
            }
            var parsed = McfgEntries(table, out issue);
            if (issue == "NotMcfg") continue;
            if (issue != string.Empty) return [];
            if (parsed.Count > MaxMcfgAllocationCount - entries.Count)
            {
                issue = "McfgAllocationLimitExceeded";
                return [];
            }
            entries.AddRange(parsed);
        }
        if (HasConflictingMcfgAllocations(entries))
        {
            issue = "ConflictingEcamAllocation";
            return [];
        }
        if (HasAliasedMcfgAllocations(entries))
        {
            issue = "AliasedEcamAllocation";
            return [];
        }
        issue = string.Empty;
        return entries;
    }

    private static bool HasConflictingMcfgAllocations(IReadOnlyList<McfgEntry> entries)
    {
        McfgEntry? window = null;
        foreach (var entry in entries.Where(e => e.Base != 0)
            .OrderBy(e => e.SegmentGroup).ThenBy(e => e.StartBus).ThenBy(e => e.EndBus))
        {
            if (window is null || entry.SegmentGroup != window.SegmentGroup || entry.StartBus > window.EndBus)
            {
                window = entry;
                continue;
            }
            // ECAM uses Base + (bus << 20). Different bases for an intersecting bus
            // name different physical addresses for one logical function.
            if (entry.Base != window.Base) return true;
            if (entry.EndBus > window.EndBus) window = entry;
        }
        return false;
    }

    private static bool HasAliasedMcfgAllocations(IReadOnlyList<McfgEntry> entries)
    {
        // Duplicate/overlapping descriptors of one affine logical mapping are
        // legitimate evidence. Normalize only equal (segment, base) groups and
        // retain original descriptors in the public result. Never merge segments.
        var physical = new List<(ulong Start, ulong End)>();
        McfgEntry? window = null;
        void FlushWindow()
        {
            if (window is null) return;
            // Every entry already passed the full-window overflow check. Keep
            // inclusive endpoints, including ulong.MaxValue; never form End + 1.
            physical.Add((window.Base + ((ulong)window.StartBus << 20),
                window.Base + ((((ulong)window.EndBus + 1) << 20) - 1)));
        }
        foreach (var entry in entries.Where(e => e.Base != 0)
            .OrderBy(e => e.SegmentGroup).ThenBy(e => e.Base)
            .ThenBy(e => e.StartBus).ThenBy(e => e.EndBus))
        {
            if (window is not null && entry.SegmentGroup == window.SegmentGroup
                && entry.Base == window.Base && entry.StartBus <= window.EndBus)
            {
                if (entry.EndBus > window.EndBus) window = window with { EndBus = entry.EndBus };
                continue;
            }
            FlushWindow();
            window = entry;
        }
        FlushWindow();

        ulong? previousEnd = null;
        foreach (var interval in physical.OrderBy(w => w.Start).ThenBy(w => w.End))
        {
            // After same-map normalization, any inclusive physical intersection
            // joins distinct logical maps. Reject by local authorization policy.
            if (previousEnd is { } end && interval.Start <= end) return true;
            previousEnd = interval.End;
        }
        return false;
    }

    [SpecRef("ACPI Spec, MCFG 條目佈局同 McfgEntries；segment 0 條目＝平台 ECAM 基底（PCIe Spec §7.2.2 對應）")]
    public static (ulong Base, byte StartBus, byte EndBus)? McfgPrimaryEcam(ReadOnlySpan<byte> table)
    {
        var first = McfgEntries(table).FirstOrDefault();
        return first is { } e ? (e.Base, e.StartBus, e.EndBus) : null;
    }

    private static byte Checksum(ReadOnlySpan<byte> bytes)
    {
        byte sum = 0;
        foreach (byte b in bytes) sum += b;
        return sum;
    }
}

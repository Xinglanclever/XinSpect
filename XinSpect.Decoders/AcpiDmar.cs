namespace XinSpect;

/// <summary>DMAR 子結構標頭：型別（u16）與長度（u16）。</summary>
public readonly record struct DmarStructure(ushort Type, ushort Length, int Offset);

/// <summary>Device Scope 中的一級 PCI path（原始 device／function，不推導目前 PCI 拓撲）。</summary>
public readonly record struct DmarPciPath(byte Device, byte Function);

/// <summary>6-byte Device Scope 標頭與其全部 2-byte PCI path 節點；未知 Type 也只保留回報。</summary>
public sealed record DmarDeviceScope(byte Type, byte Length, byte Flags, byte Reserved,
    byte EnumerationId, byte StartBus, IReadOnlyList<DmarPciPath> PciPath);

/// <summary>DRHD。舊 positional 成員保留相容；CoversWholeMachine 只是歷史錯名的 bit0，並非全機保證。</summary>
/// <remarks>舊 DeviceScopes 的 Start／End 並不存在於 wire format；解碼器不再填虛構範圍，請用 ScopeEntries。</remarks>
public readonly record struct DmarDrhd(
    byte Flags, ushort Segment, ulong RegisterBase,
    bool CoversWholeMachine, IReadOnlyList<(ushort Start, ushort End)> DeviceScopes)
{
    public bool IncludeAllPciDevicesInSegment => (Flags & 1) != 0;
    public IReadOnlyList<DmarDeviceScope> ScopeEntries { get; init; } = [];
}

/// <summary>RMRR：韌體回報的保留記憶體與裝置 scopes，不表示已驗證實際 DMA 保護。</summary>
/// <remarks>舊 DeviceScopes 只留 API 形狀，解碼器不填不存在的 Start／End；請用 ScopeEntries。</remarks>
public readonly record struct DmarRmrr(
    ushort Segment, ulong BaseAddress, ulong Limit,
    IReadOnlyList<(ushort Start, ushort End)> DeviceScopes)
{
    public IReadOnlyList<DmarDeviceScope> ScopeEntries { get; init; } = [];
}

/// <summary>ATSR：韌體回報 root-port ATS 能力範圍，非 OS 啟用狀態。</summary>
/// <remarks>舊 DeviceScopes 只留 API 形狀，解碼器不填不存在的 Start／End；請用 ScopeEntries。</remarks>
public readonly record struct DmarAtsr(
    byte Flags, ushort Segment, IReadOnlyList<(ushort Start, ushort End)> DeviceScopes)
{
    public bool AllPortsInSegment => (Flags & 1) != 0;
    public IReadOnlyList<DmarDeviceScope> ScopeEntries { get; init; } = [];
}

/// <summary>已驗證的子結構前綴與完整性；Complete=false 時前綴不能當完整計數。</summary>
public sealed record DmarParseResult(IReadOnlyList<DmarStructure> Structures,
    bool Complete, int? IssueOffset, string? Issue);

/// <summary>ACPI DMAR 純解碼器：只解讀韌體格式，不驗證 IOMMU／ATS 是否啟用或安全。</summary>
public static class AcpiDmar
{
    public const ushort TypeDrhd = 0;
    public const ushort TypeRmrr = 1;
    public const ushort TypeAtsr = 2;
    public const ushort TypeRhsa = 3;
    public const ushort TypeAndd = 4;
    public const ushort TypeSidp = 5;

    /// <summary>相容的已驗證前綴投影；需完整計數的消費端必須先檢查 Parse.Complete。</summary>
    [SpecRef("Intel VT-d r2.3 DMAR: ACPI header 36 bytes + HAW/Flags/Reserved 12 bytes; subtable Type u16, Length u16; bounded by ACPI Header.Length")]
    public static IReadOnlyList<DmarStructure> Structures(ReadOnlySpan<byte> table)
        => Parse(table).Structures;

    /// <summary>驗證宣告表長、全部子結構與已支援容器的 scopes；壞尾明確回報，不補零。</summary>
    public static DmarParseResult Parse(ReadOnlySpan<byte> table)
    {
        var list = new List<DmarStructure>();
        if (table.Length < AcpiTable.HeaderLength + 12 || !table[..4].SequenceEqual("DMAR"u8))
            return Invalid(0, "DMAR 簽章或固定表頭不完整。");
        uint declared = BitConverter.ToUInt32(table[4..]);
        if (declared < AcpiTable.HeaderLength + 12 || declared > table.Length)
            return Invalid(4, "ACPI 宣告長度小於 DMAR 固定表頭或超過可用資料。");
        int end = (int)declared;
        int off = AcpiTable.HeaderLength + 12;
        while (off < end)
        {
            if (end - off < 4)
                return Invalid(off, "子結構標頭截斷。");
            ushort type = BitConverter.ToUInt16(table[off..]);
            ushort len = BitConverter.ToUInt16(table[(off + 2)..]);
            if (len < 4 || len > end - off)
                return Invalid(off, "子結構長度不足或超過宣告表尾。");
            var structure = new DmarStructure(type, len, off);
            int fixedLength = FixedLength(type);
            if (len < fixedLength)
                return Invalid(off, "已支援子結構的固定欄位截斷。");
            if (fixedLength > 4 && !TryScopes(table, structure, out _, out int issueOffset, out string? issue))
                return Invalid(issueOffset, issue!);
            list.Add(structure);
            off += len;
        }
        return new(list, true, null, null);

        DmarParseResult Invalid(int offset, string issue) => new(list, false, offset, issue);
    }

    /// <summary>保留公開 raw tuple：HostAddressWidth 是 wire 編碼，顯示位元數須先轉 int 再 +1。</summary>
    [SpecRef("Intel VT-d r2.3 DMAR fixed header: encoded Host Address Width u8@36, Flags u8@37; decoded width = encoded + 1")]
    public static (byte HostAddressWidth, byte Flags)? Header(ReadOnlySpan<byte> table)
        => table.Length >= AcpiTable.HeaderLength + 2 && table[..4].SequenceEqual("DMAR"u8)
            ? (table[36], table[37])
            : null;

    /// <summary>DRHD 的 INCLUDE_ALL 只對同一 PCI segment；未設此旗標仍可用明確 scopes。</summary>
    [SpecRef("Intel VT-d DMAR DRHD: Flags u8@4, Segment u16@6, Register Base u64@8; fixed 16 bytes then variable Device Scopes (6-byte header + 2-byte path nodes)")]
    public static IReadOnlyList<DmarDrhd> Drhds(ReadOnlySpan<byte> table)
    {
        var list = new List<DmarDrhd>();
        foreach (var s in Structures(table))
        {
            if (s.Type != TypeDrhd) continue;
            byte flags = table[s.Offset + 4];
            list.Add(new DmarDrhd(flags,
                BitConverter.ToUInt16(table[(s.Offset + 6)..]),
                BitConverter.ToUInt64(table[(s.Offset + 8)..]),
                (flags & 1) != 0, []) { ScopeEntries = ReadScopes(table, s) });
        }
        return list;
    }

    /// <summary>RMRR 的實體位址與韌體所列裝置 scopes；不判定實際轉譯或保護狀態。</summary>
    [SpecRef("Intel VT-d DMAR RMRR: Segment u16@6, Base u64@8, Limit u64@16; fixed 24 bytes then variable Device Scopes")]
    public static IReadOnlyList<DmarRmrr> Rmrrs(ReadOnlySpan<byte> table)
    {
        var list = new List<DmarRmrr>();
        foreach (var s in Structures(table))
        {
            if (s.Type != TypeRmrr) continue;
            list.Add(new DmarRmrr(
                BitConverter.ToUInt16(table[(s.Offset + 6)..]),
                BitConverter.ToUInt64(table[(s.Offset + 8)..]),
                BitConverter.ToUInt64(table[(s.Offset + 16)..]),
                []) { ScopeEntries = ReadScopes(table, s) });
        }
        return list;
    }

    /// <summary>ATSR ALL_PORTS=0 使用明確 root-port scopes，不表示禁用 ATS。</summary>
    [SpecRef("Intel VT-d DMAR ATSR: Flags u8@4 (bit0 ALL_PORTS), Segment u16@6; fixed 8 bytes then variable Device Scopes")]
    public static IReadOnlyList<DmarAtsr> Atsrs(ReadOnlySpan<byte> table)
    {
        var list = new List<DmarAtsr>();
        foreach (var s in Structures(table))
        {
            if (s.Type != TypeAtsr) continue;
            list.Add(new DmarAtsr(table[s.Offset + 4],
                BitConverter.ToUInt16(table[(s.Offset + 6)..]),
                []) { ScopeEntries = ReadScopes(table, s) });
        }
        return list;
    }

    private static int FixedLength(ushort type) => type switch
    {
        TypeDrhd => 16,
        TypeRmrr => 24,
        TypeAtsr => 8,
        _ => 4,
    };

    private static IReadOnlyList<DmarDeviceScope> ReadScopes(ReadOnlySpan<byte> table, DmarStructure structure)
    {
        TryScopes(table, structure, out var scopes, out _, out _);
        return scopes;
    }

    private static bool TryScopes(ReadOnlySpan<byte> table, DmarStructure structure,
        out IReadOnlyList<DmarDeviceScope> scopes, out int issueOffset, out string? issue)
    {
        var list = new List<DmarDeviceScope>();
        scopes = list;
        int p = structure.Offset + FixedLength(structure.Type);
        int end = structure.Offset + structure.Length;
        issueOffset = p;
        issue = null;
        while (p < end)
        {
            issueOffset = p;
            if (end - p < 6)
            {
                issue = "Device Scope 的 6-byte 標頭截斷。";
                return false;
            }
            byte length = table[p + 1];
            if (length < 6 || length > end - p || (length - 6) % 2 != 0)
            {
                issue = "Device Scope 長度不足、超過容器或 PCI path 非 2-byte 節點。";
                return false;
            }
            var path = new List<DmarPciPath>();
            for (int node = p + 6; node < p + length; node += 2)
                path.Add(new(table[node], table[node + 1]));
            list.Add(new(table[p], length, table[p + 2], table[p + 3],
                table[p + 4], table[p + 5], path));
            p += length;
        }
        return true;
    }

    /// <summary>已驗證前綴的型別計數；完整性仍由 Parse.Complete 表示。</summary>
    public static IReadOnlyDictionary<ushort, int> CountByType(ReadOnlySpan<byte> table)
    {
        var counts = new Dictionary<ushort, int>();
        foreach (var s in Structures(table))
            counts[s.Type] = counts.TryGetValue(s.Type, out int n) ? n + 1 : 1;
        return counts;
    }

    public static string? DescribeType(ushort type) => type switch
    {
        TypeDrhd => "硬體單位（DRHD）",
        TypeRmrr => "保留記憶體區域（RMRR）",
        TypeAtsr => "位址轉譯服務（ATSR）",
        TypeRhsa => "保留記憶體區域（RHSA）",
        TypeAndd => "ACPI 具名裝置（ANDD）",
        TypeSidp => "SID 對照（SIDP）",
        _ => null,
    };
}

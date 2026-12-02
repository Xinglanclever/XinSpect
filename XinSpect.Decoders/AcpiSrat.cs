using System.Buffers.Binary;

namespace XinSpect;

/// <summary>SRAT 的處理器親和結構：鄰近域、APIC/x2APIC ID、是否啟用。</summary>
public readonly record struct SratProcessorAffinity(
    uint ProximityDomain, uint ApicId, bool Enabled, bool IsX2Apic);

/// <summary>SRAT 的記憶體親和結構：鄰近域與它涵蓋的實體位址範圍。</summary>
public readonly record struct SratMemoryAffinity(
    uint ProximityDomain, ulong BaseAddress, ulong Length, bool Enabled);

/// <summary>一般啟動器的完整 16-byte 原始裝置控制代碼；Type 為韌體的判別值，不代表已解析或綁定 OS 裝置。</summary>
public readonly record struct SratGenericDeviceHandle(byte Type, ulong Bytes0To7, ulong Bytes8To15)
{
    /// <summary>按表內位元組順序顯示全部 16 bytes，不作 GUID 或整數身份轉換。</summary>
    public string RawHex
    {
        get
        {
            Span<byte> bytes = stackalloc byte[16];
            BinaryPrimitives.WriteUInt64LittleEndian(bytes, Bytes0To7);
            BinaryPrimitives.WriteUInt64LittleEndian(bytes[8..], Bytes8To15);
            return Convert.ToHexString(bytes);
        }
    }
}

/// <summary>SRAT 型別 5：韌體宣告的親和。舊四參數 API 保留；Handle 只能承載原始控制代碼的低 32 位元。</summary>
public readonly record struct SratGenericAffinity(
    uint ProximityDomain, byte DeviceHandleType,
    [property: Obsolete("Handle 僅保留原始控制代碼的低 32 位元，不是完整裝置身份；請使用 FullDeviceHandle。")]
    uint Handle, uint Flags)
{
    /// <summary>解碼器填入完整原始欄位；舊四參數物件未提供時為 null，不以零補成完整身份。</summary>
    public SratGenericDeviceHandle? FullDeviceHandle { get; init; }

    /// <summary>舊 API 缺少完整控制代碼的診斷；不推斷裝置不存在。</summary>
    public string? DeviceHandleUnavailableReason => FullDeviceHandle is null
        ? "舊 API 僅提供低 32 位元；完整 16-byte 裝置控制代碼未提供"
        : null;
}

/// <summary>
/// ACPI SRAT（System Resource Affinity Table）的純解碼器：
/// <b>「哪個處理器、哪塊記憶體屬於哪個 NUMA 節點」的權威陳述</b>。
///
/// <para>
/// <b>為什麼它與 SLIT 是一對：</b>
/// SLIT 說的是「節點之間的距離」（相對值），SRAT 說的是「誰屬於哪個節點」（歸屬）。
/// 兩者合起來才能回答「這個量測為什麼慢」——<b>資料可能落在別的節點上</b>。
/// 本專案原本只有 SLIT 那一半（<c>numa.slit.nodes</c> 與 <c>numa.distance.*</c>），
/// 這一支補上歸屬那一半。
/// </para>
///
/// <para>
/// <b>界線：這是韌體宣告的歸屬，不是 OS 實際的排程。</b>
/// OS 可以（而且常常）覆寫或忽略它；SRAT 說某個處理器屬於節點 0，
/// 不代表排程器真的把它當節點 0。<b>不一致是事實，不是判決。</b>
/// </para>
/// </summary>
public static class AcpiSrat
{
    public const byte TypeProcessorAffinity = 0;
    public const byte TypeMemoryAffinity = 1;
    public const byte TypeProcessorX2ApicAffinity = 2;
    public const byte TypeGenericAffinity = 5;

    /// <summary>
    /// 走訪全部子結構（自表頭 36 bytes ＋ 固定欄位 12 bytes 之後起）。
    /// 型別與長度都是 8 位元；長度不可信即停。
    /// </summary>
    [SpecRef("ACPI 6.5 §5.2.16 Table 5.55: Header 36 bytes＋Reserved u32@36（must be 1）・Reserved u64@40；其後每子結構 type u8@0、length u8@1")]
    public static IReadOnlyList<(byte Type, byte Length, int Offset)> Structures(ReadOnlySpan<byte> table)
        => Structures(table, out _);

    /// <summary>保留可驗證的完整前綴，另回報框架錯誤；需要完整表的消費端必須檢查診斷。</summary>
    [SpecRef("ACPI 6.5 §5.2.16 Table 5.55: 48-byte fixed prefix and length-coded affinity structures")]
    public static IReadOnlyList<(byte Type, byte Length, int Offset)> Structures(
        ReadOnlySpan<byte> table, out string? unavailableReason)
    {
        unavailableReason = null;
        if (table.Length < AcpiTable.HeaderLength + 12 || !table[..4].SequenceEqual("SRAT"u8))
        {
            unavailableReason = "SRAT 表短於固定表頭或簽章不符";
            return [];
        }
        var list = new List<(byte, byte, int)>();
        int off = AcpiTable.HeaderLength + 12;
        while (off < table.Length)
        {
            int remaining = table.Length - off;
            if (remaining < 2)
            {
                unavailableReason = "SRAT 子結構表頭不完整";
                break;
            }
            byte type = table[off];
            byte len = table[off + 1];
            // 用剩餘長度比較，避免 off + len 溢位；不把完整前綴冒充全表。
            if (len < 2 || len > remaining)
            {
                unavailableReason = "SRAT 子結構長度無效或超出表尾";
                break;
            }
            list.Add((type, len, off));
            off += len;
        }
        return list;
    }

    /// <summary>讀取 @36 的原始欄位：規格保留值為 1（上游稱 Table Revision）；本方法不驗證其值。</summary>
    [SpecRef("ACPI 6.5 §5.2.16 Table 5.55：Reserved u32@36（must be 1 for backward compatibility）、Reserved u64@40")]
    public static uint? ReservedField(ReadOnlySpan<byte> table)
        => table.Length >= AcpiTable.HeaderLength + 4 && table[..4].SequenceEqual("SRAT"u8)
            ? BitConverter.ToUInt32(table[36..40])
            : null;

    /// <summary>
    /// 處理器親和（型別 0，長 16）：鄰近域低 8 位元在 @2、高 24 位元依序在 @9..11。
    /// 完整保留 32 位元，不把 SAPIC EID@8 或 Clock Domain@12 混入鄰近域。
    /// </summary>
    [SpecRef("ACPI 6.5 §5.2.16.1 Table 5.56（Processor Local APIC/SAPIC Affinity）：Type u8@0、Length u8@1、Proximity Domain Low u8@2、APIC ID u8@3、Flags u32@4、Local SAPIC EID u8@8、Proximity Domain High u8[3]@9..11、Clock Domain u32@12（共 16 bytes）")]
    public static IReadOnlyList<SratProcessorAffinity> ProcessorAffinities(ReadOnlySpan<byte> table)
    {
        var list = new List<SratProcessorAffinity>();
        foreach (var (type, len, off) in Structures(table))
        {
            if (type != TypeProcessorAffinity || len < 16) continue;
            uint domain = table[off + 2]
                | ((uint)table[off + 9] << 8)
                | ((uint)table[off + 10] << 16)
                | ((uint)table[off + 11] << 24);
            uint flags = BitConverter.ToUInt32(table[(off + 4)..]);
            list.Add(new SratProcessorAffinity(domain, table[off + 3], (flags & 1) != 0, false));
        }
        return list;
    }

    /// <summary>處理器 x2APIC 親和（型別 2，長 24）：x2APIC ID 是 32 位元，鄰近域也是 32 位元。</summary>
    [SpecRef("ACPI Spec r6.5, Table 5.42（Processor Local x2APIC Affinity）：Reserved u16@2、Proximity Domain u32@4、X2APIC ID u32@8、Flags u32@12、Clock Domain u32@16（共 24 bytes）")]
    public static IReadOnlyList<SratProcessorAffinity> X2ApicAffinities(ReadOnlySpan<byte> table)
    {
        var list = new List<SratProcessorAffinity>();
        foreach (var (type, len, off) in Structures(table))
        {
            if (type != TypeProcessorX2ApicAffinity || len < 24) continue;
            uint flags = BitConverter.ToUInt32(table[(off + 12)..]);
            list.Add(new SratProcessorAffinity(
                BitConverter.ToUInt32(table[(off + 4)..]),
                BitConverter.ToUInt32(table[(off + 8)..]),
                (flags & 1) != 0, true));
        }
        return list;
    }

    /// <summary>
    /// 記憶體親和（型別 1，長 40）：一個鄰近域涵蓋哪一段實體位址。
    /// 位址與長度都是 64 位元——<b>把它們當 32 位元讀會讓高位被截掉</b>，
    /// 而截掉之後的位址看起來仍然「像個位址」。
    /// </summary>
    [SpecRef("ACPI Spec r6.5, Table 5.43（Memory Affinity）：Proximity Domain u32@2、Reserved u16@6、Base Address u64@8、Length u64@16、Reserved u32@24、Flags u32@28（共 40 bytes）")]
    public static IReadOnlyList<SratMemoryAffinity> MemoryAffinities(ReadOnlySpan<byte> table)
    {
        var list = new List<SratMemoryAffinity>();
        foreach (var (type, len, off) in Structures(table))
        {
            if (type != TypeMemoryAffinity || len < 40) continue;
            uint flags = BitConverter.ToUInt32(table[(off + 28)..]);
            list.Add(new SratMemoryAffinity(
                BitConverter.ToUInt32(table[(off + 2)..]),
                BitConverter.ToUInt64(table[(off + 8)..]),
                BitConverter.ToUInt64(table[(off + 16)..]),
                (flags & 1) != 0));
        }
        return list;
    }

    /// <summary>一般親和（型別 5，固定前綴 32 bytes）：保留完整 16-byte 控制代碼及正確旗標；畸形輸入回空。</summary>
    [SpecRef("ACPI 6.5 §5.2.16.6 Table 5.64: Reserved u8@2、Device Handle Type u8@3、Proximity Domain u32@4、Device Handle byte[16]@8、Flags u32@24、Reserved u32@28（共 32 bytes）")]
    public static IReadOnlyList<SratGenericAffinity> GenericAffinities(ReadOnlySpan<byte> table)
        => GenericAffinities(table, out _);

    /// <summary>完整框架或型別 5 長度無效時拒絕整個一般啟動器清單；不把已解碼前綴發布為完整計數。</summary>
    [SpecRef("ACPI 6.5 §5.2.16.6 Table 5.64: Generic Initiator Affinity length 32, 16-byte Device Handle and Flags at byte 24")]
    public static IReadOnlyList<SratGenericAffinity> GenericAffinities(
        ReadOnlySpan<byte> table, out string? unavailableReason)
    {
        var structures = Structures(table, out unavailableReason);
        if (unavailableReason is not null) return [];
        var list = new List<SratGenericAffinity>();
        foreach (var (type, len, off) in structures)
        {
            if (type != TypeGenericAffinity) continue;
            if (len < 32)
            {
                unavailableReason = "SRAT 型別 5 一般啟動器結構短於 32 bytes；完整裝置控制代碼或旗標缺失";
                return [];
            }
            byte handleType = table[off + 3];
            list.Add(new SratGenericAffinity(
                BinaryPrimitives.ReadUInt32LittleEndian(table[(off + 4)..]),
                handleType,
                BinaryPrimitives.ReadUInt32LittleEndian(table[(off + 8)..]),
                BinaryPrimitives.ReadUInt32LittleEndian(table[(off + 24)..]))
            {
                FullDeviceHandle = new SratGenericDeviceHandle(handleType,
                    BinaryPrimitives.ReadUInt64LittleEndian(table[(off + 8)..]),
                    BinaryPrimitives.ReadUInt64LittleEndian(table[(off + 16)..]))
            });
        }
        return list;
    }

    /// <summary>依型別統計——未收錄的型別要留下來而不是丟掉。</summary>
    public static IReadOnlyDictionary<byte, int> CountByType(ReadOnlySpan<byte> table)
    {
        var counts = new Dictionary<byte, int>();
        foreach (var (type, _, _) in Structures(table))
            counts[type] = counts.TryGetValue(type, out int n) ? n + 1 : 1;
        return counts;
    }

    /// <summary>型別的中文名；認不得的型別回 null（呼叫端要把它當事實說出來）。</summary>
    public static string? DescribeType(byte type) => type switch
    {
        TypeProcessorAffinity => "處理器親和",
        TypeMemoryAffinity => "記憶體親和",
        TypeProcessorX2ApicAffinity => "處理器 x2APIC 親和",
        3 => "GICC 親和",
        4 => "GIC ITS 親和",
        TypeGenericAffinity => "一般啟動器親和",
        _ => null,
    };
}

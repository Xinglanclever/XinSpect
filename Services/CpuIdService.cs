using System.Collections.ObjectModel;
using System.Numerics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Buffers.Binary;

namespace XinSpect;

/// <summary>單一快取層的 CPUID 解碼結果（leaf 0x04 子葉）。</summary>
public sealed class CpuIdCacheRow
{
    public CpuIdCacheRow(string level, string capacity, string ways, string line, string sets, string shared, string inclusive)
    {
        Level = level; Capacity = capacity; Ways = ways; Line = line; Sets = sets; Shared = shared; Inclusive = inclusive;
    }
    public string Level { get; }
    public string Capacity { get; }
    public string Ways { get; }
    public string Line { get; }
    public string Sets { get; }
    public string Shared { get; }
    public string Inclusive { get; }
}

/// <summary>單一指令集／功能位元。</summary>
public sealed class CpuIdFeatureChip
{
    public CpuIdFeatureChip(string name, string source) { Name = name; Source = source; }
    public string Name { get; }
    public string Source { get; }   // 來源葉位（如「0x7/0 EBX.5」），誠實交代出處
}

/// <summary>單一拓樸層級（leaf 0x0B／0x1F 子葉）。</summary>
public sealed class CpuIdTopologyRow
{
    public CpuIdTopologyRow(string leaf, string level, string count, string shift)
    { Leaf = leaf; Level = level; Count = count; Shift = shift; }
    public string Leaf { get; }
    public string Level { get; }
    public string Count { get; }
    public string Shift { get; }
}

/// <summary>鍵值資訊列（品牌、供應商、位址位元等）。</summary>
public sealed class CpuIdInfoRow
{
    public CpuIdInfoRow(string key, string value) { Key = key; Value = value; }
    public string Key { get; }
    public string Value { get; }
}

/// <summary>
/// CPUID 晶片直讀：以 .NET 內建的 <see cref="X86Base.CpuId"/> 直接問矽晶片——
/// 不需要 native code、驅動或管理員權限。展開快取幾何（leaf 0x04 子葉）、指令集位元、
/// 宣告頻率（0x16）與TSC比值（0x15）、擴充拓樸（0x0B／0x1F）、混合架構標記（0x1A）與位址位元（0x80000008）。
/// </summary>
/// <remarks>誠實界線：讀不到的葉位一律顯示「—（未實作）」——超出 CPUID 最大葉位就絕不讀取，
/// 因為超出範圍的葉會回傳無意義值或最後一個有效葉的內容。解碼函式全為純函式（見 <see cref="Decoder"/>）。</remarks>
public sealed class CpuIdService
{
    public bool Supported { get; }

    public string Vendor { get; } = "—";
    public string Brand { get; } = "—";
    public string MaxLeafText { get; } = "—";
    public string AddressBitsText { get; } = "—";
    public string FrequencyText { get; } = "—";
    public string HybridText { get; } = "—";
    public string CacheStatus { get; } = "本平台不支援 x86 CPUID；未取得 leaf 4 快取宣告。";

    public ObservableCollection<CpuIdInfoRow> Info { get; } = [];
    public ObservableCollection<CpuIdCacheRow> Caches { get; } = [];
    public ObservableCollection<CpuIdFeatureChip> Features { get; } = [];
    public ObservableCollection<CpuIdTopologyRow> Topology { get; } = [];

    /// <summary>熱能與電源管理能力（leaf 0x06）：這顆晶片有沒有 HWP、Turbo、PLN、MPERF/APERF 回饋。</summary>
    public ObservableCollection<CpuIdInfoRow> Power { get; } = [];

    /// <summary>架構效能監測單元（leaf 0x0A）：版本、通用／固定計數器數量與位寬。</summary>
    public ObservableCollection<CpuIdInfoRow> Pmu { get; } = [];

    /// <summary>XSAVE 狀態元件（leaf 0x0D）：每個元件的大小與在儲存區中的位移。</summary>
    public ObservableCollection<CpuIdInfoRow> XSave { get; } = [];

    public bool HasPower => Power.Count > 0;
    public bool HasPmu => Pmu.Count > 0;
    public bool HasXSave => XSave.Count > 0;

    /// <summary>CPUID 拓樸與作業系統列舉的交叉驗證結論。</summary>
    public string TopologyCheckText { get; } = "—";

    /// <summary>恆定 TSC（leaf 0x80000007 EDX 位 8）：只陳述宣告，不保證時間換算或量測精度。</summary>
    public string InvariantTscText { get; } = "—";

    public CpuIdService()
    {
        if (!X86Base.IsSupported)
        {
            Supported = false;
            Info.Add(new CpuIdInfoRow("CPUID", "此平台不支援 x86 CPUID（非 x86 或不支援內建內向函式）。"));
            return;
        }
        Supported = true;

        var maxStd = (uint)X86Base.CpuId(0, 0).Eax;
        var maxExt = (uint)(uint)X86Base.CpuId(unchecked((int)0x80000000), 0).Eax;

        // 供應商：leaf 0 的 EBX＋EDX＋ECX 三段拼字串
        var r0 = X86Base.CpuId(0, 0);
        Vendor = Decoder.PackString(r0.Ebx, r0.Edx, r0.Ecx);

        // 品牌字串：0x80000002–4，12 個整數＝48 個 ASCII 字元
        Brand = ReadBrandText(maxExt, leaf =>
        {
            var r = X86Base.CpuId(unchecked((int)leaf), 0);
            return new CpuIdResult((uint)r.Eax, (uint)r.Ebx, (uint)r.Ecx, (uint)r.Edx);
        });

        MaxLeafText = $"標準 0x{maxStd:X} ・ 擴充 0x{maxExt:X}";

        Info.Add(new CpuIdInfoRow("供應商字串", Vendor));
        Info.Add(new CpuIdInfoRow("品牌字串（0x80000002–4）", Brand));
        Info.Add(new CpuIdInfoRow("最大葉位", MaxLeafText));

        // 既有64次預算；來源宣告及部分讀取狀態與逐描述元幾何一起發布。
        var cacheRead = ReadCacheRows(maxStd, sub =>
        {
            var r = X86Base.CpuId(4, (int)sub);
            return new CpuIdResult((uint)r.Eax, (uint)r.Ebx, (uint)r.Ecx, (uint)r.Edx);
        });
        CacheStatus = cacheRead.Status;
        foreach (var row in cacheRead.Rows) Caches.Add(row);

        // 0x16 的處理器／匯流排欄位與0x15的TSC比值分列，互不充當缺值替身。
        FrequencyText = ReadFrequencyText(maxStd, leaf =>
        {
            var r = X86Base.CpuId((int)leaf, 0);
            return new CpuIdResult((uint)r.Eax, (uint)r.Ebx, (uint)r.Ecx, (uint)r.Edx);
        });
        Info.Add(new CpuIdInfoRow("頻率欄位（0x16／0x15）", FrequencyText));

        // 位址位元
        if (maxExt >= 0x80000008)
        {
            var r = X86Base.CpuId(unchecked((int)0x80000008), 0);
            AddressBitsText = Decoder.DecodeAddressBits((uint)r.Eax);
            Info.Add(new CpuIdInfoRow("位址位元（實體／虛擬）", AddressBitsText));
        }

        // 擴充拓樸（0x1F 優先，無則 0x0B）
        uint topoLeaf = maxStd >= 0x1F ? 0x1Fu : (maxStd >= 0x0B ? 0x0Bu : 0u);
        int threadsPerCore = 0, logicalPerPackage = 0;
        if (topoLeaf != 0)
        {
            for (uint sub = 0; sub < 64; sub++)
            {
                var r = X86Base.CpuId((int)topoLeaf, (int)sub);
                var row = Decoder.DecodeTopologySubleaf((uint)r.Eax, (uint)r.Ebx, (uint)r.Ecx, sub);
                if (row is null) break;   // EBX 計數為 0＝最後一層之後
                Topology.Add(row);

                // 交叉驗證用的原始數字：EBX 是「該層級以下的邏輯處理器累計數」，
                // 故 SMT 層＝每核心執行緒數，最大者＝每封裝邏輯處理器數。
                int count = (int)((uint)r.Ebx & 0xFFFF);
                if (((uint)r.Ecx >> 8 & 0xFF) == 1) threadsPerCore = count;
                if (count > logicalPerPackage) logicalPerPackage = count;
            }
        }

        // 混合架構標記（0x1A）：12 代以後才有
        if (maxStd >= 0x1A)
        {
            var r = X86Base.CpuId(0x1A, 0);
            HybridText = Decoder.DecodeHybrid((uint)r.Eax);
        }
        Info.Add(new CpuIdInfoRow("混合架構（0x1A）", HybridText));

        // 恆定TSC僅為CPUID宣告，與時鐘同步／量測資格分開；缺葉明說未讀。
        InvariantTscText = maxExt >= 0x80000007
            ? Decoder.DecodeInvariantTsc((uint)X86Base.CpuId(unchecked((int)0x80000007), 0).Edx)
            : "—（0x80000007 葉位不存在，未讀取）";
        Info.Add(new CpuIdInfoRow("恆定 TSC（0x80000007）", InvariantTscText));

        // 熱能與電源管理能力（0x06）
        if (maxStd >= 0x06)
        {
            var r = X86Base.CpuId(0x06, 0);
            foreach (var row in Decoder.DecodePower((uint)r.Eax, (uint)r.Ebx, (uint)r.Ecx)) Power.Add(row);
        }

        // 架構效能監測單元（0x0A）
        if (maxStd >= 0x0A)
        {
            var r = X86Base.CpuId(0x0A, 0);
            foreach (var row in Decoder.DecodePmu((uint)r.Eax, (uint)r.Ebx, (uint)r.Edx)) Pmu.Add(row);
        }

        // 先驗XSAVE能力，再按本版2..62元件預算列舉；高位規範差異保留原值。
        foreach (var row in ReadXSaveRows(maxStd, (leaf, sub) =>
        {
            var r = X86Base.CpuId((int)leaf, sub);
            return new CpuIdResult((uint)r.Eax, (uint)r.Ebx, (uint)r.Ecx, (uint)r.Edx);
        })) XSave.Add(row);

        // 拓樸交叉驗證：CPUID 說的每封裝執行緒／核心數，對得上作業系統列舉的實際數量嗎
        var os = EnumerateOsTopology();
        TopologyCheckText = Decoder.CrossCheckTopology(
            threadsPerCore, logicalPerPackage, os.PhysicalCores, os.Logical);
        Info.Add(new CpuIdInfoRow("拓樸交叉驗證（CPUID vs 作業系統）", TopologyCheckText));

        // 同一葉／子葉的功能位元使用同一次回報；先驗最大葉及leaf7最大子葉。
        foreach (var chip in ReadFeatureChips(maxStd, maxExt, (leaf, sub) =>
        {
            var r = X86Base.CpuId(unchecked((int)leaf), sub);
            return new CpuIdResult((uint)r.Eax, (uint)r.Ebx, (uint)r.Ecx, (uint)r.Edx);
        })) Features.Add(chip);
    }

    internal static IReadOnlyList<CpuIdInfoRow> ReadXSaveRows(
        uint maxBasicLeaf, Func<uint, int, CpuIdResult> read)
    {
        if (maxBasicLeaf < 0x0D || (read(1, 0).Ecx & (1u << 26)) == 0) return [];
        var main = read(0x0D, 0);
        var extras = read(0x0D, 1);
        var rows = new List<CpuIdInfoRow>
        {
            Decoder.DecodeXSaveMain(main.Eax, main.Edx, main.Ebx, main.Ecx),
            Decoder.DecodeXSaveExtras(extras.Eax, extras.Ebx, extras.Ecx, extras.Edx)
        };
        // 本版D.1EDX保留；D.0位63與通用註腳／2..62偽碼不一致，僅顯示原值。
        ulong bitmap = main.Eax | ((ulong)main.Edx << 32) | extras.Ecx;
        for (int i = 2; i <= 62; i++)
        {
            if ((bitmap & (1UL << i)) == 0) continue;
            var r = read(0x0D, i);
            var row = Decoder.DecodeXSaveComponent(i, r.Eax, r.Ebx, r.Ecx);
            if (row is not null) rows.Add(row);
        }
        return rows;
    }

    internal static (IReadOnlyList<CpuIdCacheRow> Rows, string Status) ReadCacheRows(
        uint maxBasicLeaf, Func<uint, CpuIdResult> read)
    {
        const string scope = "僅列示本次 leaf 4 回報；未固定執行緒親和性，未建立跨核心／封裝共享域圖，不代表整機快取總量或實測容量。";
        var rows = new List<CpuIdCacheRow>();
        if (maxBasicLeaf < 4)
            return (rows, "未取得 leaf 4 快取宣告：最大基本葉小於 4。\n" + scope);
        for (uint sub = 0; sub < 64; sub++)
        {
            try
            {
                var r = read(sub);
                uint type = r.Eax & 0x1F, level = (r.Eax >> 5) & 7;
                if (type == 0)
                    return (rows, $"已觀察到 type 0 終止；本次取得 {rows.Count} 個描述元。\n" + scope);
                if (type > 3 || level == 0)
                    return (rows, $"部分讀取：子葉 {sub} 的型別／層級不符規格；未把該列解成正常幾何。\n"
                        + $"CPUID(4,{sub}): EAX=0x{r.Eax:X8}, EBX=0x{r.Ebx:X8}, ECX=0x{r.Ecx:X8}, EDX=0x{r.Edx:X8}.\n" + scope);
                rows.Add(Decoder.DecodeCacheSubleaf(r.Eax, r.Ebx, r.Ecx, r.Edx)!);
            }
            catch (Exception ex)
            {
                return (rows, $"部分讀取：子葉 {sub} 讀取／解碼失敗（{ex.GetType().Name}）。\n" + scope);
            }
        }
        return (rows, "部分讀取：64 次查詢預算內尚未觀察到 type 0 終止。\n" + scope);
    }

    internal static IReadOnlyList<CpuIdFeatureChip> ReadFeatureChips(
        uint maxBasicLeaf, uint maxExtendedLeaf, Func<uint, int, CpuIdResult> read)
    {
        var chips = new List<CpuIdFeatureChip>();
        var cache = new Dictionary<(uint Leaf, int Subleaf), CpuIdResult>();
        CpuIdResult ReadOnce(uint leaf, int subleaf)
        {
            var key = (leaf, subleaf);
            if (!cache.TryGetValue(key, out var result))
            {
                result = read(leaf, subleaf);
                cache.Add(key, result);
            }
            return result;
        }

        foreach (var (leaf, sub, reg, bit, name) in Decoder.FeatureTable)
        {
            bool extended = leaf < 0;
            // 公開表的-1表示80000001h，不是FFFFFFFFh。
            uint actualLeaf = extended ? 0x80000000u | (uint)Math.Abs(leaf) : (uint)leaf;
            if (actualLeaf > (extended ? maxExtendedLeaf : maxBasicLeaf)) continue;
            if (actualLeaf == 7 && sub > 0 && (uint)sub > ReadOnce(7, 0).Eax) continue;
            var r = ReadOnce(actualLeaf, sub);
            uint word = reg switch { 0 => r.Eax, 1 => r.Ebx, 2 => r.Ecx, _ => r.Edx };
            if ((word & (1u << bit)) != 0)
                chips.Add(new CpuIdFeatureChip(name, $"0x{actualLeaf:X}/{sub} {(reg switch { 0 => "EAX", 1 => "EBX", 2 => "ECX", _ => "EDX" })}.{bit}"));
        }
        return chips;
    }

    internal static string ReadBrandText(uint maxExtendedLeaf, Func<uint, CpuIdResult> read)
    {
        if (maxExtendedLeaf < 0x80000004) return "—";
        var bytes = new byte[48];
        for (uint offset = 0; offset < 3; offset++)
        {
            var r = read(0x80000002 + offset);
            int start = (int)offset * 16;
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(start, 4), r.Eax);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(start + 4, 4), r.Ebx);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(start + 8, 4), r.Ecx);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(start + 12, 4), r.Edx);
        }
        return Decoder.DecodeBrand(bytes);
    }

    internal static string ReadFrequencyText(uint maxLeaf, Func<uint, CpuIdResult> read)
    {
        var rows = new List<string>();
        if (maxLeaf >= 0x16)
        {
            var r = read(0x16);
            rows.Add($"CPUID 0x16 處理器／匯流排宣告頻率：{Decoder.DecodeFreq16(r.Eax, r.Ebx, r.Ecx)}");
        }
        if (maxLeaf >= 0x15)
        {
            var r = read(0x15);
            rows.Add($"CPUID 0x15 TSC 頻率：{Decoder.DecodeFreq15(r.Eax, r.Ebx, r.Ecx)}");
        }
        return rows.Count > 0 ? string.Join(Environment.NewLine, rows) : "—（0x15／0x16 葉位未提供）";
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetLogicalProcessorInformationEx(int relationship, nint buffer, ref uint returnedLength);

    private const int RelationProcessorCore = 0;
    private const int ErrorInsufficientBuffer = 122;

    /// <summary>
    /// 作業系統看到的實體核心數與邏輯處理器數（GetLogicalProcessorInformationEx，含所有處理器群組）。
    /// 讀不到就回 (0, 0)——交叉驗證會據此說「資料不足」而不是拿 0 去比。
    /// </summary>
    private static (int PhysicalCores, int Logical) EnumerateOsTopology()
    {
        uint len = 0;
        GetLogicalProcessorInformationEx(RelationProcessorCore, 0, ref len);
        if (!WindowsTopologyBuffer.IsWithinBudget(len) || Marshal.GetLastWin32Error() != ErrorInsufficientBuffer) return (0, 0);

        uint capacity = len;
        nint buf = Marshal.AllocHGlobal((int)len);
        try
        {
            if (!GetLogicalProcessorInformationEx(RelationProcessorCore, buf, ref len) || len > capacity) return (0, 0);
            var bytes = new byte[(int)len];
            Marshal.Copy(buf, bytes, 0, bytes.Length);
            return ParseOsTopology(bytes);
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    internal static (int PhysicalCores, int Logical) ParseOsTopology(byte[] bytes)
    {
        var records = WindowsTopologyBuffer.Parse(bytes);
        if (records is null || records.Any(r => r.Relationship != 0)) return (0, 0);
        return (records.Count, records.Sum(r => r.Affinities.Sum(a => BitOperations.PopCount(a.Mask))));
    }

    /// <summary>CPUID 位元解碼的純函式集合（單元測試直接餘 synthetic 暫存器值）。</summary>
    public static class Decoder
    {
        /// <summary>三葉最多48-byte品牌的可列印ASCII前綴；首NUL終止、兩側空白為padding，畸形字元不替換。</summary>
        public static string DecodeBrand(byte[] raw)
        {
            if (raw is null || raw.Length > 48) return "—";
            int length = Array.IndexOf(raw, (byte)0);
            if (length < 0) length = raw.Length;
            for (int i = 0; i < length; i++)
                if (raw[i] is < 0x20 or > 0x7E) return "—";
            var s = System.Text.Encoding.ASCII.GetString(raw, 0, length).Trim(' ');
            return s.Length > 0 ? s : "—";
        }

        public static string PackString(int a, int b, int c)
        {
            var bytes = new List<byte>(12);
            bytes.AddRange(BitConverter.GetBytes((uint)a));
            bytes.AddRange(BitConverter.GetBytes((uint)b));
            bytes.AddRange(BitConverter.GetBytes((uint)c));
            return System.Text.Encoding.ASCII.GetString(bytes.ToArray());
        }

        /// <summary>leaf 0x04 單一子葉 → 快取列；type 欄位為 0 表示子葉列舉終止（回 null）。</summary>
        public static CpuIdCacheRow? DecodeCacheSubleaf(uint eax, uint ebx, uint ecx, uint edx)
            => DecodeCacheGeometry(eax, ebx, ecx, edx)?.ToRow();

        /// <summary>相容的 uint 集合數投影；type 為 0 表示終止。無法表示 2^32 集合時明確拋 OverflowException。</summary>
        public static RawCache? DecodeCacheRaw(uint eax, uint ebx, uint ecx, uint edx)
        {
            var geometry = DecodeCacheGeometry(eax, ebx, ecx, edx);
            if (geometry is not { } raw) return null;
            return new RawCache(raw.Type, raw.Level, raw.SharedLogical, raw.Ways, raw.Partitions,
                raw.LineBytes, checked((uint)raw.Sets), raw.EdxFlags);
        }

        // Intel 319433-063 Table 1-3, PDF19: add one to all 32 ECX bits before
        // multiplying L*P*W*S. The largest architectural product is 2^64 bytes.
        internal static CacheGeometry? DecodeCacheGeometry(uint eax, uint ebx, uint ecx, uint edx)
        {
            uint type = eax & 0x1F;
            if (type == 0) return null;
            uint level = (eax >> 5) & 7;
            if (type > 3 || level == 0)
                throw new System.IO.InvalidDataException("CPUID leaf 4 含未識別的快取型別／層級");
            return new CacheGeometry(
                type, level, ((eax >> 14) & 0xFFF) + 1,
                ((ebx >> 22) & 0x3FF) + 1, ((ebx >> 12) & 0x3FF) + 1, (ebx & 0xFFF) + 1, (ulong)ecx + 1, edx);
        }

        /// <summary>
        /// leaf 0x04 的原始快取幾何。
        /// <para>
        /// <b><see cref="SharedLogical"/> 數的是「可定址的邏輯處理器」，不是核心</b>（EAX 25:14＋1），
        /// 而且硬體會把它向上取到 2 的冪次：18 核 36 執行緒的 L3 會回 64。
        /// 所以這個欄位只能當上界解讀，不能當實數，更不能寫成「64 核共用」。
        /// </para>
        /// </summary>
        public readonly record struct RawCache(
            uint Type, uint Level, uint SharedLogical,
            uint Ways, uint Partitions, uint LineBytes, uint Sets, uint EdxFlags)
        {
            /// <summary>舊 long 容量投影；超出表示範圍時明確拋出，不回繞成正常數字。</summary>
            public long CapacityBytes => checked((long)Ways * Partitions * LineBytes * Sets);

            private CacheGeometry Geometry => new(Type, Level, SharedLogical, Ways, Partitions, LineBytes, Sets, EdxFlags);

            public string LevelName => Geometry.LevelName;

            public CpuIdCacheRow ToRow()
            {
                _ = CapacityBytes; // Retain the checked boundary of this legacy representation.
                return Geometry.ToRow();
            }
        }

        internal readonly record struct CacheGeometry(
            uint Type, uint Level, uint SharedLogical,
            uint Ways, uint Partitions, uint LineBytes, ulong Sets, uint EdxFlags)
        {
            public UInt128 CapacityBytes => checked((UInt128)Ways * Partitions * LineBytes * Sets);
            public long CapacityBytes64 => checked((long)CapacityBytes);

            public string LevelName
            {
                get
                {
                    string lv = Level switch { 1 => "L1", 2 => "L2", 3 => "L3", _ => $"L{Level}" };
                    string ty = Type switch { 1 => "資料", 2 => "指令", 3 => "統一", _ => "?" };
                    return $"{lv} {ty}";
                }
            }

            public CpuIdCacheRow ToRow()
            {
                if (Type is < 1 or > 3 || Level is < 1 or > 7)
                    throw new System.IO.InvalidDataException("CPUID leaf 4 含未識別的快取型別／層級");
                UInt128 bytes = CapacityBytes;
                string cap = bytes switch
                {
                    _ when bytes >= 1024 * 1024 => $"{(double)bytes / (1024.0 * 1024.0):0.##} MB",
                    _ when bytes >= 1024 => $"{(double)bytes / 1024.0:0.#} KB",
                    _ => $"{bytes} B",
                };
                // 含括性只由 EDX 位 1 決定（1＝含括下層、0＝不含括）。位 0 講的是 WBINVD／INVD
                // 對下層快取的行為，與含括性無關——1.6.2 之前把位 0 當成「非含括」的判據，於是
                // 位 0 為 0 的機器（本機 EDX＝0）每一列都顯示「—」，看起來像讀不到。
                // L1 之下沒有更低階快取，這一欄對它本來就沒有意義，故留「—」而不是硬填一個值。
                string inclusive = Level <= 1 ? "—" : (EdxFlags & 0x2) != 0 ? "含括" : "非含括";
                // 共用欄寫「最多 N 執行緒」：欄位數的是邏輯處理器且向上取 2 的冪次（見型別註解）。
                return new CpuIdCacheRow(LevelName, cap, $"{Ways} 路", $"{LineBytes} B", Sets.ToString("N0"),
                                         $"最多 {SharedLogical} 執行緒", inclusive);
            }
        }

        /// <summary>leaf 0x16：base／max／bus MHz（廠商標稱值）。</summary>
        public static string DecodeFreq16(uint eax, uint ebx, uint ecx)
        {
            uint basis = eax & 0xFFFF, maximum = ebx & 0xFFFF, bus = ecx & 0xFFFF;
            var fields = new List<string>();
            if (basis > 0) fields.Add($"基準 {basis} MHz");
            if (maximum > 0) fields.Add($"最大 {maximum} MHz");
            if (bus > 0) fields.Add($"匯流排 {bus} MHz");
            return fields.Count > 0 ? string.Join(" ・ ", fields) : "—";
        }

        /// <summary>leaf 0x15：ECX(回報晶振 Hz) × EBX/EAX＝TSC頻率；不是核心或BCLK實測。</summary>
        public static string DecodeFreq15(uint eax, uint ebx, uint ecx)
        {
            if (eax == 0 || ebx == 0 || ecx == 0) return "—";
            double hz = (double)ecx * ebx / eax;
            string frequency = hz >= 1e9 ? (hz / 1e9).ToString("0.000", CultureInfo.InvariantCulture) + " GHz"
                : hz >= 1e6 ? (hz / 1e6).ToString("0.0", CultureInfo.InvariantCulture) + " MHz"
                : hz.ToString(hz < 0.05 ? "G6" : "0.###", CultureInfo.InvariantCulture) + " Hz";
            return $"TSC {frequency}（晶振 {ecx:N0} Hz × {ebx}/{eax}；非核心／BCLK 實測）";
        }

        /// <summary>leaf 0x80000008 EAX：低 8 位實體位址位元、次 8 位虛擬位址位元。</summary>
        public static string DecodeAddressBits(uint eax)
        {
            uint phys = eax & 0xFF, virt = (eax >> 8) & 0xFF;
            if (phys == 0) return "—";
            return $"{phys} / {virt} bits";
        }

        /// <summary>
        /// leaf 0x0B／0x1F 子葉 → 拓樸列；EBX 計數為 0 表示列舉終止（回 null）。
        /// <para>
        /// <b>EBX 15:0 數的是「該層在上一層範圍內的邏輯處理器數」，不是那一層有幾個實例。</b>
        /// 核心層在 18 核 36 執行緒的機器上回 36（每封裝的邏輯處理器數），不是 36 個核心——
        /// 1.6.2 之前寫成「核心 36 個」，那是在說謊。
        /// </para>
        /// </summary>
        public static CpuIdTopologyRow? DecodeTopologySubleaf(uint eax, uint ebx, uint ecx, uint subleaf)
        {
            uint count = ebx & 0xFFFF;
            if (count == 0) return null;
            uint levelType = (ecx >> 8) & 0xFF;
            uint shift = eax & 0x1F;
            string level = levelType switch
            {
                1 => "執行緒（SMT）層",
                2 => "核心層",
                3 => "模組層",
                4 => "Tile 層",
                5 => "Die 層",
                6 => "Die 群組層",
                _ => $"層級 {levelType}",
            };
            return new CpuIdTopologyRow($"0x1F #{subleaf}", level, $"{count} 個邏輯處理器", $"APIC ID 右移 {shift} bits");
        }

        /// <summary>leaf 0x80000007 EDX 位 8：TSC 是否恆速（不隨 P-state／C-state 變頻）。</summary>
        public static string DecodeInvariantTsc(uint edx)
            => PlatformTrustDecoder.DescribeInvariantTsc((edx & (1u << 8)) != 0);

        /// <summary>leaf 0x06 EAX 的熱能／電源管理能力位元。</summary>
        public static readonly (int Bit, string Name)[] PowerEaxFlags =
        {
            (0, "數位溫度感測器（DTS）"),
            (1, "Turbo Boost"),
            (2, "APIC 計時器恆速（ARAT）"),
            (4, "功耗限制通知（PLN）"),
            (5, "延伸時脈調變（ECMD）"),
            (6, "封裝熱管理（PTM）"),
            (7, "硬體 P-state（HWP）"),
            (8, "HWP 通知"),
            (9, "HWP 活動視窗"),
            (10, "HWP 能耗偏好"),
            (11, "HWP 封裝層級請求"),
            (13, "硬體工作週期控制（HDC）"),
            (14, "Turbo Boost Max 3.0"),
            (15, "HWP 最高效能變更通知"),
            (16, "HWP PECI 覆寫"),
            (17, "彈性 HWP"),
            (18, "IA32_HWP_REQUEST 快速存取"),
            (19, "硬體回饋介面（HFI）"),
            (20, "忽略閒置邏輯處理器的 HWP 請求"),
            (23, "Thread Director"),
        };

        public static List<CpuIdInfoRow> DecodePower(uint eax, uint ebx, uint ecx)
        {
            var rows = new List<CpuIdInfoRow>();
            var on = PowerEaxFlags.Where(f => (eax & (1u << f.Bit)) != 0).Select(f => f.Name).ToArray();
            rows.Add(new CpuIdInfoRow("已回報的能力（EAX）", on.Length == 0 ? "—（EAX 為 0）" : string.Join("、", on)));
            // HWP 缺席要明說：沒有 HWP，就沒有作業系統可讀的「硬體偏好核心」名單
            rows.Add(new CpuIdInfoRow("硬體 P-state（HWP）",
                (eax & (1u << 7)) != 0
                    ? "支援：頻率由硬體自行決定，作業系統只提供偏好值。"
                    : "不支援：頻率由作業系統的 P-state 請求決定；本平台沒有硬體偏好核心名單可讀。"));
            rows.Add(new CpuIdInfoRow("溫度中斷閾值數（EBX 位 3:0）", $"{ebx & 0xF} 個"));
            rows.Add(new CpuIdInfoRow("硬體協調回饋（ECX 位 0）",
                (ecx & 1) != 0 ? "支援：MPERF／APERF 可用，有效時脈量測成立。" : "不支援：無 MPERF／APERF，無法量測有效時脈。"));
            rows.Add(new CpuIdInfoRow("能耗偏好（ECX 位 3）",
                (ecx & 8) != 0 ? "支援 IA32_ENERGY_PERF_BIAS（EPB）" : "不支援 EPB"));
            rows.Add(new CpuIdInfoRow("原始值", $"EAX＝0x{eax:X8} ・ EBX＝0x{ebx:X8} ・ ECX＝0x{ecx:X8}"));
            return rows;
        }

        /// <summary>架構效能事件名稱（leaf 0x0A EBX 位向量的順序）。</summary>
        public static readonly string[] ArchEventNames =
            { "核心週期", "指令退休", "參考週期", "LLC 參考", "LLC 失誤", "分支指令退休", "分支預測失敗退休", "Topdown 插槽" };

        /// <summary>
        /// EBX 的位為 1 代表該架構事件<b>不可用</b>（SDM 的定義是反的；寫成「支援」就是把 0 說成 1）。
        /// </summary>
        public static string DescribeArchEvents(uint ebx, uint vectorLength)
        {
            int n = (int)Math.Min(vectorLength, (uint)ArchEventNames.Length);
            if (n == 0) return "—（EBX 位向量長度為 0）";
            var missing = Enumerable.Range(0, n).Where(i => (ebx & (1u << i)) != 0).Select(i => ArchEventNames[i]).ToArray();
            return missing.Length == 0
                ? $"前 {n} 個架構事件全部可用（EBX 的位為 1 才代表不可用）"
                : "不可用：" + string.Join("、", missing);
        }

        /// <summary>leaf 0x0A：架構效能監測單元的版本與計數器幾何。</summary>
        public static List<CpuIdInfoRow> DecodePmu(uint eax, uint ebx, uint edx)
        {
            var rows = new List<CpuIdInfoRow>();
            uint ver = eax & 0xFF;
            if (ver == 0)
            {
                rows.Add(new CpuIdInfoRow("架構 PMU", "版本 0：此處理器不提供架構效能監測（Top-down 等 PMU 卡片無法運作）。"));
                return rows;
            }
            uint gp = (eax >> 8) & 0xFF, gpWidth = (eax >> 16) & 0xFF, vecLen = (eax >> 24) & 0xFF;
            uint fixedCnt = edx & 0x1F, fixedWidth = (edx >> 5) & 0xFF;
            rows.Add(new CpuIdInfoRow("架構 PMU 版本", $"版本 {ver}"));
            rows.Add(new CpuIdInfoRow("通用計數器", $"每邏輯處理器 {gp} 個 × {gpWidth} 位元"));
            rows.Add(new CpuIdInfoRow("固定功能計數器", $"{fixedCnt} 個 × {fixedWidth} 位元"));
            rows.Add(new CpuIdInfoRow("架構事件可用性（EBX）", DescribeArchEvents(ebx, vecLen)));
            rows.Add(new CpuIdInfoRow("原始值", $"EAX＝0x{eax:X8} ・ EBX＝0x{ebx:X8} ・ EDX＝0x{edx:X8}"));
            return rows;
        }

        /// <summary>XSAVE 狀態元件（XCR0／IA32_XSS 的位索引）名稱。</summary>
        public static string XSaveComponentName(int index) => index switch
        {
            0 => "x87 FPU",
            1 => "SSE（XMM）",
            2 => "AVX（YMM 高 128 位）",
            3 => "MPX 邊界暫存器",
            4 => "MPX 邊界設定",
            5 => "AVX-512 遮罩暫存器（k0–k7）",
            6 => "AVX-512 ZMM 高 256 位（zmm0–15）",
            7 => "AVX-512 zmm16–31",
            8 => "Processor Trace（監督者狀態）",
            9 => "PKRU（保護鍵）",
            10 => "PASID",
            11 => "CET 使用者狀態",
            12 => "CET 監督者狀態",
            13 => "HDC",
            14 => "UINTR",
            15 => "LBR",
            16 => "HWP",
            17 => "AMX TILECFG",
            18 => "AMX TILEDATA",
            _ => $"元件 {index}",
        };

        /// <summary>leaf 0x0D 子葉 0：XCR0 位圖與儲存區大小。</summary>
        public static CpuIdInfoRow DecodeXSaveMain(uint eaxLow, uint edxHigh, uint ebx, uint ecx)
        {
            ulong mask = eaxLow | ((ulong)edxHigh << 32);
            if (mask == 0) return new CpuIdInfoRow("XCR0 支援的狀態元件", "—（位圖為 0）");
            var names = Enumerable.Range(0, 63).Where(i => (mask & (1UL << i)) != 0).Select(XSaveComponentName);
            string boundary = (mask & (1UL << 63)) != 0
                ? " ・ 位 63 原始回報為 1（規範列舉界線有差異，未作元件支援判定）" : "";
            return new CpuIdInfoRow("XCR0 支援的狀態元件",
                $"0x{mask:X}：{string.Join("、", names)} ・ 目前啟用需 {ebx:N0} 位元組、全部支援共 {ecx:N0} 位元組{boundary}");
        }

        /// <summary>leaf 0x0D 子葉 1：XSAVE 指令變體與監督者狀態位圖。</summary>
        public static CpuIdInfoRow DecodeXSaveExtras(uint eax, uint ebx, uint ecx)
            => DecodeXSaveExtras(eax, ebx, ecx, 0);

        /// <summary>四參數版本另保留本版規範標為保留的EDX原值，不作支援判定。</summary>
        public static CpuIdInfoRow DecodeXSaveExtras(uint eax, uint ebx, uint ecx, uint edx)
        {
            var flags = new List<string>();
            if ((eax & 0x01) != 0) flags.Add("XSAVEOPT");
            if ((eax & 0x02) != 0) flags.Add("XSAVEC");
            if ((eax & 0x04) != 0) flags.Add("XGETBV（ECX＝1）");
            if ((eax & 0x08) != 0) flags.Add("XSAVES／XRSTORS");
            if ((eax & 0x10) != 0) flags.Add("XFD（延遲功能停用）");
            string sup = ecx == 0
                ? "無"
                : string.Join("、", Enumerable.Range(0, 32).Where(i => (ecx & (1u << i)) != 0).Select(XSaveComponentName));
            string size = (eax & 8) != 0
                ? $"目前啟用 XCR0／IA32_XSS 的壓縮格式需 {ebx:N0} 位元組（CPUID 回報）"
                : (eax & 2) != 0
                    ? $"目前啟用 XCR0 的壓縮格式需 {ebx:N0} 位元組（CPUID 回報）"
                    : $"壓縮格式大小未宣告可用（EBX 原始值 {ebx:N0}）";
            string high = edx != 0
                ? $" ・ IA32_XSS 高位原始值 EDX＝0x{edx:X8}（本版規範保留，未作支援判定）" : "";
            return new CpuIdInfoRow("XSAVE 指令變體（0x0D/1）",
                $"{(flags.Count == 0 ? "—" : string.Join("、", flags))} ・ {size} ・ 監督者狀態：{sup}{high}");
        }

        /// <summary>
        /// leaf 0x0D 子葉 n≥2：EAX 元件大小、EBX 在儲存區中的位移；
        /// ECX 位 0 為 1 表示監督者狀態（不顯示EBX位移），位 1 表示壓縮格式需64位元組對齊。索引須在本版2..62預算內，大小0回null。
        /// </summary>
        public static CpuIdInfoRow? DecodeXSaveComponent(int index, uint eax, uint ebx, uint ecx)
        {
            if (index < 2 || index > 62 || eax == 0) return null;
            bool supervisor = (ecx & 1) != 0, aligned = (ecx & 2) != 0;
            string where = supervisor ? "監督者狀態（不在使用者 XSAVE 儲存區中）" : $"位移 {ebx:N0}";
            return new CpuIdInfoRow($"{XSaveComponentName(index)}（0x0D/{index}）",
                $"{eax:N0} 位元組 ・ {where}{(aligned ? " ・ 壓縮格式需 64 位元組對齊" : "")}");
        }

        /// <summary>
        /// 拓樸交叉驗證：CPUID 的每封裝數字乘出來的實體核心數，對不對得上作業系統列舉的數量。
        /// 任一邊缺資料就說「不做推論」——拿 0 去比會得出「一致」這種假結論。
        /// </summary>
        public static string CrossCheckTopology(int threadsPerCore, int logicalPerPackage, int osPhysicalCores, int osLogical)
        {
            if (threadsPerCore <= 0 || logicalPerPackage <= 0 || osPhysicalCores <= 0 || osLogical <= 0)
                return "—（CPUID 拓樸葉位或作業系統列舉缺一，不做推論）";
            int coresPerPackage = logicalPerPackage / threadsPerCore;
            if (coresPerPackage <= 0)
                return "—（CPUID 的每封裝執行緒數小於每核心執行緒數，兩個數字互相矛盾，不做推論）";

            string basis = $"CPUID：每核心 {threadsPerCore} 執行緒、每封裝 {logicalPerPackage} 邏輯處理器（＝{coresPerPackage} 核）；"
                         + $"作業系統：{osPhysicalCores} 實體核心、{osLogical} 邏輯處理器。";
            if (osLogical % logicalPerPackage != 0)
                return "⚠ 不一致：" + basis + "邏輯處理器數不是每封裝數的整數倍——可能有核心被韌體停用，或行程親和性受限。";

            int packages = osLogical / logicalPerPackage;
            int expected = coresPerPackage * packages;
            return expected == osPhysicalCores
                ? $"一致（推得 {packages} 個封裝）：{basis}"
                : $"⚠ 不一致：{basis}依 CPUID 應有 {expected} 顆實體核心。";
        }

        /// <summary>leaf 0x1A：混合架構的核心類型。</summary>
        public static string DecodeHybrid(uint eax)
        {
            uint type = eax >> 24;
            uint nativeModel = eax & 0x00FFFFFF;
            return type switch
            {
                0 => "—",
                0x20 => $"E-core（效率核，native model 0x{nativeModel:X6}）",
                0x40 => $"P-core（效能核，native model 0x{nativeModel:X6}）",
                _ => $"類型 0x{type:X2}",
            };
        }

        /// <summary>功能位元對照表（leaf 取負值代表擴充葉 0x8000000x）。四元組不得重複。</summary>
        public static readonly (int Leaf, int SubLeaf, int Reg, int Bit, string Name)[] FeatureTable =
        {
            // leaf 1 EDX
            (1, 0, 3, 0, "FPU"), (1, 0, 3, 4, "TSC"), (1, 0, 3, 5, "MSR"), (1, 0, 3, 6, "PAE"),
            (1, 0, 3, 13, "PGE"), (1, 0, 3, 15, "CMOV"), (1, 0, 3, 19, "CLFSH"),
            (1, 0, 3, 23, "MMX"), (1, 0, 3, 25, "SSE"), (1, 0, 3, 26, "SSE2"), (1, 0, 3, 28, "HTT"),
            // leaf 1 ECX
            (1, 0, 2, 0, "SSE3"), (1, 0, 2, 9, "SSSE3"), (1, 0, 2, 12, "FMA3"), (1, 0, 2, 13, "CX16"),
            (1, 0, 2, 19, "SSE4.1"), (1, 0, 2, 20, "SSE4.2"), (1, 0, 2, 22, "MOVBE"),
            (1, 0, 2, 23, "POPCNT"), (1, 0, 2, 25, "AES-NI"), (1, 0, 2, 28, "AVX"), (1, 0, 2, 29, "F16C"), (1, 0, 2, 30, "RDRAND"),
            // leaf 7 子葉 0 EBX
            (7, 0, 1, 0, "FSGSBASE"), (7, 0, 1, 2, "SGX"), (7, 0, 1, 3, "BMI1"), (7, 0, 1, 4, "HLE"),
            (7, 0, 1, 5, "AVX2"), (7, 0, 1, 7, "SMEP"), (7, 0, 1, 8, "BMI2"), (7, 0, 1, 9, "ERMS"),
            (7, 0, 1, 10, "INVPCID"), (7, 0, 1, 11, "RTM"), (7, 0, 1, 16, "AVX-512F"),
            (7, 0, 1, 17, "AVX-512DQ"), (7, 0, 1, 18, "RDSEED"), (7, 0, 1, 19, "ADX"), (7, 0, 1, 20, "SMAP"),
            (7, 0, 1, 21, "AVX-512IFMA"), (7, 0, 1, 23, "CLFLUSHOPT"), (7, 0, 1, 24, "CLWB"),
            (7, 0, 1, 26, "AVX-512PF"), (7, 0, 1, 27, "AVX-512ER"), (7, 0, 1, 28, "AVX-512CD"),
            (7, 0, 1, 29, "SHA"), (7, 0, 1, 30, "AVX-512BW"), (7, 0, 1, 31, "AVX-512VL"),
            // leaf 7 子葉 0 ECX
            (7, 0, 2, 1, "AVX-512VBMI"), (7, 0, 2, 2, "UMIP"), (7, 0, 2, 3, "PKU"), (7, 0, 2, 4, "OSPKE"),
            (7, 0, 2, 8, "GFNI"), (7, 0, 2, 9, "VAES"), (7, 0, 2, 10, "VPCLMULQDQ"),
            (7, 0, 2, 11, "AVX-512VNNI"), (7, 0, 2, 12, "AVX-512BITALG"), (7, 0, 2, 14, "AVX-512VPOPCNTDQ"),
            (7, 0, 2, 24, "BUS_LOCK_DETECT"), (7, 0, 2, 25, "CLDEMOTE"), (7, 0, 2, 27, "MOVDIRI"),
            (7, 0, 2, 28, "MOVDIR64B"), (7, 0, 2, 29, "ENQCMD"), (7, 0, 2, 30, "SGX_LC"),
            // leaf 7 子葉 0 EDX
            (7, 0, 3, 2, "AVX-512_4VNNIW"), (7, 0, 3, 3, "AVX-512_4FMAPS"), (7, 0, 3, 4, "FSRM"),
            (7, 0, 3, 8, "AVX-512VP2INTERSECT"), (7, 0, 3, 10, "MD_CLEAR"), (7, 0, 3, 14, "SERIALIZE"),
            (7, 0, 3, 15, "HYBRID"), (7, 0, 3, 16, "TSXLDTRK"), (7, 0, 3, 18, "PCONFIG"),
            (7, 0, 3, 20, "CET-IBT"), (7, 0, 3, 22, "AMX-BF16"), (7, 0, 3, 23, "AVX-512FP16"),
            (7, 0, 3, 24, "AMX-TILE"), (7, 0, 3, 25, "AMX-INT8"), (7, 0, 3, 26, "IBRS"), (7, 0, 3, 27, "STIBP"), (7, 0, 3, 31, "SSBD"),
            // leaf 7 子葉 1 EAX（AVX-512 BF16，與AMX-BF16不同）
            (7, 1, 0, 5, "AVX-512BF16"),
            // 擴充葉 0x80000001（以負值標記）
            (-1, 0, 2, 5, "LZCNT"), (-1, 0, 2, 8, "PREFETCHW"),
            (-1, 0, 3, 11, "SYSCALL"), (-1, 0, 3, 20, "NX"), (-1, 0, 3, 26, "1GB 頁"), (-1, 0, 3, 27, "RDTSCP"), (-1, 0, 3, 29, "LM（64 位元）"),
        };
    }
}

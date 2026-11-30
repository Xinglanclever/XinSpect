using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using Microsoft.Win32.SafeHandles;

namespace XinSpect;

/// <summary>Vol2 第 303–312 項：Turbo 比率、能效曲線、MRC 盤點、記憶體延遲、TLB、逐核對稱、電壓、步進、親和性與 NUMA 分布。</summary>
/// <remarks>全部唯讀；缺採集器、缺樣本與失敗分開標六態，不用 0 冒充；只列計數與統計，不列序號、路徑或程式名稱。</remarks>
public static class PlatformReconciliationFactsService
{
    private const string CatCpu = "處理器與平台";
    private const string CatMemory = "記憶體";
    private const string CatDiag = "診斷";

    public const string TurboKey = "cpu.turbo.summary";
    public const string EffCurveKey = "cpu.eff.curve";
    public const string MrcKey = "mem.mrc.summary";
    public const string MemLatKey = "ms.memlat.summary";
    public const string TlbKey = "ms.tlb.summary";
    public const string CoreSymKey = "ms.coresym.summary";
    public const string VoltKey = "cpu.volt.summary";
    public const string SteppingKey = "cpu.stepping.known";
    public const string AffinityKey = "cm.affinity.summary";
    public const string NumaProcKey = "cm.numa.proc.summary";

    public sealed record TurboState(int Groups, int MaxRatio, bool Unlocked, bool ReadOk);
    public sealed record EffPoint(double Mhz, double Watts);
    public sealed record MrcSnapshot(int Files, int Hashes, long Bytes);
    public sealed record LatencyPoint(string Level, double Ns);
    public sealed record TlbBreakPoint(long WorkingSetBytes, bool LargePage, double LatencyNs);
    public sealed record CoreSymState(int Cores, double MinMhz, double MaxMhz, double SpreadPercent);
    public sealed record VoltState(double? Vccsa, double? Vccio, double? Vddq, bool ReadOk);
    public sealed record AffinityState(int Processes, int SingleCoreBound, int MultiCoreBound, int Unrestricted);
    public sealed record NumaProcState(int Nodes, int Processes, int MultiNodeProcesses, bool SingleNode);

    public delegate TurboState? TurboProbe();
    public delegate IReadOnlyList<EffPoint>? EffProbe();
    public delegate MrcSnapshot? MrcProbe();
    public delegate IReadOnlyList<LatencyPoint>? MemLatProbe();
    public delegate IReadOnlyList<TlbBreakPoint>? TlbProbe();
    public delegate CoreSymState? CoreSymProbe();
    public delegate VoltState? VoltProbe();
    public delegate (int Family, int Model, int Stepping)? SteppingProbe();
    public delegate AffinityState? AffinityProbe();
    public delegate NumaProcState? NumaProcProbe();

    public static IReadOnlyList<HardwareFact> Collect(DateTimeOffset at) =>
    [
        TurboFact(at), EffCurveFact(at), MrcFact(at), MemLatFact(at), TlbFact(at),
        CoreSymFact(at), VoltFact(at), SteppingFact(at), AffinityFact(at), NumaProcFact(at),
    ];
    public static HardwareFact TurboFact(DateTimeOffset at, TurboProbe? probe = null)
    {
        const string name = "Turbo 比率摘要";
        TurboState? s; try { s = (probe ?? new TurboProbe(ReadTurbo))(); } catch (Exception error) { return ProbeFailure(at, TurboKey, CatCpu, name, error); }
        if (s is null) return Unavailable(at, TurboKey, CatCpu, name, FactAvailability.Unknown, "未取得 MSR 比率樣本——不猜倍頻表");
        if (!s.ReadOk || s.Groups is <= 0 or > 8 || s.MaxRatio is <= 0 or > 255)
            return Unavailable(at, TurboKey, CatCpu, name, FactAvailability.ReadError, "MSR 比率讀取失敗或組數／倍頻超出欄位範圍——不猜");
        return new HardwareFact(TurboKey, CatCpu, name, $"倍頻組 {s.Groups}、最高倍頻 {s.MaxRatio}、解鎖 {(s.Unlocked ? "是" : "否")}。只讀 MSR，不寫硬體；未讀取 AVX offset，不代表所有插槽／核心。", "組", "MSR 0x1AD／0x1AE／0xCE（唯讀）", FactTrustLevel.Measured, false, at, s.Groups);
    }

    private static TurboState? ReadTurbo()
    {
        using var msr = new WinRing0KernelMsrReader();
        if (!msr.Available) throw new NotSupportedException("MSR 讀取後端未就緒；不能推定提權便可取得");
        ulong? ratios = msr.ReadMsr(0x1AD), cores = msr.ReadMsr(0x1AE), platform = msr.ReadMsr(0xCE);
        if (ratios is not { } r || platform is not { } p) throw new System.IO.IOException("MSR 比率或平台資訊讀取失敗");
        var groups = cores is { } c && FrequencyTruthMath.LooksLikeCoreCountFormat(c)
            ? FrequencyTruthMath.DecodeTurboGroups(r, c)
            : FrequencyTruthMath.DecodeLegacyTurboTable(r);
        int max = groups.Count == 0 ? 0 : groups.Max(g => g.Ratio);
        var (_, _, _, unlocked) = FrequencyTruthMath.DecodePlatformInfo(p);
        return new TurboState(groups.Count, max, unlocked, true);
    }

    public static HardwareFact EffCurveFact(DateTimeOffset at, EffProbe? probe = null)
    {
        if (probe is null) return Unavailable(at, EffCurveKey, CatCpu, "能效曲線測繪", FactAvailability.NotSupported, "本版未接入頻率／功耗配對採樣；CPPC 能力或 BIOS 設定不是量測曲線");
        IReadOnlyList<EffPoint>? rows; try { rows = probe(); } catch (Exception error) { return ProbeFailure(at, EffCurveKey, CatCpu, "能效曲線測繪", error); }
        if (rows is null || rows.Count < 2) return Unavailable(at, EffCurveKey, CatCpu, "能效曲線測繪", FactAvailability.Unknown, "少於兩個有效頻率／功耗樣本——不畫不存在的曲線");
        if (rows.Any(p => p is null || !Positive(p.Mhz) || !double.IsFinite(p.Watts) || p.Watts < 0))
            return Unavailable(at, EffCurveKey, CatCpu, "能效曲線測繪", FactAvailability.ReadError, "頻率須為有限正值，功耗須為有限非負值");
        double min = rows.Min(p => p.Watts), max = rows.Max(p => p.Watts);
        double mean = rows.Sum(p => p.Mhz / rows.Count);
        if (!Positive(mean)) return Unavailable(at, EffCurveKey, CatCpu, "能效曲線測繪", FactAvailability.ReadError, "頻率彙總超出有限數值範圍");
        return new HardwareFact(EffCurveKey, CatCpu, "能效曲線測繪", $"樣本 {rows.Count}、頻率平均 {mean:0} MHz、功耗 {min:0.#}–{max:0.#} W。量測曲線不是規格；樣本不足就不宣稱。", "點", "MSR／感測器量測（唯讀）", FactTrustLevel.Measured, false, at, rows.Count);
    }

    public static HardwareFact MrcFact(DateTimeOffset at, MrcProbe? probe = null)
    {
        if (probe is null) return Unavailable(at, MrcKey, CatMemory, "MRC 訓練快照盤點", FactAvailability.NotSupported, "本版未接入 MRC 快取位置與盤點來源；未盤點不代表韌體沒有訓練資料，FSP／BIOS／MCHBAR 也不是 Windows 快取檔證據");
        MrcSnapshot? s; try { s = probe(); } catch (Exception error) { return ProbeFailure(at, MrcKey, CatMemory, "MRC 訓練快照盤點", error); }
        if (s is null) return Unavailable(at, MrcKey, CatMemory, "MRC 訓練快照盤點", FactAvailability.Unknown, "盤點來源未回報樣本；不能據此斷言沒有 MRC 快取");
        if (s.Files < 0 || s.Hashes < 0 || s.Hashes > s.Files || s.Bytes < 0 || (s.Files == 0 && s.Bytes != 0))
            return Unavailable(at, MrcKey, CatMemory, "MRC 訓練快照盤點", FactAvailability.ReadError, "檔案／雜湊計數或位元組總量不一致");
        return new HardwareFact(MrcKey, CatMemory, "MRC 訓練快照盤點", $"檔案 {s.Files}、可雜湊 {s.Hashes}、位元組 {s.Bytes}。只盤點存在性與雜湊；不解碼訓練內容、不裁決記憶體健康。", "檔", "MRC 快取檔存在性＋雜湊（唯讀）", FactTrustLevel.Reported, false, at, s.Files);
    }

    public static HardwareFact MemLatFact(DateTimeOffset at, MemLatProbe? probe = null)
    {
        if (probe is null) return Unavailable(at, MemLatKey, CatMemory, "記憶體延遲階梯", FactAvailability.NotSupported, "本版未接入指標追蹤延遲採樣；記憶體設定速率與目前時序不是此量");
        IReadOnlyList<LatencyPoint>? rows; try { rows = probe(); } catch (Exception error) { return ProbeFailure(at, MemLatKey, CatMemory, "記憶體延遲階梯", error); }
        if (rows is null || rows.Count == 0) return Unavailable(at, MemLatKey, CatMemory, "記憶體延遲階梯", FactAvailability.Unknown, "沒有可用的延遲樣本——量測不等於事實，缺樣本不宣稱");
        if (rows.Any(p => p is null || string.IsNullOrWhiteSpace(p.Level) || !Positive(p.Ns)))
            return Unavailable(at, MemLatKey, CatMemory, "記憶體延遲階梯", FactAvailability.ReadError, "延遲樣本須有階層與有限正值");
        string text = string.Join("、", rows.Select(r => $"{r.Level} {r.Ns:0.#} ns"));
        return new HardwareFact(MemLatKey, CatMemory, "記憶體延遲階梯", $"{text}。這是本程式量到的延遲，不是記憶體規格；量測期間有負載與快取效應。", "ns", "指標追蹤量測（唯讀）", FactTrustLevel.Measured, false, at, rows.Count);
    }

    public static HardwareFact TlbFact(DateTimeOffset at, TlbProbe? probe = null)
    {
        if (probe is null) return Unavailable(at, TlbKey, CatMemory, "TLB 階層探測", FactAvailability.NotSupported, "本版未接入 working set 掃描樣本；不推定硬體缺少 TLB");
        IReadOnlyList<TlbBreakPoint>? rows; try { rows = probe(); } catch (Exception error) { return ProbeFailure(at, TlbKey, CatMemory, "TLB 階層探測", error); }
        if (rows is null || rows.Count == 0) return Unavailable(at, TlbKey, CatMemory, "TLB 階層探測", FactAvailability.Unknown, "沒有可用的 working set 斷點——量測不冒充硬體事實");
        if (rows.Any(p => p is null || p.WorkingSetBytes <= 0 || !Positive(p.LatencyNs)))
            return Unavailable(at, TlbKey, CatMemory, "TLB 階層探測", FactAvailability.ReadError, "working set 與延遲須為有效正值");
        string text = string.Join("、", rows.Select(r => $"{r.WorkingSetBytes / 1024 / 1024} MiB {(r.LargePage ? "大頁" : "4K")} {r.LatencyNs:0.#} ns"));
        return new HardwareFact(TlbKey, CatMemory, "TLB 階層探測", $"{text}。這是 TLB、prefetch、快取與 page table walk 的混合效應；不宣稱硬體 TLB 大小。", "ns", "working set 掃描（唯讀）", FactTrustLevel.Measured, false, at, rows.Count);
    }

    public static HardwareFact CoreSymFact(DateTimeOffset at, CoreSymProbe? probe = null)
    {
        if (probe is null) return Unavailable(at, CoreSymKey, CatCpu, "逐核對稱性檢查", FactAvailability.NotSupported, "本版未接入逐核 APERF/MPERF 樣本；核心數或 CPPC 能力不是逐核頻率證據");
        CoreSymState? s; try { s = probe(); } catch (Exception error) { return ProbeFailure(at, CoreSymKey, CatCpu, "逐核對稱性檢查", error); }
        if (s is null) return Unavailable(at, CoreSymKey, CatCpu, "逐核對稱性檢查", FactAvailability.Unknown, "沒有逐核量測樣本——不裁決核心是否對稱");
        if (s.Cores < 2 || !Positive(s.MinMhz) || !Positive(s.MaxMhz) || s.MinMhz > s.MaxMhz || !double.IsFinite(s.SpreadPercent) || s.SpreadPercent < 0)
            return Unavailable(at, CoreSymKey, CatCpu, "逐核對稱性檢查", FactAvailability.ReadError, "逐核比較需至少兩核、有效頻率範圍與有限非負跨幅");
        return new HardwareFact(CoreSymKey, CatCpu, "逐核對稱性檢查", $"核心 {s.Cores}、頻率 {s.MinMhz:0}–{s.MaxMhz:0} MHz、跨幅 {s.SpreadPercent:0.##}%。跨幅是量測觀察不是故障；溫度與排程會干擾。", "%", "逐核 APERF/MPERF 量測（唯讀）", FactTrustLevel.Measured, false, at, s.SpreadPercent);
    }

    public static HardwareFact VoltFact(DateTimeOffset at, VoltProbe? probe = null)
    {
        if (probe is null) return Unavailable(at, VoltKey, CatCpu, "電壓事實", FactAvailability.NotSupported, "本版未接入 VCCSA／VCCIO／VDDQ 可靠來源——不猜電壓");
        VoltState? s; try { s = probe(); } catch (Exception error) { return ProbeFailure(at, VoltKey, CatCpu, "電壓事實", error); }
        if (s is null) return Unavailable(at, VoltKey, CatCpu, "電壓事實", FactAvailability.Unknown, "電壓來源未回報樣本——不猜");
        if (!s.ReadOk || new[] { s.Vccsa, s.Vccio, s.Vddq }.Any(v => v is { } n && (!double.IsFinite(n) || n < 0)))
            return Unavailable(at, VoltKey, CatCpu, "電壓事實", FactAvailability.ReadError, "電壓讀取失敗或值不是有限非負數——不猜");
        if (s.Vccsa is null && s.Vccio is null && s.Vddq is null)
            return Unavailable(at, VoltKey, CatCpu, "電壓事實", FactAvailability.Unknown, "來源未提供任何電壓值");
        string text = $"VCCSA {(s.Vccsa is { } a ? a.ToString("0.###") + " V" : "未回報")}、VCCIO {(s.Vccio is { } b ? b.ToString("0.###") + " V" : "未回報")}、VDDQ {(s.Vddq is { } c ? c.ToString("0.###") + " V" : "未回報")}。只讀感測器；不猜電壓、不寫硬體。";
        return new HardwareFact(VoltKey, CatCpu, "電壓事實", text, "V", "感測器／MSR 唯讀通路", FactTrustLevel.Reported, false, at, s.Vccsa);
    }

    public static HardwareFact SteppingFact(DateTimeOffset at, SteppingProbe? probe = null)
    {
        (int Family, int Model, int Stepping)? sig; try { sig = (probe ?? new SteppingProbe(ReadStepping))(); } catch (Exception error) { return ProbeFailure(at, SteppingKey, CatCpu, "步進缺陷集知識表", error); }
        if (sig is null) return Unavailable(at, SteppingKey, CatCpu, "步進缺陷集知識表", FactAvailability.Unknown, "CPUID 步進未取得——查無不代填");
        var st = sig.Value;
        if (st.Family is < 0 or > 270 || st.Model is < 0 or > 255 || st.Stepping is < 0 or > 15)
            return Unavailable(at, SteppingKey, CatCpu, "步進缺陷集知識表", FactAvailability.ReadError, "CPUID 簽章欄位超出範圍");
        string gen = st.Family <= byte.MaxValue ? CpuGeneration.GenerationName((byte)st.Family, (byte)st.Model) ?? "未收錄" : "未收錄";
        bool known = st.Family == 6 && st.Model == 0x55 && st.Stepping == 4;
        return new HardwareFact(SteppingKey, CatCpu, "步進缺陷集知識表", $"family {st.Family}、model 0x{st.Model:X2}、stepping {st.Stepping}、世代 {gen}。" + (known ? "離線表有對應條目；條目是已知問題提示，不是本機已中招。" : "離線表查無此步進——查無不代填。") + " 快照日期 2026-10-13。", "", "CPUID leaf 1＋離線步進表", known ? FactTrustLevel.Reported : FactTrustLevel.Unknown, false, at, known ? 1 : 0);
    }

    private static (int, int, int)? ReadStepping()
    {
        if (!X86Base.IsSupported) throw new NotSupportedException("本機不提供 x86 CPUID");
        if ((uint)X86Base.CpuId(0, 0).Eax < 1) return null;
        var r = X86Base.CpuId(1, 0);
        return CpuGeneration.DecodeSignature((uint)r.Eax);
    }
    public static HardwareFact AffinityFact(DateTimeOffset at, AffinityProbe? probe = null)
    {
        AffinityState? s; try { s = (probe ?? new AffinityProbe(ReadAffinity))(); } catch (Exception error) { return ProbeFailure(at, AffinityKey, CatDiag, "親和性亂象審計", error); }
        if (s is null) return Unavailable(at, AffinityKey, CatDiag, "親和性亂象審計", FactAvailability.Unknown, "沒有行程親和性樣本——不猜綁核情形");
        if (s.Processes < 0 || s.SingleCoreBound < 0 || s.MultiCoreBound < 0 || s.Unrestricted < 0 || (long)s.SingleCoreBound + s.MultiCoreBound + s.Unrestricted != s.Processes)
            return Unavailable(at, AffinityKey, CatDiag, "親和性亂象審計", FactAvailability.ReadError, "行程總數與各親和性分類不一致；不把讀取失敗算作未限制");
        return new HardwareFact(AffinityKey, CatDiag, "親和性亂象審計", $"行程 {s.Processes}、單邏輯處理器限制 {s.SingleCoreBound}、多邏輯處理器限制 {s.MultiCoreBound}、完整系統遮罩 {s.Unrestricted}。取樣瞬間的行程遮罩，不是持續監控或實體核心／CPU Sets／執行緒限制；不列程式名稱。", "個", "GetProcessAffinityMask（唯讀；僅單處理器群組）", FactTrustLevel.Reported, false, at, s.SingleCoreBound);
    }

    private static AffinityState? ReadAffinity()
    {
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess || GetActiveProcessorGroupCount() != 1)
            throw new NotSupportedException("本路徑只支援 64 位元單處理器群組；不以群組相對遮罩推定全機親和性");
        Process[] processes = Process.GetProcesses();
        try
        {
            int total = 0, single = 0, multi = 0, free = 0;
            bool accessDenied = false, otherFailure = false;
            foreach (Process p in processes)
            {
                try
                {
                    // Learn: each process mask must be a subset of its system mask. A zero
                    // mask or failed call is not unrestricted. Multi-group hosts are rejected above.
                    using var handle = OpenProcess(0x1000, false, (uint)p.Id); // PROCESS_QUERY_LIMITED_INFORMATION
                    if (handle.IsInvalid)
                    { if (Marshal.GetLastWin32Error() == 5) accessDenied = true; else otherFailure = true; continue; }
                    if (!GetProcessAffinityMask(handle, out nuint processMask, out nuint systemMask))
                    { if (Marshal.GetLastWin32Error() == 5) accessDenied = true; else otherFailure = true; continue; }
                    if (processMask == 0 || systemMask == 0 || (processMask & ~systemMask) != 0)
                    { otherFailure = true; continue; }
                    total++;
                    if (processMask == systemMask) free++;
                    else if (System.Numerics.BitOperations.PopCount((ulong)processMask) == 1) single++;
                    else multi++;
                }
                catch (UnauthorizedAccessException) { accessDenied = true; }
                catch (System.Security.SecurityException) { accessDenied = true; }
                catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 5) { accessDenied = true; }
                catch { otherFailure = true; }
            }
            // Unknown/native errors win over privilege when both occur; elevation alone
            // cannot be claimed to repair an exited process or invalid mask.
            if (otherFailure) throw new System.IO.IOException("部分行程無法取得有效親和性遮罩；不發布完整統計");
            if (accessDenied) throw new UnauthorizedAccessException("部分行程親和性來源明確拒絕存取；不發布完整統計");
            if (total == 0) return null;
            return new(total, single, multi, free);
        }
        finally { foreach (Process p in processes) p.Dispose(); }
    }

    [DllImport("kernel32.dll")]
    private static extern ushort GetActiveProcessorGroupCount();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessAffinityMask(SafeProcessHandle process, out nuint processMask, out nuint systemMask);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint processId);

    public static HardwareFact NumaProcFact(DateTimeOffset at, NumaProcProbe? probe = null)
    {
        if (probe is null) return NativeNumaProcFact(at);
        NumaProcState? s; try { s = probe(); } catch (Exception error) { return ProbeFailure(at, NumaProcKey, CatMemory, "行程 NUMA 分布", error); }
        if (s is null) return Unavailable(at, NumaProcKey, CatMemory, "行程 NUMA 分布", FactAvailability.Unknown, "行程 NUMA 分布樣本未取得；不推定單節點或零多節點行程");
        if (s.Nodes <= 0 || s.Processes < 0 || s.MultiNodeProcesses < 0 || s.MultiNodeProcesses > s.Processes || s.SingleNode != (s.Nodes == 1) || (s.SingleNode && s.MultiNodeProcesses != 0))
            return Unavailable(at, NumaProcKey, CatMemory, "行程 NUMA 分布", FactAvailability.ReadError, "節點數、單節點標記或行程統計互相矛盾");
        if (s.SingleNode) return SingleNodeFact(at, "注入的 NUMA 節點證據");
        return new HardwareFact(NumaProcKey, CatMemory, "行程 NUMA 分布", $"節點 {s.Nodes}、行程 {s.Processes}、多節點行程 {s.MultiNodeProcesses}。只列歸屬統計，不列程式名稱。", "個", "NUMA API＋行程取樣（唯讀）", FactTrustLevel.Reported, false, at, s.MultiNodeProcesses);
    }

    private static HardwareFact NativeNumaProcFact(DateTimeOffset at)
    {
        try
        {
            var top = NumaTopologyService.Collect(at).FirstOrDefault(f => f.Key == "numa.topology");
            if (top is null) return Unavailable(at, NumaProcKey, CatMemory, "行程 NUMA 分布", FactAvailability.Unknown, "NUMA 拓撲來源沒有回報結果");
            if (top.Availability != FactAvailability.Present)
                return Unavailable(at, NumaProcKey, CatMemory, "行程 NUMA 分布", top.Availability, top.UnavailableReason ?? "NUMA 拓撲不可用");
            if (top.NumericValue is not { } n || !double.IsFinite(n) || n <= 0 || n != Math.Truncate(n))
                return Unavailable(at, NumaProcKey, CatMemory, "行程 NUMA 分布", FactAvailability.ReadError, "NUMA 節點數無效");
            if (n == 1) return SingleNodeFact(at, top.Source);
            return Unavailable(at, NumaProcKey, CatMemory, "行程 NUMA 分布", FactAvailability.NotSupported, "已列舉多個 NUMA 節點，但本版未接入逐行程記憶體頁節點分布採樣；拓撲與行程數不構成多節點行程零值證據");
        }
        catch (Exception error) { return ProbeFailure(at, NumaProcKey, CatMemory, "行程 NUMA 分布", error); }
    }

    private static HardwareFact SingleNodeFact(DateTimeOffset at, string source)
        => new(NumaProcKey, CatMemory, "行程 NUMA 分布", "本機只有一個 NUMA 節點——跨節點分布不適用；沒有第二個節點可歸屬。", "節點", source, FactTrustLevel.Reported, false, at, null, FactAvailability.NotApplicable, "單節點：行程 NUMA 分布無從驗證，未驗證不代表可用。");

    private static bool Positive(double value) => double.IsFinite(value) && value > 0;

    private static HardwareFact ProbeFailure(DateTimeOffset at, string key, string category, string name, Exception error)
        => Unavailable(at, key, category, name,
            error is UnauthorizedAccessException or System.Security.SecurityException ? FactAvailability.InsufficientPrivilege
                : error is NotSupportedException or DllNotFoundException or EntryPointNotFoundException ? FactAvailability.NotSupported
                : FactAvailability.ReadError,
            "來源執行失敗（" + error.GetType().Name + "）；不發布零值、不猜硬體是否存在");

    private static HardwareFact Unavailable(DateTimeOffset at, string key, string category, string name, FactAvailability availability, string reason)
        => new(key, category, name, availability == FactAvailability.Unknown ? HardwareSnapshotService.UnknownStatusValue : "", "", "本機唯讀探測", FactTrustLevel.Unknown, false, at, null, availability, reason);
}

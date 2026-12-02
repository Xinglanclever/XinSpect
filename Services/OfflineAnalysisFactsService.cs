using System.IO;

namespace XinSpect;

/// <summary>
/// 離線分析（Vol2 第 371–378 項）：OF-001 離線 hive 審計（<c>of.hive</c>）、OF-002 .evtx 讀回（<c>of.evtx</c>）、
/// OF-003 離線 minidump 批次（<c>of.dump</c>）、OF-004 離線 BCD 審計（<c>of.bcd</c>）、
/// OF-005 離線裸碟讀取（<c>of.raw</c>）、OF-007 離線快照差異（<c>of.diff</c>）、
/// OF-008 寫入封鎖聲明（<c>of.writeblock</c>）。
/// </summary>
/// <remarks>
/// <para>
/// <b>離線分析政策是來源唯讀</b>；下列摘要只投影呼叫端回報，不冒充實際掛載、解析或安全驗證。
/// </para>
/// <para>
/// <b>紅線：</b>① 不把摘要旗標當成來源唯讀保證；② 缺提供者、未提供輸入與讀取失敗分清；
/// ③ 不列來源路徑；④ OF-008 保留原始碼字串掃描，但命中／未命中都不證明實際呼叫或工具整體安全。
/// </para>
/// </remarks>
public static class OfflineAnalysisFactsService
{
    private const string Cat = "離線分析";

    public const string HiveKey = "of.hive";
    public const string EvtxKey = "of.evtx";
    public const string DumpKey = "of.dump";
    public const string BcdKey = "of.bcd";
    public const string RawKey = "of.raw";
    public const string DiffKey = "of.diff";
    public const string WriteBlockKey = "of.writeblock";

    // ──────────────────────────── 探針接縫 ────────────────────────────

    public delegate (int Hives, int Keys, bool Writable) HiveProbe();
    public delegate (int Files, long Bytes, bool OpenedReadOnly)? EvtxProbe();
    public delegate (int Dumps, bool Parsed) DumpProbe();
    public delegate (int Entries, bool ReadOnly) BcdProbe();
    public delegate (int Partitions, long TotalBytes, bool ReadOnly)? RawProbe();
    public delegate (int Added, int Removed, int Changed) DiffProbe();
    public delegate (bool NoWriteApi, int ScannedFiles) WriteBlockProbe();

    public static IReadOnlyList<HardwareFact> Collect(DateTimeOffset at,
        HiveProbe? hive = null,
        EvtxProbe? evtx = null,
        DumpProbe? dump = null,
        BcdProbe? bcd = null,
        RawProbe? raw = null,
        DiffProbe? diff = null,
        WriteBlockProbe? writeBlock = null)
        =>
        [
            HiveFact(at, hive),
            EvtxFact(at, evtx),
            DumpFact(at, dump),
            BcdFact(at, bcd),
            RawFact(at, raw),
            DiffFact(at, diff),
            WriteBlockFact(at, writeBlock),
        ];

    // ── OF-001 離線 hive 審計 ──────────────────────────────────────────

    public static HardwareFact HiveFact(DateTimeOffset at, HiveProbe? probe = null)
    {
        const string name = "離線 hive 審計";
        if (probe is null) return Missing(at, HiveKey, name, "個");
        try
        {
            var (hives, keys, writable) = probe();
            if (hives < 0 || keys < 0)
                return Invalid(at, HiveKey, name, "個", "提供者回報的 Hives／Keys 不可為負數");
            return new HardwareFact(HiveKey, Cat, name,
                $"呼叫端提供者回報：離線 hive {hives} 個、索引鍵 {keys} 個、可寫旗標={writable}。" +
                "<b>掛載＝讀取不寫入</b>是離線處理政策；本摘要未執行掛載，也未驗證該旗標或唯讀實作。" +
                "離線來源不冒充本機現況。不列 hive 路徑。" + SummaryLimits,
                "個", SummarySource, FactTrustLevel.Reported, false, at, hives);
        }
        catch (Exception error) { return Failed(at, HiveKey, name, "個", error); }
    }

    // ── OF-002 .evtx 讀回 ──────────────────────────────────────────────

    public static HardwareFact EvtxFact(DateTimeOffset at, EvtxProbe? probe = null)
    {
        const string name = ".evtx 讀回";
        if (probe is null) return Missing(at, EvtxKey, name, "個");
        try
        {
            var sample = probe();
            if (sample is null)
                return Unavailable(at, EvtxKey, name, "個", FactAvailability.NotApplicable,
                    "已提供的摘要提供者本次未提供 .evtx 輸入；不從缺檔案推論事件，也未查證磁碟上是否有檔案");
            var (files, bytes, readOnly) = sample.Value;
            if (files < 0 || bytes < 0)
                return Invalid(at, EvtxKey, name, "個", "提供者回報的 Files／Bytes 不可為負數");
            return new HardwareFact(EvtxKey, Cat, name,
                $"呼叫端提供者回報：事件檔 {files} 個、共 {bytes / 1024.0 / 1024.0:0.#} MiB、唯讀開檔旗標={(readOnly ? "是" : "否")}。" +
                "這是事件的<b>姊妹件</b>離線摘要，不是即時事件記錄；本項未開啟或解析事件檔，" +
                "未驗證來源時間與唯讀實作。不列檔名或路徑。" + SummaryLimits,
                "個", SummarySource, FactTrustLevel.Reported, false, at, files);
        }
        catch (Exception error) { return Failed(at, EvtxKey, name, "個", error); }
    }

    // ── OF-003 離線 minidump 批次 ──────────────────────────────────────

    public static HardwareFact DumpFact(DateTimeOffset at, DumpProbe? probe = null)
    {
        const string name = "離線 minidump 批次";
        if (probe is null) return Missing(at, DumpKey, name, "個");
        try
        {
            var (dumps, parsed) = probe();
            if (dumps < 0)
                return Invalid(at, DumpKey, name, "個", "提供者回報的 Dumps 不可為負數");
            if (dumps == 0)
                return Unavailable(at, DumpKey, name, "個", FactAvailability.NotApplicable,
                    "提供者回報 0 個 minidump；沿用空集合不適用契約，不解析空集合，本摘要未搜尋或解析傾印");
            return new HardwareFact(DumpKey, Cat, name,
                $"呼叫端提供者回報：傾印 {dumps} 個、已解析旗標={(parsed ? "是" : "否")}。" +
                "<b>共同徵兆</b>須由實際批次分析另行查證；本項只陳述提供者的數量與旗標，" +
                "未解析傾印，不自動下根因判決。不列檔名。" + SummaryLimits,
                "個", SummarySource, FactTrustLevel.Reported, false, at, dumps);
        }
        catch (Exception error) { return Failed(at, DumpKey, name, "個", error); }
    }

    // ── OF-004 離線 BCD 審計 ───────────────────────────────────────────

    public static HardwareFact BcdFact(DateTimeOffset at, BcdProbe? probe = null)
    {
        const string name = "離線 BCD 審計";
        if (probe is null) return Missing(at, BcdKey, name, "項");
        try
        {
            var (entries, readOnly) = probe();
            if (entries < 0)
                return Invalid(at, BcdKey, name, "項", "提供者回報的 Entries 不可為負數");
            return new HardwareFact(BcdKey, Cat, name,
                $"呼叫端提供者回報：開機項目 {entries} 個、唯讀旗標={(readOnly ? "是" : "否")}。" +
                "離線 BCD 摘要不冒充本機現況。只讀不寫、<b>不對來源 BCD 做任何修改</b>是處理政策，" +
                "不是本摘要已驗證的結果；本項未執行 bcdedit 或開啟 BCD。" + SummaryLimits,
                "項", SummarySource, FactTrustLevel.Reported, false, at, entries);
        }
        catch (Exception error) { return Failed(at, BcdKey, name, "項", error); }
    }

    // ── OF-005 離線裸碟讀取 ────────────────────────────────────────────

    public static HardwareFact RawFact(DateTimeOffset at, RawProbe? probe = null)
    {
        const string name = "離線裸碟讀取";
        if (probe is null) return Missing(at, RawKey, name, "個");
        try
        {
            var sample = probe();
            if (sample is null)
                return Unavailable(at, RawKey, name, "個", FactAvailability.NotApplicable,
                    "已提供的摘要提供者本次未提供裸碟輸入；不從缺來源推論分割區，也未查證是否有可讀裝置");
            var (parts, total, readOnly) = sample.Value;
            if (parts < 0 || total < 0)
                return Invalid(at, RawKey, name, "個", "提供者回報的 Partitions／TotalBytes 不可為負數");
            return new HardwareFact(RawKey, Cat, name,
                $"呼叫端提供者回報：分割區 {parts} 個、共 {total / 1024.0 / 1024.0 / 1024.0:0.#} GiB、唯讀旗標={(readOnly ? "是" : "否")}。" +
                "<b>唯讀開檔</b>、不讀取檔案內容、不寫入扇區是處理政策；本摘要未開啟裸碟或解析 GPT/MBR，" +
                "也未驗證旗標或唯讀實作。" + SummaryLimits,
                "個", SummarySource, FactTrustLevel.Reported, false, at, parts);
        }
        catch (Exception error) { return Failed(at, RawKey, name, "個", error); }
    }

    // ── OF-007 離線快照差異 ────────────────────────────────────────────

    public static HardwareFact DiffFact(DateTimeOffset at, DiffProbe? probe = null)
    {
        const string name = "離線快照差異";
        if (probe is null) return Missing(at, DiffKey, name, "項");
        try
        {
            var (added, removed, changed) = probe();
            if (added < 0 || removed < 0 || changed < 0)
                return Invalid(at, DiffKey, name, "項", "提供者回報的 Added／Removed／Changed 不可為負數");
            long total = (long)added + removed + changed;
            return new HardwareFact(DiffKey, Cat, name,
                $"呼叫端提供者回報：新增 {added}、移除 {removed}、變更 {changed} 項，總計 {total} 項。" +
                (total == 0 ? "0 是值，但只代表提供者回報的差異總數為零。" : "差異數不是判決。") +
                "本項的 Derived 只表示以 long 對三個回報計數做<b>純函式</b>加總，未載入或獨立比較兩份快照，不能由此證明兩份快照相同。" + SummaryLimits,
                "項", SummarySource, FactTrustLevel.Derived, false, at, total);
        }
        catch (Exception error) { return Failed(at, DiffKey, name, "項", error); }
    }

    // ── OF-008 寫入封鎖聲明 ────────────────────────────────────────────

    public static HardwareFact WriteBlockFact(DateTimeOffset at, WriteBlockProbe? probe = null)
    {
        if (probe is null) return ReadWriteBlockFact(at);
        try
        {
            var (noWriteApi, scannedFiles) = probe();
            return ProjectWriteBlock(at, noWriteApi, scannedFiles,
                "呼叫端提供者回報", "呼叫端提供者的原始碼字串掃描摘要（範圍／方法／來源時間未驗證）");
        }
        catch (Exception error) { return Failed(at, WriteBlockKey, "寫入封鎖聲明", "", error); }
    }

    // 保留實際來源掃描；接縫只供合成測試，不增加產品 I/O 或承諾硬取消。
    internal static HardwareFact ReadWriteBlockFact(DateTimeOffset at,
        Func<string>? servicesRoot = null,
        Func<string, IEnumerable<string>>? enumerateFiles = null,
        Func<string, string>? readText = null)
    {
        IEnumerator<string>? files = null;
        Exception? primary = null;
        Exception? cleanup = null;
        string stage = "ServicesRoot";
        int scanned = 0;
        bool noWriteApi = true;
        bool missingRoot = false;
        try
        {
            string root = (servicesRoot ?? ServicesRoot)();
            missingRoot = string.IsNullOrWhiteSpace(root);
            if (!missingRoot)
            {
                stage = "EnumerateFiles";
                var paths = (enumerateFiles ?? (path => Directory.EnumerateFiles(path, "*.cs")))(root)
                    ?? throw new InvalidDataException();
                stage = "GetEnumerator";
                files = paths.GetEnumerator() ?? throw new InvalidDataException();
                string[] writeApis = ["File.WriteAllBytes", "FileMode.Create", "FileAccess.Write",
                    "Registry.SetValue", "RegSetValue", "WriteAllText", "FileStream("];
                while (true)
                {
                    stage = "MoveNext";
                    if (!files.MoveNext()) break;
                    stage = "Current";
                    string file = files.Current;
                    if (string.IsNullOrWhiteSpace(file)) throw new InvalidDataException();
                    string name = Path.GetFileName(file);
                    if (!name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                        || !(name.Contains("Offline", StringComparison.Ordinal)
                            || name.Contains("Hive", StringComparison.Ordinal)
                            || name.Contains("Raw", StringComparison.Ordinal)
                            || name.Contains("Bcd", StringComparison.Ordinal)
                            || name.Contains("Minidump", StringComparison.Ordinal))) continue;
                    stage = "ReadText";
                    string text = (readText ?? File.ReadAllText)(file) ?? throw new InvalidDataException();
                    scanned = checked(scanned + 1);
                    if (writeApis.Any(api => text.Contains(api, StringComparison.Ordinal))) noWriteApi = false;
                }
            }
        }
        catch (Exception error) { primary = error; }
        finally
        {
            try { files?.Dispose(); }
            catch (Exception error) { cleanup = error; }
        }

        if (primary is not null || cleanup is not null)
        {
            string reason = primary is null
                ? "原始碼字串掃描清理失敗；未發布部分結果"
                : $"原始碼字串掃描未完成；首錯階段 {stage}（{ErrorType(primary)}）；未發布部分結果";
            if (cleanup is not null) reason += $"；清理錯誤 Enumerator.Dispose（{ErrorType(cleanup)}）";
            return Unavailable(at, WriteBlockKey, "寫入封鎖聲明", "",
                primary is null ? FactAvailability.ReadError : DirectAvailability(primary), reason, ScanSource);
        }
        if (missingRoot)
            return Unavailable(at, WriteBlockKey, "寫入封鎖聲明", "", FactAvailability.NotSupported,
                "未找到可掃描的 Services 來源目錄；本次未執行原始碼字串掃描，不代表寫入已被封鎖", ScanSource);
        return ProjectWriteBlock(at, noWriteApi, scanned, "本工具原始碼字串掃描回報", ScanSource);
    }

    private static HardwareFact ProjectWriteBlock(DateTimeOffset at, bool noWriteApi, int scanned,
        string reporter, string source)
    {
        const string name = "寫入封鎖聲明";
        if (scanned < 0)
            return Unavailable(at, WriteBlockKey, name, "", FactAvailability.ReadError,
                "提供者回報的 ScannedFiles 不可為負數", source);
        const string scope = "僅限 Services 目錄直接包含、檔名含 Offline／Hive／Raw／Bcd／Minidump 的 .cs 檔字串比對；" +
            "不解析語法或追蹤呼叫，字串／註解亦可能命中；未命中不證明無寫入，也不證明工具整體安全。";
        if (scanned == 0)
            return new HardwareFact(WriteBlockKey, Cat, name,
                $"{reporter}：已完成掃描 0 個符合條件的檔案、未命中禁用 API 字串旗標={(noWriteApi ? "是" : "否")}；未取得可判讀的掃描範圍。" +
                "本摘要不能證成唯讀或寫入封鎖；提供者的範圍與來源時間仍未驗證。",
                "", source, FactTrustLevel.Unknown, false, at, null, FactAvailability.Unknown,
                "符合條件的已掃描檔案數為零，不能視為掃描通過或唯讀安全證據");
        return new HardwareFact(WriteBlockKey, Cat, name,
            $"{reporter}：掃描 {scanned} 個符合條件的檔案，" +
            (noWriteApi ? "未發現禁用 API 字串。" : "發現疑似寫入 API 字串，這是警示，需人工核對。") +
            (reporter == "呼叫端提供者回報" ? "提供者實際掃描的檔案範圍未驗證；下列是內建掃描器的範圍：" : "") +
            scope + "機制化唯讀是工程要求，不是口號；本字串掃描不驗證該要求已履行。投影時間不是來源更新時間。",
            "", source, noWriteApi ? FactTrustLevel.Reported : FactTrustLevel.Unknown,
            false, at, noWriteApi ? 1 : null,
            noWriteApi ? FactAvailability.Present : FactAvailability.Unknown,
            noWriteApi ? null : "字串比對有命中；不能由命中判定實際寫入呼叫，亦不能發布掃描通過");
    }

    private static string ServicesRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "Services")))
            dir = dir.Parent;
        return dir is null ? "" : Path.Combine(dir.FullName, "Services");
    }

    // ──────────────────────────── helpers ────────────────────────────

    private const string SummarySource = "呼叫端提供者摘要（未獨立驗證來源／方法／範圍／更新時間）";
    private const string SummaryLimits = "來源身份、取得方法、完整範圍與來源更新時間未驗證；本次投影時間不是來源更新時間。";
    private const string ScanSource = "本工具原始碼字串掃描（Services 指定檔名的直接子檔；不是唯讀安全驗證）";

    private static HardwareFact Missing(DateTimeOffset at, string key, string name, string unit)
        => Unavailable(at, key, name, unit, FactAvailability.NotSupported,
            "本次未提供摘要提供者，未執行相應的離線分析；不以零值、唯讀旗標或空集合冒充成功");

    private static HardwareFact Invalid(DateTimeOffset at, string key, string name, string unit, string reason)
        => Unavailable(at, key, name, unit, FactAvailability.ReadError, reason);

    private static HardwareFact Failed(DateTimeOffset at, string key, string name, string unit, Exception error)
        => Unavailable(at, key, name, unit, DirectAvailability(error),
            $"提供者摘要讀取失敗（{ErrorType(error)}）；不從失敗推論沒有輸入或數量為零");

    private static FactAvailability DirectAvailability(Exception error)
        => error is UnauthorizedAccessException or System.Security.SecurityException
            || error is System.ComponentModel.Win32Exception { NativeErrorCode: 5 }
            || error.HResult == unchecked((int)0x80070005)
            ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError;

    private static string ErrorType(Exception error)
    {
        string name = error.GetType().Name;
        return name[..Math.Min(name.Length, 64)];
    }

    private static HardwareFact Unavailable(DateTimeOffset at, string key, string name, string unit,
        FactAvailability availability, string reason, string source = SummarySource)
        => new(key, Cat, name, "", unit, source, FactTrustLevel.Unknown, false, at, null, availability, reason);
}

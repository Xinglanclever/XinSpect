using System.Collections.ObjectModel;
using System.IO;

namespace XinSpect;

public sealed partial class EvidenceLabService : ObservableObject
{
    private string _status = "尚未擷取。建立時間膠囊後，才能和另一份快照逐欄比較。";
    private string _summary = "—";
    private bool _busy;

    /// <summary>Signed policy assessment of user-selected saved snapshots; no live recollection.</summary>
    public EnterpriseBaselineImportService EnterpriseBaselineImport { get; } = new();

    public ObservableCollection<EvidenceFactRow> Facts { get; } = [];
    public ObservableCollection<EvidenceChangeRow> Changes { get; } = [];

    /// <summary>晶片組安全三態事實（BIOS_CNTL/SMRAMC…）。由啟動路徑以 WinRing0 後端載入；測試注入假讀取器。預設空＝尚未讀。</summary>
    public IReadOnlyList<HardwareFact> ChipsetFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    // ── 寫入稽核（v2.55，WriteGate 帳本的 UI 投影）────────────────────────────
    // 同意閘門回答「該不該做」，寫入帳本回答「點頭之後到底寫了什麼」。這兩個屬性是
    // 即時計算（帳本在 WriteGate 靜態類），通知由 EvidenceCollection.ReloadInto 的
    // finally 統一發——帳本每輪收集重置，畫面跟著翻頁，不顯示上一輪的殘影。

    /// <summary>寫入稽核一句話摘要：唯讀收集時如實說「沒有寫入」，截斷時說截斷。</summary>
    public string WriteAuditHeadline => WriteGate.DescribeSession();

    /// <summary>本次執行的逐筆寫入記錄（時間／目標／呼叫者／內容／成敗）。唯讀投影，不複製帳本所有權。</summary>
    public IReadOnlyList<WriteAuditRow> WriteAuditRows
        => [.. WriteGate.Session.Select(e => new WriteAuditRow(
            e.AtUtc.ToLocalTime().ToString("HH:mm:ss.fff"),
            e.Target, e.Caller, e.Detail,
            e.Succeeded ? "✓" : "✗"))];

    /// <summary>收集輪結束時由 EvidenceCollection 呼叫，讓畫面上的帳本與本輪一致。</summary>
    public void RaiseWriteAuditChanged()
    {
        OnPropertyChanged(nameof(WriteAuditHeadline));
        OnPropertyChanged(nameof(WriteAuditRows));
    }

    /// <summary>
    /// 本機能力矩陣的畫面投影（v2.56）：從韌體安全列裡挑出九條 cap.* 彙總。
    /// 來源缺席顯示「無法判定」——缺席不讀成不支援，也不讀成可用（v2.52 同一條線）。
    /// </summary>
    public IReadOnlyList<EvidenceFactRow> CapabilityMatrixRows
        => [.. FirmwareSecurityRows.Where(r => r.Category == CapabilityMatrixService.Category)];

    /// <summary>以注入的 PCI 讀取器載入晶片組安全事實；讀不到由 ChipsetSecurityService 標三態，不在這裡觸發核心驅動安裝（測試用假讀取器）。</summary>
    public void LoadChipsetSecurity(IPciConfigReader reader)
    {
        ChipsetFacts = ChipsetSecurityService.Collect(reader, DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>ACPI 表三態事實（表清單 + 逐表簽章/版本/校驗和）。由啟動路徑以 Win32 來源載入；測試注入假來源。</summary>
    public IReadOnlyList<HardwareFact> AcpiFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>儲存可靠性計數器事實（WMI <c>MSFT_StorageReliabilityCounter</c>）。由啟動路徑載入；測試注入假來源。</summary>
    public IReadOnlyList<HardwareFact> StorageReliabilityFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>以注入的來源載入可靠性計數器（usermode、免管理員；讀不到由服務如實標三態）。</summary>
    public void LoadStorageReliability(IStorageReliabilitySource source)
    {
        var lease = BeginStorageReliabilityCollection(0, CancellationToken.None);
        CollectStorageReliability(lease, source);
    }

    internal sealed class StorageReliabilityPublicationLease(long generation, int budgetMilliseconds,
        CancellationToken cancellationToken)
    {
        internal long Generation { get; } = generation;
        internal long Started { get; } = System.Diagnostics.Stopwatch.GetTimestamp();
        internal int BudgetMilliseconds { get; } = budgetMilliseconds;
        internal CancellationToken CancellationToken { get; } = cancellationToken;
        internal bool Finished { get; set; }
    }

    private readonly object _storageReliabilityPublicationLock = new();
    private long _storageReliabilityGeneration;

    internal StorageReliabilityPublicationLease BeginStorageReliabilityCollection(int budgetMilliseconds,
        CancellationToken cancellationToken)
    {
        if (budgetMilliseconds < 0) throw new ArgumentOutOfRangeException(nameof(budgetMilliseconds));
        lock (_storageReliabilityPublicationLock)
            return new(++_storageReliabilityGeneration, budgetMilliseconds, cancellationToken);
    }

    internal bool CollectStorageReliability(StorageReliabilityPublicationLease lease,
        IStorageReliabilitySource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        IReadOnlyList<HardwareFact> result;
        bool sourceSucceeded = true;
        try
        {
            lease.CancellationToken.ThrowIfCancellationRequested();
            result = Array.AsReadOnly(StorageReliabilityFactsService.Collect(DateTimeOffset.UtcNow, source).ToArray());
            // Collect reports read/provider failures as facts rather than throwing.
            sourceSucceeded = !result.Any(f => f.Availability == FactAvailability.ReadError);
        }
        catch (OperationCanceledException) when (lease.CancellationToken.IsCancellationRequested)
        {
            RevokeStorageReliabilityCollection(lease, timedOut: false);
            throw;
        }
        catch (Exception error)
        {
            sourceSucceeded = false;
            result = StorageReliabilityFailure("儲存可靠性來源讀取／投影失敗（" + error.GetType().Name + "）");
        }
        bool published = false;
        bool succeeded = false;
        lock (_storageReliabilityPublicationLock)
        {
            if (lease.Generation == _storageReliabilityGeneration && !lease.Finished)
            {
                lease.Finished = true;
                if (!lease.CancellationToken.IsCancellationRequested)
                {
                    // Decide deadline and publication under the SAME gate as timeout revocation.
                    bool expired = lease.BudgetMilliseconds > 0 &&
                        System.Diagnostics.Stopwatch.GetElapsedTime(lease.Started).TotalMilliseconds >= lease.BudgetMilliseconds;
                    StorageReliabilityFacts = expired ? StorageReliabilityFailure("儲存可靠性收集逾時；本次發布權已撤銷，背景來源仍自行完成與清理") : result;
                    published = true;
                    succeeded = !expired && sourceSucceeded;
                }
            }
        }
        if (published) NotifyStorageReliabilityChanged();
        lease.CancellationToken.ThrowIfCancellationRequested();
        return succeeded;
    }

    internal void RevokeStorageReliabilityCollection(StorageReliabilityPublicationLease lease, bool timedOut)
    {
        bool published = false;
        lock (_storageReliabilityPublicationLock)
        {
            if (lease.Generation == _storageReliabilityGeneration && !lease.Finished)
            {
                lease.Finished = true;
                if (timedOut && !lease.CancellationToken.IsCancellationRequested)
                {
                    StorageReliabilityFacts = StorageReliabilityFailure("儲存可靠性收集逾時；本次發布權已撤銷，背景來源仍自行完成與清理");
                    published = true;
                }
            }
        }
        if (published) NotifyStorageReliabilityChanged();
    }

    private static IReadOnlyList<HardwareFact> StorageReliabilityFailure(string reason) =>
        Array.AsReadOnly(new[]
        {
            new HardwareFact("storage.reliability.available", "儲存裝置",
                "儲存可靠性計數器", "", "", "儲存可靠性收集發布閘門",
                FactTrustLevel.Unknown, false, DateTimeOffset.UtcNow, null, FactAvailability.ReadError, reason)
        });

    private void NotifyStorageReliabilityChanged()
    {
        OnPropertyChanged(nameof(StorageReliabilityFacts));
        OnPropertyChanged(nameof(AllFacts));
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>以注入的 ACPI 來源載入表清單事實（usermode，不需驅動；讀不到由 AcpiService 標三態）。</summary>
    public void LoadAcpi(IAcpiTableSource source)
    {
        var acpiAt = DateTimeOffset.UtcNow;
        // 第 324 輪（D12）：九支 ACPI 服務各自 ReadAll，實測一次載入列舉九次。
        // 包一層裝飾器之後全部走同一次列舉——**這是本次唯一改動「讀幾次」的地方**，
        // 各服務的簽名一個都沒動（它們本來就只該知道「有一份表清單」，不該管清單怎麼來）。
        source = new OnceAcpiTableSource(source);
        var acpiFacts = AcpiService.Collect(source, acpiAt)
            // FW-024 FPDT：同一份表來源，另外解 POST 階段時長（見 AcpiFpdtFactsService 的版面出處）。
            .Concat([AcpiFpdtFactsService.Collect(source, acpiAt)])
            // ULTIMATE-1000 階段二：這三張表共用同一個來源，所以接在同一次讀取上，
            // 不另外再讀一遍表列——每多讀一次就多一次「兩次讀到的表不一樣」的可能。
            //
            //   P2-006 MADT：中斷控制器與處理器清單
            //   P2-010 DMAR：IOMMU 範圍與例外（保留記憶體區域）
            //   P2-007 SRAT：處理器與記憶體的節點歸屬（補上 SLIT 缺的那一半）
            .Concat(AcpiMadtFactsService.Collect(source, acpiAt))
            .Concat(AcpiDmarFactsService.Collect(source, acpiAt))
            .Concat(AcpiSratFactsService.Collect(source, acpiAt))
            // P2-017 TPM2／WPBT：TPM2 是 TPM 的**第三個獨立端點**（另外兩個是 tpm.*
            // 問 TPM 本身、sb.tpmdev 問韌體在 SMBIOS 裡寫了什麼）；
            // WPBT 是「韌體要求 OS 在開機時執行一段它提供的程式」那條路徑的存在性。
            .Concat(AcpiTpm2WpbtFactsService.Collect(acpiAt, AcpiTpm2WpbtFactsService.ReadTables(source)))
            // U10-AC-0042：TCPA 表（TPM 1.2 時代的信任線索表）與 ac.tpm2 的並存陳述；
            // 與上面同一次表讀取的形狀，server 佈局其餘欄位未成文不展開（界線在服務檔）。
            .Concat(AcpiTcpaFactsService.Collect(acpiAt, AcpiTcpaFactsService.ReadTables(source)))
            // U10-AC-0001／AC-0002（第 324 輪）：根指標表這一層。RSDP 與 RSDT／XSDT 在 usermode
            // 拿不到，這一輪把「拿不到哪一層」與「FADT 指到的兩張表在哪」變成可查的事實。
            // 與本方法其他服務同一種接法（各自讀一次表列）——沒有新增裝置，只是又一次列舉。
            .Concat(AcpiRootFactsService.Collect(source.ReadAll(), acpiAt))
            // P2-038 映像壓縮型別支援清單：**不新增解碼器**，把 UefiFv 既有的
            // 引擎辨識判斷鏈攤開成可查詢的清單（GUID 直接引用 UefiFv 的常數）。
            // **「認得」不等於「能解壓」**——所以語意拆成 supported（認得）
            // 與 decompressed（本次遇到什麼）兩把鍵。
            .Concat(UefiCompressionFactsService.Collect(acpiAt))
            .ToList();

        // EC 存在性使用本次 ACPI 簽章清單與 Windows PnP 的 PNP0C09 枚舉；不讀 EC 埠或 RAM。
        HardwareFact? signaturesFact = acpiFacts.FirstOrDefault(f => f.Key == "ac.tables.signatures");
        IReadOnlyList<string>? signatures = signaturesFact is null || signaturesFact.NumericValue is null
            ? null
            : signaturesFact.NumericValue == 0
                ? Array.Empty<string>()
                : signaturesFact.Value.Split('、', StringSplitOptions.RemoveEmptyEntries);
        AcpiFacts = [.. acpiFacts, .. EmbeddedControllerFactsService.Collect(
            acpiAt, signatures, EmbeddedControllerFactsService.ReadPnpState())];
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    // package identity, final input and evaluation are published as one instance-owned state.
    private sealed record KnowledgePackCollectionState(
        long Generation, KnowledgePackLoad Loaded,
        IReadOnlyList<HardwareFact> KnowledgeFacts, IReadOnlyList<HardwareFact> Input,
        IReadOnlyList<HardwareFact> Compliance);

    private static KnowledgePackCollectionState EmptyKnowledgePackState(long generation) => new(
        generation, new KnowledgePackLoad(null, "本輪知識包尚未載入或評估完成", null), [], [], []);
    private readonly object _knowledgePackLock = new();
    private long _knowledgePackGeneration;
    private long _knowledgePackFinalizingGeneration;
    private KnowledgePackCollectionState _knowledgePackState = EmptyKnowledgePackState(0);

    /// <summary>知識包與合規輸入同一載入；getter 不再次開檔。</summary>
    public IReadOnlyList<HardwareFact> KnowledgePackFacts => Volatile.Read(ref _knowledgePackState).KnowledgeFacts;
    public IReadOnlyList<HardwareFact> ComplianceFacts => Volatile.Read(ref _knowledgePackState).Compliance;
    internal IReadOnlyList<HardwareFact> ComplianceInputSnapshot => Volatile.Read(ref _knowledgePackState).Input;

    // Generation belongs to the collection invocation, not to the eventual worker start time.
    internal long BeginKnowledgePackCollection()
    {
        long generation;
        lock (_knowledgePackLock)
        {
            generation = ++_knowledgePackGeneration;
            Volatile.Write(ref _knowledgePackState, EmptyKnowledgePackState(generation));
        }
        NotifyKnowledgePackChanged();
        return generation;
    }

    /// <summary>直接重新載入也擷取當下完整投影；正式收集入口在所有來源步驟之後才呼叫 finalizer。</summary>
    public void LoadKnowledgePack()
    {
        long generation = BeginKnowledgePackCollection();
        CompleteKnowledgePackCollection(generation, () => KnowledgePackService.Load(KnowledgePackService.DefaultPath));
    }

    internal bool CompleteKnowledgePackCollection(long generation, Func<KnowledgePackLoad> load,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(load);
        cancellationToken.ThrowIfCancellationRequested();
        lock (_knowledgePackLock)
        {
            if (generation != _knowledgePackGeneration || _knowledgePackFinalizingGeneration == generation)
                return false;
            _knowledgePackFinalizingGeneration = generation;
        }
        var at = DateTimeOffset.UtcNow;
        KnowledgePackCollectionState next;
        try
        {
            var loaded = FreezeKnowledgePackLoad(load());
            var knowledge = Array.AsReadOnly(KnowledgePackService.CollectLoaded(at, loaded).ToArray());
            var pending = new KnowledgePackCollectionState(generation, loaded, knowledge, [], []);
            // Capture the whole committed fact projection once. Timed-out producers may later
            // update live facts, but cannot mutate this immutable evaluation input.
            var input = FreezeComplianceInput(BuildFacts(pending, includeCompliance: false, at));
            var indexed = new ReadOnlyDictionary<string, HardwareFact>(
                DeviceComplianceFactsService.IndexUnambiguousFacts(input)
                    .ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal));
            var compliance = Array.AsReadOnly(DeviceComplianceFactsService.Collect(at, loaded.Pack, indexed).ToArray());
            next = pending with { Input = input, Compliance = compliance };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Do not retain an earlier round or label a failed finalization as an absent policy.
            string reason = "知識包最終快照／評估失敗（" + ex.GetType().Name + "）";
            HardwareFact Failed(string key, string name) => new(key, "零信任", name, "", "", "本輪合規最終快照",
                FactTrustLevel.Unknown, false, at, null, FactAvailability.ReadError, reason);
            next = new(generation, new KnowledgePackLoad(null, reason, null), [], [],
                Array.AsReadOnly(new[] { Failed(DeviceComplianceFactsService.TableKey, "合規對照清單"),
                    Failed(DeviceComplianceFactsService.BaselineKey, "裝置合規基線") }));
        }
        if (!StageKnowledgePack(next))
        {
            lock (_knowledgePackLock)
            {
                if (generation != _knowledgePackGeneration) return false;
                cancellationToken.ThrowIfCancellationRequested();
                Volatile.Write(ref _knowledgePackState, next);
            }
        }
        NotifyKnowledgePackChanged();
        return true;
    }

    internal static IReadOnlyList<HardwareFact> FreezeComplianceInput(IEnumerable<HardwareFact> facts) =>
        Array.AsReadOnly(facts.Where(f => !f.Key.StartsWith("zr.compliance.", StringComparison.Ordinal)).ToArray());

    private static KnowledgePackLoad FreezeKnowledgePackLoad(KnowledgePackLoad loaded)
    {
        if (loaded.Pack is not { } pack) return loaded;
        if (KnowledgePackService.ValidateForConsumption(pack) is { } reason)
            throw new System.IO.InvalidDataException(reason);
        // Records are immutable; copy collection ownership, including every entry dictionary.
        var tables = Array.AsReadOnly(pack.Tables.Select(t => t with
        {
            Entries = new ReadOnlyDictionary<string, string>(
                t.Entries.ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal))
        }).ToArray());
        var frozen = pack with { Tables = tables };
        if (KnowledgePackService.ValidateForConsumption(frozen) is { } frozenReason)
            throw new System.IO.InvalidDataException(frozenReason);
        return loaded with { Pack = frozen };
    }

    private void NotifyKnowledgePackChanged()
    {
        OnPropertyChanged(nameof(KnowledgePackFacts));
        OnPropertyChanged(nameof(ComplianceFacts));
        OnPropertyChanged(nameof(AllFacts));
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>
    /// SMART 廠商屬性對照的真值（第 274 輪，<c>ata.smart.attr.lookup</c>）。
    /// 由 <see cref="LoadSmartLookupStats"/> 讀入；<see cref="AllFacts"/> 只負責串接，不負責讀。
    /// </summary>
    public IReadOnlyList<HardwareFact> SmartLookupFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 讀這一輪的 SMART 屬性列並換算成知識表查詢統計（第 274 輪）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>為什麼一定要是一個有名字的 Load 方法，而不是在 <see cref="AllFacts"/> 裡直接算：</b>
    /// <see cref="AllFacts"/> 是 <b>getter</b>——它被 UI 綁定、被 CLI、被報告匯出、被遙測反覆呼叫
    /// （<c>EvidenceCollection.ReloadInto</c> 的 finally 就讀了一次）。
    /// 把一條<b>會阻塞（外層 6 秒預算）的碟讀取</b>放進 getter，等於讓每一次「看一下事實集」
    /// 都可能付一次碟 I/O，而且還可能同時從兩個執行緒各付一次。
    /// 那個錯誤不會報錯，只會讓畫面卡一下、然後大家學會「不要點那一頁」。
    /// </para>
    /// <para>
    /// <b>所以分工是：</b>這個方法負責讀（一次，在收集鏈上）；
    /// <see cref="AllFacts"/> 只把結果 <c>Concat</c> 進來。讀不到的原因（沒有 ATA 碟／逾時／
    /// 讀到但零屬性）由 <see cref="SmartLookupProbe"/> 帶回、由
    /// <see cref="KnowledgeLookupCollector.ToSmartFact(DateTimeOffset, KnowledgeLookupReport.LookupStats, SmartLookupProbe.Result)"/>
    /// 寫成三態，<b>不在這裡編數字</b>。
    /// </para>
    /// <para>
    /// <b>安全界線沿用第 263／271 輪：</b>只走 ATA 通道（NVMe 日誌頁在收集時一律不讀——實測會卡死）、
    /// 專屬執行緒＋外層 6 秒預算、唯讀零網路。
    /// </para>
    /// </remarks>
    public void LoadSmartLookupStats()
    {
        var at = DateTimeOffset.UtcNow;
        var probe = SmartLookupProbe.Run();
        SmartLookupFacts =
        [
            KnowledgeLookupCollector.ToSmartFact(at,
                KnowledgeLookupCollector.CollectSmart(probe.Rows), probe),
        ];
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>FIT 表與 Boot Guard（P0-02／FW-001）：快閃尾端唯讀；驅動通路未就緒＝三態。</summary>
    public IReadOnlyList<HardwareFact> FitFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 內建知識表的清冊（第 283 輪，<c>kp.builtin.*</c> 三把固定鍵＋逐表明細家族）。
    /// 由 <see cref="LoadBuiltinKnowledge"/> 讀入；<see cref="AllFacts"/> 只串接不讀。
    /// </summary>
    public IReadOnlyList<HardwareFact> BuiltinKnowledgeFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 建內建知識表清冊（條數由各表本身數出來；三張上游表要解壓 219 KB 的資料檔，所以不放 getter）。
    /// </summary>
    public void LoadBuiltinKnowledge()
    {
        BuiltinKnowledgeFacts = BuiltinKnowledgeInventory.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>
    /// Windows 事件 ID 的事實（第 280 輪，<c>os.ev.*</c> 十九把逐列鍵＋待核清單彙總）。
    /// 由 <see cref="LoadEventIdEvidence"/> 讀入；<see cref="AllFacts"/> 只串接不讀。
    /// </summary>
    public IReadOnlyList<HardwareFact> EventIdEvidenceFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 查最近 30 天的事件記錄，逐列回答「這些已稽核的事件 ID 出現過幾次」（唯讀、零特權）。
    /// </summary>
    /// <remarks>
    /// 讀取與呈現分開的理由同 <see cref="LoadSmartLookupStats"/>：<see cref="AllFacts"/> 是 getter，
    /// 被 UI／CLI／匯出反覆呼叫——把十九次事件記錄查詢放進 getter 等於每次「看一下事實集」都重查一遍。
    /// 三種「沒有」由 <see cref="EventIdEvidenceFactsService"/> 分開陳述（查得到 0 筆／頻道不存在／查詢失敗），
    /// 未定案的 ID 一律不查也不命名。
    /// </remarks>
    public void LoadEventIdEvidence()
    {
        EventIdEvidenceFacts = EventIdEvidenceFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>
    /// 逐裝置的真話：問題碼、狀態旗標、驅動證據（U10 第三圈 OS-0002～OS-0004，第 309 輪）。
    /// 由 <see cref="LoadDeviceTruth"/> 讀入；<see cref="AllFacts"/> 只串接不讀。
    /// </summary>
    public IReadOnlyList<HardwareFact> DeviceTruthFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }
    /// <summary>裝置樹全圖（U10-OS-0001，第 321 輪）：devnode 階層，與 DeviceTruthFacts 共用同一次列舉。</summary>
    public IReadOnlyList<HardwareFact> DeviceTreeFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }
    /// <summary>USB 根集線器埠數（U10-NP-0003，第 323 輪）：與 DeviceTruthFacts／DeviceTreeFacts 共用同一次列舉。</summary>
    public IReadOnlyList<HardwareFact> UsbHubFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }
    /// <summary>逐鍵重複性（U10-MT-0001，第 312 輪）：同一個鍵連量幾輪，看它穩不穩。</summary>
    public IReadOnlyList<HardwareFact> MeasurementRepeatFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>重複幾輪。五輪足以看出跨度，又不至於讓收集多花超過一秒。</summary>
    public const int RepeatRounds = 5;

    /// <summary>整個重複量測的總預算；超過就停止取樣並如實說「輪數不足」。</summary>
    public const int RepeatBudgetMs = 3000;

    /// <summary>連量幾輪便宜的即時值（CPU 忙碌比例、可用記憶體），算跨度與漂移。</summary>
    /// <remarks>
    /// 選這兩個來源而不是感測器：零特權、零驅動、微秒級；重複量測本身會跑好幾輪，
    /// 每輪都碰 LHM／WMI 會慢，也可能在驅動層卡住（第 263、304 輪實證）。
    /// </remarks>
    public void LoadMeasurementRepeat()
    {
        var rounds = new List<IReadOnlyList<MeasurementRepeatFactsService.RepeatSample>>();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            while (rounds.Count < RepeatRounds && watch.ElapsedMilliseconds < RepeatBudgetMs)
                rounds.Add(SystemUtilSampler.Sample());
            MeasurementRepeatFacts = MeasurementRepeatFactsService.Collect(rounds, DateTimeOffset.UtcNow);
        }
        catch (Exception ex)
        {
            MeasurementRepeatFacts =
            [
                new HardwareFact(MeasurementRepeatFactsService.SummaryKey, "量測嚴謹度", "重複量測", "", "輪",
                    "本輪重複取樣", FactTrustLevel.Reported, false, DateTimeOffset.UtcNow,
                    null, FactAvailability.ReadError, UserFacingError.Describe(ex))
            ];
        }
    }

    /// <summary>類別碼三層解碼（U10-PC-0004，第 317 輪）。</summary>
    public IReadOnlyList<HardwareFact> PciClassFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>電池健康三件事（U10-BT-0002～BT-0004，第 316 輪）。</summary>
    public IReadOnlyList<HardwareFact> BatteryHealthFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 讀一次電池健康。三條 root\WMI 查詢＋一次 Win32_Battery 計數，全部唯讀；
    /// 「沒有電池」「某欄沒回報」「讀取失敗」三件事分別回報，不壓成同一個 0。
    /// </summary>
    public void LoadBatteryHealth()
    {
        DateTimeOffset at = DateTimeOffset.UtcNow;
        try
        {
            var (sample, reason) = BatteryHealthReader.TryRead();
            BatteryHealthFacts = BatteryHealthFactsService.Collect(sample, at, reason);
        }
        catch (Exception ex)
        {
            BatteryHealthFacts = BatteryHealthFactsService.Collect(null, at)
                .Select(f => f with { UnavailableReason = UserFacingError.Describe(ex) })
                .ToList();
        }
    }

    /// <summary>BCD 開機順序與選單等待（U10-BD-0001／BD-0003，第 315 輪）。</summary>
    public IReadOnlyList<HardwareFact> BootOrderFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }
    public IReadOnlyList<HardwareFact> BcdElementsFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 讀一次 BCD 的其餘元素（U10-BD-0002／0004～0007／0011／0014／0023／0024／0030，第 333 輪）：
    /// 開機順序與元素共用同一次 /enum all 快照，避免重複開行程與跨快照不一致。
    /// </summary>
    public void LoadBcdElements()
    {
        DateTimeOffset at = DateTimeOffset.UtcNow;
        try
        {
            var (output, reason) = BootOrderReader.TryReadEnumAll();
            var (fwOutput, fwReason) = BootOrderReader.TryReadEnumFirmware();
            BootOrderFacts = BootOrderFactsService.Collect(output, reason, at);
            BcdElementsFacts = BcdElementsFactsService.Collect(output, fwOutput, reason, fwReason, at);
        }
        catch (Exception ex)
        {
            string reason = UserFacingError.Describe(ex);
            BootOrderFacts = BootOrderFactsService.Collect(null, reason, at);
            BcdElementsFacts = BcdElementsFactsService.Collect(null, null, reason, reason, at);
        }
    }

    /// <summary>
    /// 讀一次 BCD 的開機順序。唯讀（<c>bcdedit /enum</c>，5 秒上限），解析交給純函式；
    /// 讀不到就整組標 ReadError 並寫下理由，不讓「沒有資料」被當成「沒有開機項」。
    /// </summary>
    public void LoadBootOrder()
    {
        DateTimeOffset at = DateTimeOffset.UtcNow;
        try
        {
            var (output, reason) = BootOrderReader.TryReadEnum();
            BootOrderFacts = BootOrderFactsService.Collect(output, reason, at);
        }
        catch (Exception ex)
        {
            BootOrderFacts =
            [
                new HardwareFact(BootOrderFactsService.SummaryKey, "開機", "開機順序", "", "項",
                    "bcdedit /enum（唯讀）", FactTrustLevel.Unknown, false, at,
                    null, FactAvailability.ReadError, UserFacingError.Describe(ex))
            ];
        }
    }

    /// <summary>一個收集步驟的代價（U10-MT-0004，第 310 輪）：名稱、毫秒、是否成功。</summary>
    public sealed record CollectionStep(string Name, double Milliseconds, bool Succeeded);

    private readonly List<CollectionStep> _steps = [];
    private readonly object _stepsLock = new();

    /// <summary>最近一次收集的步驟代價；由 <c>EvidenceCollection</c> 的計時器填入，不由事實集 getter 產生。</summary>
    public IReadOnlyList<CollectionStep> Steps
    {
        get { lock (_stepsLock) return Array.AsReadOnly(_steps.ToArray()); }
    }

    /// <summary>每次收集重新計時：步驟代價講的是「這一輪」，不是累計。</summary>
    public void ClearSteps() { lock (_stepsLock) _steps.Clear(); }

    /// <summary>記下一個收集步驟的代價（由 <c>EvidenceCollection.Measure</c> 呼叫）。</summary>
    public void RecordStep(string name, double milliseconds, bool succeeded)
    {
        lock (_stepsLock) _steps.Add(new CollectionStep(name, milliseconds, succeeded));
    }


    /// <summary>列舉 PnP 裝置並投影成事實（唯讀 SetupAPI，零特權、零網路）。</summary>
    /// <remarks>
    /// 讀取與呈現分開的理由同 <see cref="LoadSmartLookupStats"/>：<see cref="AllFacts"/> 是 getter，
    /// 被 UI／CLI／匯出反覆呼叫——把一次裝置列舉放進 getter，等於每次「看一下事實集」都重列一次。
    /// 列舉整個失敗（極少見）時記成一把 ReadError 並附原因，而不是讓整份報告倒下。
    /// </remarks>
    public void LoadDeviceTruth()
    {
        DateTimeOffset at = DateTimeOffset.UtcNow;
        try
        {
            var report = new DeviceDiagnosticService().Scan();
            DeviceTruthFacts = DeviceTruthFactsService.Collect(report, at);
            // 第 321 輪（OS-0001）：同一份報告再投影一次，這次是 devnode 階層。
            // 樹已經在 DeviceDiagnosticReport.Roots 裡（第 309 輪就建好了），
            // 所以這一輪**沒有新增任何讀取面**——只是多一個消費者。
            DeviceTreeFacts = DeviceTreeFactsService.Collect(report, at);
            // 第 323 輪（NP-0003）：同一份報告再投影一次——這次問「還有沒有空埠」。
            // 根集線器清單與在場子裝置數都來自這份報告，新增的只有每顆根一個唯讀 IOCTL。
            UsbHubFacts = UsbRootHubFactsService.CollectForThisMachine(report, at);
            // 第 327 輪（NP-0002）：同一份報告再問一次「xHCI 控制器是哪一版、宣告支援哪些速度」。
            // 控制器清單來自 PnP 樹（ROOT_HUB30 的父節點），能力區要靠 ring0 的 PCI＋MMIO；
            // 沒有後端時只出「讀不到與為什麼」，不從驅動版本反推。
            XhciFacts = XhciFactsService.Collect(
                XhciControllerReader.ReadAll(report, new WinRing0PciConfigReader(), NotLoadedMmio),
                at);
        }
        catch (Exception ex)
        {
            string reason = UserFacingError.Describe(ex);
            DeviceTruthFacts =
            [
                new HardwareFact(DeviceTruthFactsService.SummaryKey, "裝置（PnP）", "PnP 裝置彙總", "", "台",
                    "SetupAPI 裝置列舉（唯讀）", FactTrustLevel.Reported, false, at,
                    null, FactAvailability.ReadError, reason)
            ];
            DeviceTreeFacts =
            [
                new HardwareFact(DeviceTreeFactsService.SummaryKey, "裝置（PnP）", "裝置樹全圖", "", "台",
                    "SetupAPI 裝置列舉（唯讀）", FactTrustLevel.Reported, false, at,
                    null, FactAvailability.ReadError, "同一次裝置列舉失敗——沒有樹可建：" + reason)
            ];
            // 第 324 輪（D6）：USB 埠數也來自同一次列舉，失敗時**必須一起重設**。
            // 只重設前兩組而讓 UsbHubFacts 留著上一輪的值，畫面上會出現
            // 「裝置列舉失敗」與「上一輪的埠數」並存——那是最糟的一種組合：
            // 讀者看得到數字，而那個數字不是這一輪的。
            UsbHubFacts =
            [
                new HardwareFact(UsbRootHubFactsService.SummaryKey, "週邊匯流排", "USB 根集線器埠數彙總",
                    "", "埠", "SetupAPI 裝置列舉（唯讀）", FactTrustLevel.Unknown, false, at,
                    null, FactAvailability.ReadError, "同一次裝置列舉失敗——沒有根集線器清單可數：" + reason)
            ];
        }
    }

    /// <summary>
    /// EDID CTA-861 擴充塊的事實（第 276 輪，<c>edid.cta.*</c> 九把固定鍵＋逐 VIC 家族）。
    /// 由 <see cref="LoadEdidCta"/> 讀入；<see cref="AllFacts"/> 只串接不讀。
    /// </summary>
    public IReadOnlyList<HardwareFact> EdidCtaFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 讀這一輪所有顯示器的 EDID 並解 CTA-861 擴充塊（唯讀登錄檔，零特權、零網路）。
    /// </summary>
    /// <remarks>
    /// 讀取與呈現分開的理由同 <see cref="LoadSmartLookupStats"/>：<see cref="AllFacts"/> 是 getter，
    /// 被 UI／CLI／匯出反覆呼叫——把一次登錄檔走訪放進 getter，等於每次「看一下事實集」都重走一遍。
    /// 讀不到（沒有 EDID、沒有 CTA 擴充塊、沒有某個資料塊）由 <see cref="EdidCtaFactsService"/>
    /// 寫成三態，<b>不在這裡編數字</b>。
    /// </remarks>
    public void LoadEdidCta()
    {
        var snapshot = EdidService.ReadRawSnapshot();
        var at = DateTimeOffset.UtcNow;
        EdidCtaFacts = EdidCtaFactsService.Collect(at, () => snapshot.Edids.ToList(), snapshot.Errors)
            .Concat(EdidTimingFactsService.Collect(snapshot, at)).ToList();
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    public void LoadFit(IPciConfigReader pci, IMmioReader mmio)
    {
        FitFacts = SpiFitFactsService.Collect(pci, mmio, DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>監聽埠三方對照（P0-03／SA-008）：socket × 行程 × 簽章；前兩條腿重用 PortUsageService。</summary>
    public IReadOnlyList<HardwareFact> ListenPortFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadListenPorts()
    {
        ListenPortFacts = ListenPortFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>TPM log 重放比對（P0-01／FW-002）：TCG log 逐事件模擬 extend × PCR 實讀逐顆比對。</summary>
    public IReadOnlyList<HardwareFact> TpmReplayFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadTpmReplay()
    {
        TpmReplayFacts = TpmReplayFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>
    /// U10 檢測域（U10-TS）第一批唯讀檢測的收集入口：顯示模式／刷新率核對、音訊格式探測／
    /// 插孔描述／端點狀態、觸控與筆能力、鍵盤重複率、會話期時鐘漂移、登錄檔列舉延遲、
    /// 服務相依深度、記憶體診斷結果交叉。全部唯讀、零網路；讀不到由各服務標六態。
    /// </summary>
    public IReadOnlyList<HardwareFact> DeepTestFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>會話起點樣本：第一次收集時取，之後的收集以它為起點——視窗隨會話變長，
    /// 不足 60 秒時由 ClockSessionDriftService 如實標 Unknown 拒報。</summary>
    private ClockSessionDriftService.ClockSample? _deepTestSessionStart;

    public void LoadDeepTest()
    {        _deepTestSessionStart ??= ClockSessionDriftService.Capture();
        var at = DateTimeOffset.UtcNow;
        DeepTestFacts =
            MemoryDiagResultsFactsService.Collect(at)
            .Concat(DisplayRefreshVerifyService.Collect(at))
            .Concat(DisplayModeListService.Collect(at))
            .Concat(AudioFormatProbeService.Collect(at))
            .Concat(AudioJackDetectService.Collect(at))
            .Concat(AudioEndpointStateService.Collect(at))
            .Concat(TouchDigitizerService.Collect(at))
            .Concat(PenPressureService.Collect(at))
            .Concat(KeyboardRepeatService.Collect(at))
            .Concat(ClockSessionDriftService.Collect(at, _deepTestSessionStart))
            .Concat(RegistryEnumLatencyService.Collect(at))
            .Concat(ServiceDependencyDepthService.Collect(at))
            .ToList();
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>載入 VBS/HVCI 狀態與未啟用原因面（U10-SE-0003，第 270 輪）。
    /// **獨立的載入法**——不掛進 LoadVirtualization，避免測試注入虛擬化狀態時吃到真 WMI。</summary>
    public void LoadVbsState()
    {
        DateTimeOffset at = DateTimeOffset.UtcNow;
        // 第 319 輪：同一次 WMI 查詢的快照同時給狀態鏈用——Credential Guard 的執行面
        // （SecurityServicesRunning）與硬體面（AvailableSecurityProperties）就在同一份快照裡。
        // 兩支各自再查一次會有兩個答案的可能，而那種不一致在畫面上看起來像設定在變。
        VbsStateFacts = VbsStateFactsService.Collect(at, null, out var vbsSnapshot);
        var (config, reason) = CredentialGuardReader.TryRead();
        CredentialGuardFacts = CredentialGuardFactsService.Collect(config, vbsSnapshot, at, reason);

        // 第 320 輪（SE-0004）：同一份快照再攤一次，這次是逐服務的設定／執行對照。
        // 上游的三態與理由**原樣傳下去**（不重新判斷「沒有命名空間」還是「查詢失敗」）。
        var stateFact = VbsStateFacts.First(f => f.Key == VbsStateFactsService.StateKey);
        VbsServiceFacts = VbsServiceFactsService.Collect(
            vbsSnapshot, stateFact.Availability, stateFact.UnavailableReason, at);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>載入 TPM 量測開機鏈事實（usermode 經 Windows TBS；讀不到由 TpmFactsService 標三態）。</summary>
    public void LoadTpm()
    {
        TpmFacts = TpmFactsService.Collect(DateTimeOffset.UtcNow);
        // U10-OS-0061／FW-0051（第 269 輪）：TBS 視圖 × Win32_Tpm WMI 視圖對照。
        // 兩條通路在 TpmFactsService 內都已存在，這裡把「同一顆 TPM 的兩個 Windows 視圖
        // 說的是不是同一件事」攤出來；矛盾時具名列雙方、不仲裁（形狀在 TpmViewCrossFactsService）。
        TpmViewCrossFacts = TpmViewCrossFactsService.Collect(DateTimeOffset.UtcNow);
        // ULTIMATE-1000 階段二 P2-056：量測開機支援旗標。
        // **接在同一次 TPM 讀取上**——不另外再讀一遍 PCR，
        // 因為每多讀一次就多一次「兩次讀到的 PCR 不一樣」的可能。
        //
        // 而它回答的不是「有沒有 TPM」，而是「韌體有沒有真的做量測」：
        // 關鍵 PCR 全零代表量測鏈根本沒開始，而 TPM 仍然存在。
        MeasuredBootFacts = MeasuredBootFactsService.Collect(
            DateTimeOffset.UtcNow, MeasuredBootFactsService.FromFacts(TpmFacts));
        // P2-058 信任根來源陳述：**三種根不互斥**，而本服務不宣告「根是 X」——
        // 「看得到證據」與「根已生效」之間有距離。它讀既有的三組事實。
        TrustRootFacts = TrustRootFactsService.Collect(DateTimeOffset.UtcNow,
            TrustRootFactsService.FromFacts([.. TpmFacts, .. MeasuredBootFacts]));
        // P2-073 TPM 與 Secure Boot 對照：**純交叉，零新讀取、零新編號。**
        // 兩邊的輸入都是既有事實——而 Secure Boot 那一邊有兩個端點
        // （uefi.secure_boot 較接近韌體、platform.secure_boot 是登錄檔層）。
        //
        // **它需要那兩邊的事實已經在記憶體裡**（BackendFacts 與 UefiFacts
        // 由 LoadFirmwareSecurity 產出，而那個方法在 UI 流程裡先跑）。
        // 若還沒跑，FromFacts 會回 null，而本服務如實標「無從對照」——**不猜**。
        TpmSecureBootCrossFacts = TpmSecureBootCrossFactsService.Collect(DateTimeOffset.UtcNow,
            TpmSecureBootCrossFactsService.FromFacts(
                [.. TpmFacts, .. BackendFacts, .. UefiFacts]));
        // P2-062 信任根與 VBS 對照：**純交叉，零新讀取。**
        // 兩邊是既有的 bt.root.types（信任根型別）與 virt.vbs（VBS 四態）。
        // **VBS 需要在記憶體裡的既有事實**（由 LoadVirtualization 產出）；
        // 若還沒跑，FromFacts 回 Unknown 而本服務如實標「無從對照」——**不猜**。
        TrustRootVbsCrossFacts = TrustRootVbsCrossFactsService.Collect(DateTimeOffset.UtcNow,
            TrustRootVbsCrossFactsService.FromFacts(
                [.. TrustRootFacts, .. VirtualizationFacts]));
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>信任根與 VBS 的對照（ULTIMATE-1000 階段二 P2-062）。</summary>
    public IReadOnlyList<HardwareFact> TrustRootVbsCrossFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>TPM 與 Secure Boot 的狀態對照（ULTIMATE-1000 階段二 P2-073）。</summary>
    public IReadOnlyList<HardwareFact> TpmSecureBootCrossFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>韌體復原路徑（ULTIMATE-1000 階段二 P2-061）。</summary>
    public IReadOnlyList<HardwareFact> FirmwareRecoveryFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 讀 <c>OsIndicationsSupported</c>（UEFI 變數，8 位元組小端）。
    /// 讀不到或長度不符回 <c>null</c>——**「讀不到」與「值為 0」是不同的斷言**。
    /// </summary>
    private static uint? ReadOsIndications()
    {
        var raw = UefiSignatureFactsService.ReadFirmwareVar("OsIndicationsSupported");
        if (raw is not { Length: >= 8 }) return null;
        // UEFI 變數內是 little-endian 的 UINT64；本專案只取低 32 位（上 32 位目前全保留）。
        return BitConverter.ToUInt32(raw, 0);
    }

    /// <summary>
    /// 映像內既有的 FV GUID 清單——**只給數量，不拿來辨識復原區**
    /// （那需要一張平台慣例表，而本專案沒有）。
    /// </summary>
    private IReadOnlyList<string> FirmwareFvGuids()
    {
        // 從既有的 FV 事實取值；**不另外讀一次映像**。
        return UefiFvFacts is null
            ? []
            : UefiFvFacts.Where(f => f.Key.StartsWith("ufv.fv.", StringComparison.Ordinal)
                                     && f.Key.EndsWith(".summary", StringComparison.Ordinal))
                .Select(f => f.Value).ToList();
    }

    /// <summary>
    /// 量測開機支援旗標（ULTIMATE-1000 階段二 P2-056）。
    /// <b>有 TPM 不等於有量測開機</b>——判準是關鍵 PCR 的內容。
    /// </summary>
    public IReadOnlyList<HardwareFact> MeasuredBootFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 信任根來源陳述（ULTIMATE-1000 階段二 P2-058）。
    /// <b>三種根不互斥</b>；本服務只陳述哪幾種的證據存在，不宣告根是哪一種。
    /// </summary>
    public IReadOnlyList<HardwareFact> TrustRootFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>SPI 快閃安全三態事實（HSFSTS/FRAP/FREG/PR）。SPIBAR 經 PCI 取得、暫存器要 MMIO——驅動未載時整組三態。</summary>
    public IReadOnlyList<HardwareFact> SpiFlashFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>SPI 快閃地圖與 BIOS 區雜湊三態事實（WP4）。雜湊＝可讀面，RPE 攔截與全 F 頁如實標注。</summary>
    public IReadOnlyList<HardwareFact> SpiHashFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// SPI 快閃熵圖三態事實：逐 4 KiB 塊的 Shannon 熵、依 FREG 區域切分的內容組成。
    /// 只描述位元組分布（哪裡像壓縮／加密、哪裡是空白），<b>不判斷好壞或是否原廠</b>；
    /// PRx 讀保護攔截的範圍會被算成抹除區，事實文字如實標注「那是讀不到而非沒內容」。
    /// </summary>
    public IReadOnlyList<HardwareFact> SpiEntropyFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// BIOS 區 vs 參考映像的比對結果（使用者觸發的一次性動作，最多保留最近一次）。
    /// 驅動相依事實重載時清空——資料更新後舊比對失效，不留舊結論冒充現狀。
    /// </summary>
    public IReadOnlyList<HardwareFact> SpiCompareFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>收錄一次比對結果（替換上一次）；重載驅動相依事實會清空。</summary>
    public void AddSpiCompareFact(HardwareFact fact)
    {
        SpiCompareFacts = [fact];
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>以注入的 PCI + MMIO 讀取器載入 SPI 快閃安全事實；測試注入假讀取器，不在這裡觸發核心驅動安裝。</summary>
    public void LoadSpiFlash(IPciConfigReader pci, IMmioReader mmio)
    {
        SpiFlashFacts = SpiFlashService.Collect(pci, mmio, DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>PCIe AER 三態事實（ECAM 基底 + 逐裝置錯誤狀態）。歸類「PCIe」，進快照但不進韌體安全頁。</summary>
    public IReadOnlyList<HardwareFact> PcieAerFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>PCIe 能力鏈深化事實（Vol2 SB-007..014）：legacy／擴充能力、SR-IOV、ACS、L1SS、DPC、VC、AER 完整欄位。</summary>
    public IReadOnlyList<HardwareFact> PciCapabilityFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// PCIe 設定空間的存取方法（U10-PC-0001，第 325 輪）：兩條路徑的可用性與 0:0.0 那一格的一致性。
    /// 由 <see cref="LoadPcieAer"/> 讀入；<see cref="AllFacts"/> 只串接不讀。
    /// </summary>
    public IReadOnlyList<HardwareFact> PcieAccessFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// WHEA 記憶體錯誤節區（U10-WH-0003／WH-0004，第 326 輪）。
    /// </summary>
    /// <remarks>
    /// <b>預設是「沒有記錄可解」，不是「沒有記憶體錯誤」。</b>事件記錄的 data 段是二進位 blob，
    /// 拆它需要一份可核的佈局；本版沒有，所以不自己去拆，而是由
    /// <see cref="LoadWheaMemory"/> 接受呼叫端提供的節區。傳不進來就標 Unknown 並寫明缺什麼。
    /// </remarks>
    public IReadOnlyList<HardwareFact> WheaMemoryFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// xHCI 控制器版本與支援速度（U10-NP-0002，第 327 輪）。
    /// </summary>
    /// <remarks>
    /// <b>能力區要 ring0 的 MMIO</b>。這裡刻意用 <see cref="NotLoadedMmioReader"/>：
    /// 深層存取未載入時，事實就該說「讀不到、缺的是 MMIO」——
    /// 而不是拿一個猜出來的版本號填進去。載入深層存取後由
    /// <see cref="ReloadDriverBackedFacts"/> 那一側換成真實後端。
    /// </remarks>
    public IReadOnlyList<HardwareFact> XhciFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// NVMe Identify 保留區非零掃描（U10-NV-0029，第 329 輪）。
    /// </summary>
    /// <remarks>
    /// <b>與 <c>smart.*</c> 共用同一條 Identify 讀取</b>（<see cref="StorageSmartService"/>）。
    /// 這一輪沒有新增任何裝置查詢：它在既有的 Identify Controller 位元組上多掃八段保留區。
    /// </remarks>
    public IReadOnlyList<HardwareFact> NvmeReservedFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 掃 NVMe Identify 的保留區（第 329 輪）。<paramref name="identify"/> 可注入（測試用）；
    /// 生產路徑走 <see cref="StorageSmartService.TryReadNvmeIdentify"/>——與 SMART 頁同一條讀取。
    /// </summary>
    public void LoadNvmeReserved(Func<int, byte[]?>? identify = null, int disks = 0)
    {
        var read = identify ?? StorageSmartService.TryReadNvmeIdentify;
        int count = disks > 0 ? disks : 8;   // 一般機器不會有 8 顆以上 NVMe；超過的由實測決定要不要調
        var samples = new List<NvmeReservedSample>();
        for (int i = 0; i < count; i++)
        {
            byte[]? data;
            try { data = read(i); }
            catch (Exception ex) { data = null; samples.Add(new NvmeReservedSample($"磁碟 {i}", null, null, UserFacingError.Describe(ex))); continue; }
            if (data is null) continue;   // 不是 NVMe 的索引不算「讀不到」
            var ranges = NvmeReservedScanner.Scan(data);
            string? model = ranges is null ? null : ReadModel(data);
            samples.Add(new NvmeReservedSample($"磁碟 {i}", model, ranges,
                ranges is null ? $"Identify Controller 只有 {data.Length} 位元組（< {NvmeReservedScanner.IdentifyControllerBytes}）" : null));
        }
        NvmeReservedFacts = NvmeReservedFactsService.Collect(samples, DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    private static string? ReadModel(byte[] identify)
    {
        if (identify.Length < 64) return null;
        string raw = System.Text.Encoding.ASCII.GetString(identify, 24, 40).TrimEnd('\0', ' ').Trim();
        return raw.Length == 0 ? null : raw;
    }

    private static IMmioReader NotLoadedMmio => new NotLoadedMmioReader();

    /// <summary>
    /// 載入 WHEA 候選事件與可用的記憶體節區；未注入時使用有完整性狀態的本機 reader。
    /// </summary>
    public void LoadWheaMemory(IReadOnlyList<WheaMemoryRecord>? records = null)
    {
        var lease = BeginWheaMemoryCollection(0, CancellationToken.None);
        CollectWheaMemory(lease, () => records ?? WheaMemoryRecordsReader.ReadForThisMachine());
    }

    internal sealed class WheaMemoryPublicationLease(long generation, int budgetMilliseconds,
        CancellationToken cancellationToken)
    {
        internal long Generation { get; } = generation;
        internal long Started { get; } = System.Diagnostics.Stopwatch.GetTimestamp();
        internal int BudgetMilliseconds { get; } = budgetMilliseconds;
        internal CancellationToken CancellationToken { get; } = cancellationToken;
        internal bool Finished { get; set; }
    }

    private readonly object _wheaMemoryPublicationLock = new();
    private long _wheaMemoryGeneration;

    internal WheaMemoryPublicationLease BeginWheaMemoryCollection(int budgetMilliseconds,
        CancellationToken cancellationToken)
    {
        if (budgetMilliseconds < 0) throw new ArgumentOutOfRangeException(nameof(budgetMilliseconds));
        lock (_wheaMemoryPublicationLock)
            return new(++_wheaMemoryGeneration, budgetMilliseconds, cancellationToken);
    }

    internal bool CollectWheaMemory(WheaMemoryPublicationLease lease,
        Func<IReadOnlyList<WheaMemoryRecord>> readRecords)
    {
        ArgumentNullException.ThrowIfNull(readRecords);
        IReadOnlyList<HardwareFact> result;
        bool sourceSucceeded = true;
        try
        {
            lease.CancellationToken.ThrowIfCancellationRequested();
            var records = readRecords();
            result = Array.AsReadOnly(WheaErrorFactsService.Collect(records, DateTimeOffset.UtcNow).ToArray());
        }
        catch (OperationCanceledException) when (lease.CancellationToken.IsCancellationRequested)
        {
            RevokeWheaMemoryCollection(lease, timedOut: false);
            throw;
        }
        catch (Exception error)
        {
            sourceSucceeded = false;
            result = WheaMemoryFailure("共用 WHEA 節區來源讀取／投影失敗（" + error.GetType().Name + "）");
        }
        bool published = false;
        bool succeeded = false;
        lock (_wheaMemoryPublicationLock)
        {
            if (lease.Generation == _wheaMemoryGeneration && !lease.Finished)
            {
                lease.Finished = true;
                if (!lease.CancellationToken.IsCancellationRequested)
                {
                    // Decide deadline and publication under the SAME gate as timeout revocation.
                    bool expired = lease.BudgetMilliseconds > 0 &&
                        System.Diagnostics.Stopwatch.GetElapsedTime(lease.Started).TotalMilliseconds >= lease.BudgetMilliseconds;
                    WheaMemoryFacts = expired ? WheaMemoryFailure("共用 WHEA 節區收集逾時；本次發布權已撤銷，背景來源仍自行完成與清理") : result;
                    published = true;
                    succeeded = !expired && sourceSucceeded;
                }
            }
        }
        if (published) NotifyWheaMemoryChanged();
        lease.CancellationToken.ThrowIfCancellationRequested();
        return succeeded;
    }

    internal void RevokeWheaMemoryCollection(WheaMemoryPublicationLease lease, bool timedOut)
    {
        bool published = false;
        lock (_wheaMemoryPublicationLock)
        {
            if (lease.Generation == _wheaMemoryGeneration && !lease.Finished)
            {
                lease.Finished = true;
                if (timedOut && !lease.CancellationToken.IsCancellationRequested)
                {
                    WheaMemoryFacts = WheaMemoryFailure("共用 WHEA 節區收集逾時；本次發布權已撤銷，背景來源仍自行完成與清理");
                    published = true;
                }
            }
        }
        if (published) NotifyWheaMemoryChanged();
    }

    private static IReadOnlyList<HardwareFact> WheaMemoryFailure(string reason) =>
        Array.AsReadOnly(new[]
        {
            new HardwareFact(WheaMemoryFactsService.SummaryKey, WheaMemoryFactsService.Category,
                "共用 WHEA 節區收集失敗", "", "筆", "共用 WHEA 節區收集發布閘門",
                FactTrustLevel.Unknown, false, DateTimeOffset.UtcNow, null, FactAvailability.ReadError, reason)
        });

    private void NotifyWheaMemoryChanged()
    {
        OnPropertyChanged(nameof(WheaMemoryFacts));
        OnPropertyChanged(nameof(AllFacts));
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    private QueryResultCache? _queryCache;

    private DeepAccessService? _deepAccess;

    /// <summary>深層核心存取豁免開關（產生 CA、裝/移信任、載/卸 XsRegProbe）。延遲建立：不點不碰真實系統。</summary>
    public DeepAccessService DeepAccess => _deepAccess ??= new DeepAccessService();

    /// <summary>以注入的 MMIO 讀取器與 ACPI 來源載入 PCIe AER 事實；讀不到由 EcamAerService 標三態。</summary>
    public void LoadPcieAer(IMmioReader mmio, IAcpiTableSource acpi)
    {
        PcieAerFacts = EcamAerService.Collect(mmio, acpi, DateTimeOffset.UtcNow);
        PciCapabilityFacts = PciCapabilityFactsService.Collect(mmio, acpi, DateTimeOffset.UtcNow);
        // 第 325 輪（PC-0001）：「這台機器的設定空間經哪個 API 讀」——用既有的舊式 reader
        // 與同一份 ECAM 來源各讀一格 0:0.0 並比對。沒有新增後端，只是把兩條路徑並列。
        PcieAccessFacts = PcieConfigAccessFactsService.Collect(
            new WinRing0PciConfigReader(), mmio, acpi,
            PcieConfigAccessFactsService.Probe(new WinRing0PciConfigReader(), mmio, acpi),
            DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>MCHBAR 三態事實（基底＋暫存器可用性）。歸類「記憶體控制器」，進快照不進韌體安全頁。</summary>
    public IReadOnlyList<HardwareFact> MchbarFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>以注入的 PCI＋MMIO 讀取器載入 MCHBAR 事實；暫存器解讀刻意未實作（誠實界線見 MchbarService）。</summary>
    public void LoadMchbar(IPciConfigReader pci, IMmioReader mmio)
    {
        MchbarFacts = MchbarService.Collect(pci, mmio, DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>Platform 安全 MSR 三態事實（IA32_FEATURE_CONTROL／IA32_DEBUG_INTERFACE）。WinRing0 今天就讀得到。</summary>
    public IReadOnlyList<HardwareFact> PlatformSecurityFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>以注入的 MSR 讀取器載入平台安全事實；讀不到由 PlatformSecurityMsrService 標三態。</summary>
    public void LoadPlatformSecurity(IKernelMsrReader reader)
    {
        PlatformSecurityFacts = PlatformSecurityMsrService.Collect(reader, DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>後端與環境三態事實（誰在服務 MSR/MMIO、HVCI/Secure Boot/testsigning、環境矩陣裁決）。usermode 探測＋讀取器來源標示。</summary>
    public IReadOnlyList<HardwareFact> BackendFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>CPU 韌體身分三態事實（微碼修訂版雙來源＋TjMax）。供交叉對帳的輸入。</summary>
    public IReadOnlyList<HardwareFact> CpuFirmwareFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>交叉對帳結果（WP5 矛盾矩陣）：每條規則一列，一致／矛盾／無法驗證都如實成列。</summary>
    public IReadOnlyList<HardwareFact> ReconcileFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 韌體風險陳述（ULTIMATE-1000 階段二 P2-099～P2-102、P2-104）：構成、等級、缺口、基線、報告。
    /// <b>輸入是同一輪的對帳結果與事實</b>——本服務不新增任何讀取路徑。
    /// </summary>
    public IReadOnlyList<HardwareFact> FirmwareRiskFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>韌體變更報告（P2-103）：由「時間膠囊比較」產生，所以平時是空的（不是「沒有差異」）。</summary>
    public IReadOnlyList<HardwareFact> FirmwareRiskDeltaFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>交叉對帳判決卡（韌體安全頁頂部）：每條規則的判定徽章＋原因——判決要看得見，不埋在清單裡。</summary>
    public IReadOnlyList<ReconcileVerdictRow> ReconcileVerdicts { get => GetPublishedList<ReconcileVerdictRow>(); private set => SetPublishedList(value); }

    /// <summary>判決摘要：一致／矛盾／無法驗證的計數。</summary>
    public string ReconcileSummary { get; private set; } = "尚未擷取。";

    /// <summary>I/O 埠唯讀事實（POST 代碼等，WP1／A38）。由注入的 IIoPortAccess 載入。</summary>
    public IReadOnlyList<HardwareFact> IoPortFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>CMOS/RTC 唯讀三態事實（VRT、RTC 時鐘、PC-AT 校驗和；WP6）。廠商設定區刻意不解碼。</summary>
    public IReadOnlyList<HardwareFact> CmosFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>SMBus 唯讀事實（TSOD 溫度感測器掃描；WP2）。空位址不列，逐顆三態。</summary>
    public IReadOnlyList<HardwareFact> SmbusFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>UEFI 開機設定三態事實（SecureBoot/SetupMode/AuditMode/DeployedMode/BootOrder；WP6）。Secure Boot 的第二個獨立來源。</summary>
    public IReadOnlyList<HardwareFact> UefiFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>Super I/O 探測三態事實（0x2E/0x4E 晶片 ID；WP31）。設定模式必以 finally 退出。</summary>
    public IReadOnlyList<HardwareFact> SuperIoFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>SuperIO HWM 感測器三態事實（WP17：風扇／溫度／電壓；驅動相依）。</summary>
    public IReadOnlyList<HardwareFact> HwmFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>PMU 能力與唯讀觀察三態事實（WP27 第一階段：編程路徑未實作）。</summary>
    public IReadOnlyList<HardwareFact> PmuFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>Uncore 頻率 MSR 事實（平台白名單制；與效能天花板頁同一對 MSR，這裡進快照／CLI／覆蓋申報）。</summary>
    public IReadOnlyList<HardwareFact> UncorePmuFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>記憶體加密（TME/SGX）與 C-state 駐留三態事實（處理器深化；驅動相依）。</summary>
    public IReadOnlyList<HardwareFact> MemoryEncryptionFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>AMD 安全事實（SME/SEV/SNP/PSP）；非 AMD 平台整組 NotApplicable（R5）。</summary>
    public IReadOnlyList<HardwareFact> AmdSecurityFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>PMBus 電源軌（R7）；無 PMBus 裝置時整組 NotApplicable。</summary>
    public IReadOnlyList<HardwareFact> PsuPmbusFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>UEFI 安全開機簽章資料庫（db/dbx/KEK/PK）與 Boot 條目（R2；需提權）。</summary>
    public IReadOnlyList<HardwareFact> UefiSignatureFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>U10-FW-0005（第 269 輪）：dbt／dbr 兩個同命名空間簽章資料庫的計數與逐條清單。</summary>
    public IReadOnlyList<HardwareFact> UefiDbtDbrFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public IReadOnlyList<HardwareFact> CStateFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>WP22 記憶體壓力探測的危險聲明（UI 紅字呈現；探測本身需明確同意才執行）。</summary>
    public string RowhammerDangerText => RowhammerProbeService.DangerNotice;

    /// <summary>WP27 PMU 編程驗證的多輪測試聲明（UI 紅字呈現）。</summary>
    public string PmuProgrammingNotice => PmuProgrammingService.FormatNotice;

    /// <summary>Bus 0 裝置盤點三態事實（WP30 知識層：PCI-SIG 類別碼→角色）。</summary>
    public IReadOnlyList<HardwareFact> PciInventoryFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>TPM 2.0 量測開機鏈三態事實（WP14：PCR 0–7 SHA-256＋TCG log 摘要）。usermode 經 Windows TBS。</summary>
    public IReadOnlyList<HardwareFact> TpmFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>U10-OS-0061（第 269 輪）：TBS 視圖 × Win32_Tpm WMI 視圖的對照陳述。</summary>
    public IReadOnlyList<HardwareFact> TpmViewCrossFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>平台拓撲與攻擊面聲明（NUMA 拓撲＋Rowhammer 未施測聲明；usermode）。</summary>
    public IReadOnlyList<HardwareFact> PlatformFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>系統與軟體層三態事實（WP15：Windows Update 歷史／服務／排程工作／事件記錄／安全政策；usermode）。</summary>
    public IReadOnlyList<HardwareFact> SoftwareFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>載入系統與軟體層事實（usermode；讀不到由各服務標三態）。COM/WMI 查詢可能數秒，呼叫端自行放背景。</summary>
    public void LoadSoftwareFacts()
    {
        var at = DateTimeOffset.UtcNow;
        SoftwareFacts = WindowsUpdateHistoryService.Collect(at)
            // UF-002 重試鏈：與 wu.history.* 共用同一份歷史，但換一個聚合視角——
            // 「同一個 KB 失敗七次」與「七個 KB 各失敗一次」在 wu.history.failed 上長得一樣。
            .Concat(UpdateRetryFactsService.Collect(at, WindowsUpdateHistoryService.FetchCom()))
            .Concat(ServiceInventoryService.Collect(at))
            .Concat(EventLogSummaryService.Collect(at))
            .Concat(AuditPolicyService.Collect(at))
            .Concat(OptionalFeatureService.Collect(at))
            .Concat(KernelModuleService.Collect(at))
            .Concat(ByovdCompareService.Collect(at, null, () => KernelModuleService.FetchLoadedModules() ?? []))
            .Concat(SecurityAuditFactsService.CollectDefenderExclusions(at))
            .Concat(SecurityAuditFactsService.CollectLogClearEvents(at))
            .Concat(SecurityAuditFactsService.CollectForeignRootCerts(at))
            .Concat(SecurityAuditFactsService.CollectUsbstor(at))
            .Concat(NicHealthFactsService.Collect(at))
            .Concat(NicHealthFactsService.CollectMacVendors(at))
            // U10-OS-0040（第 271 輪）：Win32_NetworkAdapterConfiguration 上既有服務沒拿的欄位
            //（MAC/IP/閘道/DNS 查重不取，守門釘住查詢字面）。
            .Concat(NetWmiGapFactsService.Collect(at))
            // U10-SE-0061（第 271 輪）：登入×裝置插入時間窗交集——只出次數與存在性，
            // 不輸出帳號名/SID/時間點原值（敏感度界線寫在服務與測試）。
            .Concat([LogonHardwareCorrelationFactsService.Collect(at)])
            // U10-OS-0025/0033/0038 合併（第 271 輪）：已查詢 WMI 類別的未用欄位盤點（純 Derived）。
            .Concat(WmiFieldInventoryService.Collect(at))
            .Concat(SmartFailingNowFactsService.Collect(at))
            .Concat(ChassisFactsService.Collect(at))
            .Concat(HpaFactsService.Collect(at))
            .Concat(GpuTdrFactsService.Collect(at))
            .Concat(LevelZeroFactsService.Collect(at))
            .Concat(AmdAdlFactsService.Collect(at))
            .Concat(UpsFactsService.Collect(at))
            .Concat(DebugConfigService.Collect(at))
            .ToList();
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>
    /// 虛擬化平台三態事實：把「元件裝了」「服務在跑」「虛擬層載入了」分開陳列。
    /// 一般工具把這三件事壓成一句「Hyper-V：已啟用／停用」，於是「裝了但沒開」
    /// （不會有 VM 能跑，但服務與攻擊面開著）永遠被講錯。
    /// </summary>
    public IReadOnlyList<HardwareFact> VirtualizationFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>U10-SE-0003（第 270 輪）：VBS/HVCI 狀態與未啟用原因面（Win32_DeviceGuard）。</summary>
    public IReadOnlyList<HardwareFact> VbsStateFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>U10-SE-0005（第 319 輪）：Credential Guard 狀態鏈（設定面→政策面→執行面→硬體面）。</summary>
    public IReadOnlyList<HardwareFact> CredentialGuardFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>U10-SE-0004（第 320 輪）：VBS 安全服務的逐服務設定／執行對照。</summary>
    public IReadOnlyList<HardwareFact> VbsServiceFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 顯示器組成事實（真實螢幕 vs 軟體虛擬螢幕 vs 作業系統預設物件）。
    /// 與 <see cref="DisplayAdapterFactsService"/>（轉接器）分開：這裡看的是「接了什麼螢幕」。
    /// </summary>
    public IReadOnlyList<HardwareFact> MonitorFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>以注入的樣本載入顯示器事實；測試注入假清單。</summary>
    public void LoadMonitors(Func<IReadOnlyList<MonitorSample>>? probe = null, DateTimeOffset? at = null)
    {
        MonitorFacts = MonitorFactsService.Collect(at ?? DateTimeOffset.UtcNow, probe);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
        OnPropertyChanged(nameof(MonitorSummary));
        OnPropertyChanged(nameof(AssetHeadline));
        OnPropertyChanged(nameof(AssetEvidence));
        OnPropertyChanged(nameof(RoleHeadline));
        OnPropertyChanged(nameof(RoleEvidence));
    }

    /// <summary>識別與資產事實（SMBIOS 識別欄位＋韌體未填標注）。</summary>
    public IReadOnlyList<HardwareFact> AssetFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>已安裝角色與功能事實。</summary>
    public IReadOnlyList<HardwareFact> RoleFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>識別與資產卡片的一行結論。</summary>
    public string AssetHeadline =>
        AssetFacts.FirstOrDefault(f => f.Key == "asset.identify")?.Value ?? "尚未讀取。";

    /// <summary>識別與資產卡片的依據列。</summary>
    public string AssetEvidence =>
        AssetFacts.FirstOrDefault(f => f.Key == "asset.identify.evidence")?.Value ?? "";

    /// <summary>已安裝角色卡片的一行結論。</summary>
    public string RoleHeadline =>
        RoleFacts.FirstOrDefault(f => f.Key == "role.surface")?.Value ?? "尚未讀取。";

    /// <summary>已安裝角色卡片的依據列。</summary>
    public string RoleEvidence =>
        RoleFacts.FirstOrDefault(f => f.Key == "role.surface.evidence")?.Value ?? "";

    /// <summary>顯示器組成的一行摘要。</summary>
    public string MonitorSummary =>
        MonitorFacts.FirstOrDefault(f => f.Key == "monitor.summary")?.Value ?? "尚未讀取。";

    /// <summary>以注入的探測載入虛擬化事實；測試注入假狀態。</summary>
    public void LoadVirtualization(Func<VirtualizationState>? probe = null, DateTimeOffset? at = null)
    {
        VirtualizationFacts = VirtualizationFactsService.Collect(at ?? DateTimeOffset.UtcNow, probe);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
        OnPropertyChanged(nameof(VirtualizationHeadline));
        OnPropertyChanged(nameof(VirtualizationEvidence));
    }

    /// <summary>虛擬化卡片的一行結論；尚未載入時如實說尚未讀取。</summary>
    public string VirtualizationHeadline =>
        VirtualizationFacts.FirstOrDefault(f => f.Key == "virt.judge")?.Value ?? "尚未讀取。";

    /// <summary>虛擬化卡片的依據列：哪些欄位讀到什麼值。</summary>
    public string VirtualizationEvidence =>
        VirtualizationFacts.FirstOrDefault(f => f.Key == "virt.msr") is { } msr
            ? $"MSR／TSC 讀值：{msr.Value}。來源：CPUID leaf 1 ECX bit 31、選用功能與服務狀態，全部唯讀。"
            : "";

    /// <summary>載入平台拓撲與攻擊面事實（usermode；讀不到由各服務標三態）。</summary>
    public void LoadPlatformFacts()
    {
        var at = DateTimeOffset.UtcNow;
        // 監控規劃（plan.cctv.*）：只在存過檔時產鍵；讀檔失敗＝沒有存檔，不影響其他事實。
        SurveillancePlanFacts = SurveillancePlanningFactsService.Collect(at);
        MonitorFacts = MonitorFactsService.Collect(at);
        AssetFacts = AssetFactsService.Collect(at);
        SmbiosDeepFacts = SmbiosDeepFactsService.Collect(at);
        // ULTIMATE-1000 階段二 P2-020：SMBIOS Type 4（處理器）與 Type 7（快取）。
        // 與上面那份同一次讀取——Type 4 的「核心數／執行緒數」是要跟 CPUID 與 OS
        // 三方並列的事實，而三個來源各自重讀一次表只會多出「讀到的不一樣」的可能。
        SmbiosProcessorFacts = SmbiosProcessorFactsService.Collect(at);
        // ULTIMATE-1000 階段二 P2-019／P2-025：Type 0–3 辨識資訊與 Type 32 開機資訊。
        // P2-029：Type 43 TPM 裝置——**這是「問韌體」，與 tpm.* 的「問 TPM 本身」
        // 是兩個獨立來源**，所以授權頁與安全頁的 TPM 陳述有兩個端點可以對帳。
        SmbiosIdentityFacts = SmbiosIdentityFactsService.Collect(at);
        SmbiosTpmFacts = SmbiosTpmFactsService.Collect(at);
        // ULTIMATE-1000 階段二 P2-030／P2-031：結構長度政策與邊界檢查（橫向走訪整張表）。
        // P2-026／P2-027：Type 39 電源供應器與 Type 41 內建裝置。
        SmbiosStructureFacts = SmbiosStructureFactsService.Collect(at);
        SmbiosPowerFacts = SmbiosPowerFactsService.Collect(at);
        // ULTIMATE-1000 階段二 P2-024：SMBIOS Type 19 記憶體映射逐段。
        // **它不重新發明讀表**——走同一條 SmbiosService 通路（韌體宣告優先，與 mem.* 的 OS 視圖分開陳述）。
        SmbiosMemoryMapFacts = SmbiosMemoryMapFactsService.Collect(at);
        // U10-MM-0052（第 270 輪）：MMIO 洞盤點——來源是 RESOURCEMAP 開機記憶體映射
        //（E820 的 Windows 對應物），與 sb.memmap.*（Type 19 韌體自述）並列不互判。
        MemMmioFacts = MemMmioFactsService.Collect(at);
        // U10-SB-0161（第 270 輪）：SMBIOS Type 45（韌體清單，3.5+）解碼與 pdev 對照。
        SmbiosType45Facts = SmbiosType45FactsService.Collect(at);
        // ULTIMATE-1000 階段二 P2-094：熱管理可讀項盤點（韌體自述／OS 熱區／EC 三條口徑分開講）。
        // **它回答「哪些讀得到」，不是「溫度幾度」**；EC 那一條如實寫「本專案沒有那條路」。
        ThermalReachFacts = ThermalReachFactsService.Collect(at);
        // ULTIMATE-1000 階段二 P2-033：SMBIOS 陳述對作業系統視圖的逐欄位對照。
        // 這是前面每一項「多來源並列」的收束點——**一致／不一致／無從對照**三分，
        // 而第三種不算進第二種（把「一邊沒有值」算成不一致會製造假的落差）。
        SmbiosCrossFacts = SmbiosCrossFactsService.Collect(at, SmbiosCrossFactsService.ReadOsView());
        // ULTIMATE-1000 階段二 P2-040／P2-041：開機模式與韌體版本。
        // **「目前用哪一個」與「支援哪一個」是不同問題**——本服務只回答前者。
        var fwModeInputs = FirmwareModeFactsService.Read();
        FirmwareModeFacts = FirmwareModeFactsService.Collect(at, fwModeInputs);
        // ULTIMATE-1000 階段二 P2-082／P2-089／P2-090：EFI 變數面三把鍵。
        // **結論是「平台不提供」**（Windows 沒有列舉 EFI 變數的公開 API）——
        // 韌體型別沿用上面那次讀取的結果，不為了這三把再讀一次 WMI。
        FirmwareVariableSurfaceFacts = FirmwareVariableSurfaceFactsService.Collect(at, fwModeInputs.FirmwareType);
        // ULTIMATE-1000 階段二 P2-042：開機順序（UEFI 變數）。
        // **變數裡的順序不等於實際的開機結果**——本服務只陳述變數寫了什麼。
        UefiBootOrderFacts = UefiBootOrderFactsService.Collect(at);
        // ULTIMATE-1000 階段二 P2-045：快速開機與休眠狀態。
        // 規格把它歸類為「影響量測可信度的狀態」——**不是一般設定**：
        // 有快速開機時，「冷啟動」量測量到的不是它說的那件事。
        BootFastStartupFacts = BootFastStartupFactsService.Collect(at, BootFastStartupFactsService.Read());
        // ULTIMATE-1000 階段二 P2-046：韌體設定可讀項盤點。
        // **「讀不到」與「沒有這個值」在使用者眼裡長得一樣——都是空的**；
        // 這一項把「這條路現在通不通」變成可以查的事實。
        FirmwareSettingsReachFacts = FirmwareSettingsReachFactsService.Collect(at);
        // ULTIMATE-1000 階段二 P2-049：微碼版本雙來源對帳。
        // MSR 是「現在生效的」、登錄檔是「OS 載入時拿到的」——**兩者不同不必然是錯的**。
        MicrocodeVersionFacts = MicrocodeVersionFactsService.Collect(at, MicrocodeVersionFactsService.Read());
        // ULTIMATE-1000 階段二 P2-051：選項 ROM 盤點。
        // **使用者模式看不到選項 ROM 的內容**，所以這裡只列「哪些裝置自述有 ROM BAR」
        // ——真實列舉如實回空，不假裝列舉過。
        OptionRomFacts = OptionRomFactsService.Collect(at);
        // ULTIMATE-1000 階段二 P2-095：電池與 EC 充放狀態。
        // **它不新增讀取路徑**——用既有的 <see cref="BatteryService"/>（WMI Win32_Battery）結果，
        // 而「讀取本身失敗」與「這台機器沒有電池」在事實層是兩個不同的斷言。
        // （它與 pw.battery.summary 的區隔寫在服務檔的類別註解，不在理由欄——見 HardwareFact 的不變式。）
        BatteryStateFacts = BatteryStateFactsService.Collect(at, new BatteryService().Read());
        // ULTIMATE-1000 階段二 P2-096：周邊韌體版本盤點。
        // **它不是「版本是否最新」的判斷**——那是 P2-097、需要知識包比對；
        // 這裡只陳述裝置自述的版本，並把網卡那半邊的缺源寫進同一條事實。
        PeripheralFirmwareFacts = PeripheralFirmwareFactsService.Collect(at);
        // ULTIMATE-1000 階段二 P2-098：周邊韌體「可更新性」宣告。
        // **它沿用 P2-096 的同一次列舉**（不重查 Win32_DiskDrive），
        // 再依匯流排通道各讀一件事：NVMe 讀韌體槽紀錄頁 ＋ Identify Controller、ATA 家族讀 IDENTIFY DEVICE。
        // 交接文件把來源寫成「NVMe Firmware Slot Information、ATA IDENTIFY word 69」——
        // NVMe 那半正確，ATA 那半也正確（word 69 bit8 與 word 83 bit0 就是 DOWNLOAD MICROCODE 支援）；
        // 我一度依 Linux ata.h 的使用情形判成「缺源」，那是錯的，更正與教訓寫在 GATE-LOG-266。
        FirmwareUpdatableFacts = FirmwareUpdatableFactsService.Collect(at);
        // U10-FW-0104（第 270 輪）：全裝置韌體版本盤點（存在面；與 version 的版本字串面、
        // surface 的可更新性彙整三分）——沿用同一份 ReadInventory，不重查 Win32_DiskDrive。
        PeripheralFirmwareInventoryFacts = PeripheralFirmwareInventoryFactsService.Collect(at);
        // ULTIMATE-1000 階段二 P2-105：階段二規格矩陣對實作的對帳申報。
        // **數字是建置時常數，不是執行期讀文件**——發佈版身邊沒有 docs/，
        // 讀不到回 0 會被讀成「全部完成」，那比不報更糟。由 FirmwareDocReconcileTests 守住。
        FirmwareDocReconcileFacts = FirmwareDocReconcileFactsService.Collect(at);
        PpttFacts = PpttFactsService.Collect(new Win32AcpiTableSource(), at, Environment.ProcessorCount);
        ServerModeFacts = ServerModeFactsService.Collect(at);
        RoleFacts = RoleSurfaceFactsService.Collect(at);
        PlatformFacts = NumaTopologyService.Collect(at)
            .Append(MemoryAttackSurfaceService.Collect(at))
            .Concat(OobFactsService.Collect(at))
            .Concat(VirtualizationFactsService.Collect(at))
            .Concat(NicLinkFactsService.Collect(at))
            .Concat(DisplayAdapterFactsService.Collect(at))
            .Concat(MonitorFacts)
            .Concat(AudioLatencyFactsService.Collect(at))
            .Concat(AssetFacts)
            .Concat(SmbiosDeepFacts)
            .Concat(SmbiosProcessorFacts)
            .Concat(SmbiosIdentityFacts)
            .Concat(SmbiosTpmFacts)
            .Concat(SmbiosStructureFacts)
            .Concat(SmbiosPowerFacts)
            .Concat(SmbiosMemoryMapFacts)
            .Concat(MemMmioFacts)
            .Concat(SmbiosType45Facts)
            .Concat(ThermalReachFacts)
            .Concat(SmbiosCrossFacts)
            .Concat(FirmwareModeFacts)
            .Concat(FirmwareVariableSurfaceFacts)
            .Concat(UefiBootOrderFacts)
            .Concat(BootFastStartupFacts)
            .Concat(FirmwareSettingsReachFacts)
            .Concat(MicrocodeVersionFacts)
            .Concat(OptionRomFacts)
            .Concat(BatteryStateFacts)
            .Concat(PeripheralFirmwareFacts)
            .Concat(FirmwareDocReconcileFacts)
            .Concat(FirmwareUpdatableFacts)
            .Concat(PeripheralFirmwareInventoryFacts)
            .Concat(PpttFacts)
            .Concat(ServerModeFacts)
            .Concat(RoleFacts)
            .Concat(TimeSyncFactsService.Collect(at, new Win32AcpiTableSource()))
            .Concat(CxlFactsService.Collect(at, new Win32AcpiTableSource()))
            .Concat(UsbTopologyService.Collect(at))
            .Concat(WmiSupplementFactsService.Collect(at))
            .Concat(MonitorConnectionService.Collect(at))
            .Concat(CameraFactsService.Collect(at))
            .Concat(EnterpriseStorageFactsService.Collect(at))
            .Concat(TopologyDeepenFactsService.CollectCpuTopology(at))
            .Concat(TopologyDeepenFactsService.CollectNumaDistance(at, new Win32AcpiTableSource()))
            .ToList();
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>原始暫存器區（P4）：重載驅動相依事實時一併收集，讀不到的區三態。存檔是使用者主動行為（raw 不匿名化）。</summary>
    public IReadOnlyList<RawRegisterRegion> RawRegions { get => GetPublishedList<RawRegisterRegion>(); private set => SetPublishedList(value); }

    public ObservableCollection<EvidenceRawChangeRow> RawChanges { get; } = [];

    private string _rawStatus = "尚未擷取。原始快照收錄 PCI 安全暫存器、平台安全 MSR、ACPI 表整表、SPIBAR 與 MCHBAR 的原始位元組；隨驅動相依事實一起收集。";
    public string RawStatus { get => _rawStatus; private set => SetProperty(ref _rawStatus, value); }

    private string _rawSummary = "—";
    public string RawSummary { get => _rawSummary; private set => SetProperty(ref _rawSummary, value); }

    /// <summary>
    /// 事實重載（深層存取啟用後免重啟翻真值）：五組驅動相依事實整批「替換」——每組各自重新 Collect 後整組指派，
    /// 不附加不累積；ACPI 表清單不在內（usermode 來源、另由 LoadAcpi 管理）。啟用深層存取後以新鮮的驅動後端
    /// 呼叫即可把三態翻成真值；停用後以不可用後端呼叫則如實回到三態，不留舊值冒充。
    /// </summary>
    public void ReloadDriverBackedFacts(IPciConfigReader pci, IKernelMsrReader msr, IMmioReader mmio,
        IAcpiTableSource acpi, IIoPortAccess io, ISmbusIo? smbusIo = null)
    {
        var at = DateTimeOffset.UtcNow;
        ChipsetFacts = ChipsetSecurityService.Collect(pci, at);
        PlatformSecurityFacts = PlatformSecurityMsrService.Collect(msr, at);
        SpiFlashFacts = SpiFlashService.Collect(pci, mmio, at);
        SpiHashFacts = SpiFlashHashService.Collect(pci, mmio, at);
        SpiEntropyFacts = SpiEntropyService.Collect(pci, mmio, at);
        SpiEntropyRegionsCache = SpiEntropyService.DescribeRegions(pci, mmio);
        FitFacts = SpiFitFactsService.Collect(pci, mmio, at);
        UefiFvFacts = UefiFvFactsService.Collect(pci, mmio, at);
        UefiFvRegionsCache = UefiFvFactsService.DescribeRows(pci, mmio);
        SpiCompareFacts = []; // 資料更新後舊比對失效，如實清空
        FirmwareRiskDeltaFacts = []; // 同上：韌體變更報告也是「相對於某一次比較」的東西，資料更新後不該留著
        MchbarFacts = MchbarService.Collect(pci, mmio, at);
        PcieAerFacts = EcamAerService.Collect(mmio, acpi, at);
        PciCapabilityFacts = PciCapabilityFactsService.Collect(mmio, acpi, at);
        BackendFacts = BackendEnvironmentService.Collect(msr, mmio, at);
        CpuFirmwareFacts = CpuFirmwareFactsService.Collect(msr, at);
        PmuFacts = PmuCapabilityFactsService.Collect(at, msr: msr);
        UncorePmuFacts = UncorePmuService.Collect(msr, at);
        MemoryEncryptionFacts = MemoryEncryptionFactsService.Collect(at, msr: msr);
        AmdSecurityFacts = AmdSecurityFactsService.Collect(at, msr: msr, pci: pci);
        PsuPmbusFacts = PsuPmbusFactsService.CollectWithLock(smbusIo, pci.ReadDword, at);
        CStateFacts = CStateResidencyFactsService.Collect(at, msr);
        IoPortFacts = IoPortFactsService.Collect(io, at);
        CmosFacts = CmosService.Collect(io, at);
        SmbusFacts = TsodSurveyor.CollectWithLock(smbusIo, pci.ReadDword, at);
        UefiFacts = UefiBootFactsService.Collect(at);
        // UEFI 簽章資料庫（db/dbx/KEK/PK）與 Boot 條目（需提權；讀不到三態）。
        // **同一趟把富讀取交出來**，讓 ev.var.attrs（P2-083）用的就是這一批讀取——
        // 同一輪的兩份事實若各自讀一次同樣的變數，就有兩個答案的可能，而那種不一致
        // 在畫面上看起來像硬體在變。
        UefiSignatureFacts = UefiSignatureFactsService.CollectWithReads(at, out var efiVariableReads);
        EfiVariableFacts = EfiVariableFactsService.Collect(at, efiVariableReads);
        // U10-FW-0005（第 269 輪）：dbt／dbr 走同一條 FirmwareVariableAccess 通路——
        // 變數不存在（Win32 2）＝NotApplicable（韌體未佈建），與「讀不到」分開陳述。
        UefiDbtDbrFacts = UefiDbtDbrFactsService.Collect(at);
        // P2-061 韌體復原路徑：讀既有的 OsIndicationsSupported 變數（走同一條
        // GetFirmwareEnvironmentVariableEx 通路——UefiSignatureFactsService.ReadFirmwareVar），
        // 加上映像內既有的 FV 清單。
        //
        // **復原區那一半不辨識**，理由寫在服務裡（缺的是一張平台慣例表，不是實作）。
        FirmwareRecoveryFacts = FirmwareRecoveryFactsService.Collect(at,
            new FirmwareRecoveryFactsService.RecoveryInput(
                ReadOsIndications(),
                FirmwareFvGuids()));
        SuperIoFacts = SuperIoProbeService.Collect(io, at);
        HwmFacts = SuperIoHwmFactsService.Collect(io, at);
        PciInventoryFacts = Bus0InventoryService.Collect(pci, at);
        // 類別碼三層解碼（U10-PC-0004，第 317 輪）：與盤點共用同一趟 bus 0 走訪，
        // 只是多讀一格 0x08——不新增第二條特權通路。
        {
            var (classSamples, classReadErrors, classReason) = Bus0InventoryService.ReadClasses(pci);
            PciClassFacts = classReason is null
                ? PciClassFactsService.Collect(classSamples, at, classReadErrors)
                :
                [
                    new HardwareFact(PciClassFactsService.SummaryKey, "PCI 裝置", "類別碼三層解碼", "", "個",
                        "PCI 設定空間 0x08", FactTrustLevel.Unknown, false, at, null,
                        FactAvailability.ReadError, classReason)
                ];
        }
        RawRegions = RawRegisterCollectService.Collect(pci, acpi, msr, mmio, at);
        RawSummary = $"{RawRegions.Count} 區原始位元組・" +
                     $"{RawRegions.Count(r => r.Availability == FactAvailability.Present)} 區可讀・" +
                     $"{RawRegions.Count(r => r.Availability != FactAvailability.Present)} 區三態";
        RawStatus = "原始快照已隨本次擷取更新；按「建立原始快照」存檔，或「與目前差分」比對舊檔。";
        // 對帳規則只評估一次、兩處共用：判決卡（reconcile.*）與韌體風險陳述（P2-099～P2-104）。
        // 兩邊各自評估會是同一份規則、同一份輸入跑兩次——現在只是浪費，將來是漂移。
        var ruleInputs = ReconciliationInputs();
        var ruleRows = FactRelationService.Evaluate(FactRelationRules.All, ruleInputs);
        ReconcileFacts = EvaluateReconciliation(at, ruleRows);
        FirmwareRiskFacts = FirmwareRiskFactsService.Collect(at, ruleRows, ruleInputs);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>把目前的原始暫存器區存成帶 SHA-256 完整性信封的檔案。raw 不匿名化，分享前請自行確認。</summary>
    public async Task SaveRawSnapshotAsync(string path)
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var snapshot = RawRegisterCollectService.Create(AppInfo.Version, RawRegions, DateTimeOffset.UtcNow);
            await Task.Run(() => RawRegisterSnapshotStore.Save(path, snapshot));
            RawSummary = $"{snapshot.Regions.Count} 區原始位元組 ・ SHA-256 完整性信封";
            RawStatus = "原始快照已儲存。內容為原始位元組，不做匿名化——檔案可能含 OEM 原始材料，公開分享前請自行確認。";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException
                                   or NotSupportedException or ArgumentException)
        {
            RawSummary = "儲存失敗";
            RawStatus = ex.Message;
        }
        finally { IsBusy = false; }
    }

    /// <summary>載入原始快照檔：驗完整性信封後只陳述內容，不冒充是目前狀態。</summary>
    public async Task InspectRawSnapshotAsync(string path)
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var snapshot = await Task.Run(() => RawRegisterSnapshotStore.Load(path));
            RawChanges.Clear();
            RawSummary = $"{snapshot.Regions.Count} 區原始位元組 ・ {snapshot.TakenAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}";
            RawStatus = "完整性驗證通過。這是檔案內保存的舊原始位元組，不是目前硬體狀態。";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException
                                   or NotSupportedException or ArgumentException
                                   or System.Text.Json.JsonException)
        {
            RawChanges.Clear();
            RawSummary = "載入失敗";
            RawStatus = ex.Message;
        }
        finally { IsBusy = false; }
    }

    /// <summary>載入舊原始快照並與目前區做逐位元組差分（套揮發遮罩）；兩台機器／無現有區時如實拒比。</summary>
    public async Task CompareRawAsync(string path)
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var old = await Task.Run(() => RawRegisterSnapshotStore.Load(path));
            RawChanges.Clear();
            if (RawRegions.Count == 0)
            {
                RawSummary = "尚無目前可比的原始區";
                RawStatus = "還沒收集過原始區（等驅動相依事實擷取完成），無從差分。";
                return;
            }
            var diff = RawRegisterSnapshotService.Diff(old.Regions, RawRegions);
            int meaningful = 0;
            foreach (var change in diff.Regions.Where(c => c.Kind != RawRegionChangeKind.Unchanged))
            {
                RawChanges.Add(EvidenceRawChangeRow.From(change));
                meaningful++;
            }
            RawSummary = $"變更 {diff.Regions.Count(c => c.Kind == RawRegionChangeKind.Changed)} ・ " +
                         $"狀態改變 {diff.Regions.Count(c => c.Kind == RawRegionChangeKind.AvailabilityChanged)} ・ " +
                         $"新增 {diff.Regions.Count(c => c.Kind == RawRegionChangeKind.Added)} ・ " +
                         $"消失 {diff.Regions.Count(c => c.Kind == RawRegionChangeKind.Removed)}";
            RawStatus = meaningful == 0
                ? "沒有發現差異（揮發位元組已依遮罩略過）。"
                : "發現差異。逐位元組差異本身不等於故障；遮罩位元組（SMI 計數、TSC 等）已略過。";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException
                                   or NotSupportedException or ArgumentException
                                   or System.Text.Json.JsonException)
        {
            RawChanges.Clear();
            RawSummary = "差分失敗";
            RawStatus = ex.Message;
        }
        finally { IsBusy = false; }
    }

    /// <summary>
    /// 對帳規則的輸入事實組：**同一輪已經收集好的事實**，不新增任何讀取路徑
    /// （判決卡與韌體風險陳述共用同一份；見 <see cref="FirmwareRiskFactsService"/> 的類別註解）。
    /// </summary>
    private IReadOnlyList<HardwareFact> ReconciliationInputs()
        => ChipsetFacts.Concat(SpiFlashFacts).Concat(PlatformSecurityFacts).Concat(CpuFirmwareFacts).Concat(PmuFacts).Concat(UncorePmuFacts).Concat(MemoryEncryptionFacts).Concat(AmdSecurityFacts).Concat(CStateFacts)
            .Concat(BackendFacts).Concat(MchbarFacts).Concat(PcieAerFacts).Concat(AcpiFacts).ToList();

    /// <summary>把全部事實組交給對帳引擎逐規則評估；每條規則一列（一致／矛盾／無法驗證都是 Present 的「結論事實」）。</summary>
    /// <remarks>
    /// 規則集與輸入事實由呼叫端算一次傳進來（<c>ruleRows</c>）：韌體風險陳述用的是同一份結果，
    /// 兩處各自評估會是同一件事跑兩次，而且遲早不一致。
    /// </remarks>
    private IReadOnlyList<HardwareFact> EvaluateReconciliation(DateTimeOffset at, IReadOnlyList<FactRelationRow> rows)
    {
        // 判決卡資料（A45/A47 之後最重要的使用者面價值：說得出的判決要看得見，不埋在清單裡）
        ReconcileVerdicts = rows.Select(r => new ReconcileVerdictRow(
            r.RuleName, r.Relation,
            r.Relation switch { FactRelation.Consistent => "一致", FactRelation.Contradicts => "矛盾", _ => "無法驗證" },
            r.Reason,
            r.Relation switch
            {
                FactRelation.Consistent => Severity.Good,
                FactRelation.Contradicts => Severity.Critical,
                _ => Severity.Neutral,
            })).ToList();
        OnPropertyChanged(nameof(ReconcileVerdicts));

        int consistent = rows.Count(r => r.Relation == FactRelation.Consistent);
        int contradicts = rows.Count(r => r.Relation == FactRelation.Contradicts);
        ReconcileSummary = $"一致 {consistent} ・ 矛盾 {contradicts} ・ 無法驗證 {rows.Count - consistent - contradicts}（共 {rows.Count} 條）";
        OnPropertyChanged(nameof(ReconcileSummary));

        return rows
            .Select(r =>
            {
                string verdict = r.Relation switch
                {
                    FactRelation.Consistent => "一致",
                    FactRelation.Contradicts => "矛盾",
                    _ => "無法驗證",
                };
                return new HardwareFact($"reconcile.{r.RuleId}", "交叉對帳", r.RuleName, $"{verdict}：{r.Reason}", "",
                    $"對帳規則 {r.RuleId}", FactTrustLevel.Derived, false, at);
            })
            .ToList();
    }

    /// <summary>熵圖卡片的摘要列（右側小字）：全區平均熵與各類區塊數；讀不到時如實顯示原因。</summary>
    public string SpiEntropySummary
    {
        get
        {
            var f = SpiEntropyFacts.FirstOrDefault(x => x.Key == SpiEntropyService.FactKey);
            if (f is null) return "—";
            if (f.Availability != FactAvailability.Present) return "不可得";
            return f.NumericValue is double v ? $"平均 {v:0.00} bits/byte" : "—";
        }
    }

    /// <summary>熵圖卡片的區域列（逐一列出有配置的 FREG 區域）；無資料時回單列說明原因，不給空清單假裝成功。</summary>
    public IReadOnlyList<EntropyRegionRow> SpiEntropyRegions
    {
        get
        {
            var f = SpiEntropyFacts.FirstOrDefault(x => x.Key == SpiEntropyService.FactKey);
            if (f is null)
                return [new EntropyRegionRow("—", "尚未擷取", "")];
            if (f.Availability != FactAvailability.Present)
                return [new EntropyRegionRow("—", f.UnavailableReason ?? "讀不到，原因未提供", "")];
            if (SpiEntropyRegionsCache.Count > 0) return SpiEntropyRegionsCache;
            return [new EntropyRegionRow("—", f.Value, "")];
        }
    }

    /// <summary>最近一次熵分析的分區明細（服務層分析後填入；無資料時為空清單）。</summary>
    public IReadOnlyList<EntropyRegionRow> SpiEntropyRegionsCache { get => GetPublishedList<EntropyRegionRow>(); private set => SetPublishedList(value); }

    /// <summary>UEFI FV 結構的事實（總數＋逐 FV 摘要）；驅動後端可用時填入。</summary>
    public IReadOnlyList<HardwareFact> UefiFvFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>驅動檔靜態檢視的事實（LoadUsermodeFacts 接線；不載入驅動、不呼叫 IOCTL）。</summary>
    public IReadOnlyList<HardwareFact> DriverInspectionFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>裝置安裝記錄時間線的事實（LoadUsermodeFacts 接線；唯讀解析 setupapi.dev.log）。</summary>
    public IReadOnlyList<HardwareFact> SetupTimelineFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>.etl 內容讀回的事實（LoadUsermodeFacts 接線；TraceEvent 檔案模式唯讀）。</summary>
    public IReadOnlyList<HardwareFact> EtlReadbackFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>ESP 檔案層掃描的事實（LoadUsermodeFacts 接線；唯讀＋dbx 交叉引用）。</summary>
    public IReadOnlyList<HardwareFact> EspScanFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>音訊端點混合格式的事實（LoadUsermodeFacts 接線；MMDevice API 唯讀）。</summary>
    public IReadOnlyList<HardwareFact> AudioEndpointFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>開機計時的事實（LoadUsermodeFacts 接線；事件記錄＋WMI 唯讀，不評級）。</summary>
    public IReadOnlyList<HardwareFact> BootTimingFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>網路卸載狀態的事實（LoadUsermodeFacts 接線；WMI root\StandardCimv2 唯讀）。</summary>
    public IReadOnlyList<HardwareFact> NetOffloadFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>LoadUsermodeFacts 的驅動檢視段：列舉非系統目錄驅動、逐顆讀檔做靜態解析。</summary>
    public void LoadDriverInspection()
    {
        DriverInspectionFacts = DriverInspectionFactsService.Collect(
            DateTimeOffset.UtcNow,
            KernelModuleService.FetchLoadedModules(),
            path => { try { return File.ReadAllBytes(path); } catch { return null; } });
    }

    /// <summary>LoadUsermodeFacts 的裝置安裝時間線段：唯讀解析 setupapi.dev.log。</summary>
    public void LoadSetupTimeline()
    {
        SetupTimelineFacts = SetupApiTimelineService.Collect(DateTimeOffset.UtcNow);
    }

    /// <summary>LoadUsermodeFacts 的 .etl 讀回段：把本專案落地的軌跡讀回內容統計。</summary>
    public void LoadEtlReadback()
    {
        EtlReadbackFacts = EtlReadbackService.Collect(DateTimeOffset.UtcNow);
    }

    /// <summary>ETW 篩選視圖（DL-001）：對已落地的 .etl 套提供者條件，只留符合的事件；
    /// 是既有軌跡的第二種看法，不建立新工作階段、不啟用任何提供者。</summary>
    public IReadOnlyList<HardwareFact> EtwFilterViewFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadEtwFilterView()
    {
        EtwFilterViewFacts = EtwFilterViewService.Collect(DateTimeOffset.UtcNow);
    }

    /// <summary>檔案系統 metadata 微延遲（ST-010）：create／stat／delete 的 p50／p99。
    /// <b>需寫入，因此在同意閘門之後</b>；未注入取樣＝不適用，不是 0 µs。</summary>
    public IReadOnlyList<HardwareFact> FsMetadataLatencyFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadFsMetadataLatency()
    {
        FsMetadataLatencyFacts = FsMetadataLatencyService.Collect(DateTimeOffset.UtcNow);
    }

    /// <summary>幀呈現觀測（GP-003）：呈現鏈路的 liveness 三態與逐行程計數。
    /// 與既有幀時間頁分工——那頁量間隔，本項判呈現鏈路是否成立；未注入取樣＝不適用。</summary>
    public IReadOnlyList<HardwareFact> PresentObservationFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadPresentObservation()
    {
        PresentObservationFacts = PresentObservationFactsService.Collect(DateTimeOffset.UtcNow);
    }

    /// <summary>SRUM 讀回（FS-004）：系統資源使用量資料庫的結構與覆蓋範圍。
    /// <b>只讀骨架不讀內容</b>——不列行程、不列帳號、不列資料量；未注入探針＝不適用。</summary>
    public IReadOnlyList<HardwareFact> SrumReadbackFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadSrumReadback()
    {
        SrumReadbackFacts = SrumReadbackService.Collect(DateTimeOffset.UtcNow);
    }

    /// <summary>Amcache 解碼（FS-002）：軟體安裝紀錄的條目數、版本與發行者分布。
    /// <b>答「裝了什麼」不是「跑了什麼」；不列完整路徑</b>；未注入探針＝不適用。</summary>
    public IReadOnlyList<HardwareFact> AmcacheFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadAmcache()
    {
        AmcacheFacts = AmcacheFactsService.Collect(DateTimeOffset.UtcNow);
    }

    /// <summary>LoadUsermodeFacts 的 ESP 掃描段：列舉 .efi 檔並與 dbx 交叉引用。</summary>
    public void LoadEspScan()
    {
        EspScanFacts = EspScanService.Collect(DateTimeOffset.UtcNow);
    }

    /// <summary>LoadUsermodeFacts 的音訊端點段：列舉作用中端點並報引擎混合格式。</summary>
    public void LoadAudioEndpoints()
    {
        AudioEndpointFacts = AudioEndpointFactsService.Collect(DateTimeOffset.UtcNow);
    }

    /// <summary>LoadUsermodeFacts 的開機計時段：讀事件記錄的開機耗時與最近開機時間。</summary>
    public void LoadBootTiming()
    {
        BootTimingFacts = BootTimingFactsService.Collect(DateTimeOffset.UtcNow);
    }

    /// <summary>LoadUsermodeFacts 的網路卸載段：讀 Windows 實際啟用的卸載狀態。</summary>
    public void LoadNetOffload()
    {
        NetOffloadFacts = NetOffloadFactsService.Collect(DateTimeOffset.UtcNow);
    }

    /// <summary>本地安全審計事實（v2.56，SA 組：IFEO／Winlogon／AppInit／輔助功能／代理）。唯讀登錄檔。</summary>
    public IReadOnlyList<HardwareFact> LocalSecurityAuditFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>LoadUsermodeFacts 的本地安全審計段：五個收集器串接；命中＝風險面非判決。</summary>
    public void LoadLocalSecurityAudit()
    {
        var at = DateTimeOffset.UtcNow;
        LocalSecurityAuditFacts =
        [
            .. LocalSecurityAuditService.CollectIfeo(at),
            .. LocalSecurityAuditService.CollectWinlogon(at),
            .. LocalSecurityAuditService.CollectAppInit(at),
            .. LocalSecurityAuditService.CollectAccessibility(at),
            .. LocalSecurityAuditService.CollectProxy(at),
            .. LocalSecurityAuditService.CollectExposure(at),
            .. LocalSecurityAuditService.CollectWinsockLsp(at),
        ];
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    // ── Vol 2 批次（2026-10-11）：自我完整性／基線學習／CVE 對照／伺服器摘要／情境診斷／SBOM ──

    /// <summary>自我完整性事實（IN-001/002/004/007/010）：四項唯讀；基線記錄需使用者明示（CLI --integrity-baseline）。</summary>
    public IReadOnlyList<HardwareFact> SelfIntegrityFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadSelfIntegrity()
    {
        SelfIntegrityFacts = SelfIntegrityFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>基線學習事實（BL-001/004/007）：吃歷史倉的序列；沒有歷史就由服務標「還沒有資料」，不給空集合。</summary>
    public IReadOnlyList<HardwareFact> BaselineFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadBaselineLearning(HistorySeries? series = null)
        => LoadBaselineLearningFromHistory(() => series ?? HistorySeries.Empty);

    /// <summary>把歷史查詢納入失敗邊界；查詢失敗不得留下前次成功基線。</summary>
    public void LoadBaselineLearningFromHistory(Func<HistorySeries> readHistory,
        CancellationToken cancellationToken = default)
        => LoadBaselineLearningFromHistory(readHistory, DateTimeOffset.UtcNow,
            (at, series) => BaselineLearningService.Collect(at, series),
            at => FleetBaselineFactsService.Collect(FleetSnapshotReader.ReadForThisMachine(), at),
            cancellationToken);

    // Shared orchestration seam: injected tests do not execute EventLog or snapshot file I/O.
    internal void LoadBaselineLearningFromHistory(Func<HistorySeries> readHistory, DateTimeOffset attemptedAt,
        Func<DateTimeOffset, HistorySeries, IReadOnlyList<HardwareFact>> collectBaseline,
        Func<DateTimeOffset, IReadOnlyList<HardwareFact>> collectFleet,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(readHistory);
        ArgumentNullException.ThrowIfNull(collectBaseline);
        ArgumentNullException.ThrowIfNull(collectFleet);
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<HardwareFact> baseline;
        IReadOnlyList<HardwareFact> fleet;
        HardwareFact Failed(string key, string name, string source, Exception error) =>
            new(key, BaselineLearningService.Category, name, "", "", source,
                FactTrustLevel.Unknown, false, attemptedAt, null, FactAvailability.ReadError,
                "本次基線來源讀取／投影失敗（" + error.GetType().Name + "）；未沿用前次結果");
        try
        {
            var series = readHistory() ?? throw new InvalidOperationException("History source returned null");
            cancellationToken.ThrowIfCancellationRequested();
            baseline = Array.AsReadOnly(collectBaseline(attemptedAt, series).ToArray());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            baseline = Array.AsReadOnly(new[]
            {
                Failed(BaselineLearningService.BaselineKey, "自基線", "歷史倉基線收集", error),
                Failed(BaselineLearningService.ScoreKey, "異常評分", "歷史倉基線收集", error),
                Failed(BaselineLearningService.EventsKey, "事件標註", "歷史倉基線收集（本次未完成）", error)
            });
        }
        cancellationToken.ThrowIfCancellationRequested();
        // Fleet uses independent local snapshots, not the history series. Still attempt it if
        // history failed; replace its previous peers on failure instead of retaining stale data.
        try { fleet = Array.AsReadOnly(collectFleet(attemptedAt).ToArray()); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            fleet = Array.AsReadOnly(new[]
            {
                Failed(FleetBaselineFactsService.SummaryKey, "同型號族群基線", "本機快照目錄（唯讀，不上傳）", error)
            });
        }
        cancellationToken.ThrowIfCancellationRequested();
        // This is a final-boundary source replacement, not a multi-source atomic transaction.
        // Preserve successful HardwareFact objects and their original MeasuredAtUtc exactly.
        BaselineFacts = baseline;
        FleetFacts = fleet;
        OnPropertyChanged(nameof(BaselineFacts));
        OnPropertyChanged(nameof(FleetFacts));
        OnPropertyChanged(nameof(AllFacts));
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>
    /// 同型號族群基線（U10-EN-0001，第 328 輪）：本機快照彙總，**不上傳、不跨機傳輸**。
    /// </summary>
    public IReadOnlyList<HardwareFact> FleetFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>作業系統 CVE 離線對照（SE-002）：本版沒出貨條目，如實說「還沒有資料」。</summary>
    public IReadOnlyList<HardwareFact> CveFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadCveOffline()
    {
        CveFacts = CveOfflineFactsService.CollectForThisMachine(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>SMBIOS 表層深化事實（Vol2 SB 域）：Type 0–3／9／17／42／11／39 與 M.2 槽位。</summary>
    public IReadOnlyList<HardwareFact> SmbiosDeepFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// SMBIOS Type 4／7 事實（ULTIMATE-1000 階段二 P2-020）：處理器與快取。
    /// 與 <see cref="SmbiosDeepFacts"/> 同一次讀取；與 CPUID／OS 的差異是三方並列的事實。
    /// </summary>
    public IReadOnlyList<HardwareFact> SmbiosProcessorFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// SMBIOS Type 0–3／32 事實（ULTIMATE-1000 階段二 P2-019／P2-025）：
    /// BIOS／系統／主機板／機箱與上次開機狀態。與 WMI 並列時不同是事實不是錯誤。
    /// </summary>
    public IReadOnlyList<HardwareFact> SmbiosIdentityFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// SMBIOS Type 43 TPM 裝置事實（ULTIMATE-1000 階段二 P2-029）。
    /// <b>這是「問韌體」，與 <c>tpm.*</c> 的「問 TPM 本身」是兩個獨立來源。</b>
    /// </summary>
    public IReadOnlyList<HardwareFact> SmbiosTpmFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// SMBIOS 結構政策事實（ULTIMATE-1000 階段二 P2-030／P2-031）：
    /// 結構長度與邊界。**這是表的自我一致性檢查，不是「表有沒有說謊」。**
    /// </summary>
    public IReadOnlyList<HardwareFact> SmbiosStructureFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// SMBIOS Type 39／41 事實（ULTIMATE-1000 階段二 P2-026／P2-027）：
    /// 電源供應器與內建裝置。功率只報額定，不換算成可用功率。
    /// </summary>
    public IReadOnlyList<HardwareFact> SmbiosPowerFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// SMBIOS Type 19 記憶體映射逐段（ULTIMATE-1000 階段二 P2-024）。
    /// <b>韌體宣告的位址映射，不是可用的記憶體</b>——後者是 Type 16／17 與 OS 那一組。
    /// </summary>
    public IReadOnlyList<HardwareFact> SmbiosMemoryMapFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>U10-MM-0052（第 270 輪）：MMIO 洞盤點（RESOURCEMAP 開機記憶體映射）。</summary>
    public IReadOnlyList<HardwareFact> MemMmioFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>U10-SB-0161（第 270 輪）：SMBIOS Type 45 韌體清單解碼與 pdev 對照。</summary>
    public IReadOnlyList<HardwareFact> SmbiosType45Facts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 熱管理可讀項盤點（ULTIMATE-1000 階段二 P2-094）。
    /// <b>盤點「哪些口徑讀得到」，不是溫度本身</b>；EC 那一條如實寫「本專案沒有那條路」。
    /// </summary>
    public IReadOnlyList<HardwareFact> ThermalReachFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// SMBIOS 與 OS 的對照事實（ULTIMATE-1000 階段二 P2-033）。
    /// <b>只陳述兩邊各說了什麼——不判斷哪一邊對，也不給一致率。</b>
    /// </summary>
    public IReadOnlyList<HardwareFact> SmbiosCrossFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 開機模式與韌體版本事實（ULTIMATE-1000 階段二 P2-040／P2-041）。
    /// <b>陳述「目前用哪一條路徑開機」，不是「支援什麼」。</b>
    /// </summary>
    public IReadOnlyList<HardwareFact> FirmwareModeFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// EFI 變數面事實（ULTIMATE-1000 階段二 P2-082／P2-089／P2-090）。
    /// <b>三把都是「平台不提供」的陳述</b>（Legacy BIOS 開機時則是「本機不適用」）。
    /// </summary>
    public IReadOnlyList<HardwareFact> FirmwareVariableSurfaceFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// EFI 變數的屬性與長度（ULTIMATE-1000 階段二 P2-083，鍵 <c>ev.var.attrs</c>）。
    /// <b>與 <see cref="UefiSignatureFacts"/> 同一趟讀取</b>（見 <c>ReloadDriverBackedFacts</c>）——
    /// 這一支不自己去問韌體，只把同一批讀取的屬性與長度寫成事實。
    /// </summary>
    public IReadOnlyList<HardwareFact> EfiVariableFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 開機順序事實（ULTIMATE-1000 階段二 P2-042）。
    /// <b>陳述 UEFI 變數裡寫的順序，不是實際的開機結果。</b>
    /// </summary>
    public IReadOnlyList<HardwareFact> UefiBootOrderFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 電池充放狀態事實（ULTIMATE-1000 階段二 P2-095）。
    /// <b>陳述「現在是什麼狀況」，不是「這顆電池老了沒有」</b>——後者是 pw.battery.summary。
    /// </summary>
    public IReadOnlyList<HardwareFact> BatteryStateFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 監控規劃存檔算出的設計事實（<c>plan.cctv.*</c>，3.13）。
    /// <b>不是量測</b>：來源是使用者存下的設計參數；沒有存檔時這一份是空的，不產鍵。
    /// 由 <see cref="LoadPlatformFacts"/> 讀入一次，<see cref="AllFacts"/> 只串接不讀檔。
    /// </summary>
    public IReadOnlyList<HardwareFact> SurveillancePlanFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 周邊韌體版本盤點（ULTIMATE-1000 階段二 P2-096）。
    /// <b>裝置自述的韌體版本，不是「是否最新」的判斷</b>——後者是 P2-097、需要知識包。
    /// </summary>
    public IReadOnlyList<HardwareFact> PeripheralFirmwareFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 階段二規格矩陣對實作的對帳（ULTIMATE-1000 階段二 P2-105）。
    /// <b>陳述本版建置對到哪裡，不是「階段完成度百分比」</b>——別名與新實作分開計數。
    /// </summary>
    public IReadOnlyList<HardwareFact> FirmwareDocReconcileFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>周邊韌體可更新性宣告（P2-098）：裝置自述的 NVMe 韌體槽結構；ATA 半邊如實標缺源。</summary>
    public IReadOnlyList<HardwareFact> FirmwareUpdatableFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>U10-FW-0104（第 270 輪）：全裝置韌體版本盤點（存在面）。</summary>
    public IReadOnlyList<HardwareFact> PeripheralFirmwareInventoryFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 快速開機與休眠狀態（ULTIMATE-1000 階段二 P2-045）。
    /// <b>這是「影響量測可信度的狀態」，不是一般設定。</b>
    /// </summary>
    public IReadOnlyList<HardwareFact> BootFastStartupFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 韌體設定可讀項盤點（ULTIMATE-1000 階段二 P2-046）。
    /// <b>回答「這條路現在通不通」，不是「值對不對」。</b>
    /// </summary>
    public IReadOnlyList<HardwareFact> FirmwareSettingsReachFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 微碼版本雙來源對帳（ULTIMATE-1000 階段二 P2-049）。
    /// MSR 是「現在生效的」、登錄檔是「OS 載入時拿到的」——
    /// <b>兩者不同不必然是錯的，本服務只列差異不判斷誰對。</b>
    /// </summary>
    public IReadOnlyList<HardwareFact> MicrocodeVersionFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 選項 ROM 盤點（ULTIMATE-1000 階段二 P2-051）。
    /// <b>只列「哪些裝置自述有 ROM BAR」，不讀內容——那需要核心層權限。</b>
    /// </summary>
    public IReadOnlyList<HardwareFact> OptionRomFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>PPTT 拓撲事實（Vol2 AC-017）：韌體自述的處理器／快取節點，與 OS 邏輯處理器數並列。</summary>
    public IReadOnlyList<HardwareFact> PpttFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>Server Core 判定（Vol2 SV-011）：由 InstallationType 登錄值分辨安裝型別。</summary>
    public IReadOnlyList<HardwareFact> ServerModeFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>檔案鑑識主線（Vol 2 批次 B）：Shimcache（FS-001）＋MountedDevices（FS-009）——執行痕跡與掛載歷史，唯讀。</summary>
    public IReadOnlyList<HardwareFact> FsForensicFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadFsForensics()
    {
        // NTFS 卷冊與開機磁區共用「同一輪的同一份驅動端資料」——見 NtfsVolumeFactsService
        // 的 out 參數說明：兩支各發一次 FSCTL 會讓「不一致」可能只是兩次讀取之間世界變了。
        var ntfs = NtfsVolumeFactsService.CollectForThisMachine(DateTimeOffset.UtcNow, null, out var driverSide);
        FsForensicFacts = ShimcacheFactsService.CollectForThisMachine(DateTimeOffset.UtcNow)
            .Concat(MountedDevicesFactsService.CollectForThisMachine(DateTimeOffset.UtcNow))
            .Concat(PrefetchFactsService.CollectForThisMachine(DateTimeOffset.UtcNow))
            .Concat(ntfs)
            .Concat(NtfsBootSectorFactsService.CollectForThisMachine(DateTimeOffset.UtcNow, null, driverSide))
            .Concat(RecycleBinFactsService.Collect(DateTimeOffset.UtcNow))
            .Concat(TaskHistoryFactsService.Collect(DateTimeOffset.UtcNow))
            .Concat(MinidumpFactsService.CollectForThisMachine(DateTimeOffset.UtcNow)).ToList();
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>伺服器合規摘要（SV-014）：由既有角色事實聚合——裝了不等於配置好，只陳述計數。</summary>
    public IReadOnlyList<HardwareFact> ServerComplianceFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadServerCompliance()
    {
        ServerComplianceFacts =
        [
            ServerComplianceFactsService.Collect(DateTimeOffset.UtcNow, RoleFacts, Environment.OSVersion.VersionString),
        ];
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>伺服器角色深層事實（Vol2 G4 第一波）：角色服務（SV-013）＋授權啟用（SV-012）＋檔案／列印共用（SV-006／SV-007），皆唯讀 WMI、零特權。</summary>
    public IReadOnlyList<HardwareFact> ServerRoleDeepFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadServerRoleDeep()
    {
        ServerRoleDeepFacts = ServerRoleDeepFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>伺服器角色條件式事實（Vol2 G4 第二波）：Hyper-V 交換器（SV-009）＋IIS 應用池（SV-002）＋DNS 區域（SV-004）＋AD DS 狀態（SV-003）＋DHCP 伺服器（SV-005）＋遠端桌面服務（SV-008）；角色缺席即不適用。</summary>
    public IReadOnlyList<HardwareFact> ServerRoleConditionalFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadServerRoleConditional()
    {
        ServerRoleConditionalFacts = ServerRoleConditionalFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>檔案與列印伺服器角色視角（Vol2 SV-006／SV-007）：共用路徑類別與授權廣度、實體／虛擬印表機。
    /// 與 sv.shares（共用名稱）／nw.print.summary（佇列健康）／sv.roles.services（服務存亡）分工，不重做那三層。</summary>
    public IReadOnlyList<HardwareFact> ServerRoleFilePrintFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadServerRoleFilePrint()
    {
        ServerRoleFilePrintFacts = ServerRoleFilePrintFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>維護與裝置健康事實（Vol2 第 32–41 項）：設定自我修復、進度記憶、裝置健康、BITS／安裝痕跡、更新來源與服務堆疊。</summary>
    public IReadOnlyList<HardwareFact> MaintenanceFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadMaintenance()
    {
        MaintenanceFacts = MaintenanceFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>執行環境與治理事實（Vol2 第 42–51 項）：提權審計、自我更新、導覽歷史、符號路徑、線程池、GC、更新通道、喚醒、隱私禁項。</summary>
    public IReadOnlyList<HardwareFact> EnvironmentRuntimeFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadEnvironmentRuntime()
    {
        EnvironmentRuntimeFacts = EnvironmentRuntimeFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>收尾事實（Vol2 第 52–55 項）：環境聲明、模組衝突、診斷樹。</summary>
    public IReadOnlyList<HardwareFact> ClosingFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadClosing()
    {
        ClosingFacts = ClosingFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>查詢與智慧層事實（Vol2 第 57、58、60 項）：說明覆蓋與鍵集 diff（需要事實集的部分在尾端補）。</summary>
    public IReadOnlyList<HardwareFact> QueryInsightFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>自訂檢查清單（Vol2 NG-002）：讀使用者清單檔、逐行驗證並回報行號。只讀不寫、不執行清單內容。</summary>
    public IReadOnlyList<HardwareFact> ChecklistFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>載入自訂清單。鍵名檢查用 <see cref="FactKeyCatalog.Keys"/> 與動態家族——認不得不算錯。</summary>
    public void LoadChecklist()
    {
        var known = new HashSet<string>(FactKeyCatalog.Keys, StringComparer.Ordinal);
        ChecklistFacts = [ChecklistFactsService.Collect(DateTimeOffset.UtcNow, known)];
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    public void LoadQueryInsight(IReadOnlyCollection<string>? previousKeys = null,
        IReadOnlyCollection<string>? currentKeys = null)
    {
        QueryInsightFacts = QueryInsightFactsService.Collect(DateTimeOffset.UtcNow, previousKeys, currentKeys);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>信任與運作事實（Vol2 第 61、63、64、65、66 項）：pipe 列舉、審計鏈頭、硬體變更、Passkey、傾摘閘門。</summary>
    public IReadOnlyList<HardwareFact> TrustOpsFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadTrustOps(HardwareSnapshotDiff? snapshotDiff = null)
    {
        TrustOpsFacts = TrustOpsFactsService.Collect(DateTimeOffset.UtcNow, snapshotDiff: snapshotDiff);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>零信任與資料安全事實（Vol2 第 67–74 項）：MDM／Entra／遠端抹除、憑證時間線、
    /// 進階稽核政策、行程命令列（L2 opt-in）、感測器交叉、HDR 影片設定。</summary>
    public IReadOnlyList<HardwareFact> ZeroTrustFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadZeroTrust(bool cmdlineOptedIn = false)
    {
        ZeroTrustFacts = ZeroTrustFactsService.Collect(DateTimeOffset.UtcNow, cmdlineOptedIn: cmdlineOptedIn);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>資料安全深化事實（Vol2 第 75–83 項）：EFS／Hello 註冊數、憑證自動註冊、自簽憑證、
    /// PlayReady、TLS 停用、Smart App Control、裝置安裝政策、資料安全摘要。</summary>
    public IReadOnlyList<HardwareFact> DataSecurityFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadDataSecurity()
    {
        DataSecurityFacts = DataSecurityFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>端點政策與裝置類事實（Vol2 第 84–93 項）：RDP 憑證、NTLM、Kerberos、WinRE、CBA、
    /// 動態鎖定、PnP 資源衝突、相機數（不開鏡頭）、更新就緒度、合規報告。</summary>
    public IReadOnlyList<HardwareFact> EndpointPolicyFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadEndpointPolicy()
    {
        EndpointPolicyFacts = EndpointPolicyFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>情境引導事實（Vol2 第 94–98 項）：藍牙／Wi-Fi／印表機／游標卡／白屏——只導航不下判決。</summary>
    public IReadOnlyList<HardwareFact> ScenarioFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>情境引導第二波（Vol2 SG-008／SG-010）：USB 為什麼慢、聲音為什麼斷。與第一波同為導航非診斷。</summary>
    public IReadOnlyList<HardwareFact> ScenarioSecondWaveFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadScenarios()
    {
        ScenarioFacts = ScenarioGuidanceFactsService.Collect(DateTimeOffset.UtcNow);
        ScenarioSecondWaveFacts = ScenarioSecondWaveFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>多媒體事實（Vol2 第 99–101 項）：編解碼器清單、擷取端點數（不錄音）、Media Foundation。</summary>
    public IReadOnlyList<HardwareFact> MultimediaFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>媒體保護與空間音訊深化（Vol2 MU-003／MU-006）：DRM 元件盤點與空間音訊格式。
    /// 與 mu.drm.summary／mu.spatial.summary 的分工是「有／沒有」對「哪幾個／哪一種」。</summary>
    public IReadOnlyList<HardwareFact> MediaProtectionFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadMultimedia()
    {
        MultimediaFacts = MultimediaFactsService.Collect(DateTimeOffset.UtcNow);
        MediaProtectionFacts = MediaProtectionFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>媒體保護深化（Vol2 MU-003／MU-006）：可與 LoadMultimedia 分開呼叫。</summary>
    public void LoadMediaProtection()
    {
        MediaProtectionFacts = MediaProtectionFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>匯出與查詢快取（Vol2 第 102–103 項）：JSONL 串流描述、查詢結果快取（指紋失效）。</summary>
    public IReadOnlyList<HardwareFact> ExportCacheFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadExportCache()
    {
        _queryCache ??= new QueryResultCache();
        ExportCacheFacts = [JsonlExportService.Describe(DateTimeOffset.UtcNow), _queryCache.ToFact(DateTimeOffset.UtcNow)];
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>維護與排程事實（Vol2 第 104–108 項）：Storage Sense、維護視窗、清理處理器、任務時間線、摘要。</summary>
    public IReadOnlyList<HardwareFact> MaintenanceDashboardFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadMaintenanceDashboard()
    {
        MaintenanceDashboardFacts = MaintenanceDashboardFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>BitLocker 卷級狀態（Vol2 第 109 項 DS-001）：WMI 磁碟加密提供者；不含金鑰。</summary>
    public IReadOnlyList<HardwareFact> VolumeEncryptionFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadVolumeEncryption()
    {
        VolumeEncryptionFacts = [VolumeEncryptionFactsService.Collect(DateTimeOffset.UtcNow)];
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>查詢治理事實（Vol2 第 110–112 項）：查詢歷史（記憶體、L1）、文法版本、CLI 轉發單一實例。</summary>
    public IReadOnlyList<HardwareFact> QueryGovernanceFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadQueryGovernance()
    {
        _queryCache ??= new QueryResultCache();
        QueryGovernanceFacts = [
            QueryGovernanceFactsService.HistoryFact(DateTimeOffset.UtcNow, _queryCache.History),
            QueryGovernanceFactsService.GrammarFact(DateTimeOffset.UtcNow),
            QueryGovernanceFactsService.ForwardFact(DateTimeOffset.UtcNow),
        ];
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>生命週期與報告事實（Vol2 第 113–118 項）：Office／瀏覽器版本、機隊 CSV、diff JSON、報告比較、公告草稿。</summary>
    public IReadOnlyList<HardwareFact> LifecycleReportsFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadLifecycleReports()
    {
        LifecycleReportsFacts = LifecycleAndReportsFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>治理補充事實（Vol2 第 119–122 項）：DHA 未施測聲明、維護狀態史、零寫入邊界、裝置錯誤碼變更。</summary>
    public IReadOnlyList<HardwareFact> GovernanceExtraFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadGovernanceExtra()
    {
        GovernanceExtraFacts = GovernanceExtraFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>外部介面與報告格式（Vol2 第 123–132 項）：C#／Python 範例、檔案觸發、快照整合、schema registry、匿名範本、SVG／xlsx／列印／離線手冊。</summary>
    public IReadOnlyList<HardwareFact> InterchangeReportFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadInterchangeReports()
    {
        InterchangeReportFacts = InterchangeAndReportFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>自動化與情境指引（Vol2 第 133–142 項）：CLI headless、YAML 組合、退出碼、stdin、輪轉、遠端禁做、開機／記憶體引導、硬解、Sysmon 對照。</summary>
    public IReadOnlyList<HardwareFact> AutomationGuidanceFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>背景服務模式（Vol2 AG-005）：盤點「如果要常駐，缺什麼」——不建立服務、不註冊排程。</summary>
    public IReadOnlyList<HardwareFact> ServiceModeFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadAutomationGuidance()
    {
        AutomationGuidanceFacts = AutomationAndGuidanceFactsService.Collect(DateTimeOffset.UtcNow);
        // AG-005 背景服務模式：能力盤點與成本量級（不建立服務、不註冊排程）。
        ServiceModeFacts = [ServiceModeFactsService.Collect(DateTimeOffset.UtcNow)];
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>電源／恢復與開發者互通（Vol2 第 143–152 項）：休眠檔、快速啟動、USB 暫停、停機時長、Grafana、PowerShell、deep-link、補完、別名、快照期限。</summary>
    public IReadOnlyList<HardwareFact> RecoveryPowerInteropFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadRecoveryPowerInterop()
    {
        RecoveryPowerInteropFacts = RecoveryPowerAndInteropFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>環境／顯示／診斷補充（Vol2 第 153–162 項）：睡眠能力、WSL、PATH、容器、工具鏈、著色器快取、HDR、繪圖板、uptime、網路中斷事件。</summary>
    public IReadOnlyList<HardwareFact> EnvironmentDiagnosticsFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadEnvironmentDiagnostics()
    {
        EnvironmentDiagnosticsFacts = EnvironmentDiagnosticsFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>先進補充批次（Vol2 第 163–172 項）：快取共享、巢狀虛擬化、執行階段、排程喚醒、螢幕拓撲、匿名 ID、往返、I/O 來源、DRM、空間音訊。</summary>
    public IReadOnlyList<HardwareFact> AdvancedSupplementFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadAdvancedSupplement()
    {
        AdvancedSupplementFacts = AdvancedSupplementFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>作業與資產盤點補充（Vol2 第 173–182 項）：虛擬網卡、舊式連接埠、服務依賴、傾印設定、NTFS 特性、磁碟交叉、舊式儲存、遙測、時區、診斷記錄器。</summary>
    public IReadOnlyList<HardwareFact> OperationsInventoryFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadOperationsInventory()
    {
        OperationsInventoryFacts = OperationsInventoryFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>網路與系統盤點補充（Vol2 第 183–192 項）：列印佇列、WOL、路由、感應器、事件通道、Storage Spaces、磁碟電源轉換、廣告設定、語音／輸入設定、NTP 狀態。</summary>
    public IReadOnlyList<HardwareFact> NetworkSystemInventoryFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadNetworkSystemInventory()
    {
        NetworkSystemInventoryFacts = NetworkSystemInventoryFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>盤點與治理補充（Vol2 第 193–202 項）：APO、隱私、ICC、無線電量、USB 埠映射、自啟動、Minifilter、開機驅動、匿名化、哈希鏈。</summary>
    public IReadOnlyList<HardwareFact> InventoryGovernanceFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadInventoryGovernance()
    {
        InventoryGovernanceFacts = InventoryGovernanceFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>網路安全與資產補充（Vol2 第 203–212 項）：DNS、SMB、防火牆、憑證、Wi-Fi、卸載、藍牙／印表機韌體、音訊漂移、電源事件。</summary>
    public IReadOnlyList<HardwareFact> NetworkSecurityInventoryFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadNetworkSecurityInventory()
    {
        NetworkSecurityInventoryFacts = NetworkSecurityInventoryFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>最終盤點（Vol2 第 213–222 項）：藍牙配對、USB 描述符、EDID、WOL 計數、LSA、AppX、虛擬化矛盾、排程任務、時鐘源、RTC 漂移。</summary>
    public IReadOnlyList<HardwareFact> FinalInventoryFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadFinalInventory()
    {
        FinalInventoryFacts = FinalInventoryFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>恢復盤點（Vol2 第 223–232 項）：LiveKernel、WER、懸掛、PendingFileRename、WinSxS、還原點、備份、資源耗盡、逐行程 I/O、連結審計。</summary>
    public IReadOnlyList<HardwareFact> RecoveryInventoryFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadRecoveryInventory()
    {
        RecoveryInventoryFacts = RecoveryInventoryFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>恢復／電源／顯示補充（Vol2 第 233–242 項）：ACL、VSS、MSI 孤兒、喚醒來源、SleepStudy、計畫漂移、Modern Standby、TDR、DirectX、熱插拔。</summary>
    public IReadOnlyList<HardwareFact> RecoveryDisplayFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadRecoveryDisplay()
    {
        RecoveryDisplayFacts = RecoveryDisplayFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>安全審計補充（Vol2 第 243–252 項）：COM 劫持、關聯、ADS、簽章、帳戶、自動登入、登入史、服務 ACL、PATH、WMI 訂閱。</summary>
    public IReadOnlyList<HardwareFact> SecurityAuditSupplementFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadSecurityAuditSupplement()
    {
        SecurityAuditSupplementFacts = SecurityAuditSupplementFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>生命週期與維護（Vol2 第 253–262 項）：EOL 對照、依賴完整性、安裝時長、驅動更新、更新大小、任務結果碼、隱藏任務。</summary>
    public IReadOnlyList<HardwareFact> LifecycleMaintenanceFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadLifecycleMaintenance()
    {
        LifecycleMaintenanceFacts = LifecycleMaintenanceFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>韌體與開機審計（Vol2 第 263–272 項）：BitLocker、Capsule、SPI 權限、SMM、dbx、GPT、BCD、ELAM、WDAC、開機鏈。</summary>
    public IReadOnlyList<HardwareFact> FirmwareAuditFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadFirmwareAudit()
    {
        FirmwareAuditFacts = FirmwareAuditFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>平台治理補充（Vol2 第 273–282 項）：服務 SDDL、混插、SMBIOS RAS、驅動清單、規則史、UWP 權限、SDK、VRR、電池、NIC 錯誤趨勢。</summary>
    private sealed record PlatformGovernancePublication(
        IReadOnlyList<HardwareFact> GovernanceFacts, IReadOnlyList<HardwareFact> MemoryTimingFacts);
    private PlatformGovernancePublication _platformGovernanceState = new([], []);
    public IReadOnlyList<HardwareFact> PlatformGovernanceFacts => Volatile.Read(ref _platformGovernanceState).GovernanceFacts;
    public IReadOnlyList<HardwareFact> MemoryTimingFacts => Volatile.Read(ref _platformGovernanceState).MemoryTimingFacts;

    internal sealed class PlatformGovernancePublicationLease(long generation, int budgetMilliseconds,
        CancellationToken cancellationToken, TimeProvider clock)
    {
        internal long Generation { get; } = generation;
        internal TimeProvider Clock { get; } = clock;
        internal long Started { get; set; }
        internal bool HasStarted { get; set; }
        internal int BudgetMilliseconds { get; } = budgetMilliseconds;
        internal CancellationToken CancellationToken { get; } = cancellationToken;
        internal bool Finished { get; set; }
    }

    private readonly object _platformGovernancePublicationLock = new();
    private long _platformGovernanceGeneration;

    public void LoadPlatformGovernance()
    {
        var lease = BeginPlatformGovernanceCollection(0, CancellationToken.None);
        CollectPlatformGovernance(lease, () => PlatformGovernanceFactsService.CollectPublicationBatch(DateTimeOffset.UtcNow));
    }

    internal PlatformGovernancePublicationLease BeginPlatformGovernanceCollection(int budgetMilliseconds,
        CancellationToken cancellationToken, TimeProvider? clock = null)
    {
        if (budgetMilliseconds < 0) throw new ArgumentOutOfRangeException(nameof(budgetMilliseconds));
        cancellationToken.ThrowIfCancellationRequested();
        PlatformGovernancePublicationLease lease;
        lock (_platformGovernancePublicationLock)
        {
            lease = new(++_platformGovernanceGeneration, budgetMilliseconds, cancellationToken, clock ?? TimeProvider.System);
            // Refresh removes the previous Present value immediately; it is not this batch's evidence.
            Volatile.Write(ref _platformGovernanceState, PlatformGovernanceFailure(
                FactAvailability.Unknown, "本批 Windows 設定速率尚在收集；未沿用上一批值。"));
        }
        NotifyPlatformGovernanceChanged();
        return lease;
    }

    internal bool CollectPlatformGovernance(PlatformGovernancePublicationLease lease,
        Func<PlatformGovernanceFactsService.PublicationBatch> collect)
    {
        ArgumentNullException.ThrowIfNull(collect);
        lock (_platformGovernancePublicationLock)
        {
            if (lease.Generation != _platformGovernanceGeneration || lease.Finished || lease.HasStarted) return false;
            // Generation belongs to the refresh entry; the step budget starts at the actual source step.
            lease.Started = lease.Clock.GetTimestamp();
            lease.HasStarted = true;
        }
        PlatformGovernancePublication result;
        bool sourceComplete;
        try
        {
            lease.CancellationToken.ThrowIfCancellationRequested();
            var batch = collect();
            result = new(Array.AsReadOnly(batch.GovernanceFacts.ToArray()), Array.AsReadOnly(batch.MemoryTimingFacts.ToArray()));
            sourceComplete = batch.MemoryReadComplete;
        }
        catch (OperationCanceledException) when (lease.CancellationToken.IsCancellationRequested)
        {
            RevokePlatformGovernanceCollection(lease, timedOut: false);
            throw;
        }
        catch (Exception error)
        {
            sourceComplete = false;
            result = PlatformGovernanceFailure(FactAvailability.ReadError,
                "平台／記憶體設定速率收集失敗（" + error.GetType().Name + "）。");
        }
        bool published = false;
        bool succeeded = false;
        lock (_platformGovernancePublicationLock)
        {
            if (lease.Generation == _platformGovernanceGeneration && !lease.Finished)
            {
                lease.Finished = true;
                bool canceled = lease.CancellationToken.IsCancellationRequested;
                bool expired = lease.BudgetMilliseconds > 0 &&
                    lease.Clock.GetElapsedTime(lease.Started).TotalMilliseconds >= lease.BudgetMilliseconds;
                var state = canceled ? PlatformGovernanceFailure(FactAvailability.Unknown, "本批收集已取消；未沿用上一批設定速率。")
                    : expired ? PlatformGovernanceFailure(FactAvailability.ReadError,
                        "平台／記憶體設定速率收集逾時；本批發布權已撤銷，來源仍自行完成與清理。") : result;
                Volatile.Write(ref _platformGovernanceState, state);
                published = true;
                succeeded = !canceled && !expired && sourceComplete;
            }
        }
        if (published) NotifyPlatformGovernanceChanged();
        lease.CancellationToken.ThrowIfCancellationRequested();
        return succeeded;
    }

    internal void RevokePlatformGovernanceCollection(PlatformGovernancePublicationLease lease, bool timedOut)
    {
        bool published = false;
        lock (_platformGovernancePublicationLock)
        {
            if (lease.Generation == _platformGovernanceGeneration && !lease.Finished)
            {
                lease.Finished = true;
                Volatile.Write(ref _platformGovernanceState, PlatformGovernanceFailure(
                    timedOut ? FactAvailability.ReadError : FactAvailability.Unknown,
                    timedOut ? "平台／記憶體設定速率收集逾時；本批發布權已撤銷，來源仍自行完成與清理。"
                        : "本批收集已取消；未沿用上一批設定速率。"));
                published = true;
            }
        }
        if (published) NotifyPlatformGovernanceChanged();
    }

    private static PlatformGovernancePublication PlatformGovernanceFailure(FactAvailability availability, string reason)
        => new([], Array.AsReadOnly(new[] { PhysicalMemorySnapshotSource.UnavailableRate(DateTimeOffset.UtcNow, availability, reason) }));

    private void NotifyPlatformGovernanceChanged()
    {
        OnPropertyChanged(nameof(PlatformGovernanceFacts));
        OnPropertyChanged(nameof(MemoryTimingFacts));
        OnPropertyChanged(nameof(AllFacts));
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>平台深度補充（Vol2 第 283–292 項）：熱節流、WHEA、Uncore、SSD 韌體、4K 對齊、DWPD、KB、QPC、HAGS、Game DVR。</summary>
    public IReadOnlyList<HardwareFact> PlatformDeepDiveFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadPlatformDeepDive()
    {
        PlatformDeepDiveFacts = PlatformDeepDiveFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>平台擴充（Vol2 第 293–302 項）：驅動史、EOL 包、AML 統計、SMI/C-state、功率牆、訓練、熱/NIC/更新引導與堆疊閘門。</summary>
    public IReadOnlyList<HardwareFact> PlatformExpansionFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadPlatformExpansion()
    {
        PlatformExpansionFacts = PlatformExpansionFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }
    /// <summary>平台收口（Vol2 第 303–312 項）：Turbo、能效、MRC、延遲、TLB、逐核、電壓、步進、親和性與 NUMA。</summary>
    public IReadOnlyList<HardwareFact> PlatformReconciliationFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadPlatformReconciliation()
    {
        PlatformReconciliationFacts = PlatformReconciliationFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }
    /// <summary>磁碟為什麼滿（SG-002）：唯讀排行、不刪任何東西；預設只掃暫存與傾印根。</summary>
    public IReadOnlyList<HardwareFact> DiskFullFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadDiskFull(DiskFullFactsService.ScanRequest? request = null)
    {
        DiskFullFacts = DiskFullFactsService.Collect(DateTimeOffset.UtcNow,
            request ?? DiskFullFactsService.DefaultRequest());
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>電腦為什麼當（SG-011）：四類事件的事實面；觀察不是診斷。</summary>
    public IReadOnlyList<HardwareFact> FreezeFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadFreezeDiagnosis()
    {
        FreezeFacts = FreezeDiagnosisFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>情境包第三波（Vol1 第 SC-001/002/003/010 項）：二手驗機精靈、該不該修摘要、效能為什麼慢、供電穩嗎。</summary>
    public IReadOnlyList<HardwareFact> ScenarioThirdWaveFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadScenarioThirdWave()
    {
        ScenarioThirdWaveFacts = ScenarioThirdWaveFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>資料安全深化二（Vol2 第 DS-006/007/010/011/012 項）：憑證自動更新、自簽清單、Smart App Control、裝置安裝政策、摘要卡。</summary>
    public IReadOnlyList<HardwareFact> DataSecurityDeepFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadDataSecurityDeep()
    {
        DataSecurityDeepFacts = DataSecurityDeepFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>ACPI 深化二（Vol2 第 AC-004/005/011/012/013/018 項）：電源資源、_DSM、BGRT、SPCR、DBG2、表匯總。</summary>
    public IReadOnlyList<HardwareFact> AcpiDeepFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadAcpiDeep()
    {
        AcpiDeepFacts = AcpiDeepFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>CPPC 處理器效能控制（Vol1 AC-002）：能力輪廓。刻意不解碼 AML——只陳述 OS 層看得到的三件事實。</summary>
    public IReadOnlyList<HardwareFact> CppcCapabilityFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadCppcCapability()
    {
        CppcCapabilityFacts = [CppcCapabilityFactsService.Collect(DateTimeOffset.UtcNow)];
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>滑鼠輪詢率（Vol2 GP-004）：實測值。取樣窗內無輸入時是不適用，不是 0 Hz。</summary>
    public IReadOnlyList<HardwareFact> MousePollRateFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadMousePollRate()
    {
        MousePollRateFacts = [MousePollRateFactsService.Collect(DateTimeOffset.UtcNow)];
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>安全審計深化（Vol1 第 SA-011/012/015/017/018/020 項）：ADS、已安裝程式簽章、登入聚合、服務二進位 ACL、PATH 可寫性、服務 SDDL。</summary>
    public IReadOnlyList<HardwareFact> SecurityAuditDeepFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadSecurityAuditDeep()
    {
        SecurityAuditDeepFacts = SecurityAuditDeepFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>BitLocker 復原金鑰輪廓（Vol2 SA-016）：只數保護器型別與備份狀態——金鑰值永不讀取、輸出、落地。</summary>
    public IReadOnlyList<HardwareFact> BitLockerRecoveryFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadBitLockerRecovery()
    {
        BitLockerRecoveryFacts = [BitLockerRecoveryFactsService.Collect(DateTimeOffset.UtcNow)];
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>開發者診斷補完＋相關性二（Vol2 第 DL-006/007、BL-006/009 項）：逐行程 DLL、句柄哨兵、相關性探索、負載分群。</summary>
    public IReadOnlyList<HardwareFact> DevDiagCorrelationFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadDevDiagCorrelation()
    {
        DevDiagCorrelationFacts = DevDiagAndCorrelationFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>基線預測二（Vol2 第 BL-002/005/008/011/012 項）：溫度外推、季節模式、開機基線、預測不確定性、資料品質聲明。</summary>
    public IReadOnlyList<HardwareFact> BaselineForecastFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadBaselineForecast()
    {
        BaselineForecastFacts = BaselineForecastFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>儲存深化二（Vol1 第 ST-007/009/013/014/016/018 項）：控制器拓撲、外接盒橋接、儲存池拓撲、韌體問題表、WMI 交叉核對、每日寫入量估計。</summary>
    public IReadOnlyList<HardwareFact> StorageDeepFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadStorageDeep()
    {
        StorageDeepFacts = StorageDeepFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>檔案系統與陰影複製盤點（Vol1 ST-006）：各卷檔案系統與容量分布、ReFS 完整性串流、VSS 儲存空間。與 rc.backup.summary 的「陰影份數」是不同問題。</summary>
    public IReadOnlyList<HardwareFact> FileSystemVolumeFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadFileSystemVolume()
    {
        FileSystemVolumeFacts = FileSystemVolumeFactsService.CollectForThisMachine(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>iSCSI 工作階段深化（Vol1 ST-020）：工作階段數與多路徑。與 ent.iscsi（服務存亡）不同一層。</summary>
    public IReadOnlyList<HardwareFact> IscsiSessionFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadIscsiSession()
    {
        IscsiSessionFacts = IscsiSessionFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>Hyper-V 虛擬機盤點（Vol2 DV-006）：數量與資源配置。零 VM 是誠實空清單，不列 VM 名稱。</summary>
    public IReadOnlyList<HardwareFact> HyperVInventoryFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadHyperVInventory()
    {
        HyperVInventoryFacts = HyperVInventoryFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>工程治理二（Vol2 第 470–489 項）：CI、PR 模板、效能回歸守門、docs 連結、SECURITY.md、逐頁導覽、ARM64、Win 分支、fuzz、真語料、覆蓋率、鍵文件、快照矩陣、SelfTelemetry。</summary>
    public IReadOnlyList<HardwareFact> EngineeringGovernance2Facts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadEngineeringGovernance2()
    {
        EngineeringGovernance2Facts = EngineeringGovernance2FactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>韌體深化（Vol2 第 454–468 項）：微碼 CVE、CSME/PSP、manifest、varstore、Runtime、TCG 階段、FV、微碼鏈、Boot Guard、ACPI 對照、FPDT、變數屬性、SBAT、WDAC 層級。</summary>
    public IReadOnlyList<HardwareFact> FirmwareDeepFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadFirmwareDeep()
    {
        FirmwareDeepFacts = FirmwareDeepFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }
    /// <summary>GPU 深化（Vol2 第 440–453 項）：NVML 全狀態/風扇/功率/ECC、ADLX、Xe、VBIOS、VRAM 史、驅動鏈、多 GPU、虛擬顯示器、色深、RT/AI、驅動史。</summary>
    public IReadOnlyList<HardwareFact> GpuDeepFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadGpuDeep()
    {
        GpuDeepFacts = GpuDeepFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }
    /// <summary>使用體驗二（Vol2 第 430–439 項）：逐值溯源、命令面板、Help 檢索、UIA 守門、DPI 守門、主題、節能取樣、錯誤聚合、鍵瀏覽器、右鍵複製。</summary>
    public IReadOnlyList<HardwareFact> UserExperience2Facts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadUserExperience2()
    {
        UserExperience2Facts = UserExperience2FactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }
    /// <summary>匯出收尾與使用體驗（Vol2 第 420–429 項）：匯出驗證、審計鏈時間軸、schema 遷移、命名查詢、浮水印、多語報告、.xinsig、匯入框架、資料年齡、崩潰報告。</summary>
    public IReadOnlyList<HardwareFact> ExportUxFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadExportUx()
    {
        ExportUxFacts = ExportUxFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }
    /// <summary>證據與匯出（Vol2 第 410–419 項）：PDF、證據包、報告差分、查詢聚合、CLI watch、快照排程、機隊並排、規則包版本、CSV/MD、自訂儀表板。</summary>
    public IReadOnlyList<HardwareFact> EvidenceExportFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadEvidenceExport()
    {
        EvidenceExportFacts = EvidenceExportFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }
    /// <summary>深測方法學二與攻擊面（Vol2 第 400–409 項）：網路延遲（opt-in 出網）、benchmark 漂移、GPU FP16、風扇分區、USB 吞吐（同意閘門）、開機全階段、攻擊面匯總、SMB 共用、安全基線、安全分級。</summary>
    public IReadOnlyList<HardwareFact> DeepBenchMethodology2Facts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadDeepBenchMethodology2()
    {
        DeepBenchMethodology2Facts = DeepBenchMethodology2FactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }
    /// <summary>生命週期與安全收口（Vol2 第 395–399 項）：升級測試、設定遷移、多語安裝器、憑證漫遊、ESP 簽章基線。</summary>
    public IReadOnlyList<HardwareFact> LifecycleSecurityFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadLifecycleSecurity()
    {
        LifecycleSecurityFacts = LifecycleSecurityFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }
    /// <summary>深測方法學（Vol2 第 385–394 項）：DPC、跨 NUMA、熱 tau、風扇曲線、核心間延遲、內容切換、中斷親和、睡眠計時、環回吞吐、PSU 效率。</summary>
    public IReadOnlyList<HardwareFact> MeasurementMethodologyFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadMeasurementMethodology()
    {
        MeasurementMethodologyFacts = MeasurementMethodologyFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }
    /// <summary>產品與平台（Vol2 第 378–384 項）：行程樹、工作集、系統呼叫、UI 品質、截圖基線、首載預算、雙包裝。</summary>
    public IReadOnlyList<HardwareFact> ProductPlatformFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadProductPlatform()
    {
        ProductPlatformFacts = ProductAndPlatformFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }
    /// <summary>離線分析（Vol2 第 371–378 項）：hive、.evtx、minidump、BCD、裸碟、快照差異、寫入封鎖。</summary>
    public IReadOnlyList<HardwareFact> OfflineAnalysisFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadOfflineAnalysis()
    {
        OfflineAnalysisFacts = OfflineAnalysisFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }
    /// <summary>視覺化（Vol2 第 366–370 項）：開機甘特、能力雷達、歷史縮放、多軸對照、主題匯出。</summary>
    public IReadOnlyList<HardwareFact> VisualizationFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadVisualization()
    {
        VisualizationFacts = VisualizationFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }
    /// <summary>工程治理（Vol2 第 356–365 項）：p95、版號語意、已知不可為、鍵 semver、混合架構、未施測、知識包、倉庫衛生、文件來源、corpus。</summary>
    public IReadOnlyList<HardwareFact> EngineeringGovernanceFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadEngineeringGovernance()
    {
        EngineeringGovernanceFacts = EngineeringGovernanceFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }
    /// <summary>匯流排深化（Vol2 第 346–357 項）：TB 安全/路由、USB4、CXL、USB 描述元/電源角色、Hub、斷連、外接、速度歷史。</summary>
    public IReadOnlyList<HardwareFact> BusDeepDiveFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadBusDeepDive()
    {
        BusDeepDiveFacts = BusDeepDiveFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>匯流排能力殘項（Vol2 UV-005／UV-009）：CDAT 結構表與 USB 隨身碟 TRIM 宣告。
    /// 兩項都只說「宣告了什麼」——CDAT 不逐條解讀，TRIM 的宣告不等於執行。</summary>
    public IReadOnlyList<HardwareFact> BusCapabilityFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadBusCapability()
    {
        BusCapabilityFacts = BusCapabilityFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }
    /// <summary>治理與知識收口（Vol2 第 343–345 項）：規則候選、資料保留政策、文件-程式對帳。</summary>
    public IReadOnlyList<HardwareFact> GovernanceKnowledgeFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadGovernanceKnowledge()
    {
        GovernanceKnowledgeFacts = GovernanceKnowledgeFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }
    /// <summary>深測第二波（Vol2 第 333–342 項）：溫度響應、功率-頻率、Vdroop、記憶體保持、電池、UPS、封包損失、原始包、多機矩陣、夜間自跑。</summary>
    public IReadOnlyList<HardwareFact> DeepBenchSecondWaveFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadDeepBenchSecondWave()
    {
        DeepBenchSecondWaveFacts = DeepBenchSecondWaveFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }
    /// <summary>效能觀測（Vol2 第 323–332 項）：分頁池、記憶體壓縮、頁面錯誤、ReadyBoost、handle、GDI、頻率波動、計時器解析度、服務崩潰、狀態遷移。</summary>
    public IReadOnlyList<HardwareFact> PerformanceObservationFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    /// <summary>服務就緒時間線（Vol1 PO-005）：各服務自開機起多久才開始服務；只出時間不出原因。</summary>
    public IReadOnlyList<HardwareFact> ServiceBootFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadPerformanceObservation()
    {
        PerformanceObservationFacts = PerformanceObservationFactsService.Collect(DateTimeOffset.UtcNow);
        // PO-005 服務就緒時間線：與效能觀測同一輪（同一批事件來源）。
        ServiceBootFacts = ServiceBootFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }
    /// <summary>儲存與情境收口（Vol2 第 313–322 項）：磨損／TBW、掉電、sanitize 能力、NVMe 錯誤、風扇軸承、溫度基線、開機階段、換零件、壽命估計。</summary>
    public IReadOnlyList<HardwareFact> StorageScenarioReconciliationFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadStorageScenarioReconciliation()
    {
        StorageScenarioReconciliationFacts = StorageAndScenarioReconciliationFactsService.Collect(DateTimeOffset.UtcNow);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>軟體物料清單（RS-002）：元件限本機可列舉的驅動＋作業系統＋本程式；只產生內容不寫檔。</summary>
    public IReadOnlyList<HardwareFact> SbomFacts { get => GetPublishedList<HardwareFact>(); private set => SetPublishedList(value); }

    public void LoadSbom()
    {
        SbomFacts = SbomService.Collect(DateTimeOffset.UtcNow, AppInfo.Name, AppInfo.Version);
        OnPropertyChanged(nameof(FirmwareSecurityRows));
    }

    /// <summary>UEFI FV 卡片的摘要列（右側小字）：FV 總數；讀不到時如實顯示原因。</summary>
    public string UefiFvSummary
    {
        get
        {
            var f = UefiFvFacts.FirstOrDefault(x => x.Key == UefiFvFactsService.CountKey);
            if (f is null) return "—";
            if (f.Availability != FactAvailability.Present) return "不可得";
            return f.NumericValue is double v ? $"{(int)v} 個 FV" : "—";
        }
    }

    /// <summary>UEFI FV 卡片的逐 FV 列；無資料時回單列說明原因，不給空清單假裝成功。</summary>
    public IReadOnlyList<UefiFvRow> UefiFvRegions
    {
        get
        {
            var f = UefiFvFacts.FirstOrDefault(x => x.Key == UefiFvFactsService.CountKey);
            if (f is null)
                return [new UefiFvRow("—", "尚未擷取", "")];
            if (f.Availability != FactAvailability.Present)
                return [new UefiFvRow("—", f.UnavailableReason ?? "讀不到，原因未提供", "")];
            if (UefiFvRegionsCache.Count > 0) return UefiFvRegionsCache;
            return [new UefiFvRow("—", f.Value, "")];
        }
    }

    /// <summary>最近一次 FV 解析的逐 FV 明細（服務層分析後填入；無資料時為空清單）。</summary>
    public IReadOnlyList<UefiFvRow> UefiFvRegionsCache { get => GetPublishedList<UefiFvRow>(); private set => SetPublishedList(value); }

    /// <summary>
    /// 全部事實組合併成單一清單（CLI 與報告用）。與 FirmwareSecurityRows 同集合、不轉渲染列。
    /// 尾端追加能力矩陣彙總（cap.*）與鍵範圍檢查（qs.range）：彙總輸入是前面各組的聯集、
    /// 不含彙總自己——無遞迴。
    /// </summary>
    public IReadOnlyList<HardwareFact> AllFacts =>
        BuildFacts(Volatile.Read(ref _knowledgePackState), includeCompliance: true, DateTimeOffset.UtcNow);

    private IReadOnlyList<HardwareFact> BuildFacts(KnowledgePackCollectionState knowledgeState,
        bool includeCompliance, DateTimeOffset at)
    {
            var platformGovernance = Volatile.Read(ref _platformGovernanceState);
            var baseFacts = ChipsetFacts.Concat(SpiFlashFacts).Concat(PcieAerFacts).Concat(PciCapabilityFacts).Concat(SpiHashFacts).Concat(FitFacts).Concat(SpiEntropyFacts).Concat(SpiCompareFacts).Concat(PlatformSecurityFacts).Concat(BackendFacts)
                .Concat(CpuFirmwareFacts).Concat(PmuFacts).Concat(UncorePmuFacts).Concat(MemoryEncryptionFacts).Concat(AmdSecurityFacts).Concat(PsuPmbusFacts).Concat(CStateFacts).Concat(ReconcileFacts).Concat(FirmwareRiskFacts).Concat(FirmwareRiskDeltaFacts).Concat(IoPortFacts).Concat(CmosFacts)
                .Concat(SmbusFacts).Concat(UefiFacts).Concat(UefiSignatureFacts).Concat(UefiDbtDbrFacts).Concat(EfiVariableFacts).Concat(SuperIoFacts).Concat(HwmFacts).Concat(PciInventoryFacts).Concat(TpmFacts).Concat(TpmViewCrossFacts).Concat(TpmReplayFacts)
                .Concat(PlatformFacts).Concat(VirtualizationFacts).Concat(VbsStateFacts).Concat(CredentialGuardFacts).Concat(VbsServiceFacts).Concat(SoftwareFacts).Concat(AcpiFacts).Concat(StorageReliabilityFacts).Concat(UefiFvFacts).Concat(DriverInspectionFacts).Concat(SetupTimelineFacts).Concat(EtlReadbackFacts).Concat(EtwFilterViewFacts).Concat(FsMetadataLatencyFacts).Concat(PresentObservationFacts).Concat(SrumReadbackFacts).Concat(AmcacheFacts).Concat(EspScanFacts).Concat(AudioEndpointFacts).Concat(BootTimingFacts).Concat(NetOffloadFacts).Concat(ListenPortFacts).Concat(LocalSecurityAuditFacts)
                .Concat(SelfIntegrityFacts).Concat(BaselineFacts).Concat(FleetFacts).Concat(CveFacts).Concat(FsForensicFacts).Concat(knowledgeState.KnowledgeFacts).Concat(includeCompliance ? knowledgeState.Compliance : Array.Empty<HardwareFact>()).Concat(ServerComplianceFacts).Concat(ServerRoleDeepFacts).Concat(ServerRoleConditionalFacts).Concat(ServerRoleFilePrintFacts).Concat(MaintenanceFacts).Concat(EnvironmentRuntimeFacts).Concat(ClosingFacts).Concat(QueryInsightFacts).Concat(ChecklistFacts).Concat(TrustOpsFacts).Concat(ZeroTrustFacts).Concat(DataSecurityFacts).Concat(EndpointPolicyFacts).Concat(ScenarioFacts).Concat(ScenarioSecondWaveFacts).Concat(MultimediaFacts).Concat(MediaProtectionFacts).Concat(ExportCacheFacts).Concat(MaintenanceDashboardFacts).Concat(VolumeEncryptionFacts).Concat(QueryGovernanceFacts).Concat(LifecycleReportsFacts).Concat(GovernanceExtraFacts).Concat(InterchangeReportFacts).Concat(AutomationGuidanceFacts).Concat(ServiceModeFacts).Concat(RecoveryPowerInteropFacts).Concat(EnvironmentDiagnosticsFacts).Concat(AdvancedSupplementFacts).Concat(OperationsInventoryFacts).Concat(NetworkSystemInventoryFacts).Concat(InventoryGovernanceFacts).Concat(NetworkSecurityInventoryFacts).Concat(FinalInventoryFacts).Concat(RecoveryInventoryFacts).Concat(RecoveryDisplayFacts).Concat(SecurityAuditSupplementFacts).Concat(LifecycleMaintenanceFacts).Concat(FirmwareAuditFacts).Concat(platformGovernance.GovernanceFacts).Concat(platformGovernance.MemoryTimingFacts).Concat(PlatformDeepDiveFacts).Concat(PlatformExpansionFacts).Concat(PlatformReconciliationFacts).Concat(DiskFullFacts).Concat(FreezeFacts).Concat(StorageScenarioReconciliationFacts).Concat(PerformanceObservationFacts).Concat(ServiceBootFacts).Concat(DeepBenchSecondWaveFacts).Concat(GovernanceKnowledgeFacts).Concat(BusDeepDiveFacts).Concat(BusCapabilityFacts).Concat(EngineeringGovernanceFacts).Concat(VisualizationFacts).Concat(OfflineAnalysisFacts).Concat(ProductPlatformFacts).Concat(MeasurementMethodologyFacts).Concat(LifecycleSecurityFacts).Concat(DeepBenchMethodology2Facts).Concat(EvidenceExportFacts).Concat(ExportUxFacts).Concat(UserExperience2Facts).Concat(GpuDeepFacts).Concat(FirmwareDeepFacts).Concat(EngineeringGovernance2Facts).Concat(StorageDeepFacts).Concat(FileSystemVolumeFacts).Concat(IscsiSessionFacts).Concat(HyperVInventoryFacts).Concat(BaselineForecastFacts).Concat(DevDiagCorrelationFacts).Concat(SecurityAuditDeepFacts).Concat(BitLockerRecoveryFacts).Concat(AcpiDeepFacts).Concat(CppcCapabilityFacts).Concat(MousePollRateFacts).Concat(DeepTestFacts).Concat(EdidCtaFacts).Concat(EventIdEvidenceFacts).Concat(DeviceTruthFacts).Concat(DeviceTreeFacts).Concat(UsbHubFacts).Concat(MeasurementRepeatFacts).Concat(BootOrderFacts).Concat(BcdElementsFacts).Concat(BatteryHealthFacts).Concat(PciClassFacts).Concat(PcieAccessFacts).Concat(WheaMemoryFacts).Concat(XhciFacts).Concat(NvmeReservedFacts).Concat(BuiltinKnowledgeFacts).Concat(DataSecurityDeepFacts).Concat(ScenarioThirdWaveFacts).Concat(SbomFacts).Concat(SurveillancePlanFacts)
                .Where(f => includeCompliance || !f.Key.StartsWith("zr.compliance.", StringComparison.Ordinal))
                .ToList();
            baseFacts.AddRange(CapabilityMatrixService.Collect(baseFacts, at));
            // 覆蓋統計（NG-006）：與 cap.*／qs.range 同款，輸入是前面各組的聯集、不含自己——無自我指涉
            baseFacts.AddRange(CoverageFactsService.Collect(at,
                baseFacts.Select(f => f.Key).Distinct(StringComparer.Ordinal).ToList(), CoverageService.RuntimeRules()));
            // 收集步驟的讀取代價（U10-MT-0004，第 311 輪）：由 EvidenceCollection 的計時器提供，
            // 不在 getter 裡重跑任何讀取；代價是步驟級，逐鍵代價未量（理由寫在服務裡）。
            baseFacts.AddRange(MeasurementCostFactsService.Collect(Steps, at));
            // 量測時間戳出處（U10-MT-0003，第 310 輪）：同樣吃前面各組的聯集、不含自己——
            // 含自己會讓「範圍」每跑一次多一筆，永遠算不完。
            baseFacts.AddRange(MeasurementStampFactsService.Collect(baseFacts, at));
            // 逐域量測預算（U10-MT-0002，第 313 輪）：純陳述、不讀硬體；
            // 放在聯集之後是因為它跟前面各域的量測方式直接對照（視窗／換算／精度由誰決定）。
            baseFacts.AddRange(MeasurementBudgetFactsService.Collect(at));
            // 安全開機四環（U10-SE-0001／SE-0002，第 314 輪）：吃上面已經產生的事實（uefi.pk／
            // uefi.kek.count／uefi.db.count／uefi.dbx.count／uefi.setup_mode），不重讀任何變數。
            baseFacts.AddRange(SecureBootChainFactsService.Collect(baseFacts, at));
            // WHEA 節區知識包（U10 第四圈批次一，第 331 輪）：純對照表、零讀取面——
            // 讓 os.ev.whea.* 的事件接得上「這是哪一類節區／哪一種通知」。內容不隨機器變化，
            // 放在 getter 的純陳述區（與 MeasurementBudget 同款），不走收集步驟。
            baseFacts.AddRange(WheaSectionFactsService.Collect(at));
            // DMT 時序知識包（U10 第四圈批次二，第 332 輪）：純對照表、零讀取面——
            // 讓 EDID 的 detailed／standard timing 接得上 VESA DMT 的名字（VC-0001～0021／0038／0040／0043）。
            baseFacts.AddRange(DmtFactsService.Collect(at));
            // 鍵範圍檢查（QS-001）與 cap.* 同款：輸入是前面各組的聯集、不含自己——無遞迴
            baseFacts.Add(KeyRangeGuardService.Collect(at, baseFacts));
            // 診斷報告整合（NG-004）與提權審計／更新儀表（IN-005／UF-010）：同上，分母不含自己
            baseFacts.Add(MaintenanceFactsService.ReportFact(at, baseFacts));
            baseFacts.AddRange(EnvironmentRuntimeFactsService.CollectDerived(at, baseFacts));
            // 來源信任分布（QS-002）：同上，分母不含自己
            baseFacts.Add(ClosingFactsService.TrustFact(at, baseFacts));
            // WPBT 存在性（SE-010）：由 acpi.tables 推導，只宣告存在性
            baseFacts.Add(ClosingFactsService.WpbtFact(at, baseFacts));
            // 查詢品質（QS-004 單位、QS-006 索引）與安全摘要分級（SE-014）：分母不含自己
            baseFacts.AddRange(QueryInsightFactsService.CollectDerived(at, baseFacts));
            // 更新時間軸（UF-005）：由既有 wu.history.* 收口成摘要
            baseFacts.Add(QueryGovernanceFactsService.TimelineFact(at, baseFacts));
            // 工具自身的掃描狀態（ULTIMATE-1000 階段一 P1-001–P1-105）：
            // 骨架採用、逾時、供檔零出網、六態分布與格的成文、出處鏈覆蓋、敏感度分級、守門清冊。
            //
            // 這一組的輸入是 baseFacts 的當下內容——也就是「這份報告自己」。
            // 沒有它，前面那一大串卡片只能被接受、不能被質疑；有了它，
            // 報告自己會說出「哪些讀不到、為什麼讀不到、這份報告含多少敏感欄位」。
            //
            // 接在這裡的理由與其他「分母不含自己」的派生事實相同：它統計的是前面各組，
            // 不含自己——避免自我指涉。
            baseFacts.AddRange(ScanStateFactsService.Collect(
                at,
                // No complete inventory of fact-producing services/adopters is available here.
                // Keep adoption unknown until both sides of the ratio have an evidenced source.
                skeletonAdopted: -1,
                skeletonTotal: -1,
                steps: [],
                outcome: null,
                facts: baseFacts,
                fileInputs: baseFacts.Count(f => f.Key.StartsWith("off.mount.", StringComparison.Ordinal)),
                egressAttempts: 0));

            // 知識表查詢統計（P1-039／P1-040）：從既有事實集**回收**，
            // 不重新查表——重新查一次假的值會得到一把看起來正常、實際上毫無意義的統計，
            // 那比不接線更糟。第 284 輪起 PCI 走兩個單位：裝置級（kp.miss 要的
            // 「幾次查詢、幾次查不到」）與名稱段級（pci.id 要的三層出處）。
            var pci = KnowledgeLookupCollector.CollectPci(baseFacts);
            var pciLookups = pci.Devices;
            var ouiLookups = KnowledgeLookupCollector.CollectOui(baseFacts);
            baseFacts.Add(KnowledgeLookupReport.ToPciFact(at, pci.Names));
            baseFacts.Add(KnowledgeLookupReport.ToOuiFact(at, ouiLookups));
            // SMART 廠商屬性對照（第 274 輪：接上真值）：這一輪真的讀到的屬性列已在
            // LoadSmartLookupStats 讀完（專屬執行緒＋外層 6 秒預算、只走 ATA），
            // 這裡**只串接結果**——AllFacts 是 getter，不能放會阻塞的碟讀取。
            //
            // 還沒載入時（例如只走 ReloadInto、沒走 LoadUsermodeFacts 的路徑）不讓鍵憑空消失：
            // 用「本輪尚未讀取」那一把，把「沒讀」與「讀了但沒有可對照的屬性」分開——
            // 兩者在報告上都表現為 0 次查詢，但一個是沒跑、一個是跑了沒有對象。
            baseFacts.AddRange(SmartLookupFacts.Count > 0
                ? SmartLookupFacts
                : [KnowledgeLookupCollector.ToSmartNotLoaded(at)]);

            // 知識包宣告（P1-033–P1-038）：與既有 LoadKnowledgePack 同一次載入的結果。
            baseFacts.AddRange(KnowledgePackReportCollector.Collect(
                at, knowledgeState.Loaded,
                swaps: 0, recordedSwaps: 0,
                lookups: pciLookups.Total + ouiLookups.Total,
                misses: pciLookups.NotListed + pciLookups.Unparsable
                      + ouiLookups.NotListed + ouiLookups.Unparsable));

            // 域知識包（P1-041–P1-043）：每一把都讀本機側的真實值；讀不到就三把都標讀不到。
            baseFacts.AddRange(DomainKnowledgeCollector.Collect(at, baseFacts));

            // 出網政策與資料主權（P1-049／P1-050／P1-051／P1-054）：
            // 本輪沒有任何資料離開本機——但「沒有觸發」與「沒有通路」是分開的兩件事。
            baseFacts.AddRange(EgressReportCollector.Collect(
                at, baseFacts, leftMachine: 0, destinations: [],
                declaredClass: SensitivityPolicy.Level.L0));

            return baseFacts;
    }

    /// <summary>
    /// 韌體安全頁用：把 <see cref="AllFacts"/> 依分類與鍵排序後轉成誠實渲染的列。
    /// </summary>
    /// <remarks>
    /// <b>刻意由 <see cref="AllFacts"/> 派生，而不是自己再串一次。</b>
    /// 這兩個屬性原本各寫了一份一模一樣的 27 個 <c>Concat</c>——只差最後有沒有
    /// <c>Select(EvidenceFactRow.From)</c>。那種重複不會報錯，只會在某天有人把新的
    /// 事實組加進其中一個而忘了另一個時，讓「頁面上看得到的」與「匯出／CLI 拿到的」
    /// 變成兩份不同的集合，而畫面上一切正常。
    /// 現在事實組的清單只有一份（<see cref="AllFacts"/>），要加新的組只改那一處。
    /// <para>
    /// <b>唯一的例外：分類「PCIe」不進這一頁。</b>PCIe AER／ECAM 是匯流排錯誤診斷，有自己的 PCIe 頁，
    /// 它們要進快照與 CLI（時間膠囊比對、報告都看得到），但不該在「韌體安全」表裡重複列一欄——
    /// 這條界線由 EvidenceLabIntegrationTests.擷取含PCIeAER三態事實_歸類PCIe不進韌體安全頁 釘住。
    /// </para>
    /// </remarks>
    public IReadOnlyList<EvidenceFactRow> FirmwareSecurityRows =>
        AllFacts.Where(f => f.Category != "PCIe")
                .OrderBy(f => f.Category, StringComparer.Ordinal)
                .ThenBy(f => f.Key, StringComparer.Ordinal)
                .Select(EvidenceFactRow.From).ToList();

    public bool IsBusy { get => _busy; private set { if (SetProperty(ref _busy, value)) OnPropertyChanged(nameof(CanRun)); } }
    public bool CanRun => !_busy;
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public string Summary { get => _summary; private set => SetProperty(ref _summary, value); }

    public HardwareSnapshot Capture(MainViewModel vm, bool includeSensitive)
    {
        var facts = Collect(vm);
        return HardwareSnapshotService.Create(AppInfo.Version, facts, includeSensitive);
    }

    public async Task SaveAsync(MainViewModel vm, string path, bool includeSensitive)
    {
        if (IsBusy) return;
        IsBusy = true;
        Status = "正在擷取各來源目前已知的事實…";
        try
        {
            var snapshot = Capture(vm, includeSensitive);
            var policy = includeSensitive ? SensitiveValuePolicy.Preserve : SensitiveValuePolicy.Redact;
            await HardwareSnapshotService.SaveAsync(path, snapshot,
                new HardwareSnapshotSaveOptions { SensitiveValues = policy });
            ShowFacts(snapshot);
            Changes.Clear();
            Summary = DescribeSave(snapshot, includeSensitive);
            Status = "時間膠囊已儲存。雜湊只能偵測檔案是否被改動，不是數位簽章。";
            AppendAudit("建立時間膠囊", "時間膠囊", Summary, snapshot.Integrity.Hash, snapshot.AnonymousMachineId);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                                   or NotSupportedException or ArgumentException)
        {
            Changes.Clear();
            Summary = "儲存失敗";
            // 顯示用的字要拿掉 .NET 的參數名尾巴；原始訊息仍在例外物件裡，寫日誌照樣拿得到。
            Status = UserFacingError.Describe(ex);
        }
        finally { IsBusy = false; }
    }

    /// <summary>
    /// 存檔後的摘要句。截斷要說出來：檔案裡雖然留了痕跡，但存檔的人不一定會去翻——
    /// 不說的話，他會以為自己存的是一份完整紀錄。
    /// </summary>
    internal static string DescribeSave(HardwareSnapshot snapshot, bool includeSensitive)
    {
        int truncated = HardwareSnapshotService.CountTruncatedTexts(snapshot);
        int rejected = HardwareSnapshotService.CountRejectedFacts(snapshot);
        return $"{snapshot.Facts.Count} 項事實 ・ {(includeSensitive ? "保留敏感識別" : "敏感值已遮蔽")}"
               + " ・ SHA-256 完整性封套"
               + (truncated > 0 ? $" ・ {truncated} 筆說明過長已截斷（各筆末尾標了原長）" : "")
               + (rejected > 0 ? $" ・ {rejected} 筆未通過格式檢查（已標成「讀不到」並寫出原因）" : "");
    }

    private static string KindText(AssetEventKind kind) => kind switch
    {
        AssetEventKind.Added => "新增",
        AssetEventKind.Removed => "移除",
        _ => "變更",
    };

    public async Task CompareAsync(MainViewModel vm, string path)
    {
        if (IsBusy) return;
        IsBusy = true;
        Status = "正在驗證快照完整性並逐欄比較…";
        try
        {
            var old = await HardwareSnapshotService.LoadAsync(path);
            var current = Capture(vm, old.SensitiveValuesPreserved);
            var diff = HardwareSnapshotService.Diff(old, current);
            // 韌體變更報告（P2-103）：跨機器時這一把會如實回 NotApplicable（見 FirmwareRiskFactsService.Delta），
            // 而不是產出一份把兩台電腦混在一起的差異清單。
            FirmwareRiskDeltaFacts = [FirmwareRiskFactsService.Delta(old, current, DateTimeOffset.UtcNow)];
            OnPropertyChanged(nameof(FirmwareRiskDeltaFacts));
            OnPropertyChanged(nameof(AllFacts));
            ShowFacts(current);
            Changes.Clear();
            if (!diff.IsSameMachine)
            {
                Summary = "不同機器，未執行差異比較";
                Status = "時間膠囊的匿名機器識別與目前電腦不同。為避免把兩台電腦的差異誤認成硬體變更，本次比較已停止。";
                return;
            }
            foreach (var change in diff.Changes.Where(x => x.Kind != SnapshotChangeKind.Unchanged))
                Changes.Add(EvidenceChangeRow.From(change));
            Summary = $"變更 {diff.Changed} ・ 新增 {diff.Added} ・ 消失 {diff.Removed} ・ 未變 {diff.Unchanged}";
            string assetNote = "";
            try
            {
                // WP42 資產生命週期：從差分自動分類資產事件（記憶體／處理器／顯示卡／儲存／主機板），
                // 摘要併入通知文字——分類失敗不影響比較主流程。
                var events = AssetChangeDetector.Detect(old, current);
                var assets = events.Where(e => e.AssetClass != "狀態").ToList();
                if (assets.Count > 0)
                    assetNote = $"其中資產事件 {assets.Count} 件：" +
                                string.Join("、", assets.Take(3).Select(e => $"{e.AssetClass}{KindText(e.Kind)}")) +
                                (assets.Count > 3 ? " 等" : "。");
            }
            catch { /* 資產分類為附加功能，失敗由 assetNote 留空呈現 */ }
            Status = Changes.Count == 0
                ? "沒有發現差異。比較的是已擷取事實；某來源這次讀不到時會明確列為消失，不以舊值填補。"
                : $"發現 {Changes.Count} 項差異。{assetNote}請依來源與可信度逐項判讀；差異本身不等於故障。";
            AppendAudit("比較時間膠囊", "時間膠囊", Summary, current.Integrity.Hash, current.AnonymousMachineId);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                                   or NotSupportedException or ArgumentException)
        {
            Changes.Clear();
            Summary = "比較失敗";
            Status = UserFacingError.Describe(ex);
        }
        finally { IsBusy = false; }
    }

    public async Task InspectAsync(string path)
    {
        if (IsBusy) return;
        IsBusy = true;
        Status = "正在驗證並載入時間膠囊…";
        try
        {
            var snapshot = await HardwareSnapshotService.LoadAsync(path);
            ShowFacts(snapshot);
            Changes.Clear();
            Summary = $"{snapshot.Facts.Count} 項事實 ・ {snapshot.CapturedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss} ・ 結構 v{snapshot.SchemaVersion}";
            Status = "完整性驗證通過。這是檔案內保存的舊讀值，不是目前硬體狀態。";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                                   or NotSupportedException or ArgumentException)
        {
            Facts.Clear();
            Changes.Clear();
            Summary = "載入失敗";
            Status = UserFacingError.Describe(ex);
        }
        finally { IsBusy = false; }
    }

    private void ShowFacts(HardwareSnapshot snapshot)
    {
        Facts.Clear();
        foreach (var fact in snapshot.Facts.OrderBy(x => x.Category).ThenBy(x => x.Key))
            Facts.Add(EvidenceFactRow.From(fact));
    }

    /// <summary>
    /// 審計日誌追加（V7 WP36／A47）：誰、何時、對哪台（匿名雜湊）、做了什麼、結果雜湊。
    /// 只記中繼資料不記內容；寫入失敗不影響主流程（審計為附加，不打斷驗機）。
    /// </summary>
    private static void AppendAudit(string action, string scope, string summary, string? resultHash, string machineId)
    {
        try
        {
            var path = AuditLogService.DefaultPath;
            AuditLogService.Mutate(path, log =>
            {
                log.Add(AuditLogService.Append(log, AuditLogService.CurrentOperator(), machineId,
                    action, scope, summary, resultHash ?? "", DateTimeOffset.UtcNow));   // 無結果雜湊＝空字串，Append 的表欄位不存 null
                return log;
            });
        }
        catch { /* 審計為附加功能；本機磁碟不可寫等情況不影響驗機主流程 */ }
    }

    /// <summary>Snapshot producer for the selected timing view; injectable without constructing a VM or reading hardware.</summary>
    internal static IReadOnlyList<HardwareFact> CollectMemoryTimingFacts(MemoryTimings timings, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(timings);
        var facts = new List<HardwareFact>();
        static bool Known(string? text) => !string.IsNullOrWhiteSpace(text) && text.Trim() is not ("—" or "-");
        string Source(string specific) => Known(specific) ? specific
            : Known(timings.SourceText) ? timings.SourceText : "記憶體時序（來源未標示）";
        if (timings.Loaded && Known(timings.PrimaryTimingsText))
        {
            bool reference = timings.IsJedecReference;
            var availability = reference
                ? FactStateLattice.Weakest(timings.TimingFactAvailability, FactAvailability.Unknown)
                : timings.TimingFactAvailability;
            bool complete = Known(timings.CL) && Known(timings.TRCD) && Known(timings.TRP) && Known(timings.TRAS);
            if (!complete) availability = FactStateLattice.Weakest(availability, FactAvailability.Unknown);
            string? reason = reference ? $"僅取得 SPD JEDEC 基準（{timings.PrimaryTimingsText}）；沒有取得控制器目前運行時序。"
                    + (string.IsNullOrWhiteSpace(timings.TimingFactReason) ? "" : "；" + timings.TimingFactReason)
                : !complete ? "目前時序欄位不完整；缺值未當成零或成功。"
                : availability != FactAvailability.Present ? (Known(timings.TimingFactReason) ? timings.TimingFactReason : "來源未確認目前時序。") : null;
            facts.Add(new HardwareFact("memory.current", "記憶體",
                reference ? "目前時序（僅有 JEDEC 基準）" : "目前時序",
                timings.PrimaryTimingsText, "", Source(timings.TimingFactSource),
                timings.TimingFactTrust ?? FactTrustLevel.Unknown, false, at,
                Availability: availability, UnavailableReason: reason));
        }
        if (Known(timings.DataRateText))
        {
            bool reference = timings.RateIsJedecReference
                || timings.IsJedecReference && !Known(timings.RateFactSource);
            var availability = reference
                ? FactStateLattice.Weakest(timings.RateFactAvailability, FactAvailability.Unknown)
                : timings.RateFactAvailability;
            string? reason = reference ? $"僅取得 SPD JEDEC 標稱速率（{timings.DataRateText}）；沒有取得目前運行或 Windows 設定速率。"
                    + (string.IsNullOrWhiteSpace(timings.RateFactReason) ? "" : "；" + timings.RateFactReason)
                : availability != FactAvailability.Present ? (Known(timings.RateFactReason) ? timings.RateFactReason : "來源未確認資料速率。") : null;
            facts.Add(new HardwareFact("memory.rate", "記憶體",
                reference ? "目前資料速率（僅有 JEDEC 標稱）"
                    : timings.RateIsConfigured ? "設定資料速率（WMI 回報）" : "目前資料速率",
                timings.DataRateText, "", Source(timings.RateFactSource),
                timings.RateFactTrust ?? FactTrustLevel.Unknown, false, at,
                Availability: availability, UnavailableReason: reason));
        }
        return facts;
    }

    private static List<HardwareFact> Collect(MainViewModel vm)
    {
        var at = DateTimeOffset.UtcNow;
        var f = new List<HardwareFact>();
        void Add(string key, string category, string name, string? value, string unit, string source,
                 FactTrustLevel trust = FactTrustLevel.Reported, bool sensitive = false)
        {
            string v = string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();
            if (v == "—") return;
            f.Add(new HardwareFact(key, category, name, v, unit, source, trust, sensitive, at));
        }

        Add("system.manufacturer", "系統", "整機製造商", vm.System.SystemManufacturer, "", "SMBIOS/WMI");
        Add("system.model", "系統", "整機型號", vm.System.SystemModel, "", "SMBIOS/WMI");
        Add("system.sku", "系統", "整機 SKU", vm.System.SystemSku, "", "SMBIOS/WMI");
        Add("system.uuid", "系統", "系統 UUID", vm.System.SystemUuid, "", "SMBIOS/WMI", sensitive: true);
        Add("board.vendor", "主機板", "主機板製造商", vm.System.BoardVendor, "", "SMBIOS/WMI");
        Add("board.model", "主機板", "主機板型號", vm.System.BoardModel, "", "SMBIOS/WMI");
        Add("board.version", "主機板", "PCB/版本", vm.System.BoardVersion, "", "SMBIOS/WMI");
        Add("board.serial", "主機板", "主機板序號", vm.System.BoardSerial, "", "SMBIOS/WMI", sensitive: true);
        Add("bios.vendor", "韌體", "BIOS 製造商", vm.System.BiosVendor, "", "SMBIOS/WMI");
        Add("bios.version", "韌體", "BIOS 版本", vm.System.BiosVersion, "", "SMBIOS/WMI");
        Add("bios.date", "韌體", "BIOS 日期", vm.System.BiosDate, "", "SMBIOS/WMI");
        Add("cpu.name", "處理器", "處理器型號", vm.Cpu.Name, "", "WMI");
        Add("cpu.id", "處理器", "ProcessorId", vm.Cpu.ProcessorId, "", "WMI", sensitive: true);
        Add("cpu.topology", "處理器", "核心/執行緒", $"{vm.Cpu.Cores}/{vm.Cpu.Threads}", "", "WMI");
        Add("cpu.effective.summary", "處理器", "有效頻率量測", vm.FreqTruth.Status, "", "APERF/MPERF 差分", FactTrustLevel.Measured);
        var freqAt = vm.FreqTruth.LastMeasuredAtUtc ?? at;
        foreach (var c in vm.FreqTruth.ClockRows)
            if (c.Mhz >= 0)
                f.Add(new HardwareFact($"cpu.effective.g{c.Ref.Group}.lp{c.Ref.Index}", "處理器", c.LpText,
                    c.Mhz.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture), "MHz", "MSR 0xE8/0xE7", FactTrustLevel.Measured, false, freqAt));
        f.AddRange(CollectMemoryTimingFacts(vm.Timings, at));

        var spdOccurrences = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < vm.SpdModules.Count; i++)
        {
            var m = vm.SpdModules[i];
            string identity = string.Join("\0", m.PartNumber, m.Manufacturer, m.Size, m.ManufacturingDate);
            string baseKey = HardwareSnapshotService.StableKey(identity);
            int occurrence = spdOccurrences.TryGetValue(baseKey, out int seen) ? seen + 1 : 1;
            spdOccurrences[baseKey] = occurrence;
            string p = $"memory.spd.{baseKey}.{occurrence}";
            Add(p + ".slot", "SPD", "插槽", m.Slot, "", m.Source);
            Add(p + ".manufacturer", "SPD", "模組製造商", m.Manufacturer, "", m.Source);
            Add(p + ".dram", "SPD", "顆粒製造商", m.DramManufacturer, "", m.Source);
            Add(p + ".part", "SPD", "料號", m.PartNumber, "", m.Source);
            Add(p + ".size", "SPD", "容量", m.Size, "", m.Source);
            Add(p + ".checksum", "SPD", "CRC", m.Checksum, "", m.Source, FactTrustLevel.Measured);
            Add(p + ".date", "SPD", "製造日期", m.ManufacturingDate, "", m.Source);
        }

        foreach (var d in vm.PhysicalDisks.OrderBy(x => x.Index))
        {
            string serial = string.IsNullOrWhiteSpace(d.SerialNumber) || d.SerialNumber == "—" ? "" : d.SerialNumber;
            string identity = serial.Length > 0 ? d.Model + "\0" + serial : d.Model + "\0index:" + d.Index;
            string p = "disk." + HardwareSnapshotService.AnonymousKey(identity);
            Add(p + ".model", "儲存", "磁碟型號", d.Model, "", "Win32_DiskDrive");
            Add(p + ".size", "儲存", "容量", d.SizeBytes.ToString(System.Globalization.CultureInfo.InvariantCulture), "B", "Win32_DiskDrive", FactTrustLevel.Measured);
            Add(p + ".firmware", "儲存", "韌體", d.Firmware, "", "Win32_DiskDrive");
            Add(p + ".serial", "儲存", "序號", d.SerialNumber, "", "Win32_DiskDrive", sensitive: true);
        }

        var gpuGroups = vm.GpuDetails.GroupBy(g => string.Join("\0", g.Name, g.VendorId, g.ModelId, g.RevisionId))
            .OrderBy(g => g.Key, StringComparer.Ordinal);
        foreach (var group in gpuGroups)
        {
            int occurrence = 0;
            foreach (var g in group)
            {
                occurrence++;
                string id = HardwareSnapshotService.AnonymousKey(group.Key) + "." + occurrence;
                Add($"gpu.{id}.name", "顯示卡", "型號", g.Name, "", "CPU-Z 報告");
                Add($"gpu.{id}.ids", "顯示卡", "Vendor/Device/Revision", $"{g.VendorId}/{g.ModelId}/{g.RevisionId}", "", "CPU-Z 報告");
                Add($"gpu.{id}.driver", "顯示卡", "驅動版本", g.DriverVersion, "", "CPU-Z 報告");
            }
        }

        foreach (var link in vm.PcieLink.Rows.OrderBy(x => x.Location))
        {
            string p = "pcie." + link.Location.Replace(':', '-').Replace('.', '-');
            Add(p + ".name", "PCIe", "裝置", link.Name, "", "PCI 設定空間 + PnP");
            Add(p + ".current", "PCIe", "目前鏈路", link.CurrentText, "", "PCIe Link Status", FactTrustLevel.Measured);
            Add(p + ".capability", "PCIe", "鏈路能力", link.CapableText, "", "PCIe Link Capabilities");
            Add(p + ".errors", "PCIe", "錯誤旗標", link.ErrorText, "", "PCI/PCIe 狀態暫存器", FactTrustLevel.Measured);
        }

        foreach (var driver in vm.DriverAudit.AllRows.OrderBy(x => x.Device))
        {
            string p = "driver." + HardwareSnapshotService.StableKey(driver.Device + "-" + driver.Inf);
            Add(p + ".version", "驅動", driver.Device, driver.VersionText, "", "Win32_PnPSignedDriver");
            Add(p + ".date", "驅動", "驅動日期", driver.DateText, "", "Win32_PnPSignedDriver");
            Add(p + ".signed", "驅動", "簽章狀態", driver.SignText, "", "Win32_PnPSignedDriver");
        }

        // 晶片組安全三態事實（啟動路徑以 WinRing0 後端載入；讀不到即帶原因，不被省略）。
        f.AddRange(vm.EvidenceLab.ChipsetFacts);
        // SPI 快閃安全三態事實（驅動未載時整組標缺自家驅動）。
        f.AddRange(vm.EvidenceLab.SpiFlashFacts);
        // SPI 快閃地圖與 BIOS 區雜湊（WP4）。
        f.AddRange(vm.EvidenceLab.SpiHashFacts);
        // SPI 快閃熵圖：內容組成（只描述分布，不判斷好壞）。
        f.AddRange(vm.EvidenceLab.SpiEntropyFacts);
        // BIOS 區 vs 參考映像的比對結果（使用者觸發，重載後清空）。
        f.AddRange(vm.EvidenceLab.SpiCompareFacts);
        // ACPI 表清單三態事實（usermode 列舉）。
        f.AddRange(vm.EvidenceLab.AcpiFacts);
        // 儲存可靠性計數器（WMI；逐欄位三態，未提供的欄位不會變成 0）。
        f.AddRange(vm.EvidenceLab.StorageReliabilityFacts);
        // PCIe AER 三態事實（ECAM 掃描；歸類「PCIe」）。
        f.AddRange(vm.EvidenceLab.PcieAerFacts);
        // MCHBAR 三態事實（歸類「記憶體控制器」）。
        f.AddRange(vm.EvidenceLab.MchbarFacts);
        // 平台安全 MSR 三態事實（FEATURE_CONTROL／DEBUG_INTERFACE）。
        f.AddRange(vm.EvidenceLab.PlatformSecurityFacts);
        // 後端與環境三態事實（誰在服務、HVCI/Secure Boot/testsigning、環境矩陣裁決）。
        f.AddRange(vm.EvidenceLab.BackendFacts);
        // CPU 韌體身分三態事實（微碼雙來源＋TjMax）與交叉對帳結果。
        f.AddRange(vm.EvidenceLab.CpuFirmwareFacts);
        f.AddRange(vm.EvidenceLab.ReconcileFacts);
        // I/O 埠唯讀事實（POST 代碼）。
        f.AddRange(vm.EvidenceLab.IoPortFacts);
        // CMOS/RTC 唯讀三態事實。
        f.AddRange(vm.EvidenceLab.CmosFacts);
        // SMBus 唯讀事實（TSOD）。
        f.AddRange(vm.EvidenceLab.SmbusFacts);
        // UEFI 開機設定三態事實。
        f.AddRange(vm.EvidenceLab.UefiFacts);
        // UEFI 簽章資料庫（db/dbx/KEK/PK）與 Boot 條目（需提權；讀不到三態）。
        f.AddRange(vm.EvidenceLab.UefiSignatureFacts);
        // EFI 變數屬性與長度（P2-083）——與上面那批讀取同一趟，不是另一次讀。
        f.AddRange(vm.EvidenceLab.EfiVariableFacts);
        // Super I/O 探測三態事實。
        f.AddRange(vm.EvidenceLab.SuperIoFacts);
        // Bus 0 裝置盤點（WP30 知識層）。
        f.AddRange(vm.EvidenceLab.PciInventoryFacts);
        // TPM 量測開機鏈（WP14）。
        f.AddRange(vm.EvidenceLab.TpmFacts);
        // 平台拓撲與攻擊面聲明（NUMA＋Rowhammer 界線）。
        f.AddRange(vm.EvidenceLab.PlatformFacts);
        // 虛擬化平台三態（元件／服務／虛擬層分離）——獨立於 PlatformFacts，故另加。
        f.AddRange(vm.EvidenceLab.VirtualizationFacts);

        return f;
    }
}

/// <summary>寫入稽核畫面的一列（v2.55）：時間／目標／呼叫者／內容／成敗符號。資料投影，不是事實鍵。</summary>
public sealed record WriteAuditRow(string TimeText, string Target, string Caller, string Detail, string ResultText);

public sealed record EvidenceFactRow(string Category, string Name, string Value, string Source, string Trust, bool Sensitive,
    FactAvailability Availability = FactAvailability.Present, string? UnavailableReason = null)
{
    public bool IsUnavailable => Availability != FactAvailability.Present;
    public string ValueText => IsUnavailable
        ? UnavailableText(Availability, UnavailableReason)
        : Sensitive && HardwareSnapshotService.IsRedacted(Value) ? "（已遮蔽）" : Value;

    /// <summary>
    /// 裁決警示：值以這些前綴開頭＝裁決對使用者不利（未保護／未鎖／開放／可寫入），頁面以警示色呈現。
    /// 前綴與各服務的裁決文字一一對應（ChipsetSecurityService／SpiFlashService／PlatformSecurityMsrService）；
    /// 讀不到的列一律不算警示——「讀不到」有自己的誠實呈現，不冒充危險。
    /// </summary>
    public bool IsWarning => !IsUnavailable && WarningPrefixes.Any(p => Value.StartsWith(p, StringComparison.Ordinal));

    internal static readonly string[] WarningPrefixes =
    [
        "未保護",           // BIOS_CNTL BLE=0
        "未鎖定",           // HSFSTS FLOCKDN=0、FEATURE_CONTROL Lock=0
        "未鎖：",           // SMRAMC D_LCK=0
        "SMRAM 對外開放",   // SMRAMC D_OPEN
        "BIOS 區域可寫入",  // FRAP bit1=1
        "除錯埠啟用中",     // DEBUG_INTERFACE ENABLE 且未鎖
        "測試簽章模式開啟", // testsigning：允許未經微軟簽署的核心驅動
        "矛盾：",           // 交叉對帳 Contradicts：兩個來源說不同的話
        "RTC 掉電",         // CMOS VRT=0：電池失效或曾斷電
        "金鑰未部署",       // UEFI SetupMode=1：Secure Boot 金鑰處於安裝模式
    ];

    /// <summary>把三態可用性轉成誠實的人類文字：讀不到就說讀不到並附原因，不以空白或舊值冒充。</summary>
    internal static string UnavailableText(FactAvailability availability, string? reason)
    {
        string label = availability switch
        {
            FactAvailability.Present => "可用",
            FactAvailability.NotSupported => "不支援",
            FactAvailability.InsufficientPrivilege => "讀不到",
            FactAvailability.ReadError => "讀取失敗",
            FactAvailability.NotApplicable => "不適用",
            FactAvailability.Unknown => "未確認",
            _ => "讀不到",
        };
        return string.IsNullOrWhiteSpace(reason) ? label : $"{label}：{reason}";
    }

    public static EvidenceFactRow From(HardwareSnapshotFact f) => new(f.Category, f.Name,
        WithUnit(f.Value, f.Unit ?? ""), f.Source,
        HardwareSnapshotService.TrustText(f.Trust), f.Sensitive, f.Availability, f.UnavailableReason);

    public static EvidenceFactRow From(HardwareFact f) => new(f.Category, f.Name,
        WithUnit(f.Value, f.Unit), f.Source,
        HardwareSnapshotService.TrustText(f.Trust), f.Sensitive, f.Availability, f.UnavailableReason);

    /// <summary>
    /// 單位只跟著「光禿禿的數字」。
    /// <para>
    /// 從前只要 <c>Unit</c> 非空就無條件接上去，句子型事實於是變成
    /// 「…全部可回溯到出處 筆」「…涵蓋 52 個解碼器 條」——單位跟著一句話跑，讀起來像模板壞了。
    /// 數字型事實（「187」＋「條」→「187 條」）行為不變，這也是單位唯一說得通的用法。
    /// </para>
    /// </summary>
    private static string WithUnit(string value, string unit)
    {
        if (string.IsNullOrEmpty(unit)) return value;
        return double.TryParse(value, System.Globalization.NumberStyles.Any,
            System.Globalization.CultureInfo.InvariantCulture, out _)
            ? $"{value} {unit}"
            : value;
    }
}

public sealed record EvidenceChangeRow(string Kind, string Category, string Name, string Before, string After, string Delta, Severity Severity)
{
    public static EvidenceChangeRow From(HardwareFactChange c) => new(
        c.Kind switch { SnapshotChangeKind.Added => "新增", SnapshotChangeKind.Removed => "消失", _ => "變更" },
        c.Current?.Category ?? c.Previous?.Category ?? "其他",
        c.Current?.Name ?? c.Previous?.Name ?? c.Key,
        SideText(c.Previous),
        SideText(c.Current), c.DeltaText ?? "—",
        c.Kind == SnapshotChangeKind.Changed ? Severity.Warning : Severity.Neutral);

    /// <summary>差異某一側的顯示文字：讀不到就顯示原因，敏感值遮蔽，不存在則破折號。</summary>
    private static string SideText(HardwareFact? f)
    {
        if (f is null) return "—";
        if (f.Availability != FactAvailability.Present)
            return EvidenceFactRow.UnavailableText(f.Availability, f.UnavailableReason);
        return f.Sensitive ? "（已遮蔽）" : f.Value;
    }
}

/// <summary>交叉對帳判決卡的一列：規則名＋判定（徽章色由 Severity 經 SeverityToBrush 轉換）＋原因。</summary>
public sealed record ReconcileVerdictRow(string RuleName, FactRelation Relation, string RelationText, string Reason, Severity Severity);

/// <summary>原始快照差異的一列：來源鍵、變動種類、細節（變動位元組數與前幾個位移，或三態原因）。</summary>
public sealed record EvidenceRawChangeRow(string Kind, string Source, string Detail)
{
    public static EvidenceRawChangeRow From(RawRegionChange c) => new(
        c.Kind switch
        {
            RawRegionChangeKind.Added => "新增",
            RawRegionChangeKind.Removed => "消失",
            RawRegionChangeKind.AvailabilityChanged => "狀態改變",
            RawRegionChangeKind.Changed => "變更",
            _ => "未變",
        },
        c.Source,
        c.Kind switch
        {
            RawRegionChangeKind.Changed => $"{c.ChangedOffsets.Count} 位元組變動：前 8 個位移 {string.Join(" ", c.ChangedOffsets.Take(8).Select(i => $"0x{i:X2}"))}" +
                (c.ChangedOffsets.Count > 8 ? "…" : ""),
            RawRegionChangeKind.AvailabilityChanged =>
                $"{EvidenceFactRow.UnavailableText(c.PreviousAvailability, null)} → {EvidenceFactRow.UnavailableText(c.CurrentAvailability, null)}",
            RawRegionChangeKind.Added => $"新出現的來源（狀態：{c.CurrentAvailability}）",
            RawRegionChangeKind.Removed => $"來源這次不存在（前次狀態：{c.PreviousAvailability}）",
            _ => "—",
        });
}

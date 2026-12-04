namespace XinSpect;

/// <summary>
/// 開機偵測序列：把「哪些資訊在什麼時候、以什麼順序被讀進來」集中於一處。
/// </summary>
/// <remarks>
/// 每一步都獨立 try/catch 並向下降級：任一硬體介面缺失（WMI 停用、無 Ring0 驅動、無 NVIDIA 卡…）
/// 都只讓對應的欄位維持預設值，絕不中斷後續步驟或終結應用程式。
/// <see cref="ReinitializeAsync"/> 是同一組步驟的重跑版本，差別在於不重建每秒脈動。
///
/// 順序上只保留<b>真實的相依</b>：磁碟資訊要等感測器就緒才能套用，其餘（WMI 靜態資訊、感測器引擎、
/// 網路引擎、CUDA 版本、螢幕色域）彼此無關，故一併起跑，讓幾段各自數百毫秒的等待重疊而非相加。
/// </remarks>
internal static class StartupSequence
{
    private static readonly TimeSpan SpdDirectReadTimeout = TimeSpan.FromSeconds(30);
    private static readonly SemaphoreSlim DeepSpecsGate = new(1, 1);
    private static readonly object DeepSpecsLock = new();
    private static CancellationTokenSource? _activeDeepSpecs;

    public static void CancelDeepSpecs()
    {
        lock (DeepSpecsLock) _activeDeepSpecs?.Cancel();
    }

    internal static void DisableDeepSpecs(MainViewModel vm)
    {
        CancelDeepSpecs();
        ShowMemoryWmiFallback(vm);
        vm.SpdReadStatusText = "SPD 深度讀取未執行：第一級進階診斷目前關閉。上方資料保留 Windows SMBIOS/WMI 來源。";
    }
    /// <summary>一般啟動的參考資料階段；重入只共用每個服務自己的那一次收集。</summary>
    internal static Task StartReferenceDataAsync(MainViewModel vm) => Task.WhenAll(
        vm.CpuPinout.StartDetectionAsync(), vm.DimmReference.StartDetectionAsync(),
        vm.M2Analysis.StartDetectionAsync());

    /// <summary>開機序列：讀靜態資訊 → 起感測與網路引擎 → 補齊磁碟／色域／CUDA → 起脈動 → 背景深度規格與自檢。</summary>
    public static async Task RunAsync(MainViewModel vm, MetricsPump pump)
    {
        // 這三份參考資料仍在一般啟動載入，不受深度診斷開關限制；純建構不查詢。
        _ = StartReferenceDataAsync(vm);
        var sw = System.Diagnostics.Stopwatch.StartNew();

        // 0) 已存設定：啟動時的預設紀年
        vm.ApplySavedEra();

        // 0.1) 工具箱插槽：回填已保存的本機執行檔路徑（工具箱先於設定建立，故於此接上設定服務）
        try { vm.Toolbox.AttachSettings(vm.Settings); } catch { /* 插槽為附加功能 */ }

        // 1) 彼此獨立的慢動作一起起跑（每一個都會在下方被 await，不會變成沒人接的 Task）
        vm.StatusText = "正在讀取系統與硬體資訊…";
        var sensorTask = Task.Run(() => new SensorService());
        var netTask = Task.Run(() => new NetworkService());
        var cudaTask = Task.Run(CudaService.DetectVersion);
        var edidTask = Task.Run(EdidService.Detect);

        await LoadStaticInfoAsync(vm);

        // 2) 感測器（LHM，需載入 Ring0 驅動）
        vm.StatusText = "正在啟動感測器引擎…";
        try { vm.Live = await sensorTask; }
        catch (Exception ex) { vm.StatusText = "感測器初始化失敗（溫度/頻率不可用）：" + ex.Message; }
        vm.CpuDetail = HardwareReadingPriority.ResolveCpu(HardwareReadingPriority.ReadNativeCpu(vm), vm.Cpu, null);

        // 3) 網路監控
        try { vm.Net = await netTask; } catch { /* 網路資訊為附加功能 */ }

        // 3.1) 核心溫度熱力圖（需感測器＋拓樸）
        if (vm.Live is not null)
            try { vm.CoreTempMap = new CoreTempMapService(vm.Live, vm.CpuTopology); }
            catch { /* 熱力圖為附加功能 */ }

        // 3.5 / 3.6) 磁碟容量與類型（WMI 較慢：背景查詢後就地套用），並建立可切換的活動走勢檢視
        if (vm.Live is not null)
        {
            await ApplyDiskInfoAsync(vm);
            try { vm.SetupDiskActivityView(); } catch { /* 磁碟活動走勢為附加功能 */ }
            try { vm.FanCurves.Attach(vm.Live.FanControls); } catch { /* 無可控風扇則曲線頁自行顯示空狀態 */ }
        }

        // 3.7–3.9) CUDA 版本、磁碟效能清單、螢幕色域（前兩者已於步驟 1 起跑，此處僅收成果）
        await LoadSecondaryInfoAsync(vm, cudaTask, edidTask);

        // 3.95 / 3.96) 超頻與顯示卡超頻引擎（未就緒時降級為唯讀監測）
        StartOcEngines(vm);

        // 4) 每秒脈動（間隔由設定決定，變更即時套用）
        pump.Start();
        vm.UpdateClock();
        vm.StartupSeconds = sw.Elapsed.TotalSeconds;      // 實測值，不是估計值
        if (vm.Live is not null) vm.StatusText = ReadyText(vm);

        // 深度硬體盤點會載入多個提供者並啟動 CPU-Z；只在使用者啟用第一級後執行。
        if (vm.Settings.AdvancedDiagnosticsEnabled) _ = LoadDeepSpecsAsync(vm);
        else ShowMemoryWmiFallback(vm);

        // WinSAT 快取讀取不執行跑分，保持一般啟動可用。
        _ = vm.Winsat.LoadCachedAsync();

        // 6) 首次啟動的環境自檢（待各引擎稍稍就緒後於背景執行一次）
        if (vm.Settings.AdvancedDiagnosticsEnabled) _ = RunStartupEnvCheckAsync(vm);

        // 7) 藍屏傾印併入事件時間軸（掃描 %SystemRoot%\Minidump，以檔名去重可重複呼叫）
        _ = ImportBsodAsync(vm);

        // 8) 場景頁的「目前電源計劃」（powercfg 子行程，置於背景）
        _ = vm.Profiles.RefreshPowerPlanAsync();

        // 9) 藍色中隊：唯讀安全評估 + BlueSquadronBridge 守護進程（模組內建一次性保護）
        try { _ = vm.BlueSquadron.InitializeAsync(vm); } catch { /* 安全防護為附加功能 */ }
    }

    // 就緒狀態列。啟動耗時只在真的量到時才附上；深度規格讀到了也一併說明。
    private static string ReadyText(MainViewModel vm, bool deepSpecs = false)
    {
        string s = "就緒 ・ 每秒更新中";
        if (deepSpecs) s += " ・ 深度規格已讀取";
        if (vm.StartupText.Length > 0) s += " ・ " + vm.StartupText;
        return s;
    }

    /// <summary>設定頁「所有功能一鍵初始化」：重跑各模組偵測，但不重建每秒脈動。</summary>
    public static async Task ReinitializeAsync(MainViewModel vm)
    {
        vm.StatusText = "正在重新初始化所有功能…";

        await LoadStaticInfoAsync(vm);

        // 感測器 / 網路引擎：先前失敗者重試建立
        if (vm.Live is null) { try { vm.Live = await Task.Run(() => new SensorService()); } catch { /* 感測器不可用 */ } }
        if (vm.Net is null) { try { vm.Net = await Task.Run(() => new NetworkService()); } catch { /* 網路資訊為附加 */ } }

        if (vm.Live is not null) await ApplyDiskInfoAsync(vm);
        try { if (vm.Live is not null) vm.FanCurves.Attach(vm.Live.FanControls); } catch { /* 無可控風扇 */ }
        await LoadSecondaryInfoAsync(vm);
        StartOcEngines(vm);

        // 一鍵裝機：重新偵測 winget 是否可用
        try { await vm.Winget.DetectAsync(); } catch { /* winget 偵測為附加 */ }

        if (vm.Settings.AdvancedDiagnosticsEnabled) _ = LoadDeepSpecsAsync(vm);
        else ShowMemoryWmiFallback(vm);
        _ = vm.Winsat.LoadCachedAsync();
        _ = vm.Profiles.RefreshPowerPlanAsync();

        vm.StatusText = vm.Live is null ? "重新初始化完成（部分模組不可用）" : "重新初始化完成 ・ 每秒更新中";
    }

    // ===== 各階段 =====

    private static readonly SemaphoreSlim DriverEvidenceGate = new(1, 1);

    /// <summary>
    /// 驅動相依五組證據（晶片組安全／SPI 快閃／平台安全 MSR／MCHBAR／PCIe AER）的載入：真實後端的組合在
    /// <see cref="EvidenceCollection"/>（與 CLI 模式共用）；這裡只負責閘門擋並發與異常吞噬。
    /// 讀不到由各服務標三態。後端裁決（V7 §2.1／§2.4）：WinRing0 為主力；XsRegProbe 降為備援；
    /// DriverMsrReader 維持備妥未接線，供 HVCI 環境與未來 PEBS/PT。
    /// </summary>
    internal static void LoadDriverBackedEvidence(MainViewModel vm)
    {
        if (!DriverEvidenceGate.Wait(0)) return; // 已有載入在跑：整批以那次為準，不併發開驅動控制代碼
        try
        {
            EvidenceCollection.ReloadInto(vm.EvidenceLab);
        }
        catch { /* 晶片組安全為附加功能，讀不到由三態標示 */ }
        finally { DriverEvidenceGate.Release(); }
    }

    // WMI 靜態資訊：系統摘要、處理器、記憶體模組、音效卡、網路卡、拓樸，並以主機板值先填主機板頁。
    private static async Task LoadStaticInfoAsync(MainViewModel vm)
    {
        try
        {
            var (summary, cpu, modules, sound, nics) = await Task.Run(() =>
                (SystemInfoService.GetSystemSummary(),
                 SystemInfoService.GetCpu(),
                 SystemInfoService.GetMemoryModules(),
                 SystemInfoService.GetSoundDevices(),
                 SystemInfoService.GetNetworkAdapters()));

            vm.System = summary;
            if (vm.CpuId.Supported && vm.CpuId.Brand is not ("—" or ""))
                cpu.Name = vm.CpuId.Brand;
            vm.Cpu = cpu;
            vm.CpuTopology = await Task.Run(CpuTopologyService.Build);
            vm.Modules.Clear();
            foreach (var m in modules) vm.Modules.Add(m);
            ShowMemoryWmiFallback(vm);
            vm.SoundDevices = sound;
            vm.InstalledNics = nics;

            // 主機板分頁先以 WMI 廠商/型號填入，稍後 CPU-Z 報告再補全晶片組/BIOS 等深度欄位
            vm.Mainboard = new MainboardDetail { Vendor = summary.BoardVendor, Model = summary.BoardModel };
        }
        catch (Exception ex)
        {
            vm.StatusText = "系統靜態資訊讀取失敗（WMI 不可用）：" + ex.Message;
        }
    }

    // 磁碟容量 / 類型 / HDD 健康：背景 WMI 查詢後套用到既有磁碟列。
    private static async Task ApplyDiskInfoAsync(MainViewModel vm)
    {
        try
        {
            var disks = await Task.Run(DiskInfoService.Query);
            vm.Live?.ApplyDiskInfo(disks);
            vm.PhysicalDisks = disks;
        }
        catch { /* 磁碟靜態資訊為附加，失敗則容量/類型維持預設 */ }
    }

    // CUDA 版本、可測試磁碟清單、螢幕色域（皆為附加資訊）。
    // 開機序列會把 CUDA 與色域先在步驟 1 起跑後傳入；重新初始化時則現場查詢。
    private static async Task LoadSecondaryInfoAsync(
        MainViewModel vm, Task<string?>? cuda = null, Task<List<MonitorGamutInfo>>? edid = null)
    {
        try { vm.CudaVersion = await (cuda ?? Task.Run(CudaService.DetectVersion)) ?? "****"; }
        catch { vm.CudaVersion = "****"; }

        // 〔修復 v3.20〕採集移出 UI 執行緒（P3-5 鐵律補漏）：磁碟探測（GetDrives＋可用空間，
        // 睡著的 USB 碟可達數秒）原樣跑在 UI 執行緒上。採集段入 Task.Run；Drives 是繫結中的
        // ObservableCollection（BenchView 的 ItemsSource，僅此一個呼叫端——RunAsync 與
        // ReinitializeAsync 都經本方法），清空／回填經 OnUiAsync 收攏回 UI 執行緒。
        try
        {
            var entries = await Task.Run(DiskBenchService.ProbeDriveEntries).ConfigureAwait(false);
            await OnUiAsync(System.Windows.Application.Current?.Dispatcher,
                            () => vm.DiskBench.ApplyDriveEntries(entries)).ConfigureAwait(false);
        }
        catch { /* 磁碟清單為附加功能 */ }
        try { vm.Monitors = await (edid ?? Task.Run(EdidService.Detect)); } catch { /* 色域為附加功能 */ }
    }

    // 超頻 / 顯示卡超頻引擎：射後不理，未就緒者自行降級為唯讀監測。
    private static void StartOcEngines(MainViewModel vm)
    {
        try { _ = vm.Overclock.InitializeAsync(); } catch { /* 超頻為測試版附加功能 */ }
        try { _ = vm.GpuOc.InitializeAsync(); } catch { /* 顯示卡超頻為測試版附加功能 */ }
    }

    // 深度規格：CPU-Z 子行程報告（時序、SPD、主機板、顯示卡）。以射後不理呼叫，故整段包覆。
    internal static async Task LoadDeepSpecsAsync(MainViewModel vm)
    {
        if (!vm.Settings.AdvancedDiagnosticsEnabled)
        {
            await OnUiAsync(System.Windows.Application.Current?.Dispatcher, () => DisableDeepSpecs(vm))
                .ConfigureAwait(false);
            return;
        }
        if (!await DeepSpecsGate.WaitAsync(0)) return;
        using var cts = new CancellationTokenSource();
        lock (DeepSpecsLock) _activeDeepSpecs = cts;
        try
        {
            if (vm.Settings.AdvancedDiagnosticsEnabled) await LoadDeepSpecsCore(vm, cts.Token);
        }
        catch (OperationCanceledException) { }
        finally
        {
            lock (DeepSpecsLock)
            {
                if (ReferenceEquals(_activeDeepSpecs, cts)) _activeDeepSpecs = null;
            }
            DeepSpecsGate.Release();
        }
    }

    /// <summary>
    /// 把 UI 物件的寫入收攏回 UI 執行緒（P3-5 版式的「套用端」）。
    /// 無 Dispatcher（單元測試／headless）或已在 UI 執行緒時原地執行——
    /// 版式沿 DeepBenchViewModel 的先例：前景／背景交界只在這一處，不在呼叫端散落 Invoke。
    /// </summary>
    private static async Task OnUiAsync(System.Windows.Threading.Dispatcher? ui, Action apply)
    {
        if (ui is null || ui.CheckAccess()) { apply(); return; }
        await ui.InvokeAsync(apply).Task.ConfigureAwait(false);
    }

    private static async Task LoadDeepSpecsCore(MainViewModel vm, CancellationToken cancellationToken)
    {
        // P3-5：本方法的同步段（WinRing0/SPI/TBS/WMI/D3D11 列舉）原樣跑在 UI 執行緒上——
        // 呼叫鏈 MainViewModel.Initialize → RunAsync → 本方法全程落在 UI SynchronizationContext，
        // 「await Task.Run」只把採集丟背景，採集之間的同步段仍凍結視窗。
        // 版式鐵律：採集一律 Task.Run＋ConfigureAwait(false)；ConfigureAwait(false) 之後**不是**
        // UI 執行緒，寫 vm 一律經 OnUiAsync 收攏。絕不「整段包一個 Task.Run」——那只是把凍結
        // 換成 ObservableCollection 跨執行緒寫入的隨機崩潰。
        var ui = System.Windows.Application.Current?.Dispatcher;
        cancellationToken.ThrowIfCancellationRequested();

        // SPD 先自己讀。讀取期間保留 Windows SMBIOS/WMI 清單，並明示來源切換；
        // 結果或失敗原因都要進畫面，不能讓空清單看起來像沒有做過讀取。
        await OnUiAsync(ui, () =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!vm.Settings.AdvancedDiagnosticsEnabled) return;
            vm.SpdReadStatusText = "正在直接讀取 DIMM SPD；Windows 模組清單仍保留 SMBIOS/WMI 資料。";
            bool hasWmiRate = vm.Timings.SourceText == "Windows 設定速率（WMI）"
                && vm.Timings.DataRateText != "—";
            vm.Timings.Status = hasWmiRate
                ? "Windows 設定速率已先顯示；正在讀取 SPD 以補充模組時序。"
                : "正在讀取 SPD；Windows 尚未提供可用的設定速率。";
            vm.Timings.RaiseAll();
        }).ConfigureAwait(false);
        var spdTimer = System.Diagnostics.Stopwatch.StartNew();
        var survey = await SpdScanRunner.RunAsync(ReadSpdDirect, SpdDirectReadTimeout, cancellationToken)
            .ConfigureAwait(false);
        spdTimer.Stop();
        cancellationToken.ThrowIfCancellationRequested();
        await OnUiAsync(ui, () =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!vm.Settings.AdvancedDiagnosticsEnabled) return;
            vm.DirectSpdReads = survey.Modules;
            vm.DirectSpdReads5 = survey.Ddr5Modules ?? [];
            vm.SpdReadStatusText = SpdSurveyDiagnostics.Format(survey, spdTimer.ElapsedMilliseconds);
            var display4 = SpdDisplay.ToDisplay(vm.DirectSpdReads);
            var display5 = SpdDisplay.ToDisplay5(vm.DirectSpdReads5);
            if (display4.Count + display5.Count > 0) vm.SpdModules = display4.Concat(display5).ToList();
            vm.Timings = HardwareReadingPriority.ResolveMemory(BuildNativeTimings(vm), BuildWmiTimings(vm.Modules), null);
            vm.Timings.RaiseAll();
            vm.CpuDetail = HardwareReadingPriority.ResolveCpu(HardwareReadingPriority.ReadNativeCpu(vm), vm.Cpu, null);
        }).ConfigureAwait(false);

        // 晶片組安全暫存器（BIOS_CNTL/SMRAMC）：走 WinRing0 讀 bus 0；讀不到由三態如實標示（缺 ring0 / 非 Intel）。
        // SPI 快閃與 PCIe AER 同場載入：SPIBAR 經 PCI 取得、擴充組態空間要 MMIO——驅動未載時 DriverMmioReader
        // 自動三態（不在生產機自動觸發核心碼，載入後這兩組事實自動翻成真值）。
        // 整段（＝EvidenceCollection.ReloadInto：驅動會話＋PCI/MSR/SMBus/MMIO/ACPI）移背景；
        // EvidenceLab 走 IReadOnlyList 屬性＋OnPropertyChanged（與下方既有背景的 LoadUsermodeFacts 同一
        // 信任等級），ObservableCollection 的 Facts/Changes 不在此路徑改動。
        await Task.Run(() => LoadDriverBackedEvidence(vm)).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        // ACPI 表清單（usermode 列舉，不需驅動；BERT/HEST/SRAT/DMAR 的有無即是平台能力的指紋）——
        // 已移進 EvidenceCollection.LoadUsermodeFacts（GUI 與 CLI 同一個組合點）。

        // TPM 量測開機鏈＋log 重放比對＋虛擬化三態：TBS／WMI／服務查詢整段背景（順序維持原碼——
        // LoadTpm 的交叉事實語意依賴這個次序，不重排）。
        try { await Task.Run(() => vm.EvidenceLab.LoadTpm()).ConfigureAwait(false); }
        catch { /* TPM 為附加功能，讀不到由三態標示 */ }
        cancellationToken.ThrowIfCancellationRequested();

        try { await Task.Run(() => vm.EvidenceLab.LoadTpmReplay()).ConfigureAwait(false); }
        catch { /* 重放為附加功能，讀不到由三態標示 */ }
        cancellationToken.ThrowIfCancellationRequested();

        // NUMA 拓撲與記憶體攻擊面聲明（usermode）——已移進 EvidenceCollection.LoadUsermodeFacts。

        // 虛擬化平台三態（CPUID ＋ 選用功能 ＋ 服務狀態；usermode 唯讀）。
        try { await Task.Run(() => vm.EvidenceLab.LoadVirtualization()).ConfigureAwait(false); }
        catch { /* 虛擬化狀態為附加功能，讀不到由三態標示 */ }
        cancellationToken.ThrowIfCancellationRequested();

        // 系統與軟體層（WP15：Windows Update 歷史等，usermode；WUA COM 查詢可能數秒，放背景）。
        try { await Task.Run(() => vm.EvidenceLab.LoadSoftwareFacts()).ConfigureAwait(false); }
        catch { /* 軟體層為附加功能，讀不到由三態標示 */ }
        cancellationToken.ThrowIfCancellationRequested();

        // 儲存可靠性計數器（WMI MSFT_StorageReliabilityCounter，usermode、免管理員；WMI 查詢可能數秒，放背景）。
        // 與 CLI 共用 EvidenceCollection.LoadUsermodeFacts 這一個入口——先前這一組事實接進了 AllFacts
        // 與報告匯出，卻沒有任何地方呼叫載入，等於在真實 App 裡永遠看不到它。
        long? knowledgeGeneration = null;
        try { knowledgeGeneration = await Task.Run(() => EvidenceCollection.LoadUsermodeFactsDeferred(vm.EvidenceLab)).ConfigureAwait(false); }
        catch { /* 儲存可靠性為附加功能，讀不到由三態標示 */ }
        cancellationToken.ThrowIfCancellationRequested();

        // 基線學習（Vol 2 批次 C／BL-001/004/007）：吃歷史倉的分鐘級序列算本機自己的分位數模型。
        // 這一支不能放進 LoadUsermodeFacts——那個入口是「不需驅動的來源」的組合點，而歷史倉住在
        // MainViewModel 上（有狀態、由心跳取樣）；把它從外面當參數拿進來，才不必讓組合點去碰 UI 的狀態。
        try
        {
            var to = DateTime.UtcNow;
            await Task.Run(() => vm.EvidenceLab.LoadBaselineLearningFromHistory(
                () => vm.History.Query(to.AddDays(-30), to), cancellationToken))
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch { /* 來源失敗由共用入口發布本次 ReadError；取消不發布新結果。 */ }

        try
        {
            // CPU-Z 子行程（spawn＋等報告，10 餘秒）：等待與解析整段背景。
            var report = await SpdScanRunner.RunExternalAsync(
                () => CpuzReportService.ReadAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
            if (report is null)
            {
                await OnUiAsync(ui, () => vm.SpdReadStatusText +=
                    "\n原生 SPD 工作尚未結束，已略過 CPU-Z 硬體報告。").ConfigureAwait(false);
            }
            else
            {
            cancellationToken.ThrowIfCancellationRequested();

            // 報告套用（含 StatusText 與 SpdModules 的退回判斷）回 UI——原碼這些寫入本就在 UI 執行緒。
            await OnUiAsync(ui, () =>
            {
                // 時序（含次要時序），沿用既有繫結物件
                vm.Timings = HardwareReadingPriority.ResolveMemory(
                    BuildNativeTimings(vm), BuildWmiTimings(vm.Modules), report.Timings);
                vm.Timings.RaiseAll();

                // 主機板廠商 CPU-Z 常只給代碼，以 WMI 值補入後再指派（讓 Brand 解析正確）
                if (report.Board.Vendor == "—" && vm.System.BoardVendor != "—")
                    report.Board.Vendor = vm.System.BoardVendor;
                if (report.Board.Model == "—" && vm.System.BoardModel != "—")
                    report.Board.Model = vm.System.BoardModel;

                vm.CpuDetail = HardwareReadingPriority.ResolveCpu(
                    HardwareReadingPriority.ReadNativeCpu(vm), vm.Cpu, report.Cpu);
                vm.Mainboard = report.Board;
                vm.CpuzSpdModules = report.Spd;
                if (vm.DirectSpdReads.Count + vm.DirectSpdReads5.Count == 0)
                {
                    if (report.Spd.Count > 0)
                    {
                        vm.SpdModules = report.Spd;
                        vm.SpdReadStatusText += "\n深度資料來源：CPU-Z 報告（原生 SPD 直讀未取得模組）。";
                    }
                    else
                    {
                        vm.SpdReadStatusText += "\nCPU-Z 報告也沒有 SPD 模組資料；上方實體模組清單仍是 Windows SMBIOS/WMI 來源。";
                    }
                }
                else if (report.Spd.Count > 0)
                {
                    vm.SpdReadStatusText += "\nCPU-Z 獨立報告已保留供來源交叉核對。";
                }
                vm.GpuDetails = report.Gpus;

                if (vm.Live is not null)
                    vm.StatusText = ReadyText(vm, report.Ran);
            }).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            await OnUiAsync(ui, () => vm.SpdReadStatusText +=
                $"\nCPU-Z 報告讀取失敗（{ex.GetType().Name}：{ex.Message}）；上方仍為 Windows SMBIOS/WMI 資料。")
                .ConfigureAwait(false);
        }

        // GPU 硬解／編碼能力矩陣：D3D11 VideoDevice 列舉 + MFT 硬體編碼器（零特權、純 API 直讀）——
        // D3D11 裝置建立可逾百毫秒，列舉背景、套用回 UI。
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var adapters = await Task.Run(() => GpuCodecService.Probe().Adapters).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            await OnUiAsync(ui, () => vm.GpuCodecs = adapters).ConfigureAwait(false);
        }
        catch { /* 編解碼偵測為附加功能 */ }

        // 核心記憶體池細目（RAMMap 式）：Paged/Nonpaged/Standby 各優先級，零特權直讀——查詢背景。
        // PoolStandbyLabels 是 ObservableCollection：Add 必須在 UI 執行緒（原碼靠 context 彈回、現在靠 OnUiAsync 保證）。
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var pool = await Task.Run(MemoryPoolService.Read).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            await OnUiAsync(ui, () =>
            {
                vm.PoolSnapshot = pool;
                vm.PoolStandbyLabels.Clear();
                if (pool?.MemoryListsOk == true)
                    for (int p = 0; p < pool.StandbyByPriorityMB.Length; p++)
                        vm.PoolStandbyLabels.Add(MemoryPoolService.StandbyLabel(p, pool.StandbyByPriorityMB[p]));
                else vm.PoolStandbyLabels.Add("待命清單不可讀：" + (pool?.MemoryListsReason ?? "核心記憶體池查詢失敗。"));
            }).ConfigureAwait(false);
        }
        catch { /* 池細目為附加功能 */ }

        // BaselineLearning is part of AllFacts and is collected after the shared usermode phase.
        // Finalize on a worker only after the GUI extra sources; never enumerate VM UI collections.
        cancellationToken.ThrowIfCancellationRequested();
        if (knowledgeGeneration is { } generation)
            await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                EvidenceCollection.CompleteUsermodeFacts(vm.EvidenceLab, generation, cancellationToken: cancellationToken);
            }).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
    }

    internal static MemoryTimings BuildInitialMemoryTimings(IReadOnlyList<MemoryModuleInfo> modules,
                                                             bool advancedDiagnosticsEnabled)
    {
        var timings = BuildWmiTimings(modules) ?? new MemoryTimings { SourceText = "無" };
        bool hasWmiRecords = timings.SourceText == "Windows 設定速率（WMI）";
        bool hasWmiRate = hasWmiRecords && timings.DataRateText != "—";
        timings.Status = hasWmiRate
            ? advancedDiagnosticsEnabled
                ? "已由 Windows（WMI）取得目前設定速率；實際時序待 SPD 直讀或 CPU-Z 報告補充。"
                : "已由 Windows（WMI）取得目前設定速率；進階診斷關閉，未執行 SPD 直讀。"
            : hasWmiRecords
                ? advancedDiagnosticsEnabled
                    ? "Windows 已列出記憶體模組，但未提供設定速率；可由 SPD 直讀補充模組資料。"
                    : "Windows 已列出記憶體模組，但未提供設定速率；進階診斷關閉，未執行 SPD 直讀。"
                : advancedDiagnosticsEnabled
                    ? "Windows 未回報記憶體模組或設定速率；可由 SPD 直讀補充模組資料。"
                    : "Windows 未回報記憶體模組或設定速率；進階診斷關閉，未執行 SPD 直讀。";
        return timings;
    }

    internal static void ShowMemoryWmiFallback(MainViewModel vm)
    {
        vm.Timings = BuildInitialMemoryTimings(vm.Modules, vm.Settings.AdvancedDiagnosticsEnabled);
        vm.Timings.RaiseAll();
        vm.SpdReadStatusText = vm.Settings.AdvancedDiagnosticsEnabled
            ? "已載入 Windows SMBIOS/WMI 模組資料；SPD 深度讀取等待執行。"
            : "SPD 深度讀取未執行：第一級進階診斷目前關閉。模組清單與設定速率來自 Windows SMBIOS/WMI。";
    }

    /// <summary>
    /// 不靠 CPU-Z 組出一組記憶體時脈資訊。
    /// 優先序：SPD 直讀（模組原始位元組，含 JEDEC 時序）→ WMI 設定速率（只有頻率，沒有時序）。
    /// 讀不到任何東西回 null，呼叫端如實顯示「未讀到」。純函式（輸入皆為已就緒的唯讀資料）供單元測試。
    /// </summary>
    internal static MemoryTimings? BuildNativeTimings(MainViewModel vm)
    {
        // ── 來源一：SPD 直讀（DDR4；時序以 JEDEC 標準值為準，XMP 開啟時實際值可能更緊）──
        var spd = vm.DirectSpdReads.FirstOrDefault();
        if (spd is { } first)
        {
            var t = first.Decoded.Timings;
            if (t.TckMinPs > 0)
            {
                int cl = SpdTimings.ClocksAt(t.TaaPs, t.TckMinPs);
                int dataRate = t.MaxJedecDataRate;
                return new MemoryTimings
                {
                    Loaded = true,
                    IsJedecReference = true,
                    TimingFactTrust = FactTrustLevel.Derived,
                    TimingFactAvailability = FactAvailability.Present,
                    RateFactTrust = FactTrustLevel.Derived,
                    RateFactAvailability = FactAvailability.Present,
                    SourceText = "SPD 直讀（" + first.Bus + "）・JEDEC 標準值",
                    Status = "已由 SPD 直讀填入。注意：這是模組的 JEDEC 標準時序；"
                           + "若 BIOS 已開 XMP／EXPO，實際時序會比這裡更緊——完整對照仍以 CPU-Z 報告或 BIOS 為準。",
                    MemoryTypeText = "DDR4",
                    DataRateText = dataRate > 0 ? $"DDR4-{dataRate}" : "—",
                    DramFrequencyMHz = dataRate > 0 ? dataRate / 2.0 : 0,
                    CL = cl > 0 ? cl.ToString() : "—",
                    TRCD = SpdTimings.ClocksAt(t.TrcdPs, t.TckMinPs).ToString(),
                    TRP = SpdTimings.ClocksAt(t.TrpPs, t.TckMinPs).ToString(),
                    TRAS = SpdTimings.ClocksAt(t.TrasPs, t.TckMinPs).ToString(),
                    TRFC = t.Trfc1Ps > 0 ? SpdTimings.ClocksAt(t.Trfc1Ps, t.TckMinPs).ToString() : "—",
                    MemorySizeText = vm.DirectSpdReads.Count > 0
                        ? $"{vm.DirectSpdReads.Sum(r => r.Decoded.Geometry.CapacityMib) / 1024.0:0.#} GB（{vm.DirectSpdReads.Count} 條）"
                        : "—",
                };
            }
        }

        // ── 來源一之二：DDR5 SPD 直讀（同樣是模組原始位元組；解碼器未在本機驗證，標示如實）──
        var spd5 = vm.DirectSpdReads5.FirstOrDefault();
        if (spd5 is { } first5 && first5.Decoded5.TckAvgMinPs > 0)
        {
            var d5 = first5.Decoded5;
            int cl5 = SpdTimings.ClocksAt(d5.TaaPs, d5.TckAvgMinPs);
            return new MemoryTimings
            {
                Loaded = true,
                IsJedecReference = true,
                TimingFactTrust = FactTrustLevel.Derived,
                TimingFactAvailability = FactAvailability.Present,
                RateFactTrust = FactTrustLevel.Derived,
                RateFactAvailability = FactAvailability.Present,
                SourceText = "SPD 直讀（" + first5.Bus + "）・DDR5 基準時序（未在本機驗證）",
                Status = "已由 DDR5 SPD 直讀填入基準（JEDEC）時序。解碼器尚未在實機 DDR5 上驗證；"
                       + "若 BIOS 已開 XMP／EXPO，實際時序會比這裡更緊。",
                MemoryTypeText = "DDR5",
                DataRateText = d5.BaseDataRateMtS > 0 ? $"DDR5-{d5.BaseDataRateMtS}" : "—",
                DramFrequencyMHz = d5.BaseDataRateMtS > 0 ? d5.BaseDataRateMtS / 2.0 : 0,
                CL = cl5 > 0 ? cl5.ToString() : "—",
                TRCD = SpdTimings.ClocksAt(d5.TrcdPs, d5.TckAvgMinPs).ToString(),
                TRP = SpdTimings.ClocksAt(d5.TrpPs, d5.TckAvgMinPs).ToString(),
                TRAS = SpdTimings.ClocksAt(d5.TrasPs, d5.TckAvgMinPs).ToString(),
                TRFC = d5.Trfc1Ns > 0 ? SpdTimings.ClocksAt(d5.Trfc1Ns * 1000, d5.TckAvgMinPs).ToString() : "—",
                MemorySizeText = $"{vm.DirectSpdReads5.Sum(r => r.Decoded5.CapacityMib) / 1024.0:0.#} GB（{vm.DirectSpdReads5.Count} 條）",
            };
        }

        // ── 來源二：WMI（Win32_PhysicalMemory 的 ConfiguredClockSpeed＝目前設定的資料速率）──
        return BuildWmiTimings(vm.Modules);
    }

    internal static MemoryTimings? BuildWmiTimings(IReadOnlyList<MemoryModuleInfo> mods)
        => WmiMemoryTimings.Build(mods);

    /// <summary>
    /// 走 SMBus 把每條記憶體模組的 SPD 直接讀回來（背景執行緒）。任何一關過不了就回空清單。
    /// </summary>
    /// <remarks>
    /// 先以 Windows PnP 找出有限的 iMC PCI function，再逐條匯流排做硬體仲裁。
    /// 讀不到時回傳帶原因的空結果，保留已成功的其他 DIMM；不以空清單冒充正常完成。
    /// </remarks>
    private static SpdSurvey ReadSpdDirect(CancellationToken cancellationToken, Action<SpdSurvey> progress)
    {
        var notes = new List<string>();
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var bridge = WinRing0Bridge.Create();
            if (!bridge.Available)
                return new SpdSurvey([], [], [$"原生 SPD 直讀不可用：{bridge.Error}"], []);

            var buses = SpdBusFactory.Candidates(bridge, notes);
            cancellationToken.ThrowIfCancellationRequested();
            if (buses.Count == 0)
                return new SpdSurvey([], [], notes.Count > 0 ? notes : ["找不到可用的 SPD 讀取匯流排。"], []);

            using var busLock = SmbusBusLock.TryAcquire(SmbusBusLock.WellKnownName, 500, out string lockNote);
            if (busLock is null)
            {
                notes.Add(lockNote.Length > 0 ? lockNote : "SMBus 匯流排目前由其他程式使用，已放棄讀取。");
                return new SpdSurvey([], [], notes, []);
            }
            if (lockNote.Length > 0) notes.Add(lockNote);

            return SpdSurveyor.Survey(buses, notes, cancellationToken, progress);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            notes.Add($"原生 SPD 直讀中斷（{ex.GetType().Name}：{ex.Message}）。");
            return new SpdSurvey([], [], notes, []);
        }
    }

    // 首次啟動的環境自檢：略候片刻讓各引擎與感測器就緒，再於背景跑一次。
    internal static async Task RunStartupEnvCheckAsync(MainViewModel vm)
    {
        try
        {
            await Task.Delay(2500);
            if (vm.Settings.AdvancedDiagnosticsEnabled && !vm.EnvCheck.HasRun && !vm.EnvCheck.IsRunning)
                await vm.EnvCheck.RunAsync(vm);
        }
        catch { /* 環境自檢為附加功能，失敗不影響其餘功能 */ }
    }

    // 藍屏傾印：掃描為 I/O 動作，置於背景；併入事件時間軸後由時間軸自行去重與持久化。
    private static async Task ImportBsodAsync(MainViewModel vm)
    {
        try
        {
            var bsod = new BsodService();
            await Task.Run(bsod.Scan);
            vm.Events.ImportBsod(bsod);
        }
        catch { /* 傾印匯入為附加功能 */ }
    }
}

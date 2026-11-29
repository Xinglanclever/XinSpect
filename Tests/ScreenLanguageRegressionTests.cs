using System.Text.RegularExpressions;
using System.IO;
using Xunit;

namespace XinSpect.Tests;

[Collection(WpfCollection.Name)]
public sealed class ScreenLanguageRegressionTests
{
    [Fact]
    public void FourReportedScreensTranslateProductBindingsWithoutChangingSourceData()
    {
        string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            var profiles = new ProfileService(folder);
            var topology = new CpuTopology { PhysicalPackages = 2, PhysicalCores = 18, LogicalProcessors = 36, NumaNodes = 2, ProcessorGroups = 1, Smt = true };
            string[] raw = profiles.Scenes.SelectMany(s => new[] { s.Name, s.Summary, s.ActionText }.Concat(s.Details))
                .Concat(HistoryMetrics.Titles).Concat(new[] { topology.PackagesText, topology.SmtText, topology.NumaText, topology.GroupsText,
                    PmuProgrammingService.FormatNotice, RowhammerProbeService.DangerNotice, profiles.StatusText,
                    "上次使用的場景為「效能」；重新套用可再次寫入硬體。",
                    "已保留 6 筆分鐘紀錄（1.6 MB），最早 2026-11-29 13:49；秒級近況 343 點，保留 30 天",
                    "2026-11-29 13:00:00 → 14:00:00　（1 小時）",
                    "此區間沒有資料——哨兵無從判讀", "NX / DEP 資料防護", "二階位址轉譯 SLAT", "韌體虛擬化",
                    "8 × 32 KB（合計 256 KB） ・ 8-way 組關聯 ・ 64 B 快取行 ・ 每核心獨立" }).ToArray();
            var converter = ProductTextConverter.Instance;
            English(() => NoHan(raw.Select(text => (string)converter.Convert(text, typeof(string), null, System.Globalization.CultureInfo.InvariantCulture))));
            English(() =>
            {
                Assert.Equal("Quiet", profiles.Scenes[0].DisplayName);
                Assert.Equal("Performance", profiles.Scenes[2].DisplayName);
            });
            LanguageService.SetSimplifiedForTests(true);
            try
            {
                foreach (string text in raw) Assert.Equal(LanguageService.ToSimplified(text), converter.Convert(text, typeof(string), null, System.Globalization.CultureInfo.InvariantCulture));
            }
            finally { LanguageService.SetSimplifiedForTests(false); }
            foreach (string text in raw) Assert.Equal(text, converter.Convert(text, typeof(string), null, System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal("靜音", profiles.Scenes[0].Name);
            Assert.Equal("2 個", topology.PackagesText);
            English(() => Assert.Equal("使用者自訂電源計劃", converter.Convert("使用者自訂電源計劃", typeof(string), "Known", System.Globalization.CultureInfo.InvariantCulture)));
        }
        finally { Directory.Delete(folder, true); }
    }

    private static void English(Action action)
    {
        LanguageService.SetSimplifiedForTests(false);
        LanguageService.SetEnglishForTests(true);
        try { action(); }
        finally { LanguageService.SetEnglishForTests(false); }
    }
    private static void NoHan(IEnumerable<string> text)
    {
        var missing = text.Where(value => Regex.IsMatch(value, "[\u3400-\u9fff]")).Distinct().ToArray();
        Assert.True(missing.Length == 0, string.Join(Environment.NewLine, missing));
    }

    [Fact]
    public void ComputeChartDynamicAnalysisIsEnglish() => English(() =>
    {
        var service = new ComputeChartService();
        service.Metrics.Add(new ComputeMetric(LanguageService.T("顯示卡算力"), 12, "顯示卡", "TFLOPS", 12, "12 TFLOPS",
            LanguageService.Format("型號規格查表（{0}）", "NVIDIA TITAN Xp"), 100, true,
            LanguageService.T("依顯示卡型號對照 FP32 規格表的估算值，非本機實測；同型號因功耗設定與散熱不同會有差距。")));
        service.BuildAnalysis(1);
        var metric = service.Metrics[0];
        NoHan([service.AnalysisText, service.MissingText, metric.SourceText, metric.FormulaText, metric.Note]);
        Assert.Contains("NVIDIA TITAN Xp", metric.SourceText);
        service.Metrics.Add(new ComputeMetric("CPU single-core", 2, "CPU", "MOPS", 40, "40 MOPS", "Benchmark", 2000, false, ""));
        service.BuildAnalysis(2);
        NoHan([service.AnalysisText, service.MissingText]);
    });

    [Fact]
    public void CeilingStaticRowsAreEnglishIncludingComposedNotes() => English(() =>
    {
        var read = new CeilingService.Statics
        {
            Units = CeilingDecoder.DecodeRaplUnits(0xA0E03), UnitsRaw = 0xA0E03,
            PkgLimitRaw = 0x00DDFFFF00DDFFFF,
            Info = new PkgPowerInfo(165, 0, 363, true),
            Target = (110, 0, 110, true), CoreCount = 18, LpCount = 36,
            MaxNonTurbo = 24, TscHz = 2.4e9, BclkMhz = 100,
            TurboGroups = [(18, 34)], PowerCtlReadOk = true, ThrottleReadOk = true,
        };
        NoHan(CeilingService.BuildLimitRows(read).SelectMany(row => new[]
            { row.DisplayName, row.DisplayValue, row.DisplayNote, row.DisplayEvidence }));
    });

    [Fact]
    public void SimplifiedProductFieldsAndEnglishRawPayloadStayDistinct()
    {
        var row = new OsFactRow("授權通道", "OEM（隨機出廠，綁定主機板，重裝不掉但無法轉移到新機）");
        LanguageService.SetSimplifiedForTests(true);
        try
        {
            Assert.Equal("授权通道", row.DisplayKey);
            Assert.Equal(LanguageService.ToSimplified(row.Value), row.DisplayValue);
        }
        finally { LanguageService.SetSimplifiedForTests(false); }
        English(() =>
        {
            Assert.Equal("License channel", row.DisplayKey);
            Assert.Contains("OEM", row.DisplayValue);
            var raw = new OsFactRow("註冊擁有者", "使用者自訂的裝置名稱 xyz-20261128");
            Assert.Equal(raw.Value, raw.DisplayValue);
            Assert.Equal("XinSpect", AppInfo.Name);
        });
    }

    [Fact]
    public void SimplifiedCeilingRowsConvertNestedProductFragments()
    {
        LanguageService.SetSimplifiedForTests(true);
        try
        {
            var read = new CeilingService.Statics
            {
                Units = CeilingDecoder.DecodeRaplUnits(0xA0E03), UnitsRaw = 0xA0E03,
                PkgLimitRaw = 0x00DDFFFF00DDFFFF,
                Info = new PkgPowerInfo(165, 0, 363, true),
                Target = (110, 0, 110, true), CoreCount = 18, LpCount = 36,
                MaxNonTurbo = 24, TscHz = 2.4e9, BclkMhz = 100,
                TurboGroups = [(18, 34)], PowerCtlReadOk = true, ThrottleReadOk = true,
            };
            foreach (var row in CeilingService.BuildLimitRows(read))
            {
                Assert.Equal(LanguageService.ToSimplified(row.Name), row.DisplayName);
                Assert.Equal(LanguageService.ToSimplified(row.Value), row.DisplayValue);
                Assert.Equal(LanguageService.ToSimplified(row.Note), row.DisplayNote);
                Assert.Equal(LanguageService.ToSimplified(row.Evidence), row.DisplayEvidence);
            }
            const string status = "靜態讀取完成 ・ 18 顆實體核心／36 個邏輯處理器 ・ 全程唯讀，未寫入任何位元。按「開始撞牆量測」才會自己製造負載，去看實際撞到哪一面牆。";
            Assert.Equal(LanguageService.ToSimplified(status), LanguageService.ProductText(status));
            foreach (var mode in EraCalendar.GetAvailableModes(AppLanguage.Simplified))
            {
                string clock = EraCalendar.Format(new DateTime(2026, 11, 29, 10, 27, 30), mode);
                Assert.Equal(LanguageService.ToSimplified(clock), clock);
            }
        }
        finally { LanguageService.SetSimplifiedForTests(false); }
    }

    [Fact]
    public void OsActivationAndBuiltinToolsUseContextualEnglish() => English(() =>
    {
        Assert.Equal("Activated", new OsFactRow("啟用狀態", "已啟用").DisplayValue);
        Assert.Equal("Enabled", new OsFactRow("虛擬化型安全 (VBS)", "已啟用").DisplayValue);
        Assert.Equal("Services", new ToolItem { Name = "服務", Description = "", Group = "系統管理", Kind = ToolKind.System, Target = "services.msc" }.DisplayName);
        var custom = new ToolItem { Name = "服務", Description = "", Group = "自訂工具", Kind = ToolKind.CustomApp, IsCustom = true, Target = "custom.exe" };
        Assert.Equal("服務", custom.DisplayName);
    });

    [Fact]
    public void CeilingHistoryLocalizesFailuresAndAllRecordedReasons() => English(() =>
    {
        var sample = new CeilingService.Statics
        {
            Units = CeilingDecoder.DecodeRaplUnits(0xA0E03), Target = (110, 0, 110, true),
            ThrottleRaw = 127, ThrottleReadOk = true, ReasonMsr = 0x64F,
            ReasonRaw = 0xFFFFFFFF, PkgThermRaw = 0x8819FFFF,
        };
        var rows = CeilingService.BuildHistoryRows(sample)
            .Concat(CeilingService.BuildHistoryRows(sample with { ThrottleReadOk = false, ReasonMsr = 0, PkgThermRaw = 0 }))
            .Concat(CeilingService.BuildHistoryRows(sample with { ThrottleRaw = 0, ReasonRaw = 0, PkgThermRaw = 1 }))
            .Concat(CeilingService.BuildHistoryRows(sample with { Units = default, ReasonRaw = 0xFFFF0000, PkgThermRaw = 0x8819AAAA }));
        NoHan(rows.SelectMany(row => new[] { row.DisplayName, row.DisplayValue, row.DisplayNote, row.DisplayEvidence }));
        NoHan(new[]
        {
            "限制原因取自 MSR 0x64F（MSR_CORE_PERF_LIMIT_REASONS，Skylake-SP／X 位址），現值 0x00000000FFFF0000。另一個候選 0x690（用戶端位址）讀取失敗（本平台沒有這顆暫存器），不採用。",
            "限制原因取自 MSR 0x690（MSR_CORE_PERF_LIMIT_REASONS，用戶端位址），現值 0x00000000FFFF0000。另一個候選 0x64F（伺服器位址）= 0x0000000000000000，不採用。",
        }.Select(LanguageService.ProductText));
    });

    [Fact]
    public void CeilingVerdictsAndEnergyBranchesAreEnglish() => English(() =>
    {
        var baseline = new CeilingDecoder.CeilingEvidence
        {
            TargetRatio = 34, AchievedRatio = 30, BclkMhz = 100, ActiveCores = 18,
            MaxTempC = 75, ThrottleAtC = 110, TempKnown = true, WindowSec = 5,
        };
        var cases = new[]
        {
            baseline, baseline with { AchievedRatio = 0 }, baseline with { TargetRatio = 0 },
            baseline with { AchievedRatio = 34, PowerWallDisabled = true, AvxRatioDrop = 2, WidestVectorLabel = "AVX2 256 位元浮點（全核）" },
            baseline with { MaxTempC = 110 }, baseline with { NewReasons = ["熱狀態"] },
            baseline with { ThrottledSec = 0.125 }, baseline with { NewReasons = ["封裝功耗 PL1"] },
            baseline with { NewReasons = ["電流上限"] }, baseline with { NewReasons = ["VR 過熱警報"] },
            baseline with { NewReasons = ["自動 HWP"] }, baseline with { NewReasons = ["多核渦輪上限"] },
            baseline with { AvxRatioDrop = 4, WidestVectorLabel = "AVX-512 512 位元浮點（全核）" },
        };
        var text = cases.Select(CeilingDecoder.Verdict)
            .SelectMany(v => new[] { v.Headline, v.Detail }).ToList();
        foreach (var (baseRate, loadRate, baseTemp, loadTemp, known) in new[]
            { (0d, 0d, 40, 40, false), (100d, 200d, 40, 75, true), (100d, 200d, 0, 0, false),
              (100d, 101d, 40, 75, true), (100d, 101d, 40, 42, true), (100d, 101d, 0, 0, false) })
            text.Add(CeilingDecoder.ValidateEnergyCounter(baseRate, loadRate, baseTemp, loadTemp, known).Text);
        NoHan(text.Select(LanguageService.ProductText));
    });

    [Fact]
    public void CeilingWindowsLocalizeDisplayWithoutMutatingMeasurementLabels()
    {
        const string original = "AVX-512 512 位元浮點（全核）";
        var window = new CeilingWindow { Label = original, LoadNote = "34 條 512 位元浮點乘法執行緒（一般優先權）",
            TempKnown = true, MaxCoreTempC = 85, PkgTempC = 82 };
        English(() => NoHan([window.DisplayLabel, window.DisplayLoadNote, window.TempText]));
        LanguageService.SetSimplifiedForTests(true);
        try
        {
            Assert.Equal(LanguageService.ToSimplified(original), window.DisplayLabel);
            Assert.Equal(LanguageService.ToSimplified(window.LoadNote), window.DisplayLoadNote);
            Assert.Equal(LanguageService.ToSimplified(window.TempText), window.TempText);
        }
        finally { LanguageService.SetSimplifiedForTests(false); }
        Assert.Equal(original, window.Label);
        Assert.Equal(original, window.DisplayLabel);
    }
}

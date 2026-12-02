using Xunit;

namespace XinSpect.Tests;

/// <summary>合成PCI／NVMe資料與managed正式消費入口；不探測真實硬體。</summary>
public sealed class PciCoveragePowerMeaningTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 3, 0, 0, 0, TimeSpan.Zero);
    private static readonly string[] SummaryKeys =
    [
        "sb.pci.vf.summary", "sb.pci.acs.summary", "sb.pci.l1sub.summary",
        "sb.pci.dpc.summary", "sb.pci.vc.summary", "sb.pcieaer.full.summary",
    ];

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(0x34)]
    [InlineData(0x40)]
    [InlineData(0x41)]
    public void Short_legacy_inputs_never_read_past_supplied_bytes(int length)
    {
        var page = new byte[length];
        if (length > 6) page[6] = 0x10;
        if (length > 0x34) page[0x34] = 0x40;
        var inspection = PciCapabilities.Inspect(page);
        Assert.Empty(inspection.Capabilities);
        Assert.False(inspection.LegacyCoverage.IsComplete);
        Assert.False(inspection.ExtendedCoverage.IsComplete);
        Assert.Empty(PciCapabilities.Enumerate(page));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Chain_coverage_is_independent_and_positive_prefix_survives(bool badLegacy)
    {
        var p = Device();
        p[6] = 0x10; p[0x34] = 0x40; p[0x40] = 0x7F;
        p[0x41] = badLegacy ? (byte)0x40 : (byte)0;
        Write(p, 0x100, badLegacy ? 0u : 0x02001234u); // unknown ID, invalid next 0x20
        var i = PciCapabilities.Inspect(p);
        Assert.Equal(!badLegacy, i.LegacyCoverage.IsComplete);
        Assert.Equal(badLegacy, i.ExtendedCoverage.IsComplete);
        Assert.Contains(i.Capabilities, c => !c.Extended && c.Id == 0x7F);
        if (!badLegacy) Assert.Contains(i.Capabilities, c => c.Extended && c.Id == 0x1234);
        Assert.Equal(i.Capabilities.ToArray(), PciCapabilities.Enumerate(p).ToArray());
    }

    [Theory]
    [InlineData(0x100, 4096, PciCapabilityStopReason.Cycle)]
    [InlineData(0xFFC, 0x200, PciCapabilityStopReason.InsufficientData)]
    [InlineData(0xFFF, 8192, PciCapabilityStopReason.MalformedChain)]
    [InlineData(0x80, 4096, PciCapabilityStopReason.MalformedChain)]
    public void Extended_nonzero_bad_tails_are_not_normal_termination(int next, int length, PciCapabilityStopReason reason)
    {
        var p = Device(length); Write(p, 0x100, 0x1234u | ((uint)next << 20));
        var i = PciCapabilities.Inspect(p);
        Assert.Equal(reason, i.ExtendedCoverage.StopReason);
        Assert.Single(i.Capabilities);
    }

    [Fact]
    public void Normal_terminators_and_zero_id_sentinels_are_complete()
    {
        var p = Device();
        Assert.True(PciCapabilities.Inspect(p).LegacyCoverage.IsComplete);
        Assert.True(PciCapabilities.Inspect(p).ExtendedCoverage.IsComplete);
        p[6] = 0x10; p[0x34] = 0x40; // known empty legacy start
        Write(p, 0x100, 0x00001234u);
        var i = PciCapabilities.Inspect(p);
        Assert.True(i.LegacyCoverage.IsComplete); Assert.True(i.ExtendedCoverage.IsComplete);
        Assert.Single(i.Capabilities);
    }

    [Fact]
    public void Null_slot_reads_cannot_prove_six_capabilities_absent()
    {
        var facts = Collect((_, dev, _) => dev == 0 ? Device() : null);
        foreach (var key in SummaryKeys) AssertUnavailable(facts.Single(f => f.Key == key), FactAvailability.ReadError);
        Assert.Contains("讀取失敗", facts.Single(f => f.Key == "sb.pci.cap.summary").Value);
        Assert.Equal(1d, facts[0].NumericValue);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(15)]
    [InlineData(0x101)]
    public void Service_short_pages_publish_coverage_instead_of_throwing_or_absence(int length)
    {
        var facts = Collect((_, dev, _) => dev == 0 ? Device(length) : EmptySlot());
        Assert.Equal(9, facts.Count);
        foreach (var key in SummaryKeys)
        {
            var f = facts.Single(f => f.Key == key);
            Assert.Equal(FactAvailability.ReadError, f.Availability); Assert.Null(f.NumericValue);
            Assert.False(string.IsNullOrWhiteSpace(f.UnavailableReason));
            if (length >= 4) Assert.False(string.IsNullOrWhiteSpace(f.Value));
        }
    }

    [Fact]
    public void Complete_bus_zero_absence_does_not_depend_on_unrelated_legacy_chain()
    {
        var p = Device(); p[6] = 0x10; p[0x34] = 0x40; p[0x40] = 5; p[0x41] = 0x40;
        var facts = SingleDevice(p);
        foreach (var key in SummaryKeys)
        {
            var f = facts.Single(x => x.Key == key);
            AssertUnavailable(f, FactAvailability.NotApplicable);
            Assert.Contains("segment 0／bus 0", f.UnavailableReason);
        }
        Assert.Contains("legacy鏈未完成", facts[1].Value);
    }

    [Theory]
    [InlineData(0x10, "sb.pci.vf.summary")]
    [InlineData(0x0D, "sb.pci.acs.summary")]
    [InlineData(0x1E, "sb.pci.l1sub.summary")]
    [InlineData(0x1D, "sb.pci.dpc.summary")]
    [InlineData(0x02, "sb.pci.vc.summary")]
    [InlineData(0x01, "sb.pcieaer.full.summary")]
    public void Observed_header_with_truncated_body_is_not_absence(int id, string key)
    {
        var p = Device(0x104); Write(p, 0x100, (uint)id);
        var f = SingleDevice(p).Single(x => x.Key == key);
        AssertUnavailable(f, FactAvailability.ReadError);
        Assert.Contains("表頭已見", f.Value); Assert.Contains("主體短資料", f.Value);
    }

    [Fact]
    public void Decoded_positive_subset_retains_numeric_and_reports_failed_body_and_reads()
    {
        var good = Device(); Write(good, 0x100, 0x0D); // ACS zero flags is a valid decoded body
        var shortBody = Device(0x104); Write(shortBody, 0x100, 0x0D);
        var f = Collect((_, dev, _) => dev == 0 ? good : dev == 1 ? shortBody : null)
            .Single(x => x.Key == "sb.pci.acs.summary");
        Assert.Equal(FactAvailability.Present, f.Availability);
        Assert.Equal(FactTrustLevel.Measured, f.Trust);
        Assert.Equal(1d, f.NumericValue); Assert.Null(f.UnavailableReason);
        Assert.Contains("已觀察且成功解碼 1", f.Value);
        Assert.Contains("1個裝置表頭已見", f.Value);
        Assert.Contains("讀取失敗", f.Value); Assert.Contains("非完整裝置總數", f.Value);
    }

    [Fact]
    public void Malformed_extended_chain_prevents_unobserved_absence_but_retains_positive()
    {
        var p = Device(); Write(p, 0x100, 0x1000000D);
        var facts = SingleDevice(p);
        Assert.Equal(FactAvailability.Present, facts.Single(x => x.Key == "sb.pci.acs.summary").Availability);
        AssertUnavailable(facts.Single(x => x.Key == "sb.pci.vf.summary"), FactAvailability.ReadError);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Budget_limit_is_incomplete_only_if_an_originally_eligible_visit_remains(bool exactlyAtEnd)
    {
        int calls = 0;
        var p = Device(); p[0x0E] = 0x80;
        var facts = Collect((_, dev, _) =>
        {
            calls++;
            return exactlyAtEnd && dev < 24 ? EmptySlot() : p;
        });
        Assert.Equal(64d, facts[0].NumericValue);
        Assert.Equal(exactlyAtEnd ? 88 : 64, calls); // no extra probe for truncation detection
        foreach (string key in SummaryKeys) AssertUnavailable(facts.Single(f => f.Key == key),
            exactlyAtEnd ? FactAvailability.NotApplicable : FactAvailability.Unknown);
        Assert.Equal(!exactlyAtEnd, facts[1].Value.Contains("尚有原範圍候選未訪", StringComparison.Ordinal));
    }

    [Fact]
    public void Dvsec_and_msix_body_failures_remain_visible_in_inventory()
    {
        var dv = Device(0x104); Write(dv, 0x100, 0x23);
        Assert.Contains("DVSEC@0x100表頭已見，主體短資料未解碼", SingleDevice(dv)[1].Value);
        var msix = Device(0x42); msix[6] = 0x10; msix[0x34] = 0x40; msix[0x40] = 0x11;
        Assert.Contains("MSI-X表頭已見，主體短資料未解碼", SingleDevice(msix)[1].Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Aer_consumer_preserves_root_sources_from_positive_pcie_header_before_bad_tail(bool badLegacy)
    {
        var p = Device(); p[6] = 0x10; p[0x34] = 0x40; p[0x40] = 0x10;
        p[0x41] = badLegacy ? (byte)0x40 : (byte)0; p[0x42] = 0x42; // version2 root port
        Write(p, 0x100, 0x10010001); Write(p, 0x130, 5); Write(p, 0x134, 0x12340000);
        var a = PcieAer.DecodeAer(p, 0x100)!.Value;
        Assert.Equal(0u, a.FirstCorrectableSourceId); Assert.Equal(0x1234u, a.FirstUncorrectableSourceId);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(31, 32)]
    [InlineData(32, 0)]
    [InlineData(255, 0)]
    public void Npss_legal_boundaries_and_invalid_raw_values_are_distinct(byte raw, int expected)
    {
        var i = NvmePowerDecoder.InspectPowerStates(Identify(raw));
        Assert.Equal(raw, i.RawNpss); Assert.Equal(expected, i.Rows.Count);
        Assert.Equal(expected > 0, i.IsComplete);
        if (expected == 0) Assert.Null(i.DeclaredStateCount);
        else Assert.Equal(expected, i.DeclaredStateCount);
    }

    [Fact]
    public void Partial_psd_preserves_declared_count_and_checks_ranks_against_declaration()
    {
        var id = Identify(3)[..(2048 + 32 + 31)];
        id[2060] = 0xE3; id[2061] = 4; id[2062] = 1; id[2063] = 0;
        var i = NvmePowerDecoder.InspectPowerStates(id);
        Assert.Equal(4, i.DeclaredStateCount); Assert.Single(i.Rows); Assert.False(i.IsComplete);
        var r = i.Rows[0]; Assert.Equal((byte)0xE3, r.RawRelRead); Assert.Equal((byte)3, r.RelRead);
        Assert.Contains("讀取吞吐排名 第 3", r.RelativeText);
        Assert.Contains("讀取延遲原始碼 4", r.RelativeText);
        Assert.Contains("寫入吞吐排名 第 1", r.RelativeText);
        Assert.Equal(8_000u, r.ExitLatencyUs); // invalid rank never discards other fields
    }

    [Fact]
    public void Missing_npss_and_legacy_manual_rows_do_not_claim_verified_ranks()
    {
        var i = NvmePowerDecoder.InspectPowerStates(new byte[263]);
        Assert.Null(i.RawNpss); Assert.Null(i.DeclaredStateCount); Assert.Empty(i.Rows);
        var r = State(0, false, 0);
        Assert.Contains("未確認排名", r.RelativeText); Assert.DoesNotContain("排名 第", r.RelativeText);
    }

    [Theory]
    [InlineData(0, 31, null, null)]
    [InlineData(10, 31, false, null)]
    [InlineData(10, 0, true, false)]
    [InlineData(10, 1, true, true)]
    [InlineData(10, 2, true, null)]
    public void Apst_disabled_domain_and_nops_are_separate(uint idle, int target, bool? inRange, bool? nops)
    {
        var data = Feature(idle, target);
        var row = NvmePowerDecoder.ApstTable(data, 1, 3, [State(0, false, 0), State(1, true, 8000)])[0];
        Assert.Equal(idle, row.IdleMs); Assert.Equal(target, row.TargetState);
        Assert.Equal(inRange, row.TargetInRange); Assert.Equal(nops, row.TargetNonOperational);
        if (idle == 0) { Assert.Contains("此列停用", row.Text); Assert.Contains("忽略", row.Text); }
        else
        {
            Assert.Contains("APSTE啟用未知", row.Text);
            Assert.Contains(inRange == false ? "超出" : nops == false ? "不符合" : nops == true ? "宣告的非運作" : "未確認", row.Text);
        }
    }

    [Fact]
    public void Count_only_apst_api_cannot_invent_target_nops_and_short_entries_are_not_rows()
    {
        var data = Feature(0xFFFFFF, 1);
        var rows = NvmePowerDecoder.ApstTable(data[..15], 3);
        var row = Assert.Single(rows); Assert.True(row.TargetInRange); Assert.Null(row.TargetNonOperational);
        Assert.Equal(0xFFFFFFu, row.IdleMs); Assert.Contains("缺描述元", row.Text);
    }

    [Theory]
    [InlineData(499, 0, "低於")]
    [InlineData(500, 1, "一半")]
    [InlineData(3999, 1, "一半")]
    [InlineData(4000, 1, "接近")]
    [InlineData(24000, 1, "接近")]
    [InlineData(24001, 2, "三倍")]
    public void Verdict_retains_thresholds_and_discloses_measurements_without_causal_claims(double rise, int severity, string branch)
    {
        // Max EXLAT belongs to PS1; greatest state ID PS7 has a smaller exit latency.
        var states = new[] { State(1, true, 8000), State(7, true, 1000) };
        var v = NvmePowerDecoder.Verdict(states, true, [new(2000, 120 + rise), new(50, 120)]);
        Assert.Equal(severity, v.Severity); Assert.Contains(branch, v.Headline);
        Assert.Contains("基線（閒置 50 ms）120 µs", v.Detail); Assert.Contains("閒置 2000 ms", v.Detail);
        Assert.Contains("PS1", v.Detail); Assert.Contains("8 ms", v.Detail); Assert.Contains("倍", v.Detail);
        Assert.Contains("不能由量級判定", v.Detail); Assert.Contains("APSTE是否啟用", v.Detail);
        foreach (string claim in new[] { "最深", "可歸因於", "應該只降到", "光靠電源狀態解釋不了" })
            Assert.DoesNotContain(claim, v.Headline + v.Detail);
    }

    [Fact]
    public void Unknown_support_and_missing_exit_reference_remain_unknown()
    {
        var v = NvmePowerDecoder.Verdict([State(0, false, 8000)], (bool?)null, [new(0, 100), new(1000, 2000)]);
        Assert.Equal(1, v.Severity); Assert.Contains("缺少EXLAT比較基準", v.Headline);
        Assert.Contains("差值 1.9 ms", v.Detail); Assert.Contains("APST支援、啟用與本次轉換均未知", v.Detail);
    }

    [Fact]
    public async Task Service_uses_declared_apst_budget_when_psd_is_partial()
    {
        var id = Identify(3)[..(2048 + 32)];
        var s = Service(id, Feature(50, 3));
        await s.ReadAsync();
        Assert.Single(s.States); Assert.Equal(4, s.Apst.Count);
        Assert.True(s.Apst[0].TargetInRange); Assert.Null(s.Apst[0].TargetNonOperational);
        Assert.Contains("共 4", s.Status); Assert.Contains("完整解析 1", s.Status);
        Assert.Contains("短資料", s.Status); Assert.Contains("未查詢APSTE", s.ApstStatus);
        Assert.True(s.CanMeasure);
    }

    [Fact]
    public async Task Service_invalid_npss_preserves_diagnostic_and_received_feature_size()
    {
        var s = Service(Identify(200), new byte[256]); await s.ReadAsync();
        Assert.Empty(s.States); Assert.Empty(s.Apst); Assert.False(s.CanMeasure);
        Assert.Contains("200", s.Status); Assert.Contains("256 bytes", s.ApstStatus);
        Assert.DoesNotContain("共 32", s.Status);
    }

    [Fact]
    public async Task Service_unknown_feature_failure_is_not_driver_denial_and_high_ratio_is_only_warning()
    {
        var s = Service(Identify(1), null); await s.ReadAsync(); await s.MeasureAsync();
        Assert.Equal(2, s.VerdictSeverity); Assert.Equal(Severity.Warning, s.VerdictBadge);
        Assert.Contains("原因未確認", s.ApstStatus); Assert.Contains("APSTE啟用", s.ApstStatus);
        Assert.DoesNotContain("驅動不允許", s.ApstStatus); Assert.Contains("不能由量級判定", s.VerdictDetail);
    }

    private static NvmePowerService Service(byte[] id, byte[]? feature)
    {
        var s = new NvmePowerService(() => Task.FromResult(new List<SmartDriveRow>()),
            _ => Task.FromResult<(byte[]?, byte[]?)>((id, feature)),
            (_, _) => Task.FromResult<List<IdleLatencySample>?>([new(0, 100), new(2000, 120000)]));
        s.Drives.Add(new SmartDriveRow(2, "synthetic")); s.SelectedIndex = 0; return s;
    }

    private static NvmePowerStateRow State(int state, bool nops, uint exit) => new()
    {
        State = state, NonOperational = nops, ExitLatencyUs = exit,
        RelRead = 0, RelReadLatency = 0, RelWrite = 0, RelWriteLatency = 0,
    };
    private static byte[] Identify(byte raw)
    {
        var id = new byte[4096]; id[263] = raw; id[265] = 1;
        id[2051] = 2; Write(id, 2056, 8000); return id;
    }
    private static byte[] Feature(uint idle, int target)
    {
        var data = new byte[256]; BitConverter.GetBytes(((ulong)idle << 8) | ((ulong)target << 3)).CopyTo(data, 0); return data;
    }
    private static void AssertUnavailable(HardwareFact f, FactAvailability availability)
    {
        Assert.Equal(availability, f.Availability); Assert.Null(f.NumericValue);
        Assert.False(string.IsNullOrWhiteSpace(f.UnavailableReason)); Assert.False(string.IsNullOrWhiteSpace(f.Value));
    }
    private static byte[] Device(int length = 4096)
    {
        var page = new byte[length]; if (length >= 4) { page[0] = 0x86; page[1] = 0x80; } return page;
    }
    private static byte[] EmptySlot() => [0xFF, 0xFF, 0xFF, 0xFF];
    private static void Write(byte[] data, int offset, uint value) => BitConverter.GetBytes(value).CopyTo(data, offset);
    private static IReadOnlyList<HardwareFact> SingleDevice(byte[] p) => Collect((_, dev, _) => dev == 0 ? p : EmptySlot());
    private static IReadOnlyList<HardwareFact> Collect(PciCapabilityFactsService.PageReader read)
        => PciCapabilityFactsService.Collect(null!, new Mcfg(), At, read);
    private sealed class Mcfg : IAcpiTableSource
    {
        public bool Available => true; public string? UnavailableReason => null;
        public IReadOnlyList<byte[]> ReadAll()
        {
            var t = new byte[60]; "MCFG"u8.CopyTo(t); Write(t, 4, 60);
            BitConverter.GetBytes(0xE0000000ul).CopyTo(t, 44); t[55] = 0xFF;
            t[9] = unchecked((byte)-t.Sum(b => (int)b)); return [t];
        }
    }
}

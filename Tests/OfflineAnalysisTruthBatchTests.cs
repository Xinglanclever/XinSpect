using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using Xunit;
using XinSpect;

namespace XinSpect.Tests;

/// <summary>Batch regression: summary provenance, valid zero, failure states and bounded lexical-scan semantics.</summary>
public sealed class OfflineAnalysisTruthBatchTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
    private const string Private = "DO-NOT-PUBLISH-private-path-or-payload";

    [Theory]
    [InlineData(0, "of.hive", "個")]
    [InlineData(1, "of.evtx", "個")]
    [InlineData(2, "of.dump", "個")]
    [InlineData(3, "of.bcd", "項")]
    [InlineData(4, "of.raw", "個")]
    [InlineData(5, "of.diff", "項")]
    public void Missing_summary_is_not_an_observed_zero(int index, string key, string unit)
    {
        foreach (bool explicitNull in new[] { false, true })
        {
            var f = MissingSummary(index, explicitNull);
            Assert.Equal(key, f.Key);
            Assert.Equal(unit, f.Unit);
            AssertUnavailable(f, FactAvailability.NotSupported);
            Assert.Contains("未提供摘要提供者", f.UnavailableReason);
            Assert.Contains("未執行", f.UnavailableReason);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Supplied_nullable_summary_without_input_keeps_its_NA_contract(bool raw)
    {
        int calls = 0;
        var f = raw
            ? OfflineAnalysisFactsService.RawFact(At, () => { calls++; return null; })
            : OfflineAnalysisFactsService.EvtxFact(At, () => { calls++; return null; });
        Assert.Equal(1, calls);
        AssertUnavailable(f, FactAvailability.NotApplicable);
        Assert.Contains("本次未提供", f.UnavailableReason);
        Assert.Contains("未查證", f.UnavailableReason);
        Assert.DoesNotContain("沒有可讀", f.UnavailableReason);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Negative_named_counts_and_bytes_are_read_errors(int index)
    {
        HardwareFact[] invalid = index switch
        {
            0 => [OfflineAnalysisFactsService.HiveFact(At, () => (-1, 0, false)),
                  OfflineAnalysisFactsService.HiveFact(At, () => (0, -1, false))],
            1 => [OfflineAnalysisFactsService.EvtxFact(At, () => (-1, 0L, true)),
                  OfflineAnalysisFactsService.EvtxFact(At, () => (0, -1L, true))],
            2 => [OfflineAnalysisFactsService.DumpFact(At, () => (-1, false))],
            3 => [OfflineAnalysisFactsService.BcdFact(At, () => (-1, true))],
            4 => [OfflineAnalysisFactsService.RawFact(At, () => (-1, 0L, true)),
                  OfflineAnalysisFactsService.RawFact(At, () => (0, -1L, true))],
            _ => [OfflineAnalysisFactsService.DiffFact(At, () => (-1, 0, 0)),
                  OfflineAnalysisFactsService.DiffFact(At, () => (0, -1, 0)),
                  OfflineAnalysisFactsService.DiffFact(At, () => (0, 0, -1))],
        };
        foreach (var f in invalid)
        {
            AssertUnavailable(f, FactAvailability.ReadError);
            Assert.Contains("不可為負數", f.UnavailableReason);
        }
    }

    [Theory]
    [InlineData(0, FactAvailability.InsufficientPrivilege)]
    [InlineData(1, FactAvailability.ReadError)]
    [InlineData(2, FactAvailability.ReadError)]
    public void Direct_denial_is_distinct_from_wrappers_messages_and_other_failures(int kind, FactAvailability expected)
    {
        Exception[] errors = kind switch
        {
            0 => [new UnauthorizedAccessException(Private), new SecurityException(Private),
                  new Win32Exception(5, Private), new COMException(Private, unchecked((int)0x80070005))],
            1 => [new InvalidOperationException(Private, new UnauthorizedAccessException(Private)),
                  new AggregateException(Private, new SecurityException(Private))],
            _ => [new IOException(Private), new OperationCanceledException(Private),
                  new Win32Exception(6, Private), new COMException(Private, unchecked((int)0x80070006)),
                  new Exception("access denied " + Private)],
        };
        foreach (var error in errors)
        {
            HardwareFact[] facts =
            [
                OfflineAnalysisFactsService.HiveFact(At, () => throw error),
                OfflineAnalysisFactsService.EvtxFact(At, () => throw error),
                OfflineAnalysisFactsService.DumpFact(At, () => throw error),
                OfflineAnalysisFactsService.BcdFact(At, () => throw error),
                OfflineAnalysisFactsService.RawFact(At, () => throw error),
                OfflineAnalysisFactsService.DiffFact(At, () => throw error),
                OfflineAnalysisFactsService.WriteBlockFact(At, () => throw error),
            ];
            foreach (var f in facts)
            {
                AssertUnavailable(f, expected);
                Assert.DoesNotContain(Private, f.Value + f.Source + f.UnavailableReason);
            }
        }
    }

    [Fact]
    public void Genuine_zero_false_flags_and_Collect_order_are_preserved_with_one_call_each()
    {
        int[] calls = new int[7];
        var facts = OfflineAnalysisFactsService.Collect(At,
            hive: () => { calls[0]++; return (0, 0, true); },
            evtx: () => { calls[1]++; return (0, 0L, false); },
            dump: () => { calls[2]++; return (1, false); },
            bcd: () => { calls[3]++; return (0, false); },
            raw: () => { calls[4]++; return (0, 0L, false); },
            diff: () => { calls[5]++; return (0, 0, 0); },
            writeBlock: () => { calls[6]++; return (true, 3); });
        Assert.Equal(new[] { "of.hive", "of.evtx", "of.dump", "of.bcd", "of.raw", "of.diff", "of.writeblock" },
            facts.Select(f => f.Key));
        Assert.All(calls, count => Assert.Equal(1, count));
        Assert.Equal(new double?[] { 0, 0, 1, 0, 0, 0, 1 }, facts.Select(f => f.NumericValue));
        Assert.All(facts, f =>
        {
            Assert.Equal(FactAvailability.Present, f.Availability);
            Assert.Equal(f.Key == OfflineAnalysisFactsService.DiffKey ? FactTrustLevel.Derived : FactTrustLevel.Reported, f.Trust);
            Assert.Contains("提供者", f.Source);
            Assert.Null(f.UnavailableReason);
            Assert.Equal(At, f.MeasuredAtUtc);
        });
        Assert.Contains("未執行掛載", facts[0].Value);
        Assert.Contains("未執行 bcdedit", facts[3].Value);
        Assert.Contains("本摘要未開啟裸碟", facts[4].Value);
        Assert.Contains("未載入或獨立比較", facts[5].Value);
        AssertUnavailable(OfflineAnalysisFactsService.DumpFact(At, () => (0, true)), FactAvailability.NotApplicable);
    }

    [Fact]
    public void Diff_sum_widens_before_addition_instead_of_wrapping_to_zero()
    {
        var f = OfflineAnalysisFactsService.DiffFact(At, () => (int.MaxValue, int.MaxValue, 2));
        Assert.Equal(FactAvailability.Present, f.Availability);
        Assert.Equal(FactTrustLevel.Derived, f.Trust);
        Assert.Equal(4294967296d, f.NumericValue);
        Assert.Contains("Derived 只表示以 long 對三個回報計數", f.Value);
        Assert.Contains("總計 4294967296 項", f.Value);
        Assert.DoesNotContain("0 是值", f.Value);
    }

    [Fact]
    public void Missing_root_and_empty_eligible_scope_never_pass_the_scan()
    {
        var missing = OfflineAnalysisFactsService.ReadWriteBlockFact(At,
            () => "", _ => throw new InvalidOperationException("Enumeration must not run"),
            _ => throw new InvalidOperationException("Read must not run"));
        AssertUnavailable(missing, FactAvailability.NotSupported);
        Assert.Contains("未執行", missing.UnavailableReason);
        var empty = OfflineAnalysisFactsService.ReadWriteBlockFact(At,
            () => "synthetic", _ => ["Ordinary.cs", "Offline.txt"],
            _ => throw new InvalidOperationException("Ignored files must not be read"));
        AssertUnavailable(empty, FactAvailability.Unknown);
        Assert.Contains("0 個", empty.Value);
        Assert.False(string.IsNullOrWhiteSpace(empty.Value));
    }

    [Fact]
    public void Successful_lexical_scan_reports_only_completed_eligible_file_scope()
    {
        var read = new List<string>();
        var f = OfflineAnalysisFactsService.ReadWriteBlockFact(At, () => "synthetic",
            _ => ["OfflineOne.cs", "HiveTwo.cs", "Ordinary.cs", "Raw.txt"],
            path => { read.Add(path); return "class Example {}"; });
        Assert.Equal(new[] { "OfflineOne.cs", "HiveTwo.cs" }, read);
        Assert.Equal(FactAvailability.Present, f.Availability);
        Assert.Equal(FactTrustLevel.Reported, f.Trust);
        Assert.Equal(1d, f.NumericValue);
        Assert.Contains("掃描 2 個", f.Value);
        Assert.Contains("Services 目錄直接包含", f.Value);
        Assert.Contains("未命中不證明無寫入", f.Value);
        Assert.Contains("不證明工具整體安全", f.Value);
    }

    [Fact]
    public void Literal_in_a_comment_is_a_warning_and_not_proof_of_a_write_call()
    {
        var f = OfflineAnalysisFactsService.ReadWriteBlockFact(At, () => "synthetic",
            _ => ["OfflineExample.cs"], _ => "// Documentation mentions WriteAllText only.");
        AssertUnavailable(f, FactAvailability.Unknown);
        Assert.Contains("警示", f.Value);
        Assert.Contains("字串／註解亦可能命中", f.Value);
        Assert.Contains("不能由命中判定實際寫入呼叫", f.UnavailableReason);
    }

    [Fact]
    public void Scan_retains_primary_denial_and_cleanup_error_without_publishing_partial_success()
    {
        var sequence = new ScanSequence(["OfflineOne.cs"], disposeError: new IOException(Private));
        var denied = OfflineAnalysisFactsService.ReadWriteBlockFact(At, () => "synthetic", _ => sequence,
            _ => throw new UnauthorizedAccessException(Private));
        AssertUnavailable(denied, FactAvailability.InsufficientPrivilege);
        Assert.Contains("ReadText", denied.UnavailableReason);
        Assert.Contains("UnauthorizedAccessException", denied.UnavailableReason);
        Assert.Contains("Enumerator.Dispose（IOException）", denied.UnavailableReason);
        Assert.Equal(1, sequence.DisposeCalls);
        var partial = new ScanSequence(["OfflineOne.cs"], new IOException(Private), new UnauthorizedAccessException(Private));
        var failed = OfflineAnalysisFactsService.ReadWriteBlockFact(At, () => "synthetic", _ => partial, _ => "class A {}");
        AssertUnavailable(failed, FactAvailability.ReadError);
        Assert.Contains("MoveNext", failed.UnavailableReason);
        Assert.Contains("未發布部分結果", failed.UnavailableReason);
        Assert.Contains("UnauthorizedAccessException", failed.UnavailableReason);
        Assert.Equal(1, partial.DisposeCalls);
        Assert.DoesNotContain(Private, denied.UnavailableReason + failed.UnavailableReason);
    }

    [Fact]
    public void Cleanup_only_denial_is_a_read_error_and_does_not_pass_the_scan()
    {
        var sequence = new ScanSequence(["OfflineOne.cs"], disposeError: new UnauthorizedAccessException(Private));
        var f = OfflineAnalysisFactsService.ReadWriteBlockFact(At, () => "synthetic", _ => sequence, _ => "class A {}");
        AssertUnavailable(f, FactAvailability.ReadError);
        Assert.Contains("清理失敗", f.UnavailableReason);
        Assert.Contains("Enumerator.Dispose", f.UnavailableReason);
        Assert.Equal(1, sequence.DisposeCalls);
        Assert.DoesNotContain(Private, f.UnavailableReason);
    }

    [Fact]
    public void Null_scan_container_text_and_invalid_current_are_failed_reads()
    {
        HardwareFact[] facts =
        [
            OfflineAnalysisFactsService.ReadWriteBlockFact(At, () => "synthetic", _ => null!, _ => ""),
            OfflineAnalysisFactsService.ReadWriteBlockFact(At, () => "synthetic", _ => ["Offline.cs"], _ => null!),
            OfflineAnalysisFactsService.ReadWriteBlockFact(At, () => "synthetic", _ => [null!], _ => ""),
        ];
        Assert.All(facts, f => AssertUnavailable(f, FactAvailability.ReadError));
    }

    [Fact]
    public void Supplied_writeblock_counts_do_not_turn_zero_or_negative_scope_into_a_pass()
    {
        (bool Clean, int Count, FactAvailability State)[] cases =
        [(true, -1, FactAvailability.ReadError), (true, 0, FactAvailability.Unknown),
         (false, 0, FactAvailability.Unknown), (false, 2, FactAvailability.Unknown)];
        foreach (var c in cases)
        {
            int calls = 0;
            var f = OfflineAnalysisFactsService.WriteBlockFact(At, () => { calls++; return (c.Clean, c.Count); });
            Assert.Equal(1, calls);
            AssertUnavailable(f, c.State);
        }
    }

    private static HardwareFact MissingSummary(int index, bool explicitNull) => index switch
    {
        0 => explicitNull ? OfflineAnalysisFactsService.HiveFact(At, null) : OfflineAnalysisFactsService.HiveFact(At),
        1 => explicitNull ? OfflineAnalysisFactsService.EvtxFact(At, null) : OfflineAnalysisFactsService.EvtxFact(At),
        2 => explicitNull ? OfflineAnalysisFactsService.DumpFact(At, null) : OfflineAnalysisFactsService.DumpFact(At),
        3 => explicitNull ? OfflineAnalysisFactsService.BcdFact(At, null) : OfflineAnalysisFactsService.BcdFact(At),
        4 => explicitNull ? OfflineAnalysisFactsService.RawFact(At, null) : OfflineAnalysisFactsService.RawFact(At),
        _ => explicitNull ? OfflineAnalysisFactsService.DiffFact(At, null) : OfflineAnalysisFactsService.DiffFact(At),
    };

    private static void AssertUnavailable(HardwareFact fact, FactAvailability expected)
    {
        Assert.Equal(expected, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
        Assert.DoesNotContain("原本帶了數字", fact.UnavailableReason);
    }

    private sealed class ScanSequence(string[] paths, Exception? moveNextError = null, Exception? disposeError = null)
        : IEnumerable<string>, IEnumerator<string>
    {
        private int _index = -1;
        public int DisposeCalls { get; private set; }
        public string Current => paths[_index];
        object IEnumerator.Current => Current;
        public IEnumerator<string> GetEnumerator() => this;
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public bool MoveNext()
        {
            if (_index + 1 < paths.Length) { _index++; return true; }
            if (moveNextError is not null) throw moveNextError;
            return false;
        }
        public void Reset() => throw new NotSupportedException();
        public void Dispose() { DisposeCalls++; if (disposeError is not null) throw disposeError; }
    }
}

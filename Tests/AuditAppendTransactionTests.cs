using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace XinSpect.Tests;

public sealed class AuditAppendTransactionTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "xin-audit-transaction-" + Guid.NewGuid().ToString("N"));
    private string PathToLog => Path.Combine(_dir, "audit.json");
    private static readonly DateTimeOffset At = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    public AuditAppendTransactionTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static void Append(List<AuditEntry> entries, string action)
        => entries.Add(AuditLogService.Append(entries, "tester", "machine-hash", action,
            "scope", "summary", "result-hash", At));

    private static string Root()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "XinSpect.csproj"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    // This is a source-wiring guard, not a semantic/dataflow proof. Comments and strings
    // cannot satisfy it. Actual event fields and file behavior are checked below.
    [Theory]
    [InlineData("EvidenceLabService.cs", "AppendAudit", 1)]
    [InlineData("SelfIntegrityFactsService.cs", "RecordBaseline", 2)]
    public void Production_append_callers_keep_read_append_and_save_inside_Mutate(string file, string name, int appendCount)
    {
        var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(Root(), "Services", file)));
        Assert.DoesNotContain(tree.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        var method = Assert.Single(tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(m => m.Identifier.ValueText == name));
        var calls = method.DescendantNodes().OfType<InvocationExpressionSyntax>().ToArray();
        static bool AuditCall(InvocationExpressionSyntax call, string member)
            => call.Expression is MemberAccessExpressionSyntax access
                && access.Expression is IdentifierNameSyntax owner && owner.Identifier.ValueText == "AuditLogService"
                && access.Name.Identifier.ValueText == member;
        Assert.DoesNotContain(calls, c => AuditCall(c, "Load") || AuditCall(c, "Save"));
        var mutate = Assert.Single(calls.Where(c => AuditCall(c, "Mutate")));
        var update = Assert.IsType<SimpleLambdaExpressionSyntax>(mutate.ArgumentList.Arguments[1].Expression);
        string parameter = update.Parameter.Identifier.ValueText;
        var appends = calls.Where(c => AuditCall(c, "Append")).ToArray();
        Assert.Equal(appendCount, appends.Length);
        foreach (var append in appends)
        {
            Assert.Contains(update, append.Ancestors());
            Assert.Equal(parameter, Assert.IsType<IdentifierNameSyntax>(append.ArgumentList.Arguments[0].Expression).Identifier.ValueText);
            var add = Assert.IsType<InvocationExpressionSyntax>(Assert.IsType<ArgumentListSyntax>(append.Parent!.Parent!).Parent);
            var target = Assert.IsType<MemberAccessExpressionSyntax>(add.Expression);
            Assert.Equal("Add", target.Name.Identifier.ValueText);
            Assert.Equal(parameter, Assert.IsType<IdentifierNameSyntax>(target.Expression).Identifier.ValueText);
        }
        var returned = Assert.Single(update.DescendantNodes().OfType<ReturnStatementSyntax>());
        Assert.Equal(parameter, Assert.IsType<IdentifierNameSyntax>(returned.Expression).Identifier.ValueText);
    }

    [Fact]
    public async Task Two_Mutate_writers_preserve_both_events_and_verified_chain()
    {
        using var firstEntered = new ManualResetEventSlim();
        using var releaseFirst = new ManualResetEventSlim();
        using var secondStarted = new ManualResetEventSlim();
        var first = Task.Run(() => AuditLogService.Mutate(PathToLog, entries =>
        {
            firstEntered.Set();
            if (!releaseFirst.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException("First writer was not released.");
            Append(entries, "first");
            return entries;
        }));
        Task<List<AuditEntry>>? second = null;
        try
        {
            Assert.True(firstEntered.Wait(TimeSpan.FromSeconds(10)));
            second = Task.Run(() =>
            {
                secondStarted.Set();
                return AuditLogService.Mutate(PathToLog, entries => { Append(entries, "second"); return entries; });
            });
            Assert.True(secondStarted.Wait(TimeSpan.FromSeconds(10)));
        }
        finally { releaseFirst.Set(); }
        await first.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.NotNull(second);
        await second.WaitAsync(TimeSpan.FromSeconds(20));
        var log = AuditLogService.Load(PathToLog);
        Assert.Equal(new[] { "first", "second" }, log.Select(e => e.Action));
        Assert.True(AuditVerifier.Verify(log).Valid);
    }

    [Fact]
    public void Baseline_tmp_path_preserves_prior_event_and_exact_baseline_fields()
    {
        AuditLogService.Mutate(PathToLog, entries => { Append(entries, "prior"); return entries; });
        var prior = Assert.Single(AuditLogService.Load(PathToLog));
        var inputs = SelfIntegrityInputs.Real(auditPath: PathToLog) with
        {
            BinaryPath = Path.Combine(_dir, "sample.exe"), ConfigPath = Path.Combine(_dir, "settings.json"),
            HashFile = path => path.EndsWith(".exe", StringComparison.Ordinal) ? "binary-hash" : "config-hash"
        };
        var result = SelfIntegrityFactsService.RecordBaseline(inputs, PathToLog);
        Assert.True(result.Written, result.FailureReason);
        Assert.Contains("第 3 筆", result.Summary);
        var log = AuditLogService.Load(PathToLog);
        Assert.Equal(3, log.Count);
        Assert.Equal(prior, log[0]);
        Assert.All(log.Skip(1), e => { Assert.Equal("自我完整性基線", e.Action); Assert.Equal("self", e.MachineHash); Assert.Equal(AuditLogService.CurrentOperator(), e.Operator); });
        Assert.Equal(SelfIntegrityFactsService.SelfAuditScope, log[1].Scope);
        Assert.Equal("自身二進位 SHA-256（sample.exe）", log[1].ResultSummary);
        Assert.Equal("binary-hash", log[1].ResultHash);
        Assert.Equal(SelfIntegrityFactsService.ConfigAuditScope, log[2].Scope);
        Assert.Equal("設定檔 SHA-256", log[2].ResultSummary);
        Assert.Equal("config-hash", log[2].ResultHash);
        Assert.Equal(log[1].TimestampUtc.AddMilliseconds(1), log[2].TimestampUtc);
        Assert.True(AuditVerifier.Verify(log).Valid);
    }

    [Fact]
    public void Update_exception_before_Save_preserves_exact_file_and_releases_lock()
    {
        AuditLogService.Mutate(PathToLog, entries => { Append(entries, "prior"); return entries; });
        byte[] before = File.ReadAllBytes(PathToLog);
        Assert.Throws<InvalidOperationException>(() => AuditLogService.Mutate(PathToLog, entries =>
        {
            Append(entries, "not-committed");
            throw new InvalidOperationException("synthetic update failure");
        }));
        Assert.Equal(before, File.ReadAllBytes(PathToLog));
        AuditLogService.Mutate(PathToLog, entries => { Append(entries, "after"); return entries; });
        Assert.Equal(new[] { "prior", "after" }, AuditLogService.Load(PathToLog).Select(e => e.Action));
    }
}

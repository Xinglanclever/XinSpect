using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;
using XinSpect;

namespace XinSpect.Tests;

/// <summary>
/// 「探針預設回常數、生產入口從不傳探針」的守門（`work/deadprobe.py` 的機械化版本）。
///
/// <para>
/// 這個形狀我在 FW-024 抓過一次：<c>FwdtFact</c> 早早寫好、值裡寫著「FPDT 提供韌體自報的
/// POST 時長」，但 <c>FpdtProbe</c> 預設是 <c>() => (0, false)</c> 而生產入口從不傳探針——
/// 它在<b>每一台機器上</b>都回「本平台無 FPDT 表」，永遠。比缺鍵更糟的是它<b>看起來有實作</b>，
/// 覆蓋掃描也會算它已覆蓋。
/// </para>
/// <para>
/// 掃描全 Services 樹的常數讀取器、預設探針、常數短路、零值錯誤回退及零量測＋動態樣本數。
/// 這是語法分流，不是資料流、可達性或硬體支援證明。既存命中逐方法指紋記在
/// PROBE-WIRING-DEBT.json；pending-review 不是核准的豁免，不能算已實作。
/// 安全拒絕後端與成功狀態布林也可能命中，需逐案核實。舊閘門測試保留於下。
/// </para>
/// </summary>
public class ProbeWiringGuardTests
{
    internal sealed record Finding(string File, string Member, string Rule, string Fingerprint);

    // Syntax-only triage, not reachability or measurement proof. Scan every service,
    // including subdirectories, rather than pinning only one historical example.
    internal static IEnumerable<Finding> Scan(string file, string source, params string[] preprocessorSymbols)
        => ScanCore(file, source, preprocessorSymbols).Distinct()
            .OrderBy(f => f.File, StringComparer.Ordinal).ThenBy(f => f.Member, StringComparer.Ordinal)
            .ThenBy(f => f.Rule, StringComparer.Ordinal).ThenBy(f => f.Fingerprint, StringComparer.Ordinal);

    private static IEnumerable<Finding> ScanCore(string file, string source, string[] preprocessorSymbols)
    {
        // Explicit parse symbols permit targeted configuration checks; the service guard below
        // still scans the default parse only. This does not enumerate compiled configurations.
        var tree = CSharpSyntaxTree.ParseText(source,
            CSharpParseOptions.Default.WithPreprocessorSymbols(preprocessorSymbols));
        Assert.DoesNotContain(tree.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        foreach (var method in tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>())
        {
            foreach (var finding in ScanMember(file, Owner(method) + "." + method.Identifier.ValueText,
                         method, method.ExpressionBody?.Expression, method.Body,
                         method.Identifier.ValueText.StartsWith("Read", StringComparison.Ordinal)))
                yield return finding;
        }
        foreach (var property in tree.GetRoot().DescendantNodes().OfType<PropertyDeclarationSyntax>())
        {
            string member = Owner(property) + "." + property.Identifier.ValueText;
            bool reader = property.Identifier.ValueText.StartsWith("Read", StringComparison.Ordinal);
            if (property.ExpressionBody is { } arrow)
                foreach (var finding in ScanMember(file, member + ".get", property,
                             arrow.Expression, null, reader))
                    yield return finding;
            if (property.AccessorList is { } list)
                foreach (var accessor in list.Accessors)
                    foreach (var finding in ScanMember(file, member + "." + accessor.Keyword.ValueText,
                                 property, accessor.ExpressionBody?.Expression, accessor.Body,
                                 reader && accessor.IsKind(SyntaxKind.GetAccessorDeclaration)))
                        yield return finding;
        }
    }

    private static string Owner(SyntaxNode node)
        => string.Join(".", node.Ancestors().OfType<TypeDeclarationSyntax>()
            .Reverse().Select(t => t.Identifier.ValueText));

    private static IEnumerable<SyntaxNode> OwnedNodes(SyntaxNode node)
        => node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax
            ? Enumerable.Empty<SyntaxNode>()
            : node.DescendantNodes(n => n is not AnonymousFunctionExpressionSyntax
                && n is not LocalFunctionStatementSyntax);

    private static IEnumerable<Finding> ScanMember(string file, string member, SyntaxNode declaration,
        ExpressionSyntax? expressionBody, BlockSyntax? blockBody, bool reader)
    {
        // Preserve the R388 method fingerprint. Property accessors deliberately share the
        // entire property's fingerprint, so changing its companion accessor forces review.
        string fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            declaration.WithoutTrivia().NormalizeWhitespace().ToFullString()))).ToLowerInvariant();
        var body = (SyntaxNode?)expressionBody ?? blockBody;
        if (body is null) yield break;
        var nodes = new[] { body }.Concat(OwnedNodes(body)).ToArray();
        var returns = expressionBody is not null ? new[] { expressionBody }
            : nodes.OfType<ReturnStatementSyntax>().Select(r => r.Expression).OfType<ExpressionSyntax>().ToArray();
        if (reader)
        {
            if (returns.Length > 0 && returns.All(Constant))
                yield return new(file, member, "constant-reader", fingerprint);
            if (returns.Any(e => Unwrap(e) is TupleExpressionSyntax tuple
                    && tuple.Arguments.Count > 1 && IsZero(tuple.Arguments[0].Expression)
                    && !Constant(tuple)))
                yield return new(file, member, "zero-measurement-with-metadata", fingerprint);
            // A constant arm can hide beside a real reader in ternary/switch expressions.
            // Null/default arms are ordinary missing-value paths, as in ReadPartial below.
            // This says nothing about whether a reported arm is reachable or legitimate.
            if (returns.Where(e => Unwrap(e) is ConditionalExpressionSyntax or SwitchExpressionSyntax)
                .SelectMany(ReturnLeaves).Any(NonNullConstant))
                yield return new(file, member, "constant-reader-branch", fingerprint);
        }
        foreach (var binary in nodes.OfType<BinaryExpressionSyntax>())
            if ((binary.IsKind(SyntaxKind.LogicalAndExpression)
                    && (IsBool(binary.Left, false) || IsBool(binary.Right, false)))
                || (binary.IsKind(SyntaxKind.LogicalOrExpression)
                    && (IsBool(binary.Left, true) || IsBool(binary.Right, true))))
                yield return new(file, member, "constant-short-circuit", fingerprint);
        foreach (var coalesce in nodes.OfType<BinaryExpressionSyntax>()
                     .Where(b => b.IsKind(SyntaxKind.CoalesceExpression)))
            if (Unwrap(coalesce.Right) is LambdaExpressionSyntax lambda)
            {
                var values = lambda.ExpressionBody is { } expression ? new[] { expression }
                    : lambda.Block is { } block ? OwnedNodes(block).OfType<ReturnStatementSyntax>()
                        .Select(r => r.Expression).OfType<ExpressionSyntax>().ToArray() : [];
                if (values.Length > 0 && values.SelectMany(ReturnLeaves).All(Constant))
                    yield return new(file, member, "constant-default-probe", fingerprint);
            }
        foreach (var clause in nodes.OfType<CatchClauseSyntax>())
            if (OwnedNodes(clause.Block).OfType<ReturnStatementSyntax>()
                .Any(r => r.Expression is { } e && ZeroAggregate(e)))
                yield return new(file, member, "zero-on-error", fingerprint);
    }

    private static IEnumerable<ExpressionSyntax> ReturnLeaves(ExpressionSyntax expression)
        => Unwrap(expression) switch {
            ConditionalExpressionSyntax c => ReturnLeaves(c.WhenTrue).Concat(ReturnLeaves(c.WhenFalse)),
            SwitchExpressionSyntax s => s.Arms.SelectMany(a => ReturnLeaves(a.Expression)),
            _ => new[] { expression },
        };

    private static bool NonNullConstant(ExpressionSyntax expression)
    {
        var e = Unwrap(expression);
        return e is CastExpressionSyntax cast ? NonNullConstant(cast.Expression)
            : !e.IsKind(SyntaxKind.NullLiteralExpression) && !e.IsKind(SyntaxKind.DefaultLiteralExpression)
                && e is not DefaultExpressionSyntax && Constant(e);
    }

    private static ExpressionSyntax Unwrap(ExpressionSyntax e)
        => e is ParenthesizedExpressionSyntax p ? Unwrap(p.Expression) : e;

    private static bool IsBool(ExpressionSyntax e, bool value)
        => Unwrap(e).IsKind(value ? SyntaxKind.TrueLiteralExpression : SyntaxKind.FalseLiteralExpression);

    private static bool IsZero(ExpressionSyntax e)
        => Unwrap(e) is LiteralExpressionSyntax l && l.IsKind(SyntaxKind.NumericLiteralExpression)
            && Convert.ToDouble(l.Token.Value, System.Globalization.CultureInfo.InvariantCulture) == 0;

    private static bool ZeroAggregate(ExpressionSyntax e)
    {
        var args = Unwrap(e) switch {
            TupleExpressionSyntax t => t.Arguments,
            ImplicitObjectCreationExpressionSyntax n => n.ArgumentList.Arguments,
            ObjectCreationExpressionSyntax n when n.ArgumentList is not null => n.ArgumentList.Arguments,
            _ => default,
        };
        return args.Count > 0 && args.All(a => IsZero(a.Expression));
    }

    private static bool Constant(ExpressionSyntax expression)
    {
        var e = Unwrap(expression);
        return e switch
        {
            LiteralExpressionSyntax => true,
            DefaultExpressionSyntax => true,
            PrefixUnaryExpressionSyntax p => Constant(p.Operand),
            TupleExpressionSyntax t => t.Arguments.All(a => Constant(a.Expression)),
            ImplicitObjectCreationExpressionSyntax n => n.Initializer is null
                && n.ArgumentList.Arguments.All(a => Constant(a.Expression)),
            ObjectCreationExpressionSyntax n => n.Initializer is null && n.ArgumentList is { } args
                && args.Arguments.All(a => Constant(a.Expression)),
            CastExpressionSyntax c => Constant(c.Expression),
            _ => false,
        };
    }

    private static string Root()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "XinSpect.csproj"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    [Fact]
    public void Scanner_catches_constant_readers_and_defaults_but_ignores_comments_and_real_readers()
    {
        const string source = """
            class P {
              object ReadZero() => new S(0, 0);
              object ReadNull() { return null; }
              bool ReadDisabled() { return Enabled && false; }
              object Fact(System.Func<object> probe = null) => (probe ?? (() => (0, 0)))();
              object ReadReal() => ReadHardware();
              object ReadPartial() { try { return ReadHardware(); } catch { return null; } }
              object ReadFakeSamples() => (0, System.Environment.ProcessorCount);
              object ReadFailed() { try { return ReadHardware(); } catch { return new S(0, 0); } }
              // object ReadComment() => new S(0, 0);
              string Text() => "object ReadText() => new S(0, 0);";
            }
            """;
        var findings = Scan("synthetic.cs", source).ToArray();
        Assert.Equal(6, findings.Length);
        Assert.Contains(findings, f => f.Member == "P.ReadZero" && f.Rule == "constant-reader");
        Assert.Contains(findings, f => f.Member == "P.ReadNull" && f.Rule == "constant-reader");
        Assert.Contains(findings, f => f.Member == "P.ReadDisabled" && f.Rule == "constant-short-circuit");
        Assert.Contains(findings, f => f.Member == "P.Fact" && f.Rule == "constant-default-probe");
        Assert.Contains(findings, f => f.Member == "P.ReadFakeSamples" && f.Rule == "zero-measurement-with-metadata");
        Assert.Contains(findings, f => f.Member == "P.ReadFailed" && f.Rule == "zero-on-error");
    }

    [Fact]
    public void Service_library_probe_findings_match_recorded_debt_without_silent_growth()
    {
        string root = Root();
        var findings = Directory.EnumerateFiles(Path.Combine(root, "Services"), "*.cs", SearchOption.AllDirectories)
            .SelectMany(p => Scan(Path.GetRelativePath(root, p).Replace('\\', '/'), File.ReadAllText(p)))
            .Distinct().OrderBy(f => f.File, StringComparer.Ordinal).ThenBy(f => f.Member, StringComparer.Ordinal)
            .ThenBy(f => f.Rule, StringComparer.Ordinal).ThenBy(f => f.Fingerprint, StringComparer.Ordinal).ToArray();
        Console.WriteLine(JsonSerializer.Serialize(findings));
        // Optional audit export runs before debt equality assertions, retaining newly found
        // candidates when the guard correctly fails. The caller selects a fresh local path.
        if (Environment.GetEnvironmentVariable("XINSPECT_PROBE_FINDINGS_EXPORT") is { Length: > 0 } export)
            File.WriteAllText(export, JsonSerializer.Serialize(findings, new JsonSerializerOptions { WriteIndented = true }));
        // R389 repaired-family gate. PlatformGovernanceFactsService is intentionally absent:
        // its three unrelated ReadRas/ReadUwp/ReadVrr candidates remain live debt below,
        // alongside R390's reviewed lazy WMI enumerator factory syntax finding.
        string[] repairedFamilies =
        [
            "Services/FinalInventoryFactsService.cs",
            "Services/MeasurementMethodologyFactsService.cs",
            "Services/NetworkSecurityInventoryFactsService.cs",
            "Services/EngineeringGovernance2FactsService.cs",
            "Services/UserExperience2FactsService.cs",
            "Services/LifecycleMaintenanceFactsService.cs",
            "Services/DeepBenchMethodology2FactsService.cs",
            "Services/PlatformReconciliationFactsService.cs",
            "Services/PlatformDeepDiveFactsService.cs",
            "Services/StorageDeepFactsService.cs",
            "Services/BootTimingFactsService.cs",
            "Services/SpdConsistencyAuditService.cs",
            "Services/EcamAerService.cs",
            "Services/PciCapabilityFactsService.cs",
            "Services/SelfIntegrityFactsService.cs",
            "Services/EvidenceLabService.cs",
        ];
        Assert.DoesNotContain(findings, f => repairedFamilies.Contains(f.File, StringComparer.Ordinal));
        Assert.Equal(
            new[]
            {
                ("PlatformGovernanceFactsService.ReadDriverSignatureStates", "constant-reader", "01cd1b661d8242c8f96bc266574ef2dbcf4ad2f21137161d1e0ef6206da24211"),
                ("PlatformGovernanceFactsService.ReadRas", "constant-reader", "fc4a636fcd3f9aab53b265d8bb5d5f79ce6b772156678512d7071d81a8bd4cde"),
                ("PlatformGovernanceFactsService.ReadUwp", "constant-reader", "a667b35bfcf96c0f18119f668fced9db1cbb1681e1a3855fbd1d51116dc9da71"),
                ("PlatformGovernanceFactsService.ReadVrr", "constant-reader", "c44e75d706af918300aa3817dd1452e96b503e2a8d3ee2f770c2a7fe90c3da00"),
            },
            findings.Where(f => f.File == "Services/PlatformGovernanceFactsService.cs")
                .Select(f => (f.Member, f.Rule, f.Fingerprint)));
        Assert.DoesNotContain(findings, f => f.File is "Services/FinalInventoryFactsService.cs"
            or "Services/MeasurementMethodologyFactsService.cs" or "Services/NetworkSecurityInventoryFactsService.cs");
        var path = Path.Combine(root, "docs", "ULTIMATE-10000", "PROBE-WIRING-DEBT.json");
        var reviewed = JsonSerializer.Deserialize<ReviewedFinding[]>(File.ReadAllText(path))!;
        Assert.All(reviewed, r => Assert.False(string.IsNullOrWhiteSpace(r.Reason)));
        Assert.All(reviewed, r => Assert.Contains(r.Status, new[] { "pending-review", "by-design" }));
        Assert.Equal(reviewed.Length, reviewed.Select(r => new Finding(r.File, r.Member, r.Rule, r.Fingerprint)).Distinct().Count());
        Assert.Equal(reviewed.Select(r => new Finding(r.File, r.Member, r.Rule, r.Fingerprint))
            .OrderBy(f => f.File, StringComparer.Ordinal).ThenBy(f => f.Member, StringComparer.Ordinal)
            .ThenBy(f => f.Rule, StringComparer.Ordinal).ThenBy(f => f.Fingerprint, StringComparer.Ordinal), findings);
    }

    internal sealed record ReviewedFinding(string File, string Member, string Rule, string Fingerprint, string Status, string Reason);

    /// <summary>
    /// 明文豁免：這些鍵的「讀取器」刻意是常數，因為它們陳述的是<b>意圖或閘門狀態</b>，
    /// 而不是可量測的機器事實。每一條都要寫得出理由。
    /// </summary>
    private static readonly (string Key, string Why)[] ConstantByDesign =
    [
        ("dl.stack", "崩潰堆疊閘門（DL-004）：只宣告同意狀態；本版無擷取實作，"
                   + "閘門本身就是這把鍵的全部語意——有實作卻不宣告才是不誠實。"),
    ];

    [Fact]
    public void 閘門型豁免都寫了理由()
    {
        foreach (var (key, why) in ConstantByDesign)
        {
            Assert.False(string.IsNullOrWhiteSpace(key));
            Assert.True(why.Length >= 30, $"{key} 的豁免理由太短，等於沒寫");
        }
    }

    /// <summary>
    /// 這條測的是「豁免清單還對得上實作」：如果哪天 dl.stack 長出了真的擷取器，
    /// 這條會提醒把豁免拿掉——豁免不該在能力到位後繼續留著。
    /// </summary>
    [Fact]
    public void 豁免的鍵仍然存在且仍是閘門型()
    {
        var facts = PlatformExpansionFactsService.Collect(
            new DateTimeOffset(2026, 10, 14, 12, 0, 0, TimeSpan.Zero));
        var stack = facts.SingleOrDefault(f => f.Key == "dl.stack");
        Assert.NotNull(stack);
        // 未取得同意（預設）→ NotApplicable；這是閘門型應有的樣子。
        Assert.Equal(FactAvailability.NotApplicable, stack!.Availability);
        Assert.Contains("未取得明示同意", stack.UnavailableReason);
    }

    /// <summary>
    /// 平台擴充的 MSR 型事實<b>有真實讀取器</b>（不是回常數）：
    /// 讀不到時是 InsufficientPrivilege 附原因，不是「一切正常」也不是 0。
    /// </summary>
    [Fact]
    public void MSR型事實讀不到時標權限態而不是零()
    {
        var at = new DateTimeOffset(2026, 10, 14, 12, 0, 0, TimeSpan.Zero);
        // 注入「沒有 ring0」的探針，等同生產環境在無驅動時的情形。
        var smi = PlatformExpansionFactsService.SmiCstateFact(at, () => null);
        Assert.Equal(FactAvailability.InsufficientPrivilege, smi.Availability);
        Assert.Contains("不猜", smi.UnavailableReason);

        var wall = PlatformExpansionFactsService.PowerWallFact(at, () => null);
        Assert.Equal(FactAvailability.InsufficientPrivilege, wall.Availability);
        // 兩把鍵的措辭不同（一個「不猜」、一個「不宣稱沒有牆」），各自都是那個值該說的話。
        Assert.Contains("不宣稱沒有牆", wall.UnavailableReason);
    }

    /// <summary>
    /// 環境變數型事實有真實讀取器：注入探針會改變輸出，代表生產路徑讀的是真環境。
    /// </summary>
    [Fact]
    public void 環境變數型事實走真實讀取器()
    {
        var at = new DateTimeOffset(2026, 10, 14, 12, 0, 0, TimeSpan.Zero);
        // 探針回真實字串時，計數要跟著動——證明生產路徑讀的是環境而不是常數。
        // 注意 PathFact 對 machine 與 user 各呼叫探針一次，所以固定回傳會被算兩次；
        // 用「依名稱給不同值」的探針，計數才反映真實語意。
        var two = EnvironmentDiagnosticsFactsService.PathFact(at,
            name => name == "PATH" ? @"C:;C:" : null);
        Assert.Equal(2d, two.NumericValue);
        // 兩邊都讀不到 → ReadError，不是「0 段」。
        var none = EnvironmentDiagnosticsFactsService.PathFact(at, _ => null);
        Assert.Equal(FactAvailability.ReadError, none.Availability);
        Assert.Contains("不把空字串當成 0 段", none.UnavailableReason);
    }
}

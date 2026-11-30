using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace XinSpect.Tests;

/// <summary>R389 scanner regressions: synthetic syntax triage, not producer or hardware verification.</summary>
public class ProbeWiringScannerExtensionsTests
{
    [Fact]
    public void Single_parameter_and_block_defaults_are_caught_while_input_dependent_defaults_are_not()
    {
        const string source = """
            class P {
              object Simple(object probe) => probe ?? (x => (0, false));
              object Parenthesized(object probe) => probe ?? ((x) => (0, false));
              object Block(object probe) => probe ?? (x => { return (0, false); });
              object NoArguments(object probe) => probe ?? (() => { if (Enabled) return 0; return 1; });
              object ConstantArms(object probe) => probe ?? (x => Enabled ? 0 : 1);
              object Dependent(object probe) => probe ?? (x => ReadHardware(x));
              object Mixed(object probe) => probe ?? (x => { if (Enabled) return 0; return ReadHardware(x); });
              object OnlyNested(object probe) => probe ?? (x => { int Inner() => 0; throw new E(); });
            }
            """;
        var findings = ProbeWiringGuardTests.Scan("synthetic.cs", source).ToArray();
        Assert.Equal(new[] { "P.Block", "P.ConstantArms", "P.NoArguments", "P.Parenthesized", "P.Simple" },
            findings.Select(f => f.Member));
        Assert.All(findings, f => Assert.Equal("constant-default-probe", f.Rule));
    }

    [Fact]
    public void Expression_and_getter_properties_are_scanned_with_accessor_identity()
    {
        const string source = """
            class P {
              object ReadExpression => (0, false);
              object ReadGetter { get { return (0, false); } }
              object ReadArrowGetter { get => (0, false); }
              object ReadMetadata => (0, System.Environment.ProcessorCount);
              object Value => (probe ?? (x => 0))(1);
              object ReadReal => ReadHardware();
              string Label => "fixed label";
            }
            """;
        var findings = ProbeWiringGuardTests.Scan("synthetic.cs", source).ToArray();
        Assert.Equal(5, findings.Length);
        Assert.Contains(findings, f => f.Member == "P.ReadExpression.get" && f.Rule == "constant-reader");
        Assert.Contains(findings, f => f.Member == "P.ReadGetter.get" && f.Rule == "constant-reader");
        Assert.Contains(findings, f => f.Member == "P.ReadArrowGetter.get" && f.Rule == "constant-reader");
        Assert.Contains(findings, f => f.Member == "P.ReadMetadata.get" && f.Rule == "zero-measurement-with-metadata");
        Assert.Contains(findings, f => f.Member == "P.Value.get" && f.Rule == "constant-default-probe");
    }

    [Fact]
    public void Accessor_catch_and_short_circuit_rules_exclude_nested_functions()
    {
        const string source = """
            class P {
              bool Enabled { get => HardwareEnabled || true; }
              object ReadFailed { get { try { return ReadHardware(); } catch { return (0, 0); } } }
              object ReadNested { get { try { return ReadHardware(); } catch {
                System.Func<object> inner = () => { return (0, 0); };
                object Local() { return (0, 0); }
                return null;
              } } }
            }
            """;
        var findings = ProbeWiringGuardTests.Scan("synthetic.cs", source).ToArray();
        Assert.Equal(2, findings.Length);
        Assert.Contains(findings, f => f.Member == "P.Enabled.get" && f.Rule == "constant-short-circuit");
        Assert.Contains(findings, f => f.Member == "P.ReadFailed.get" && f.Rule == "zero-on-error");
    }

    [Fact]
    public void Ternary_and_switch_constant_arms_are_reported_without_claiming_the_whole_reader_is_constant()
    {
        const string source = """
            class P {
              object ReadTernary() => Enabled ? ReadHardware() : (0, false);
              object ReadSwitch() => Mode switch { 1 => ReadHardware(), _ => (0, false) };
              object ReadNested() => Enabled ? ReadHardware() : Mode switch { 1 => OtherHardware(), _ => 0 };
              object ReadProperty => Enabled ? ReadHardware() : 0;
              object ReadReal() => Enabled ? ReadHardware() : OtherHardware();
              object ReadSwitchReal() => Mode switch { 1 => ReadHardware(), _ => OtherHardware() };
              object ReadCaughtReal() { try { return Enabled ? ReadHardware() : OtherHardware(); } catch { return null; } }
              object ReadMissing() => Enabled ? ReadHardware() : null;
              object ReadDefault() => Enabled ? ReadHardware() : default(object);
              object ReadCastMissing() => Enabled ? ReadHardware() : (object)null;
            }
            """;
        var findings = ProbeWiringGuardTests.Scan("synthetic.cs", source).ToArray();
        Assert.Equal(new[] { "P.ReadNested", "P.ReadProperty.get", "P.ReadSwitch", "P.ReadTernary" },
            findings.Select(f => f.Member));
        Assert.All(findings, f => Assert.Equal("constant-reader-branch", f.Rule));
    }

    [Fact]
    public void Duplicate_syntax_matches_collapse_and_method_fingerprints_keep_R388_normalization()
    {
        const string source = """
            class P {
              bool ReadDisabled() { if (Enabled && false) return false; return OtherEnabled && false; }
              object Fact(object probe) { var a = probe ?? (x => 0); return probe ?? (x => 0); }
            }
            """;
        var findings = ProbeWiringGuardTests.Scan("synthetic.cs", source).ToArray();
        Assert.Equal(2, findings.Length);
        Assert.Equal(new[] { "P.Fact", "P.ReadDisabled" }, findings.Select(f => f.Member));
        var method = CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes()
            .OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "ReadDisabled");
        string expected = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            method.WithoutTrivia().NormalizeWhitespace().ToFullString()))).ToLowerInvariant();
        Assert.Equal(expected, findings.Single(f => f.Member == "P.ReadDisabled").Fingerprint);
        Assert.Equal(findings, ProbeWiringGuardTests.Scan("synthetic.cs", source).ToArray());
    }

    [Fact]
    public void Property_fingerprints_include_companion_accessors()
    {
        const string before = "class P { object ReadValue { get => 0; set { Store(value); } } }";
        const string after = "class P { object ReadValue { get => 0; set { OtherStore(value); } } }";
        var oldFinding = Assert.Single(ProbeWiringGuardTests.Scan("synthetic.cs", before));
        var newFinding = Assert.Single(ProbeWiringGuardTests.Scan("synthetic.cs", after));
        Assert.Equal("P.ReadValue.get", oldFinding.Member);
        Assert.Equal(oldFinding.Rule, newFinding.Rule);
        Assert.NotEqual(oldFinding.Fingerprint, newFinding.Fingerprint);
    }

    [Fact]
    public void Preprocessor_symbols_select_only_the_requested_parse_branch()
    {
        const string source = """
            class P {
            #if FAKE_READER
              object ReadValue() => (0, false);
            #else
              object ReadValue() => ReadHardware();
            #endif
            }
            """;
        Assert.Empty(ProbeWiringGuardTests.Scan("synthetic.cs", source));
        var finding = Assert.Single(ProbeWiringGuardTests.Scan("synthetic.cs", source, "FAKE_READER"));
        Assert.Equal("P.ReadValue", finding.Member);
        Assert.Equal("constant-reader", finding.Rule);
        Assert.Empty(ProbeWiringGuardTests.Scan("synthetic.cs", source, "UNRELATED_SYMBOL"));
    }

    [Fact]
    public void Method_catches_do_not_borrow_zero_returns_from_nested_functions()
    {
        const string source = """
            class P {
              object ReadNested() { try { return ReadHardware(); } catch {
                System.Func<object> inner = () => { return (0, 0); };
                object Local() { return (0, 0); }
                return null;
              } }
              object ReadDirect() { try { return ReadHardware(); } catch { return (0, 0); } }
              object Callback() => () => { try { return ReadHardware(); } catch { return (0, 0); } };
              object ReadCallback() => () => Enabled && false;
            }
            """;
        var finding = Assert.Single(ProbeWiringGuardTests.Scan("synthetic.cs", source));
        Assert.Equal("P.ReadDirect", finding.Member);
        Assert.Equal("zero-on-error", finding.Rule);
    }
}

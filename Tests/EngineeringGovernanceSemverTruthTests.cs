using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security;
using System.Text.Json;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Original public APIs and the existing measured-publication setter seam only.
/// Reads this tool's already-loaded managed assembly metadata; no default sibling probe,
/// Git process, real executable collector, filesystem inventory, network or hardware query.</summary>
public sealed class EngineeringGovernanceSemverTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 11, 0, 0, TimeSpan.Zero);
    private const string Policy = "minor＝功能批次；major＝破壞性變更";
    private const string PrivateMessage = @"fixture-private-version C:ixture-privatemetadata.txt 23384098-d9d9-427f-ae98-a00cc6c66360";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Default_ReportsThisToolsMetadataInsteadOfAStaleVersion(bool explicitNull)
    {
        var fact = explicitNull ? EngineeringGovernanceFactsService.SemverFact(At, null)
            : EngineeringGovernanceFactsService.SemverFact(At);
        AssertDefaultVersion(fact);
        Assert.Contains("AppInfo.Version", fact.Source);
        AssertSnapshotRetained(fact);
    }

    [Fact]
    public void CollectWithoutSemver_RetainsTenKeysAndNineInjectedSiblingFacts()
    {
        var facts = CollectFixed(null);
        var control = CollectFixed(() => ("fixture-major", "fixture-minor", "fixture-policy"));
        AssertKeys(facts);
        Assert.Equal(control.Where(x => x.Key != EngineeringGovernanceFactsService.SemverKey).ToArray(),
            facts.Where(x => x.Key != EngineeringGovernanceFactsService.SemverKey).ToArray());
        var fact = Assert.Single(facts.Where(x => x.Key == EngineeringGovernanceFactsService.SemverKey));
        Assert.Equal(EngineeringGovernanceFactsService.SemverFact(At), fact);
        AssertDefaultVersion(fact);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData("2", "80", "explicit older-version policy")]
    [InlineData("0", "0", "zero-version policy")]
    [InlineData("3", "03", "leading-zero policy")]
    [InlineData("unknown", "unknown", "caller explicitly reports unknown labels")]
    public void SuppliedStrings_ArePreservedIncludingZeroLeadingZerosAndLegacyUnknownLabels(
        string major, string minor, string policy)
    {
        int calls = 0;
        var fact = EngineeringGovernanceFactsService.SemverFact(At, () => { calls++; return (major, minor, policy); });
        Assert.Equal(1, calls);
        AssertReported(fact);
        Assert.Contains($"目前 major {major}、minor {minor}。政策：{policy}。", fact.Value);
        Assert.Contains("宣告", fact.Value);
        Assert.Contains("不破壞下游契約", fact.Value);
        // These are existing caller-provided strings, not a newly parsed numeric semver
        // or an Availability.Unknown branch. Do not silently replace them with this app's version.
        Assert.Equal("版號政策（唯讀宣告）", fact.Source);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("ordinary")]
    [InlineData("io")]
    [InlineData("canceled")]
    [InlineData("unauthorized")]
    [InlineData("security")]
    [InlineData("win32-denied")]
    public void SuppliedMissingOrFailure_PreservesTheExistingReadErrorContract(string kind)
    {
        int calls = 0;
        var fact = EngineeringGovernanceFactsService.SemverFact(At, () =>
        {
            calls++;
            if (kind == "null") return null;
            throw FixtureException(kind);
        });
        Assert.Equal(1, calls);
        AssertCommon(fact);
        Assert.Equal(FactAvailability.ReadError, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Equal("版號政策不可讀", fact.UnavailableReason);
        AssertPrivateMessageAbsent(fact.Value + fact.Source + fact.UnavailableReason);
        AssertSnapshotRetained(fact);
    }

    [Theory]
    [InlineData("default")]
    [InlineData("zero")]
    [InlineData("null")]
    public void ExistingMeasuredPublication_RetainsSemverInAllFactsAndUiRows(string scenario)
    {
        var facts = CollectFixed(ScenarioProvider(scenario));
        var fact = Assert.Single(facts.Where(x => x.Key == EngineeringGovernanceFactsService.SemverKey));
        var lab = new EvidenceLabService();
        EvidenceCollection.Measure(lab, "LoadEngineeringGovernance", () =>
            typeof(EvidenceLabService).GetProperty(nameof(EvidenceLabService.EngineeringGovernanceFacts))!
                .SetValue(lab, facts), budgetOverride: 0);
        AssertKeys(lab.EngineeringGovernanceFacts);
        var published = Assert.Single(lab.AllFacts.Where(x => x.Key == EngineeringGovernanceFactsService.SemverKey));
        Assert.Equal(fact, published);
        var row = Assert.Single(lab.FirmwareSecurityRows.Where(x => x.Name == fact.Name && x.Source == fact.Source));
        Assert.Equal(EvidenceFactRow.From(fact), row);
        if (scenario == "default") AssertDefaultVersion(published);
        if (fact.Availability == FactAvailability.Present) Assert.Equal(fact.Value, row.ValueText);
        else Assert.Contains(fact.UnavailableReason!, row.ValueText);
        AssertSnapshotRetained(published);
    }

    [Theory]
    [InlineData("default")]
    [InlineData("zero")]
    [InlineData("unknown")]
    [InlineData("null")]
    public void OfflinePublicCli_RetainsVersionTextAndDoesNotInventANumericVersion(string scenario)
    {
        var fact = EngineeringGovernanceFactsService.SemverFact(At, ScenarioProvider(scenario));
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int calls = 0;
        int code = CliService.Run(["--json", "evidence", "--only", EngineeringGovernanceFactsService.SemverKey],
            () => { calls++; return new[] { fact }; }, stdout, stderr);
        Assert.Equal(1, calls);
        bool present = scenario != "null";
        Assert.Equal(present ? CliService.ExitOk : CliService.ExitPartial, code);
        Assert.Equal("", stderr.ToString());
        AssertPrivateMessageAbsent(stdout.ToString());
        using var document = JsonDocument.Parse(stdout.ToString());
        Assert.Equal(present, document.RootElement.GetProperty("allPresent").GetBoolean());
        Assert.Equal(1, document.RootElement.GetProperty("totalCollected").GetInt32());
        Assert.Equal(1, document.RootElement.GetProperty("count").GetInt32());
        var row = Assert.Single(document.RootElement.GetProperty("facts").EnumerateArray());
        Assert.Equal(fact.Key, row.GetProperty("key").GetString());
        Assert.Equal(fact.Value, row.GetProperty("value").GetString());
        Assert.Equal(fact.Source, row.GetProperty("source").GetString());
        Assert.Equal(fact.Trust.ToString(), row.GetProperty("trust").GetString());
        Assert.Equal(fact.Availability.ToString(), row.GetProperty("availability").GetString());
        Assert.Equal(fact.UnavailableReason, row.GetProperty("unavailableReason").GetString());
        Assert.Equal(fact.MeasuredAtUtc, row.GetProperty("measuredAtUtc").GetDateTimeOffset());
        Assert.False(row.GetProperty("sensitive").GetBoolean());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
        if (scenario == "default")
        {
            var (major, minor) = CurrentParts();
            Assert.Contains($"目前 major {major}、minor {minor}。", row.GetProperty("value").GetString());
        }
    }

    private static (string Major, string Minor) CurrentParts()
    {
        var assembly = typeof(EngineeringGovernanceFactsService).Assembly;
        string? info = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        string expected;
        if (!string.IsNullOrWhiteSpace(info))
        {
            int plus = info.IndexOf('+');
            expected = plus > 0 ? info[..plus] : info;
        }
        else
        {
            var version = assembly.GetName().Version;
            Assert.NotNull(version);
            expected = FormattableString.Invariant($"{version.Major}.{version.Minor}.{version.Build}");
        }
        Assert.Equal(expected, AppInfo.Version);
        var parts = expected.Split('.');
        Assert.True(parts.Length >= 2, "The tested tool metadata must supply major and minor.");
        Assert.All(parts.Take(2), part => Assert.True(part.Length > 0 && part.All(c => c >= '0' && c <= '9')));
        return (parts[0], parts[1]);
    }

    private static void AssertDefaultVersion(HardwareFact fact)
    {
        var (major, minor) = CurrentParts();
        AssertReported(fact);
        Assert.Contains($"目前 major {major}、minor {minor}。政策：{Policy}。", fact.Value);
        Assert.Contains("宣告", fact.Value);
        Assert.Contains("不破壞下游契約", fact.Value);
    }

    private static void AssertCommon(HardwareFact fact)
    {
        Assert.Equal(EngineeringGovernanceFactsService.SemverKey, fact.Key);
        Assert.Equal("工程治理", fact.Category);
        Assert.Equal("版號語意凍結", fact.Name);
        Assert.Equal("", fact.Unit);
        Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.False(fact.Sensitive);
        Assert.Null(fact.NumericValue);
    }

    private static void AssertReported(HardwareFact fact)
    {
        AssertCommon(fact);
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(FactTrustLevel.Reported, fact.Trust);
        Assert.Null(fact.UnavailableReason);
    }

    private static void AssertSnapshotRetained(HardwareFact fact)
    {
        var snapshot = HardwareSnapshotService.Create("eg006-candidate", new[] { fact }, includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        var saved = Assert.Single(snapshot.Facts);
        Assert.Equal(fact.Key, saved.Key);
        Assert.Equal(fact.Category, saved.Category);
        Assert.Equal(fact.Name, saved.Name);
        Assert.Equal(fact.Value, saved.Value);
        Assert.Equal(fact.Source, saved.Source);
        Assert.Equal(fact.Unit, saved.Unit);
        Assert.Equal(fact.Trust, saved.Trust);
        Assert.Equal(fact.Sensitive, saved.Sensitive);
        Assert.Equal(fact.MeasuredAtUtc, saved.MeasuredAtUtc);
        Assert.Equal(fact.Availability, saved.Availability);
        Assert.Equal(fact.UnavailableReason, saved.UnavailableReason);
        Assert.Null(saved.NumericValue);
        string json = HardwareSnapshotService.ToJson(snapshot);
        AssertPrivateMessageAbsent(json);
        using var document = JsonDocument.Parse(json);
        var row = Assert.Single(document.RootElement.GetProperty("facts").EnumerateArray());
        Assert.Equal(fact.Value, row.GetProperty("value").GetString());
        Assert.Equal(fact.Source, row.GetProperty("source").GetString());
        Assert.Equal(fact.Trust.ToString(), row.GetProperty("trust").GetString());
        Assert.Equal(fact.MeasuredAtUtc, row.GetProperty("measuredAtUtc").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
        Assert.Equal(fact.Availability.ToString(), row.TryGetProperty("availability", out var availability)
            ? availability.GetString() : FactAvailability.Present.ToString());
        Assert.Equal(fact.UnavailableReason, row.TryGetProperty("unavailableReason", out var reason) ? reason.GetString() : null);
    }

    private static void AssertPrivateMessageAbsent(string text)
    {
        Assert.DoesNotContain("fixture-private", text);
        Assert.DoesNotContain("23384098-d9d9-427f-ae98-a00cc6c66360", text);
    }

    private static Exception FixtureException(string kind) => kind switch
    {
        "ordinary" => new InvalidOperationException(PrivateMessage),
        "io" => new IOException(PrivateMessage),
        "canceled" => new OperationCanceledException(PrivateMessage),
        "unauthorized" => new UnauthorizedAccessException(PrivateMessage),
        "security" => new SecurityException(PrivateMessage),
        "win32-denied" => new Win32Exception(5, PrivateMessage),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static EngineeringGovernanceFactsService.SemverProbe? ScenarioProvider(string scenario) => scenario switch
    {
        "default" => null,
        "zero" => () => ("0", "0", "zero-version policy"),
        "unknown" => () => ("unknown", "unknown", "caller explicitly reports unknown labels"),
        "null" => () => null,
        _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
    };

    private static IReadOnlyList<HardwareFact> CollectFixed(EngineeringGovernanceFactsService.SemverProbe? semver)
        => EngineeringGovernanceFactsService.Collect(At, latency: () => (1, 2, 3), semver: semver,
            notImpl: () => new[] { "fixture not implemented" }, keyApi: () => (10, 0),
            mixArch: () => (1, 1, false), untested: () => new[] { "fixture untested" },
            knowledge: () => ("fixture", true), hygiene: () => (5, false),
            docSingle: () => (2, 1), corpus: () => (1, true));

    private static void AssertKeys(IReadOnlyList<HardwareFact> facts)
    {
        string[] expected = ["eg.p95", "eg.semver", "eg.notimpl", "eg.keyapi", "eg.mixarch",
            "eg.untested", "eg.knowledge", "eg.hygiene", "eg.docsingle", "eg.corpus"];
        Assert.Equal(expected, facts.Select(x => x.Key).ToArray());
        Assert.Equal(10, facts.Select(x => x.Key).Distinct(StringComparer.Ordinal).Count());
    }
}

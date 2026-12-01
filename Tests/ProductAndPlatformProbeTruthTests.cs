using System.ComponentModel;
using System.IO;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.Json;
using Xunit;

namespace XinSpect.Tests;

// Candidate tests use only the original public APIs. The same bytes can run with the saved old source.
// Supplied delegates are offline fixtures, not evidence of native scans, consent enforcement or UI acceptance.
public sealed class ProductAndPlatformProbeTruthTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly string[] Keys =
    [
        ProductAndPlatformFactsService.ProcTreeKey, ProductAndPlatformFactsService.WsKey,
        ProductAndPlatformFactsService.SyscallKey, ProductAndPlatformFactsService.UiQualityKey,
        ProductAndPlatformFactsService.ShotBaselineKey, ProductAndPlatformFactsService.PageBudgetKey,
        ProductAndPlatformFactsService.PackageKey,
    ];

    [Fact]
    public void DefaultsRetainSevenKeysWithoutInventingScansOrPackagingDecisions()
    {
        var facts = ProductAndPlatformFactsService.Collect(At);
        Assert.Equal(Keys, facts.Select(f => f.Key));
        foreach (var fact in facts)
        {
            AssertUnavailable(fact, FactAvailability.NotSupported);
            Assert.Contains("未接入", fact.UnavailableReason);
        }
        AssertSnapshotPreserves(facts);
    }

    [Fact]
    public void SuppliedMissingSamplesAreUnknownWithTextAndSurviveSnapshotValidation()
    {
        int[] calls = new int[7];
        var facts = ProductAndPlatformFactsService.Collect(At,
            procTree: () => { calls[0]++; return null; }, ws: () => { calls[1]++; return null; },
            syscall: () => { calls[2]++; return null; }, uiQuality: () => { calls[3]++; return null; },
            shotBaseline: () => { calls[4]++; return null; }, pageBudget: () => { calls[5]++; return null; },
            package: () => { calls[6]++; return null; });
        Assert.All(calls, count => Assert.Equal(1, count));
        foreach (var fact in facts)
        {
            AssertUnavailable(fact, FactAvailability.Unknown);
            Assert.False(string.IsNullOrWhiteSpace(fact.Value));
        }
        AssertSnapshotPreserves(facts);
    }

    [Fact]
    public void ExplicitZeroIsStillAValueWhenTheProviderReportsActualSamplesOrADeclaration()
    {
        int[] calls = new int[7];
        var facts = ProductAndPlatformFactsService.Collect(At,
            procTree: () => { calls[0]++; return (0, 0, true); },
            ws: () => { calls[1]++; return (0, true); },
            syscall: () => { calls[2]++; return (0, 1); },
            uiQuality: () => { calls[3]++; return (0, 0); },
            shotBaseline: () => { calls[4]++; return (1, 1, true); },
            pageBudget: () => { calls[5]++; return (1, 0); },
            package: () => { calls[6]++; return (false, false, false); });
        Assert.All(calls, count => Assert.Equal(1, count));
        double[] expected = [0, 0, 0, 0, 1, 0, 0];
        for (int index = 0; index < facts.Count; index++)
        {
            Assert.Equal(FactAvailability.Present, facts[index].Availability);
            Assert.Equal(expected[index], facts[index].NumericValue);
            Assert.Equal(index < 3 ? FactTrustLevel.Measured : FactTrustLevel.Reported, facts[index].Trust);
            Assert.Equal(At, facts[index].MeasuredAtUtc);
            Assert.Contains("提供者", facts[index].Source);
        }
        AssertSnapshotPreserves(facts);
    }

    [Fact]
    public void SnapshotNotTakenAndEmptyMeasurementScopesCannotCertifySuccess()
    {
        HardwareFact[] facts =
        [
            ProductAndPlatformFactsService.ProcTreeFact(At, () => (120, 3, false)),
            ProductAndPlatformFactsService.SyscallFact(At, () => (150, 0)),
            ProductAndPlatformFactsService.ShotBaselineFact(At, () => (3, 0, true)),
            ProductAndPlatformFactsService.PageBudgetFact(At, () => (0, 0)),
        ];
        foreach (var fact in facts) AssertUnavailable(fact, FactAvailability.Unknown);
        AssertSnapshotPreserves(facts);
    }

    [Fact]
    public void ExplicitWorkingSetOptOutRetainsNotApplicableAndHidesCounts()
    {
        var fact = ProductAndPlatformFactsService.WsFact(At, () => (314159, false));
        AssertUnavailable(fact, FactAvailability.NotApplicable);
        Assert.Empty(fact.Value);
        Assert.DoesNotContain("314159", fact.UnavailableReason);
        // A denied scope is checked before counter validation; no unapproved payload is published.
        AssertUnavailable(ProductAndPlatformFactsService.WsFact(At, () => (-1, false)), FactAvailability.NotApplicable);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(13)]
    public void NegativeCountsAndNonfiniteLatenciesCannotEnterNumericEvidence(int scenario)
    {
        var fact = scenario switch
        {
            0 => ProductAndPlatformFactsService.ProcTreeFact(At, () => (-1, 0, true)),
            1 => ProductAndPlatformFactsService.ProcTreeFact(At, () => (1, -1, true)),
            2 => ProductAndPlatformFactsService.WsFact(At, () => (-1, true)),
            3 => ProductAndPlatformFactsService.SyscallFact(At, () => (double.NaN, 1)),
            4 => ProductAndPlatformFactsService.SyscallFact(At, () => (double.PositiveInfinity, 1)),
            5 => ProductAndPlatformFactsService.SyscallFact(At, () => (double.NegativeInfinity, 1)),
            6 => ProductAndPlatformFactsService.SyscallFact(At, () => (-1, 1)),
            7 => ProductAndPlatformFactsService.SyscallFact(At, () => (1, -1)),
            8 => ProductAndPlatformFactsService.UiQualityFact(At, () => (-1, 0)),
            9 => ProductAndPlatformFactsService.UiQualityFact(At, () => (0, -1)),
            10 => ProductAndPlatformFactsService.ShotBaselineFact(At, () => (-1, 1, false)),
            11 => ProductAndPlatformFactsService.ShotBaselineFact(At, () => (1, -1, false)),
            12 => ProductAndPlatformFactsService.PageBudgetFact(At, () => (-1, 0)),
            13 => ProductAndPlatformFactsService.PageBudgetFact(At, () => (1, -1)),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };
        AssertUnavailable(fact, FactAvailability.ReadError);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void ProviderFailuresPreserveDenialVersusReadErrorWithoutLeakingMessages(int kind)
    {
        const string privateMessage = "PRIVATE-PRODUCT-PROVIDER-DETAIL";
        Exception error = kind switch
        {
            0 => new UnauthorizedAccessException(privateMessage),
            1 => new SecurityException(privateMessage),
            2 => new Win32Exception(5, privateMessage),
            3 => new COMException(privateMessage, unchecked((int)0x80070005)),
            4 => ManagementAccessDenied(privateMessage),
            5 => new IOException(privateMessage),
            6 => new Win32Exception(50, privateMessage),
            7 => new OperationCanceledException(privateMessage),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        int[] calls = new int[7];
        var facts = ProductAndPlatformFactsService.Collect(At,
            procTree: () => { calls[0]++; throw error; }, ws: () => { calls[1]++; throw error; },
            syscall: () => { calls[2]++; throw error; }, uiQuality: () => { calls[3]++; throw error; },
            shotBaseline: () => { calls[4]++; throw error; }, pageBudget: () => { calls[5]++; throw error; },
            package: () => { calls[6]++; throw error; });
        Assert.All(calls, count => Assert.Equal(1, count));
        foreach (var fact in facts)
        {
            AssertUnavailable(fact, kind < 5 ? FactAvailability.InsufficientPrivilege : FactAvailability.ReadError);
            Assert.DoesNotContain(privateMessage, fact.UnavailableReason);
        }
        AssertSnapshotPreserves(facts);
    }

    [Fact]
    public void ScreenshotScalarUnitCountsBaselineFilesRatherThanLanguages()
    {
        var fact = ProductAndPlatformFactsService.ShotBaselineFact(At, () => (3, 2, false));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(2d, fact.NumericValue);
        Assert.Equal("份", fact.Unit);
        Assert.Contains("語言 3 種、基線 2 份", fact.Value);
        AssertSnapshotPreserves(new[] { fact });
    }

    [Theory]
    [InlineData(0.25, "0.25")]
    [InlineData(1e-9, "1E-09")]
    [InlineData(double.Epsilon, "4.94066E-324")]
    [InlineData(1234567890123d, "1.23457E+12")]
    [InlineData(0d, "0")]
    public void LatencyDisplayKeepsPositiveValuesVisibleWithoutClaimingMeasurementAccuracy(double median, string displayed)
    {
        var fact = ProductAndPlatformFactsService.SyscallFact(At, () => (median, 1));
        Assert.Equal(FactAvailability.Present, fact.Availability);
        Assert.Equal(median, fact.NumericValue);
        Assert.Contains("中位 " + displayed + " ns", fact.Value);
        Assert.Contains("不代表量測精度", fact.Value);
        AssertSnapshotPreserves(new[] { fact });
    }

    [Fact]
    public void SuppliedFactsRetainCountsButCannotInventMethodsPeriodsOrArtifactState()
    {
        var proc = ProductAndPlatformFactsService.ProcTreeFact(At, () => (120, 3, true));
        Assert.Equal(120d, proc.NumericValue);
        Assert.Contains("未傳入簽章", proc.Value);
        var syscall = ProductAndPlatformFactsService.SyscallFact(At, () => (150, 1000));
        Assert.Equal(150d, syscall.NumericValue);
        Assert.Contains("未提供量測起訖", syscall.Value);
        Assert.DoesNotContain("NtQSI", syscall.Source);
        var baseline = ProductAndPlatformFactsService.ShotBaselineFact(At, () => (3, 1, false));
        Assert.Equal(FactAvailability.Present, baseline.Availability);
        Assert.Equal(1d, baseline.NumericValue);
        Assert.Contains("語言 3 種、基線 1 份", baseline.Value);
        Assert.DoesNotContain("SHA-256", baseline.Value);
        Assert.Contains("需人工確認", baseline.Value);
        var package = ProductAndPlatformFactsService.PackageFact(At, () => (true, true, false));
        Assert.Equal(FactAvailability.Present, package.Availability);
        Assert.Equal(FactTrustLevel.Reported, package.Trust);
        Assert.Equal(1d, package.NumericValue);
        Assert.Contains("不假裝已決定", package.Value);
        Assert.Contains("便攜不等於零寫入", package.Value);
        Assert.Contains("不證明本機已安裝", package.Value);
        Assert.DoesNotContain("安裝模式會寫入系統目錄與登錄", package.Value);
    }

    [Fact]
    public void ExistingProductionPublicationAndSnapshotKeepAllUnsupportedKeys()
    {
        var lab = new EvidenceLabService();
        lab.LoadProductPlatform();
        Assert.Equal(Keys, lab.ProductPlatformFacts.Select(f => f.Key));
        foreach (string key in Keys)
        {
            var fact = Assert.Single(lab.AllFacts, f => f.Key == key);
            Assert.Equal(FactAvailability.NotSupported, fact.Availability);
            Assert.Null(fact.NumericValue);
        }
        AssertSnapshotPreserves(lab.ProductPlatformFacts);
    }

    private static void AssertUnavailable(HardwareFact fact, FactAvailability expected)
    {
        Assert.Equal(expected, fact.Availability);
        Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
        Assert.Null(fact.NumericValue);
        Assert.Equal(At, fact.MeasuredAtUtc);
        Assert.False(string.IsNullOrWhiteSpace(fact.UnavailableReason));
    }

    private static void AssertSnapshotPreserves(IReadOnlyList<HardwareFact> facts)
    {
        var snapshot = HardwareSnapshotService.Create("product-platform-candidate", facts, includeSensitive: false);
        Assert.Equal(0, HardwareSnapshotService.CountRejectedFacts(snapshot));
        Assert.Equal(facts.Count, snapshot.Facts.Count);
        using var document = JsonDocument.Parse(HardwareSnapshotService.ToJson(snapshot));
        var rows = document.RootElement.GetProperty("facts").EnumerateArray().ToArray();
        foreach (var fact in facts)
        {
            var row = Assert.Single(rows, r => r.GetProperty("key").GetString() == fact.Key);
            // The established JSON contract omits default Present and null reason.
            if (fact.Availability == FactAvailability.Present)
            {
                Assert.Equal(fact.Availability.ToString(), row.TryGetProperty("availability", out var state)
                    ? state.GetString() : nameof(FactAvailability.Present));
                Assert.Equal(fact.UnavailableReason, row.TryGetProperty("unavailableReason", out var reason)
                    ? reason.GetString() : null);
            }
            else
            {
                Assert.Equal(fact.Availability.ToString(), row.GetProperty("availability").GetString());
                Assert.Equal(fact.UnavailableReason, row.GetProperty("unavailableReason").GetString());
            }
            Assert.Equal(fact.Source, row.GetProperty("source").GetString());
            Assert.Equal(fact.Value, row.GetProperty("value").GetString());
            Assert.Equal(fact.Trust.ToString(), row.GetProperty("trust").GetString());
            Assert.Equal(fact.Unit, row.GetProperty("unit").GetString());
            Assert.Equal(fact.MeasuredAtUtc.ToUniversalTime(), row.GetProperty("measuredAtUtc").GetDateTimeOffset());
            if (fact.Availability == FactAvailability.Present)
                Assert.Equal(fact.NumericValue!.Value, row.GetProperty("numericValue").GetDouble());
            else
                Assert.Equal(JsonValueKind.Null, row.GetProperty("numericValue").ValueKind);
        }
    }

    private static ManagementException ManagementAccessDenied(string message)
    {
        var constructor = typeof(ManagementException).GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic, null,
            [typeof(ManagementStatus), typeof(string), typeof(ManagementBaseObject)], null)
            ?? throw new InvalidOperationException("ManagementException status constructor was not found.");
        var error = (ManagementException)constructor.Invoke([ManagementStatus.AccessDenied, message, null]);
        Assert.Equal(ManagementStatus.AccessDenied, error.ErrorCode);
        return error;
    }
}

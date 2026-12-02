using System.IO;
using System.Text.Json;
using Xunit;
using Field = XinSpect.BatteryHealthReader.Field;
using Row = XinSpect.BatteryHealthReader.Row;

namespace XinSpect.Tests;

/// <summary>All cases inject the same row/query path used by TryRead(); no WMI or native calls.</summary>
public class BatteryHealthReaderTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);

    private sealed class Queries
    {
        internal int Batteries = 1;
        internal readonly Dictionary<Field, IEnumerable<Row>> Rows = new()
        {
            [Field.Design] = new[] { new Row("A", (uint)50_000) },
            [Field.Full] = new[] { new Row("A", (uint)45_000) },
            [Field.Cycle] = new[] { new Row("A", (uint)0) },
        };
        internal readonly List<Field> Calls = [];
        internal IEnumerable<Row> Query(Field field) { Calls.Add(field); return Rows[field]; }
        internal (BatteryHealthFactsService.Sample? Sample, string? Reason) Read()
            => BatteryHealthReader.TryRead(() => Batteries, Query);
    }

    private static IReadOnlyList<HardwareFact> Facts(Queries queries)
    {
        var result = queries.Read();
        Assert.NotNull(result.Sample);
        Assert.Null(result.Reason);
        return BatteryHealthFactsService.Collect(result.Sample, At, result.Reason);
    }

    private static HardwareFact One(IReadOnlyList<HardwareFact> facts, string key)
        => Assert.Single(facts, fact => fact.Key == key);

    private static void Unscoped(IReadOnlyList<HardwareFact> facts, string reasonPart)
    {
        Assert.Equal(4, facts.Count);
        Assert.All(facts, fact =>
        {
            Assert.Equal(FactAvailability.Unknown, fact.Availability);
            Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
            Assert.Null(fact.NumericValue);
            Assert.Equal("尚未確認（無法建立單一電池範圍）", fact.Value);
            Assert.Contains(reasonPart, fact.UnavailableReason);
        });
    }

    [Fact]
    public void Single_matching_identity_preserves_capacities_wear_and_reported_zero_cycle()
    {
        var queries = new Queries();
        var facts = Facts(queries);
        Assert.Equal(new[] { Field.Design, Field.Full, Field.Cycle }, queries.Calls);
        Assert.Equal(50_000d, One(facts, BatteryHealthFactsService.DesignKey).NumericValue);
        Assert.Equal(45_000d, One(facts, BatteryHealthFactsService.FullKey).NumericValue);
        Assert.Equal(10d, One(facts, BatteryHealthFactsService.WearKey).NumericValue);
        var cycle = One(facts, BatteryHealthFactsService.CycleKey);
        Assert.Equal(FactAvailability.Present, cycle.Availability);
        Assert.Equal(FactTrustLevel.Reported, cycle.Trust);
        Assert.Equal(0d, cycle.NumericValue);
        Assert.Contains("0 次", cycle.Value);
        Assert.All(facts, fact => Assert.Null(fact.UnavailableReason));
    }

    [Fact]
    public void Positive_single_battery_values_keep_existing_behavior()
    {
        var queries = new Queries();
        queries.Rows[Field.Cycle] = [new("A", (uint)120)];
        var facts = Facts(queries);
        Assert.Equal(120d, One(facts, BatteryHealthFactsService.CycleKey).NumericValue);
        Assert.Equal(10d, One(facts, BatteryHealthFactsService.WearKey).NumericValue);
    }

    [Fact]
    public void No_battery_is_not_applicable_and_does_not_query_health_classes()
    {
        var queries = new Queries { Batteries = 0 };
        var facts = Facts(queries);
        Assert.Empty(queries.Calls);
        Assert.All(facts, fact =>
        {
            Assert.Equal(FactAvailability.NotApplicable, fact.Availability);
            Assert.Null(fact.NumericValue);
        });
    }

    [Fact]
    public void Count_failure_keeps_public_read_error_result()
    {
        var result = BatteryHealthReader.TryRead(() => throw new IOException("fixture"),
            _ => throw new InvalidOperationException("must not query"));
        Assert.Null(result.Sample);
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
        Assert.All(BatteryHealthFactsService.Collect(result.Sample, At, result.Reason),
            fact => Assert.Equal(FactAvailability.ReadError, fact.Availability));
    }

    [Fact]
    public void Multiple_batteries_have_no_arbitrary_selected_or_aggregate_scalar()
    {
        var queries = new Queries { Batteries = 2 };
        Unscoped(Facts(queries), "多顆電池");
        Assert.Empty(queries.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Reordered_multiple_identity_rows_never_form_cross_battery_twenty_percent(bool reverse)
    {
        var queries = new Queries();
        Row[] designs = [new("A", (uint)50_000), new("B", (uint)100_000)];
        Row[] full = [new("B", (uint)40_000), new("A", (uint)45_000)];
        queries.Rows[Field.Design] = reverse ? designs.Reverse() : designs;
        queries.Rows[Field.Full] = reverse ? full.Reverse() : full;
        var result = queries.Read();
        Assert.NotNull(result.Sample);
        Assert.Null(result.Sample.DesignMwh);
        Assert.Null(result.Sample.FullMwh);
        Assert.Null(result.Sample.CycleCount);
        Unscoped(BatteryHealthFactsService.Collect(result.Sample, At), "多列");
    }

    [Theory]
    [InlineData("B")]
    [InlineData("a")]
    [InlineData(" A")]
    public void Different_or_normalized_lookalike_names_are_not_proven_equal(string fullIdentity)
    {
        var queries = new Queries();
        queries.Rows[Field.Full] = [new(fullIdentity, (uint)40_000)];
        Unscoped(Facts(queries), "InstanceName 不一致");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void Missing_identity_suppresses_all_scalars_instead_of_single_row_fallback(string? identity)
    {
        var queries = new Queries();
        queries.Rows[Field.Cycle] = [new(identity, (uint)0)];
        Unscoped(Facts(queries), "缺少 InstanceName");
    }

    [Theory]
    [InlineData(45_000)]
    [InlineData(40_000)]
    public void Duplicate_identity_rows_are_ambiguous_even_if_values_match(int secondValue)
    {
        var queries = new Queries();
        queries.Rows[Field.Full] = [new("A", (uint)45_000), new("A", secondValue)];
        Unscoped(Facts(queries), "重複實例");
    }

    [Fact]
    public void Missing_full_row_preserves_known_design_and_zero_cycle_without_wear()
    {
        var queries = new Queries();
        queries.Rows[Field.Full] = [];
        var facts = Facts(queries);
        Assert.Equal(50_000d, One(facts, BatteryHealthFactsService.DesignKey).NumericValue);
        Assert.Equal(0d, One(facts, BatteryHealthFactsService.CycleKey).NumericValue);
        Assert.Equal(FactAvailability.Unknown, One(facts, BatteryHealthFactsService.FullKey).Availability);
        Assert.Null(One(facts, BatteryHealthFactsService.WearKey).NumericValue);
    }

    [Fact]
    public void All_optional_classes_missing_keep_existing_unknown_fields()
    {
        var queries = new Queries();
        foreach (Field field in Enum.GetValues<Field>()) queries.Rows[field] = [];
        Assert.All(Facts(queries), fact =>
        {
            Assert.Equal(FactAvailability.Unknown, fact.Availability);
            Assert.Null(fact.NumericValue);
        });
    }

    [Fact]
    public void Failed_optional_query_does_not_invent_cycle_zero_or_erase_other_matching_values()
    {
        var queries = new Queries();
        var result = BatteryHealthReader.TryRead(() => 1, field => field == Field.Cycle
            ? throw new IOException("unavailable class") : queries.Query(field));
        var facts = BatteryHealthFactsService.Collect(result.Sample, At, result.Reason);
        Assert.Equal(10d, One(facts, BatteryHealthFactsService.WearKey).NumericValue);
        var cycle = One(facts, BatteryHealthFactsService.CycleKey);
        Assert.Equal(FactAvailability.Unknown, cycle.Availability);
        Assert.Null(cycle.NumericValue);
    }

    [Fact]
    public void Partial_enumeration_is_discarded_and_iterator_is_disposed()
    {
        bool disposed = false;
        IEnumerable<Row> Partial()
        {
            try { yield return new("A", (uint)50_000); throw new IOException("partial fixture"); }
            finally { disposed = true; }
        }
        var queries = new Queries();
        queries.Rows[Field.Design] = Partial();
        var facts = Facts(queries);
        Assert.True(disposed);
        Assert.Null(One(facts, BatteryHealthFactsService.DesignKey).NumericValue);
        Assert.Null(One(facts, BatteryHealthFactsService.WearKey).NumericValue);
        Assert.Equal(45_000d, One(facts, BatteryHealthFactsService.FullKey).NumericValue);
    }

    [Fact]
    public void Row_limit_does_not_publish_a_prefix_and_disposes_iterator()
    {
        int yielded = 0;
        bool disposed = false;
        IEnumerable<Row> TooMany()
        {
            try { while (true) { yielded++; yield return new("A", (uint)50_000); } }
            finally { disposed = true; }
        }
        var queries = new Queries();
        queries.Rows[Field.Design] = TooMany();
        Unscoped(Facts(queries), "列數上限");
        Assert.Equal(BatteryHealthReader.MaximumRows + 1, yielded);
        Assert.True(disposed);
    }

    [Fact]
    public void Zero_capacity_and_negative_cycle_remain_unavailable()
    {
        var queries = new Queries();
        queries.Rows[Field.Design] = [new("A", 0)];
        queries.Rows[Field.Full] = [new("A", -1)];
        queries.Rows[Field.Cycle] = [new("A", -1)];
        Assert.All(Facts(queries), fact =>
        {
            Assert.Equal(FactAvailability.Unknown, fact.Availability);
            Assert.Null(fact.NumericValue);
        });
    }

    [Fact]
    public void Scope_state_survives_snapshot_without_private_identity_material()
    {
        var queries = new Queries();
        queries.Rows[Field.Design] = [new("PRIVATE_A", (uint)50_000)];
        queries.Rows[Field.Full] = [new("PRIVATE_B", (uint)40_000)];
        var facts = Facts(queries);
        Unscoped(facts, "InstanceName 不一致");
        var snapshot = HardwareSnapshotService.Create("fixture", facts, false);
        string json = HardwareSnapshotService.ToJson(snapshot);
        Assert.DoesNotContain("PRIVATE_A", json);
        Assert.DoesNotContain("PRIVATE_B", json);
        Assert.Equal(facts.Count, snapshot.Facts.Count);
        Assert.All(snapshot.Facts, fact =>
        {
            var original = One(facts, fact.Key);
            Assert.Equal(FactAvailability.Unknown, fact.Availability);
            Assert.Equal(FactTrustLevel.Unknown, fact.Trust);
            Assert.Null(fact.NumericValue);
            Assert.Equal(original.Value, fact.Value);
            Assert.Equal(original.UnavailableReason, fact.UnavailableReason);
        });
        using var document = JsonDocument.Parse(json);
        var serializedFacts = document.RootElement.GetProperty("facts");
        Assert.Equal(facts.Count, serializedFacts.GetArrayLength());
        foreach (var fact in serializedFacts.EnumerateArray())
        {
            var original = One(facts, fact.GetProperty("key").GetString()!);
            Assert.Equal("Unknown", fact.GetProperty("availability").GetString());
            Assert.Equal("Unknown", fact.GetProperty("trust").GetString());
            Assert.Equal(JsonValueKind.Null, fact.GetProperty("numericValue").ValueKind);
            Assert.Equal(original.Value, fact.GetProperty("value").GetString());
            Assert.Equal(original.UnavailableReason, fact.GetProperty("unavailableReason").GetString());
        }
    }

    [Fact]
    public void Public_sample_constructor_cannot_bypass_multiple_battery_scope()
    {
        var sample = new BatteryHealthFactsService.Sample(2, 50_000, 40_000, 0);
        Unscoped(BatteryHealthFactsService.Collect(sample, At), "多顆電池");
    }
}

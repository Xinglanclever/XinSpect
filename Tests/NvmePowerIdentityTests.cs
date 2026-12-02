using System.Collections.Concurrent;
using System.Collections.Specialized;
using Xunit;

namespace XinSpect.Tests;

/// <summary>Managed selection/publication regressions; all I/O delegates are synthetic.</summary>
public sealed class NvmePowerIdentityTests
{
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task Identical_labels_do_not_pair_one_drives_declarations_with_another_drives_measurement()
    {
        var f = new Fixture();
        var s = f.Service;
        s.Read();
        Assert.True(s.CanMeasure);
        s.Measure();
        Assert.Equal(1, s.VerdictSeverity);
        Assert.Contains("宣告支援 APST", s.VerdictDetail);

        s.SelectedIndex = 1;
        AssertCleared(s);
        s.Measure();
        Assert.Equal(new[] { 2 }, f.Measured);
        await s.ReadAsync();
        await s.MeasureAsync();
        Assert.Equal(new[] { 2, 9 }, f.Reads);
        Assert.Equal(new[] { 2, 9 }, f.Measured);
        Assert.Equal(2, s.VerdictSeverity);
        Assert.Contains("未宣告支援 APST", s.VerdictDetail);
        Assert.Equal(1_000u, s.States[1].ExitLatencyUs);
        Assert.Empty(s.Apst);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Changed_or_invalid_selection_revokes_measurement(int selected)
    {
        var f = new Fixture();
        await f.Service.ReadAsync();
        f.Service.SelectedIndex = selected;
        AssertCleared(f.Service);
        await f.Service.MeasureAsync();
        Assert.Empty(f.Measured);
    }

    [Fact]
    public async Task A_to_B_to_A_requires_another_read_even_when_the_row_object_is_the_same()
    {
        var f = new Fixture();
        await f.Service.ReadAsync();
        f.Service.SelectedIndex = 0;
        Assert.True(f.Service.CanMeasure);
        SwitchAwayAndBack(f.Service);
        AssertCleared(f.Service);
        await f.Service.MeasureAsync();
        Assert.Empty(f.Measured);
        await f.Service.ReadAsync();
        await f.Service.MeasureAsync();
        Assert.Equal(new[] { 2, 2 }, f.Reads);
        Assert.Equal(new[] { 2 }, f.Measured);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Pending_read_or_measurement_discards_results_and_keeps_busy_until_settled(bool measure, bool backToA)
    {
        var f = new Fixture();
        var read = Signal<(byte[]? Id, byte[]? Feature)>();
        var samples = Signal<List<IdleLatencySample>?>();
        if (measure)
        {
            await f.Service.ReadAsync();
            f.Measure = (_, _) => samples.Task;
        }
        else f.Read = _ => read.Task;
        var operation = measure ? f.Service.MeasureAsync() : f.Service.ReadAsync();
        Assert.True(f.Service.IsBusy);
        f.Service.SelectedIndex = 1;
        if (backToA) f.Service.SelectedIndex = 0;
        AssertCleared(f.Service, busy: true);
        Assert.False(operation.IsCompleted);
        int reads = f.Reads.Count, measured = f.Measured.Count;
        await f.Service.ReadAsync();
        await f.Service.MeasureAsync();
        await f.Service.RefreshDrivesAsync();
        Assert.Equal(reads, f.Reads.Count);
        Assert.Equal(measured, f.Measured.Count);
        Assert.Equal(0, f.Enumerations);

        if (measure) samples.SetResult(Samples());
        else read.SetResult((Identify(8_000, true), new byte[256]));
        await operation.WaitAsync(Budget);
        AssertCleared(f.Service);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Late_faults_do_not_replace_the_new_selection_status(bool measure)
    {
        var f = new Fixture();
        var read = Signal<(byte[]? Id, byte[]? Feature)>();
        var samples = Signal<List<IdleLatencySample>?>();
        if (measure)
        {
            await f.Service.ReadAsync();
            f.Measure = (_, _) => samples.Task;
        }
        else f.Read = _ => read.Task;
        var operation = measure ? f.Service.MeasureAsync() : f.Service.ReadAsync();
        f.Service.SelectedIndex = 1;
        string selectedStatus = f.Service.Status;
        if (measure) samples.SetException(new InvalidOperationException("synthetic late fault"));
        else read.SetException(new InvalidOperationException("synthetic late fault"));
        await operation.WaitAsync(Budget);
        AssertCleared(f.Service);
        Assert.Equal(selectedStatus, f.Service.Status);
    }

    [Fact]
    public async Task Replacing_a_row_at_the_same_physical_slot_revokes_the_loaded_identity()
    {
        var f = new Fixture();
        await f.Service.ReadAsync();
        f.Service.Drives[0] = new SmartDriveRow(2, "same label");
        AssertCleared(f.Service);
        await f.Service.MeasureAsync();
        Assert.Empty(f.Measured);
        await f.Service.ReadAsync();
        Assert.True(f.Service.CanMeasure);
    }

    [Fact]
    public async Task Refresh_replaces_inventory_and_requires_fresh_declarations()
    {
        var f = new Fixture();
        await f.Service.ReadAsync();
        await f.Service.MeasureAsync();
        var old = f.Service.Drives[0];
        await f.Service.RefreshDrivesAsync();
        Assert.NotSame(old, f.Service.Drives[0]);
        Assert.Equal(old.Index, f.Service.Drives[0].Index);
        AssertCleared(f.Service);
        Assert.Equal(1, f.Enumerations);
        await f.Service.ReadAsync();
        Assert.True(f.Service.CanMeasure);
    }

    [Fact]
    public async Task Pending_refresh_is_discarded_after_A_to_B_to_A()
    {
        var f = new Fixture();
        var old = f.Service.Drives[0];
        var found = Signal<List<SmartDriveRow>>();
        f.Enumerate = () => found.Task;
        var refresh = f.Service.RefreshDrivesAsync();
        SwitchAwayAndBack(f.Service);
        AssertCleared(f.Service, busy: true);
        found.SetResult([new SmartDriveRow(7, "late inventory")]);
        await refresh.WaitAsync(Budget);
        Assert.Same(old, f.Service.Drives[0]);
        Assert.Equal(2, f.Service.Drives.Count);
        AssertCleared(f.Service);
    }

    [Theory]
    [InlineData("states")]
    [InlineData("apst")]
    [InlineData("samples")]
    public async Task Collection_notifications_cannot_resume_stale_publication(string boundary)
    {
        var f = new Fixture();
        if (boundary == "samples") await f.Service.ReadAsync();
        bool switched = false;
        NotifyCollectionChangedEventHandler change = (_, e) =>
        {
            if (switched || e.Action != NotifyCollectionChangedAction.Add) return;
            switched = true;
            SwitchAwayAndBack(f.Service);
        };
        // Two listeners exercise ObservableCollection's actual reentrancy restriction.
        INotifyCollectionChanged rows = boundary switch
        {
            "states" => f.Service.States,
            "apst" => f.Service.Apst,
            _ => f.Service.Samples,
        };
        rows.CollectionChanged += change;
        rows.CollectionChanged += (_, _) => { };
        if (boundary == "samples") await f.Service.MeasureAsync();
        else await f.Service.ReadAsync();
        Assert.True(switched);
        AssertCleared(f.Service);
    }

    [Theory]
    [InlineData("IsBusy")]
    [InlineData("CanMeasure")]
    [InlineData("ReadStartingStatus")]
    [InlineData("ReadCompletedStatus")]
    [InlineData("ApstStatus")]
    [InlineData("VerdictHeadline")]
    [InlineData("VerdictDetail")]
    [InlineData("VerdictSeverity")]
    [InlineData("MeasureCompletedStatus")]
    public async Task Property_notifications_recheck_generation_before_the_next_publication(string boundary)
    {
        var f = new Fixture();
        bool measure = boundary.StartsWith("Verdict", StringComparison.Ordinal) || boundary == "MeasureCompletedStatus";
        if (measure) await f.Service.ReadAsync();
        bool switched = false;
        f.Service.PropertyChanged += (_, e) =>
        {
            if (switched) return;
            bool match = boundary switch
            {
                "ReadStartingStatus" => e.PropertyName == "Status" && f.Service.Status.StartsWith("正在讀取", StringComparison.Ordinal),
                "ReadCompletedStatus" => e.PropertyName == "Status" && f.Service.Status.StartsWith("共 ", StringComparison.Ordinal),
                "MeasureCompletedStatus" => e.PropertyName == "Status" && f.Service.Status.StartsWith("量測完成", StringComparison.Ordinal),
                "IsBusy" or "CanMeasure" => e.PropertyName == boundary && f.Service.IsBusy,
                _ => e.PropertyName == boundary,
            };
            if (!match) return;
            switched = true;
            SwitchAwayAndBack(f.Service);
        };
        if (measure) await f.Service.MeasureAsync();
        else await f.Service.ReadAsync();
        Assert.True(switched);
        AssertCleared(f.Service);
        if (boundary is "IsBusy" or "CanMeasure" or "ReadStartingStatus") Assert.Empty(f.Reads);
    }

    [Fact]
    public async Task Busy_release_is_the_last_old_mutation_when_an_observer_starts_a_new_read()
    {
        var f = new Fixture();
        var release = Signal<(byte[]? Id, byte[]? Feature)>();
        Task? next = null;
        bool started = false;
        f.Service.PropertyChanged += (_, e) =>
        {
            if (started || e.PropertyName != "IsBusy" || f.Service.IsBusy) return;
            started = true;
            f.Read = _ => release.Task;
            next = f.Service.ReadAsync();
        };
        await f.Service.ReadAsync();
        Assert.True(started);
        Assert.NotNull(next);
        Assert.False(next.IsCompleted);
        Assert.True(f.Service.IsBusy);
        Assert.Empty(f.Service.States);
        Assert.StartsWith("正在讀取", f.Service.Status);
        release.SetResult((Identify(8_000, true), null));
        await next.WaitAsync(Budget);
        Assert.True(f.Service.CanMeasure);
    }

    [Fact]
    public async Task Queued_progress_is_owned_by_its_operation_and_selection()
    {
        var f = new Fixture();
        var ui = new QueuedContext();
        Action<string>? oldProgress = null, currentProgress = null;
        await f.Service.ReadAsync();
        f.Measure = (_, progress) => { oldProgress = progress; return Task.FromResult<List<IdleLatencySample>?>(Samples()); };
        await ui.Run(() => f.Service.MeasureAsync());
        Assert.NotNull(oldProgress);
        oldProgress("finished A progress at the same generation");
        ui.Drain();
        Assert.Equal("", f.Service.Progress);
        f.Service.SelectedIndex = 1;
        await f.Service.ReadAsync();
        var release = new TaskCompletionSource<List<IdleLatencySample>?>();
        f.Measure = (_, progress) => { currentProgress = progress; return release.Task; };
        var operation = ui.Run(() => f.Service.MeasureAsync());
        Assert.NotNull(oldProgress);
        Assert.NotNull(currentProgress);
        oldProgress("late A progress");
        ui.Drain();
        Assert.Equal("", f.Service.Progress);
        currentProgress("current B progress");
        ui.Drain();
        Assert.Equal("current B progress", f.Service.Progress);

        f.Service.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == "Progress" && f.Service.Progress == "switch now")
            {
                f.Service.SelectedIndex = 0;
                f.Service.SelectedIndex = 1;
            }
        };
        currentProgress("switch now");
        ui.Drain();
        AssertCleared(f.Service, busy: true);
        ui.Run(() => { release.SetResult(Samples()); return true; });
        ui.Drain();
        await operation.WaitAsync(Budget);
        currentProgress("late B progress");
        ui.Drain();
        AssertCleared(f.Service);
    }

    [Theory]
    [InlineData("read-null")]
    [InlineData("read-fault")]
    [InlineData("measure-null")]
    [InlineData("measure-fault")]
    public async Task Current_operation_failures_release_busy_and_preserve_only_valid_declarations(string failure)
    {
        var f = new Fixture();
        await f.Service.ReadAsync();
        if (failure.StartsWith("read", StringComparison.Ordinal))
        {
            f.Read = _ => failure == "read-null"
                ? Task.FromResult<(byte[]?, byte[]?)>((null, null))
                : Task.FromException<(byte[]?, byte[]?)>(new InvalidOperationException("synthetic read fault"));
            await f.Service.ReadAsync();
            Assert.False(f.Service.CanMeasure);
            Assert.Empty(f.Service.States);
            Assert.Empty(f.Service.Apst);
            Assert.Equal("尚未讀取。", f.Service.ApstStatus);
        }
        else
        {
            f.Measure = (_, _) => failure == "measure-null"
                ? Task.FromResult<List<IdleLatencySample>?>(null)
                : Task.FromException<List<IdleLatencySample>?>(new InvalidOperationException("synthetic measure fault"));
            await f.Service.MeasureAsync();
            Assert.True(f.Service.CanMeasure);
            Assert.Equal(2, f.Service.States.Count);
            Assert.Equal(2, f.Service.Apst.Count);
        }
        Assert.False(f.Service.IsBusy);
        Assert.Empty(f.Service.Samples);
        Assert.Equal("尚未量測", f.Service.VerdictHeadline);
        Assert.Equal("", f.Service.Progress);
        string expected = failure.EndsWith("fault", StringComparison.Ordinal) ? "例外"
            : failure.StartsWith("read", StringComparison.Ordinal) ? "讀不到" : "量不到";
        Assert.Contains(expected, f.Service.Status);
    }

    private static void SwitchAwayAndBack(NvmePowerService service)
    {
        service.SelectedIndex = 1;
        service.SelectedIndex = 0;
    }

    private static void AssertCleared(NvmePowerService service, bool busy = false)
    {
        Assert.Equal(busy, service.IsBusy);
        Assert.False(service.CanMeasure);
        Assert.Empty(service.States);
        Assert.Empty(service.Apst);
        Assert.Empty(service.Samples);
        Assert.Equal("尚未讀取。", service.ApstStatus);
        Assert.Equal("尚未量測", service.VerdictHeadline);
        Assert.Equal(0, service.VerdictSeverity);
        Assert.Equal("", service.Progress);
        Assert.Contains("讀取", service.Status);
    }

    private static TaskCompletionSource<T> Signal<T>() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static List<IdleLatencySample> Samples() => [new(0, 100), new(4_000, 8_100)];

    private static byte[] Identify(uint exit, bool apst)
    {
        var id = new byte[4_096];
        id[263] = 1;
        id[265] = apst ? (byte)1 : (byte)0;
        id[2_048 + 32 + 3] = 2;
        BitConverter.GetBytes(exit).CopyTo(id, 2_048 + 32 + 8);
        return id;
    }

    private sealed class Fixture
    {
        public NvmePowerService Service { get; }
        public List<int> Reads { get; } = [];
        public List<int> Measured { get; } = [];
        public int Enumerations { get; private set; }
        public Func<Task<List<SmartDriveRow>>> Enumerate { get; set; }
            = () => Task.FromResult(new List<SmartDriveRow> { new(2, "same label"), new(9, "same label") });
        public Func<int, Task<(byte[]? Id, byte[]? Feature)>> Read { get; set; }
            = index => Task.FromResult<(byte[]?, byte[]?)>((Identify(index == 2 ? 8_000u : 1_000u, index == 2), index == 2 ? new byte[256] : null));
        public Func<int, Action<string>, Task<List<IdleLatencySample>?>> Measure { get; set; }
            = (_, _) => Task.FromResult<List<IdleLatencySample>?>(Samples());

        public Fixture()
        {
            Service = new NvmePowerService(
                () => { Enumerations++; return Enumerate(); },
                index => { Reads.Add(index); return Read(index); },
                (index, progress) => { Measured.Add(index); return Measure(index, progress); });
            Service.Drives.Add(new SmartDriveRow(2, "same label"));
            Service.Drives.Add(new SmartDriveRow(9, "same label"));
            Service.SelectedIndex = 0;
        }
    }

    private sealed class QueuedContext : SynchronizationContext
    {
        private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _queue = new();
        public override void Post(SendOrPostCallback callback, object? state) => _queue.Enqueue((callback, state));
        public T Run<T>(Func<T> action)
        {
            var previous = Current;
            SetSynchronizationContext(this);
            try { return action(); }
            finally { SetSynchronizationContext(previous); }
        }
        public void Drain()
        {
            while (_queue.TryDequeue(out var work))
                Run(() => { work.Callback(work.State); return true; });
        }
    }
}

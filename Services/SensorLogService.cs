using System.Diagnostics;
using System.IO;
using System.Threading.Channels;

namespace XinSpect;

/// <summary>Records selected live sensor identities locally. Selection is locked until the next session.</summary>
public sealed class SensorLogService : ObservableObject
{
    private readonly object _gate = new();
    private readonly Func<long> _timestamp;
    private readonly Func<DateTimeOffset> _utcNow;
    private readonly Func<string, DateTimeOffset, (string Path, TextWriter Writer)> _createFile;
    internal const int QueueCapacity = 64;
    private Channel<QueuedFrame>? _queue;
    private Task _worker = Task.CompletedTask;
    private bool _stopping;
    private sealed record QueuedFrame(SensorFrame? Frame, long Timestamp, TimeSpan Interval,
        TimeSpan MaxAge, string Folder, DateTimeOffset CreatedAtUtc, TaskCompletionSource? Barrier = null);
    private SensorLogSensorDefinition[]? _pendingSensors;
    private long _startedTimestamp;
    private bool _isLogging;
    private int _rowCount;
    private long _csvRecordCount;
    private int _selectedSensorCount;
    private string _currentFile = "—";
    private string _statusSource = "尚未記錄";
    private string? _statusRawPrefix;
    private string _statusRawSuffix = "";
    private string _lastError = "";

    public SensorLogService() : this(Stopwatch.GetTimestamp, () => DateTimeOffset.UtcNow, SensorCsvFile.Create) { }
    internal SensorLogService(Func<long> timestamp, Func<DateTimeOffset> utcNow,
        Func<string, DateTimeOffset, (string Path, TextWriter Writer)> createFile)
    {
        _timestamp = timestamp; _utcNow = utcNow; _createFile = createFile;
    }

    public bool IsLogging { get => _isLogging; private set { if (SetProperty(ref _isLogging, value)) OnPropertyChanged(nameof(ButtonText)); } }
    public string ButtonText => _isLogging ? "停止記錄" : "開始記錄";
    /// <summary>Complete sampled frames; CSV has one record per selected sensor in each frame.</summary>
    public int RowCount { get => _rowCount; private set { if (SetProperty(ref _rowCount, value)) OnPropertyChanged(nameof(RowCountText)); } }
    public long CsvRecordCount { get => _csvRecordCount; private set => SetProperty(ref _csvRecordCount, value); }
    public int SelectedSensorCount { get => _selectedSensorCount; private set => SetProperty(ref _selectedSensorCount, value); }
    public string RowCountText => $"已記錄 {_rowCount} 次取樣";
    public string CurrentFile { get => _currentFile; private set => SetProperty(ref _currentFile, value); }
    public string StatusText => _statusRawPrefix is null
        ? LanguageService.T(_statusSource)
        : LanguageService.T(_statusRawPrefix) + _statusRawSuffix;
    /// <summary>Localized status projection; its binding is intentionally not translated as one mixed string.</summary>
    public string DisplayStatusText => StatusText;
    /// <summary>Retained after StopLogging; cleared only by an explicit new start.</summary>
    public string LastError { get => _lastError; private set => SetProperty(ref _lastError, value); }

    /// <summary>Compatibility entry point. First Sample captures selection before creating any file.</summary>
    public void StartLogging(SettingsService settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        lock (_gate)
        {
            if (_isLogging || !_worker.IsCompleted) return;
            ResetSessionState();
            IsLogging = true;
            SetStatus("等待感測器取樣與記錄選取…");
        }
    }

    public void StartLogging(SettingsService settings, SensorService live)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(live);
        lock (_gate)
        {
            if (_isLogging || !_worker.IsCompleted) return;
            ResetSessionState();
            var sensors = CaptureSelection(live);
            if (sensors.Length == 0) { SetStatus("請先在感測器頁勾選要記錄的感測器。"); return; }
            _pendingSensors = sensors;
            SelectedSensorCount = sensors.Length;
            IsLogging = true;
            SetStatus("等待感測器取樣…");
            SampleFrame(settings, live.CurrentSensorFrame);
        }
    }

    private static SensorLogSensorDefinition[] CaptureSelection(SensorService live)
        => live.AllSensors.Where(row => row.IsSelectedForLog).Select(row =>
            new SensorLogSensorDefinition(row.Id, row.DeviceId, row.DeviceName, row.Name, row.TypeText, row.Unit)).ToArray();

    private void ResetSessionState()
    {
        LastError = ""; CurrentFile = "—"; RowCount = 0; CsvRecordCount = 0; SelectedSensorCount = 0;
        _primaryError = ""; _closeError = null;
        _pendingSensors = null;
        _queue = null; _stopping = false;
        _startedTimestamp = _timestamp();
    }

    public void StopLogging() => StopLoggingAsync().GetAwaiter().GetResult();

    /// <summary>Stop accepting frames, then drain and close the file on the background worker.</summary>
    public Task StopLoggingAsync()
    {
        lock (_gate)
        {
            if (!_isLogging || _stopping) return _worker;
            _stopping = true;
            if (_queue is null) CompleteSession();
            else _queue.Writer.TryComplete();
            return _worker;
        }
    }

    private void CompleteSession()
    {
        IsLogging = false; _stopping = false; _pendingSensors = null;
        if (LastError.Length != 0) { SetErrorStatus(); return; }
        var elapsed = TimeSpan.FromSeconds(Math.Max(0, ((double)_timestamp() - _startedTimestamp) / Stopwatch.Frequency));
        SetStatus(_rowCount > 0
            ? $@"已停止 ・ 共 {_rowCount} 次取樣／{_csvRecordCount} 筆感測值 ・ 歷時 {elapsed:hh\:mm\:ss}"
            : "已停止；未取得取樣");
    }

    public void Sample(SensorService live, SettingsService settings)
    {
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(settings);
        lock (_gate)
        {
            if (!_isLogging || _stopping) return;
            if (_pendingSensors is null && _queue is null)
            {
                _pendingSensors = CaptureSelection(live);
                SelectedSensorCount = _pendingSensors.Length;
                if (_pendingSensors.Length == 0)
                {
                    IsLogging = false; SetStatus("請先在感測器頁勾選要記錄的感測器。"); return;
                }
            }
            SampleFrame(settings, live.CurrentSensorFrame);
        }
    }

    // Hardware-independent production seam: tests use the same file/session/error handling as Sample.
    internal void StartFrames(SettingsService settings, IReadOnlyList<SensorReading> selected)
    {
        lock (_gate)
        {
            if (_isLogging || !_worker.IsCompleted) return;
            ResetSessionState();
            if (selected.Count == 0) { SetStatus("請先在感測器頁勾選要記錄的感測器。"); return; }
            _pendingSensors = selected.Select(SensorLogSensorDefinition.FromReading).ToArray();
            SelectedSensorCount = selected.Count; IsLogging = true; SetStatus("等待感測器取樣…");
        }
    }

    internal void SampleFrame(SettingsService settings, SensorFrame frame)
    {
        lock (_gate)
        {
            if (!_isLogging || _stopping || frame.Sequence <= 0 || _pendingSensors is null && _queue is null) return;
            if (_queue is null)
            {
                var queue = Channel.CreateBounded<QueuedFrame>(new BoundedChannelOptions(QueueCapacity)
                { SingleReader = true, SingleWriter = false, FullMode = BoundedChannelFullMode.Wait, AllowSynchronousContinuations = false });
                var selected = _pendingSensors!;
                long started = _startedTimestamp;
                _queue = queue; _pendingSensors = null;
                _worker = Task.Run(() => WriteFramesAsync(queue, selected, started));
            }
            // Capture mutable inputs on the producer thread; the worker never touches live sensor rows or settings.
            var snapshot = frame with { Readings = Array.AsReadOnly(frame.Readings.ToArray()) };
            var item = new QueuedFrame(snapshot, _timestamp(), TimeSpan.FromSeconds(settings.LogIntervalSec),
                TimeSpan.FromSeconds(Math.Max(5, settings.UpdateIntervalSec * 3)), settings.LogFolder, _utcNow());
            if (!_queue.Writer.TryWrite(item))
            {
                RecordError("CSV write queue is full; logging stopped. The rejected frame was not written.");
                _stopping = true; _queue.Writer.TryComplete();
            }
        }
    }

    private async Task WriteFramesAsync(Channel<QueuedFrame> queue, SensorLogSensorDefinition[] sensors, long started)
    {
        SensorCsvSession? session = null;
        try
        {
            await foreach (var item in queue.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                if (item.Barrier is { } barrier) { barrier.TrySetResult(); continue; }
                if (session is null)
                {
                    var (path, writer) = _createFile(item.Folder, item.CreatedAtUtc);
                    lock (_gate) CurrentFile = path;
                    try { session = new SensorCsvSession(writer, sensors, started); }
                    catch
                    {
                        try { writer.Dispose(); } catch { /* Preserve the initialization failure. */ }
                        throw;
                    }
                }
                bool written = session.TryWriteFrame(item.Frame!, item.Timestamp, item.Interval, item.MaxAge);
                lock (_gate)
                {
                    if (!written) continue;
                    RowCount = session.FrameCount; CsvRecordCount = session.RecordCount;
                    if (LastError.Length == 0)
                        SetStatus($"記錄中… {sensors.Length} 個感測器；選取變更於下次記錄生效");
                }
            }
        }
        catch (Exception ex) { lock (_gate) RecordError(ex.Message); }
        finally
        {
            queue.Writer.TryComplete();
            try { session?.Dispose(); }
            catch (Exception ex) { lock (_gate) RecordError(ex.Message, closing: true); }
            lock (_gate)
            {
                while (queue.Reader.TryRead(out var remaining)) remaining.Barrier?.TrySetResult();
                CompleteSession();
            }
        }
    }

    private void RecordError(string error, bool closing = false)
    {
        if (LastError.Length == 0) { LastError = error; _primaryError = error; }
        else if (closing) { LastError += "；關閉檔案：" + error; _closeError = error; }
        SetErrorStatus();
    }

    // A barrier through the real queue lets integration tests await completed writes without stopping the session.
    internal async Task DrainPendingAsync()
    {
        Channel<QueuedFrame>? queue; Task worker;
        lock (_gate) { queue = _queue; worker = _worker; }
        if (queue is null || worker.IsCompleted) { await worker.ConfigureAwait(false); return; }
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            await queue.Writer.WriteAsync(new(null, 0, default, default, "", default, done)).ConfigureAwait(false);
            await Task.WhenAny(done.Task, worker).ConfigureAwait(false);
        }
        catch (ChannelClosedException) { await worker.ConfigureAwait(false); }
        if (queue.Reader.Completion.IsCompleted || !IsLogging) await worker.ConfigureAwait(false);
    }

    public void OpenFolder(SettingsService settings)
    {
        try
        {
            Directory.CreateDirectory(settings.LogFolder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{settings.LogFolder}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { SetMixedStatus("無法開啟記錄資料夾：", ex.Message); }
    }

    private string _primaryError = "";
    private string? _closeError;

    private void SetStatus(string source)
    {
        _statusSource = source;
        _statusRawPrefix = null;
        _statusRawSuffix = "";
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(DisplayStatusText));
    }

    private void SetMixedStatus(string productPrefix, string rawSuffix)
    {
        _statusSource = "";
        _statusRawPrefix = productPrefix;
        _statusRawSuffix = rawSuffix;
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(DisplayStatusText));
    }

    private void SetErrorStatus()
    {
        _statusSource = "";
        _statusRawPrefix = "記錄失敗：";
        _statusRawSuffix = _primaryError
            + (_closeError is null ? "" : LanguageService.T("；關閉檔案：") + _closeError);
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(DisplayStatusText));
    }
}

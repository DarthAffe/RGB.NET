using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Represents a dedicated thread writing the queues of one or more devices.
/// </summary>
/// <remarks>
/// The loop wakes up if a queue is signaled or a deadline is reached. It enforces the rate limits, sends heartbeats and keeps running if a write fails.
/// The thread is started with the first signal.
/// </remarks>
public sealed class DeviceUpdateLoop : IAsyncDisposable, IDisposable
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;
    private readonly double _timestampTicksPerTimeSpanTick;

    // never disposed, a late signal from a frame must not throw
    private readonly ManualResetEventSlim _signal = new(false);
    private readonly TaskCompletionSource _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private ImmutableArray<Entry> _entries = [];
    private volatile Thread? _thread;
    private ITimer? _timer;
    private volatile bool _isStopRequested;
    private bool _isDisposed;

    /// <summary>
    /// Gets the name of this loop.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets or sets the minimum time between two writes of a queue, for example the limit of the SDK.
    /// A queue can only make this longer.
    /// </summary>
    public TimeSpan MinUpdateInterval
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero);

            field = value;
            Wake();
        }
    }

    /// <summary>
    /// Gets or sets the time after which a queue that wasn't written is written again to keep the device alive.
    /// <see cref="Timeout.InfiniteTimeSpan"/> disables heartbeats. Queues are only kept alive after their first write.
    /// </summary>
    public TimeSpan HeartbeatInterval
    {
        get;
        set
        {
            if ((value <= TimeSpan.Zero) && (value != Timeout.InfiniteTimeSpan)) throw new ArgumentOutOfRangeException(nameof(value), "The heartbeat interval needs to be positive or infinite.");

            field = value;
            Wake();
        }
    } = Timeout.InfiniteTimeSpan;

    /// <summary>
    /// Gets or sets the minimum time before a failed write is tried again.
    /// </summary>
    public TimeSpan RetryDelay
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero);

            field = value;
            Wake();
        }
    } = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Gets a value indicating whether the thread of this loop is running.
    /// </summary>
    public bool IsRunning => (_thread != null) && !_exited.Task.IsCompleted;

    /// <summary>
    /// Gets or sets the time dispose waits for the thread to stop.
    /// </summary>
    internal TimeSpan StopTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Occurs on the loop thread right before it waits, with the time until the next deadline or <c>null</c> if there is none.
    /// </summary>
    internal event Action<TimeSpan?>? Waiting;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="DeviceUpdateLoop"/> class.
    /// </summary>
    /// <param name="name">The name of the loop, used for the thread and in logs.</param>
    /// <param name="timeProvider">The time provider used for all deadlines. <see cref="TimeProvider.System"/> if <c>null</c>.</param>
    /// <param name="loggerFactory">The logger factory used to create the logger of this loop.</param>
    public DeviceUpdateLoop(string name, TimeProvider? timeProvider = null, ILoggerFactory? loggerFactory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        this.Name = name;
        this._timeProvider = timeProvider ?? TimeProvider.System;
        this._logger = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<DeviceUpdateLoop>();
        this._timestampTicksPerTimeSpanTick = (double)_timeProvider.TimestampFrequency / TimeSpan.TicksPerSecond;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Adds the specified queue to this loop.
    /// </summary>
    /// <param name="queue">The queue to add.</param>
    internal void Register(IUpdateLoopQueue queue)
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);

            foreach (Entry entry in _entries)
                if (entry.Queue == queue) return;

            _entries = _entries.Add(new Entry(queue));
        }
    }

    /// <summary>
    /// Removes the specified queue from this loop. Waits for a running write of the queue to finish.
    /// </summary>
    /// <param name="queue">The queue to remove.</param>
    internal void Unregister(IUpdateLoopQueue queue)
    {
        Entry? removed = null;
        lock (_lock)
        {
            foreach (Entry entry in _entries)
                if (entry.Queue == queue)
                    removed = entry;

            if (removed == null) return;

            _entries = _entries.Remove(removed);
        }

        lock (removed.Gate)
            removed.IsRemoved = true;
    }

    /// <summary>
    /// Tells the loop that a queue has changes. Starts the thread if it isn't running yet.
    /// </summary>
    internal void Signal()
    {
        if (_isStopRequested) return;

        _signal.Set();

        // the new thread scans all queues anyway, so the signal can be set before
        if (_thread == null)
            StartThread();
    }

    private void Wake()
    {
        if (_thread != null)
            _signal.Set();
    }

    private void StartThread()
    {
        lock (_lock)
        {
            if ((_thread != null) || _isStopRequested) return;

            _timer = _timeProvider.CreateTimer(static state => ((ManualResetEventSlim)state!).Set(), _signal, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

            Thread thread = new(Run)
            {
                IsBackground = true,
                Name = $"RGB.NET update loop ({Name})"
            };
            _thread = thread;
            thread.Start();
        }
    }

    /// <summary>
    /// Stops the loop. The returned task completes after the thread has exited.
    /// </summary>
    /// <remarks>
    /// A stopped loop can't be started again. If called from the loop thread, the loop exits after the current write.
    /// </remarks>
    /// <param name="cancellationToken">The token to cancel waiting for the thread.</param>
    /// <returns>A task that completes when the thread has exited.</returns>
    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        Thread? thread;
        lock (_lock)
        {
            _isStopRequested = true;
            thread = _thread;
        }

        if (thread == null) return Task.CompletedTask;

        _signal.Set();

        if (Thread.CurrentThread == thread) return Task.CompletedTask;
        return _exited.Task.WaitAsync(cancellationToken);
    }

    private void Run()
    {
        _logger.UpdateLoopStarted(Name);

        try
        {
            while (!_isStopRequested)
            {
                _signal.Reset();

                TimeSpan? wait;
                try
                {
                    wait = ProcessQueues();
                }
                catch (Exception ex)
                {
                    _logger.UpdateLoopFailed(ex, Name);
                    wait = RetryDelay;
                }

                if (_isStopRequested) break;
                if (wait <= TimeSpan.Zero) continue;

                _timer!.Change(wait ?? Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                Waiting?.Invoke(wait);
                _signal.Wait();
            }
        }
        finally
        {
            _timer?.Dispose();
            _logger.UpdateLoopStopped(Name);
            _exited.TrySetResult();
        }
    }

    private TimeSpan? ProcessQueues()
    {
        long? nextDue = null;
        foreach (Entry entry in _entries)
        {
            if (_isStopRequested) return null;

            long? due = ProcessEntry(entry);
            if (due.HasValue && (!nextDue.HasValue || (due.Value < nextDue.Value)))
                nextDue = due;
        }

        if (!nextDue.HasValue) return null;

        long now = _timeProvider.GetTimestamp();
        return nextDue.Value <= now ? TimeSpan.Zero : _timeProvider.GetElapsedTime(now, nextDue.Value);
    }

    private long? ProcessEntry(Entry entry)
    {
        lock (entry.Gate)
        {
            if (entry.IsRemoved) return null;

            long now = _timeProvider.GetTimestamp();
            (long? due, bool isHeartbeat) = GetNextWrite(entry, now);
            if (!due.HasValue || (due.Value > now)) return due;

            Write(entry, isHeartbeat, now);
            return GetNextWrite(entry, now).due;
        }
    }

    private (long? due, bool isHeartbeat) GetNextWrite(Entry entry, long now)
    {
        IUpdateLoopQueue queue = entry.Queue;
        if (queue.HasPendingUpdate)
        {
            if (!entry.HasWritten) return (now, false);

            TimeSpan interval = Max(MinUpdateInterval, queue.MinUpdateInterval ?? TimeSpan.Zero);
            if (queue.ConsecutiveFailures > 0)
                interval = Max(interval, RetryDelay);

            return (entry.LastWrite + ToTimestampTicks(interval), false);
        }

        TimeSpan heartbeat = HeartbeatInterval;
        if (entry.HasWritten && (heartbeat != Timeout.InfiniteTimeSpan))
            return (entry.LastWrite + ToTimestampTicks(heartbeat), true);

        return (null, false);
    }

    private void Write(Entry entry, bool isHeartbeat, long now)
    {
        IUpdateLoopQueue queue = entry.Queue;
        entry.HasWritten = true;
        entry.LastWrite = now;

        UpdateResult result;
        Exception? exception = null;
        try
        {
            result = queue.Process(isHeartbeat);
        }
        catch (Exception ex)
        {
            result = UpdateResult.Retry;
            exception = ex;
        }

        if (result == UpdateResult.Ok)
        {
            if (queue.ConsecutiveFailures > 0)
                _logger.QueueUpdateRecovered(Name, queue.Name, queue.ConsecutiveFailures);

            queue.ConsecutiveFailures = 0;
            return;
        }

        queue.ConsecutiveFailures++;
        queue.FailureCount++;

        // only the first failure in a row is logged, the rest is counted
        if (queue.ConsecutiveFailures > 1) return;

        if (exception != null)
            _logger.QueueUpdateThrew(exception, Name, queue.Name);
        else
            _logger.QueueUpdateFailed(Name, queue.Name, result);
    }

    private static TimeSpan Max(TimeSpan span1, TimeSpan span2) => span1 >= span2 ? span1 : span2;

    private long ToTimestampTicks(TimeSpan span) => (long)(span.Ticks * _timestampTicksPerTimeSpanTick);

    /// <summary>
    /// Stops the loop and waits up to five seconds for the thread to exit.
    /// </summary>
    public void Dispose()
    {
        if (!StopAsync().Wait(StopTimeout))
            _logger.UpdateLoopStopTimedOut(Name, StopTimeout);

        MarkDisposed();
    }

    /// <summary>
    /// Stops the loop and waits up to five seconds for the thread to exit.
    /// </summary>
    /// <returns>A task that completes when the loop is disposed.</returns>
    public async ValueTask DisposeAsync()
    {
        try
        {
            await StopAsync().WaitAsync(StopTimeout).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            _logger.UpdateLoopStopTimedOut(Name, StopTimeout);
        }

        MarkDisposed();
    }

    private void MarkDisposed()
    {
        lock (_lock)
            _isDisposed = true;
    }

    #endregion

    private sealed class Entry(IUpdateLoopQueue queue)
    {
        #region Properties & Fields

        public IUpdateLoopQueue Queue { get; } = queue;
        public Lock Gate { get; } = new();
        public bool IsRemoved { get; set; }
        public bool HasWritten { get; set; }
        public long LastWrite { get; set; }

        #endregion
    }
}

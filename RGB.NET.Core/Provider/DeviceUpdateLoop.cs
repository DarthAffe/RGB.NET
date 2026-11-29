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
/// Providers get their loops from <see cref="RGBDeviceProvider{TOptions,TDescriptor}.GetUpdateLoop"/>, which also stops and disposes them.
/// </remarks>
public sealed class DeviceUpdateLoop
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;
    private readonly double _timestampTicksPerTimeSpanTick;
    private readonly WorkerThread _worker;

    private ImmutableArray<Entry> _entries = [];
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
    public bool IsRunning => _worker.IsRunning;

    /// <summary>
    /// Gets or sets the time dispose waits for the thread to stop.
    /// </summary>
    internal TimeSpan StopTimeout
    {
        get => _worker.StopTimeout;
        set => _worker.StopTimeout = value;
    }

    /// <summary>
    /// Occurs on the loop thread right before it waits, with the time until the next deadline or <c>null</c> if there is none.
    /// </summary>
    internal event Action<TimeSpan?>? Waiting;

    /// <summary>
    /// Occurs on the loop thread after a write failed, with the result and the number of failures in a row. Handlers must not block.
    /// </summary>
    internal event Action<UpdateQueue, UpdateResult, int>? WriteFailed;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="DeviceUpdateLoop"/> class.
    /// </summary>
    /// <param name="name">The name of the loop, used for the thread and in logs.</param>
    /// <param name="timeProvider">The time provider used for all deadlines. <see cref="TimeProvider.System"/> if <c>null</c>.</param>
    /// <param name="loggerFactory">The logger factory used to create the logger of this loop.</param>
    internal DeviceUpdateLoop(string name, TimeProvider? timeProvider = null, ILoggerFactory? loggerFactory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        this.Name = name;
        this._timeProvider = timeProvider ?? TimeProvider.System;
        this._logger = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<DeviceUpdateLoop>();
        this._timestampTicksPerTimeSpanTick = (double)_timeProvider.TimestampFrequency / TimeSpan.TicksPerSecond;

        _worker = new WorkerThread(this, $"RGB.NET update loop ({name})", _timeProvider, Run, timeout => _logger.UpdateLoopStopTimedOut(Name, timeout));
    }

    #endregion

    #region Methods

    /// <summary>
    /// Adds the specified queue to this loop.
    /// </summary>
    /// <param name="queue">The queue to add.</param>
    internal void Register(UpdateQueue queue)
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
    internal void Unregister(UpdateQueue queue)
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
    /// Resets the number of failed writes in a row of the specified queue. Waits for a running write of the queue to finish.
    /// </summary>
    /// <param name="queue">The queue to reset.</param>
    internal void ResetFailures(UpdateQueue queue)
    {
        foreach (Entry entry in _entries)
        {
            if (entry.Queue != queue) continue;

            lock (entry.Gate)
                entry.ConsecutiveFailures = 0;
        }
    }

    /// <summary>
    /// Tells the loop that a queue has changes. Starts the thread if it isn't running yet.
    /// </summary>
    internal void Signal()
    {
        if (_isStopRequested) return;

        // the new thread scans all queues anyway, so the wake can come before
        _worker.Waiter.Wake();
        if (!_worker.IsRunning)
            StartThread();
    }

    private void Wake() => _worker.Waiter.Wake();

    private void StartThread()
    {
        lock (_lock)
        {
            if (_worker.IsRunning || _isStopRequested) return;

            _worker.Start();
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
    internal Task StopAsync(CancellationToken cancellationToken = default)
    {
        lock (_lock)
            _isStopRequested = true;

        return _worker.StopAsync(cancellationToken);
    }

    private void Run(WorkerThread.Run run)
    {
        _logger.UpdateLoopStarted(Name);

        try
        {
            DeadlineWaiter waiter = _worker.Waiter;
            while (!run.IsStopRequested)
            {
                waiter.Reset();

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

                if (run.IsStopRequested) break;
                if (wait <= TimeSpan.Zero) continue;

                waiter.Arm(wait ?? Timeout.InfiniteTimeSpan);
                Waiting?.Invoke(wait);
                waiter.Wait();
            }
        }
        finally
        {
            _logger.UpdateLoopStopped(Name);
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
        UpdateQueue queue = entry.Queue;
        if (queue.IsPaused) return (null, false);

        if (queue.HasPendingUpdate)
        {
            if (!entry.HasWritten) return (now, false);

            TimeSpan interval = Max(MinUpdateInterval, queue.MinUpdateInterval ?? TimeSpan.Zero);
            if (entry.ConsecutiveFailures > 0)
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
        UpdateQueue queue = entry.Queue;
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
            if (entry.ConsecutiveFailures > 0)
                _logger.QueueUpdateRecovered(Name, queue.Name, entry.ConsecutiveFailures);

            entry.ConsecutiveFailures = 0;
            return;
        }

        entry.ConsecutiveFailures++;
        WriteFailed?.Invoke(queue, result, entry.ConsecutiveFailures);

        // only the first failure in a row is logged, the rest is counted
        if (entry.ConsecutiveFailures > 1) return;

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
    internal void Dispose()
    {
        MarkDisposed();
        _worker.Dispose();
    }

    /// <summary>
    /// Stops the loop and waits up to five seconds for the thread to exit.
    /// </summary>
    /// <returns>A task that completes when the loop is disposed.</returns>
    internal ValueTask DisposeAsync()
    {
        MarkDisposed();
        return _worker.DisposeAsync();
    }

    private void MarkDisposed()
    {
        lock (_lock)
        {
            _isDisposed = true;
            _isStopRequested = true;
        }
    }

    #endregion

    private sealed class Entry(UpdateQueue queue)
    {
        #region Properties & Fields

        public UpdateQueue Queue { get; } = queue;
        public Lock Gate { get; } = new();
        public bool IsRemoved { get; set; }
        public bool HasWritten { get; set; }
        public long LastWrite { get; set; }
        public int ConsecutiveFailures { get; set; }

        #endregion
    }
}

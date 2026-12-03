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

    // held for a whole pass, the writes and its completion, so nothing is released while it's used
    private readonly Lock _passLock = new();
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;
    private readonly double _timestampTicksPerTimeSpanTick;
    private readonly WorkerThread _worker;

    private ImmutableArray<Entry> _entries = [];
    private volatile bool _isStopRequested;
    private bool _isDisposed;
    private int _passCompletedFailures;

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
    /// Gets the time provider used for all deadlines.
    /// </summary>
    internal TimeProvider TimeProvider => _timeProvider;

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

    /// <summary>
    /// Gets or sets the function called on the loop thread after a pass over all queues in which at least one write succeeded.
    /// </summary>
    /// <remarks>
    /// Its result counts for every queue written in the pass. Anything but <see cref="UpdateResult.Ok"/> sends them again after the retry delay
    /// and counts as a failed write of each of them. Exceptions count as <see cref="UpdateResult.Retry"/>, they are logged and the loop continues.
    /// </remarks>
    internal Func<UpdateResult>? PassCompleted { get; set; }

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
    /// Removes the specified queue from this loop. Waits for a running pass to finish, its completion included.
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

        lock (_passLock)
            removed.IsRemoved = true;
    }

    /// <summary>
    /// Resets the number of failed writes in a row of the specified queue. Waits for a running pass to finish, its completion included.
    /// </summary>
    /// <param name="queue">The queue to reset.</param>
    internal void ResetFailures(UpdateQueue queue)
    {
        lock (_passLock)
        {
            foreach (Entry entry in _entries)
            {
                if (entry.Queue != queue) continue;

                entry.ConsecutiveFailures = 0;
                entry.IsWriteFailing = false;
            }
        }
    }

    /// <summary>
    /// Waits for a running pass to finish, its completion included. Returns right away on the loop thread.
    /// </summary>
    internal void WaitForPass()
    {
        // nothing to do inside, entering is the wait
        lock (_passLock) { }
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
        lock (_passLock)
        {
            bool hasWritten = false;
            foreach (Entry entry in _entries)
            {
                if (_isStopRequested) break;

                long? due = ProcessEntry(entry, ref hasWritten);
                if (due.HasValue && (!nextDue.HasValue || (due.Value < nextDue.Value)))
                    nextDue = due;
            }

            // what was written in a pass interrupted by a stop still needs to be completed
            // completing it can change the failures and with them the deadlines, they are taken again right away
            if (hasWritten && CompletePass() && !_isStopRequested) return TimeSpan.Zero;
        }

        if (_isStopRequested || !nextDue.HasValue) return null;

        // taken after the pass completed, so a slow completion doesn't shorten the interval
        long now = _timeProvider.GetTimestamp();
        return nextDue.Value <= now ? TimeSpan.Zero : _timeProvider.GetElapsedTime(now, nextDue.Value);
    }

    private long? ProcessEntry(Entry entry, ref bool hasWritten)
    {
        if (entry.IsRemoved) return null;

        long now = _timeProvider.GetTimestamp();
        (long? due, bool isHeartbeat) = GetNextWrite(entry, now);
        if (!due.HasValue || (due.Value > now)) return due;

        hasWritten |= Write(entry, isHeartbeat, now);
        return GetNextWrite(entry, now).due;
    }

    /// <summary>
    /// Completes the pass and settles the writes of the queues written in it.
    /// </summary>
    /// <returns><c>true</c> if the failures of a queue changed; otherwise, <c>false</c>.</returns>
    private bool CompletePass()
    {
        UpdateResult result;
        Exception? exception = null;
        try
        {
            result = PassCompleted?.Invoke() ?? UpdateResult.Ok;
        }
        catch (Exception ex)
        {
            result = UpdateResult.Retry;
            exception = ex;
        }

        if (result == UpdateResult.Ok)
        {
            if (_passCompletedFailures > 0)
                _logger.UpdatePassRecovered(Name, _passCompletedFailures);

            _passCompletedFailures = 0;
        }
        // only the first failure in a row is logged, the rest is counted
        else if (++_passCompletedFailures == 1)
        {
            if (exception != null)
                _logger.UpdatePassThrew(exception, Name);
            else
                _logger.UpdatePassFailed(Name, result);
        }

        bool hasChanged = false;
        foreach (Entry entry in _entries)
        {
            if (!entry.IsWrittenInPass) continue;

            entry.IsWrittenInPass = false;
            if (!entry.IsRemoved)
                hasChanged |= Settle(entry, result, exception != null);
        }

        return hasChanged;
    }

    // a write only reached the device once its pass is completed, SDKs that buffer the colors send them there
    private bool Settle(Entry entry, UpdateResult result, bool hasThrown)
    {
        if (result == UpdateResult.Ok)
        {
            if (entry.ConsecutiveFailures == 0) return false;

            // failures of the pass were logged by it
            if (entry.IsWriteFailing)
                _logger.QueueUpdateRecovered(Name, entry.Queue.Name, entry.ConsecutiveFailures);

            entry.ConsecutiveFailures = 0;
            entry.IsWriteFailing = false;
            return true;
        }

        // the colors written in the pass are lost, so all of them are sent again
        entry.Queue.RequestFlush();
        entry.ConsecutiveFailures++;
        RGBNetMetrics.CountWriteFailure(entry.Queue, result, hasThrown);
        WriteFailed?.Invoke(entry.Queue, result, entry.ConsecutiveFailures);
        return true;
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

    private bool Write(Entry entry, bool isHeartbeat, long now)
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

        // it counts as recovered once the pass is completed
        if (result == UpdateResult.Ok)
        {
            entry.IsWrittenInPass = true;
            return true;
        }

        entry.ConsecutiveFailures++;
        RGBNetMetrics.CountWriteFailure(queue, result, exception != null);
        WriteFailed?.Invoke(queue, result, entry.ConsecutiveFailures);

        // only the first failure in a row is logged, the rest is counted
        if (entry.IsWriteFailing) return false;
        entry.IsWriteFailing = true;

        if (exception != null)
            _logger.QueueUpdateThrew(exception, Name, queue.Name);
        else
            _logger.QueueUpdateFailed(Name, queue.Name, result);

        return false;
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
        public bool IsRemoved { get; set; }
        public bool HasWritten { get; set; }
        public long LastWrite { get; set; }
        public int ConsecutiveFailures { get; set; }
        public bool IsWriteFailing { get; set; }
        public bool IsWrittenInPass { get; set; }

        #endregion
    }
}

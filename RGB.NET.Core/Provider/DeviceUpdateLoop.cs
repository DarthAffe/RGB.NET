using System;
using System.Collections.Generic;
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

    private readonly ILogger _logger;
    private readonly WorkerThread _worker;

    private readonly double _timestampTicksPerTimeSpanTick;

    private readonly Lock _lock = new();
    private ImmutableArray<Entry> _entries = [];
    private volatile bool _isStopRequested;
    private bool _isDisposed;

    // A pass covers the writes and the completion, nothing is released before it ended
    private bool _isInPass;
    private long _passNumber;
    private TaskCompletionSource? _passEnded;
    private int _passCompletedFailures;

    // Callers of WaitForPendingWritesAsync, so a pass only looks at the entries if someone waits
    private int _pendingWriteWaiters;

    /// <summary>
    /// Gets the name of this loop.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets or sets the minimum time between two writes of a queue.
    /// </summary>
    /// <remarks>
    /// A queue can only make this longer.
    /// </remarks>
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
    /// Gets or sets the time after which a queue that was not written is written again.
    /// </summary>
    /// <remarks>
    /// This keeps the device alive.
    /// <see cref="Timeout.InfiniteTimeSpan"/> disables heartbeats. Queues are only kept alive after their first write.
    /// </remarks>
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
    internal TimeProvider TimeProvider { get; }

    /// <summary>
    /// Gets a bool indicating whether the thread of this loop is running.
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
    /// Occurs on the loop thread right before it waits.
    /// </summary>
    /// <remarks>
    /// The time until the next deadline is passed, or <c>null</c> if there is none.
    /// </remarks>
    internal event Action<TimeSpan?>? Waiting;

    /// <summary>
    /// Occurs on the loop thread after a write failed.
    /// </summary>
    /// <remarks>
    /// The result and the number of failures in a row are passed. Handlers must not block.
    /// </remarks>
    internal event Action<UpdateQueue, UpdateResult, int>? WriteFailed;

    /// <summary>
    /// Occurs on the loop thread after the first successful write of a queue, and after the first one after it was resumed.
    /// </summary>
    /// <remarks>
    /// A write is successful once its pass was completed. Handlers must not block.
    /// </remarks>
    internal event Action<UpdateQueue>? WriteSucceeded;

    /// <summary>
    /// Gets or sets the function called on the loop thread after a pass over all queues.
    /// </summary>
    /// <remarks>
    /// It is only called if at least one write of the pass succeeded.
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
        this.TimeProvider = timeProvider ?? TimeProvider.System;
        this._logger = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<DeviceUpdateLoop>();
        this._timestampTicksPerTimeSpanTick = (double)TimeProvider.TimestampFrequency / TimeSpan.TicksPerSecond;

        _worker = new WorkerThread(this, $"RGB.NET update loop ({name})", TimeProvider, Run,
                                   timeout => _logger.UpdateLoopStopTimedOut(Name, timeout),
                                   ex => _logger.UpdateLoopThreadFailed(ex, Name));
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
    /// Removes the specified queue from this loop.
    /// </summary>
    /// <remarks>
    /// The queue is not written anymore by the next pass. A running pass is not waited for, the returned task is.
    /// </remarks>
    /// <param name="queue">The queue to remove.</param>
    /// <returns>A task that completes once the running pass ended, its completion included.</returns>
    internal Task UnregisterAsync(UpdateQueue queue)
    {
        lock (_lock)
        {
            Entry? removed = null;
            foreach (Entry entry in _entries)
                if (entry.Queue == queue)
                    removed = entry;

            if (removed == null) return Task.CompletedTask;

            _entries = _entries.Remove(removed);
            removed.IsRemoved = true;
            ReleasePendingWrites(removed);
            return GetPassEnd();
        }
    }

    /// <summary>
    /// Resets the number of failed writes in a row of the specified queue.
    /// </summary>
    /// <remarks>
    /// The loop applies it before it looks at the queue again, a running pass is not waited for.
    /// </remarks>
    /// <param name="queue">The queue to reset.</param>
    internal void ResetFailures(UpdateQueue queue)
    {
        lock (_lock)
            foreach (Entry entry in _entries)
                if (entry.Queue == queue)
                    entry.IsResetRequested = true;
    }

    /// <summary>
    /// Gets a task that completes once the running pass ended, its completion included.
    /// </summary>
    /// <remarks>
    /// The task is completed already if no pass is running.
    /// A queue that is paused before is not written anymore once it completed. Do not block the loop thread on it, the pass would wait for itself.
    /// </remarks>
    /// <returns>A task that completes once the running pass ended.</returns>
    internal Task WaitForPassAsync()
    {
        lock (_lock)
            return GetPassEnd();
    }

    /// <summary>
    /// Gets a task that completes once a running write of the specified queue ended, the completion of its pass included.
    /// </summary>
    /// <remarks>
    /// The task is completed already if the running pass did not write the queue. A queue that is paused before is not written anymore once it completed.
    /// </remarks>
    /// <param name="queue">The queue.</param>
    /// <returns>A task that completes once the running write of the queue ended.</returns>
    internal Task WaitForWriteAsync(UpdateQueue queue)
    {
        lock (_lock)
        {
            if (!_isInPass) return Task.CompletedTask;

            foreach (Entry entry in _entries)
                if ((entry.Queue == queue) && (entry.WritePass == _passNumber))
                    return GetPassEnd();

            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Gets a task that completes once everything committed to the specified queue so far was written, the completion of the pass included.
    /// </summary>
    /// <remarks>
    /// The changes need one write at most, the rate limits apply. A failed write is not tried again for it.
    /// The task completes as well once the queue is paused or removed, or the loop is stopped.
    /// </remarks>
    /// <param name="queue">The queue.</param>
    /// <returns>A task that completes once the changes were written, completed already if there are none.</returns>
    internal Task WaitForPendingWritesAsync(UpdateQueue queue)
    {
        lock (_lock)
        {
            Entry? entry = null;
            foreach (Entry candidate in _entries)
                if (candidate.Queue == queue)
                    entry = candidate;

            if ((entry == null) || _isStopRequested || queue.IsPaused) return Task.CompletedTask;

            // Taken already, the write might still be running
            long take = queue.GetPendingTake();
            if (take <= queue.TakeCount)
                return _isInPass && (entry.WritePass == _passNumber) ? GetPassEnd() : Task.CompletedTask;

            TaskCompletionSource written = new(TaskCreationOptions.RunContinuationsAsynchronously);
            (entry.PendingWriteWaiters ??= []).Add((take, written));
            _pendingWriteWaiters++;
            return written.Task;
        }
    }

    /// <summary>
    /// Completes the waits for the pending writes of the specified queue, it is not written anymore.
    /// </summary>
    /// <param name="queue">The queue.</param>
    internal void ReleasePendingWrites(UpdateQueue queue)
    {
        lock (_lock)
        {
            if (_pendingWriteWaiters == 0) return;

            foreach (Entry entry in _entries)
                if (entry.Queue == queue)
                    ReleasePendingWrites(entry);
        }
    }

    // Under the lock
    private void ReleasePendingWrites(Entry entry, bool onlyWritten = false)
    {
        List<(long Take, TaskCompletionSource Written)>? waiters = entry.PendingWriteWaiters;
        if (waiters == null) return;

        long takeCount = entry.Queue.TakeCount;
        for (int i = waiters.Count - 1; i >= 0; i--)
        {
            if (onlyWritten && (waiters[i].Take > takeCount)) continue;

            waiters[i].Written.TrySetResult();
            waiters.RemoveAt(i);
            _pendingWriteWaiters--;
        }

        if (waiters.Count == 0)
            entry.PendingWriteWaiters = null;
    }

    // Only allocates if someone waits
    private Task GetPassEnd()
        => _isInPass ? (_passEnded ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task : Task.CompletedTask;

    private ImmutableArray<Entry> BeginPass()
    {
        // Together with the entries, so a queue removed after this is waited for
        lock (_lock)
        {
            _isInPass = true;
            _passNumber++;
            return _entries;
        }
    }

    private void EndPass()
    {
        TaskCompletionSource? passEnded;
        lock (_lock)
        {
            _isInPass = false;
            passEnded = _passEnded;
            _passEnded = null;

            // The takes of this pass ended with it
            if (_pendingWriteWaiters > 0)
                foreach (Entry entry in _entries)
                    ReleasePendingWrites(entry, onlyWritten: true);
        }

        passEnded?.TrySetResult();
    }

    /// <summary>
    /// Tells the loop that a queue has changes.
    /// </summary>
    /// <remarks>
    /// Starts the thread if it is not running yet.
    /// </remarks>
    internal void Signal()
    {
        if (_isStopRequested) return;

        _worker.Waiter.Wake();
        if (!_worker.IsRunning)
            StartThread();
    }

    /// <summary>
    /// Wakes the loop up to check its deadlines again.
    /// </summary>
    internal void Wake() => _worker.Waiter.Wake();

    private void StartThread()
    {
        lock (_lock)
        {
            if (_worker.IsRunning || _isStopRequested) return;

            _worker.Start();
        }
    }

    /// <summary>
    /// Stops the loop.
    /// </summary>
    /// <remarks>
    /// The returned task completes after the thread has exited.
    /// A stopped loop cannot be started again. If called from the loop thread, the loop exits after the current write.
    /// </remarks>
    /// <param name="cancellationToken">The token to cancel waiting for the thread.</param>
    /// <returns>A task that completes when the thread has exited.</returns>
    internal Task StopAsync(CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            _isStopRequested = true;
            ReleaseAllPendingWrites();
        }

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
        ImmutableArray<Entry> entries = BeginPass();
        try
        {
            bool hasWritten = false;
            foreach (Entry entry in entries)
            {
                if (_isStopRequested) break;

                long? due = ProcessEntry(entry, ref hasWritten);
                if (due.HasValue && (!nextDue.HasValue || (due.Value < nextDue.Value)))
                    nextDue = due;
            }

            // A pass interrupted by a stop still needs to be completed
            if (hasWritten && CompletePass(entries) && !_isStopRequested) return TimeSpan.Zero;
        }
        finally
        {
            EndPass();
        }

        if (_isStopRequested || !nextDue.HasValue) return null;

        // After the completion, so a slow completion does not shorten the interval
        long now = TimeProvider.GetTimestamp();
        return nextDue.Value <= now ? TimeSpan.Zero : TimeProvider.GetElapsedTime(now, nextDue.Value);
    }

    private long? ProcessEntry(Entry entry, ref bool hasWritten)
    {
        if (entry.IsRemoved) return null;

        if (entry.IsResetRequested)
        {
            entry.IsResetRequested = false;
            entry.ConsecutiveFailures = 0;
            entry.IsWriteFailing = false;
            entry.IsSuccessPending = true;
        }

        long now = TimeProvider.GetTimestamp();
        (long? due, bool isHeartbeat) = GetNextWrite(entry, now);
        if (!due.HasValue || (due.Value > now)) return due;

        // Marked before the pause is checked again, so WaitForWriteAsync either sees this write or the write sees the pause
        entry.MarkWriting(_passNumber);
        if (entry.Queue.IsPaused) return null;

        hasWritten |= Write(entry, isHeartbeat, now);
        return GetNextWrite(entry, now).due;
    }

    /// <summary>
    /// Completes the pass and settles the writes of the queues written in it.
    /// </summary>
    /// <returns><c>true</c> if the failures of a queue changed; otherwise, <c>false</c>.</returns>
    private bool CompletePass(ImmutableArray<Entry> entries)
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
        // Only the first failure in a row is logged
        else if (++_passCompletedFailures == 1)
        {
            if (exception != null)
                _logger.UpdatePassThrew(exception, Name);
            else
                _logger.UpdatePassFailed(Name, result);
        }

        bool hasChanged = false;
        foreach (Entry entry in entries)
        {
            if (!entry.IsWrittenInPass) continue;

            entry.IsWrittenInPass = false;
            if (!entry.IsRemoved)
                hasChanged |= Settle(entry, result, exception != null);
        }

        return hasChanged;
    }

    // A write only reached the device once its pass is completed, SDKs that buffer the colors send them there
    private bool Settle(Entry entry, UpdateResult result, bool hasThrown)
    {
        if (result == UpdateResult.Ok)
        {
            if (entry.IsSuccessPending)
            {
                entry.IsSuccessPending = false;
                WriteSucceeded?.Invoke(entry.Queue);
            }

            if (entry.ConsecutiveFailures == 0) return false;

            if (entry.IsWriteFailing)
                _logger.QueueUpdateRecovered(Name, entry.Queue.Name, entry.ConsecutiveFailures);

            entry.ConsecutiveFailures = 0;
            entry.IsWriteFailing = false;
            return true;
        }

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

        // HasPendingUpdate includes a pending rebind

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

        UpdateResult result;
        Exception? exception = null;
        try
        {
            // Nothing sent is no write, it neither starts the heartbeat nor completes a pass
            UpdateResult? processed = queue.Process(isHeartbeat);
            if (processed == null) return false;

            result = processed.Value;
        }
        catch (Exception ex)
        {
            result = UpdateResult.Retry;
            exception = ex;
        }

        entry.HasWritten = true;
        entry.LastWrite = now;

        if (result == UpdateResult.Ok)
        {
            entry.IsWrittenInPass = true;
            return true;
        }

        entry.ConsecutiveFailures++;
        RGBNetMetrics.CountWriteFailure(queue, result, exception != null);
        WriteFailed?.Invoke(queue, result, entry.ConsecutiveFailures);

        if (entry.IsWriteFailing) return false;
        entry.IsWriteFailing = true;

        if (exception != null)
            _logger.QueueUpdateThrew(exception, Name, queue.Name);
        else
            _logger.QueueUpdateFailed(Name, queue.Name, result);

        return false;
    }

    // Under the lock
    private void ReleaseAllPendingWrites()
    {
        if (_pendingWriteWaiters == 0) return;

        foreach (Entry entry in _entries)
            ReleasePendingWrites(entry);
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
            ReleaseAllPendingWrites();
        }
    }

    #endregion

    private sealed class Entry(UpdateQueue queue)
    {
        #region Properties & Fields

        private long _writePass;

        public UpdateQueue Queue { get; } = queue;

        /// <summary>
        /// Gets the number of the last pass that wrote the queue.
        /// </summary>
        public long WritePass => Volatile.Read(ref _writePass);

        // Set by other threads, the rest belongs to the loop thread
        public bool IsRemoved
        {
            get => Volatile.Read(ref field);
            set => Volatile.Write(ref field, value);
        }

        public bool IsResetRequested
        {
            get => Volatile.Read(ref field);
            set => Volatile.Write(ref field, value);
        }

        public bool HasWritten { get; set; }
        public long LastWrite { get; set; }
        public int ConsecutiveFailures { get; set; }
        public bool IsWriteFailing { get; set; }
        public bool IsWrittenInPass { get; set; }
        public bool IsSuccessPending { get; set; } = true;

        // Guarded by the lock of the loop
        public List<(long Take, TaskCompletionSource Written)>? PendingWriteWaiters { get; set; }

        #endregion

        #region Methods

        // A full fence, the pause is read after it
        public void MarkWriting(long pass) => Interlocked.Exchange(ref _writePass, pass);

        #endregion
    }
}

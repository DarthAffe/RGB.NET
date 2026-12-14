using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace RGB.NET.Core;

/// <inheritdoc />
/// <summary>
/// Represents an update trigger that requests updates in a set interval.
/// </summary>
/// <remarks>
/// Updates are requested on a dedicated thread against absolute deadlines, so the interval is kept on average without drifting.
/// If an update takes so long that the trigger falls more than one interval behind, the missed updates are skipped and counted in <see cref="SkippedFrames"/>.
/// </remarks>
public sealed class TimerUpdateTrigger : IUpdateTrigger
{
    #region Properties & Fields

    private readonly ILogger _logger;
    private readonly WorkerThread _worker;

    private readonly TimeProvider _timeProvider;
    private readonly double _timestampTicksPerTimeSpanTick;

    private long _intervalTicks;
    private int _isIntervalChanged;
    /// <summary>
    /// Gets or sets the time between two updates.
    /// </summary>
    public TimeSpan Interval
    {
        get => TimeSpan.FromTicks(Volatile.Read(ref _intervalTicks));
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);

            Volatile.Write(ref _intervalTicks, value.Ticks);
            Volatile.Write(ref _isIntervalChanged, 1);
            _worker.Waiter.Wake();
        }
    }

    private long _lastFrameDurationTicks;
    /// <summary>
    /// Gets the time the last update took.
    /// </summary>
    public TimeSpan LastFrameDuration => TimeSpan.FromTicks(Volatile.Read(ref _lastFrameDurationTicks));

    private long _skippedFrames;
    /// <summary>
    /// Gets the number of updates that were skipped because the trigger fell behind.
    /// </summary>
    public long SkippedFrames => Volatile.Read(ref _skippedFrames);

    /// <inheritdoc />
    public bool IsRunning => _worker.IsRunning;

    /// <summary>
    /// Gets a bool indicating whether the trigger waits on a high resolution timer.
    /// </summary>
    internal bool IsHighResolution => _worker.Waiter.IsHighResolution;

    /// <summary>
    /// Gets a bool indicating whether the trigger is disposed.
    /// </summary>
    internal bool IsDisposed => _worker.IsDisposed;

    /// <summary>
    /// Gets or sets the time dispose waits for the thread to stop.
    /// </summary>
    internal TimeSpan StopTimeout
    {
        get => _worker.StopTimeout;
        set => _worker.StopTimeout = value;
    }

    /// <summary>
    /// Occurs on the trigger thread right before it waits, with the time until the next update.
    /// </summary>
    internal event Action<TimeSpan>? Waiting;

    #endregion

    #region Events

    /// <inheritdoc />
    public event UpdateRequestedHandler? UpdateRequested;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="TimerUpdateTrigger"/> class.
    /// </summary>
    /// <param name="interval">The time between two updates.</param>
    /// <param name="timeProvider">The time provider used for all deadlines. <see cref="TimeProvider.System"/> if <c>null</c>.</param>
    /// <param name="loggerFactory">The logger factory used to create the logger of this trigger.</param>
    public TimerUpdateTrigger(TimeSpan interval, TimeProvider? timeProvider = null, ILoggerFactory? loggerFactory = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(interval, TimeSpan.Zero);

        this._intervalTicks = interval.Ticks;
        this._timeProvider = timeProvider ?? TimeProvider.System;
        this._logger = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<TimerUpdateTrigger>();
        this._timestampTicksPerTimeSpanTick = (double)_timeProvider.TimestampFrequency / TimeSpan.TicksPerSecond;

        _worker = new WorkerThread(this, "RGB.NET timer update trigger", _timeProvider, Loop,
                                   timeout => _logger.UpdateTriggerStopTimedOut(nameof(TimerUpdateTrigger), timeout),
                                   ex => _logger.UpdateTriggerThreadFailed(ex, nameof(TimerUpdateTrigger)));
    }

    #endregion

    #region Methods

    /// <summary>
    /// Creates a <see cref="TimerUpdateTrigger"/> requesting the specified number of updates per second.
    /// </summary>
    /// <param name="updatesPerSecond">The number of updates per second.</param>
    /// <param name="timeProvider">The time provider used for all deadlines. <see cref="TimeProvider.System"/> if <c>null</c>.</param>
    /// <param name="loggerFactory">The logger factory used to create the logger of this trigger.</param>
    /// <returns>The trigger.</returns>
    public static TimerUpdateTrigger FromRate(double updatesPerSecond, TimeProvider? timeProvider = null, ILoggerFactory? loggerFactory = null)
        => new(GetInterval(updatesPerSecond), timeProvider, loggerFactory);

    /// <summary>
    /// Calculates the interval for the specified number of updates per second.
    /// </summary>
    /// <param name="updatesPerSecond">The number of updates per second.</param>
    /// <returns>The interval.</returns>
    internal static TimeSpan GetInterval(double updatesPerSecond)
    {
        if (!double.IsFinite(updatesPerSecond) || (updatesPerSecond <= 0)) throw new ArgumentOutOfRangeException(nameof(updatesPerSecond), "The number of updates per second needs to be positive.");

        return TimeSpan.FromTicks(Math.Max(1, (long)Math.Round(TimeSpan.TicksPerSecond / updatesPerSecond)));
    }

    /// <inheritdoc />
    /// <remarks>
    /// The first update is requested right away.
    /// </remarks>
    public void Start() => _worker.Start();

    /// <inheritdoc />
    /// <remarks>
    /// If called from an update request, it returns right away and the trigger stops after the request returns.
    /// </remarks>
    public void Stop() => _worker.Stop();

    /// <inheritdoc />
    /// <remarks>
    /// If called from an update request, the trigger stops after it returns.
    /// </remarks>
    public Task StopAsync(CancellationToken cancellationToken = default) => _worker.StopAsync(cancellationToken);

    private void Loop(WorkerThread.Run run)
    {
        DeadlineWaiter waiter = _worker.Waiter;

        Volatile.Write(ref _isIntervalChanged, 0);
        long? last = null;
        while (!run.IsStopRequested)
        {
            long now = _timeProvider.GetTimestamp();
            long next = last.HasValue ? GetNextDeadline(last.Value, now) : now;

            if (next > now)
            {
                TimeSpan wait = _timeProvider.GetElapsedTime(now, next);
                waiter.Arm(wait);
                Waiting?.Invoke(wait);
                waiter.Wait();
                continue;
            }

            last = next;
            long start = _timeProvider.GetTimestamp();
            try
            {
                UpdateRequested?.Invoke(this, new UpdateRequest());
            }
            catch (Exception ex)
            {
                _logger.UpdateTriggerFailed(ex, nameof(TimerUpdateTrigger));
            }

            Volatile.Write(ref _lastFrameDurationTicks, _timeProvider.GetElapsedTime(start).Ticks);
        }
    }

    private long GetNextDeadline(long last, long now)
    {
        long interval = Math.Max(1, (long)(Interval.Ticks * _timestampTicksPerTimeSpanTick));
        long next = last + interval;

        if (Interlocked.Exchange(ref _isIntervalChanged, 0) == 1)
            return Math.Max(next, now);

        long behind = now - next;
        if (behind < interval) return next;

        long missed = behind / interval;
        Interlocked.Add(ref _skippedFrames, missed);
        RGBNetMetrics.CountSkippedFrames(missed);
        return next + (missed * interval);
    }

    /// <inheritdoc />
    /// <summary>
    /// Stops the trigger and waits up to five seconds for the thread to exit.
    /// </summary>
    public void Dispose() => _worker.Dispose();

    /// <inheritdoc />
    /// <summary>
    /// Stops the trigger and waits up to five seconds for the thread to exit.
    /// </summary>
    public ValueTask DisposeAsync() => _worker.DisposeAsync();

    #endregion
}

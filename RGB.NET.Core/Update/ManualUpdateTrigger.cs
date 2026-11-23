using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace RGB.NET.Core;

/// <summary>
/// Represents an update trigger that requests an update every time <see cref="Request"/> is called.
/// </summary>
/// <remarks>
/// Updates are requested on a dedicated thread. Requests made while an update is running are merged into one,
/// with the flags of all of them. Requests made while the trigger isn't running are kept until it's started.
/// </remarks>
public sealed class ManualUpdateTrigger : IUpdateTrigger
{
    #region Constants

    // set together with the flags, so a request without flags is still pending
    private const long PENDING = 1L << 32;

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly ILogger _logger;

    private long _pending;
    private volatile Run? _run;
    private bool _isDisposed;

    /// <inheritdoc />
    public bool IsRunning => _run != null;

    /// <summary>
    /// Gets or sets the time dispose waits for the thread to stop.
    /// </summary>
    internal TimeSpan StopTimeout { get; set; } = TimeSpan.FromSeconds(5);

    #endregion

    #region Events

    /// <inheritdoc />
    public event UpdateRequestedHandler? UpdateRequested;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="ManualUpdateTrigger"/> class.
    /// </summary>
    /// <param name="loggerFactory">The logger factory used to create the logger of this trigger.</param>
    public ManualUpdateTrigger(ILoggerFactory? loggerFactory = null)
    {
        this._logger = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<ManualUpdateTrigger>();
    }

    #endregion

    #region Methods

    /// <summary>
    /// Requests an update. The flags are merged with the ones of requests that are still pending.
    /// </summary>
    /// <param name="flags">The options of the update.</param>
    public void Request(UpdateFlags flags = UpdateFlags.None)
    {
        Interlocked.Or(ref _pending, PENDING | (uint)flags);
        _run?.Signal.Set();
    }

    /// <inheritdoc />
    public void Start()
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (_run != null) return;

            Run run = new();
            run.Thread = new Thread(() => Loop(run))
            {
                IsBackground = true,
                Name = "RGB.NET manual update trigger"
            };
            _run = run;
            run.Thread.Start();
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// If called from an update request, the trigger stops after it returns.
    /// </remarks>
    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        Run? run;
        lock (_lock)
        {
            run = _run;
            _run = null;
        }

        if (run == null) return Task.CompletedTask;

        run.IsStopRequested = true;
        run.Signal.Set();

        if (Thread.CurrentThread == run.Thread) return Task.CompletedTask;
        return run.Exited.Task.WaitAsync(cancellationToken);
    }

    private void Loop(Run run)
    {
        try
        {
            while (!run.IsStopRequested)
            {
                run.Signal.Reset();

                long pending = Interlocked.Exchange(ref _pending, 0);
                if ((pending & PENDING) == 0)
                {
                    run.Signal.Wait();
                    continue;
                }

                try
                {
                    UpdateRequested?.Invoke(this, new UpdateRequest((UpdateFlags)(uint)pending));
                }
                catch (Exception ex)
                {
                    _logger.UpdateTriggerFailed(ex, nameof(ManualUpdateTrigger));
                }
            }
        }
        finally
        {
            run.Exited.TrySetResult();
        }
    }

    /// <inheritdoc />
    /// <summary>
    /// Stops the trigger and waits up to five seconds for the thread to exit.
    /// </summary>
    public void Dispose()
    {
        MarkDisposed();

        if (!StopAsync().Wait(StopTimeout))
            _logger.UpdateTriggerStopTimedOut(nameof(ManualUpdateTrigger), StopTimeout);
    }

    /// <inheritdoc />
    /// <summary>
    /// Stops the trigger and waits up to five seconds for the thread to exit.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        MarkDisposed();

        try
        {
            await StopAsync().WaitAsync(StopTimeout).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            _logger.UpdateTriggerStopTimedOut(nameof(ManualUpdateTrigger), StopTimeout);
        }
    }

    private void MarkDisposed()
    {
        lock (_lock)
            _isDisposed = true;
    }

    #endregion

    private sealed class Run
    {
        // never disposed, a late request must not throw
        public ManualResetEventSlim Signal { get; } = new(false);
        public TaskCompletionSource Exited { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Thread? Thread { get; set; }
        public volatile bool IsStopRequested;
    }
}

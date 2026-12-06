using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace RGB.NET.Core;

/// <inheritdoc />
/// <summary>
/// Represents an update trigger that requests an update every time <see cref="Request"/> is called.
/// </summary>
/// <remarks>
/// Updates are requested on a dedicated thread. Requests made while an update is running are merged into one,
/// with the flags of all of them. Requests made while the trigger is not running are kept until it is started.
/// </remarks>
public sealed class ManualUpdateTrigger : IUpdateTrigger
{
    #region Constants

    // Set together with the flags, so a request without flags is still pending
    private const long PENDING = 1L << 32;

    #endregion

    #region Properties & Fields

    private readonly ILogger _logger;
    private readonly WorkerThread _worker;

    private long _pending;

    /// <inheritdoc />
    public bool IsRunning => _worker.IsRunning;

    /// <summary>
    /// Gets or sets the time dispose waits for the thread to stop.
    /// </summary>
    internal TimeSpan StopTimeout
    {
        get => _worker.StopTimeout;
        set => _worker.StopTimeout = value;
    }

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

        _worker = new WorkerThread(this, "RGB.NET manual update trigger", TimeProvider.System, Loop,
                                   timeout => _logger.UpdateTriggerStopTimedOut(nameof(ManualUpdateTrigger), timeout),
                                   ex => _logger.UpdateTriggerThreadFailed(ex, nameof(ManualUpdateTrigger)));
    }

    #endregion

    #region Methods

    /// <summary>
    /// Requests an update.
    /// </summary>
    /// <remarks>
    /// The flags are merged with the ones of requests that are still pending.
    /// </remarks>
    /// <param name="flags">The options of the update.</param>
    public void Request(UpdateFlags flags = UpdateFlags.None)
    {
        Interlocked.Or(ref _pending, PENDING | (uint)flags);
        _worker.Waiter.Wake();
    }

    /// <inheritdoc />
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
        while (!run.IsStopRequested)
        {
            long pending = Interlocked.Exchange(ref _pending, 0);
            if ((pending & PENDING) == 0)
            {
                _worker.Waiter.Wait();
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

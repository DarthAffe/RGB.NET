// ReSharper disable MemberCanBePrivate.Global

using System;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Core;

/// <inheritdoc cref="IUpdateTrigger" />
/// <summary>
/// Represents an update trigger that triggers in a set interval.
/// </summary>
public sealed class TimerUpdateTrigger : AbstractBindable, IUpdateTrigger
{
    #region Properties & Fields

    private readonly Lock _lock = new();

    /// <summary>
    /// Gets or sets the update loop of this trigger.
    /// </summary>
    private Task? _updateTask;

    /// <summary>
    /// Gets or sets the cancellation token source used to create the cancellation token checked by the <see cref="_updateTask"/>.
    /// </summary>
    private CancellationTokenSource? _updateTokenSource;

    /// <summary>
    /// Gets or sets the cancellation token checked by the <see cref="_updateTask"/>.
    /// </summary>
    private CancellationToken _updateToken;

    private double _updateFrequency = 1.0 / 30.0;
    /// <summary>
    /// Gets or sets the update-frequency in seconds. (Calculate by using '1.0 / updates per second')
    /// </summary>
    public double UpdateFrequency
    {
        get => _updateFrequency;
        set => SetProperty(ref _updateFrequency, value);
    }

    /// <summary>
    /// Gets the time it took the last update-loop cycle to run.
    /// </summary>
    public double LastUpdateTime { get; private set; }

    /// <inheritdoc />
    public bool IsRunning => _updateTask != null;

    #endregion

    #region Events

    /// <inheritdoc />
    public event UpdateRequestedHandler? UpdateRequested;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="TimerUpdateTrigger"/> class.
    /// </summary>
    /// <param name="autostart">A value indicating if the trigger should automatically <see cref="Start"/> right after construction.</param>
    public TimerUpdateTrigger(bool autostart = true)
    {
        if (autostart)
            Start();
    }

    #endregion

    #region Methods

    /// <summary>
    /// Starts the trigger if needed, causing it to performing updates.
    /// </summary>
    public void Start()
    {
        lock (_lock)
        {
            if (_updateTask == null)
            {
                _updateTokenSource?.Dispose();
                _updateTokenSource = new CancellationTokenSource();
                _updateTask = Task.Factory.StartNew(UpdateLoop, (_updateToken = _updateTokenSource.Token), TaskCreationOptions.LongRunning, TaskScheduler.Default);
            }
        }
    }

    /// <summary>
    /// Stops the trigger if running, causing it to stop performing updates.
    /// </summary>
    public void Stop()
    {
        lock (_lock)
        {
            if (_updateTask != null)
            {
                _updateTokenSource?.Cancel();
                try
                {
                    // ReSharper disable once MethodSupportsCancellation
                    _updateTask.Wait();
                }
                catch (AggregateException)
                {
                    // ignored
                }
                finally
                {
                    _updateTask.Dispose();
                    _updateTask = null;
                }
            }
        }
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        Stop();
        return Task.CompletedTask;
    }

    private void UpdateLoop()
    {
        using (TimerHelper.RequestHighResolutionTimer())
            while (!_updateToken.IsCancellationRequested)
                LastUpdateTime = TimerHelper.Execute(TimerExecute, UpdateFrequency * 1000);
    }

    private void TimerExecute() => UpdateRequested?.Invoke(this, new UpdateRequest());

    /// <inheritdoc />
    public void Dispose() => Stop();

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Stop();
        return ValueTask.CompletedTask;
    }

    #endregion
}

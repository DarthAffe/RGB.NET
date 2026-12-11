using System;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Core;

/// <summary>
/// Represents a dedicated background thread that can be started and stopped, and waits through a <see cref="DeadlineWaiter"/>.
/// </summary>
/// <remarks>
/// The owner only implements one run of the thread. It has to return once <see cref="Run.IsStopRequested"/> is set.
/// </remarks>
internal sealed class WorkerThread
{
    #region Properties & Fields

    private bool _isDisposed;

    private readonly object _owner;
    private readonly string _name;
    private readonly Action<Run> _run;
    private readonly Action<TimeSpan> _onStopTimedOut;
    private readonly Action<Exception> _onFailed;

    private readonly Lock _lock = new();
    private volatile Run? _current;

    /// <summary>
    /// Gets the waiter the thread waits on.
    /// </summary>
    /// <remarks>
    /// <see cref="StopAsync"/> wakes it.
    /// </remarks>
    public DeadlineWaiter Waiter { get; }

    /// <summary>
    /// Gets a bool indicating whether the thread is started and not stopped yet.
    /// </summary>
    public bool IsRunning => _current != null;

    /// <summary>
    /// Gets a bool indicating whether the thread is disposed.
    /// </summary>
    public bool IsDisposed
    {
        get
        {
            lock (_lock)
                return _isDisposed;
        }
    }

    /// <summary>
    /// Gets or sets the time dispose waits for the thread to stop.
    /// </summary>
    public TimeSpan StopTimeout { get; set; } = TimeSpan.FromSeconds(5);

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkerThread"/> class.
    /// </summary>
    /// <param name="owner">The object owning the thread, named in <see cref="ObjectDisposedException"/>s.</param>
    /// <param name="name">The name of the thread.</param>
    /// <param name="timeProvider">The time provider the waiter is based on.</param>
    /// <param name="run">One run of the thread.</param>
    /// <param name="onStopTimedOut">Called if dispose gave up waiting for the thread.</param>
    /// <param name="onFailed">Called on the thread if a run threw, the thread exits after it.</param>
    public WorkerThread(object owner, string name, TimeProvider timeProvider, Action<Run> run, Action<TimeSpan> onStopTimedOut, Action<Exception> onFailed)
    {
        this._owner = owner;
        this._name = name;
        this._run = run;
        this._onStopTimedOut = onStopTimedOut;
        this._onFailed = onFailed;

        Waiter = new DeadlineWaiter(timeProvider);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Starts the thread if it is not running.
    /// </summary>
    /// <returns><c>true</c> if the thread was started; <c>false</c> if it was already running.</returns>
    public bool Start()
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, _owner);
            if (_current != null) return false;

            Run run = new();
            run.Thread = new Thread(() => Execute(run))
            {
                IsBackground = true,
                Name = _name
            };
            _current = run;
            run.Thread.Start();
            return true;
        }
    }

    private void Execute(Run run)
    {
        try
        {
            _run(run);
        }
        catch (Exception ex)
        {
            // Last resort, an exception leaving the thread ends the process. The next start gets a new thread.
            lock (_lock)
                if (_current == run)
                    _current = null;

            try
            {
                _onFailed(ex);
            }
            catch
            {
                // Nothing left to report it to
            }
        }
        finally
        {
            run.Exited.TrySetResult();
        }
    }

    /// <summary>
    /// Stops the thread and blocks until it has exited.
    /// </summary>
    /// <remarks>
    /// If called from the thread itself, it returns right away and the thread exits once the current run returns.
    /// </remarks>
    public void Stop() => StopAsync().GetAwaiter().GetResult();

    /// <summary>
    /// Stops the thread.
    /// </summary>
    /// <remarks>
    /// The returned task completes after the thread has exited.
    /// If called from the thread itself, it exits once the current run returns.
    /// </remarks>
    /// <param name="cancellationToken">The token to cancel waiting for the thread.</param>
    /// <returns>A task that completes when the thread has exited.</returns>
    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        Run? run;
        lock (_lock)
        {
            run = _current;
            _current = null;
        }

        if (run == null) return Task.CompletedTask;

        run.IsStopRequested = true;
        Waiter.Wake();

        if (Thread.CurrentThread == run.Thread) return Task.CompletedTask;
        return run.Exited.Task.WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Stops the thread and waits up to <see cref="StopTimeout"/> for it to exit.
    /// </summary>
    /// <remarks>
    /// The thread cannot be started again. Only the first call does something.
    /// </remarks>
    public void Dispose()
    {
        if (!MarkDisposed()) return;

        if (StopAsync().Wait(StopTimeout))
            Waiter.Dispose();
        else
            _onStopTimedOut(StopTimeout);
    }

    /// <summary>
    /// Stops the thread and waits up to <see cref="StopTimeout"/> for it to exit.
    /// </summary>
    /// <remarks>
    /// The thread cannot be started again. Only the first call does something.
    /// </remarks>
    /// <returns>A task that completes when the thread is disposed.</returns>
    public async ValueTask DisposeAsync()
    {
        if (!MarkDisposed()) return;

        try
        {
            await StopAsync().WaitAsync(StopTimeout).ConfigureAwait(false);
            Waiter.Dispose();
        }
        catch (TimeoutException)
        {
            _onStopTimedOut(StopTimeout);
        }
    }

    // A second dispose would free the waiter while a thread that did not stop in time still uses it
    private bool MarkDisposed()
    {
        lock (_lock)
        {
            if (_isDisposed) return false;

            _isDisposed = true;
            return true;
        }
    }

    #endregion

    /// <summary>
    /// Represents one run of a <see cref="WorkerThread"/>.
    /// </summary>
    public sealed class Run
    {
        #region Properties & Fields

        /// <summary>
        /// Gets a bool indicating whether the run has to return.
        /// </summary>
        public bool IsStopRequested
        {
            get => Volatile.Read(ref field);
            internal set => Volatile.Write(ref field, value);
        }

        internal Thread? Thread { get; set; }
        internal TaskCompletionSource Exited { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        #endregion
    }
}

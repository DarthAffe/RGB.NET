using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace RGB.NET.Core.Provider;

/// <inheritdoc />
/// <summary>
/// Represents the base of all device-providers.
/// </summary>
/// <remarks>
/// It owns the session, watching, the update-loops, device naming and logging.
/// A provider only connects its SDK, creates its watcher and creates its devices.
/// </remarks>
/// <typeparam name="TOptions">The type of the options of the provider.</typeparam>
/// <typeparam name="TDescriptor">The type of the descriptors the watcher of the provider reports.</typeparam>
public abstract class RGBDeviceProvider<TOptions, TDescriptor> : IRGBDeviceProvider<TOptions>, IReconciledProvider<TDescriptor>
    where TOptions : RGBDeviceProviderOptions
    where TDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    private bool _isDisposed;
    private bool _areLoopsClosed;
    private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);

    // The SDK hooks of the session and of the control hand-over run one after another
    private readonly SemaphoreSlim _sessionLock = new(1, 1);

    private readonly ILoggerFactory _loggerFactory;
    private readonly Dictionary<int, DeviceUpdateLoop> _updateLoops = [];

    private readonly Dictionary<DeviceId, (string BaseName, string Name)> _deviceNames = [];
    private readonly HashSet<string> _usedDeviceNames = [];

    private readonly DeviceReconciler<TDescriptor> _reconciler;

    private TaskCompletionSource? _startSignal;
    private readonly List<ProviderProblem> _startProblems = [];

    // The skipped definitions, reported by every start
    private readonly ImmutableArray<ProviderProblem> _optionsProblems;

    private CancellationTokenSource? _stopCts;
    private Task? _sessionTask;

    private TaskCompletionSource<Exception?>? _sessionEnded;
    private CancellationTokenSource? _watchEnumeration;
    private volatile bool _isSessionConnected;

    // Whether the SDK of the current session handed over the control, changed under the lifecycle lock
    private bool _isSessionReleased;

    bool IRGBDeviceProvider.IsCoreImplementation => true;

    /// <summary>
    /// Gets or sets the time <see cref="DisposeAsync"/> waits for a running start or stop and for the stop itself.
    /// </summary>
    internal TimeSpan DisposeTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <inheritdoc />
    public string Name { get; }

    private volatile ProviderState _state;
    /// <inheritdoc />
    public ProviderState State => _state;

    private volatile ProviderProblem? _problem;
    /// <inheritdoc />
    public ProviderProblem? Problem => _problem;

    /// <inheritdoc />
    public ImmutableArray<IRGBDevice> Devices => _reconciler.Devices;

    /// <inheritdoc />
    /// <remarks>
    /// Providers that can hand over the control override it together with <see cref="ReleaseControlCoreAsync"/> and <see cref="ResumeControlCoreAsync"/>.
    /// </remarks>
    public virtual bool SupportsControlHandoff => false;

    /// <summary>
    /// Gets the copy of the options this provider works with.
    /// </summary>
    protected TOptions Options { get; }

    /// <summary>
    /// Gets the logger of this provider.
    /// </summary>
    protected ILogger Logger { get; }

    /// <summary>
    /// Gets the minimum time between two writes the SDK allows.
    /// </summary>
    /// <remarks>
    /// It is used if <see cref="RGBDeviceProviderOptions.MinUpdateInterval"/> is not set.
    /// </remarks>
    protected virtual TimeSpan DefaultMinUpdateInterval => TimeSpan.Zero;

    /// <summary>
    /// Gets a bool indicating whether the SDK allows only one session per process.
    /// </summary>
    /// <remarks>
    /// If it does, only one provider of this type is connected at a time.
    /// The connect of another one fails before <see cref="ConnectSessionAsync"/> and is retried as set by <see cref="RGBDeviceProviderOptions.SessionRetry"/>.
    /// It connects once the first one stopped.
    /// </remarks>
    protected virtual bool IsExclusivePerProcess => false;

    #endregion

    #region Events

    /// <inheritdoc />
    public event EventHandler<DevicesChangedEventArgs>? DevicesChanged;

    /// <inheritdoc />
    public event EventHandler<ProviderStateChangedEventArgs>? StateChanged;

    /// <inheritdoc />
    public event EventHandler<DeviceConnectionChangedEventArgs>? DeviceConnectionChanged;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="RGBDeviceProvider{TOptions,TDescriptor}"/> class.
    /// </summary>
    /// <param name="name">The name of the provider. It is also the <see cref="DeviceId.Provider"/> of its devices and cannot contain ':'.</param>
    /// <param name="options">The options of the provider. They are copied, so later changes have no effect.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update-loops.</param>
    /// <remarks>
    /// Definitions with problems are removed from the copy of the options. They are logged and reported by every start, see <see cref="RGBDeviceProviderOptions.GetProblems"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">The name or an option outside of the definitions is invalid.</exception>
    protected RGBDeviceProvider(string name, TOptions options, ILoggerFactory? loggerFactory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(options);
        if (name.Contains(':')) throw new ArgumentException("The provider name cannot contain ':'.", nameof(name));

        TOptions copy = (TOptions)options.Clone();
        IReadOnlyList<OptionsProblem> problems = copy.GetProblems();

        string[] invalid = [.. problems.Where(x => x.Definition == null).Select(x => x.Message)];
        if (invalid.Length > 0) throw new ArgumentException($"Invalid provider options: {string.Join(" ", invalid)}", nameof(options));

        if (problems.Count > 0)
            copy.RemoveDefinitions(problems.Select(x => x.Definition!).ToHashSet(ReferenceEqualityComparer.Instance));

        this.Name = name;
        this.Options = copy;
        this._loggerFactory = loggerFactory ?? NullLoggerFactory.Instance;
        this.Logger = _loggerFactory.CreateLogger(GetType());
        this._reconciler = new DeviceReconciler<TDescriptor>(this, copy, Logger);

        _optionsProblems = [.. problems.Select(x => new ProviderProblem(null, ProviderProblemKind.InvalidConfiguration, $"The provider '{name}' skipped a definition: {x.Message}"))];
        foreach (OptionsProblem problem in problems)
            Logger.ProviderDefinitionSkipped(name, problem.Property, problem.Message);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Loads the SDK and connects to its service.
    /// </summary>
    /// <remarks>
    /// An exception means the session is not available and the start is retried as set by <see cref="RGBDeviceProviderOptions.SessionRetry"/>. The provider has to clean up a failed connect itself,
    /// <see cref="DisconnectSessionAsync"/> is only called after a successful one.
    /// If <see cref="IsExclusivePerProcess"/> is <c>true</c> no other provider of this type is connected while it runs.
    /// It never runs at the same time as <see cref="DisconnectSessionAsync"/>, <see cref="ReleaseControlCoreAsync"/> or <see cref="ResumeControlCoreAsync"/>.
    /// </remarks>
    /// <param name="cancellationToken">
    /// The token of the stop. It cancels the connect and stays valid until <see cref="DisconnectSessionAsync"/> is done, so the session can keep it
    /// to end work a stop should not wait for, like a request to the service that <see cref="CreateDevice"/> blocks on.
    /// </param>
    /// <returns>A task that completes when the session is connected.</returns>
    protected abstract ValueTask ConnectSessionAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Disconnects from the service and unloads the SDK.
    /// </summary>
    /// <remarks>
    /// It is called after the session was lost and when the provider stops, after all devices are disposed.
    /// It never runs at the same time as <see cref="ConnectSessionAsync"/>, <see cref="ReleaseControlCoreAsync"/> or <see cref="ResumeControlCoreAsync"/>.
    /// </remarks>
    /// <param name="cancellationToken">The token to cancel the disconnect.</param>
    /// <returns>A task that completes when the session is disconnected.</returns>
    protected abstract ValueTask DisconnectSessionAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Creates the watcher reporting the devices.
    /// </summary>
    /// <remarks>
    /// It is called after every connect of the session.
    /// </remarks>
    /// <returns>The watcher.</returns>
    protected abstract IDeviceWatcher<TDescriptor> CreateWatcher();

    /// <summary>
    /// Creates the device for the specified descriptor.
    /// </summary>
    /// <remarks>
    /// Its id has to be the one of the descriptor.
    /// </remarks>
    /// <param name="descriptor">The description of the device.</param>
    /// <returns>The device.</returns>
    protected abstract RGBDevice CreateDevice(TDescriptor descriptor);

    /// <summary>
    /// Lets a disconnected device use the hardware described by the specified descriptor.
    /// </summary>
    /// <remarks>
    /// The device keeps its LEDs, placement and settings. If this returns <c>false</c> the device is removed and a new one is created.
    /// If it throws, the device stays disconnected and is tried again after a delay, see <see cref="DeviceWatchOptions.ReconnectRetry"/>.
    /// It is never called while a write of the device is still running, or if the <see cref="DeviceDescriptor.UsbId"/> changed. After a successful rebind every LED is sent again, unless the device never got a frame.
    /// </remarks>
    /// <param name="device">The disconnected device.</param>
    /// <param name="descriptor">The description of the hardware.</param>
    /// <returns><c>true</c> if the device uses the hardware now; otherwise, <c>false</c>.</returns>
    protected virtual bool TryRebind(RGBDevice device, TDescriptor descriptor) => false;

    /// <summary>
    /// Hands the control over the devices to another application.
    /// </summary>
    /// <remarks>
    /// Only called if <see cref="SupportsControlHandoff"/> is <c>true</c>, while the session is connected.
    /// It never runs at the same time as <see cref="ConnectSessionAsync"/>, <see cref="DisconnectSessionAsync"/> or <see cref="ResumeControlCoreAsync"/>.
    /// </remarks>
    /// <param name="cancellationToken">The token to cancel the operation.</param>
    /// <returns>A task that completes when the control is released.</returns>
    protected virtual ValueTask ReleaseControlCoreAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <summary>
    /// Takes back the control over the devices.
    /// </summary>
    /// <remarks>
    /// Only called if <see cref="SupportsControlHandoff"/> is <c>true</c>, while the session that released the control is connected.
    /// It never runs at the same time as <see cref="ConnectSessionAsync"/>, <see cref="DisconnectSessionAsync"/> or <see cref="ReleaseControlCoreAsync"/>.
    /// </remarks>
    /// <param name="cancellationToken">The token to cancel the operation.</param>
    /// <returns>A task that completes when the control is taken back.</returns>
    protected virtual ValueTask ResumeControlCoreAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <summary>
    /// Gets the update-loop of the specified group.
    /// </summary>
    /// <remarks>
    /// It is created on first use and started with the first write.
    /// By default all devices share one loop. Providers writing devices that do not depend on each other, like network devices, use one group per device,
    /// so a slow device does not stall the others.
    /// </remarks>
    /// <param name="group">The group of the loop.</param>
    /// <returns>The update-loop.</returns>
    protected DeviceUpdateLoop GetUpdateLoop(int group = 0)
    {
        lock (_lock)
        {
            // Not before the teardown is done, a device might still arrive while the dispose waits for it
            ObjectDisposedException.ThrowIf(_areLoopsClosed, this);

            if (!_updateLoops.TryGetValue(group, out DeviceUpdateLoop? loop))
            {
                loop = new DeviceUpdateLoop(group == 0 ? Name : $"{Name} ({group})", Options.TimeProvider, _loggerFactory)
                       {
                           MinUpdateInterval = Options.MinUpdateInterval ?? DefaultMinUpdateInterval
                       };
                loop.WriteFailed += OnWriteFailed;
                loop.WriteSucceeded += OnWriteSucceeded;
                loop.PassCompleted = () => OnUpdatePassCompleted(group);
                _updateLoops.Add(group, loop);
            }

            return loop;
        }
    }

    /// <summary>
    /// Gets the display name for the specified device.
    /// </summary>
    /// <remarks>
    /// It is "Manufacturer Model", made unique in this provider by a counter.
    /// The same id keeps its name as long as its manufacturer and model stay the same.
    /// </remarks>
    /// <param name="descriptor">The description of the device.</param>
    /// <returns>The name of the device.</returns>
    protected string GetDeviceName(DeviceDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);

        string baseName = $"{descriptor.Manufacturer} {descriptor.Model}";
        lock (_lock)
        {
            if (_deviceNames.TryGetValue(descriptor.Id, out (string BaseName, string Name) known))
            {
                if (known.BaseName == baseName) return known.Name;

                // A device named generically before its strings were read
                _usedDeviceNames.Remove(known.Name);
            }

            string name = baseName;
            for (int i = 2; !_usedDeviceNames.Add(name); i++)
                name = $"{baseName} ({i})";

            _deviceNames[descriptor.Id] = (baseName, name);
            return name;
        }
    }

    /// <summary>
    /// Reports that the session to the SDK or service was lost.
    /// </summary>
    /// <remarks>
    /// The provider disconnects and connects again.
    /// It is safe to call from any thread and never blocks. A loss reported while <see cref="ConnectSessionAsync"/> runs ends the session right after the connect,
    /// before the devices were found it counts as <see cref="ProviderState.Unavailable"/>.
    /// </remarks>
    /// <param name="reason">The exception that caused the loss, if there is one.</param>
    protected void ReportSessionLost(Exception? reason = null)
    {
        TaskCompletionSource<Exception?>? sessionEnded;
        lock (_lock)
            sessionEnded = _sessionEnded;

        sessionEnded?.TrySetResult(reason);
    }

    /// <summary>
    /// Called on the thread of an update-loop after a pass over its queues.
    /// </summary>
    /// <remarks>
    /// It is only called if at least one write of the pass succeeded, heartbeats included.
    /// SDKs that buffer the colors of all devices and need an explicit flush call it here, once per pass instead of once per device.
    /// The loop waits for it before its next pass, so it should not block.
    /// The result counts for every queue written in the pass: anything but <see cref="UpdateResult.Ok"/> sends their LEDs again after the retry delay
    /// and counts as a failed write, so <see cref="UpdateResult.SessionLost"/> and <see cref="UpdateResult.DeviceGone"/> work as they do for a queue.
    /// Exceptions count as <see cref="UpdateResult.Retry"/> and do not stop the loop.
    /// </remarks>
    /// <param name="group">The group of the loop, as passed to <see cref="GetUpdateLoop"/>.</param>
    /// <returns>The result of the flush.</returns>
    protected virtual UpdateResult OnUpdatePassCompleted(int group) => UpdateResult.Ok;

    /// <summary>
    /// Called right before every <see cref="ConnectSessionAsync"/>.
    /// </summary>
    /// <remarks>
    /// An exception counts as a failed connect.
    /// </remarks>
    private protected virtual void OnConnecting() { }

    /// <summary>
    /// Called at the end of every stop, after the update-loops, the devices and the session are gone.
    /// </summary>
    private protected virtual void OnStopped() { }

    private void OnWriteFailed(UpdateQueue queue, UpdateResult result, int consecutiveFailures)
    {
        if (result == UpdateResult.SessionLost)
            ReportSessionLost();
        else if ((queue.Device != null) && ((result == UpdateResult.DeviceGone) || (consecutiveFailures >= Options.Watch.FailuresUntilDisconnected)))
            _reconciler.ReportWriteFailed(queue.Device, result);
    }

    private void OnWriteSucceeded(UpdateQueue queue)
    {
        if (queue.Device != null)
            _reconciler.ReportWriteSucceeded(queue.Device);
    }

    /// <inheritdoc />
    public async Task<ProviderStartResult> StartAsync(CancellationToken cancellationToken = default)
    {
        TaskCompletionSource startSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);

        await _lifecycleLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (_sessionTask != null)
            {
                // Without retries a failed or lost session ends by itself
                bool hasSessionEnded = _sessionTask.IsCompleted || (!Options.SessionRetry.Enabled && (State is ProviderState.Unavailable or ProviderState.Lost));
                if (!hasSessionEnded) throw new InvalidOperationException($"The provider '{Name}' is already started.");

                await StopCoreAsync().ConfigureAwait(false);
            }

            lock (_lock)
            {
                _startSignal = startSignal;
                _startProblems.Clear();
                _startProblems.AddRange(_optionsProblems);
            }

            Logger.ProviderStarting(Name);
            _stopCts = new CancellationTokenSource();
            CancellationToken stopToken = _stopCts.Token;

            _reconciler.Start(stopToken);
            _sessionTask = Task.Run(() => RunSessionAsync(stopToken), CancellationToken.None);
        }
        finally
        {
            _lifecycleLock.Release();
        }

        try
        {
            await startSignal.Task.WaitAsync(Options.StartTimeout, Options.TimeProvider, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            Logger.ProviderStartTimedOut(Name, Options.StartTimeout);
            AddStartProblem(new ProviderProblem(null, ProviderProblemKind.Timeout, $"The provider '{Name}' did not find its devices within {Options.StartTimeout}."));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await StopAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }

        lock (_lock)
        {
            if (_startSignal == startSignal)
                _startSignal = null;

            return new ProviderStartResult(State, Devices, [.. _startProblems]);
        }
    }

    private async Task RunSessionAsync(CancellationToken stopToken)
    {
        try
        {
            int attempt = 0;
            int connectFailures = 0;
            while (true)
            {
                SetState(ProviderState.Connecting);

                ProviderProblem? problem = await ConnectAsync(connectFailures, stopToken).ConfigureAwait(false);
                if (problem == null)
                {
                    long connected = Options.TimeProvider.GetTimestamp();
                    await ReapplyControlReleaseAsync(stopToken).ConfigureAwait(false);
                    SetState(ProviderState.Ready);

                    (Exception? reason, bool hasSnapshot) = await WatchSessionAsync(connectFailures, stopToken).ConfigureAwait(false);
                    TimeSpan duration = Options.TimeProvider.GetElapsedTime(connected);
                    if (hasSnapshot)
                    {
                        // Paused first, so no write uses the SDK while it is disconnected
                        await _reconciler.ReportSessionLostAsync(reason).WaitAsync(stopToken).ConfigureAwait(false);
                    }

                    // A stop leaves the waiting and the disconnect to the teardown
                    await WaitForWritesAsync(GetUpdateLoops()).WaitAsync(stopToken).ConfigureAwait(false);
                    await _sessionLock.WaitAsync(stopToken).ConfigureAwait(false);
                    try
                    {
                        await DisconnectAsync().ConfigureAwait(false);
                    }
                    finally
                    {
                        _sessionLock.Release();
                    }

                    if (hasSnapshot)
                    {
                        // A service dropping every session right after the connect is not hammered
                        if (duration >= Options.SessionRetry.MaxDelay)
                            attempt = 0;

                        connectFailures = 0;
                        Logger.SessionLost(reason, Name);
                        SetState(ProviderState.Lost, new ProviderProblem(null, ProviderProblemKind.ServiceUnavailable, $"The provider '{Name}' lost its session.", reason));
                    }
                    else
                    {
                        connectFailures++;
                        SetUnavailable(new ProviderProblem(null, GetProblemKind(reason), $"Failed to enumerate the devices of the provider '{Name}'.", reason));
                    }
                }
                else
                {
                    connectFailures++;
                    SetUnavailable(problem);
                }

                if (!Options.SessionRetry.Enabled) return;

                TimeSpan delay = Options.SessionRetry.GetDelay(attempt++);
                Logger.SessionRetryScheduled(Name, delay);
                await Task.Delay(delay, Options.TimeProvider, stopToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stopToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Logger.ProviderFailed(ex, Name);
        }
        finally
        {
            CompleteStart();
        }
    }

    private async Task<ProviderProblem?> ConnectAsync(int previousFailures, CancellationToken stopToken)
    {
        await _sessionLock.WaitAsync(stopToken).ConfigureAwait(false);
        try
        {
            // Before the SDK is loaded, another provider might be using it
            if (IsExclusivePerProcess && !ExclusiveSessions.TryAcquire(this, out object owner))
                throw new RGBDeviceException(GetExclusiveSessionMessage(owner)) { Kind = ProviderProblemKind.ServiceUnavailable };

            // Before the connect, the SDK might report the loss right away
            lock (_lock)
                _sessionEnded = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);

            OnConnecting();
            await ConnectSessionAsync(stopToken).ConfigureAwait(false);
            _isSessionReleased = false;
            _isSessionConnected = true;
            Logger.SessionConnected(Name);
            return null;
        }
        catch (OperationCanceledException) when (stopToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            ProviderProblemKind kind = GetProblemKind(ex);
            if (previousFailures == 0)
                Logger.SessionConnectFailed(ex, Name, kind);
            else
                Logger.SessionConnectFailedAgain(ex, Name, previousFailures + 1);

            return new ProviderProblem(null, kind, $"Failed to connect the session of the provider '{Name}': {ex.Message}", ex);
        }
        finally
        {
            if (!_isSessionConnected)
            {
                lock (_lock)
                    _sessionEnded = null;

                ExclusiveSessions.Release(this);
            }

            _sessionLock.Release();
        }
    }

    private string GetExclusiveSessionMessage(object owner)
    {
        // Same type, so it is this class
        bool isOwnerDisposed;
        RGBDeviceProvider<TOptions, TDescriptor> provider = (RGBDeviceProvider<TOptions, TDescriptor>)owner;
        lock (provider._lock)
            isOwnerDisposed = provider._isDisposed;

        return isOwnerDisposed
                   ? $"A disposed {GetType().Name} still waits for its SDK to return. The SDK supports only one session per process, restart the process if it does not return."
                   : $"Another {GetType().Name} is connected. Its SDK supports only one session per process.";
    }

    private void SetUnavailable(ProviderProblem problem)
    {
        AddStartProblem(problem);
        SetState(ProviderState.Unavailable, problem);
        CompleteStart();
    }

    private async Task<(Exception? reason, bool hasSnapshot)> WatchSessionAsync(int previousFailures, CancellationToken stopToken)
    {
        // Created by the connect
        TaskCompletionSource<Exception?> sessionEnded;
        lock (_lock)
            sessionEnded = _sessionEnded!;

        using CancellationTokenSource sessionCts = CancellationTokenSource.CreateLinkedTokenSource(stopToken);
        StrongBox<bool> hasSnapshot = new();
        Task watch = WatchAsync(sessionEnded, hasSnapshot, previousFailures, sessionCts.Token);

        Exception? reason;
        using (stopToken.Register(() => sessionEnded.TrySetResult(null)))
            reason = await sessionEnded.Task.ConfigureAwait(false);

        lock (_lock)
            _sessionEnded = null;

        await sessionCts.CancelAsync().ConfigureAwait(false);
        await watch.ConfigureAwait(false);

        stopToken.ThrowIfCancellationRequested();
        return (reason, hasSnapshot.Value);
    }

    private async Task WatchAsync(TaskCompletionSource<Exception?> sessionEnded, StrongBox<bool> hasSnapshot, int previousFailures, CancellationToken cancellationToken)
    {
        IDeviceWatcher<TDescriptor>? watcher = null;
        try
        {
            watcher = CreateWatcher();
            while (true)
            {
                CancellationTokenSource enumeration = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                lock (_lock)
                    _watchEnumeration = enumeration;

                try
                {
                    await foreach (DeviceEvent<TDescriptor> deviceEvent in watcher.WatchAsync(enumeration.Token).ConfigureAwait(false))
                    {
                        bool isFirst = !hasSnapshot.Value && (deviceEvent is DeviceEvent<TDescriptor>.Snapshot);
                        if (isFirst)
                            hasSnapshot.Value = true;

                        _reconciler.ReportWatcherEvent(deviceEvent, isFirst);

                        // Without watching every snapshot ends the enumeration
                        if (!Options.Watch.Enabled && (deviceEvent is DeviceEvent<TDescriptor>.Snapshot)) break;
                    }

                    // The watcher will not report anything else until it is asked for a fresh snapshot
                    await Task.Delay(Timeout.InfiniteTimeSpan, enumeration.Token).ConfigureAwait(false);
                }
                // Canceled for a fresh snapshot, IO often fails with its own exception then
                catch (Exception) when (enumeration.IsCancellationRequested && !cancellationToken.IsCancellationRequested) { }
                finally
                {
                    lock (_lock)
                        if (_watchEnumeration == enumeration)
                            _watchEnumeration = null;

                    enumeration.Dispose();
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            // A watcher failing before its first snapshot is retried like a failed connect
            if (hasSnapshot.Value || (previousFailures == 0))
                Logger.WatcherFailed(ex, Name);
            else
                Logger.WatcherFailedAgain(ex, Name, previousFailures + 1);

            sessionEnded.TrySetResult(ex);
        }
        finally
        {
            if (watcher != null)
            {
                try
                {
                    await watcher.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Logger.WatcherDisposeFailed(ex, Name);
                }
            }
        }
    }

    /// <summary>
    /// Ends the current enumeration of the watcher to start over with a fresh snapshot.
    /// </summary>
    private void RequestSnapshot()
    {
        // Under the lock, so the watcher cannot dispose it in between
        lock (_lock)
            _ = _watchEnumeration?.CancelAsync();
    }

    private DeviceUpdateLoop[] GetUpdateLoops()
    {
        lock (_lock)
            return [.. _updateLoops.Values];
    }

    /// <summary>
    /// Waits until the SDK is not used by a write anymore.
    /// </summary>
    /// <remarks>
    /// The queues have to be paused or removed before. Waits for the running passes of the specified loops and for the devices that are still disposed.
    /// Never called while the reconciler changes the devices, a hanging write must not block the devices of the other loops.
    /// </remarks>
    /// <param name="loops">The loops of the provider.</param>
    /// <returns>A task that completes once the SDK is idle.</returns>
    private Task WaitForWritesAsync(DeviceUpdateLoop[] loops)
        => Task.WhenAll([_reconciler.WaitForDisposalsAsync(), .. loops.Select(x => x.WaitForPassAsync())]);

    private async Task DisconnectAsync()
    {
        if (!_isSessionConnected) return;
        _isSessionConnected = false;

        try
        {
            await DisconnectSessionAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.SessionDisconnectFailed(ex, Name);
        }

        ExclusiveSessions.Release(this);
    }

    /// <inheritdoc />
    public Task WaitForPendingWritesAsync(CancellationToken cancellationToken = default)
    {
        // Without the lock of the reconciler, it is held while a slow SDK creates a device
        List<Task>? pending = null;
        foreach (IRGBDevice device in Devices)
        {
            if (device.ConnectionState != DeviceConnectionState.Connected) continue;

            Task written = ((RGBDevice)device).UpdateQueue.WaitForPendingWritesAsync();
            if (!written.IsCompleted)
                (pending ??= []).Add(written);
        }

        return pending == null ? Task.CompletedTask : Task.WhenAll(pending).WaitAsync(cancellationToken);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The provider is <see cref="ProviderState.Stopping"/> first. The watcher stops and the devices are removed right away.
    /// After that the session task and the update-loops end, and the session is disconnected once no write uses the SDK anymore.
    /// The token lets the caller stop waiting, the stop goes on in the background until the SDK returned. A start or stop waits for it until then.
    /// From a handler of an event of the provider or of its devices await it, do not wait for it, the stop waits for the thread raising the event.
    /// </remarks>
    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycleLock.WaitAsync(cancellationToken).ConfigureAwait(false);

        await RunAndReleaseLifecycleLockAsync(StopCoreAsync).WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs the action on the thread pool and releases the lifecycle lock after it. The caller needs to hold the lock.
    /// </summary>
    /// <remarks>
    /// Even an SDK blocking synchronously, in the action or while the reconciler creates a device, cannot keep the caller.
    /// </remarks>
    /// <param name="action">The action to run.</param>
    /// <returns>A task that completes with the action.</returns>
    private Task RunAndReleaseLifecycleLockAsync(Func<Task> action)
        => Task.Run(async () =>
        {
            try
            {
                await action().ConfigureAwait(false);
            }
            finally
            {
                _lifecycleLock.Release();
            }
        }, CancellationToken.None);

    private async Task StopCoreAsync()
    {
        if (_sessionTask == null) return;

        SetState(ProviderState.Stopping);
        await _stopCts!.CancelAsync().ConfigureAwait(false);

        // Before anything that might wait for a hanging SDK, the devices are not written anymore anyway
        await _reconciler.StopAsync().ConfigureAwait(false);

        // A connect that ignores the token keeps the stop here
        await _sessionTask.ConfigureAwait(false);

        DeviceUpdateLoop[] loops;
        lock (_lock)
        {
            loops = [.. _updateLoops.Values];
            _updateLoops.Clear();
        }

        foreach (DeviceUpdateLoop loop in loops)
        {
            loop.WriteFailed -= OnWriteFailed;
            loop.WriteSucceeded -= OnWriteSucceeded;
            await loop.DisposeAsync().ConfigureAwait(false);
        }

        // A loop whose thread did not stop in time might still be inside the SDK
        await WaitForWritesAsync(loops).ConfigureAwait(false);
        await DisconnectAsync().ConfigureAwait(false);
        OnStopped();

        _stopCts.Dispose();
        _stopCts = null;
        _sessionTask = null;

        SetState(ProviderState.Stopped);
        Logger.ProviderStopped(Name);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The devices stop being written before the SDK hands over the control. If that fails they are connected again and the exception is thrown.
    /// Devices that arrive or return until <see cref="ResumeControlAsync"/> are suspended as well, and the control is released again after the session reconnects.
    /// </remarks>
    public async Task ReleaseControlAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycleLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        await RunAndReleaseLifecycleLockAsync(() => ReleaseLockedAsync(cancellationToken)).ConfigureAwait(false);
    }

    private async Task ReleaseLockedAsync(CancellationToken cancellationToken)
    {
        ThrowIfNotStarted();
        if (!_reconciler.SetControlReleased(true)) return;

        try
        {
            if (SupportsControlHandoff && _isSessionConnected && !_isSessionReleased)
            {
                // The suspended devices are not written anymore once the running passes ended
                await WaitForWritesAsync(GetUpdateLoops()).WaitAsync(cancellationToken).ConfigureAwait(false);

                await _sessionLock.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    // Checked again, the session might have been lost in the meantime
                    if (_isSessionConnected && !_isSessionReleased)
                    {
                        await ReleaseControlCoreAsync(cancellationToken).ConfigureAwait(false);
                        _isSessionReleased = true;
                    }
                }
                finally
                {
                    _sessionLock.Release();
                }
            }
        }
        catch
        {
            _reconciler.SetControlReleased(false);
            throw;
        }

        Logger.ControlReleased(Name);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The SDK takes back the control before the devices are written again. If that fails they stay suspended and the exception is thrown.
    /// </remarks>
    public async Task ResumeControlAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycleLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        await RunAndReleaseLifecycleLockAsync(() => ResumeLockedAsync(cancellationToken)).ConfigureAwait(false);
    }

    private async Task ResumeLockedAsync(CancellationToken cancellationToken)
    {
        ThrowIfNotStarted();

        if (_reconciler.IsControlReleased)
        {
            // A session that connected after the release might not have handed over the control yet
            await _sessionLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (_isSessionConnected && _isSessionReleased)
                {
                    await ResumeControlCoreAsync(cancellationToken).ConfigureAwait(false);
                    _isSessionReleased = false;
                }
            }
            finally
            {
                _sessionLock.Release();
            }

            _reconciler.SetControlReleased(false);
            Logger.ControlResumed(Name);
        }
        else
            FlushConnectedDevices();

        // The devices might have changed in the meantime, like after a wake
        RequestSnapshot();
    }

    /// <inheritdoc />
    public void RequestRescan() => RequestSnapshot();

    private void FlushConnectedDevices()
    {
        foreach (IRGBDevice device in Devices)
            if (device.ConnectionState == DeviceConnectionState.Connected)
            {
                // Not waiting for the next frame, the surface might not render anymore
                UpdateQueue queue = ((RGBDevice)device).UpdateQueue;
                queue.RequestFlush();
                queue.Signal();
            }
    }

    private void ThrowIfNotStarted()
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        if (_sessionTask == null) throw new InvalidOperationException($"The provider '{Name}' is not started.");
    }

    private async Task ReapplyControlReleaseAsync(CancellationToken stopToken)
    {
        if (!SupportsControlHandoff || !_reconciler.IsControlReleased) return;

        // Checked again under the lifecycle lock, so a resume cannot come in between
        await _lifecycleLock.WaitAsync(stopToken).ConfigureAwait(false);
        try
        {
            if (!_reconciler.IsControlReleased) return;

            await _sessionLock.WaitAsync(stopToken).ConfigureAwait(false);
            try
            {
                if (_isSessionConnected && !_isSessionReleased)
                {
                    await ReleaseControlCoreAsync(stopToken).ConfigureAwait(false);
                    _isSessionReleased = true;
                }
            }
            finally
            {
                _sessionLock.Release();
            }
        }
        catch (OperationCanceledException) when (stopToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.ControlReleaseFailed(ex, Name);
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// <see cref="DevicesChanged"/> is raised on the calling thread.
    /// </remarks>
    public bool Remove(IRGBDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        return _reconciler.Remove(device);
    }

    private void SetState(ProviderState state, ProviderProblem? problem = null)
    {
        ProviderState oldState;
        lock (_lock)
        {
            // The session might still report something while the stop waits for it
            if ((_state == ProviderState.Stopping) && (state != ProviderState.Stopped)) return;

            if (problem != null)
                _problem = problem;
            else if (state is ProviderState.Ready or ProviderState.Stopped)
                _problem = null;

            oldState = _state;
            if (oldState == state) return;

            _state = state;
        }

        RaiseEvent(StateChanged, new ProviderStateChangedEventArgs(oldState, state, problem), nameof(StateChanged));
    }

    private void AddStartProblem(ProviderProblem problem)
    {
        lock (_lock)
            if (_startSignal != null)
                _startProblems.Add(problem);
    }

    private void CompleteStart()
    {
        lock (_lock)
            _startSignal?.TrySetResult();
    }

    RGBDevice IReconciledProvider<TDescriptor>.CreateDevice(TDescriptor descriptor) => CreateDevice(descriptor);

    bool IReconciledProvider<TDescriptor>.TryRebind(RGBDevice device, TDescriptor descriptor) => TryRebind(device, descriptor);

    void IReconciledProvider<TDescriptor>.AddStartProblem(ProviderProblem problem) => AddStartProblem(problem);

    void IReconciledProvider<TDescriptor>.CompleteStart() => CompleteStart();

    void IReconciledProvider<TDescriptor>.RaiseDevicesChanged(DevicesChangedEventArgs args) => RaiseEvent(DevicesChanged, args, nameof(DevicesChanged));

    void IReconciledProvider<TDescriptor>.RaiseDeviceConnectionChanged(DeviceConnectionChangedEventArgs args) => RaiseEvent(DeviceConnectionChanged, args, nameof(DeviceConnectionChanged));

    private static ProviderProblemKind GetProblemKind(Exception? exception)
        => exception switch
        {
            RGBDeviceException { Kind: ProviderProblemKind kind } => kind,
            DllNotFoundException or EntryPointNotFoundException or BadImageFormatException => ProviderProblemKind.SdkNotFound,
            UnauthorizedAccessException => ProviderProblemKind.AccessDenied,
            TimeoutException or OperationCanceledException => ProviderProblemKind.Timeout,
            SocketException or HttpRequestException or WebSocketException => ProviderProblemKind.ServiceUnavailable,
            // Pipes and streams, not missing files
            IOException and not (FileNotFoundException or DirectoryNotFoundException) => ProviderProblemKind.ServiceUnavailable,
            { InnerException: Exception inner } => GetProblemKind(inner),
            _ => ProviderProblemKind.Other
        };

    private void RaiseEvent<TArgs>(EventHandler<TArgs>? handler, TArgs args, string eventName)
    {
        if (handler == null) return;

        using ProviderEventScope.Scope scope = ProviderEventScope.Enter();
        foreach (EventHandler<TArgs> invocation in Delegate.EnumerateInvocationList(handler))
        {
            try
            {
                invocation(this, args);
            }
            catch (Exception ex)
            {
                Logger.ProviderEventHandlerFailed(ex, Name, eventName);
            }
        }
    }

    /// <summary>
    /// Stops the provider and waits up to five seconds for it.
    /// </summary>
    /// <remarks>
    /// The five seconds include the wait for a running start or stop. If they pass, the stop goes on in the background and the provider stays
    /// <see cref="ProviderState.Stopping"/> until the SDK returned. Its devices are removed before that.
    /// This is the one to use from a handler of <see cref="DevicesChanged"/>, <see cref="StateChanged"/>, <see cref="DeviceConnectionChanged"/> or <see cref="IRGBDevice.ConnectionChanged"/>.
    /// Await it there, do not wait for it, the stop waits for the thread raising the event.
    /// </remarks>
    /// <returns>A task that completes when the provider is disposed or the five seconds passed.</returns>
    public async ValueTask DisposeAsync()
    {
        bool isFirst;
        lock (_lock)
        {
            isFirst = !_isDisposed;
            _isDisposed = true;
        }

        // On the thread pool, so even an SDK blocking the stop synchronously cannot keep the caller
        if (isFirst)
            _ = Task.Run(TearDownAsync, CancellationToken.None);

        try
        {
            await _disposed.Task.WaitAsync(DisposeTimeout).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            if (isFirst)
                Logger.ProviderDisposeTimedOut(Name, DisposeTimeout);
        }

        GC.SuppressFinalize(this);
    }

    private async Task TearDownAsync()
    {
        try
        {
            await _lifecycleLock.WaitAsync().ConfigureAwait(false);
            try
            {
                await StopCoreAsync().ConfigureAwait(false);
            }
            finally
            {
                _lifecycleLock.Release();
            }

            lock (_lock)
                _areLoopsClosed = true;
        }
        catch (Exception ex)
        {
            Logger.ProviderFailed(ex, Name);
        }
        finally
        {
            _disposed.TrySetResult();
        }
    }

    /// <summary>
    /// Stops the provider and waits up to five seconds for it.
    /// </summary>
    /// <remarks>
    /// See <see cref="DisposeAsync"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">It is called from a handler of an event of a provider or of the connection of a device, await <see cref="DisposeAsync"/> there.</exception>
    public void Dispose()
    {
        lock (_lock)
            if (_isDisposed) return;

        ProviderEventScope.ThrowIfActive($"The provider '{Name}' cannot be disposed", nameof(DisposeAsync));

        // Runs on the thread pool, so a captured synchronization context (e.g. a UI thread) cannot deadlock the wait
        Task.Run(async () => await DisposeAsync().ConfigureAwait(false)).GetAwaiter().GetResult();
        GC.SuppressFinalize(this);
    }

    #endregion
}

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
using System.Threading.Channels;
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
public abstract class RGBDeviceProvider<TOptions, TDescriptor> : IRGBDeviceProvider<TOptions>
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

    // Devices whose queue waits for a running write before it is released
    private readonly List<Task> _pendingDisposals = [];

    private readonly Dictionary<DeviceId, (string BaseName, string Name)> _deviceNames = [];
    private readonly HashSet<string> _usedDeviceNames = [];

    // All changes to the devices happen one after another (reconciler and Remove)
    private readonly Lock _reconcileLock = new();
    private readonly Dictionary<DeviceId, DeviceEntry> _entries = [];

    private readonly Dictionary<DeviceId, int> _createFailures = [];

    // Devices disconnected by failed writes, by id so a replaced device keeps it
    private readonly Dictionary<DeviceId, ReconnectDelay> _reconnectDelays = [];
    private readonly HashSet<DeviceId> _reportedDuplicates = [];

    private TaskCompletionSource? _startSignal;
    private readonly List<ProviderProblem> _startProblems = [];

    // The skipped definitions, reported by every start
    private readonly ImmutableArray<ProviderProblem> _optionsProblems;

    private CancellationTokenSource? _stopCts;
    private Task? _sessionTask;
    private Task? _reconcileTask;
    private volatile Channel<ReconcileItem>? _reconcileChannel;

    private TaskCompletionSource<Exception?>? _sessionEnded;
    private CancellationTokenSource? _watchEnumeration;
    private volatile bool _isSessionConnected;

    private bool _isControlReleased;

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
    public ImmutableArray<IRGBDevice> Devices { get; private set; } = [];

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
            Post(new WriteFailedItem(queue.Device, result));
    }

    private void OnWriteSucceeded(UpdateQueue queue)
    {
        if (queue.Device != null)
            Post(new WriteSucceededItem(queue.Device));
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

            Channel<ReconcileItem> channel = Channel.CreateUnbounded<ReconcileItem>(new UnboundedChannelOptions { SingleReader = true });
            _reconcileChannel = channel;
            _reconcileTask = Task.Run(() => RunReconcilerAsync(channel, stopToken), CancellationToken.None);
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
                        SessionLostItem sessionLost = new(reason);
                        if (Post(sessionLost))
                            await sessionLost.Handled.Task.WaitAsync(stopToken).ConfigureAwait(false);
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

                        Post(new WatcherItem(deviceEvent, isFirst));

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

    private bool Post(ReconcileItem item) => _reconcileChannel?.Writer.TryWrite(item) ?? false;

    private async Task RunReconcilerAsync(Channel<ReconcileItem> channel, CancellationToken stopToken)
    {
        ChannelReader<ReconcileItem> reader = channel.Reader;
        List<ReconcileItem> batch = [];
        try
        {
            while (await reader.WaitToReadAsync(stopToken).ConfigureAwait(false))
            {
                if (!reader.TryRead(out ReconcileItem? first)) continue;

                // A replug reports a burst of changes, the first snapshot of a session is applied right away
                if ((first is WatcherItem { IsFirst: false }) && (Options.Watch.Debounce > TimeSpan.Zero))
                    await Task.Delay(Options.Watch.Debounce, Options.TimeProvider, stopToken).ConfigureAwait(false);

                batch.Add(first);
                while (reader.TryRead(out ReconcileItem? item))
                    batch.Add(item);

                Reconcile(batch);
                batch.Clear();
            }
        }
        catch (OperationCanceledException) when (stopToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Logger.ProviderFailed(ex, Name);
        }
        finally
        {
            channel.Writer.TryComplete();
            while (reader.TryRead(out ReconcileItem? item))
                Complete(item);
        }
    }

    private void Reconcile(List<ReconcileItem> batch)
    {
        try
        {
            Changes changes = new();
            bool isFirstSnapshot = false;
            lock (_reconcileLock)
            {
                foreach (ReconcileItem item in batch)
                {
                    try
                    {
                        Apply(item, changes);
                    }
                    catch (Exception ex)
                    {
                        Logger.ReconcileFailed(ex, Name);
                    }

                    if (item is WatcherItem { IsFirst: true })
                        isFirstSnapshot = true;
                }

                PublishDevices(changes);
            }

            Raise(changes);

            if (isFirstSnapshot)
                CompleteStart();
        }
        finally
        {
            foreach (ReconcileItem item in batch)
                Complete(item);
        }
    }

    private static void Complete(ReconcileItem item) => (item as SessionLostItem)?.Handled.TrySetResult();

    private void Apply(ReconcileItem item, Changes changes)
    {
        switch (item)
        {
            case WatcherItem { Event: DeviceEvent<TDescriptor>.Snapshot snapshot } snapshotItem:
                if (snapshotItem.IsFirst)
                {
                    _createFailures.Clear();
                    _reportedDuplicates.Clear();
                    ClearReconnectDelays();
                }

                HashSet<DeviceId> present = [];
                foreach (TDescriptor descriptor in snapshot.Present)
                {
                    if (!present.Add(descriptor.Id))
                    {
                        // Once per session, polling watchers report it with every poll
                        if (_reportedDuplicates.Add(descriptor.Id))
                            Logger.DuplicateDeviceId(Name, descriptor.Id);

                        continue;
                    }

                    Arrive(descriptor, changes);
                }

                foreach (DeviceEntry entry in _entries.Values.ToArray())
                    if (!present.Contains(entry.Device.Id))
                        Disconnect(entry, ConnectionChangeReason.Departed, null, changes);

                if (_createFailures.Count > 0)
                    foreach (DeviceId id in _createFailures.Keys.ToArray())
                        if (!present.Contains(id))
                            _createFailures.Remove(id);

                // A device that was gone might work again once it returns
                if (_reconnectDelays.Count > 0)
                    foreach (DeviceId id in _reconnectDelays.Keys.ToArray())
                        if (!present.Contains(id))
                            RemoveReconnectDelay(id);
                break;

            case WatcherItem { Event: DeviceEvent<TDescriptor>.Arrived arrived }:
                Arrive(arrived.Descriptor, changes);
                break;

            case WatcherItem { Event: DeviceEvent<TDescriptor>.Departed departed }:
                _createFailures.Remove(departed.Id);
                RemoveReconnectDelay(departed.Id);
                if (_entries.TryGetValue(departed.Id, out DeviceEntry? departedEntry))
                    Disconnect(departedEntry, ConnectionChangeReason.Departed, null, changes);
                break;

            case SessionLostItem sessionLost:
                foreach (DeviceEntry entry in _entries.Values)
                    Disconnect(entry, ConnectionChangeReason.SessionLost, sessionLost.Reason, changes);
                break;

            case WriteFailedItem writeFailed:
                if (!_entries.TryGetValue(writeFailed.Device.Id, out DeviceEntry? failedEntry) || (failedEntry.Device != writeFailed.Device)) break;

                if (writeFailed.Result == UpdateResult.DeviceGone)
                    Disconnect(failedEntry, ConnectionChangeReason.Departed, null, changes);
                else if (Disconnect(failedEntry, ConnectionChangeReason.WriteFailures, null, changes))
                    DelayReconnect(failedEntry.Device.Id);
                break;

            case WriteSucceededItem writeSucceeded:
                // A write that was still running at the disconnect does not count, its delay would be gone without bringing it back
                if (_entries.TryGetValue(writeSucceeded.Device.Id, out DeviceEntry? succeededEntry) && (succeededEntry.Device == writeSucceeded.Device)
                 && (succeededEntry.Device.ConnectionState == DeviceConnectionState.Connected))
                    RemoveReconnectDelay(writeSucceeded.Device.Id);
                break;

            case RemoveDueItem removeDue:
                if ((removeDue.Entry.RemoveGeneration == removeDue.Generation)
                 && (removeDue.Entry.Device.ConnectionState == DeviceConnectionState.Disconnected)
                 && _entries.ContainsKey(removeDue.Entry.Device.Id))
                    RemoveEntry(removeDue.Entry, changes);
                break;
        }
    }

    /// <summary>
    /// Keeps a device whose writes or rebind failed away for a delay that grows with every failure in a row.
    /// </summary>
    /// <remarks>
    /// A fresh snapshot brings it back after the delay. The first successful write ends the row.
    /// </remarks>
    /// <param name="id">The id of the device.</param>
    /// <returns>The delay of the device.</returns>
    private ReconnectDelay DelayReconnect(DeviceId id)
    {
        if (!_reconnectDelays.TryGetValue(id, out ReconnectDelay? delay))
            _reconnectDelays.Add(id, delay = new ReconnectDelay());

        delay.Timer?.Dispose();
        delay.Timer = null;

        RetryOptions retry = Options.Watch.ReconnectRetry;
        if (!retry.Enabled)
        {
            delay.Wait = Timeout.InfiniteTimeSpan;
            return delay;
        }

        TimeSpan wait = retry.GetDelay(delay.Failures++);
        delay.Start = Options.TimeProvider.GetTimestamp();
        delay.Wait = wait;
        delay.Timer = Options.TimeProvider.CreateTimer(_ => RequestSnapshot(), null, wait, Timeout.InfiniteTimeSpan);
        Logger.DeviceReconnectDelayed(Name, id, wait, delay.Failures);
        return delay;
    }

    // Monotonic like the timer, a clock change does not keep the device away
    private bool IsReconnectDelayed(DeviceId id)
        => _reconnectDelays.TryGetValue(id, out ReconnectDelay? delay)
        && ((delay.Wait == Timeout.InfiniteTimeSpan) || (Options.TimeProvider.GetElapsedTime(delay.Start) < delay.Wait));

    private void RemoveReconnectDelay(DeviceId id)
    {
        if (_reconnectDelays.Remove(id, out ReconnectDelay? delay))
            delay.Timer?.Dispose();
    }

    private void ClearReconnectDelays()
    {
        foreach (ReconnectDelay delay in _reconnectDelays.Values)
            delay.Timer?.Dispose();

        _reconnectDelays.Clear();
    }

    private void Arrive(TDescriptor descriptor, Changes changes)
    {
        // Not even a replacement, it would fail the same way
        if (IsReconnectDelayed(descriptor.Id)) return;

        if (!_entries.TryGetValue(descriptor.Id, out DeviceEntry? entry))
        {
            Add(descriptor, changes);
            return;
        }

        RGBDevice device = entry.Device;
        if (!IsSameLedSet(entry.Descriptor, descriptor) || IsOtherHardware(entry.Descriptor, descriptor))
        {
            RemoveEntry(entry, changes);
            Add(descriptor, changes);
            return;
        }

        if (device.ConnectionState != DeviceConnectionState.Disconnected) return;

        // A write from before the disconnect might still use the old transport, a fresh snapshot after it brings the device back
        Task write = device.UpdateQueue.WaitForWriteAsync();
        if (!write.IsCompleted)
        {
            _ = write.ContinueWith(_ => RequestSnapshot(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return;
        }

        bool isRebound;
        try
        {
            // Another USB id is other hardware, the device-info and layout would not fit it
            isRebound = (entry.Descriptor.UsbId == descriptor.UsbId) && TryRebind(device, descriptor);
        }
        catch (Exception ex)
        {
            // The hardware might only be busy, a new device would fail the same way
            int failures = ++DelayReconnect(device.Id).RebindFailures;
            if (failures == 1)
                Logger.DeviceRebindFailed(ex, Name, device.Id);
            else
                Logger.DeviceRebindFailedAgain(ex, Name, device.Id, failures);

            return;
        }

        if (!isRebound)
        {
            RemoveEntry(entry, changes);
            Add(descriptor, changes);
            return;
        }

        entry.Descriptor = descriptor;
        CancelRemoveTimer(entry);
        device.UpdateQueue.Rebind();

        ConnectionChangeReason reason = entry.DisconnectReason == ConnectionChangeReason.SessionLost ? ConnectionChangeReason.SessionRestored : ConnectionChangeReason.Rebound;
        DeviceConnectionState state = _isControlReleased ? DeviceConnectionState.Suspended : DeviceConnectionState.Connected;
        changes.AddConnectionChange(device.ChangeConnectionState(state, reason));
        Logger.DeviceReconnected(Name, device.Id, reason);
    }

    private static bool IsSameLedSet(TDescriptor known, TDescriptor arrived)
        => (known.LedSignature == null) || (arrived.LedSignature == null) || (known.LedSignature == arrived.LedSignature);

    // Not by the model, for some providers it is a name the user can change
    private static bool IsOtherHardware(TDescriptor known, TDescriptor arrived)
        => (known.UsbId != null) && (arrived.UsbId != null) && (known.UsbId != arrived.UsbId);

    private void Add(TDescriptor descriptor, Changes changes)
    {
        RGBDevice? device = TryCreateDevice(descriptor);
        if (device == null) return;

        // Not published yet, so it starts suspended without an event
        if (_isControlReleased)
            device.ChangeConnectionState(DeviceConnectionState.Suspended, ConnectionChangeReason.ControlReleased);

        _entries.Add(device.Id, new DeviceEntry(device, descriptor));
        changes.Added.Add(device);
    }

    private bool Disconnect(DeviceEntry entry, ConnectionChangeReason reason, Exception? exception, Changes changes)
    {
        RGBDevice device = entry.Device;
        if ((device.ConnectionState != DeviceConnectionState.Connected) && (device.ConnectionState != DeviceConnectionState.Suspended)) return false;

        DeviceConnectionChangedEventArgs? args = device.ChangeConnectionState(DeviceConnectionState.Disconnected, reason, exception);
        if (args == null) return false;

        entry.DisconnectReason = reason;
        changes.AddConnectionChange(args);
        StartRemoveTimer(entry);

        Logger.DeviceDisconnected(exception, Name, device.Id, reason);
        return true;
    }

    private void RemoveEntry(DeviceEntry entry, Changes changes)
    {
        RGBDevice device = entry.Device;
        CancelRemoveTimer(entry);
        _entries.Remove(device.Id);

        changes.AddConnectionChange(device.ChangeConnectionState(DeviceConnectionState.Removed, ConnectionChangeReason.Removed));
        changes.Removed.Add(device);
        Logger.DeviceRemoved(Name, device.Id);
    }

    private void StartRemoveTimer(DeviceEntry entry)
    {
        CancelRemoveTimer(entry);

        TimeSpan removeAfter = Options.Watch.RemoveAfter;
        if (removeAfter == Timeout.InfiniteTimeSpan) return;

        int generation = entry.RemoveGeneration;
        entry.RemoveTimer = Options.TimeProvider.CreateTimer(_ => Post(new RemoveDueItem(entry, generation)), null, removeAfter, Timeout.InfiniteTimeSpan);
    }

    private static void CancelRemoveTimer(DeviceEntry entry)
    {
        entry.RemoveGeneration++;
        entry.RemoveTimer?.Dispose();
        entry.RemoveTimer = null;
    }

    private void PublishDevices(Changes changes)
    {
        // Consumers get them with their current state, their earlier changes are not raised
        changes.Unannounced.UnionWith(changes.Added);

        // Created and replaced in the same batch, it was never visible
        foreach (RGBDevice device in changes.Added.Intersect(changes.Removed).ToArray())
        {
            changes.Added.Remove(device);
            changes.Removed.Remove(device);
            changes.Disposals.Add(device);
        }

        changes.Disposals.AddRange(changes.Removed);
        if ((changes.Added.Count == 0) && (changes.Removed.Count == 0)) return;

        lock (_lock)
            Devices = Devices.RemoveRange(changes.Removed).AddRange(changes.Added);
    }

    private void Raise(Changes changes)
    {
        foreach (DeviceConnectionChangedEventArgs args in changes.ConnectionChanges)
        {
            if (changes.Unannounced.Contains(args.Device.Implementation)) continue;

            args.Device.Implementation.RaiseConnectionChanged(args, ex => Logger.ProviderEventHandlerFailed(ex, Name, nameof(IRGBDevice.ConnectionChanged)));
            RaiseEvent(DeviceConnectionChanged, args, nameof(DeviceConnectionChanged));
        }

        if ((changes.Added.Count > 0) || (changes.Removed.Count > 0))
            RaiseEvent(DevicesChanged, new DevicesChangedEventArgs([.. changes.Added], [.. changes.Removed]), nameof(DevicesChanged));

        foreach (RGBDevice device in changes.Disposals)
            DisposeDevice(device);
    }

    private RGBDevice? TryCreateDevice(TDescriptor descriptor)
    {
        RGBDevice? device = null;
        try
        {
            if (descriptor.Id.Provider != Name) throw new InvalidOperationException($"The device id '{descriptor.Id}' does not belong to the provider '{Name}'.");
            if (!IsLoaded(descriptor)) return null;

            device = CreateDevice(descriptor);
            if (device.Id != descriptor.Id) throw new InvalidOperationException($"The device created for '{descriptor.Id}' has the id '{device.Id}'.");

            device.Provider = this;
            device.Initialize();

            _createFailures.Remove(descriptor.Id);
            Logger.DeviceAdded(Name, device.Id);
            return device;
        }
        catch (Exception ex)
        {
            // Polling watchers report it every few seconds, only the first failure in a row is an error
            int failures = _createFailures.GetValueOrDefault(descriptor.Id) + 1;
            _createFailures[descriptor.Id] = failures;
            if (failures == 1)
                Logger.DeviceCreateFailed(ex, Name, descriptor.Id);
            else
                Logger.DeviceCreateFailedAgain(ex, Name, descriptor.Id, failures);

            AddStartProblem(new ProviderProblem(descriptor.Id, ProviderProblemKind.DeviceFailed, $"Failed to create the device '{descriptor.Id}': {ex.Message}", ex));

            if (device != null)
                DisposeDevice(device);

            return null;
        }
    }

    private bool IsLoaded(TDescriptor descriptor)
        => ((Options.DeviceTypes & descriptor.DeviceType) != 0) && (Options.DeviceFilter?.Invoke(descriptor) ?? true);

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
    /// Never called under <see cref="_reconcileLock"/>, a hanging write must not block the devices of the other loops.
    /// </remarks>
    /// <param name="loops">The loops of the provider.</param>
    /// <returns>A task that completes once the SDK is idle.</returns>
    private Task WaitForWritesAsync(DeviceUpdateLoop[] loops)
    {
        List<Task> pending = [];
        lock (_lock)
        {
            _pendingDisposals.RemoveAll(x => x.IsCompleted);
            pending.AddRange(_pendingDisposals);
        }

        foreach (DeviceUpdateLoop loop in loops)
        {
            Task pass = loop.WaitForPassAsync();
            if (!pass.IsCompleted)
                pending.Add(pass);
        }

        return pending.Count == 0 ? Task.CompletedTask : Task.WhenAll(pending);
    }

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

        // Nothing changes the devices after this
        _reconcileChannel?.Writer.TryComplete();
        _reconcileChannel = null;
        await _reconcileTask!.ConfigureAwait(false);

        // Before anything that might wait for a hanging SDK, the devices are not written anymore anyway
        Changes changes = new();
        lock (_reconcileLock)
        {
            foreach (DeviceEntry entry in _entries.Values.ToArray())
                RemoveEntry(entry, changes);

            PublishDevices(changes);
            _createFailures.Clear();
            ClearReconnectDelays();
            _isControlReleased = false;
        }

        Raise(changes);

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
        _reconcileTask = null;

        SetState(ProviderState.Stopped);
        Logger.ProviderStopped(Name);
    }

    // Does not wait for a running write, the teardown does
    private void DisposeDevice(RGBDevice device)
    {
        Task disposal = DisposeDeviceAsync(device);
        if (disposal.IsCompleted) return;

        lock (_lock)
        {
            _pendingDisposals.RemoveAll(x => x.IsCompleted);
            _pendingDisposals.Add(disposal);
        }
    }

    private async Task DisposeDeviceAsync(RGBDevice device)
    {
        try
        {
            await device.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.DeviceDisposeFailed(ex, Name, device.Id);
        }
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
        if (!SetControlReleased(true)) return;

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
            SetControlReleased(false);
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

        bool isReleased;
        lock (_reconcileLock)
            isReleased = _isControlReleased;

        if (isReleased)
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

            SetControlReleased(false);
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

    /// <summary>
    /// Suspends the connected devices or connects the suspended ones again with a full flush.
    /// </summary>
    /// <param name="isReleased">A value indicating whether the control is released.</param>
    /// <returns><c>true</c> if the control changed; <c>false</c> if it already was in that state.</returns>
    private bool SetControlReleased(bool isReleased)
    {
        Changes changes = new();
        lock (_reconcileLock)
        {
            if (_isControlReleased == isReleased) return false;
            _isControlReleased = isReleased;

            foreach (DeviceEntry entry in _entries.Values)
            {
                RGBDevice device = entry.Device;
                if (isReleased && (device.ConnectionState == DeviceConnectionState.Connected))
                    changes.AddConnectionChange(device.ChangeConnectionState(DeviceConnectionState.Suspended, ConnectionChangeReason.ControlReleased));
                else if (!isReleased && (device.ConnectionState == DeviceConnectionState.Suspended))
                {
                    device.UpdateQueue.RequestFlush();
                    changes.AddConnectionChange(device.ChangeConnectionState(DeviceConnectionState.Connected, ConnectionChangeReason.ControlResumed));
                }
            }
        }

        Raise(changes);
        return true;
    }

    private async Task ReapplyControlReleaseAsync(CancellationToken stopToken)
    {
        if (!SupportsControlHandoff) return;

        lock (_reconcileLock)
            if (!_isControlReleased)
                return;

        // Checked again under the lifecycle lock, so a resume cannot come in between
        await _lifecycleLock.WaitAsync(stopToken).ConfigureAwait(false);
        try
        {
            bool isReleased;
            lock (_reconcileLock)
                isReleased = _isControlReleased;

            if (!isReleased) return;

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

        Changes changes = new();
        lock (_reconcileLock)
        {
            if (!_entries.TryGetValue(device.Id, out DeviceEntry? entry) || (entry.Device != device)
             || (device.ConnectionState != DeviceConnectionState.Disconnected)) return false;

            RemoveEntry(entry, changes);
            PublishDevices(changes);
        }

        Raise(changes);
        return true;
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

    private sealed class DeviceEntry(RGBDevice device, TDescriptor descriptor)
    {
        public RGBDevice Device { get; } = device;
        public TDescriptor Descriptor { get; set; } = descriptor;
        public ConnectionChangeReason DisconnectReason { get; set; }
        public ITimer? RemoveTimer { get; set; }
        public int RemoveGeneration { get; set; }
    }

    private sealed class ReconnectDelay
    {
        public int Failures { get; set; }
        public int RebindFailures { get; set; }
        public long Start { get; set; }
        public TimeSpan Wait { get; set; }
        public ITimer? Timer { get; set; }
    }

    /// <summary>
    /// Collects what a reconcile pass changed to raise the events after the lock is released.
    /// </summary>
    private sealed class Changes
    {
        public List<RGBDevice> Added { get; } = [];
        public List<RGBDevice> Removed { get; } = [];
        public List<RGBDevice> Disposals { get; } = [];
        public List<DeviceConnectionChangedEventArgs> ConnectionChanges { get; } = [];

        // Created in this batch, not known to the consumers before it
        public HashSet<RGBDevice> Unannounced { get; } = [];

        public void AddConnectionChange(DeviceConnectionChangedEventArgs? args)
        {
            if (args != null)
                ConnectionChanges.Add(args);
        }
    }

    private abstract record ReconcileItem;

    private sealed record WatcherItem(DeviceEvent<TDescriptor> Event, bool IsFirst) : ReconcileItem;

    private sealed record SessionLostItem(Exception? Reason) : ReconcileItem
    {
        public TaskCompletionSource Handled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed record WriteFailedItem(RGBDevice Device, UpdateResult Result) : ReconcileItem;

    private sealed record WriteSucceededItem(RGBDevice Device) : ReconcileItem;

    private sealed record RemoveDueItem(DeviceEntry Entry, int Generation) : ReconcileItem;
}

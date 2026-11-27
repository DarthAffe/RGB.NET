using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Represents the base of all device providers. It owns the session, watching, the update loops, device naming and logging,
/// so a provider only connects its SDK, creates its watcher and creates its devices.
/// </summary>
/// <typeparam name="TOptions">The type of the options of the provider.</typeparam>
/// <typeparam name="TDescriptor">The type of the descriptors the watcher of the provider reports.</typeparam>
public abstract class RGBDeviceProvider<TOptions, TDescriptor> : IRGBDeviceProvider
    where TOptions : RGBDeviceProviderOptions
    where TDescriptor : DeviceDescriptor
{
    #region Constants

    private static readonly TimeSpan DISPOSE_TIMEOUT = TimeSpan.FromSeconds(5);

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private readonly ILoggerFactory _loggerFactory;
    private readonly Dictionary<int, DeviceUpdateLoop> _updateLoops = [];
    private readonly Dictionary<DeviceId, string> _deviceNames = [];
    private readonly HashSet<string> _usedDeviceNames = [];
    private readonly List<ProviderProblem> _startProblems = [];

    private CancellationTokenSource? _stopCts;
    private Task? _sessionTask;
    private TaskCompletionSource? _startSignal;
    private TaskCompletionSource<Exception?>? _sessionEnded;
    private volatile ProviderState _state;
    private bool _isSessionConnected;
    private bool _isDisposed;

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public ProviderState State => _state;

    /// <inheritdoc />
    public ImmutableArray<IRGBDevice> Devices { get; private set; } = [];

    /// <inheritdoc />
    public bool SupportsControlHandoff => SupportsControlHandoffCore;

    /// <summary>
    /// Gets the copy of the options this provider works with.
    /// </summary>
    protected TOptions Options { get; }

    /// <summary>
    /// Gets the logger of this provider.
    /// </summary>
    protected ILogger Logger { get; }

    /// <summary>
    /// Gets the minimum time between two writes the SDK allows. It's used if <see cref="RGBDeviceProviderOptions.MinUpdateInterval"/> isn't set.
    /// </summary>
    protected virtual TimeSpan DefaultMinUpdateInterval => TimeSpan.Zero;

    /// <summary>
    /// Gets a bool indicating if this provider can hand the control over its devices to another application.
    /// </summary>
    protected virtual bool SupportsControlHandoffCore => false;

    #endregion

    #region Events

    /// <inheritdoc />
    public event EventHandler<DevicesChangedEventArgs>? DevicesChanged;

    /// <inheritdoc />
    public event EventHandler<ProviderStateChangedEventArgs>? StateChanged;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="RGBDeviceProvider{TOptions,TDescriptor}"/> class.
    /// </summary>
    /// <param name="name">The name of the provider. It's also the <see cref="DeviceId.Provider"/> of its devices and can't contain ':'.</param>
    /// <param name="options">The options of the provider. They are copied, so later changes have no effect.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update loops.</param>
    /// <exception cref="ArgumentException">The name or an option is invalid.</exception>
    protected RGBDeviceProvider(string name, TOptions options, ILoggerFactory? loggerFactory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(options);
        if (name.Contains(':')) throw new ArgumentException("The provider name can't contain ':'.", nameof(name));

        TOptions copy = (TOptions)options.Clone();
        copy.Validate();

        this.Name = name;
        this.Options = copy;
        this._loggerFactory = loggerFactory ?? NullLoggerFactory.Instance;
        this.Logger = _loggerFactory.CreateLogger(GetType());
    }

    #endregion

    #region Methods

    /// <summary>
    /// Loads the SDK and connects to its service.
    /// </summary>
    /// <remarks>
    /// An exception means the session isn't available and the start is retried while watching is enabled. The provider has to clean up a failed connect itself,
    /// <see cref="DisconnectSessionAsync"/> is only called after a successful one.
    /// </remarks>
    /// <param name="cancellationToken">The token to cancel the connect.</param>
    protected abstract ValueTask ConnectSessionAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Disconnects from the service and unloads the SDK. It's called after the session was lost and when the provider stops, after all devices are disposed.
    /// </summary>
    /// <param name="cancellationToken">The token to cancel the disconnect.</param>
    protected abstract ValueTask DisconnectSessionAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Creates the watcher reporting the devices. It's called after every connect of the session.
    /// </summary>
    /// <returns>The watcher.</returns>
    protected abstract IDeviceWatcher<TDescriptor> CreateWatcher();

    /// <summary>
    /// Creates the device for the specified descriptor. Its id has to be the one of the descriptor.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <returns>The device.</returns>
    protected abstract RGBDevice CreateDevice(TDescriptor descriptor);

    /// <summary>
    /// Hands the control over the devices to another application. Only called if <see cref="SupportsControlHandoffCore"/> is <c>true</c>.
    /// </summary>
    /// <param name="cancellationToken">The token to cancel the operation.</param>
    protected virtual ValueTask ReleaseControlCoreAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <summary>
    /// Takes back the control over the devices. Only called if <see cref="SupportsControlHandoffCore"/> is <c>true</c>.
    /// </summary>
    /// <param name="cancellationToken">The token to cancel the operation.</param>
    protected virtual ValueTask ResumeControlCoreAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <summary>
    /// Gets the update loop of the specified group. It's created on first use and started with the first write.
    /// </summary>
    /// <remarks>
    /// By default all devices share one loop. Providers writing devices that don't depend on each other, like network devices, use one group per device,
    /// so a slow device doesn't stall the others.
    /// </remarks>
    /// <param name="group">The group of the loop.</param>
    /// <returns>The update loop.</returns>
    protected DeviceUpdateLoop GetUpdateLoop(int group = 0)
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);

            if (!_updateLoops.TryGetValue(group, out DeviceUpdateLoop? loop))
            {
                loop = new DeviceUpdateLoop(group == 0 ? Name : $"{Name} ({group})", Options.TimeProvider, _loggerFactory)
                       {
                           MinUpdateInterval = Options.MinUpdateInterval ?? DefaultMinUpdateInterval
                       };
                loop.WriteFailed += OnWriteFailed;
                _updateLoops.Add(group, loop);
            }

            return loop;
        }
    }

    /// <summary>
    /// Gets the display name for the specified device: "Manufacturer Model", made unique in this provider by a counter.
    /// The same id always gets the same name.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <returns>The name of the device.</returns>
    protected string GetDeviceName(DeviceDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);

        lock (_lock)
        {
            if (_deviceNames.TryGetValue(descriptor.Id, out string? name)) return name;

            string baseName = $"{descriptor.Manufacturer} {descriptor.Model}";
            name = baseName;
            for (int i = 2; !_usedDeviceNames.Add(name); i++)
                name = $"{baseName} ({i})";

            _deviceNames.Add(descriptor.Id, name);
            return name;
        }
    }

    /// <summary>
    /// Reports that the session to the SDK or service was lost, for example from a callback of the SDK.
    /// The provider disconnects and connects again. It's safe to call from any thread and never blocks.
    /// </summary>
    /// <param name="reason">The exception that caused the loss, if there is one.</param>
    protected void ReportSessionLost(Exception? reason = null)
    {
        TaskCompletionSource<Exception?>? sessionEnded;
        lock (_lock)
            sessionEnded = _sessionEnded;

        sessionEnded?.TrySetResult(reason);
    }

    private void OnWriteFailed(IUpdateLoopQueue queue, UpdateResult result, int consecutiveFailures)
    {
        if (result == UpdateResult.SessionLost)
            ReportSessionLost();
    }

    /// <inheritdoc />
    public async Task<ProviderStartResult> StartAsync(CancellationToken cancellationToken = default)
    {
        TaskCompletionSource startSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);

        await _lifecycleLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (_sessionTask != null) throw new InvalidOperationException($"The provider '{Name}' is already started.");

            lock (_lock)
            {
                _startSignal = startSignal;
                _startProblems.Clear();
            }

            Logger.ProviderStarting(Name);
            _stopCts = new CancellationTokenSource();
            CancellationToken stopToken = _stopCts.Token;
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
            AddStartProblem(new ProviderProblem(null, ProviderProblemKind.Timeout, $"The provider '{Name}' didn't find its devices within {Options.StartTimeout}."));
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
                    SetState(ProviderState.Ready);

                    (Exception? reason, bool hasSnapshot) = await WatchSessionAsync(stopToken).ConfigureAwait(false);
                    await DisconnectAsync().ConfigureAwait(false);

                    if (hasSnapshot)
                    {
                        attempt = 0;
                        connectFailures = 0;
                        Logger.SessionLost(reason, Name);
                        SetState(ProviderState.Lost, new ProviderProblem(null, ProviderProblemKind.ServiceUnavailable, $"The provider '{Name}' lost its session.", reason));
                    }
                    else
                    {
                        // the session never delivered its devices, so it counts as a failed connect
                        connectFailures++;
                        SetUnavailable(new ProviderProblem(null, GetProblemKind(reason), $"The provider '{Name}' couldn't enumerate its devices.", reason));
                    }
                }
                else
                {
                    connectFailures++;
                    SetUnavailable(problem);
                }

                if (!Options.Watch.Enabled) return;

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
        try
        {
            await ConnectSessionAsync(stopToken).ConfigureAwait(false);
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

            return new ProviderProblem(null, kind, $"The provider '{Name}' couldn't connect its session: {ex.Message}", ex);
        }
    }

    private void SetUnavailable(ProviderProblem problem)
    {
        AddStartProblem(problem);
        SetState(ProviderState.Unavailable, problem);
        CompleteStart();
    }

    private async Task<(Exception? reason, bool hasSnapshot)> WatchSessionAsync(CancellationToken stopToken)
    {
        TaskCompletionSource<Exception?> sessionEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_lock)
            _sessionEnded = sessionEnded;

        using CancellationTokenSource sessionCts = CancellationTokenSource.CreateLinkedTokenSource(stopToken);
        StrongBox<bool> hasSnapshot = new();
        Task watch = WatchAsync(sessionEnded, hasSnapshot, sessionCts.Token);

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

    private async Task WatchAsync(TaskCompletionSource<Exception?> sessionEnded, StrongBox<bool> hasSnapshot, CancellationToken cancellationToken)
    {
        IDeviceWatcher<TDescriptor>? watcher = null;
        try
        {
            watcher = CreateWatcher();
            await foreach (DeviceEvent<TDescriptor> deviceEvent in watcher.WatchAsync(cancellationToken).ConfigureAwait(false))
            {
                Apply(deviceEvent);

                if (!hasSnapshot.Value && (deviceEvent is DeviceEvent<TDescriptor>.Snapshot))
                {
                    hasSnapshot.Value = true;
                    CompleteStart();

                    if (!Options.Watch.Enabled) break;
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Logger.WatcherFailed(ex, Name);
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

    private void Apply(DeviceEvent<TDescriptor> deviceEvent)
    {
        switch (deviceEvent)
        {
            case DeviceEvent<TDescriptor>.Snapshot snapshot:
                AddDevices(snapshot.Present.AsSpan());
                break;

            case DeviceEvent<TDescriptor>.Arrived arrived:
                AddDevices([arrived.Descriptor]);
                break;
        }
    }

    private void AddDevices(ReadOnlySpan<TDescriptor> descriptors)
    {
        ImmutableArray<IRGBDevice> devices = Devices;
        List<IRGBDevice>? added = null;
        foreach (TDescriptor descriptor in descriptors)
        {
            if (Contains(devices, descriptor.Id) || ((added != null) && Contains(added, descriptor.Id))) continue;

            RGBDevice? device = TryCreateDevice(descriptor);
            if (device != null)
                (added ??= []).Add(device);
        }

        if (added == null) return;

        lock (_lock)
            Devices = Devices.AddRange(added);

        RaiseEvent(DevicesChanged, new DevicesChangedEventArgs([.. added], []), nameof(DevicesChanged));
    }

    private static bool Contains(IEnumerable<IRGBDevice> devices, DeviceId id)
    {
        foreach (IRGBDevice device in devices)
            if (device.Id == id)
                return true;

        return false;
    }

    private RGBDevice? TryCreateDevice(TDescriptor descriptor)
    {
        RGBDevice? device = null;
        try
        {
            if (descriptor.Id.Provider != Name) throw new InvalidOperationException($"The device id '{descriptor.Id}' doesn't belong to the provider '{Name}'.");
            if (!IsLoaded(descriptor)) return null;

            device = CreateDevice(descriptor);
            if (device.Id != descriptor.Id) throw new InvalidOperationException($"The device created for '{descriptor.Id}' has the id '{device.Id}'.");

            device.Provider = this;
            device.Initialize();

            Logger.DeviceAdded(Name, device.Id);
            return device;
        }
        catch (Exception ex)
        {
            Logger.DeviceCreateFailed(ex, Name, descriptor.Id);
            AddStartProblem(new ProviderProblem(descriptor.Id, ProviderProblemKind.DeviceFailed, $"The device '{descriptor.Id}' couldn't be created: {ex.Message}", ex));

            if (device != null)
                DisposeDevice(device);

            return null;
        }
    }

    private bool IsLoaded(TDescriptor descriptor)
        => ((Options.DeviceTypes & descriptor.DeviceType) != 0) && (Options.DeviceFilter?.Invoke(descriptor) ?? true);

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
    }

    /// <inheritdoc />
    /// <remarks>
    /// The watcher stops first, then the update loops. After that the devices are removed and disposed and the session is disconnected.
    /// The token only cancels waiting for a running start or stop, a stop that began always completes.
    /// </remarks>
    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycleLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await StopCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    private async Task StopCoreAsync()
    {
        if (_sessionTask == null) return;

        await _stopCts!.CancelAsync().ConfigureAwait(false);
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
            await loop.DisposeAsync().ConfigureAwait(false);
        }

        ImmutableArray<IRGBDevice> devices;
        lock (_lock)
        {
            devices = Devices;
            Devices = [];
        }

        foreach (IRGBDevice device in devices)
            device.Implementation.SetConnectionState(DeviceConnectionState.Removed, ConnectionChangeReason.Removed);

        if (devices.Length > 0)
            RaiseEvent(DevicesChanged, new DevicesChangedEventArgs([], devices), nameof(DevicesChanged));

        foreach (IRGBDevice device in devices)
            DisposeDevice(device.Implementation);

        await DisconnectAsync().ConfigureAwait(false);

        _stopCts.Dispose();
        _stopCts = null;
        _sessionTask = null;

        SetState(ProviderState.Stopped);
        Logger.ProviderStopped(Name);
    }

    private void DisposeDevice(RGBDevice device)
    {
        try
        {
            device.Dispose();
        }
        catch (Exception ex)
        {
            Logger.DeviceDisposeFailed(ex, Name, device.Id);
        }
    }

    /// <inheritdoc />
    public async Task ReleaseControlAsync(CancellationToken cancellationToken = default)
    {
        if (!SupportsControlHandoff) throw new NotSupportedException($"The provider '{Name}' can't hand over the control over its devices.");

        await ReleaseControlCoreAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task ResumeControlAsync(CancellationToken cancellationToken = default)
    {
        if (!SupportsControlHandoff) throw new NotSupportedException($"The provider '{Name}' can't hand over the control over its devices.");

        await ResumeControlCoreAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public bool Remove(IRGBDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        return false;
    }

    private void SetState(ProviderState state, ProviderProblem? problem = null)
    {
        ProviderState oldState;
        lock (_lock)
        {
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
            DllNotFoundException or EntryPointNotFoundException or BadImageFormatException => ProviderProblemKind.SdkNotFound,
            UnauthorizedAccessException => ProviderProblemKind.AccessDenied,
            TimeoutException or OperationCanceledException => ProviderProblemKind.Timeout,
            _ => ProviderProblemKind.ServiceUnavailable
        };

    private void RaiseEvent<TArgs>(EventHandler<TArgs>? handler, TArgs args, string eventName)
    {
        if (handler == null) return;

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
    /// <returns>A task that completes when the provider is disposed.</returns>
    public async ValueTask DisposeAsync()
    {
        await _lifecycleLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_isDisposed) return;

            lock (_lock)
                _isDisposed = true;

            try
            {
                await StopCoreAsync().WaitAsync(DISPOSE_TIMEOUT).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                Logger.ProviderDisposeTimedOut(Name, DISPOSE_TIMEOUT);
            }
        }
        finally
        {
            _lifecycleLock.Release();
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Stops the provider and waits up to five seconds for it.
    /// </summary>
    public void Dispose()
    {
        // runs on the thread pool, so a captured synchronization context (e.g. a UI thread) can't deadlock the wait
        Task.Run(async () => await DisposeAsync().ConfigureAwait(false)).GetAwaiter().GetResult();
        GC.SuppressFinalize(this);
    }

    #endregion
}

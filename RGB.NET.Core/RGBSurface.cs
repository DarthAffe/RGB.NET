using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using RGB.NET.Core.Provider;

namespace RGB.NET.Core;

/// <summary>
/// Represents a RGB-surface containing multiple devices.
/// </summary>
/// <remarks>
/// A frame runs on the thread of the trigger requesting it, or on the thread calling <see cref="Update"/>, and only one frame runs at a time.
/// The collections are snapshots that are replaced on every change, so they can be used from any thread without locking.
/// </remarks>
public sealed class RGBSurface : IAsyncDisposable, IDisposable
{
    #region Constants

    private static readonly TimeSpan LOG_INTERVAL = TimeSpan.FromSeconds(10);

    #endregion

    #region Properties & Fields

    private volatile bool _isDisposed;

    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger _logger;
    private readonly LogThrottle _logThrottle;

    private readonly TimeProvider _timeProvider;
    private readonly SynchronizationContext? _eventContext;
    private readonly bool _clearAfterCommit;
    private readonly bool _compositeOverBlack;
    private readonly Action<Exception> _onFrameCommittedFailed;

    private readonly Lock _collectionLock = new();
    private ImmutableArray<int> _rendererOrders = [];
    private ImmutableArray<ProviderAttachment> _attachments = [];
    private TimerUpdateTrigger? _ownedTrigger;

    private readonly Lock _frameLock = new();
    private long _frameNumber;
    private long _firstFrameTimestamp;
    private long _lastFrameTimestamp;
    private List<Action>? _deferredEvents;

    /// <summary>
    /// Gets the attached devices.
    /// </summary>
    public ImmutableArray<IRGBDevice> Devices { get; private set; } = [];

    /// <summary>
    /// Gets the providers added with <see cref="AddProviderAsync"/>.
    /// </summary>
    public ImmutableArray<IRGBDeviceProvider> Providers { get; private set; } = [];

    /// <summary>
    /// Gets the renderers in the order they run.
    /// </summary>
    public ImmutableArray<ISurfaceRenderer> Renderers { get; private set; } = [];

    /// <summary>
    /// Gets the triggers requesting frames of this surface.
    /// </summary>
    public ImmutableArray<IUpdateTrigger> UpdateTriggers { get; private set; } = [];

    /// <summary>
    /// Gets the LEDs of all attached devices.
    /// </summary>
    public SurfaceLeds Leds => new(Devices);

    private long _layoutVersion;
    /// <summary>
    /// Gets a number that is increased every time the layout of this surface changes.
    /// </summary>
    /// <remarks>
    /// That is the case if a device is attached or detached, or a device or LED is placed differently or reconfigured.
    /// Renderers compare it once per frame to know when to rebuild their caches.
    /// It is increased after a change is applied, so a frame that races a change might see it partly, but the next frame sees a newer version.
    /// </remarks>
    public long LayoutVersion => Interlocked.Read(ref _layoutVersion);

    private BoundaryCache? _boundary;
    /// <summary>
    /// Gets the smallest rectangle containing all attached devices.
    /// </summary>
    public Rectangle Boundary
    {
        get
        {
            long layoutVersion = LayoutVersion;
            BoundaryCache? cache = Volatile.Read(ref _boundary);
            if ((cache != null) && (cache.LayoutVersion == layoutVersion)) return cache.Boundary;

            ImmutableArray<IRGBDevice> devices = Devices;
            Rectangle boundary = devices.Length == 0 ? new Rectangle() : new Rectangle(devices.Select(x => x.Boundary));
            Volatile.Write(ref _boundary, new BoundaryCache(layoutVersion, boundary));
            return boundary;
        }
    }

    #endregion

    #region Events

    /// <summary>
    /// Occurs on the frame thread at the start of every frame.
    /// </summary>
    /// <remarks>
    /// A failing handler is logged and does not stop the other handlers or the frame.
    /// </remarks>
    public event EventHandler<SurfaceUpdateEventArgs>? Updating;

    /// <summary>
    /// Occurs on the frame thread at the end of every frame.
    /// </summary>
    /// <remarks>
    /// The devices are committed and, with <see cref="SurfaceOptions.ClearAfterCommit"/>, cleared already, so colors set here are used by the next frame.
    /// A failing handler is logged and does not stop the other handlers.
    /// </remarks>
    public event EventHandler<SurfaceUpdateEventArgs>? Updated;

    /// <summary>
    /// Occurs on the frame thread when a renderer threw.
    /// </summary>
    /// <remarks>
    /// It is raised for every failed render, so a broken renderer raises it every frame. The log only gets one line per interval.
    /// The frame goes on with the next renderer. A failing handler is logged and does not stop the other handlers.
    /// </remarks>
    public event EventHandler<RendererFailedEventArgs>? RendererFailed;

    /// <summary>
    /// Occurs when a device was attached or detached.
    /// </summary>
    /// <remarks>
    /// It is raised on the thread that made the change, or posted to the <see cref="SurfaceOptions.EventContext"/>, but never inside a frame.
    /// </remarks>
    public event EventHandler<DevicesChangedEventArgs>? DevicesChanged;

    /// <summary>
    /// Occurs when the layout of this surface changed.
    /// </summary>
    /// <remarks>
    /// That is the case if a device was attached or detached, or a device or one of its LEDs was placed differently or reconfigured.
    /// It is raised on the thread that made the change, or posted to the <see cref="SurfaceOptions.EventContext"/>, but never inside a frame.
    /// </remarks>
    public event EventHandler<SurfaceLayoutChangedEventArgs>? LayoutChanged;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="RGBSurface"/> class.
    /// </summary>
    /// <param name="options">The options of the surface.</param>
    /// <param name="loggerFactory">The logger factory used for the surface and the triggers it creates.</param>
    public RGBSurface(SurfaceOptions? options = null, ILoggerFactory? loggerFactory = null)
    {
        options ??= new SurfaceOptions();
        ArgumentNullException.ThrowIfNull(options.TimeProvider);

        this._clearAfterCommit = options.ClearAfterCommit;
        this._compositeOverBlack = options.CompositeOverBlack;
        this._eventContext = options.EventContext;
        this._timeProvider = options.TimeProvider;
        this._loggerFactory = loggerFactory ?? NullLoggerFactory.Instance;

        _logger = _loggerFactory.CreateLogger<RGBSurface>();
        _logThrottle = new LogThrottle(_timeProvider, LOG_INTERVAL);

        // Created once, the commit runs every frame
        _onFrameCommittedFailed = ex => LogHandlerFailed(ex, nameof(IRGBDevice.FrameCommitted));
    }

    #endregion

    #region Methods

    /// <summary>
    /// Renders and commits one frame on the calling thread.
    /// </summary>
    /// <param name="flags">The options of the frame.</param>
    /// <exception cref="InvalidOperationException">Thrown if called from inside a frame, for example from a renderer or an update event.</exception>
    public void Update(UpdateFlags flags = UpdateFlags.None)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        RunFrame(null, flags);
    }

    private void OnUpdateRequested(IUpdateTrigger sender, UpdateRequest request) => RunFrame(sender, request.Flags);

    private void RunFrame(IUpdateTrigger? trigger, UpdateFlags flags)
    {
        if (_frameLock.IsHeldByCurrentThread) throw new InvalidOperationException("A frame cannot be started from inside a frame.");

        List<Action>? deferredEvents;
        lock (_frameLock)
        {
            if (_isDisposed) return;

            try
            {
                RenderFrame(trigger, flags);
            }
            finally
            {
                deferredEvents = _deferredEvents;
                _deferredEvents = null;
            }
        }

        if (deferredEvents != null)
            foreach (Action raise in deferredEvents)
                raise();
    }

    private void RenderFrame(IUpdateTrigger? trigger, UpdateFlags flags)
    {
        ImmutableArray<IRGBDevice> devices = Devices;
        ImmutableArray<ISurfaceRenderer> renderers = Renderers;
        FrameTime time = NextFrameTime();

        SurfaceUpdateEventArgs args = new(trigger, flags, time);
        RaiseFrameEvent(Updating, args, nameof(Updating));

        if ((flags & UpdateFlags.SkipRender) == 0)
            Render(new FrameContext(this, time, flags, devices.AsSpan()), renderers);

        if ((flags & UpdateFlags.SkipCommit) == 0)
            Commit(devices, (flags & UpdateFlags.FlushLeds) != 0);

        RaiseFrameEvent(Updated, args, nameof(Updated));

        if (RGBNetMetrics.FRAME_DURATION.Enabled)
            RGBNetMetrics.RecordFrame(_timeProvider.GetElapsedTime(_lastFrameTimestamp));
    }

    private FrameTime NextFrameTime()
    {
        long now = _timeProvider.GetTimestamp();
        if (++_frameNumber == 1)
        {
            _firstFrameTimestamp = now;
            _lastFrameTimestamp = now;
        }

        FrameTime time = new(_frameNumber, _timeProvider.GetElapsedTime(_lastFrameTimestamp, now), _timeProvider.GetElapsedTime(_firstFrameTimestamp, now));
        _lastFrameTimestamp = now;
        return time;
    }

    private void Render(in FrameContext context, ImmutableArray<ISurfaceRenderer> renderers)
    {
        bool isMeasured = RGBNetMetrics.RENDER_DURATION.Enabled;
        foreach (ISurfaceRenderer renderer in renderers)
        {
            long start = isMeasured ? _timeProvider.GetTimestamp() : 0;
            try
            {
                renderer.Render(in context);
            }
            catch (Exception ex)
            {
                RGBNetMetrics.CountRenderFailure(renderer);
                if (_logThrottle.Hit(renderer, out int count))
                    _logger.RendererFailed(ex, renderer.GetType().Name, count);

                if (RendererFailed is { } handler)
                    RaiseFrameEvent(handler, new RendererFailedEventArgs(renderer, ex), nameof(RendererFailed));
            }

            if (isMeasured)
                RGBNetMetrics.RecordRender(renderer, _timeProvider.GetElapsedTime(start));
        }
    }

    private void Commit(ImmutableArray<IRGBDevice> devices, bool flush)
    {
        foreach (IRGBDevice device in devices)
        {
            RGBDevice implementation = device.Implementation;
            try
            {
                implementation.Commit(flush, _compositeOverBlack, _onFrameCommittedFailed);
            }
            catch (Exception ex)
            {
                if (_logThrottle.Hit(device, out int count))
                    _logger.DeviceCommitFailed(ex, device.Id, count);
            }

            // Right after the commit, so colors set in Updated or between frames are used by the next one
            if (_clearAfterCommit)
                implementation.Slots.Requested.AsSpan().Fill(Color.Transparent);
        }
    }

    private void RaiseFrameEvent<TArgs>(EventHandler<TArgs>? handler, TArgs args, string eventName)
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
                LogHandlerFailed(ex, eventName);
            }
        }
    }

    private void LogHandlerFailed(Exception exception, string eventName)
    {
        if (_logThrottle.Hit(eventName, out int count))
            _logger.FrameHandlerFailed(exception, eventName, count);
    }

    /// <summary>
    /// Attaches the specified device to this surface.
    /// </summary>
    /// <param name="device">The device to attach.</param>
    /// <exception cref="InvalidOperationException">Thrown if the device is already attached to a surface or was removed by its provider.</exception>
    public void Attach(IRGBDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        long layoutVersion;
        lock (_collectionLock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (device.ConnectionState == DeviceConnectionState.Removed) throw new InvalidOperationException($"The device '{device.Id}' was removed by its provider.");
            if (!device.Implementation.TrySetSurface(null, this)) throw new InvalidOperationException($"The device '{device.Id}' is already attached to a surface.");

            Devices = Devices.Add(device);
            layoutVersion = Interlocked.Increment(ref _layoutVersion);
        }

        RaiseSurfaceChanged(device);
        RaiseStructuralEvent(DevicesChanged, new DevicesChangedEventArgs([device], []), nameof(DevicesChanged));
        RaiseStructuralEvent(LayoutChanged, new SurfaceLayoutChangedEventArgs(layoutVersion), nameof(LayoutChanged));
    }

    /// <summary>
    /// Detaches the specified device from this surface.
    /// </summary>
    /// <param name="device">The device to detach.</param>
    /// <returns><c>true</c> if the device was detached; <c>false</c> if it was not attached to this surface.</returns>
    public bool Detach(IRGBDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        return DetachRange([device]) > 0;
    }

    /// <summary>
    /// Detaches the devices that are attached to this surface and raises one event for all of them.
    /// </summary>
    /// <param name="devices">The devices to detach.</param>
    /// <returns>The number of detached devices.</returns>
    private int DetachRange(IEnumerable<IRGBDevice> devices)
    {
        List<IRGBDevice> detached = [];
        long layoutVersion;
        lock (_collectionLock)
        {
            foreach (IRGBDevice device in devices)
                if (Devices.Contains(device) && !detached.Contains(device))
                    detached.Add(device);

            if (detached.Count == 0) return 0;

            Devices = Devices.RemoveRange(detached);
            foreach (IRGBDevice device in detached)
                device.Implementation.TrySetSurface(this, null);

            layoutVersion = Interlocked.Increment(ref _layoutVersion);
        }

        foreach (IRGBDevice device in detached)
        {
            _logThrottle.Forget(device);
            RaiseSurfaceChanged(device);
        }

        RaiseStructuralEvent(DevicesChanged, new DevicesChangedEventArgs([], [.. detached]), nameof(DevicesChanged));
        RaiseStructuralEvent(LayoutChanged, new SurfaceLayoutChangedEventArgs(layoutVersion), nameof(LayoutChanged));
        return detached.Count;
    }

    /// <summary>
    /// Adds the specified provider and attaches its present and future devices.
    /// </summary>
    /// <remarks>
    /// The provider is started if it is not yet.
    /// Removed devices are detached. Disconnected devices stay attached and are written again once they return.
    /// The surface only stops and disposes the provider if <see cref="ProviderAttachOptions.OwnsProvider"/> is set, which is the default.
    /// </remarks>
    /// <param name="provider">The provider to add.</param>
    /// <param name="configure">The action configuring how the provider is added.</param>
    /// <param name="cancellationToken">The token to cancel the start of the provider.</param>
    /// <returns>The result of the start, or the current state, devices and <see cref="IRGBDeviceProvider.Problem"/> if the provider was already started.</returns>
    /// <exception cref="InvalidOperationException">The provider or another one with the same <see cref="IRGBDeviceProvider.Name"/> is already added.</exception>
    public async Task<ProviderStartResult> AddProviderAsync(IRGBDeviceProvider provider, Action<ProviderAttachOptions>? configure = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(provider);

        ProviderAttachOptions options = new();
        configure?.Invoke(options);

        ProviderAttachment attachment = new(provider, options);
        attachment.Handler = (_, args) => OnProviderDevicesChanged(attachment, args);

        lock (_collectionLock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (Providers.Contains(provider)) throw new InvalidOperationException($"The provider '{provider.Name}' is already added to the surface.");

            // The name is the provider part of the device ids
            foreach (IRGBDeviceProvider added in Providers)
                if (string.Equals(added.Name, provider.Name, StringComparison.Ordinal))
                    throw new InvalidOperationException($"Another provider named '{provider.Name}' is already added to the surface. Their devices could get the same ids, give each its own name.");

            _attachments = _attachments.Add(attachment);
            Providers = Providers.Add(provider);
        }

        // Subscribed before the start, so no device is missed
        provider.DevicesChanged += attachment.Handler;

        ProviderStartResult result;
        try
        {
            result = provider.State == ProviderState.Stopped
                         ? await provider.StartAsync(cancellationToken).ConfigureAwait(false)
                         : new ProviderStartResult(provider.State, provider.Devices, provider.Problem is ProviderProblem problem ? [problem] : []);
        }
        catch
        {
            RemoveAttachment(attachment);
            throw;
        }

        AttachDevices(attachment, provider.Devices);
        return result;
    }

    /// <summary>
    /// Adds the specified provider and attaches its present and future devices.
    /// </summary>
    /// <remarks>
    /// The provider is started if it is not yet. This blocks until its first enumeration of devices is done.
    /// Removed devices are detached. Disconnected devices stay attached and are written again once they return.
    /// The surface only stops and disposes the provider if <see cref="ProviderAttachOptions.OwnsProvider"/> is set, which is the default.
    /// </remarks>
    /// <param name="provider">The provider to add.</param>
    /// <param name="configure">The action configuring how the provider is added.</param>
    /// <returns>The result of the start, or the current state, devices and <see cref="IRGBDeviceProvider.Problem"/> if the provider was already started.</returns>
    /// <exception cref="InvalidOperationException">The provider or another one with the same <see cref="IRGBDeviceProvider.Name"/> is already added, or it is called from a handler of an event of a provider or of the connection of a device, await <see cref="AddProviderAsync"/> there.</exception>
    public ProviderStartResult AddProvider(IRGBDeviceProvider provider, Action<ProviderAttachOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ProviderEventScope.ThrowIfActive($"The provider '{provider.Name}' cannot be added", nameof(AddProviderAsync));

        // Runs on the thread pool, so a captured synchronization context (e.g. a UI thread) cannot deadlock the wait
        return Task.Run(() => AddProviderAsync(provider, configure)).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Removes the specified provider and detaches its devices.
    /// </summary>
    /// <remarks>
    /// The provider is disposed if the surface owns it. Colors that are still pending are not written, see <see cref="IRGBDeviceProvider.WaitForPendingWritesAsync"/>.
    /// </remarks>
    /// <param name="provider">The provider to remove.</param>
    /// <param name="cancellationToken">The token to cancel waiting for the dispose of an owned provider.</param>
    /// <returns>A task that completes when the provider is removed.</returns>
    public async Task RemoveProviderAsync(IRGBDeviceProvider provider, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(provider);

        ProviderAttachment? attachment = FindAttachment(provider);
        if ((attachment == null) || !RemoveAttachment(attachment)) return;

        if (attachment.Options.OwnsProvider)
            await provider.DisposeAsync().AsTask().WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Removes the specified provider and detaches its devices.
    /// </summary>
    /// <remarks>
    /// The provider is disposed if the surface owns it. This blocks until it is done.
    /// </remarks>
    /// <param name="provider">The provider to remove.</param>
    /// <exception cref="InvalidOperationException">It is called from a handler of an event of a provider or of the connection of a device, await <see cref="RemoveProviderAsync"/> there.</exception>
    public void RemoveProvider(IRGBDeviceProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ProviderEventScope.ThrowIfActive($"The provider '{provider.Name}' cannot be removed", nameof(RemoveProviderAsync));

        ProviderAttachment? attachment = FindAttachment(provider);
        if ((attachment == null) || !RemoveAttachment(attachment)) return;

        if (attachment.Options.OwnsProvider)
            provider.Dispose();
    }

    private ProviderAttachment? FindAttachment(IRGBDeviceProvider provider)
    {
        foreach (ProviderAttachment attachment in _attachments)
            if (attachment.Provider == provider)
                return attachment;

        return null;
    }

    private bool RemoveAttachment(ProviderAttachment attachment)
    {
        lock (_collectionLock)
        {
            if (!attachment.IsActive) return false;

            attachment.IsActive = false;
            _attachments = _attachments.Remove(attachment);
            Providers = Providers.Remove(attachment.Provider);
        }

        attachment.Provider.DevicesChanged -= attachment.Handler;
        DetachRange(Devices.Where(x => x.Implementation.OwningProvider == attachment.Provider));
        return true;
    }

    // A failing handler of one device does not stop the surface events
    private void RaiseSurfaceChanged(IRGBDevice device)
    {
        try
        {
            device.Implementation.RaiseSurfaceChanged();
        }
        catch (Exception ex)
        {
            _logger.SurfaceEventHandlerFailed(ex, nameof(IRGBDevice.PropertyChanged));
        }
    }

    private void OnProviderDevicesChanged(ProviderAttachment attachment, DevicesChangedEventArgs args)
    {
        if (args.Removed.Length > 0)
        {
            DetachRange(args.Removed);

            lock (attachment.AttachLock)
                foreach (IRGBDevice device in args.Removed)
                    attachment.Checked.Remove(device);
        }

        if (args.Added.Length > 0)
            AttachDevices(attachment, args.Added);
    }

    /// <summary>
    /// Attaches the devices of the provider that are not checked yet and pass the filter.
    /// </summary>
    /// <remarks>
    /// The filter and <see cref="ProviderAttachOptions.DeviceAdding"/> run once per device, one device at a time. One event is raised for all attached devices.
    /// Nothing is attached if the attachment was removed in the meantime.
    /// </remarks>
    /// <param name="attachment">The provider attachment the devices come from.</param>
    /// <param name="devices">The devices to attach.</param>
    private void AttachDevices(ProviderAttachment attachment, ImmutableArray<IRGBDevice> devices)
    {
        ProviderAttachOptions options = attachment.Options;
        if (!options.AttachDevices) return;

        List<IRGBDevice> attached = [];
        long layoutVersion;
        lock (attachment.AttachLock)
        {
            List<IRGBDevice> attach = [];
            foreach (IRGBDevice device in devices)
            {
                if ((device.Surface != null) || (device.ConnectionState == DeviceConnectionState.Removed)) continue;
                if (!attachment.IsActive || !attachment.Checked.Add(device)) continue;

                try
                {
                    if ((options.Filter != null) && !options.Filter(device)) continue;
                }
                catch (Exception ex)
                {
                    _logger.DeviceFilterFailed(ex, device.Id);
                    continue;
                }

                // One failing callback does not skip the others
                if (options.DeviceAdding != null)
                    foreach (Action<IRGBDevice> deviceAdding in Delegate.EnumerateInvocationList(options.DeviceAdding))
                    {
                        try
                        {
                            deviceAdding(device);
                        }
                        catch (Exception ex)
                        {
                            _logger.DeviceAddingFailed(ex, device.Id);
                        }
                    }

                attach.Add(device);
            }

            if (attach.Count == 0) return;

            // Still under the attach lock, so the other caller does not return before the devices are attached
            lock (_collectionLock)
            {
                if (_isDisposed || !attachment.IsActive) return;

                // Checked again, the provider might have removed it while the callbacks ran. It sets the state before it detaches.
                foreach (IRGBDevice device in attach)
                    if ((device.ConnectionState != DeviceConnectionState.Removed) && device.Implementation.TrySetSurface(null, this))
                        attached.Add(device);

                if (attached.Count == 0) return;

                Devices = Devices.AddRange(attached);
                layoutVersion = Interlocked.Increment(ref _layoutVersion);
            }
        }

        foreach (IRGBDevice device in attached)
            RaiseSurfaceChanged(device);

        RaiseStructuralEvent(DevicesChanged, new DevicesChangedEventArgs([.. attached], []), nameof(DevicesChanged));
        RaiseStructuralEvent(LayoutChanged, new SurfaceLayoutChangedEventArgs(layoutVersion), nameof(LayoutChanged));
    }

    /// <summary>
    /// Called by an attached device inside its layout lock when its placement or LEDs changed.
    /// </summary>
    internal void OnDeviceLayoutChanged() => Interlocked.Increment(ref _layoutVersion);

    /// <summary>
    /// Called by an attached device after its layout lock was released and the change is complete.
    /// </summary>
    internal void OnDeviceLayoutApplied()
        => RaiseStructuralEvent(LayoutChanged, new SurfaceLayoutChangedEventArgs(LayoutVersion), nameof(LayoutChanged));

    private void RaiseStructuralEvent<TArgs>(EventHandler<TArgs>? handler, TArgs args, string eventName)
    {
        if (handler == null) return;

        if (_frameLock.IsHeldByCurrentThread)
            (_deferredEvents ??= []).Add(() => DispatchStructuralEvent(handler, args, eventName));
        else
            DispatchStructuralEvent(handler, args, eventName);
    }

    private void DispatchStructuralEvent<TArgs>(EventHandler<TArgs> handler, TArgs args, string eventName)
    {
        SynchronizationContext? context = _eventContext;
        if (context == null)
            InvokeStructuralEvent(handler, args, eventName);
        else
            context.Post(_ => InvokeStructuralEvent(handler, args, eventName), null);
    }

    private void InvokeStructuralEvent<TArgs>(EventHandler<TArgs> handler, TArgs args, string eventName)
    {
        foreach (EventHandler<TArgs> invocation in Delegate.EnumerateInvocationList(handler))
        {
            try
            {
                invocation(this, args);
            }
            catch (Exception ex)
            {
                _logger.SurfaceEventHandlerFailed(ex, eventName);
            }
        }
    }

    /// <summary>
    /// Adds the specified renderer.
    /// </summary>
    /// <remarks>
    /// Does nothing if it is already added.
    /// </remarks>
    /// <param name="renderer">The renderer to add.</param>
    public void AddRenderer(ISurfaceRenderer renderer)
    {
        ArgumentNullException.ThrowIfNull(renderer);

        lock (_collectionLock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (Renderers.Contains(renderer)) return;

            InsertRenderer(renderer);
        }
    }

    /// <summary>
    /// Removes the specified renderer.
    /// </summary>
    /// <param name="renderer">The renderer to remove.</param>
    /// <returns><c>true</c> if the renderer was removed; <c>false</c> if it was not added.</returns>
    public bool RemoveRenderer(ISurfaceRenderer renderer)
    {
        ArgumentNullException.ThrowIfNull(renderer);

        lock (_collectionLock)
        {
            int index = Renderers.IndexOf(renderer);
            if (index < 0) return false;

            Renderers = Renderers.RemoveAt(index);
            _rendererOrders = _rendererOrders.RemoveAt(index);
        }

        _logThrottle.Forget(renderer);
        return true;
    }

    /// <summary>
    /// Gets the first renderer of the specified type or adds a new one.
    /// </summary>
    /// <remarks>
    /// The new renderer is created by the specified factory.
    /// </remarks>
    /// <typeparam name="T">The type of the renderer.</typeparam>
    /// <param name="factory">The factory creating the renderer.</param>
    /// <returns>The renderer.</returns>
    public T GetOrAddRenderer<T>(Func<RGBSurface, T> factory)
        where T : class, ISurfaceRenderer
    {
        ArgumentNullException.ThrowIfNull(factory);

        lock (_collectionLock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);

            foreach (ISurfaceRenderer renderer in Renderers)
                if (renderer is T existing)
                    return existing;

            T created = factory(this) ?? throw new InvalidOperationException("The factory did not create a renderer.");
            InsertRenderer(created);
            return created;
        }
    }

    private void InsertRenderer(ISurfaceRenderer renderer)
    {
        int order = renderer.Order;
        int index = _rendererOrders.Length;
        while ((index > 0) && (_rendererOrders[index - 1] > order))
            index--;

        Renderers = Renderers.Insert(index, renderer);
        _rendererOrders = _rendererOrders.Insert(index, order);
    }

    /// <summary>
    /// Adds the specified trigger and starts it if it is not running.
    /// </summary>
    /// <remarks>
    /// Does nothing if it is already added.
    /// The trigger is still owned by the caller, the surface does not stop or dispose it.
    /// </remarks>
    /// <param name="trigger">The trigger to add.</param>
    public void AddUpdateTrigger(IUpdateTrigger trigger)
    {
        ArgumentNullException.ThrowIfNull(trigger);

        lock (_collectionLock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (UpdateTriggers.Contains(trigger)) return;

            UpdateTriggers = UpdateTriggers.Add(trigger);
            trigger.UpdateRequested += OnUpdateRequested;
        }

        try
        {
            if (!trigger.IsRunning)
                trigger.Start();
        }
        catch
        {
            RemoveUpdateTrigger(trigger);
            throw;
        }
    }

    /// <summary>
    /// Removes the specified trigger.
    /// </summary>
    /// <remarks>
    /// The trigger keeps running unless it was created by <see cref="StartUpdating"/>.
    /// </remarks>
    /// <param name="trigger">The trigger to remove.</param>
    /// <returns><c>true</c> if the trigger was removed; <c>false</c> if it was not added.</returns>
    public bool RemoveUpdateTrigger(IUpdateTrigger trigger)
    {
        ArgumentNullException.ThrowIfNull(trigger);

        bool isOwned;
        lock (_collectionLock)
        {
            if (!UpdateTriggers.Contains(trigger)) return false;

            UpdateTriggers = UpdateTriggers.Remove(trigger);
            trigger.UpdateRequested -= OnUpdateRequested;

            isOwned = trigger == _ownedTrigger;
            if (isOwned)
                _ownedTrigger = null;
        }

        if (isOwned)
            trigger.Dispose();

        return true;
    }

    /// <summary>
    /// Starts updating this surface with a timer owned by the surface.
    /// </summary>
    /// <remarks>
    /// If the timer already exists, only its rate is changed. A timer that was disposed is replaced.
    /// The timer is disposed together with the surface or when it is removed with <see cref="RemoveUpdateTrigger"/>.
    /// </remarks>
    /// <param name="updatesPerSecond">The number of frames per second.</param>
    /// <returns>The timer.</returns>
    public TimerUpdateTrigger StartUpdating(double updatesPerSecond = 30)
    {
        TimeSpan interval = TimerUpdateTrigger.GetInterval(updatesPerSecond);

        TimerUpdateTrigger trigger;
        lock (_collectionLock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);

            if (_ownedTrigger is { IsDisposed: true })
            {
                UpdateTriggers = UpdateTriggers.Remove(_ownedTrigger);
                _ownedTrigger.UpdateRequested -= OnUpdateRequested;
                _ownedTrigger = null;
            }

            if (_ownedTrigger != null)
                _ownedTrigger.Interval = interval;
            else
                _ownedTrigger = new TimerUpdateTrigger(interval, _timeProvider, _loggerFactory);

            trigger = _ownedTrigger;
        }

        AddUpdateTrigger(trigger);
        if (!trigger.IsRunning)
            trigger.Start();

        return trigger;
    }

    /// <summary>
    /// Stops the timer created by <see cref="StartUpdating"/>, detaches all devices and disposes the providers the surface owns.
    /// </summary>
    /// <remarks>
    /// Other triggers and providers are not stopped.
    /// </remarks>
    /// <exception cref="InvalidOperationException">It is called from a handler of an event of a provider or of the connection of a device, await <see cref="DisposeAsync"/> there.</exception>
    public void Dispose()
    {
        lock (_collectionLock)
            if (_isDisposed) return;

        ProviderEventScope.ThrowIfActive("The surface cannot be disposed", nameof(DisposeAsync));

        if (!BeginDispose(out TimerUpdateTrigger? ownedTrigger, out ImmutableArray<ProviderAttachment> attachments)) return;

        ownedTrigger?.Dispose();
        EndDispose(attachments);

        foreach (ProviderAttachment attachment in attachments)
            if (attachment.Options.OwnsProvider)
                attachment.Provider.Dispose();
    }

    /// <summary>
    /// Stops the timer created by <see cref="StartUpdating"/>, detaches all devices and disposes the providers the surface owns.
    /// </summary>
    /// <remarks>
    /// Other triggers and providers are not stopped.
    /// This is the one to use from a handler of an event of a provider or of the connection of a device.
    /// Await it there, do not wait for it, stopping a provider waits for the thread raising its events.
    /// </remarks>
    /// <returns>A task that completes when the surface is disposed.</returns>
    public async ValueTask DisposeAsync()
    {
        if (!BeginDispose(out TimerUpdateTrigger? ownedTrigger, out ImmutableArray<ProviderAttachment> attachments)) return;

        if (ownedTrigger != null)
            await ownedTrigger.DisposeAsync().ConfigureAwait(false);

        EndDispose(attachments);

        foreach (ProviderAttachment attachment in attachments)
            if (attachment.Options.OwnsProvider)
                await attachment.Provider.DisposeAsync().ConfigureAwait(false);
    }

    private bool BeginDispose(out TimerUpdateTrigger? ownedTrigger, out ImmutableArray<ProviderAttachment> attachments)
    {
        lock (_collectionLock)
        {
            ownedTrigger = null;
            attachments = [];
            if (_isDisposed) return false;

            _isDisposed = true;
            foreach (IUpdateTrigger trigger in UpdateTriggers)
                trigger.UpdateRequested -= OnUpdateRequested;

            UpdateTriggers = [];
            ownedTrigger = _ownedTrigger;
            _ownedTrigger = null;

            attachments = _attachments;
            foreach (ProviderAttachment attachment in attachments)
                attachment.IsActive = false;

            _attachments = [];
            Providers = [];
            return true;
        }
    }

    private void EndDispose(ImmutableArray<ProviderAttachment> attachments)
    {
        foreach (ProviderAttachment attachment in attachments)
            attachment.Provider.DevicesChanged -= attachment.Handler;

        // Waits for a running frame
        lock (_frameLock) { }

        DetachRange(Devices);

        lock (_collectionLock)
        {
            Renderers = [];
            _rendererOrders = [];
        }
    }

    #endregion

    private sealed record BoundaryCache(long LayoutVersion, Rectangle Boundary);

    private sealed class ProviderAttachment(IRGBDeviceProvider provider, ProviderAttachOptions options)
    {
        public IRGBDeviceProvider Provider { get; } = provider;
        public ProviderAttachOptions Options { get; } = options;
        public EventHandler<DevicesChangedEventArgs>? Handler { get; set; }

        public bool IsActive { get; set; } = true;

        // The reconciler and AddProviderAsync can attach at the same time
        public Lock AttachLock { get; } = new();

        // Devices the filter and DeviceAdding ran for, changed under the attach lock
        public HashSet<IRGBDevice> Checked { get; } = [];
    }
}

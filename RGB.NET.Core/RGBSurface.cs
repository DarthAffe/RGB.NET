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

    private readonly Lock _collectionLock = new();
    private readonly Lock _frameLock = new();
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger _logger;
    private readonly TimeProvider _timeProvider;
    private readonly LogThrottle _logThrottle;
    private readonly SynchronizationContext? _eventContext;
    private readonly bool _clearBeforeRender;

    private readonly SurfaceUpdatingEventArgs _updatingArgs = new();
    private readonly SurfaceUpdatedEventArgs _updatedArgs = new();

    private ImmutableArray<int> _rendererOrders = [];
    private TimerUpdateTrigger? _ownedTrigger;
    private BoundaryCache? _boundary;
    private long _layoutVersion;
    private long _frameNumber;
    private long _firstFrameTimestamp;
    private long _lastFrameTimestamp;
    private int _frameDepth;
    private List<Action>? _deferredEvents;
    private volatile bool _isDisposed;

    /// <summary>
    /// Gets the attached devices.
    /// </summary>
    public ImmutableArray<IRGBDevice> Devices { get; private set; } = [];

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

    /// <summary>
    /// Gets a number that is increased every time the layout of this surface changes:
    /// a device is attached or detached, or a device or LED is placed differently or reconfigured.
    /// </summary>
    /// <remarks>
    /// Renderers compare it once per frame to know when to rebuild their caches.
    /// </remarks>
    public long LayoutVersion => Interlocked.Read(ref _layoutVersion);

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
    public event EventHandler<SurfaceUpdatingEventArgs>? Updating;

    /// <summary>
    /// Occurs on the frame thread at the end of every frame.
    /// </summary>
    public event EventHandler<SurfaceUpdatedEventArgs>? Updated;

    /// <summary>
    /// Occurs when a device was attached or detached.
    /// </summary>
    /// <remarks>
    /// It's raised on the thread that made the change, or posted to the <see cref="SurfaceOptions.EventContext"/>, but never inside a frame.
    /// </remarks>
    public event EventHandler<DevicesChangedEventArgs>? DevicesChanged;

    /// <summary>
    /// Occurs when a device was attached or detached, or a device moved or its LEDs were reconfigured.
    /// </summary>
    /// <remarks>
    /// It's raised on the thread that made the change, or posted to the <see cref="SurfaceOptions.EventContext"/>, but never inside a frame.
    /// LEDs moved inside their device only increase the <see cref="LayoutVersion"/>.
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

        this._clearBeforeRender = options.ClearBeforeRender;
        this._eventContext = options.EventContext;
        this._timeProvider = options.TimeProvider;
        this._loggerFactory = loggerFactory ?? NullLoggerFactory.Instance;

        _logger = _loggerFactory.CreateLogger<RGBSurface>();
        _logThrottle = new LogThrottle(_timeProvider, LOG_INTERVAL);
    }

    #endregion

    #region Methods

    /// <summary>
    /// Renders and commits one frame on the calling thread.
    /// </summary>
    /// <param name="flags">The options of the frame.</param>
    public void Update(UpdateFlags flags = UpdateFlags.None)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        RunFrame(null, flags);
    }

    private void OnUpdateRequested(IUpdateTrigger sender, in UpdateRequest request) => RunFrame(sender, request.Flags);

    private void RunFrame(IUpdateTrigger? trigger, UpdateFlags flags)
    {
        List<Action>? deferredEvents = null;
        lock (_frameLock)
        {
            if (_isDisposed) return;

            _frameDepth++;
            try
            {
                RenderFrame(trigger, flags);
            }
            finally
            {
                // a frame started from inside a frame leaves the events to the outer one
                if (--_frameDepth == 0)
                {
                    deferredEvents = _deferredEvents;
                    _deferredEvents = null;
                }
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

        EventHandler<SurfaceUpdatingEventArgs>? updating = Updating;
        if (updating != null)
        {
            _updatingArgs.Set(trigger, flags, time);
            try { updating(this, _updatingArgs); }
            catch (Exception ex) { LogHandlerFailed(ex, nameof(Updating)); }
        }

        if ((flags & UpdateFlags.SkipRender) == 0)
        {
            if (_clearBeforeRender)
                foreach (IRGBDevice device in devices)
                    ((RGBDevice)device).Slots.Requested.AsSpan().Fill(Color.Transparent);

            Render(new FrameContext(this, time, flags, devices.AsSpan()), renderers);
        }

        if ((flags & UpdateFlags.SkipCommit) == 0)
            Commit(devices, (flags & UpdateFlags.FlushLeds) != 0);

        EventHandler<SurfaceUpdatedEventArgs>? updated = Updated;
        if (updated != null)
        {
            _updatedArgs.Set(trigger, flags, time);
            try { updated(this, _updatedArgs); }
            catch (Exception ex) { LogHandlerFailed(ex, nameof(Updated)); }
        }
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
        foreach (ISurfaceRenderer renderer in renderers)
        {
            try
            {
                renderer.Render(in context);
            }
            catch (Exception ex)
            {
                if (_logThrottle.Hit(renderer, out int count))
                    _logger.RendererFailed(ex, renderer.GetType().Name, count);
            }
        }
    }

    private void Commit(ImmutableArray<IRGBDevice> devices, bool flush)
    {
        foreach (IRGBDevice device in devices)
        {
            try
            {
                ((RGBDevice)device).Commit(flush);
            }
            catch (Exception ex)
            {
                if (_logThrottle.Hit(device, out int count))
                    _logger.DeviceCommitFailed(ex, device.Id, count);
            }
        }
    }

    private void LogHandlerFailed(Exception exception, string eventName)
    {
        // throttled per event, the handlers behind it might change every frame
        if (_logThrottle.Hit(eventName, out int count))
            _logger.FrameHandlerFailed(exception, eventName, count);
    }

    /// <summary>
    /// Attaches the specified device to this surface.
    /// </summary>
    /// <param name="device">The device to attach.</param>
    /// <exception cref="InvalidOperationException">Thrown if the device is already attached to a surface.</exception>
    public void Attach(IRGBDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        long layoutVersion;
        lock (_collectionLock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (!((RGBDevice)device).TrySetSurface(null, this)) throw new InvalidOperationException($"The device '{device.Id}' is already attached to a surface.");

            device.BoundaryChanged += DeviceOnBoundaryChanged;
            device.LedsChanged += DeviceOnLedsChanged;
            Devices = Devices.Add(device);
            layoutVersion = Interlocked.Increment(ref _layoutVersion);
        }

        RaiseStructuralEvent(DevicesChanged, DevicesChangedEventArgs.CreateDevicesAddedArgs(device), nameof(DevicesChanged));
        RaiseStructuralEvent(LayoutChanged, new SurfaceLayoutChangedEventArgs(layoutVersion), nameof(LayoutChanged));
    }

    /// <summary>
    /// Detaches the specified device from this surface.
    /// </summary>
    /// <param name="device">The device to detach.</param>
    /// <returns><c>true</c> if the device was detached; <c>false</c> if it wasn't attached to this surface.</returns>
    public bool Detach(IRGBDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        long layoutVersion;
        lock (_collectionLock)
        {
            if (!Devices.Contains(device)) return false;

            Devices = Devices.Remove(device);
            device.BoundaryChanged -= DeviceOnBoundaryChanged;
            device.LedsChanged -= DeviceOnLedsChanged;
            ((RGBDevice)device).TrySetSurface(this, null);
            layoutVersion = Interlocked.Increment(ref _layoutVersion);
        }

        _logThrottle.Forget(device);
        RaiseStructuralEvent(DevicesChanged, DevicesChangedEventArgs.CreateDevicesRemovedArgs(device), nameof(DevicesChanged));
        RaiseStructuralEvent(LayoutChanged, new SurfaceLayoutChangedEventArgs(layoutVersion), nameof(LayoutChanged));
        return true;
    }

    /// <summary>
    /// Called by an attached device inside its layout lock when its placement or LEDs changed.
    /// </summary>
    internal void OnDeviceLayoutChanged() => Interlocked.Increment(ref _layoutVersion);

    private void DeviceOnBoundaryChanged(object? sender, EventArgs args)
        => RaiseStructuralEvent(LayoutChanged, new SurfaceLayoutChangedEventArgs(LayoutVersion), nameof(LayoutChanged));

    private void DeviceOnLedsChanged(object? sender, LedsChangedEventArgs args)
        => RaiseStructuralEvent(LayoutChanged, new SurfaceLayoutChangedEventArgs(LayoutVersion), nameof(LayoutChanged));

    private void RaiseStructuralEvent<TArgs>(EventHandler<TArgs>? handler, TArgs args, string eventName)
    {
        if (handler == null) return;

        // the frame lock is only held by this thread if the change was made from inside a frame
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
    /// Adds the specified renderer. Does nothing if it's already added.
    /// </summary>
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
    /// <returns><c>true</c> if the renderer was removed; <c>false</c> if it wasn't added.</returns>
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
    /// Gets the first renderer of the specified type, or adds the one created by the factory if there is none.
    /// </summary>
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

            T created = factory(this) ?? throw new InvalidOperationException("The factory didn't create a renderer.");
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
    /// Adds the specified trigger and starts it if it isn't running. Does nothing if it's already added.
    /// </summary>
    /// <remarks>
    /// The trigger is still owned by the caller, the surface doesn't stop or dispose it.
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
    /// Removes the specified trigger. The trigger keeps running unless it was created by <see cref="StartUpdating"/>.
    /// </summary>
    /// <param name="trigger">The trigger to remove.</param>
    /// <returns><c>true</c> if the trigger was removed; <c>false</c> if it wasn't added.</returns>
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
    /// Starts updating this surface with a timer owned by the surface. If the timer already exists, only its rate is changed.
    /// </summary>
    /// <remarks>
    /// The timer is disposed together with the surface or when it's removed with <see cref="RemoveUpdateTrigger"/>.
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

            if (_ownedTrigger != null)
                _ownedTrigger.Interval = interval;
            else
                _ownedTrigger = new TimerUpdateTrigger(interval, _timeProvider, _loggerFactory.CreateLogger<TimerUpdateTrigger>());

            trigger = _ownedTrigger;
        }

        AddUpdateTrigger(trigger);
        if (!trigger.IsRunning)
            trigger.Start();

        return trigger;
    }

    /// <summary>
    /// Stops the timer created by <see cref="StartUpdating"/> and detaches all devices.
    /// Triggers and providers that weren't created by the surface are not stopped.
    /// </summary>
    public void Dispose()
    {
        if (!BeginDispose(out TimerUpdateTrigger? ownedTrigger)) return;

        ownedTrigger?.Dispose();
        EndDispose();
    }

    /// <summary>
    /// Stops the timer created by <see cref="StartUpdating"/> and detaches all devices.
    /// Triggers and providers that weren't created by the surface are not stopped.
    /// </summary>
    /// <returns>A task that completes when the surface is disposed.</returns>
    public async ValueTask DisposeAsync()
    {
        if (!BeginDispose(out TimerUpdateTrigger? ownedTrigger)) return;

        if (ownedTrigger != null)
            await ownedTrigger.DisposeAsync().ConfigureAwait(false);

        EndDispose();
    }

    private bool BeginDispose(out TimerUpdateTrigger? ownedTrigger)
    {
        lock (_collectionLock)
        {
            ownedTrigger = null;
            if (_isDisposed) return false;

            _isDisposed = true;
            foreach (IUpdateTrigger trigger in UpdateTriggers)
                trigger.UpdateRequested -= OnUpdateRequested;

            UpdateTriggers = [];
            ownedTrigger = _ownedTrigger;
            _ownedTrigger = null;
            return true;
        }
    }

    private void EndDispose()
    {
        // waits for a frame that is still running
        lock (_frameLock) { }

        foreach (IRGBDevice device in Devices)
            Detach(device);

        lock (_collectionLock)
        {
            Renderers = [];
            _rendererOrders = [];
        }
    }

    #endregion

    private sealed record BoundaryCache(long LayoutVersion, Rectangle Boundary);
}

using System;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Threading;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Represents the non-generic base of all devices. Devices derive from <see cref="RGBDevice{TDeviceInfo,TKey}"/>.
/// </summary>
public abstract class RGBDevice : Placeable, IRGBDevice
{
    #region Properties & Fields

    private SlotSet _slots = SlotSet.Empty;
    private IRGBDeviceProvider? _provider;
    private int _isFlushRequested;
    private int _isDisposed;
    private bool _isInitialized;
    private bool _isConfiguringLeds;

    /// <summary>
    /// Gets the current LEDs and their per-slot arrays.
    /// </summary>
    internal SlotSet Slots => Volatile.Read(ref _slots);

    RGBDevice IRGBDevice.Implementation => this;

    /// <summary>
    /// Gets the queue writing this device.
    /// </summary>
    internal UpdateQueue UpdateQueue { get; }

    /// <inheritdoc />
    public DeviceId Id { get; }

    /// <inheritdoc />
    public IRGBDeviceInfo DeviceInfo { get; }

    /// <inheritdoc />
    public IRGBDeviceProvider Provider
    {
        get => _provider ?? throw new InvalidOperationException($"The device '{Id}' isn't owned by a provider yet.");
        internal set => _provider = value;
    }

    /// <summary>
    /// Gets the provider owning this device, <c>null</c> if there is none yet.
    /// </summary>
    internal IRGBDeviceProvider? OwningProvider => _provider;

    private RGBSurface? _surface;
    /// <inheritdoc />
    public RGBSurface? Surface => Volatile.Read(ref _surface);

    /// <inheritdoc />
    public DeviceConnectionState ConnectionState { get; private set; }

    /// <inheritdoc />
    public LedCollection Leds => Slots.Leds;

    /// <inheritdoc />
    public ColorCorrectionCollection ColorCorrections { get; } = new();

    /// <inheritdoc />
    public TimeSpan? MinUpdateInterval
    {
        get => UpdateQueue.MinUpdateInterval;
        set
        {
            if (value < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(value), "The interval can't be negative.");

            UpdateQueue.MinUpdateInterval = value;
        }
    }

    /// <inheritdoc />
    public object? LayoutMetadata { get; set; }

    #endregion

    #region Events

    /// <inheritdoc />
    public event EventHandler<DeviceConnectionChangedEventArgs>? ConnectionChanged;

    /// <inheritdoc />
    public event EventHandler<LedsChangedEventArgs>? LedsChanged;

    /// <inheritdoc />
    public event DeviceFrameCommittedHandler? FrameCommitted;

    #endregion

    #region Constructors

    private protected RGBDevice(DeviceId id, IRGBDeviceInfo deviceInfo, UpdateQueue queue)
    {
        if (id == default) throw new ArgumentException("The device needs a valid id.", nameof(id));
        ArgumentNullException.ThrowIfNull(deviceInfo);
        ArgumentNullException.ThrowIfNull(queue);

        this.Id = id;
        this.DeviceInfo = deviceInfo;
        this.UpdateQueue = queue;

        queue.Name = id.ToString();
        queue.Device = this;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Adds the LEDs of the device. Called once before the device is published.
    /// </summary>
    /// <param name="leds">The builder to add the LEDs to.</param>
    protected abstract void InitializeLeds(LedCollection.Builder leds);

    /// <summary>
    /// Called inside the layout lock after the LEDs changed, to rebuild the keys of the update queue.
    /// </summary>
    /// <param name="slots">The new LEDs and their per-slot arrays.</param>
    private protected abstract void OnLedsConfigured(SlotSet slots);

    /// <summary>
    /// Called once after the device was removed from its provider and its update queue was disposed.
    /// Devices release what they hold here, for example a HID stream.
    /// </summary>
    protected virtual void OnDisposed() { }

    /// <summary>
    /// Disposes the update queue and everything else the device holds. Called by the provider after the device was removed.
    /// </summary>
    internal void Dispose()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) != 0) return;

        UpdateQueue.Dispose();
        OnDisposed();
    }

    /// <summary>
    /// Creates the LEDs through <see cref="InitializeLeds"/>.
    /// </summary>
    internal void Initialize()
    {
        lock (LayoutLock)
        {
            if (_isInitialized) throw new InvalidOperationException($"The device '{Id}' is already initialized.");
            _isInitialized = true;
        }

        ConfigureLeds(InitializeLeds);
    }

    /// <inheritdoc />
    public void ConfigureLeds(Action<LedCollection.Builder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);

        LedsChangedEventArgs? args;
        LedCollection leds;
        Size ledBounds;
        lock (LayoutLock)
        {
            // the lock is reentrant, an inner call would be overwritten by the outer one
            if (_isConfiguringLeds) throw new InvalidOperationException($"The LEDs of the device '{Id}' can't be configured from inside ConfigureLeds.");

            _isConfiguringLeds = true;
            try
            {
                SlotSet oldSlots = _slots;
                LedCollection.Builder builder = new(this, oldSlots.Leds);
                try
                {
                    configure(builder);
                }
                catch
                {
                    builder.Discard();
                    throw;
                }

                // only moved LEDs keep the slots, the queue and its pending changes, the first configuration always sets up the queue
                if (builder.IsPlacementOnly && (oldSlots != SlotSet.Empty))
                {
                    builder.CompletePlacement();
                    leds = oldSlots.Leds;
                    args = null;
                }
                else
                {
                    SlotSet slots = ReplaceSlots(oldSlots, builder.Complete(), builder.Removed);
                    leds = slots.Leds;
                    args = new LedsChangedEventArgs(this, builder.Added, builder.Removed);
                }

                OnLayoutChanged();
                ledBounds = GetLedBounds(leds);
            }
            finally
            {
                _isConfiguringLeds = false;
            }
        }

        // a new size already reported the change and the placement of the LEDs
        bool isSizeChanged = SetImplicitSize(ledBounds);
        foreach (Led led in leds)
            led.RaiseGeometryChanged();

        if (args != null)
            LedsChanged?.Invoke(this, args);

        if (!isSizeChanged)
            OnLayoutApplied();
    }

    private SlotSet ReplaceSlots(SlotSet oldSlots, LedCollection leds, ImmutableArray<Led> removed)
    {
        SlotSet slots = new(leds);
        for (int i = 0; i < slots.Count; i++)
        {
            Led led = slots.Leds[i];
            int oldIndex = led.Index;
            if ((oldIndex >= 0) && (oldIndex < oldSlots.Count) && (oldSlots.Leds[oldIndex] == led))
            {
                slots.Requested[i] = oldSlots.Requested[oldIndex];
                slots.Output[i] = oldSlots.Output[oldIndex];
            }
        }

        for (int i = 0; i < slots.Count; i++)
            slots.Leds[i].Index = i;

        // a removed LED is no longer placed with the device
        foreach (Led led in removed)
            led.Index = -1;

        Volatile.Write(ref _slots, slots);
        OnLedsConfigured(slots);
        RequestFlush();
        return slots;
    }

    private static Size GetLedBounds(LedCollection leds)
    {
        if (leds.Count == 0) return new Size(0, 0);

        float right = float.MinValue;
        float bottom = float.MinValue;
        foreach (Led led in leds)
        {
            right = Math.Max(right, led.Location.X + led.Size.Width);
            bottom = Math.Max(bottom, led.Location.Y + led.Size.Height);
        }

        return new Size(right, bottom);
    }

    /// <inheritdoc />
    public void Submit(ReadOnlySpan<Color> colors)
    {
        SlotSet slots = Slots;
        if (colors.Length != slots.Count) throw new ArgumentException($"The device '{Id}' needs exactly {slots.Count} colors, one per LED.", nameof(colors));

        colors.CopyTo(slots.Requested);
    }

    /// <inheritdoc />
    public void RequestFlush() => Volatile.Write(ref _isFlushRequested, 1);

    /// <summary>
    /// Applies the color corrections to the requested colors and hands the slots whose output changed to the update queue.
    /// </summary>
    /// <remarks>
    /// The colors are composited over black and rounded to the resolution of the queue first, so changes the device can't show aren't sent.
    /// A transparent color turns the LED off.
    /// </remarks>
    /// <param name="flush">A value indicating whether all LEDs need to be sent.</param>
    internal void Commit(bool flush)
    {
        // the flag first, ConfigureLeds sets it after the slots, so a racing frame can't use up the flush of the new ones
        if (Interlocked.Exchange(ref _isFlushRequested, 0) != 0)
            flush = true;

        SlotSet slots = Slots;
        Color[] colors = slots.Requested;
        if (ColorCorrections.Count > 0)
        {
            colors.AsSpan().CopyTo(slots.Corrected);
            ColorCorrections.Apply(slots.Corrected);
            colors = slots.Corrected;
        }

        int changedCount = UpdateQueue.Commit(colors, slots.Output, flush);
        if (flush || (changedCount > 0))
            UpdateQueue.Signal();

        FrameCommitted?.Invoke(this, new DeviceFrameCommittedEventArgs(this, slots, flush, changedCount));
    }

    /// <summary>
    /// Changes the <see cref="ConnectionState"/> and raises <see cref="ConnectionChanged"/>.
    /// </summary>
    /// <param name="state">The new state.</param>
    /// <param name="reason">The reason of the change.</param>
    /// <param name="exception">The exception that caused the change, if there is one.</param>
    internal void SetConnectionState(DeviceConnectionState state, ConnectionChangeReason reason, Exception? exception = null)
    {
        DeviceConnectionChangedEventArgs? args = ChangeConnectionState(state, reason, exception);
        if (args != null)
            RaiseConnectionChanged(args);
    }

    /// <summary>
    /// Changes the <see cref="ConnectionState"/> without raising <see cref="ConnectionChanged"/>. The update queue is only written while the device is connected.
    /// Leaving <see cref="DeviceConnectionState.Connected"/> waits for a running pass of the update loop.
    /// </summary>
    /// <param name="state">The new state.</param>
    /// <param name="reason">The reason of the change.</param>
    /// <param name="exception">The exception that caused the change, if there is one.</param>
    /// <returns>The args to raise <see cref="ConnectionChanged"/> with, <c>null</c> if the state didn't change.</returns>
    internal DeviceConnectionChangedEventArgs? ChangeConnectionState(DeviceConnectionState state, ConnectionChangeReason reason, Exception? exception = null)
    {
        DeviceConnectionState oldState;
        lock (LayoutLock)
        {
            oldState = ConnectionState;
            if (oldState == state) return null;

            ConnectionState = state;
        }

        RGBNetMetrics.CountConnectionChange(Id, reason);

        if (state == DeviceConnectionState.Connected)
            UpdateQueue.Resume();
        else
            UpdateQueue.Pause();

        return new DeviceConnectionChangedEventArgs(this, oldState, state, reason, exception);
    }

    /// <summary>
    /// Raises <see cref="ConnectionChanged"/>.
    /// </summary>
    /// <param name="args">The args of the change.</param>
    /// <param name="onHandlerFailed">Called for every handler that throws. If <c>null</c> the exception isn't caught.</param>
    internal void RaiseConnectionChanged(DeviceConnectionChangedEventArgs args, Action<Exception>? onHandlerFailed = null)
    {
        EventHandler<DeviceConnectionChangedEventArgs>? handler = ConnectionChanged;
        if (handler == null) return;

        using ProviderEventScope.Scope scope = ProviderEventScope.Enter();
        if (onHandlerFailed == null)
        {
            handler(this, args);
            return;
        }

        foreach (EventHandler<DeviceConnectionChangedEventArgs> invocation in Delegate.EnumerateInvocationList(handler))
        {
            try
            {
                invocation(this, args);
            }
            catch (Exception ex)
            {
                onHandlerFailed(ex);
            }
        }
    }

    /// <summary>
    /// Changes the <see cref="Surface"/> if it's still the expected one.
    /// </summary>
    /// <param name="expected">The surface the device is expected to be attached to.</param>
    /// <param name="surface">The new surface.</param>
    /// <returns><c>true</c> if the surface was changed; otherwise, <c>false</c>.</returns>
    internal bool TrySetSurface(RGBSurface? expected, RGBSurface? surface)
        => Interlocked.CompareExchange(ref _surface, surface, expected) == expected;

    /// <inheritdoc />
    /// <remarks>
    /// The LEDs are updated in the same lock, so the <see cref="RGBSurface.LayoutVersion"/> is only increased once they are placed.
    /// </remarks>
    protected override void UpdateActualPlaceableData()
    {
        base.UpdateActualPlaceableData();

        foreach (Led led in _slots.Leds)
            led.ApplyDevicePlacement();
    }

    private protected override void RaisePlacementChanged((Point actualLocation, Size actualSize, Rectangle boundary) old)
    {
        base.RaisePlacementChanged(old);

        // inside ConfigureLeds the LEDs are reported once it completes
        if (LayoutLock.IsHeldByCurrentThread) return;

        foreach (Led led in Slots.Leds)
            led.RaiseGeometryChanged();
    }

    /// <inheritdoc />
    protected override void OnLayoutChanged()
    {
        base.OnLayoutChanged();
        Surface?.OnDeviceLayoutChanged();
    }

    /// <inheritdoc />
    protected override void OnLayoutApplied()
    {
        // a placement changed inside ConfigureLeds is reported once it completes
        if (LayoutLock.IsHeldByCurrentThread) return;

        base.OnLayoutApplied();
        Surface?.OnDeviceLayoutApplied();
    }

    /// <summary>
    /// Converts the <see cref="Id"/> of this device to a human-readable string.
    /// </summary>
    /// <returns>The <see cref="Id"/> of this device.</returns>
    public override string ToString() => Id.ToString();

    #endregion
}

/// <inheritdoc cref="RGBDevice" />
/// <summary>
/// Represents the base of a device with a specific device-info type and key the update queue addresses its LEDs with.
/// </summary>
/// <typeparam name="TDeviceInfo">The type of the device-info.</typeparam>
/// <typeparam name="TKey">The type of the key the device uses to address its LEDs.</typeparam>
public abstract class RGBDevice<TDeviceInfo, TKey> : RGBDevice, IRGBDevice<TDeviceInfo>
    where TDeviceInfo : IRGBDeviceInfo
    where TKey : notnull
{
    #region Properties & Fields

    /// <inheritdoc />
    public new TDeviceInfo DeviceInfo { get; }

    /// <summary>
    /// Gets the queue writing this device.
    /// </summary>
    protected UpdateQueue<TKey> Queue { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="RGBDevice{TDeviceInfo,TKey}"/> class.
    /// </summary>
    /// <param name="id">The stable id of the device.</param>
    /// <param name="deviceInfo">The device-info of the device.</param>
    /// <param name="queue">The queue writing the device.</param>
    protected RGBDevice(DeviceId id, TDeviceInfo deviceInfo, UpdateQueue<TKey> queue)
        : base(id, deviceInfo, queue)
    {
        this.DeviceInfo = deviceInfo;
        this.Queue = queue;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the key the update queue addresses the specified LED with.
    /// </summary>
    /// <param name="id">The id of the LED.</param>
    /// <param name="key">The key if the LED can be sent.</param>
    /// <returns><c>true</c> if the LED can be sent; <c>false</c> if it only exists for placement and is never sent.</returns>
    protected abstract bool TryResolveKey(LedId id, [MaybeNullWhen(false)] out TKey key);

    private protected override void OnLedsConfigured(SlotSet slotSet)
    {
        LedCollection leds = slotSet.Leds;
        int[] slots = new int[leds.Count];
        TKey[] keys = new TKey[leds.Count];
        int count = 0;
        for (int i = 0; i < leds.Count; i++)
        {
            if (!TryResolveKey(leds[i].Id, out TKey? key)) continue;

            slots[count] = i;
            keys[count] = key;
            count++;
        }

        Queue.Configure(slotSet.Output, slots.AsSpan(0, count), keys.AsSpan(0, count));
    }

    #endregion
}

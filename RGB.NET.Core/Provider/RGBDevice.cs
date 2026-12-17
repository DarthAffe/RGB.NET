using System;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Core.Provider;

/// <inheritdoc cref="AbstractBindable" />
/// <inheritdoc cref="IRGBDevice" />
/// <summary>
/// Represents the non-generic base of all devices.
/// </summary>
/// <remarks>
/// Devices derive from <see cref="RGBDevice{TDeviceInfo,TKey}"/>.
/// The placement can be set from any thread. Changes are applied under the layout lock, notifications are raised after it is released.
/// </remarks>
public abstract class RGBDevice : AbstractBindable, IRGBDevice
{
    #region Properties & Fields

    private int _isDisposed;

    private bool _isInitialized;
    private bool _isConfiguringLeds;

    private int _isFlushRequested;

    /// <summary>
    /// Gets the lock guarding the placement and the LEDs of this device.
    /// </summary>
    internal Lock LayoutLock { get; } = new();

    /// <summary>
    /// Gets the current LEDs and their per-slot arrays.
    /// </summary>
    internal SlotSet Slots
    {
        get => Volatile.Read(ref field);
        private set => Volatile.Write(ref field, value);
    } = SlotSet.Empty;

    RGBDevice IRGBDevice.Implementation => this;

    /// <summary>
    /// Gets the queue writing this device.
    /// </summary>
    internal UpdateQueue UpdateQueue { get; }

    /// <inheritdoc />
    public DeviceId Id { get; }

    /// <inheritdoc />
    public IRGBDeviceInfo DeviceInfo { get; }

    private IRGBDeviceProvider? _provider;
    /// <inheritdoc />
    public IRGBDeviceProvider Provider
    {
        get => _provider ?? throw new InvalidOperationException($"The device '{Id}' is not owned by a provider yet.");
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
            if (value < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(value), "The interval cannot be negative.");

            UpdateQueue.MinUpdateInterval = value;
        }
    }

    private object? _layoutMetadata;
    /// <inheritdoc />
    /// <remarks>
    /// Inside <see cref="ConfigureLeds"/> set it with <see cref="LedCollection.Builder.SetMetadata(object)"/>, so a failed configuration keeps the old one.
    /// </remarks>
    public object? LayoutMetadata
    {
        get => _layoutMetadata;
        set => SetProperty(ref _layoutMetadata, value);
    }

    /// <inheritdoc />
    public Point Location
    {
        get;
        set => SetPlacement(ref field, value);
    }

    private Size _size;
    private bool _isSizeSet;
    /// <inheritdoc />
    /// <remarks>
    /// Until it is set, the size follows the bounds of the LEDs.
    /// Inside <see cref="ConfigureLeds"/> set it with <see cref="LedCollection.Builder.SetDeviceSize"/>, so a failed configuration keeps the old one.
    /// </remarks>
    public Size Size
    {
        get => _size;
        set
        {
            lock (LayoutLock)
                if (!ApplySize(value, true)) return;

            RaisePlacementChanged();
        }
    }

    // The placement the notifications were raised for last
    private Placement _reportedPlacement;

    /// <inheritdoc />
    public Scale Scale
    {
        get;
        set => SetPlacement(ref field, value);
    } = new(1);

    /// <inheritdoc />
    public Rotation Rotation
    {
        get;
        set => SetPlacement(ref field, value);
    }

    /// <inheritdoc />
    public Point ActualLocation { get; private set; }

    /// <inheritdoc />
    public Size ActualSize { get; private set; }

    /// <inheritdoc />
    public Rectangle Boundary { get; private set; }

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
        if (queue.Device != null) throw new ArgumentException($"The update-queue already writes the device '{queue.Device.Id}', every device needs its own.", nameof(queue));

        this.Id = id;
        this.DeviceInfo = deviceInfo;
        this.UpdateQueue = queue;

        queue.Name = id.ToString();
        queue.Device = this;

        _reportedPlacement = GetPlacement();
    }

    #endregion

    #region Methods

    /// <summary>
    /// Adds the LEDs of the device.
    /// </summary>
    /// <remarks>
    /// Called once before the device is published.
    /// </remarks>
    /// <param name="leds">The builder to add the LEDs to.</param>
    protected abstract void InitializeLeds(LedCollection.Builder leds);

    /// <summary>
    /// Called inside the layout lock after the LEDs changed, to rebuild the keys of the update-queue.
    /// </summary>
    /// <param name="slots">The new LEDs and their per-slot arrays.</param>
    private protected abstract void OnLedsConfigured(SlotSet slots);

    /// <summary>
    /// Called once after the device was removed from its provider and its update-queue was disposed.
    /// </summary>
    /// <remarks>
    /// Devices release what they hold here.
    /// If a write of the update-loop was running, it is called after that pass ended, on another thread.
    /// </remarks>
    protected virtual void OnDisposed() { }

    /// <summary>
    /// Disposes the update-queue and everything else the device holds.
    /// </summary>
    /// <remarks>
    /// Called by the provider after the device was removed. A running write does not block the caller.
    /// </remarks>
    /// <returns>A task that completes once <see cref="OnDisposed"/> was called.</returns>
    internal async Task DisposeAsync()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) != 0) return;

        await UpdateQueue.DisposeAsync().ConfigureAwait(false);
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
        bool isMetadataChanged = false;
        lock (LayoutLock)
        {
            // The lock is reentrant, an inner call would be overwritten by the outer one
            if (_isConfiguringLeds) throw new InvalidOperationException($"The LEDs of the device '{Id}' cannot be configured from inside ConfigureLeds.");

            _isConfiguringLeds = true;
            try
            {
                SlotSet oldSlots = Slots;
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

                // Only moved LEDs keep slots, queue and pending changes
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

                if (builder.DeviceSize is { } size)
                    ApplySize(size, true);
                else
                    ApplySize(GetLedBounds(leds), false);

                if (builder.IsMetadataSet && RequiresUpdate(ref _layoutMetadata, builder.Metadata))
                {
                    _layoutMetadata = builder.Metadata;
                    isMetadataChanged = true;
                }

                // After the size, it can move them
                if (args != null)
                    foreach (Led led in args.Added)
                        led.ResetReported();

                Surface?.OnDeviceLayoutChanged();
            }
            finally
            {
                _isConfiguringLeds = false;
            }
        }

        RaiseDevicePlacementChanged();
        foreach (Led led in leds)
            led.RaiseGeometryChanged();

        // ReSharper disable ExplicitCallerInfoArgument
        if (isMetadataChanged)
            OnPropertyChanged(nameof(LayoutMetadata));

        if (args != null)
        {
            OnPropertyChanged(nameof(Leds));
            LedsChanged?.Invoke(this, args);
        }
        // ReSharper restore ExplicitCallerInfoArgument

        Surface?.OnDeviceLayoutApplied();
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

        foreach (Led led in removed)
            led.Index = -1;

        Slots = slots;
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

    /// <inheritdoc />
    public bool TryGetHardwareKey(LedId id, [NotNullWhen(true)] out object? key) => TryGetHardwareKeyCore(id, out key);

    private protected abstract bool TryGetHardwareKeyCore(LedId id, [NotNullWhen(true)] out object? key);

    /// <summary>
    /// Applies the color corrections to the requested colors and hands the slots whose output changed to the update-queue.
    /// </summary>
    /// <remarks>
    /// The colors are composited and rounded to the resolution of the queue first, so changes the device cannot show are not sent.
    /// Over black a transparent color turns the LED off, over transparent it does not drive the LED.
    /// </remarks>
    /// <param name="flush">A value indicating whether all LEDs need to be sent.</param>
    /// <param name="overBlack">A value indicating whether translucent colors are composited over black or over transparent.</param>
    /// <param name="onHandlerFailed">Called for every handler of <see cref="FrameCommitted"/> that throws. If <c>null</c> the exception is not caught.</param>
    internal void Commit(bool flush, bool overBlack = true, Action<Exception>? onHandlerFailed = null)
    {
        // Flag first, ConfigureLeds sets it after the slots, so a racing frame cannot use up the flush of the new ones
        if (Interlocked.Exchange(ref _isFlushRequested, 0) != 0)
            flush = true;

        SlotSet slots = Slots;
        Color[] colors = slots.Requested;
        if (ColorCorrections.Count > 0)
        {
            Composite(colors, slots.Corrected, overBlack);
            ColorCorrections.Apply(new ColorCorrectionContext(this, slots.Leds.AsSpan()), slots.Corrected);
            colors = slots.Corrected;
        }

        int changedCount = UpdateQueue.Commit(colors, slots.Output, flush, overBlack);
        if (flush || (changedCount > 0))
            UpdateQueue.Signal();

        DeviceFrameCommittedHandler? handler = FrameCommitted;
        if (handler == null) return;

        DeviceFrameCommittedEventArgs args = new(this, slots, flush, changedCount);
        if (onHandlerFailed == null)
        {
            handler(this, args);
            return;
        }

        foreach (DeviceFrameCommittedHandler invocation in Delegate.EnumerateInvocationList(handler))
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

    // Corrections work on opaque colors, the compositing of the queue does nothing afterwards
    private static void Composite(ReadOnlySpan<Color> requested, Span<Color> composited, bool overBlack)
    {
        ReadOnlySpan<Vector128<float>> source = MemoryMarshal.Cast<Color, Vector128<float>>(requested);
        Span<Vector128<float>> target = MemoryMarshal.Cast<Color, Vector128<float>>(composited);
        for (int i = 0; i < source.Length; i++)
        {
            Vector128<float> color = source[i];
            float alpha = color.ToScalar();
            if (overBlack)
            {
                // Same as the queue, negative or NaN alpha counts as 0
                color = (color * (alpha > 0 ? alpha : 0)).WithElement(0, 1.0f);
                target[i] = color & Vector128.Equals(color, color);
            }
            else
                target[i] = alpha > 0 ? color.WithElement(0, 1.0f) : Vector128<float>.Zero; // Transparent stays transparent, the LED is not driven
        }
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
    /// Changes the <see cref="ConnectionState"/> without raising <see cref="ConnectionChanged"/>.
    /// </summary>
    /// <remarks>
    /// The update-queue is only written while the device is connected.
    /// Leaving <see cref="DeviceConnectionState.Connected"/> does not wait for a running write, the provider waits for it where the SDK needs to be idle.
    /// </remarks>
    /// <param name="state">The new state.</param>
    /// <param name="reason">The reason of the change.</param>
    /// <param name="exception">The exception that caused the change, if there is one.</param>
    /// <returns>The args to raise <see cref="ConnectionChanged"/> with, <c>null</c> if the state did not change.</returns>
    internal DeviceConnectionChangedEventArgs? ChangeConnectionState(DeviceConnectionState state, ConnectionChangeReason reason, Exception? exception = null)
    {
        DeviceConnectionState oldState;
        lock (LayoutLock)
        {
            oldState = ConnectionState;
            if (oldState == state) return null;

            ConnectionState = state;
        }

        RGBNetMetrics.CountConnectionChange(UpdateQueue, reason);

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
    /// <param name="onHandlerFailed">Called for every handler that throws. If <c>null</c> the exception is not caught.</param>
    internal void RaiseConnectionChanged(DeviceConnectionChangedEventArgs args, Action<Exception>? onHandlerFailed = null)
    {
        using ProviderEventScope.Scope scope = ProviderEventScope.Enter();

        EventHandler<DeviceConnectionChangedEventArgs>? handler = ConnectionChanged;
        if (onHandlerFailed == null)
        {
            // ReSharper disable once ExplicitCallerInfoArgument
            OnPropertyChanged(nameof(ConnectionState));
            handler?.Invoke(this, args);
            return;
        }

        try
        {
            // ReSharper disable once ExplicitCallerInfoArgument
            OnPropertyChanged(nameof(ConnectionState));
        }
        catch (Exception ex)
        {
            onHandlerFailed(ex);
        }

        if (handler == null) return;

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
    /// Changes the <see cref="Surface"/> if it is still the expected one.
    /// </summary>
    /// <param name="expected">The surface the device is expected to be attached to.</param>
    /// <param name="surface">The new surface.</param>
    /// <returns><c>true</c> if the surface was changed; otherwise, <c>false</c>.</returns>
    internal bool TrySetSurface(RGBSurface? expected, RGBSurface? surface)
        => Interlocked.CompareExchange(ref _surface, surface, expected) == expected;

    /// <summary>
    /// Raises <see cref="AbstractBindable.PropertyChanged"/> for <see cref="Surface"/>.
    /// </summary>
    /// <remarks>
    /// Called by the surface after it attached or detached the device, outside of its locks.
    /// </remarks>
    internal void RaiseSurfaceChanged() => OnPropertyChanged(nameof(Surface));

    private void SetPlacement<T>(ref T storage, T value)
    {
        lock (LayoutLock)
        {
            if (!RequiresUpdate(ref storage, value)) return;

            storage = value;
            ApplyPlacementChange();
        }

        RaisePlacementChanged();
    }

    /// <summary>
    /// Sets the <see cref="Size"/>.
    /// </summary>
    /// <remarks>
    /// Called inside the <see cref="LayoutLock"/>.
    /// A size that is not explicit is the one of the LEDs and is ignored once the size was set.
    /// </remarks>
    /// <param name="size">The new size.</param>
    /// <param name="isExplicit">A value indicating whether the size was set, not derived from the LEDs.</param>
    /// <returns><c>true</c> if the size was changed; otherwise, <c>false</c>.</returns>
    private bool ApplySize(Size size, bool isExplicit)
    {
        if (isExplicit) _isSizeSet = true;
        else if (_isSizeSet) return false;

        if (!RequiresUpdate(ref _size, size)) return false;

        _size = size;
        ApplyPlacementChange();
        return true;
    }

    /// <summary>
    /// Updates the actual placement and the LEDs.
    /// </summary>
    /// <remarks>
    /// Called inside the <see cref="LayoutLock"/>.
    /// The LEDs are placed in the same lock, so the <see cref="RGBSurface.LayoutVersion"/> is only increased once they are.
    /// </remarks>
    private void ApplyPlacementChange()
    {
        ActualLocation = Location;
        ActualSize = Size * Scale;
        Boundary = new Rectangle(Location, new Rectangle(Location, ActualSize).GetRotatedBounds(Rotation).Size);

        foreach (Led led in Slots.Leds)
            led.ApplyDevicePlacement();

        Surface?.OnDeviceLayoutChanged();
    }

    /// <summary>
    /// Raises the notifications of a placement change after the <see cref="LayoutLock"/> was released.
    /// </summary>
    /// <remarks>
    /// Does nothing inside the lock, <see cref="ConfigureLeds"/> raises them once it released it.
    /// </remarks>
    private void RaisePlacementChanged()
    {
        if (LayoutLock.IsHeldByCurrentThread) return;

        RaiseDevicePlacementChanged();
        foreach (Led led in Slots.Leds)
            led.RaiseGeometryChanged();

        Surface?.OnDeviceLayoutApplied();
    }

    /// <summary>
    /// Raises the notifications for every placement property of the device that changed since the last call.
    /// </summary>
    /// <remarks>
    /// Called outside the <see cref="LayoutLock"/>.
    /// The last reported values are swapped under the lock, so every change is reported once, by whichever thread comes first.
    /// </remarks>
    private void RaiseDevicePlacementChanged()
    {
        Placement current, reported;
        lock (LayoutLock)
        {
            current = GetPlacement();
            reported = _reportedPlacement;
            _reportedPlacement = current;
        }

        if (current == reported) return;

        // ReSharper disable ExplicitCallerInfoArgument
        if (current.Location != reported.Location) OnPropertyChanged(nameof(Location));
        if (current.Size != reported.Size) OnPropertyChanged(nameof(Size));
        if (current.Scale != reported.Scale) OnPropertyChanged(nameof(Scale));
        if (current.Rotation != reported.Rotation) OnPropertyChanged(nameof(Rotation));
        if (current.ActualLocation != reported.ActualLocation) OnPropertyChanged(nameof(ActualLocation));
        if (current.ActualSize != reported.ActualSize) OnPropertyChanged(nameof(ActualSize));
        if (current.Boundary != reported.Boundary) OnPropertyChanged(nameof(Boundary));
        // ReSharper restore ExplicitCallerInfoArgument
    }

    private Placement GetPlacement() => new(Location, _size, Scale, Rotation, ActualLocation, ActualSize, Boundary);

    /// <summary>
    /// Converts the <see cref="Id"/> of this device to a human-readable string.
    /// </summary>
    /// <returns>The <see cref="Id"/> of this device.</returns>
    public override string ToString() => Id.ToString();

    #endregion

    private readonly record struct Placement(Point Location, Size Size, Scale Scale, Rotation Rotation, Point ActualLocation, Size ActualSize, Rectangle Boundary);
}

/// <inheritdoc cref="RGBDevice" />
/// <summary>
/// Represents the base of a device with a specific device-info type and key the update-queue addresses its LEDs with.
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
    /// Gets the key the update-queue addresses the specified LED with.
    /// </summary>
    /// <param name="id">The id of the LED.</param>
    /// <param name="key">The key if the LED can be sent.</param>
    /// <returns><c>true</c> if the LED can be sent; <c>false</c> if it only exists for placement and is never sent.</returns>
    protected abstract bool TryResolveKey(LedId id, [MaybeNullWhen(false)] out TKey key);

    private protected override bool TryGetHardwareKeyCore(LedId id, [NotNullWhen(true)] out object? key)
    {
        if (TryResolveKey(id, out TKey? resolved))
        {
            key = resolved;
            return true;
        }

        key = null;
        return false;
    }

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

using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Threading;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Represents the non-generic base of all devices. Devices derive from <see cref="RGBDevice{TDeviceInfo,TKey}"/>.
/// </summary>
public abstract class RGBDevice : Placeable, IRGBDevice
{
    #region Properties & Fields

    private SlotSet _slots = SlotSet.Empty;
    private DeviceFrameCommittedEventArgs? _frameCommittedArgs;
    private readonly Vector128<float> _colorResolution;
    private IRGBDeviceProvider? _provider;
    private int _isFlushRequested;
    private bool _isInitialized;

    /// <summary>
    /// Gets the current LEDs and their per-slot arrays.
    /// </summary>
    internal SlotSet Slots => Volatile.Read(ref _slots);

    RGBDevice IRGBDevice.Implementation => this;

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
        get;
        set
        {
            if (value < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(value), "The interval can't be negative.");

            field = value;
            OnMinUpdateIntervalChanged(value);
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
    public event EventHandler<DeviceFrameCommittedEventArgs>? FrameCommitted;

    #endregion

    #region Constructors

    private protected RGBDevice(DeviceId id, IRGBDeviceInfo deviceInfo, int colorResolution)
    {
        if (id == default) throw new ArgumentException("The device needs a valid id.", nameof(id));
        ArgumentNullException.ThrowIfNull(deviceInfo);

        this.Id = id;
        this.DeviceInfo = deviceInfo;
        this._colorResolution = Vector128.Create((float)colorResolution);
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
    /// <param name="leds">The new LEDs in slot order.</param>
    private protected abstract void OnLedsConfigured(LedCollection leds);

    /// <summary>
    /// Called when <see cref="MinUpdateInterval"/> changed.
    /// </summary>
    /// <param name="interval">The new interval.</param>
    private protected abstract void OnMinUpdateIntervalChanged(TimeSpan? interval);

    /// <summary>
    /// Hands the output of a commit to the update queue. Only called if there is something to send.
    /// </summary>
    /// <param name="slots">The slots holding the output and the bitset of the changed slots.</param>
    /// <param name="flush">A value indicating whether all LEDs need to be sent.</param>
    private protected abstract void Stage(SlotSet slots, bool flush);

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

        LedsChangedEventArgs args;
        Size ledBounds;
        lock (LayoutLock)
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

            SlotSet slots = new(builder.Complete());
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

            foreach (Led led in builder.Removed)
            {
                led.Index = -1;
                led.ReleaseParent();
            }

            Volatile.Write(ref _slots, slots);
            OnLedsConfigured(slots.Leds);
            RequestFlush();
            OnLayoutChanged();

            ledBounds = GetLedBounds(slots.Leds);
            args = new LedsChangedEventArgs(this, builder.Added, builder.Removed);
        }

        // a new size already reported the change
        bool isSizeChanged = SetImplicitSize(ledBounds);
        LedsChanged?.Invoke(this, args);
        if (!isSizeChanged)
            OnLayoutApplied();
    }

    private static Size GetLedBounds(LedCollection leds)
    {
        Rectangle bounds = new(leds.Select(x => new Rectangle(x.Location, x.Size)));
        return new Size(bounds.Location.X + bounds.Size.Width, bounds.Location.Y + bounds.Size.Height);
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
    /// The colors are rounded to the resolution of the queue first, so changes the device can't show aren't sent.
    /// A slot whose alpha rounds to 0 isn't driven and keeps its last output.
    /// </remarks>
    /// <param name="flush">A value indicating whether all LEDs need to be sent.</param>
    internal void Commit(bool flush)
    {
        SlotSet slots = Slots;
        if (Interlocked.Exchange(ref _isFlushRequested, 0) != 0)
            flush = true;

        Color[] colors = slots.Requested;
        if (ColorCorrections.Count > 0)
        {
            colors.AsSpan().CopyTo(slots.Corrected);
            ColorCorrections.Apply(slots.Corrected);
            colors = slots.Corrected;
        }

        int changedCount = ApplyChanges(colors, slots.Output, slots.Changed);
        if (flush || (changedCount > 0))
            Stage(slots, flush);

        EventHandler<DeviceFrameCommittedEventArgs>? frameCommitted = FrameCommitted;
        if (frameCommitted != null)
        {
            DeviceFrameCommittedEventArgs args = _frameCommittedArgs ??= new DeviceFrameCommittedEventArgs(this);
            args.Set(slots, flush, changedCount);
            frameCommitted(this, args);
        }
    }

    /// <summary>
    /// Rounds the colors to the resolution of the queue and copies every one that differs from the last output and has an alpha above 0 to the output.
    /// </summary>
    /// <param name="colors">The new colors.</param>
    /// <param name="output">The last output, updated in place.</param>
    /// <param name="changed">The bitset the changed slots are written to.</param>
    /// <returns>The number of changed slots.</returns>
    private int ApplyChanges(ReadOnlySpan<Color> colors, Span<Color> output, Span<ulong> changed)
    {
        changed.Clear();

        ReadOnlySpan<Vector128<float>> next = MemoryMarshal.Cast<Color, Vector128<float>>(colors);
        Span<Vector128<float>> last = MemoryMarshal.Cast<Color, Vector128<float>>(output);
        Vector128<float> resolution = _colorResolution;

        int count = 0;
        for (int i = 0; i < next.Length; i++)
        {
            // dividing keeps 1 at exactly 1, so the queue gets the exact steps back by multiplying and rounding
            Vector128<float> color = Vector128.Round(next[i] * resolution) / resolution;

            // alpha is the first component
            if ((color.ToScalar() == 0) || Vector128.EqualsAll(color, last[i])) continue;

            last[i] = color;
            Bitset.Set(changed, i);
            count++;
        }

        return count;
    }

    /// <summary>
    /// Changes the <see cref="ConnectionState"/> and raises <see cref="ConnectionChanged"/>.
    /// </summary>
    /// <param name="state">The new state.</param>
    /// <param name="reason">The reason of the change.</param>
    /// <param name="exception">The exception that caused the change, if there is one.</param>
    internal void SetConnectionState(DeviceConnectionState state, ConnectionChangeReason reason, Exception? exception = null)
    {
        DeviceConnectionState oldState;
        lock (LayoutLock)
        {
            oldState = ConnectionState;
            if (oldState == state) return;

            ConnectionState = state;
        }

        ConnectionChanged?.Invoke(this, new DeviceConnectionChangedEventArgs(this, oldState, state, reason, exception));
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

        foreach (Led led in Slots.Leds)
            led.RaiseDevicePlacementChanged();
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
        // LEDs placed inside ConfigureLeds are reported once it completes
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
        : base(id, deviceInfo, (queue ?? throw new ArgumentNullException(nameof(queue))).ColorResolution)
    {
        this.DeviceInfo = deviceInfo;
        this.Queue = queue;

        Queue.Name = id.ToString();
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

    private protected override void OnLedsConfigured(LedCollection leds)
    {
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

        Queue.Configure(leds.Count, slots.AsSpan(0, count), keys.AsSpan(0, count));
    }

    private protected override void OnMinUpdateIntervalChanged(TimeSpan? interval) => Queue.MinUpdateInterval = interval;

    private protected override void Stage(SlotSet slots, bool flush)
    {
        if (flush)
            Queue.StageAll(slots.Output);
        else
            Queue.Stage(slots.Output, slots.Changed);

        Queue.Signal();
    }

    #endregion
}

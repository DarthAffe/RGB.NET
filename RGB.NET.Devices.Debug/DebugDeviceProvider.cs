// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Layout;

namespace RGB.NET.Devices.Debug;

/// <inheritdoc />
/// <summary>
/// Represents a device-provider simulating devices built from layouts.
/// </summary>
/// <remarks>
/// It is meant for tests and as the template of new providers.
/// Simulated devices go through the watcher like real hardware, so arriving, departing and returning devices are reconciled the same way.
/// Writes to a device can be recorded and made to fail.
/// </remarks>
public sealed class DebugDeviceProvider : RGBDeviceProvider<DebugDeviceProviderOptions, DebugDeviceDescriptor>
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly OrderedDictionary<DeviceId, DebugDeviceDescriptor> _present = [];
    private readonly Dictionary<DeviceId, DebugDeviceState> _states = [];

    private ChannelWatcher<DebugDeviceDescriptor>? _watcher;
    private bool _isSessionLost;

    /// <inheritdoc />
    public override bool SupportsControlHandoff => Options.SupportsControlHandoff;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="DebugDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update-loops.</param>
    public DebugDeviceProvider(DebugDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : base(options?.Name ?? DebugDeviceProviderOptions.DEFAULT_NAME, options ?? new DebugDeviceProviderOptions(), loggerFactory)
    { }

    #endregion

    #region Methods

    /// <summary>
    /// Simulates a device being plugged in.
    /// </summary>
    /// <remarks>
    /// Devices simulated before the start are found by the first enumeration.
    /// If a device with this key is known and the layout has other LEDs, the device is replaced; otherwise the known device is reused.
    /// A keyboard has an unknown physical and logical layout, see <see cref="SimulateArrive(DeviceLayout, string, KeyboardLayoutType, string?)"/>.
    /// </remarks>
    /// <param name="layout">The layout the device is built from.</param>
    /// <param name="hardwareKey">The key the device is identified by.</param>
    /// <returns>The id of the device.</returns>
    public DeviceId SimulateArrive(DeviceLayout layout, string hardwareKey)
    {
        ArgumentNullException.ThrowIfNull(layout);

        return SimulateArrive(new DebugDeviceDescriptor(new DeviceId(Name, hardwareKey), layout, KeyboardLayoutType.Unknown, null));
    }

    /// <summary>
    /// Simulates a keyboard being plugged in.
    /// </summary>
    /// <remarks>
    /// Devices simulated before the start are found by the first enumeration.
    /// The keyboard is built from the variant of <paramref name="keyboardLayout"/>.
    /// If a device with this key is known and the variant has other LEDs, the device is replaced.
    /// A disconnected keyboard that returns with another physical or logical layout is replaced as well; otherwise the known device is reused.
    /// </remarks>
    /// <param name="layout">The layout the keyboard is built from.</param>
    /// <param name="hardwareKey">The key the keyboard is identified by.</param>
    /// <param name="keyboardLayout">The physical layout of the keyboard.</param>
    /// <param name="logicalLayout">The logical layout of the keyboard, see <see cref="IKeyboardDeviceInfo.LogicalLayout"/>.</param>
    /// <returns>The id of the keyboard.</returns>
    /// <exception cref="ArgumentException">The type of <paramref name="layout"/> is not <see cref="RGBDeviceType.Keyboard"/>.</exception>
    public DeviceId SimulateArrive(DeviceLayout layout, string hardwareKey, KeyboardLayoutType keyboardLayout, string? logicalLayout = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (layout.Type != RGBDeviceType.Keyboard) throw new ArgumentException("The layout is not a keyboard.", nameof(layout));

        return SimulateArrive(new DebugDeviceDescriptor(new DeviceId(Name, hardwareKey), layout, keyboardLayout, logicalLayout));
    }

    private DeviceId SimulateArrive(DebugDeviceDescriptor descriptor)
    {
        ChannelWatcher<DebugDeviceDescriptor>? watcher;
        lock (_lock)
        {
            _present[descriptor.Id] = descriptor;
            watcher = _watcher;
        }

        watcher?.Arrive(descriptor);
        return descriptor.Id;
    }

    /// <summary>
    /// Simulates a device being unplugged.
    /// </summary>
    /// <remarks>
    /// Unknown devices are ignored.
    /// </remarks>
    /// <param name="id">The id of the device.</param>
    public void SimulateDepart(DeviceId id)
    {
        ChannelWatcher<DebugDeviceDescriptor>? watcher;
        lock (_lock)
        {
            if (!_present.Remove(id)) return;
            watcher = _watcher;
        }

        watcher?.Depart(id);
    }

    /// <summary>
    /// Simulates losing the session to the SDK.
    /// </summary>
    /// <remarks>
    /// All devices are disconnected and connecting fails until <see cref="SimulateSessionRestored"/> is called.
    /// If it is called before the start, the provider starts as unavailable.
    /// </remarks>
    public void SimulateSessionLost()
    {
        lock (_lock)
            _isSessionLost = true;

        ReportSessionLost(new InvalidOperationException("The simulated session was lost."));
    }

    /// <summary>
    /// Makes the simulated session available again.
    /// </summary>
    /// <remarks>
    /// The provider connects with its next retry, see <see cref="RGBDeviceProviderOptions.SessionRetry"/>.
    /// </remarks>
    public void SimulateSessionRestored()
    {
        lock (_lock)
            _isSessionLost = false;
    }

    /// <summary>
    /// Lets the next writes to the specified device fail.
    /// </summary>
    /// <remarks>
    /// It also applies to a device that arrives later with this id.
    /// </remarks>
    /// <param name="id">The id of the device.</param>
    /// <param name="count">The number of writes that fail. 0 ends the failures.</param>
    /// <param name="result">The result of the failed writes.</param>
    /// <exception cref="ArgumentException"><paramref name="result"/> is <see cref="UpdateResult.Ok"/>.</exception>
    public void FailNextWrites(DeviceId id, int count, UpdateResult result = UpdateResult.Retry)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (result == UpdateResult.Ok) throw new ArgumentException("A failed write cannot be Ok.", nameof(result));

        GetState(id).FailNextWrites(count, result);
    }

    /// <summary>
    /// Gets the LEDs written to the specified device in the order they were written.
    /// </summary>
    /// <remarks>
    /// Failed writes are not recorded.
    /// </remarks>
    /// <param name="id">The id of the device.</param>
    /// <returns>The written LEDs. Empty if nothing was written or <see cref="DebugDeviceProviderOptions.RecordWrites"/> is off.</returns>
    public ImmutableArray<RecordedWrite> GetWrites(DeviceId id)
    {
        DebugDeviceState? state;
        lock (_lock)
            if (!_states.TryGetValue(id, out state))
                return [];

        return state.GetWrites();
    }

    /// <summary>
    /// Removes the recorded writes of all devices.
    /// </summary>
    /// <remarks>
    /// The next write has the number 1 again.
    /// </remarks>
    public void ClearWrites()
    {
        DebugDeviceState[] states;
        lock (_lock)
            states = [.. _states.Values];

        foreach (DebugDeviceState state in states)
            state.ClearWrites();
    }

    private DebugDeviceState GetState(DeviceId id)
    {
        lock (_lock)
        {
            if (!_states.TryGetValue(id, out DebugDeviceState? state))
            {
                state = new DebugDeviceState(Options.RecordWrites);
                _states.Add(id, state);
            }

            return state;
        }
    }

    /// <inheritdoc />
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
            if (_isSessionLost)
                throw new RGBDeviceException("The simulated session is lost.") { Kind = ProviderProblemKind.ServiceUnavailable };

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override ValueTask DisconnectSessionAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <inheritdoc />
    protected override IDeviceWatcher<DebugDeviceDescriptor> CreateWatcher()
    {
        ChannelWatcher<DebugDeviceDescriptor> watcher = new(_ => ValueTask.FromResult(GetPresent()));
        lock (_lock)
            _watcher = watcher;

        return watcher;
    }

    private ImmutableArray<DebugDeviceDescriptor> GetPresent()
    {
        lock (_lock)
            return [.. _present.Values];
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(DebugDeviceDescriptor descriptor)
        => new DebugRGBDevice(descriptor, GetDeviceName(descriptor), new DebugDeviceUpdateQueue(GetUpdateLoop(), GetState(descriptor.Id)));

    /// <inheritdoc />
    /// <remarks>
    /// The simulated hardware always works again, so a returning device is reused.
    /// Only another type or a keyboard with another physical or logical layout gets a new device so its device-info fits.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, DebugDeviceDescriptor descriptor)
        => (device.DeviceInfo.DeviceType == descriptor.DeviceType)
        && ((device.DeviceInfo is not IKeyboardDeviceInfo keyboard)
         || ((keyboard.Layout == descriptor.KeyboardLayout) && (keyboard.LogicalLayout == descriptor.LogicalLayout)));

    #endregion
}

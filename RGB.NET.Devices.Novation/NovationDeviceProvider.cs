// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.Novation.Native;

namespace RGB.NET.Devices.Novation;

/// <inheritdoc />
/// <summary>
/// Represents a device provider responsible for Novation devices.
/// </summary>
/// <remarks>
/// The devices are found by the names of the MIDI output ports, which are checked every <see cref="DeviceWatchOptions.PollInterval"/>.
/// A MIDI port can only be used by one application, so the ports are closed while the control is released.
/// </remarks>
public sealed class NovationDeviceProvider : RGBDeviceProvider<NovationDeviceProviderOptions, NovationDeviceDescriptor>
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly IMidiOutputPorts _ports;

    // the queues of all devices, so the ports of devices that aren't published yet are closed as well
    private readonly HashSet<MidiUpdateQueue> _queues = [];
    private bool _isControlReleased;

    /// <inheritdoc />
    public override bool SupportsControlHandoff => true;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="NovationDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update loops.</param>
    public NovationDeviceProvider(NovationDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : this(options, loggerFactory, new WinMMMidiOutputPorts())
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="NovationDeviceProvider"/> class using the specified MIDI ports.
    /// </summary>
    internal NovationDeviceProvider(NovationDeviceProviderOptions? options, ILoggerFactory? loggerFactory, IMidiOutputPorts ports)
        : base("Novation", options ?? new NovationDeviceProviderOptions(), loggerFactory)
    {
        this._ports = ports;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    /// <remarks>
    /// MIDI needs no session. The ports are opened with their devices.
    /// </remarks>
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        // a stop ends a released control, after a lost session it's released again before the devices are enumerated
        lock (_lock)
            _isControlReleased = false;

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override ValueTask DisconnectSessionAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <inheritdoc />
    /// <remarks>
    /// MIDI has no device events, so the ports are polled.
    /// </remarks>
    protected override IDeviceWatcher<NovationDeviceDescriptor> CreateWatcher()
        => new PollingWatcher<NovationDeviceDescriptor>(EnumerateAsync, Options.Watch.PollInterval, Options.TimeProvider);

    private ValueTask<ImmutableArray<NovationDeviceDescriptor>> EnumerateAsync(CancellationToken cancellationToken)
        => ValueTask.FromResult(NovationDeviceDescriptor.Describe(Name, _ports));

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(NovationDeviceDescriptor descriptor)
    {
        MidiUpdateQueue queue = descriptor.ColorCapabilities switch
        {
            NovationColorCapabilities.LimitedRG => new LimitedColorUpdateQueue(GetUpdateLoop(), _ports, descriptor.Id, OnQueueDisposed),
            NovationColorCapabilities.RGB => new RGBColorUpdateQueue(GetUpdateLoop(), _ports, descriptor.Id, OnQueueDisposed),
            _ => throw new RGBDeviceException($"The color capabilities {descriptor.ColorCapabilities} of the {descriptor.Model} aren't supported.")
        };

        NovationLaunchpadRGBDevice device = new(descriptor, GetDeviceName(descriptor), queue);

        lock (_lock)
        {
            if (!_isControlReleased)
                queue.Open(descriptor);

            _queues.Add(queue);
        }

        return device;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The port of the device is opened again, it can have another index and name by now.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, NovationDeviceDescriptor descriptor)
    {
        if ((device is not NovationLaunchpadRGBDevice launchpad) || (launchpad.DeviceInfo.NovationDevice != descriptor.NovationDevice)) return false;

        lock (_lock)
            if (!_isControlReleased)
                launchpad.DeviceQueue.Open(descriptor);

        return true;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The LEDs are turned off and the ports are closed, so another application can open them.
    /// </remarks>
    protected override ValueTask ReleaseControlCoreAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            _isControlReleased = true;

            foreach (MidiUpdateQueue queue in _queues)
                queue.Close();
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The ports are opened again. If one is still used by another application, all of them stay closed and the exception is thrown.
    /// Devices whose port is gone are disconnected with their next write.
    /// </remarks>
    protected override ValueTask ResumeControlCoreAsync(CancellationToken cancellationToken)
    {
        // the ports can have other indexes by now
        Dictionary<DeviceId, NovationDeviceDescriptor> present = NovationDeviceDescriptor.Describe(Name, _ports).ToDictionary(x => x.Id);

        lock (_lock)
        {
            try
            {
                foreach (MidiUpdateQueue queue in _queues)
                    if (present.TryGetValue(queue.DeviceId, out NovationDeviceDescriptor? descriptor))
                        queue.Open(descriptor);
            }
            catch
            {
                foreach (MidiUpdateQueue queue in _queues)
                    queue.Close();

                throw;
            }

            _isControlReleased = false;
        }

        return ValueTask.CompletedTask;
    }

    private void OnQueueDisposed(MidiUpdateQueue queue)
    {
        lock (_lock)
            _queues.Remove(queue);
    }

    #endregion
}

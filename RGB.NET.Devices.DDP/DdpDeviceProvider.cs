// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.Network;

namespace RGB.NET.Devices.DDP;

/// <inheritdoc />
/// <summary>
/// Represents a device-provider responsible for LED strips controlled through DDP, like WLED, ESPixelStick or FPP.
/// </summary>
/// <remarks>
/// The devices are configured in <see cref="DdpDeviceProviderOptions.DeviceDefinitions"/>. DDP has no answers, so a device is present as long as the host name of its receiver resolves.
/// Every device has its own update-loop and is sent as its own frame. If the control is released or the provider stops, the receivers keep the last colors or show their own effects after their timeout.
/// </remarks>
public sealed class DdpDeviceProvider : RGBDeviceProvider<DdpDeviceProviderOptions, DdpDeviceDescriptor>
{
    #region Constants

    // Receivers like WLED leave their realtime mode after 2.5 seconds without data
    private static readonly TimeSpan HEARTBEAT_INTERVAL = TimeSpan.FromSeconds(1);

    #endregion

    #region Properties & Fields

    private readonly ImmutableArray<DdpDeviceDescriptor> _descriptors;
    private readonly Dictionary<DeviceId, int> _loopGroups;

    private readonly HostProbe _probe;

    /// <inheritdoc />
    public override bool SupportsControlHandoff => true;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="DdpDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update-loops.</param>
    public DdpDeviceProvider(DdpDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : base("DDP", options ?? new DdpDeviceProviderOptions(), loggerFactory)
    {
        Dictionary<(string, int), DdpReceiver> receivers = [];
        ImmutableArray<DdpDeviceDescriptor>.Builder descriptors = ImmutableArray.CreateBuilder<DdpDeviceDescriptor>(Options.DeviceDefinitions.Count);
        foreach (DdpDeviceDefinition definition in Options.DeviceDefinitions)
        {
            (string, int) key = (definition.Hostname.ToLowerInvariant(), definition.Port);
            if (!receivers.TryGetValue(key, out DdpReceiver? receiver))
                receivers.Add(key, receiver = new DdpReceiver(definition.Hostname, definition.Port));

            descriptors.Add(new DdpDeviceDescriptor(Name, definition, receiver));
        }

        _descriptors = descriptors.MoveToImmutable();
        _loopGroups = _descriptors.Select((x, i) => (x.Id, i)).ToDictionary(x => x.Id, x => x.i);
        _probe = new HostProbe((ex, hostname) => Logger.ReceiverUnresolved(ex, Name, hostname));
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    /// <remarks>
    /// The host names are resolved by the watcher.
    /// </remarks>
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <inheritdoc />
    protected override ValueTask DisconnectSessionAsync(CancellationToken cancellationToken)
    {
        _probe.Reset();
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override IDeviceWatcher<DdpDeviceDescriptor> CreateWatcher()
        => new StaticWatcher<DdpDeviceDescriptor>(_descriptors, (x, token) => _probe.ProbeAsync(x.Receiver.Hostname, x.Receiver.Port, x.Receiver.SetEndPoint, token), Options.Watch.PollInterval, Options.TimeProvider);

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(DdpDeviceDescriptor descriptor)
    {
        // The devices do not depend on each other, so a slow receiver does not stall the others
        DeviceUpdateLoop loop = GetUpdateLoop(_loopGroups[descriptor.Id]);
        loop.HeartbeatInterval = HEARTBEAT_INTERVAL;

        return new DdpRGBDevice(descriptor, GetDeviceName(descriptor), new DdpUpdateQueue(loop, descriptor.Receiver, descriptor.LedCount, descriptor.Offset));
    }

    /// <inheritdoc />
    protected override bool TryRebind(RGBDevice device, DdpDeviceDescriptor descriptor) => device is DdpRGBDevice;

    #endregion
}

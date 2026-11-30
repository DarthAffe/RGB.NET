// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.DMX.E131;

namespace RGB.NET.Devices.DMX;

/// <inheritdoc />
/// <summary>
/// Represents a device provider responsible for DMX-devices controlled through E1.31 (sACN).
/// </summary>
/// <remarks>
/// The devices are configured in <see cref="DMXDeviceProviderOptions.DeviceDefinitions"/>. E1.31 has no answers, so a device is present as long as the host name of its receiver resolves.
/// The devices of a universe share its update loop and are sent as one packet. If the control is released or the provider stops, the receivers are told that the universes aren't sent anymore.
/// </remarks>
public sealed class DMXDeviceProvider : RGBDeviceProvider<DMXDeviceProviderOptions, E131DeviceDescriptor>
{
    #region Constants

    // shorter than the 2.5 seconds after which the receivers count the source as lost
    private static readonly TimeSpan HEARTBEAT_INTERVAL = TimeSpan.FromSeconds(1);

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly HostResolver _resolver;
    private readonly ImmutableArray<E131Universe> _universes;
    private readonly ImmutableArray<E131DeviceDescriptor> _descriptors;

    // the host names that are logged until they resolve again
    private readonly HashSet<string> _unresolved = new(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    public override bool SupportsControlHandoff => true;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="DMXDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update loops.</param>
    public DMXDeviceProvider(DMXDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : this(options, loggerFactory, null)
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="DMXDeviceProvider"/> class resolving host names through the specified function.
    /// </summary>
    internal DMXDeviceProvider(DMXDeviceProviderOptions? options, ILoggerFactory? loggerFactory, HostResolver? resolver)
        : base("DMX", options ?? new DMXDeviceProviderOptions(), loggerFactory)
    {
        this._resolver = resolver ?? ResolveAsync;

        Guid cid = Options.Cid ?? Guid.NewGuid();
        Dictionary<(string, int, int), E131Universe> universes = [];
        ImmutableArray<E131Universe>.Builder universeList = ImmutableArray.CreateBuilder<E131Universe>();
        ImmutableArray<E131DeviceDescriptor>.Builder descriptors = ImmutableArray.CreateBuilder<E131DeviceDescriptor>(Options.DeviceDefinitions.Count);
        foreach (E131DMXDeviceDefinition definition in Options.DeviceDefinitions)
        {
            (string, int, int) key = (definition.Hostname.ToLowerInvariant(), definition.Port, definition.Universe);
            if (!universes.TryGetValue(key, out E131Universe? universe))
            {
                universe = new E131Universe(universeList.Count, definition.Hostname, definition.Port, E131Packet.Create(cid, Options.SourceName, definition.Universe));
                universes.Add(key, universe);
                universeList.Add(universe);
            }

            descriptors.Add(new E131DeviceDescriptor(Name, definition, universe));
        }

        _universes = universeList.DrainToImmutable();
        _descriptors = descriptors.MoveToImmutable();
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
        foreach (E131Universe universe in _universes)
            universe.Disconnect();

        lock (_lock)
            _unresolved.Clear();

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override IDeviceWatcher<E131DeviceDescriptor> CreateWatcher()
        => new StaticWatcher<E131DeviceDescriptor>(_descriptors, ProbeAsync, Options.Watch.PollInterval, Options.TimeProvider);

    private async ValueTask<bool> ProbeAsync(E131DeviceDescriptor descriptor, CancellationToken cancellationToken)
    {
        E131Universe universe = descriptor.Target;
        try
        {
            if (!IPAddress.TryParse(universe.Hostname, out IPAddress? address))
                address = await _resolver(universe.Hostname, cancellationToken).ConfigureAwait(false);

            universe.SetEndPoint(new IPEndPoint(address, universe.Port));

            lock (_lock)
                _unresolved.Remove(universe.Hostname);

            return true;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            bool isNew;
            lock (_lock)
                isNew = _unresolved.Add(universe.Hostname);

            if (isNew)
                Logger.ReceiverUnresolved(ex, Name, universe.Hostname);

            return false;
        }
    }

    private static async ValueTask<IPAddress> ResolveAsync(string hostname, CancellationToken cancellationToken)
    {
        IPAddress[] addresses = await Dns.GetHostAddressesAsync(hostname, cancellationToken).ConfigureAwait(false);

        // most receivers only listen on IPv4
        return addresses.FirstOrDefault(x => x.AddressFamily == AddressFamily.InterNetwork)
            ?? addresses.FirstOrDefault()
            ?? throw new SocketException((int)SocketError.HostNotFound);
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(E131DeviceDescriptor descriptor)
    {
        // the devices of a universe share its packet, so they share a loop that sends it once per pass
        DeviceUpdateLoop loop = GetUpdateLoop(descriptor.Target.Index);
        loop.HeartbeatInterval = HEARTBEAT_INTERVAL;

        return new E131RGBDevice(descriptor, GetDeviceName(descriptor), new E131UpdateQueue(loop, descriptor.Target, descriptor.Leds));
    }

    /// <inheritdoc />
    protected override bool TryRebind(RGBDevice device, E131DeviceDescriptor descriptor) => device is E131RGBDevice;

    /// <inheritdoc />
    protected override UpdateResult OnUpdatePassCompleted(int group)
    {
        _universes[group].Send();
        return UpdateResult.Ok;
    }

    /// <inheritdoc />
    protected override ValueTask ReleaseControlCoreAsync(CancellationToken cancellationToken)
    {
        foreach (E131Universe universe in _universes)
            universe.Terminate();

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override ValueTask ResumeControlCoreAsync(CancellationToken cancellationToken)
    {
        foreach (E131Universe universe in _universes)
            universe.Resume();

        return ValueTask.CompletedTask;
    }

    #endregion
}

/// <summary>
/// Represents a function resolving a host name to the address the packets are sent to.
/// </summary>
/// <param name="hostname">The host name.</param>
/// <param name="cancellationToken">The token to cancel the operation.</param>
/// <returns>The address.</returns>
internal delegate ValueTask<IPAddress> HostResolver(string hostname, CancellationToken cancellationToken);

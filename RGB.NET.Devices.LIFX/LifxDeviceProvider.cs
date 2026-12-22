// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.LIFX;

/// <inheritdoc />
/// <summary>
/// Represents a device-provider responsible for LIFX-devices.
/// </summary>
/// <remarks>
/// The devices are configured in <see cref="LifxDeviceProviderOptions.DeviceDefinitions"/> or found by the search set in <see cref="LifxDeviceProviderOptions.Discovery"/>.
/// They are checked through the LIFX LAN protocol every <see cref="DeviceWatchOptions.PollInterval"/>. A device new to the provider is asked which zones it has, only switches are left out by their product.
/// Lights that are off are switched on and firmware effects are stopped when the provider takes control. The devices keep the last colors when the control is released or the provider stops.
/// </remarks>
public sealed class LifxDeviceProvider : RGBDeviceProvider<LifxDeviceProviderOptions, LifxDeviceDescriptor>
{
    #region Constants

    // The devices keep their colors, it repairs frames whose packets got lost
    private static readonly TimeSpan HEARTBEAT_INTERVAL = TimeSpan.FromSeconds(1);

    // The LAN protocol names no limit, about 20 messages per second and device are what is commonly advised
    private static readonly TimeSpan MIN_UPDATE_INTERVAL = TimeSpan.FromMilliseconds(50);

    // Older strips can need a message per zone. Long ones still get more messages than advised, but do not become too slow
    private static readonly TimeSpan MAX_LINEAR_UPDATE_INTERVAL = TimeSpan.FromMilliseconds(250);

    // The products with relays in the LIFX product registry (https://github.com/LIFX/products), they have no light
    private static readonly int[] SWITCH_PRODUCTS = [70, 71, 84, 89, 115, 116, 226];

    private static readonly LifxMessageType[] LABEL_ANSWERS = [LifxMessageType.StateLabel];
    private static readonly LifxMessageType[] VERSION_ANSWERS = [LifxMessageType.StateVersion];
    private static readonly LifxMessageType[] CHAIN_ANSWERS = [LifxMessageType.StateDeviceChain];
    private static readonly LifxMessageType[] EXTENDED_ZONES_ANSWERS = [LifxMessageType.StateExtendedColorZones];
    private static readonly LifxMessageType[] ZONES_ANSWERS = [LifxMessageType.StateZone, LifxMessageType.StateMultiZone];

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly ImmutableArray<(LifxDeviceDefinition Definition, string Host, int Port)> _definitions;
    private readonly IPEndPoint? _discoveryEndPoint;
    private readonly string _discoveryAddress;
    private readonly uint _source = (uint)Random.Shared.Next(2, int.MaxValue);

    // They outlive the devices, so a rebound device is sent to the current address
    private readonly Dictionary<DeviceId, LifxTarget> _targets = [];
    private readonly Dictionary<DeviceId, int> _loopGroups = [];

    // The zones are asked for once a device appears, a device that was missing is asked again
    private readonly Dictionary<LifxSerial, LifxZones> _zones = [];
    private readonly Dictionary<LifxSerial, IPEndPoint> _discovered = [];

    private readonly HashSet<string> _unreachable = new(StringComparer.Ordinal);
    private readonly HashSet<string> _duplicates = new(StringComparer.Ordinal);
    private bool _isDiscoveryFailing;

    private volatile LifxClient? _client;

    /// <inheritdoc />
    public override bool SupportsControlHandoff => true;

    /// <inheritdoc />
    protected override TimeSpan DefaultMinUpdateInterval => MIN_UPDATE_INTERVAL;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="LifxDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update-loops.</param>
    public LifxDeviceProvider(LifxDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : base("LIFX", options ?? new LifxDeviceProviderOptions(), loggerFactory)
    {
        _definitions = [.. Options.DeviceDefinitions.Select(x => LifxAddress.TryParse(x.Address, out string host, out int port) ? (x, host, port) : throw new ArgumentException($"Invalid device address '{x.Address}'."))];

        if (Options.Discovery.Enabled)
            _discoveryEndPoint = new IPEndPoint(IPAddress.Parse(Options.Discovery.Address), Options.Discovery.Port);

        _discoveryAddress = $"{Options.Discovery.Address}:{Options.Discovery.Port}";
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override async ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        LifxClient? previous = Interlocked.Exchange(ref _client, new LifxClient(_source));
        if (previous != null)
            await previous.DisposeAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override async ValueTask DisconnectSessionAsync(CancellationToken cancellationToken)
    {
        LifxClient? client = Interlocked.Exchange(ref _client, null);
        if (client != null)
            await client.DisposeAsync().ConfigureAwait(false);

        lock (_lock)
        {
            _zones.Clear();
            _discovered.Clear();
            _isDiscoveryFailing = false;
        }
    }

    /// <inheritdoc />
    protected override IDeviceWatcher<LifxDeviceDescriptor> CreateWatcher()
        // The addresses and zones are only known once a device answered, so the devices are asked in every poll
        => new PollingWatcher<LifxDeviceDescriptor>(EnumerateAsync, Options.Watch.PollInterval, Options.TimeProvider);

    private async ValueTask<ImmutableArray<LifxDeviceDescriptor>> EnumerateAsync(CancellationToken cancellationToken)
    {
        LifxClient client = _client ?? throw new InvalidOperationException("The provider is not connected.");

        // The search runs while the configured devices are asked
        Task<KeyValuePair<LifxSerial, IPEndPoint>[]> discovery = DiscoverAsync(client, cancellationToken);

        Task<LifxDeviceDescriptor?>[] probes = new Task<LifxDeviceDescriptor?>[_definitions.Length];
        for (int i = 0; i < probes.Length; i++)
            probes[i] = ProbeConfiguredAsync(client, _definitions[i].Definition, _definitions[i].Host, _definitions[i].Port, cancellationToken);

        LifxDeviceDescriptor?[] configured = await Task.WhenAll(probes).ConfigureAwait(false);
        KeyValuePair<LifxSerial, IPEndPoint>[] discovered = await discovery.ConfigureAwait(false);

        // The same device configured twice (e.g. by name and by IP) is only loaded once
        Dictionary<DeviceId, LifxDeviceDescriptor> present = [];
        List<LifxDeviceDescriptor> descriptors = new(configured.Length + discovered.Length);
        foreach (LifxDeviceDescriptor? descriptor in configured)
        {
            if (descriptor == null) continue;

            if (!present.TryAdd(descriptor.Id, descriptor))
            {
                ReportDuplicate(present[descriptor.Id], descriptor);
                continue;
            }

            descriptors.Add(descriptor);
        }

        // Devices that are configured keep their configuration
        List<Task<LifxDeviceDescriptor?>> discoveredProbes = [];
        foreach ((LifxSerial serial, IPEndPoint endPoint) in discovered)
            if (!present.ContainsKey(new DeviceId(Name, LifxDeviceDescriptor.GetHardwareKey(serial))))
                discoveredProbes.Add(ProbeDiscoveredAsync(client, serial, endPoint, cancellationToken));

        foreach (LifxDeviceDescriptor? descriptor in await Task.WhenAll(discoveredProbes).ConfigureAwait(false))
            if ((descriptor != null) && present.TryAdd(descriptor.Id, descriptor))
                descriptors.Add(descriptor);

        lock (_lock)
        {
            // A device that is missing is asked for its zones again once it is back
            HashSet<LifxSerial> answered = [.. descriptors.Select(x => x.Serial)];
            foreach (LifxSerial serial in _zones.Keys.ToArray())
                if (!answered.Contains(serial))
                    _zones.Remove(serial);

            foreach (LifxDeviceDescriptor descriptor in descriptors)
                if (_targets.TryGetValue(descriptor.Id, out LifxTarget? target))
                    target.Update(descriptor.EndPoint);
        }

        return [.. descriptors];
    }

    private async Task<LifxDeviceDescriptor?> ProbeConfiguredAsync(LifxClient client, LifxDeviceDefinition definition, string host, int port, CancellationToken cancellationToken)
    {
        try
        {
            IPEndPoint endPoint = await LifxAddress.ResolveAsync(host, port, cancellationToken).ConfigureAwait(false);

            // Asked for all devices, the answer tells the serial number of the one at the address
            LifxReply label = await client.RequestAsync(endPoint, LifxPacket.Create(LifxMessageType.GetLabel, 0, _source, default), default, LABEL_ANSWERS, Options.RequestTimeout, cancellationToken).ConfigureAwait(false)
                           ?? throw NoAnswer();
            if (label.Header.Type != LifxMessageType.StateLabel) throw new InvalidDataException("The device does not tell its label.");

            LifxDeviceDescriptor descriptor = await DescribeAsync(client, label.Header.Target, endPoint, definition.Address, definition, LifxMessages.ReadLabel(label.Payload), cancellationToken).ConfigureAwait(false);

            lock (_lock)
                _unreachable.Remove(definition.Address);

            return descriptor;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            ReportUnreachable(ex, definition.Address);
            return null;
        }
    }

    private async Task<LifxDeviceDescriptor?> ProbeDiscoveredAsync(LifxClient client, LifxSerial serial, IPEndPoint endPoint, CancellationToken cancellationToken)
    {
        string address = endPoint.Port == LifxPacket.DEFAULT_PORT ? endPoint.Address.ToString() : endPoint.ToString();
        try
        {
            LifxDeviceDescriptor descriptor = await DescribeAsync(client, serial, endPoint, address, null, null, cancellationToken).ConfigureAwait(false);

            lock (_lock)
                _unreachable.Remove(address);

            return descriptor;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // It is found again by the next search that it answers
            lock (_lock)
                _discovered.Remove(serial);

            ReportUnreachable(ex, address);
            return null;
        }
    }

    private async Task<LifxDeviceDescriptor> DescribeAsync(LifxClient client, LifxSerial serial, IPEndPoint endPoint, string address, LifxDeviceDefinition? definition, string? label,
                                                           CancellationToken cancellationToken)
    {
        Task<LifxReply?>? labelRequest = label == null
                                             ? client.RequestAsync(endPoint, LifxPacket.Create(LifxMessageType.GetLabel, 0, _source, serial), serial, LABEL_ANSWERS, Options.RequestTimeout, cancellationToken)
                                             : null;

        LifxZones? zones;
        lock (_lock)
            _zones.TryGetValue(serial, out zones);

        zones = zones == null
                    ? await ProbeZonesAsync(client, serial, endPoint, cancellationToken).ConfigureAwait(false)
                    : await RefreshZonesAsync(client, serial, endPoint, zones, cancellationToken).ConfigureAwait(false);

        if (labelRequest != null)
        {
            LifxReply reply = await labelRequest.ConfigureAwait(false) ?? throw NoAnswer();
            label = reply.Header.Type == LifxMessageType.StateLabel ? LifxMessages.ReadLabel(reply.Payload) : string.Empty;
        }

        lock (_lock)
            _zones[serial] = zones;

        return new LifxDeviceDescriptor(Name, address, definition, serial, label ?? string.Empty, zones, endPoint);
    }

    // A device answers the requests of the zones it has, the others are ignored or answered with StateUnhandled
    private async Task<LifxZones> ProbeZonesAsync(LifxClient client, LifxSerial serial, IPEndPoint endPoint, CancellationToken cancellationToken)
    {
        // Every device answers it
        LifxReply version = await Request(client, LifxMessageType.GetVersion, serial, endPoint, VERSION_ANSWERS, cancellationToken).ConfigureAwait(false) ?? throw NoAnswer();
        int productId = ((version.Header.Type == LifxMessageType.StateVersion) && LifxMessages.TryReadProductId(version.Payload, out int id)) ? id : 0;
        if (SWITCH_PRODUCTS.Contains(productId)) throw new NotSupportedException("The device is a switch, it has no light.");

        Task<LifxReply?> chain = Request(client, LifxMessageType.GetDeviceChain, serial, endPoint, CHAIN_ANSWERS, cancellationToken);
        Task<LifxReply?> extended = Request(client, LifxMessageType.GetExtendedColorZones, serial, endPoint, EXTENDED_ZONES_ANSWERS, cancellationToken);
        Task<LifxReply?> linear = client.RequestAsync(endPoint, LifxMessages.CreateGetColorZones(_source, serial, 0, 0), serial, ZONES_ANSWERS, Options.RequestTimeout, cancellationToken);

        await Task.WhenAll(chain, extended, linear).ConfigureAwait(false);

        LifxReply? chainReply = await chain.ConfigureAwait(false);
        if ((chainReply?.Header.Type == LifxMessageType.StateDeviceChain) && LifxMessages.TryReadDeviceChain(chainReply.Payload, out ImmutableArray<LifxTile> tiles))
            return new LifxZones(LifxZoneLayout.Matrix, tiles.Sum(x => x.ZoneCount), tiles, productId);

        LifxReply? extendedReply = await extended.ConfigureAwait(false);
        if ((extendedReply != null) && LifxMessages.TryReadZoneCount(extendedReply.Header.Type, extendedReply.Payload, out int extendedCount))
            return new LifxZones(LifxZoneLayout.ExtendedLinear, extendedCount, [], productId);

        LifxReply? linearReply = await linear.ConfigureAwait(false);
        if ((linearReply != null) && LifxMessages.TryReadZoneCount(linearReply.Header.Type, linearReply.Payload, out int linearCount))
            return new LifxZones(LifxZoneLayout.Linear, linearCount, [], productId);

        return new LifxZones(LifxZoneLayout.SingleZone, 1, [], productId);
    }

    // Strips can be extended and tiles added, a lost answer keeps the known zones
    private async Task<LifxZones> RefreshZonesAsync(LifxClient client, LifxSerial serial, IPEndPoint endPoint, LifxZones zones, CancellationToken cancellationToken)
    {
        switch (zones.Layout)
        {
            case LifxZoneLayout.Matrix:
                LifxReply? chain = await Request(client, LifxMessageType.GetDeviceChain, serial, endPoint, CHAIN_ANSWERS, cancellationToken).ConfigureAwait(false);
                return (chain?.Header.Type == LifxMessageType.StateDeviceChain) && LifxMessages.TryReadDeviceChain(chain.Payload, out ImmutableArray<LifxTile> tiles)
                           ? zones with { ZoneCount = tiles.Sum(x => x.ZoneCount), Tiles = tiles }
                           : zones;

            case LifxZoneLayout.ExtendedLinear:
                LifxReply? extended = await Request(client, LifxMessageType.GetExtendedColorZones, serial, endPoint, EXTENDED_ZONES_ANSWERS, cancellationToken).ConfigureAwait(false);
                return (extended != null) && LifxMessages.TryReadZoneCount(extended.Header.Type, extended.Payload, out int extendedCount) ? zones with { ZoneCount = extendedCount } : zones;

            case LifxZoneLayout.Linear:
                LifxReply? linear = await client.RequestAsync(endPoint, LifxMessages.CreateGetColorZones(_source, serial, 0, 0), serial, ZONES_ANSWERS, Options.RequestTimeout, cancellationToken).ConfigureAwait(false);
                return (linear != null) && LifxMessages.TryReadZoneCount(linear.Header.Type, linear.Payload, out int linearCount) ? zones with { ZoneCount = linearCount } : zones;

            default:
                return zones;
        }
    }

    private Task<LifxReply?> Request(LifxClient client, LifxMessageType type, LifxSerial serial, IPEndPoint endPoint, LifxMessageType[] answers, CancellationToken cancellationToken)
        => client.RequestAsync(endPoint, LifxPacket.Create(type, 0, _source, serial), serial, answers, Options.RequestTimeout, cancellationToken);

    private async Task<KeyValuePair<LifxSerial, IPEndPoint>[]> DiscoverAsync(LifxClient client, CancellationToken cancellationToken)
    {
        if (_discoveryEndPoint == null) return [];

        try
        {
            LifxReply[] answers = await client.CollectAsync(_discoveryEndPoint, LifxPacket.Create(LifxMessageType.GetService, 0, _source, default), LifxMessageType.StateService,
                                                            Options.RequestTimeout, cancellationToken).ConfigureAwait(false);

            lock (_lock)
            {
                foreach (LifxReply answer in answers)
                    if (LifxMessages.TryReadStateService(answer.Payload, out byte service, out int port) && (service == LifxMessages.SERVICE_UDP))
                        _discovered[answer.Header.Target] = new IPEndPoint(answer.RemoteEndPoint.Address, port);

                _isDiscoveryFailing = false;
                return [.. _discovered];
            }
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            bool isNew;
            KeyValuePair<LifxSerial, IPEndPoint>[] known;
            lock (_lock)
            {
                isNew = !_isDiscoveryFailing;
                _isDiscoveryFailing = true;
                known = [.. _discovered];
            }

            if (isNew)
                Logger.DiscoveryFailed(ex, Name, _discoveryAddress);

            return known;
        }
    }

    private TimeoutException NoAnswer() => new($"The device did not answer within {Options.RequestTimeout}.");

    private void ReportUnreachable(Exception exception, string address)
    {
        bool isNew;
        lock (_lock)
            isNew = _unreachable.Add(address);

        if (isNew)
            Logger.DeviceUnreachable(exception, Name, address);
    }

    private void ReportDuplicate(LifxDeviceDescriptor first, LifxDeviceDescriptor duplicate)
    {
        bool isNew;
        lock (_lock)
            isNew = _duplicates.Add(duplicate.Address);

        if (isNew)
            Logger.DuplicateDevice(Name, first.Id.ToString(), first.Address, duplicate.Address);
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(LifxDeviceDescriptor descriptor)
    {
        LifxTarget target;
        int group;
        lock (_lock)
        {
            if (_targets.TryGetValue(descriptor.Id, out LifxTarget? known))
            {
                known.Update(descriptor.EndPoint);
                target = known;
            }
            else
            {
                target = new LifxTarget(descriptor.EndPoint);
                _targets.Add(descriptor.Id, target);
            }

            if (!_loopGroups.TryGetValue(descriptor.Id, out group))
            {
                group = _loopGroups.Count;
                _loopGroups.Add(descriptor.Id, group);
            }
        }

        if (descriptor.ReportedZoneCount > descriptor.ZoneCount)
            Logger.TooManyZones(Name, descriptor.Address, descriptor.ReportedZoneCount, LifxDeviceDescriptor.MAX_ZONES);

        DeviceUpdateLoop loop = GetUpdateLoop(group);
        loop.HeartbeatInterval = HEARTBEAT_INTERVAL;
        loop.MinUpdateInterval = Options.MinUpdateInterval ?? GetMinUpdateInterval(descriptor);

        return new LifxRGBDevice(descriptor, GetDeviceName(descriptor), new LifxUpdateQueue(loop, target, descriptor, _source));
    }

    private static TimeSpan GetMinUpdateInterval(LifxDeviceDescriptor descriptor)
    {
        if (descriptor.ZoneLayout != LifxZoneLayout.Linear) return MIN_UPDATE_INTERVAL;

        TimeSpan interval = MIN_UPDATE_INTERVAL * descriptor.ZoneCount;
        return interval < MAX_LINEAR_UPDATE_INTERVAL ? interval : MAX_LINEAR_UPDATE_INTERVAL;
    }

    /// <inheritdoc />
    /// <remarks>
    /// A device that is renamed in the LIFX app, found at another configured address or driven with other zones gets a new device, so its device-info and queue fit.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, LifxDeviceDescriptor descriptor)
        => (device is LifxRGBDevice lifxDevice)
        && (lifxDevice.DeviceInfo.Manufacturer == descriptor.Manufacturer)
        && (lifxDevice.DeviceInfo.Model == descriptor.Model)
        && (lifxDevice.DeviceInfo.Address == descriptor.Address)
        && lifxDevice.Zones.IsDrivenLike(descriptor.Zones);

    /// <inheritdoc />
    protected override ValueTask ResumeControlCoreAsync(CancellationToken cancellationToken)
    {
        // Another application might have switched the lights off or started an effect
        lock (_lock)
            foreach (LifxTarget target in _targets.Values)
                target.RequestPreparation();

        return ValueTask.CompletedTask;
    }

    #endregion
}

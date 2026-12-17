// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.WLED;

/// <inheritdoc />
/// <summary>
/// Represents a device-provider responsible for WLED-devices.
/// </summary>
/// <remarks>
/// The devices are configured in <see cref="WledDeviceProviderOptions.DeviceDefinitions"/> and checked through the WLED-JSON-API every <see cref="DeviceWatchOptions.PollInterval"/>.
/// The colors are sent as DDP packets to UDP port 4048, which needs WLED 0.11.0 or newer.
/// If the control is released or the provider stops, WLED shows its own effects again after its realtime timeout, 2.5 seconds by default.
/// </remarks>
public sealed class WledDeviceProvider : RGBDeviceProvider<WledDeviceProviderOptions, WledDeviceDescriptor>
{
    #region Constants

    // Shorter than the realtime timeout of WLED, DDP has no timeout of its own
    private static readonly TimeSpan HEARTBEAT_INTERVAL = TimeSpan.FromSeconds(1);

    // The info of WLED is a few KiB, a host at the address that sends more is not one
    private const int MAX_RESPONSE_SIZE = 256 * 1024;

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly ImmutableArray<(WledDeviceDefinition Definition, Uri BaseAddress)> _definitions;

    // They outlive the devices, so a rebound device is sent to the current address
    private readonly Dictionary<DeviceId, WledTarget> _targets = [];
    private readonly Dictionary<DeviceId, int> _loopGroups = [];

    private readonly HashSet<string> _unreachable = new(StringComparer.Ordinal);
    private readonly HashSet<string> _outdated = new(StringComparer.Ordinal);
    private readonly HashSet<string> _duplicates = new(StringComparer.Ordinal);

    private volatile HttpClient? _client;

    /// <inheritdoc />
    public override bool SupportsControlHandoff => true;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="WledDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update-loops.</param>
    public WledDeviceProvider(WledDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : base("WLED", options ?? new WledDeviceProviderOptions(), loggerFactory)
    {
        _definitions = [.. Options.DeviceDefinitions.Select(x => WledAPI.TryGetBaseAddress(x.Address, out Uri baseAddress) ? (x, baseAddress) : throw new ArgumentException($"Invalid device address '{x.Address}'."))];
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        HttpClient client = new() { Timeout = Options.RequestTimeout, MaxResponseContentBufferSize = MAX_RESPONSE_SIZE };

        Interlocked.Exchange(ref _client, client)?.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override ValueTask DisconnectSessionAsync(CancellationToken cancellationToken)
    {
        Interlocked.Exchange(ref _client, null)?.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override IDeviceWatcher<WledDeviceDescriptor> CreateWatcher()
        // The id, the LEDs and the port are only known once a device answered, so the devices are probed in every poll
        => new PollingWatcher<WledDeviceDescriptor>(EnumerateAsync, Options.Watch.PollInterval, Options.TimeProvider);

    private async ValueTask<ImmutableArray<WledDeviceDescriptor>> EnumerateAsync(CancellationToken cancellationToken)
    {
        HttpClient client = _client ?? throw new InvalidOperationException("The provider is not connected.");

        Task<WledDeviceDescriptor?>[] probes = new Task<WledDeviceDescriptor?>[_definitions.Length];
        for (int i = 0; i < probes.Length; i++)
            probes[i] = ProbeAsync(client, _definitions[i].Definition, _definitions[i].BaseAddress, cancellationToken);

        WledDeviceDescriptor?[] found = await Task.WhenAll(probes).ConfigureAwait(false);

        // The same device configured twice (e.g. by name and by IP) is only loaded once
        Dictionary<DeviceId, WledDeviceDescriptor> present = [];
        ImmutableArray<WledDeviceDescriptor>.Builder descriptors = ImmutableArray.CreateBuilder<WledDeviceDescriptor>(found.Length);
        foreach (WledDeviceDescriptor? descriptor in found)
        {
            if (descriptor == null) continue;

            if (!present.TryAdd(descriptor.Id, descriptor))
            {
                ReportDuplicate(present[descriptor.Id], descriptor);
                continue;
            }

            descriptors.Add(descriptor);
        }

        lock (_lock)
            foreach (WledDeviceDescriptor descriptor in descriptors)
                if (_targets.TryGetValue(descriptor.Id, out WledTarget? target))
                    target.Update(descriptor.EndPoint);

        return descriptors.DrainToImmutable();
    }

    private async Task<WledDeviceDescriptor?> ProbeAsync(HttpClient client, WledDeviceDefinition definition, Uri baseAddress, CancellationToken cancellationToken)
    {
        try
        {
            WledInfo info = await WledAPI.GetInfoAsync(client, baseAddress, cancellationToken).ConfigureAwait(false);
            if (info.Leds.Count <= 0) throw new InvalidDataException("The device reported no LEDs.");

            if (!WledAPI.SupportsDdp(info.Version))
            {
                ReportOutdated(definition.Address, info.Version);
                return null;
            }

            IPAddress address = await ResolveAsync(baseAddress, cancellationToken).ConfigureAwait(false);
            WledDeviceDescriptor descriptor = new(Name, definition, info, new IPEndPoint(address, WledUpdateQueue.DDP_PORT));

            lock (_lock)
            {
                _unreachable.Remove(definition.Address);
                _outdated.Remove(definition.Address);
            }

            return descriptor;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            bool isNew;
            lock (_lock)
                isNew = _unreachable.Add(definition.Address);

            if (isNew)
                Logger.DeviceUnreachable(ex, Name, definition.Address);

            return null;
        }
    }

    private static async Task<IPAddress> ResolveAsync(Uri baseAddress, CancellationToken cancellationToken)
    {
        if (IPAddress.TryParse(baseAddress.DnsSafeHost, out IPAddress? address)) return address;

        // WLED is only reachable over IPv4
        IPAddress[] addresses = await Dns.GetHostAddressesAsync(baseAddress.DnsSafeHost, AddressFamily.InterNetwork, cancellationToken).ConfigureAwait(false);
        return addresses.Length > 0 ? addresses[0] : throw new SocketException((int)SocketError.HostNotFound);
    }

    private void ReportOutdated(string address, string version)
    {
        bool isNew;
        lock (_lock)
        {
            _unreachable.Remove(address);
            isNew = _outdated.Add(address);
        }

        if (isNew)
            Logger.DdpNotSupported(Name, address, version, WledAPI.DDP_VERSION.ToString());
    }

    private void ReportDuplicate(WledDeviceDescriptor first, WledDeviceDescriptor duplicate)
    {
        bool isNew;
        lock (_lock)
            isNew = _duplicates.Add(duplicate.Address);

        if (isNew)
            Logger.DuplicateDevice(Name, first.Id.ToString(), first.Address, duplicate.Address);
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(WledDeviceDescriptor descriptor)
    {
        WledTarget target;
        int group;
        lock (_lock)
        {
            if (_targets.TryGetValue(descriptor.Id, out WledTarget? known))
            {
                known.Update(descriptor.EndPoint);
                target = known;
            }
            else
            {
                target = new WledTarget(descriptor.EndPoint);
                _targets.Add(descriptor.Id, target);
            }

            if (!_loopGroups.TryGetValue(descriptor.Id, out group))
            {
                group = _loopGroups.Count;
                _loopGroups.Add(descriptor.Id, group);
            }
        }

        if (descriptor.ReportedLedCount > descriptor.LedCount)
            Logger.TooManyLeds(Name, descriptor.Address, descriptor.ReportedLedCount, WledDeviceDescriptor.MAX_LEDS);

        DeviceUpdateLoop loop = GetUpdateLoop(group);
        loop.HeartbeatInterval = HEARTBEAT_INTERVAL;

        return new WledRGBDevice(descriptor, GetDeviceName(descriptor), new WledUpdateQueue(loop, target, descriptor.LedCount));
    }

    /// <inheritdoc />
    /// <remarks>
    /// A device that is renamed in WLED, found at another configured address or whose 2D matrix changed gets a new device, so its device-info and LEDs fit.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, WledDeviceDescriptor descriptor)
        => (device is WledRGBDevice wledDevice)
        && (wledDevice.DeviceInfo.Manufacturer == descriptor.Manufacturer)
        && (wledDevice.DeviceInfo.Model == descriptor.Model)
        && (wledDevice.DeviceInfo.Address == descriptor.Address)
        && (wledDevice.DeviceInfo.MatrixWidth == descriptor.MatrixWidth)
        && (wledDevice.DeviceInfo.MatrixHeight == descriptor.MatrixHeight);

    #endregion
}

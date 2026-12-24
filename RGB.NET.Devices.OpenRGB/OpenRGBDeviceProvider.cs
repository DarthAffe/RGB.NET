// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.OpenRGB;

/// <inheritdoc />
/// <summary>
/// Represents a device-provider responsible for the devices of OpenRGB servers.
/// </summary>
/// <remarks>
/// The provider connects to every server of <see cref="OpenRGBDeviceProviderOptions.Servers"/> through the OpenRGB SDK protocol.
/// Changes of the device list of a server are picked up right away. A lost server only disconnects its own devices and is connected again on its own.
/// The session needs at least one connected server, it is lost once the last one is lost.
/// </remarks>
public sealed class OpenRGBDeviceProvider : RGBDeviceProvider<OpenRGBDeviceProviderOptions, OpenRGBDeviceDescriptor>
{
    #region Constants

    private const int MAX_INTERRUPTED_READS = 10;

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _enumerationLock = new(1, 1);

    private readonly ImmutableArray<OpenRGBServer> _servers;
    private readonly Dictionary<string, OpenRGBServer> _serversByKey = new(StringComparer.Ordinal);

    // They outlive the session, so rebound devices write to the controllers of the new one
    private readonly Dictionary<DeviceId, OpenRGBBinding> _bindings = [];

    private CancellationTokenSource? _sessionCts;
    private readonly List<Task> _reconnects = [];

    private volatile ChannelWatcher<OpenRGBDeviceDescriptor>? _watcher;
    private int _isRefreshRequested;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenRGBDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update-loops.</param>
    public OpenRGBDeviceProvider(OpenRGBDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : base(options?.Name ?? OpenRGBDeviceProviderOptions.DEFAULT_NAME, options ?? new OpenRGBDeviceProviderOptions(), loggerFactory)
    {
        _servers = [.. Options.GetServers().Select((definition, group) => new OpenRGBServer(definition, group))];
        foreach (OpenRGBServer server in _servers)
            _serversByKey.Add(server.Key, server);
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override async ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
            _sessionCts = new CancellationTokenSource();

        Task[] connects = [.. _servers.Select(x => ConnectServerAsync(x, cancellationToken))];
        await Task.WhenAll(connects).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        if (cancellationToken.IsCancellationRequested || ((connects.Length > 0) && connects.All(x => !x.IsCompletedSuccessfully)))
        {
            await DisconnectSessionAsync(CancellationToken.None).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            ExceptionDispatchInfo.Throw(connects[0].Exception!.InnerException!);
        }

        // The others are connected on their own
        for (int i = 0; i < connects.Length; i++)
            if (!connects[i].IsCompletedSuccessfully)
            {
                Logger.ServerConnectFailed(connects[i].Exception!.InnerException!, Name, _servers[i].Key);
                StartReconnect(_servers[i]);
            }
    }

    private async Task ConnectServerAsync(OpenRGBServer server, CancellationToken cancellationToken)
    {
        OpenRGBServerDefinition definition = server.Definition;
        OpenRGBClient client = await OpenRGBClient.ConnectAsync(definition.Host, definition.Port, Options.ClientName, Options.ConnectTimeout, Options.RequestTimeout, Options.TimeProvider,
                                                                x => OnDeviceListUpdated(server, x), (x, reason) => OnConnectionClosed(server, x, reason), cancellationToken).ConfigureAwait(false);

        await _enumerationLock.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            server.Reset();
            lock (_lock)
                server.Client = client;
        }
        finally
        {
            _enumerationLock.Release();
        }

        Logger.ServerConnected(Name, server.Key, definition.Host, definition.Port, client.ProtocolVersion);

        // A close before the client was set was not reported
        if (client.IsClosed)
            OnConnectionClosed(server, client, new IOException($"The connection to the OpenRGB server '{server.Key}' was closed right after it was opened."));
    }

    /// <inheritdoc />
    protected override async ValueTask DisconnectSessionAsync(CancellationToken cancellationToken)
    {
        CancellationTokenSource? session;
        Task[] reconnects;
        lock (_lock)
        {
            session = _sessionCts;
            _sessionCts = null;
            reconnects = [.. _reconnects];
            _reconnects.Clear();
        }

        _watcher = null;

        if (session != null)
        {
            await session.CancelAsync().ConfigureAwait(false);
            await Task.WhenAll(reconnects).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            session.Dispose();
        }

        foreach (OpenRGBServer server in _servers)
        {
            OpenRGBClient? client;
            lock (_lock)
            {
                client = server.Client;
                server.Client = null;
            }

            server.InvalidateIndices();
            server.Controllers = [];

            if (client != null)
                await client.DisposeAsync().ConfigureAwait(false);
        }
    }

    private void OnConnectionClosed(OpenRGBServer server, OpenRGBClient client, Exception reason)
    {
        bool isLast;
        lock (_lock)
        {
            if (server.Client != client) return;

            server.Client = null;
            isLast = _servers.All(x => x.Client == null);
        }

        server.InvalidateIndices();

        // Called on the reading task of the client, which the dispose waits for
        _ = Task.Run(() => client.DisposeAsync().AsTask());

        if (isLast)
        {
            ReportSessionLost(reason);
            return;
        }

        Logger.ServerLost(reason, Name, server.Key);
        StartReconnect(server);
        RequestRefresh();
    }

    private void StartReconnect(OpenRGBServer server)
    {
        if (!Options.SessionRetry.Enabled) return;

        lock (_lock)
        {
            if (_sessionCts == null) return;

            CancellationToken cancellationToken = _sessionCts.Token;
            _reconnects.RemoveAll(x => x.IsCompleted);
            _reconnects.Add(Task.Run(() => ReconnectAsync(server, cancellationToken), CancellationToken.None));
        }
    }

    private async Task ReconnectAsync(OpenRGBServer server, CancellationToken cancellationToken)
    {
        try
        {
            for (int attempt = 0;; attempt++)
            {
                TimeSpan delay = Options.SessionRetry.GetDelay(attempt);
                Logger.ServerRetryScheduled(Name, server.Key, delay);
                await Task.Delay(delay, Options.TimeProvider, cancellationToken).ConfigureAwait(false);

                try
                {
                    await ConnectServerAsync(server, cancellationToken).ConfigureAwait(false);
                    break;
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                {
                    Logger.ServerRetryFailed(ex, Name, server.Key);
                }
            }

            RequestRefresh();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }

    private void OnDeviceListUpdated(OpenRGBServer server, OpenRGBClient client)
    {
        if (client != server.Client) return;

        // The server addresses controllers by their index, they are unknown until the list is read again
        server.InvalidateIndices();
        RequestRefresh();
    }

    private void RequestRefresh()
    {
        // OpenRGB reports every single device it detects, one refresh covers all until it starts
        if (Interlocked.Exchange(ref _isRefreshRequested, 1) != 0) return;

        if (Options.Watch.Enabled)
            _watcher?.RequestSnapshot();
        else
            _ = Task.Run(RefreshAsync);
    }

    private async Task RefreshAsync()
    {
        try
        {
            await EnumerateAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (_servers.Any(x => x.Client != null))
                Logger.ControllerRefreshFailed(ex, Name);
        }
    }

    /// <inheritdoc />
    protected override IDeviceWatcher<OpenRGBDeviceDescriptor> CreateWatcher()
    {
        ChannelWatcher<OpenRGBDeviceDescriptor> watcher = new(EnumerateAsync);
        _watcher = watcher;
        return watcher;
    }

    private async ValueTask<ImmutableArray<OpenRGBDeviceDescriptor>> EnumerateAsync(CancellationToken cancellationToken)
    {
        await _enumerationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Interlocked.Exchange(ref _isRefreshRequested, 0);

            List<(OpenRGBServer Server, OpenRGBClient Client)> connected = [];
            foreach (OpenRGBServer server in _servers)
                if (server.Client is { } client)
                    connected.Add((server, client));

            if ((connected.Count == 0) && (_servers.Length > 0)) throw new IOException("No OpenRGB server is connected.");

            Task<OpenRGBDeviceDescriptor[]>[] reads = [.. connected.Select(x => EnumerateServerAsync(x.Server, x.Client, cancellationToken))];
            await ((Task)Task.WhenAll(reads)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            cancellationToken.ThrowIfCancellationRequested();

            if ((reads.Length > 0) && reads.All(x => !x.IsCompletedSuccessfully))
                ExceptionDispatchInfo.Throw(reads[0].Exception!.InnerException!);

            // A server that failed is connected again, its devices are missing until then
            ImmutableArray<OpenRGBDeviceDescriptor>.Builder descriptors = ImmutableArray.CreateBuilder<OpenRGBDeviceDescriptor>();
            for (int i = 0; i < reads.Length; i++)
            {
                if (reads[i].IsCompletedSuccessfully)
                    descriptors.AddRange(reads[i].Result);
                else
                    connected[i].Client.Abort(reads[i].Exception!.InnerException!);
            }

            ActivateDirectModeAgain(descriptors);

            return descriptors.DrainToImmutable();
        }
        finally
        {
            _enumerationLock.Release();
        }
    }

    // The list can change at any time, so it is read again until all replies belong to the same one
    private async Task<(byte[][] replies, int deviceListVersion)> ReadControllersAsync(OpenRGBServer server, OpenRGBClient client, CancellationToken cancellationToken)
    {
        bool hasTimedOut = false;
        for (int interrupted = 0;; interrupted++)
        {
            // A list that does not settle is read as it is, the change is picked up by the next refresh
            int deviceListVersion = client.DeviceListVersion;
            int? expectedVersion = interrupted < MAX_INTERRUPTED_READS ? deviceListVersion : null;

            try
            {
                if (await TryReadControllersAsync(client, expectedVersion, cancellationToken).ConfigureAwait(false) is { } replies)
                    return (replies, deviceListVersion);

                Logger.DeviceListChangedWhileRead(Name, server.Key);
            }
            catch (TimeoutException ex) when (!client.IsClosed)
            {
                // Controllers that are gone are not answered, the count tells whether the server still responds
                if (hasTimedOut)
                {
                    client.Abort(ex);
                    throw;
                }

                hasTimedOut = true;
                Logger.ControllerNotAnswered(ex, Name, server.Key);
            }
        }
    }

    private static async Task<byte[][]?> TryReadControllersAsync(OpenRGBClient client, int? deviceListVersion, CancellationToken cancellationToken)
    {
        byte[][] replies = new byte[await client.GetControllerCountAsync(cancellationToken).ConfigureAwait(false)][];
        for (int index = 0; index < replies.Length; index++)
        {
            if (await client.GetControllerDataAsync(index, deviceListVersion, cancellationToken).ConfigureAwait(false) is not { } reply) return null;
            replies[index] = reply;
        }

        return (deviceListVersion == null) || (deviceListVersion == client.DeviceListVersion) ? replies : null;
    }

    private async Task<OpenRGBDeviceDescriptor[]> EnumerateServerAsync(OpenRGBServer server, OpenRGBClient client, CancellationToken cancellationToken)
    {
        (byte[][] replies, int deviceListVersion) = await ReadControllersAsync(server, client, cancellationToken).ConfigureAwait(false);

        // A reply from a connection that was replaced in between does not describe the current server
        if (client != server.Client) throw new IOException($"The connection to the OpenRGB server '{server.Key}' was replaced while its devices were read.");

        Dictionary<string, OpenRGBController> previous = server.ControllersByKey;
        Dictionary<string, OpenRGBController> controllers = new(StringComparer.Ordinal);
        List<OpenRGBDeviceDescriptor> descriptors = [];
        HashSet<DeviceId> moved = [];

        for (int index = 0; index < replies.Length; index++)
        {
            if (TryDescribe(server, index, replies[index], client.ProtocolVersion, controllers) is not (string key, OpenRGBControllerData data, OpenRGBDeviceDescriptor[] described)) continue;

            OpenRGBController controller = previous.TryGetValue(key, out OpenRGBController? known) && known.Matches(data) ? known : new OpenRGBController(key, index, data);
            controller.Index = index;
            controller.UpdateReportedColors(data);
            controllers.Add(key, controller);

            foreach (OpenRGBDeviceDescriptor descriptor in described)
            {
                if (Bind(descriptor, controller))
                    moved.Add(descriptor.Id);

                descriptors.Add(descriptor);
            }
        }

        foreach (OpenRGBController controller in previous.Values)
            if (!controllers.TryGetValue(controller.Key, out OpenRGBController? current) || (current != controller))
                controller.Index = -1;

        server.ControllersByKey = controllers;
        server.Controllers = [.. controllers.Values];

        // Changed since it was read, the indices are unknown again
        if (deviceListVersion != client.DeviceListVersion)
            server.InvalidateIndices();

        // Devices writing to another controller or offset now have to send all their LEDs again
        if (moved.Count > 0)
            foreach (IRGBDevice device in Devices)
                if (moved.Contains(device.Id) && (device is OpenRGBDevice openRGBDevice))
                    openRGBDevice.RequestFlush();

        return [.. descriptors];
    }

    private (string key, OpenRGBControllerData data, OpenRGBDeviceDescriptor[] described)? TryDescribe(OpenRGBServer server, int index, byte[] reply, uint protocolVersion,
                                                                                                         Dictionary<string, OpenRGBController> controllers)
    {
        try
        {
            OpenRGBControllerData data = OpenRGBControllerData.Parse(reply, protocolVersion);
            if (!Options.IncludeDevicesWithoutDirectMode && (OpenRGBController.FindDirectMode(data) < 0))
            {
                server.FailedControllers.Remove(index);
                return null;
            }

            // Controllers sharing a location and serial are told apart by their order
            string baseKey = OpenRGBDeviceDescriptor.GetControllerKey(data);
            string key = baseKey;
            for (int i = 2; controllers.ContainsKey(key); i++)
                key = $"{baseKey}#{i}";

            string name = data.Name.Trim();
            string location = data.Location.Trim();
            string serial = data.Serial.Trim();
            if ((name + location + serial).Any(char.IsControl) && server.GarbledControllers.Add(key))
                Logger.ControllerGarbled(Name, server.Key, index, EscapeControlCharacters(name), EscapeControlCharacters(location), EscapeControlCharacters(serial));

            OpenRGBDeviceDescriptor[] described = [.. OpenRGBDeviceDescriptor.Describe(Name, server.Key, key, data, Options.PerZoneDeviceTypes)];
            server.FailedControllers.Remove(index);
            return described.Length > 0 ? (key, data, described) : null;
        }
        // A single broken controller does not take down the others
        catch (Exception ex)
        {
            if (server.FailedControllers.Add(index))
                Logger.ControllerReadFailed(ex, Name, server.Key, index);

            return null;
        }
    }

    private static string EscapeControlCharacters(string value) => string.Concat(value.Select(x => char.IsControl(x) ? $"\\u{(int)x:X4}" : x.ToString()));

    // Devices can lose their mode without the server noticing, like after a wake or when the server detects its devices again
    private void ActivateDirectModeAgain(ImmutableArray<OpenRGBDeviceDescriptor>.Builder descriptors)
    {
        HashSet<DeviceId> found = [.. descriptors.Select(x => x.Id)];
        HashSet<OpenRGBController> activated = [];
        foreach (IRGBDevice device in Devices)
        {
            if ((device is not OpenRGBDevice openRGBDevice) || (device.ConnectionState != DeviceConnectionState.Connected) || !found.Contains(device.Id)) continue;

            OpenRGBController controller = GetBinding(device.Id).Current.Controller;
            if (activated.Add(controller) && (_serversByKey[openRGBDevice.DeviceInfo.ServerKey].Client is { } client))
            {
                try { controller.ActivateDirectMode(client, true); }
                catch (IOException) { /* the client reports the lost connection */ }
            }

            openRGBDevice.RequestFlush();
        }
    }

    private bool Bind(OpenRGBDeviceDescriptor descriptor, OpenRGBController controller)
    {
        lock (_lock)
        {
            if (_bindings.TryGetValue(descriptor.Id, out OpenRGBBinding? binding))
                return binding.Update(controller, descriptor.LedOffset);

            _bindings.Add(descriptor.Id, new OpenRGBBinding(controller, descriptor.LedOffset));
            return false;
        }
    }

    private OpenRGBBinding GetBinding(DeviceId id)
    {
        lock (_lock)
            return _bindings[id];
    }

    private OpenRGBClient GetClient(OpenRGBDeviceDescriptor descriptor)
        => _serversByKey[descriptor.ServerKey].Client ?? throw new InvalidOperationException($"The OpenRGB server '{descriptor.ServerKey}' is not connected.");

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(OpenRGBDeviceDescriptor descriptor)
    {
        OpenRGBClient client = GetClient(descriptor);
        OpenRGBBinding binding = GetBinding(descriptor.Id);

        binding.Current.Controller.ActivateDirectMode(client);

        if (descriptor.SkippedLedCount > 0)
            Logger.LedsSkipped(descriptor.Id, descriptor.SkippedLedCount);

        DeviceUpdateLoop loop = GetUpdateLoop(_serversByKey[descriptor.ServerKey].Group);
        loop.HeartbeatInterval = Options.HeartbeatInterval;

        return new OpenRGBDevice(descriptor, GetDeviceName(descriptor), new OpenRGBUpdateQueue(loop, binding));
    }

    /// <inheritdoc />
    /// <remarks>
    /// The device is only rebound if it is the same model, otherwise it gets a new device so its device-info fits.
    /// Other LEDs or LED indices give another <see cref="DeviceDescriptor.LedSignature"/>, so such a device is replaced before.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, OpenRGBDeviceDescriptor descriptor)
    {
        if ((device is not OpenRGBDevice openRGBDevice)
         || (openRGBDevice.DeviceInfo.Model != descriptor.Model))
            return false;

        // A restarted server or device starts with the modes it saved
        GetBinding(descriptor.Id).Current.Controller.ActivateDirectMode(GetClient(descriptor), true);

        return true;
    }

    /// <inheritdoc />
    protected override UpdateResult OnUpdatePassCompleted(int group)
    {
        if ((uint)group >= (uint)_servers.Length) return UpdateResult.Ok;

        OpenRGBServer server = _servers[group];
        OpenRGBClient? client = server.Client;
        if (client == null) return UpdateResult.Ok;

        // A failed write closes the connection, which reports the lost server
        foreach (OpenRGBController controller in server.Controllers)
            controller.Flush(client);

        return UpdateResult.Ok;
    }

    #endregion
}

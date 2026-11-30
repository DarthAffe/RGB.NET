// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.OpenRGB;

/// <inheritdoc />
/// <summary>
/// Represents a device provider responsible for the devices of an OpenRGB server.
/// </summary>
/// <remarks>
/// The provider connects to one server through the OpenRGB SDK protocol, use a provider per server for several.
/// Changes of the device list of the server are picked up right away, a lost connection is connected again.
/// </remarks>
public sealed class OpenRGBDeviceProvider : RGBDeviceProvider<OpenRGBDeviceProviderOptions, OpenRGBDeviceDescriptor>
{
    #region Properties & Fields

    private readonly OpenRGBConnector _connector;
    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _enumerationLock = new(1, 1);

    // they outlive the session, so rebound devices write to the controllers of the new one
    private readonly Dictionary<DeviceId, OpenRGBBinding> _bindings = [];

    // only used under the enumeration lock
    private readonly HashSet<int> _failedControllers = [];
    private Dictionary<string, OpenRGBController> _controllersByKey = new(StringComparer.Ordinal);

    private volatile OpenRGBClient? _client;
    private volatile OpenRGBController[] _controllers = [];
    private volatile ChannelWatcher<OpenRGBDeviceDescriptor>? _watcher;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenRGBDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update loops.</param>
    public OpenRGBDeviceProvider(OpenRGBDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : this(options, loggerFactory, null)
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenRGBDeviceProvider"/> class connecting through the specified connector.
    /// </summary>
    internal OpenRGBDeviceProvider(OpenRGBDeviceProviderOptions? options, ILoggerFactory? loggerFactory, OpenRGBConnector? connector)
        : base(options?.Name ?? OpenRGBDeviceProviderOptions.DEFAULT_NAME, options ?? new OpenRGBDeviceProviderOptions(), loggerFactory)
    {
        _connector = connector ?? ((host, port, cancellationToken) => OpenRGBClient.ConnectTcpAsync(host, port, Options.RequestTimeout, cancellationToken));
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override async ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        OpenRGBClient client = await OpenRGBClient.ConnectAsync(_connector, Options.Host, Options.Port, Options.ClientName, Options.ConnectTimeout, Options.RequestTimeout, Options.TimeProvider,
                                                                OnDeviceListUpdated, OnConnectionClosed, cancellationToken).ConfigureAwait(false);

        await _enumerationLock.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            _controllersByKey = new Dictionary<string, OpenRGBController>(StringComparer.Ordinal);
            _controllers = [];
            _failedControllers.Clear();
            _client = client;
        }
        finally
        {
            _enumerationLock.Release();
        }

        Logger.ServerConnected(Name, Options.Host, Options.Port, client.ProtocolVersion);
    }

    /// <inheritdoc />
    protected override async ValueTask DisconnectSessionAsync(CancellationToken cancellationToken)
    {
        OpenRGBClient? client = _client;
        _client = null;
        _watcher = null;

        foreach (OpenRGBController controller in _controllers)
            controller.Index = -1;
        _controllers = [];

        if (client != null)
            await client.DisposeAsync().ConfigureAwait(false);
    }

    private void OnConnectionClosed(OpenRGBClient client, Exception reason)
    {
        if (client == _client)
            ReportSessionLost(reason);
    }

    private void OnDeviceListUpdated(OpenRGBClient client)
    {
        if (client != _client) return;

        // the server addresses controllers by their index in the list, they are unknown until it's read again
        foreach (OpenRGBController controller in _controllers)
            controller.Index = -1;

        if (Options.Watch.Enabled)
            _watcher?.RequestSnapshot();
        else
            _ = Task.Run(() => RefreshAsync(client));
    }

    // without watching the devices stay the same, but their indices still have to follow the server
    private async Task RefreshAsync(OpenRGBClient client)
    {
        try
        {
            await EnumerateAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (client == _client)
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
            OpenRGBClient client = _client ?? throw new InvalidOperationException("The OpenRGB server isn't connected.");

            Dictionary<string, OpenRGBController> previous = _controllersByKey;
            Dictionary<string, OpenRGBController> controllers = new(StringComparer.Ordinal);
            ImmutableArray<OpenRGBDeviceDescriptor>.Builder descriptors = ImmutableArray.CreateBuilder<OpenRGBDeviceDescriptor>();
            HashSet<DeviceId> moved = [];

            int count = await client.GetControllerCountAsync(cancellationToken).ConfigureAwait(false);
            for (int index = 0; index < count; index++)
            {
                byte[] reply = await client.GetControllerDataAsync(index, cancellationToken).ConfigureAwait(false);
                if (TryDescribe(index, reply, client.ProtocolVersion, controllers) is not (string key, OpenRGBControllerData data, OpenRGBDeviceDescriptor[] described)) continue;

                OpenRGBController controller = previous.TryGetValue(key, out OpenRGBController? known) && known.Matches(data) ? known : new OpenRGBController(key, index, data);
                controller.Index = index;
                controllers.Add(key, controller);

                foreach (OpenRGBDeviceDescriptor descriptor in described)
                {
                    if (Bind(descriptor, controller))
                        moved.Add(descriptor.Id);

                    descriptors.Add(descriptor);
                }
            }

            // a reply from a connection that was replaced in between doesn't describe the current server
            if (client != _client) throw new IOException("The connection to the OpenRGB server was replaced while its devices were read.");

            foreach (OpenRGBController controller in previous.Values)
                if (!controllers.TryGetValue(controller.Key, out OpenRGBController? current) || (current != controller))
                    controller.Index = -1;

            _controllersByKey = controllers;
            _controllers = [.. controllers.Values];

            // devices that write to another controller or offset now have to send all their LEDs again
            if (moved.Count > 0)
                foreach (IRGBDevice device in Devices)
                    if (moved.Contains(device.Id) && (device is OpenRGBDevice openRGBDevice))
                        openRGBDevice.RequestFlush();

            return descriptors.DrainToImmutable();
        }
        finally
        {
            _enumerationLock.Release();
        }
    }

    private (string key, OpenRGBControllerData data, OpenRGBDeviceDescriptor[] described)? TryDescribe(int index, byte[] reply, uint protocolVersion, Dictionary<string, OpenRGBController> controllers)
    {
        try
        {
            OpenRGBControllerData data = OpenRGBControllerData.Parse(reply, protocolVersion);
            _failedControllers.Remove(index);

            if (!Options.IncludeDevicesWithoutDirectMode && (OpenRGBController.FindDirectMode(data) < 0)) return null;

            // controllers sharing a location and serial are told apart by their order
            string baseKey = OpenRGBDeviceDescriptor.GetControllerKey(data);
            string key = baseKey;
            for (int i = 2; controllers.ContainsKey(key); i++)
                key = $"{baseKey}#{i}";

            OpenRGBDeviceDescriptor[] described = [.. OpenRGBDeviceDescriptor.Describe(Name, key, data, Options.PerZoneDeviceTypes)];
            return described.Length > 0 ? (key, data, described) : null;
        }
        catch (InvalidDataException ex)
        {
            if (_failedControllers.Add(index))
                Logger.ControllerReadFailed(ex, Name, index);

            return null;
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

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(OpenRGBDeviceDescriptor descriptor)
    {
        OpenRGBClient client = _client ?? throw new InvalidOperationException("The OpenRGB server isn't connected.");
        OpenRGBBinding binding = GetBinding(descriptor.Id);

        binding.Current.Controller.ActivateDirectMode(client);

        // all devices are sent through the same connection, so they share the loop
        return new OpenRGBDevice(descriptor, GetDeviceName(descriptor), new OpenRGBUpdateQueue(GetUpdateLoop(), binding));
    }

    /// <inheritdoc />
    /// <remarks>
    /// The device is only rebound if it's the same model with the same LEDs, otherwise it gets a new device so its device-info fits.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, OpenRGBDeviceDescriptor descriptor)
    {
        if ((device is not OpenRGBDevice openRGBDevice)
         || (openRGBDevice.DeviceInfo.Model != descriptor.Model)
         || !openRGBDevice.HasSameLeds(descriptor))
            return false;

        // a restarted server starts with the modes it saved
        OpenRGBClient client = _client ?? throw new InvalidOperationException("The OpenRGB server isn't connected.");
        GetBinding(descriptor.Id).Current.Controller.ActivateDirectMode(client);

        return true;
    }

    /// <inheritdoc />
    protected override UpdateResult OnUpdatePassCompleted(int group)
    {
        OpenRGBClient? client = _client;
        if (client == null) return UpdateResult.Ok;

        // a failed write closes the connection, which reports the session as lost
        foreach (OpenRGBController controller in _controllers)
            controller.Flush(client);

        return UpdateResult.Ok;
    }

    #endregion
}

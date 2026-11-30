// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.SteelSeries.API;
using RGB.NET.HID;

namespace RGB.NET.Devices.SteelSeries;

/// <inheritdoc />
/// <summary>
/// Represents a device provider responsible for SteelSeries-devices.
/// </summary>
/// <remarks>
/// The devices are driven through the GameSense API of SteelSeries GG and found through their HID-definitions, see <see cref="SteelSeriesDeviceProviderOptions.DeviceDefinitions"/>.
/// The API drives every device of a device type at once, so only the first device of each <see cref="SteelSeriesDeviceType"/> is loaded.
/// </remarks>
public sealed class SteelSeriesDeviceProvider : RGBDeviceProvider<SteelSeriesDeviceProviderOptions, SteelSeriesDeviceDescriptor>
{
    #region Constants

    // SteelSeries GG falls back to its own lighting after 15 seconds without an event
    private static readonly TimeSpan HEARTBEAT_INTERVAL = TimeSpan.FromSeconds(5);

    #endregion

    #region Properties & Fields

    private readonly SteelSeriesSDK _sdk;
    private readonly IHidDeviceList _deviceList;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="SteelSeriesDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update loops.</param>
    public SteelSeriesDeviceProvider(SteelSeriesDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : this(options, loggerFactory, null, LocalHidDeviceList.Instance)
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="SteelSeriesDeviceProvider"/> class sending its requests through the specified handler and finding its devices in the specified device list.
    /// </summary>
    internal SteelSeriesDeviceProvider(SteelSeriesDeviceProviderOptions? options, ILoggerFactory? loggerFactory, HttpMessageHandler? handler, IHidDeviceList? deviceList = null)
        : base("SteelSeries", options ?? new SteelSeriesDeviceProviderOptions(), loggerFactory)
    {
        _sdk = new SteelSeriesSDK(Options.RequestTimeout, handler);
        _deviceList = deviceList ?? LocalHidDeviceList.Instance;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
        => _sdk.ConnectAsync(Options.CorePropsPath ?? SteelSeriesSDK.GetDefaultCorePropsPath(), cancellationToken);

    /// <inheritdoc />
    protected override ValueTask DisconnectSessionAsync(CancellationToken cancellationToken) => _sdk.DisconnectAsync(cancellationToken);

    /// <inheritdoc />
    protected override IDeviceWatcher<SteelSeriesDeviceDescriptor> CreateWatcher()
        // every device of a device type gets the same id, the watcher only reports the first of them
        => new HidDeviceWatcher<SteelSeriesDeviceDescriptor, SteelSeriesDeviceData>(_deviceList, Options.DeviceDefinitions, (_, definition) => [new SteelSeriesDeviceDescriptor(Name, definition)],
                                                                                    timeProvider: Options.TimeProvider, logger: Logger);

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(SteelSeriesDeviceDescriptor descriptor)
    {
        // the requests go to the same local service, so all queues share the loop
        DeviceUpdateLoop loop = GetUpdateLoop();
        loop.HeartbeatInterval = HEARTBEAT_INTERVAL;

        return new SteelSeriesRGBDevice(descriptor, GetDeviceName(descriptor), new SteelSeriesUpdateQueue(loop, _sdk, descriptor.SteelSeriesDeviceType));
    }

    /// <inheritdoc />
    /// <remarks>
    /// Another model of the same device type gets a new device, so its name and device-info fit.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, SteelSeriesDeviceDescriptor descriptor) => device.DeviceInfo.Model == descriptor.Model;

    #endregion
}

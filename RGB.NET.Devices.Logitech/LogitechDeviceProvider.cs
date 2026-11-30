// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using HidSharp;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.Logitech.HID;
using RGB.NET.Devices.Logitech.Native;
using RGB.NET.HID;

namespace RGB.NET.Devices.Logitech;

/// <inheritdoc />
/// <summary>
/// Represents a device provider responsible for logitech devices.
/// </summary>
/// <remarks>
/// The devices are found through their HID-definitions, see <see cref="LogitechDeviceProviderOptions.DeviceDefinitions"/>.
/// Wireless devices are found by asking their Lightspeed receiver, see <see cref="LogitechDeviceProviderOptions.WirelessDeviceDefinitions"/>.
/// The receiver is asked once while it's plugged in, a wireless device that's switched on later is found after the receiver is plugged in again or the provider is restarted.
/// The SDK drives every device of a kind at once, so only the first per-key device, the first single-color device and the first zone device of each type is loaded.
/// </remarks>
public sealed class LogitechDeviceProvider : NativeSdkDeviceProvider<LogitechDeviceProviderOptions, LogitechDeviceDescriptor>
{
    #region Constants

    private static readonly NativeLibraryCandidates LIBRARY_CANDIDATES = new NativeLibraryCandidates()
                                                                         .With(OSPlatform.Windows, Architecture.X64, "x64/LogitechLedEnginesWrapper.dll")
                                                                         .With(OSPlatform.Windows, Architecture.X86, "x86/LogitechLedEnginesWrapper.dll");

    #endregion

    #region Properties & Fields

    private readonly IHidDeviceList _deviceList;
    private volatile _LogitechGSDK? _sdk;

    /// <inheritdoc />
    protected override NativeLibraryCandidates LibraryCandidates => LIBRARY_CANDIDATES;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="LogitechDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update loops.</param>
    public LogitechDeviceProvider(LogitechDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : this(options, loggerFactory, LocalHidDeviceList.Instance)
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="LogitechDeviceProvider"/> class finding its devices in the specified device list.
    /// </summary>
    internal LogitechDeviceProvider(LogitechDeviceProviderOptions? options, ILoggerFactory? loggerFactory, IHidDeviceList deviceList)
        : base("Logitech", options ?? new LogitechDeviceProviderOptions(), loggerFactory)
    {
        this._deviceList = deviceList;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        // the functions stay valid as long as the library is loaded, so devices rebound after a lost session keep using theirs
        _LogitechGSDK? sdk = _sdk;
        if (sdk?.Library != Library)
            sdk = new _LogitechGSDK(Library);

        if (!sdk.Init()) throw new RGBDeviceException("The Logitech SDK couldn't be initialized. G HUB or LGS needs to be running.");
        sdk.SaveCurrentLighting();

        _sdk = sdk;
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override ValueTask DisconnectSessionAsync(CancellationToken cancellationToken)
    {
        _LogitechGSDK? sdk = _sdk;
        if (sdk != null)
        {
            sdk.RestoreLighting();
            sdk.Shutdown();
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override IDeviceWatcher<LogitechDeviceDescriptor> CreateWatcher() => CreateHidWatcher();

    /// <summary>
    /// Creates the watcher of the HID-devices. It doesn't need the SDK.
    /// </summary>
    internal HidDeviceWatcher<LogitechDeviceDescriptor, LogitechDeviceData> CreateHidWatcher()
    {
        // receivers that aren't defined as a device only report their wireless devices
        IEnumerable<HidDeviceDefinition<LogitechDeviceData>> receivers = Options.ReceiverProductIds
                                                                                .Where(productId => !Options.DeviceDefinitions.TryGet(LogitechDeviceDefinitions.VENDOR_ID, productId, out _))
                                                                                .Select(productId => new HidDeviceDefinition<LogitechDeviceData>(LogitechDeviceDefinitions.VENDOR_ID, productId, RGBDeviceType.Unknown,
                                                                                                                                                  "Lightspeed Receiver", LogitechReceiverData.Instance));

        return new HidDeviceWatcher<LogitechDeviceDescriptor, LogitechDeviceData>(_deviceList, Options.DeviceDefinitions.With(receivers), Describe, timeProvider: Options.TimeProvider, logger: Logger);
    }

    private IEnumerable<LogitechDeviceDescriptor> Describe(HidDevice device, HidDeviceDefinition<LogitechDeviceData> definition)
    {
        // every device of a kind gets the same id, the watcher only reports the first of them
        if (definition.ProviderData is not LogitechReceiverData)
            yield return new LogitechDeviceDescriptor(Name, definition);

        if ((device.VendorID != LogitechDeviceDefinitions.VENDOR_ID) || !Options.ReceiverProductIds.Contains(device.ProductID) || !LightspeedReceiver.IsControlInterface(device))
            yield break;

        foreach (int productId in LightspeedReceiver.GetWirelessProductIds(device))
            if (Options.WirelessDeviceDefinitions.TryGet(LogitechDeviceDefinitions.VENDOR_ID, productId, out HidDeviceDefinition<LogitechDeviceData>? wireless))
                yield return new LogitechDeviceDescriptor(Name, wireless);
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(LogitechDeviceDescriptor descriptor)
    {
        _LogitechGSDK sdk = _sdk ?? throw new InvalidOperationException("The Logitech SDK isn't initialized.");
        string deviceName = GetDeviceName(descriptor);

        // the SDK has one target device for all calls, so all queues share the loop
        DeviceUpdateLoop loop = GetUpdateLoop();

        return descriptor.Data switch
        {
            LogitechPerKeyData perKey => new LogitechPerKeyRGBDevice(descriptor, perKey, deviceName, new LogitechPerKeyUpdateQueue(loop, sdk)),
            LogitechZoneData zone => new LogitechZoneRGBDevice(descriptor, zone, deviceName, new LogitechZoneUpdateQueue(loop, sdk, zone.ZoneType)),
            LogitechPerDeviceData perDevice => new LogitechPerDeviceRGBDevice(descriptor, perDevice, deviceName, new LogitechPerDeviceUpdateQueue(loop, sdk)),
            _ => throw new RGBDeviceException($"The Logitech SDK can't drive devices with '{descriptor.Data.GetType().Name}'.")
        };
    }

    /// <inheritdoc />
    /// <remarks>
    /// Another model of the same kind gets a new device, so its name and device-info fit.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, LogitechDeviceDescriptor descriptor) => device.DeviceInfo.Model == descriptor.Model;

    #endregion
}

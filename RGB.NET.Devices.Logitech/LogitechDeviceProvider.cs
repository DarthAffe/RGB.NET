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
/// Represents a device-provider responsible for logitech devices.
/// </summary>
/// <remarks>
/// The devices are found through their HID-definitions, see <see cref="LogitechDeviceProviderOptions.DeviceDefinitions"/>.
/// Wireless devices are found by asking their Lightspeed receiver, see <see cref="LogitechDeviceProviderOptions.WirelessDeviceDefinitions"/>.
/// The receiver is asked once while it is plugged in, a wireless device that is switched on later is found after the receiver is plugged in again or the provider is restarted.
/// The SDK drives every device of a kind at once, so only the first per-key device, the first single-color device and the first zone device of each type is loaded.
/// </remarks>
public sealed class LogitechDeviceProvider : NativeSdkDeviceProvider<LogitechDeviceProviderOptions, LogitechDeviceDescriptor>
{
    #region Constants

    // The SDK does not tell about a closed G HUB, a heartbeat notices it while the colors do not change
    private static readonly TimeSpan HEARTBEAT_INTERVAL = TimeSpan.FromSeconds(5);

    private static readonly NativeLibraryCandidates LIBRARY_CANDIDATES = new NativeLibraryCandidates()
                                                                         .With(OSPlatform.Windows, Architecture.X64, "x64/LogitechLedEnginesWrapper.dll")
                                                                         .With(OSPlatform.Windows, Architecture.X86, "x86/LogitechLedEnginesWrapper.dll");

    #endregion

    #region Properties & Fields

    private volatile _LogitechGSDK? _sdk;

    /// <inheritdoc />
    protected override NativeLibraryCandidates LibraryCandidates => LIBRARY_CANDIDATES;

    /// <inheritdoc />
    /// <remarks>
    /// The Logitech-SDK keeps one session per process.
    /// </remarks>
    protected override bool IsExclusivePerProcess => true;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="LogitechDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update-loops.</param>
    public LogitechDeviceProvider(LogitechDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : base("Logitech", options ?? new LogitechDeviceProviderOptions(), loggerFactory)
    { }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        // Reused, the functions stay valid as long as the library is loaded
        _LogitechGSDK? sdk = _sdk;
        if (sdk?.Library != Library)
            sdk = new _LogitechGSDK(Library);

        if (!sdk.Init()) throw new RGBDeviceException("Failed to initialize the Logitech-SDK. G HUB or LGS needs to be running.") { Kind = ProviderProblemKind.ServiceUnavailable };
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
    protected override IDeviceWatcher<LogitechDeviceDescriptor> CreateWatcher()
    {
        // Receivers that are not defined as a device only report their wireless devices
        IEnumerable<HidDeviceDefinition<LogitechDeviceData>> receivers = Options.ReceiverProductIds
                                                                                .Where(productId => !Options.DeviceDefinitions.TryGet(LogitechDeviceDefinitions.VENDOR_ID, productId, out _))
                                                                                .Select(productId => new HidDeviceDefinition<LogitechDeviceData>(LogitechDeviceDefinitions.VENDOR_ID, productId, RGBDeviceType.Unknown,
                                                                                                                                                  "Lightspeed Receiver", LogitechReceiverData.Instance));

        return new HidDeviceWatcher<LogitechDeviceDescriptor, LogitechDeviceData>(Options.DeviceDefinitions.With(receivers), Describe,
                                                                                  new HidDeviceWatcherOptions<LogitechDeviceData>
                                                                                  {
                                                                                      TimeProvider = Options.TimeProvider,
                                                                                      Logger = Logger,
                                                                                      UndefinedVendorIds = [LogitechDeviceDefinitions.VENDOR_ID]
                                                                                  });
    }

    private IEnumerable<LogitechDeviceDescriptor> Describe(HidDevice device, HidDeviceDefinition<LogitechDeviceData> definition)
    {
        bool isReceiver = (device.VendorID == LogitechDeviceDefinitions.VENDOR_ID) && Options.ReceiverProductIds.Contains(device.ProductID);

        // The same receiver can be connected to a mouse instead of the keyboard it is defined as. Other devices, like the POWERPLAY, contain their receiver
        bool isWirelessKeyboard = isReceiver && (definition.DeviceType == RGBDeviceType.Keyboard);

        // Every device of a kind gets the same id, the watcher only reports the first of them
        if ((definition.ProviderData is not LogitechReceiverData) && !isWirelessKeyboard)
            yield return new LogitechDeviceDescriptor(Name, definition);

        if (!isReceiver || !LightspeedReceiver.IsControlInterface(device))
            yield break;

        List<int> productIds = LightspeedReceiver.GetWirelessProductIds(device);
        int knownDevices = 0;
        foreach (int productId in productIds)
            if (Options.WirelessDeviceDefinitions.TryGet(LogitechDeviceDefinitions.VENDOR_ID, productId, out HidDeviceDefinition<LogitechDeviceData>? wireless))
            {
                knownDevices++;
                yield return new LogitechDeviceDescriptor(Name, wireless);
            }

        // The keyboard is switched off or one of the unknown devices
        if (isWirelessKeyboard && ((productIds.Count == 0) || (knownDevices < productIds.Count)))
            yield return new LogitechDeviceDescriptor(Name, definition);
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(LogitechDeviceDescriptor descriptor)
    {
        _LogitechGSDK sdk = _sdk ?? throw new InvalidOperationException("The Logitech-SDK is not initialized.");
        string deviceName = GetDeviceName(descriptor);

        // The SDK has one target device for all calls, so all queues share the loop
        DeviceUpdateLoop loop = GetUpdateLoop();
        loop.HeartbeatInterval = HEARTBEAT_INTERVAL;

        return descriptor.Data switch
        {
            LogitechPerKeyData perKey => new LogitechPerKeyRGBDevice(descriptor, perKey, deviceName, new LogitechPerKeyUpdateQueue(loop, sdk)),
            LogitechZoneData zone => new LogitechZoneRGBDevice(descriptor, zone, deviceName, new LogitechZoneUpdateQueue(loop, sdk, zone.ZoneType)),
            LogitechPerDeviceData perDevice => new LogitechPerDeviceRGBDevice(descriptor, perDevice, deviceName, new LogitechPerDeviceUpdateQueue(loop, sdk)),
            _ => throw new RGBDeviceException($"The Logitech-SDK cannot drive devices with '{descriptor.Data.GetType().Name}'.")
        };
    }

    /// <inheritdoc />
    /// <remarks>
    /// Another model of the same kind gets a new device, so its name and device-info fit.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, LogitechDeviceDescriptor descriptor) => device.DeviceInfo.Model == descriptor.Model;

    #endregion
}

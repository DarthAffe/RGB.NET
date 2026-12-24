// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.Razer.Native;
using RGB.NET.HID;

namespace RGB.NET.Devices.Razer;

/// <inheritdoc />
/// <summary>
/// Represents a device-provider responsible for razer devices.
/// </summary>
/// <remarks>
/// The devices are found through their HID-definitions, see <see cref="RazerDeviceProviderOptions.DeviceDefinitions"/>.
/// Devices that are not defined are detected by their LampArray or their product id, see <see cref="RazerDeviceProviderOptions.Detection"/>.
/// The SDK cannot control multiple devices using the same endpoint separately, so only the first device of each endpoint is loaded.
/// </remarks>
public sealed class RazerDeviceProvider : NativeSdkDeviceProvider<RazerDeviceProviderOptions, RazerDeviceDescriptor>
{
    #region Constants

    // The SDK does not tell about a restarted Synapse, a heartbeat notices it while the colors do not change
    private static readonly TimeSpan HEARTBEAT_INTERVAL = TimeSpan.FromSeconds(5);

    private static readonly NativeLibraryCandidates LIBRARY_CANDIDATES = new NativeLibraryCandidates()
                                                                         .With(OSPlatform.Windows, Architecture.X64, @"%systemroot%\System32\RzChromaSDK.dll", @"%systemroot%\System32\RzChromaSDK64.dll")
                                                                         .With(OSPlatform.Windows, Architecture.X86, @"%systemroot%\SysWOW64\RzChromaSDK.dll");

    #endregion

    #region Properties & Fields

    private volatile _RazerSDK? _sdk;

    /// <inheritdoc />
    protected override NativeLibraryCandidates LibraryCandidates => LIBRARY_CANDIDATES;

    // DarthAffe 03.03.2020: Fails with an access-violation - verify if an unload is already triggered by uninit
    /// <inheritdoc />
    protected override bool FreeLibraryOnStop => false;

    /// <inheritdoc />
    /// <remarks>
    /// The Razer-SDK keeps one session per process.
    /// </remarks>
    protected override bool IsExclusivePerProcess => true;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="RazerDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update-loops.</param>
    public RazerDeviceProvider(RazerDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : base("Razer", options ?? new RazerDeviceProviderOptions(), loggerFactory)
    { }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        // Reused, the functions stay valid as long as the library is loaded
        _RazerSDK? sdk = _sdk;
        if (sdk?.Library != Library)
            sdk = new _RazerSDK(Library);

        // The SDK is shared by the whole process, another provider might have left it initialized
        sdk.UnInit();

        RazerError error = sdk.Init();
        if (error != RazerError.Success)
        {
            //HACK DarthAffe 08.02.2018: The x86-SDK seems to have a problem here ...
            if (Enum.IsDefined(error)) throw new RazerException(error, "Failed to initialize the Razer-SDK.");
            Logger.UnknownInitResultIgnored(Name, (int)error);
        }

        _sdk = sdk;
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override ValueTask DisconnectSessionAsync(CancellationToken cancellationToken)
    {
        _sdk?.UnInit();
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override IDeviceWatcher<RazerDeviceDescriptor> CreateWatcher()
    {
        HidDeviceDetection<RazerDeviceData>? detection = Options.Detection == HidDetectionModes.None
                                                             ? null
                                                             : new HidDeviceDetection<RazerDeviceData>([RazerDeviceDefinitions.VENDOR_ID])
                                                               {
                                                                   Modes = Options.Detection,
                                                                   FromLampArray = RazerDeviceDetection.FromLampArray,
                                                                   FromProductId = RazerDeviceDetection.FromProductId
                                                               };

        // Every device of an endpoint gets the same id, the watcher only reports the first of them
        HidDeviceWatcher<RazerDeviceDescriptor, RazerDeviceData> hidWatcher = new(Options.DeviceDefinitions,
                                                                                    (_, definition) => [new RazerDeviceDescriptor(Name, definition.DeviceType, definition.Model, definition.ProviderData) { UsbId = definition.UsbId }],
                                                                                    new HidDeviceWatcherOptions<RazerDeviceData>
                                                                                    {
                                                                                        TimeProvider = Options.TimeProvider,
                                                                                        Logger = Logger,
                                                                                        Detection = detection,
                                                                                        // Without detection the devices it would find are logged
                                                                                        UndefinedVendorIds = [RazerDeviceDefinitions.VENDOR_ID]
                                                                                    });

        ImmutableArray<RazerDeviceDescriptor> emulatorDevices = GetEmulatorDevices();
        return emulatorDevices.IsEmpty ? hidWatcher : new RazerDeviceWatcher(hidWatcher, emulatorDevices);
    }

    private ImmutableArray<RazerDeviceDescriptor> GetEmulatorDevices()
    {
        RazerEndpointType endpoints = Options.LoadEmulatorDevices;
        ImmutableArray<RazerDeviceDescriptor>.Builder devices = ImmutableArray.CreateBuilder<RazerDeviceDescriptor>();

        if ((endpoints & RazerEndpointType.Keyboard) != 0)
            devices.Add(new RazerDeviceDescriptor(Name, RGBDeviceType.Keyboard, "Emulator Keyboard", new RazerDeviceData(LedMappings.Keyboard, RazerEndpointType.Keyboard)));

        if ((endpoints & RazerEndpointType.Mouse) != 0)
            devices.Add(new RazerDeviceDescriptor(Name, RGBDeviceType.Mouse, "Emulator Mouse", new RazerDeviceData(LedMappings.Mouse, RazerEndpointType.Mouse)));

        if ((endpoints & RazerEndpointType.Headset) != 0)
            devices.Add(new RazerDeviceDescriptor(Name, RGBDeviceType.Headset, "Emulator Headset", new RazerDeviceData(LedMappings.Headset, RazerEndpointType.Headset)));

        if ((endpoints & RazerEndpointType.Mousepad) != 0)
            devices.Add(new RazerDeviceDescriptor(Name, RGBDeviceType.Mousepad, "Emulator Mousepad", new RazerDeviceData(LedMappings.Mousepad, RazerEndpointType.Mousepad)));

        if ((endpoints & RazerEndpointType.Keypad) != 0)
            devices.Add(new RazerDeviceDescriptor(Name, RGBDeviceType.Keypad, "Emulator Keypad", new RazerDeviceData(LedMappings.Keypad, RazerEndpointType.Keypad)));

        if ((endpoints & RazerEndpointType.ChromaLink) != 0)
            devices.Add(new RazerDeviceDescriptor(Name, RGBDeviceType.Unknown, "Emulator Chroma Link", new RazerDeviceData(LedMappings.ChromaLink, RazerEndpointType.ChromaLink)));

        return devices.DrainToImmutable();
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(RazerDeviceDescriptor descriptor)
    {
        _RazerSDK sdk = _sdk ?? throw new InvalidOperationException("The Razer-SDK is not initialized.");
        string deviceName = GetDeviceName(descriptor);

        DeviceUpdateLoop loop = GetUpdateLoop();
        loop.HeartbeatInterval = HEARTBEAT_INTERVAL;
        RazerUpdateQueue queue = new(loop, sdk, descriptor.Endpoint);

        return descriptor.Endpoint switch
        {
            RazerEndpointType.Keyboard => new RazerKeyboardRGBDevice(descriptor, deviceName, queue),
            RazerEndpointType.Mouse => new RazerMouseRGBDevice(descriptor, deviceName, queue),
            RazerEndpointType.Headset => new RazerHeadsetRGBDevice(descriptor, deviceName, queue),
            RazerEndpointType.Mousepad => new RazerMousepadRGBDevice(descriptor, deviceName, queue),
            RazerEndpointType.Keypad => new RazerKeypadRGBDevice(descriptor, deviceName, queue),
            RazerEndpointType.ChromaLink => new RazerChromaLinkRGBDevice(descriptor, deviceName, queue),
            _ => throw new RGBDeviceException($"The Razer-SDK does not support the endpoint '{descriptor.Endpoint}'.")
        };
    }

    /// <inheritdoc />
    /// <remarks>
    /// Another model on the same endpoint gets a new device, so its name and device-info fit.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, RazerDeviceDescriptor descriptor) => device.DeviceInfo.Model == descriptor.Model;

    #endregion
}

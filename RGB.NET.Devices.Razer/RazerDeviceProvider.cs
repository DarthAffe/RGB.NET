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
/// Represents a device provider responsible for razer devices.
/// </summary>
/// <remarks>
/// The devices are found through their HID-definitions, see <see cref="RazerDeviceProviderOptions.DeviceDefinitions"/>.
/// Devices that aren't defined are detected by their LampArray or their product id, see <see cref="RazerDeviceProviderOptions.Detection"/>.
/// The SDK can't control multiple devices using the same endpoint separately, so only the first device of each endpoint is loaded.
/// </remarks>
public sealed class RazerDeviceProvider : NativeSdkDeviceProvider<RazerDeviceProviderOptions, RazerDeviceDescriptor>
{
    #region Constants

    private static readonly NativeLibraryCandidates LIBRARY_CANDIDATES = new NativeLibraryCandidates()
                                                                         .With(OSPlatform.Windows, Architecture.X64, @"%systemroot%\System32\RzChromaSDK.dll", @"%systemroot%\System32\RzChromaSDK64.dll")
                                                                         .With(OSPlatform.Windows, Architecture.X86, @"%systemroot%\SysWOW64\RzChromaSDK.dll");

    #endregion

    #region Properties & Fields

    private readonly IHidDeviceList _deviceList;
    private volatile _RazerSDK? _sdk;

    /// <inheritdoc />
    protected override NativeLibraryCandidates LibraryCandidates => LIBRARY_CANDIDATES;

    // DarthAffe 03.03.2020: Fails with an access-violation - verify if an unload is already triggered by uninit
    /// <inheritdoc />
    protected override bool FreeLibraryOnStop => false;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="RazerDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update loops.</param>
    public RazerDeviceProvider(RazerDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : this(options, loggerFactory, LocalHidDeviceList.Instance)
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="RazerDeviceProvider"/> class finding its devices in the specified device list.
    /// </summary>
    internal RazerDeviceProvider(RazerDeviceProviderOptions? options, ILoggerFactory? loggerFactory, IHidDeviceList deviceList)
        : base("Razer", options ?? new RazerDeviceProviderOptions(), loggerFactory)
    {
        this._deviceList = deviceList;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        // the functions stay valid as long as the library is loaded, so devices rebound after a lost session keep using theirs
        _RazerSDK? sdk = _sdk;
        if (sdk?.Library != Library)
            sdk = new _RazerSDK(Library);

        // the SDK is shared by the whole process, another provider might have left it initialized
        sdk.UnInit();

        RazerError error = sdk.Init();
        if ((error != RazerError.Success) && Enum.IsDefined(error)) //HACK DarthAffe 08.02.2018: The x86-SDK seems to have a problem here ...
            throw new RazerException(error);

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
    protected override IDeviceWatcher<RazerDeviceDescriptor> CreateWatcher() => CreateDeviceWatcher();

    /// <summary>
    /// Creates the watcher of the HID- and emulator-devices. It doesn't need the SDK.
    /// </summary>
    internal IDeviceWatcher<RazerDeviceDescriptor> CreateDeviceWatcher()
    {
        HidDeviceDetection<RazerDeviceData>? detection = Options.Detection == HidDetectionModes.None
                                                             ? null
                                                             : new HidDeviceDetection<RazerDeviceData>([RazerDeviceDefinitions.VENDOR_ID])
                                                               {
                                                                   Modes = Options.Detection,
                                                                   FromLampArray = RazerDeviceDetection.FromLampArray,
                                                                   FromProductId = RazerDeviceDetection.FromProductId
                                                               };

        // every device of an endpoint gets the same id, the watcher only reports the first of them
        HidDeviceWatcher<RazerDeviceDescriptor, RazerDeviceData> hidWatcher = new(_deviceList, Options.DeviceDefinitions,
                                                                                    (_, definition) => [new RazerDeviceDescriptor(Name, definition.DeviceType, definition.Model, definition.ProviderData)],
                                                                                    timeProvider: Options.TimeProvider, logger: Logger, detection: detection);

        ImmutableArray<RazerDeviceDescriptor> emulatorDevices = GetEmulatorDevices();
        return emulatorDevices.IsEmpty ? hidWatcher : new RazerDeviceWatcher(hidWatcher, emulatorDevices);
    }

    private ImmutableArray<RazerDeviceDescriptor> GetEmulatorDevices()
    {
        RazerEndpointType endpoints = Options.LoadEmulatorDevices;
        ImmutableArray<RazerDeviceDescriptor>.Builder devices = ImmutableArray.CreateBuilder<RazerDeviceDescriptor>();

        if ((endpoints & (RazerEndpointType.Keyboard | RazerEndpointType.LaptopKeyboard)) != 0)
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
        _RazerSDK sdk = _sdk ?? throw new InvalidOperationException("The Razer SDK isn't initialized.");
        RazerUpdateQueue queue = new(GetUpdateLoop(), sdk, descriptor.Endpoint);
        string deviceName = GetDeviceName(descriptor);

        return descriptor.Endpoint switch
        {
            RazerEndpointType.Keyboard or RazerEndpointType.LaptopKeyboard => new RazerKeyboardRGBDevice(descriptor, deviceName, queue),
            RazerEndpointType.Mouse => new RazerMouseRGBDevice(descriptor, deviceName, queue),
            RazerEndpointType.Headset => new RazerHeadsetRGBDevice(descriptor, deviceName, queue),
            RazerEndpointType.Mousepad => new RazerMousepadRGBDevice(descriptor, deviceName, queue),
            RazerEndpointType.Keypad => new RazerKeypadRGBDevice(descriptor, deviceName, queue),
            RazerEndpointType.ChromaLink => new RazerChromaLinkRGBDevice(descriptor, deviceName, queue),
            _ => throw new RGBDeviceException($"Razer SDK does not support endpoint '{descriptor.Endpoint}'")
        };
    }

    /// <inheritdoc />
    /// <remarks>
    /// Another model on the same endpoint gets a new device, so its name and device-info fit.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, RazerDeviceDescriptor descriptor) => device.DeviceInfo.Model == descriptor.Model;

    #endregion
}

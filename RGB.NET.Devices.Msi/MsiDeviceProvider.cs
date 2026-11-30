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
using RGB.NET.Devices.Msi.Native;

namespace RGB.NET.Devices.Msi;

/// <inheritdoc />
/// <summary>
/// Represents a device provider responsible for MSI devices.
/// </summary>
/// <remarks>
/// The Mystic Light SDK has one connection per process, so only one provider can be started at a time.
/// The devices are read once per connection, devices plugged in later are found after the provider is started again.
/// </remarks>
public sealed class MsiDeviceProvider : NativeSdkDeviceProvider<MsiDeviceProviderOptions, MsiDeviceDescriptor>
{
    #region Constants

    //Hex3l: This is a string defined by the output of _MsiSDK.GetLedStyle, "Steady" should be always present
    private const string LED_STYLE = "Steady";

    private static readonly NativeLibraryCandidates LIBRARY_CANDIDATES = new NativeLibraryCandidates()
                                                                         .With(OSPlatform.Windows, Architecture.X64, "x64/MysticLight_SDK.dll")
                                                                         .With(OSPlatform.Windows, Architecture.X86, "x86/MysticLight_SDK.dll");

    #endregion

    #region Properties & Fields

    // the provider holding the connection of the process
    private static MsiDeviceProvider? _sessionOwner;

    private volatile _MsiSDK? _sdk;

    /// <inheritdoc />
    protected override NativeLibraryCandidates LibraryCandidates => LIBRARY_CANDIDATES;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="MsiDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update loops.</param>
    public MsiDeviceProvider(MsiDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : base("Msi", options ?? new MsiDeviceProviderOptions(), loggerFactory)
    { }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        MsiDeviceProvider? owner = Interlocked.CompareExchange(ref _sessionOwner, this, null);
        if ((owner != null) && (owner != this)) throw new RGBDeviceException("Another MsiDeviceProvider is connected to the Mystic Light SDK. The SDK supports only one connection per process.");

        try
        {
            // the functions stay valid as long as the library is loaded, so devices rebound after a lost session keep using theirs
            _MsiSDK? sdk = _sdk;
            if (sdk?.Library != Library)
                sdk = new _MsiSDK(Library);

            int result = sdk.Initialize();
            if (result != _MsiSDK.MLAPI_OK) throw sdk.CreateException(result, "Initializing the Mystic Light SDK failed.");

            _sdk = sdk;
        }
        catch
        {
            Interlocked.CompareExchange(ref _sessionOwner, null, this);
            throw;
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The SDK has no disconnect, the connection ends when the library is freed.
    /// </remarks>
    protected override ValueTask DisconnectSessionAsync(CancellationToken cancellationToken)
    {
        Interlocked.CompareExchange(ref _sessionOwner, null, this);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override IDeviceWatcher<MsiDeviceDescriptor> CreateWatcher() => new EnumerateOnceWatcher<MsiDeviceDescriptor>(EnumerateAsync);

    /// <remarks>
    /// The LEDs only show the colors in the steady style, so every LED is switched to it once per connection.
    /// </remarks>
    private ValueTask<ImmutableArray<MsiDeviceDescriptor>> EnumerateAsync(CancellationToken cancellationToken)
    {
        _MsiSDK sdk = _sdk ?? throw new InvalidOperationException("The Mystic Light SDK isn't connected.");

        int result = sdk.GetDeviceInfo(out ImmutableArray<MsiSdkDevice> devices);
        if (result != _MsiSDK.MLAPI_OK) throw sdk.CreateException(result, "Reading the MSI devices failed.");

        ImmutableArray<MsiDeviceDescriptor> descriptors = [.. MsiDeviceDescriptor.Describe(Name, devices)];
        foreach (MsiDeviceDescriptor descriptor in descriptors)
            for (int i = 0; i < descriptor.LedCount; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                result = sdk.SetLedStyle(descriptor.MsiDeviceType, i, LED_STYLE);
                if (result != _MsiSDK.MLAPI_OK)
                    Logger.LedStyleNotSet(Name, LED_STYLE, descriptor.MsiDeviceType, i, result, sdk.GetErrorMessage(result));
            }

        return ValueTask.FromResult(descriptors);
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(MsiDeviceDescriptor descriptor)
    {
        _MsiSDK sdk = _sdk ?? throw new InvalidOperationException("The Mystic Light SDK isn't connected.");
        string deviceName = GetDeviceName(descriptor);
        MsiUpdateQueue queue = new(GetUpdateLoop(), sdk, descriptor);

        return descriptor.DeviceType switch
        {
            RGBDeviceType.Mainboard => new MsiMainboardRGBDevice(descriptor, deviceName, queue),
            RGBDeviceType.GraphicsCard => new MsiGraphicsCardRGBDevice(descriptor, deviceName, queue),
            RGBDeviceType.Mouse => new MsiMouseRGBDevice(descriptor, deviceName, queue),
            _ => throw new InvalidOperationException($"The MSI device type '{descriptor.MsiDeviceType}' isn't supported.")
        };
    }

    /// <inheritdoc />
    /// <remarks>
    /// The device is only rebound if it's the same SDK type with the same number of LEDs, otherwise it gets a new device so its device-info fits.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, MsiDeviceDescriptor descriptor) => (device is MsiRGBDevice msiDevice) && msiDevice.HasSameLeds(descriptor);

    #endregion
}

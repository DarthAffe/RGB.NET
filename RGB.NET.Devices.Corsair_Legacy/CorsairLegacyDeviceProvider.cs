// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.CorsairLegacy.Native;

namespace RGB.NET.Devices.CorsairLegacy;

/// <inheritdoc />
/// <summary>
/// Represents a device provider responsible for corsair (CUE) devices using the old SDK (version &lt; 4.x).
/// </summary>
/// <remarks>
/// The CUE SDK has one connection per process, so only one provider can be started at a time.
/// Devices connected to a channel of a DIY-device, like the fans of a controller, are separate devices.
/// The devices are read once per connection, devices plugged in later are found after CUE is restarted or the provider is started again.
/// </remarks>
public sealed class CorsairLegacyDeviceProvider : NativeSdkDeviceProvider<CorsairLegacyDeviceProviderOptions, CorsairDeviceDescriptor>
{
    #region Constants

    // DarthAffe 02.02.2021: 127 is iCUE
    private const int LAYER_PRIORITY = 128;

    private static readonly NativeLibraryCandidates LIBRARY_CANDIDATES = new NativeLibraryCandidates()
                                                                         .With(OSPlatform.Windows, Architecture.X64, "x64/CUESDK.dll", "x64/CUESDK.x64_2019.dll", "x64/CUESDK.x64_2017.dll", "x64/CUESDK_2019.dll", "x64/CUESDK_2017.dll", "x64/CUESDK_2015.dll", "x64/CUESDK_2013.dll")
                                                                         .With(OSPlatform.Windows, Architecture.X86, "x86/CUESDK.dll", "x86/CUESDK_2019.dll", "x86/CUESDK_2017.dll", "x86/CUESDK_2015.dll", "x86/CUESDK_2013.dll");

    #endregion

    #region Properties & Fields

    // the provider holding the connection of the process
    private static CorsairLegacyDeviceProvider? _sessionOwner;

    private volatile _CUESDK? _sdk;

    /// <inheritdoc />
    protected override NativeLibraryCandidates LibraryCandidates => LIBRARY_CANDIDATES;

    /// <summary>
    /// Gets the protocol details of the last successful handshake with CUE, <c>null</c> if the provider never connected.
    /// </summary>
    public CorsairProtocolDetails? ProtocolDetails { get; private set; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="CorsairLegacyDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update loops.</param>
    public CorsairLegacyDeviceProvider(CorsairLegacyDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : base("CorsairLegacy", options ?? new CorsairLegacyDeviceProviderOptions(), loggerFactory)
    { }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        CorsairLegacyDeviceProvider? owner = Interlocked.CompareExchange(ref _sessionOwner, this, null);
        if ((owner != null) && (owner != this)) throw new RGBDeviceException("Another CorsairLegacyDeviceProvider is connected to CUE. The SDK supports only one connection per process.");

        try
        {
            // the functions stay valid as long as the library is loaded, so devices rebound after a lost session keep using theirs
            _CUESDK? sdk = _sdk;
            if (sdk?.Library != Library)
                sdk = new _CUESDK(Library);

            _CorsairProtocolDetails nativeDetails = sdk.PerformProtocolHandshake();
            CorsairError error = sdk.GetLastError();
            if (error != CorsairError.Success) throw new CUEException(error, "The protocol handshake with CUE failed.");

            CorsairProtocolDetails details = new(nativeDetails);
            if (details.BreakingChanges)
                throw new RGBDeviceException("The SDK currently used isn't compatible with the installed version of CUE.\r\n"
                                           + $"CUE-Version: {details.ServerVersion} (Protocol {details.ServerProtocolVersion})\r\n"
                                           + $"SDK-Version: {details.SdkVersion} (Protocol {details.SdkProtocolVersion})");

            ProtocolDetails = details;

            if (!sdk.SetLayerPriority(LAYER_PRIORITY))
                Logger.LayerPriorityNotSet(Name, sdk.GetLastError());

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
    protected override IDeviceWatcher<CorsairDeviceDescriptor> CreateWatcher() => new EnumerateOnceWatcher<CorsairDeviceDescriptor>(EnumerateAsync);

    private ValueTask<ImmutableArray<CorsairDeviceDescriptor>> EnumerateAsync(CancellationToken cancellationToken)
    {
        _CUESDK sdk = _sdk ?? throw new InvalidOperationException("The CUE SDK isn't connected.");

        int count = sdk.GetDeviceCount();
        if (count < 0) throw new CUEException(sdk.GetLastError(), "Reading the CUE devices failed.");

        List<CorsairSdkDevice> devices = new(count);
        for (int i = 0; i < count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            CorsairSdkDevice? device = CorsairSdkDevice.Read(sdk, i);
            if (device != null)
                devices.Add(device);
        }

        return ValueTask.FromResult(CorsairDeviceDescriptor.Describe(Name, devices).ToImmutableArray());
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(CorsairDeviceDescriptor descriptor)
    {
        _CUESDK sdk = _sdk ?? throw new InvalidOperationException("The CUE SDK isn't connected.");
        string deviceName = GetDeviceName(descriptor);

        // the buffer of the SDK is flushed for all devices at once, so all queues share the loop
        CorsairUpdateQueue queue = new(GetUpdateLoop(), sdk, descriptor);

        // DIY-devices and the devices connected to their channels have the type of the controller
        return descriptor.CorsairDeviceType switch
        {
            CorsairDeviceType.Keyboard => new CorsairKeyboardRGBDevice(descriptor, deviceName, queue),
            CorsairDeviceType.Mouse => new CorsairMouseRGBDevice(descriptor, deviceName, queue),
            CorsairDeviceType.Headset => new CorsairHeadsetRGBDevice(descriptor, deviceName, queue),
            CorsairDeviceType.Mousepad => new CorsairMousepadRGBDevice(descriptor, deviceName, queue),
            CorsairDeviceType.HeadsetStand => new CorsairHeadsetStandRGBDevice(descriptor, deviceName, queue),
            CorsairDeviceType.MemoryModule => new CorsairMemoryRGBDevice(descriptor, deviceName, queue),
            CorsairDeviceType.Mainboard => new CorsairMainboardRGBDevice(descriptor, deviceName, queue),
            CorsairDeviceType.GraphicsCard => new CorsairGraphicsCardRGBDevice(descriptor, deviceName, queue),
            CorsairDeviceType.Touchbar => new CorsairTouchbarRGBDevice(descriptor, deviceName, queue),
            _ => new CorsairCustomRGBDevice(descriptor, deviceName, queue)
        };
    }

    /// <inheritdoc />
    /// <remarks>
    /// The device is only rebound if it's the same model at the same SDK index with the same LEDs, otherwise it gets a new device so its device-info and queue fit.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, CorsairDeviceDescriptor descriptor)
        => (device is CorsairRGBDevice corsairDevice)
        && (corsairDevice.DeviceInfo.Model == descriptor.Model)
        && (corsairDevice.DeviceInfo.CorsairDeviceIndex == descriptor.CorsairDeviceIndex)
        && corsairDevice.HasSameLeds(descriptor);

    /// <inheritdoc />
    protected override void OnUpdatePassCompleted(int group)
    {
        _CUESDK? sdk = _sdk;
        if ((sdk == null) || sdk.SetLedsColorsFlushBuffer()) return;

        CorsairError error = sdk.GetLastError();
        if (CorsairUpdateQueue.GetResult(error) == UpdateResult.SessionLost)
            ReportSessionLost(new CUEException(error, "Writing the LEDs to CUE failed."));
    }

    #endregion
}

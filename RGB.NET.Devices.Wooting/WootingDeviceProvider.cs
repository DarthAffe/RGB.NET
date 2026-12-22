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
using RGB.NET.Devices.Wooting.Native;
using RGB.NET.HID;

namespace RGB.NET.Devices.Wooting;

/// <inheritdoc />
/// <summary>
/// Represents a device-provider responsible for Wooting devices, using the native Wooting RGB SDK.
/// </summary>
/// <remarks>
/// The SDK only looks for devices while none is connected, so a device plugged in next to a connected one is found after a failed write, a restart or when the control is resumed.
/// A failed write closes all devices in the SDK, so they are looked for again at once: the ones still there get their new indexes, an unplugged one departs.
/// The SDK is loaded once per process, so only one provider can be started at a time.
/// </remarks>
public sealed class WootingDeviceProvider : NativeSdkDeviceProvider<WootingDeviceProviderOptions, WootingNativeDeviceDescriptor>
{
    #region Constants

    private static readonly NativeLibraryCandidates LIBRARY_CANDIDATES = new NativeLibraryCandidates()
                                                                         .With(OSPlatform.Windows, Architecture.X64, "x64/wooting-rgb-sdk64.dll")
                                                                         .With(OSPlatform.Windows, Architecture.X86, "x86/wooting-rgb-sdk.dll")
                                                                         .With(OSPlatform.Linux, "x64/libwooting-rgb-sdk.so")
                                                                         .With(OSPlatform.OSX, "x64/libwooting-rgb-sdk.dylib");

    #endregion

    #region Properties & Fields

    private volatile _WootingSDK? _sdk;
    private volatile DeviceChangeWatcher<WootingNativeDeviceDescriptor>? _watcher;

    /// <inheritdoc />
    protected override NativeLibraryCandidates LibraryCandidates => LIBRARY_CANDIDATES;

    /// <inheritdoc />
    public override bool SupportsControlHandoff => true;

    /// <inheritdoc />
    protected override bool IsExclusivePerProcess => true;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="WootingDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update-loops.</param>
    public WootingDeviceProvider(WootingDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : base("Wooting", options ?? new WootingDeviceProviderOptions(), loggerFactory)
    { }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        // Reused, the functions stay valid as long as the library is loaded
        _WootingSDK? sdk = _sdk;
        if (sdk?.Library != Library)
            sdk = new _WootingSDK(Library, () => _watcher?.RequestSnapshot());

        sdk.Connect();
        _sdk = sdk;
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The SDK restores the colors of all devices and closes them, so it looks for them again in the next session.
    /// </remarks>
    protected override ValueTask DisconnectSessionAsync(CancellationToken cancellationToken)
    {
        _sdk?.Close();
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The SDK has no device events, so the devices are enumerated after the USB-devices of the system changed and every <see cref="DeviceWatchOptions.FallbackPollInterval"/>.
    /// As long as devices are connected, enumerating them does not touch them. After a failed write they are enumerated at once.
    /// </remarks>
    protected override IDeviceWatcher<WootingNativeDeviceDescriptor> CreateWatcher()
        => _watcher = new DeviceChangeWatcher<WootingNativeDeviceDescriptor>(EnumerateAsync, Options.Watch.FallbackPollInterval,
                                                                             new DeviceChangeWatcherOptions { TimeProvider = Options.TimeProvider });

    private ValueTask<ImmutableArray<WootingNativeDeviceDescriptor>> EnumerateAsync(CancellationToken cancellationToken)
    {
        _WootingSDK sdk = _sdk ?? throw new InvalidOperationException("The Wooting-SDK is not loaded.");
        ImmutableArray<WootingSdkDevice> devices = sdk.GetDevices(out int session);
        ImmutableArray<WootingNativeDeviceDescriptor> descriptors = WootingNativeDeviceDescriptor.Describe(Name, devices, session);

        // After a failed write the SDK gives new indexes, the connected devices are not rebound so they take theirs here
        foreach (IRGBDevice device in Devices)
            if (device is WootingRGBDevice { DeviceQueue: WootingNativeUpdateQueue queue })
                foreach (WootingNativeDeviceDescriptor descriptor in descriptors)
                    if (descriptor.Id == device.Id)
                        queue.Bind(descriptor);

        return ValueTask.FromResult(descriptors);
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(WootingNativeDeviceDescriptor descriptor)
    {
        _WootingSDK sdk = _sdk ?? throw new InvalidOperationException("The Wooting-SDK is not loaded.");

        LedMapping<(int row, int column)> ledMapping = descriptor.LedMapping
                                                    ?? throw new RGBDeviceException($"The Wooting device type {descriptor.WootingDeviceType} of the {descriptor.Model} is not supported.");

        string deviceName = GetDeviceName(descriptor with { Model = descriptor.GetShortModel() });
        WootingNativeUpdateQueue queue = new(GetUpdateLoop(), sdk, descriptor);

        return new WootingRGBDevice(descriptor, deviceName, ledMapping, queue);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The SDK gives the devices new indexes whenever it looks for them, the device only has to use its new one.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, WootingNativeDeviceDescriptor descriptor)
    {
        if (device is not WootingRGBDevice { DeviceQueue: WootingNativeUpdateQueue queue }) return false;

        queue.Bind(descriptor);
        return true;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The devices show the colors they had before they were written. The SDK does not open them again until the control is resumed.
    /// </remarks>
    protected override ValueTask ReleaseControlCoreAsync(CancellationToken cancellationToken)
    {
        _sdk?.Release();
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The devices get new indexes with the snapshot taken after it.
    /// </remarks>
    protected override ValueTask ResumeControlCoreAsync(CancellationToken cancellationToken)
    {
        _sdk?.Resume();
        return ValueTask.CompletedTask;
    }

    #endregion
}

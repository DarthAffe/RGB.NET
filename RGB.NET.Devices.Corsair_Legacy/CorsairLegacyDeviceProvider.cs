// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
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
/// Represents a device-provider responsible for corsair (CUE) devices using the old SDK (version &lt; 4.x).
/// </summary>
/// <remarks>
/// The CUE-SDK has one connection per process, so only one provider can be started at a time.
/// Devices connected to a channel of a DIY-device, like the fans of a controller, are separate devices.
/// The devices are read once per connection, devices plugged in later are found after CUE is restarted or the provider is started again.
/// </remarks>
public sealed class CorsairLegacyDeviceProvider : NativeSdkDeviceProvider<CorsairLegacyDeviceProviderOptions, CorsairDeviceDescriptor>
{
    #region Constants

    // DarthAffe 02.02.2021: 127 is iCUE
    private const int LAYER_PRIORITY = 128;

    // CUE does not tell about a restart, the flush of a heartbeat notices it while the colors do not change
    private static readonly TimeSpan HEARTBEAT_INTERVAL = TimeSpan.FromSeconds(5);

    private static readonly NativeLibraryCandidates LIBRARY_CANDIDATES = new NativeLibraryCandidates()
                                                                         .With(OSPlatform.Windows, Architecture.X64, "x64/CUESDK.dll", "x64/CUESDK.x64_2019.dll", "x64/CUESDK.x64_2017.dll", "x64/CUESDK_2019.dll", "x64/CUESDK_2017.dll", "x64/CUESDK_2015.dll", "x64/CUESDK_2013.dll")
                                                                         .With(OSPlatform.Windows, Architecture.X86, "x86/CUESDK.dll", "x86/CUESDK_2019.dll", "x86/CUESDK_2017.dll", "x86/CUESDK_2015.dll", "x86/CUESDK_2013.dll");

    #endregion

    #region Properties & Fields

    private volatile _CUESDK? _sdk;

    /// <inheritdoc />
    protected override NativeLibraryCandidates LibraryCandidates => LIBRARY_CANDIDATES;

    /// <inheritdoc />
    protected override bool IsExclusivePerProcess => true;

    /// <inheritdoc />
    /// <remarks>
    /// The SDK has no disconnect, so it is loaded again before a new handshake, like RGB.NET 3 did.
    /// </remarks>
    protected override bool ReloadLibraryOnReconnect => true;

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
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update-loops.</param>
    public CorsairLegacyDeviceProvider(CorsairLegacyDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : base("CorsairLegacy", options ?? new CorsairLegacyDeviceProviderOptions(), loggerFactory)
    { }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        // The library is loaded again for every session
        _CUESDK sdk = new(Library);

        _CorsairProtocolDetails nativeDetails = sdk.PerformProtocolHandshake();
        CorsairError error = sdk.GetLastError();
        if (error != CorsairError.Success) throw new CUEException(error, "Failed to perform the protocol handshake with CUE.");

        CorsairProtocolDetails details = new(nativeDetails);
        if (details.BreakingChanges)
            throw new RGBDeviceException("The SDK currently used is not compatible with the installed version of CUE.\r\n"
                                       + $"CUE-Version: {details.ServerVersion} (Protocol {details.ServerProtocolVersion})\r\n"
                                       + $"SDK-Version: {details.SdkVersion} (Protocol {details.SdkProtocolVersion})");

        ProtocolDetails = details;

        if (!sdk.SetLayerPriority(LAYER_PRIORITY))
            Logger.LayerPriorityNotSet(Name, sdk.GetLastError());

        _sdk = sdk;
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The SDK has no disconnect, the connection ends when the library is freed.
    /// </remarks>
    protected override ValueTask DisconnectSessionAsync(CancellationToken cancellationToken)
    {
        // The library is freed before the next handshake, nothing may call into it until then
        _sdk = null;
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override IDeviceWatcher<CorsairDeviceDescriptor> CreateWatcher() => new EnumerateOnceWatcher<CorsairDeviceDescriptor>(EnumerateAsync);

    private ValueTask<ImmutableArray<CorsairDeviceDescriptor>> EnumerateAsync(CancellationToken cancellationToken)
    {
        _CUESDK sdk = _sdk ?? throw new InvalidOperationException("The CUE-SDK is not connected.");

        int count = sdk.GetDeviceCount();
        if (count < 0) throw new CUEException(sdk.GetLastError(), "Failed to read the CUE devices.");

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
        _CUESDK sdk = _sdk ?? throw new InvalidOperationException("The CUE-SDK is not connected.");
        string deviceName = GetDeviceName(descriptor);

        // The SDK flushes its buffer for all devices at once, so all queues share the loop
        DeviceUpdateLoop loop = GetUpdateLoop();
        loop.HeartbeatInterval = HEARTBEAT_INTERVAL;
        CorsairUpdateQueue queue = new(loop, sdk, descriptor);

        return new CorsairRGBDevice(descriptor, deviceName, queue);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The device is only rebound if it is the same model at the same SDK index, otherwise it gets a new device so its device-info and queue fit.
    /// Other LEDs or SDK ids of the LEDs give another <see cref="DeviceDescriptor.LedSignature"/>, so such a device is replaced before.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, CorsairDeviceDescriptor descriptor)
    {
        if ((device is not CorsairRGBDevice corsairDevice)
         || (corsairDevice.DeviceInfo.Model != descriptor.Model)
         || (corsairDevice.DeviceInfo.CorsairDeviceIndex != descriptor.CorsairDeviceIndex))
            return false;

        // The library of the old session is freed
        corsairDevice.DeviceQueue.Bind(_sdk ?? throw new InvalidOperationException("The CUE-SDK is not connected."));
        return true;
    }

    /// <inheritdoc />
    protected override UpdateResult OnUpdatePassCompleted(int group)
    {
        _CUESDK? sdk = _sdk;
        if ((sdk == null) || sdk.SetLedsColorsFlushBuffer()) return UpdateResult.Ok;

        return CorsairUpdateQueue.GetResult(sdk.GetLastError());
    }

    #endregion
}

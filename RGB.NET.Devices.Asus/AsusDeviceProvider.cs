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
using RGB.NET.Devices.Asus.Native;

namespace RGB.NET.Devices.Asus;

/// <inheritdoc />
/// <summary>
/// Represents a device-provider responsible for Asus (Aura) devices.
/// </summary>
/// <remarks>
/// The provider uses the Aura-SDK installed with Armoury Crate or Aura Sync. Only one provider can be started at a time.
/// The devices are read once per connection, devices plugged in later are found after the Aura service is restarted or the provider is started again.
/// </remarks>
public sealed class AsusDeviceProvider : RGBDeviceProvider<AsusDeviceProviderOptions, AsusDeviceDescriptor>
{
    #region Constants

    // The SDK is not installed
    private const int REGDB_E_CLASSNOTREG = unchecked((int)0x80040154);

    // The SDK does not tell about a restarted Aura service, a heartbeat notices it while the colors do not change
    private static readonly TimeSpan HEARTBEAT_INTERVAL = TimeSpan.FromSeconds(5);

    #endregion

    #region Properties & Fields

    private volatile IAuraSdk2? _sdk;
    private IAuraSyncDeviceCollection? _devices; //HACK DarthAffe 05.04.2021: Due to some researches this might fix the access violation in the asus-sdk

    /// <inheritdoc />
    public override bool SupportsControlHandoff => true;

    /// <inheritdoc />
    /// <remarks>
    /// The control over the devices belongs to one provider.
    /// </remarks>
    protected override bool IsExclusivePerProcess => true;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="AsusDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update-loops.</param>
    public AsusDeviceProvider(AsusDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : base("Asus", options ?? new AsusDeviceProviderOptions(), loggerFactory)
    { }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
        => RunInMtaAsync(() =>
        {
            IAuraSdk2 sdk;
            try
            {
                sdk = _AuraSdk.Create();
            }
            catch (COMException ex)
            {
                throw new RGBDeviceException("Failed to create the Aura SDK. It needs to be installed and the Aura service running.", ex)
                      {
                          Kind = ex.HResult == REGDB_E_CLASSNOTREG ? ProviderProblemKind.SdkNotFound : ProviderProblemKind.ServiceUnavailable
                      };
            }

            sdk.SwitchMode();
            _sdk = sdk;
        });

    /// <inheritdoc />
    protected override ValueTask DisconnectSessionAsync(CancellationToken cancellationToken)
    {
        IAuraSdk2? sdk = _sdk;
        _sdk = null;
        _devices = null;

        if (sdk == null) return ValueTask.CompletedTask;

        return RunInMtaAsync(() =>
        {
            try { sdk.ReleaseControl(0); }
            catch { /* at least we tried */ }
        });
    }

    /// <inheritdoc />
    protected override IDeviceWatcher<AsusDeviceDescriptor> CreateWatcher() => new EnumerateOnceWatcher<AsusDeviceDescriptor>(EnumerateAsync);

    private ValueTask<ImmutableArray<AsusDeviceDescriptor>> EnumerateAsync(CancellationToken cancellationToken)
    {
        IAuraSdk2 sdk = _sdk ?? throw new InvalidOperationException("The Aura-SDK is not connected.");

        IAuraSyncDeviceCollection devices = sdk.Enumerate(0);
        _devices = devices;

        int count = devices.get_Count();
        List<AsusSdkDevice> sdkDevices = new(count);
        for (int i = 0; i < count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            sdkDevices.Add(AsusSdkDevice.Read(devices.get_Item(i)));
        }

        return ValueTask.FromResult(AsusDeviceDescriptor.Describe(Name, sdkDevices, Options.KeyboardExtraLedMappings).ToImmutableArray());
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(AsusDeviceDescriptor descriptor)
    {
        DeviceUpdateLoop loop = GetUpdateLoop();
        loop.HeartbeatInterval = HEARTBEAT_INTERVAL;

        return new AsusRGBDevice(descriptor, GetDeviceName(descriptor), new AsusUpdateQueue(loop, descriptor));
    }

    /// <inheritdoc />
    /// <remarks>
    /// The device is only rebound if it is the same model with the same LEDs, otherwise it gets a new device so its device-info and queue fit.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, AsusDeviceDescriptor descriptor) => (device is AsusRGBDevice asusDevice) && asusDevice.TryRebind(descriptor);

    /// <inheritdoc />
    protected override ValueTask ReleaseControlCoreAsync(CancellationToken cancellationToken) => RunInMtaAsync(() => _sdk?.ReleaseControl(0));

    /// <inheritdoc />
    protected override ValueTask ResumeControlCoreAsync(CancellationToken cancellationToken) => RunInMtaAsync(() => _sdk?.SwitchMode());

    // The caller might be a UI-thread in a single-threaded apartment the SDK cannot be used from
    private static ValueTask RunInMtaAsync(Action action)
    {
        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.MTA)
        {
            action();
            return ValueTask.CompletedTask;
        }

        return new ValueTask(Task.Run(action));
    }

    #endregion
}

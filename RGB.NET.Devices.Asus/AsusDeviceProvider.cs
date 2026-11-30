// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using AuraServiceLib;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Asus;

/// <inheritdoc />
/// <summary>
/// Represents a device provider responsible for Asus (Aura) devices.
/// </summary>
/// <remarks>
/// The provider uses the Aura SDK installed with Armoury Crate or Aura Sync. Only one provider can be started at a time.
/// The devices are read once per connection, devices plugged in later are found after the Aura service is restarted or the provider is started again.
/// </remarks>
public sealed class AsusDeviceProvider : RGBDeviceProvider<AsusDeviceProviderOptions, AsusDeviceDescriptor>
{
    #region Properties & Fields

    // the provider holding the control over the devices
    private static AsusDeviceProvider? _sessionOwner;

    private volatile IAuraSdk2? _sdk;
    private IAuraSyncDeviceCollection? _devices; //HACK DarthAffe 05.04.2021: Due to some researches this might fix the access violation in the asus-sdk

    /// <inheritdoc />
    public override bool SupportsControlHandoff => true;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="AsusDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update loops.</param>
    public AsusDeviceProvider(AsusDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : base("Asus", options ?? new AsusDeviceProviderOptions(), loggerFactory)
    { }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        AsusDeviceProvider? owner = Interlocked.CompareExchange(ref _sessionOwner, this, null);
        if ((owner != null) && (owner != this)) throw new RGBDeviceException("Another AsusDeviceProvider has the control over the Aura devices.");

        try
        {
            // ReSharper disable once SuspiciousTypeConversion.Global
            IAuraSdk2 sdk = (IAuraSdk2)new AuraSdk();
            sdk.SwitchMode();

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
    protected override ValueTask DisconnectSessionAsync(CancellationToken cancellationToken)
    {
        IAuraSdk2? sdk = _sdk;
        _sdk = null;
        _devices = null;

        try { sdk?.ReleaseControl(0); }
        catch { /* at least we tried */ }

        Interlocked.CompareExchange(ref _sessionOwner, null, this);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override IDeviceWatcher<AsusDeviceDescriptor> CreateWatcher() => new EnumerateOnceWatcher<AsusDeviceDescriptor>(EnumerateAsync);

    private ValueTask<ImmutableArray<AsusDeviceDescriptor>> EnumerateAsync(CancellationToken cancellationToken)
    {
        IAuraSdk2 sdk = _sdk ?? throw new InvalidOperationException("The Aura SDK isn't connected.");

        IAuraSyncDeviceCollection devices = sdk.Enumerate(0);
        _devices = devices;

        int count = devices.Count;
        List<AsusSdkDevice> sdkDevices = new(count);
        for (int i = 0; i < count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            sdkDevices.Add(AsusSdkDevice.Read(devices[i]));
        }

        return ValueTask.FromResult(AsusDeviceDescriptor.Describe(Name, sdkDevices, Options.KeyboardExtraLedMappings).ToImmutableArray());
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(AsusDeviceDescriptor descriptor)
    {
        string deviceName = GetDeviceName(descriptor);
        AsusUpdateQueue queue = new(GetUpdateLoop(), descriptor);

        return descriptor.AsusDeviceType switch
        {
            AsusDeviceType.MB_RGB => new AsusMainboardRGBDevice(descriptor, deviceName, queue),
            AsusDeviceType.VGA_RGB => new AsusGraphicsCardRGBDevice(descriptor, deviceName, queue),
            AsusDeviceType.HEADSET_RGB => new AsusHeadsetRGBDevice(descriptor, deviceName, queue),
            AsusDeviceType.DRAM_RGB => new AsusDramRGBDevice(descriptor, deviceName, queue),
            AsusDeviceType.KEYBOARD_RGB => new AsusKeyboardRGBDevice(descriptor, deviceName, queue),
            AsusDeviceType.KEYBOARD_5ZONE_RGB => new AsusKeyboardRGBDevice(descriptor, deviceName, queue),
            AsusDeviceType.NB_KB_RGB => new AsusKeyboardRGBDevice(descriptor, deviceName, queue),
            AsusDeviceType.NB_KB_4ZONE_RGB => new AsusKeyboardRGBDevice(descriptor, deviceName, queue),
            AsusDeviceType.MOUSE_RGB => new AsusMouseRGBDevice(descriptor, deviceName, queue),
            _ => new AsusUnspecifiedRGBDevice(descriptor, deviceName, queue)
        };
    }

    /// <inheritdoc />
    /// <remarks>
    /// The device is only rebound if it's the same model with the same LEDs, otherwise it gets a new device so its device-info and queue fit.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, AsusDeviceDescriptor descriptor) => (device is AsusRGBDevice asusDevice) && asusDevice.TryRebind(descriptor);

    /// <inheritdoc />
    protected override ValueTask ReleaseControlCoreAsync(CancellationToken cancellationToken)
    {
        _sdk?.ReleaseControl(0);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override ValueTask ResumeControlCoreAsync(CancellationToken cancellationToken)
    {
        _sdk?.SwitchMode();
        return ValueTask.CompletedTask;
    }

    #endregion
}

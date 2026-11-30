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
using RGB.NET.Devices.CoolerMaster.Native;

namespace RGB.NET.Devices.CoolerMaster;

/// <inheritdoc />
/// <summary>
/// Represents a device provider responsible for Cooler Master devices.
/// </summary>
/// <remarks>
/// The SDK has no device events, so the devices are polled. It's loaded once per process, so only one provider can be started at a time.
/// </remarks>
public sealed class CoolerMasterDeviceProvider : NativeSdkDeviceProvider<CoolerMasterDeviceProviderOptions, CoolerMasterDeviceDescriptor>
{
    #region Constants

    private static readonly NativeLibraryCandidates LIBRARY_CANDIDATES = new NativeLibraryCandidates()
                                                                         .With(OSPlatform.Windows, Architecture.X64, "x64/CMSDK.dll")
                                                                         .With(OSPlatform.Windows, Architecture.X86, "x86/CMSDK.dll");

    #endregion

    #region Properties & Fields

    // the provider holding the SDK of the process
    private static CoolerMasterDeviceProvider? _sessionOwner;

    private volatile _CoolerMasterSDK? _sdk;

    // the SDK switches the control per device index; a device replaced by a new one is disposed after the new one took the control, so the devices are counted
    private readonly Lock _controlLock = new();
    private readonly Dictionary<CoolerMasterDevicesIndexes, int> _controlledDevices = [];
    private bool _isControlReleased;

    /// <inheritdoc />
    protected override NativeLibraryCandidates LibraryCandidates => LIBRARY_CANDIDATES;

    /// <inheritdoc />
    public override bool SupportsControlHandoff => true;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="CoolerMasterDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update loops.</param>
    public CoolerMasterDeviceProvider(CoolerMasterDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : base("CoolerMaster", options ?? new CoolerMasterDeviceProviderOptions(), loggerFactory)
    { }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        CoolerMasterDeviceProvider? owner = Interlocked.CompareExchange(ref _sessionOwner, this, null);
        if ((owner != null) && (owner != this)) throw new RGBDeviceException("Another CoolerMasterDeviceProvider is using the Cooler Master SDK. The SDK supports only one user per process.");

        try
        {
            // the functions stay valid as long as the library is loaded, so devices rebound after a lost session keep using theirs
            _CoolerMasterSDK? sdk = _sdk;
            if (sdk?.Library != Library)
                sdk = new _CoolerMasterSDK(Library);

            if (sdk.GetSdkVersion() <= 0) throw new RGBDeviceException("The Cooler Master SDK reported no version.");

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
    /// The SDK has no disconnect. The devices give their control back when they are disposed.
    /// </remarks>
    protected override ValueTask DisconnectSessionAsync(CancellationToken cancellationToken)
    {
        // a released control is released again after the next connect
        lock (_controlLock)
            _isControlReleased = false;

        Interlocked.CompareExchange(ref _sessionOwner, null, this);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override IDeviceWatcher<CoolerMasterDeviceDescriptor> CreateWatcher()
        => new PollingWatcher<CoolerMasterDeviceDescriptor>(EnumerateAsync, Options.Watch.PollInterval, Options.TimeProvider);

    private ValueTask<ImmutableArray<CoolerMasterDeviceDescriptor>> EnumerateAsync(CancellationToken cancellationToken)
    {
        _CoolerMasterSDK sdk = _sdk ?? throw new InvalidOperationException("The Cooler Master SDK isn't loaded.");

        ImmutableArray<CoolerMasterDeviceDescriptor>.Builder descriptors = ImmutableArray.CreateBuilder<CoolerMasterDeviceDescriptor>();
        foreach (CoolerMasterDevicesIndexes index in CoolerMasterDeviceDescriptor.SupportedDevices)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!sdk.IsDevicePlugged(index)) continue;

            CoolerMasterPhysicalKeyboardLayout layout = CoolerMasterDeviceDescriptor.GetDeviceType(index) == RGBDeviceType.Keyboard
                                                            ? sdk.GetDeviceLayout(index)
                                                            : CoolerMasterPhysicalKeyboardLayout.UNINIT;

            CoolerMasterDeviceDescriptor? descriptor = CoolerMasterDeviceDescriptor.Describe(Name, index, layout);
            if (descriptor != null)
                descriptors.Add(descriptor);
        }

        return ValueTask.FromResult(descriptors.DrainToImmutable());
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(CoolerMasterDeviceDescriptor descriptor)
    {
        _CoolerMasterSDK sdk = _sdk ?? throw new InvalidOperationException("The Cooler Master SDK isn't loaded.");

        LedMapping<(int row, int column)> ledMapping = descriptor.LedMapping
                                                    ?? throw new RGBDeviceException($"There is no LED mapping for the {descriptor.Model} with the physical layout {descriptor.PhysicalLayout}.");

        if (!TakeControl(sdk, descriptor.DeviceIndex, true)) throw new RGBDeviceException($"The Cooler Master SDK couldn't take the control over the LEDs of the {descriptor.Model}.");

        string deviceName = GetDeviceName(descriptor);
        CoolerMasterUpdateQueue queue = new(GetUpdateLoop(), this, sdk, descriptor.DeviceIndex);

        return descriptor.DeviceType switch
        {
            RGBDeviceType.Keyboard => new CoolerMasterKeyboardRGBDevice(descriptor, deviceName, ledMapping, queue),
            RGBDeviceType.Mouse => new CoolerMasterMouseRGBDevice(descriptor, deviceName, ledMapping, queue),
            _ => throw new InvalidOperationException($"The Cooler Master device type '{descriptor.DeviceType}' isn't supported.")
        };
    }

    /// <inheritdoc />
    /// <remarks>
    /// A replugged device has to be taken over again. The id is the index and a keyboard with another layout gets a new device, so nothing else has to match.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, CoolerMasterDeviceDescriptor descriptor)
        => (device is CoolerMasterRGBDevice) && (_sdk is { } sdk) && TakeControl(sdk, descriptor.DeviceIndex, false);

    /// <inheritdoc />
    /// <remarks>
    /// The devices show their own effects until the control is resumed.
    /// </remarks>
    protected override ValueTask ReleaseControlCoreAsync(CancellationToken cancellationToken)
    {
        SetControlReleased(true);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override ValueTask ResumeControlCoreAsync(CancellationToken cancellationToken)
    {
        SetControlReleased(false);
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Takes the control over the LEDs of the specified device. While the control is released it's only taken when it's resumed.
    /// </summary>
    /// <param name="sdk">The SDK.</param>
    /// <param name="deviceIndex">The index of the device.</param>
    /// <param name="isNewDevice"><c>true</c> if it's taken for a new device; <c>false</c> if it's taken again for an existing one.</param>
    /// <returns><c>true</c> if the control was taken or is released; otherwise, <c>false</c>.</returns>
    private bool TakeControl(_CoolerMasterSDK sdk, CoolerMasterDevicesIndexes deviceIndex, bool isNewDevice)
    {
        lock (_controlLock)
        {
            if (!_isControlReleased && !sdk.EnableLedControl(true, deviceIndex)) return false;

            if (isNewDevice)
                _controlledDevices[deviceIndex] = _controlledDevices.GetValueOrDefault(deviceIndex) + 1;

            return true;
        }
    }

    /// <summary>
    /// Gives the control over the LEDs of the specified device back to the device, once no other device of the provider uses its index.
    /// Called by the queue of the device when it's disposed.
    /// </summary>
    /// <param name="sdk">The SDK.</param>
    /// <param name="deviceIndex">The index of the device.</param>
    internal void ReturnControl(_CoolerMasterSDK sdk, CoolerMasterDevicesIndexes deviceIndex)
    {
        lock (_controlLock)
        {
            int count = _controlledDevices.GetValueOrDefault(deviceIndex) - 1;
            if (count > 0)
            {
                _controlledDevices[deviceIndex] = count;
                return;
            }

            _controlledDevices.Remove(deviceIndex);
            if (!_isControlReleased)
                sdk.EnableLedControl(false, deviceIndex);
        }
    }

    // unplugged devices fail, they are taken over again when they are rebound
    private void SetControlReleased(bool isReleased)
    {
        _CoolerMasterSDK? sdk = _sdk;

        lock (_controlLock)
        {
            if (_isControlReleased == isReleased) return;
            _isControlReleased = isReleased;

            if (sdk == null) return;
            foreach (CoolerMasterDevicesIndexes deviceIndex in _controlledDevices.Keys)
                sdk.EnableLedControl(!isReleased, deviceIndex);
        }
    }

    #endregion
}

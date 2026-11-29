// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.Corsair.Native;

namespace RGB.NET.Devices.Corsair;

/// <inheritdoc />
/// <summary>
/// Represents a device provider responsible for corsair (CUE) devices.
/// </summary>
/// <remarks>
/// The iCUE SDK has one session per process, so only one provider can be started at a time.
/// Devices connected to a channel of an iCUE device, like the fans of a controller, are separate devices.
/// </remarks>
public sealed class CorsairDeviceProvider : NativeSdkDeviceProvider<CorsairDeviceProviderOptions, CorsairDeviceDescriptor>
{
    #region Constants

    private static readonly NativeLibraryCandidates LIBRARY_CANDIDATES = new NativeLibraryCandidates()
                                                                         .With(OSPlatform.Windows, Architecture.X64, "x64/iCUESDK.dll", "x64/iCUESDK.x64_2019.dll", "x64/CUESDK.dll", "x64/CUESDK.x64_2019.dll")
                                                                         .With(OSPlatform.Windows, Architecture.X86, "x86/iCUESDK.dll", "x86/CUESDK_2019.dll");

    #endregion

    #region Properties & Fields

    // the provider holding the session of the process, the callbacks of the SDK go to it
    private static CorsairDeviceProvider? _sessionOwner;

    private readonly CorsairControl _control;

    // the iCUE devices that failed to read, they are logged once per failure streak
    private readonly HashSet<string> _failedDevices = new(StringComparer.Ordinal);

    private volatile _CUESDK? _sdk;
    private volatile TaskCompletionSource? _connecting;
    private volatile bool _isConnected;
    private volatile ChannelWatcher<CorsairDeviceDescriptor>? _watcher;
    private ITimer? _pollTimer;

    /// <inheritdoc />
    protected override NativeLibraryCandidates LibraryCandidates => LIBRARY_CANDIDATES;

    /// <inheritdoc />
    /// <remarks>
    /// The control over every iCUE device is handed back to iCUE.
    /// </remarks>
    public override bool SupportsControlHandoff => true;

    /// <summary>
    /// Gets the details of the last connected SDK-session, <c>null</c> if the provider never connected.
    /// </summary>
    public CorsairSessionDetails? SessionDetails { get; private set; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="CorsairDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update loops.</param>
    public CorsairDeviceProvider(CorsairDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : base("Corsair", options ?? new CorsairDeviceProviderOptions(), loggerFactory)
    {
        _control = new CorsairControl(Options.ExclusiveAccess ? CorsairAccessLevel.ExclusiveLightingControl : CorsairAccessLevel.Shared);
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override async ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        CorsairDeviceProvider? owner = Interlocked.CompareExchange(ref _sessionOwner, this, null);
        if ((owner != null) && (owner != this)) throw new RGBDeviceException("Another CorsairDeviceProvider is connected to iCUE. The SDK supports only one session per process.");

        // the functions stay valid as long as the library is loaded, so devices rebound after a lost session keep using theirs
        _CUESDK? current = _sdk;
        _CUESDK sdk;
        try
        {
            sdk = (current != null) && (current.Library == Library) ? current : new _CUESDK(Library);
        }
        catch
        {
            Interlocked.CompareExchange(ref _sessionOwner, null, this);
            throw;
        }
        _sdk = sdk;

        TaskCompletionSource connecting = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _connecting = connecting;
        _isConnected = false;

        try
        {
            CorsairError error = Connect(sdk);
            if (error != CorsairError.Success) throw new CUEException(error, "Connecting to iCUE failed.");

            try
            {
                await connecting.Task.WaitAsync(Options.ConnectionTimeout, Options.TimeProvider, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException ex)
            {
                throw new RGBDeviceException($"iCUE didn't accept the connection within {Options.ConnectionTimeout}.", ex);
            }

            error = sdk.GetSessionDetails(out _CorsairSessionDetails details);
            if (error != CorsairError.Success) throw new CUEException(error, "Reading the session details failed.");
            SessionDetails = new CorsairSessionDetails(details);

            _control.Connect(sdk);
            lock (_failedDevices)
                _failedDevices.Clear();

            error = SubscribeForEvents(sdk);
            if (error != CorsairError.Success)
                Logger.DeviceEventsUnavailable(Name, error);
        }
        catch
        {
            Disconnect(sdk);
            throw;
        }
        finally
        {
            _connecting = null;
        }
    }

    /// <inheritdoc />
    protected override ValueTask DisconnectSessionAsync(CancellationToken cancellationToken)
    {
        _CUESDK? sdk = _sdk;
        if (sdk != null)
            Disconnect(sdk);

        return ValueTask.CompletedTask;
    }

    private void Disconnect(_CUESDK sdk)
    {
        // the SDK reports the closed session as well, it's no loss
        _isConnected = false;

        Interlocked.Exchange(ref _pollTimer, null)?.Dispose();
        _watcher = null;
        _control.Disconnect();

        sdk.UnsubscribeFromEvents();
        sdk.Disconnect();

        Interlocked.CompareExchange(ref _sessionOwner, null, this);
    }

    private static unsafe CorsairError Connect(_CUESDK sdk) => sdk.Connect(&OnSessionStateChanged);

    private static unsafe CorsairError SubscribeForEvents(_CUESDK sdk) => sdk.SubscribeForEvents(&OnEvent);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe void OnSessionStateChanged(void* context, _CorsairSessionStateChanged* eventData)
    {
        try
        {
            Volatile.Read(ref _sessionOwner)?.OnSessionStateChanged(eventData->state);
        }
        catch { /* nothing may leave a callback of the SDK */ }
    }

    private void OnSessionStateChanged(CorsairSessionState state)
    {
        if (state == CorsairSessionState.Connected)
        {
            _isConnected = true;
            _connecting?.TrySetResult();
        }
        else if (_isConnected)
        {
            _isConnected = false;
            ReportSessionLost(new RGBDeviceException($"The iCUE session ended ({state})."));
        }
        // while connecting the SDK tries again on its own, only a refused connection ends it
        else if (state == CorsairSessionState.ConnectionRefused)
            _connecting?.TrySetException(new RGBDeviceException("iCUE refused the connection."));
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe void OnEvent(void* context, _CorsairEvent* corsairEvent)
    {
        try
        {
            if (corsairEvent->id == CorsairEventId.DeviceConnectionStatusChangedEvent)
                Volatile.Read(ref _sessionOwner)?._watcher?.RequestSnapshot();
        }
        catch { /* nothing may leave a callback of the SDK */ }
    }

    /// <inheritdoc />
    protected override IDeviceWatcher<CorsairDeviceDescriptor> CreateWatcher()
    {
        ChannelWatcher<CorsairDeviceDescriptor> watcher = new(EnumerateAsync);
        _watcher = watcher;

        // the device events aren't verified on every iCUE version, polling finds what they miss
        ITimer? pollTimer = Options.Watch.Enabled
                                ? Options.TimeProvider.CreateTimer(static state => ((ChannelWatcher<CorsairDeviceDescriptor>)state!).RequestSnapshot(), watcher, Options.Watch.PollInterval, Options.Watch.PollInterval)
                                : null;
        Interlocked.Exchange(ref _pollTimer, pollTimer)?.Dispose();

        return watcher;
    }

    private ValueTask<ImmutableArray<CorsairDeviceDescriptor>> EnumerateAsync(CancellationToken cancellationToken)
    {
        _CUESDK sdk = _sdk ?? throw new InvalidOperationException("The iCUE SDK isn't connected.");

        _CorsairDeviceInfo[] devices = ArrayPool<_CorsairDeviceInfo>.Shared.Rent(_CUESDK.CORSAIR_DEVICE_COUNT_MAX);
        try
        {
            CorsairError error = sdk.GetDevices(CorsairDeviceType.All, devices.AsSpan(0, _CUESDK.CORSAIR_DEVICE_COUNT_MAX), out int count);
            if (error != CorsairError.Success) throw new CUEException(error, "Reading the iCUE devices failed.");

            ImmutableArray<CorsairDeviceDescriptor>.Builder descriptors = ImmutableArray.CreateBuilder<CorsairDeviceDescriptor>();
            for (int i = 0; i < count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                CorsairSdkDevice? device = TryRead(sdk, devices[i]);
                if (device != null)
                    descriptors.AddRange(CorsairDeviceDescriptor.Describe(Name, device));
            }

            return ValueTask.FromResult(descriptors.DrainToImmutable());
        }
        finally
        {
            ArrayPool<_CorsairDeviceInfo>.Shared.Return(devices);
        }
    }

    private CorsairSdkDevice? TryRead(_CUESDK sdk, in _CorsairDeviceInfo info)
    {
        string sdkDeviceId = info.id.ToString();
        if (string.IsNullOrWhiteSpace(sdkDeviceId)) return null;

        try
        {
            CorsairSdkDevice device = CorsairSdkDevice.Read(sdk, info);
            lock (_failedDevices)
                _failedDevices.Remove(sdkDeviceId);

            return device;
        }
        // a lost session ends the enumeration, a single broken device doesn't
        catch (CUEException ex) when (ex.Error != CorsairError.NotConnected)
        {
            bool isFirstFailure;
            lock (_failedDevices)
                isFirstFailure = _failedDevices.Add(sdkDeviceId);

            if (isFirstFailure)
                Logger.DeviceReadFailed(ex, Name, info.model.ToString(), sdkDeviceId);

            return null;
        }
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(CorsairDeviceDescriptor descriptor)
    {
        _CUESDK sdk = _sdk ?? throw new InvalidOperationException("The iCUE SDK isn't connected.");
        DeviceUpdateLoop loop = GetUpdateLoop();
        string deviceName = GetDeviceName(descriptor);

        // released by the queue when the device is disposed
        _control.Acquire(descriptor.SdkDeviceId);
        CorsairUpdateQueue queue = new(loop, sdk, _control, descriptor);

        return descriptor.DeviceType switch
        {
            RGBDeviceType.Keyboard => new CorsairKeyboardRGBDevice(descriptor, deviceName, queue),
            RGBDeviceType.Mouse => new CorsairMouseRGBDevice(descriptor, deviceName, queue),
            RGBDeviceType.Headset => new CorsairHeadsetRGBDevice(descriptor, deviceName, queue),
            RGBDeviceType.Mousepad => new CorsairMousepadRGBDevice(descriptor, deviceName, queue),
            RGBDeviceType.HeadsetStand => new CorsairHeadsetStandRGBDevice(descriptor, deviceName, queue),
            RGBDeviceType.DRAM => new CorsairMemoryRGBDevice(descriptor, deviceName, queue),
            RGBDeviceType.Mainboard => new CorsairMainboardRGBDevice(descriptor, deviceName, queue),
            RGBDeviceType.GraphicsCard => new CorsairGraphicsCardRGBDevice(descriptor, deviceName, queue),
            RGBDeviceType.LedStripe when descriptor is { CorsairDeviceType: CorsairDeviceType.Touchbar, ChannelDeviceType: null } => new CorsairTouchbarRGBDevice(descriptor, deviceName, queue),
            RGBDeviceType.LedStripe => new CorsairLedStripRGBDevice(descriptor, deviceName, queue),
            RGBDeviceType.Cooler => new CorsairCoolerRGBDevice(descriptor, deviceName, queue),
            RGBDeviceType.GameController => new CorsairGameControllerRGBDevice(descriptor, deviceName, queue),
            RGBDeviceType.Fan => new CorsairFanRGBDevice(descriptor, deviceName, queue),
            _ => new CorsairUnknownRGBDevice(descriptor, deviceName, queue)
        };
    }

    /// <inheritdoc />
    /// <remarks>
    /// The device is only rebound if it's the same model with the same SDK id and the same LEDs, otherwise it gets a new device so its device-info fits.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, CorsairDeviceDescriptor descriptor)
    {
        if ((device is not CorsairRGBDevice corsairDevice)
         || (corsairDevice.DeviceInfo.Model != descriptor.Model)
         || (corsairDevice.DeviceInfo.DeviceId != descriptor.SdkDeviceId)
         || !corsairDevice.HasSameLeds(descriptor))
            return false;

        // the control is gone with a lost session or another application taking it
        _control.Refresh(descriptor.SdkDeviceId);
        return true;
    }

    /// <inheritdoc />
    protected override ValueTask ReleaseControlCoreAsync(CancellationToken cancellationToken)
    {
        _control.ReleaseAll();
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override ValueTask ResumeControlCoreAsync(CancellationToken cancellationToken)
    {
        _control.ResumeAll();
        return ValueTask.CompletedTask;
    }

    #endregion
}

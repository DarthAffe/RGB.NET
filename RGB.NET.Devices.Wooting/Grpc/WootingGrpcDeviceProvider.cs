// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using WootingRgbSdk;

namespace RGB.NET.Devices.Wooting;

/// <inheritdoc />
/// <summary>
/// Represents a device provider responsible for Wooting devices, using the Wooting RGB gRPC-service.
/// </summary>
/// <remarks>
/// The service has no device events, so the devices are polled. A service that can't be reached ends the session, which is connected again.
/// </remarks>
public sealed class WootingGrpcDeviceProvider : RGBDeviceProvider<WootingGrpcDeviceProviderOptions, WootingGrpcDeviceDescriptor>
{
    #region Properties & Fields

    private readonly Func<CallInvoker>? _createCallInvoker;

    private readonly Lock _lock = new();
    private GrpcChannel? _channel;
    private volatile RgbSdkService.RgbSdkServiceClient? _client;
    private volatile int _session;

    // the service takes the control per device, so it's taken and given back per device
    private readonly Lock _controlLock = new();
    private bool _isControlReleased;

    /// <inheritdoc />
    public override bool SupportsControlHandoff => true;

    /// <summary>
    /// Gets the number of the current session. The ids of the devices are only valid in the session they were reported in.
    /// </summary>
    internal int Session => _session;

    /// <summary>
    /// Gets the client of the current session.
    /// </summary>
    /// <exception cref="InvalidOperationException">The provider isn't connected.</exception>
    internal RgbSdkService.RgbSdkServiceClient Client => _client ?? throw new InvalidOperationException("The provider isn't connected to the Wooting RGB service.");

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="WootingGrpcDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update loops.</param>
    public WootingGrpcDeviceProvider(WootingGrpcDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : this(options, loggerFactory, null)
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="WootingGrpcDeviceProvider"/> class sending its calls through the specified invokers, one per session.
    /// </summary>
    internal WootingGrpcDeviceProvider(WootingGrpcDeviceProviderOptions? options, ILoggerFactory? loggerFactory, Func<CallInvoker>? createCallInvoker)
        : base("WootingGrpc", options ?? new WootingGrpcDeviceProviderOptions(), loggerFactory)
    {
        this._createCallInvoker = createCallInvoker;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        GrpcChannel? channel = null;
        CallInvoker callInvoker;
        if (_createCallInvoker != null)
            callInvoker = _createCallInvoker();
        else
        {
            channel = GrpcChannel.ForAddress(Options.Address);
            callInvoker = channel.CreateCallInvoker();
        }

        GrpcChannel? old;
        lock (_lock)
        {
            old = _channel;
            _channel = channel;
            _client = new RgbSdkService.RgbSdkServiceClient(callInvoker);
            _session++;
        }

        old?.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override ValueTask DisconnectSessionAsync(CancellationToken cancellationToken)
    {
        GrpcChannel? channel;
        lock (_lock)
        {
            channel = _channel;
            _channel = null;
            _client = null;
        }

        // a released control is released again after the next connect
        lock (_controlLock)
            _isControlReleased = false;

        channel?.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Creates the options of a call, with the deadline set by <see cref="WootingGrpcDeviceProviderOptions.RequestTimeout"/>.
    /// </summary>
    /// <param name="cancellationToken">The token to cancel the call.</param>
    /// <returns>The options.</returns>
    internal CallOptions CreateCallOptions(CancellationToken cancellationToken = default)
        => new(deadline: Options.RequestTimeout == Timeout.InfiniteTimeSpan ? null : DateTime.UtcNow + Options.RequestTimeout, cancellationToken: cancellationToken);

    /// <inheritdoc />
    protected override IDeviceWatcher<WootingGrpcDeviceDescriptor> CreateWatcher()
        => new PollingWatcher<WootingGrpcDeviceDescriptor>(EnumerateAsync, Options.Watch.PollInterval, Options.TimeProvider);

    private async ValueTask<ImmutableArray<WootingGrpcDeviceDescriptor>> EnumerateAsync(CancellationToken cancellationToken)
    {
        RgbGetConnectedDevicesResponse response = await Client.GetConnectedDevicesAsync(new RgbGetConnectedDevicesRequest(), CreateCallOptions(cancellationToken)).ResponseAsync.ConfigureAwait(false);
        return WootingGrpcDeviceDescriptor.Describe(Name, response.Devices);
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(WootingGrpcDeviceDescriptor descriptor)
    {
        LedMapping<(int row, int column)> ledMapping = descriptor.LedMapping
                                                    ?? throw new RGBDeviceException($"The Wooting device type {descriptor.WootingDeviceType} of the {descriptor.Model} isn't supported.");

        TakeControl(descriptor.ServiceId);

        string deviceName = GetDeviceName(descriptor with { Model = descriptor.GetShortModel() });
        WootingGrpcUpdateQueue queue = new(GetUpdateLoop(), this, descriptor.ServiceId);

        return descriptor.DeviceType == RGBDeviceType.Keypad
                   ? new WootingKeypadRGBDevice(descriptor, deviceName, ledMapping, queue)
                   : new WootingKeyboardRGBDevice(descriptor, deviceName, ledMapping, queue);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The service might report another id for a returning device, so it's taken over again with the reported one.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, WootingGrpcDeviceDescriptor descriptor)
    {
        if (device is not WootingRGBDevice { DeviceQueue: WootingGrpcUpdateQueue queue }) return false;

        TakeControl(descriptor.ServiceId);
        queue.Bind(descriptor.ServiceId);
        return true;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The service restores the colors of the devices until the control is resumed.
    /// </remarks>
    protected override ValueTask ReleaseControlCoreAsync(CancellationToken cancellationToken)
    {
        lock (_controlLock)
        {
            _isControlReleased = true;

            foreach (IRGBDevice device in Devices)
                if (device is WootingRGBDevice { DeviceQueue: WootingGrpcUpdateQueue { IsBound: true } queue })
                    Close(queue.ServiceId);
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override ValueTask ResumeControlCoreAsync(CancellationToken cancellationToken)
    {
        lock (_controlLock)
        {
            foreach (IRGBDevice device in Devices)
                if (device is WootingRGBDevice { DeviceQueue: WootingGrpcUpdateQueue { IsBound: true } queue })
                    Client.Initialize(new RgbInitializeRequest { Id = queue.ServiceId }, CreateCallOptions(cancellationToken));

            _isControlReleased = false;
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Takes the control over the specified device, unless the control is released.
    /// </summary>
    /// <param name="serviceId">The id the service uses for the device.</param>
    private void TakeControl(ulong serviceId)
    {
        lock (_controlLock)
            if (!_isControlReleased)
                Client.Initialize(new RgbInitializeRequest { Id = serviceId }, CreateCallOptions());
    }

    /// <summary>
    /// Gives the control over the specified device back to the service, unless it's already released. Called by the queue of the device when it's disposed.
    /// </summary>
    /// <param name="serviceId">The id the service uses for the device.</param>
    internal void ReturnControl(ulong serviceId)
    {
        lock (_controlLock)
            if (!_isControlReleased)
                Close(serviceId);
    }

    private void Close(ulong serviceId)
    {
        try
        {
            _client?.Close(new RgbCloseRequest { Id = serviceId }, CreateCallOptions());
        }
        // a device or service that's gone has nothing to restore
        catch (RpcException) { }
        catch (InvalidOperationException) { }
    }

    #endregion
}

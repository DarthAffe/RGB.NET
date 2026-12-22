// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.DynamicLighting;

/// <inheritdoc />
/// <summary>
/// Represents a device-provider responsible for the Dynamic Lighting (HID LampArray) devices of Windows.
/// </summary>
/// <remarks>
/// Windows only lets packaged apps control these devices in the background, so the provider controls them through the RGB.NET Dynamic Lighting Proxy.
/// It connects to the proxy over its named pipe and claims every device it loads. Devices another app claimed in the proxy are loaded once it lets go of them.
/// The devices are loaded without waiting for their claim, they show their colors once the proxy answered it.
/// Releasing the control gives the devices back to the proxy, which hands them to Windows.
/// </remarks>
public sealed class DynamicLightingDeviceProvider : RGBDeviceProvider<DynamicLightingDeviceProviderOptions, DynamicLightingDeviceDescriptor>, IProxyClientHandler
{
    #region Constants

    private static readonly TimeSpan NOT_SHOWN_DELAY = TimeSpan.FromSeconds(10);

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();

    // They outlive the session, so rebound devices write to the handles of the new one
    private readonly Dictionary<DeviceId, DynamicLightingBinding> _bindings = [];

    private readonly HashSet<int> _reportedHandles = [];

    private volatile ProxyClient? _client;
    private volatile ChannelWatcher<DynamicLightingDeviceDescriptor>? _watcher;
    private volatile bool _isControlReleased;

    private CancellationToken _stopToken;

    /// <inheritdoc />
    public override bool SupportsControlHandoff => true;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="DynamicLightingDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update-loops.</param>
    public DynamicLightingDeviceProvider(DynamicLightingDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : base(options?.Name ?? DynamicLightingDeviceProviderOptions.DEFAULT_NAME, options ?? new DynamicLightingDeviceProviderOptions(), loggerFactory)
    { }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override async ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        ProxyClient client = await ProxyClient.ConnectAsync(Options.PipeName, Options.ClientName, Options.ConnectTimeout, Options.RequestTimeout, Options.ClaimTimeout,
                                                            Options.TimeProvider, this, cancellationToken).ConfigureAwait(false);

        lock (_lock)
        {
            _reportedHandles.Clear();

            // A stop ends a released control, after a lost session it is released again before the enumeration
            _isControlReleased = false;
        }

        _stopToken = cancellationToken;
        Logger.ProxyConnected(Name, client.ProxyVersion, Options.PipeName);

        // Full fence, otherwise the check below and the one in OnClosed could both miss a close
        Interlocked.Exchange(ref _client, client);

        // A close before the client was set was not reported
        if (client.IsClosed)
            ReportSessionLost(new IOException("The connection to the Dynamic Lighting proxy was closed right after it was opened."));
    }

    /// <inheritdoc />
    protected override async ValueTask DisconnectSessionAsync(CancellationToken cancellationToken)
    {
        ProxyClient? client = _client;
        _client = null;
        _watcher = null;

        lock (_lock)
            foreach (DynamicLightingBinding binding in _bindings.Values)
            {
                binding.Claim = null;
                ResetShown(binding);
            }

        // The proxy releases the claims of a closed session
        if (client != null)
            await client.DisposeAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override IDeviceWatcher<DynamicLightingDeviceDescriptor> CreateWatcher()
    {
        ChannelWatcher<DynamicLightingDeviceDescriptor> watcher = new(EnumerateAsync);
        _watcher = watcher;
        return watcher;
    }

    private ValueTask<ImmutableArray<DynamicLightingDeviceDescriptor>> EnumerateAsync(CancellationToken cancellationToken)
    {
        ProxyClient client = _client ?? throw new InvalidOperationException("The Dynamic Lighting proxy is not connected.");

        ImmutableArray<DynamicLightingDeviceDescriptor>.Builder descriptors = ImmutableArray.CreateBuilder<DynamicLightingDeviceDescriptor>();
        foreach (ProxyDevice device in client.GetDevices())
            if (Describe(device) is { } descriptor)
                descriptors.Add(descriptor);

        return ValueTask.FromResult(descriptors.DrainToImmutable());
    }

    private DynamicLightingDeviceDescriptor? Describe(ProxyDevice device)
    {
        if (device.Owner is { You: false } owner)
        {
            if (Report(device.Device))
                Logger.DeviceClaimedElsewhere(Name, device.Name, owner.Client);

            return null;
        }

        DynamicLightingDeviceDescriptor? descriptor = DynamicLightingDeviceDescriptor.Create(Name, device);
        if ((descriptor == null) && Report(device.Device))
            Logger.DeviceSkipped(Name, device.Name);

        return descriptor;
    }

    private bool Report(int handle)
    {
        lock (_lock)
            return _reportedHandles.Add(handle);
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(DynamicLightingDeviceDescriptor descriptor)
    {
        ProxyClient client = _client ?? throw new InvalidOperationException("The Dynamic Lighting proxy is not connected.");
        DynamicLightingBinding binding = Bind(descriptor);

        DynamicLightingUpdateQueue queue = new(GetUpdateLoop(), binding, descriptor.LampCount);
        DynamicLightingRGBDevice device = new(descriptor, GetDeviceName(descriptor), queue);

        if (descriptor.MinUpdateInterval > TimeSpan.Zero)
            device.MinUpdateInterval = descriptor.MinUpdateInterval;

        // Claimed when the control is resumed
        if (!_isControlReleased)
            StartClaim(client, descriptor.Id, binding, queue);

        return device;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The device is only rebound if it has the same name, otherwise it gets a new device.
    /// Other LEDs or lamps give another <see cref="DeviceDescriptor.LedSignature"/>, so such a device is replaced before.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, DynamicLightingDeviceDescriptor descriptor)
    {
        // Windows names a new device generically until it read its strings
        if ((device is not DynamicLightingRGBDevice dynamicLightingDevice) || (dynamicLightingDevice.DeviceInfo.Model != descriptor.Model)) return false;

        ProxyClient client = _client ?? throw new InvalidOperationException("The Dynamic Lighting proxy is not connected.");
        DynamicLightingBinding binding = Bind(descriptor);
        binding.Claim = null;

        if (!_isControlReleased)
            StartClaim(client, descriptor.Id, binding, dynamicLightingDevice.DynamicLightingQueue);

        return true;
    }

    private DynamicLightingBinding Bind(DynamicLightingDeviceDescriptor descriptor)
    {
        lock (_lock)
        {
            if (_bindings.TryGetValue(descriptor.Id, out DynamicLightingBinding? binding))
                binding.Handle = descriptor.Handle;
            else
                _bindings.Add(descriptor.Id, binding = new DynamicLightingBinding(descriptor.Handle));

            return binding;
        }
    }

    // Not awaited, the proxy only answers once Windows handed the device over, which can take seconds
    private void StartClaim(ProxyClient client, DeviceId id, DynamicLightingBinding binding, DynamicLightingUpdateQueue queue)
    {
        (int handle, int generation) = BeginClaim(binding);
        _ = ClaimInBackgroundAsync(client, id, binding, queue, handle, generation, _stopToken);
    }

    private async Task ClaimInBackgroundAsync(ProxyClient client, DeviceId id, DynamicLightingBinding binding, DynamicLightingUpdateQueue queue, int handle, int generation,
                                              CancellationToken stopToken)
    {
        try
        {
            await ClaimAsync(client, binding, queue, handle, generation, stopToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stopToken.IsCancellationRequested) { /* the provider stops, the devices are removed */ }
        catch (IOException ex) when (ex is not DynamicLightingProxyException) { /* the closed connection reports the lost session itself */ }
        catch (Exception ex)
        {
            // Connected again once the proxy offers it, like after a resume
            Logger.DeviceNotClaimed(ex, Name, id);
            if (client == _client)
                _watcher?.Depart(id);
        }
    }

    private (int Handle, int Generation) BeginClaim(DynamicLightingBinding binding)
    {
        lock (_lock)
            return (binding.Handle, ++binding.ClaimGeneration);
    }

    private async Task ClaimAsync(ProxyClient client, DynamicLightingBinding binding, DynamicLightingUpdateQueue queue, int handle, int generation, CancellationToken cancellationToken)
    {
        try
        {
            // Claims wait for each other, one that was released or replaced in the meantime is not sent anymore
            if (!await client.ClaimAsync(handle, () => IsClaimWanted(client, binding, handle, generation), cancellationToken).ConfigureAwait(false))
                return;
        }
        catch (DynamicLightingProxyException ex) when (ex.Code == "unknownDevice")
        {
            // Unplugged right after it was added, the proxy reports the removal as well
            Logger.DeviceGoneBeforeClaim(Name, handle);
            return;
        }

        bool isReleased;
        lock (_lock)
        {
            // Another session dropped the claim already, the handle is gone, or a newer claim covers this one
            if ((client != _client) || (binding.Handle != handle) || (binding.ClaimGeneration != generation)) return;

            isReleased = _isControlReleased;
            if (!isReleased)
                binding.Claim = new DynamicLightingBinding.Target(client, handle);
        }

        if (!isReleased)
        {
            queue.OnClaimed();
            return;
        }

        // Released while the proxy answered, the release did not see this claim yet
        await client.ReleaseAsync(handle, CancellationToken.None).ConfigureAwait(false);
    }

    private bool IsClaimWanted(ProxyClient client, DynamicLightingBinding binding, int handle, int generation)
    {
        lock (_lock)
            return !_isControlReleased && (client == _client) && (binding.Handle == handle) && (binding.ClaimGeneration == generation);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The proxy gives the devices back to Windows, which shows its own effect on them, or to another app that claims them.
    /// The token is not passed on to the proxy, a release that stopped halfway would leave devices without a claim.
    /// The requests are sent one after another, so the release waits for a claim the proxy is answering, up to <see cref="DynamicLightingDeviceProviderOptions.ClaimTimeout"/>.
    /// Claims that were not sent yet are dropped.
    /// </remarks>
    protected override async ValueTask ReleaseControlCoreAsync(CancellationToken cancellationToken)
    {
        // Claims answered from now on are released by the claim itself
        List<DynamicLightingBinding.Target> claims = [];
        lock (_lock)
        {
            _isControlReleased = true;
            foreach (DynamicLightingBinding binding in _bindings.Values)
            {
                if (binding.Claim is not { } claim) continue;

                binding.Claim = null;
                ResetShown(binding);
                claims.Add(claim);
            }
        }

        try
        {
            // Not canceled halfway, the released devices would be connected again without a claim, the requests time out anyway
            foreach (DynamicLightingBinding.Target claim in claims)
                if (claim.Client == _client)
                    await claim.Client.ReleaseAsync(claim.Handle, CancellationToken.None).ConfigureAwait(false);
        }
        catch
        {
            _isControlReleased = false;
            throw;
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// A device another app claimed in the meantime is disconnected until it is free again.
    /// Like the release, the requests to the proxy are not canceled by the token.
    /// </remarks>
    protected override async ValueTask ResumeControlCoreAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
            _isControlReleased = false;

        try
        {
            ProxyClient? client = _client;
            if (client == null) return;

            foreach (IRGBDevice device in Devices)
            {
                if ((device.ConnectionState != DeviceConnectionState.Suspended) || (device is not DynamicLightingRGBDevice dynamicLightingDevice)
                 || (GetBinding(device.Id) is not { Claim: null } binding)) continue;

                (int handle, int generation) = BeginClaim(binding);
                try
                {
                    // Not canceled halfway either, the claimed devices would stay suspended
                    await ClaimAsync(client, binding, dynamicLightingDevice.DynamicLightingQueue, handle, generation, CancellationToken.None).ConfigureAwait(false);
                }
                catch (DynamicLightingProxyException ex)
                {
                    Logger.DeviceNotReclaimed(ex, Name, device.Id);
                    _watcher?.Depart(device.Id);
                }
            }
        }
        catch
        {
            _isControlReleased = true;
            throw;
        }
    }

    private DynamicLightingBinding? GetBinding(DeviceId id)
    {
        lock (_lock)
            return _bindings.GetValueOrDefault(id);
    }

    void IProxyClientHandler.OnDeviceAdded(ProxyClient client, ProxyDevice device)
    {
        if (client != _client) return;

        if (Describe(device) is { } descriptor)
            _watcher?.Arrive(descriptor);
    }

    void IProxyClientHandler.OnDeviceRemoved(ProxyClient client, ProxyDevice device)
    {
        if (client != _client) return;

        DeviceId id = DynamicLightingDeviceDescriptor.GetId(Name, device.Id);
        lock (_lock)
        {
            if (_bindings.TryGetValue(id, out DynamicLightingBinding? binding) && (binding.Handle == device.Device))
            {
                binding.ClaimGeneration++;
                binding.Claim = null;
                ResetShown(binding);
            }
        }

        _watcher?.Depart(id);
    }

    void IProxyClientHandler.OnDeviceChanged(ProxyClient client, ProxyDevice device)
    {
        if (client != _client) return;

        switch (device.Owner)
        {
            // Another app let go of it, or it is one of ours that was released
            case null:
                lock (_lock)
                    _reportedHandles.Remove(device.Device);

                if (Describe(device) is { } descriptor)
                    _watcher?.Arrive(descriptor);
                break;

            case { You: true }:
                UpdateShown(device);
                break;
        }
    }

    private void UpdateShown(ProxyDevice device)
    {
        DeviceId id = DynamicLightingDeviceDescriptor.GetId(Name, device.Id);
        bool? isShown = device.Available;
        bool isLogged;
        lock (_lock)
        {
            if (!_bindings.TryGetValue(id, out DynamicLightingBinding? binding) || (binding.Handle != device.Device) || (binding.IsShown == isShown)) return;

            isLogged = (isShown != null) && ((binding.IsShown != null) || (isShown == false));
            binding.IsShown = isShown;

            if (isShown == false)
            {
                ITimer? timer = null;
                timer = Options.TimeProvider.CreateTimer(_ => OnNotShown(id, binding, timer), null, NOT_SHOWN_DELAY, Timeout.InfiniteTimeSpan);
                binding.NotShownTimer?.Dispose();
                binding.NotShownTimer = timer;
            }
            else
            {
                binding.NotShownTimer?.Dispose();
                binding.NotShownTimer = null;
            }
        }

        if (isLogged)
            Logger.DeviceShownChanged(id, Name, isShown == true);
    }

    private void OnNotShown(DeviceId id, DynamicLightingBinding binding, ITimer? timer)
    {
        lock (_lock)
        {
            if ((timer == null) || (binding.NotShownTimer != timer)) return;

            binding.NotShownTimer = null;
            timer.Dispose();
        }

        Logger.DeviceNotShown(id, Name, NOT_SHOWN_DELAY.TotalSeconds);
    }

    // Called under the lock
    private static void ResetShown(DynamicLightingBinding binding)
    {
        binding.IsShown = null;
        binding.NotShownTimer?.Dispose();
        binding.NotShownTimer = null;
    }

    void IProxyClientHandler.OnError(ProxyClient client, ProxyMessage error)
    {
        if (client != _client) return;

        // Colors that crossed a replug or a release
        if (error.Code is "unknownDevice" or "notClaimed") return;

        Logger.ColorsRejected(Name, error.Device, error.Code, error.Message);
    }

    void IProxyClientHandler.OnClosed(ProxyClient client, Exception reason)
    {
        if (client == _client)
            ReportSessionLost(reason);
    }

    #endregion
}

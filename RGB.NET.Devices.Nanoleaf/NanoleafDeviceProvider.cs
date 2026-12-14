// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Nanoleaf;

/// <inheritdoc />
/// <summary>
/// Represents a device-provider responsible for Nanoleaf-devices.
/// </summary>
/// <remarks>
/// The devices are configured in <see cref="NanoleafDeviceProviderOptions.DeviceDefinitions"/> and checked through the Nanoleaf Open API every <see cref="DeviceWatchOptions.PollInterval"/>.
/// The colors are streamed through the external control of the Open API. Devices that are off are switched on when it starts.
/// When the control is released or the provider stops the devices show their previous effect again and are switched off if they were.
/// </remarks>
public sealed class NanoleafDeviceProvider : RGBDeviceProvider<NanoleafDeviceProviderOptions, NanoleafDeviceDescriptor>
{
    #region Constants

    // The devices keep their colors, it repairs frames that got lost
    private static readonly TimeSpan HEARTBEAT_INTERVAL = TimeSpan.FromSeconds(1);

    // The Open API allows no more than 10 frames per second
    private static readonly TimeSpan MIN_UPDATE_INTERVAL = TimeSpan.FromMilliseconds(100);

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly ImmutableArray<(NanoleafDeviceDefinition Definition, Uri ApiAddress)> _definitions;

    // They outlive the devices, so the effect shown before can be selected again after a device is gone
    private readonly Dictionary<DeviceId, NanoleafTarget> _targets = [];
    private readonly Dictionary<DeviceId, int> _loopGroups = [];

    private readonly HashSet<string> _unreachable = new(StringComparer.Ordinal);
    private readonly HashSet<string> _duplicates = new(StringComparer.Ordinal);
    private readonly HashSet<string> _startFailures = new(StringComparer.Ordinal);

    private volatile HttpClient? _client;
    private CancellationTokenSource? _session;
    private volatile bool _isControlHeld = true;

    /// <inheritdoc />
    public override bool SupportsControlHandoff => true;

    /// <inheritdoc />
    protected override TimeSpan DefaultMinUpdateInterval => MIN_UPDATE_INTERVAL;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="NanoleafDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update-loops.</param>
    public NanoleafDeviceProvider(NanoleafDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : base("Nanoleaf", options ?? new NanoleafDeviceProviderOptions(), loggerFactory)
    {
        _definitions = [.. Options.DeviceDefinitions.Select(x => NanoleafAPI.TryGetBaseAddress(x.Address, out Uri baseAddress)
                                                                     ? (x, NanoleafAPI.GetApiAddress(baseAddress, x.AuthToken))
                                                                     : throw new ArgumentException($"Invalid device address '{x.Address}'."))];
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        HttpClient client = new() { Timeout = Options.RequestTimeout };

        CancellationTokenSource? previous;
        lock (_lock)
        {
            previous = _session;
            _session = new CancellationTokenSource();
        }

        previous?.Cancel();
        previous?.Dispose();

        // A stop ends a release, the base hands the control back with the next start
        _isControlHeld = true;

        Interlocked.Exchange(ref _client, client)?.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override async ValueTask DisconnectSessionAsync(CancellationToken cancellationToken)
    {
        _isControlHeld = false;

        CancellationTokenSource? session;
        lock (_lock)
        {
            session = _session;
            _session = null;
        }

        // Starts of the external control that are still running end first
        if (session != null)
            await session.CancelAsync().ConfigureAwait(false);

        HttpClient? client = _client;
        if (client != null)
            await StopExternalControlAsync(client).ConfigureAwait(false);

        Interlocked.Exchange(ref _client, null)?.Dispose();
        session?.Dispose();
    }

    /// <inheritdoc />
    protected override IDeviceWatcher<NanoleafDeviceDescriptor> CreateWatcher()
        // The id and the panels are only known once a device answered, so the devices are probed in every poll
        => new PollingWatcher<NanoleafDeviceDescriptor>(EnumerateAsync, Options.Watch.PollInterval, Options.TimeProvider);

    private async ValueTask<ImmutableArray<NanoleafDeviceDescriptor>> EnumerateAsync(CancellationToken cancellationToken)
    {
        HttpClient client = _client ?? throw new InvalidOperationException("The provider is not connected.");

        Task<NanoleafDeviceDescriptor?>[] probes = new Task<NanoleafDeviceDescriptor?>[_definitions.Length];
        for (int i = 0; i < probes.Length; i++)
            probes[i] = ProbeAsync(client, _definitions[i].Definition, _definitions[i].ApiAddress, cancellationToken);

        NanoleafDeviceDescriptor?[] found = await Task.WhenAll(probes).ConfigureAwait(false);

        // The same device configured twice (e.g. by name and by IP) is only loaded once
        Dictionary<DeviceId, NanoleafDeviceDescriptor> present = [];
        ImmutableArray<NanoleafDeviceDescriptor>.Builder descriptors = ImmutableArray.CreateBuilder<NanoleafDeviceDescriptor>(found.Length);
        foreach (NanoleafDeviceDescriptor? descriptor in found)
        {
            if (descriptor == null) continue;

            if (!present.TryAdd(descriptor.Id, descriptor))
            {
                ReportDuplicate(present[descriptor.Id], descriptor);
                continue;
            }

            descriptors.Add(descriptor);
        }

        List<NanoleafTarget> retries = [];
        lock (_lock)
            foreach ((DeviceId id, NanoleafTarget target) in _targets)
            {
                target.IsReachable = present.TryGetValue(id, out NanoleafDeviceDescriptor? descriptor);
                if (descriptor == null) continue;

                // The stream goes to the device, so it is started again at the new address
                if (target.Update(descriptor.ApiAddress, descriptor.IPAddress))
                    target.IsStartRequested = true;

                // A start that failed is tried again
                if (target.IsStartRequested && target.HasDevice)
                    retries.Add(target);
            }

        foreach (NanoleafTarget target in retries)
            OnStartRequested(target);

        return descriptors.DrainToImmutable();
    }

    private async Task<NanoleafDeviceDescriptor?> ProbeAsync(HttpClient client, NanoleafDeviceDefinition definition, Uri apiAddress, CancellationToken cancellationToken)
    {
        try
        {
            NanoleafInfo info = await NanoleafAPI.GetInfoAsync(client, apiAddress, cancellationToken).ConfigureAwait(false);
            IPAddress address = await NanoleafAPI.ResolveAsync(apiAddress, cancellationToken).ConfigureAwait(false);

            NanoleafDeviceDescriptor descriptor = new(Name, definition, info, apiAddress, address);
            if (descriptor.PanelCount == 0) throw new InvalidDataException("The device reported no lit panels.");

            lock (_lock)
                _unreachable.Remove(definition.Address);

            return descriptor;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            bool isNew;
            lock (_lock)
                isNew = _unreachable.Add(definition.Address);

            if (isNew)
                Logger.DeviceUnreachable(ex, Name, definition.Address);

            return null;
        }
    }

    private void OnStartRequested(NanoleafTarget target)
    {
        if (!_isControlHeld) return;

        CancellationToken cancellationToken;
        lock (_lock)
        {
            if (_session == null) return;
            cancellationToken = _session.Token;
        }

        // Called from the poll and the update-loops, which do not wait for the requests
        _ = Task.Run(() => StartExternalControlAsync(target, cancellationToken), CancellationToken.None);
    }

    private async Task StartExternalControlAsync(NanoleafTarget target, CancellationToken cancellationToken)
    {
        try
        {
            await target.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            // Started by an earlier request, or the control was released since
            if (!target.IsStartRequested || !_isControlHeld) return;

            HttpClient? client = _client;
            if (client == null) return;

            // Cleared first, so a device that is gone meanwhile is started again
            target.IsStartRequested = false;
            try
            {
                Uri apiAddress = target.ApiAddress;
                target.PreviousState ??= NanoleafPreviousState.From(await NanoleafAPI.GetInfoAsync(client, apiAddress, cancellationToken).ConfigureAwait(false));

                await NanoleafAPI.SetPowerAsync(client, apiAddress, true, cancellationToken).ConfigureAwait(false);
                IPEndPoint endPoint = await NanoleafAPI.StartExternalControlAsync(client, apiAddress, cancellationToken).ConfigureAwait(false)
                                   ?? new IPEndPoint(target.IPAddress, NanoleafAPI.STREAM_PORT);

                target.StartStream(endPoint);
            }
            catch
            {
                target.IsStartRequested = true;
                throw;
            }

            lock (_lock)
                _startFailures.Remove(target.Address);
        }
        catch (Exception ex)
        {
            if (cancellationToken.IsCancellationRequested) return;

            bool isNew;
            lock (_lock)
                isNew = _startFailures.Add(target.Address);

            if (isNew)
                Logger.ExternalControlFailed(ex, Name, target.Address);
        }
        finally
        {
            target.Gate.Release();
        }
    }

    private async Task StopExternalControlAsync(HttpClient client)
    {
        NanoleafTarget[] targets;
        lock (_lock)
            targets = [.. _targets.Values];

        await Task.WhenAll(targets.Select(x => StopExternalControlAsync(client, x))).ConfigureAwait(false);
    }

    private async Task StopExternalControlAsync(HttpClient client, NanoleafTarget target)
    {
        // Not cancelled, a release that stops halfway would leave the device in neither state
        await target.Gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            target.StopStream();
            target.IsStartRequested = true;

            // A device that is gone lost the external control, it shows its own effect once it is back
            NanoleafPreviousState? previous = target.PreviousState;
            if ((previous == null) || !target.IsReachable) return;

            await previous.RestoreAsync(client, target.ApiAddress, CancellationToken.None).ConfigureAwait(false);
            target.PreviousState = null;
        }
        catch (Exception ex)
        {
            Logger.RestoreFailed(ex, Name, target.Address);
        }
        finally
        {
            target.Gate.Release();
        }
    }

    private void ReportDuplicate(NanoleafDeviceDescriptor first, NanoleafDeviceDescriptor duplicate)
    {
        bool isNew;
        lock (_lock)
            isNew = _duplicates.Add(duplicate.Address);

        if (isNew)
            Logger.DuplicateDevice(Name, first.Id.ToString(), first.Address, duplicate.Address);
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(NanoleafDeviceDescriptor descriptor)
    {
        NanoleafTarget target;
        int group;
        lock (_lock)
        {
            if (_targets.TryGetValue(descriptor.Id, out NanoleafTarget? known))
            {
                known.Update(descriptor.ApiAddress, descriptor.IPAddress);
                target = known;
            }
            else
            {
                target = new NanoleafTarget(descriptor.Address, descriptor.ApiAddress, descriptor.IPAddress, OnStartRequested);
                _targets.Add(descriptor.Id, target);
            }

            target.IsReachable = true;

            if (!_loopGroups.TryGetValue(descriptor.Id, out group))
            {
                group = _loopGroups.Count;
                _loopGroups.Add(descriptor.Id, group);
            }
        }

        if (descriptor.ReportedPanelCount > descriptor.PanelCount)
            Logger.TooManyPanels(Name, descriptor.Address, descriptor.ReportedPanelCount, NanoleafDeviceDescriptor.MAX_PANELS);

        DeviceUpdateLoop loop = GetUpdateLoop(group);
        loop.HeartbeatInterval = HEARTBEAT_INTERVAL;

        NanoleafRGBDevice device = new(descriptor, GetDeviceName(descriptor), new NanoleafUpdateQueue(loop, target, descriptor.Panels));

        // A new device, or one replacing a device with other panels
        target.RequestStart();
        return device;
    }

    /// <inheritdoc />
    /// <remarks>
    /// A device that is renamed in the Nanoleaf app, updated or found at another configured address gets a new device, so its device-info fits.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, NanoleafDeviceDescriptor descriptor)
        => (device is NanoleafRGBDevice nanoleafDevice)
        && (nanoleafDevice.DeviceInfo.Manufacturer == descriptor.Manufacturer)
        && (nanoleafDevice.DeviceInfo.Model == descriptor.Model)
        && (nanoleafDevice.DeviceInfo.Address == descriptor.Address)
        && (nanoleafDevice.DeviceInfo.ModelNumber == descriptor.ModelNumber)
        && (nanoleafDevice.DeviceInfo.FirmwareVersion == descriptor.FirmwareVersion);

    /// <inheritdoc />
    protected override async ValueTask ReleaseControlCoreAsync(CancellationToken cancellationToken)
    {
        _isControlHeld = false;

        HttpClient? client = _client;
        if (client != null)
            await StopExternalControlAsync(client).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// A device whose external control cannot be started is tried again with every poll, it does not fail the resume.
    /// </remarks>
    protected override async ValueTask ResumeControlCoreAsync(CancellationToken cancellationToken)
    {
        _isControlHeld = true;

        CancellationToken sessionToken;
        NanoleafTarget[] targets;
        lock (_lock)
        {
            if (_session == null) return;

            sessionToken = _session.Token;
            targets = [.. _targets.Values.Where(x => x.HasDevice)];
        }

        foreach (NanoleafTarget target in targets)
            target.IsStartRequested = true;

        await Task.WhenAll(targets.Select(x => StartExternalControlAsync(x, sessionToken))).ConfigureAwait(false);
    }

    #endregion
}

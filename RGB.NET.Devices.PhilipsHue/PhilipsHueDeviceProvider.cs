// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.PhilipsHue;

/// <inheritdoc />
/// <summary>
/// Represents a device-provider responsible for the entertainment configurations of Philips Hue bridges.
/// </summary>
/// <remarks>
/// The bridges are configured in <see cref="PhilipsHueDeviceProviderOptions.BridgeDefinitions"/> and checked through the CLIP API version 2 every <see cref="DeviceWatchOptions.PollInterval"/>.
/// The colors are streamed through the Entertainment API, a DTLS session to UDP port 2100 of the bridge.
/// While another application streams to the configuration the provider waits until it stops.
/// When the control is released or the provider stops the streaming is stopped and the lights show what they showed before.
/// </remarks>
public sealed class PhilipsHueDeviceProvider : RGBDeviceProvider<PhilipsHueDeviceProviderOptions, PhilipsHueDeviceDescriptor>
{
    #region Constants

    // The bridge ends the streaming a few seconds after the last colors, it also repairs messages that got lost
    private static readonly TimeSpan HEARTBEAT_INTERVAL = TimeSpan.FromSeconds(1);

    // The bridge forwards 25 updates per second to the lights, 50 per second smooth the lost ones
    private static readonly TimeSpan MIN_UPDATE_INTERVAL = TimeSpan.FromMilliseconds(20);

    #endregion

    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly ImmutableArray<(PhilipsHueBridgeDefinition Definition, Uri BaseAddress, byte[] ClientKey)> _definitions;
    private readonly X509Certificate2Collection _roots;

    // They outlive the devices, so the streaming can be stopped after a device is gone
    private readonly Dictionary<DeviceId, PhilipsHueTarget> _targets = [];
    private readonly Dictionary<DeviceId, int> _loopGroups = [];

    private readonly HashSet<string> _unreachable = new(StringComparer.Ordinal);
    private readonly HashSet<string> _duplicates = new(StringComparer.Ordinal);
    private readonly HashSet<string> _startFailures = new(StringComparer.Ordinal);
    private readonly HashSet<string> _otherStreamers = new(StringComparer.Ordinal);
    private readonly HashSet<string> _streamLosses = new(StringComparer.Ordinal);
    private readonly HashSet<string> _chosenConfigurations = new(StringComparer.Ordinal);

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
    /// Initializes a new instance of the <see cref="PhilipsHueDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update-loops.</param>
    public PhilipsHueDeviceProvider(PhilipsHueDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : base("PhilipsHue", options ?? new PhilipsHueDeviceProviderOptions(), loggerFactory)
    {
        _definitions = [.. Options.BridgeDefinitions.Select(x => PhilipsHueAPI.TryGetBaseAddress(x.Address, out Uri baseAddress) && PhilipsHueDeviceProviderOptions.TryDecodeClientKey(x.ClientKey, out byte[] clientKey)
                                                                     ? (x, baseAddress, clientKey)
                                                                     : throw new ArgumentException($"Invalid bridge definition '{x.Address}'."))];

        _roots = Options.TrustedRoots ?? PhilipsHueCertificates.GetRoots();
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        HttpClient client = PhilipsHueAPI.CreateClient(Options.RequestTimeout, _roots);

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

        // Starts of the streaming that are still running end first
        if (session != null)
            await session.CancelAsync().ConfigureAwait(false);

        HttpClient? client = _client;
        if (client != null)
            await StopStreamingAsync(client).ConfigureAwait(false);

        Interlocked.Exchange(ref _client, null)?.Dispose();
        session?.Dispose();
    }

    /// <inheritdoc />
    protected override IDeviceWatcher<PhilipsHueDeviceDescriptor> CreateWatcher()
        // The ids and the channels are only known once a bridge answered, so the bridges are probed in every poll
        => new PollingWatcher<PhilipsHueDeviceDescriptor>(EnumerateAsync, Options.Watch.PollInterval, Options.TimeProvider);

    private async ValueTask<ImmutableArray<PhilipsHueDeviceDescriptor>> EnumerateAsync(CancellationToken cancellationToken)
    {
        HttpClient client = _client ?? throw new InvalidOperationException("The provider is not connected.");

        // A session opened while the bridges are asked is newer than their answers
        Dictionary<PhilipsHueTarget, int> startCounts;
        lock (_lock)
            startCounts = _targets.Values.ToDictionary(x => x, x => x.StartCount);

        Task<PhilipsHueDeviceDescriptor?>[] probes = new Task<PhilipsHueDeviceDescriptor?>[_definitions.Length];
        for (int i = 0; i < probes.Length; i++)
            probes[i] = ProbeAsync(client, _definitions[i].Definition, _definitions[i].BaseAddress, _definitions[i].ClientKey, cancellationToken);

        PhilipsHueDeviceDescriptor?[] found = await Task.WhenAll(probes).ConfigureAwait(false);

        // A bridge streams to one configuration at a time, so a bridge configured twice (e.g. by name and by IP or with two configurations) is only loaded once
        Dictionary<string, PhilipsHueDeviceDescriptor> bridges = new(StringComparer.Ordinal);
        Dictionary<DeviceId, PhilipsHueDeviceDescriptor> present = [];
        ImmutableArray<PhilipsHueDeviceDescriptor>.Builder descriptors = ImmutableArray.CreateBuilder<PhilipsHueDeviceDescriptor>(found.Length);
        foreach (PhilipsHueDeviceDescriptor? descriptor in found)
        {
            if (descriptor == null) continue;

            if (!bridges.TryAdd(descriptor.BridgeId, descriptor))
            {
                ReportDuplicate(bridges[descriptor.BridgeId], descriptor);
                continue;
            }

            present.Add(descriptor.Id, descriptor);
            descriptors.Add(descriptor);
        }

        List<PhilipsHueTarget> retries = [];
        List<PhilipsHueTarget> losses = [];
        lock (_lock)
            foreach ((DeviceId id, PhilipsHueTarget target) in _targets)
            {
                target.IsReachable = present.TryGetValue(id, out PhilipsHueDeviceDescriptor? descriptor);
                if (descriptor == null) continue;

                // The stream goes to the bridge, so it is started again at the new address
                if (target.Update(descriptor.BaseAddress, descriptor.IPAddress))
                    target.IsStartRequested = true;

                // The bridge ended the streaming, for example because no colors came for a while
                else if (!descriptor.IsStreaming && target.HasStream && startCounts.TryGetValue(target, out int startCount) && (startCount == target.StartCount))
                    losses.Add(target);

                // A start that failed or waits for another application is tried again
                if (target.IsStartRequested && target.HasDevice)
                    retries.Add(target);
            }

        foreach (PhilipsHueTarget target in losses)
            OnStreamLost(target, null);

        foreach (PhilipsHueTarget target in retries)
            OnStartRequested(target);

        return descriptors.DrainToImmutable();
    }

    private async Task<PhilipsHueDeviceDescriptor?> ProbeAsync(HttpClient client, PhilipsHueBridgeDefinition definition, Uri baseAddress, byte[] clientKey, CancellationToken cancellationToken)
    {
        try
        {
            Task<string> bridgeId = PhilipsHueAPI.GetBridgeIdAsync(client, baseAddress, definition.ApplicationKey, cancellationToken);
            Task<List<PhilipsHueEntertainmentConfigurationResource>> configurations = PhilipsHueAPI.GetEntertainmentConfigurationsAsync(client, baseAddress, definition.ApplicationKey, cancellationToken);
            await Task.WhenAll(bridgeId, configurations).ConfigureAwait(false);

            (string configurationId, PhilipsHueEntertainmentConfigurationResource configuration) = SelectConfiguration(definition, await configurations.ConfigureAwait(false));
            IPAddress address = await PhilipsHueAPI.ResolveAsync(baseAddress, cancellationToken).ConfigureAwait(false);

            PhilipsHueDeviceDescriptor descriptor = new(Name, definition, clientKey, await bridgeId.ConfigureAwait(false), configurationId, configuration, baseAddress, address);
            if (descriptor.ChannelCount == 0) throw new InvalidDataException($"The entertainment configuration '{descriptor.Model}' has no channels.");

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
                Logger.BridgeUnreachable(ex, Name, definition.Address);

            return null;
        }
    }

    private (string Id, PhilipsHueEntertainmentConfigurationResource Configuration) SelectConfiguration(PhilipsHueBridgeDefinition definition, List<PhilipsHueEntertainmentConfigurationResource> configurations)
    {
        List<(string Id, PhilipsHueEntertainmentConfigurationResource Configuration)> valid = [];
        foreach (PhilipsHueEntertainmentConfigurationResource configuration in configurations)
            if (PhilipsHueDeviceDescriptor.NormalizeConfigurationId(configuration.Id) is { } id)
                valid.Add((id, configuration));

        string? selection = definition.EntertainmentConfiguration;
        if (selection == null)
        {
            if (valid.Count == 0) throw new InvalidDataException("The bridge has no entertainment configuration. Create an entertainment area in the Hue app.");

            // Sorted, so every poll picks the same one
            valid.Sort((x, y) =>
            {
                int byName = StringComparer.OrdinalIgnoreCase.Compare(PhilipsHueDeviceDescriptor.GetName(x.Configuration), PhilipsHueDeviceDescriptor.GetName(y.Configuration));
                return byName != 0 ? byName : StringComparer.Ordinal.Compare(x.Id, y.Id);
            });

            if (valid.Count > 1)
            {
                bool isNew;
                lock (_lock)
                    isNew = _chosenConfigurations.Add(definition.Address);

                if (isNew)
                    Logger.ConfigurationChosen(Name, definition.Address, PhilipsHueDeviceDescriptor.GetName(valid[0].Configuration),
                                               string.Join(", ", valid.Select(x => $"'{PhilipsHueDeviceDescriptor.GetName(x.Configuration)}'")));
            }

            return valid[0];
        }

        string? selectedId = PhilipsHueDeviceDescriptor.NormalizeConfigurationId(selection);
        if ((selectedId != null) && (valid.FirstOrDefault(x => x.Id == selectedId) is { Configuration: not null } byId)) return byId;

        (string Id, PhilipsHueEntertainmentConfigurationResource Configuration)[] byName = [.. valid.Where(x => string.Equals(PhilipsHueDeviceDescriptor.GetName(x.Configuration), selection.Trim(), StringComparison.OrdinalIgnoreCase))];
        return byName.Length switch
        {
            1 => byName[0],
            0 => throw new InvalidDataException($"The bridge has no entertainment configuration '{selection}'."),
            _ => throw new InvalidDataException($"The bridge has {byName.Length} entertainment configurations named '{selection}'. Set the id in the definition.")
        };
    }

    private void OnStartRequested(PhilipsHueTarget target)
    {
        if (!_isControlHeld) return;

        CancellationToken cancellationToken;
        lock (_lock)
        {
            if (_session == null) return;
            cancellationToken = _session.Token;
        }

        // Called from the poll and the update-loops, which do not wait for the requests
        _ = Task.Run(() => StartStreamingAsync(target, cancellationToken), CancellationToken.None);
    }

    private void OnStreamLost(PhilipsHueTarget target, Exception? exception)
    {
        if (!target.StopStream() && (exception == null)) return;

        bool isNew;
        lock (_lock)
            isNew = _streamLosses.Add(target.Address);

        if (isNew)
            Logger.StreamLost(exception, Name, target.Address);

        target.RequestStart();
    }

    private async Task StartStreamingAsync(PhilipsHueTarget target, CancellationToken cancellationToken)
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
                Uri baseAddress = target.BaseAddress;

                // A session that is still open is ended, the bridge accepts a new one only after a new start
                target.StopStream();
                if (target.IsStarted)
                {
                    await PhilipsHueAPI.SetStreamingAsync(client, baseAddress, target.ApplicationKey, target.ConfigurationId, false, cancellationToken).ConfigureAwait(false);
                    target.IsStarted = false;
                }

                // Taking over would end the streaming of the other application
                PhilipsHueEntertainmentConfigurationResource configuration = await PhilipsHueAPI.GetEntertainmentConfigurationAsync(client, baseAddress, target.ApplicationKey, target.ConfigurationId, cancellationToken)
                                                                                                .ConfigureAwait(false);
                if (string.Equals(configuration.Status, PhilipsHueAPI.STATUS_ACTIVE, StringComparison.OrdinalIgnoreCase))
                {
                    target.IsStartRequested = true;
                    ReportOtherStreamer(target);
                    return;
                }

                lock (_lock)
                    _otherStreamers.Remove(target.Address);

                await PhilipsHueAPI.SetStreamingAsync(client, baseAddress, target.ApplicationKey, target.ConfigurationId, true, cancellationToken).ConfigureAwait(false);
                target.IsStarted = true;

                PhilipsHueStream stream = await PhilipsHueStream.ConnectAsync(new IPEndPoint(target.IPAddress, PhilipsHueAPI.STREAM_PORT), target.ApplicationKey, target.ClientKey, cancellationToken)
                                                                .ConfigureAwait(false);
                target.StartStream(stream);
            }
            catch
            {
                target.IsStartRequested = true;
                throw;
            }

            lock (_lock)
            {
                _startFailures.Remove(target.Address);
                _streamLosses.Remove(target.Address);
            }
        }
        catch (Exception ex)
        {
            if (cancellationToken.IsCancellationRequested) return;

            bool isNew;
            lock (_lock)
                isNew = _startFailures.Add(target.Address);

            if (isNew)
                Logger.StreamingFailed(ex, Name, target.Address);
        }
        finally
        {
            target.Gate.Release();
        }
    }

    private async Task StopStreamingAsync(HttpClient client)
    {
        PhilipsHueTarget[] targets;
        lock (_lock)
            targets = [.. _targets.Values];

        await Task.WhenAll(targets.Select(x => StopStreamingAsync(client, x))).ConfigureAwait(false);
    }

    private async Task StopStreamingAsync(HttpClient client, PhilipsHueTarget target)
    {
        // Not cancelled, a release that stops halfway would leave the lights in neither state
        await target.Gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            target.StopStream();
            target.IsStartRequested = true;

            // A bridge that is gone ended the streaming itself
            if (!target.IsStarted || !target.IsReachable) return;

            await PhilipsHueAPI.SetStreamingAsync(client, target.BaseAddress, target.ApplicationKey, target.ConfigurationId, false, CancellationToken.None).ConfigureAwait(false);
            target.IsStarted = false;
        }
        catch (Exception ex)
        {
            Logger.StopFailed(ex, Name, target.Address);
        }
        finally
        {
            target.Gate.Release();
        }
    }

    private void ReportOtherStreamer(PhilipsHueTarget target)
    {
        bool isNew;
        lock (_lock)
            isNew = _otherStreamers.Add(target.Address);

        if (isNew)
            Logger.StreamedByOtherApplication(Name, target.Address);
    }

    private void ReportDuplicate(PhilipsHueDeviceDescriptor first, PhilipsHueDeviceDescriptor duplicate)
    {
        bool isNew;
        lock (_lock)
            isNew = _duplicates.Add(duplicate.Address);

        if (isNew)
            Logger.DuplicateBridge(Name, first.BridgeId, first.Address, duplicate.Address);
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(PhilipsHueDeviceDescriptor descriptor)
    {
        PhilipsHueTarget target;
        int group;
        lock (_lock)
        {
            if (_targets.TryGetValue(descriptor.Id, out PhilipsHueTarget? known))
            {
                known.Update(descriptor.BaseAddress, descriptor.IPAddress);
                target = known;
            }
            else
            {
                target = new PhilipsHueTarget(descriptor.Address, descriptor.ApplicationKey, descriptor.ClientKey, descriptor.EntertainmentConfigurationId, descriptor.BaseAddress,
                                              descriptor.IPAddress, OnStartRequested, OnStreamLost);
                _targets.Add(descriptor.Id, target);
            }

            target.IsReachable = true;

            if (!_loopGroups.TryGetValue(descriptor.Id, out group))
            {
                group = _loopGroups.Count;
                _loopGroups.Add(descriptor.Id, group);
            }
        }

        DeviceUpdateLoop loop = GetUpdateLoop(group);
        loop.HeartbeatInterval = HEARTBEAT_INTERVAL;

        PhilipsHueRGBDevice device = new(descriptor, GetDeviceName(descriptor), new PhilipsHueUpdateQueue(loop, target, descriptor.Channels));

        // A new device, or one replacing a device with other channels
        target.RequestStart();
        return device;
    }

    /// <inheritdoc />
    /// <remarks>
    /// A configuration that is renamed in the Hue app or found at another configured address gets a new device, so its device-info fits.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, PhilipsHueDeviceDescriptor descriptor)
        => (device is PhilipsHueRGBDevice hueDevice)
        && (hueDevice.DeviceInfo.Manufacturer == descriptor.Manufacturer)
        && (hueDevice.DeviceInfo.Model == descriptor.Model)
        && (hueDevice.DeviceInfo.Address == descriptor.Address);

    /// <inheritdoc />
    protected override async ValueTask ReleaseControlCoreAsync(CancellationToken cancellationToken)
    {
        _isControlHeld = false;

        HttpClient? client = _client;
        if (client != null)
            await StopStreamingAsync(client).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// A bridge whose streaming cannot be started is tried again with every poll, it does not fail the resume.
    /// </remarks>
    protected override async ValueTask ResumeControlCoreAsync(CancellationToken cancellationToken)
    {
        _isControlHeld = true;

        CancellationToken sessionToken;
        PhilipsHueTarget[] targets;
        lock (_lock)
        {
            if (_session == null) return;

            sessionToken = _session.Token;
            targets = [.. _targets.Values.Where(x => x.HasDevice)];
        }

        foreach (PhilipsHueTarget target in targets)
            target.IsStartRequested = true;

        await Task.WhenAll(targets.Select(x => StartStreamingAsync(x, sessionToken))).ConfigureAwait(false);
    }

    #endregion
}

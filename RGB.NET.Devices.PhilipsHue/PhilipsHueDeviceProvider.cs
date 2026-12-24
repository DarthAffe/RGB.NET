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
using RGB.NET.Devices.Network;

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

    private readonly ImmutableArray<(PhilipsHueBridgeDefinition Definition, Uri BaseAddress, byte[] ClientKey)> _definitions;
    private readonly X509Certificate2Collection _roots;

    private readonly StreamControl<PhilipsHueTarget> _control;

    private readonly ReportedAddresses _unreachable = new();
    private readonly ReportedAddresses _duplicates = new();
    private readonly ReportedAddresses _chosenConfigurations = new();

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
        _control = new StreamControl<PhilipsHueTarget>(Options);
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
        _control.Connect(PhilipsHueAPI.CreateClient(Options.RequestTimeout, _roots));
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override async ValueTask DisconnectSessionAsync(CancellationToken cancellationToken) => await _control.DisconnectAsync().ConfigureAwait(false);

    /// <inheritdoc />
    protected override IDeviceWatcher<PhilipsHueDeviceDescriptor> CreateWatcher()
        // The ids and the channels are only known once a bridge answered, so the bridges are probed in every poll
        => new PollingWatcher<PhilipsHueDeviceDescriptor>(EnumerateAsync, Options.Watch.PollInterval, Options.TimeProvider);

    private async ValueTask<ImmutableArray<PhilipsHueDeviceDescriptor>> EnumerateAsync(CancellationToken cancellationToken)
    {
        HttpClient client = _control.Client;

        // A session opened while the bridges are asked is newer than their answers
        Dictionary<PhilipsHueTarget, int> startCounts = _control.GetTargets().ToDictionary(x => x.Value, x => x.Value.StartCount);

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

        foreach ((DeviceId id, PhilipsHueTarget target) in _control.GetTargets())
        {
            target.SetPresent(present.TryGetValue(id, out PhilipsHueDeviceDescriptor? descriptor));
            if (descriptor == null) continue;

            // The stream goes to the bridge, so it is started again at the new address
            if (target.Update(descriptor.BaseAddress, descriptor.IPAddress))
                target.IsStartRequested = true;

            // A start that failed or waits for another application is tried again
            if (target.IsStartRequested && target.HasDevice)
                _control.Start(target);

            // The bridge ended the streaming, for example because no colors came for a while
            else if (!descriptor.IsStreaming && startCounts.TryGetValue(target, out int startCount) && (startCount == target.StartCount))
                target.RestartStream();
        }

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
            IPAddress address = await NetworkAddress.ResolveAsync(baseAddress.DnsSafeHost, cancellationToken).ConfigureAwait(false);

            PhilipsHueDeviceDescriptor descriptor = new(Name, definition, clientKey, await bridgeId.ConfigureAwait(false), configurationId, configuration, baseAddress, address);
            if (descriptor.ChannelCount == 0) throw new InvalidDataException($"The entertainment configuration '{descriptor.Model}' has no channels.");

            _unreachable.Remove(definition.Address);
            return descriptor;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            if (_unreachable.Add(definition.Address))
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

            if ((valid.Count > 1) && _chosenConfigurations.Add(definition.Address))
                Logger.ConfigurationChosen(Name, definition.Address, PhilipsHueDeviceDescriptor.GetName(valid[0].Configuration),
                                           string.Join(", ", valid.Select(x => $"'{PhilipsHueDeviceDescriptor.GetName(x.Configuration)}'")));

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

    private void ReportDuplicate(PhilipsHueDeviceDescriptor first, PhilipsHueDeviceDescriptor duplicate)
    {
        if (_duplicates.Add(duplicate.Address))
            Logger.DuplicateBridge(Name, first.BridgeId, first.Address, duplicate.Address);
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(PhilipsHueDeviceDescriptor descriptor)
    {
        PhilipsHueTarget target = _control.GetOrAdd(descriptor.Id, loopGroup => new PhilipsHueTarget(descriptor, loopGroup, Logger, Name, _control.Start));
        target.Update(descriptor.BaseAddress, descriptor.IPAddress);
        target.SetPresent(true);

        DeviceUpdateLoop loop = GetUpdateLoop(target.LoopGroup);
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
    protected override async ValueTask ReleaseControlCoreAsync(CancellationToken cancellationToken) => await _control.ReleaseAsync().ConfigureAwait(false);

    /// <inheritdoc />
    /// <remarks>
    /// A bridge whose streaming cannot be started is tried again, it does not fail the resume.
    /// </remarks>
    protected override async ValueTask ResumeControlCoreAsync(CancellationToken cancellationToken) => await _control.ResumeAsync().ConfigureAwait(false);

    #endregion
}
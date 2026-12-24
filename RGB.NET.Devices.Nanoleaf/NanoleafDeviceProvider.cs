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
using RGB.NET.Devices.Network;

namespace RGB.NET.Devices.Nanoleaf;

/// <inheritdoc />
/// <summary>
/// Represents a device-provider responsible for Nanoleaf-devices.
/// </summary>
/// <remarks>
/// The devices are configured in <see cref="NanoleafDeviceProviderOptions.DeviceDefinitions"/> and checked through the Nanoleaf Open API every <see cref="DeviceWatchOptions.PollInterval"/>.
/// The colors are streamed through the external control of the Open API. Devices that are off are switched on when it starts.
/// If another effect is picked while the provider streams, the external control is started again with the next poll.
/// When the control is released or the provider stops the devices show their previous effect, or the one picked last, again and are switched off if they were.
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

    private readonly ImmutableArray<(NanoleafDeviceDefinition Definition, Uri ApiAddress)> _definitions;
    private readonly StreamControl<NanoleafTarget> _control;

    private readonly ReportedAddresses _unreachable = new();
    private readonly ReportedAddresses _duplicates = new();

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
        _control = new StreamControl<NanoleafTarget>(Options);
        _definitions = [.. Options.DeviceDefinitions.Select(x => NanoleafAPI.TryGetBaseAddress(x.Address, out Uri baseAddress)
                                                                     ? (x, NanoleafAPI.GetApiAddress(baseAddress, x.AuthToken))
                                                                     : throw new ArgumentException($"Invalid device address '{x.Address}'."))];
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken)
    {
        _control.Connect(NetworkClient.Create(Options.RequestTimeout));
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    protected override async ValueTask DisconnectSessionAsync(CancellationToken cancellationToken) => await _control.DisconnectAsync().ConfigureAwait(false);

    /// <inheritdoc />
    protected override IDeviceWatcher<NanoleafDeviceDescriptor> CreateWatcher()
        // The id and the panels are only known once a device answered, so the devices are probed in every poll
        => new PollingWatcher<NanoleafDeviceDescriptor>(EnumerateAsync, Options.Watch.PollInterval, Options.TimeProvider);

    private async ValueTask<ImmutableArray<NanoleafDeviceDescriptor>> EnumerateAsync(CancellationToken cancellationToken)
    {
        HttpClient client = _control.Client;

        // An external control started while the devices are asked is newer than their answers
        Dictionary<NanoleafTarget, int> startCounts = _control.GetTargets().ToDictionary(x => x.Value, x => x.Value.StartCount);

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

        foreach ((DeviceId id, NanoleafTarget target) in _control.GetTargets())
        {
            bool wasReachable = target.IsReachable;
            target.SetPresent(present.TryGetValue(id, out NanoleafDeviceDescriptor? descriptor));
            if (descriptor == null) continue;

            // The stream goes to the device, so it is started again at the new address
            if (target.Update(descriptor.ApiAddress, descriptor.IPAddress))
                target.IsStartRequested = true;

            // A start that failed is tried again
            if (target.IsStartRequested && target.HasDevice)
                _control.Start(target);

            // Another effect was picked, for example in the Nanoleaf app. A device that was gone gets its stream started with the rebind
            else if (wasReachable && descriptor.State.IsPicked && startCounts.TryGetValue(target, out int startCount) && (startCount == target.StartCount))
                target.TakeBack(descriptor.State);
        }

        return descriptors.DrainToImmutable();
    }

    private async Task<NanoleafDeviceDescriptor?> ProbeAsync(HttpClient client, NanoleafDeviceDefinition definition, Uri apiAddress, CancellationToken cancellationToken)
    {
        try
        {
            NanoleafInfo info = await NanoleafAPI.GetInfoAsync(client, apiAddress, cancellationToken).ConfigureAwait(false);
            IPAddress address = await NetworkAddress.ResolveAsync(apiAddress.DnsSafeHost, cancellationToken).ConfigureAwait(false);

            NanoleafDeviceDescriptor descriptor = new(Name, definition, info, apiAddress, address);
            if (descriptor.PanelCount == 0) throw new InvalidDataException("The device reported no lit panels.");

            _unreachable.Remove(definition.Address);
            return descriptor;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            if (_unreachable.Add(definition.Address))
                Logger.DeviceUnreachable(ex, Name, definition.Address);

            return null;
        }
    }

    private void ReportDuplicate(NanoleafDeviceDescriptor first, NanoleafDeviceDescriptor duplicate)
    {
        if (_duplicates.Add(duplicate.Address))
            Logger.DuplicateDevice(Name, first.Id.ToString(), first.Address, duplicate.Address);
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(NanoleafDeviceDescriptor descriptor)
    {
        NanoleafTarget target = _control.GetOrAdd(descriptor.Id, loopGroup => new NanoleafTarget(descriptor, loopGroup, Logger, Name, _control.Start));
        target.Update(descriptor.ApiAddress, descriptor.IPAddress);
        target.SetPresent(true);

        if (descriptor.ReportedPanelCount > descriptor.PanelCount)
            Logger.TooManyPanels(Name, descriptor.Address, descriptor.ReportedPanelCount, NanoleafDeviceDescriptor.MAX_PANELS);

        DeviceUpdateLoop loop = GetUpdateLoop(target.LoopGroup);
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
    protected override async ValueTask ReleaseControlCoreAsync(CancellationToken cancellationToken) => await _control.ReleaseAsync().ConfigureAwait(false);

    /// <inheritdoc />
    /// <remarks>
    /// A device whose external control cannot be started is tried again, it does not fail the resume.
    /// </remarks>
    protected override async ValueTask ResumeControlCoreAsync(CancellationToken cancellationToken) => await _control.ResumeAsync().ConfigureAwait(false);

    #endregion
}
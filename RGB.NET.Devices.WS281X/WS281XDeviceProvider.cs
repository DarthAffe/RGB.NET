// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.HID;

namespace RGB.NET.Devices.WS281X;

/// <inheritdoc />
/// <summary>
/// Represents a device-provider responsible for WS2812B- and WS2811-LED-stripes attached to controllers running the sketch of this package.
/// </summary>
/// <remarks>
/// The controllers are configured in <see cref="WS281XDeviceProviderOptions.DeviceDefinitions"/>.
/// The ones that are not connected are checked when devices are plugged in or out, after a controller lost its connection and every <see cref="DeviceWatchOptions.FallbackPollInterval"/>.
/// Every channel of a controller is a device. The devices of a controller share its update-loop, the controllers do not hold up each other.
/// </remarks>
// ReSharper disable once InconsistentNaming
public sealed class WS281XDeviceProvider : RGBDeviceProvider<WS281XDeviceProviderOptions, WS281XDeviceDescriptor>
{
    #region Properties & Fields

    private readonly Lock _lock = new();
    private readonly ImmutableArray<WS281XController> _controllers;

    private readonly HashSet<int> _unreachable = [];
    private readonly HashSet<int> _outdated = [];

    private volatile DeviceChangeWatcher<WS281XDeviceDescriptor>? _watcher;

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="WS281XDeviceProvider"/> class.
    /// </summary>
    /// <param name="options">The options of the provider.</param>
    /// <param name="loggerFactory">The logger factory used to create the loggers of the provider and its update-loops.</param>
    public WS281XDeviceProvider(WS281XDeviceProviderOptions? options = null, ILoggerFactory? loggerFactory = null)
        : this(options, loggerFactory, null)
    { }

    /// <summary>
    /// Initializes a new instance of the <see cref="WS281XDeviceProvider"/> class opening serial ports through the specified function.
    /// </summary>
    internal WS281XDeviceProvider(WS281XDeviceProviderOptions? options, ILoggerFactory? loggerFactory, SerialConnector? serialConnector)
        : base("WS281X", options ?? new WS281XDeviceProviderOptions(), loggerFactory)
    {
        WS281XControllerContext context = new(Name, Logger, Options.ConnectTimeout, Options.RequestTimeout, serialConnector ?? SerialPortConnection.Open, () => _watcher?.RequestSnapshot());
        _controllers = [.. Options.DeviceDefinitions.Select((x, i) => x.CreateController(i, context))];
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    /// <remarks>
    /// The controllers are connected when they are scanned by the watcher.
    /// </remarks>
    protected override ValueTask ConnectSessionAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

    /// <inheritdoc />
    protected override async ValueTask DisconnectSessionAsync(CancellationToken cancellationToken)
    {
        await Task.WhenAll(_controllers.Select(x => x.DisconnectAsync().AsTask())).ConfigureAwait(false);

        lock (_lock)
        {
            _unreachable.Clear();
            _outdated.Clear();
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// The channels are only known once a controller answered, so the controllers are scanned in every snapshot. A connected one is not asked again.
    /// A port that stays silent is only opened again when something changed or with the fallback poll, opening it restarts most Arduinos.
    /// </remarks>
    protected override IDeviceWatcher<WS281XDeviceDescriptor> CreateWatcher()
        => _watcher = new DeviceChangeWatcher<WS281XDeviceDescriptor>(EnumerateAsync, Options.Watch.FallbackPollInterval,
                                                                      new DeviceChangeWatcherOptions { TimeProvider = Options.TimeProvider });

    private async ValueTask<ImmutableArray<WS281XDeviceDescriptor>> EnumerateAsync(CancellationToken cancellationToken)
    {
        Task<WS281XScan?>[] scans = new Task<WS281XScan?>[_controllers.Length];
        for (int i = 0; i < scans.Length; i++)
            scans[i] = ScanAsync(_controllers[i], cancellationToken);

        WS281XScan?[] results = await Task.WhenAll(scans).ConfigureAwait(false);

        ImmutableArray<WS281XDeviceDescriptor>.Builder descriptors = ImmutableArray.CreateBuilder<WS281XDeviceDescriptor>();
        for (int i = 0; i < results.Length; i++)
        {
            if (results[i] is not WS281XScan scan) continue;

            if (scan.IsNewConnection)
                FlushDevices(_controllers[i]);

            foreach (WS281XChannel channel in scan.Channels)
                descriptors.Add(new WS281XDeviceDescriptor(Name, _controllers[i], channel));
        }

        return descriptors.DrainToImmutable();
    }

    private async Task<WS281XScan?> ScanAsync(WS281XController controller, CancellationToken cancellationToken)
    {
        try
        {
            WS281XScan scan = await controller.ScanAsync(cancellationToken).ConfigureAwait(false);

            lock (_lock)
            {
                _unreachable.Remove(controller.Index);
                _outdated.Remove(controller.Index);
            }

            return scan;
        }
        catch (OutdatedFirmwareException ex) when (!cancellationToken.IsCancellationRequested)
        {
            bool isNew;
            lock (_lock)
            {
                _unreachable.Remove(controller.Index);
                isNew = _outdated.Add(controller.Index);
            }

            if (isNew)
                Logger.OutdatedFirmware(Name, controller.Definition.Address, ex.ProtocolVersion);

            return null;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            bool isNew;
            lock (_lock)
                isNew = _unreachable.Add(controller.Index);

            if (isNew)
                Logger.ControllerUnreachable(ex, Name, controller.Definition.Address);

            return null;
        }
    }

    // A controller that was connected again lost its colors, devices that were not disconnected in between send them again
    private void FlushDevices(WS281XController controller)
    {
        foreach (IRGBDevice device in Devices)
            if ((device is WS281XRGBDevice ws281XDevice) && (ws281XDevice.Controller == controller))
                ws281XDevice.RequestFlush();
    }

    /// <inheritdoc />
    protected override RGBDevice CreateDevice(WS281XDeviceDescriptor descriptor)
    {
        WS281XController controller = descriptor.Controller;

        DeviceUpdateLoop loop = GetUpdateLoop(controller.Index);
        controller.ConfigureLoop(loop);

        return new WS281XRGBDevice(descriptor, GetDeviceName(descriptor), controller.CreateQueue(loop, descriptor.Channel, descriptor.LedCount));
    }

    /// <inheritdoc />
    /// <remarks>
    /// A stripe with another number of LEDs gets a new device.
    /// </remarks>
    protected override bool TryRebind(RGBDevice device, WS281XDeviceDescriptor descriptor)
        => (device is WS281XRGBDevice ws281XDevice) && (ws281XDevice.Controller == descriptor.Controller);

    /// <inheritdoc />
    protected override UpdateResult OnUpdatePassCompleted(int group) => _controllers[group].OnUpdatePassCompleted();

    #endregion
}
